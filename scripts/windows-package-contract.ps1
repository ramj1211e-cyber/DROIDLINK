# Windows Installer contract shared by the read-only preflight and its tests.
# Do not install or extract the MSI. Read only the columns needed for parity.
function Read-MsiRows($Database, [string]$Table, [string[]]$Columns) {
    $query = 'SELECT `' + ($Columns -join '`, `') + '` FROM `' + $Table + '`'
    $view = $Database.OpenView($query)
    try {
        [void]$view.Execute()
        while ($record = $view.Fetch()) {
            try {
                $values = @{}
                for ($i = 0; $i -lt $Columns.Count; $i++) {
                    $values[$Columns[$i]] = $record.StringData($i + 1)
                }
                $values
            } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record) }
        }
        [void]$view.Close()
    } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) }
}

function Read-MsiContract([string]$Path) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $db = $summary = $null
    try {
        $db = $installer.OpenDatabase($Path, 0) # msiOpenDatabaseModeReadOnly
        $summary = $db.SummaryInformation(0)
        $properties = @{}
        foreach ($row in Read-MsiRows $db Property Property,Value) {
            $properties[$row.Property] = $row.Value
        }
        @{
            Template = $summary.Property(7)
            WordCount = [int]$summary.Property(15)
            Properties = $properties
            Upgrade = @(Read-MsiRows $db Upgrade UpgradeCode,VersionMin,VersionMax,Attributes,ActionProperty)
            Conditions = @(Read-MsiRows $db LaunchCondition Condition)
            Media = @(Read-MsiRows $db Media Cabinet)
            Directories = @(Read-MsiRows $db Directory Directory,Directory_Parent,DefaultDir)
            Components = @(Read-MsiRows $db Component Component,ComponentId,Directory_,Attributes,KeyPath)
            Features = @(Read-MsiRows $db FeatureComponents Feature_,Component_)
            Registry = @(Read-MsiRows $db Registry Registry,Root,Key,Name,Component_)
            Files = @(Read-MsiRows $db File Component_,FileName,FileSize)
            Shortcuts = @(Read-MsiRows $db Shortcut Component_,Directory_,Target,WkDir)
        }
    } finally {
        foreach ($obj in $summary, $db, $installer) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
    }
}

