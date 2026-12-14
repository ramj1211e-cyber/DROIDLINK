# DROIDLINK auf Deutsch

**Give your AI a smartphone.** DROIDLINK verbindet Windows lokal mit einem Android-Gerät. Du kannst einen Test aufzeichnen und ein KI-Programm über MCP einzelne Aktionen anfragen lassen. Die erste Version 0.1.0 ist eine frühe Veröffentlichung für Testgeräte.

## Installation

1. Installiere auf Windows x64 die [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) für x64. Lade die [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools) für Windows und entpacke den vollständigen Ordner.
2. Lade die MSI, die Demo-APK und SHA256SUMS.txt aus den [Releases](https://github.com/ramj1211e-cyber/DROIDLINK/releases). Vergleiche in PowerShell die Prüfsumme über `Get-FileHash .\DROIDLINK-0.1.0-win-x64.msi`. Der Installer besitzt keine kommerzielle Code-Signatur. Bei abweichendem Hash abbrechen. Alternativ die ZIP vollständig entpacken und DroidLink.Desktop.exe starten.
3. DROIDLINK im Startmenü öffnen. Unter **Einstellungen** Deutsch und bei Bedarf **adb.exe** aus platform-tools wählen.
4. Am Testgerät unter Einstellungen → Telefoninfo siebenmal auf Buildnummer tippen. Bei Samsung zuerst Softwareinformationen öffnen. In den Entwickleroptionen USB-Debugging aktivieren. Mit einem Datenkabel verbinden, den Computer prüfen und den Debugging-Dialog am Telefon bestätigen.
5. Bei WLAN ab Android 11 im privaten Netz „Debugging über WLAN“ einschalten. **Einrichtung** öffnen. Unter „Mit Kopplungscode koppeln“ IP und Port sowie den sechsstelligen Code übernehmen. Danach die Adresse mit dem **anderen Port** aus der WLAN-Debugging-Hauptansicht unter Verbinden eingeben. Keine Freigaben am Router konfigurieren.
6. Unter **Geräte** das gewünschte Gerät wählen. In **Entwicklung** die Demo-APK auswählen, Hash und Dateipfad kontrollieren und Installation bestätigen. Unter Geräte neu auswählen. Für **org.droidlink.demo** die lokale Sitzung starten. **App öffnen**, dann **Vorschau starten**.

## Erster Test

Unter **Community** den Ablauf **Offline registration** öffnen. Alle acht Schritte lesen. Unter **Automationen** prüfen und starten, die einzelnen Aktionen am PC nur bei passender Ansicht erlauben. Die Demo weist zuerst einen leeren Namen ab. Anschließend wird Nova42 eingegeben. Die letzte Prüfung erwartet „Registration passed“. Namen sind erfunden, die Demo hat keine Netzwerkberechtigung.

Für eigene Abläufe auf **Schritte aufnehmen** klicken. In der aktiven Vorschau klicken und ziehen. Ein Android-Textfeld antippen, einfachen ASCII-Testtext am PC eingeben und senden. Aufnahme beenden, Schritte prüfen und speichern. Lokale Abläufe stehen unter Community. Über Export entsteht eine JSON-Datei. Der Editor nutzt eindeutige Selektoren wie `label:register`. `assert` prüft ein Element, `when` überspringt einen Schritt bei fehlendem Element. `wait` wartet in Millisekunden. Wiederholungen sind nur für Beobachtungen erlaubt. Mit Start in Minuten ist ein einmaliger verzögerter Start innerhalb der Sitzung möglich.

**Entwicklung** zeigt die installierte Version, SHA-256, verfügbare CPU- und RAM-Daten sowie gefilterte Protokolle. Nur anonymisierte Berichte teilen. Zwei gleich große PNGs lassen sich vergleichen. Für flüssiges Spiegeln und MKV-Aufnahme optional [scrcpy](https://github.com/Genymobile/scrcpy) separat installieren. Das Fenster erlaubt manuelle Kontrolle des ganzen Geräts. Benachrichtigungen vorher ausblenden.

## Codex und Freigaben

Im Bereich **Agenten** den angezeigten Befehl kopieren, in PowerShell ausführen und Codex neu starten. Jede gewünschte Berechtigung einzeln auswählen. Alle lokalen MCP-Clients teilen diese Berechtigungen. Beispielauftrag „Öffne die freigegebene DROIDLINK-Demo. Prüfe das Formular zunächst ohne Namen, gib dann Nova42 ein und verifiziere die Erfolgsmeldung.“ Aktionen am Gerät prüfen und am PC bestätigen. Mit `codex mcp remove droidlink` die Integration wieder entfernen.

Optional die Mobile-APK installieren. Am PC Mobile-Freigabe anfordern, App und sechs Zeichen auf beiden Geräten vergleichen, zuerst am Gerät bestätigen und dann am PC. Die Begleit-App kann die Freigabe widerrufen. Auf dem PC beendet **Stopp** oder **Esc** im DROIDLINK-Fenster die Sitzung. Bereits ausgelöste Aktionen können ihre Wirkung behalten. Bei Verbindungsverlust, Wechsel oder Ablauf erneut auswählen. USB-Debugging nach Gebrauch deaktivieren und bei Bedarf Computerautorisierungen widerrufen.

Bei Anfragen nach Bildschirmfoto, UI-Struktur oder Log zeigt die Desktop-App das Ergebnis vor der Weitergabe in einer zweiten Abfrage. Vollständig durchsehen und bei privaten Inhalten ablehnen.

## Grenzen und Hilfe

- Kein Gerät sichtbar? Datenkabel, Hersteller-Treiber, Debugging-Dialog und ADB-Pfad prüfen. Bei „offline“ neu verbinden.
- Andere App, Sperrbildschirm oder Systemdialog? Am Gerät selbst prüfen und zur freigegebenen App zurückkehren. Keine Sperren umgehen.
- Screenshots können Benachrichtigungen und Protokolle private Daten enthalten. Cloud-Anbieter erhalten freigegebene Inhalte nach ihren jeweiligen Bedingungen. Kein Passwort, keine Zahlung und keine echten Nutzerdaten für Tests verwenden.
- ADB vertraut dem Computer. Ein Agent mit eigenem Shell-Zugriff kann unabhängig von DROIDLINK handeln. Nur in einer isolierten Testumgebung nutzen.
- Die Oberfläche ist zweisprachig. Technische Diagnosen, Protokollnamen, die Demo und einige Fehlermeldungen bleiben englisch. Windows x64 ist das geprüfte Ziel. Details in [Testnachweisen](verification.md) und [Build-Anleitung](build.md).

Deinstallation über Windows → Apps. Portable Version durch Entfernen des eigenen Programmordners deinstallieren. Lokale Berichte und Einstellungen bleiben in `%LOCALAPPDATA%\DroidLink`. Demo und Mobile lassen sich auf Android getrennt entfernen.
