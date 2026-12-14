#requires -Version 7.2
param([ValidateSet("demo","mobile","qa","all")][string]$App="all",
      [string]$Sdk=$env:ANDROID_HOME,[string]$Jdk=$env:JAVA_HOME,
      [string]$PlatformJar,[string]$BuildTools)
$ErrorActionPreference="Stop"
$root=Split-Path $PSScriptRoot
if (!$Jdk -or (!$Sdk -and (!$PlatformJar -or !$BuildTools))) { throw "Set ANDROID_HOME and JAVA_HOME first." }
$android=if ($PlatformJar) { $PlatformJar } else { Join-Path $Sdk "platforms/android-36/android.jar" }
$bt=if ($BuildTools) { $BuildTools } else { Join-Path $Sdk "build-tools/36.0.0" }
$env:JAVA_HOME=$Jdk
$env:PATH="$(Join-Path $Jdk bin)$([IO.Path]::PathSeparator)$env:PATH"
function Invoke-Checked([string]$Tool, [string[]]$Params) {
    & $Tool @Params
    if ($LASTEXITCODE) {throw "$Tool exited with $LASTEXITCODE"}
}
$out=Join-Path $root "artifacts"
New-Item $out -ItemType Directory -Force | Out-Null
$key=Join-Path $out "local-test.jks"
if (!(Test-Path $key)){
    Invoke-Checked keytool @("-genkeypair","-keystore",$key,"-keyalg","RSA","-keysize","3072","-alias","lab","-validity","3650","-dname","CN=DROIDLINK local test","-storepass","android","-keypass","android")
}
foreach ($name in $(if ($App -eq 'all'){'demo','mobile'}else{$App})){
    $source=Join-Path $root "android/$name"
    $temp=Join-Path $out "$name-$([guid]::NewGuid().ToString('N'))"
    New-Item "$temp/classes" -ItemType Directory -Force | Out-Null
    $apk=Join-Path $out "droidlink-$name.apk"
    Invoke-Checked javac (@("-encoding","UTF-8","--release","8","-cp",$android,"-d","$temp/classes") + (Get-ChildItem "$source/*.java").FullName)
    Invoke-Checked "$bt/d8" (@("--min-api","26","--lib",$android,"--output",$temp) + (Get-ChildItem "$temp/classes" -Filter *.class -Recurse).FullName)
    $link=@("link","-I",$android,"--manifest","$source/AndroidManifest.xml","-o","$temp/raw.apk")
    if ($name -eq "qa") { $link+=@("-A","$source/assets") }
    Invoke-Checked "$bt/aapt2" $link
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::Open("$temp/raw.apk","Update")
    try {
        $entry=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$temp/classes.dex","classes.dex")
        $entry.LastWriteTime=[DateTimeOffset]::Parse("2000-01-01T00:00:00Z")
    } finally { $zip.Dispose() }
    Invoke-Checked "$bt/zipalign" @("-f","4","$temp/raw.apk","$temp/aligned.apk")
    Invoke-Checked "$bt/apksigner" @("sign","--ks",$key,"--ks-pass","pass:android","--v4-signing-enabled","false","--out",$apk,"$temp/aligned.apk")
    Invoke-Checked "$bt/apksigner" @("verify","--verbose",$apk)
    Get-FileHash $apk
}
