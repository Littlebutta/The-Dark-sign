param([string]$A = 'A', [string]$B = 'B', [string[]]$Shots, [switch]$Abs)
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
# Diff4.ps1 -A tag -B tag -Shots us-up-1,...: brightness change (B minus A, 0-255) on a 16x9 grid of each shot, to find where the picture changed.
$boot = "D:\The Dark sign\TheDarkSign\Work\reports\boot"
foreach ($s in $Shots) { "== $s ($B minus $A)" + $(if ($Abs) { " then $A brightness" })
  for ($r = 0; $r -lt 9; $r++) { $line = ''; $base = ''; for ($c = 0; $c -lt 16; $c++) { $x = $c * 80; $y = $r * 77
      $ma = [PatchMean]::Mean("$boot\g4-$A-$s.png", $x, $y, $x + 80, $y + 77); $mb = [PatchMean]::Mean("$boot\g4-$B-$s.png", $x, $y, $x + 80, $y + 77)
      $la = 0.2126 * $ma[0] + 0.7152 * $ma[1] + 0.0722 * $ma[2]; $lb = 0.2126 * $mb[0] + 0.7152 * $mb[1] + 0.0722 * $mb[2]; $line += '{0,4:0}' -f ($lb - $la); $base += '{0,4:0}' -f $la }
    if ($Abs) { "$line   |$base" } else { $line } } }
