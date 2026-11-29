# EG2.ps1 (dot-source): 2026-11-29 enemy glitch round 2 (map-placed enemies). EG.ps1 helpers; backup = enemy-glitch-1129\backup2.
# Test files (msb2\): built maps with the map-warp landing point c0000_9990 moved next to map-placed enemies (MsbPlace), and a
# darksign_maps.tsv with Archdragon Peak as row 9 (Ctrl+Shift+9). Everything is restored and hash-checked by End2.
. "D:\The Dark sign\TheDarkSign\Work\scratch\enemy-glitch-1129\EG.ps1"
$Bk = "$EGDir\backup2"; $Rp = "$root\Work\reports\enemy-glitch-1129\round2"; $T2 = "$EGDir\msb2"
$Chr = "$root\Work\scratch\night-1129\ChrProbe\bin\Release\net8.0\ChrProbe.exe"
$MS = "$root\Mods\ER\map\MapStudio"; $Maps = "$root\Mods\ER\darksign_maps.tsv"
$TestFiles = @("$MS\m38_14_00_00.msb.dcx", "$MS\m19_70_00_00.msb.dcx", "$MS\m45_01_00_00.msb.dcx", $Maps)
function Backup2 { New-Item -ItemType Directory -Force $Bk, $Rp | Out-Null
  if (Test-Path "$Bk\hashes.txt") { return "backup2 exists" }
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst) + $TestFiles
  Copy-Item "$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst $Bk -Force
  New-Item -ItemType Directory -Force "$Bk\mod" | Out-Null; foreach ($f in $TestFiles) { Copy-Item $f "$Bk\mod\" -Force }
  if (Test-Path "$env:APPDATA\EldenRing\GraphicsConfig.xml") { New-Item -ItemType Directory -Force "$Bk\appdata" | Out-Null; Copy-Item "$env:APPDATA\EldenRing\GraphicsConfig.xml" "$Bk\appdata\" -Force }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt" -Encoding utf8
  "backup2: $((Get-Content "$Bk\hashes.txt").Count) files hashed" }
function Install2 { foreach ($f in $TestFiles) { Copy-Item "$T2\$(Split-Path $f -Leaf)" $f -Force }; "test files installed" }
function Uninstall2 { foreach ($f in $TestFiles) { Copy-Item "$Bk\mod\$(Split-Path $f -Leaf)" $f -Force }; "as-built files back" }
function Probe([uint32[]]$ids) { & $Chr @ids | ForEach-Object { $_.Substring(0, [Math]::Min(330, $_.Length)) } }
function End2 { Stop-ER; Release-All; Uninstall2
  Copy-Item "$Bk\ER0000.dksign", "$Bk\ER0000.dksign.bak" $sv -Force; Copy-Item "$Bk\GraphicsConfig.xml" $gfxDst -Force
  if (Test-Path "$Bk\appdata\GraphicsConfig.xml") { Copy-Item "$Bk\appdata\GraphicsConfig.xml" "$env:APPDATA\EldenRing\GraphicsConfig.xml" -Force }
  F7-Off; $bad = 0; foreach ($l in Get-Content "$Bk\hashes.txt") { $h = $l.Substring(0, 64); $p = $l.Substring(66); if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $h) { $bad++; "HASH MISMATCH $p" } }
  "verify: $((Get-Content "$Bk\hashes.txt").Count) files, $bad mismatches; eldenring=$(Alive)" }
# Look-At tag ids: at a landing point. Probe, shots straight/left/right, walk in 2 steps (shot + probe each), then attack tries.
function Look-At([string]$tag, [uint32[]]$ids) {
  "--- $tag $(Get-Date -Format HH:mm:ss) alive=$(Alive) noclip=$(NoClip-State) god=$(God-State) $(Get-Pos)"
  $null = Shot "$tag-a0"; Probe $ids
  [void](Fl-Focus); Fl-Turn -500; Start-Sleep 1; $null = Shot "$tag-a1"; Fl-Turn 1000; Start-Sleep 1; $null = Shot "$tag-a2"; Fl-Turn -500; Start-Sleep 1
  [void](Fl-Focus); Fl-Hold W 1500; Start-Sleep 1; $null = Shot "$tag-w1"; Probe $ids
  & $I -Steal -Keys "Q" | Out-Null; Start-Sleep 1; $null = Shot "$tag-lock"
  [void](Fl-Focus); Fl-Hold W 1200; Start-Sleep 1; $null = Shot "$tag-w2"
  & "$S\ER-Burst.ps1" -Name "$tag-lc" -Action LClick -Count 3 -Every 1200 | Out-Null
  & "$S\ER-Burst.ps1" -Name "$tag-hit" -Action StrongAttack -Count 3 -Every 1500 | Out-Null; Start-Sleep 1; $null = Shot "$tag-after"; Probe $ids
  Get-ChildItem "$Boot\moves" -Filter "$tag-*.png" -EA SilentlyContinue | ForEach-Object { Copy-Item $_.FullName "$Boot\$($_.Name)" -Force }
  "--- $tag done alive=$(Alive)" }
