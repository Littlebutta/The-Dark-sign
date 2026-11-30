# Grey tunnel walls: checker tint run (2026-11-30)

## Setup
- Commit: `f46a5b9` (origin/main, PR #368 merged), scratch clone `Work\scratch\grey-tunnels\repo`, submodules HKLib ac40bc9, SoulsFormatsNEXT 9e1c36f.
- Build: `dotnet publish Porter/src/DarkSign.Porter -c Release -r win-x64 --self-contained false -o ..\porter`
- Scratch root `Work\scratch\grey-tunnels\root` (empty; `TheDarkSign\Work\extract` and `\cache` are junctions to the real Work folders).
- Port (277 s, exit 0):
  `DarkSignPorter.exe --root "...\grey-tunnels\root" --game "ER=D:\The Dark sign\ELDEN RING\Game\eldenring.exe" --game "DS3=D:\The Dark sign\DARK SOULS III\Game\DarkSoulsIII.exe" port-maps m40_00_00_00 --tint-plain --stop-after-maps`
  Logs here: `porter-port.log` (10 "tint (diagnostic)" legend lines), `port-maps-20261129-203533.txt`, `map-files.tsv` (488 files, list SHA-256 82D57C72...).

## Files swapped into Mods\ER (list: `swapped-files.tsv`, with the live SHA-256 of each)
Compared the 488 scratch files with the live mod: 50 same, 438 different. Swapped 434:
- 328 `map/m45/m45_00_00_00/*` (map pieces; same 362-file set as live)
- 103 `asset/aeg/aeg920/*` (the map's 95 DS3 objects; object -> AEG numbering identical to the live darksign_objects.tsv)
- `map/m45/common/m45_0000.tpfbhd/.tpfbdt` (scratch holds map 1 textures only, 329 MB vs 3.37 GB)
- `material/allmaterial.matbinbnd.dcx` (scratch 2.79 MB vs 3.15 MB live)
NOT swapped: the scratch `event/m45_00_00_00.emevd.dcx` (320-byte stub), scratch msb, `darksign_objects.tsv`, `darksign_object_files.txt`.
The live msb was edited only to move the warp landing point `c0000_9990` (MsbPlace) per spot.
Live files were moved to `Work\scratch\grey-tunnels\backup` first (same drive).

## Game run (`game-run.log`, 395 s, one start)
me3 started directly (not PLAY), `DKSIGN_SAVE_DIR=Work\scratch\grey-tunnels\saves\ER` (copy of Saves\Default\ER incl. GraphicsConfig, RaytracingQuality MAX), god mode, F7Block on.
Spots via landing point + Ctrl+Shift+1 (map 2 in between to reload): Irina (269,-59.5,631), Yoel (280,-59.5,580), Gundyr arena (139.4,-68,587.4 = boss warp point c0000_9970).
Per spot: 4 level shots 90 deg apart, 1 pitched up, 1 pitched down. `sheet-<spot>.jpg` = contact sheets.

## Restore
435 files put back (434 moved back + msb from the as-built copy); SHA-256 of every one matches the backup list: 0 mismatches.
Saves\Default\ER untouched (all timestamps 19:22-19:23, before this run). Game closed, F7Block stopped.

## What the shots show
Colour key: blue/orange/white/purple = terrain blend layers 1-4, teal = plain materials, red/magenta = two-layer, yellow = one-layer with ignored vertex alpha, green = alpha-fade overlay, cyan = snow.

- **Irina's tunnel (gt-irina-1..6):** walls and ceiling are **teal checker with clear squares** (not flat, not grey) -> the plain `M[ARSN]_l` wall material binds its texture and its UVs vary. Wall squares are roughly 0.5-1 m (2-3 squares per character height), sheared/stretched on some faces; the rock normal detail still shows through. Floor: **blue** checker (terrain blend layer 1) mixed with teal, a few orange (layer 2) and yellow spots (small debris). Some ceiling/wall faces read near-black (black checker squares in shadow). A brown untinted glow patch at the tunnel side (irina-1/4/6) is probably a light/ember effect or an untinted object.
- **Yoel's tunnel (gt-yoel-1..6):** same as Irina's: teal checkered walls and ceiling with visible squares, floor blue + teal with a little orange. A large untinted hooded NPC with a chained pot stands at the spot (character, so not tinted).
- **Gundyr arena (gt-gundyr-1..6):** ground = **red checker** (two-layer, first layer) mixed with teal, magenta bits at edges; puddles reflect. Arena walls/ruins teal with small squares, foliage yellow; the sky dome is a huge teal + bright green checker. Kneeling Gundyr untinted.
- **Nothing is plain grey** in any shot: every map surface carries a tint colour and checker squares.

## Reading
The tunnel walls' plain material path gets a bound texture and varying UVs, so the grey in the normal build is not "no texture / one texel": it is what the plain template shows with DS3's own textures (look at the texture content or the template's shading next).
