namespace DroidLink.Desktop;

public partial class MainWindow
{
    List<Step> steps = [];
    string workflowApp = "", workflowName = "Android test";
    string Reports => Path.Combine(Home, "reports");
    void LoadFlow(string path)
    {
        var f = Flow.Load(path);
        steps = f.Steps;
        workflowName = f.Name;
        workflowApp = f.App;
        recording = false;
        Navigate("automate");
        Notify(L("Review each step before running.", "Vor dem Start jeden Schritt prüfen."));
    }
    Flow Plan() => new Flow(1, workflowName, workflowApp == "" ? selectedApp : workflowApp, steps.ToList()).Validate();
    UIElement FlowView()
    {
        var title = Input(workflowName);
        title.TextChanged += (_, _) => workflowName = title.Text;
        var list = List(249);
        void RefreshSteps(int i)
        {
            list.ItemsSource = steps.Select((s, n) => $"{n + 1:00}     {s}").ToList();
            list.SelectedIndex = i;
            if (i >= 0)
                list.ScrollIntoView(list.SelectedItem);
        }
        var ops = List(124);
        ops.ItemsSource = Step.Operations;
        ops.SelectedIndex = 0;
        var selector = Input();
        var value = Input();
        var points = Input();
        var ms = Input("0");
        var when = Input();
        var retry = Input("0");
        var resume = Toggle(L("Continue on failure", "Bei Fehler fortfahren"));
        void SetFields()
        {
            var op = ops.SelectedItem as string;
            selector.IsEnabled = op is "tap" or "assert";
            value.IsEnabled = op == "text";
            points.IsEnabled = op is "tap" or "swipe";
            ms.IsEnabled = op is "wait" or "swipe";
            retry.IsEnabled = op is "assert" or "inspect" or "screenshot" or "diagnose";
            if (!selector.IsEnabled)
                selector.Clear();
            if (!value.IsEnabled)
                value.Clear();
            if (!points.IsEnabled)
                points.Clear();
            if (!ms.IsEnabled)
                ms.Text = "0";
            else if (ms.Text == "0")
                ms.Text = op == "wait" ? "1000" : "300";
            if (!retry.IsEnabled)
                retry.Text = "0";
        }
        ops.SelectionChanged += (_, _) => SetFields();
        SetFields();
        RefreshSteps(-1);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex is var i && i >= 0 && i < steps.Count)
            {
                var s = steps[i];
                ops.SelectedItem = s.Op;
                ops.ScrollIntoView(s.Op);
                selector.Text = s.Target ?? "";
                value.Text = s.Value ?? "";
                points.Text = string.Join(",", s.Points ?? []);
                ms.Text = s.Ms.ToString();
                when.Text = s.When ?? "";
                retry.Text = s.Retries.ToString();
                resume.IsChecked = s.ContinueOnError;
            }
        };
        static string? Field(TextBox box) => box.Text.Length > 0 ? box.Text : null;
        Step Edit()
        {
            var step = new Step((string)ops.SelectedItem, Field(selector), Field(value), Field(points)?.Split(',').Select(int.Parse).ToArray(),
                int.Parse(ms.Text), Field(when), int.Parse(retry.Text), resume.IsChecked == true);
            step.Validate();
            return step;
        }
        void Shift(int d)
        {
            int i = list.SelectedIndex, j = i + d;
            if (i < 0 || j < 0 || j >= steps.Count)
                return;
            (steps[i], steps[j]) = (steps[j], steps[i]);
            RefreshSteps(j);
        }
        var delay = Input("0");
        var count = Input("1");
        var gap = Input("0");
        count.TextChanged += (_, _) =>
        {
            if (int.TryParse(count.Text, out int times))
            {
                if (times == 1)
                    gap.Text = "0";
                else if (times > 1 && gap.Text == "0")
                    gap.Text = "30";
            }
        };
        async Task Run()
        {
            if (busyRun || mirror is { HasExited: false })
                throw new LinkException(L("Stop other runs and mirroring first.", "Lauf und Spiegelung zuerst beenden."));
            var grant = Current;
            var plan = Plan();
            if (plan.App != grant.App)
                throw new LinkException(L("App mismatch.", "Andere App freigegeben."));
            if (!int.TryParse(delay.Text, out int minutes) || !int.TryParse(count.Text, out int repeats)
                || !int.TryParse(gap.Text, out int seconds))
                throw new LinkException(L("Use whole numbers for the schedule.", "Ganze Zahlen für die Zeitplanung eingeben."));
            var schedule = new RunSchedule(minutes, repeats, seconds);
            if (DateTimeOffset.UtcNow + schedule.MinimumDuration() >= grant.Expires)
                throw new LinkException(L("Choose a start within this session.", "Start innerhalb der Sitzung wählen."));
            if (!await Ask(L("Run this workflow?", "Diesen Ablauf starten?"),
                $"{grant.Phone.Device.Model}   /   +{minutes} min   /   {repeats} ×   /   {seconds} s\n" + Wire.Encode(plan, true), grant.Token))
                return;
            busyRun = true;
            try
            {
                Notify(L("Scheduled. Keep this window open.", "Geplant. Fenster geöffnet lassen."));
                string folder = Path.Combine(Reports, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6]);
                var runs = await schedule.Run(grant, plan, folder, n => Notify($"{plan.Name}   ·   {n} / {repeats}"));
                bool passed = runs.Count == repeats && runs.All(x => x.Passed);
                Notify((passed ? L("Passed", "Bestanden") : L("Failed or stopped", "Fehler oder Stopp")) + $"   ·   {runs.Count} / {repeats}   ·   " + L("Reports", "Berichte"));
                if (page == "automate" && session == grant)
                    Navigate("reports");
            }
            finally { busyRun = false; }
        }
        return Split(Scroll(Stack(Card(Kicker(workflowApp == "" ? (selectedApp == "" ? "WORKFLOW   /   V1" : selectedApp) : workflowApp),
            title, list,
            Row(Btn("↑", () => Shift(-1)), Btn("↓", () => Shift(1)),
                Btn(L("Remove", "Entfernen"), () => { if (list.SelectedIndex is var i && i >= 0) { steps.RemoveAt(i); RefreshSteps(-1); } }),
                Do(L("New", "Neu"), async () =>
                {
                    if (steps.Count != 0 && !await Ask(L("Discard steps?", "Schritte verwerfen?"), workflowName, actions.Token))
                        return;
                    steps = [];
                    workflowApp = selectedApp;
                    workflowName = "Android test";
                    Navigate("automate");
                })),
            Row(Btn(L("Save", "Speichern"), () =>
            {
                var f = Plan();
                var name = Guid.NewGuid().ToString("N")[..8] + ".json";
                f.Save(Path.Combine(Library, name));
                Notify(L("Saved in Community → Local", "Unter Community → Lokal gespeichert"));
            }, true), Btn(L("Import", "Importieren"), () => { if (Pick("Workflow|*.json") is { } path) LoadFlow(path); }),
                Btn(L("Export", "Exportieren"), () => { if (Save("Workflow|*.json", "flow.json") is { } path) Plan().Save(path); }))),
            Card(H(L("Run locally", "Lokal ausführen")),
                Split(Stack(Txt(L("Start in minutes", "Start in Minuten")), delay),
                    Split(Stack(Txt(L("Runs", "Läufe")), count), Stack(Txt(L("Gap (s)", "Pause (s)")), gap), 1), .75),
                Row(Do(L("Review & run", "Prüfen & starten"), Run, true), Btn(L("Reports", "Berichte"), () => Navigate("reports"))),
                Note(L("Up to 10 runs in this session. Each step needs approval. A failure ends the series.",
                    "Bis zu 10 Läufe in der Sitzung. Jeden Schritt bestätigen. Ein Fehler beendet die Serie."))))),
            Scroll(Card(H(L("Step editor", "Schritt bearbeiten")), ops,
                Row(Btn(L("Add", "Hinzufügen"), () =>
                {
                    if (steps.Count >= 100)
                        throw new LinkException("100 steps maximum.");
                    steps.Add(Edit());
                    if (workflowApp == "")
                        workflowApp = selectedApp;
                    RefreshSteps(steps.Count - 1);
                }, true), Btn(L("Replace", "Ersetzen"), () => { if (list.SelectedIndex is var i && i >= 0) { steps[i] = Edit(); RefreshSteps(i); } })),
                Txt(L("Target · id:, label: or text:", "Ziel · id:, label: oder text:")), selector,
                Txt(L("Input text · never use secrets", "Eingabe · keine Geheimnisse")), value,
                Txt(L("Fallback · x,y or x,y,x2,y2", "Ersatz · x,y oder x,y,x2,y2")), points,
                Split(Stack(Txt(L("Duration (ms)", "Dauer (ms)")), ms), Stack(Txt(L("Retries (0–3)", "Versuche (0–3)")), retry)),
                Txt(L("Only if visible · selector", "Nur wenn sichtbar · Selektor")), when, resume,
                Note(L("Retries apply to checks and observations only. Wait 1–30000 ms, swipe 50–3000 ms.",
                    "Wiederholungen nur für Prüfungen und Beobachtungen. Wartezeit 1–30000 ms, Wischen 50–3000 ms.")))), 1.32);
    }
    UIElement LibraryView()
    {
        StackPanel Section(string title, string folder)
        {
            var box = Stack(H(title));
            if (Directory.Exists(folder))
                foreach (var path in Directory.GetFiles(folder, "*.json").Order())
                {
                    try
                    {
                        var f = Flow.Load(path);
                        box.Children.Add(Card(Kicker($"V1   /   {f.Steps.Count} " + L("STEPS", "SCHRITTE")), H(f.Name), Note(f.App),
                            Btn(L("Review workflow", "Ablauf prüfen"), () => LoadFlow(path))));
                    }
                    catch (Exception e) { box.Children.Add(Note(Path.GetFileName(path) + " · " + e.Message)); }
                }
            if (box.Children.Count == 1)
                box.Children.Add(Note(L("Save a workflow in Automations to see it here.", "Unter Automationen speichern, um Abläufe hier zu sehen.")));
            return box;
        }
        return Scroll(Stack(Card(Kicker("GITHUB   /   DROIDLINK"), H(L("Workflow library", "Workflow-Bibliothek")),
            Note(L("Bundled examples and local files. Inspect unfamiliar workflows, including typed text and screenshots.",
                "Mitgelieferte Beispiele und lokale Dateien. Fremde Abläufe inklusive Texte und Fotos vorab prüfen.")),
            Row(Btn("GitHub ↗", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/ramj1211e-cyber/DROIDLINK/tree/main/community") { UseShellExecute = true }), true),
                Btn(L("Open folder", "Ordner öffnen"), () => Folder(Library)))),
            Split(Section(L("Examples", "Beispiele"), Community), Section(L("Local", "Lokal"), Library), 1)));
    }
}
