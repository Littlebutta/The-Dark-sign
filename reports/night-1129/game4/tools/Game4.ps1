# Game4.ps1 (dot-source): 2026-11-29 game test round 4, far-haze rule on every map it touches. Backup = night-1129\backup4.
# Values from HazeTable (reports\night-1129\game4\haze-table.tsv): files of a slot whose FogEndDepth equals the old reach.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game3.ps1"
$Bk = "$N29\backup4"; $G1 = "$root\Work\reports\night-1129\game4"; $G4 = $G1
$Maps4 = [ordered]@{
  hw = @{ N = 2; Name = 'High Wall of Lothric'; Reach = 140; End = 390.6; Half = 265.3; Lift = 30; Files = 'm45_01_0000', 'm45_01_0200', 's45_01_0000', 's45_01_0020', 's45_01_0030', 's45_01_0040', 's45_01_9000' }
  us = @{ N = 3; Name = 'Undead Settlement'; Reach = 65; End = 451.4; Half = 258.2; Lift = 30; Files = 'm45_02_0000', 's45_02_0000', 's45_02_0010' }
  cd = @{ N = 7; Name = 'Cathedral of the Deep'; Reach = 40; End = 120.7; Half = 80.4; Lift = 30; Files = 'm45_05_0000', 's45_05_0000', 's45_05_0001', 's45_05_0050', 's45_05_0051' }
}
$GpFiles = $Maps4.Values | ForEach-Object { $_.Files } | ForEach-Object { "$_.gparam.dcx" }
function Backup4 { New-Item -ItemType Directory -Force $Bk | Out-Null
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst) + ($GpFiles | ForEach-Object { "$DP\$_" })
  foreach ($f in $files) { $d = Join-Path $Bk (Split-Path $f -Leaf); if (-not (Test-Path $d)) { Copy-Item $f $d } }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt"; "backed up $($files.Count) files"; Get-Content "$Bk\hashes.txt" | ForEach-Object { $_.Substring(0, 12) + ' ' + (Split-Path ($_.Substring(66)) -Leaf) } }
# Mode: before (as built) | after (End) | half (Half). Optional -Only map keys keeps the other maps as built.
function Set-Mode([string]$mode, [string[]]$Only) { foreach ($key in $Maps4.Keys) { $m = $Maps4[$key]; $use = if ($Only -and $Only -notcontains $key) { 'before' } else { $mode }
    $v = switch ($use) { 'after' { $m.End } 'half' { $m.Half } default { $null } }
    foreach ($f in $m.Files) { $f = "$f.gparam.dcx"; if ($null -eq $v) { Copy-Item "$Bk\$f" "$DP\$f" -Force } else { & $GSet "$Bk\$f" "$DP\$f" "FogEndDepth=$v" | Out-Null } }
    $got = (& $GFog "$DP\$($m.Files[0]).gparam.dcx" | Select-String 'FogEndDepth').Line.Trim(); "$key ${use}: $($m.Files.Count) files, $got" } }
function Boot4([string]$mode, [string[]]$Only) { Stop-ER; Save-Back; Set-Mode $mode $Only; Boot29 }
# One map's shots: arrival ground sweep (level, pitched up), then lifted (level, pitched down), then back down.
function Map4([string]$tag, [string]$key, [double]$Lift = -1) { $m = $Maps4[$key]; if ($Lift -lt 0) { $Lift = $m.Lift }; $pre = "g4-$tag-$key"
  NoClip off | Out-Null; Warp-Map $m.N 45; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive)"
  $p0 = Pos; "ground pos $($p0 -join ' ')"; Start-Sleep 2
  Sweep "$pre-gnd"; [void](Fl-Focus); Fl-Turn 0 -400; Start-Sleep 1; Sweep "$pre-gup"; Fl-Turn 0 400
  NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp ([int]($Lift / 15 * 950)); Start-Sleep 1; Lift-To ($p0[1] + $Lift)
  Start-Sleep 2; Sweep "$pre-up"; [void](Fl-Focus); Fl-Turn 0 400; Start-Sleep 1; Sweep "$pre-dn"; Fl-Turn 0 -400
  Lift-To ($p0[1] + 1.5); NoClip off | Out-Null; Start-Sleep 3; "$pre done alive=$(Alive) end $(Get-Pos)" }
