# Game test round 6, night 11-29: fog calibration (content 1.0.753, no rebuild)

Run on Devin's PC, 29 Nov 2026 04:10 to 10:30 local (11:10-17:30Z). RT off, the same save restored before every game
start. Diagnosis only: no porter change, nothing pushed to main. All tests edit built gparam files (and one copy of the
m38_10 map with moved warp points); everything is restored (see the end). 31 game starts gave data.

## Summary

| Question | Answer |
|---|---|
| m (FixedDensity as a multiple of k) | **Not one number.** Outdoors (High Wall, Undead Settlement) the fog acts like 0.6 to 0.7 x the set density, so m is about **1.5**. In the Smouldering Lake slot it acts like 1.5 x (lake) to 3-4 x (hall) the set density, so m there is about **0.3 to 0.7**. |
| W (SkyColor strength that shows the rgb as the screen colour) | About **0.15** (0.1 on the High Wall, 0.15-0.2 on the Undead Settlement, about 0.2 in the hall). Not one number either: the High Wall shows the same fog 3 times brighter than the Undead Settlement. |
| Does fog stop growing past FogEndDepth? | **Yes.** On the High Wall the share is flat from 500 m to the sky. |
| Direct / Opposite light | They light the fog only where the sun reaches and by view direction; nothing in the hall. With all three strengths at 0 the fog is black. **Colour belongs on the sky term only; Direct and Opposite at 0.** |
| Sky dome and skyline | **Covered.** Opaque fog replaces the sky completely; partial fog hides the sky by the same share as everything past FogEndDepth. |
| Near surfaces (within 10 m) | Unchanged by the fog itself (1 brightness step at 2-3 m). With auto exposure on, bright fog darkens the whole picture a little (player 133 to 128 outdoors, 118 to 96 in the hall with the recipe). |
| Recipe (1.5 x k, W 0.15) on 8 places | Close on the Undead Settlement, High Wall and Firelink. **Too thick** in the hall, Catacombs, lake, Irithyll and Painted World. Colour is the file's SkyColor, which is not DS3's fog 0 colour on several maps. |

- The recipe cannot be shipped with one m. The cave slot and the two outdoor slots differ by a factor of 3 to 6 at the same
  numbers. I did not find the cause: DrawTiming is ruled out (swapped, no change in any band).
- The fog colour the porter writes into SkyColor is brighter than DS3's fog 0 colour on some maps (hall: 0.68 0.82 0.90
  against DS3's 0.28 0.34 0.37). At W 0.15 the screen shows roughly the SkyColor value, so those maps come out too bright.
- PC state: 49 of 49 files restored and hash-checked, game and F7 blocker stopped, launcher closed.

## How it was measured

- **Distances.** New tool `tools/FogDepth`: draws every map piece of the built map (MSB transforms) into a distance cube
  around the viewpoint, then gives each screenshot pixel its distance. The camera was fitted per shot. Checked by eye on
  the High Wall (roof and tower outlines match). Field of view came out different per place (hall 41, Undead Settlement
  48, High Wall 60 degrees); I did not find out why.
- **Fog share.** Per distance band: (fogged - clear) / (fog light - clear), in linear light.
- **First pass failed, second pass used.** With auto exposure on, the picture gets up to 2.4 times darker as fog gets
  brighter, and the shares came out above 1. I reran the density series with the tone map's `Enable AutoExposure` at 0
  and measured the screen curve with opaque grey fog at strengths 0, 0.03, 0.125, 0.5 and 2. All density figures below
  are from those fixed-exposure runs.
