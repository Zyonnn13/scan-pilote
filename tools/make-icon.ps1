# Generates assets\app.ico from the Claude Design spec:
# rounded square (radius 22 %), vertical gradient #2B88D8 -> #0F5BA6, white magnifier,
# white check mark inside the lens from 32 px. 24 px: magnifier only. 16 px: magnifier only on solid #0F6CBD.
# Each size is drawn on its own (not scaled down). Run once; build.ps1 calls it if the icon is missing.
param([string]$Out = (Join-Path $PSScriptRoot '..\assets\app.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundPen([System.Drawing.Color]$color, [single]$width) {
    $pen = New-Object System.Drawing.Pen $color, $width
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    return $pen
}

function Get-RoundRect([single]$size, [single]$radius) {
    $d = 2 * $radius
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($size - $d, 0, $d, $d, 270, 90)
    $path.AddArc($size - $d, $size - $d, $d, $d, 0, 90)
    $path.AddArc(0, $size - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

$sizes = 16, 24, 32, 48, 64, 256
$images = @()
$white = [System.Drawing.Color]::White

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    if ($s -eq 16) {
        # 16 x 16 viewBox: solid background, magnifier only
        $path = Get-RoundRect 16 3.5
        $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0x0F, 0x6C, 0xBD))), $path)
        $g.DrawEllipse((New-RoundPen $white 1.75), 3.25, 3.25, 7, 7)
        $g.DrawLine((New-RoundPen $white 2.25), 9.4, 9.4, 12.6, 12.6)
    }
    else {
        $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF 0, $s), ([System.Drawing.Color]::FromArgb(0x2B, 0x88, 0xD8)), ([System.Drawing.Color]::FromArgb(0x0F, 0x5B, 0xA6))
        if ($s -eq 24) {
            # 24 x 24 viewBox: magnifier only, thicker strokes
            $g.FillPath($grad, (Get-RoundRect 24 5.5))
            $g.DrawEllipse((New-RoundPen $white 2.25), 5.25, 5.25, 10, 10)
            $g.DrawLine((New-RoundPen $white 3), 14.2, 14.2, 18.5, 18.5)
        }
        else {
            # 256 x 256 viewBox, scaled
            $g.FillPath($grad, (Get-RoundRect $s ($s * 56 / 256)))
            $g.ScaleTransform($s / 256, $s / 256)
            $g.DrawEllipse((New-RoundPen $white 20), 52, 52, 116, 116)
            $g.DrawLine((New-RoundPen $white 28), 153, 153, 198, 198)
            $pts = [System.Drawing.PointF[]]@(
                (New-Object System.Drawing.PointF 83, 112),
                (New-Object System.Drawing.PointF 102, 131),
                (New-Object System.Drawing.PointF 138, 93))
            $g.DrawLines((New-RoundPen $white 17), $pts)
        }
    }

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += , $ms.ToArray()
    $bmp.Dispose()
}

# ICO file: header + directory + PNG images
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$images[$i].Length)
    $bw.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $bw.Write($img) }
$bw.Close()
Write-Host "Icon written: $Out"
