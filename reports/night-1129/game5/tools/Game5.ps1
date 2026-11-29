# Game5.ps1 (dot-source): 2026-11-29 game test round 5 (content 1.0.753): High Wall far haze as built, Smouldering Lake
# boss warps and fog, Undead Settlement fog response. Backup = night-1129\backup5 (saves, GraphicsConfig, every gparam of the
# three slots). Shots are g5-<tag>-... in reports\boot.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game4.ps1"
$Bk = "$N29\backup5"; $G1 = "$root\Work\reports\night-1129\game5"; $G5 = $G1
$GSet5 = "$N29\GparamSet5\bin\Release\net8.0\GparamSet5.exe"; $ColGp = "$N29\ColGp\bin\Release\net8.0\ColGp.exe"
function Gp5-Files { Get-ChildItem $DP -Filter '*.gparam.dcx' | Where-Object Name -match '^[ms](45_01|45_02|38_10)_' | ForEach-Object Name }
function Backup5 { New-Item -ItemType Directory -Force $Bk | Out-Null
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst) + (Gp5-Files | ForEach-Object { "$DP\$_" })
  foreach ($f in $files) { $d = Join-Path $Bk (Split-Path $f -Leaf); if (-not (Test-Path $d)) { Copy-Item $f $d } }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt"; "backed up $($files.Count) files" }
# Every gparam of the three slots back to as built.
function Reset-Gp { foreach ($f in (Get-ChildItem $Bk -Filter '*.gparam.dcx').Name) { Copy-Item "$Bk\$f" "$DP\$f" -Force } }
# Set-Gp m38_10_0000 'SkyColor.w=0.6','FixedDensity=0.003' : one file from the backup with the given changes.
function Set-Gp([string]$file, [string[]]$assign) { $f = "$file.gparam.dcx"; & $GSet5 "$Bk\$f" "$DP\$f" @assign | Select-Object -Last 1 }
function Verify5 { $bad = 0; foreach ($l in Get-Content "$Bk\hashes.txt") { $h = $l.Substring(0, 64); $p = $l.Substring(66); if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $h) { $bad++; "HASH MISMATCH $p" } }; "verify: $((Get-Content "$Bk\hashes.txt").Count) files, $bad mismatches" }
function Boot5 { foreach ($try in 1..3) { Stop-ER; Save-Back; $r = Boot29; if ((Alive) -and "$r" -notmatch 'STOP') { return "$r" }; "boot try $try failed: $r $(Crash-Info (Get-Date).AddMinutes(-4))" } }
function End5 { Stop-ER; Release-All; Reset-Gp; Lake-MapOff; Restore-1128 | Select-Object -Last 1; F7-Off; Verify5; "eldenring=$([bool](Get-Process eldenring -EA SilentlyContinue)) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }
# High Wall, same route as round 4's Hw4 (air shots first, then the ground).
function Hw5([string]$tag) { $pre = "g5-$tag-hw"; NoClip off | Out-Null; Warp-Map 2 45; $p0 = Pos; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) pos $($p0 -join ' ')"
  NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 1900; Start-Sleep 1; Lift-To ($p0[1] + 30)
  Start-Sleep 2; Sweep "$pre-up"; [void](Fl-Focus); Fl-Turn 0 400; Start-Sleep 1; Sweep "$pre-dn"; Fl-Turn 0 -400
  Lift-To ($p0[1] + 1.5); NoClip off | Out-Null; Start-Sleep 2; Sweep "$pre-gnd"; "$pre done alive=$(Alive)" }
function Jpg5([string[]]$names) { Jpg $names 'shots' }
# Mean colour of a box in a boot shot: Box name x0 y0 x1 y1 -> "r g b"
function Box([string]$name, [int]$x0, [int]$y0, [int]$x1, [int]$y1) { Add-Type -AssemblyName System.Drawing; $b = [Drawing.Bitmap]::FromFile("$Boot\$name.png"); $r = 0; $g = 0; $bl = 0; $n = 0
  for ($y = $y0; $y -lt $y1; $y += 3) { for ($x = $x0; $x -lt $x1; $x += 3) { $p = $b.GetPixel($x, $y); $r += $p.R; $g += $p.G; $bl += $p.B; $n++ } }; $b.Dispose(); "{0:0} {1:0} {2:0}" -f ($r / $n), ($g / $n), ($bl / $n) }
