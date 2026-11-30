# Mb2Swap.ps1 (2026-11-30): swap one Mb2 lightmap-bake variant into the live mod, switch variants, or restore.
#   .\Mb2Swap.ps1 -Status
#   .\Mb2Swap.ps1 -Variant A_c0rgb        (first swap: backs up the live files, then swaps the variant in)
#   .\Mb2Swap.ps1 -Variant C_uv1          (already swapped: only the 7 map pieces change)
#   .\Mb2Swap.ps1 -PiecesOf live|<variant> -WhileRunning   (pieces only, between map reloads in one game start)
#   .\Mb2Swap.ps1 -Restore                (puts every live file back and checks its SHA-256 against the build manifest)
# Files: out\manifest.tsv (Mb2Build) lists every variant/shared file and the live inputs' hashes at build time.
# Never runs while Elden Ring is running. Writes only Mods\ER (the listed files) and this folder.
param([string]$Variant, [switch]$Restore, [switch]$Status, [string]$Mod = 'D:\The Dark sign\TheDarkSign\Mods\ER', [string]$OutName = 'out', [string]$BackupName = 'backup', [string]$PiecesOf, [switch]$WhileRunning)
$ErrorActionPreference = 'Stop'
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
$Out = Join-Path $Here $OutName; $Bk = Join-Path $Here $BackupName; $State = Join-Path $Bk 'state.txt'
$man = Import-Csv (Join-Path $Out 'manifest.tsv') -Delimiter "`t" -Header kind, path, sha | Where-Object { $_.kind -notlike '#*' -and $_.kind -ne 'variant' }
$live = $man | Where-Object kind -eq 'live'
$shared = $man | Where-Object kind -eq 'shared'
$variants = $man | Where-Object { $_.kind -notin 'live', 'shared' } | Select-Object -ExpandProperty kind -Unique
function P([string]$rel) { Join-Path $Mod ($rel -replace '/', '\') }
function Sha([string]$f) { (Get-FileHash -Algorithm SHA256 $f).Hash }
function Cur { if (Test-Path $State) { (Get-Content $State -Raw).Trim() } else { '' } }
if (-not $WhileRunning -and (Get-Process eldenring -ErrorAction SilentlyContinue)) { throw 'STOP: Elden Ring is running' }

# Pieces only (map pieces of a variant, or 'live' = the backed-up originals), for switching between map reloads in one game start.
# Shared files (matbins, textures) stay swapped: the originals don't use the extra entries. Untested while the game runs.
if ($PiecesOf) {
  if (-not (Cur)) { throw 'STOP: do a full -Variant swap first' }
  $list = $man | Where-Object kind -eq $(if ($PiecesOf -eq 'live') { $variants[0] } else { $PiecesOf })
  if (-not $list) { throw "unknown variant $PiecesOf" }
  foreach ($f in $list) {
    $src = if ($PiecesOf -eq 'live') { Join-Path $Bk ($f.path -replace '/', '\') } else { Join-Path $Out ("$PiecesOf\" + ($f.path -replace '/', '\')) }
    Copy-Item $src (P $f.path) -Force
  }
  $bad = @(); foreach ($f in $list) { $want = if ($PiecesOf -eq 'live') { ($live | Where-Object path -eq $f.path).sha } else { $f.sha }; if ((Sha (P $f.path)) -ne $want) { $bad += $f.path } }
  Set-Content $State $(if ($PiecesOf -eq 'live') { 'live-pieces' } else { $PiecesOf })
  if ($bad.Count) { "PIECES $PiecesOf WITH MISMATCHES: $($bad -join ', ')" } else { "pieces now $PiecesOf ($($list.Count) files), hashes match" }
  return
}

if ($Status) { "state: $(if (Cur) { "swapped, variant $(Cur)" } else { 'live files in place' })"; "variants: $($variants -join ', ')"; return }

if ($Restore) {
  if (-not (Cur)) { 'nothing to restore'; return }
  foreach ($f in $live) {
    $dst = P $f.path; $bak = Join-Path $Bk ($f.path -replace '/', '\')
    if (-not (Test-Path $bak)) { throw "STOP: backup missing for $($f.path)" }
    if ($f.path -like '*.tpfbdt' -or $f.path -like '*.tpfbhd') { Move-Item $dst (Join-Path $Out ('shared\' + ($f.path -replace '/', '\'))) -Force }
    elseif (Test-Path $dst) { Remove-Item $dst -Force }
    Move-Item $bak $dst
  }
  $bad = @(); foreach ($f in $live) { if ((Sha (P $f.path)) -ne $f.sha) { $bad += $f.path } }
  Remove-Item $State
  if ($bad.Count) { "RESTORED WITH MISMATCHES: $($bad -join ', ')" } else { "restored $($live.Count) files, all SHA-256 match the build-time live hashes" }
  return
}

if (-not $Variant) { throw 'give -Variant, -Restore or -Status' }
if ($Variant -notin $variants) { throw "unknown variant $Variant (have: $($variants -join ', '))" }
$pieces = $man | Where-Object kind -eq $Variant
if (-not (Cur)) {
  # first swap: the live files must still be the ones the variants were built from
  $changed = @(); foreach ($f in $live) { if ((Sha (P $f.path)) -ne $f.sha) { $changed += $f.path } }
  if ($changed.Count) { throw "STOP: live files changed since the build (rebuild Mb2Build first): $($changed -join ', ')" }
  foreach ($f in $live) { $bak = Join-Path $Bk ($f.path -replace '/', '\'); New-Item -ItemType Directory -Force (Split-Path $bak) | Out-Null; Move-Item (P $f.path) $bak }
  foreach ($f in $shared) {
    $src = Join-Path $Out ('shared\' + ($f.path -replace '/', '\'))
    if ($f.path -like '*.tpfbdt' -or $f.path -like '*.tpfbhd') { Move-Item $src (P $f.path) } else { Copy-Item $src (P $f.path) }
  }
}
foreach ($f in $pieces) { Copy-Item (Join-Path $Out ("$Variant\" + ($f.path -replace '/', '\'))) (P $f.path) -Force }
$bad = @(); foreach ($f in @($pieces) + @($shared)) { if ((Sha (P $f.path)) -ne $f.sha) { $bad += $f.path } }
Set-Content $State $Variant
if ($bad.Count) { "SWAPPED $Variant WITH MISMATCHES: $($bad -join ', ')" } else { "swapped in $Variant ($($pieces.Count) pieces + $($shared.Count) shared files), hashes match" }



