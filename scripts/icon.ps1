# Generate the Windows multi-size icon directly from our SVG geometry.
$ErrorActionPreference="Stop"
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$root=Split-Path $PSScriptRoot
$assets=Join-Path $root "docs/assets"
[xml]$mark=Get-Content "$assets/mark.svg" -Raw
$icon=[IO.BinaryWriter]::new([IO.File]::Create("$assets/droidlink.ico"))
try {
    $sizes=16,24,32,48,64,128,256
    $icon.Write([uint16]0)
    $icon.Write([uint16]1)
    $icon.Write([uint16]$sizes.Length)
    $offset=6+16*$sizes.Length
    $images=@()
    foreach($size in $sizes){
        $art=[Windows.Media.DrawingVisual]::new()
        $dc=$art.RenderOpen()
        $dc.PushTransform([Windows.Media.ScaleTransform]::new($size/64,$size/64))
        $dc.DrawRoundedRectangle([Windows.Media.Brush]$mark.svg.rect.fill,$null,[Windows.Rect]::new(0,0,64,64),17,17)
        $pen=[Windows.Media.Pen]::new([Windows.Media.Brush]$mark.svg.path.stroke,7)
        $pen.StartLineCap=$pen.EndLineCap="Round"
        $pen.LineJoin="Round"
        $dc.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($mark.svg.path.d))
        $dc.Pop()
        $dc.Close()
        $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bmp.Render($art)
        $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
        $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
        $buffer=[IO.MemoryStream]::new()
        $png.Save($buffer)
        $images+=,($buffer.ToArray())
        $icon.Write([byte]($size%256))
        $icon.Write([byte]($size%256))
        $icon.Write([uint16]0)
        $icon.Write([uint16]1)
        $icon.Write([uint16]32)
        $icon.Write([int]$buffer.Length)
        $icon.Write([int]$offset)
        $offset+=$buffer.Length
    }
    foreach($image in $images){$icon.Write([byte[]]$image)}
    [IO.File]::WriteAllBytes("$assets/mark.png",$images[-1])
} finally {$icon.Dispose()}
