# Cs13.ps1 -Tag cs737 [-Only name,name]: plays the 13 round-4 cutscenes from the F1 Cutscenes tab in one game session and takes
# 8 shots of each (<tag>-<name>-k) spread from 4 s after the click to the listed length + 14 s. The list row is found from
# darksign_cutscenes.tsv (row pitch 15.5 shot px, header 18.5 + 16, 64.5 px per wheel notch, bottom row at y 502, measured 28 Nov).
# One line per cutscene goes to Work\reports\night-1128\<tag>.txt. Restores from night-1128\backup at the end.
param([string]$Tag = 'cs2', [string]$Only = 'intro', [string]$Gfx, [int]$Gap = 1500, [int]$Count = 20)
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game2.ps1"; if (-not $Gfx) { $Gfx = $RTOff }
$gl = "$root\Saves\Default\ER\dksign_testmenu.log"; $rep = "$root\Work\reports\night-1129\game2\$Tag.txt"
$targets = [ordered]@{ intro='s34_01_0010'; phase2='s34_01_0000'; abyss='s33_00_0010' }
# unscrolled y of every row
$rows = @{}; $y = 327.0; $prev = $null; $last = 0
foreach ($l in Get-Content "$root\Mods\ER\darksign_cutscenes.tsv" | Where-Object { $_ -notmatch '^#' }) { $c = $l -split "`t"
  if ($c[2] -ne $prev) { if ($null -ne $prev) { $y += 18 }; $y += 16; $prev = $c[2] } else { $y += 15.6 }
  $rows[$c[0]] = @{ Y = $y; Sec = [int]$c[4] }; $last = $y }
$known = @{}; $kf = "$N29\cs-rows.txt"; if (Test-Path $kf) { Get-Content $kf | ForEach-Object { $a = $_ -split "`t"; $known[$a[0]] = [int]$a[1] } }
Add-Type -AssemblyName System.Drawing
# Screen y (shot px) of each Play button now in view: tan runs down the buttons' left edge.
function Find-Rows { $null = Shot 'cs-scan'; $bmp = [Drawing.Bitmap]::FromFile("$root\Work\reports\boot\cs-scan.png"); $ys = @(); $run = 0
  for ($yy = 322; $yy -le 512; $yy++) { $r = $bmp.GetPixel(444, $yy).R; if ($r -gt 55 -and $r -lt 120) { $run++ } else { if ($run -ge 8) { $ys += [int]($yy - $run / 2) }; $run = 0 } }
  $bmp.Dispose(); $ys }
function Play-Row([int]$n, [int]$want) { Open-Tab; & $I -Steal -Delay 60 -Keys "$(At 640 420),Wheel60,Wait400,$(At 640 420),Wheel-$n,Wait700" | Out-Null
  $ys = Find-Rows; if ($ys.Count -eq 0) { return -1 }
  $cy = $ys | Sort-Object { [Math]::Abs($_ - $want) } | Select-Object -First 1
  & $I -Steal -Delay 60 -Keys "$(At 455 $cy),LClick,Wait500" | Out-Null; $cy }
$max = $last - 502
function Say($s) { $s; Add-Content $rep "$(Get-Date -Format T) $s" -Encoding utf8 }
function Open-Tab { [void](Fl-Focus); [FlIn]::Key(0x3B,$false,$false); Start-Sleep -Milliseconds 120; [FlIn]::Key(0x3B,$false,$true); Start-Sleep 2
  & $I -Steal -Delay 60 -Keys "$(At 805 250),LClick,Wait900" | Out-Null }
function Boot { Copy-Item "$Bk\ER0000.dksign", "$Bk\ER0000.dksign.bak" $sv -Force; $st = Start-Night -Gfx $Gfx; Start-Sleep 3; if ((God-State) -eq 'off') { [void](Fl-Focus); Fl-CS F5; Start-Sleep 3 }; if ((NoClip-State) -eq 'on') { [void](Fl-Focus); Fl-CS F7; Start-Sleep 2 }; "$st god=$(God-State)" }
try {
  Say "start: $(Boot)"
  foreach ($name in $targets.Keys) {
    if ($Only -and ($Only -split ',') -notcontains $name) { continue }
    $id = $targets[$name]; $r = $rows[$id]; if (-not $r) { Say "$name $id NOT IN LIST"; continue }
    if (-not (Alive)) { Say "restart: $(Boot)" }
    if ((God-State) -eq 'off') { [void](Fl-Focus); Fl-CS F5; Start-Sleep 2 }
    $n = [Math]::Max(0, [int][Math]::Ceiling(($r.Y - 470) / 65.5)); $scroll = [Math]::Min($n * 65.5, $max); $sy = if ($known[$name]) { $known[$name] } else { [int]($r.Y - $scroll) }
    $ok = $false; $note = ''
    for ($try = 0; $try -lt 3 -and -not $ok; $try++) {
      $before = (Get-Content $gl).Count
      $cy = Play-Row $n $sy
      $line = Get-Content $gl | Select-Object -Skip $before | Where-Object { $_ -match 'cutscenes: play' } | Select-Object -Last 1
      if (-not $line) { $cy = Play-Row $n $sy; $line = Get-Content $gl | Select-Object -Skip $before | Where-Object { $_ -match 'cutscenes: play' } | Select-Object -Last 1 }
      if (-not $line) { $note = 'NO PLAY LINE'; break }
      if ($line -match [regex]::Escape($id)) { $ok = $true; "$name`t$cy" | Add-Content $kf; break }
      # Another row was hit: wait its cutscene out, then aim by the distance between the two rows.
      $hit = if ($line -match '\((s\d\d_\d\d_\d{4}) as') { $Matches[1] }; $note += "hit $hit at $cy; "
      if (-not $hit -or -not $rows[$hit]) { break }
      $hs = if ($rows[$hit].Sec -le 10) { 30 } else { $rows[$hit].Sec }; Start-Sleep ($hs + 16)
      if (-not (Alive)) { Say "restart: $(Boot)" }
      $sy = [int]($cy + $r.Y - $rows[$hit].Y)
    }    if (-not $ok) { Say "$name $id NOT PLAYED $note"; continue }
    $sec = if ($r.Sec -le 10) { 30 } else { $r.Sec }; $gap = $Gap; $cnt = $Count
    Start-Sleep 3; for ($k = 1; $k -le $cnt; $k++) { $t0 = Get-Date; $null = Shot "$Tag-$name-$k"; $el = ((Get-Date) - $t0).TotalMilliseconds; Start-Sleep -Milliseconds ([Math]::Max(100, $gap - $el)) }
    Start-Sleep 6
    Say ("$name $id y=$cy notches=$n " + $(if ($ok) { 'played' } else { 'NOT PLAYED' }) + " $note alive=$(Alive)")
  }
} finally { Add-Content $rep "$(Get-Date -Format T) end" }



