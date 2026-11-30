# Light1.ps1 (dot-source): 2026-11-30 Part L, "Firelink too bright". Tone map variants on the Firelink slot (m45_00) with the
# High Wall (m45_01) and Cathedral of the Deep (m45_05) as controls, ray tracing as Devin plays (his GraphicsConfig, RT MAX).
# Backup = night-1129\backupL1 (saves, GraphicsConfig, every gparam of the three slots). Shots are l1-<tag>-... in reports\boot.
# One game start = two foreground calls: L1-Boot <variant>, then L1-Shots <variant>. End: L1-End (restore + hash check).
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game6.ps1"
$Bk = "$N29\backupL1"; $WL1 = "$N29\light1"; $G1 = "$root\Work\reports\night-1129\light1"; New-Item -ItemType Directory -Force $WL1 | Out-Null
$L1Slots = '45_00', '45_01', '45_05'
function L1-Files { Get-ChildItem $DP -Filter '*.gparam.dcx' | Where-Object { $_.Name -match ('^[ms](' + ($L1Slots -join '|') + ')_') } | ForEach-Object Name }
function L1-Backup { if (Test-Path "$Bk\hashes.txt") { return "backup exists: $Bk ($((Get-Content "$Bk\hashes.txt").Count) files) - not overwritten" }
  New-Item -ItemType Directory -Force $Bk | Out-Null
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst) + (L1-Files | ForEach-Object { "$DP\$_" })
  foreach ($f in $files) { Copy-Item $f (Join-Path $Bk (Split-Path $f -Leaf)) }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt"
  $rt = [regex]::Match([Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($gfxDst)), '<RaytracingQuality>(\w+)<').Groups[1].Value
  "backed up $($files.Count) files to $Bk; GraphicsConfig ray tracing = $rt" }
function L1-Verify { $bad = 0; $ls = Get-Content "$Bk\hashes.txt"; foreach ($l in $ls) { $h = $l.Substring(0, 64); $p = $l.Substring(66); if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $h) { $bad++; "HASH MISMATCH $p" } }; "verify: $($ls.Count) files, $bad mismatches" }
# Devin's own graphics settings for every start (Boot29 of round 1 forced ray tracing off).
function Boot29 { $st = Start-Night -Gfx "$Bk\GraphicsConfig.xml"; Start-Sleep 3; if ((God-State) -eq 'off') { [void](Fl-Focus); Fl-CS F5; Start-Sleep 3 }; if ((NoClip-State) -eq 'on') { [void](Fl-Focus); Fl-CS F7; Start-Sleep 2 }; "$st god=$(God-State) noclip=$(NoClip-State)" }
# Variants: Tone Map assignments, plus LightSet ones (A4: the hemisphere "sky from above" ambient light, which DS3's m40_00 has at 0).
$L1Tone = @{ A0 = @(); A1 = @('Enable AutoExposure=0'); A2 = @('Enable AutoExposure=0', 'Exposure=3.15'); A3 = @('Enable AutoExposure=0', 'Exposure=2.6'); A4 = @('Enable AutoExposure=0', 'Exposure=3.15')
  A5 = @('Enable AutoExposure=0', 'Exposure=3.15', 'ColorV=1', 'ColorS=0.8') }   # A5 = A4 + DS3's grade (ColorV 1.0, ColorS 0.8)
$L1Light = @{ A4 = @('Hemi Color Up.w=0'); A5 = @('Hemi Color Up.w=0'); A6 = @('Hemi Color Up.w=0') }   # A6 = as built, only the hemisphere light off
function Set-Grp([string]$file, [string]$group, [string[]]$assign) { $f = "$DP\$file"; $env:GP_GROUP = $group; try { $r = & $GSet5 $f "$f.tmp" @assign 2>&1 | Select-Object -Last 1; if ($LASTEXITCODE -eq 0 -and (Test-Path "$f.tmp")) { Move-Item "$f.tmp" $f -Force; $r } else { Remove-Item "$f.tmp" -EA SilentlyContinue; "FAILED $file $group : $r" } } finally { $env:GP_GROUP = $null } }
function L1-Set([string]$v) { Reset-Gp; $n = 0
  foreach ($f in L1-Files) { if ($L1Tone[$v]) { Set-Grp $f 'Tone Map' $L1Tone[$v] | Where-Object { $_ -match '^FAILED' } }; if ($L1Light[$v]) { Set-Grp $f 'LightSet' $L1Light[$v] | Where-Object { $_ -match '^FAILED' } }; if ($L1Tone[$v] -or $L1Light[$v]) { $n++ } }
  "$v`: $n files changed; tone: $($L1Tone[$v] -join ' '); light: $($L1Light[$v] -join ' ')" }
function L1-Boot([string]$v) { "=== boot $v $(Get-Date -Format HH:mm:ss)"; Stop-ER; L1-Set $v; F7-On; Boot5 | Select-Object -Last 3 }
# Sweep with a settle wait per view, so auto exposure (A0, speed 0.25) has adapted before each shot.
function SweepL([string]$prefix, [int]$settle = 8) { for ($k = 1; $k -le 4; $k++) { Start-Sleep $settle; [void](Shot "$prefix-$k"); Fl-Turn 1800; Start-Sleep 1 } }
# Courtyard: no-clip flight from the bonfire along heading $L1OutHdg for $L1OutMs at 15 m/s, then land (set after the first look).
$L1OutHdg = $null; $L1OutMs = 0
function L1-Shots([string]$tag) { $pre = "l1-$tag"; if (-not (Alive)) { return "game not running" }
  NoClip off | Out-Null; Warp-Map 1 45; $p0 = Pos; "fl: alive=$(Alive) noclip=$(NoClip-State) god=$(God-State) pos $($p0 -join ' ')"; SweepL "$pre-fl"
  if ($null -ne $L1OutHdg -and $p0) { NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 200; Turn-To $L1OutHdg; [void](Fl-Focus); Fl-Hold Home $L1OutMs; Start-Sleep 1; NoClip off | Out-Null; Start-Sleep 4; "out: alive=$(Alive) $(Get-Pos)"; SweepL "$pre-out"
    NoClip off | Out-Null; Warp-Map 1 45 }
  $p0 = Pos; if ($p0) { Lift6 ($p0[1] + 45); "air: $(Get-Pos)"; SweepL "$pre-air" 6; Land6 ($p0[1] + 1.5) }
  Warp-Map 2 45; "hw: alive=$(Alive) noclip=$(NoClip-State) $(Get-Pos)"; SweepL "$pre-hw"
  Warp-Map 7 45; "cd: alive=$(Alive) noclip=$(NoClip-State) $(Get-Pos)"; SweepL "$pre-cd"
  "$pre shots done alive=$(Alive) $(Get-Date -Format HH:mm:ss)" }
function L1-End { Stop-ER; Release-All; Reset-Gp; Restore-1128 | Select-Object -Last 1; F7-Off; L1-Verify; "eldenring=$(Alive) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }
