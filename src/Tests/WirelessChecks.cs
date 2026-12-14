using DroidLink;

internal static class WirelessChecks
{
    const string Mode = "DROIDLINK_TEST_WIRELESS_FIXTURE";
    const string Endpoint = "192.168.10.1:41410";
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
            case ["pair", Endpoint] when Console.ReadLine() == TestInput:
                File.AppendAllText(path, "p");
                reply = scenario switch
                {
                    "paired" => $"Enter pairing code: Successfully paired to {Endpoint} [guid=adb-example-01]",
                    "wrong-pair" => $"Successfully paired to {Endpoint}0",
                    "extra-pair" => $"Successfully paired to {Endpoint}\nUnexpected second result",
                    _ => null
                };
                break;
            case ["connect", Endpoint]:
                File.AppendAllText(path, "c");
                reply = scenario switch
                {
                    "negative" => $"not connected to {Endpoint}",
                    "wrong-endpoint" => "connected to 192.168.10.2:41410",
                    "ready" => $"already connected to {Endpoint}",
                    _ => $"connected to {Endpoint}"
                };
                break;
            case ["devices", "-l"]:
                File.AppendAllText(path, "d");
                const string ready = Endpoint + " device model:Test transport_id:8";
                reply = scenario switch
                {
                    "ready" => ready,
                    "settle" when trace == "c" => "unrelated device transport_id:3",
                    "settle" when trace == "cd" => Endpoint + " offline transport_id:8",
                    "settle" => ready,
                    "unauthorized" => Endpoint + " unauthorized transport_id:8",
                    "duplicate" => ready + "\n" + ready,
                    "offline" => Endpoint + " offline transport_id:8",
                    _ => null
                };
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
        async Task Probe(string scenario, string expected, bool pass, bool pair = false)
        {
            Environment.SetEnvironmentVariable(Mode, token + ":" + scenario);
            File.WriteAllText(path, "");
            bool success = false;
            try
            {
                if (pair) await adb.Pair(Endpoint, TestInput);
                else await adb.Connect(Endpoint);
                success = true;
            }
            catch (LinkException e)
            {
                if (e.Message.Contains(TestInput) || e.Message.Contains(Endpoint)) throw new Exception("Leaked fixture data.");
            }
            check(success == pass && File.ReadAllText(path) == expected, "simulated Wi-Fi: " + scenario);
        }
        try
        {
            await Probe("paired", "p", true, pair: true);
            await Probe("wrong-pair", "p", false, pair: true);
            await Probe("extra-pair", "p", false, pair: true);
            await Probe("negative", "c", false);
            await Probe("wrong-endpoint", "c", false);
            await Probe("ready", "cd", true);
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
