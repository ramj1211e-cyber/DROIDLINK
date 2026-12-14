using System.Diagnostics;
using System.Windows.Media.Effects;

namespace DroidLink.Desktop;

public partial class MainWindow
{
    CancellationTokenSource? preview;
    bool live;
    CancellationTokenSource? recordingScope;
    bool recording
    {
        get => recordingScope != null;
        set
        {
            if (value == recording) return;
            var old = recordingScope;
            recordingScope = value ? new() : null;
            old?.Cancel();
            old?.Dispose();
        }
    }
    Process? mirror;
    Image? display;
    TextBlock? feed;
    Button? previewButton, inspectButton;
    List<Element> nodes = [];
    Point? press;
    long pressedAt;
    static BitmapImage LoadPng(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = stream;
        img.EndInit();
        img.Freeze();
        return img;
    }
    async Task Manual(Step step, Session? expected = null)
    {
        if (expected != null && (session != expected || !expected.Active))
            return;
        var s = Current;
        var recordingAtStart = recordingScope;
        var result = await s.Execute(step, Origin.Manual, recordingAtStart?.Token ?? default);
        if (s != session || recordingAtStart != recordingScope)
            return;
        if (recording)
        {
            if (steps.Count >= 100)
            {
                recording = false;
                throw new LinkException("100 steps maximum.");
            }
            steps.Add(step);
            workflowApp = s.App;
            if (step is { Op: "tap", Target: { } selector } && !selector.StartsWith("id:", StringComparison.Ordinal))
            {
                Notify($"●  {steps.Count}    " + L("Recorded a label or text. Check it after changing the app language.",
                    "Beschriftung oder Text aufgenommen. Nach einem Sprachwechsel in der App prüfen."));
                return;
            }
        }
        Notify((recording ? $"●  {steps.Count}    " : "") + result.Message);
    }
    async Task Capture()
    {
        var original = Current;
        var result = await original.Execute(new("screenshot"), Origin.Manual);
        if (original == session && Save("PNG|*.png", "DROIDLINK.png") is { } path)
            await File.WriteAllBytesAsync(path, result.Image!);
    }
    async Task Frame(CancellationToken ct)
    {
        var s = Current;
        var bytes = await s.Phone.Screen(s.App, ct);
        ct.ThrowIfCancellationRequested();
        if (s != session || display == null)
            return;
        var image = LoadPng(bytes);
        display.Source = image;
        if (feed != null)
            feed.Text = $"{image.PixelWidth} × {image.PixelHeight}    /    {DateTime.Now:HH:mm:ss}";
    }
    async Task Stream()
    {
        preview?.Cancel();
        var run = preview = CancellationTokenSource.CreateLinkedTokenSource(Current.Token);
        live = true;
        try
        {
            while (live && run == preview && !run.IsCancellationRequested)
            {
                await Frame(run.Token);
                await Task.Delay(350, run.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (run == preview) { if (display != null) display.Source = null; Notify(e.Message); } }
        finally { if (run == preview) { live = false; preview = null; if (previewButton != null) previewButton.Content = L("Start preview", "Vorschau starten"); } run.Dispose(); }
    }
    Point? Pixel(MouseEventArgs e)
    {
        if (display?.Source is not BitmapSource img || !live)
            return null;
        var p = e.GetPosition(display);
        if (p.X < 0 || p.Y < 0 || p.X >= display.ActualWidth || p.Y >= display.ActualHeight)
            return null;
        return new Point(Math.Floor(p.X * img.PixelWidth / display.ActualWidth), Math.Floor(p.Y * img.PixelHeight / display.ActualHeight));
    }
    // A coordinate review is valid only for the same visible nodes, including duplicates.
    // Reordering the XML alone does not change the screen.
    static bool SameView(List<Element> before, List<Element> after)
    {
        if (before.Count != after.Count) return false;
        var counts = before.CountBy(n => n).ToDictionary();
        foreach (var n in after)
        {
            if (!counts.TryGetValue(n, out int count) || count == 0) return false;
            counts[n] = count - 1;
        }
        return true;
    }
    async Task Gesture(Point from, Point to, int delay)
    {
        if ((to - from).Length > 14)
        {
            await Manual(new("swipe", Points: [(int)from.X, (int)from.Y, (int)to.X, (int)to.Y], Ms: Math.Clamp(delay, 80, 2500)));
            return;
        }
        if (recordingScope is { } currentRecording)
        {
            var original = Current;
            using var review = CancellationTokenSource.CreateLinkedTokenSource(original.Token, currentRecording.Token, preview?.Token ?? default);
            async Task<List<Element>> Inspect() => (await original.Execute(new("inspect"), Origin.Manual, review.Token)).Nodes!;
            var tree = await Inspect();
            review.Token.ThrowIfCancellationRequested();
            if (Step.PreferTap(tree, to.X, to.Y) is { } target)
            {
                await Manual(new("tap", target), original);
                return;
            }
            if (!await Ask(L("Record a coordinate?", "Koordinate aufnehmen?"),
                L($"No clear tap target at ({to.X}, {to.Y}). Check the screen. A fixed point may hit a different control after layout changes.",
                  $"Kein eindeutiges Tippziel bei ({to.X}, {to.Y}). Ansicht prüfen. Nach Layoutänderungen kann dieser Punkt ein anderes Element treffen."), review.Token))
                return;
            var fresh = await Inspect();
            review.Token.ThrowIfCancellationRequested();
            if (!SameView(tree, fresh))
                throw new LinkException(L("Screen changed. Nothing tapped. Check the preview and try again.",
                    "Ansicht geändert. Nichts angetippt. Vorschau prüfen und erneut versuchen."));
            await Manual(new("tap", Points: [(int)to.X, (int)to.Y]), original);
            return;
        }
        await Manual(new("tap", Points: [(int)to.X, (int)to.Y]));
    }
    UIElement ControlView()
    {
        if (session?.Active != true)
            return Locked();
        nodes = [];
        press = null;
        display = new Image { Stretch = Stretch.Uniform, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        display.MouseLeftButtonDown += (_, e) => { press = Pixel(e); pressedAt = Environment.TickCount64; display.CaptureMouse(); };
        display.MouseLeftButtonUp += async (_, e) =>
        {
            display.ReleaseMouseCapture();
            var start = press;
            press = null;
            if (start is { } a && Pixel(e) is { } b)
                await Safe(() => Gesture(a, b, (int)(Environment.TickCount64 - pressedAt)));
        };
        var grid = new Grid();
        var dots = new DrawingBrush(new GeometryDrawing(B("Line"), null, new EllipseGeometry(new Point(1, 1), 1, 1)))
        {
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 20, 20),
            TileMode = TileMode.Tile,
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 20, 20)
        };
        grid.Background = dots;
        var dock = new DockPanel { Margin = new(18, 16, 15, 12) };
        var top = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        feed = Txt("", 12, "Muted");
        feed.HorizontalAlignment = HorizontalAlignment.Right;
        top.Children.Add(Txt("●   " + L("SCREEN", "BILDSCHIRM"), 11, "Accent", true));
        top.Children.Add(feed);
        dock.Children.Add(top);
        Button? stream = null;
        stream = Do(L("Start preview", "Vorschau starten"), async () =>
        {
            if (live)
            {
                preview?.Cancel();
                live = false;
                stream!.Content = L("Start preview", "Vorschau starten");
                return;
            }
            await Frame(Current.Token);
            stream!.Content = L("Pause", "Pause");
            _ = Stream();
        }, true);
        var actionsRow = Row(stream, Do(L("Screenshot", "Foto"), Capture), Do(L("Back", "Zurück"), () => Manual(new("back"))));
        actionsRow.HorizontalAlignment = HorizontalAlignment.Center;
        DockPanel.SetDock(actionsRow, Dock.Bottom);
        dock.Children.Add(actionsRow);
        var imageBox = new Border
        {
            Margin = new(12, 15, 12, 22),
            Background = Brushes.Black,
            BorderBrush = B("Surface2"),
            BorderThickness = new(6),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new(15),
            Child = display,
            Effect = new DropShadowEffect { BlurRadius = 24, Opacity = .28, ShadowDepth = 5 }
        };
        var placeholder = Txt(L("Open the app and start preview", "App öffnen und Vorschau starten"), 16, "Muted", true);
        placeholder.HorizontalAlignment = HorizontalAlignment.Center;
        var stage = new Grid();
        stage.Children.Add(placeholder);
        stage.Children.Add(imageBox);
        imageBox.Visibility = Visibility.Hidden;
        var source = display;
        stage.LayoutUpdated += (_, _) =>
        {
            bool ready = source.Source != null;
            imageBox.Visibility = ready ? Visibility.Visible : Visibility.Hidden;
            placeholder.Visibility = ready ? Visibility.Hidden : Visibility.Visible;
        };
        dock.Children.Add(stage);
        grid.Children.Add(dock);
        var canvas = new Border { CornerRadius = new(16), Background = B("Stage"), BorderBrush = B("Line"), BorderThickness = new(1), Child = grid, ClipToBounds = true };
        var text = Input();
        async Task Type()
        {
            await Manual(new("text", Value: text.Text));
            text.Clear();
        }
        text.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await Safe(Type); };
        previewButton = stream;
        var items = List(152);
        var tap = Do(L("Tap element", "Element antippen"), () => Manual(new("tap", items.SelectedItem as string)));
        tap.IsEnabled = false;
        items.SelectionChanged += (_, _) => tap.IsEnabled = items.SelectedItem is string;
        async Task Inspect()
        {
            items.ItemsSource = null;
            var original = Current;
            var tree = (await original.Execute(new("inspect"), Origin.Manual)).Nodes!;
            if (original != session || !original.Active || source != display || page != "control") return;
            nodes = tree;
            items.ItemsSource = nodes.Select(n => Step.PreferTap(nodes, n)).OfType<string>().Order(StringComparer.Ordinal).ToArray();
            if (items.Items.Count == 0)
                Notify(L("No unique, unobstructed tap targets. Check the preview.",
                    "Keine eindeutigen, frei antippbaren Ziele. Vorschau prüfen."));
        }
        Button? rec = null;
        string RecordTitle() => recording ? L("■  Finish recording", "■  Aufnahme beenden") : L("●  Record steps", "●  Schritte aufnehmen");
        rec = Btn(RecordTitle(), () =>
        {
            if (!recording && steps.Count > 0 && workflowApp != selectedApp)
                throw new LinkException(L("Clear the previous workflow first.", "Zuerst den alten Ablauf leeren."));
            recording = !recording;
            rec!.Content = RecordTitle();
            if (!recording)
                Navigate("automate");
            else
                Notify(L("Recording steps, including typed text. Never enter secrets.", "Schritte inklusive Texte werden gespeichert. Keine Geheimnisse eingeben."));
        });
        inspectButton = Do(L("Inspect UI", "UI prüfen"), Inspect);
        return Split(canvas, Scroll(Stack(
            Card(Kicker(L("ACTIVE APP", "AKTIVE APP")), H(selectedApp),
                Row(Do(L("Open app", "App öffnen"), async () => { await Manual(new("open")); await Frame(Current.Token); }, true),
                    Do(L("Close", "Schließen"), () => Manual(new("close"))), rec),
                Note(L("Click or drag on the live screen. Focus a text field on Android before sending test text.",
                   "Livebild anklicken oder ziehen. Vor Testtext ein Textfeld auf Android auswählen.")), text,
                Row(Do(L("Send text", "Text eingeben"), Type), inspectButton)),
            Card(Kicker(L("TAP BY SELECTOR", "PER SELEKTOR TIPPEN")), items, Row(
                tap, Btn(L("Edit steps", "Bearbeiten"), () => Navigate("automate")))),
            Card(H("scrcpy"), Note(L("Manual, device-wide view. Hide notifications before recording.", "Manuelle Geräteansicht. Vor Aufnahme Benachrichtigungen ausblenden.")),
                Row(Do(L("Mirror", "Spiegeln"), () => Mirror(false)), Do(L("Record video", "Video aufnehmen"), () => Mirror(true)),
                    Btn(L("End", "Beenden"), StopMirror))))), 1.45);
    }
    async Task Mirror(bool record)
    {
        if (agents || busyRun)
            throw new LinkException(L("Revoke agent access and end workflows first.", "Agentenzugriff und Abläufe zuerst beenden."));
        var s = Current;
        var exe = prefs.Scrcpy ?? Adb.Resolve("scrcpy");
        if (!await Ask("scrcpy", L("Show the entire device, including notifications? Use only for manual control. Close the window to finish.",
            "Gesamtes Gerät einschließlich Benachrichtigungen zeigen? Nur manuell verwenden. Fenster zum Beenden schließen."), s.Token))
            return;
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        psi.Environment["ADB"] = adb!.Executable;
        psi.ArgumentList.Add("--serial=" + s.Phone.Device.Serial);
        psi.ArgumentList.Add("--no-audio");
        psi.ArgumentList.Add("--no-clipboard-autosync");
        if (record)
        {
            if (Save("Matroska|*.mkv", "DROIDLINK.mkv") is not { } path)
                return;
            psi.ArgumentList.Add("--record=" + path);
        }
        await s.Phone.Check(s.App, s.Token);
        StopMirror();
        mirror = Process.Start(psi);
    }
    void StopMirror()
    {
        if (mirror == null)
            return;
        try
        {
            if (!mirror.HasExited && !mirror.CloseMainWindow())
                mirror.Kill();
        }
        catch (InvalidOperationException) { }
        mirror.Dispose();
        mirror = null;
    }
}
