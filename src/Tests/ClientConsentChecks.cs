using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using DroidLink;

/// <summary>Two separate stdio bridges, private current-user pipe, offline Counter data. Never calls adb.</summary>
internal static class ClientConsentChecks
{
    const string Fixture = "DROIDLINK_TEST_COUNTER_HASH";
    const string App = "org.example.counter.droidlinktest";
    const string Serial = "emulator-5780";
    static string Host => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "DroidLink.Tests.exe" : "DroidLink.Tests");

    public static async Task<bool> Respond(string[] args)
    {
        if (args is ["--client-check", var id] && Guid.TryParseExact(id, "N", out var pipe))
        {
            // Call the actual CLI stdio entry with only its local endpoint isolated.
            Environment.ExitCode = await Mcp.Serve(["mcp"], CancellationToken.None, new Broker.Server(pipe));
            return true;
        }
        if (Environment.GetEnvironmentVariable(Fixture) is not { Length: 64 } hash) return false;
        string? reply = args switch
        {
            ["devices", "-l"] => $"{Serial} device model:Fixture transport_id:7",
            ["-t", "7", "get-serialno"] => Serial,
            ["-t", "7", "shell", "getprop", "ro.kernel.qemu" or "qemu.droidlink.qa"] => "1",
            ["-t", "7", "shell", "am", "get-current-user"] => "0",
            ["-t", "7", "shell", "cat", "/proc/sys/kernel/random/boot_id"] => "90000000-0000-0000-0000-000000000001",
            ["-t", "7", "shell", "pm", "list", "packages", "-3", "--user", "current"] or
            ["-t", "7", "shell", "pm", "list", "packages", "-3", "--user", "current", App] => "package:" + App,
            ["-t", "7", "shell", "dumpsys", "package", App] => $"Package [{App}]\nflags=[ TEST_ONLY DEBUGGABLE ]",
            ["-t", "7", "shell", "pm", "path", "--user", "current", App] => "package:/data/app/test/base.apk",
            ["-t", "7", "shell", "sha256sum", "/data/app/test/base.apk"] => hash.ToLowerInvariant(),
            ["-t", "7", "shell", "dumpsys", "window"] => "mCurrentFocus=Window{f0c u0 " + App + "/.Counter}",
            ["-t", "7", "exec-out", "uiautomator", "dump", "/dev/tty"] => $"""
                <?xml version="1.0"?><hierarchy>
                <node package="{App}" password="false" bounds="[1,1][2,2]" content-desc="droidlink.test.state.empty" class="android.widget.TextView"/>
                <node package="{App}" password="false" bounds="[2,2][3,3]" content-desc="droidlink.test.action.increment" class="android.widget.Button" clickable="true"/>
                </hierarchy>
                """,
            _ => null
        };
        if (reply == null) Environment.ExitCode = 2;
        else Console.WriteLine(reply);
        return true;
    }

    internal sealed class IsolatedBroker : IAsyncDisposable
    {
        readonly CancellationTokenSource stop = new();
        readonly Task listening;
        public Guid Id { get; } = Guid.NewGuid();
        public Broker.Server Server { get; }
        public volatile Session? Current;
        public IsolatedBroker()
        {
            Server = new(Id);
            listening = Server.Listen((peer, request, ct) => Broker.Dispatch(Current, request, ct, client: peer), stop.Token);
        }
        public Broker.Connection Select(string message)
        {
            string label = Regex.Match(message, @"MCP connection: ([0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4})\z").Groups[1].Value;
            return Server.Find(label) ?? throw new Exception("Missing live MCP connection.");
        }
        public async ValueTask DisposeAsync()
        {
            stop.Cancel();
            try { await listening.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (OperationCanceledException) { }
            finally { stop.Dispose(); }
        }
    }

    sealed class Stdio : IAsyncDisposable
    {
        readonly Process child;
        int nextId;
        public Stdio(Guid pipe)
        {
            var start = new ProcessStartInfo(Host)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                ArgumentList = { "--client-check", pipe.ToString("N") }
            };
            child = Process.Start(start) ?? throw new Exception("Could not start test stdio bridge.");
        }
        async Task<JsonElement> Send(string method, object parameters)
        {
            var id = ++nextId;
            await child.StandardInput.WriteLineAsync(Wire.Encode(new { jsonrpc = "2.0", id, method, @params = parameters }));
            await child.StandardInput.FlushAsync();
            var line = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(95));
            using var doc = JsonDocument.Parse(line ?? throw new Exception("Missing stdio response."));
            var root = doc.RootElement;
            if (root.GetProperty("id").GetInt32() != id) throw new Exception("Mismatched stdio response.");
            if (root.TryGetProperty("error", out var fault))
                throw new Exception($"Unexpected {method} error: {fault.GetProperty("code").GetInt32()}");
            return root.GetProperty("result").Clone();
        }
        public async Task<Broker.Connection> Open(IsolatedBroker host)
        {
            await Send("initialize", new { protocolVersion = "2025-11-25", capabilities = new { },
                clientInfo = new { name = "fixture", version = "1" } });
            var (error, text) = await Call("devices");
            if (!error || text.Contains(App)) throw new Exception("Unexpected initial device disclosure.");
            return host.Select(text);
        }
        public async Task<(bool Error, string Text)> Call(string name, object? arguments = null)
        {
            var result = await Send("tools/call", new { name, arguments = arguments ?? new { } });
            return (result.TryGetProperty("isError", out var err) && err.GetBoolean(),
                result.GetProperty("content")[0].GetProperty("text").GetString()!);
        }
        public async Task CancelAssertion(object assertion, Task entered)
        {
            var id = ++nextId;
            await child.StandardInput.WriteLineAsync(Wire.Encode(new { jsonrpc = "2.0", id, method = "tools/call",
                @params = new { name = "act", arguments = assertion } }));
            await child.StandardInput.FlushAsync();
            await entered.WaitAsync(TimeSpan.FromSeconds(10));
            await child.StandardInput.WriteLineAsync(Wire.Encode(new { jsonrpc = "2.0", method = "notifications/cancelled",
                @params = new { requestId = id } }));
            await child.StandardInput.FlushAsync();
        }
        public async Task Close()
        {
            if (child.HasExited) return;
            child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            if (child.ExitCode != 0) throw new Exception("Unclean stdio shutdown.");
        }
        public async ValueTask DisposeAsync()
        {
            try { await Close(); }
            finally
            {
                if (!child.HasExited) child.Kill(true);
                child.Dispose();
            }
        }
    }

    static async Task WaitForStop(Session session)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = session.Token.Register(() => ended.TrySetResult());
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    public static async Task Run(TestAppPlan plan, Action<bool, string> check)
    {
        var prior = Environment.GetEnvironmentVariable(Fixture);
        Environment.SetEnvironmentVariable(Fixture, plan.Sha256);
        try
        {
            var phone = await new Adb(Host).Select(Serial);
            await using var host = new IsolatedBroker();
            await using var a = new Stdio(host.Id);
            await using var b = new Stdio(host.Id);
            var first = await a.Open(host);
            var second = await b.Open(host);
            check(first.Label != second.Label && first.Active && second.Active && host.Server.Find("") == null,
                "MCP clients: distinct live connections with no default approval");
            async Task<Session> Grant(Broker.Connection owner, TimeSpan? life = null,
                Func<CancellationToken, Task<bool>>? mobile = null)
            {
                var grant = await AutonomyGrant.PrepareTestApp(phone, plan, 1, 5, owner);
                return host.Current = new Session(phone, App, grant.Operations, life ?? TimeSpan.FromMinutes(1),
                    autonomy: grant, mobile: mobile);
            }
            var assertion = plan.AgentSteps.First();
            async Task<bool> Locked() => (await a.Call("apps")).Error && (await b.Call("apps")).Error;

            using var reviewed = await Grant(first);
            var (error, text) = await a.Call("devices");
            using (var doc = JsonDocument.Parse(Wire.Read<Outcome>(text).Message))
            {
                var device = doc.RootElement[0];
                check(!error && device.GetProperty("app").GetString() == App &&
                    device.GetProperty("connection").GetString() == first.Label &&
                    device.GetProperty("grant").GetProperty("steps").GetArrayLength() == 5,
                    "MCP clients: only the selected live bridge receives the reviewed plan");
            }
            // Send each call immediately on receipt: the previous writer may not yet have returned.
            for (int i = 0; i < 16; i++)
                if ((await a.Call("apps")).Error) throw new Exception("Sequential request rejected as busy.");
            check(reviewed.Used == 0, "MCP clients: consecutive replies stay on the same connection without consuming steps");
            foreach (var tool in new[] { "devices", "apps", "act", "install" })
            {
                var blocked = await b.Call(tool, tool == "act" ? assertion : null);
                check(blocked.Error && !blocked.Text.Contains(App) && !blocked.Text.Contains(first.Label) &&
                    !blocked.Text.Contains("steps") && reviewed.Active && reviewed.Used == 0,
                    "MCP clients: another connection cannot use or revoke " + tool);
            }
            check((await Broker.Dispatch(reviewed, new("devices"), CancellationToken.None)).Error != null,
                "MCP clients: missing transport has no scope");
            try { await reviewed.Execute(plan.Steps[0], Origin.Agent); throw new Exception("Unbound action allowed."); }
            catch (DeniedException) { check(reviewed.Used == 0 && reviewed.Active, "MCP clients: no alternate unbound action path"); }
            var passed = await a.Call("act", assertion);
            check(!passed.Error && Wire.Read<Outcome>(passed.Text).Message == "Approved test step passed." && reviewed.Used == 1,
                "MCP clients: selected bridge can complete exactly one approved offline assertion");
            reviewed.Stop();
            check(await Locked(), "MCP clients: local revocation closes both access paths");

            using var timed = await Grant(second, TimeSpan.FromSeconds(1));
            check((await a.Call("apps")).Error && !(await b.Call("apps")).Error,
                "MCP clients: a fresh reviewed session can select the other connection");
            await WaitForStop(timed);
            check(await Locked(), "MCP clients: expiry without further input leaves both clients locked");

            var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var active = await Grant(first, mobile: async ct =>
            {
                waiting.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
                return false;
            });
            var pending = a.Call("act", assertion);
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
            check((await b.Call("apps")).Error && active.Active && !pending.IsCompleted,
                "MCP clients: a second connection cannot interrupt a pending review");
            active.Stop();
            check((await pending).Error && await Locked(), "MCP clients: emergency stop cancels in-flight review and denies both");

            using var detached = await Grant(first);
            await b.Close();
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var confirmation = second.Closed.Register(() => closed.TrySetResult());
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            check(detached.Active && !(await a.Call("apps")).Error,
                "MCP clients: closing a different bridge leaves the selected client alone");
            await a.Close();
            await WaitForStop(detached);
            check(!first.Active && host.Server.Find(first.Label) == null && !detached.Active,
                "MCP clients: owner EOF immediately revokes and removes the selection");
            await using var replacement = new Stdio(host.Id);
            var fresh = await replacement.Open(host);
            check(fresh.Label != first.Label && (await replacement.Call("apps")).Error,
                "MCP clients: restarting the bridge never restores permission");

            var cancelReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var interrupted = await Grant(fresh, mobile: async ct =>
            {
                cancelReady.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
                return false;
            });
            await replacement.CancelAssertion(assertion, cancelReady.Task);
            await WaitForStop(interrupted);
            var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var onClose = fresh.Closed.Register(() => gone.TrySetResult());
            await gone.Task.WaitAsync(TimeSpan.FromSeconds(10));
            check(!interrupted.Active && host.Server.Find(fresh.Label) == null,
                "MCP clients: cancelling a pending stdio request drops the connection and revokes the grant");
        }
        finally { Environment.SetEnvironmentVariable(Fixture, prior); }
    }
}
