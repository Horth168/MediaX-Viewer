# Generates the File Explorer document icons used for files opened with MediaX Viewer:
#   assets/FilePhoto.ico (green, mountain + sun), assets/FileVideo.ico (red, play button + film holes),
#   assets/FileAudio.ico (orange, music note). Each has a PHOTO / VIDEO / AUDIO label at 48 px and up,
#   so photos, videos and music are easy to tell apart even when Windows shows no thumbnail.
# Run:  powershell -ExecutionPolicy Bypass -File assets/generate-file-icons.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

function P([single]$x, [single]$y) { New-Object System.Drawing.PointF($x, $y) }
function C($r, $g, $b, $a = 255) { [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }

function New-FileIconBitmap([int]$size, [string]$kind) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]$size
    $small = $size -lt 32

    switch ($kind) {
        'photo' { $c1 = C 34 197 94;  $c2 = C 13 148 136; $label = 'PHOTO' }
        'video' { $c1 = C 244 63 94;  $c2 = C 190 24 93;  $label = 'VIDEO' }
        'audio' { $c1 = C 251 146 60; $c2 = C 234 88 12;  $label = 'AUDIO' }
    }

    # Page with a folded top-right corner.
    $l = $s * 0.13; $t = $s * 0.03; $rgt = $s * 0.87; $b = $s * 0.97
    if ($small) { $l = $s * 0.09; $rgt = $s * 0.91; $t = 0; $b = $s }
    $fold = ($rgt - $l) * 0.30
    $rad = [Math]::Max(1.0, $s * 0.05)
    $page = New-Object System.Drawing.Drawing2D.GraphicsPath
    $page.AddLine((P $l ($t + $rad)), (P $l ($b - $rad)))
    $page.AddArc($l, ($b - 2 * $rad), (2 * $rad), (2 * $rad), 180, -90)
    $page.AddLine((P ($l + $rad) $b), (P ($rgt - $rad) $b))
    $page.AddArc(($rgt - 2 * $rad), ($b - 2 * $rad), (2 * $rad), (2 * $rad), 90, -90)
    $page.AddLine((P $rgt ($b - $rad)), (P $rgt ($t + $fold)))
    $page.AddLine((P $rgt ($t + $fold)), (P ($rgt - $fold) $t))
    $page.AddLine((P ($rgt - $fold) $t), (P ($l + $rad) $t))
    $page.AddArc($l, $t, (2 * $rad), (2 * $rad), 270, -90)
    $page.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF($l, $t, ($rgt - $l), ($b - $t))
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $c1, $c2, 90.0)
    $g.FillPath($brush, $page)

    # Folded corner.
    $corner = New-Object System.Drawing.Drawing2D.GraphicsPath
    $corner.AddPolygon([System.Drawing.PointF[]]@((P ($rgt - $fold) $t), (P ($rgt - $fold) ($t + $fold)), (P $rgt ($t + $fold))))
    $g.FillPath((New-Object System.Drawing.SolidBrush((C 255 255 255 120))), $corner)

    $white = New-Object System.Drawing.SolidBrush((C 255 255 255))
    $soft = New-Object System.Drawing.SolidBrush((C 255 255 255 190))

    # Glyph area: centred, above the label (or the whole page at small sizes).
    $cx = ($l + $rgt) / 2
    $gy = if ($size -ge 48) { $s * 0.45 } else { $s * 0.56 }
    $gs = if ($size -ge 48) { $s * 0.40 } else { $s * 0.58 }   # glyph box size

    switch ($kind) {
        'photo' {
            # Frame with a sun and two mountains.
            $fx = $cx - $gs / 2; $fy = $gy - $gs * 0.38; $fw = $gs; $fh = $gs * 0.76
            $pen = New-Object System.Drawing.Pen((C 255 255 255), [single]([Math]::Max(1.0, $s * 0.035)))
            $g.DrawRectangle($pen, $fx, $fy, $fw, $fh)
            $sr = $gs * 0.10
            $g.FillEllipse($white, ($fx + $fw * 0.68), ($fy + $fh * 0.16), ($sr * 2), ($sr * 2))
            $m = New-Object System.Drawing.Drawing2D.GraphicsPath
            $m.AddPolygon([System.Drawing.PointF[]]@(
                (P ($fx + $fw * 0.06) ($fy + $fh * 0.92)),
                (P ($fx + $fw * 0.36) ($fy + $fh * 0.40)),
                (P ($fx + $fw * 0.58) ($fy + $fh * 0.74)),
                (P ($fx + $fw * 0.72) ($fy + $fh * 0.56)),
                (P ($fx + $fw * 0.94) ($fy + $fh * 0.92))))
            $g.FillPath($white, $m)
        }
        'video' {
            # Film strip edges + a big play triangle.
            if (-not $small) {
                $hole = $gs * 0.10
                foreach ($i in 0..3) {
                    $hy = $gy - $gs * 0.42 + $i * $gs * 0.26
                    $g.FillRectangle($soft, ($cx - $gs / 2), $hy, $hole, ($hole * 0.9))
                    $g.FillRectangle($soft, ($cx + $gs / 2 - $hole), $hy, $hole, ($hole * 0.9))
                }
            }
            $tw = $gs * 0.52
            $tri = New-Object System.Drawing.Drawing2D.GraphicsPath
            $tri.AddPolygon([System.Drawing.PointF[]]@(
                (P ($cx - $tw * 0.42) ($gy - $tw * 0.55)),
                (P ($cx + $tw * 0.58) $gy),
                (P ($cx - $tw * 0.42) ($gy + $tw * 0.55))))
            $g.FillPath($white, $tri)
        }
        'audio' {
            # Beamed double eighth note.
            $hr = $gs * 0.15
            $stem = [single]([Math]::Max(1.0, $gs * 0.08))
            $x1 = $cx - $gs * 0.30; $x2 = $cx + $gs * 0.22
            $yb1 = $gy + $gs * 0.30; $yb2 = $gy + $gs * 0.22
            $top1 = $gy - $gs * 0.36; $top2 = $gy - $gs * 0.44
            $g.FillEllipse($white, ($x1 - $hr * 1.2), ($yb1 - $hr), ($hr * 2.4), ($hr * 2))
            $g.FillEllipse($white, ($x2 - $hr * 1.2), ($yb2 - $hr), ($hr * 2.4), ($hr * 2))
            $g.FillRectangle($white, ($x1 + $hr * 1.2 - $stem), $top1, $stem, ($yb1 - $top1))
            $g.FillRectangle($white, ($x2 + $hr * 1.2 - $stem), $top2, $stem, ($yb2 - $top2))
            $beam = New-Object System.Drawing.Drawing2D.GraphicsPath
            $bh = $gs * 0.13
            $beam.AddPolygon([System.Drawing.PointF[]]@(
                (P ($x1 + $hr * 1.2 - $stem) $top1), (P ($x2 + $hr * 1.2) $top2),
                (P ($x2 + $hr * 1.2) ($top2 + $bh)), (P ($x1 + $hr * 1.2 - $stem) ($top1 + $bh))))
            $g.FillPath($white, $beam)
        }
    }

    if ($size -ge 48) {
        $fontSize = [single]($s * 0.115)
        $font = New-Object System.Drawing.Font('Segoe UI', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $fmt = New-Object System.Drawing.StringFormat
        $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
        $band = New-Object System.Drawing.RectangleF($l, ($s * 0.73), ($rgt - $l), ($s * 0.16))
        $g.DrawString($label, $font, $white, $band, $fmt)
    }

    $g.Dispose()
    return $bmp
}

