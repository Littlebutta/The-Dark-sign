. "D:\The Dark sign\TheDarkSign\Work\scratch\night-1129\Game3.ps1"
$runs = [ordered]@{ B = @('FogEndDepth=2000'); C = @('FogEndDepth=2000','FarDepth=2000'); D = @('FogEndDepth=4000'); E1 = @('FogEndDepth=2000','EnableAnalyticalFog=true'); E2 = @('HeightFogDensity Scale*=2'); A2 = @() }
foreach ($k in $runs.Keys) { "=== $k $(Get-Date -Format HH:mm:ss)"; Run-Variant $k $runs[$k] 2>&1 | ForEach-Object { "$_" } }
Stop-ER; Restore-Gp; "ALL DONE $(Get-Date -Format HH:mm:ss)"
