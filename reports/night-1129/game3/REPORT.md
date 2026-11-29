# Game test round 3, night 11-29: High Wall far haze A/B (content 1.0.749, no rebuild)

Run on Devin's PC, 28 Nov 2026 22:35-23:20 local (29 Nov 05:35-06:20Z). RT off, same save restored before every run,
one game restart per variant. Diagnosis only: no porter change, nothing pushed to main.

## Summary

- **Elden Ring does keep thickening fog out to `FogEndDepth`.** With it at 140 (as built) the far sea is flat blue.
  At 500 the sea is about 42% fogged, at 1000 about 85%, at 2000 and 4000 fully (grey-mauve, no blue left).
- **`FogEndDepth` alone is the lever.** `FarDepth` 2000 and `EnableAnalyticalFog` on add nothing visible on top of it.
  Doubling `HeightFogDensity Scale` at the built reach barely touches the sea and brightens near walls instead.
- **No tested variant matches DS3's 30% sea / 50% far towers, and no single global value can.** The fog is by
  distance. The sea is further away than the far towers, so it always fogs more than they do. DS3 wants the opposite.
- **Closest: G (`FogEndDepth` 500).** Sea about 42%, far towers about 20%, near walls unchanged, sky nearly unchanged.
  The sea's 30% would land near `FogEndDepth` 400 (not tested, read off the 140/500/1000 points).
- From 1000 up the sky near the horizon is visibly dimmed, so 2000 and 4000 fail the "sky must not be fogged" rule.
- PC state: saves, GraphicsConfig and both gparam files restored, 5 of 5 hashes match. Game and F7 blocker stopped.

## Files and values

The mod has two gparam files for the High Wall slot, byte-identical (same SHA-256 `EEC58D74...`):
`Mods\ER\param\drawparam\m45_01_0000.gparam.dcx` and `m45_01_0200.gparam.dcx`.
Each holds one VolumetricFog entry (value ID 0, no time-of-day entries):

| Value | As built |
|---|---|
| Enable | True |
| NearDepth / FarDepth / FogEndDepth | 0.1 / 140 / 140 |
| EnableAnalyticalFog | False |
| HeightFogDistribution | 0.0163 |
| HeightFogOffset, HeightFogReferenceOffset | 20.279 |
| HeightFogDensity Scale | 0.000913 |
| SkyLight SkyColor | (0.462, 0.43, 0.376) x 0.05 |
| DirLight DirectColor / OppositeColor | same colour x 0.3 / x 0.05 |

Both files were changed the same way for every variant.

| Variant | Change |
|---|---|
| A, A2 | as built (control, run first and again after E2) |
| B | FogEndDepth 2000 |
| C | FogEndDepth 2000, FarDepth 2000 |
| D | FogEndDepth 4000 |
| E1 | FogEndDepth 2000, EnableAnalyticalFog on |
| E2 | HeightFogDensity Scale x2 (0.001826), reach as built |
| F (added) | FogEndDepth 2000, HeightFogDistribution 0 |
| G (added) | FogEndDepth 500 |
| H (added) | FogEndDepth 1000 |

F, G and H were not in the brief. I added them because B to D all saturated the sea: G and H give the points in
between, F tests whether the height falloff is what over-fogs the sea.

## Results

Sheets (labelled, all ten runs): `sheet-sea-view.jpg`, `sheet-far-town-view.jpg`, `sheet-castle-view.jpg`,
`sheet-ground-view.jpg`. Raw numbers: `patches.tsv` (every patch, with 10th/90th percentile brightness), `summary.tsv`.

Colours are mean sRGB of the patch in the screenshot.