# Dead reckoning. The DLL's position readings wrap every 32 m, so Trk keeps an unwrapped position from short legs.
# Trk-Start (sets $T to the current reading); Trk-Leg ms (hold W, read, unwrap; returns heading in degrees, atan2(dx, dz));
# Trk-Go dx dz (relative to $T0, the Trk-Start point): steers there in legs of <= 7 s. +20 mouse counts = +1 degree of heading.
$Wrap = 32.0
function Unwrap([double]$new, [double]$prev) { $new + $Wrap * [Math]::Round(($prev - $new) / $Wrap) }
function Trk-Start { $script:T = Pos; $script:T0 = $script:T.Clone(); "trk start $($script:T -join ' ')" }
function Trk-Leg([int]$ms) { [void](Fl-Focus); Fl-Hold W $ms; $r = Pos; if (-not $r) { Start-Sleep 1; $r = Pos }
  $n = [double[]]@((Unwrap $r[0] $script:T[0]), $r[1], (Unwrap $r[2] $script:T[2])); $dx = $n[0] - $script:T[0]; $dz = $n[2] - $script:T[2]; $script:T = $n
  $script:LegLen = [Math]::Sqrt($dx * $dx + $dz * $dz); [Math]::Atan2($dx, $dz) * 57.2958 }
function Trk-Go([double]$tx, [double]$tz, [double]$tol = 6, [int]$max = 16) { $h = Trk-Leg 3000
  for ($k = 0; $k -lt $max; $k++) { $dx = $script:T0[0] + $tx - $script:T[0]; $dz = $script:T0[2] + $tz - $script:T[2]; $dist = [Math]::Sqrt($dx * $dx + $dz * $dz)
    "trk: rel {0:0.0} {1:0.0} y {2:0.0}, heading {3:0}, last leg {4:0.0} m, left {5:0.0}" -f ($script:T[0] - $script:T0[0]), ($script:T[2] - $script:T0[2]), $script:T[1], $h, $script:LegLen, $dist
    if ($dist -le $tol) { break }; $want = [Math]::Atan2($dx, $dz) * 57.2958; $turn = $want - $h; while ($turn -gt 180) { $turn -= 360 }; while ($turn -lt -180) { $turn += 360 }
    [void](Fl-Focus); Fl-Turn ([int]($turn * 20)); Start-Sleep -Milliseconds 400; $h = Trk-Leg ([int][Math]::Min(7000, [Math]::Max(1200, $dist / 1.7 * 1000))) } }
# --- Fast flight: with no-clip on, Home/End fly forward/back along the camera at the menu's fly speed (15 m/s). ---
$Wrap = 16.0
# Heading (degrees, atan2(dx, dz) in the readings' axes) from a 300 ms Home hop (4.5 m, under half the wrap).
function Hop-Hdg { $a = Pos; [void](Fl-Focus); Fl-Hold Home 300; Start-Sleep -Milliseconds 300; $b = Pos; $dx = (Unwrap $b[0] $a[0]) - $a[0]; $dz = (Unwrap $b[2] $a[2]) - $a[2]
  $script:HopLen = [Math]::Sqrt($dx * $dx + $dz * $dz); $script:HopDy = $b[1] - $a[1]; [Math]::Atan2($dx, $dz) * 57.2958 }
function Turn-To([double]$want) { foreach ($try in 1..3) { $h = Hop-Hdg; $t = $want - $h; while ($t -gt 180) { $t -= 360 }; while ($t -lt -180) { $t += 360 }; "heading $([int]$h) (hop $([Math]::Round($script:HopLen,1)) m, dy $([Math]::Round($script:HopDy,1))), want $want"
    if ([Math]::Abs($t) -lt 3) { return }; [void](Fl-Focus); Fl-Turn ([int]($t * 20)); Start-Sleep -Milliseconds 500 } }
