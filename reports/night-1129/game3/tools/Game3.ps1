# Game3.ps1 (dot-source): 2026-11-29 game test round 3, High Wall far haze A/B. Backup = night-1129\backup3.
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game2.ps1"
$Bk = "$N29\backup3"; $G1 = "$root\Work\reports\night-1129\game3"; $G3 = $G1; $V3 = "$N29\game3"
$DP = "$root\Mods\ER\param\drawparam"; $GpFiles = 'm45_01_0000.gparam.dcx', 'm45_01_0200.gparam.dcx'
$GSet = "$N29\GparamSet\bin\Release\net8.0\GparamSet.exe"; $GFog = "$N29\GparamFog\bin\Release\net8.0\GparamFog.exe"
$env:PATH = "D:\The Dark sign\ELDEN RING\Game;$env:PATH"
function Backup3 { New-Item -ItemType Directory -Force $Bk | Out-Null
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst) + ($GpFiles | ForEach-Object { "$DP\$_" })
  foreach ($f in $files) { $d = Join-Path $Bk (Split-Path $f -Leaf); if (-not (Test-Path $d)) { Copy-Item $f $d } }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt"; Get-Content "$Bk\hashes.txt" }
# Variant: writes both gparam files from the backup with the given assignments ('' = as built).
function Set-Variant([string[]]$assign) { foreach ($f in $GpFiles) { if ($assign) { & $GSet "$Bk\$f" "$DP\$f" @assign | Select-Object -Last 1 } else { Copy-Item "$Bk\$f" "$DP\$f" -Force; "$f as built" } }
  & $GFog "$DP\$($GpFiles[0])" "$DP\$($GpFiles[1])" | Select-String 'FarDepth|FogEndDepth|EnableAnalytical|HeightFogDensity' | ForEach-Object { $_.Line.Trim() } }
function Restore-Gp { foreach ($f in $GpFiles) { Copy-Item "$Bk\$f" "$DP\$f" -Force; "{0} {1}" -f $f, $(if ((Get-FileHash "$DP\$f").Hash -eq (Get-FileHash "$Bk\$f").Hash) { 'hash OK' } else { 'HASH MISMATCH' }) } }
function Save-Back { Copy-Item "$Bk\ER0000.dksign", "$Bk\ER0000.dksign.bak" $sv -Force }
# Lift to an exact height above y0 (closed loop on position readings; no-clip must be on).
function Lift-To([double]$ty) { $c = Pos; for ($k = 0; $k -lt 8; $k++) { if (-not $c) { return "lift: no reading" }; $dy = $ty - $c[1]; if ([Math]::Abs($dy) -le 0.7) { break }
    [void](Fl-Focus); $ms = [int][Math]::Min(4000, [Math]::Max(40, [Math]::Abs($dy) / 15 * 1000)); if ($dy -gt 0) { Fl-Hold PgUp $ms } else { Fl-Hold PgDn $ms }; Start-Sleep -Milliseconds 400; $c = Pos }; "lift: at $($c -join ' ')" }
# One variant run: fresh save, start, warp to High Wall, 4 ground shots, 30 m up, 4 shots.
function Run-Variant([string]$tag, [string[]]$assign) {
  Stop-ER; Save-Back; Set-Variant $assign; $t0 = Get-Date
  Boot29; NoClip off | Out-Null; Warp-Map 2 45; "after warp noclip=$(NoClip-State) god=$(God-State) alive=$(Alive)"
  $p0 = Pos; "ground pos $($p0 -join ' ')"; Start-Sleep 2
  Sweep "g3-$tag-gnd"
  NoClip on | Out-Null; [void](Fl-Focus); Fl-Hold PgUp 1900; Start-Sleep 1; Lift-To ($p0[1] + 30)
  Start-Sleep 2; Sweep "g3-$tag-up"; [void](Fl-Focus); Fl-Turn 0 400; Start-Sleep 1; Sweep "g3-$tag-dn"; Fl-Turn 0 -400; "end $(Get-Pos)"
  "run $tag done in $([int]((Get-Date) - $t0).TotalSeconds) s alive=$(Alive)"
}
function Jpg3([string[]]$names) { Jpg $names 'shots' }
function End3 { Stop-ER; Release-All; Restore-Gp; Restore-1128 | Select-Object -Last 4; F7-Off; "eldenring=$([bool](Get-Process eldenring -EA SilentlyContinue)) launcher=$([bool](Get-Process TheDarkSignLauncher -EA SilentlyContinue))" }

