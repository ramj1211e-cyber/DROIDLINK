#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Msi,
    [Parameter(Mandatory)][string]$Payload
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/windows-package-contract.ps1"
$summary = & "$PSScriptRoot/test-windows-package.ps1" -Msi $Msi -Payload $Payload
if ($summary.InstallerContract -ne 'Passed' -or $summary.SignerPolicy -ne 'Report only') {
    throw 'The Windows package preflight failed to return its report.'
}
'PASS real Windows Installer database and payload'
$payloadPath = (Resolve-Path -LiteralPath $Payload).Path
$contract = Read-MsiContract (Resolve-Path -LiteralPath $Msi).Path

# Modify only in-memory rows, never the input files.
function Expect-Rejection([scriptblock]$Action, [string]$Message, [string]$Label) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike $Message) { throw }
        "PASS rejected $Label"
        return
    }
    throw "Expected rejection: $Label"
}
function Change-Field($Row, [string]$Field, $Value, [string]$Message) {
    $old = $Row[$Field]
    try {
        $Row[$Field] = $Value
        Expect-Rejection { Assert-MsiContract $contract $payloadPath $summary.Version } $Message "modified $Field"
    } finally { $Row[$Field] = $old }
}
Change-Field $contract.Properties UpgradeCode 'different' 'MSI product*'
Change-Field $contract.Properties ProductVersion '0.0.0' 'MSI product*'
Change-Field $contract.Properties ALLUSERS '1' 'Expected a per-user*'
Change-Field $contract WordCount 2 'Expected a per-user*'
Change-Field $contract Template 'Intel;1033' 'Expected a per-user*'
Change-Field $contract.Media[0] Cabinet 'external.cab' 'Expected embedded*'
Change-Field $contract.Upgrade[0] Attributes 0 'MSI upgrade range*'
Change-Field $contract Conditions @() 'MSI upgrade range*'
$install = $contract.Directories | Where-Object Directory -eq 'INSTALLDIR'
Change-Field $install Directory_Parent 'ProgramFiles64Folder' 'MSI installation directory*'
Change-Field $contract.Registry[0] Root 2 'Expected 64-bit*'
Change-Field $contract.Features[0] Feature_ 'Other' 'Unexpected MSI feature*'
Change-Field $contract.Shortcuts[0] Target '[INSTALLDIR]Other.exe' 'Start menu shortcut*'
Change-Field $contract.Files[0] FileSize -1 'MSI file path or size*'
Change-Field $contract.Files[0] FileName 'missing-file' 'MSI file path or size*'
$component = $contract.Components | Where-Object Component -eq $contract.Files[0].Component_
Change-Field $component ComponentId '{00000000-0000-0000-0000-000000000000}' 'MSI file component identity*'
Expect-Rejection {
    & "$PSScriptRoot/test-windows-package.ps1" -Msi $Msi -Payload $Payload -RequireSignerSha256 ('0' * 64)
} 'Expected a valid*' 'incorrect certificate pin on real package'
try {
    & "$PSScriptRoot/test-windows-package.ps1" -Msi $Msi -Payload $Payload -RequireSignerSha256 ''
    throw 'Empty explicit signing pin was accepted.'
} catch [System.Management.Automation.ParameterBindingException] { 'PASS rejected empty signing pin' }

# These stubs exercise policy decisions only. No signing key or trust-store change.
$pin = '1' * 64
$signature = @{
    Status = 'Valid'; SignatureType = 'Authenticode'; TimeStamperCertificate = $true
    SignerCertificate = [pscustomobject]@{}
}
$signature.SignerCertificate | Add-Member ScriptMethod GetCertHashString {
    param($Algorithm)
    if ($Algorithm.Name -ne 'SHA256') { throw 'Unexpected hash algorithm.' }
    '1' * 64
}
Assert-PackageSignature $signature $pin
'PASS synthetic signer policy (not evidence of a signed release)'
Expect-Rejection { Assert-PackageSignature $signature ('0' * 64) } 'Expected a valid*' 'wrong signer on simulated signature'
foreach ($field in 'Status', 'SignatureType', 'TimeStamperCertificate', 'SignerCertificate') {
    $old = $signature[$field]
    $signature[$field] = $null
    Expect-Rejection { Assert-PackageSignature $signature $pin } 'Expected a valid*' "missing $field"
    $signature[$field] = $old
}
