# WRun.ps1 -Tag w2 [-NoWarp] [-Wait 30] [-Steps 14]: Abyss Watchers wake test. F1 boss warp (Fight button), waits for the intro-done flag,
# checks the boss stays put for -Wait s, then walks at the boss in ~2.3 m steps, probing boss state after each, until its animation
# field or position changes. Log: reports\night-1129\game2\watchers-<tag>.txt. Shots <tag>-*.png in reports\boot.
param([string]$Tag = 'w2', [switch]$NoWarp, [int]$Wait = 30, [int]$Steps = 14, [int]$IntroTimeout = 110, [switch]$Expand, [switch]$Fly, [int]$StepMs = 600)
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game2.ps1"
$out = "$G2\watchers-$Tag.txt"; $ids = 45040801, 45040802, 45040803; $boss = 34.3, -8.3, -12.7
function Say($t) { $t; Add-Content $out "$(Get-Date -Format T) $t" -Encoding utf8 }
function BossLine { (Probe 45040801 | Where-Object { $_ -match 'hp \d+/\d+\tpos -?\d' } | Select-Object -First 1) -replace '^\d+\tchr \w+\tvt \S+\t', '' -replace '\tfx .*', '' }
function Dist($p) { [Math]::Round([Math]::Sqrt([Math]::Pow($p[0] - $boss[0], 2) + [Math]::Pow($p[2] - $boss[2], 2)), 1) }
Set-Content $out "watchers $Tag $(Get-Date -Format s)"
$mk = Mark
if (-not $NoWarp) {
  Menu $true | Out-Null; Click 700 250; if ($Expand) { Click 495 419 900 }; Click 713 453 600
  if (-not (Since $mk 'bosses: warp to Abyss')) { Say "NO WARP LINE (menu row not where expected)"; $null = Shot "$Tag-menu"; return }
  Say "warp clicked"
  $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.Elapsed.TotalSeconds -lt $IntroTimeout -and -not (Since $mk 'flag 1030297585 off -> ON')) { Start-Sleep 2 }
  Say "intro-done flag after $([int]$sw.Elapsed.TotalSeconds) s: $([bool](Since $mk 'flag 1030297585 off -> ON'))"
  Start-Sleep 4
}
$null = Shot "$Tag-start"; $pp = Pos; Say "player $($pp -join ' ') dist $(Dist $pp) | boss $(BossLine)"
Start-Sleep $Wait; Sweep "$Tag-door"; $b0 = BossLine; Say "after $Wait s more: boss $b0"
if ($Fly) { NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 600; Start-Sleep 1; Say "no-clip on, lifted: boss $(BossLine)" }
# heading calibration (two short walks)
$p = Pos; [void](Fl-Focus); Fl-Hold W 400; $q = Pos; $h = [Math]::Atan2($q[0] - $p[0], $q[2] - $p[2])
[void](Fl-Focus); Fl-Turn 600; Start-Sleep -Milliseconds 300; Fl-Hold W 400; $r = Pos; $h2 = [Math]::Atan2($r[0] - $q[0], $r[2] - $q[2]); $cpr = 600 / (Wrap ($h2 - $h))
$cur = $r; $hc = $h2; Say "calibrated: player $($cur -join ' ') dist $(Dist $cur) | boss $(BossLine)"
for ($st = 1; $st -le $Steps; $st++) {
  $turn = Wrap ([Math]::Atan2($boss[0] - $cur[0], $boss[2] - $cur[2]) - $hc); [void](Fl-Focus); Fl-Turn ([int]($turn * $cpr)); Start-Sleep -Milliseconds 300
  Fl-Hold W $StepMs; $null = Shot "$Tag-step$st"; $n = Pos; if (-not $n) { Say "lost position"; break }
  if ([Math]::Sqrt([Math]::Pow($n[0] - $cur[0], 2) + [Math]::Pow($n[2] - $cur[2], 2)) -gt 0.8) { $hc = [Math]::Atan2($n[0] - $cur[0], $n[2] - $cur[2]) }
  $cur = $n; $b = BossLine; Say "step $st player $($cur -join ' ') dist $(Dist $cur) | boss $b"
  if ($b -notmatch 'anim a -1 ' -or ($b -replace 'anim.*', '') -ne ($b0 -replace 'anim.*', '')) { Say "BOSS ACTIVE at step $st"; break }
  if ((Dist $cur) -lt 3) { Say "within 3 m, boss still idle"; break }
}
if ($Fly) { $bl = BossLine; if ($bl -match "anim a -1 ") { [void](Fl-Focus); Fl-Hold PgDn 900; NoClip off | Out-Null; Start-Sleep 4; $pl = Pos; Say "landed: player $($pl -join " ") dist $(Dist $pl) | boss $(BossLine)"; Start-Sleep 8; Say "8 s after landing: boss $(BossLine)" } }
Start-Sleep 3; $null = Shot "$Tag-end"; Say "end: boss $(BossLine)"
Since $mk 'people:|bosses|ds3 run' | ForEach-Object { Add-Content $out "LOG $_" }




