using DroidLink;

internal static class WirelessChecks
{
    const string Mode = "DROIDLINK_TEST_WIRELESS_FIXTURE";
    const string Endpoint = "192.168.10.1:41410";
    const string PairEndpoint = "192.168.10.1:41489";
    const string OldEndpoint = "192.168.10.1:41411";
    const string TestInput = "123456";

    // The test apphost stands in for adb. No network, Android device or SDK is used.
    // The trace contains only command initials, never the address or stdin.
    static string TracePath(string token) => Path.Combine(Path.GetTempPath(), $"droidlink-wifi-{token}.txt");

    public static bool Respond(string[] args)
    {
        if (Environment.GetEnvironmentVariable(Mode)?.Split(':') is not [var id, var scenario] ||
            !Guid.TryParseExact(id, "N", out _))
            return false;
        var path = TracePath(id);
        var trace = File.ReadAllText(path);
        string? reply = null;
        switch (args)
        {
            case ["pair", PairEndpoint] when Console.ReadLine() == TestInput:
                File.AppendAllText(path, "p");
                if (scenario == "expired-code")
                {
                    // Simulate a noisy failed child. No real credentials or console input.
                    Console.Error.WriteLine($"expired code {TestInput} for {PairEndpoint}");
                    break;
                }
                reply = scenario switch
                {
                    "paired" => $"Enter pairing code: Successfully paired to {PairEndpoint} [guid=adb-example-01]",
                    "wrong-pair" => $"Successfully paired to {Endpoint}",
                    "extra-pair" => $"Successfully paired to {PairEndpoint}\nUnexpected second result",
                    _ => null
                };
                break;
            case ["connect", Endpoint]:
                File.AppendAllText(path, "c");
                reply = scenario switch
                {
                    "negative" => $"not connected to {Endpoint}",
                    "wrong-endpoint" => "connected to 192.168.10.2:41410",
                    "wrong-port" => $"already connected to {OldEndpoint}",
                    "contradiction" => $"connected to {Endpoint}\nfailed to authenticate to {Endpoint}",
                    "ready" => $"already connected to {Endpoint}",
                    _ => $"connected to {Endpoint}"
                };
                break;
            case ["devices", "-l"]:
                File.AppendAllText(path, "d");
                const string ready = Endpoint + " device model:Test transport_id:8";
                const string stale = OldEndpoint + " device model:Test transport_id:4\n" +
                    "adb-test._adb-tls-connect._tcp device model:Test transport_id:7";
                reply = scenario switch
                {
                    "ready" or "metadata" or "reused-id" or "switched-id" or "restart" => ready,
                    "moved" when trace == "c" => stale,
                    "moved" => stale + "\n" + ready,
                    "stale" => stale,
                    "late-revoke" when trace == "c" => Endpoint + " offline transport_id:4",
                    "late-revoke" => Endpoint + " unauthorized transport_id:8",
                    "shared-id" => ready + "\n" + OldEndpoint + " offline transport_id:8",
                    "recovery" or "bootloader" => $"{Endpoint} {scenario} model:Test transport_id:8",
                    "settle" when trace == "c" => "unrelated device transport_id:3",
                    "settle" when trace == "cd" => Endpoint + " offline transport_id:8",
                    "settle" => ready,
                    "unauthorized" => Endpoint + " unauthorized transport_id:8",
                    "duplicate" => ready + "\n" + ready,
                    "offline" => Endpoint + " offline transport_id:8",
                    _ => null
                };
                break;
            case ["-t", "8", "get-serialno"]:
                File.AppendAllText(path, "v");
                reply = scenario == "reused-id" || (scenario == "switched-id" && trace.Contains('m'))
                    ? OldEndpoint : Endpoint;
                break;
            case ["-t", "8", "shell", .. var query]:
                File.AppendAllText(path, "m");
                if (scenario == "restart" && trace == "dvm")
                {
                    Console.Error.WriteLine($"device not found: {Endpoint}");
                    break;
                }
                reply = query switch
                {
                    ["getprop", "ro.build.version.release"] => "11",
                    ["getprop", "ro.build.version.sdk"] => "30",
                    ["wm", "size"] => "Physical size: 540x960",
                    ["dumpsys", "battery"] => "level: 75",
                    _ => null
                };
                break;
            default:
                File.AppendAllText(path, "x");
                break;
        }
        if (reply == null) Environment.ExitCode = 2;
        else Console.WriteLine(reply);
        return true;
    }

