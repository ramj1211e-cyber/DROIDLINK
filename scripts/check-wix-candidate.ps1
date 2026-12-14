#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Trial)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/release-manifest.ps1"

# Source-level parity only. No WiX 7 execution or Windows Installer installation here.
function Assert-Authoring($Legacy, $Modern, [int]$FileCount) {
    $old = $Legacy.Wix.Product
    $new = $Modern.Wix.Package
    $ns = 'http://wixtoolset.org/schemas/v4/wxs'
    $ui = $Modern.GetElementsByTagName('WixUI', "$ns/ui")
    if ($Modern.DocumentElement.NamespaceURI -cne $ns -or $new.Scope -cne 'perUser' -or
        $new.InstallerVersion -ne '500' -or $new.Compressed -ne 'yes' -or
        $new.Version -cne (Get-ReleaseVersion) -or $ui.Count -ne 1 -or $ui[0].Id -cne 'WixUI_Minimal') {
        throw 'Candidate scope, version or UI changed.'
    }
    foreach ($attribute in 'Name','Manufacturer','Language','UpgradeCode','Version') {
        if ($old.GetAttribute($attribute) -cne $new.GetAttribute($attribute)) { throw "Different $attribute." }
    }
    # Normalize only the schema namespace and the intentional 64-bit attribute rename.
    function Convert-LegacyXml([string]$Xml) {
        $Xml.Replace($Legacy.DocumentElement.NamespaceURI, $ns).Replace('Win64="yes"', 'Bitness="always64"')
    }
    foreach ($element in 'MajorUpgrade','MediaTemplate','Icon','Property','ComponentGroup','Feature') {
        $expected = Convert-LegacyXml ($old.$element.OuterXml -join '')
        if (!$expected -or $expected -cne ($new.$element.OuterXml -join '')) { throw "Different $element." }
    }
    if ($new.ComponentGroup.Component.Count -ne $FileCount + 1 -or $new.StandardDirectory.Count -ne 2) {
        throw 'Unexpected component or standard directory count.'
    }
    foreach ($folder in $old.Directory.Directory) {
        $target = @($new.StandardDirectory | Where-Object Id -CEQ $folder.Id)
        if ($target.Count -ne 1 -or (Convert-LegacyXml $folder.InnerXml) -cne $target[0].InnerXml) {
            throw 'Different directory layout.'
        }
    }
}

function Expect-Rejection([scriptblock]$Action, [string]$Message) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike $Message) { throw }
        return
    }
    throw "Expected rejection: $Message"
}

$dir = (Resolve-Path -LiteralPath $Trial).Path
$baseline = Join-Path $dir 'baseline'
$downloads = Get-ReleaseFiles (Get-ReleaseVersion)
Assert-ReleaseManifest $baseline $downloads
$report = & "$PSScriptRoot/test-windows-package.ps1" -Msi (Join-Path $baseline $downloads.Msi) -Payload "$dir/app"
$count = Assert-WindowsArchive (Join-Path $baseline $downloads.Zip) (Resolve-Path -LiteralPath "$dir/app").Path
if ($count -ne $report.PayloadFiles) { throw 'Baseline inventory mismatch.' }
$before = [xml](Get-Content -LiteralPath "$dir/product.wxs" -Raw)
$after = [xml](Get-Content -LiteralPath "$dir/product.wix7.wxs" -Raw)
Assert-Authoring $before $after $count
"PASS WiX 3 baseline and WiX 7 source parity for $count files (not a WiX 7 build)"

# Modify only in-memory candidate XML and exercise the real verifier's pre-extraction guards.
$after.Wix.Package.Scope = 'perMachine'
Expect-Rejection { Assert-Authoring $before $after $count } 'Candidate scope*'
$after.Wix.Package.Scope = 'perUser'
$after.Wix.Package.ComponentGroup.Component[0].Bitness = 'always32'
Expect-Rejection { Assert-Authoring $before $after $count } 'Different ComponentGroup*'
$msi = Join-Path $baseline $downloads.Msi
Expect-Rejection { & "$PSScriptRoot/verify-release.ps1" -Release $baseline -CandidateMsi $msi } 'Specify both*'
Expect-Rejection {
    & "$PSScriptRoot/verify-release.ps1" -Release $baseline -CandidateMsi $msi -CandidateSha256 ('0' * 64)
} 'Candidate MSI path or SHA-256 mismatch*'
'PASS rejected scope and component drift, missing and incorrect candidate pins'

if ((Get-ReleaseFiles '2.31.4000').Msi -cne 'DROIDLINK-2.31.4000-win-x64.msi') { throw 'Version drift.' }
foreach ($invalid in '1.2','1.2.3.4','1.2.3-rc','01.2.3','256.0.0','0.256.0','0.0.65536','../1.2.3') {
    Expect-Rejection { Get-ReleaseFiles $invalid } 'Expected a canonical*'
}
'PASS release filenames and rejected invalid MSI versions'