function Write-Ico([string]$kind, [string]$file) {
    $sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
    $pngs = @()
    foreach ($sz in $sizes) {
        $bmp = New-FileIconBitmap $sz $kind
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngs += , @($sz, $ms.ToArray())
        $bmp.Dispose()
    }
    $out = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($out)
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
    $offset = 6 + 16 * $pngs.Count
    foreach ($e in $pngs) {
        $sz = $e[0]; $data = $e[1]
        $bb = if ($sz -ge 256) { 0 } else { $sz }
        $w.Write([byte]$bb); $w.Write([byte]$bb); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$data.Length); $w.Write([uint32]$offset)
        $offset += $data.Length
    }
    foreach ($e in $pngs) { $w.Write([byte[]]$e[1]) }
    $w.Flush()
    [System.IO.File]::WriteAllBytes((Join-Path $here $file), $out.ToArray())
}

Write-Ico 'photo' 'FilePhoto.ico'
Write-Ico 'video' 'FileVideo.ico'
Write-Ico 'audio' 'FileAudio.ico'

# Preview sheet (not shipped) for checking the designs at a glance.
if ($args -contains '-Preview') {
    $sheet = New-Object System.Drawing.Bitmap(640, 300)
    $g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::White)
    $x = 10
    foreach ($k in 'photo', 'video', 'audio') {
        $g.DrawImage((New-FileIconBitmap 128 $k), $x, 10)
        $g.DrawImage((New-FileIconBitmap 48 $k), $x, 150)
        $g.DrawImage((New-FileIconBitmap 32 $k), ($x + 60), 150)
        $g.DrawImage((New-FileIconBitmap 16 $k), ($x + 100), 150)
        $x += 200
    }
    $g.Dispose()
    $sheet.Save($args[[array]::IndexOf($args, '-Preview') + 1], [System.Drawing.Imaging.ImageFormat]::Png)
}
Write-Host "File icons written to $here"
