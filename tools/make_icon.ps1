# File: make_icon.ps1
# Description: Draws the application icon (two beamed notes on a blue tile) and writes it as a multi-size .ico. Windows only.
# Author: Jose-Jorge HERNANDEZ
# Company: N/A (personal open-source project, MIT licensed)
# Date: 2026-12-28
# Last edit date: 2026-12-28
# Version: 1.0.0
#
# Usage: pwsh tools/make_icon.ps1 [-PreviewPath some.png]
param(
    [string]$OutPath = (Join-Path $PSScriptRoot '..\src\Apps\SymphoniaLegato.Desktop\Assets\symphonia.ico'),
    [string]$PreviewPath
)
Add-Type -AssemblyName System.Drawing

# Sizes Windows picks from for title bars, the taskbar and Explorer.
$sizes = 16, 24, 32, 48, 64, 128, 256

# Draws the icon at one size; every coordinate is a fraction of that size.
function New-IconPng([int]$size) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'

    # Rounded tile
    $radius = $size * 0.42
    $edge = $size - $radius - 0.5
    $tile = [Drawing.Drawing2D.GraphicsPath]::new()
    $tile.AddArc(0, 0, $radius, $radius, 180, 90)
    $tile.AddArc($edge, 0, $radius, $radius, 270, 90)
    $tile.AddArc($edge, $edge, $radius, $radius, 0, 90)
    $tile.AddArc(0, $edge, $radius, $radius, 90, 90)
    $tile.CloseFigure()
    $fill = [Drawing.Drawing2D.LinearGradientBrush]::new(
        [Drawing.PointF]::new(0, 0), [Drawing.PointF]::new($size, $size),
        [Drawing.Color]::FromArgb(43, 140, 230), [Drawing.Color]::FromArgb(20, 50, 120))
    $g.FillPath($fill, $tile)

    # Two noteheads, tilted like engraved ones
    $white = [Drawing.Brushes]::White
    foreach ($cx in 0.30, 0.66) {
        $cy = if ($cx -lt 0.5) { 0.74 } else { 0.66 }
        $state = $g.Save()
        $g.TranslateTransform($size * $cx, $size * $cy)
        $g.RotateTransform(-20)
        $g.FillEllipse($white, -$size * 0.135, -$size * 0.095, $size * 0.27, $size * 0.19)
        $g.Restore($state)
    }

    # Stems and the beam joining them
    $pen = [Drawing.Pen]::new([Drawing.Color]::White, [Math]::Max(1.4, $size * 0.055))
    $g.DrawLine($pen, $size * 0.405, $size * 0.72, $size * 0.405, $size * 0.27)
    $g.DrawLine($pen, $size * 0.765, $size * 0.64, $size * 0.765, $size * 0.19)
    $beam = [Drawing.PointF[]]@(
        [Drawing.PointF]::new($size * 0.378, $size * 0.25), [Drawing.PointF]::new($size * 0.792, $size * 0.16),
        [Drawing.PointF]::new($size * 0.792, $size * 0.29), [Drawing.PointF]::new($size * 0.378, $size * 0.38))
    $g.FillPolygon($white, $beam)

    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bitmap.Dispose()
    return , $stream.ToArray()
}

$images = foreach ($s in $sizes) { , (New-IconPng $s) }

# ICO layout: header, one 16-byte directory entry per image, then the PNG data.
New-Item -ItemType Directory -Force (Split-Path $OutPath) | Out-Null
$writer = [IO.BinaryWriter]::new([IO.File]::Create([IO.Path]::GetFullPath($OutPath)))
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Length)
$offset = 6 + 16 * $sizes.Length
for ($i = 0; $i -lt $sizes.Length; $i++) {
    $dimension = [byte]($sizes[$i] % 256) # the format stores 256 as 0
    $writer.Write($dimension); $writer.Write($dimension)
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image) }
$writer.Dispose()
if ($PreviewPath) { [IO.File]::WriteAllBytes($PreviewPath, [byte[]]$images[-1]) }
"Wrote $OutPath"
