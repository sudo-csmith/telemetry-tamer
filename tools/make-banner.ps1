# Generates the README banner in light and dark: assets\banner\banner-light.svg/.png and
# banner-dark.svg/.png, 1280 x 400. Run with Windows PowerShell:
#   powershell -ExecutionPolicy Bypass -File tools\make-banner.ps1
#
# Every shape, text included, is a filled outline, so the files look the same everywhere and need no
# font. The lettering is Selawik, Microsoft's open-source stand-in for Segoe UI (SIL Open Font License
# 1.1). Its official release is downloaded and checked against the SHA-256 below; it is not stored in
# the repository. The check list on the right is invented: the names and states are not real checks.
# The shield is the app icon, drawn with the same geometry as tools\make-icons.ps1.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'assets\banner'
$fontUrl = 'https://github.com/microsoft/Selawik/releases/download/1.01/Selawik_Release.zip'
$fontSha256 = '3F62C51E05E3B5A1E6241CF92A371F0BE2EA1183AA87B30718BBD40832A8D423'

$width = 1280
$height = 400
$tagline = @('Checks your Windows privacy settings,', 'especially after updates and restarts.')
$sep = '  ' + [char]0x00B7 + '  '   # a middle dot, written as a code so that this file stays ASCII
$rows = @(
    @{ Title = 'Usage data sharing';       Detail = "Off${sep}Diagnostics";            Mark = 'ok' },
    @{ Title = 'Personalized suggestions'; Detail = 'Turned back on after an update';  Mark = 'changed'; Selected = $true },
    @{ Title = 'Activity upload';          Detail = "Off${sep}Activity";               Mark = 'ok' },
    @{ Title = 'Voice sample review';      Detail = "On (default)${sep}Speech";        Mark = 'attention' },
    @{ Title = 'Background reporting';     Detail = "Off${sep}Services";               Mark = 'ok' }
)

# The app's own colours (src\TelemetryTamer\UI\Theme.cs) and the icon's (tools\make-icons.ps1).
$themes = [ordered]@{
    light = @{ window = '#F3F3F3'; surface = '#FFFFFF'; border = '#E0E0E0'; text = '#1B1B1B'; dim = '#5E5E5E'
               accent = '#005FB8'; selection = '#E6EEF8'; ok = '#1E8E3E'; attention = '#C26A00'; changed = '#C42B1C'; on = '#FFFFFF' }
    dark  = @{ window = '#202020'; surface = '#2B2B2B'; border = '#3D3D3D'; text = '#FFFFFF'; dim = '#B4B4B4'
               accent = '#60CDFF'; selection = '#3A3A3A'; ok = '#6CCB5F'; attention = '#F5A524'; changed = '#FF7B72'; on = '#1A1A1A' }
}
$shieldTop = '#5B8DEF'
$shieldBottom = '#2F54D0'

# ---- Font ----------------------------------------------------------------------------------------------

