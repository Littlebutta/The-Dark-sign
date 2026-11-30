# Fog7.ps1 (dot-source): 2026-11-30 fog round 7 steps 1-2 on the rebuilt content (Game7.ps1's variants, fresh backup, test map
# rebuilt from the installed map so no 1.0.753 file is ever put back). Backup = night-1129\backupF7. Shots are g7-<tag>-... in reports\boot.
# Order: F7-Prep (backup + test map), then per variant F7-Boot <v> and B7-Shots <tag> (two foreground calls), End6 at the end.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game7.ps1"
$Bk = "$N29\backupF7"
$Extras['D'] = @('DirLight StartDist=0')   # the third per-field variant (VolumeWidth = V, SkyLight StartDist = S)
# Test map 6 of round 6, made again from the installed map: map warp -> hall under Smouldering Lake, Old Demon King warp -> lake,
# Wolnir's landing at the as-built map start (c0000_9990's as-built place).
$TestMap = "$W7\m38_10_testF7.msb.dcx"
function F7-Prep { if (Test-Path "$Bk\hashes.txt") { "backup exists: $Bk - not overwritten" } else { Backup6 }
  $env:PATH += ';D:\The Dark sign\ELDEN RING\Game'
  $l = & "$N29\MsbDump\bin\Release\net8.0\MsbDump.exe" er "$Bk\m38_10_00_00.msb.dcx" '^c0000_9990$' | Select-Object -First 1
  if ("$l" -notmatch 'Position=<([-\d.]+), ([-\d.]+), ([-\d.]+)>') { return "no c0000_9990 in the built map" }
  $start = "$($Matches[1]),$($Matches[2]),$($Matches[3])"
  # Round 6 also sank 25 enemies near the hall 5000 m (game7\sink-F7.txt, read from the 1.0.753 test map against its as-built map).
  & "$N29\MsbDump\bin\Release\net8.0\MsbDump.exe" er "$Bk\m38_10_00_00.msb.dcx" '^c[1-9]' > "$W7\built-enemies.raw"
  $sink = [string[]](python "$W7\SinkArgs.py" "$W7\built-enemies.raw" "$W7\sink-F7.txt")
  & "$N29\MsbPlace\bin\Release\net8.0\MsbPlace.exe" "$Bk\m38_10_00_00.msb.dcx" $TestMap 'c0000_9990=262,-346.4,-783' 'c0000_9970=242,-329.5,-764' "c0000_9971=$start" @sink | Select-Object -Last 2
  "sunk $($sink.Count) of $((Get-Content "$W7\sink-F7.txt").Count) enemies" }
function B-MapOn { Copy-Item $TestMap $Msb38 -Force; "test map F7 installed" }
function F7-Boot([string]$variant, [double]$M = 1.5, [double]$W = 0.15, [string[]]$Extra) { "=== boot $variant $(Get-Date -Format HH:mm:ss)"; Stop-ER; B7-Set $variant $M $W $Extra; B-MapOn; F7-On; Boot5 | Select-Object -Last 3 }
