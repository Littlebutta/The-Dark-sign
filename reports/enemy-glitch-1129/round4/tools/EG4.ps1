# EG4.ps1 (dot-source): 2026-11-29 enemy glitch round 4. Test: regulation copy with the resident SpEffect 700005404 removed from
# every c7140 NpcParam row (reg4\regulation-no5404.bin, RegSet), round-2 warp-spot maps (msb2\). backup4 + End4 restore and hash-check.
. "D:\The Dark sign\TheDarkSign\Work\scratch\enemy-glitch-1129\EG2.ps1"
$Bk = "$EGDir\backup4"; $Rp = "$root\Work\reports\enemy-glitch-1129\round4"; $Reg = "$root\Mods\ER\regulation.bin"
function Backup4 { New-Item -ItemType Directory -Force $Bk, $Rp, "$Bk\mod" | Out-Null
  if (Test-Path "$Bk\hashes.txt") { return "backup4 exists" }
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst, $Reg) + $TestFiles
  Copy-Item "$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst $Bk -Force
  foreach ($f in $TestFiles + $Reg) { Copy-Item $f "$Bk\mod\" -Force }
  if (Test-Path "$env:APPDATA\EldenRing\GraphicsConfig.xml") { New-Item -ItemType Directory -Force "$Bk\appdata" | Out-Null; Copy-Item "$env:APPDATA\EldenRing\GraphicsConfig.xml" "$Bk\appdata\" -Force; $files += "$env:APPDATA\EldenRing\GraphicsConfig.xml" }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$Bk\hashes.txt" -Encoding utf8
  "backup4: $((Get-Content "$Bk\hashes.txt").Count) files hashed" }
function Install4 { Install2 | Out-Null; Copy-Item "$EGDir\reg4\regulation-no5404.bin" $Reg -Force; "test maps + no-5404 regulation installed" }
function End4 { Stop-ER; Release-All
  foreach ($f in $TestFiles + $Reg) { Copy-Item "$Bk\mod\$(Split-Path $f -Leaf)" $f -Force }
  Copy-Item "$Bk\ER0000.dksign", "$Bk\ER0000.dksign.bak" $sv -Force; Copy-Item "$Bk\GraphicsConfig.xml" $gfxDst -Force
  if (Test-Path "$Bk\appdata\GraphicsConfig.xml") { Copy-Item "$Bk\appdata\GraphicsConfig.xml" "$env:APPDATA\EldenRing\GraphicsConfig.xml" -Force }
  F7-Off; $bad = 0; foreach ($l in Get-Content "$Bk\hashes.txt") { $h = $l.Substring(0, 64); $p = $l.Substring(66); if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $h) { $bad++; "HASH MISMATCH $p" } }
  "verify: $((Get-Content "$Bk\hashes.txt").Count) files, $bad mismatches; eldenring=$(Alive)" }