$work = Join-Path ([IO.Path]::GetTempPath()) ('tt-banner-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $work, $out | Out-Null
$fonts = New-Object System.Drawing.Text.PrivateFontCollection
try {
    $zip = Join-Path $work 'selawik.zip'
    curl.exe -fsSL --retry 3 -o $zip $fontUrl
    if ($LASTEXITCODE -ne 0) { throw "The font could not be downloaded (curl exit code $LASTEXITCODE)." }
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($hash -ne $fontSha256) { throw "The font download does not match the expected SHA-256 (got $hash). Not using it." }
    Expand-Archive $zip -DestinationPath $work
    foreach ($file in 'selawk.ttf', 'selawksb.ttf', 'selawksl.ttf') { $fonts.AddFontFile((Join-Path $work $file)) }
    $family = @{}
    foreach ($f in $fonts.Families) { $family[$f.Name] = $f }
    $regular = $family['Selawik']
    $semibold = $family['Selawik Semibold']
    $semilight = $family['Selawik Semilight']
    if (-not ($regular -and $semibold -and $semilight)) { throw 'Unexpected font family names: ' + (($fonts.Families | ForEach-Object Name) -join ', ') }

    # ---- Shapes --------------------------------------------------------------------------------------------

    function New-TextPath($text, $fontFamily, [single]$size, [single]$x, [single]$baseline) {
        $style = [int][System.Drawing.FontStyle]::Regular
        $ascent = $size * $fontFamily.GetCellAscent($style) / $fontFamily.GetEmHeight($style)
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $p.AddString($text, $fontFamily, $style, $size, (New-Object System.Drawing.PointF($x, ($baseline - $ascent))), [System.Drawing.StringFormat]::GenericTypographic)
        return , $p
    }

    function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = 2 * $r
        $p.AddArc($x, $y, $d, $d, 180, 90)
        $p.AddArc(($x + $w - $d), $y, $d, $d, 270, 90)
        $p.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, 0, 90)
        $p.AddArc($x, ($y + $h - $d), $d, $d, 90, 90)
        $p.CloseFigure()
        return , $p
    }

    function New-Stroke([single]$penWidth, [scriptblock]$draw) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        & $draw $p
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::Black, $penWidth)
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $p.Widen($pen)
        $pen.Dispose()
        return , $p
    }

    # The app icon: the same shield and keyhole as tools\make-icons.ps1, at size $s placed at $ox, $oy.
    $s = [single]136
    $ox = [single]72
    $oy = [single](($height - $s) / 2)
    $pt = { param($x, $y) New-Object System.Drawing.PointF(($ox + $x * $s), ($oy + $y * $s)) }
    $shield = New-Object System.Drawing.Drawing2D.GraphicsPath
    $shield.AddBezier((& $pt 0.50 0.05), (& $pt 0.62 0.13), (& $pt 0.76 0.17), (& $pt 0.88 0.18))
    $shield.AddLine((& $pt 0.88 0.18), (& $pt 0.88 0.50))
    $shield.AddBezier((& $pt 0.88 0.50), (& $pt 0.88 0.74), (& $pt 0.69 0.88), (& $pt 0.50 0.96))
    $shield.AddBezier((& $pt 0.50 0.96), (& $pt 0.31 0.88), (& $pt 0.12 0.74), (& $pt 0.12 0.50))
    $shield.AddLine((& $pt 0.12 0.50), (& $pt 0.12 0.18))
    $shield.AddBezier((& $pt 0.12 0.18), (& $pt 0.24 0.17), (& $pt 0.38 0.13), (& $pt 0.50 0.05))
    $shield.CloseFigure()
    # Two shapes, as in the icon script, so the overlap of circle and stem stays filled.
    $keyCircle = New-Object System.Drawing.Drawing2D.GraphicsPath
    $kr = $s * 0.105
    $keyCircle.AddEllipse(($ox + $s * 0.50 - $kr), ($oy + $s * 0.40 - $kr), (2 * $kr), (2 * $kr))
    $keyStem = New-Object System.Drawing.Drawing2D.GraphicsPath
    $keyStem.AddPolygon([System.Drawing.PointF[]]@((& $pt 0.455 0.44), (& $pt 0.545 0.44), (& $pt 0.60 0.70), (& $pt 0.40 0.70)))

    # Each element: a path, and what fills it (a theme colour key, 'shield' or 'white'), optionally a stroke.
    $elements = New-Object System.Collections.Generic.List[object]
    function Add([object]$path, [string]$fill, [string]$stroke = $null, [single]$strokeWidth = 1, [double]$strokeOpacity = 1) {
        # Non-zero winding, which is also SVG's default, so overlapping parts of a shape stay filled.
        $path.FillMode = [System.Drawing.Drawing2D.FillMode]::Winding
        $elements.Add(@{ Path = $path; Fill = $fill; Stroke = $stroke; StrokeWidth = $strokeWidth; StrokeOpacity = $strokeOpacity })
    }

    Add (New-RoundedRect 0.5 0.5 ($width - 1) ($height - 1) 20) 'window' 'border'
    Add $shield 'shield' 'black' ([single]($s / 40)) 0.27
    Add $keyCircle 'white'
    Add $keyStem 'white'

    # Name and tagline.
    $textX = [single]($ox + $s + 26)
    Add (New-TextPath 'Telemetry Tamer' $semibold 60 $textX 188) 'text'
    Add (New-TextPath $tagline[0] $semilight 25 ($textX + 2) 236) 'dim'
    Add (New-TextPath $tagline[1] $semilight 25 ($textX + 2) 268) 'dim'

    # The invented check list, styled like the app's list.
    $panelX = [single]760; $panelY = [single]58; $panelW = [single]456; $panelH = [single]284
    $rowH = [single]52; $firstRow = [single]($panelY + 12)
    Add (New-RoundedRect $panelX $panelY $panelW $panelH 12) 'surface' 'border'
    for ($i = 0; $i -lt $rows.Count; $i++) {
        $row = $rows[$i]
        $top = $firstRow + $i * $rowH
        if ($row.Selected) {
            $sel = New-Object System.Drawing.Drawing2D.GraphicsPath
            $sel.AddRectangle((New-Object System.Drawing.RectangleF(($panelX + 1), $top, ($panelW - 2), $rowH)))
            Add $sel 'selection'
            Add (New-RoundedRect ($panelX + 4) ($top + 14) 3 ($rowH - 28) 1.5) 'accent'
        }
        if ($i -lt $rows.Count - 1) {
            $line = New-Object System.Drawing.Drawing2D.GraphicsPath
            $line.AddRectangle((New-Object System.Drawing.RectangleF(($panelX + 16), ($top + $rowH - 1), ($panelW - 32), 1)))
            Add $line 'border'
        }

        $cx = [single]($panelX + 34); $cy = [single]($top + $rowH / 2); $r = [single]13
        $circle = New-Object System.Drawing.Drawing2D.GraphicsPath
        $circle.AddEllipse(($cx - $r), ($cy - $r), (2 * $r), (2 * $r))
        Add $circle $row.Mark
        switch ($row.Mark) {
            'ok' {
                Add (New-Stroke 2.6 { param($p) $p.AddLines([System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($cx - 5.5), ($cy + 0.3))), (New-Object System.Drawing.PointF(($cx - 1.6), ($cy + 4.2))), (New-Object System.Drawing.PointF(($cx + 5.8), ($cy - 4.2))))) }) 'on'
            }
            'attention' {
                Add (New-Stroke 2.8 { param($p) $p.AddLine($cx, ($cy - 6.5), $cx, ($cy + 1.2)) }) 'on'
                $dot = New-Object System.Drawing.Drawing2D.GraphicsPath
                $dot.AddEllipse(($cx - 1.7), ($cy + 3.9), 3.4, 3.4)
                Add $dot 'on'
            }
            'changed' {
                # A circular arrow: "this changed".
                Add (New-Stroke 2.4 { param($p) $p.AddArc(($cx - 5.6), ($cy - 5.6), 11.2, 11.2, -40, 290) }) 'on'
                $a = -40 * [Math]::PI / 180
                $ex = $cx + 5.6 * [Math]::Cos($a); $ey = $cy + 5.6 * [Math]::Sin($a)
                $head = New-Object System.Drawing.Drawing2D.GraphicsPath
                $head.AddPolygon([System.Drawing.PointF[]]@(
                    (New-Object System.Drawing.PointF(($ex + 3.6), ($ey - 3.4))),
                    (New-Object System.Drawing.PointF(($ex + 3.8), ($ey + 3.4))),
                    (New-Object System.Drawing.PointF(($ex - 3.0), ($ey + 1.6)))))
                Add $head 'on'
            }
        }

        Add (New-TextPath $row.Title $regular 18 ($panelX + 62) ($top + 23)) 'text'
        Add (New-TextPath $row.Detail $regular 14 ($panelX + 62) ($top + 42)) $(if ($row.Mark -eq 'changed') { 'changed' } else { 'dim' })
    }

    # ---- Output --------------------------------------------------------------------------------------------

    $inv = [Globalization.CultureInfo]::InvariantCulture
    function F([double]$v) { $v.ToString('0.##', $inv) }

    function Get-PathData($path) {
        $pts = $path.PathPoints; $types = $path.PathTypes
        $sb = New-Object System.Text.StringBuilder
        $i = 0
        while ($i -lt $pts.Length) {
            $kind = $types[$i] -band 0x07
            if ($kind -eq 0) { [void]$sb.Append('M').Append((F $pts[$i].X)).Append(' ').Append((F $pts[$i].Y)) ; $last = $i }
            elseif ($kind -eq 1) { [void]$sb.Append('L').Append((F $pts[$i].X)).Append(' ').Append((F $pts[$i].Y)); $last = $i }
            else {
                [void]$sb.Append('C')
                for ($k = 0; $k -lt 3; $k++) { [void]$sb.Append((F $pts[$i + $k].X)).Append(' ').Append((F $pts[$i + $k].Y)); if ($k -lt 2) { [void]$sb.Append(' ') } }
                $i += 2; $last = $i
            }
            if ($types[$last] -band 0x80) { [void]$sb.Append('Z') }
            $i++
        }
        return $sb.ToString()
    }

    $label = 'Telemetry Tamer: ' + ($tagline -join ' ').Substring(0, 1).ToLowerInvariant() + ($tagline -join ' ').Substring(1)
    foreach ($name in $themes.Keys) {
        $t = $themes[$name]
        $color = { param($key) if ($key -eq 'white') { '#FFFFFF' } elseif ($key -eq 'black') { '#000000' } else { $t[$key] } }

        # SVG.
        $svg = New-Object System.Text.StringBuilder
        [void]$svg.AppendLine(('<svg xmlns="http://www.w3.org/2000/svg" width="{0}" height="{1}" viewBox="0 0 {0} {1}" role="img" aria-labelledby="title">' -f $width, $height))
        [void]$svg.AppendLine("  <title id=""title"">$label</title>")
        [void]$svg.AppendLine("  <defs><linearGradient id=""shield"" gradientUnits=""userSpaceOnUse"" x1=""0"" y1=""$(F $oy)"" x2=""0"" y2=""$(F ($oy + $s))""><stop offset=""0"" stop-color=""$shieldTop""/><stop offset=""1"" stop-color=""$shieldBottom""/></linearGradient></defs>")
        foreach ($e in $elements) {
            $fill = if ($e.Fill -eq 'shield') { 'url(#shield)' } else { & $color $e.Fill }
            $stroke = if ($e.Stroke) { ' stroke="{0}" stroke-width="{1}"{2}' -f (& $color $e.Stroke), (F $e.StrokeWidth), $(if ($e.StrokeOpacity -lt 1) { ' stroke-opacity="{0}"' -f (F $e.StrokeOpacity) } else { '' }) } else { '' }
            [void]$svg.AppendLine(('  <path fill="{0}"{1} d="{2}"/>' -f $fill, $stroke, (Get-PathData $e.Path)))
        }
        [void]$svg.AppendLine('</svg>')
        [IO.File]::WriteAllText((Join-Path $out "banner-$name.svg"), $svg.ToString(), (New-Object System.Text.UTF8Encoding($false)))

        # PNG, drawn from the same paths.
        $bmp = New-Object System.Drawing.Bitmap($width, $height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)
        foreach ($e in $elements) {
            if ($e.Fill -eq 'shield') {
                $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.RectangleF($ox, $oy, $s, $s)),
                    [System.Drawing.ColorTranslator]::FromHtml($shieldTop), [System.Drawing.ColorTranslator]::FromHtml($shieldBottom), 90.0)
            } else {
                $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml((& $color $e.Fill)))
            }
            $g.FillPath($brush, $e.Path)
            $brush.Dispose()
            if ($e.Stroke) {
                $c = [System.Drawing.ColorTranslator]::FromHtml((& $color $e.Stroke))
                $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb([int](255 * $e.StrokeOpacity), $c), $e.StrokeWidth)
                $g.DrawPath($pen, $e.Path)
                $pen.Dispose()
            }
        }
        $g.Dispose()
        $bmp.Save((Join-Path $out "banner-$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    }

    foreach ($e in $elements) { $e.Path.Dispose() }
    "Wrote " + ((Get-ChildItem $out | ForEach-Object { '{0} ({1:N0} KB)' -f $_.Name, ($_.Length / 1KB) }) -join ', ')
}
finally {
    $fonts.Dispose()
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
