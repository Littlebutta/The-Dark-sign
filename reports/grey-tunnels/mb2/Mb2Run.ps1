# Mb2Run.ps1 (2026-11-30): the in-game test of the Mb2 lightmap-bake variants, in ONE game start.
# Only when the coordinator says the PC slot is ours. Order per variant (live control first): swap the 7 tunnel pieces,
# move the warp landing point (MsbPlace c0000_9990 in the live msb), reload map 1 via map 2, 6 shots at Irina's spot, same at
# Yoel's. At the end: game closed, msb and every swapped file restored and hash-checked, one contact sheet per variant.
# Reuses Grey.ps1 (boot, warps, shots, landing point; night-1129 helpers) with its msb base pointed at this run's own backup.
param([string[]]$Variants = @('live', 'A_c0rgb', 'B_c0alpha', 'C_uv1', 'D_c0rgb_inv'))
$MB = 'D:\The Dark sign\TheDarkSign\Work\scratch\grey-tunnels\mb2'
. 'D:\The Dark sign\TheDarkSign\Work\scratch\grey-tunnels\Grey.ps1'
$GOut = "$root\Work\reports\grey-tunnels\mb2"; New-Item -ItemType Directory -Force $GOut | Out-Null
New-Item -ItemType Directory -Force "$MB\backup-msb" | Out-Null
$BaseMsb = "$MB\backup-msb\m45_00_00_00.msb.dcx"
$t0 = Get-Date; "start $t0"
if (Get-Process eldenring -EA SilentlyContinue) { "STOP: Elden Ring already running"; return }
Copy-Item $LiveMsb $BaseMsb -Force; $msbSha = (Get-FileHash $BaseMsb).Hash; "msb backed up $msbSha"
& "$MB\Mb2Swap.ps1" -Variant A_c0rgb
if (-not (Test-Path "$MB\backup\state.txt")) { "STOP: swap failed"; return }

function Mb2-Spot([string]$tag) {
  NoClip off | Out-Null; Warp-Map 1 45
  "$tag after warp: alive=$(Alive) god=$(God-State) $(Get-Pos)"
  Start-Sleep 3
  for ($k = 1; $k -le 4; $k++) { [void](Shot "$tag-$k"); Fl-Turn 1800; Start-Sleep 2 }
  Fl-Turn 0 -600; Start-Sleep 2; [void](Shot "$tag-5")
  Fl-Turn 0 1300; Start-Sleep 2; [void](Shot "$tag-6")
  Fl-Turn 0 -700
  1..6 | ForEach-Object { Copy-Item "$Boot\$tag-$_.png" "$GOut\$tag-$_.png" -Force }
}

try {
  F7-On
  Set-Landing 269 -59.5 631 0
  $b = Boot-Grey; "boot: $b"
  if ("$b" -notmatch 'STOP') {
    foreach ($v in $Variants) {
      & "$MB\Mb2Swap.ps1" -PiecesOf $v -WhileRunning
      Set-Landing 269 -59.5 631 0; Warp-Map 2 40; "map 2 $(Get-Pos)"
      Mb2-Spot "mb2-$v-irina"
      Set-Landing 280 -59.5 580 0; Warp-Map 2 40; "map 2 $(Get-Pos)"
      Mb2-Spot "mb2-$v-yoel"
      if (-not (Alive)) { "game died after $v"; break }
    }
  }
}
finally {
  Release-All; F7-Off; Stop-ER; Start-Sleep 3
  Copy-Item $BaseMsb $LiveMsb -Force
  "msb restored: $(if ((Get-FileHash $LiveMsb).Hash -eq $msbSha) { 'hash ok' } else { 'HASH MISMATCH' })"
  & "$MB\Mb2Swap.ps1" -Restore
}
foreach ($v in $Variants) {
  & "$root\Tools\Scripts\Montage.ps1" -Out "$GOut\sheet-$v-irina.png" -Glob "$GOut\mb2-$v-irina-*.png" | Out-Null
  & "$root\Tools\Scripts\Montage.ps1" -Out "$GOut\sheet-$v-yoel.png" -Glob "$GOut\mb2-$v-yoel-*.png" | Out-Null
}
# 3-panel sheets per spot per variant: ORIGINAL (live) | IMPROVED (variant) | DS3 REFERENCE (refs\<spot>.jpg, letterboxed to the
# shot's size; source in refs\SOURCES.md). The shot used is the one the reference was matched to (refs\<spot>.shot, default 1).
Add-Type -AssemblyName System.Drawing
function Fit-Ref([string]$src, [string]$dst, [int]$w, [int]$h, [string]$text) {
  $b = New-Object Drawing.Bitmap $w, $h; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::FromArgb(24, 24, 24)); $g.InterpolationMode = 'HighQualityBicubic'
  if ($src -and (Test-Path $src)) { $i = [Drawing.Image]::FromFile($src); $s = [Math]::Min($w / $i.Width, $h / $i.Height); $iw = [int]($i.Width * $s); $ih = [int]($i.Height * $s); $g.DrawImage($i, [int](($w - $iw) / 2), [int](($h - $ih) / 2), $iw, $ih); $i.Dispose() }
  else { $g.DrawString($text, (New-Object Drawing.Font 'Segoe UI', 28), [Drawing.Brushes]::White, 40, [int]($h / 2 - 20)) }
  $b.Save($dst, [Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $b.Dispose()
}
$Refs = "$MB\refs"
foreach ($spot in 'irina', 'yoel') {
  # Devin's own DS3 screenshot / video frame (refs\<spot>.jpg|png|webp, matched to the shot in refs\<spot>.shot) takes priority;
  # otherwise the offline renders of DS3 data (refs\<spot>-render-<k>.jpg, one per in-game shot, same camera; DsRender).
  $own = Get-ChildItem "$Refs\*" -Include "$spot.jpg", "$spot.png", "$spot.webp" -EA SilentlyContinue | Select-Object -First 1
  $shots = if ($own) { @($(if (Test-Path "$Refs\$spot.shot") { (Get-Content "$Refs\$spot.shot").Trim() } else { '1' })) } else { 1..6 }
  foreach ($k in $shots) {
    $orig = "$GOut\mb2-live-$spot-$k.png"; if (-not (Test-Path $orig)) { continue }
    $sz = [Drawing.Image]::FromFile($orig); $W = $sz.Width; $H = $sz.Height; $sz.Dispose()
    $refSrc = if ($own) { $own.FullName } elseif (Test-Path "$Refs\$spot-render-$k.jpg") { "$Refs\$spot-render-$k.jpg" } else { '' }
    $refLabel = if ($own) { 'DS3 REFERENCE - see refs\SOURCES.md' } else { 'DS3 DATA RENDER - not a game capture' }
    $refFit = "$GOut\ref-$spot-$k.png"; Fit-Ref $refSrc $refFit $W $H 'no DS3 reference image yet'
    foreach ($v in $Variants | Where-Object { $_ -ne 'live' }) {
      $imp = "$GOut\mb2-$v-$spot-$k.png"; if (-not (Test-Path $imp)) { continue }
      & 'D:\The Dark sign\TheDarkSign\Work\scratch\night-1128\Sheet.ps1' -Out "$GOut\compare-$spot-$v-$k.png" -Files $orig, $imp, $refFit -Cols 3 -Width 960 -Bar 64 `
        -Labels "BEFORE - live build", "AFTER - Mb2 bake $v", $refLabel -Title "Firelink tunnel, $spot spot, shot $k" | Out-Null
    }
  }
}"done in $([int]((Get-Date) - $t0).TotalSeconds) s"


