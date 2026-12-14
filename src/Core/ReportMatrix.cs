namespace DroidLink;

/// <summary>Compare one baseline with independently labelled, offline reports.</summary>
public sealed class ReportMatrix
{
    public const int MaxReports = 16;
    public sealed record Entry(string Fixture, ReportComparison Comparison);

    public int Version => 1;
    public string Baseline { get; }
    public IReadOnlyList<Entry> Candidates { get; }
    public int Rejected => Candidates.Count(c => !c.Comparison.Accepted);
    public bool Accepted => Rejected == 0;

    ReportMatrix(string baseline, Entry[] candidates)
    {
        Baseline = baseline;
        Candidates = Array.AsReadOnly(candidates);
    }

    // Only opaque aliases can reach the output. Reject free text before opening files.
    public static void ValidateLabels(IEnumerable<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var label in labels)
            if (label is not { Length: 9 } || !label.StartsWith("fixture-", StringComparison.Ordinal)
                || label[^1] is < 'a' or > 'z' || !used.Add(label))
                throw new LinkException("Use each anonymous label at most once: fixture-a through fixture-z.");
        if (used.Count is < 2 or > MaxReports)
            throw new LinkException($"Choose 2-{MaxReports} labelled reports, baseline first.");
    }

    // Check the run instant and measurements, not filenames, free text or artifacts.
    // Two synchronized fixtures may have the same timestamp but different results.
    static bool Indistinguishable(TestReport a, TestReport b) =>
        a.Started == b.Started && a.Steps.Count == b.Steps.Count &&
        a.Steps.Zip(b.Steps).All(pair =>
            (pair.First.Op, pair.First.Status, pair.First.Attempts, pair.First.ElapsedMs) ==
            (pair.Second.Op, pair.Second.Status, pair.Second.Attempts, pair.Second.ElapsedMs));

    public static ReportMatrix Compare(params (string Fixture, TestReport Report)[] reports)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ValidateLabels(reports.Select(r => r.Fixture));
        if (reports.Any(r => r.Report == null))
            throw new LinkException("Missing fixture report.");
        var baseline = reports[0];
        var candidates = reports.Skip(1).OrderBy(r => r.Fixture, StringComparer.Ordinal).ToArray();
        var entries = candidates.Select(r =>
            new Entry(r.Fixture, ReportComparison.Between(baseline.Report, r.Report))).ToArray();

        // A failed baseline can end before two candidates diverge. All shorter
        // reports must also be valid prefixes of the longest operation sequence.
        var longest = candidates.MaxBy(r => r.Report.Steps.Count).Report;
        if (longest.Steps.Count > baseline.Report.Steps.Count)
            foreach (var candidate in candidates)
                if (!ReferenceEquals(candidate.Report, longest))
                    _ = ReportComparison.Between(longest, candidate.Report);

        for (int i = 1; i < reports.Length; i++)
            for (int j = 0; j < i; j++)
                if (Indistinguishable(reports[i].Report, reports[j].Report))
                    throw new LinkException("Indistinguishable runs. Choose separate reports, not copies.");

        return new(baseline.Fixture, entries);
    }
}
