# Local build and verification

Run commands in PowerShell 7.2+ from a short trusted checkout on Windows x64. No GitHub Actions account, VPS, API key or cloud model is needed for the build. Do not mix public build output with local reports or signing material.

## Toolchain

- Git and a serviced .NET 10 SDK with desktop targeting packs. The development run used SDK 10.0.300. global.json allows a newer .NET 10 feature band. Use an identical SDK and runtime pack for comparisons.
- JDK 17 and Android SDK Platform 36, Build Tools 36.0.0, current Platform Tools. Use Android Studio SDK Manager and review Google's terms. Point JAVA_HOME and ANDROID_HOME to the respective roots. Put platform-tools on PATH for device tests.
- For MSI only, [WiX 3.14.1 binaries](https://github.com/wixtoolset/wix3/releases/tag/wix3141rtm), archive wix314-binaries.zip, SHA-256 `6ac824e1642d6f7277d0ed7ea09411a508f6116ba6fae0aa5f2c7daa2ffa3d31`. Extract into an isolated folder and set WIX_BIN to that folder. This is a legacy, build-only tool. Do not load untrusted installer projects.
- Optional Node 22+ and Codex CLI for the actual client test. CODEX_BIN must point to a native executable where the codex command is a shell shim. Optional scrcpy from its upstream releases.

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
./scripts/check.ps1
./scripts/android.ps1
dotnet run --project src/Desktop
```

Android builds compile the Java activities, dex with D8 and package via [AAPT2](https://developer.android.com/tools/aapt2), zipalign and [apksigner](https://developer.android.com/tools/apksigner). The script creates a local test-only JKS under artifacts. The conventional public test password offers no confidentiality. Never use this key for production. The APKs are offline fixtures and use local test signing. A new key changes signatures and SHA-256. Do not commit the key. A rebuild with a different key needs a fresh test device or user-managed removal of the old test app.

## Dedicated emulator only

Create an isolated Android Studio emulator, start it fully and check `adb devices -l`. Replace the serial below. The test deliberately crashes and restarts **org.droidlink.demo**. Close other desktop instances during the pipe test. Start with a clean emulator without personal data.

```powershell
./scripts/check.ps1 -Emulator emulator-5554 -WithCodex
```

Without -WithCodex the run is local .NET + Android. With it, scripts/codex-check.mjs starts the real Codex app-server with a fresh temporary CODEX_HOME, creates an ephemeral thread and invokes mcpServer/tool/call. No model turn is submitted. The client can initiate its own background connections and log authentication or plugin warnings. The script checks rejected coordinate input, registration and the resulting UI. It does not modify the user's normal Codex config. A current Codex version with app-server support is required.

For desktop UI checks build Debug, install the same demo and run the Debug desktop executable with `--verify emulator-5554 ABSOLUTE_OUTPUT_DIRECTORY` from the checkout. This test-only path records and replays the demo and writes actual rendered WPF views. Inspect every image for personal information before publishing. Release builds exclude the verification path.

## Standalone Linux CLI check

From a .NET 10 SDK checkout, publish a self-contained Linux x64 CLI. Run the result on Linux x64 or Ubuntu on WSL; a binary produced on Windows cannot run as a Windows executable. The smoke check starts the actual binary with a clean environment, validates every bundled example and checks a rejection without connecting to Android.

```sh
dotnet publish src/Cli -c Release -r linux-x64 --self-contained true -o artifacts/linux-x64
bash scripts/check-linux-cli.sh artifacts/linux-x64/droidlink
```

This does not validate native USB or Wi-Fi transport, distro-wide compatibility, macOS, or release packaging. On WSL, copy the output to the Linux filesystem if the Windows mount does not permit execution.

## Package

Build official releases from a clean Git checkout with the public GitHub origin. The script verifies embedded assembly versions and Source Link against HEAD. It rejects uncommitted files and unmapped source paths. For ZIP reproduction use the same release commit, repository origin, SDK, platform and PowerShell version. A source ZIP without Git metadata cannot reproduce the Git revision in the assemblies. The 0.1.1 bundle reuses the unchanged 0.1.0 Android test fixtures.

```powershell
./scripts/package.ps1 -Wix $env:WIX_BIN
./scripts/verify-release.ps1
node scripts/stdio-check.mjs (Get-ChildItem artifacts/pkg-*/app/droidlink.exe | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
```

The script builds the Windows desktop and CLI, copies notices and community data, writes a stable-order ZIP, links a per-user MSI, copies both signed APKs and calculates SHA256SUMS.txt under artifacts/release. ICE91 reflects the intentional per-user installation. ICE61 can appear for same-version upgrades. Use fresh version numbers for releases. The icon is checked in and can be rebuilt with scripts/icon.ps1.

Builds are repeatable from source. PE compilation uses deterministic options. Byte identity of independently signed APKs and MSI package IDs/timestamps is not promised. Verify the release manifest, compare the administrative MSI extraction to the ZIP and launch from a clean directory before publishing. Never upload the parent artifacts folder.

## Publishing

Review the release gate and sanitized screenshots. Tag the exact reviewed commit and upload the six files from artifacts/release. Compare anonymous downloads with the local manifest. The Windows builds include .NET 10.0.16 and the managed CLI ZIP requires a separate .NET 10 runtime. GitHub Pages serves main /docs with .nojekyll. The [Linux check](../ops/linux-ci) runs on a separate host without hosted Actions. No server is required to use DROIDLINK.
