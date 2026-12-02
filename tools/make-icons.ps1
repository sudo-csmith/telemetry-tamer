# Generates assets\app.ico and the tray icon PNGs in assets\tray from vector shapes.
# Run with Windows PowerShell:  powershell -ExecutionPolicy Bypass -File tools\make-icons.ps1
# The outputs are checked in; rerun only when the artwork changes.

Add-Type -AssemblyName System.Drawing

$root   = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
$tray   = Join-Path $assets 'tray'
New-Item -ItemType Directory -Force -Path $tray | Out-Null

function New-ShieldPath([single]$s) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pt = { param($x, $y) New-Object System.Drawing.PointF(($x * $s), ($y * $s)) }
    $p.AddBezier((& $pt 0.50 0.05), (& $pt 0.62 0.13), (& $pt 0.76 0.17), (& $pt 0.88 0.18))
    $p.AddLine((& $pt 0.88 0.18), (& $pt 0.88 0.50))
    $p.AddBezier((& $pt 0.88 0.50), (& $pt 0.88 0.74), (& $pt 0.69 0.88), (& $pt 0.50 0.96))
    $p.AddBezier((& $pt 0.50 0.96), (& $pt 0.31 0.88), (& $pt 0.12 0.74), (& $pt 0.12 0.50))
    $p.AddLine((& $pt 0.12 0.50), (& $pt 0.12 0.18))
    $p.AddBezier((& $pt 0.12 0.18), (& $pt 0.24 0.17), (& $pt 0.38 0.13), (& $pt 0.50 0.05))
    $p.CloseFigure()
    return $p
}

function New-Icon([int]$size, [string]$top, [string]$bottom, [string]$glyph) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]$size

    $path = New-ShieldPath $s
    $rect = New-Object System.Drawing.RectangleF(0, 0, $s, $s)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,
        [System.Drawing.ColorTranslator]::FromHtml($top), [System.Drawing.ColorTranslator]::FromHtml($bottom), 90.0)
    $g.FillPath($brush, $path)

    # A thin darker rim keeps the shape readable on light and dark taskbars.
    if ($size -ge 24) {
        $rim = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(70, 0, 0, 0), [single]([Math]::Max(1.0, $s / 40.0)))
        $g.DrawPath($rim, $path)
        $rim.Dispose()
    }

    $white = [System.Drawing.Color]::White
    $pen = New-Object System.Drawing.Pen($white, [single]($s * 0.105))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $fill = New-Object System.Drawing.SolidBrush($white)

    switch ($glyph) {
        'check' {
            $pts = @(
                (New-Object System.Drawing.PointF(($s * 0.31), ($s * 0.50))),
                (New-Object System.Drawing.PointF(($s * 0.44), ($s * 0.63))),
                (New-Object System.Drawing.PointF(($s * 0.69), ($s * 0.36))))
            $g.DrawLines($pen, [System.Drawing.PointF[]]$pts)
        }
        'bang' {
            $g.DrawLine($pen, ($s * 0.50), ($s * 0.27), ($s * 0.50), ($s * 0.53))
            $r = $s * 0.062
            $g.FillEllipse($fill, ($s * 0.50 - $r), ($s * 0.715 - $r), (2 * $r), (2 * $r))
        }
        'dots' {
            $r = $s * 0.055
            foreach ($x in 0.32, 0.50, 0.68) {
                $g.FillEllipse($fill, ($s * $x - $r), ($s * 0.48 - $r), (2 * $r), (2 * $r))
            }
        }
        'keyhole' {
            $r = $s * 0.105
            $g.FillEllipse($fill, ($s * 0.50 - $r), ($s * 0.40 - $r), (2 * $r), (2 * $r))
            $pts = @(
                (New-Object System.Drawing.PointF(($s * 0.455), ($s * 0.44))),
                (New-Object System.Drawing.PointF(($s * 0.545), ($s * 0.44))),
                (New-Object System.Drawing.PointF(($s * 0.60), ($s * 0.70))),
                (New-Object System.Drawing.PointF(($s * 0.40), ($s * 0.70))))
            $g.FillPolygon($fill, [System.Drawing.PointF[]]$pts)
        }
    }

    $pen.Dispose(); $fill.Dispose(); $brush.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

# 32-bit DIB icon image: BITMAPINFOHEADER, bottom-up BGRA pixels, then an empty 1-bit mask.
function Get-DibBytes($bmp) {
    $size = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ms)
    $w.Write([int]40); $w.Write([int]$size); $w.Write([int]($size * 2))
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]0)
    $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    $maskRow = [int]([Math]::Ceiling($size / 32.0) * 4)
    $w.Write((New-Object byte[] ($maskRow * $size)))
    $w.Flush()
    return ,$ms.ToArray()
}

$states = @{
    ok        = @('#3FB950', '#238636', 'check')
    attention = @('#F5A524', '#D97706', 'bang')
    alert     = @('#F0524B', '#C62828', 'bang')
    idle      = @('#8B95A5', '#5B6676', 'dots')
}
$traySizes = 16, 20, 24, 32, 40, 48

foreach ($name in $states.Keys) {
    $spec = $states[$name]
    foreach ($size in $traySizes) {
        $bmp = New-Icon $size $spec[0] $spec[1] $spec[2]
        $bmp.Save((Join-Path $tray "$name-$size.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    }
}

# Application icon: blue shield with a keyhole.
$icoSizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @()
foreach ($size in $icoSizes) {
    $bmp = New-Icon $size '#5B8DEF' '#2F54D0' 'keyhole'
    if ($size -ge 256) { $bytes = Get-PngBytes $bmp } else { $bytes = Get-DibBytes $bmp }
    $images += ,@($size, $bytes)
    $bmp.Dispose()
}

$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter($ico)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $size = $img[0]; $bytes = $img[1]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]$bytes.Length); $w.Write([int]$offset)
    $offset += $bytes.Length
}
foreach ($img in $images) { $w.Write([byte[]]$img[1]) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets 'app.ico'), $ico.ToArray())

# Contact sheet for eyeballing the result (not shipped).
if ($args -contains '-Preview') {
    $sheet = New-Object System.Drawing.Bitmap(760, 300)
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.Clear([System.Drawing.Color]::FromArgb(32, 32, 32))
    $g.FillRectangle([System.Drawing.Brushes]::WhiteSmoke, 380, 0, 380, 300)
    $y = 10
    foreach ($name in 'ok', 'attention', 'alert', 'idle') {
        $spec = $states[$name]
        foreach ($half in 0, 380) {
            $x = $half + 10
            foreach ($size in 16, 20, 24, 32, 48, 64) {
                $bmp = New-Icon $size $spec[0] $spec[1] $spec[2]
                $g.DrawImageUnscaled($bmp, $x, $y)
                $x += $size + 12
                $bmp.Dispose()
            }
        }
        $y += 72
    }
    $x = 250
    foreach ($size in 16, 32, 64) {
        $bmp = New-Icon $size '#5B8DEF' '#2F54D0' 'keyhole'
        $g.DrawImageUnscaled($bmp, $x, 10); $g.DrawImageUnscaled($bmp, ($x + 380), 10)
        $x += $size + 8
        $bmp.Dispose()
    }
    $g.Dispose()
    $sheet.Save($args[($args.IndexOf('-Preview')) + 1], [System.Drawing.Imaging.ImageFormat]::Png)
    $sheet.Dispose()
}

"Wrote $(Join-Path $assets 'app.ico') and $((Get-ChildItem $tray -Filter *.png).Count) tray images."
