#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Wix=$env:WIX_BIN,
    [switch]$SkipTests,
    [ValidatePattern('\A[A-Za-z0-9][A-Za-z0-9-]{0,31}\z')][string]$Wix7Candidate
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/release-manifest.ps1"
$root=Split-Path $PSScriptRoot
Set-Location $root
if(!$IsWindows){throw 'Windows x64 is required for MSI packaging.'}
if(!$Wix -or !(Test-Path -LiteralPath "$Wix/light.exe")){throw 'Set WIX_BIN to the WiX 3.14.1 binaries folder.'}
$Wix=(Resolve-Path -LiteralPath $Wix).Path
if(!(Test-Path (Join-Path $root '.git'))){throw 'Use a Git checkout with the public GitHub origin for official packages.'}
$changes=git status --porcelain --untracked-files=normal
if($LASTEXITCODE -or $changes){throw 'Use a clean checkout. Commit reviewed source changes before packaging.'}
$revision=git rev-parse HEAD
if($LASTEXITCODE -or !$revision){throw 'Cannot determine source revision.'}
$version=Get-ReleaseVersion
$downloads=Get-ReleaseFiles $version
$runtime='10.0.16'
$out="$root/artifacts/release"
$build="$root/artifacts/pkg-$([guid]::NewGuid().ToString('N'))"
if($Wix7Candidate){
    # Never overwrite an earlier trial or the regular release when preparing the migration.
    $build="$root/artifacts/candidate-$Wix7Candidate"
    New-Item -ItemType Directory -Path $build | Out-Null
    $out="$build/baseline"
}elseif((Test-Path -LiteralPath $out) -and (Get-ChildItem -LiteralPath $out -Force | Select-Object -First 1)){
    throw 'artifacts/release is not empty. Use a fresh checkout or an isolated -Wix7Candidate trial.'
}
if(!$SkipTests){& "$PSScriptRoot/check.ps1"}
$payload="$build/app"
New-Item $payload,$out -ItemType Directory -Force | Out-Null
foreach($project in 'Desktop','Cli'){
    dotnet publish "src/$project" -c Release -r win-x64 --self-contained true "-p:RuntimeFrameworkVersion=$runtime" -p:TargetLatestRuntimePatch=true -p:SatelliteResourceLanguages=de -o $payload --nologo
    if($LASTEXITCODE){throw "Failed to publish $project"}
}
foreach($name in 'DroidLink.Desktop','droidlink'){
    $frameworks=(Get-Content "$payload/$name.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
    if(!$frameworks -or @($frameworks | Where-Object version -ne $runtime).Count){throw "Update and review the runtime pin for $name"}
}
Copy-Item LICENSE,NOTICE,THIRD_PARTY.md,README.md $payload
Copy-Item docs/de.md "$payload/Handbuch.md"
Copy-Item schemas "$payload/schemas" -Recurse
Copy-Item licenses "$payload/licenses" -Recurse
$packages=(Get-Content src/Desktop/obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable).packageFolders.Keys
foreach($pack in 'Microsoft.NETCore.App','Microsoft.WindowsDesktop.App'){
    $dir=$packages | ForEach-Object {Join-Path $_ "$($pack.ToLowerInvariant()).runtime.win-x64/$runtime"} | Where-Object {Test-Path $_} | Select-Object -First 1
    if(!$dir){throw "Missing runtime pack $pack $runtime"}
    $licenseFile=Get-ChildItem "$dir/LICENSE*" -File | Select-Object -First 1
    if(!$licenseFile){throw "Missing license for $pack"}
    Copy-Item $licenseFile.FullName "$payload/licenses/$pack-LICENSE.txt"
    if(Test-Path "$dir/THIRD-PARTY-NOTICES.TXT"){
        Copy-Item "$dir/THIRD-PARTY-NOTICES.TXT" "$payload/licenses/$pack-NOTICES.txt"
    }
}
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
$zip=Join-Path $out $downloads.Zip
$msi=Join-Path $out $downloads.Msi
# Keep ZIP order and timestamps stable across repeat builds.
function Write-PortableArchive([string]$Source,[string]$Destination){
    $archive=[IO.Compression.ZipArchive]::new([IO.File]::Create($Destination),[IO.Compression.ZipArchiveMode]::Create)
    try{
        [string[]]$paths=(Get-ChildItem $Source -Recurse -File).FullName
        [Array]::Sort($paths,[StringComparer]::Ordinal)
        foreach($path in $paths){
            $relative=[IO.Path]::GetRelativePath($Source,$path).Replace('\','/')
            $entry=$archive.CreateEntry($relative)
            $entry.LastWriteTime=[DateTimeOffset]::Parse('2000-01-01T00:00:00Z')
            $data=$entry.Open()
            try{$data.Write([IO.File]::ReadAllBytes($path))}finally{$data.Dispose()}
            Get-Item -LiteralPath $path
        }
    }finally{$archive.Dispose()}
}
$files=Write-PortableArchive $payload $zip
$cli="$build/cli"
dotnet publish src/Cli -c Release --no-self-contained -p:UseAppHost=false -o $cli --nologo
if($LASTEXITCODE){throw 'Portable CLI publish failed.'}
& "$PSScriptRoot/verify-symbols.ps1" -Payload $cli -Revision $revision -CliOnly
foreach($item in 'LICENSE','NOTICE','THIRD_PARTY.md','schemas','community'){
    Copy-Item "$payload/$item" -Destination $cli -Recurse
}
if(!(Test-Path "$cli/community/registration.json")){throw "Portable CLI workflow missing"}
Copy-Item licenses -Destination $cli -Recurse
Copy-Item docs/cli.md "$cli/README.md"
Copy-Item sdk,examples -Destination $cli -Recurse
Write-PortableArchive $cli (Join-Path $out $downloads.Cli) | Out-Null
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
        'de' {'GERMAN'}
        default {throw "Unexpected subdirectory: $relative"}
    }
    $guid=New-ComponentId $relative
    $source=[Security.SecurityElement]::Escape($file.FullName)
    $i++
    "<Component Id='C$i' Guid='$guid' Directory='$folder' Win64='yes'><File Id='F$i' Source='$source'/><RegistryValue Root='HKCU' Key='Software\DroidLink\Files' Name='$guid' Type='integer' Value='1' KeyPath='yes'/></Component>"
}
function Write-InstallerSource([string]$Template,[string]$Components){
    $xml=Get-Content -LiteralPath "$PSScriptRoot/$Template" -Raw
    $xml=$xml.Replace('VERSION_HERE',$version).Replace('ICON_PATH',[Security.SecurityElement]::Escape("$root/docs/assets/droidlink.ico"))
    $xml.Replace('<!-- components -->',$Components) | Set-Content -LiteralPath "$build/$Template" -Encoding utf8
}
$components=$parts -join "`n"
Write-InstallerSource 'product.wxs' $components
# WiX's default UI asks the user to accept its own sample terms. Supply the actual license.
$license=(Get-Content LICENSE -Raw).Replace('\','\\').Replace('{','\{').Replace('}','\}').Replace("`r","").Replace("`n","\par ")
[IO.File]::WriteAllText("$build/license.rtf",'{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs18 '+$license+'}')
& "$Wix/candle.exe" -nologo -arch x64 "$build/product.wxs" -out "$build/product.wixobj"
if($LASTEXITCODE){throw "WiX compile failed"}
& "$Wix/light.exe" -nologo -ext "$Wix/WixUIExtension.dll" "-dWixUILicenseRtf=$build/license.rtf" -spdb -out $msi "$build/product.wixobj"
if($LASTEXITCODE){throw "WiX link failed"}
foreach($name in 'demo','mobile'){
    Copy-Item "artifacts/droidlink-$name.apk" (Join-Path $out $downloads[$name])
}
Get-ReleaseManifest $out $downloads | Set-Content "$out/SHA256SUMS.txt" -Encoding ascii
Get-Content "$out/SHA256SUMS.txt"
if($Wix7Candidate){
    # The legacy package and modern authoring share exactly the same files, IDs, license and icon.
    Write-InstallerSource 'product.wix7.wxs' $components.Replace("Win64='yes'","Bitness='always64'")
    "Prepared WiX 7 source only in $build. No WiX 7 tools were invoked. See docs/windows-packaging.md."
}
