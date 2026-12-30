param($ico, $preview)
Add-Type -AssemblyName System.Drawing
# the program's icon: the carved seal from app\Controls\Seal.cs, drawn fresh at every size. icon.ps1 <app.ico> <preview.png>
$code = Get-Content "$PSScriptRoot\..\..\app\Controls\Seal.cs" -Raw
function Read-Shape($name) { foreach ($p in [regex]::Match($code, "string $name = `"([^`"]+)`"").Groups[1].Value.Split('|')) { $v = [float[]]$p.Split(' '); , [System.Drawing.PointF[]]@(for ($i = 0; $i -lt $v.Count; $i += 2) { [System.Drawing.PointF]::new($v[$i], $v[$i + 1]) }) } }
$edge = @(Read-Shape Edge); $line = @(Read-Shape Line); $wind = @(Read-Shape Wind)
function New-Seal([int]$n) {
    # drawn eight times too big and shrunk, so that the small sizes stay smooth
    $big = [System.Drawing.Bitmap]::new($n * 8, $n * 8); $g = [System.Drawing.Graphics]::FromImage($big); $g.SmoothingMode = 'AntiAlias'
    $box = $n * 8 * .96; $g.TranslateTransform($n * 8 * .02, $n * 8 * .02); $g.ScaleTransform($box / 1000, $box / 1000)
    $red = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(164, 48, 38)); $ink = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(233, 225, 207))
    $g.FillPolygon($red, $edge[0], 'Winding')
    if ($n -ge 32) { $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(204, 233, 225, 207), [Math]::Max(16, 800 / $n)); $pen.LineJoin = 'Round'; $g.DrawPolygon($pen, $line[0]) }
    else { $g.TranslateTransform(500, 500); $g.ScaleTransform(1.3, 1.3); $g.TranslateTransform(-500, -505) }  # too small for the line: a bigger character instead
    foreach ($s in $wind) { $g.FillPolygon($ink, $s, 'Winding') }
    if ($n -lt 32) { $fat = [System.Drawing.Pen]::new($ink, 18); foreach ($s in $wind) { $g.DrawPolygon($fat, $s) } }
    $g.Dispose(); $bmp = [System.Drawing.Bitmap]::new($n, $n); $g = [System.Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($big, 0, 0, $n, $n); $g.Dispose(); $big.Dispose(); $bmp
}
$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($n in $sizes) { $b = New-Seal $n; $m = [System.IO.MemoryStream]::new(); $b.Save($m, [System.Drawing.Imaging.ImageFormat]::Png); if ($n -eq 256 -and $preview) { $b.Save($preview) }; $b.Dispose(); , $m.ToArray() }
$out = [System.IO.MemoryStream]::new(); $w = [System.IO.BinaryWriter]::new($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $side = [byte]($sizes[$i] % 256)
    $w.Write($side); $w.Write($side); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$at); $at += $images[$i].Length
}
foreach ($png in $images) { $w.Write($png) }
[System.IO.File]::WriteAllBytes($ico, $out.ToArray())
