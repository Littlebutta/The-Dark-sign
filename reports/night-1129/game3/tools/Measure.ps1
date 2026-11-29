# Measure.ps1: mean sRGB colour of fixed patches in the round-3 shots. Output: one TSV row per variant x patch.
param([string[]]$Variants = @('A','A2','B','C','D','E1','E2'), [string]$Out = "D:\The Dark sign\TheDarkSign\Work\reports\night-1129\game3\patches.tsv",
      [string]$PatchFile = "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\game3\patches.txt")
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
$boot = "D:\The Dark sign\TheDarkSign\Work\reports\boot"
# patches.txt: name <tab> shot suffix <tab> x0 y0 x1 y1
$patches = Get-Content $PatchFile | Where-Object { $_ -and $_ -notmatch '^#' } | ForEach-Object { $c = $_ -split "`t"; [pscustomobject]@{ Name = $c[0]; Shot = $c[1]; R = [int[]]($c[2] -split ' '); V = $c[3] } }
$rows = @("variant`tpatch`tshot`tr`tg`tb`tlumaSd`tlumaP10`tlumaP90")
foreach ($v in $Variants) { foreach ($p in $patches) { $f = "$boot\g3-$v-$($p.Shot).png"; if (-not (Test-Path $f) -or ($p.V -and $p.V -ne $v)) { continue }
    $m = [PatchMean]::Mean($f, $p.R[0], $p.R[1], $p.R[2], $p.R[3]); $rows += "{0}`t{1}`t{2}`t{3:0.0}`t{4:0.0}`t{5:0.0}`t{6:0.0}`t{7:0}`t{8:0}" -f $v, $p.Name, $p.Shot, $m[0], $m[1], $m[2], $m[3], $m[4], $m[5] } }
$rows | Set-Content $Out; $rows


