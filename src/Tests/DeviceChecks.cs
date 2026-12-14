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
        var listener = Broker.Listen((r, c) => Broker.Dispatch(s, r, c), ipc.Token);
        if (listener.IsFaulted)
            await listener;
        var reply = await Broker.Ask(new("act", new("inspect")), token);
        Pass(reply.Result?.Nodes?.Any(e => e.Label == "alias") == true, "named pipe to real hierarchy");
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
    }
}
