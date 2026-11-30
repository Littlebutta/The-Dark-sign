# Light6f.ps1 (dot-source): 2026-11-30 slot 6f. "Original | improved | DS3" per spot. Improved = A1 (auto exposure off at exposure 3.9)
# on EVERY ported slot's draw param file (111 files, working copies in light6f\A1, the as-built ones in light6f\orig).
# Two game starts: L6-Boot orig + L6-ShotsA/L6-ShotsB orig, then L6-Boot A1 + the same shots. End: L6-End (restore + hash check).
# Ray tracing MAX (Devin's GraphicsConfig). Shots: l6-<tag>-<spot>-<k> in reports\boot.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game6.ps1"
$Bk = "$N29\backupL6"; $W6f = "$N29\light6f"; $MsbFl = "$root\Mods\ER\map\mapstudio\m45_00_00_00.msb.dcx"
function L6-Backup { if (Test-Path "$Bk\hashes.txt") { return "backup exists: $Bk - not overwritten" }
  New-Item -ItemType Directory -Force $Bk | Out-Null; $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst, $MsbFl)
  foreach ($f in $files) { Copy-Item $f (Join-Path $Bk (Split-Path $f -Leaf)) }
  $gp = Get-ChildItem "$DP\*.gparam.dcx"; $all = @($files) + $gp.FullName
  $all | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt"
  # the installed draw params must be the as-built copies in light6f\orig (taken from 1.0.851)
  $diff = 0; foreach ($l in Get-Content "$W6f\orig\hashes.txt") { if ((Get-FileHash "$DP\$($l.Substring(66))").Hash -ne $l.Substring(0, 64)) { $diff++ } }
  # courtyard viewpoint: a copy of the installed Firelink map with the map-warp landing point at a character spot outside the shrine
  $env:PATH += ';D:\The Dark sign\ELDEN RING\Game'; $null = & "$N29\MsbPlace\bin\Release\net8.0\MsbPlace.exe" "$Bk\m45_00_00_00.msb.dcx" "$W6f\msb-yard.msb.dcx" 'c0000_9990=203.6731,-62.262,589.4502,-103.6'
  "backed up $($all.Count) files; installed draw params differing from light6f\orig: $diff; courtyard map: $(Test-Path "$W6f\msb-yard.msb.dcx")" }
function L6-Verify { $bad = 0; $ls = Get-Content "$Bk\hashes.txt"; foreach ($l in $ls) { $h = $l.Substring(0, 64); $p = $l.Substring(66); if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $h) { $bad++; "HASH MISMATCH $p" } }; "verify: $($ls.Count) files, $bad mismatches" }
function Boot29 { $st = Start-Night -Gfx "$Bk\GraphicsConfig.xml"; Start-Sleep 3; if ((God-State) -eq 'off') { [void](Fl-Focus); Fl-CS F5; Start-Sleep 3 }; if ((NoClip-State) -eq 'on') { [void](Fl-Focus); Fl-CS F7; Start-Sleep 2 }; "$st god=$(God-State) noclip=$(NoClip-State)" }
function L6-Set([string]$v) { $src = if ($v -eq 'A1') { "$W6f\A1" } else { "$W6f\orig" }; Copy-Item "$src\*.gparam.dcx" $DP -Force; "draw params: $v ($((Get-ChildItem "$src\*.gparam.dcx").Count) files)" }
function Msb-Put([string]$which) { $src = if ($which -eq 'built') { "$Bk\m45_00_00_00.msb.dcx" } else { "$W6f\msb-$which.msb.dcx" }; Copy-Item $src $MsbFl -Force }
function L6-Boot([string]$v) { "=== boot $v $(Get-Date -Format HH:mm:ss)"; Stop-ER; Msb-Put built; L6-Set $v; F7-On; Boot5 | Select-Object -Last 3 }
function SweepL([string]$prefix, [int]$settle = 8) { for ($k = 1; $k -le 4; $k++) { Start-Sleep $settle; [void](Shot "$prefix-$k"); Fl-Turn 1800; Start-Sleep 1 } }
function ClickH([int]$x, [int]$y, [int]$wait = 800) { & $I -Steal -Delay 60 -Hold 110 -Keys "$(At $x $y),LClick,Wait$wait" | Out-Null }
# Part A: Firelink bonfire, courtyard, High Wall, Cathedral of the Deep (about 6 min).
function L6-ShotsA([string]$tag) { $pre = "l6-$tag"; if (-not (Alive)) { return "game not running" }
  NoClip off | Out-Null; Warp-Map 1 45; "fl: alive=$(Alive) god=$(God-State)"; SweepL "$pre-fl"
  Msb-Put yard; Warp-Map 1 45; "yard: alive=$(Alive)"; SweepL "$pre-yard"; Msb-Put built
  Warp-Map 2 45; "hw: alive=$(Alive)"; SweepL "$pre-hw"
  Warp-Map 7 45; "cd: alive=$(Alive)"; SweepL "$pre-cd"; "$pre A done alive=$(Alive) $(Get-Date -Format HH:mm:ss)" }
# Part B: Painted World start, Lothric Castle, then the Dreg Heap through the F1 run tab (rows past 9 have no hotkey; last, in case it hangs).
function L6-ShotsB([string]$tag) { $pre = "l6-$tag"; if (-not (Alive)) { return "game not running" }
  Warp-Map 4 45; "pw: alive=$(Alive)"; SweepL "$pre-pw"
  Warp-Map 5 45; "lc: alive=$(Alive)"; SweepL "$pre-lc"
  $mk = Mark; F1; Start-Sleep 1; ClickH 700 250; ClickH 495 559; & $I -Steal -Delay 60 -Keys "$(At 640 450),Wheel-10,Wait800" | Out-Null; [void](Shot "$pre-dh-menu"); ClickH 703 347 300
  $t0 = Get-Date; while (((Get-Date) - $t0).TotalSeconds -lt 75 -and -not (Since $mk 'warp|m11_70' | Select-Object -First 1)) { Start-Sleep 3 }; Start-Sleep 40
  "dh: alive=$(Alive) log: $((Since $mk 'warp|m11_70' | Select-Object -First 2) -join ' / ')"; SweepL "$pre-dh"; "$pre B done alive=$(Alive) $(Get-Date -Format HH:mm:ss)" }
function L6-End { Stop-ER; Release-All; L6-Set orig | Out-Null; Msb-Put built; Restore-1128 | Select-Object -Last 1; F7-Off; L6-Verify; "eldenring=$(Alive) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }
