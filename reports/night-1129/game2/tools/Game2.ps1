# Game2.ps1 (dot-source): 2026-11-29 game test round 2. Night1129 helpers; backup = night-1129\backup2; shots -> reports\night-1129\game2.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Night1129.ps1"
$Bk = "$N29\backup2"; $G1 = "$root\Work\reports\night-1129\game2"; $G2 = $G1
$PF = "$root\Mods\ER\darksign_people_flags.txt"; $GL = "$root\Saves\Default\ER\dksign_testmenu.log"
$Chr = "$N29\ChrProbe\bin\Release\net8.0\ChrProbe.exe"
# The DLL's people-flag watch reads Mods\ER\darksign_people_flags.txt at start: swap in a short list to log other flags.
function Watch-On([string[]]$lines) { if (-not (Test-Path "$Bk\darksign_people_flags.txt")) { Copy-Item $PF "$Bk\darksign_people_flags.txt" }
  Set-Content $PF (@("# round 2 probe list (temporary; original in night-1129\backup2)") + $lines) -Encoding ascii; "watch list: $($lines.Count) flags" }
function Watch-Off { if (Test-Path "$Bk\darksign_people_flags.txt") { Copy-Item "$Bk\darksign_people_flags.txt" $PF -Force
    "people flags restored: " + ((Get-FileHash $PF).Hash -eq (Get-FileHash "$Bk\darksign_people_flags.txt").Hash) } }
function Probe([uint32[]]$ids) { & $Chr @ids | ForEach-Object { $_.Substring(0, [Math]::Min(330, $_.Length)) } }
function Mark { (Get-Content $GL).Count }
function Since([int]$n, [string]$pat = '.') { Get-Content $GL | Select-Object -Skip $n | Where-Object { $_ -match $pat } | ForEach-Object { $_.Substring(0, [Math]::Min(170, $_.Length)) } }
function Open-RunTab { F1; Click 700 250 }
function Shots([string]$tag, [int]$n, [int]$ms) { for ($k = 1; $k -le $n; $k++) { $null = Shot "$tag-$k"; Start-Sleep -Milliseconds $ms } }
function End2 { Restore-1128; Release-All; Watch-Off; F7-Off; "eldenring=$([bool](Get-Process eldenring -EA SilentlyContinue)) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }
$WatchersFlags = @(
 "1030297069`tDS3 13300800 Watchers defeated", "1030297532`tDS3 13300801 first encounter seen", "1030297585`tDS3 13304810 intro done (adds may rise)",
 "1030297531`tDS3 13305805 player went through the fog", "1030297586`tDS3 13305801", "1030297588`tDS3 13305802 phase 2 started", "1030297590`tDS3 13305806",
 "1030297591`tDS3 13300802", "1039292407`tF1 boss warp request", "1039290407`tF1 boss warp done (1039290407)", "1039290100`tDS3 run active", "1039290101`tarrive event done",
 "1039295019`tmusic switch Watchers", "1039295072`tmusic playing Watchers")