function Run4([string]$tag, [string]$mode, [string[]]$Keys = @('hw', 'us', 'cd'), [string[]]$Only) { $t0 = Get-Date; "=== $tag ($mode) $(Get-Date -Format HH:mm:ss)"; Boot4 $mode $Only
  foreach ($key in $Keys) { Map4 $tag $key }; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
function Mini4([string]$out, [string[]]$names, [int]$cols = 4, [int]$w = 400) { Mini $out $names $cols $w }
function End4 { Stop-ER; Release-All; Restore-Gp; Restore-1128 | Select-Object -Last 4; F7-Off; "eldenring=$([bool](Get-Process eldenring -EA SilentlyContinue)) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }
# Cathedral: the warp lands indoors (Deacons' arena). Fixed open-loop route to an outside viewpoint: up through the roof,
# turn 72 deg left (square to the nave), fly 45 s (about 165 m), then 4 level + 4 pitched-down shots. Position readings wrap out there.
function Cd4([string]$tag) { $pre = "g4-$tag-cd"; NoClip off | Out-Null; Warp-Map 7 45; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) $(Get-Pos)"; Start-Sleep 2
  Sweep "$pre-gnd"; NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 3700; Start-Sleep 1; Fl-Hold PgUp 2600; Start-Sleep 1
  Fl-Turn -1643; Start-Sleep 1; foreach ($k in 1..3) { [void](Fl-Focus); Fl-Hold W 15000; Start-Sleep -Milliseconds 300 }
  Start-Sleep 2; Sweep "$pre-out"; [void](Fl-Focus); Fl-Turn 0 400; Start-Sleep 1; Sweep "$pre-odn"; Fl-Turn 0 -400; "$pre done alive=$(Alive) noclip=$(NoClip-State)" }
function Run4b([string]$tag, [string]$mode, [string[]]$Only) { $t0 = Get-Date; "=== $tag ($mode) $(Get-Date -Format HH:mm:ss)"; Boot4 $mode $Only
  Map4 $tag hw; Map4 $tag us; Cd4 $tag; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
# High Wall, air shots first: the hollow by the bonfire reaches the player during the ground shots and turns the camera,
# so the earlier runs' air views were framed differently. Order here: lift, 4 level + 4 pitched-down shots, land, 4 ground shots.
function Hw4([string]$tag) { $pre = "g4-$tag-hw"; NoClip off | Out-Null; Warp-Map 2 45; $p0 = Pos; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) pos $($p0 -join ' ')"
  NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 1900; Start-Sleep 1; Lift-To ($p0[1] + 30)
  Start-Sleep 2; Sweep "$pre-up"; [void](Fl-Focus); Fl-Turn 0 400; Start-Sleep 1; Sweep "$pre-dn"; Fl-Turn 0 -400
  Lift-To ($p0[1] + 1.5); NoClip off | Out-Null; Start-Sleep 2; Sweep "$pre-gnd"; "$pre done alive=$(Alive)" }
function BootTry([string]$mode, [string[]]$Only) { foreach ($try in 1..3) { $r = Boot4 $mode $Only; $r | Select-Object -Last 1; if ((Alive) -and "$r" -notmatch 'STOP') { return }; "boot try $try failed: $(Crash-Info (Get-Date).AddMinutes(-4))" } }
function RunHw([string]$tag, [string]$mode) { $t0 = Get-Date; "=== $tag ($mode) $(Get-Date -Format HH:mm:ss)"; BootTry $mode; Hw4 $tag; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
# Undead Settlement, low viewpoint: fixed open-loop route from the start into the village at roof height
# (10 m up, quarter turn right, fly 30 s = about 110 m), then 4 level + 4 pitched-down shots.
function UsLow([string]$tag) { $pre = "g4-$tag-us"; NoClip off | Out-Null; Warp-Map 3 45; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive) $(Get-Pos)"
  NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 700; Start-Sleep 1; Fl-Turn 1800; Start-Sleep 1; foreach ($k in 1..2) { [void](Fl-Focus); Fl-Hold W 15000; Start-Sleep -Milliseconds 300 }
  Start-Sleep 2; Sweep "$pre-low"; [void](Fl-Focus); Fl-Turn 0 300; Start-Sleep 1; Sweep "$pre-ldn"; Fl-Turn 0 -300; "$pre low done alive=$(Alive)" }
function RunLow([string]$tag, [string]$mode, [switch]$Cd) { $t0 = Get-Date; "=== $tag ($mode) $(Get-Date -Format HH:mm:ss)"; BootTry $mode; UsLow $tag; if ($Cd) { Cd4 $tag }; "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)" }
# NoClip with retries: one press was lost when another window took the focus (run C2, first try).
function NoClip([string]$want) { foreach ($try in 1..3) { if ((NoClip-State) -eq $want) { break }; [void](Fl-Focus); Start-Sleep -Milliseconds 400; Fl-CS F7; Start-Sleep 2 }; "noclip=$(NoClip-State)" }
