# Install on Windows x64

DROIDLINK 0.1.0 uses the Windows Desktop Runtime. Both Windows packages use the same executable files.

1. Install the latest serviced **.NET 10 Desktop Runtime x64** from [Microsoft](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). The console-only runtime is insufficient for WPF. Check for Microsoft.WindowsDesktop.App 10 in `dotnet --list-runtimes`.
2. Download [Platform Tools](https://developer.android.com/tools/releases/platform-tools) for Windows. Extract all files to a trusted local folder. If Android Studio manages them, find the SDK directory in its SDK Manager.
3. Download the MSI or ZIP, SHA256SUMS.txt and optional APKs from [Releases](https://github.com/ramj1211e-cyber/DROIDLINK/releases). In PowerShell, compare the complete output of `Get-FileHash .\DROIDLINK-0.1.0-win-x64.msi` with the matching line in SHA256SUMS.txt. Repeat for other files. A checksum detects corruption, not a compromised publisher. The Windows builds are unsigned. Respect any local policy preventing installation.
4. Run the per-user MSI. Start DROIDLINK from Start. Alternatively extract the full ZIP and launch DroidLink.Desktop.exe. The MSI installs to `%LOCALAPPDATA%\Programs\DROIDLINK`. Neither package edits PATH.
5. Under Settings, select the trusted adb.exe. The CLI discovers platform-tools via ANDROID_HOME, ANDROID_SDK_ROOT, the default local SDK, or PATH. The CLI does not use desktop settings.

## USB or emulator

Use an isolated Android device or emulator. On Android, open Settings → About phone → Build number. Samsung may put this under Software information. Tap seven times, authenticate locally and enable USB debugging in Developer options. Attach a data cable. Verify the computer fingerprint on Android before allowing. Install the manufacturer's USB driver if Windows needs one. A running Android Studio AVD is normally visible to the same ADB server. Select the intended device in Devices. Offline or unauthorized entries cannot start sessions.

## Wireless debugging

Use Android 11+ on a trusted private network. Enable Wireless debugging, open its pairing-code dialog and enter the private IPv4 address with the pairing port and six-digit code under Setup guide. After pairing, return to Android's Wireless debugging main screen. Enter its IP and **connection** port, which is usually different. DROIDLINK accepts RFC1918 IPv4 addresses with ports 1024–65535. Keep the ports private. Never expose ADB on the internet. Android may remember a paired computer. Forget it on the phone and turn off debugging when finished.

## First app

Select a device, then Developer → Select APK. Verify the path and hash and confirm installation of the demo. In Devices, reload apps and start a local session for org.droidlink.demo. Open the app and start preview. Follow [the manual](manual.md). Mobile is optional.

## Remove

Remove Codex's entry with `codex mcp remove droidlink`. Quit the desktop, then uninstall in Windows Installed apps or remove the portable folder. User reports, workflows and settings remain under %LOCALAPPDATA%\DroidLink. Remove the Android apps separately and revoke USB and wireless authorization on Android.
