#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Msi,
    [Parameter(Mandatory)][string]$Payload,
    [ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$RequireSignerSha256
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'The MSI contract check requires Windows.' }
. "$PSScriptRoot/windows-package-contract.ps1"

$msiFile = Get-Item -LiteralPath $Msi
$directory = Get-Item -LiteralPath $Payload
if ($msiFile.PSIsContainer -or $msiFile.Extension -ne '.msi' -or !$directory.PSIsContainer) {
    throw 'Specify a trusted MSI and its unpacked application folder.'
}
$project = [xml](Get-Content -LiteralPath "$PSScriptRoot/../Directory.Build.props" -Raw)
$version = $project.Project.PropertyGroup.Version
$contract = Read-MsiContract $msiFile.FullName
Assert-MsiContract $contract $directory.FullName $version

# Embedded signature checks are path-based; a catalog match is not a publisher signature.
$status = [ordered]@{
    Version = $version
    InstallerContract = 'Passed'
    PayloadFiles = $contract.Files.Count
    SignerPolicy = if ($RequireSignerSha256) { 'Pinned' } else { 'Report only' }
}
foreach ($item in @($msiFile.FullName, (Join-Path $directory.FullName 'DroidLink.Desktop.exe'),
    (Join-Path $directory.FullName 'droidlink.exe'))) {
    $signature = Get-AuthenticodeSignature -LiteralPath $item
    Assert-PackageSignature $signature $RequireSignerSha256
    $status[[IO.Path]::GetFileName($item)] = $signature.Status.ToString()
}
[pscustomobject]$status
