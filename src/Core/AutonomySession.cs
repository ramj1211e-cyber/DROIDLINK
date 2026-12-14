namespace DroidLink;

public sealed partial class Session
{
    int used;
    string? androidUser;
    public AutonomyGrant? Autonomy { get; }
    public int Used => Volatile.Read(ref used);
    public object? PublicScope => Autonomy is { } grant ? new
    {
        mission = grant.Mission,
        remaining = Math.Max(0, grant.Maximum - Used),
        operations = grant.Operations,
        markers = grant.Markers,
        aliases = grant.Operations.Contains("text") ? AutonomyGrant.TestNames : null,
        steps = grant.TestPlan?.AgentSteps,
        rule = grant.TestPlan != null
            ? "Use act exactly once per step in the listed order. Start with the first assertion. No inspect, text, coordinates or retries. Stop after the last assertion."
            : grant.Registration
            ? "Use open first if granted. Tap label:alias before text. Assert a result with target label:status and value equal to its exact text. Unexpected requests end the session."
            : "Only inspect and assert an exact marker from the list, without value. Unexpected requests end the session."
    } : null;

    internal void EndAutonomy(string reason)
    {
        if (Autonomy == null || !Active) return;
        Stop();
        log?.Invoke(new(DateTimeOffset.Now, Origin.Agent, "autonomy", reason));
    }

    async Task VerifyPinnedApp(CancellationToken ct)
    {
        var grant = Autonomy!;
        await Gate(ct);
        await grant.VerifyEmulator(Phone, ct);
        await Phone.VerifyUserApp(App, ct);
        var user = await Phone.Shell(ct, "am", "get-current-user");
        if (!int.TryParse(user, out var u) || u < 0 || androidUser != null && user != androidUser)
            throw new DeniedException("Android user changed.");
        androidUser ??= user;
        var installed = await Phone.ReadVersion(App, true, ct);
        if (!installed.Sha256.Equals(grant.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new DeniedException("Approved test APK changed.");
    }

    async Task<List<Element>> ApprovedView(CancellationToken ct) =>
        Autonomy!.Review(await Phone.Inspect(App, ct, restricted: true));

    /// <summary>Call periodically while waiting for the agent. Skip a tick during an active, guarded operation.</summary>
    public async Task CheckAutonomy(CancellationToken cancel = default)
    {
        if (Autonomy == null || !Active) return;
        using var link = CancellationTokenSource.CreateLinkedTokenSource(Token, cancel);
        if (!await mutex.WaitAsync(0, link.Token)) return;
        try
        {
            await VerifyPinnedApp(link.Token);
            if (Autonomy.TestPlan is { } plan)
                await VerifyTestView(plan, used, link.Token);
            else if (used == 0 && Permits("open"))
            {
                if (!await Phone.IsLauncherOrTarget(App, link.Token))
                    throw new DeniedException("Start from the unlocked launcher or approved test app.");
                if (Phone.Focus(await Phone.Shell(link.Token, "dumpsys", "window")) == App)
                    await ApprovedView(link.Token);
            }
            else await ApprovedView(link.Token);
        }
        catch
        {
            EndAutonomy("monitor stopped the test");
            throw;
        }
        finally { mutex.Release(); }
    }

    async Task<Outcome> RunAutonomous(Step step, Origin source, CancellationToken ct)
    {
        var grant = Autonomy!;
        if (source != Origin.Agent)
            throw new DeniedException("End Autonomy before local control or workflow replay.");
        grant.Authorize(step, used);
        int sequence = Interlocked.Increment(ref used);
        void Audit(string state) => log?.Invoke(new(DateTimeOffset.Now, source, step.Op, $"{sequence}/{grant.Maximum} {state}"));
        Audit("checking");
        await VerifyPinnedApp(ct);
        if (grant.TestPlan is { } plan)
            return await RunTestPlan(plan, sequence - 1, ct);
        List<Element> view;
        if (step.Op == "open")
        {
            if (!await Phone.IsLauncherOrTarget(App, ct))
                throw new DeniedException("Unexpected launch context.");
            await Gate(ct);
            Audit("running");
            await Phone.Open(App, ct);
            view = await ApprovedView(ct);
        }
        else
        {
            view = await ApprovedView(ct);
            Audit("running");
            if (step.Op == "assert" && !step.Matches(view))
                throw new DeniedException("Expected test state absent.");
            if (step.Op is "tap" or "text")
            {
                var field = Step.Find(view, "label:alias") ?? throw new DeniedException("Missing alias.");
                string[] input;
                if (step.Op == "tap")
                {
                    var item = Step.Find(view, step.Target!) ?? throw new DeniedException("Missing test control.");
                    if (!item.Clickable) throw new DeniedException("Control is disabled.");
                    input = ["tap", item.X.ToString(), item.Y.ToString()];
                }
                else
                {
                    if (!field.Focused || field.Text is not ("" or "Test alias"))
                        throw new DeniedException("Focus the empty test alias first.");
                    input = ["text", step.Value!];
                }
                await Gate(ct);
                await Phone.Check(App, ct);
                await Phone.Shell(ct, ["input", .. input]);
                view = await ApprovedView(ct);
                var alias = Step.Find(view, "label:alias")!;
                if ((step.Op == "text" && alias.Text != step.Value)
                    || (step.Target == "label:alias" && !alias.Focused)
                    || (step.Target == "label:reset" && alias.Text is not ("" or "Test alias")))
                    throw new DeniedException("Test control did not reach the expected state.");
            }
        }
        await Gate(ct);
        await Phone.Check(App, ct);
        Audit("completed");
        if (sequence == grant.Maximum) EndAutonomy("action limit reached");
        return step.Op switch
        {
            "inspect" => new("Untrusted test markers. Only approved fields are included.",
                view.Select(e => e with { X = 0, Y = 0, Left = 0, Top = 0, Right = 0, Bottom = 0 }).ToList()),
            "assert" => new("Verified the approved test state."),
            "open" => new("Opened the offline registration test."),
            _ => new("Test action completed. Inspect or assert the result.")
        };
    }
}
