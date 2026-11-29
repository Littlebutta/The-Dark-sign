Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class PatchMean {
  public static double[] Mean(string file, int x0, int y0, int x1, int y1) {
    using (var b = new Bitmap(file)) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
      var buf = new byte[d.Stride * b.Height]; Marshal.Copy(d.Scan0, buf, 0, buf.Length); b.UnlockBits(d);
      double r = 0, g = 0, bl = 0, r2 = 0; int n = 0; var ls = new System.Collections.Generic.List<double>();
      for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { int i = y * d.Stride + x * 3; bl += buf[i]; g += buf[i + 1]; r += buf[i + 2]; double l = 0.2126 * buf[i + 2] + 0.7152 * buf[i + 1] + 0.0722 * buf[i]; r2 += l * l; n++; ls.Add(l); }
      double lm = (0.2126 * r + 0.7152 * g + 0.0722 * bl) / n;
      ls.Sort(); return new double[] { r / n, g / n, bl / n, Math.Sqrt(Math.Max(0, r2 / n - lm * lm)), ls[(int)(n * 0.1)], ls[(int)(n * 0.9)] }; } } }
'@
# Measure4.ps1: patch colour means of the round-4 shots. patches4.txt: map <tab> patch <tab> tag <tab> shot (without g4-<tag>-) <tab> x0 y0 x1 y1
# Output per patch and tag: mean sRGB, 10th / 90th percentile brightness, and the contrast kept against tag A
# (linear-light difference between the 90th and 10th percentile) = how much of the patch's own detail survives the fog.
$boot = "D:\The Dark sign\TheDarkSign\Work\reports\boot"; $Out = "D:\The Dark sign\TheDarkSign\Work\reports\night-1129\game4\patches.tsv"
function Lin([double]$v) { $c = $v / 255; if ($c -le 0.04045) { $c / 12.92 } else { [Math]::Pow(($c + 0.055) / 1.055, 2.4) } }
$rows = @(); foreach ($l in Get-Content "$PSScriptRoot\patches4.txt") { if (-not $l -or $l -match '^#') { continue }; $c = $l -split "`t"; $f = "$boot\g4-$($c[2])-$($c[3]).png"; if (-not (Test-Path $f)) { continue }
  $r = [int[]]($c[4] -split ' '); $m = [PatchMean]::Mean($f, $r[0], $r[1], $r[2], $r[3])
  $rows += [pscustomobject]@{ Map = $c[0]; Patch = $c[1]; Tag = $c[2]; Shot = $c[3]; R = $m[0]; G = $m[1]; B = $m[2]; Luma = 0.2126 * $m[0] + 0.7152 * $m[1] + 0.0722 * $m[2]; P10 = $m[4]; P90 = $m[5]; Con = (Lin $m[5]) - (Lin $m[4]) } }
$txt = @("map`tpatch`ttag`tshot`tr`tg`tb`tluma`tp10`tp90`tcontrast kept vs before`tluma change vs before")
foreach ($x in $rows) { $a = $rows | Where-Object { $_.Map -eq $x.Map -and $_.Patch -eq $x.Patch -and $_.Tag -in 'A','A2','D' } | Select-Object -First 1
  $keep = if ($a -and $a.Con -gt 0) { '{0:0}%' -f (100 * $x.Con / $a.Con) } else { '' }; $dl = if ($a) { '{0:+0;-0;0}' -f ($x.Luma - $a.Luma) } else { '' }
  $txt += "{0}`t{1}`t{2}`t{3}`t{4:0}`t{5:0}`t{6:0}`t{7:0}`t{8:0}`t{9:0}`t{10}`t{11}" -f $x.Map, $x.Patch, $x.Tag, $x.Shot, $x.R, $x.G, $x.B, $x.Luma, $x.P10, $x.P90, $keep, $dl }
$txt | Set-Content $Out; $txt
