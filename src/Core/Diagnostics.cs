using System.Text.RegularExpressions;

namespace DroidLink;

public sealed partial class Phone {
    /// <summary>Only inspect the selected package's UID. Never fall back to a device-wide log.</summary>
    public async Task<string> Diagnostics(string app,CancellationToken ct) {
        if(!ValidApp(app))throw new LinkException("Invalid package.");
        var uid=Regex.Match(await Shell(ct,"pm","list","packages","-U","--user","current",app),
            @"(?m)^package:"+Regex.Escape(app)+@" uid:(\d+)\s*$").Groups[1].Value;
        if(!int.TryParse(uid,out var id)||id%100000<10000)throw new LinkException("Cannot isolate logs.");
        var same=await Shell(ct,"pm","list","packages","--uid",uid);
        if(same.Trim()!="package:"+app)throw new LinkException("Shared or unknown UID. Diagnostics blocked.");
        var version=await Version(app,ct);
        var cpu=string.Join('\n',(await Shell(ct,"dumpsys","cpuinfo")).Split('\n')
            .Where(s=>Regex.IsMatch(s,@"/"+Regex.Escape(app)+@"[:\s]")).Take(5));
        var ram=string.Join('\n',(await Shell(ct,"dumpsys","meminfo",app)).Split('\n').Where(s=>s.Contains("TOTAL")).Take(6));
        var logs=await Shell(ct,"logcat","-d","--uid="+uid,"-t","200","-v","threadtime");
        return $"{Wire.Encode(version)}\nCPU\n{cpu}\nRAM\n{ram}\nUID-filtered logcat (may contain sensitive values)\n{logs}";
    }
}
