namespace DroidLink;

/// <summary>A bounded, identifier-free projection, never a copy of the input report.</summary>
public sealed record StepComparison(int Number, string Op, string BaselineStatus, string CandidateStatus,
    int? BaselineAttempts, int? CandidateAttempts, long? BaselineMs, long? CandidateMs)
{
    public long? ElapsedDeltaMs => CandidateMs - BaselineMs;
    public string Change => (BaselineStatus, CandidateStatus) switch
    {
        var (a, b) when a == b => "unchanged",
        ("failed" or "stopped", "passed") => "recovered",
        ("failed" or "stopped", "failed" or "stopped") => "changed",
        (_, "failed" or "stopped") => "newFailure",
        ("passed" or "failed" or "stopped", "skipped" or "notRun") => "lostCoverage",
        ("skipped" or "notRun", "passed") => "newCoverage",
        _ => "changed"
    };
}

public sealed record ReportComparison(bool BaselinePassed, bool CandidatePassed, IReadOnlyList<StepComparison> Steps)
{
    public int Version => 1;
    public int NewFailures => Steps.Count(s => s.Change == "newFailure");
    public int Recoveries => Steps.Count(s => s.Change == "recovered");
    public int LostCoverage => Steps.Count(s => s.Change == "lostCoverage");
    public bool Accepted => CandidatePassed && LostCoverage == 0;

    // Reports do not include a workflow fingerprint. Compare the shared operation prefix
    // only; a shorter run can be explained by a final failure or stop, not by success.
    public static ReportComparison Between(TestReport baseline, TestReport candidate)
    {
        baseline.Validate();
        candidate.Validate();
        var a = baseline.Steps;
        var b = candidate.Steps;
        if (baseline.App != candidate.App || baseline.Name != candidate.Name)
            throw new LinkException("Choose reports for the same package and workflow name.");
        if (a.Take(a.Count - 1).Concat(b.Take(b.Count - 1)).Any(s => s.Status == "stopped"))
            throw new LinkException("A stopped step must be the last step.");
        if (a.Count != b.Count && (a.Count < b.Count ? a : b)[^1].Status is not ("failed" or "stopped"))
            throw new LinkException("Different report lengths without an early failure or stop.");

        var rows = new StepComparison[Math.Max(a.Count, b.Count)];
        for (int i = 0; i < rows.Length; i++)
        {
            var before = a.ElementAtOrDefault(i);
            var after = b.ElementAtOrDefault(i);
            if (before != null && after != null && before.Op != after.Op)
                throw new LinkException($"Different operations at step {i + 1}.");
            rows[i] = new(i + 1, (before ?? after!).Op, before?.Status ?? "notRun", after?.Status ?? "notRun",
                before?.Attempts, after?.Attempts, before?.ElapsedMs, after?.ElapsedMs);
        }
        return new(baseline.Passed, candidate.Passed, Array.AsReadOnly(rows));
    }
}
