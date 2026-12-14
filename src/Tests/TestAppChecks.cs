using DroidLink;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

internal static class TestAppChecks
{
    const string App = "org.example.counter.droidlinktest";
    const string Start = "label:droidlink.test.state.empty";
    const string Increment = "label:droidlink.test.action.increment";
    const string Added = "label:droidlink.test.state.added";
    const string Reset = "label:droidlink.test.action.reset";
    const string Cleared = "label:droidlink.test.state.cleared";

    public static async Task Run(Action<bool, string> check, Action<Action, string> reject)
    {
        const string valid = """{"version":1,"app":"org.example.counter.droidlinktest","states":["empty","added","cleared"],"actions":["increment","reset"]}""";
        string path = Path.Combine(Path.GetTempPath(), $"droidlink-{Guid.NewGuid():N}.apk");
        async Task<TestAppPlan> Read(string payload, bool duplicate = false, bool wrongHash = false, string app = App)
        {
            using (var file = File.Create(path))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                for (int i = 0; i < (duplicate ? 2 : 1); i++)
                {
                    using var writer = new StreamWriter(zip.CreateEntry("assets/droidlink-test-v1.json").Open(), new UTF8Encoding(false));
                    writer.Write(payload);
                }
            }
            return await TestAppPlan.Read(path, app, wrongHash ? new string('A', 64) : await Phone.Digest(path));
        }
        try
        {
            var plan = await Read(valid);
            await ClientConsentChecks.Run(plan, check);
            Step[] expected = [new("assert", Start), new("tap", Increment), new("assert", Added), new("tap", Reset), new("assert", Cleared)];
            check(plan.Steps.SequenceEqual(expected), "developer QA: exact ordered plan from a hash-checked APK");
            using var agentSteps = JsonDocument.Parse(Wire.Encode(plan.AgentSteps));
            var calls = agentSteps.RootElement.EnumerateArray().ToArray();
            check(calls.All(c => c.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "op", "target" }))
                && calls.Select(c => Wire.Read<Step>(c.GetRawText())).SequenceEqual(expected),
                "developer QA: advertised MCP act arguments contain only op and target and replay exactly");
            for (int i = 0; i < expected.Length; i++) plan.Authorize(expected[i], i);
            foreach (var (bad, label) in new (Step, string)[] {
                (new("inspect"), "no raw inspection"), (new("tap", Increment), "no skipped assertion"),
                (new("assert", Start, "secret"), "no text probe"), (new("assert", Start, Retries: 1), "no retries"),
                (new("text", Value: "hello"), "no text input"), (new("tap", Points: [1, 1]), "no coordinates"),
                (new("open"), "no arbitrary launch"), (new("swipe", Points: [1, 1, 2, 2], Ms: 100), "no swipe"),
                (new("screenshot"), "no raw screenshots"), (new("assert", Start, ContinueOnError: true), "no continue on failure")
            }) reject(() => plan.Authorize(bad, 0), "developer QA: " + label);
            reject(() => plan.Authorize(expected[1], 3), "developer QA: cannot repeat an earlier step");
            reject(() => plan.Authorize(expected[0], expected.Length), "developer QA: no second run");
            var state = new Element("", Start[6..], "local only", "android.widget.TextView", false, false, 1, 1, 0, 0, 2, 2);
            var button = state with { Label = Increment[6..], Class = "android.widget.Button", Clickable = true };
            plan.CheckView([state, button], 0);
            plan.CheckView([state with { Label = Added[6..] }, button with { Label = Reset[6..] }], 2);
            plan.CheckView([state with { Label = Cleared[6..] }], 4);
            check(true, "developer QA: explicit state before, between and after app-owned actions");
            reject(() => plan.CheckView([state, button], 2), "developer QA: stale state after action");
            reject(() => plan.CheckView([state, button, button], 0), "developer QA: ambiguous button");
            reject(() => plan.CheckView([state, button, state with { Label = Added[6..] }], 0), "developer QA: conflicting states");
            reject(() => plan.CheckView([state, button, button with { Label = "unexpected" }], 0), "developer QA: unapproved control");
            reject(() => plan.CheckView([state, button, state with { Class = "android.widget.EditText" }], 0), "developer QA: unexpected input");
            foreach (var (payload, label) in new[] {
                (valid.Replace("increment", "x;bad"), "unsafe action token"),
                (valid.Replace("empty", "added"), "repeated state"),
                (valid.Replace("\"reset\"", "null"), "null action"),
                (valid.Replace(",\"reset\"", ""), "unbalanced steps"),
                (valid.Replace("\"version\":1", "\"version\":1,\"version\":1"), "duplicate JSON key"),
                (valid.Replace("\"version\":1", "\"version\":2"), "unknown schema"),
                (valid.Replace("\"version\":1", "\"version\":1,\"secret\":true"), "unknown field"),
                (valid + new string(' ', 4096), "asset size limit"),
                (valid.Replace("[\"increment\",\"reset\"]", "[\"a\",\"b\",\"c\",\"d\",\"e\",\"f\",\"g\"]")
                    .Replace("[\"empty\",\"added\",\"cleared\"]", "[\"a\",\"b\",\"c\",\"d\",\"e\",\"f\",\"g\",\"h\"]"), "action limit")
            }) await ExpectDenied(() => Read(payload), label);
            await ExpectDenied(() => Read(valid, duplicate: true), "duplicate APK asset");
            await ExpectDenied(() => Read(valid, wrongHash: true), "local file hash mismatch");
            await ExpectDenied(() => Read(valid, app: "org.other.droidlinktest"), "wrong package");
            await ExpectDenied(() => Read(valid.Replace(App, "org.example.counter"), app: "org.example.counter"), "production package");

            async Task ExpectDenied(Func<Task<TestAppPlan>> action, string label)
            {
                try { await action(); }
                catch (Exception e) when (e is LinkException or JsonException)
                {
                    check(true, "developer QA: " + label);
                    return;
                }
                throw new Exception("Test contract unexpectedly accepted: " + label);
            }
        }
        finally { File.Delete(path); }
    }

    /// <summary>A separate opt-in check for the bundled offline Counter fixture, not a general automation tool.</summary>
    public static async Task Emulator(string serial, string apk, Action<bool, string> check)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(serial, @"\Aemulator-[0-9]{4,5}\z"))
            throw new DeniedException("Use a disposable emulator.");
        var phone = await new Adb().Select(serial);
        var plan = await TestAppPlan.Read(Path.GetFullPath(apk), App, await Phone.Digest(apk));
        Step[] expected = [new("assert", Start), new("tap", Increment), new("assert", Added), new("tap", Reset), new("assert", Cleared)];
        if (!plan.Steps.SequenceEqual(expected)) throw new DeniedException("Use the bundled offline Counter test.");
        await using var host = new ClientConsentChecks.IsolatedBroker();
        using var link = host.Server.CreateClient();
        var client = host.Select((await link.Ask(new("devices"), CancellationToken.None)).Error!);
        Task<AutonomyGrant> Prepare() => AutonomyGrant.PrepareTestApp(phone, plan, 5, 20, client);
        Task<Reply> Ask(Session target, Request request)
        {
            host.Current = target;
            return link.Ask(request, CancellationToken.None);
        }
        Session Bind(AutonomyGrant grant, Func<CancellationToken, Task<bool>>? mobile = null) =>
            new(phone, App, grant.Operations, TimeSpan.FromMinutes(5), autonomy: grant, mobile: mobile);
        var initial = await Prepare();
        using var session = Bind(initial);
        await session.CheckAutonomy();
        var scope = await Ask(session, new("devices"));
        check(scope.Result?.Message.Contains("\"steps\":") == true && initial.Maximum == expected.Length,
            "QA emulator: exposes reviewed sequence and clamps budget to plan length");
        try { using var replayed = Bind(initial); throw new Exception("Reused grant"); }
        catch (DeniedException) { check(true, "QA emulator: grant bound to a single session"); }
        var other = await new Adb().Select(serial);
        var bound = await Prepare();
        try
        {
            using var changed = new Session(other, App, bound.Operations, TimeSpan.FromMinutes(1), autonomy: bound);
            throw new Exception("Target substitution");
        }
        catch (DeniedException) { check(true, "QA emulator: cannot substitute another target object"); }
        using var expired = new Session(phone, App, bound.Operations, TimeSpan.FromMilliseconds(10), autonomy: bound);
        await Task.Delay(150);
        check(!expired.Active && (await Ask(expired, new("devices"))).Error != null,
            "QA emulator: expires without agent input");
        using var denied = Bind(await Prepare());
        var reply = await Ask(denied, new("act", expected[1]));
        check(reply.Error != null && !denied.Active && denied.Used == 0, "QA emulator: out-of-order action revokes without dispatch");
        using var noInstall = Bind(await Prepare());
        check((await Ask(noInstall, new("install"))).Error != null && !noInstall.Active,
            "QA emulator: installation request revokes the grant");
        using var veto = Bind(await Prepare(), _ => Task.FromResult(false));
        var stopped = await Ask(veto, new("act", expected[0]));
        check(stopped.Error != null && !veto.Active, "QA emulator: mobile veto revokes the grant");
        foreach (var step in expected)
        {
            var result = await Ask(session, new("act", step));
            if (result.Error != null) throw new Exception($"QA step {session.Used}: {result.Error}");
            check(result.Result is { Nodes: null, Image: null, Diagnostic: null } &&
                result.Result.Message is "Approved test step passed." or "Approved test plan completed.",
                $"QA emulator: step {session.Used} completed without raw data");
        }
        check(!session.Active && session.Used == expected.Length &&
            (await Ask(session, new("act", expected[0]))).Error != null,
            "QA emulator: automatic revocation after final assertion");
        using var stale = Bind(await Prepare());
        try { await stale.CheckAutonomy(); throw new Exception("Accepted stale final state"); }
        catch (DeniedException) { check(!stale.Active, "QA emulator: stale final state cannot start another run"); }
    }
}
