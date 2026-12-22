# Builds src\Icons.g.cs: Font Awesome Free path data for the icons Hallow Paint uses, copied from the Icons.g.cs files the sibling
# Hallow apps already ship (same Font Awesome 7.3.1 data - nothing is downloaded), plus simple hand-drawn tool shapes Font Awesome
# Free doesn't have in those files (pencil, brush, bucket, eyedropper, stamp, line, ellipse, selections, lasso, move, gradient, smudge, recolour,
# printer).
#   .\tools\gen-icons.ps1                      looks in the sibling repos next to this one (..\HallowCapture, ..\HallowFiles, ...)
#   .\tools\gen-icons.ps1 -From <Icons.g.cs>   use these files instead
param([string[]]$From)
$fa = 'eraser font droplet table-cells crop-simple wand-magic-sparkles layer-group eye eye-slash plus minus trash-can arrow-up arrow-down clone rotate-left arrow-rotate-right magnifying-glass-plus magnifying-glass-minus expand floppy-disk folder-open folder file file-circle-plus clipboard copy scissors image sliders gear sun circle-half-stroke xmark check arrows-rotate spinner download circle-info triangle-exclamation arrow-right-arrow-left arrows-up-down right-left hand crosshairs table-cells-large clock-rotate-left file-export file-import ellipsis compress arrow-up-right-from-square keyboard pen square-plus circle-check' -split ' '
$inv = [Globalization.CultureInfo]::InvariantCulture
function N([double]$v) { [Math]::Round($v, 1).ToString($inv) }
# a dashed ellipse (8 dashes) for the ellipse-select tool: each dash is an outer arc + inner arc
function DashedEllipse([double]$cx, [double]$cy, [double]$rx, [double]$ry, [double]$t, [int]$n) {
    $sb = ''
    for ($i = 0; $i -lt $n; $i++) {
        $a0 = (2 * [Math]::PI / $n) * $i + 0.12; $a1 = (2 * [Math]::PI / $n) * ($i + 1) - 0.12
        $pts = @(); for ($k = 0; $k -le 6; $k++) { $a = $a0 + ($a1 - $a0) * $k / 6; $pts += , @(($cx + $rx * [Math]::Cos($a)), ($cy + $ry * [Math]::Sin($a))) }
        $inn = @(); for ($k = 6; $k -ge 0; $k--) { $a = $a0 + ($a1 - $a0) * $k / 6; $inn += , @(($cx + ($rx - $t) * [Math]::Cos($a)), ($cy + ($ry - $t) * [Math]::Sin($a))) }
        $sb += 'M' + (N $pts[0][0]) + ' ' + (N $pts[0][1])
        foreach ($p in ($pts[1..6] + $inn)) { $sb += 'L' + (N $p[0]) + ' ' + (N $p[1]) }
        $sb += 'Z'
    }
    $sb
}
# hand-drawn (512 x 512 box, even-odd fill)
$own = [ordered]@{
    'tool-arrow'      = 'M448 64L448 272L374 198L131 441L71 381L314 138L240 64Z'
    'tool-rect'       = 'M64 96H448V416H64ZM112 144V368H400V144Z'
    'tool-pencil'     = 'M368 56L456 144L192 408L104 320ZM96 336L176 416L56 456Z'
    'tool-brush'      = 'M440 40L472 72L300 284L252 236ZM236 252L284 300C284 372 228 432 128 448C96 452 64 452 48 444C96 404 96 364 112 324C128 276 180 252 236 252Z'
    'tool-bucket'     = 'M232 56L440 264L264 440L56 232ZM232 120L120 232L264 376L376 264ZM120 232L376 232L264 376Z M456 304C488 368 488 416 456 432C424 416 424 368 456 304Z'
    'tool-picker'     = 'M392 40C432 32 480 80 472 120L416 184L440 208L408 240L272 104L304 72L328 96ZM248 152L360 264L168 456L104 456L56 408L56 344Z'
    'tool-stamp'      = 'M208 48H304V208C304 240 352 248 400 264C432 276 448 296 448 328V368H64V328C64 296 80 276 112 264C160 248 208 240 208 208ZM64 400H448V456H64Z'
    'tool-line'       = 'M104 456L56 408L408 56L456 104Z'
    'tool-ellipse'    = 'M256 88A200 168 0 1 1 255.9 88ZM256 136A152 120 0 1 0 256.1 136Z'
    'tool-sel-rect'   = 'M64 96H160V128H96V192H64ZM352 96H448V192H416V128H352ZM64 320H96V384H160V416H64ZM416 320H448V416H352V384H416ZM208 96H304V128H208ZM208 384H304V416H208ZM64 240H96V272H64ZM416 240H448V272H416Z'
    'tool-sel-ellipse'= (DashedEllipse 256 256 200 168 36 8)
    'tool-lasso'      = 'M256 56A216 140 0 1 1 255.9 56ZM256 104A168 92 0 1 0 256.1 104ZM148 316C112 364 128 428 196 456L180 488C92 452 76 372 116 300Z'
    'tool-move'       = 'M256 24L344 112H288V224H400V168L488 256L400 344V288H288V400H344L256 488L168 400H224V288H112V344L24 256L112 168V224H224V112H168Z'
    'tool-pixelate'   = 'M64 64H192V192H64ZM320 64H448V192H320ZM192 192H320V320H192ZM64 320H192V448H64ZM320 320H448V448H320Z'
    'tool-gradient'   = 'M64 64H448V448H64ZM96 96H416V416H96ZM96 96H200V416H96ZM232 96H296V416H232ZM328 96H360V416H328ZM384 96H396V416H384Z'
    'tool-smudge'     = 'M450.9 162.9L298.9 314.9A72 72 0 0 1 197.1 213.1L349.1 61.1A72 72 0 0 1 450.9 162.9ZM186 346L110 422L90 402L166 326ZM226 386L160 452L140 432L206 366ZM146 306L80 372L60 352L126 286Z'
    'tool-print'      = 'M144 48H368V160H336V80H176V160H144ZM64 176H448A32 32 0 0 1 480 208V368H408V320H104V368H32V208A32 32 0 0 1 64 176ZM376 216H416V248H376ZM136 344H376V464H136Z'
    'tool-recolor'    = 'M64 300A120 120 0 1 0 304 300A120 120 0 1 0 64 300ZM208 212A120 120 0 1 0 448 212A120 120 0 1 0 208 212ZM248 212A80 80 0 1 0 408 212A80 80 0 1 0 248 212Z'
}
if (-not $From) { $From = Get-ChildItem (Join-Path $PSScriptRoot '..\..') -Directory -Filter 'Hallow*' | Where-Object { $_.Name -ne 'HallowPaint' } | ForEach-Object { Join-Path $_.FullName 'src\Icons.g.cs' } | Where-Object { Test-Path $_ } }
$have = @{}
foreach ($f in $From) {
    foreach ($m in [regex]::Matches((Get-Content $f -Raw), '\{ "([a-z0-9-]+)", "([^"]+)" \}')) { if (-not $have.ContainsKey($m.Groups[1].Value)) { $have[$m.Groups[1].Value] = $m.Groups[2].Value } }
}
$missing = $fa | Where-Object { -not $have.ContainsKey($_) }
if ($missing) { throw "Not found in the sibling Icons.g.cs files: $($missing -join ', ')" }
$sb = New-Object Text.StringBuilder
[void]$sb.AppendLine('// Generated by tools\gen-icons.ps1 - do not edit.')
[void]$sb.AppendLine('// Icons: Font Awesome Free 7.3.1 by Fonticons, Inc. - https://fontawesome.com - licensed CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/).')
[void]$sb.AppendLine('// The tool-* shapes are hand-drawn for the Hallow apps.')
[void]$sb.AppendLine('using System.Collections.Generic;')
[void]$sb.AppendLine('namespace HallowPaint')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    public static partial class Icons')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        static readonly Dictionary<string, string> Data = new Dictionary<string, string> {')
foreach ($n in $fa) { [void]$sb.AppendLine("            { `"$n`", `"$($have[$n])`" },") }
# the "M0 0L0 0M512 512L512 512" prefix makes every hand-drawn shape scale in the same 512 box
foreach ($k in $own.Keys) { [void]$sb.AppendLine("            { `"$k`", `"M0 0L0 0M512 512L512 512$($own[$k])`" },") }
[void]$sb.AppendLine('        };')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')
$out = Join-Path $PSScriptRoot '..\src\Icons.g.cs'
[IO.File]::WriteAllText($out, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
"Wrote $out ($($fa.Count) Font Awesome icons + $($own.Count) hand-drawn)"
