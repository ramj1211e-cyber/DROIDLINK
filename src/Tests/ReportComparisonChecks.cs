using DroidLink;

internal static class ReportComparisonChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        static TestReport Report(params string[] states) => new("Private workflow", "org.example.private",
            DateTimeOffset.UnixEpoch, states.Select((status, i) =>
                new TestStep(i + 1, "assert", status, 1, 150, "Private detail", null)).ToList());

        var baseline = Report("passed", "passed", "skipped", "failed");
        var candidate = Report("passed", "skipped", "failed", "passed");
        candidate.Steps[0] = candidate.Steps[0] with { ElapsedMs = 100, Attempts = 3 };
        candidate.Steps[1] = candidate.Steps[1] with { ElapsedMs = long.MaxValue };
        candidate.Steps[3] = candidate.Steps[3] with { Artifact = "step-04.txt" };
        var diff = ReportComparison.Between(baseline, candidate);
        check(diff.NewFailures == 1 && diff.Recoveries == 1 && diff.LostCoverage == 1 && !diff.Accepted,
            "summarize changes in a run that continued after failure");
        check(diff.Steps[0] is { Number: 1, BaselineAttempts: 1, CandidateAttempts: 3, ElapsedDeltaMs: -50 }
            && diff.Steps[1].ElapsedDeltaMs == long.MaxValue - 150, "preserve retries and signed duration changes");
        string json = Wire.Encode(diff);
        check(!json.Contains("Private") && !json.Contains("org.example") && !json.Contains("step-04")
            && !json.Contains("1970") && !json.Contains("detail"), "comparison has no raw metadata or artifacts");

        var complete = Report("passed", "passed", "passed");
        var shortRun = Report("passed", "stopped");
        var stopped = ReportComparison.Between(complete, shortRun);
        check(stopped is { BaselinePassed: true, CandidatePassed: false, NewFailures: 1, LostCoverage: 1, Accepted: false }
            && stopped.Steps[2] is { CandidateStatus: "notRun", CandidateMs: null, ElapsedDeltaMs: null, CandidateAttempts: null },
            "show an early stop without inventing measured times");
        var resumed = ReportComparison.Between(Report("failed"), complete);
        check(resumed.Accepted && resumed.Recoveries == 1 && resumed.Steps[1].Change == "newCoverage",
            "distinguish recovery from newly reached steps");
        var skipped = ReportComparison.Between(complete, Report("passed", "skipped", "passed"));
        check(skipped.CandidatePassed && !skipped.Accepted && skipped.LostCoverage == 1,
            "do not green-light newly skipped checks even if the run passed");
        var noCoverage = Report("skipped");
        check(!ReportComparison.Between(noCoverage, noCoverage).Accepted, "an all-skipped run is not a pass");
        check(ReportComparison.Between(complete, complete).Accepted, "unchanged passing comparison succeeds");
        check(ReportComparison.Between(Report("failed"), Report("stopped")) is { NewFailures: 0, Accepted: false },
            "an existing failure is not counted twice");
        reject(() => ReportComparison.Between(complete, complete with { App = "org.example.other" }), "reject different packages");
        reject(() => ReportComparison.Between(complete, complete with { Name = "Private Workflow" }), "reject different workflow names");
        var different = Report("passed", "passed", "passed");
        different.Steps[1] = different.Steps[1] with { Op = "tap" };
        reject(() => ReportComparison.Between(complete, different), "reject misaligned operations");
        reject(() => ReportComparison.Between(complete, Report("passed")), "reject ambiguous partial run");
        reject(() => ReportComparison.Between(Report("skipped"), complete), "reject ambiguous partial baseline");
        reject(() => ReportComparison.Between(complete, Report("stopped", "passed", "passed")), "reject steps after a stop");
        reject(() => ReportComparison.Between(complete, Report("notRun")), "notRun is output-only");
        reject(() => ReportComparison.Between(Report(), complete), "reject empty comparison input");
    }
}
