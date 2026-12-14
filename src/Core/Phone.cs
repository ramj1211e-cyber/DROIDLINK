using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace DroidLink;

public record Element(string Id, string Label, string Text, string Class, bool Clickable, bool Focused, int X, int Y, int Left, int Top, int Right, int Bottom);
public record Info(string Model, string Android, string Api, string Size, string Battery);
public record BuildInfo(string Package, string Version, string Code, string Sha256);
public sealed partial class Phone
{
    readonly Adb adb;
    public Device Device
    {
        get;
    }
    internal Phone(Adb adb, Device device)
    {
        this.adb = adb;
        Device = device;
    }
    internal Task<byte[]> Bytes(CancellationToken ct, int timeout, params string[] args) =>
        Adb.Run(adb.Executable, ["-t", Device.Transport, .. args], ct, timeout, null, 48 * 1024 * 1024);
    internal async Task<string> Cmd(CancellationToken ct, params string[] args) =>
        Encoding.UTF8.GetString(await Bytes(ct, 20, args)).Trim();
    internal Task<string> Shell(CancellationToken ct, params string[] args) => Cmd(ct, ["shell", .. args]);
    public const string Demo = "org.droidlink.demo";
    // Transport IDs can be reused after a host ADB server restart.
    internal async Task VerifyTransport(CancellationToken ct)
    {
        if (await Cmd(ct, "get-serialno") != Device.Serial)
            throw new LinkException("The selected Android transport changed. Reconnect and authorize again.");
    }
    public static bool ValidApp(string? p) => p is { Length: <= 180 } &&
        Regex.IsMatch(p, @"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z") &&
        !Regex.IsMatch(p, @"^(android\.|com\.android\.|com\.google\.android\.(permissioncontroller|packageinstaller|gms|settings|inputmethod)|org\.droidlink\.mobile$)");
    public async Task<string[]> Apps(CancellationToken ct = default)
    {
        await VerifyTransport(ct);
        return (await Shell(ct, "pm", "list", "packages", "-3", "--user", "current")).Split('\n', StringSplitOptions.TrimEntries)
        .Where(x => x.StartsWith("package:")).Select(x => x[8..]).Where(ValidApp).Order().ToArray();
    }
    internal async Task VerifyUserApp(string app, CancellationToken ct)
    {
        await VerifyTransport(ct);
        if (!ValidApp(app) || !(await Shell(ct, "pm", "list", "packages", "-3", "--user", "current", app))
            .Split('\n', StringSplitOptions.TrimEntries).Contains("package:" + app))
            throw new DeniedException("Select an installed user application.");
    }
    public async Task<Info> Details(CancellationToken ct = default)
    {
        // A server restart can reassign the selected transport before or during this read.
        await VerifyTransport(ct);
        var info = new Info(Device.Model,
            await Shell(ct, "getprop", "ro.build.version.release"), await Shell(ct, "getprop", "ro.build.version.sdk"),
            await Shell(ct, "wm", "size"), Regex.Match(await Shell(ct, "dumpsys", "battery"), @"level:\s*(\d+)").Groups[1].Value + "%");
        await VerifyTransport(ct);
        return info;
    }
    public static string Focus(string windows)
    {
        if (Regex.IsMatch(windows, @"(?:mShowingLockscreen|mDreamingLockscreen|isStatusBarKeyguard|mKeyguardShowing)=true"))
            return "";
        var lines = windows.Split('\n').Where(l => l.Contains("mCurrentFocus=")).ToList();
        if (lines.Count != 1)
            return "";
        return Regex.Match(lines[0], @"mCurrentFocus=Window\{[a-fA-F0-9]+ u\d+ ([A-Za-z0-9._]+)/").Groups[1].Value;
    }
    public async Task Check(string app, CancellationToken ct)
    {
        await VerifyTransport(ct);
        if (!ValidApp(app) || Focus(await Shell(ct, "dumpsys", "window")) != app)
            throw new DeniedException("Unlocked foreground does not match approved app.");
    }
    public async Task<BuildInfo> Version(string app, CancellationToken ct = default)
        => await ReadVersion(app, false, ct);
    internal async Task<BuildInfo> ReadVersion(string app, bool singleApk, CancellationToken ct)
    {
        if (!ValidApp(app))
            throw new LinkException("Invalid package.");
        await VerifyTransport(ct);
        var installed = (await Shell(ct, "pm", "path", "--user", "current", app)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (singleApk && installed.Length != 1)
            throw new DeniedException("Lab automation requires exactly one APK.");
        var path = installed.FirstOrDefault() ?? "";
        if (!Regex.IsMatch(path, @"\Apackage:/data/app/[A-Za-z0-9./_~+=-]+/base\.apk\z"))
            throw new LinkException("Expected a user-installed APK.");
        var dump = await Shell(ct, "dumpsys", "package", app);
        var hash = (await Shell(ct, "sha256sum", path[8..])).Split(' ')[0];
        if (!Regex.IsMatch(hash, @"\A[a-f0-9]{64}\z"))
            throw new LinkException("Cannot verify installed APK.");
        return new(app, Regex.Match(dump, @"versionName=(\S+)").Groups[1].Value, Regex.Match(dump, @"versionCode=(\d+)").Groups[1].Value, hash);
    }
    internal async Task Open(string app, CancellationToken ct)
    {
        await VerifyUserApp(app, ct);
        var target = (await Shell(ct, "cmd", "package", "resolve-activity", "--brief", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", app)).Split('\n').Last().Trim();
        if (!Regex.IsMatch(target, @"\A" + Regex.Escape(app) + @"/[a-zA-Z0-9._]+\z"))
            throw new LinkException("No unique launcher activity.");
        var r = await Shell(ct, "am", "start", "-W", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", "-n", target);
        if (r.Contains("Error:"))
            throw new LinkException("No launchable activity.");
        await Check(app, ct);
    }
    public static List<Element> ParseUi(string xml, string app, bool restricted = false)
    {
        if (xml.Length > 4_000_000)
            throw new LinkException("UI tree too large.");
        int start = xml.IndexOf("<?xml", StringComparison.Ordinal), end = xml.LastIndexOf("</hierarchy>", StringComparison.Ordinal);
        if (start < 0 || end <= start)
            throw new LinkException("UI unavailable. Wait for animations to finish.");
        using var reader = XmlReader.Create(new StringReader(xml[start..(end + 12)]), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 4_000_000
        });
        var list = new List<Element>();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Name != "node")
                continue;
            string A(string k) => reader.GetAttribute(k) ?? "";
            if (restricted && (A("package") != app || A("password") != "false"))
                throw new DeniedException("Unexpected window or protected input in test view.");
            if (A("package") != app || A("password") == "true" || A("visible-to-user") == "false" || A("enabled") == "false")
                continue;
            var b = Regex.Match(A("bounds"), @"^\[(\d{1,5}),(\d{1,5})\]\[(\d{1,5}),(\d{1,5})\]$");
            if (!b.Success)
                continue;
            int N(int n) => int.Parse(b.Groups[n].Value, CultureInfo.InvariantCulture);
            if (N(3) <= N(1) || N(4) <= N(2))
                continue;
            list.Add(new(A("resource-id"), A("content-desc"), A("text"), A("class"), A("clickable") == "true",
                A("focused") == "true", (N(1) + N(3)) / 2, (N(2) + N(4)) / 2, N(1), N(2), N(3), N(4)));
            if (list.Count > 1500)
                throw new LinkException("Too many visible elements.");
        }
        return list;
    }
    internal async Task<List<Element>> Inspect(string app, CancellationToken ct, bool restricted = false)
    {
        await Check(app, ct);
        var xml = await Cmd(ct, "exec-out", "uiautomator", "dump", "/dev/tty");
        await Check(app, ct);
        return ParseUi(xml, app, restricted);
    }
    internal async Task<bool> IsLauncherOrTarget(string app, CancellationToken ct)
    {
        await VerifyTransport(ct);
        var foreground = Focus(await Shell(ct, "dumpsys", "window"));
        if (foreground == app) return true;
        if (foreground == "") return false;
        var home = (await Shell(ct, "cmd", "package", "resolve-activity", "--brief", "-a",
            "android.intent.action.MAIN", "-c", "android.intent.category.HOME")).Split('\n').Last().Trim();
        return home.StartsWith(foreground + "/", StringComparison.Ordinal);
    }
    public async Task<byte[]> Screen(string app, CancellationToken ct)
    {
        await Check(app, ct);
        var png = await Bytes(ct, 12, "exec-out", "screencap", "-p");
        await Check(app, ct);
        if (!png.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new LinkException("No PNG returned.");
        return png;
    }
    public async Task<string> Install(string file, string expectedHash, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(file) || !file.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
            throw new LinkException("Choose a local APK.");
        await using var stream = File.OpenRead(file);
        if (stream.Length > 512 * 1024 * 1024)
            throw new LinkException("APK exceeds 512 MiB.");
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        if (!hash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new LinkException("APK changed after selection.");
        await VerifyTransport(ct);
        var result = Encoding.UTF8.GetString(await Bytes(ct, 120, "install", "-r", file));
        if (!result.Contains("Success"))
            throw new LinkException("Installation failed.");
        return hash;
    }
    public static async Task<string> Digest(string file, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(file);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }
}
