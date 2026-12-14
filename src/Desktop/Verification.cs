namespace DroidLink.Desktop;

public partial class MainWindow
{
    async Task<bool> VerificationMode()
    {
#if DEBUG
        if (Environment.GetCommandLineArgs() is [_, "--verify", var serial, var dir] && serial.StartsWith("emulator-"))
        {
            try
            {
                Directory.CreateDirectory(dir);
                Width = 1280;
                Height = 880;
                devices = (await adb!.Devices()).Where(x => x.Serial == serial).ToArray();
                await Choose(devices.Single());
                Start(Phone.Demo, Step.Operations, false);
                await Manual(new("open"));
                async Task Picture(string name)
                {
                    await Task.Delay(350);
                    Shell.UpdateLayout();
                    var bitmap = new RenderTargetBitmap((int)Shell.ActualWidth, (int)Shell.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(Shell);
                    ExportPng(bitmap, Path.Combine(dir, name + ".png"));
                }
                prefs = prefs with
                {
                    German = false,
                    Light = false
                };
                Theme();
                Navigate("control");
                var test = Flow.Load(Path.Combine(Community, "registration.json"));
                recording = true;
                foreach (var op in test.Steps.Take(7))
                    await Manual(op);
                recording = false;
                Plan().Save(Path.Combine(dir, "recorded.json"));
                var recorded = Flow.Load(Path.Combine(dir, "recorded.json"));
                using (var lab = new Session(Target, Phone.Demo, Step.Operations, TimeSpan.FromMinutes(3),
                    trustedDemoSha256: await Phone.Digest(Path.Combine(Environment.CurrentDirectory, "artifacts", "droidlink-demo.apk"))))
                {
                    if (!(await lab.Run(recorded, Path.Combine(dir, "replay"))).Passed)
                        throw new LinkException("Replay failed");
                    await lab.Execute(test.Steps.Last(), Origin.Agent);
                }
                inspectButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 120 && !inspectButton.IsEnabled; i++)
                    await Task.Delay(150);
                if (nodes.Count == 0)
                    throw new LinkException("No Android selectors");
                previewButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 120 && !live; i++)
                    await Task.Delay(150);
                if (!live)
                    throw new LinkException("No preview: " + Status.Text);
                Notify(info!.Model + "   ·   API " + info.Api);
                await Picture("control");
                LoadFlow(Path.Combine(Community, "registration.json"));
                await Picture("automate");
                Start(Phone.Demo, ["screenshot"], true);
                var testRequest = OnRequest(new("act", new("screenshot")), Current.Token);
                if (pending == null)
                    throw new Exception("Missing initial prompt");
                Allow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 180 && ReviewImage.Source == null && !testRequest.IsCompleted; i++)
                    await Task.Delay(150);
                if (ReviewImage.Source == null)
                    throw new Exception("Missing result review");
                await Picture("privacy");
                Deny.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if ((await testRequest).Result != null)
                    throw new Exception("Denied pixels leaked");
                var wait = Current.Execute(new("wait", Ms: 30000), Origin.Manual);
                Emergency.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                try
                {
                    await wait;
                    throw new Exception("Stop button failed");
                }
                catch (OperationCanceledException) { }
                Start(Phone.Demo, Step.Operations, false);
                prefs = prefs with
                {
                    German = true,
                    Light = true
                };
                Theme();
                Navigate("devices");
                Notify(info!.Model + "   ·   API " + info.Api);
                await Picture("devices");
                Width = 980;
                Height = 660;
                foreach (var name in new[] { "agents", "activity", "guide", "community", "settings", "lab", "automate", "control" })
                {
                    Navigate(name);
                    if (name == "control")
                        await Frame(Current.Token);
                    await Picture("compact-" + name);
                }
                File.WriteAllText(Path.Combine(dir, "result.txt"), "OK");
            }
            catch (Exception e) { File.WriteAllText(Path.Combine(dir, "result.txt"), e.ToString()); }
            Close();
            return true;
        }
#endif
        await Task.CompletedTask;
        return false;
    }
}
