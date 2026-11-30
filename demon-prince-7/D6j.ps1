# D6j.ps1 (dot-source): 2026-11-30 slot 6j (content 1.0.857). Demon Prince re-check after #388/#389 + kneel #387.
# Demon.ps1 helpers (Trig.ps1 BootT/EndT), backup = demon-1130\6j (save + .bak + GraphicsConfig, hashes.txt).
. "D:\The Dark sign\TheDarkSign\Work\scratch\demon-1130\Demon.ps1"
$J6 = "$DM\6j"; $Bk = $J6; $TR = "$root\Work\reports\demon-6j"; New-Item -ItemType Directory -Force $TR | Out-Null
$Hp = "$DM\ChrHp\bin\Release\net8.0\ChrHp.exe"
function J-Backup { if (Test-Path "$J6\hashes.txt") { return "backup exists" }
  $files = @("$sv\ER0000.dksign", "$sv\ER0000.dksign.bak", $gfxDst); foreach ($f in $files) { Copy-Item $f $J6 }
  $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, $_ } | Set-Content "$J6\hashes.txt"; "backed up $($files.Count)" }
# Probe both demons (rows with hp_max > 1): "tag id hp anim pos fx[demon effects]".
function Dm([string]$tag, [string[]]$set = @()) { $a = @('11700801', '11700802') + $set
  $o = & $Hp @a | Where-Object { $_ -match 'set hp' -or ($_ -match 'hp (-?\d+)/(\d+)' -and [int]$Matches[2] -gt 1 -and [int]$Matches[2] -lt 1000000) } | ForEach-Object {
    if ($_ -match 'set hp') { $_ } else { $p = $_ -split "`t"; $fx = ($p | Where-Object { $_ -like 'fx *' }) -replace '^fx ', ''
      $rel = ($fx -split ',' | Where-Object { $_ -match '^70001(5\d\d\d|0\d\d\d)$' }) -join ','
      "{0} {1} {2} {3} fx[{4}]" -f $p[0], ($p | Where-Object { $_ -like 'hp *' }), ($p | Where-Object { $_ -like 'anim *' }), ($p | Where-Object { $_ -like 'pos *' }), $rel } }
  $o | ForEach-Object { "$(Get-Date -Format HH:mm:ss) $tag $_" } | Tee-Object -Append "$J6\probe.txt" }
function Menu-DregHeap { F1; Start-Sleep 1; ClickH 700 250; ClickH 495 559; & $I -Steal -Delay 200 -Keys "$(At 640 450),Wheel-10" | Out-Null; Start-Sleep 1 }
function Warp-Dreg { $mk = Mark; Menu-DregHeap; $null = Shot 'j6-menu'; ClickH 703 347 300; Start-Sleep 50; "warp log: $((Since $mk 'warp|Dreg|m11_70' | Select-Object -First 3) -join ' / ')" }
function Fight-Dreg { $mk = Mark; Menu-DregHeap; ClickH 633 366 300; Start-Sleep 45; "fight log: $((Since $mk 'boss|fight|warp' | Select-Object -First 3) -join ' / ')" }
# Watch: probe every 2 s for $secs, with a shot every 4 s.
function Watch([string]$tag, [int]$secs = 26) { $t0 = Get-Date; $k = 0; while (((Get-Date) - $t0).TotalSeconds -lt $secs) { Dm "$tag+$([int]((Get-Date) - $t0).TotalSeconds)s" | Out-Null; if ($k % 2 -eq 0) { $null = Shot "j6-$tag-$k" }; $k++ } }
function J-End { EndT }
