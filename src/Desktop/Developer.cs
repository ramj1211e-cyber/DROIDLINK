using System.IO.Compression;
using System.Security.Cryptography;

namespace DroidLink.Desktop;

public partial class MainWindow
{
    bool allowInstall;
    string? apk, apkHash;
    string VersionLog => Path.Combine(Home, "installs.jsonl");
    async Task<Outcome> InstallSelected(CancellationToken ct, Origin source = Origin.Manual)
    {
        var target = Target;
        var file = apk;
        var digest = apkHash;
        if (file == null || digest == null)
            throw new LinkException("Select an APK first.");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(actions.Token, ct);
        Log(new(DateTimeOffset.Now, source, "install", "requested"));
        if (!await Ask(L("Install or update this APK?", "Diese APK installieren oder aktualisieren?"),
            $"{source}   /   {target.Device.Model}\n{file}\nSHA-256\n{digest}\n\n" +
            L("Only install builds you trust. This can replace an existing package and change app data.",
            "Nur vertraute Builds installieren. Kann eine vorhandene App ersetzen und App-Daten ändern."), cancel.Token))
            throw new LinkException("Installation denied.");
        if (source == Origin.Agent)
            await Current.Revalidate(cancel.Token);
        await target.Install(file, digest, cancel.Token);
        File.AppendAllText(VersionLog, Wire.Encode(new
        {
            time = DateTimeOffset.UtcNow,
            sha256 = digest,
            model = target.Device.Model
        }) + "\n");
        Log(new(DateTimeOffset.Now, source, "install", "completed"));
        apps = await target.Apps(cancel.Token);
        Notify(L("APK installed. Check its version or select it in Devices.", "APK installiert. Version prüfen oder unter Geräte wählen."));
        return new("Installed SHA-256 " + digest);
    }
    static (double Percent, BitmapSource Heat) Compare(BitmapSource first, BitmapSource second)
    {
        int w = first.PixelWidth, h = first.PixelHeight;
        if (w != second.PixelWidth || h != second.PixelHeight || w * h > 20000000 || w > 16384 || h > 16384)
            throw new LinkException("Use identical dimensions up to 20 megapixels.");
        byte[] Pixels(BitmapSource source)
        {
            var pixels = new byte[checked(w * h * 4)];
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, w * 4, 0);
            return pixels;
        }
        var a = Pixels(first);
        var b = Pixels(second);
        int changed = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            bool delta = a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2] || a[i + 3] != b[i + 3];
            if (delta)
                changed++;
            a[i] = (byte)(delta ? 95 : 38);
            a[i + 1] = (byte)(delta ? 68 : 29);
            a[i + 2] = (byte)(delta ? 255 : 19);
            a[i + 3] = 255;
        }
        return (100.0 * changed / (w * h), BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, a, w * 4));
    }
    static void ExportPng(BitmapSource source, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var file = File.Create(path);
        encoder.Save(file);
    }
    UIElement LabView()
    {
        var details = Input();
        details.IsReadOnly = true;
        details.AcceptsReturn = true;
        details.Height = 246;
        details.TextWrapping = TextWrapping.Wrap;
        details.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        details.FontFamily = new("Consolas");
        details.FontSize = 13;
        var chosen = Note(apk == null ? L("Choose a trusted APK. Android enforces signing and version rules.", "Vertraute APK wählen. Android prüft Signatur und Version.") : Path.GetFileName(apk) + "\n" + apkHash);
        var heat = new Image { MaxHeight = 255, Stretch = Stretch.Uniform };
        var percent = Note(L("Choose a baseline and a second PNG at the same resolution.", "Referenz und zweites PNG mit gleicher Auflösung wählen."));
        return Scroll(Split(Stack(Card(Kicker("APK   /   ANDROID"), H(L("Builds", "Builds")), chosen,
            Row(Do(L("Select APK", "APK auswählen"), async () =>
            {
                if (Pick("Android|*.apk") is not { } path)
                    return;
                string hash = await Phone.Digest(path);
                apk = path;
                apkHash = hash;
                chosen.Text = Path.GetFileName(path) + "\n" + hash;
            }), Do(L("Install", "Installieren"), async () => await InstallSelected(actions.Token), true)),
            Row(Btn(L("History", "Verlauf"), () => details.Text = File.Exists(VersionLog) ? string.Join("\n", File.ReadLines(VersionLog).TakeLast(50)) : "—"),
                Do(L("Installed version", "Installierte Version"), async () => details.Text = Wire.Encode(await Target.Version(Current.App, Current.Token), true)))),
            Card(Kicker("REGRESSION   /   PNG"), H(L("Visual comparison", "Bildvergleich")), percent,
                Row(Btn(L("Compare two images", "Zwei Bilder vergleichen"), () =>
                {
                    if (Pick("Baseline|*.png") is not { } first || Pick("Candidate|*.png") is not { } second)
                        return;
                    var diff = Compare(LoadPng(File.ReadAllBytes(first)), LoadPng(File.ReadAllBytes(second)));
                    percent.Text = $"{diff.Percent:F4}% " + L("changed pixels", "veränderte Pixel");
                    heat.Source = diff.Heat;
                }), Btn(L("Export", "Exportieren"), () =>
                {
                    if (heat.Source is BitmapSource bmp && Save("PNG|*.png", "difference.png") is { } path)
                        ExportPng(bmp, path);
                })), heat)),
            Card(Kicker(L("DIAGNOSTICS", "DIAGNOSE")), H(selectedApp == "" ? L("Select an app", "App auswählen") : selectedApp),
                Note(L("CPU, memory and recent logcat for this app UID, including crashes when available. Review logs before sharing.",
                    "CPU, RAM und letzte Logcat-Einträge dieser App-UID inklusive verfügbarer Abstürze. Vor Weitergabe prüfen.")),
                Row(Do(L("Collect", "Erfassen"), async () => details.Text = (await Current.Execute(new("diagnose"), Origin.Manual)).Diagnostic, true),
                    Do(L("Launch", "Starten"), () => Manual(new("open"))), Do(L("Stop app", "App beenden"), () => Manual(new("close")))),
                details,
                Row(Btn(L("Export report", "Bericht exportieren"), () =>
                {
                    if (details.Text.Length != 0 && Save("ZIP|*.zip", "DROIDLINK-report.zip") is { } path)
                    {
                        using var stream = File.Create(path);
                        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
                        using var writer = new StreamWriter(zip.CreateEntry("diagnostics.txt").Open());
                        writer.Write(details.Text);
                    }
                }), Btn(L("Test runs", "Testläufe"), () => Navigate("reports"))),
                Btn(L("Open workflow editor", "Ablauf bearbeiten"), () => Navigate("automate"))), 1.04));
    }
}
