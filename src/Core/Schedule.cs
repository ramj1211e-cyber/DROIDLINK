namespace DroidLink;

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

    public async Task<IReadOnlyList<TestReport>> Run(Session session, Flow source, string folder,
        Action<int>? starting = null, CancellationToken cancel = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(session.Token, cancel);
        var ct = linked.Token;
        ct.ThrowIfCancellationRequested();
        var flow = Wire.Read<Flow>(Wire.Encode(source)).Validate();
        if (flow.App != session.App || DateTimeOffset.UtcNow + MinimumDuration() >= session.Expires)
            throw new LinkException("Check the session app, expiry and schedule.");
        await Task.Delay(TimeSpan.FromMinutes(DelayMinutes), ct);
        List<TestReport> reports = [];
        for (int i = 1; i <= Count; i++)
        {
            if (i > 1)
                await Task.Delay(TimeSpan.FromSeconds(GapSeconds), ct);
            ct.ThrowIfCancellationRequested();
            starting?.Invoke(i);
            var report = await session.Run(flow, Count == 1 ? folder : $"{folder}-{i:00}", ct);
            reports.Add(report);
            if (!report.Passed)
                break;
        }
        return reports;
    }
}
