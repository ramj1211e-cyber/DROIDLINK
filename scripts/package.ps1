#requires -Version 7.2
[CmdletBinding()]
param([string]$Wix=$env:WIX_BIN, [switch]$SkipTests)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
Set-Location $root
if(!$IsWindows){throw 'Windows x64 is required for MSI packaging.'}
if(!$Wix -or !(Test-Path "$Wix/light.exe")){throw 'Set WIX_BIN to the WiX 3.14.1 binaries folder.'}
$Wix=(Resolve-Path $Wix).Path
if(!(Test-Path (Join-Path $root '.git'))){throw 'Use a Git checkout with the public GitHub origin for official packages.'}
$changes=git status --porcelain --untracked-files=normal
if($LASTEXITCODE -or $changes){throw 'Use a clean checkout. Commit reviewed source changes before packaging.'}
$revision=git rev-parse HEAD
if($LASTEXITCODE -or !$revision){throw 'Cannot determine source revision.'}
if(!$SkipTests){& "$PSScriptRoot/check.ps1"}
$version='0.1.1'
$out="$root/artifacts/release"
$build="$root/artifacts/pkg-$([guid]::NewGuid().ToString('N'))"
$payload="$build/app"
New-Item $payload,$out -ItemType Directory -Force | Out-Null
foreach($project in 'Desktop','Cli'){
    dotnet publish "src/$project" -c Release -r win-x64 --self-contained false -o $payload --nologo
    if($LASTEXITCODE){throw "Failed to publish $project"}
}
Copy-Item LICENSE,NOTICE,THIRD_PARTY.md,README.md $payload
Copy-Item docs/de.md "$payload/Handbuch.md"
Copy-Item schemas "$payload/schemas" -Recurse
Copy-Item licenses "$payload/licenses" -Recurse
foreach($name in 'LICENSE','NOTICE','README.md','THIRD_PARTY.md','Handbuch.md','licenses/dotnet.txt'){
    $path=Join-Path $payload $name
    [IO.File]::WriteAllText($path,[IO.File]::ReadAllText($path).Replace("`r`n","`n"))
}
if($revision){
    foreach($name in 'DroidLink.Desktop.dll','DroidLink.Core.dll','droidlink.dll'){
        $actual=(Get-Item "$payload/$name").VersionInfo.ProductVersion
        if($actual -ne "$version+$revision"){throw "Unexpected version for $name ($actual)"}
    }
}
& "$PSScriptRoot/verify-symbols.ps1" -Payload $payload -Revision $revision
$zip="$out/DROIDLINK-$version-win-x64.zip"
$msi="$out/DROIDLINK-$version-win-x64.msi"
# Keep ZIP order and timestamps stable across repeat builds.
$archive=[IO.Compression.ZipArchive]::new([IO.File]::Create($zip),[IO.Compression.ZipArchiveMode]::Create)
try{
    [string[]]$paths=(Get-ChildItem $payload -Recurse -File).FullName
    [Array]::Sort($paths,[StringComparer]::Ordinal)
    $files=$paths | ForEach-Object {Get-Item -LiteralPath $_}
    foreach($file in $files){
        $relative=[IO.Path]::GetRelativePath($payload,$file.FullName).Replace('\','/')
        $entry=$archive.CreateEntry($relative)
        $entry.LastWriteTime=[DateTimeOffset]::Parse('2000-01-01T00:00:00Z')
        $data=$entry.Open()
        try{$data.Write([IO.File]::ReadAllBytes($file.FullName))}finally{$data.Dispose()}
    }
}finally{$archive.Dispose()}
# Derive stable component GUIDs from product namespace and install path.
function New-ComponentId([string]$Relative){
    $digest=[Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("org.droidlink.win-x64/$Relative"))
    return [guid]::new([byte[]]$digest[0..15]).ToString()
}
$i=0
$parts=foreach($file in $files){
    $relative=[IO.Path]::GetRelativePath($payload,$file.FullName)
    $folder=switch([IO.Path]::GetDirectoryName($relative)){
        '' {'INSTALLDIR'}
        'community' {'COMMUNITY'}
        'schemas' {'SCHEMAS'}
        'licenses' {'LICENSES'}
        default {throw "Unexpected subdirectory: $relative"}
    }
    $guid=New-ComponentId $relative
    $source=[Security.SecurityElement]::Escape($file.FullName)
    $i++
    "<Component Id='C$i' Guid='$guid' Directory='$folder' Win64='yes'><File Id='F$i' Source='$source'/><RegistryValue Root='HKCU' Key='Software\DroidLink\Files' Name='$guid' Type='integer' Value='1' KeyPath='yes'/></Component>"
}
$xml=Get-Content "$PSScriptRoot/product.wxs" -Raw
$xml=$xml.Replace('<!-- components -->',($parts -join "`n")).Replace('VERSION_HERE',$version)
$xml.Replace('ICON_PATH',[Security.SecurityElement]::Escape("$root/docs/assets/droidlink.ico")) | Set-Content "$build/product.wxs" -Encoding utf8
# WiX's default UI asks the user to accept its own sample terms. Supply the actual license.
$license=(Get-Content LICENSE -Raw).Replace('\','\\').Replace('{','\{').Replace('}','\}').Replace("`r","").Replace("`n","\par ")
[IO.File]::WriteAllText("$build/license.rtf",'{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs18 '+$license+'}')
& "$Wix/candle.exe" -nologo -arch x64 "$build/product.wxs" -out "$build/product.wixobj"
if($LASTEXITCODE){throw "WiX compile failed"}
& "$Wix/light.exe" -nologo -ext "$Wix/WixUIExtension.dll" "-dWixUILicenseRtf=$build/license.rtf" -spdb -out $msi "$build/product.wixobj"
if($LASTEXITCODE){throw "WiX link failed"}
foreach($name in 'demo','mobile'){
    Copy-Item "artifacts/droidlink-$name.apk" "$out/DROIDLINK-$version-$name.apk"
}
Get-ChildItem $out -File | Where-Object Name -Match '^DROIDLINK-0\.1\.1-.*\.(msi|zip|apk)$' | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash $_).Hash.ToLowerInvariant())  $($_.Name)"
} | Set-Content "$out/SHA256SUMS.txt" -Encoding ascii
Get-Content "$out/SHA256SUMS.txt"
