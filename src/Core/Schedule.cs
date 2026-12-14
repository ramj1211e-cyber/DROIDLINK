namespace DroidLink;

/// <summary>Lower bounds, relative to approval. Device operations and user approval take additional time.</summary>
public sealed record SchedulePreview(IReadOnlyList<TimeSpan> EarliestStarts, TimeSpan MinimumDuration);

public enum SchedulePhase { Waiting, Running, ReportSaved, InsufficientTime }

/// <summary>Counts only; no workflow contents, device identity or file paths.</summary>
public readonly record struct ScheduleProgress(SchedulePhase Phase, int Count, int ReportsWritten, TimeSpan Delay)
{
    public int Remaining => Count - ReportsWritten;
}

/// <summary>Finite, non-overlapping runs. A schedule cannot grant permissions or outlive the session.</summary>
public sealed record RunSchedule(int DelayMinutes = 0, int Count = 1, int GapSeconds = 0)
{
    public TimeSpan MinimumDuration()
    {
        if (DelayMinutes is < 0 or > 14 || Count is < 1 or > 10 ||
            GapSeconds is < 0 or > 300 || (Count > 1 && GapSeconds == 0) || (Count == 1 && GapSeconds != 0))
            throw new LinkException("Use 0–14 min delay, 1–10 runs and a gap of 1–300 s between repeats.");
        return TimeSpan.FromMinutes(DelayMinutes) + TimeSpan.FromSeconds(GapSeconds * (Count - 1));
    }

    public SchedulePreview Preview(Flow source)
    {
        var overhead = MinimumDuration();
        var wait = TimeSpan.FromMilliseconds(source.Validate().Steps
            .Where(s => s.Op == "wait" && s.When == null).Sum(s => s.Ms));
        var first = TimeSpan.FromMinutes(DelayMinutes);
        var interval = wait + TimeSpan.FromSeconds(GapSeconds);
        var starts = Enumerable.Range(0, Count).Select(i => first + interval * i).ToArray();
        return new(Array.AsReadOnly(starts), overhead + wait * Count);
    }

    public Task<IReadOnlyList<TestReport>> Run(Session session, Flow source, string folder,
        Action<int>? starting = null, CancellationToken cancel = default) =>
        RunWithProgress(session, source, folder, update =>
        {
            if (update.Phase == SchedulePhase.Running)
                starting?.Invoke(update.ReportsWritten + 1);
        }, cancel);

    public async Task<IReadOnlyList<TestReport>> RunWithProgress(Session session, Flow source, string folder,
        Action<ScheduleProgress> progress, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(session.Token, cancel);
        var ct = linked.Token;
        ct.ThrowIfCancellationRequested();
        var flow = Wire.Read<Flow>(Wire.Encode(source));
        var preview = Preview(flow);
        if (flow.App != session.App || preview.MinimumDuration >= session.Expires - DateTimeOffset.UtcNow)
            throw new LinkException("Check the session app, expiry and schedule.");

        List<TestReport> reports = [];
        void Update(SchedulePhase phase, TimeSpan delay = default) =>
            progress(new(phase, Count, reports.Count, delay));
        bool Fits(TimeSpan required)
        {
            ct.ThrowIfCancellationRequested();
            if (required < session.Expires - DateTimeOffset.UtcNow)
                return true;
            Update(SchedulePhase.InsufficientTime);
            return false;
        }
        for (int i = 0; i < Count; i++)
        {
            // Previous runs and approvals may have consumed the remaining session budget.
            var delay = i == 0 ? TimeSpan.FromMinutes(DelayMinutes) : TimeSpan.FromSeconds(GapSeconds);
            var remaining = preview.MinimumDuration - preview.EarliestStarts[i];
            if (!Fits(delay + remaining))
                break;
            if (delay > TimeSpan.Zero)
            {
                Update(SchedulePhase.Waiting, delay);
                await Task.Delay(delay, ct);
                if (!Fits(remaining))
                    break;
            }
            Update(SchedulePhase.Running);
            if (!Fits(remaining)) // A progress callback may also stop the job.
                break;
            var report = await session.Run(flow, Count == 1 ? folder : $"{folder}-{i + 1:00}", ct);
            reports.Add(report);
            Update(SchedulePhase.ReportSaved);
            if (!report.Passed)
                break;
        }
        return reports;
    }
}
