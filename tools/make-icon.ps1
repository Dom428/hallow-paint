# Draws src\hallow.ico (the app icon): an amber paint palette with three paint dots on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1)
    $tile = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    $g.FillPath((New-Object Drawing.SolidBrush $tile), (RoundRect 0 0 $w $w ([single]($s * 0.22))))
    $amber = [Drawing.Color]::FromArgb(0xFF, 0xB4, 0x5E)
    # the palette: an ellipse with a thumb hole (even-odd)
    $p = New-Object Drawing.Drawing2D.GraphicsPath; $p.FillMode = 'Alternate'
    $p.AddEllipse([single]($s * 0.12), [single]($s * 0.18), [single]($s * 0.76), [single]($s * 0.64))
    $p.AddEllipse([single]($s * 0.58), [single]($s * 0.52), [single]($s * 0.14), [single]($s * 0.14))
    $g.FillPath((New-Object Drawing.SolidBrush $amber), $p)
    $dot = [single]([Math]::Max(2, $s * 0.13))
    $cols = @([Drawing.Color]::FromArgb(0xF5, 0x90, 0xB8), [Drawing.Color]::FromArgb(0x7C, 0xC8, 0xF8), [Drawing.Color]::FromArgb(0x6E, 0xD2, 0x8C))
    $pos = @(@(0.27, 0.36), @(0.45, 0.28), @(0.27, 0.56))
    for ($i = 0; $i -lt 3; $i++) { $g.FillEllipse((New-Object Drawing.SolidBrush $cols[$i]), [single]($s * $pos[$i][0]), [single]($s * $pos[$i][1]), $dot, $dot) }
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\hallow.ico'), $out.ToArray())
"Wrote src\hallow.ico"
