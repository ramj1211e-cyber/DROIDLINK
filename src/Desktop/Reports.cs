using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace DroidLink.Desktop;

public partial class MainWindow
{
    static XElement AsJUnit(TestReport report)
    {
        static bool Failed(TestStep step) => step.Status is "failed" or "stopped";
        return new XElement("testsuite",
            new XAttribute("name", report.Name), new XAttribute("tests", report.Steps.Count),
            new XAttribute("failures", report.Steps.Count(Failed)),
            new XAttribute("skipped", report.Steps.Count(s => s.Status == "skipped")),
            report.Steps.Select(s => new XElement("testcase", new XAttribute("name", $"{s.Number} {s.Op}"),
                new XAttribute("classname", report.App),
                new XAttribute("time", s.ElapsedMs / 1000m),
                Failed(s) ? new XElement("failure", new XAttribute("message", s.Detail)) :
                s.Status == "skipped" ? new XElement("skipped") : null)));
    }

    static void ExportSummary(TestReport report, string path)
    {
        // Do not follow artifact paths in a local report or attach screen and log data automatically.
        using var output = File.Create(path);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create);
        void Write(string name, string data)
        {
            using var stream = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
            stream.Write(data);
        }
        Write("report.json", Wire.Encode(report, true));
        Write("junit.xml", AsJUnit(report).ToString());
    }

    string StepStatus(string status) => status switch
    {
        "passed" => L("Passed", "Bestanden"),
        "skipped" => L("Skipped", "Übersprungen"),
        "stopped" => L("Stopped", "Gestoppt"),
        "notRun" => L("Not reached", "Nicht erreicht"),
        _ => L("Failed", "Fehler")
    };

    UIElement ComparisonCard(TestReport baseline, TestReport candidate)
    {
        var title = Kicker(L("BASELINE → SELECTED RUN", "REFERENZ → GEWÄHLTER LAUF"));
        ReportComparison comparison;
        try { comparison = ReportComparison.Between(baseline, candidate); }
        catch (LinkException)
        {
            return Card(title, H(L("Runs do not match", "Läufe passen nicht zusammen")),
                Note(L("Choose completed runs of the same app and workflow with matching steps.",
                    "Abgeschlossene Läufe derselben App und desselben Ablaufs mit passenden Schritten wählen.")));
        }

        var verdict = H(comparison.Accepted
            ? L("Comparison passed", "Vergleich bestanden")
            : L("Review required", "Prüfung erforderlich"));
        verdict.Foreground = B(comparison.Accepted ? "Accent" : "StopInk");
        var changes = Stack();
        foreach (var s in comparison.Steps.Where(s => s.Change != "unchanged"))
        {
            string color = s.Change is "newFailure" or "lostCoverage" ? "StopInk" :
                s.Change is "recovered" or "newCoverage" ? "Accent" : "Ink";
            changes.Children.Add(Txt($"{s.Number:00}    {s.Op}    {StepStatus(s.BaselineStatus)} → {StepStatus(s.CandidateStatus)}",
                14, color, true));
        }
        if (changes.Children.Count == 0)
            changes.Children.Add(Txt(L("No step status changes.", "Kein Schrittstatus hat sich geändert.")));
        return Card(title, verdict,
            Note(L("New failures: ", "Neue Fehler: ") + comparison.NewFailures +
                L("   ·   Recovered: ", "   ·   Behoben: ") + comparison.Recoveries +
                L("   ·   Lost coverage: ", "   ·   Nicht mehr ausgeführt: ") + comparison.LostCoverage),
            Note(L("Check that both runs used the same workflow version. A newly skipped check needs review.",
                "Beide Läufe müssen dieselbe Ablaufversion verwenden. Neu übersprungene Schritte prüfen.")),
            changes);
    }

    UIElement ReportsView()
    {
        Directory.CreateDirectory(Reports);
        var list = List(390);
        var rows = new List<(TestReport Report, string Folder)>();
        int broken = 0;
        foreach (var dir in new DirectoryInfo(Reports).EnumerateDirectories()
            .Where(d => !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(d => d.LastWriteTimeUtc).Take(100))
        {
            var file = new FileInfo(Path.Combine(dir.FullName, "report.json"));
            if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                continue;
            try
            {
                rows.Add((TestReport.Load(file.FullName), dir.FullName));
            }
            catch (Exception e) when (e is IOException or LinkException or System.Text.Json.JsonException or UnauthorizedAccessException) { broken++; }
        }
        string Result(TestReport report) => report.Passed ? L("Passed", "Bestanden") : L("Failed or stopped", "Fehler oder Stopp");
        var detail = new ContentControl();
        var detailsScroll = Scroll(detail);
        var reference = new ContentControl();
        int baseline = -1;
        void SetBaseline(int index)
        {
            if (rows.Count < 2)
                return;
            baseline = index;
            if (index < 0)
                reference.Content = Row(Btn(L("Use as baseline", "Als Referenz festlegen"), () => SetBaseline(list.SelectedIndex)));
            else
            {
                var pinned = rows[index].Report;
                reference.Content = Stack(Kicker(L("BASELINE", "REFERENZ")),
                    Note($"{pinned.Started.LocalDateTime:G}   ·   {pinned.Name}\n" +
                        L("Select another run to compare.", "Zum Vergleichen einen anderen Lauf wählen.")),
                    Row(Btn(L("Clear baseline", "Referenz entfernen"), () => SetBaseline(-1))));
            }
            Show(list.SelectedIndex);
        }
        void Show(int index)
        {
            if (index < 0 || index >= rows.Count)
                return;
            var (report, folder) = rows[index];
            bool comparing = baseline >= 0 && baseline != index;
            var headline = H((comparing ? L("Run: ", "Lauf: ") : "") + Result(report));
            headline.Foreground = B(report.Passed ? "Accent" : "StopInk");
            var timeline = Stack();
            foreach (var s in report.Steps)
            {
                string state = StepStatus(s.Status);
                var color = s.Status is "failed" or "stopped" ? "StopInk" : s.Status == "passed" ? "Accent" : "Muted";
                timeline.Children.Add(Txt($"{s.Number:00}    {s.Op}    ·    {state}    ·    {s.ElapsedMs} ms    ·    {s.Attempts} ×", 14, color, true));
                timeline.Children.Add(Note(s.Detail + (s.Artifact == null ? "" : "   ·   " + s.Artifact)));
            }
            var comparison = new ContentControl();
            if (comparing)
                comparison.Content = ComparisonCard(rows[baseline].Report, report);
            detail.Content = Stack(comparison, Card(Kicker(report.App), headline,
                Note($"{report.Name}\n{report.Started.LocalDateTime:G}   ·   {report.Steps.Sum(x => (decimal)x.ElapsedMs) / 1000:F1} s"),
                Row(Btn(L("Export ZIP", "ZIP exportieren"), () =>
                {
                    if (Save("ZIP|*.zip", "DROIDLINK-run.zip") is { } path)
                        ExportSummary(report, path);
                }, true), Btn(L("Open run folder", "Laufordner öffnen"), () => Folder(folder))),
                Note(L("The ZIP includes JSON and JUnit XML. Review text before sharing. Screens and logs stay in the run folder.",
                    "Die ZIP enthält JSON und JUnit-XML. Texte vor der Weitergabe prüfen. Bilder und Logs bleiben im Laufordner."))),
                Card(H(L("Step results", "Schrittergebnisse")), timeline));
            detailsScroll.ScrollToTop();
        }
        SetBaseline(-1);
        list.ItemsSource = rows.Select(x => $"{x.Report.Started.LocalDateTime:G}   ·   {Result(x.Report)}\n{x.Report.Name}").ToList();
        list.SelectionChanged += (_, _) => Show(list.SelectedIndex);
        if (rows.Count > 0)
            list.SelectedIndex = 0;
        else
            detail.Content = Card(H(L("No reports yet", "Noch keine Berichte")),
            Note(L("Run the Offline registration workflow from Community. Your local results will appear here.",
                "Den Ablauf Offline registration unter Community starten. Die lokalen Ergebnisse erscheinen hier.")),
            Btn("Community", () => Navigate("community"), true));
        return Split(Scroll(Card(Kicker("JSON   /   JUNIT"), H(L("Recent test runs", "Letzte Testläufe")),
            Note(L("Up to 100 local runs, newest first.", "Bis zu 100 lokale Läufe, neueste zuerst.") +
                (broken > 0 ? L(" Unreadable reports: ", " Unlesbare Berichte: ") + broken : "")),
            reference, list, Row(Btn(L("Refresh", "Aktualisieren"), () => Navigate("reports")),
                Btn(L("All files", "Alle Dateien"), () => Folder(Reports))))), detailsScroll, .86);
    }
}
