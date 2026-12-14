using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace DroidLink;

public enum Origin
{
    Manual, Agent, Workflow
}
public sealed record Activity(DateTimeOffset Time, Origin Source, string Operation, string Status);
public delegate Task<bool> Approval(Origin source, Step step, CancellationToken cancel);

/// <summary>One user-selected transport, package and expiring capability set. No serialized grants.</summary>
public sealed class Session : IDisposable
{
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim mutex = new(1, 1);
    readonly Approval? confirm;
    readonly Action<Activity>? log;
    readonly string? labHash;
    readonly Func<CancellationToken, Task<bool>>? interlock;
    readonly HashSet<string> allowed;
    public Phone Phone
    {
        get;
    }
    public string App
    {
        get;
    }
    public bool Active => !stop.IsCancellationRequested;
    public CancellationToken Token => stop.Token;
    public DateTimeOffset Expires
    {
        get;
    }
    public bool Permits(string operation) => Active && allowed.Contains(operation);
    public Task Revalidate(CancellationToken ct) => Gate(ct);
    public Session(Phone phone, string app, IEnumerable<string> permissions, TimeSpan lifetime,
        Approval? approve = null, Action<Activity>? audit = null, string? trustedDemoSha256 = null,
        Func<CancellationToken, Task<bool>>? mobile = null)
    {
        if (!Phone.ValidApp(app) || lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromHours(1))
            throw new LinkException("Invalid grant.");
        if (trustedDemoSha256 != null && (app != Phone.Demo || !Regex.IsMatch(trustedDemoSha256, @"\A[0-9a-fA-F]{64}\z")))
            throw new LinkException("Unattended operation requires the offline Lab APK.");
        Phone = phone;
        App = app;
        confirm = approve;
        log = audit;
        labHash = trustedDemoSha256;
        interlock = mobile;
        allowed = new(permissions);
        Expires = DateTimeOffset.UtcNow + lifetime;
        stop.CancelAfter(lifetime);
    }
    public static bool LabSafe(Step step) => step.Op switch
    {
        "inspect" or "assert" or "wait" or "open" or "close" => true,
        "tap" => step.Target is "label:alias" or "label:register" or "label:reset",
        "text" => Regex.IsMatch(step.Value ?? "", @"\A[a-zA-Z0-9]{1,24}\z"),
        _ => false
    };
    public void Stop() => stop.Cancel();
    public void Dispose() => Stop();
    async Task Gate(CancellationToken ct)
    {
        Token.ThrowIfCancellationRequested();
        ct.ThrowIfCancellationRequested();
        if (interlock != null)
        {
            try
            {
                if (!await interlock(ct))
                    throw new LinkException("Mobile approval revoked.");
            }
            catch { Stop(); throw; }
        }
        ct.ThrowIfCancellationRequested();
    }
    public async Task<Outcome> RequestInstall(Func<CancellationToken, Task<Outcome>> install, CancellationToken cancel)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancel);
        var ct = linked.Token;
        await mutex.WaitAsync(ct);
        try
        {
            await Gate(ct);
            var result = await install(ct);
            await Gate(ct);
            return result;
        }
        finally { mutex.Release(); }
    }
    public async Task<Outcome> Execute(Step input, Origin source, CancellationToken cancel = default)
    {
        var step = input with
        {
            Points = input.Points?.ToArray()
        };
        step.Validate();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancel);
        var ct = linked.Token;
        await mutex.WaitAsync(ct);
        void Note(string s) => log?.Invoke(new(DateTimeOffset.UtcNow, source, step.Op, s));
        try
        {
            Note("requested");
            await Gate(ct);
            if (source != Origin.Manual)
            {
                if (!allowed.Contains(step.Op) || step.When != null && !allowed.Contains("inspect"))
                    throw new LinkException("Operation not granted.");
                var automatic = labHash != null && LabSafe(step);
                if (automatic)
                {
                    var current = await Phone.Version(App, ct);
                    if (!current.Sha256.Equals(labHash, StringComparison.OrdinalIgnoreCase))
                        throw new LinkException("Lab APK changed.");
                }
                else if (confirm == null || !await confirm(source, step, ct))
                    throw new LinkException("Local approval required or denied.");
            }
            await Gate(ct);
            if (step.Op is "open" or "diagnose")
                await Phone.VerifyTransport(ct);
            Note("running");
            var result = await Perform(step, ct);
            await Gate(ct);
            Note(result.Skipped ? "skipped" : "completed");
            return result;
        }
        catch { Note(ct.IsCancellationRequested ? "stopped" : "blocked / failed"); throw; }
        finally { mutex.Release(); }
    }
    async Task<Outcome> Perform(Step s, CancellationToken ct)
    {
        if (s.When != null && Step.Find(await Phone.Inspect(App, ct), s.When) == null)
            return new("Condition not met", Skipped: true);
        if (s.Op == "wait")
        {
            await Task.Delay(s.Ms, ct);
            return new("Wait complete");
        }
        if (s.Op == "open")
        {
            await Phone.Open(App, ct);
            return new("Opened");
        }
        if (s.Op == "diagnose")
            return new("App diagnostics", Diagnostic: await Phone.Diagnostics(App, ct));
        await Phone.Check(App, ct);
        switch (s.Op)
        {
            case "inspect":
                return new("Untrusted Android UI data", await Phone.Inspect(App, ct));
            case "assert":
                if (Step.Find(await Phone.Inspect(App, ct), s.Target!) == null)
                    throw new LinkException("Expected element absent.");
                return new("Element found");
            case "screenshot":
                return new("Untrusted Android screen", Image: await Phone.Screen(App, ct));
            case "close":
                await Phone.Shell(ct, "am", "force-stop", App);
                return new("Stopped app");
        }
        string[] command;
        switch (s.Op)
        {
            case "tap":
                if (s.Target != null)
                {
                    var el = Step.Find(await Phone.Inspect(App, ct), s.Target) ?? throw new LinkException("Target absent.");
                    if (!el.Clickable)
                        throw new LinkException("Element is not clickable.");
                    command = ["tap", el.X.ToString(), el.Y.ToString()];
                }
                else
                    command = ["tap", .. s.Points!.Select(x => x.ToString())];
                break;
            case "swipe":
                command = ["swipe", .. s.Points!.Select(x => x.ToString()), s.Ms.ToString()];
                break;
            case "text":
                var field = (await Phone.Inspect(App, ct)).SingleOrDefault(e => e.Focused && e.Class.EndsWith("EditText", StringComparison.Ordinal));
                if (field == null || labHash != null && field.Label != "alias")
                    throw new LinkException("Focus an approved non-password text field first.");
                command = ["text", s.Value!.Replace(" ", "%s")];
                break;
            case "back":
                command = ["keyevent", "KEYCODE_BACK"];
                break;
            default:
                throw new LinkException("Unknown operation.");
        }
        await Gate(ct);
        await Phone.Check(App, ct);
        await Phone.Shell(ct, ["input", .. command]);
        await Phone.Check(App, ct);
        return new("Input dispatched. Verify the resulting state.");
    }
    public async Task<TestReport> Run(Flow flow, string folder, CancellationToken ct = default)
    {
        var plan = Wire.Read<Flow>(Wire.Encode(flow)).Validate();
        if (plan.App != App)
            throw new LinkException("Workflow app does not match session.");
        Directory.CreateDirectory(folder);
        var report = new TestReport(plan.Name, App, DateTimeOffset.UtcNow, []);
        foreach (var step in plan.Steps)
        {
            int number = report.Steps.Count + 1, tries = 0;
            var timer = Stopwatch.StartNew();
            string status = "failed", detail = "No result";
            string? file = null;
            while (tries++ <= step.Retries)
            {
                try
                {
                    var result = await Execute(step, Origin.Workflow, ct);
                    if (result.Image != null || result.Diagnostic != null)
                    {
                        file = $"step-{number:00}" + (result.Image != null ? ".png" : ".txt");
                        await File.WriteAllBytesAsync(Path.Combine(folder, file), result.Image ?? Encoding.UTF8.GetBytes(result.Diagnostic!), ct);
                    }
                    status = result.Skipped ? "skipped" : "passed";
                    detail = result.Message;
                    break;
                }
                catch (OperationCanceledException) { status = "stopped"; detail = "Cancelled or expired"; break; }
                catch (Exception ex)
                {
                    detail = ex is LinkException ? ex.Message : "Execution failed.";
                    if (tries > step.Retries || !Active || detail.Contains("approval", StringComparison.OrdinalIgnoreCase))
                        break;
                    await Task.Delay(350);
                }
            }
            report.Steps.Add(new(number, step.Op, status, tries, timer.ElapsedMilliseconds, detail, file));
            File.WriteAllText(Path.Combine(folder, "report.json"), Wire.Encode(report, true));
            if (status == "stopped" || status == "failed" && !step.ContinueOnError)
                break;
        }
        return report;
    }
}