- Spots: hall under Smouldering Lake (`m38_10_0000`, round 5's moved warp point), Undead Settlement start + 30 m up
  (`m45_02_0000`), High Wall bonfire + 30 m up (`m45_01_0000`). All three files changed in each game start.
- Time of day: the F1 menu has no time control. Every run starts from the same restored save, so the time is the same.
- Changes per run: `patches.tsv`.

## Part A

### A1. Density law (HeightFogDensity Scale 0, SkyColor strength 1, auto exposure off)

Sheet: `sheet-a1-density.jpg`. Full tables: `a1-fit-m.txt`. k is the file's built density, -ln(1-s)/R.

**High Wall** (k 0.000913; DS3 0.12 at 140 m; end depth 500 m), view 1:

| Distance | Law at 1 x k | Share at k | at 2 x k | at 4 x k |
|---|---|---|---|---|
| 136 m | 0.12 | 0.07 | 0.14 | 0.25 |
| 208 m | 0.17 | 0.11 | 0.22 | 0.35 |
| 471 m | 0.35 | 0.22 | 0.44 | 0.69 |
| 500-700 m | 0.37 | 0.23 | 0.46 | 0.67 |
| 1000-1500 m | 0.37 | 0.22 | 0.42 | 0.64 |
| sky | 0.37 | 0.26 | 0.47 | 0.70 |

- Best fit: the fog acts like **0.6 x** the set density (misfit 8%; view 2: 0.5 x, misfit 19%).
- Flat past 500 m: the fog stops growing at FogEndDepth, and the sky gets the same share.

**Undead Settlement** (k 0.00479; DS3 0.27 at 65 m; end depth 451 m), two views:

| Distance | Law at 1 x k | Share at k | at 2 x k | at 4 x k |
|---|---|---|---|---|
| 44 m | 0.19 | 0.10-0.17 | 0.18-0.25 | 0.28-0.31 |
| 65 m | 0.27 | 0.17-0.21 | 0.28-0.35 | 0.45-0.50 |
| 90 m | 0.35 | 0.27-0.31 | 0.45-0.50 | 0.57-0.68 |
| 136 m | 0.48 | 0.41-0.49 | 0.60-0.72 | 0.74-0.80 |
| 166-182 m | 0.55-0.58 | 0.63-0.67 | 0.84-0.87 | 0.90 |
| sky | 0.88 | 1.0 | 1.0 | 0.9 |

- Best fit: **0.7 x** the set density in both views (misfit 19% and 24%).
- Nearer than 100 m the fog is thinner than the law, beyond 150 m a little thicker. This file has SkyLight StartDist 20.

**Hall** (k 0.01448; DS3 0.64 at 70 m; the room is 30 m deep), view 2:

| Distance | Law at 1 x k | Share at k | at 2 x k | at 4 x k |
|---|---|---|---|---|
| 7 m | 0.10 | 0.07 | 0.14 | 0.22 |
| 11 m | 0.14 | 0.24 | 0.47 | 0.68 |
| 15 m | 0.20 | 0.45 | 0.70 | 0.84 |
| 22 m | 0.27 | 0.62 | 0.81 | 0.91 |
| 30 m | 0.36 | 0.69 | 0.85 | 0.94 |

- Best fit: about **2 x** the set density, and the curve is not the law's shape: little fog up to 8 m, then a steep
  rise to 15 m. Part B's hall run (below) gives 4 x.
- View 1 looks into the lamp-lit tunnel and cannot be used: shares above 1 next to the lamps. Lamps light this fog.

**So:** share at R = s needs FixedDensity of about 1.5 x k outdoors (range 1.4 to 1.7), and about 0.3 to 0.5 x k in
the hall. m is not the same at the three spots.

- DrawTiming (hall 1, outdoor files 0) is not the cause: swapped in one run, every band stayed within 3%
  (`a1-drawtiming.tsv`).
- A side effect: dense fog is darker than thin fog. On the Undead Settlement the far view is 206 218 220 at 2 x k and
  4 x k, but 177 193 196 at density 0.05 with end depth 2000.

### A2. Colour law (opaque fog, Direct and Opposite strength 0)

Sheet: `sheet-a2-colour.jpg`. Tables: `a2-raw-colours.tsv` (auto exposure on), `f-raw-colours.tsv` (off).

Screen value of fully fogged view, SkyColor rgb (0.5, 0.5, 0.5):

| Strength | Hall (25-30 m) | Undead Settlement | High Wall | US, exposure fixed | HW, exposure fixed |
|---|---|---|---|---|---|
| 0 | - | - | - | 5 | 9 |
| 0.03 | - | - | - | 39 | 70 |
| 0.125 | 122 | 103 | 128 | 86 | 142 |
| 0.25 | 134 | 139 | 165 | - | - |
| 0.5 | 157 | 173 | 203 | 165 | 219 |
| 1 | 190 | 200 | 231 | - | - |
| 2 | 218 | 226 | 244 | 233 | 247 |
| 4 | 234 | 241 | 249 | - | - |

- The hall column is not fully fogged at 0.05 (the room is too short); with density 0.3 and fixed exposure it reads
  95 at 0.125 and 171 at 0.5.
- **W for 0.5 -> 128 with auto exposure on:** High Wall 0.125, Undead Settlement about 0.2, hall about 0.2.
- The transfer is the game's tone curve: near a 2.2 gamma up to about 170, then a shoulder (4 x the light from 0.5 to
  2 only moves 165 to 233).
- **The High Wall shows the same fog 3 times brighter** (in light) than the Undead Settlement at the same strength
  and the same exposure value (every file has Exposure 3.9). Something per map scales the sky term. Not found.
