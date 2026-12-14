using DroidLink;

internal static class DeviceChecks
{
    public static async Task Run(string serial, string apk, string root)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(serial, @"^emulator-\d+$"))
            throw new InvalidOperationException("Use an isolated emulator.");
        var phone = await new Adb().Select(serial);
        var hash = await Phone.Digest(apk);
        void Pass(bool ok, string name)
        {
            if (!ok)
                throw new Exception("FAIL " + name);
            Console.WriteLine("PASS  " + name);
        }
        var version = await phone.Version(Phone.Demo);
        Pass(version.Sha256.Equals(hash, StringComparison.OrdinalIgnoreCase), "APK identity");
        using var s = new Session(phone, Phone.Demo, Step.Operations, TimeSpan.FromMinutes(8), trustedDemoSha256: hash);
        var token = s.Token;
        await s.Execute(new("open"), Origin.Agent);
        using var deny = new Session(phone, Phone.Demo, [], TimeSpan.FromSeconds(60));
        Pass((await Broker.Dispatch(deny, new("act", new("tap", "label:reset")), token)).Error != null, "missing grant");
        Pass((await Broker.Dispatch(s, new("act", new("tap", "label:crash")), token)).Error != null, "crash denied to lab agent");
        Pass((await Broker.Dispatch(s, new("act", new("inspect", When: "label:alias")), token)).Error != null, "reject workflow fields on agent pipe");
        Pass((await Broker.Dispatch(s, new("install", new("open")), token, _ => Task.FromResult(new Outcome("unexpected")))).Error != null,
            "reject extra installation parameters");
        var asked = 0;
        using var rejected = new Session(phone, Phone.Demo, Step.Operations, TimeSpan.FromMinutes(1),
            (_, _, _) => { asked++; return Task.FromResult(false); });
        var negative = new Flow(1, "Denied first step", Phone.Demo, [
            new("inspect", Retries: 3, ContinueOnError: true), new("open")
        ]);
        var refusal = await new RunSchedule(0, 3, 1).Run(rejected, negative, Path.Combine(root, "refusal"), cancel: token);
        var deniedRun = refusal.Single();
        Pass(!deniedRun.Passed && asked == 1 && deniedRun.Steps is [{ Status: "stopped", Attempts: 1 }],
            "operator denial overrides retries and continueOnError");
        var oneStep = new Flow(1, "Read alias", Phone.Demo, [new("assert", "label:alias")]);
        var two = await new RunSchedule(0, 2, 1).Run(s, oneStep, Path.Combine(root, "series"), cancel: token);
        Pass(two.Count == 2 && two.All(r => r.Passed) && two[1].Started > two[0].Started.AddSeconds(1)
            && TestReport.Load(Path.Combine(root, "series-02", "report.json")).Passed, "two scheduled runs, separate reports");
        using var earlyStop = new CancellationTokenSource();
        var delayed = new RunSchedule(1).Run(s, oneStep, Path.Combine(root, "cancelled-series"), cancel: earlyStop.Token);
        earlyStop.Cancel();
        try
        {
            await delayed;
            throw new Exception("Delayed run was not cancelled.");
        }
        catch (OperationCanceledException) { Pass(!Directory.Exists(Path.Combine(root, "cancelled-series")), "cancel before scheduled start"); }
        using var wrong = new Session(phone, Phone.Demo, Step.Operations, TimeSpan.FromSeconds(60), trustedDemoSha256: new string('A', 64));
        Pass((await Broker.Dispatch(wrong, new("act", new("inspect")), token)).Error != null, "APK mismatch");
        using var stopped = new Session(phone, Phone.Demo, Step.Operations, TimeSpan.FromMinutes(1));
        var pending = stopped.Execute(new("wait", Ms: 30000), Origin.Manual);
        stopped.Stop();
        try
        {
            await pending;
            throw new Exception("stop failed");
        }
        catch (OperationCanceledException) { Pass(!stopped.Active, "cancel in-flight wait"); }
        using var expiry = new Session(phone, Phone.Demo, Step.Operations, TimeSpan.FromMilliseconds(50));
        await Task.Delay(150);
        Pass(!expiry.Active, "lease timeout");
        using var mobile = new Session(phone, Phone.Demo, Step.Operations, TimeSpan.FromMinutes(1), mobile: _ => Task.FromResult(false));
        Pass((await Broker.Dispatch(mobile, new("act", new("inspect")), token)).Error != null && !mobile.Active, "mobile revocation");
        using var ipc = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var abandoned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Reply> Handler(Request request, CancellationToken ct)
        {
            if (request.Step?.Op != "wait")
                return await Broker.Dispatch(s, request, ct);
            entered.SetResult();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
            catch (OperationCanceledException) { abandoned.SetResult(); }
            return new(Error: "Stopped");
        }
        var listener = Broker.Listen(Handler, ipc.Token);
        if (listener.IsFaulted)
            await listener;
        var reply = await Broker.Ask(new("act", new("inspect")), token);
        Pass(reply.Result?.Nodes?.Any(e => e.Label == "alias") == true, "named pipe to real hierarchy");
        using var disconnect = new CancellationTokenSource();
        var longRequest = Broker.Ask(new("act", new("wait", Ms: 30000)), disconnect.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(6));
        disconnect.Cancel();
        try
        {
            await longRequest;
        }
        catch (OperationCanceledException) { }
        await abandoned.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Pass((await Broker.Ask(new("apps"), token)).Result != null, "abandoned pipe request stopped, broker recovered");
        ipc.Cancel();
        try
        {
            await listener;
        }
        catch (OperationCanceledException) { }
        Directory.CreateDirectory(root);
        var first = await s.Execute(new("screenshot"), Origin.Manual);
        await File.WriteAllBytesAsync(Path.Combine(root, "before.png"), first.Image!);
        var expected = new Flow(1, "Intentional missing element", Phone.Demo, [
            new("assert","text:Absent",When:"label:Absent"),
            new("assert","text:Absent",Retries:1,ContinueOnError:true),
            new("assert","label:alias")
        ]);
        var report = await s.Run(expected, root);
        Pass(!report.Passed && report.Steps.Count == 3 && report.Steps[0].Status == "skipped" && report.Steps[1].Attempts == 2 && report.Steps[2].Status == "passed", "failure, retry, conditional, continue and report");
        var diag = await phone.Diagnostics(Phone.Demo, token);
        Pass(diag.Contains("TOTAL"), "memory diagnostics");
        await s.Execute(new("swipe", Points: [350, 850, 350, 400], Ms: 300), Origin.Manual);
        try
        {
            await s.Execute(new("tap", "label:crash"), Origin.Manual);
        }
        catch (LinkException) { }
        await Task.Delay(2200);
        var logs = await phone.Diagnostics(Phone.Demo, token);
        await File.WriteAllTextAsync(Path.Combine(root, "crash.txt"), logs);
        Pass(logs.Contains("Lab failure requested"), "real crash in isolated fixture");
        await s.Execute(new("open"), Origin.Manual);
        await s.Execute(new("close"), Origin.Manual);
        try
        {
            await s.Execute(new("inspect"), Origin.Agent);
            throw new Exception("wrong app allowed");
        }
        catch (LinkException) { Pass(true, "foreground changed"); }
        await s.Execute(new("open"), Origin.Manual);
        if (!hash.Equals(AutonomyGrant.RegistrationHash, StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("SKIP  pinned Autonomy checks require the release APK");
            return;
        }
        Session Limited(int count = 4, int seconds = 120)
        {
            var grant = new AutonomyGrant(Phone.Demo, hash, 2, count, true, true, true);
            return new Session(phone, Phone.Demo, grant.Operations, TimeSpan.FromSeconds(seconds), autonomy: grant);
        }
        using var limit = Limited(1);
        await limit.CheckAutonomy(token);
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Broker.Dispatch(limit, new("act", new("inspect")), token)));
        Pass(limit.Used == 1 && !limit.Active && responses.Count(r => r.Result?.Nodes?.Count == 4) == 1
            && responses.Single(r => r.Result != null).Result!.Nodes!.All(n => n.X == 0 && n.Y == 0),
            "concurrent calls respect action budget and filtered output");
        foreach (Request request in new Request[] {
            new("install"), new("act", new("tap", Points: [4, 4])), new("act", new("diagnose")),
            new("act", new("text", Value: "Unapproved")), new("act", new("tap", "label:crash")) })
        {
            using var guard = Limited();
            Pass((await Broker.Dispatch(guard, request, token)).Error != null && !guard.Active
                && (await Broker.Dispatch(guard, new("act", new("inspect")), token)).Error != null,
                "Autonomy revokes after " + (request.Step?.Op ?? request.Tool));
        }
        using var expires = Limited(seconds: 1);
        await Task.Delay(1200);
        Pass(!expires.Active && (await Broker.Dispatch(expires, new("devices"), token)).Error != null, "Autonomy expires");
        using var context = Limited();
        await context.Execute(new("inspect"), Origin.Agent);
        await s.Execute(new("close"), Origin.Manual);
        try { await context.CheckAutonomy(token); }
        catch (LinkException) { }
        Pass(!context.Active, "idle monitor revokes when the test app closes");
        await s.Execute(new("open"), Origin.Manual);
    }
}
