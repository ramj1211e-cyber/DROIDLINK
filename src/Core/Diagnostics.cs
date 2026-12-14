using System.Text.RegularExpressions;

namespace DroidLink;

public sealed partial class Phone
{
    /// <summary>Only inspect the selected package's UID. Never fall back to a device-wide log.</summary>
    public async Task<string> Diagnostics(string app, CancellationToken ct)
    {
        if (!ValidApp(app))
            throw new LinkException("Invalid package.");
        var uid = Regex.Match(await Shell(ct, "pm", "list", "packages", "-U", "--user", "current", app),
            @"(?m)^package:" + Regex.Escape(app) + @" uid:(\d+)\s*$").Groups[1].Value;
        if (!int.TryParse(uid, out var id) || id % 100000 < 10000)
            throw new LinkException("Cannot isolate logs.");
        var same = await Shell(ct, "pm", "list", "packages", "--user", "current", "--uid", uid);
        if (same != "package:" + app + " uid:" + uid && same != "package:" + app)
            throw new LinkException("Shared or unknown UID. Diagnostics blocked.");
        var version = await Version(app, ct);
        var cpu = string.Join('\n', (await Shell(ct, "dumpsys", "cpuinfo")).Split('\n')
            .Where(s => Regex.IsMatch(s, @"/" + Regex.Escape(app) + @"[:\s]")).Take(5));
        var ram = string.Join('\n', (await Shell(ct, "dumpsys", "meminfo", app)).Split('\n').Where(s => s.Contains("TOTAL")).Take(6));
        var candidates = new List<string>();
        try
        {
            candidates.Add((await Shell(ct, "pidof", app)).Trim());
        }
        catch (LinkException) { }
        var exits = await Shell(ct, "dumpsys", "activity", "exit-info", app);
        var reasons = Regex.Split(exits, @"ApplicationExitInfo #\d+:")
            .Select(block => Regex.Replace(block, @"\s+", " ") + " ")
            .Where(x => x.Contains("process=" + app + " ") && x.Contains("realUid=" + uid + " ")).Take(3)
            .Select(x => Regex.Match(x, @"\bpid=\d+.*?reason=\d+\s*\([A-Z()_ ]+\)").Value).Where(x => x.Length > 0).ToList();
        foreach (var line in reasons)
            candidates.Add(Regex.Match(line, @"\bpid=(\d+)").Groups[1].Value);
        var records = new List<string>();
        foreach (var pid in candidates.Distinct().Where(p => Regex.IsMatch(p, @"\A[1-9][0-9]{0,7}\z")))
        {
            var logs = await Shell(ct, "logcat", "-d", "--pid=" + pid, "-t", "200", "-v", "threadtime", "-v", "uid");
            records.AddRange(logs.Split('\n').Where(l => Regex.IsMatch(l, @"^\d\d-\d\d\s+\S+\s+" + uid + @"\s+" + pid + @"\s")));
        }
        return $"{Wire.Encode(version)}\nCPU\n{cpu}\nRAM\n{ram}\nRecent exits\n{string.Join('\n', reasons)}\nUID-filtered logcat (may contain sensitive values)\n{string.Join('\n', records)}";
    }
}