- **Colour (0.2, 0.4, 0.8) at strength 0.25:** Undead Settlement 49 112 200, High Wall 63 136 217, hall (not opaque)
  78 122 195. As sRGB that value would be 51 102 204. So the rgb shows as an sRGB screen colour.
- **No light, black fog:** strength 0 gives 5 5 4 (US) and 9 8 6 (HW).
- Part B check at W 0.15 with real fog: the far fog shows 0.7 x (hall) to 1.2 x (Undead Settlement) the file's SkyColor.

### A3. Direct and Opposite (SkyColor strength 0, rgb 0.5, strength 1, auto exposure on)

| Run | Hall (25-30 m) | Undead Settlement, view 1 | High Wall, view 1 |
|---|---|---|---|
| No fog | 81 | 102 | 213 |
| Direct 1 | 76 | 127 | 132 |
| Opposite 1 | 72 | 82 | 76 |
| Sky 1 (for scale) | 190 | 200 | 231 |

- In the hall both add nothing: the fog stays dark (the hall is in the sun's shadow).
- In the open Direct adds about a third of what the sky term adds at the same strength, Opposite about a tenth, and
  both change with the view direction (High Wall, four directions: Direct 132 121 116 109, Opposite 76 117 108 61).
  Direct shows sun shafts.
- So a fog colour that must be the same in sun and shade has to sit on the sky term alone.

### A4. Sky and near surfaces

- Sky dome and far skyline pieces are covered. At 4 x k the High Wall sky is hidden 0.70, like everything past 500 m;
  opaque fog leaves no sky at all.
- Near surfaces: ground 2-3 m from the camera on the Undead Settlement reads 89 91 76 without fog and 87 89 75 at
  4 x k (exposure fixed). No visible change.

## Part B. The recipe on eight places

Recipe on 42 fog files of six slots: FixedDensity = 1.5 x the file's HeightFogDensity Scale, HeightFogDensity Scale 0,
SkyColor strength 0.15 (rgb unchanged), Direct and Opposite strength 0, FarDepth and FogEndDepth as built. Three files
with no DS3 fog behind them were left alone (`m38_10_0100`, `m38_10_0600`, `m45_02_0100`).

Shares come from a second pair of runs with auto exposure off (`b-measure.tsv`). Distance bands exist for the hall,
Catacombs, lake, High Wall and Undead Settlement. Firelink, Irithyll and Painted World are single patches with a rough
distance.

| Place (file) | DS3 fog 0 | Measured with the recipe | Fog colour seen / DS3 colour x 255 | Verdict |
|---|---|---|---|---|
| Undead Settlement (`m45_02_0000`) | 0.27 at 65 m | 0.17-0.20 at 65 m, 0.27-0.29 at 90 m, 0.6 at 170 m (law 0.56) | 119 133 134 / 92 105 117 | **Matches** from 100 m out, a third thin at 65 m. Colour a little bright. |
| High Wall (`m45_01_0000`) | 0.12 at 140 m | 0.08 at 136 m (view 1), about 0.19 on the castle at 150-300 m (view 2) | not readable (fog and sky nearly the same colour) | **About right.** Far share not measurable. |
| Firelink, outside (`m45_00_0000`) | 0.26 at 75 m | about 0.2 on the far wall (distance not measured) | 67 74 84 on a part-fogged wall / 107 117 133 | **About right** by eye and patch. |
| Lake hall (`m38_10_0000`) | 0.64 at 70 m | 0.39 at 12 m, 0.63 at 16 m, 0.95 at 24 m (law 0.15, 0.20, 0.29) | 120 142 153 / 71 87 94 | **Too thick** (acts like 4 x k) and too bright. |
| Catacombs start (`m38_10_0000`) | 0.64 at 70 m | 0.34 at 8 m, 0.78 at 12 m, about 1 from 16 m | 110-125 134-151 145-162 / 71 87 94 | **Too thick** and too bright. |
| Lake (`m38_10_0200`) | 0.30 at 90 m | 0.32 at 37 m, 0.53 at 73 m, flat 0.53 beyond (law 0.14, 0.25, 0.30) | 113 105 97 / 103 98 93 | **Too thick** (about 2.2 x k). Colour right. |
| Irithyll (`m38_11_0000`) | 0.9 at 1000 m | about 0.7 on the hill at 100-300 m (law 0.25 to 0.45) | 154 202 215 / 150 219 255 | **Too thick** near. Colour right. |
| Painted World (`m19_70_0000`) | 0.5 at 70 m, far 0.81 | far mountains fully hidden (129 155 179 against fog 130 158 181) | 133 160 182 / 115 138 161 | **Too thick** far. Colour a little bright. |

Sheets (BEFORE = as built, AFTER = recipe, both with auto exposure on): `sheet-undead-settlement.jpg`,
`sheet-high-wall.jpg`, `sheet-firelink.jpg`, `sheet-lake-hall.jpg`, `sheet-lake.jpg`, `sheet-catacombs.jpg`,
`sheet-irithyll.jpg`, `sheet-painted-world.jpg`.

- As built, every place shows no haze at all (confirms round 5).
- Sky: where the fog reaches its end depth the sky takes the fog's colour by the same share (Undead Settlement sky
  201 195 171 to 124 138 138; Irithyll and Painted World sky nearly all fog).
