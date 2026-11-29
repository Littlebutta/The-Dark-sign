# BMeasure.ps1: Part B of round 6. Fog share by distance band at each place from the fixed-exposure pair (bfn = no fog, bfa = recipe),
# with the fog's own light taken from Part A (light = Wused x mean SkyColor rgb x Cal; Cal measured on the Undead Settlement,
# hall and High Wall), plus mean colours per band of the as-built, recipe and fixed-exposure recipe shots.
param([double]$Wused = 0.15, [double]$Mused = 1.5, [string]$Pre = 'b', [string]$OutName = 'b-measure.tsv')
. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game6.ps1" *>$null
$fd = "$N29\FogDepth\bin\Release\net8.0\FogDepth.exe"
$XUS = '39:0.03,86:0.125,165:0.5,233:2'; $XHW = '70:0.03,142:0.125,219:0.5,247:2'
$Places = [ordered]@{
 hall = @{C='hall';S='hall-2';Y=-65.7;Pi=-7;Fv=41;K=0.01448;R=70;E=70;Sh=0.64;X=$XUS;Sky=0.798;Cal=3.0;B='0,6,10,14,18,22,26,30,40'}
 cat  = @{C='cat';S='cat-1';Y=-150.5;Pi=-7;Fv=41;K=0.01448;R=70;E=70;Sh=0.64;X=$XUS;Sky=0.798;Cal=3.0;B='0,6,10,14,18,22,26,30,40,60'}
 lake = @{C='lake';S='lake-1';Y=-150.5;Pi=-7;Fv=41;K=0.00396;R=90;E=90;Sh=0.30;X=$XUS;Sky=0.443;Cal=3.5;B='0,10,20,30,45,60,80,100,150,300,3000'}
 hw   = @{C='hwu';S='hwu-1';Y=-78.4;Pi=0;Fv=59.8;K=0.000913;R=140;E=500;Sh=0.12;X=$XHW;Sky=0.423;Cal=2.84;B='0,70,100,125,150,200,250,400,500,700,1000,3000'}
 us   = @{C='usu';S='usu-2';Y=-88.5;Pi=0.2;Fv=48;K=0.00479;R=65;E=450.5;Sh=0.27;X=$XUS;Sky=0.429;Cal=3.96;B='0,30,40,50,60,70,85,100,125,150,200,250,500,3000'}
 us1  = @{C='usu';S='usu-1';Y=-178.5;Pi=0.2;Fv=48;K=0.00479;R=65;E=450.5;Sh=0.27;X=$XUS;Sky=0.429;Cal=3.96;B='0,30,40,50,60,70,85,100,125,150,200,250,500,3000'}
 pw   = @{C='pwu';S='pwu-1';Y=89.9;Pi=0;Fv=48;K=0.0099;R=70;E=165.3;Sh=0.5;X=$XUS;Sky=0.628;Cal=3.5;B='0,50,70,100,165,300,600,1000,3000'}
 ir   = @{C='iru';S='iru-1';Y=-0.8;Pi=0;Fv=48;K=0.0023;R=1000.5;E=1000.5;Sh=0.9;X=$XUS;Sky=0.817;Cal=3.5;B='0,50,100,150,200,300,400,600,800,1000,1500,3000'} }
$out = @()
foreach ($key in $Places.Keys) { $q = $Places[$key]; $cam = "cube=$W6\$($q.C).cube", "yaw=$($q.Y)", "pitch=$($q.Pi)", "fov=$($q.Fv)", 'mirror=1'
  $raw = & $fd curve @cam "clear=$Boot\g6-${Pre}fn-$($q.S).png" "opaque=$Boot\g6-${Pre}fa-$($q.S).png" "var=$Boot\g6-${Pre}fa-$($q.S).png" "xfer=$($q.X)" "bands=$($q.B)" raw=1 2>$null | Where-Object { $_ -match '^RAW' } | ForEach-Object { $col = $_ -split "`t"; [pscustomobject]@{ Band = $col[1]; N = [int]$col[2]; D = $(if ($col[3] -eq 'inf') { 1e9 } else { [double]$col[3] }); L0 = [double]$col[4]; L = [double]$col[5] } } | Where-Object N -ge 150
  $cols = & $fd curve @cam "clear=$Boot\g6-bb-$($q.S).png" "opaque=$Boot\g6-${Pre}a-$($q.S).png" "var=$Boot\g6-${Pre}a-$($q.S).png,$Boot\g6-${Pre}fa-$($q.S).png" "bands=$($q.B)" 2>$null | Where-Object { $_ -notmatch '^band|^#' } | ForEach-Object { $col = $_ -split "`t"; @{ Band = $col[0]; Bb = $col[3]; Ba = $col[6]; Bfa = $col[8] } }
  $fogL = $Wused * $q.Sky * $q.Cal; $best = $null
  foreach ($x in 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1, 1.2, 1.5, 2, 2.5, 3, 4, 6) { $res = 0.0; foreach ($r in $raw) { $tr = [Math]::Exp(-$x * $q.K * [Math]::Min($r.D, $q.E)); $err = $r.L - ($r.L0 * $tr + $fogL * (1 - $tr)); $res += $err * $err }; if (-not $best -or $res -lt $best.Res) { $best = @{ X = $x; Res = $res } } }
  $out += "## $key ($($q.S)): DS3 hides $($q.Sh) at $($q.R) m (k $($q.K), end $($q.E) m). Recipe set $Mused x k; the fog acts like $($best.X) x k (fog light taken as $('{0:0.000}' -f $fogL))"
  $out += "band`tmean m`tDS3 law`tmeasured share`tas built rgb`trecipe rgb`trecipe rgb (fixed exposure)"
  foreach ($r in $raw) { $c = $cols | Where-Object { $_.Band -eq $r.Band } | Select-Object -First 1; $law = 1 - [Math]::Exp(-$q.K * [Math]::Min($r.D, $q.E)); $out += "{0}`t{1:0}`t{2:0.00}`t{3:0.00}`t{4}`t{5}`t{6}" -f $r.Band, $(if ($r.D -gt 1e8) { 0 } else { $r.D }), $law, (($r.L - $r.L0) / ($fogL - $r.L0)), $c.Bb, $c.Ba, $c.Bfa } }
$out | Set-Content "$G6\$OutName"; $out
