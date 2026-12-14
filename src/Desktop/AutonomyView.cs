namespace DroidLink.Desktop;

public partial class MainWindow
{
    TextBlock? budget;
    UIElement AutonomyView()
    {
        if (session?.Active != true) return Locked();
        var scope = Current;
        if (scope.Autonomy is { } active)
        {
            journal = List(394);
            journal.ItemsSource = history;
            budget = H("");
            UpdateBadge();
            return Scroll(Split(Stack(
                Card(Kicker("MCP   /   " + L("AUTONOMY ON", "AUTONOMIE AKTIV")),
                    H(active.Registration ? L("Offline registration", "Offline-Registrierung") : L("Check markers", "Merkmale prüfen")),
                    Note(scope.Phone.Device.Model + "\n" + scope.App),
                    budget, Note(L("Expires at ", "Endet um ") + scope.Expires.LocalDateTime.ToString("HH:mm:ss")),
                    Note(string.Join("   ·   ", active.Operations)),
                    Btn(L("Stop and revoke", "Stoppen und widerrufen"), () => EmergencyClick(this, new()), true)),
                Card(H(L("Approved scope", "Freigabe")),
                    Note(string.Join("\n", active.Markers)),
                    Note(active.Operations.Contains("text") ? AutonomyGrant.TestNames : L("Text input disabled", "Texteingabe deaktiviert")))),
                Card(Kicker(L("ACTIVITY", "AKTIVITÄT")), H(L("Live actions", "Live-Aktionen")),
                    Note(L("Stop at any time with Esc in this window. Unexpected actions or screens end the grant.",
                        "Esc in diesem Fenster stoppt jederzeit. Unerwartete Aktionen oder Ansichten beenden die Freigabe.")),
                    journal), .9));
        }
        var demo = scope.App == Phone.Demo;
        var minutes = Input("5");
        var actionsLimit = Input("20");
        var launch = Toggle(L("Open the Lab once", "Lab einmal öffnen"), demo);
        var tap = Toggle(L("Tap Alias, Register and Reset", "Alias, Register und Reset antippen"), demo);
        var type = Toggle(L("Use synthetic aliases", "Testnamen eingeben"), demo);
        var mobile = Toggle(L("Require Mobile approval", "Mobile-Freigabe verlangen"), mobileNonce != "");
        mobile.IsEnabled = mobileNonce == "";
        var markers = Input();
        markers.Height = 90;
        markers.AcceptsReturn = true;
        markers.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var isolation = Toggle(L("This is an isolated test device with no private data.",
            "Dies ist ein isoliertes Testgerät ohne private Daten."));
        var settings = demo ? Stack(launch, tap, type, Note(AutonomyGrant.TestNames)) :
            Stack(Note(L("Keep the test app open. Enter up to 12 exact id: or label:droidlink.test. selectors, one per line.",
                "Test-App geöffnet lassen. Bis zu 12 genaue Selektoren mit id: oder label:droidlink.test. eingeben, einen pro Zeile.")), markers);
        tap.Unchecked += (_, _) => { type.IsChecked = false; type.IsEnabled = false; };
        tap.Checked += (_, _) => type.IsEnabled = true;
        var help = L("The pinned Lab can test the form and reset its temporary alias. Other test apps allow read-only checks of approved markers. No screenshots, coordinates, logs, arbitrary typing or installations.",
            "Das geprüfte Lab kann das Formular testen und den Testnamen zurücksetzen. Bei anderen Test-Apps werden nur freigegebene Merkmale geprüft. Keine Bilder, Koordinaten, Logs, freien Texte oder Installationen.");
        async Task Begin()
        {
            if (isolation.IsChecked != true || busyRun || mirror is { HasExited: false } || recording)
                throw new DeniedException(L("Confirm isolation and stop other operations first.", "Isolation bestätigen und andere Vorgänge beenden."));
            if (!int.TryParse(minutes.Text, out int duration) || !int.TryParse(actionsLimit.Text, out int maximum))
                throw new LinkException(L("Enter whole numbers.", "Ganze Zahlen eingeben."));
            var target = scope.Phone;
            var ct = scope.Token;
            var fingerprint = await target.Version(scope.App, ct);
            if (demo && fingerprint.Sha256.ToUpperInvariant() != AutonomyGrant.RegistrationHash)
                throw new DeniedException(L("Install the reviewed release demo for autonomous input.", "Für autonome Eingaben die geprüfte Demo aus dem Release installieren."));
            var grant = new AutonomyGrant(scope.App, fingerprint.Sha256, duration, maximum,
                launch.IsChecked == true, tap.IsChecked == true, type.IsChecked == true,
                markers.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            string? nonce = null;
            if (mobile.IsChecked == true)
            {
                nonce = await target.RequestMobile(scope.App, ct);
                if (!await Ask(L("Confirm on Android", "Auf Android bestätigen"),
                    $"{scope.App}   /   {nonce[..6]}\n" + L("Approve in Mobile, then return to the test app before continuing.",
                        "In Mobile bestätigen und danach vor dem Fortfahren zur Test-App zurückkehren."), ct)
                    || !await target.MobileActive(nonce, ct))
                    throw new DeniedException(L("Mobile approval absent.", "Mobile-Freigabe fehlt."));
            }
            var detail = $"{target.Device.Model}   /   {target.Device.Serial}\n{scope.App}\n{maximum} ×   /   {duration} min\n" +
                string.Join(", ", grant.Operations) + "\n" + string.Join(", ", grant.Markers) + "\n" +
                (grant.Operations.Contains("text") ? AutonomyGrant.TestNames + "\n" : "") +
                "SHA-256\n" + grant.Sha256 + "\n\n" +
                L("All local MCP clients can use this grant without individual prompts. Only approved test results can leave the desktop. Your provider may receive them. Keep one trusted client open.",
                    "Alle lokalen MCP-Clients dürfen diese Freigabe ohne Einzelabfrage nutzen. Nur freigegebene Testergebnisse können zum Anbieter gelangen. Nur einen vertrauten Client geöffnet lassen.");
            if (!await Ask(L("Authorize this test?", "Diesen Test freigeben?"), detail, ct)) return;
            ct.ThrowIfCancellationRequested();
            await ActivateAutonomy(scope, grant, nonce);
        }
        return Scroll(Split(Stack(
            Card(Kicker(L("ONE DEVICE   /   ONE APP", "EIN GERÄT   /   EINE APP")),
                H(demo ? L("Offline registration", "Offline-Registrierung") : L("Read-only app checks", "App nur prüfen")),
                Note(scope.Phone.Device.Model + "\n" + scope.App),
                Split(Stack(Txt(L("Minutes · 1–10", "Minuten · 1–10")), minutes),
                    Stack(Txt(L("Actions · 1–40", "Aktionen · 1–40")), actionsLimit), 1),
                settings, mobile)),
            Stack(Card(Kicker("MCP   /   " + L("OPTIONAL", "OPTIONAL")),
                H(L("Approve a limited task", "Auftrag begrenzen")), Note(help),
                Note(L("Use a single trusted MCP client. Start on the unlocked home screen or in the approved test app. Press Esc to stop.",
                    "Nur einen vertrauten MCP-Client verwenden. Auf dem entsperrten Startbildschirm oder in der Test-App beginnen. Esc stoppt.")),
                isolation, Do(L("Review limits", "Grenzen prüfen"), Begin, true)),
                Card(H(L("Connect a client", "Client verbinden")),
                    Btn(L("Agent setup", "Agenten einrichten"), () => Navigate("agents")))), 1.05));
    }

    async Task ActivateAutonomy(Session previous, AutonomyGrant grant, string? nonce)
    {
        if (previous != session || !previous.Active || busyRun || recording || mirror is { HasExited: false })
            throw new DeniedException("Session changed.");
        var target = previous.Phone;
        Revoke();
        selectedApp = grant.App;
        var ct = actions.Token;
        var limited = new Session(target, grant.App, grant.Operations, TimeSpan.FromMinutes(grant.Minutes),
            audit: Log, mobile: nonce == null ? null : token => target.MobileActive(nonce, token), autonomy: grant);
        try
        {
            await limited.CheckAutonomy(ct);
            ct.ThrowIfCancellationRequested();
            session = limited;
            agents = true;
            mobileNonce = nonce ?? "";
            Log(new(DateTimeOffset.Now, Origin.Agent, "autonomy", "granted"));
            Navigate("autonomy");
        }
        catch
        {
            limited.Dispose();
            Navigate("devices");
            throw;
        }
    }
}