function Assert-MsiContract($Contract, [string]$Payload, [string]$Version) {
    $product = $Contract.Properties
    $family = '{EF934064-DCAE-4BD1-A815-A741F4F4CF47}'
    if ($product.ProductName -cne 'DROIDLINK' -or $product.ProductVersion -cne $Version -or
        $product.UpgradeCode -ne $family) { throw 'MSI product, version or upgrade family changed.' }
    # Summary flags: 2 = compressed, 8 = installation does not require elevation.
    if ($Contract.Template -ne 'x64;1033' -or $Contract.WordCount -ne 10 -or
        $product.ALLUSERS -or $product.MSIINSTALLPERUSER) { throw 'Expected a per-user x64 MSI.' }
    if (!$Contract.Media.Count -or @($Contract.Media | Where-Object { $_.Cabinet -notmatch '^#.+$' }).Count) {
        throw 'Expected embedded cabinets only.'
    }
    $upgrade = @($Contract.Upgrade | Where-Object {
        $_.UpgradeCode -eq $family -and !$_.VersionMin -and $_.VersionMax -eq $Version -and
        ([int]$_.Attributes -band 0x202) -eq 0x200 # include same version; not detection only
    })
    $newer = @($Contract.Upgrade | Where-Object {
        $_.UpgradeCode -eq $family -and $_.VersionMin -eq $Version -and !$_.VersionMax -and
        ([int]$_.Attributes -band 0x102) -eq 2 # detect newer, excluding the current version
    })
    if ($Contract.Upgrade.Count -ne 2 -or $upgrade.Count -ne 1 -or $newer.Count -ne 1 -or
        $Contract.Conditions.Condition -cnotcontains "NOT $($newer[0].ActionProperty)") {
        throw 'MSI upgrade range or downgrade guard changed.'
    }

    $directories = @{}
    foreach ($row in $Contract.Directories) { $directories[$row.Directory] = $row }
    $expected = @{
        LocalAppDataFolder = @('TARGETDIR', '.')
        ProgramMenuFolder = @('TARGETDIR', '.')
        ProgramsDir = @('LocalAppDataFolder', 'Programs')
        INSTALLDIR = @('ProgramsDir', 'DROIDLINK')
        COMMUNITY = @('INSTALLDIR', 'community')
        SCHEMAS = @('INSTALLDIR', 'schemas')
        LICENSES = @('INSTALLDIR', 'licenses')
        GERMAN = @('INSTALLDIR', 'de')
    }
    foreach ($id in $expected.Keys) {
        $row = $directories[$id]
        if ($row.Directory_Parent -cne $expected[$id][0] -or ($row.DefaultDir -split '\|')[-1] -cne $expected[$id][1]) {
            throw "MSI installation directory changed: $id."
        }
    }
    $registry = @{}
    foreach ($row in $Contract.Registry) { $registry[$row.Registry] = $row }
    if ($registry.Count -ne $Contract.Components.Count) { throw 'MSI registration count changed.' }
    $components = @{}
    foreach ($row in $Contract.Components) {
        $key = $registry[$row.KeyPath]
        # 0x100 = 64-bit, 0x004 = registry key path. HKCU is Registry.Root 1.
        if ([int]$row.Attributes -ne 0x104 -or $key.Root -ne '1' -or $key.Component_ -cne $row.Component) {
            throw 'Expected 64-bit MSI components with per-user registry key paths.'
        }
        $components[$row.Component] = $row
    }
    $features = @{}
    foreach ($row in $Contract.Features) {
        if ($row.Feature_ -cne 'Complete' -or !$components.ContainsKey($row.Component_)) {
            throw 'Unexpected MSI feature component.'
        }
        $features.Add($row.Component_, $true)
    }
    if ($features.Count -ne $components.Count) { throw 'MSI feature is missing a component.' }
    $link = $Contract.Shortcuts[0]
    if ($Contract.Shortcuts.Count -ne 1 -or $link.Directory_ -ne 'ProgramMenuFolder' -or
        $link.Target -cne '[INSTALLDIR]DroidLink.Desktop.exe' -or $link.WkDir -ne 'INSTALLDIR' -or
        $components[$link.Component_].Directory_ -ne 'ProgramMenuFolder' -or
        $components[$link.Component_].ComponentId -ne '{16B632D3-D405-4105-9865-E2F7BA88F67D}') {
        throw 'Start menu shortcut changed.'
    }

    $shortcutKey = $registry[$components[$link.Component_].KeyPath]
    if ($shortcutKey.Key -ne 'Software\DroidLink' -or $shortcutKey.Name -ne 'Installed') {
        throw 'Start menu registration changed.'
    }

    $files = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Payload -File -Recurse -Force) {
        $relative = [IO.Path]::GetRelativePath($Payload, $file.FullName)
        $files.Add($relative, $file.Length)
    }
    foreach ($name in 'DroidLink.Desktop.exe', 'droidlink.exe', 'DroidLink.Core.dll', 'community\registration.json') {
        if (!$files.ContainsKey($name)) { throw "Required payload file missing: $name." }
    }
    if ($files.Count -ne $Contract.Files.Count -or $components.Count -ne $files.Count + 1) {
        throw 'MSI file or component count does not match the payload.'
    }
    foreach ($row in $Contract.Files) {
        $component = $components[$row.Component_]
        $directory = $component.Directory_
        $name = ($row.FileName -split '\|')[-1]
        if ($directory -eq 'INSTALLDIR') { $relative = $name }
        elseif ($directory -in 'COMMUNITY','SCHEMAS','LICENSES','GERMAN') {
            $relative = $expected[$directory][1] + '\' + $name
        } else { throw 'Unexpected MSI file directory.' }
        if (!$files.ContainsKey($relative) -or $files[$relative] -ne [long]$row.FileSize) {
            throw 'MSI file path or size does not match the payload.'
        }
        $files.Remove($relative)
        # Compare actual identities with the original WiX 3 namespace, not generated authoring IDs.
        $digest = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("org.droidlink.win-x64/$relative"))
        $guid = [guid]::new([byte[]]$digest[0..15])
        $key = $registry[$component.KeyPath]
        if ($component.ComponentId -ne $guid.ToString('B') -or $key.Name -ne $guid.ToString() -or
            $key.Key -ne 'Software\DroidLink\Files') { throw 'MSI file component identity changed.' }
    }
}

function Assert-PackageSignature($Signature, [string]$ExpectedSha256) {
    if (!$ExpectedSha256) { return }
    if ($Signature.Status -ne 'Valid' -or $Signature.SignatureType -ne 'Authenticode' -or
        !$Signature.SignerCertificate -or !$Signature.TimeStamperCertificate -or
        $Signature.SignerCertificate.GetCertHashString([Security.Cryptography.HashAlgorithmName]::SHA256) -ne $ExpectedSha256) {
        throw 'Expected a valid, timestamped Authenticode signature with the pinned signer certificate.'
    }
}
