#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Payload,[string]$Revision,[switch]$CliOnly)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Payload).Path
$assemblies=@('DroidLink.Core.dll','droidlink.dll')
if(!$CliOnly){$assemblies+='DroidLink.Desktop.dll'}
foreach($name in $assemblies){
    $path=Join-Path $root $name
    $pe=[Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($path))
    try {
        $entries=$pe.ReadDebugDirectory()
        $pdb=@($entries | Where-Object Type -eq EmbeddedPortablePdb)
        if($pdb.Count -ne 1){throw "Missing embedded symbols in $name"}
        foreach($item in $entries | Where-Object Type -eq CodeView){
            $cv=$pe.ReadCodeViewDebugDirectoryData($item)
            if($cv.Path -match '[\\/:]'){throw "Unexpected debug filename in $name"}
        }
        $provider=$pe.ReadEmbeddedPortablePdbDebugDirectoryData($pdb[0])
        try {
            $reader=$provider.GetMetadataReader()
            if(!$reader.Documents.Count){throw "Missing document table in $name"}
            foreach($handle in $reader.Documents){
                $doc=$reader.GetDocument($handle)
                $file=$reader.GetString($doc.Name)
                if(!$file.StartsWith('/_/src/',[StringComparison]::Ordinal) -or $file -match '[:\\]|\.\./'){
                    throw "Unmapped source path in $name"
                }
            }
            $mapped=$false
            foreach($handle in $reader.CustomDebugInformation){
                $info=$reader.GetCustomDebugInformation($handle)
                if($reader.GetGuid($info.Kind) -ne [guid]'cc110556-a091-4d38-9fec-25ab9a351a6a'){continue}
                $source=[Text.Encoding]::UTF8.GetString($reader.GetBlobBytes($info.Value)) | ConvertFrom-Json -AsHashtable
                $map=$source.documents
                if($map.Count -ne 1 -or !$map.Contains('/_/*') -or
                    $map['/_/*'] -notmatch '\Ahttps://raw\.githubusercontent\.com/[a-zA-Z0-9._-]+/[a-zA-Z0-9._-]+/([0-9a-f]{40})/\*\z'){
                    throw "Unexpected Source Link metadata in $name"
                }
                if($Revision -and $Matches[1] -ne $Revision){throw "Unexpected source revision in $name"}
                $mapped=$true
            }
            if($Revision -and !$mapped){throw "Source Link missing in $name"}
        } finally { $provider.Dispose() }
    } finally { $pe.Dispose() }
}
"Verified virtual document paths and source metadata in $($assemblies.Count) managed assemblies."