| Variant | Sea, view 1 | Sea share | Sea, view 4 | Sea share | Far towers share | Sky at horizon, 30 m up | Sky, ground | Near wall, ground | Lit tower, ground | Roof, ground |
|---|---|---|---|---|---|---|---|---|---|---|
| A | 50,61,117 | 0% | 44,54,99 | 0% | 0% | 231,224,200 | 231,225,199 | 20,21,18 | 147,104,51 | 87,76,63 |
| A2 | 50,61,116 | 0% | 42,52,98 | 1% | 0% | 230,224,199 | 232,226,200 | 21,22,19 | 150,107,53 | 87,76,63 |
| G (500) | 77,79,112 | 41% | 66,68,94 | 43% | 20% | 222,214,186 | 228,222,194 | 24,25,22 | 147,104,51 | 87,75,62 |
| H (1000) | 98,95,109 | 80% | 90,86,94 | 89% | 27-35% | 205,195,166 | 226,219,190 | 31,32,28 | 149,106,52 | 87,76,63 |
| B (2000) | 87,85,85 | 100% | 97,93,98 | 100% | 22-41% | 188,177,147 | 224,216,187 | 25,26,23 | 148,105,52 | 88,76,63 |
| D (4000) | 109,103,108 | 100% | 92,88,92 | 99% | 31-34% | 187,175,143 | 224,216,187 | 19,20,18 | 149,106,52 | 88,77,63 |
| C (2000 + far 2000) | 106,101,105 | 100% | not in frame | - | 11-38% | 173,162,132 | 224,216,187 | 23,25,21 | 149,106,53 | 89,77,64 |
| E1 (2000 + analytical) | 101,96,101 | 100% | 99,94,99 | 99% | 17-43% | 174,163,132 | 224,217,188 | 21,22,20 | 146,103,51 | 89,77,64 |
| E2 (density x2) | 61,68,119 | 4% | 53,59,96 | 19% | 5-19% | 226,219,190 | 229,222,195 | 34,35,30 | 148,105,52 | 85,75,62 |
| F (2000, falloff 0) | 82,81,100 | 70% | 82,81,103 | 49% | 6-21% | 197,186,154 | 215,206,174 | 23,24,21 | 149,106,52 | 85,74,61 |