    public static async Task Run(Action<bool, string> check)
    {
        foreach (var serial in new[] { Endpoint, "[fd00::42]:5555", "adb-x._adb-tls-connect._tcp.local.",
            "adb-x._ADB-TLS-CONNECT._TCP", "adb-x._adb._tcp.", "adb-x._adb-tls-pairing._tcp" })
        {
            var device = new Device(serial, "device", "Test", "8");
            check(Adb.IsWireless(serial) && Adb.ReturningDevice(device, [device]) == null,
                "never reuse a wireless selection after disconnect");
        }
        check(new[] { "10.0.0.1:1024", "172.16.0.1:65535", "172.31.0.1:1024" }.All(Adb.PrivateEndpoint),
            "allow RFC1918 boundary networks and ports");
        check(!new[] { "172.15.0.1:41410", "172.32.0.1:41410", "192.168.1.1:1023", "192.168.1.1:65536",
            "192.168.1.1:04141", "192.168.1.1:4141 ", "192.168.1.1", "[::ffff:192.168.1.1]:4141" }.Any(Adb.PrivateEndpoint),
            "reject non-private, noncanonical and out-of-range endpoints");

        var online = new Device(Endpoint, "device", "Test", "8");
        check(Adb.ReadyDevice(Endpoint, [online]) == online, "accept one exact ready transport");
        check(Adb.ReadyDevice(Endpoint, [online, online with { Serial = "other" }]) == null, "reject duplicate transport IDs");
        check(Adb.ReadyDevice(Endpoint, Adb.ParseDevices($"{Endpoint} device transport_id:8 transport_id:9")) == null,
            "reject conflicting transport fields");
        foreach (var id in new[] { "", "0", "-1", "+1", "08", "invalid" })
            check(Adb.ReadyDevice(Endpoint, [online with { Transport = id }]) == null, "reject invalid transport number");

        var host = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "DroidLink.Tests.exe" : "DroidLink.Tests");
        var adb = new Adb(host);
        var token = Guid.NewGuid().ToString("N");
        var path = TracePath(token);
        var previous = Environment.GetEnvironmentVariable(Mode);
        async Task Probe(string scenario, string expected, bool pass, bool pair = false, bool info = false)
        {
            Environment.SetEnvironmentVariable(Mode, token + ":" + scenario);
            File.WriteAllText(path, "");
            bool success = false;
            try
            {
                if (pair) await adb.Pair(PairEndpoint, TestInput);
                else if (info)
                {
                    var phone = await adb.Select(Endpoint);
                    if (await phone.Details() != new Info("Test", "11", "30", "Physical size: 540x960", "75%"))
                        throw new Exception("Unexpected simulated metadata.");
                }
                else await adb.Connect(Endpoint);
                success = true;
            }
            catch (LinkException e)
            {
                if (e.Message.Contains(TestInput) || e.Message.Contains("192.168.") || e.Message.Contains("adb-example"))
                    throw new Exception("Leaked fixture data.");
            }
            check(success == pass && File.ReadAllText(path) == expected, "simulated Wi-Fi: " + scenario);
        }
        try
        {
            await Probe("paired", "p", true, pair: true);
            await Probe("wrong-pair", "p", false, pair: true);
            await Probe("expired-code", "p", false, pair: true);
            await Probe("extra-pair", "p", false, pair: true);
            await Probe("negative", "c", false);
            await Probe("wrong-endpoint", "c", false);
            await Probe("wrong-port", "c", false);
            await Probe("contradiction", "c", false);
            await Probe("ready", "cd", true);
            await Probe("moved", "cdd", true);
            await Probe("stale", "cddddd", false);
            await Probe("late-revoke", "cdd", false);
            await Probe("shared-id", "cd", false);
            await Probe("recovery", "cd", false);
            await Probe("bootloader", "cd", false);
            await Probe("metadata", "dvmmmmv", true, info: true);
            await Probe("reused-id", "dv", false, info: true);
            await Probe("restart", "dvmm", false, info: true);
            await Probe("switched-id", "dvmmmmv", false, info: true);
            await Probe("settle", "cddd", true);
            await Probe("unauthorized", "cd", false);
            await Probe("duplicate", "cd", false);
            try
            {
                await adb.Select(Endpoint);
                throw new Exception("Selected a duplicate endpoint.");
            }
            catch (LinkException) { check(File.ReadAllText(path) == "cdd", "deny ambiguous selection"); }
            await Probe("offline", "cddddd", false);
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            try
            {
                await adb.Connect(Endpoint, stop.Token);
                throw new Exception("Cancelled connect succeeded.");
            }
            catch (OperationCanceledException) { check(File.ReadAllText(path) == "cddddd", "cancel before wireless connect"); }

            File.WriteAllText(path, "");
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var connecting = adb.Connect(Endpoint, cancel.Token);
            while (!connecting.IsCompleted && new FileInfo(path).Length < 2)
                await Task.Delay(20);
            cancel.Cancel();
            try
            {
                await connecting;
                throw new Exception("Cancelled Wi-Fi discovery succeeded.");
            }
            catch (OperationCanceledException)
            {
                check(File.ReadAllText(path) == "cd", "stop during wireless discovery without resending connect");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(Mode, previous);
            File.Delete(path);
        }
    }
}
