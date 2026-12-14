namespace DroidLink.Desktop;

public partial class MainWindow
{
    sealed record ActiveSeries(Flow Plan, RunSchedule Schedule, CancellationTokenSource Stop)
    {
        public ScheduleProgress Progress { get; set; } = new(SchedulePhase.Waiting, Schedule.Count, 0, TimeSpan.FromMinutes(Schedule.DelayMinutes));
        public TextBlock? Readout { get; set; }
    }
    ActiveSeries? activeSeries;

    string Describe(SchedulePreview preview)
    {
        string offsets = string.Join("  ·  ", preview.EarliestStarts.Select(t => $"+{t.TotalSeconds:0.###} s"));
        return L("Earliest starts after approval: ", "Früheste Starts nach Freigabe: ") + offsets + "\n" +
            L("Minimum duration: ", "Mindestdauer: ") + $"{preview.MinimumDuration.TotalSeconds:0.###} s " +
            L("plus actions and approvals.", "zzgl. Aktionen und Bestätigungen.");
    }

    UIElement ScheduleCard(out Action refreshPreview)
    {
        var delay = Input("0");
        var count = Input("1");
        var gap = Input("0");
        var preview = Note("");
        string delayName = L("Start in minutes", "Start in Minuten");
        string countName = L("Runs", "Läufe");
        string gapName = L("Gap (s)", "Pause (s)");
        System.Windows.Automation.AutomationProperties.SetName(delay, delayName);
        System.Windows.Automation.AutomationProperties.SetName(count, countName);
        System.Windows.Automation.AutomationProperties.SetName(gap, gapName);
        RunSchedule Read()
        {
            if (!int.TryParse(delay.Text, out int minutes) || !int.TryParse(count.Text, out int repeats)
                || !int.TryParse(gap.Text, out int seconds))
                throw new LinkException(L("Use whole numbers for the schedule.", "Ganze Zahlen für die Zeitplanung eingeben."));
            var schedule = new RunSchedule(minutes, repeats, seconds);
            try { schedule.MinimumDuration(); }
            catch (LinkException) when (prefs.German)
            {
                throw new LinkException("0–14 Minuten, 1–10 Läufe. Pause: 0 s bei einem Lauf, sonst 1–300 s.");
            }
            return schedule;
        }
        void RefreshPreview()
        {
            try
            {
                var schedule = Read();
                preview.Text = steps.Count == 0 ? L("Add or import steps to preview the schedule.", "Für die Vorschau Schritte hinzufügen oder importieren.")
                    : Describe(schedule.Preview(Plan()));
            }
            catch (LinkException e) { preview.Text = e.Message; }
        }
        refreshPreview = RefreshPreview;
        delay.TextChanged += (_, _) => RefreshPreview();
        gap.TextChanged += (_, _) => RefreshPreview();
        count.TextChanged += (_, _) =>
        {
            if (int.TryParse(count.Text, out int times))
            {
                if (times == 1)
                    gap.Text = "0";
                else if (times > 1 && gap.Text == "0")
                    gap.Text = "30";
            }
            RefreshPreview();
        };
        return Card(H(L("Run locally", "Lokal ausführen")),
            Split(Stack(Txt(delayName), delay), Split(Stack(Txt(countName), count), Stack(Txt(gapName), gap), 1), .75),
            preview,
            Row(Do(L("Review & run", "Prüfen & starten"), () => StartSeries(Read()), true),
                Btn(L("Reports", "Berichte"), () => Navigate("reports"))),
            Note(L("Up to 10 runs in this session. Each step needs approval. A failure ends the series.",
                "Bis zu 10 Läufe in der Sitzung. Jeden Schritt bestätigen. Ein Fehler beendet die Serie.")));
    }

    string SeriesStatus(ScheduleProgress p) => p.Phase switch
    {
        SchedulePhase.Waiting => L($"Waiting {p.Delay.TotalSeconds:0} s. Runs left: {p.Remaining}.",
            $"Wartezeit: {p.Delay.TotalSeconds:0} s. Verbleibende Läufe: {p.Remaining}."),
        SchedulePhase.Running => L($"Run {p.ReportsWritten + 1} of {p.Count}. Queued: {p.Remaining - 1}.",
            $"Lauf {p.ReportsWritten + 1} von {p.Count}. Danach noch: {p.Remaining - 1}."),
        SchedulePhase.InsufficientTime => L("Stopped: not enough session time left.", "Gestoppt: Die restliche Sitzungszeit reicht nicht aus."),
        _ => L("Reports saved: ", "Gespeicherte Berichte: ") + $"{p.ReportsWritten} / {p.Count}"
    };

