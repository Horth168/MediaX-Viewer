# Generates the MediaX Viewer application icon (assets/MediaXViewer.ico and a 256px PNG).
# Run from any folder:  powershell -ExecutionPolicy Bypass -File assets/generate-icon.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]$size
    $pad = [single]([Math]::Max(1, $s * 0.04))
    $r = $s * 0.22
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, ($s - 2 * $pad), ($s - 2 * $pad))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 0, 120, 212), [System.Drawing.Color]::FromArgb(255, 136, 61, 255), 45.0)
    $g.FillPath($brush, $path)

    # Stylised "photo + play" glyph: a mountain/sun photo with a play triangle.
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $soft = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(150, 255, 255, 255))
    # sun
    $sunR = $s * 0.09
    $g.FillEllipse($soft, ($s * 0.25), ($s * 0.24), ($sunR * 2), ($sunR * 2))
    # mountains
    $m = New-Object System.Drawing.Drawing2D.GraphicsPath
    $m.AddPolygon([System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(($s * 0.16), ($s * 0.78))),
        (New-Object System.Drawing.PointF(($s * 0.40), ($s * 0.46))),
        (New-Object System.Drawing.PointF(($s * 0.56), ($s * 0.66))),
        (New-Object System.Drawing.PointF(($s * 0.66), ($s * 0.56))),
        (New-Object System.Drawing.PointF(($s * 0.84), ($s * 0.78)))))
    $g.FillPath($soft, $m)
    # play triangle
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddPolygon([System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(($s * 0.50), ($s * 0.30))),
        (New-Object System.Drawing.PointF(($s * 0.80), ($s * 0.48))),
        (New-Object System.Drawing.PointF(($s * 0.50), ($s * 0.66)))))
    $g.FillPath($white, $p)
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$pngs = @()
foreach ($sz in $sizes) {
    $bmp = New-IconBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , @($sz, $ms.ToArray())
    if ($sz -eq 256) { $bmp.Save((Join-Path $here 'MediaXViewer-256.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
}

# Pack PNG images into a .ico container
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($e in $pngs) {
    $sz = $e[0]; $data = $e[1]
    $b = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$data.Length); $w.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($e in $pngs) { $w.Write([byte[]]$e[1]) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $here 'MediaXViewer.ico'), $out.ToArray())
Write-Host "Icon written to $here"
