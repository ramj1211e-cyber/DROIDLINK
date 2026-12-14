#requires -Version 7.2
param([string]$Emulator,[switch]$WithCodex)
$ErrorActionPreference="Stop"
Set-Location (Split-Path $PSScriptRoot)
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
if($IsWindows){dotnet build DroidLink.slnx -c Release}
else {dotnet build src/Cli -c Release}
if($LASTEXITCODE){throw "Build failed"}
dotnet run -c Release --project src/Tests
if($LASTEXITCODE){throw "Tests failed"}
if($Emulator){
    if($Emulator -notmatch '^emulator-[0-9]+$'){throw "Specify a dedicated emulator"}
    $apk=(Resolve-Path artifacts/droidlink-demo.apk).Path
    $dir="artifacts/reports/$([Guid]::NewGuid().ToString('N'))"
    $cli="src/Cli/bin/Release/net10.0/droidlink"
    if($IsWindows){$cli+=".exe"}
    $hash=(Get-FileHash $apk).Hash
    & $cli install $Emulator $apk $hash
    if($LASTEXITCODE){throw "Install failed"}
    & $cli run $Emulator community/registration.json "$dir/registration" --lab $hash
    if($LASTEXITCODE){throw "Registration failed"}
    dotnet run -c Release --project src/Tests -- --emulator $Emulator $apk "$dir/negative"
    if($LASTEXITCODE){throw "Emulator checks failed"}
    if($WithCodex){
        node scripts/cancel-check.mjs $cli $Emulator $apk
        if($LASTEXITCODE){throw "MCP cancellation test failed"}
        node scripts/codex-check.mjs $cli $Emulator $apk
        if($LASTEXITCODE){throw "Codex test failed"}
    }
}
