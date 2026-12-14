# One source of truth for the assemblies, MSI and exact set of downloads.
function Get-ReleaseVersion {
    $project = [xml](Get-Content -LiteralPath "$PSScriptRoot/../Directory.Build.props" -Raw)
    $versions = $project.SelectNodes('/Project/PropertyGroup/Version')
    if ($versions.Count -ne 1) { throw 'Expected a single release version in Directory.Build.props.' }
    $versions[0].InnerText
}

function Get-ReleaseFiles([string]$Version) {
    # Windows Installer ProductVersion uses three numeric fields (255.255.65535 max).
    if ($Version -cnotmatch '\A(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})\z' -or
        [int]$Matches[1] -gt 255 -or [int]$Matches[2] -gt 255 -or [int]$Matches[3] -gt 65535) {
        throw 'Expected a canonical three-part MSI release version.'
    }
    [ordered]@{
        Cli = "DROIDLINK-$Version-cli-dotnet10.zip"
        Demo = "DROIDLINK-$Version-demo.apk"
        Mobile = "DROIDLINK-$Version-mobile.apk"
        Msi = "DROIDLINK-$Version-win-x64.msi"
        Zip = "DROIDLINK-$Version-win-x64.zip"
    }
}

function Get-ReleaseManifest([string]$Directory, $Names) {
    foreach ($name in $Names.Values) {
        $digest = (Get-FileHash -LiteralPath (Join-Path $Directory $name) -Algorithm SHA256).Hash
        "$($digest.ToLowerInvariant())  $name"
    }
}

function Assert-ReleaseManifest([string]$Directory, $Names) {
    # Never resolve paths supplied by the manifest. Compare the entire set, including duplicates.
    [string[]]$lines = @(Get-Content -LiteralPath (Join-Path $Directory 'SHA256SUMS.txt'))
    $expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($line in Get-ReleaseManifest $Directory $Names) { [void]$expected.Add($line) }
    if ($lines.Count -ne $expected.Count -or !$expected.SetEquals($lines)) {
        throw 'Release manifest does not match the five expected filenames and SHA-256 digests.'
    }
}

function Assert-WindowsArchive([string]$Archive, [string]$Payload) {
    # Stream from the ZIP: no second unpacked runtime, no archive-controlled destination paths.
    $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($file in Get-ChildItem -LiteralPath $Payload -File -Recurse -Force) {
        $relative = [IO.Path]::GetRelativePath($Payload, $file.FullName).Replace('\','/')
        $files.Add($relative, $file.FullName)
    }
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        if (!$files.Count -or $files.Count -ne $zip.Entries.Count) { throw 'Payload count mismatch.' }
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName
            if (!$files.ContainsKey($name)) { throw 'Unexpected or duplicate ZIP entry.' }
            $stream = $entry.Open()
            try { $digest = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($digest -ne (Get-FileHash -LiteralPath $files[$name] -Algorithm SHA256).Hash) {
                throw "Payload hash mismatch: $name"
            }
            [void]$files.Remove($name)
        }
        $zip.Entries.Count
    } finally { $zip.Dispose() }
}
