# Windows installer compatibility and signing

DROIDLINK still builds with WiX 3.14.1. The optional [WiX 7 trial](#prepare-an-isolated-wix-7-trial) prepares source for a second builder. Neither preparation nor verification downloads WiX, accepts its terms, installs a certificate, signs files or grants trust. A passing source comparison is not a WiX 7 build or a signed release.

## Check a release locally

Use PowerShell 7.2+ on Windows and a trusted build from the matching source version. Run from the repository root.

```powershell
./scripts/verify-release.ps1 -Release ./artifacts/release -CheckInstaller
```

This checks all five download hashes, performs administrative MSI extraction, streams each Windows ZIP entry for byte comparison and runs the packaged CLI. Use `-ExpectedRevision (git rev-parse HEAD)` to require the current commit in the embedded Source Link metadata of both CLI builds and the desktop. **Use only trusted inputs.** A checksum bundled with an installer is not independent proof of its publisher.

The additional check opens the installer database read-only. It checks the current x64 per-user layout and embedded cabinet, version and upgrade family, same-version upgrade and downgrade rules, Start menu target, feature membership, stable component identities, registry key paths, and file inventory. It reports Authenticode status for the MSI, Desktop and CLI launchers. `Report only` accepts unsigned builds and does **not** certify their signatures.

To inspect just one candidate without running its code, point the standalone check at the MSI and the matching unpacked application folder (the folder containing `DroidLink.Desktop.exe`). Use a trusted folder supplied by the build. Relative paths here are examples, not implicit defaults.

```powershell
$msi = './artifacts/release/DROIDLINK-0.1.1-win-x64.msi'
$app = './artifacts/candidate/app'
./scripts/test-windows-package.ps1 -Msi $msi -Payload $app
./scripts/check-windows-package.ps1 -Msi $msi -Payload $app
```

The standalone check compares MSI file paths and sizes, not cabinet bytes. The second command exercises failure cases by changing only in-memory table data and simulated signature objects. It never writes to the original MSI. Neither is a substitute for the complete release check.

## Require a signed candidate

After the publisher has selected and independently verified a public code-signing certificate, pin the SHA-256 digest of its DER certificate (64 hexadecimal digits, **not** a private key, the MSI checksum, or the usual SHA-1 thumbprint). Supply it explicitly, for example:

```powershell
./scripts/verify-release.ps1 -RequireSignerSha256 $env:DROIDLINK_SIGNER_CERT_SHA256
```

A missing or malformed explicit pin fails. A valid pin enables the contract check and requires Windows to report a valid, embedded Authenticode signature with a timestamp certificate and the same pinned signer on all three files. A catalog signature alone does not satisfy this policy. The MSI is checked before administrative extraction; both extracted launchers are checked before the CLI is run. Windows may consult its configured trust and revocation services. The policy does not verify each runtime DLL, the managed CLI ZIP, the Android test certificates or independent timestamp/revocation policy. Use the same parameter with `test-windows-package.ps1` to check a candidate without administrative extraction.

The 0.1.1 Windows artifacts are unsigned, so the strict check should reject them. If signing is adopted later, sign the launchers before assembling the MSI and portable ZIP, then sign the final MSI, regenerate checksums and verify the final downloads. Record the signer rollover separately; never put credentials or private keys in the repository.

## Prepare an isolated WiX 7 trial

Start with the [local build prerequisites](build.md), a clean checkout, WiX 3.14.1 and the two reviewed test APKs in `artifacts`. No WiX 7 binaries are needed for this step. Pick a **new** trial name each time (up to 32 ASCII letters, digits or hyphens, starting with a letter or digit). From the repository root:

```powershell
./scripts/package.ps1 -Wix $env:WIX_BIN -Wix7Candidate trial-1
$trial = (Resolve-Path ./artifacts/candidate-trial-1).Path
$revision = git rev-parse HEAD
./scripts/check-wix-candidate.ps1 -Trial $trial
./scripts/verify-release.ps1 -Release "$trial/baseline" -CheckInstaller -ExpectedRevision $revision
```

The trial produces a WiX 3 baseline in `baseline` and two installer source files beside it. Both point at the same `app` files. The check compares the generated component GUIDs, registry keys, shortcut, directories, upgrade family, version and minimal UI. It rejects simulated scope and bitness changes and tests the verifier's hash guards. It is not a WiX schema compiler. Generated sources contain local paths: keep the trial private. The normal `artifacts/release` directory is untouched. Normal packaging also refuses to overwrite a nonempty release directory.

### Optional build on an approved Windows build host

The evaluation target is [WiX 7.0.1](https://github.com/wixtoolset/wix/releases/tag/v7.0.1) plus `WixToolset.UI.wixext/7.0.1`. Review the [release notes](https://docs.firegiant.com/wix/whatsnew/releasenotes/) and [maintenance terms and acceptance requirements](https://docs.firegiant.com/wix/osmf/) first. WiX 7 requires explicit EULA acceptance even when no fee applies. The commands below assume an authorized operator already recorded acceptance for the build account on this host. They do not accept terms automatically.

The operator must provision and verify the exact CLI and UI extension and retain the package source and hashes. Do not proceed if these prerequisites are unmet. Keep the approved extension cache available from the repository root. Set `WIX7_EXE` to the verified executable. Run in the same trial workspace:

```powershell
$wix = (Get-Item -LiteralPath $env:WIX7_EXE).FullName
$toolVersion = & $wix --version
if ($LASTEXITCODE -or $toolVersion -notmatch '^7\.0\.1(?:\+.*)?$') { throw 'Review the WiX tool version.' }
$candidate = "$trial/candidate.msi"
if (Test-Path -LiteralPath $candidate) { throw 'Start a fresh trial.' }
& $wix build -arch x64 -ext WixToolset.UI.wixext/7.0.1 -pdbtype none `
    -bindvariable "WixUILicenseRtf=$trial/license.rtf" "$trial/product.wix7.wxs" -out $candidate
if ($LASTEXITCODE) { throw 'WiX 7 build failed.' }
$hash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
./scripts/test-windows-package.ps1 -Msi $candidate -Payload "$trial/app"
./scripts/verify-release.ps1 -Release "$trial/baseline" -ExpectedRevision $revision `
    -CandidateMsi $candidate -CandidateSha256 $hash
```

The candidate digest binds verification to the local build, not to a publisher. The verifier still checks **all five baseline hashes**, then uses the separate candidate for extraction, the mandatory MSI contract and ZIP comparison. It does not replace the baseline MSI or update its manifest. This checks compatibility, not which compiler generated the binary. Follow the [WiX CLI](https://docs.firegiant.com/wix/tools/wixexe/), [Package schema](https://docs.firegiant.com/wix/schema/wxs/package/) and [WixUI license binding](https://docs.firegiant.com/wix/tools/wixext/wixui/) references for review.

## Release and VM gates

1. A trial at the current published version is **not** a new release. For the next release, change `Version` in `Directory.Build.props` to a fresh [three-field MSI version](https://learn.microsoft.com/en-us/windows/win32/msi/productversion), update release notes and download examples, and confirm the MCP server reports that version. Review the runtime pin and both APK hashes. Build again from the exact clean reviewed commit.
2. In a disposable x64 Windows VM as a standard user, install the candidate. Confirm the Apache license, no elevation, one working Start menu shortcut, the expected local installation and no other-user installation. Remove a test payload file, repair and verify restoration. Preserve a harmless settings fixture.
3. From a clean snapshot, install the previous public version, then the **higher** trial version. Verify one installed product, retained settings and correct launches. Check downgrade rejection. From a separate snapshot, cancel an upgrade and verify rollback. Uninstall and verify the shortcut and installed files are gone, not personal data. Record versions, hashes, exit codes and sanitized observations locally.
4. Review every unexpected difference before switching builders. Rebuild and verify the final release, including any required signing policy, before publication. Do not distribute trial directories, local logs or signing material.

References: [Windows Installer database access](https://learn.microsoft.com/en-us/windows/win32/msi/installer-opendatabase), [upgrade rules](https://learn.microsoft.com/en-us/windows/win32/msi/upgrade-table), [Authenticode verification](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.security/get-authenticodesignature).
