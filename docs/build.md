# Local build and verification

Run commands in PowerShell 7.2+ from a short trusted checkout on Windows x64. No GitHub Actions account, VPS, API key or cloud model is needed for the build. Do not mix public build output with local reports or signing material.

## Toolchain

- Git and a serviced .NET 10 SDK with desktop targeting packs. The development run used SDK 10.0.300. global.json allows a newer .NET 10 feature band. Use an identical SDK and runtime pack for comparisons.
- JDK 17 and Android SDK Platform 36, Build Tools 36.0.0, current Platform Tools. Use Android Studio SDK Manager and review Google's terms. Point JAVA_HOME and ANDROID_HOME to the respective roots. Put platform-tools on PATH for device tests.
- For MSI only, [WiX 3.14.1 binaries](https://github.com/wixtoolset/wix3/releases/tag/wix3141rtm), archive wix314-binaries.zip, SHA-256 `6ac824e1642d6f7277d0ed7ea09411a508f6116ba6fae0aa5f2c7daa2ff43d31`. This matches the same archive pinned by [WireGuard](https://git.zx2c4.com/wireguard-windows/tree/installer/build.bat) and [Tauri](https://github.com/tauri-apps/tauri/blob/dev/crates/tauri-bundler/src/bundle/windows/msi/mod.rs), not a publisher signature. Extract into an isolated folder and set WIX_BIN to that folder. This is a legacy, build-only tool. Do not load untrusted installer projects.
- Optional Node 22+ and Codex CLI for the actual client test. CODEX_BIN must point to a native executable where the codex command is a shell shim. Optional scrcpy from its upstream releases.

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
./scripts/check.ps1
./scripts/android.ps1
dotnet run --project src/Desktop
```

Android builds compile the Java activities, dex with D8 and package via [AAPT2](https://developer.android.com/tools/aapt2), zipalign and [apksigner](https://developer.android.com/tools/apksigner). The script creates a local test-only JKS under artifacts. The conventional public test password offers no confidentiality. Never use this key for production. The APKs are offline fixtures and use local test signing. A new key changes signatures and SHA-256. Do not commit the key. A rebuild with a different key needs a fresh test device or user-managed removal of the old test app.

[Check offline registration reports](report-acceptance.md) with synthetic fixtures or two independent demo runs. The guide separates MCP connectivity from verified Android tool calls.

## Standalone CLI on Linux and macOS

Use the .NET 10 SDK and Node 22+ on the target machine. Choose the [runtime identifier](https://learn.microsoft.com/en-us/dotnet/core/rid-catalog) matching the operating system and CPU: `linux-x64` for glibc Linux, `osx-arm64` for Apple silicon or `osx-x64` for Intel Macs. Use a matching Node build. Run from a trusted checkout in a fresh output directory:

```sh
rid=linux-x64  # change on macOS
dotnet publish src/Cli -c Release -r "$rid" --self-contained true -o "artifacts/standalone/$rid"
node scripts/check-standalone-cli.mjs "artifacts/standalone/$rid/droidlink"
```

The build may fetch runtime packs. The check runs offline with a temporary home and empty search path. It checks the bundled .NET runtime and target, starts the executable from an isolated working directory, validates the community workflows and rejects an unsupported version. It also checks MCP stdio, CLI and SDK comparisons (exit codes 0/1/2), and synthetic registration reports. No Android SDK, device, model or private report is needed.

Keep the entire publish directory together. This is a self-contained build, not the [managed CLI ZIP](cli.md) or a single-file download. A cross-build alone is **not** a native pass. Record the commit, OS, CPU, SDK and test output separately for each run. These checks do not verify USB, wireless transport, a live MCP client, signing or notarization.

The optional [Standalone CLI checks](../.github/workflows/standalone-cli.yml) workflow runs the same commands on Ubuntu x64, Apple silicon and Intel Macs. Start it manually on a reviewed ref when hosted runners are available. It does not publish binaries or replace local release checks.

**Reference run:** At `16fed8e` plus this check, the Linux x64 CLI passed on Debian 13 (SDK 10.0.405, .NET 10.0.16, Node 24.24.0). Both macOS targets cross-built as Mach-O executables, but neither was run on macOS. The separate full Linux test suite could not complete on that host because local Unix sockets were unavailable.

## Dedicated emulator only

Create an isolated Android Studio emulator, start it fully and check `adb devices -l`. Replace the serial below. The test deliberately crashes and restarts **org.droidlink.demo**. Close other desktop instances during the pipe test. Start with a clean emulator without personal data.

```powershell
./scripts/check.ps1 -Emulator emulator-5554 -WithCodex
```

Without -WithCodex the run is local .NET + Android. With it, scripts/codex-check.mjs starts the real Codex app-server with a fresh temporary CODEX_HOME, creates an ephemeral thread and invokes mcpServer/tool/call. No model turn is submitted. The client can initiate its own background connections and log authentication or plugin warnings. The script checks rejected coordinate input, registration and the resulting UI. It does not modify the user's normal Codex config. A current Codex version with app-server support is required.

For desktop UI checks build Debug, install the same demo and run the Debug desktop executable with `--verify emulator-5554 ABSOLUTE_OUTPUT_DIRECTORY` from the checkout. This test-only path records and replays the demo and writes actual rendered WPF views. Inspect every image for personal information before publishing. Release builds exclude the verification path.

## Package

For MSI toolchain migration, add `-CheckInstaller` to `./scripts/verify-release.ps1`. See the [Windows installer contract and optional signing gate](windows-packaging.md).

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
