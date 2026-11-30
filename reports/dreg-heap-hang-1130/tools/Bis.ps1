# Bis.ps1 (dot-source): 2026-11-30 Dreg Heap load-hang bisect. Demon.ps1 helpers; WarpTry <tag> = fresh game, F1 > DS3 run >
# The Dreg Heap > Warp here, then "loads" / "hangs" within 90 s (window responding + DLL log after the flag clears).
. "D:\The Dark sign\TheDarkSign\Work\scratch\demon-1130\Demon.ps1"
$BS = "$DM\bisect"; $Ev = "$root\Mods\ER\event\m11_70_00_00.emevd.dcx"; $Msb = "$root\Mods\ER\map\mapstudio\m11_70_00_00.msb.dcx"
function WarpTry([string]$tag) { $r = BootT; "boot: $r"; $m = Mark; F1; Start-Sleep 1; ClickH 700 250; ClickH 495 559
  & $I -Steal -Delay 200 -Keys "$(At 640 450),Wheel-10" | Out-Null; Start-Sleep 1; $null = Shot "bs-$tag-menu"; ClickH 703 347 500; Start-Sleep 3; F1
  $res = 'hangs'; $t0 = Get-Date; $okN = 0
  while (((Get-Date) - $t0).TotalSeconds -lt 90) { Start-Sleep 6; $p = Get-Process eldenring -EA SilentlyContinue; if (-not $p) { $res = 'crashed'; break }
    if ($p.Responding) { $okN++ } else { $okN = 0 }; if ($okN -ge 3 -and ((Get-Date) - $t0).TotalSeconds -gt 25) { $res = 'loads'; break } }
  Start-Sleep 3; $null = Shot "bs-$tag-end"; $p = Get-Process eldenring -EA SilentlyContinue
  "$tag => $res after $([int]((Get-Date) - $t0).TotalSeconds) s (responding=$($p.Responding) ws=$([int]($p.WorkingSet64/1MB))MB)"
  Since $m 'menu: mouse (down|up) on|maps: warp|ds3 run|bosses|error|fail' | Select-Object -First 8
  Copy-Item $GL "$BS\$tag-testmenu.log" -Force }
