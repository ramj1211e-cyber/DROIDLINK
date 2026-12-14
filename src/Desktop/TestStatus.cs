using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace DroidLink.Desktop;

public partial class MainWindow
{
    // Presentation only. Never retain a client, package, plan or grant in the end notice.
    enum PlanEnd { Revoked, Operator, Expired, ClientClosed, DeviceLost, Early, Completed }
    (PlanEnd Reason, DateTimeOffset When)? lastPlan;
    CancellationTokenRegistration planWatch;
    DispatcherTimer? planClock;
    bool anotherClientDenied;

    void StopPlanClock()
    {
        planClock?.Stop();
        planClock = null;
    }

    void StartPlanClock(Action render)
    {
        StopPlanClock();
        render();
        planClock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => render(), Dispatcher);
    }

    TextBlock PlanLabel()
    {
        var label = Txt("", 14, "Ink", true);
        AutomationProperties.SetAutomationId(label, "PlanConnectionStatus");
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        return label;
    }

    void ShowPlanLabel(TextBlock label, string value)
    {
        string message = string.IsNullOrWhiteSpace(value)
            ? L("No plan approved. Enter the connection label.", "Kein Testplan freigegeben. Verbindungskennung eingeben.")
            : broker.Find(value.Trim()) == null
                ? L("No matching connection. Plan not approved.", "Keine passende Verbindung. Testplan nicht freigegeben.")
                : L("Connection found. The plan is not approved yet.", "Verbindung gefunden. Der Testplan ist noch nicht freigegeben.");
        if (agents)
            message += L(" Existing agent permissions still apply.", " Bisherige Agentenrechte gelten weiterhin.");
        if (label.Text == message) return;
        label.Text = message;
        UIElementAutomationPeer.FromElement(label)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    TextBlock PlanExpiry(Session scope)
    {
        var end = scope.Expires.LocalDateTime.ToString("HH:mm:ss");
        if (scope.Autonomy?.TestPlan == null) return Note(L("Expires at ", "Endet um ") + end);
        var label = Note("");
        AutomationProperties.SetAutomationId(label, "PlanExpiry");
        StartPlanClock(() =>
        {
            if (session != scope) return;
            if (!scope.Active)
            {
                label.Text = L("Access ended", "Freigabe beendet");
                Dispatcher.InvokeAsync(() => FinishPlan(scope), DispatcherPriority.Background);
                return;
            }
            int seconds = Math.Clamp((int)Math.Ceiling((scope.Expires - DateTimeOffset.UtcNow).TotalSeconds), 0, 600);
            string left = $"{seconds / 60:00}:{seconds % 60:00}";
            label.Text = L($"{left} left · expires at {end}", $"Noch {left} · endet um {end}") +
                (anotherClientDenied ? "\n" + BlockedConnection() : "");
        });
        return label;
    }

    void WatchPlan(Session scope)
    {
        if (scope.Autonomy?.TestPlan == null) return;
        lastPlan = null;
        // Don't wait for the next Android refresh. Never let a late callback affect a newer session.
        planWatch = scope.Token.Register(() =>
            Dispatcher.InvokeAsync(() => FinishPlan(scope), DispatcherPriority.Background));
    }

    string BlockedConnection() => L("Another connection was denied. This approval is unchanged.",
        "Eine andere Verbindung wurde abgewiesen. Diese Freigabe gilt unverändert.");

    static PlanEnd PlanResult(TestAppPlan plan, int used, Request request, Reply reply)
    {
        // Used is incremented before validation finishes. A spent budget alone does not mean success.
        bool completed = reply.Result != null && reply.Error == null && request.Tool == "act" &&
            request.Step == plan.Steps[^1] && used == plan.Steps.Count;
        return completed ? PlanEnd.Completed : PlanEnd.Early;
    }

    void ShowPlanReply(Session scope, Broker.Connection? client, Request request, Reply reply)
    {
        if (scope != session || scope.Autonomy?.TestPlan is not { } plan || client == null) return;
        if (client == scope.Autonomy.Client)
        {
            if (!scope.Active) FinishPlan(scope, PlanResult(plan, scope.Used, request, reply));
        }
        else if (reply.Error != null && scope.Active && !anotherClientDenied)
        {
            anotherClientDenied = true;
            Notify(BlockedConnection());
        }
    }

    void RememberPlanEnd(Session? previous, PlanEnd reason)
    {
        StopPlanClock();
        planWatch.Unregister();
        planWatch = default;
        anotherClientDenied = false;
        if (previous is not { Autonomy: { TestPlan: not null, Client: { } client } } scope)
        {
            lastPlan = null;
            return;
        }
        var now = DateTimeOffset.Now;
        if (reason is PlanEnd.Revoked or PlanEnd.Early)
        {
            if (!client.Active) reason = PlanEnd.ClientClosed;
            else if (now >= scope.Expires) reason = PlanEnd.Expired;
        }
        lastPlan = (reason, now);
    }

    void FinishPlan(Session scope, PlanEnd reason = PlanEnd.Revoked)
    {
        if (scope != session || scope.Active || scope.Autonomy?.TestPlan == null || life.IsCancellationRequested) return;
        Revoke(reason);
        if (page == "autonomy") Navigate(page);
        if (lastPlan is { } ended) Notify(PlanEndMessage(ended.Reason));
    }

    string PlanEndMessage(PlanEnd reason) => reason switch
    {
        PlanEnd.Operator => L("Stopped by you. Access revoked.", "Von dir gestoppt. Freigabe widerrufen."),
        PlanEnd.Expired => L("Time limit reached. Access expired.", "Zeitlimit erreicht. Freigabe abgelaufen."),
        PlanEnd.ClientClosed => L("MCP connection closed. Access revoked.", "MCP-Verbindung getrennt. Freigabe widerrufen."),
        PlanEnd.DeviceLost => L("Emulator disconnected. Access revoked.", "Emulator getrennt. Freigabe widerrufen."),
        PlanEnd.Early => L("Test ended early. Access revoked.", "Test vorzeitig beendet. Freigabe widerrufen."),
        PlanEnd.Completed => L("Test plan completed. Access ended.", "Testplan abgeschlossen. Freigabe beendet."),
        _ => L("Test plan access revoked.", "Testplan-Freigabe widerrufen.")
    };

    UIElement EndedPlanView(PlanEnd reason, DateTimeOffset when)
    {
        var heading = H(PlanEndMessage(reason));
        AutomationProperties.SetAutomationId(heading, "PlanEnded");
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return Scroll(Stack(Card(
            Kicker(L("DEVELOPER TEST   /   LOCKED", "ENTWICKLERTEST   /   GESPERRT")), heading,
            Note(L("Ended at ", "Beendet um ") + when.LocalDateTime.ToString("HH:mm:ss") + "\n" +
                L("No client can continue this plan. To run another test, start a new local session and review it again.",
                    "Kein Client kann diesen Testplan fortsetzen. Für einen neuen Test eine lokale Sitzung starten und erneut prüfen.")),
            Row(Btn(L("Devices", "Geräte"), () => Navigate("devices"), true),
                Btn(L("Activity", "Aktivität"), () => Navigate("activity"))))));
    }
}