    UIElement SeriesView(ActiveSeries running)
    {
        running.Readout = Txt(SeriesStatus(running.Progress), 16, "Accent", true);
        return Scroll(Card(Kicker(running.Plan.App), H(running.Plan.Name), running.Readout,
            Note(L("Keep this window open. The next run starts only after the previous run passes and the gap ends.",
                "Fenster geöffnet lassen. Der nächste Lauf startet erst nach einem erfolgreichen Lauf und der Pause.")),
            Row(Btn(L("Cancel series", "Serie abbrechen"), () =>
            {
                if (activeSeries == running)
                    running.Stop.Cancel();
            }), Btn(L("Reports", "Berichte"), () => Navigate("reports"))),
            Note(L("Cancelling keeps saved reports and does not revoke the session. Use Stop (Esc) to revoke all access.",
                "Der Abbruch erhält gespeicherte Berichte und beendet nicht die Sitzung. Stopp (Esc) widerruft alle Freigaben."))));
    }

    async Task StartSeries(RunSchedule schedule)
    {
        if (busyRun || mirror is { HasExited: false })
            throw new LinkException(L("Stop other runs and mirroring first.", "Lauf und Spiegelung zuerst beenden."));
        var grant = Current;
        var plan = Plan();
        if (plan.App != grant.App)
            throw new LinkException(L("App mismatch.", "Andere App freigegeben."));
        var preview = schedule.Preview(plan);
        void CheckTime()
        {
            if (preview.MinimumDuration >= grant.Expires - DateTimeOffset.UtcNow)
                throw new LinkException(L("Even the minimum duration exceeds the session. Shorten the schedule.",
                    "Die Sitzungszeit reicht nicht für die Mindestdauer. Zeitplan verkürzen."));
        }
        CheckTime();
        if (!await Ask(L("Run this workflow?", "Diesen Ablauf starten?"),
            $"{grant.Phone.Device.Model}   /   +{schedule.DelayMinutes} min   /   {schedule.Count} ×   /   {schedule.GapSeconds} s\n" +
            Describe(preview) + "\n\n" + Wire.Encode(plan, true), grant.Token) || grant != session || !grant.Active)
            return;
        CheckTime();
        using var stop = new CancellationTokenSource();
        var running = activeSeries = new ActiveSeries(plan, schedule, stop);
        busyRun = true;
        void Progress(ScheduleProgress p)
        {
            running.Progress = p;
            if (session != grant)
                return;
            var text = SeriesStatus(p);
            if (running.Readout != null)
                running.Readout.Text = text;
            Notify(text);
        }
        void Finish(string result)
        {
            if (session == grant)
                Notify(result + "   ·   " + L("Reports saved: ", "Gespeicherte Berichte: ") + $"{running.Progress.ReportsWritten} / {schedule.Count}");
        }
        try
        {
            Navigate("automate");
            string folder = Path.Combine(Reports, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6]);
            var runs = await schedule.RunWithProgress(grant, plan, folder, Progress, stop.Token);
            bool passed = runs.Count == schedule.Count && runs.All(x => x.Passed);
            Finish(running.Progress.Phase == SchedulePhase.InsufficientTime ? SeriesStatus(running.Progress)
                : stop.IsCancellationRequested ? L("Series cancelled", "Serie abgebrochen")
                : passed ? L("Passed", "Bestanden") : L("Failed or stopped", "Fehler oder Stopp"));
        }
        catch (OperationCanceledException) { Finish(L("Series stopped", "Serie gestoppt")); }
        finally
        {
            activeSeries = null;
            busyRun = false;
            if (page == "automate" && !life.IsCancellationRequested)
                Navigate(session == grant && running.Progress.ReportsWritten > 0 ? "reports" : "automate");
        }
    }
}
