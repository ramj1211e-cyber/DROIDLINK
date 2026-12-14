#requires -Version 7.2
# Offline observation sheet. No ADB, device discovery, clipboard, file output or network.
$ErrorActionPreference = 'Stop'
if (!$args.Count -or ($args.Count -eq 1 -and $args[0] -in '-Help', '--help')) {
    'Use -Examples for a synthetic matrix, -Practice for a rehearsal, or -Record for an owner-observed run.'
    'See docs/wireless-hardware-matrix.md first. Never enter an address, code or device name.'
    exit 0
}
if ($args.Count -ne 1 -or $args[0] -notin '-Record', '-Practice', '-Examples') {
    [Console]::Error.WriteLine('Use only -Record, -Practice or -Examples. No device arguments are accepted.')
    exit 2
}
$mode = $args[0]
if ($mode -eq '-Record' -and ([Console]::IsInputRedirected -or [Console]::IsOutputRedirected)) {
    [Console]::Error.WriteLine('Owner observations require an interactive console. Use -Practice for synthetic input.')
    exit 2
}

# One letter per line. Only fixed labels, never user-supplied text, reach the table.
function Read-Choice([string]$Question, [string]$Allowed) {
    if ($mode -eq '-Examples') {
        $key = [string]$sample.Dequeue()
    } else {
        [Console]::Error.WriteLine($Question)
        if ([Console]::IsInputRedirected) {
            $key = [string][char][Console]::Read()
            $end = [Console]::Read()
            if ($end -eq 13) { $end = [Console]::Read() }
            if ($end -notin 10, -1) { throw 'Invalid choice' }
        } else {
            # Hide keystrokes, including accidental pastes. Consume the line without retaining it.
            $key = ''
            while (($pressed = [Console]::ReadKey($true)).Key -ne 'Enter') {
                $key = if ($key) { '?' } else { [string]$pressed.KeyChar }
            }
        }
    }
    if ($key -cnotmatch '\A[A-Za-z]\z') { throw 'Invalid choice' }
    $key = $key.ToUpperInvariant()
    if ($key -eq 'Q') { throw [OperationCanceledException]::new() }
    if (!$Allowed.Contains($key)) { throw 'Invalid choice' }
    return $key
}

$questions = @(
    @{ Keys='P'; Text='W1 Pair: P paired, code field cleared and desktop locked.' }
    @{ Keys='PM'; Text='W2 Connect: P unique ready endpoint, no selection or session; M mDNS only.' }
    @{ Keys='P'; Text='W3 Esc: P locked after refresh, no grant.' }
    @{ Keys='P'; Text='W4 Restart: P locked with no device selected.' }
    @{ Keys='PNL'; Text='W5 Loss: P loss observed and access cleared; N no second network; L no observed loss within 30 s.' }
    @{ Keys='CSKM'; Text='W6 Recovery: no automatic selection or grant, explicit fresh session. Port C changed, S same, K unknown; M mDNS only.' }
    @{ Keys='PL'; Text='W7 Forget: P test PC removed, loss observed and access cleared; L still connected after 30 s.' }
    @{ Keys='RT'; Text='W8 Reconnect without pairing: R explicit authorization refusal; T timeout or generic error; F forgotten PC connected.' }
)
$blocks = @{
    B = @('B:unclear', 'Do not infer a pass. Review the prerequisites before starting a new run.')
    L = @('B:no-loss', 'Do not proceed without an observed disconnect. Check the test setup locally.')
    M = @('B:mDNS', 'Verify the current endpoint on the test phone. Do not select by a discovery name.')
    T = @('B:inconclusive', 'A timeout or generic error cannot prove revocation. Do not retry or approve a prompt.')
    U = @('B:unsafe', 'Do not approve prompts. Recheck the device, network and host with the owner.')
    F = @('F:access', 'Close the desktop. Keep the result private and follow SECURITY.md for unexpected access.')
}

function New-Observation {
    $source = if ($mode -eq '-Record') { 'Manual (unverified)' } else { 'Synthetic only' }
    $os = @{A='11-12'; B='13-14'; C='15+'}[(Read-Choice 'Android: A 11-12, B 13-14, C 15+.' 'ABC')]
    $group = @{A='A'; B='B'; X='unknown'}[(Read-Choice 'Local manufacturer group: A first, B another, X undisclosed.' 'ABX')]
    $tools = @{R='37.0.3'; O='other'; X='unknown'}[(Read-Choice 'Platform Tools: R 37.0.3, O other trusted version, X unknown.' 'ROX')]
    $port = 'unknown'
    $cases = @('-') * 8
    for ($i = 0; $i -lt $questions.Count; $i++) {
        $letter = Read-Choice $questions[$i].Text ($questions[$i].Keys + 'BFU')
        if ($letter -eq 'N') {
            # W5 and W6 are dependent. W7 can be tested independently on A.
            $cases[4] = $cases[5] = 'B:one-network'
            $i++
            if ($mode -ne '-Examples') {
                [Console]::Error.WriteLine('Skip W5/W6. W7 requires a fresh local session on A; otherwise enter B.')
            }
            continue
        }
        if ($blocks.ContainsKey($letter)) {
            $cases[$i] = $blocks[$letter][0]
            if ($mode -ne '-Examples') {
                [Console]::Error.WriteLine('STOP. Press Esc in DROIDLINK. ' + $blocks[$letter][1])
            }
            break
        }
        if ($i -eq 5) { $port = @{C='changed'; S='same'; K='unknown'}[$letter] }
        $cases[$i] = 'P'
    }
    if ($mode -ne '-Examples') {
        [Console]::Error.WriteLine('End test sessions and have the owner restore the original settings. The sheet saves no file.')
        [void](Read-Choice 'Y print the sanitized result here; Q discard.' 'Y')
        if ([Console]::IsInputRedirected -and [Console]::Read() -ne -1) { throw 'Extra practice input' }
    }
    $state = if ($cases -contains 'F:access') { 'STOP - private' }
        elseif (($cases -eq 'P').Count -eq 8) { '8/8 pass' }
        else { 'blocked' }
    return '| ' + ((@($source, $os, $group, $tools, $port) + $cases + $state) -join ' | ') + ' |'
}

try {
    if ($mode -eq '-Examples') {
        # Different OS bands are illustrative fixtures, never OEM evidence.
        $rows = foreach ($answers in 'AARPPPPPCPR', 'BBOPPPPNPT', 'CXXPPPPPSL', 'CBRPPF') {
            $sample = [Collections.Generic.Queue[char]]::new($answers.ToCharArray())
            New-Observation
            if ($sample.Count) { throw 'Unused example answers' }
        }
    } else {
        [Console]::Error.WriteLine('Offline sheet only. One letter + Enter per answer. Q discards. Never type codes, IDs or addresses.')
        [Console]::Error.WriteLine('At any W case: B blocked/unclear, U unsafe or unexpected prompt, F unexpected access. Stop on uncertainty.')
        if ($mode -eq '-Record') {
            [void](Read-Choice 'Y I am recording direct observations on an authorized, dedicated test phone; Q cancel.' 'Y')
        } else {
            [Console]::Error.WriteLine('Practice only: use invented answers, no phone.')
        }
        $rows = New-Observation
    }
    '| Evidence | Android | OEM group | Tools | Port change | W1 | W2 | W3 | W4 | W5 | W6 | W7 | W8 | Result |'
    '| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |'
    $rows
} catch [OperationCanceledException] {
    [Console]::Error.WriteLine('Discarded. Stop any active test session.')
} catch {
    [Console]::Error.WriteLine('Invalid or incomplete observation. No result printed. Stop any active test session.')
    exit 2
}
