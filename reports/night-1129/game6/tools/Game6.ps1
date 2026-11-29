# Game6.ps1 (dot-source): 2026-11-29 game test round 6 (content 1.0.753): fog calibration. How FixedDensity fog behaves
# (density law, colour law, sun terms, sky cover) at three spots, then the candidate recipe on eight places.
# Backup = night-1129\backup6 (saves, GraphicsConfig, every gparam of six slots, the m38_10 map). Shots are g6-<tag>-... in reports\boot.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game5.ps1"
$Bk = "$N29\backup6"; $G1 = "$root\Work\reports\night-1129\game6"; $G6 = $G1; $W6 = "$N29\game6"
New-Item -ItemType Directory -Force $W6, $G6 | Out-Null
function Gp6-Files { Get-ChildItem $DP -Filter '*.gparam.dcx' | Where-Object Name -match '^[ms](45_00|45_01|45_02|38_10|38_11|19_70)_' | ForEach-Object Name }
function Backup6 { New-Item -ItemType Directory -Force $Bk | Out-Null
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst, $Msb38) + (Gp6-Files | ForEach-Object { "$DP\$_" })
  foreach ($f in $files) { $d = Join-Path $Bk (Split-Path $f -Leaf); if (-not (Test-Path $d)) { Copy-Item $f $d } }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt"; "backed up $($files.Count) files" }