- Near surfaces: player and ground change by 3 to 6 brightness steps outdoors, 22 in the hall (auto exposure).

## Where the recipe fails

1. **One m does not fit.** The two m45 outdoor slots need about 1.5; the m38_10 slot needs 0.3 to 0.7; Irithyll
   (m38_11) and the Painted World (m19_70) are too thick at 1.5 as well. Only the Undead Settlement and the High Wall
   were measured at more than one density. The data would fit "m45_01 and m45_02 are thin, the others thick", but I
   have no cause. Ruled out: DrawTiming. Not tested: SkyLight StartDist (20 on the Undead Settlement, 0 on the High
   Wall, 3 elsewhere), the camera's field of view (it differs per place), VolumeDepth, NearOffset.
2. **Distance shape.** The fog does not follow 1 - exp(-density x distance) from the camera. It is thin close by and
   catches up farther out, so a share fixed at R leaves the far end too thick (or the near end too thin).
3. **Fog brightness differs per map** at the same strength (High Wall 3 x the Undead Settlement).
4. **SkyColor is not DS3's colour.** On maps where the porter's fog colour is DS3's colour scaled up (hall 2.4 x), the
   fog is too bright by that factor. For DS3's colour the SkyColor rgb should be DS3's fog 0 rgb itself.
5. **Lamps light the fog** in the hall (bright halos around the tunnel lamps). LocalLightScale is 1 in these files.
6. **Auto exposure** reacts to the fog: brighter fog darkens the rest of the picture.

## Limits and things that went wrong

- Camera fits are good on the High Wall (view 1), fair on the Undead Settlement and the hall, and assumed (not
  fitted) for Irithyll and the Painted World. Distance bands there are rough.
- The fog light used for Part B shares comes from Part A's three spots; for the lake it is an estimate.
- The Painted World ground shots are a loading screen in every run (the player does not stay at the warp point
  after landing from the lift). Only the 30 m-up views are used there. Firelink's 30 m-up point is inside the roof;
  only ground views are used.
- Devin used the PC during the first Part B game start: its three Smouldering Lake shots showed a wrong room and an
  open menu. Those three were shot again in a new game start; the other pairs of that run are framed like the rest.
- 21 game starts stopped at the title and 3 crashed on start; all were retried automatically (31 starts reached the game).
- The first density series (auto exposure on) is kept only as raw tables (`a1-curves.tsv`, `a1-curves-gamma22.tsv`);
  its shares are not valid.
- The session was not woken when two long batches ended, so the work has two idle gaps. The PC did not sleep
  (Balanced plan, sleep and hibernate on AC = never).

## PC state

- `End6`: 49 of 49 files match their hashes: 2 saves, GraphicsConfig, `m38_10_00_00.msb.dcx`, 46 gparam files of
  m45_00, m45_01, m45_02, m38_10, m38_11 and m19_70. Backup: `Work\scratch\night-1129\backup6`.
- eldenring.exe not running, F7 blocker stopped, launcher closed. No `.tmp` files left in drawparam.

## Files

- `patches.tsv`: what each run changed. `fog-as-built.tsv`: built fog values of the six slots. `portlog-fog-lines.txt`:
  DS3 colour, share and reach per map from the port log.
- `a1-fit-m.txt`, `a1-drawtiming.tsv`, `a2-raw-colours.tsv`, `f-raw-colours.tsv`, `b-measure.tsv`: measurements.
- `run-*.log`: run logs. Sheets as named above.
- `tools/`: `Game6.ps1` (runs), `BMeasure.ps1` (Part B measure), `FogDepth` (distance cube, camera fit, share by
  distance; SoulsFormats reads the map and models), `GparamSet5` (now also other groups and `Name=@Other*factor`).
