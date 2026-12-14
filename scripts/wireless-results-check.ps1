#requires -Version 7.2
# Exercise the public entry point only with invented choices. Never call ADB.
$ErrorActionPreference = 'Stop'
$pwsh = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
$sheet = Join-Path $PSScriptRoot 'wireless-results.ps1'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('wireless-sheet-' + [Guid]::NewGuid().ToString('N'))

function Invoke-Sheet([string]$Mode, [string]$Choices = '', [int]$Exit = 0, [switch]$SingleLine) {
    $psi = [Diagnostics.ProcessStartInfo]::new($pwsh)
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WorkingDirectory = $temp
    $psi.RedirectStandardInput = $psi.RedirectStandardOutput = $psi.RedirectStandardError = $true
    $psi.Environment['PATH'] = ''
    foreach ($arg in '-NoProfile', '-NoLogo', '-File', $sheet, $Mode) { $psi.ArgumentList.Add($arg) }
    $proc = [Diagnostics.Process]::Start($psi)
    try {
        $stdout = $proc.StandardOutput.ReadToEndAsync()
        $stderr = $proc.StandardError.ReadToEndAsync()
        if ($SingleLine) { $proc.StandardInput.WriteLine($Choices) }
        elseif ($Choices) { $proc.StandardInput.WriteLine(($Choices.ToCharArray() -join [Environment]::NewLine)) }
        $proc.StandardInput.Close()
        if (!$proc.WaitForExit(20000)) { $proc.Kill($true); $proc.WaitForExit(); throw 'Sheet timed out' }
        $text = $stdout.GetAwaiter().GetResult().Trim()
        $prompts = $stderr.GetAwaiter().GetResult()
        if ($proc.ExitCode -ne $Exit -or ($text + $prompts) -match 'private-marker|Manual \(unverified\)' -or
            ($Exit -ne 0 -and $text)) { throw 'Unexpected result or disclosure' }
        if ($text) {
            $lines = $text -split '\r?\n'
            if ($lines.Count -lt 3 -or ($lines | Where-Object { ($_ -split '\|').Length -ne 16 }) -or
                ($lines[2..($lines.Count-1)] | Where-Object { !$_.StartsWith('| Synthetic only |') })) {
                throw 'Expected only synthetic rows with 14 columns'
            }
        }
        return [pscustomobject]@{ Text=$text; Prompts=$prompts }
    } finally { $proc.Dispose() }
}

function Test-Row([string]$Choices, [string]$Tail, [string]$MustSee = '', [string]$MustNotSee = '') {
    $run = Invoke-Sheet '-Practice' $Choices
    if (!$run.Text.EndsWith($Tail) -or !$run.Prompts.Contains($MustSee) -or
        ($MustNotSee -and $run.Prompts.Contains($MustNotSee))) { throw "Invalid synthetic case: $Choices" }
}

try {
    [void][IO.Directory]::CreateDirectory($temp)
    $examples = (Invoke-Sheet '-Examples').Text
    foreach ($band in '11-12', '13-14', '15+') {
        if (!$examples.Contains("| $band |")) { throw 'Missing Android band' }
    }
    if (($examples -split '\r?\n').Count -ne 6) { throw 'Wrong fixture count' }
    $manual = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../docs/wireless-hardware-matrix.md')
    if (!$manual.Replace([string][char]13, '').Contains($examples.Replace([string][char]13, ''))) {
        throw 'Documented fixture matrix differs from the public command'
    }
    Test-Row 'AARPPPPPCPRY' '| changed | P | P | P | P | P | P | P | P | 8/8 pass |'
    Test-Row 'bbopppppspry' '| same | P | P | P | P | P | P | P | P | 8/8 pass |'
    Test-Row 'CXXPPPPPKPRY' '| unknown | P | P | P | P | P | P | P | P | 8/8 pass |'
    Test-Row 'BBOPPPPNPRY' '| B:one-network | B:one-network | P | P | blocked |' 'fresh local session on A' 'W6 Recovery:'
    Test-Row 'AARPPPPPCPTY' '| P | B:inconclusive | blocked |' 'cannot prove revocation'
    Test-Row 'AARPPPPPCPFY' '| P | F:access | STOP - private |' 'SECURITY.md'
    Test-Row 'AARPPFY' '| F:access | - | - | - | - | - | STOP - private |' 'Press Esc' 'W4 Restart:'
    Test-Row 'AARPMY' '| B:mDNS | - | - | - | - | - | - | blocked |' 'discovery name' 'W3 Esc:'
    Test-Row 'AARPPPPPMY' '| B:mDNS | - | - | blocked |' 'discovery name' 'W7 Forget:'
    Test-Row 'AARPPPPLY' '| B:no-loss | - | - | - | blocked |' 'Press Esc' 'W6 Recovery:'
    Test-Row 'AARPPPPPCLY' '| B:no-loss | - | blocked |' 'Press Esc' 'W8 Reconnect'
    Test-Row 'AARUY' '| B:unsafe | - | - | - | - | - | - | - | blocked |' 'Do not approve' 'W2 Connect:'
    Test-Row 'AARBY' '| B:unclear | - | - | - | - | - | - | - | blocked |' 'Do not infer' 'W2 Connect:'
    foreach ($cancel in 'Q', 'AARPPPPPCPRQ') {
        if ((Invoke-Sheet '-Practice' $cancel).Text) { throw 'Printed a discarded record' }
    }
    foreach ($bad in 'AAR', 'AARPPPPPCPPY', 'AARPPPPPCPRYextra') {
        [void](Invoke-Sheet '-Practice' $bad 2)
    }
    [void](Invoke-Sheet '-Practice' 'private-marker' 2 -SingleLine)
    [void](Invoke-Sheet '-private-marker' '' 2)
    [void](Invoke-Sheet '-Record' '' 2)
    if ([IO.Directory]::GetFileSystemEntries($temp).Length) { throw 'Unexpected file written' }
    'PASS  Offline sheet: synthetic version matrix, 13 case paths, cancellation, invalid input and recording boundaries.'
} finally {
    if ([IO.Directory]::Exists($temp)) { [IO.Directory]::Delete($temp) }
}