How the shares are worked out (both are estimates from screenshots, after the game's tone mapping):

- **Sea share** = how much of the sea's blue-minus-red difference is gone (linear light), against the mean of A and A2.
  It needs no fog colour but assumes the fog is neutral grey. With a warm fog colour the 100% rows would read about 90%.
- **Far towers share**, two ways, both given when they disagree:
  - Lost contrast between the palest and darkest tenth of the far town. Needs no fog colour. Noisy at the pale end.
  - Lift of the darkest tenth towards the fog colour, taking the fully fogged sea (brightness 97 of 255) as that colour.
  - The two agree for G (20% and 21%). Elsewhere read the far towers as "20 to 40%", not as a precise figure.
- A against A2 is the repeat error: sea within 1 point, town within 1 point, ground patches within 3 of 255.

What the numbers say:

- **Sea:** 0% at 140, 42% at 500, 85% at 1000, 100% at 2000 and 4000. A plain exponential that is 12% at 140 m predicts
  37% at 500 m and 60% at 1000 m, so the real fog is a little denser on these downward sight lines.
- **Far towers:** about 20% at 500, 20 to 40% from 1000 up. No growth from 1000 to 4000. They never reach 50%.
- **Near things do not change** with FogEndDepth: lit tower and roof at ground level within 3 of 255 in every variant,
  the castle 150-300 m away 33-37 against 36-37.
- **Sky:** at ground level it loses 3 (G) to 8 (B, C, D, E1) of 231. From 30 m up, near the horizon, it drops from
  231 to 222 (G), 205 (H) and 173-188 (2000 and up).
- **FarDepth (C against B):** no difference beyond shot-to-shot spread.
- **EnableAnalyticalFog (E1 against B):** no difference.
- **HeightFogDensity Scale x2 (E2):** sea 4-19%; near wall 20 to 34 and the 150-300 m castle 37 to 46. It thickens the
  near fog, which DS3 does not want.
- **HeightFogDistribution 0 (F):** sea 49-70% instead of 100%, far towers no higher, ground-level sky down 16 (the most
  of any variant). The height falloff adds to the sea's fog but is not what puts the sea ahead of the towers.

## Which variant is closest to DS3

| | DS3 target | G (500) | H (1000) | B / D (2000 / 4000) |
|---|---|---|---|---|
| Far sea | 30% | 42% | 85% | 100% |
| Far towers | 50% | 20% | 27-35% | 22-41% |
| Near walls | unchanged | unchanged | unchanged | unchanged |
| Sky | not fogged | 231 to 222-228 | 231 to 205-226 | 231 to 188-224 |

**G is closest**, and it is the only one that leaves the sky alone. It still has the sea too strong and the towers too
weak. For the porter, as a next step and not done here:

1. A global `FogEndDepth` of about 400 on High Wall (not 140) would bring the sea to about DS3's 30%. I did not test
   400; it is read off the measured points. `FarDepth` can stay as it is.
2. The far towers' 50% cannot come from the global fog without drowning the sea. It needs something per piece, for
   example mixing DS3 fog row 310's colour into those pieces' textures or material colour at build time. The same
   route would also give the sea its exact 30% and DS3's fog colours.
3. Whatever rule is chosen should be written for every map from its DS3 fog rows, not for m45_01 alone.

## Limits of this test

- **The up-in-the-air shots are not identically framed.** Height was held to 30.5-31.7 m above the bonfire, but the
  camera heading differed by up to about 20 degrees between runs and the position by up to 4 m. I placed the sea, town
  and sky patches by hand in each shot (`tools/patches.txt`). Ground-level shots are identically framed.
- **View names.** By the in-game compass the sea lies north-west to south-west of the bonfire tower, not south. View 1
  (compass N) is "sea side", view 2 (E) the castle, view 3 (S) the far hills, view 4 (SW) the far town and sea.
- Distances to the sea patch and the far town were not measured.
- One run per variant, apart from the control (two).
- The variant sea patches sit 40-130 px under the horizon. The sea closer to the wall fogs less (visible in C).

## DS3 fog rows of m30_00 (from the fog survey, `Work\scratch\fogsurvey\out\ds3-rows.tsv`)

| Row | Parts | Colour (r, g, b, share) | Dist | DistOffset | Height colour (share) | HeightOffset | heightFogDensity | heightFogIntensity | Contrast |
|---|---|---|---|---|---|---|---|---|---|
| 0 | 4834 (everything near) | 1, 0.932, 0.814, 0.12 | 120 | 20 | 0.899, 0.885, 1 (0) | 100 | 70.9 | -0.014 | 0.3 |
| 300 | 15 | 0.627, 0.588, 0.549, 0.30 | 1850 | 1500 | 0.617, 0.589, 0.566 (0.665) | -230 | 45 | -0.022 | 0.5 |
| 310 | 7 | 0.588, 0.549, 0.51, 0.50 | 850 | 220 | 0.588, 0.549, 0.51 (0.5) | -66.7 | 18 | -0.056 | 0.5 |

- Row 300: `m901000`-`m901003_9500`, `m901005_9500`-`_9508`, `m901030_9500`, `m903700_9500` (far sea and far ground).
- Row 310: `m903100`, `m903200`, `m903300`, `m903400`, `m903410`, `m903420`, `m903600_9500` (far towers).
- The gparam also defines fog rows 10, 11, 12, 13, 20 and 320; no m30_00 part uses them.

## Safety

- Backup before anything: `Work\scratch\night-1129\backup3` (save, .bak, GraphicsConfig, both gparam files, `hashes.txt`).
- Only the two gparam files were swapped in `Mods\ER`. The save was copied back from the backup before each run.
- F7Block.ps1 ran during every game session. God mode on; no deaths.
- End state: 5 of 5 files equal to the backup; no eldenring, me3, launcher or input script running.
- My first batch wrote nothing: the edit tool failed on the value type and the files stayed as built (seen in the log
  before the first shot, batch stopped, tool fixed and checked by re-reading an edited copy).

## Tools (in `tools/`, originals in `Work\scratch\night-1129\`)

- `GparamSet.cs`: writes a gparam copy with VolumetricFog values changed in every entry; a plain re-save is
  byte-identical to the built file. SoulsFormats (JKAnderson, soulsmods) reads and writes the files.
- `Game3.ps1`, `RunAll.ps1`, `RunMore.ps1`: backup, variant install, run, restore.
- `Measure.ps1`, `patches.txt`: patch means and percentiles.
