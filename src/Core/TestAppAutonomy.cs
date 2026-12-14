using System.Text.RegularExpressions;

namespace DroidLink;

public sealed partial class AutonomyGrant
{
    readonly Phone? approvedEmulator;
    readonly Guid approvedBoot;
    int claimed;
    public TestAppPlan? TestPlan { get; }
    public Broker.Connection? Client { get; }

    AutonomyGrant(TestAppPlan plan, Phone target, Guid boot, int minutes, int maximum, Broker.Connection client)
    {
        if (minutes is < 1 or > 10 || maximum is < 1 or > 40 || maximum < plan.Steps.Count)
            throw new DeniedException("Use 1–10 minutes and an action budget large enough for the entire plan (40 maximum).");
        App = plan.App;
        Sha256 = plan.Sha256;
        Minutes = minutes;
        Maximum = plan.Steps.Count;
        Markers = Array.AsReadOnly(plan.Steps.Select(s => s.Target!).Distinct(StringComparer.Ordinal).ToArray());
        Operations = Array.AsReadOnly(new[] { "assert", "tap" });
        TestPlan = plan;
        Client = client;
        approvedEmulator = target;
        approvedBoot = boot;
    }

    /// <summary>Local operator only. Pin before review; a new session must reverify before every step.</summary>
    public static async Task<AutonomyGrant> PrepareTestApp(Phone target, TestAppPlan plan, int minutes, int maximum,
        Broker.Connection client, CancellationToken ct = default)
    {
        if (client?.Active != true) throw new DeniedException("Select a connected MCP client.");
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(client.Closed, ct);
        var boot = await target.TestBoot(plan.App, pending.Token);
        var installed = await target.ReadVersion(plan.App, true, pending.Token);
        if (!plan.Sha256.Equals(installed.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new DeniedException("Install the exact test APK you selected.");
        pending.Token.ThrowIfCancellationRequested();
        return new AutonomyGrant(plan, target, boot, minutes, maximum, client);
    }

    internal void Claim(Phone target)
    {
        if (TestPlan != null && (approvedEmulator != target || Client?.Active != true || Interlocked.Exchange(ref claimed, 1) != 0))
            throw new DeniedException("This grant belongs to one session on the approved emulator.");
    }

    internal async Task VerifyEmulator(Phone target, CancellationToken ct)
    {
        if (TestPlan != null && (target != approvedEmulator || await target.TestBoot(App, ct) != approvedBoot))
            throw new DeniedException("The selected QA emulator changed.");
    }
}

public sealed partial class Phone
{
    internal async Task<Guid> TestBoot(string app, CancellationToken ct)
    {
        if (!ValidApp(app) || !app.EndsWith(".droidlinktest", StringComparison.Ordinal)
            || !Regex.IsMatch(Device.Serial, @"\Aemulator-[0-9]{4,5}\z"))
            throw new DeniedException("Choose a dedicated Android emulator and a .droidlinktest APK.");
        await VerifyTransport(ct);
        if (await Shell(ct, "getprop", "ro.kernel.qemu") != "1"
            || await Shell(ct, "getprop", "qemu.droidlink.qa") != "1"
            || await Shell(ct, "am", "get-current-user") != "0"
            || !Guid.TryParseExact(await Shell(ct, "cat", "/proc/sys/kernel/random/boot_id"), "D", out var boot)
            || boot == Guid.Empty)
            throw new DeniedException("Start a disposable emulator with -prop qemu.droidlink.qa=1 and user 0.");
        var apps = (await Shell(ct, "pm", "list", "packages", "-3", "--user", "current"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!apps.Contains("package:" + app) || apps.Any(p => p != "package:" + app && p != "package:org.droidlink.mobile"))
            throw new DeniedException("Use a clean emulator with just this test APK and optional DROIDLINK Mobile.");
        var dump = await Shell(ct, "dumpsys", "package", app);
        var flags = Regex.Matches(dump, @"(?m)^[ \t]*flags=\[([A-Z_0-9 ]+)\][ \t]*\r?$");
        var tokens = flags.Count == 1 ? flags[0].Groups[1].Value.Split(' ') : [];
        if (flags.Count != 1 || !dump.Contains("Package [" + app + "]", StringComparison.Ordinal)
            || dump.Contains("requested permissions:", StringComparison.OrdinalIgnoreCase)
            || dump.Contains("sharedUser=", StringComparison.OrdinalIgnoreCase)
            || !tokens.Contains("TEST_ONLY") || !tokens.Contains("DEBUGGABLE"))
            throw new DeniedException("Expected a debuggable, test-only APK without requested permissions or a shared user.");
        return boot;
    }

    internal async Task SendTestAction(TestAppPlan plan, int index, CancellationToken ct)
    {
        // Only identifiers compiled from the reviewed local plan. Never send a system-wide tap or arbitrary intent.
        var (before, name, after) = plan.Transition(index);
        await Check(plan.App, ct);
        var reply = await Shell(ct, "am", "broadcast", "--user", "0", "--receiver-registered-only",
            "-a", plan.App + ".DROIDLINK_QA_V1", "-p", plan.App, "--es", "before", before,
            "--es", "action", name, "--es", "after", after);
        if (!reply.EndsWith("\nBroadcast completed: result=2026", StringComparison.Ordinal))
            throw new DeniedException("The foreground test helper did not confirm the action.");
    }
}

public sealed partial class Session
{
    internal bool Accepts(Broker.Connection? client) => Autonomy?.TestPlan == null ||
        client is { Active: true } && ReferenceEquals(client, Autonomy.Client);

    async Task VerifyTestView(TestAppPlan plan, int index, CancellationToken ct)
    {
        plan.CheckView(await Phone.Inspect(App, ct, restricted: true), index);
    }

    async Task<Outcome> RunTestPlan(TestAppPlan plan, int index, CancellationToken ct)
    {
        await VerifyTestView(plan, index, ct);
        if (plan.Steps[index].Op == "tap")
        {
            // UI inspection can take seconds. Recheck the boot, installed hash and veto before dispatch.
            await VerifyPinnedApp(ct);
            await Gate(ct);
            await Phone.SendTestAction(plan, index, ct);
            await VerifyTestView(plan, index + 1, ct);
        }
        await VerifyPinnedApp(ct);
        await Gate(ct);
        await Phone.Check(App, ct);
        bool complete = index + 1 == plan.Steps.Count;
        log?.Invoke(new(DateTimeOffset.Now, Origin.Agent, plan.Steps[index].Op, $"{index + 1}/{plan.Steps.Count} completed"));
        if (complete) EndAutonomy("approved test plan completed");
        return new(complete ? "Approved test plan completed." : "Approved test step passed.");
    }
}
