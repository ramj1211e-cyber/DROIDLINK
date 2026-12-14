using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace DroidLink;

public enum Origin
{
    Manual, Agent, Workflow
}
public sealed record Activity(DateTimeOffset Time, Origin Source, string Operation, string Status);
public delegate Task<bool> Approval(Origin source, Step step, CancellationToken cancel);

/// <summary>One user-selected transport, package and expiring capability set. No serialized grants.</summary>
public sealed partial class Session : IDisposable
{
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim mutex = new(1, 1);
    readonly Approval? confirm;
    readonly Action<Activity>? log;
    readonly string? labHash;
    readonly Func<CancellationToken, Task<bool>>? interlock;
    readonly HashSet<string> allowed;
    public Phone Phone
    {
        get;
    }
    public string App
    {
        get;
    }
    // A suspended PC can delay the relative timeout. Never extend the reviewed wall-clock deadline.
    public bool Active => !stop.IsCancellationRequested &&
        (Autonomy?.Client is not { } client || client.Active && DateTimeOffset.UtcNow < Expires);
    public CancellationToken Token => stop.Token;
    public DateTimeOffset Expires
    {
        get;
    }
    public bool Permits(string operation) => Active && allowed.Contains(operation);
    public Task Revalidate(CancellationToken ct) => Gate(ct);
    public Session(Phone phone, string app, IEnumerable<string> permissions, TimeSpan lifetime,
        Approval? approve = null, Action<Activity>? audit = null, string? trustedDemoSha256 = null,
        Func<CancellationToken, Task<bool>>? mobile = null, AutonomyGrant? autonomy = null)
    {
        if (!Phone.ValidApp(app) || lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromHours(1))
            throw new LinkException("Invalid grant.");
        if (trustedDemoSha256 != null && (app != Phone.Demo || !Regex.IsMatch(trustedDemoSha256, @"\A[0-9a-fA-F]{64}\z")))
            throw new LinkException("Unattended operation requires the offline Lab APK.");
        Phone = phone;
        App = app;
        confirm = approve;
        log = audit;
        labHash = trustedDemoSha256;
        interlock = mobile;
        allowed = new(permissions);
        if (autonomy != null)
        {
            if (autonomy.App != app || trustedDemoSha256 != null || lifetime > TimeSpan.FromMinutes(autonomy.Minutes)
                || !allowed.SetEquals(autonomy.Operations))
                throw new DeniedException("Invalid Autonomy grant.");
            autonomy.Claim(phone);
            Autonomy = autonomy;
        }
        Expires = DateTimeOffset.UtcNow + lifetime;
        stop.CancelAfter(lifetime);
        if (Autonomy?.Client is { } client)
        {
            var watch = client.Closed.Register(Stop);
            Token.Register(() => watch.Unregister());
        }
    }
    public static bool LabSafe(Step step) => step.Op switch
    {
        "inspect" or "assert" or "wait" or "open" or "close" => true,
        "tap" => step.Target is "label:alias" or "label:register" or "label:reset",
        "text" => Regex.IsMatch(step.Value ?? "", @"\A[a-zA-Z0-9]{1,24}\z"),
        _ => false
    };
    public void Stop() => stop.Cancel();
    public void Dispose() => Stop();
    async Task Gate(CancellationToken ct)
    {
        if (!Active) Stop();
        Token.ThrowIfCancellationRequested();
        ct.ThrowIfCancellationRequested();
        if (interlock != null)
        {
            try
            {
                if (!await interlock(ct))
                    throw new DeniedException("Mobile approval revoked.");
            }
            catch { Stop(); throw; }
        }
        if (!Active) Stop();
        Token.ThrowIfCancellationRequested();
        ct.ThrowIfCancellationRequested();
    }
    public async Task<Outcome> RequestInstall(Func<CancellationToken, Task<Outcome>> install, CancellationToken cancel)
    {
        if (Autonomy != null)
        {
            EndAutonomy("install denied");
            throw new DeniedException("Install is outside the test scope.");
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancel);
        var ct = linked.Token;
        await mutex.WaitAsync(ct);
        try
        {
            await Gate(ct);
            var result = await install(ct);
            await Gate(ct);
            return result;
        }
        finally { mutex.Release(); }
    }
    public Task<Outcome> Execute(Step input, Origin source, CancellationToken cancel = default) =>
        Execute(input, source, cancel, null);

