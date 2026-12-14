#requires -Version 7.2
# Run after scripts/check.ps1. Do not provide a serial, address, PIN or ADB path.
# The built test apphost is the only ADB the child CLI can resolve.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$ext = if ($IsWindows) { '.exe' } else { '' }
$cli = Join-Path $root "src/Cli/bin/Release/net10.0/droidlink$ext"
$tests = Join-Path $root 'src/Tests/bin/Release/net10.0'
$files = @("DroidLink.Tests$ext", 'DroidLink.Tests.dll', 'DroidLink.Tests.deps.json',
    'DroidLink.Tests.runtimeconfig.json', 'DroidLink.Core.dll', 'droidlink.dll')
if (!(Test-Path -LiteralPath $cli -PathType Leaf)) { throw 'Build the CLI with scripts/check.ps1 first.' }
foreach ($name in $files) {
    if (!(Test-Path -LiteralPath (Join-Path $tests $name) -PathType Leaf)) { throw 'Build src/Tests in Release first.' }
}

$token = [Guid]::NewGuid().ToString('N')
$sdk = Join-Path ([IO.Path]::GetTempPath()) "droidlink-wireless-$token"
$platform = Join-Path $sdk 'platform-tools'
$trace = Join-Path ([IO.Path]::GetTempPath()) "droidlink-wifi-$token.txt"
$copied = [Collections.Generic.List[string]]::new()

function Test-Command([string]$Scenario, [string]$Op, [int]$Exit, [string]$Expected,
                      [string]$Target = '192.168.10.1:41410', [string]$Pin = '123456') {
    [IO.File]::WriteAllText($trace, '')
    $start = [Diagnostics.ProcessStartInfo]::new($cli)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.Environment['DROIDLINK_TEST_WIRELESS_FIXTURE'] = $token + ':' + $Scenario
    $start.Environment['ANDROID_HOME'] = $start.Environment['ANDROID_SDK_ROOT'] = $sdk
    $start.Environment['PATH'] = ''
    $start.ArgumentList.Add($Op)
    $start.ArgumentList.Add($Target)
    $proc = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $proc.StandardOutput.ReadToEndAsync()
        $stderr = $proc.StandardError.ReadToEndAsync()
        if ($Op -eq 'pair') { $proc.StandardInput.WriteLine($Pin) }
        $proc.StandardInput.Close()
        if (!$proc.WaitForExit(20000)) { $proc.Kill($true); $proc.WaitForExit(); throw "Timeout: $Scenario" }
        $output = $stdout.GetAwaiter().GetResult().Trim()
        $errorText = $stderr.GetAwaiter().GetResult().Trim()
        if ($proc.ExitCode -ne $Exit -or [IO.File]::ReadAllText($trace) -cne $Expected) {
            throw "Unexpected exit or ADB sequence: $Scenario"
        }
        if (($output + $errorText) -match '192\.168\.|127\.0\.0\.1|12345|adb-example|adb-test') {
            throw "Raw fixture data disclosed: $Scenario"
        }
        if ($Exit -ne 0) {
            if ($output -or !$errorText -or $errorText.Contains('Physical size')) { throw "Expected a refusal: $Scenario" }
        } elseif ($Op -eq 'info') {
            if ($errorText -or ($output | ConvertFrom-Json).model -cne 'Test') { throw 'Invalid simulated device information.' }
        } else {
            $field = if ($Op -eq 'pair') { 'paired' } else { 'connected' }
            if ($output -cne ('{"' + $field + '":true}')) { throw "Invalid confirmation: $Scenario" }
        }
        Write-Output "PASS  simulated CLI: $Scenario"
    } finally { $proc.Dispose() }
}

try {
    [void][IO.Directory]::CreateDirectory($platform)
    foreach ($name in $files) {
        $alias = if ($name -eq "DroidLink.Tests$ext") { "adb$ext" } else { $name }
        $file = Join-Path $platform $alias
        [IO.File]::Copy((Join-Path $tests $name), $file)
        $copied.Add($file)
    }
    # Trace: p pair (code on stdin); c connect; d devices; v serial check; m metadata.
    Test-Command paired pair 0 'p' '192.168.10.1:41489'
    Test-Command wrong-pair pair 2 'p' '192.168.10.1:41489'
    Test-Command expired-code pair 2 'p' '192.168.10.1:41489'
    Test-Command invalid-code pair 2 '' '192.168.10.1:41489' '12345'
    Test-Command invalid-address connect 2 '' '127.0.0.1:41410'
    Test-Command wrong-port connect 2 'c'
    Test-Command ready connect 0 'cd'
    Test-Command moved connect 0 'cdd'
    Test-Command stale connect 2 'cddddd'
    Test-Command late-revoke connect 2 'cdd'
    Test-Command shared-id connect 2 'cd'
    Test-Command recovery connect 2 'cd'
    Test-Command bootloader connect 2 'cd'
    Test-Command metadata info 0 'dvmmmmv'
    Test-Command reused-id info 2 'dv'
    Test-Command restart info 2 'dvmm'
    Test-Command switched-id info 2 'dvmmmmv'
} finally {
    [IO.File]::Delete($trace)
    foreach ($file in $copied) { [IO.File]::Delete($file) }
    if ([IO.Directory]::Exists($platform)) { [IO.Directory]::Delete($platform) }
    if ([IO.Directory]::Exists($sdk)) { [IO.Directory]::Delete($sdk) }
}
