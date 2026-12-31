# Generates Assets\Launcher.ico (multi-size, PNG-compressed frames) and AppIcon.png for Anime Games Launcher.
param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\src\Assets")
)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-StarPath([float]$cx, [float]$cy, [float]$outer, [float]$inner) {
    $pts = New-Object System.Drawing.PointF[] 8
    $diag = $inner * 0.7071
    $pts[0] = New-Object System.Drawing.PointF $cx, ($cy - $outer)
    $pts[1] = New-Object System.Drawing.PointF ($cx + $diag), ($cy - $diag)
    $pts[2] = New-Object System.Drawing.PointF ($cx + $outer), $cy
    $pts[3] = New-Object System.Drawing.PointF ($cx + $diag), ($cy + $diag)
    $pts[4] = New-Object System.Drawing.PointF $cx, ($cy + $outer)
    $pts[5] = New-Object System.Drawing.PointF ($cx - $diag), ($cy + $diag)
    $pts[6] = New-Object System.Drawing.PointF ($cx - $outer), $cy
    $pts[7] = New-Object System.Drawing.PointF ($cx - $diag), ($cy - $diag)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddPolygon($pts)
    return $path
}

function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $s = $size / 512.0
    $g.ScaleTransform($s, $s)

    # Background rounded square with blue -> violet gradient
    $bgRect = New-Object System.Drawing.RectangleF 24, 24, 464, 464
    $bgPath = New-RoundedPath 24 24 464 464 112
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $bgRect, ([System.Drawing.Color]::FromArgb(255, 88, 136, 255)), ([System.Drawing.Color]::FromArgb(255, 155, 108, 255)), 45
    $g.FillPath($grad, $bgPath)

    # Subtle top-to-bottom sheen
    $highlight = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF 24, 24, 464, 464), ([System.Drawing.Color]::FromArgb(46, 255, 255, 255)), ([System.Drawing.Color]::FromArgb(0, 255, 255, 255)), 90
    $g.FillPath($highlight, $bgPath)

    # White "game screen" with a play triangle cut out (Alternate fill mode creates the hole).
    $screen = New-RoundedPath 112 112 288 288 62
    $tri = New-Object System.Drawing.PointF[] 3
    $tri[0] = New-Object System.Drawing.PointF 224, 186
    $tri[1] = New-Object System.Drawing.PointF 224, 326
    $tri[2] = New-Object System.Drawing.PointF 340, 256
    $glyphPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glyphPath.FillMode = [System.Drawing.Drawing2D.FillMode]::Alternate
    $glyphPath.AddPath($screen, $false)
    $glyphPath.AddPolygon($tri)
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $g.FillPath($white, $glyphPath)

    # Sparkles (anime shine) at the top-right
    $star1 = New-StarPath 404 108 58 16
    $g.FillPath($white, $star1)
    $star2 = New-StarPath 446 186 26 7.5
    $g.FillPath($white, $star2)

    # Small "move" arrow at the bottom-right corner of the screen
    $arrowPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 255, 255, 255)), 30
    $arrowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arrowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arrowPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLine($arrowPen, 300, 412, 388, 412)
    $chev = New-Object System.Drawing.PointF[] 3
    $chev[0] = New-Object System.Drawing.PointF 360, 386
    $chev[1] = New-Object System.Drawing.PointF 390, 412
    $chev[2] = New-Object System.Drawing.PointF 360, 438
    $g.DrawLines($arrowPen, $chev)
    $arrowPen.Dispose()

    $g.Dispose()
    $grad.Dispose(); $highlight.Dispose(); $bgPath.Dispose(); $screen.Dispose(); $glyphPath.Dispose(); $star1.Dispose(); $star2.Dispose(); $white.Dispose()
    return $bmp
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$frames = @()
foreach ($sz in $sizes) {
    $bmp = Draw-Icon $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += ,@($sz, $ms.ToArray())
    $ms.Dispose()
    if ($sz -eq 256) {
        $bmp.Save((Join-Path $OutDir "AppIcon.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $bmp.Dispose()
}

# Write ICO container
$icoPath = Join-Path $OutDir "Launcher.ico"
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0)                  # reserved
$bw.Write([UInt16]1)                  # type: icon
$bw.Write([UInt16]$frames.Count)      # count
$offset = 6 + 16 * $frames.Count
foreach ($frame in $frames) {
    $sz = [int]$frame[0]
    $bytes = [byte[]]$frame[1]
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]0)                # palette
    $bw.Write([byte]0)                # reserved
    $bw.Write([UInt16]1)              # planes
    $bw.Write([UInt16]32)             # bit count
    $bw.Write([UInt32]$bytes.Length)  # size
    $bw.Write([UInt32]$offset)        # offset
    $offset += $bytes.Length
}
foreach ($frame in $frames) { $bw.Write([byte[]]$frame[1]) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Host "Icon written: $icoPath ($((Get-Item $icoPath).Length) bytes, sizes: $($sizes -join ', '))"
