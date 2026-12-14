using DroidLink;

internal static class ReportMatrixChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        static TestReport RunAt(int instant, params string[] statuses) =>
            new("Private flow", "org.example.private", DateTimeOffset.UnixEpoch.AddSeconds(instant),
                statuses.Select((status, i) => new TestStep(i + 1, "assert", status, 1, 150, "Private detail", null)).ToList());

        var a = RunAt(1, "passed", "passed", "passed");
        var b = RunAt(2, "passed", "passed", "passed");
        var c = RunAt(3, "passed", "failed");
        var d = RunAt(4, "passed", "skipped", "passed");
        var mixed = ReportMatrix.Compare(("fixture-z", a), ("fixture-d", d), ("fixture-b", b), ("fixture-c", c));
        check(mixed is { Baseline: "fixture-z", Accepted: false, Rejected: 2 } &&
            mixed.Candidates is [
                { Fixture: "fixture-b", Comparison.Accepted: true },
                { Fixture: "fixture-c", Comparison.NewFailures: 1, Comparison.LostCoverage: 1 },
                { Fixture: "fixture-d", Comparison.CandidatePassed: true, Comparison.Accepted: false }],
            "matrix keeps the selected baseline, sorts fixtures and counts rejected comparisons");
        var reordered = ReportMatrix.Compare(("fixture-z", a), ("fixture-b", b), ("fixture-c", c), ("fixture-d", d));
        check(Wire.Encode(mixed) == Wire.Encode(reordered), "matrix order independent of candidate input order");
        check(Wire.Encode(mixed.Candidates[1].Comparison) == Wire.Encode(ReportComparison.Between(a, c)),
            "matrix reuses the pair comparison contract");
        var recovery = ReportMatrix.Compare(("fixture-c", c), ("fixture-b", b), ("fixture-a", a));
        check(recovery.Accepted && recovery.Candidates.All(row => row.Comparison.Recoveries == 1),
            "all candidates recovered from an early failure");
        var synchronized = RunAt(1, "passed", "passed", "passed");
        synchronized.Steps[1] = synchronized.Steps[1] with { ElapsedMs = 151 };
        check(ReportMatrix.Compare(("fixture-a", a), ("fixture-b", synchronized)).Accepted,
            "synchronized fixtures can have distinct measurements");

        reject(() => ReportMatrix.Compare(), "matrix needs a baseline");
        reject(() => ReportMatrix.Compare(("fixture-a", a)), "matrix needs a candidate");
        reject(() => ReportMatrix.Compare(("fixture-a", a), ("fixture-a", b)), "reject duplicate fixture label");
        reject(() => ReportMatrix.Compare(("fixture-a", a), ("fixture-b", null!)), "reject missing fixture");
        foreach (var label in new[] { "", "private", "Fixture-a", "fixture-A", "fixture-0", "fixture-a\n", "fixture-\u0430" })
            reject(() => ReportMatrix.Compare(("fixture-z", a), (label, b)), "reject non-anonymous fixture label");
        reject(() => ReportMatrix.Compare(("fixture-a", a), ("fixture-b", a)), "reject same run twice");
        var copy = RunAt(2, "passed", "passed", "passed") with { Started = b.Started.ToOffset(TimeSpan.FromHours(1)) };
        copy.Steps[0] = copy.Steps[0] with { Detail = "Other detail", Artifact = "step-01.txt" };
        reject(() => ReportMatrix.Compare(("fixture-a", a), ("fixture-b", b), ("fixture-c", copy)),
            "different free text, artifacts or timezone do not establish another run");

        // Each candidate matches the short baseline on its own. Together they disagree.
        var divergent = RunAt(5, "passed", "passed", "passed");
        divergent.Steps[2] = divergent.Steps[2] with { Op = "tap" };
        reject(() => ReportMatrix.Compare(("fixture-c", c), ("fixture-a", a), ("fixture-e", divergent)),
            "detect different operations beyond the end of a failed baseline");
        var truncated = RunAt(6, "passed", "passed");
        reject(() => ReportMatrix.Compare(("fixture-c", c), ("fixture-a", a), ("fixture-f", truncated)),
            "reject a shorter success hidden by an equally short failed baseline");
    }
}