function Verify6 { $bad = 0; $ls = Get-Content "$Bk\hashes.txt"; foreach ($l in $ls) { $h = $l.Substring(0, 64); $p = $l.Substring(66); if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $h) { $bad++; "HASH MISMATCH $p" } }; "verify: $($ls.Count) files, $bad mismatches" }
function End6 { Stop-ER; Release-All; Reset-Gp; Lake-MapOff; Restore-1128 | Select-Object -Last 1; F7-Off; Verify6; "eldenring=$([bool](Get-Process eldenring -EA SilentlyContinue)) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }
# The three calibration spots: file in force and its built density k (-ln(1-s)/R from the port log).
$Spots = [ordered]@{ hall = @{ File = 'm38_10_0000'; K = 0.01448; R = 70; S = 0.64 }; us = @{ File = 'm45_02_0000'; K = 0.00479; R = 65; S = 0.27 }; hw = @{ File = 'm45_01_0000'; K = 0.000913; R = 140; S = 0.12 } }
function Lift6([double]$y) { NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 1900; Start-Sleep 1; Lift-To $y; Start-Sleep 2 }
function Land6([double]$y) { Lift-To $y; NoClip off | Out-Null; Start-Sleep 3 }
# Shots at the three spots. -Full adds the 30 m-up sweeps at the two outdoor spots.
function A-Shots([string]$tag, [switch]$Full) { $pre = "g6-$tag"
  NoClip off | Out-Null; Warp-Map 8 40; "hall: noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) $(Get-Pos)"; $null = Sweep "$pre-hall"
  Warp-Map 3 42; $p0 = Pos; "us: alive=$(Alive) pos $($p0 -join ' ')"; $null = Sweep "$pre-usg"
  if ($Full -and $p0) { Lift6 ($p0[1] + 30); $null = Sweep "$pre-usu"; Land6 ($p0[1] + 1.5) }
  Warp-Map 2 45; $p0 = Pos; "hw: alive=$(Alive) noclip=$(NoClip-State) pos $($p0 -join ' ')"
  if ($Full -and $p0) { Lift6 ($p0[1] + 30); $null = Sweep "$pre-hwu"; Land6 ($p0[1] + 1.5) }
  $null = Sweep "$pre-hwg"; "$pre shots done alive=$(Alive)" }
# A-Run tag { param($spot) assignments for that spot's file } [-Full]: one game start, the three files changed.
function A-Run([string]$tag, [scriptblock]$assign, [switch]$Full) { $t0 = Get-Date; "=== $tag $(Get-Date -Format HH:mm:ss)"; Stop-ER; Reset-Gp; Tun-MapOn
  foreach ($k in $Spots.Keys) { $a = [string[]](& $assign $Spots[$k]); "  $k $($Spots[$k].File): $($a -join ' | ')"; if ($a) { Set-Gp $Spots[$k].File $a } }
  if ($script:ToneAssign) { foreach ($k in $Spots.Keys) { Set-Tone $Spots[$k].File $script:ToneAssign } }
  Boot5; A-Shots $tag -Full:$Full; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
# Tone map values of a file already in place (after Set-Gp): Set-Tone m45_02_0000 'Enable AutoExposure=0'. $ToneAssign = applied by A-Run.
function Set-Tone([string]$file, [string[]]$assign) { $f = "$DP\$file.gparam.dcx"; $env:GP_GROUP = 'Tone Map'; try { & $GSet5 $f "$f.tmp" @assign | Select-Object -Last 1; Move-Item "$f.tmp" $f -Force } finally { $env:GP_GROUP = $null } }
$ToneAssign = $null
# Fixed-exposure opaque fog: the hall is only 30 m deep, so it gets a far higher density than the open spots.
function OpaqueF([string[]]$more) { { param($s) @($Base6, "FixedDensity=$(if ($s.File -eq 'm38_10_0000') { '0.3' } else { '0.05' })", 'FogEndDepth=2000') + $more }.GetNewClosure() }
function GreyF([double]$w) { OpaqueF @('SkyColor.x=0.5', 'SkyColor.y=0.5', 'SkyColor.z=0.5', "SkyColor.w=$(N $w)", 'DirectColor.w=0', 'OppositeColor.w=0') }
# --- Part B: the recipe on every porter-made fog file of the six slots; shots at eight places.
# Test map 3 of round 5 plus Wolnir's landing point put at the as-built map start: map warp -> hall, Old Demon King -> lake, Wolnir -> Catacombs start.
function B-MapOn { Copy-Item "$W6\m38_10_test6.msb.dcx" $Msb38 -Force; "test map 6 installed" }
$NotPorterFog = 'm38_10_0100', 'm38_10_0600', 'm45_02_0100'   # no DS3 fog row behind them (end depth 2000 or 0)
function B-Set([string]$mode, [double]$m = 1, [double]$w = 0.2) { Reset-Gp; $n = 0
  foreach ($f in (Gp6-Files | ForEach-Object { $_.Replace('.gparam.dcx', '') })) { if ($NotPorterFog -contains $f) { continue }
    $a = switch ($mode) { 'recipe' { @("FixedDensity=@HeightFogDensity Scale*$(N $m)", 'HeightFogDensity Scale=0', "SkyColor.w=$(N $w)", 'DirectColor.w=0', 'OppositeColor.w=0') } 'nofog' { @('HeightFogDensity Scale=0') } default { $null } }
    if ($a) { $null = Set-Gp $f $a; $n++ }; if ($script:ToneAssign) { $null = Set-Tone $f $script:ToneAssign } }
  "$mode (m $m, W $w): $n fog files changed, tone: $($script:ToneAssign -join ' ')" }
function Cat-Warp { F1; Start-Sleep 1; Click 769 509 300; Start-Sleep 20 }
$BMaps = [ordered]@{ fl = 1; hw = 2; us = 3; pw = 4; ir = 9 }
function B-Shots([string]$tag) { $pre = "g6-$tag"
  NoClip off | Out-Null; Warp-Map 8 40; "hall: noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) $(Get-Pos)"; $null = Sweep "$pre-hall"
  $mk = Mark; Odk-Warp; Start-Sleep 8; "lake: $(Since $mk 'bosses' | Select-Object -First 1) alive=$(Alive) $(Get-Pos)"; $null = Sweep "$pre-lake"
  $mk = Mark; Cat-Warp; "cat: $(Since $mk 'bosses' | Select-Object -First 1) alive=$(Alive) $(Get-Pos)"; $null = Sweep "$pre-cat"
  foreach ($k in $BMaps.Keys) { NoClip off | Out-Null; Warp-Map $BMaps[$k] 45; $p0 = Pos; "$k`: alive=$(Alive) noclip=$(NoClip-State) pos $($p0 -join ' ')"
    if ($p0) { Lift6 ($p0[1] + 30); $null = Sweep "$pre-${k}u"; Land6 ($p0[1] + 1.5) }; $null = Sweep "$pre-${k}g" }
  "$pre shots done alive=$(Alive)" }
function B-Run([string]$tag, [string]$mode, [double]$m = 1, [double]$w = 0.2) { $t0 = Get-Date; "=== $tag $mode $(Get-Date -Format HH:mm:ss)"; Stop-ER; B-Set $mode $m $w; B-MapOn; Boot5; B-Shots $tag; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
$inv = [Globalization.CultureInfo]::InvariantCulture
function N([double]$v) { $v.ToString('0.#######', $inv) }
$Base6 = 'HeightFogDensity Scale=0'
function Dens([double]$m) { { param($s) @($Base6, "FixedDensity=$(N ($s.K * $m))", 'SkyColor.w=1') }.GetNewClosure() }
function Opaque([string[]]$more) { { param($s) @($Base6, 'FixedDensity=0.05', 'FogEndDepth=2000') + $more }.GetNewClosure() }
function Grey([double]$w, [double[]]$rgb = @(0.5, 0.5, 0.5)) { Opaque @("SkyColor.x=$(N $rgb[0])", "SkyColor.y=$(N $rgb[1])", "SkyColor.z=$(N $rgb[2])", "SkyColor.w=$(N $w)", 'DirectColor.w=0', 'OppositeColor.w=0') }
function Batch([string]$name, [scriptblock]$body) { $log = "$W6\run-$name.log"; "batch $name start $(Get-Date -Format HH:mm:ss)" | Set-Content $log; & $body *>&1 | ForEach-Object { "$_" | Add-Content $log }; "batch $name END $(Get-Date -Format HH:mm:ss)" | Add-Content $log }
