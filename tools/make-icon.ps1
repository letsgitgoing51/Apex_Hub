# Draws the Apex Hub icon and saves it as assets\app.ico (16 to 256 pixels).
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

    # the mouse-shaped "A" from the app's title (same geometry as MouseLetter in src\Visuals.cs)
    $h = 150; $w = $h * 0.9
    $stroke = [Math]::Max($h * 0.15, 1.8 * 256 / $n)   # thicker at small sizes so it stays readable
    $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new(0, 70)), ([System.Drawing.PointF]::new(0, 230)), $cyan, ([System.Drawing.Color]::FromArgb(255, 120, 200, 255))
    Draw-MouseA $g ((256 - $w) / 2) 66 $w $h $stroke $fill ($n -ge 24) ($n -ge 32)

    $g.Dispose()
    return $bmp
}

function P([float]$x, [float]$y) { [System.Drawing.PointF]::new($x, $y) }

function Get-BezierPoint($p, [float]$t) {
    $u = 1 - $t
    $a = $u * $u * $u; $b = 3 * $u * $u * $t; $c = 3 * $u * $t * $t; $d = $t * $t * $t
    P ($a * $p[0].X + $b * $p[1].X + $c * $p[2].X + $d * $p[3].X) ($a * $p[0].Y + $b * $p[1].Y + $c * $p[2].Y + $d * $p[3].Y)
}

function Get-PointAtHeight($p, [float]$y) {
    $lo = 0.0; $hi = 1.0
    for ($i = 0; $i -lt 24; $i++) {
        $mid = ($lo + $hi) / 2
        if ((Get-BezierPoint $p $mid).Y -gt $y) { $lo = $mid } else { $hi = $mid }
    }
    Get-BezierPoint $p (($lo + $hi) / 2)
}

function Draw-MouseA($g, [float]$bx, [float]$by, [float]$bw, [float]$bh, [float]$stroke, $fill, [bool]$detail, [bool]$glow) {
    $half = $stroke / 2
    $left = $bx + $half; $right = $bx + $bw - $half; $top = $by + $half; $bottom = $by + $bh
    $cx = ($left + $right) / 2; $w = $right - $left; $h = $bottom - $top
    $run = $stroke * 0.7; $slope = ($w * 0.12) / ($h * 0.55)
    $ls = @((P ($left - $run * $slope) ($bottom + $run)), (P ($left + $w * 0.12) ($bottom - $h * 0.55)), (P ($cx - $w * 0.36) $top), (P $cx $top))
    $rs = @((P $cx $top), (P ($cx + $w * 0.36) $top), (P ($right - $w * 0.12) ($bottom - $h * 0.55)), (P ($right + $run * $slope) ($bottom + $run)))
    $barY = $top + $h * 0.58; $sag = $h * 0.09
    $bl = Get-PointAtHeight $ls $barY
    $br = P (2 * $cx - $bl.X) $barY

    $body = New-Object System.Drawing.Drawing2D.GraphicsPath
    $body.AddBezier($ls[0], $ls[1], $ls[2], $ls[3])
    $body.AddBezier($rs[0], $rs[1], $rs[2], $rs[3])
    $bar = New-Object System.Drawing.Drawing2D.GraphicsPath
    $bar.AddBezier($bl, (P ($cx - $w * 0.2) ($barY + $sag)), (P ($cx + $w * 0.2) ($barY + $sag)), $br)
    # headset: ear cups just outside the dome and a band over the top
    $cupY = $top + $h * 0.14; $cupW = $stroke * 0.95; $cupH = $h * 0.2
    $cupX = (Get-PointAtHeight $ls $cupY).X - $stroke * 0.95
    $cups = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cups.AddPath((New-RoundRect ($cupX - $cupW / 2) ($cupY - $cupH / 2) $cupW $cupH ($cupW / 2)), $false)
    $cups.AddPath((New-RoundRect (2 * $cx - $cupX - $cupW / 2) ($cupY - $cupH / 2) $cupW $cupH ($cupW / 2)), $false)
    $band = New-Object System.Drawing.Drawing2D.GraphicsPath
    $band.AddBezier((P $cupX ($cupY - $cupH / 2 + $cupW * 0.3)), (P ($cupX - $cupW * 0.3) ($top - $h * 0.36)), (P (2 * $cx - $cupX + $cupW * 0.3) ($top - $h * 0.36)), (P (2 * $cx - $cupX) ($cupY - $cupH / 2 + $cupW * 0.3)))

    if ($glow) {
        # halo follows legs that stop at the baseline, so it fades out instead of leaking downward
        $halo = New-Object System.Drawing.Drawing2D.GraphicsPath
        $halo.AddBezier((P $left $bottom), $ls[1], $ls[2], $ls[3])
        $halo.AddBezier($rs[0], $rs[1], $rs[2], (P $right $bottom))
        foreach ($gl in @(@(30, 10), @(22, 14), @(14, 22), @(7, 34))) {
            $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($gl[1], 0, 229, 255)), ($stroke + $gl[0])
            $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
            $g.DrawPath($pen, $halo); $g.DrawPath($pen, $bar); $g.DrawPath($pen, $band); $g.DrawPath($pen, $cups)
        }
    }
    $state = $g.Save()
    $g.SetClip([System.Drawing.RectangleF]::new($bx - 100, $by - 200, $bw + 200, $bh + 200))   # flat leg ends on the baseline
    $pen = New-Object System.Drawing.Pen $fill, $stroke
    $pen.LineJoin = 'Round'
    $g.DrawPath($pen, $body)
    $g.DrawPath((New-Object System.Drawing.Pen $fill, ($stroke * 0.8)), $bar)
    if ($detail) {
        $wheelTop = $top + $half + $h * 0.06
        $wheel = New-RoundRect ($cx - $stroke * 0.5) $wheelTop $stroke ($barY - $wheelTop - $h * 0.1) ($stroke / 2)
        $g.DrawLine((New-Object System.Drawing.Pen $fill, ($stroke * 0.3)), $cx, ($wheelTop + 1), $cx, ($barY + $sag * 0.75))
        $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 10, 16, 30)), ($stroke * 0.45)), $wheel)
        $g.FillPath($fill, $wheel)
    }
    $bandPen = New-Object System.Drawing.Pen $fill, ($stroke * $(if ($detail) { 0.42 } else { 0.55 }))
    $bandPen.StartCap = 'Round'; $bandPen.EndCap = 'Round'
    $g.DrawPath($bandPen, $band)
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 10, 16, 30)), ($stroke * 0.4)), $cups)
    $g.FillPath($fill, $cups)
    $g.Restore($state)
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
