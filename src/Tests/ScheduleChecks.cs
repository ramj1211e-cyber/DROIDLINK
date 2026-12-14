using DroidLink;

internal static class ScheduleChecks
{
    // These sessions contain no phone or ADB client: wait is the only permitted operation.
    static Session WaitOnly(Approval approve, int seconds = 600) =>
        new(null!, Phone.Demo, ["wait"], TimeSpan.FromSeconds(seconds), approve);

    public static async Task Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var flow = new Flow(1, "Local timing", Phone.Demo, [new("wait", Ms: 1)]);
        var plan = flow with { Steps = [new("wait", Ms: 2500), new("wait", Ms: 30000, When: "label:optional")] };
        var preview = new RunSchedule(2, 3, 5).Preview(plan);
        check(preview.EarliestStarts.SequenceEqual(new[] { 120, 127.5, 135 }.Select(TimeSpan.FromSeconds)),
            "series preview offsets include delay, mandatory waits and gaps");
        check(preview.MinimumDuration == TimeSpan.FromSeconds(137.5), "series preview excludes skipped waits and trailing gap");
        check(new RunSchedule().Preview(flow).MinimumDuration == TimeSpan.FromMilliseconds(1), "single run preview keeps milliseconds");
        reject(() => new RunSchedule(0, 0).Preview(flow), "invalid preview count");
        reject(() => new RunSchedule().Preview(flow with { Steps = [] }), "invalid preview workflow");

        var root = Directory.CreateTempSubdirectory("droidlink-schedule-");
        string Output(string name) => Path.Combine(root.FullName, name);
        try
        {
            async Task Cancelled(Task<IReadOnlyList<TestReport>> task, string label)
            {
                try { await task; }
                catch (OperationCanceledException) { check(true, label); return; }
                throw new Exception("Expected cancellation: " + label);
            }
            int approvals = 0;
            Task<bool> Approve(Origin origin, Step step, CancellationToken token)
            {
                approvals++;
                return Task.FromResult(origin == Origin.Workflow && step.Op == "wait" && !token.IsCancellationRequested);
            }
            using var budget = WaitOnly(Approve, 60);
            var pair = new RunSchedule(0, 2, 1);
            try
            {
                await pair.Run(budget, flow with { Steps = [new("wait", Ms: 30000)] }, Output("impossible"));
                throw new Exception("Accepted a series that needs at least 61 seconds in a 60-second grant.");
            }
            catch (LinkException)
            {
                check(!root.EnumerateDirectories().Any() && approvals == 0, "reject impossible session budget before any run");
            }

            using var session = WaitOnly(Approve);
            using var early = new CancellationTokenSource();
            var job = new RunSchedule(1).RunWithProgress(session, flow, Output("delayed"), p =>
            {
                if (p.Phase == SchedulePhase.Waiting && p.Remaining == 1)
                    early.Cancel();
            }, early.Token);
            await Cancelled(job, "cancel before initial delay");
            check(!Directory.Exists(Output("delayed")) && session.Active, "cancelled delay preserves grant and creates no report");
            using var before = new CancellationTokenSource();
            await Cancelled(pair.Run(session, flow, Output("prevented"), _ => before.Cancel(), before.Token),
                "cancellation in legacy starting callback blocks dispatch");
            check(!Directory.Exists(Output("prevented-01")) && approvals == 0, "no report or approval after cancellation");

            using var gap = new CancellationTokenSource();
            var partial = pair.RunWithProgress(session, flow, Output("gap"), p =>
            {
                if (p.Phase == SchedulePhase.Waiting && p.Remaining == 1)
                    gap.Cancel();
            }, gap.Token);
            await Cancelled(partial, "cancel between two runs");
            check(approvals == 1 && session.Active && TestReport.Load(Path.Combine(Output("gap-01"), "report.json")).Passed
                && !Directory.Exists(Output("gap-02")), "preserve only the finished report on gap cancellation");

            List<ScheduleProgress> events = [];
            var completed = await pair.RunWithProgress(session, flow, Output("complete"), events.Add);
            check(completed.Count == 2 && completed.All(r => r.Passed) && approvals == 3, "all repeated steps still need approval");
            check(events.Select(p => p.Phase).SequenceEqual([SchedulePhase.Running, SchedulePhase.ReportSaved,
                SchedulePhase.Waiting, SchedulePhase.Running, SchedulePhase.ReportSaved])
                && events.Select(p => p.Remaining).SequenceEqual([2, 1, 1, 1, 0])
                && events[2].Delay == TimeSpan.FromSeconds(1), "series progress covers runs, saved reports, gaps and counts");
            using var denied = WaitOnly((_, _, _) => Task.FromResult(false));
            var failed = await pair.RunWithProgress(denied, flow, Output("denied"), _ => { });
            check(failed is [{ Steps: [{ Status: "stopped" }] }] && !Directory.Exists(Output("denied-02")),
                "denial stops the whole series without creating a later report");
            using var revoked = WaitOnly(Approve);
            await Cancelled(pair.RunWithProgress(revoked, flow, Output("expired"), p =>
            {
                if (p.Phase == SchedulePhase.ReportSaved)
                    revoked.Stop();
            }), "revoked grant cancels further scheduling");
            check(!Directory.Exists(Output("expired-02")) && approvals == 4, "no dispatch after revocation");
        }
        finally
        {
            foreach (var run in root.EnumerateDirectories())
            {
                File.Delete(Path.Combine(run.FullName, "report.json"));
                run.Delete();
            }
            root.Delete();
        }
    }
}
