# Run4.ps1: round 4 game part. Output -> run4.log
. "D:\The Dark sign\TheDarkSign\Work\scratch\enemy-glitch-1129\EG4.ps1"
$t0 = Get-Date; "=== run4 start $(Get-Date -Format HH:mm:ss)"
Backup4; F7-On; Install4; $mk0 = Mark
$b = BootEG; "boot: $b"
if (-not (Alive)) { "game not running; ending"; End4; return }
NoClip off
Warp-Map 4 45
# 6 chapel Corvians (row 71400005, 5404 removed), then 3 nearby Corvians on rows without 5404 (71400000/71400001)
Look-At 'pw4' @(19700432, 19700433, 19700420, 19700414, 19700421, 19700417, 19700491, 19700441, 19700467)
Start-Sleep 3; $null = Shot "pw4-end1"; Start-Sleep 3; $null = Shot "pw4-end2"; Probe @(19700432, 19700433, 19700420, 19700414, 19700421, 19700417)
"warp/death lines:"; Since $mk0 'warp|died|dead|death|crash|error|fail' | Select-Object -Last 25
Copy-Item $GL "$Rp\dksign_testmenu.log" -Force
End4
"=== run4 end $(Get-Date -Format HH:mm:ss) ($([int]((Get-Date) - $t0).TotalMinutes) min)"
