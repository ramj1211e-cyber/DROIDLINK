#requires -Version 7.2
[CmdletBinding()]
param([string]$Release="artifacts/release")
# Administrative extraction only. No installation, registry changes or elevated shell.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
Set-Location $root
$dir=(Resolve-Path $Release).Path
$checks=Get-Content "$dir/SHA256SUMS.txt"
if($checks.Count -ne 5 -or ($checks | Sort-Object -Unique).Count -ne 5){throw "Expected five unique downloads"}
foreach($line in $checks){
    if($line -notmatch '^([0-9a-f]{64})  (DROIDLINK-0\.1\.1-(?:cli-dotnet10\.zip|win-x64\.(?:zip|msi)|(?:demo|mobile)\.apk))$'){throw "Unexpected manifest item"}
    $name=$Matches[2]
    $expected=$Matches[1]
    if((Get-FileHash "$dir/$name").Hash -ne $expected){throw "Hash mismatch: $name"}
}
$work=Join-Path $root "artifacts\verify-$([Guid]::NewGuid().ToString('N'))"
$msi=Join-Path $dir 'DROIDLINK-0.1.1-win-x64.msi'
New-Item $work -ItemType Directory | Out-Null
$extract=Start-Process msiexec.exe -ArgumentList "/a `"$msi`" /qn TARGETDIR=`"$work\msi`" /l*v `"$work\extract.log`"" -WindowStyle Hidden -PassThru -Wait
if($extract.ExitCode){throw "See $work\extract.log"}
Expand-Archive "$dir\DROIDLINK-0.1.1-win-x64.zip" "$work\zip"
$executable=(Get-ChildItem "$work\msi" -Recurse -Filter droidlink.exe).FullName
if(!$executable){throw "CLI missing"}
$base=Split-Path $executable
& "$PSScriptRoot/verify-symbols.ps1" -Payload $base
$files=Get-ChildItem "$work\zip" -File -Recurse
if($files.Count -ne (Get-ChildItem $base -File -Recurse).Count){throw "Payload count mismatch"}
foreach($file in $files){
    $path=[IO.Path]::GetRelativePath("$work\zip",$file.FullName)
    if((Get-FileHash (Join-Path $base $path)).Hash -ne (Get-FileHash $file.FullName).Hash){throw "Mismatch: $path"}
}
& $executable validate "$base\community\registration.json" | Out-Null
if($LASTEXITCODE){throw "Packaged CLI failed"}
Expand-Archive "$dir\DROIDLINK-0.1.1-cli-dotnet10.zip" "$work\cli"
& "$PSScriptRoot/verify-symbols.ps1" -Payload "$work\cli" -CliOnly
dotnet "$work\cli\droidlink.dll" validate "$work\cli\community\registration.json" | Out-Null
if($LASTEXITCODE){throw "Portable CLI failed"}
"Verified five hashes, portable CLI and $($files.Count) identical Windows payload files."
