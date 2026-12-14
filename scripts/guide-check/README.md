# Setup guide accessibility check

In **Setup guide** (**Einrichtung**), use **Alt+A** for the pairing address, **Alt+C** for the six-digit pairing code and **Alt+N** for the connection address. These keys target input fields, not the Pair or Connect buttons. The pairing and connection ports are different.

Select **Enlarge this guide (135%)** or **Anleitung vergrößern (135 %)** to magnify the guide until you leave the page. Tab and Shift+Tab move between controls; Space toggles enlargement. Narrow layouts stack the instructions above the wireless form.

## Offline Windows check

Run from the checkout in PowerShell with a .NET 10 SDK including WPF:

```powershell
$out = Join-Path (Get-Location) ("artifacts/guide-check-" + [guid]::NewGuid().ToString("N"))
dotnet run -c Debug --project scripts/guide-check -- --verify emulator-0000 $out
```

The placeholder serial selects the desktop's isolated Debug profile. The check constructs the real guide offscreen, without loading a live window, invoking ADB, or attaching a device. It verifies English and German UI Automation metadata, access keys, password semantics and reflow at two window sizes. It rejects a reused profile or a non-isolated build. Actual screen-reader speech, physical keypresses and mixed-DPI displays still require a manual check.
