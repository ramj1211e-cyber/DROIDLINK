using DroidLink;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = new UTF8Encoding(false);
using var shutdown = new CancellationTokenSource();
var ct = shutdown.Token;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
void Print(object value) => Console.WriteLine(Wire.Encode(value));
try
{
    if (args.Length == 0 || args[0] is "help" or "--help")
    {
        Console.WriteLine("""
        DROIDLINK   •   Give your AI a smartphone.
        devices | info SERIAL | apps SERIAL | version SERIAL PACKAGE
        pair IPv4:PORT    (code via stdin) | connect IPv4:PORT
        install SERIAL APK SHA256
        validate FLOW | run SERIAL FLOW OUTPUT [--lab SHA256]
        compare BASELINE.json CANDIDATE.json    (offline; no ADB)
        mcp | mcp --lab EMULATOR_SERIAL SHA256
        mcp --autonomy EMULATOR_SERIAL DEMO_SHA256 MAX_ACTIONS MINUTES
        Ctrl+C stops a run. Keep inputs local and review all workflows.
        """);
        return 0;
    }
    if (args is ["validate", var json])
    {
        Print(Flow.Load(json));
        return 0;
    }
    if (args is ["compare", ..])
    {
        if (args.Length != 3)
            throw new LinkException("Usage: compare BASELINE.json CANDIDATE.json");
        static TestReport ReadReport(string path, string role)
        {
            try { return TestReport.Load(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException or JsonException or LinkException or System.Security.SecurityException)
            {
                // Do not echo paths, field names or report data to CI logs.
                throw new LinkException($"Cannot read {role} report. Choose a valid report.json (up to 512 KiB).");
            }
        }
        var comparison = ReportComparison.Between(ReadReport(args[1], "baseline"), ReadReport(args[2], "candidate"));
        Print(comparison);
        return comparison.Accepted ? 0 : 1;
    }
    if (args is ["mcp", ..])
        return await Mcp.Serve(args, ct);
    var adb = new Adb();
    if (args is ["devices"])
    {
        Print(await adb.Devices(ct));
        return 0;
    }
    if (args is ["pair", var addr])
    {
        Console.Error.Write("Pairing code: ");
        await adb.Pair(addr, Console.ReadLine() ?? "", ct);
        Print(new
        {
            paired = true
        });
        return 0;
    }
    if (args is ["connect", var endpoint])
    {
        await adb.Connect(endpoint, ct);
        Print(new
        {
            connected = true
        });
        return 0;
    }
    if (args.Length < 2)
        throw new LinkException("See --help.");
    var phone = await adb.Select(args[1], ct);
    switch (args)
    {
        case ["info", _]:
            Print(await phone.Details(ct));
            break;
        case ["apps", _]:
            Print(await phone.Apps(ct));
            break;
        case ["version", _, var package]:
            Print(await phone.Version(package, ct));
            break;
        case ["install", _, var apk, var hash]:
            Print(new
            {
                installed = await phone.Install(Path.GetFullPath(apk), hash, ct)
            });
            break;
        case ["run", _, var path, var output, ..]:
            string? lab = args switch
            {
                [_, _, _, _] => null,
                [_, _, _, _, "--lab", var sha] => sha,
                _ => throw new LinkException("See --help.")
            };
            var flow = Flow.Load(path);
            Console.Error.WriteLine(Wire.Encode(flow, true));
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new LinkException("Choose a fresh report directory.");
            Task<bool> Approve(Origin origin, Step step, CancellationToken cancel)
            {
                if (Console.IsInputRedirected)
                    return Task.FromResult(false);
                Console.Error.WriteLine($"Allow once on {phone.Device.Serial} / {flow.App}? {Wire.Encode(step)} [y/N]");
                return Task.FromResult(Console.ReadKey(true).Key == ConsoleKey.Y);
            }
            using (var grant = new Session(phone, flow.App, Step.Operations, TimeSpan.FromMinutes(15), Approve,
                a => Console.Error.WriteLine(Wire.Encode(a)), lab))
            {
                var report = await grant.Run(flow, output, ct);
                Print(report);
                return report.Passed ? 0 : 1;
            }
        default:
            throw new LinkException("Unknown command. See --help.");
    }
    return 0;
}
catch (OperationCanceledException) { Console.Error.WriteLine("Stopped."); return 130; }
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
