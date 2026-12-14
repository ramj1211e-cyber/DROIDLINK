# DROIDLINK auf Deutsch

**Funktioniert das Formular nach dem nächsten Update noch?** DROIDLINK verbindet Windows mit einem Android-Testgerät. Zeichne einen Ablauf auf, wiederhole ihn nach Änderungen und gib den Prüfbericht ans Team weiter. Oder lass Codex das Formular selbst untersuchen.

## Installation

1. Windows x64 und ein Testgerät oder einen Emulator bereithalten. MSI und Windows-ZIP enthalten .NET 10 bereits. Falls ADB fehlt, lade die [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools) von Google für Windows.
2. Lade die MSI, die Demo-APK und SHA256SUMS.txt aus den [Releases](https://github.com/ramj1211e-cyber/DROIDLINK/releases). Vergleiche in PowerShell die Prüfsumme über `Get-FileHash .\DROIDLINK-0.1.2-win-x64.msi`. Der Installer ist nicht signiert. Bei abweichendem Hash abbrechen. Alternativ die ZIP vollständig entpacken und DroidLink.Desktop.exe starten.
3. DROIDLINK im Startmenü öffnen. Unter **Einstellungen** Deutsch wählen. Fehlt ADB, unter **Geräte → ZIP wählen** die Google-ZIP auswählen. DROIDLINK prüft Version 37.0.3 und entpackt sie lokal. Bei neueren Versionen das vertrauenswürdige Archiv prüfen, vollständig entpacken und **adb.exe** auswählen.
4. Am Testgerät unter Einstellungen → Telefoninfo siebenmal auf Buildnummer tippen. Bei Samsung zuerst Softwareinformationen öffnen. In den Entwickleroptionen USB-Debugging aktivieren. Mit einem Datenkabel verbinden, den Computer prüfen und den Debugging-Dialog am Telefon bestätigen.
5. Bei WLAN ab Android 11 im privaten Netz „Debugging über WLAN“ einschalten. **Einrichtung** öffnen. Unter „Mit Kopplungscode koppeln“ IP und Port sowie den sechsstelligen Code übernehmen. Danach die Adresse mit dem **anderen Port** aus der WLAN-Debugging-Hauptansicht unter Verbinden eingeben. Keine Freigaben am Router konfigurieren.
6. Unter **Geräte** das gewünschte Gerät wählen. In **Entwicklung** die Demo-APK auswählen, Hash und Dateipfad kontrollieren und Installation bestätigen. Unter Geräte neu auswählen. Für **org.droidlink.demo** die lokale Sitzung starten. **App öffnen**, dann **Vorschau starten**.

## Erster Test

Unter **Community** den Ablauf **Offline registration** öffnen. Alle acht Schritte lesen. Unter **Automationen** prüfen und starten, die einzelnen Aktionen am PC nur bei passender Ansicht erlauben. Die Demo weist zuerst einen leeren Namen ab. Anschließend wird Nova42 eingegeben. Die letzte Prüfung erwartet „Registration passed“. Namen sind erfunden, die Demo hat keine Netzwerkberechtigung.

Für eigene Abläufe auf **Schritte aufnehmen** klicken. In der aktiven Vorschau klicken und ziehen. Ein Android-Textfeld antippen, einfachen ASCII-Testtext am PC eingeben und senden. Aufnahme beenden, Schritte prüfen und speichern. Lokale Abläufe stehen unter Community. Über Export entsteht eine JSON-Datei. Der Editor nutzt eindeutige Selektoren wie `label:register`. `assert` prüft ein Element, `when` überspringt einen Schritt bei fehlendem Element. `wait` wartet in Millisekunden. Wiederholungen sind nur für Beobachtungen erlaubt. Mit Start in Minuten ist ein einmaliger verzögerter Start innerhalb der Sitzung möglich.

**Entwicklung** zeigt die installierte Version, SHA-256, verfügbare CPU- und RAM-Daten sowie gefilterte Protokolle. Nur anonymisierte Berichte teilen. Zwei gleich große PNGs lassen sich vergleichen. Für flüssiges Spiegeln und MKV-Aufnahme optional [scrcpy](https://github.com/Genymobile/scrcpy) separat installieren. Das Fenster erlaubt manuelle Kontrolle des ganzen Geräts. Benachrichtigungen vorher ausblenden.

## Testläufe vergleichen

Unter **Berichte** einen abgeschlossenen Lauf auswählen und **Als Referenz festlegen** anklicken. Die Funktion erscheint ab zwei gespeicherten Läufen. Einen zweiten Lauf derselben App und Ablaufversion auswählen. Der Vergleich zeigt neue Fehler, behobene Fehler und nicht mehr ausgeführte Schritte an. Auch ein bestandener Lauf kann Schritte übersprungen haben. **Referenz entfernen** beendet den Vergleich. Die Berichte bleiben unverändert, ein Gerät ist nicht nötig. Für externe Dateien gibt es den [Offline-Vergleich per CLI](cli.md#compare-two-runs-offline).

## Codex und Freigaben

Im Bereich **Agenten** den angezeigten Befehl kopieren, in PowerShell ausführen und Codex neu starten. Jede gewünschte Berechtigung einzeln auswählen. Alle lokalen MCP-Clients teilen die normalen Freigaben. Der experimentelle Entwickler-Testplan ist an eine einzelne Verbindung gebunden. Beispielauftrag „Öffne die freigegebene DROIDLINK-Demo. Prüfe das Formular zunächst ohne Namen, gib dann Nova42 ein und verifiziere die Erfolgsmeldung.“ Aktionen am Gerät prüfen und am PC bestätigen. Mit `codex mcp remove droidlink` die Integration wieder entfernen.

Optional die Mobile-APK installieren. Am PC Mobile-Freigabe anfordern, App und sechs Zeichen auf beiden Geräten vergleichen, zuerst am Gerät bestätigen und dann am PC. Die Begleit-App kann die Freigabe widerrufen. Auf dem PC beendet **Stopp** oder **Esc** im DROIDLINK-Fenster die Sitzung. Bereits ausgelöste Aktionen können ihre Wirkung behalten. Bei Verbindungsverlust, Wechsel oder Ablauf erneut auswählen. USB-Debugging nach Gebrauch deaktivieren und bei Bedarf Computerautorisierungen widerrufen.

Bei Anfragen nach Bildschirmfoto, UI-Struktur oder Log zeigt die Desktop-App das Ergebnis vor der Weitergabe in einer zweiten Abfrage. Vollständig durchsehen und bei privaten Inhalten ablehnen.

## Ein Auftrag mit festen Grenzen

Auf einem isolierten Emulator mit der Demo aus dem Release die lokale Sitzung starten. Unter **Autonomie** die Aktionen auswählen, zum Beispiel fünf Minuten und 20 Aktionen einstellen. Freigabe prüfen und nur einen vertrauenswürdigen Client öffnen. Auf dem entsperrten Startbildschirm oder in der Demo beginnen.

> Nutze nur DROIDLINK. Lies die Freigabe, öffne die Demo und prüfe das leere Formular. Bestätige den genauen Fehler, tippe das Namensfeld an und probiere einen freigegebenen Testnamen. Prüfe danach den genauen Statustext.

Codex prüfte im Test „Use 3 to 24 letters or digits“, wählte Nova42 und bestätigte „Registration passed“. Die Demo erstellt kein Konto. Bei eigenen Apps lassen sich vorab ausgewählte Testmerkmale auf Vorhandensein prüfen. Außerhalb der geprüften Demo und des folgenden Entwickler-Testplans sind für Eingaben Einzelbestätigungen nötig. Unter **Berichte** lassen sich Workflow-Ergebnisse als JSON und JUnit zusammenfassen. Die KI-Sitzung selbst erscheint im Aktivitätsprotokoll.

**Experimentell ab 0.1.2:** Mit einem [Entwickler-Testplan](https://github.com/ramj1211e-cyber/DROIDLINK/blob/main/docs/test-apps.md) kannst du deine eigene, nur für Tests gebaute App auf einem isolierten Emulator prüfen. Die App legt die Abfolge von Zustandsprüfungen und Schaltflächen fest. Desktop und CLI müssen aus demselben Build stammen. Lass deinen vertrauten MCP-Client zuerst `devices` aufrufen. Auch ohne Freigabe zeigt die Antwort eine Kennung. Gib sie unter **Autonomie** ein, wähle die lokale Test-APK aus und bestätige Verbindung, Gerät, Prüfsumme und vollständigen Ablauf. Nur diese offene Verbindung erhält Zugriff. Trennen, Stopp oder Ablauf beendet ihn. Ein neu gestarteter Client braucht eine neue Prüfung. Das funktioniert nicht auf einem echten Smartphone, mit fremden Apps oder für freie Texteingaben. Nach der letzten Prüfung endet die Freigabe automatisch.

## Grenzen und Hilfe

- Kein Gerät sichtbar? Datenkabel, Hersteller-Treiber, Debugging-Dialog und ADB-Pfad prüfen. Bei „offline“ neu verbinden.
- Andere App, Sperrbildschirm oder Systemdialog? Am Gerät selbst prüfen und zur freigegebenen App zurückkehren. Keine Sperren umgehen.
- Screenshots können Benachrichtigungen und Protokolle private Daten enthalten. Cloud-Anbieter erhalten freigegebene Inhalte nach ihren jeweiligen Bedingungen. Kein Passwort, keine Zahlung und keine echten Nutzerdaten für Tests verwenden.
- ADB vertraut dem Computer. Ein Agent mit eigenem Shell-Zugriff kann unabhängig von DROIDLINK handeln. Nur in einer isolierten Testumgebung nutzen.
- Die Oberfläche ist zweisprachig. Technische Diagnosen, Protokollnamen, die Demo und einige Fehlermeldungen bleiben englisch. Windows x64 ist das geprüfte Ziel. Details in [Testnachweisen](verification.md) und [Build-Anleitung](build.md).

Deinstallation über Windows → Apps. Portable Version durch Entfernen des eigenen Programmordners deinstallieren. Lokale Berichte und Einstellungen bleiben in `%LOCALAPPDATA%\DroidLink`. Demo und Mobile lassen sich auf Android getrennt entfernen.
