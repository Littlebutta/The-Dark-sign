# Close-up crops of the light pools (bonfire, torch, candelabra) for the effect light measurements, one sheet row per
# pool: DS3 | each variant. Crop boxes are fractions of the frame (x0, y0, x1, y1); DS3's camera frames the spot a
# little differently from the port's, so DS3 has its own box. Usage: Crop-Pools.ps1 -Tags mx-A,mx2-F10,... -Out x.jpg
param([string[]]$Tags, [string[]]$Labels, [string]$Out, [string]$Title = "Light pools, close-up")
Add-Type -AssemblyName System.Drawing
$r = "D:\The Dark sign\TheDarkSign\Work\loop"
$pools = @(
    @{ Name = "Firelink bonfire";            Shot = "4001950-0";   Er = @(0.62, 0.55, 1.00, 1.00); Ds3 = @(0.62, 0.55, 1.00, 1.00) },
    @{ Name = "Farron bonfire";              Shot = "3301953-180"; Er = @(0.48, 0.48, 0.88, 0.96); Ds3 = @(0.52, 0.55, 0.92, 1.00) },
    @{ Name = "Kiln bonfire";                Shot = "4101950-180"; Er = @(0.40, 0.48, 0.80, 0.96); Ds3 = @(0.45, 0.55, 0.85, 1.00) },
    @{ Name = "Cleansing Chapel wall torch"; Shot = "3501950-0";   Er = @(0.60, 0.15, 0.98, 0.68); Ds3 = @(0.52, 0.12, 0.92, 0.65) },
    @{ Name = "Rosaria candelabra";          Shot = "3501952-0";   Er = @(0.66, 0.00, 1.00, 0.50); Ds3 = @(0.64, 0.02, 1.00, 0.55) }
)
$tmp = Join-Path $env:TEMP "pools-$PID"; New-Item -ItemType Directory -Force $tmp | Out-Null
function Save-Crop([string]$src, [double[]]$box, [string]$dst) {
    $img = [System.Drawing.Image]::FromFile($src)
    try {
        $x = [int]($box[0] * $img.Width); $y = [int]($box[1] * $img.Height)
        $w = [int](($box[2] - $box[0]) * $img.Width); $h = [int](($box[3] - $box[1]) * $img.Height)
        $bmp = New-Object System.Drawing.Bitmap 640, ([int](640 * $h / $w))
        $g = [System.Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = 'HighQualityBicubic'
        $g.DrawImage($img, (New-Object System.Drawing.Rectangle 0, 0, $bmp.Width, $bmp.Height), (New-Object System.Drawing.Rectangle $x, $y, $w, $h), 'Pixel')
        $g.Dispose(); $bmp.Save($dst, [System.Drawing.Imaging.ImageFormat]::Jpeg); $bmp.Dispose()
    } finally { $img.Dispose() }
}
$files = @(); $labs = @()
foreach ($p in $pools) {
    $d = "$tmp\ds3-$($p.Shot).jpg"; Save-Crop "$r\ds3ref\$($p.Shot).jpg" $p.Ds3 $d; $files += $d; $labs += "DS3 $($p.Name)"
    for ($i = 0; $i -lt $Tags.Count; $i++) {
        $src = "$r\erref\$($Tags[$i])\$($p.Shot).jpg"; $d = "$tmp\$($Tags[$i])-$($p.Shot).jpg"
        if (Test-Path $src) { Save-Crop $src $p.Er $d; $files += $d } else { $files += "$r\ds3ref\$($p.Shot).jpg" }
        $labs += $(if ($Labels) { $Labels[$i] } else { $Tags[$i] })
    }
}
& 'D:\The Dark sign\TheDarkSign\Work\scratch\night-1128\Sheet.ps1' -Out $Out -Files $files -Labels $labs -Cols ($Tags.Count + 1) -Width 260 -Title $Title
Remove-Item $tmp -Recurse -Force
