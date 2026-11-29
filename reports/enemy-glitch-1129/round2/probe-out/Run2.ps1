# Run2.ps1: round 2 game part (map-placed enemies). Output -> run2.log
. "D:\The Dark sign\TheDarkSign\Work\scratch\enemy-glitch-1129\EG2.ps1"
$t0 = Get-Date; "=== run2 start $(Get-Date -Format HH:mm:ss)"
F7-On; Install2; $mk0 = Mark
$b = BootEG; "boot: $b"
if (-not (Alive)) { "game not running; ending"; End2; return }
NoClip off
Warp-Map 9 45; Look-At 'ap' @(38140263, 38140266, 38140267, 38140262, 38140261, 38140260, 38140269)
NoClip off
Warp-Map 4 45; Look-At 'pw' @(19700432, 19700433, 19700414, 19700420, 19700421, 19700417, 19700401)
NoClip off
Warp-Map 2 45; Look-At 'hw' @(45010651)
"warp/death lines:"; Since 0 'warp|died|dead|death|crash|error|fail' | Select-Object -Last 25
Copy-Item $GL "$Rp\dksign_testmenu.log" -Force
End2
"=== run2 end $(Get-Date -Format HH:mm:ss) ($([int]((Get-Date) - $t0).TotalMinutes) min)"
