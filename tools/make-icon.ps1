# Draws the Apex Mouse Mapper icon and saves it as assets\app.ico (16 to 256 pixels).
# Only needed if you want to change the icon; build.ps1 uses the saved file.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return ,$p
}

function New-IconBitmap([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.ScaleTransform($n / 256.0, $n / 256.0)
    $cyan = [System.Drawing.Color]::FromArgb(255, 0, 229, 255)

    # dark tile
    $tile = New-RoundRect 8 8 240 240 56
    $tileBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new(0, 0)), ([System.Drawing.PointF]::new(0, 256)), ([System.Drawing.Color]::FromArgb(255, 20, 32, 54)), ([System.Drawing.Color]::FromArgb(255, 6, 10, 20))
    $g.FillPath($tileBrush, $tile)
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(120, 0, 229, 255)), 6), $tile)

    # mouse body
    $body = New-Object System.Drawing.Drawing2D.GraphicsPath
    $body.AddBezier(128, 44, 168, 44, 190, 70, 190, 110)
    $body.AddBezier(190, 110, 190, 160, 192, 196, 176, 214)
    $body.AddBezier(176, 214, 164, 228, 146, 232, 128, 232)
    $body.AddBezier(128, 232, 110, 232, 92, 228, 80, 214)
    $body.AddBezier(80, 214, 64, 196, 66, 160, 66, 110)
    $body.AddBezier(66, 110, 66, 70, 88, 44, 128, 44)
    $body.CloseFigure()

    $stroke = [Math]::Max(10, 1.5 * 256 / $n)
    if ($n -ge 32) {
        foreach ($glow in @(@(34, 30), @(22, 60))) {
            $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($glow[1], 0, 229, 255)), ($stroke + $glow[0])
            $g.DrawPath($pen, $body)
        }
    }
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 16, 26, 44))), $body)
    $pen = New-Object System.Drawing.Pen $cyan, $stroke
    $g.DrawPath($pen, $body)

    # button split, divider and wheel
    $thin = New-Object System.Drawing.Pen $cyan, ([Math]::Max(6, 1.1 * 256 / $n))
    $g.DrawLine($thin, 128, 50, 128, 132)
    if ($n -ge 24) { $g.DrawBezier($thin, 68, 128, 90, 140, 166, 140, 188, 128) }
    $wheel = New-RoundRect 114 72 28 50 14
    $g.FillPath((New-Object System.Drawing.SolidBrush $cyan), $wheel)

    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 48, 64, 256
$images = @()
foreach ($n in $sizes) {
    $bmp = New-IconBitmap $n
    $ms = New-Object System.IO.MemoryStream
    if ($n -eq 256) {
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    } else {
        # classic 32-bit icon image: header, bottom-up BGRA pixels, empty AND mask
        $w = New-Object System.IO.BinaryWriter $ms
        $maskRow = [int]([Math]::Floor(($n + 31) / 32) * 4)
        $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2))
        $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]0)
        $w.Write([int]($n * $n * 4 + $maskRow * $n))
        $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
        for ($y = $n - 1; $y -ge 0; $y--) {
            for ($x = 0; $x -lt $n; $x++) {
                $c = $bmp.GetPixel($x, $y)
                $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
            }
        }
        $w.Write((New-Object byte[] ($maskRow * $n)))
        $w.Flush()
    }
    $images += ,@($n, $ms.ToArray())
    $bmp.Dispose()
}

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $n = $img[0]; $data = $img[1]
    $dim = if ($n -ge 256) { 0 } else { $n }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$data.Length); $w.Write([int]$offset)
    $offset += $data.Length
}
foreach ($img in $images) { $w.Write([byte[]]$img[1]) }
$w.Flush()
$target = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\assets\app.ico'))
[System.IO.File]::WriteAllBytes($target, $out.ToArray())
Write-Host "Saved $target"
