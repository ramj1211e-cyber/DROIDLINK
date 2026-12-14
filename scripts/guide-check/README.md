# Setup guide, Devices and Settings accessibility check

In **Setup guide** (**Einrichtung**), use **Alt+A** for the pairing address, **Alt+C** for the six-digit pairing code and **Alt+N** for the connection address. These keys target input fields, not the Pair or Connect buttons. The pairing and connection ports are different.

Select **Enlarge this guide (135%)** or **Anleitung vergrößern (135 %)** to magnify the guide until you leave the page. Tab and Shift+Tab move between controls; Space toggles enlargement. Narrow layouts stack the instructions above the wireless form. The enlargement control exposes the current scale and column count through UI Automation. Changes request a latest-state notification rather than one message per pixel.

## Offline Windows check

Run from the checkout in PowerShell with a .NET 10 SDK including WPF:

```powershell
$out = Join-Path (Get-Location) ("artifacts/guide-check-" + [guid]::NewGuid().ToString("N"))
dotnet run -c Debug --project scripts/guide-check -- --verify emulator-0000 $out
```

The placeholder serial selects the desktop's isolated Debug profile. The check rejects a reused profile or a non-isolated build. It never shows the main window, starts ADB or connects to a device.

- The real Setup guide is built in English/dark and German/light. The check inspects UI Automation labels, password semantics and the resulting layout status at 100% and 135% zoom. It sets WPF's **test visual only** to 100%, 125%, 150% and 200% DPI, then measures both sides of the column breakpoint. It also checks a simultaneous zoom and resize, and enlarges the guide's text to 150% on top of 135% zoom.
- A hidden, non-activating WPF source hosts just the shell. The check invokes WPF traversal and access-key routing, intercepting the requested focus target before the desktop keyboard focus can change. It also checks logical focus after reflow, scrolling, the Stop button and navigation into Settings.
- The same shell opens Devices and Settings using their sidebar buttons. With 150% and 200% text at the minimum window width, it checks that the Platform Tools, adb.exe and session-start captions fit while the test visual moves through 100%, 125%, 150%, 200% and back to 100% DPI.
- Synthetic device rows cover two identical models, missing USB and Wi-Fi authorization, an offline device and an invalid transport. Checks include UI Automation names, selection and connection states, keyboard order, package filtering and the selected app after rescaling. No device action or local session is started.

These are synthetic checks. They verify status metadata, not notification delivery to a running screen reader, spoken Narrator output, physical keyboard input or moving a live window between different monitors.
