namespace DroidLink.Desktop;

public partial class MainWindow
{
    async Task<bool> VerificationMode()
    {
#if DEBUG
        if (Environment.GetCommandLineArgs() is [_, "--verify", var serial, var dir]
            && System.Text.RegularExpressions.Regex.IsMatch(serial, @"\Aemulator-[0-9]+\z") && Path.IsPathFullyQualified(dir))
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
                string replay = Path.Combine(Reports, "replay");
                using (var lab = new Session(Target, Phone.Demo, Step.Operations, TimeSpan.FromMinutes(3),
                    trustedDemoSha256: await Phone.Digest(Path.Combine(Environment.CurrentDirectory, "artifacts", "droidlink-demo.apk"))))
                {
                    if (!(await lab.Run(recorded, replay)).Passed)
                        throw new LinkException("Replay failed");
                    await lab.Execute(test.Steps.Last(), Origin.Agent);
                }
                var reviewed = TestReport.Load(Path.Combine(replay, "report.json"));
                if (!reviewed.Passed || reviewed.Steps.Count != 7)
                    throw new Exception("Invalid report");
                ExportSummary(reviewed, Path.Combine(dir, "summary.zip"));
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
                Navigate("reports");
                await Picture("reports");
                Navigate("agents");
                await Picture("agents");
                Navigate("reports");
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
                Zoom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!double.IsPositiveInfinity(ReviewImage.MaxHeight))
                    throw new Exception("Missing review zoom");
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
                Start(Phone.Demo, Step.Operations, true);
                LostConnection();
                await Refresh();
                if (phone?.Device.Serial != serial || session != null || agents || allowInstall)
                    throw new Exception("Reconnect did not restore a locked device");
                devices = devices.Where(x => x.Serial == serial).ToArray();
                Start(Phone.Demo, Step.Operations, false);
                var fingerprint = await Target.Version(Phone.Demo);
                if (fingerprint.Sha256.Equals(AutonomyGrant.RegistrationHash, StringComparison.OrdinalIgnoreCase))
                {
                    await Manual(new("close"));
                    var grant = new AutonomyGrant(Phone.Demo, fingerprint.Sha256, 5, 20, true, true, true);
                    await ActivateAutonomy(Current, grant, null);
                    foreach (var step in new Step[] { new("open"), new("inspect"), new("tap", "label:register"),
                        new("assert", "label:status", "Use 3 to 24 letters or digits") })
                        if ((await OnRequest(new("act", step), life.Token)).Error is { } err) throw new Exception(err);
                    await Picture("autonomy");
                    if ((await OnRequest(new("act", new("screenshot")), life.Token)).Result != null || session?.Active == true)
                        throw new Exception("Autonomy failed to revoke");
                    Start(Phone.Demo, Step.Operations, false);
                }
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
                foreach (var name in new[] { "agents", "activity", "guide", "community", "settings", "lab", "automate", "control", "reports", "autonomy" })
                {
                    Navigate(name);
                    if (name == "control")
                        await Frame(Current.Token);
                    await Picture("compact-" + name);
                }
                Revoke();
                phone = null;
                adb = null;
                info = null;
                devices = [];
                Navigate("devices");
                await Picture("setup");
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
