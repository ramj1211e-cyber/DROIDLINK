#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Release="artifacts/release",
    [switch]$CheckInstaller,
    [ValidatePattern('\A[0-9a-fA-F]{40}\z')][string]$ExpectedRevision,
    [ValidateNotNullOrEmpty()][string]$CandidateMsi,
    [ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$CandidateSha256,
    [ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$RequireSignerSha256
)
# Administrative extraction only. No installation, registry changes or elevated shell.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
Set-Location $root
. "$PSScriptRoot/release-manifest.ps1"
if ([bool]$CandidateMsi -ne [bool]$CandidateSha256) {
    throw 'Specify both -CandidateMsi and -CandidateSha256.'
}
$dir=(Resolve-Path -LiteralPath $Release).Path
$downloads=Get-ReleaseFiles (Get-ReleaseVersion)
Assert-ReleaseManifest $dir $downloads
$msi=Join-Path $dir $downloads.Msi
if ($CandidateMsi) {
    # This is a separate, trusted trial MSI. Never replace the baseline or rewrite its manifest.
    $trial=Get-Item -LiteralPath $CandidateMsi
    if ($trial.PSIsContainer -or $trial.Extension -ne '.msi' -or
        (Get-FileHash -LiteralPath $trial.FullName -Algorithm SHA256).Hash -ne $CandidateSha256) {
        throw 'Candidate MSI path or SHA-256 mismatch.'
    }
    $msi=$trial.FullName
    "Testing separate candidate MSI against the baseline ZIP. Candidate SHA-256: $CandidateSha256"
}
$work=Join-Path $root "artifacts\verify-$([Guid]::NewGuid().ToString('N'))"
$policy = @{}
if ($RequireSignerSha256) {
    . "$PSScriptRoot/windows-package-contract.ps1"
    # Fail before administrative extraction if the installer does not meet the signing policy.
    Assert-PackageSignature (Get-AuthenticodeSignature -LiteralPath $msi) $RequireSignerSha256
    $policy.RequireSignerSha256 = $RequireSignerSha256
}
New-Item $work -ItemType Directory | Out-Null
$extract=Start-Process msiexec.exe -ArgumentList "/a `"$msi`" /qn TARGETDIR=`"$work\msi`" /l*v `"$work\extract.log`"" -WindowStyle Hidden -PassThru -Wait
if($extract.ExitCode){throw "See $work\extract.log"}
$launchers=@(Get-ChildItem -LiteralPath "$work\msi" -Recurse -File -Filter droidlink.exe)
if($launchers.Count -ne 1){throw "Expected a single packaged CLI."}
$executable=$launchers[0].FullName
$base=Split-Path $executable
& "$PSScriptRoot/verify-symbols.ps1" -Payload $base -Revision $ExpectedRevision
$count=Assert-WindowsArchive (Join-Path $dir $downloads.Zip) $base
if ($CheckInstaller -or $RequireSignerSha256 -or $CandidateMsi) {
    & "$PSScriptRoot/test-windows-package.ps1" -Msi $msi -Payload $base @policy
}
& $executable validate "$base\community\registration.json" | Out-Null
if($LASTEXITCODE){throw "Packaged CLI failed"}
Expand-Archive -LiteralPath (Join-Path $dir $downloads.Cli) -DestinationPath "$work\cli"
& "$PSScriptRoot/verify-symbols.ps1" -Payload "$work\cli" -CliOnly -Revision $ExpectedRevision
dotnet "$work\cli\droidlink.dll" validate "$work\cli\community\registration.json" | Out-Null
if($LASTEXITCODE){throw "Portable CLI failed"}
"Verified five baseline hashes, portable CLI and $count identical Windows payload files."
