# Fog rows, castle skyline and sun glow: file analysis (28 Nov 2026, content 1.0.739)

Files only; nothing in Mods\ER or Saves changed, no game run. Tool: `Work\scratch\fogsurvey` (built porter library + SoulsFormats); raw output in `Work\scratch\fogsurvey\out`.

## 1. Does Elden Ring use per-part fog rows? No.

All 1,347 vanilla MSBs read (every part's Gparam block: LightSetID, FogParamID, LightScatteringID, EnvMapID).

| | parts with block | FogParamID | LightSetID | LightScatteringID | EnvMapID |
|---|---|---|---|---|---|
| all maps except m60 | 433,474 | -1: 431,702 · 0: 1,771 · 702: 1 | -1: 429,777 · 0: 3,516 · 100: 172 · 10/101/110/701: 9 | 0: all | 0: all |
| overworld m60 | 241,124 | -1: 241,116 · 0: 8 | -1: 241,114 · 0: 8 · 100: 2 | 0: all | 0: all |

- Only 11 maps carry FogParamID 0 at all; one part in the whole game names a non-zero row.
- Row IDs in the 336 vanilla gparam files: map files (`mAA_BB_NNNN`) hold VolumetricFog row **0 only** (161 files) or no row (80). Non-zero VolumetricFog rows (10, 20, 30 ...) exist only in cutscene files (`sAA_BB_NNNN`), picked by cutscene cuts, not parts. FogVolume rows (100, 101, 350 ...) match no part's fog ID either. An old `Fog` group exists in 2 files, empty.
- Examples: (a) m10_00 Enemy `c3000_9122` fog 702: no row 702 in any group of any m10_00 gparam (VolumetricFog {0}, FogVolume {100,101}): dangling. (b) m10_00: 1,471 assets/map pieces fog 0 and 7,175 fog -1; both can only reach row 0, the only one. (c) m60_43_34_00: 2 enemies fog 0, the rest -1; gparam row 0 only.
- So no vanilla part gets a fog row different from row 0, and **which group FogParamID indexes in ER is not proven** (no working example exists; whether the engine still reads the field can only be shown in game).
- What ER uses instead: per-place files. Collisions carry `GparamSubID_Base`; m10_00's values 1, 4, 5, 6, 8, 9 match its files `m10_00_0100/0400/0500/0600/0800/0900` exactly. Game-wide 85 of 346 collision groups match a listed file by name (the rest not found in the file name list: not proven). That swaps the whole gparam by where the player stands, not by what is looked at.

## 2. Built mod m45_01 (1.0.739)

- `m45_01_00_00.msb.dcx`: 5,021 parts with a Gparam block, **FogParamID -1 on every one** (2,224 map pieces, 2,535 assets, 151 enemies, 111 collisions). LightSetID -1: 178, 0: 4,732, 100: 111. DS3's 300 / 310 are not carried.
- `m45_01_0000.gparam.dcx`: VolumetricFog rows **{0}**; FogVolume none; LightSet {0, 100, 1000, 1100}; LightShaft {0}; Bloom, Lens Simulation, Glow Filter empty.

## 3. DS3 fog rows other than 0 (all 15 MSBs and gparams read from the DS3 archives; none missing)

Colour = Fog-Color RGB, str = its 4th value, hgt = Fog-heightColor 4th value. LightScatteringID is 0 / -1 on every part of all 15 maps.

| map | fog ID | parts | colour | str | Dist | Offset | hgt |
|---|---|---|---|---|---|---|---|
| m30_00 | 0 | 4,834 | 1 .93 .81 | .12 | 120 | 20 | 0 |
| m30_00 | **300** | 15 pieces (14 × m9010xx + m903700) | .63 .59 .55 | .3 | 1850 | 1500 | .67 |
| m30_00 | **310** | 7 pieces (m9031-m9036) | .59 .55 .51 | .5 | 850 | 220 | .5 |
| m30_01 | 300 | 25 pieces (m9020xx-m9022xx) | .53 .48 .39 | .51 | 100 | 10 | .64 |
| m30_01 | 1 | 2 | as row 0 | .21 | 50 | 10 | .18 |
| m31_00 | 1 / 3 | 721 / 407 (pieces + objects) | .19 .24 .29 / .41 .45 .46 | 1 / .76 | 100 / 150 | 0 / 30 | 1 / 0 |
| m31_00 | 11 | 25 pieces | .28 .30 .33 | .89 | 2000 | 0 | .5 |
| m31_00 | 10,12,14,16,17,18,19 | 3,1,2,1,2,15,3 | dark blue-greys | .17-1 | 50-200 | 0-300 | .44-1 |
| m31_00 | 300 / 310 | 14 / 5 pieces (same far scenery as m30_00) | **row missing in m31_00's gparam** | | | | |
| m32_00 | 50 / 60 | 120 / 981 | .77 .84 .95 | .2 | 120 | 15 | 1 |
| m32_00 | 300 / 310 / 350 | 26 / 14 / 3 | .82 .87 .93 / .77 .84 .95 | .12 / .2 | 116 / 117 / 0 | 15 / 33 | 1 |
| m32_00 | 70 | 2 collisions | row missing | | | | |
| m33_00 | 100 / 300 | 2 / 2 | .56 .58 .58 / .54 .49 .42 | .47 / .54 | 60 / 30 | 20 / 15 | .4 |
| m35_00 | 20 | 413 | .56 .69 .84 | .18 | 60 | 20 | .95 |
| m35_00 | 300 | 1 (m601000) | .71 .58 .48 | .57 | 1533 | 2000 | .45 |
| m35_00 | 301 | 71 | .55 .59 .61 | .43 | 267 | 30 | .92 |
| m35_00 | 10, 13, 100 / 30 | 1, 2, 7 / 1 | near row 0 / row missing | .25-.43 | 30-50 | 10-15 | 0-.3 |
| m37_00 | 1 / 2 / 4 | 319 / 382 / 273 | 0 .85 .86 / .72 .93 1 / .61 .78 .85 | .15 / .5 / .1 | 200 / 200 / 400 | 0 / 25 / 18 | 0 / 1 / 0 |
| m37_00 | 6, 8, 9, 10 | 2, 3, 2, 2 | see out\ds3-rows.tsv | .1-.65 | 0-2000 | 0-2000 | .1-1 |
| m38_00 | 51 / 300 | 203 / 221 | .28 .34 .37 / 0 0 0 | .64 / 1 | 60 / 10 | 10 / 15 | 1 / 0 |
| m38_00 | 15 / 50 | 5 / 1 | .25 .37 .44 / as row 0 | .64 | 60 | 10 | 0 / .59 |
| m39_00 | 10 / 300 | 4 / 2 | .58 .58 .65 / .27 .36 .41 | 0 / .19 | 100 / 110 | 5 / 15 | 0 / 1 |
| m40_00 | 10 / 135 | 1 / 12 | .59 .66 .73 / as row 0 | .23 / .26 | 23 / 60 | 33 / 15 | 1 |
| m50_00 | 1 / 300 / 310 | 576 / 2 / 47 | .44 .49 .54 | .1 | 120 | 12 | 0 / .9 / 1 |
| m51_00 | 9 | 1 | .47 .49 .50 | 0 | 12 | 5 | 0 |
| m34_01, m41_00, m45_00 | none | | | | | | |

Far-scenery rows (Dist over 800): m30_00 300 and 310, m31_00 11, m35_00 300, m37_00 6 and 8. Elsewhere "300" is a local variant, not a far haze.

## 4. Lothric Castle on the skyline

High Wall bonfire = DS3 m30_00 `o000100_0001` at (-19.2, 41.2, -14.8), on collision h000200. From there the real castle (m30_01's 2,197 pieces in DS3's shared world space) lies at bearing -30° to +45° (0° = +Z), 100-650 m, tops to 280 m. m30_00 holds no full-detail geometry there: the silhouette is its low-detail shells. DS3 draws all of the following from h000200 (piece draw groups against the collision's display groups):

| pieces (top height, m; bonfire is 41) | built mod |
|---|---|
| m980000 (300, the keep), m980007 (198), m980018 (196), m980011 (170), m980013 (158), m980020 (154), m980015 (153), m980010 (140), m980014, m980012, m980017, m900100 | asset, hidden while **m38_13** (Grand Archives) is loaded |
| m980003 (159), m980001 (153), m980002 (105), m980008 (108), m980021, m980004, m980009, m900202 (85), m900101, m900103, m981000 | asset, hidden while **m45_03** (Lothric Castle) is loaded |
| m980005 (125), m900085 | asset, hidden while **m45_00** (Firelink) is loaded |
| m980025, m980026, m980030 (70-83) | written as map pieces |
| m980016 (75), m980006 (52), m900065 (46) | **left out: low detail stand-in** (and listed as neighbour copies) |
| m900200_1000 (391 × 205 × 482 m castle wall, top 58), m900240, m900060, m900080 | **left out: low detail stand-in** |

- m900203, m900220, m900070, m904000 are left out too, but DS3 does not draw them from the bonfire's collision, so they are not the missing castle here.
- Built MSB check: 11 assets carry "disabled while 45_3 loaded", 12 "38_13", 2 "45_0", 4 "45_2"; only m980025/26/30 remain map pieces. The connect collisions that load m45_03 / m38_13 sit on h0023xx-h004010, h080090, h995010: none on the bonfire's h000200/h000201.
- So the tall castle skyline is entirely the 25 conditional assets. **Why they do not show at the bonfire is not proven from files.** Either the neighbour slots are in fact loaded there (then the assets switch off and the real castle would have to draw from 300+ m), or the asset copies are culled by distance where the map pieces were not. One in-game check settles it: which maps are loaded standing at the bonfire.
- Stand-in rule: for m980016, m980006, m900065 no same-shape full-detail piece exists in m30_00 (the detail is in m30_01 / m34_01), and DS3 draws them from the bonfire, so dropping them is wrong whenever the neighbour is not loaded. m900200_1000 is also drawn by DS3 from the bonfire and left out; whether the High Wall's own detail fully replaces it in that view was not checked.

## 5. Light scattering and sun glow

- LightScattering: every DS3 map has one row (0) with every coefficient 0 and blend 0, and every part names 0 or -1. Nothing to port.
- DS3 m30_00 **LightShaft row 0 is on**: colour (0.92, 0.88, 0.81) × 2, ShaftLength 0.76, GlareRatio 0.4, AngleAttenuation 12, direction X 24.0° / Y -48.0°, depth 2000. Bloom row 0: GlareLuminance 6, GlareThreshold 0.3, 8 levels. Lens Simulation row 0 on (far blur 100-200 m). Glow Filter empty.
- The port drops them: MapAtmosphere writes only LightSet, Tone Map, VolumetricFog and ColorGrading. The built m45_01 LightShaft row is the host's (angle (-1.19, 1.45) rad, add colour a cool (0.78, 0.90, 1), reference light 160000000 / 0), and its Bloom and Lens Simulation groups are empty. The low warm sun glow is therefore not DS3's. Whether ER's LightShaft fields can reproduce the Yebis shaft is not proven.

## What this means for the fix

Per-part fog rows are not a route ER itself uses anywhere, so writing FogParamID 300 / 310 plus extra VolumetricFog rows is untested ground (one 2-minute in-game probe would show whether ER honours it). The proven ER routes are one VolumetricFog row per gparam file, switched by collision.