# F1 boss warp to the Old Demon King (the menu's Fight button moves 13 px down while no-clip is on).
function Odk-Warp { $y = if ((NoClip-State) -eq 'on') { 506 } else { 493 }; F1; Start-Sleep 1; Click 767 $y 300; Start-Sleep 10 }
# --- Smouldering Lake viewpoints: the built map's landing points moved (MsbPlace): map warp (Ctrl+Shift+8) -> Abandoned Tomb
# cave, Old Demon King boss warp -> middle of the lake. As-built map kept in backup5 and restored by End5.
$Msb38 = "$root\Mods\ER\map\MapStudio\m38_10_00_00.msb.dcx"
function Lake-MapOn { if (-not (Test-Path "$Bk\m38_10_00_00.msb.dcx")) { Copy-Item $Msb38 "$Bk\m38_10_00_00.msb.dcx"; Add-Content "$Bk\hashes.txt" ("{0}  {1}" -f (Get-FileHash $Msb38 -Algorithm SHA256).Hash, $Msb38) }; Copy-Item "$N29\game5\m38_10_test.msb.dcx" $Msb38 -Force; "test map installed" }
function Lake-MapOff { if (Test-Path "$Bk\m38_10_00_00.msb.dcx") { Copy-Item "$Bk\m38_10_00_00.msb.dcx" $Msb38 -Force; "as-built map back" } }
function Lake-Shots([string]$tag) { NoClip off | Out-Null; Warp-Map 8 40; "cave: noclip=$(NoClip-State) alive=$(Alive) $(Get-Pos)"; Sweep "g5-$tag-cave"
  $m = Mark; Odk-Warp; Start-Sleep 8; "lake: $(Since $m 'bosses' | Select-Object -First 1) alive=$(Alive) $(Get-Pos)"; Sweep "g5-$tag-lake"; "lake shots $tag done alive=$(Alive)" }
function Lake-Run([string]$tag, [string]$file, [string[]]$assign) { $t0 = Get-Date; "=== $tag $file $($assign -join ' ') $(Get-Date -Format HH:mm:ss)"; Stop-ER; Reset-Gp; if ($assign) { Set-Gp $file $assign }; Boot5; Lake-Shots $tag; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s" }
# Fresh game session: the menu opens on its first tab with every area closed (replaces the Odk-Warp above).
function Odk-Warp { F1; Start-Sleep 1; Click 700 250; Click 495 459 900; Click 767 493 300; Start-Sleep 12 }
# Second test map: map warp (Ctrl+Shift+8) -> a tunnel under the lake (enemy spot on collision h009500, main gparam file),
# Old Demon King warp -> lake, Wolnir warp -> Abandoned Tomb.
function Tun-MapOn { Copy-Item "$N29\game5\m38_10_test3.msb.dcx" $Msb38 -Force; "test map 2 installed" }
function Tomb-Warp { F1; Start-Sleep 1; Click 700 250; Click 495 459 900; Click 769 509 300; Start-Sleep 14 }
function Tun-Run([string]$tag, [string[]]$files, [string[]]$assign, [switch]$Tomb) { $t0 = Get-Date; "=== $tag $($files -join ',') $($assign -join ' ') $(Get-Date -Format HH:mm:ss)"; Stop-ER; Reset-Gp; foreach ($f in $files) { Set-Gp $f $assign }; Boot5
  NoClip off | Out-Null; Warp-Map 8 40; "tunnel: noclip=$(NoClip-State) alive=$(Alive) $(Get-Pos)"; $null = Sweep "g5-$tag-tun"
  if ($Tomb) { Tomb-Warp; Start-Sleep 6; "tomb: alive=$(Alive) $(Get-Pos)"; $null = Sweep "g5-$tag-tomb" }; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
# --- Undead Settlement: ground sweep at the warp point, then 30 m up (level sweep), back down. Us-Run tag file assignments.
function Us5([string]$tag) { $pre = "g5-$tag-us"; NoClip off | Out-Null; Warp-Map 3 42; $p0 = Pos; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) pos $($p0 -join ' ')"
  $null = Sweep "$pre-gnd"; NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 1900; Start-Sleep 1; Lift-To ($p0[1] + 30); Start-Sleep 2; $null = Sweep "$pre-up"
  Lift-To ($p0[1] + 1.5); NoClip off | Out-Null; "$pre done alive=$(Alive)" }
function Us-Run([string]$tag, [string[]]$files, [string[]]$assign) { $t0 = Get-Date; "=== $tag $($files -join ',') $($assign -join ' ') $(Get-Date -Format HH:mm:ss)"; Stop-ER; Reset-Gp; foreach ($f in $files) { Set-Gp $f $assign }; Boot5; Us5 $tag; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
$UsBoxes = @{ 'near rock' = 'gnd-1 20 100 180 380'; 'mid tower' = 'up-2 430 110 500 300'; 'far roofs' = 'up-2 640 310 1040 380'; 'castle' = 'up-3 100 130 700 250'; 'sky' = 'up-3 960 120 1260 230' }
function Us-Meas([string[]]$tags) { foreach ($t in $tags) { $o = "$t"; foreach ($k in 'near rock', 'mid tower', 'far roofs', 'castle', 'sky') { $c = $UsBoxes[$k] -split ' '; $o += " | $k $(Box "g5-$t-us-$($c[0])" $c[1] $c[2] $c[3] $c[4])" }; $o } }