    internal async Task<Outcome> Execute(Step input, Origin source, CancellationToken cancel, Broker.Connection? client)
    {
        if (!Accepts(client)) throw new DeniedException("No active grant.");
        var step = input with
        {
            Points = input.Points?.ToArray()
        };
        if (Autonomy == null) step.Validate();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancel);
        var ct = linked.Token;
        await mutex.WaitAsync(ct);
        void Note(string s) => log?.Invoke(new(DateTimeOffset.UtcNow, source, step.Op, s));
        try
        {
            if (Autonomy != null)
                return await RunAutonomous(step, source, ct);
            Note("requested");
            await Gate(ct);
            if (source != Origin.Manual)
            {
                if (!allowed.Contains(step.Op) || step.When != null && !allowed.Contains("inspect"))
                    throw new DeniedException("Operation not granted.");
                var automatic = labHash != null && LabSafe(step);
                if (automatic)
                {
                    var current = await Phone.ReadVersion(App, true, ct);
                    if (!current.Sha256.Equals(labHash, StringComparison.OrdinalIgnoreCase))
                        throw new DeniedException("Lab APK changed.");
                }
                else if (confirm == null || !await confirm(source, step, ct))
                    throw new DeniedException("Local approval required or denied.");
                if (!automatic && step.Op is not ("open" or "wait"))
                    await Phone.VerifyUserApp(App, ct);
            }
            await Gate(ct);
            if (step.Op is "open" or "diagnose")
                await Phone.VerifyTransport(ct);
            Note("running");
            var result = await Perform(step, ct);
            await Gate(ct);
            Note(result.Skipped ? "skipped" : "completed");
            return result;
        }
        catch
        {
            if (Autonomy != null) EndAutonomy("stopped by scope or state check");
            else Note(ct.IsCancellationRequested ? "stopped" : "blocked / failed");
            throw;
        }
        finally { mutex.Release(); }
    }
    async Task<Outcome> Perform(Step s, CancellationToken ct)
    {
        if (s.When != null && Step.Find(await Phone.Inspect(App, ct), s.When) == null)
            return new("Condition not met", Skipped: true);
        if (s.Op == "wait")
        {
            await Task.Delay(s.Ms, ct);
            return new("Wait complete");
        }
        if (s.Op == "open")
        {
            await Phone.Open(App, ct);
            return new("Opened");
        }
        if (s.Op == "diagnose")
            return new("App diagnostics", Diagnostic: await Phone.Diagnostics(App, ct));
        await Phone.Check(App, ct);
        switch (s.Op)
        {
            case "inspect":
                return new("Untrusted Android UI data", await Phone.Inspect(App, ct));
            case "assert":
                if (!s.Matches(await Phone.Inspect(App, ct)))
                    throw new LinkException("Expected element or text absent.");
                return new(s.Value == null ? "Element found" : "Exact text verified");
            case "screenshot":
                return new("Untrusted Android screen", Image: await Phone.Screen(App, ct));
            case "close":
                await Phone.Shell(ct, "am", "force-stop", App);
                return new("Stopped app");
        }
        string[] command;
        switch (s.Op)
        {
            case "tap":
                if (s.Target != null)
                {
                    var el = Step.FindTap(await Phone.Inspect(App, ct), s.Target);
                    command = ["tap", el.X.ToString(), el.Y.ToString()];
                }
                else
                    command = ["tap", .. s.Points!.Select(x => x.ToString())];
                break;
            case "swipe":
                command = ["swipe", .. s.Points!.Select(x => x.ToString()), s.Ms.ToString()];
                break;
            case "text":
                var tree = await Phone.Inspect(App, ct);
                var field = tree.SingleOrDefault(e => e.Focused && e.Class.EndsWith("EditText", StringComparison.Ordinal));
                if (field == null || labHash != null && field.Label != "alias" || s.Target != null && Step.Find(tree, s.Target) != field)
                    throw new LinkException("Focus an approved non-password text field first.");
                command = ["text", s.Value!.Replace(" ", "%s")];
                break;
            case "back":
                command = ["keyevent", "KEYCODE_BACK"];
                break;
            default:
                throw new LinkException("Unknown operation.");
        }
        await Gate(ct);
        await Phone.Check(App, ct);
        await Phone.Shell(ct, ["input", .. command]);
        await Phone.Check(App, ct);
        return new("Input dispatched. Verify the resulting state.");
    }
    public async Task<TestReport> Run(Flow flow, string folder, CancellationToken ct = default)
    {
        var plan = Wire.Read<Flow>(Wire.Encode(flow)).Validate();
        if (plan.App != App)
            throw new LinkException("Workflow app does not match session.");
        Directory.CreateDirectory(folder);
        var reportPath = Path.Combine(folder, "report.json");
        if (File.Exists(reportPath) || Directory.EnumerateFiles(folder, "step-*").Any())
            throw new LinkException("Choose a fresh report directory.");
        var report = new TestReport(plan.Name, App, DateTimeOffset.UtcNow, []);
        foreach (var step in plan.Steps)
        {
            int number = report.Steps.Count + 1, tries = 0;
            var timer = Stopwatch.StartNew();
            string status = "failed", detail = "No result";
            string? file = null;
            while (tries++ <= step.Retries)
            {
                try
                {
                    var result = await Execute(step, Origin.Workflow, ct);
                    if (result.Image != null || result.Diagnostic != null)
                    {
                        file = $"step-{number:00}" + (result.Image != null ? ".png" : ".txt");
                        await File.WriteAllBytesAsync(Path.Combine(folder, file), result.Image ?? Encoding.UTF8.GetBytes(result.Diagnostic!), ct);
                    }
                    status = result.Skipped ? "skipped" : "passed";
                    detail = result.Message;
                    break;
                }
                catch (OperationCanceledException) { status = "stopped"; detail = "Cancelled or expired"; break; }
                catch (DeniedException denied) { status = "stopped"; detail = denied.Message; break; }
                catch (Exception ex)
                {
                    detail = ex is LinkException ? ex.Message : "Execution failed.";
                    if (tries > step.Retries || !Active)
                        break;
                    try { await Task.Delay(350, Token); }
                    catch (OperationCanceledException) { status = "stopped"; detail = "Cancelled or expired"; break; }
                }
            }
            report.Steps.Add(new(number, step.Op, status, tries, timer.ElapsedMilliseconds, detail, file));
            var update = Path.Combine(folder, $".report-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(update, Wire.Encode(report, true));
            File.Move(update, reportPath, true);
            if (status == "stopped" || status == "failed" && !step.ContinueOnError)
                break;
        }
        return report;
    }
}
