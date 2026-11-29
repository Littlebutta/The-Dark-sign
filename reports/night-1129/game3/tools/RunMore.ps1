. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game3.ps1"
$runs = [ordered]@{ F = @('FogEndDepth=2000','HeightFogDistribution=0'); G = @('FogEndDepth=500'); H = @('FogEndDepth=1000') }
foreach ($k in $runs.Keys) { "=== $k $(Get-Date -Format HH:mm:ss)"; Run-Variant $k $runs[$k] 2>&1 | ForEach-Object { "$_" } }
Stop-ER; Restore-Gp; "ALL DONE $(Get-Date -Format HH:mm:ss)"
