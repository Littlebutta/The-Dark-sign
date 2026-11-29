# Game test round 5, night 11-29: content 1.0.753 (main 715362b), boss warps and fog

Run on Devin's PC, 29 Nov 2026 00:40 to 04:10 local (07:40-11:10Z). RT off, the same save restored before every game
start. Diagnosis only: no porter change, nothing pushed to main. Fog tests were done by editing built gparam files; the
lake viewpoints by moving warp landing points in a copy of the built map. All of that is restored (see the end).

## Summary

| Step | Verdict |
|---|---|
| 0. Build | **Built.** 73.6 min, 0 validation FAIL. Far haze applied on 9 maps, both m38_00 bosses in the table. |
| 1. High Wall far sea | **Hazed, a little more than round 4's 391 m variant.** The build uses 500 m, not 391 m. |
| 2. Old Demon King warp | **Works.** Lands in the arena, boss bar, the boss attacks at once. |
| 2. High Lord Wolnir warp | **Lands in the wrong place, no fight.** The player stands on rubble above a vault, outside the room. |
| 2. Lake and cave fog | **No haze as built.** Fog shows only when the fog has both a fixed density and a sky light strength. Either one alone does almost nothing; the sun light strengths do nothing. |
| 3. Undead Settlement fog | **Fog works in that slot, but the as-built height fog adds nothing visible.** DS3 hides 27% at 65 m; the port hides about 0%. |

- The one change that turned the black cave air into DS3's blue haze: **Global FixedDensity 0.003 together with SkyLight
  SkyColor strength 0.6**. That pair alone gives the same picture as all three changes together.
- The same pair makes thick haze on the Undead Settlement and on the lake. So the missing fog on all three is one
  cause: the port's fog relies on the height fog term, which is far weaker than its number suggests, and lights it at 0.05.
- Extra finding: the lake cave has no outer shell, so Elden Ring's bright sky shows through gaps between the roots
  (white patches in the arena and on the lake).
- PC state: 23 of 23 files restored and hash-checked. Game and F7 blocker stopped, launcher closed. The content on the
  PC is now 1.0.753.

## Step 0. Update and rebuild

- Release `launcher-v1.0.753` (tag at 715362b) was published 07:42:57Z. The launcher updated itself on start.
- Rebuild: port-weapons 11:28, port-maps 1:13:38, **content built in 73.6 min** (00:44:44 to 01:58:22 local).
- Failed steps: none stopped the build. Lines marked FAIL or "failed":
  - weapons: 2 effects left out (conversion failed), e.g. 700014, 738204.
  - maps: 57 object models not converted (33 effect/decal/water/shadow only, 9 no animation binder, 10 not skinned,
    1 no animation 0).
  - music: 49 of 52 tracks; no DS3 audio for m350000002, m400000010, m410000010.
  - map-validate: 0 FAIL, 53 WARN.
- **"far haze:" lines** (9 maps; full text in `far-haze-lines.txt`):

| DS3 map | DS3 fog row | Hides | Fog now thickens to | Was |
|---|---|---|---|---|
| m40_00 Firelink | 11 | 0.45 | 150 m | 75 m |
| m30_00 High Wall | 320 | 0.51 | 500 m | 140 m |
| m31_00 Undead Settlement | 11 | 0.88 | 451 m | 65 m |
| m45_00 Painted World | 8 | 0.81 | 165 m | 70 m |
| m30_01 Lothric Castle | 11 | 0.6 | 239 m | 60 m |
| m35_00 Cathedral | 300 | 0.57 | 121 m | 40 m |
| m41_00 Kiln | 8 | 1 | 500 m | 320 m |
| m50_00 Dreg Heap | 8 | 1 | 500 m | 132 m |
| m51_00 Ringed City | 8 | 0.81 | 500 m | 210 m |

  - This is not the table round 4 tested. Round 4 had 3 maps; the build has 9, and the High Wall uses row 320 and ends
    at 500 m instead of row 300 and 391 m. Six of the nine (Firelink, Painted World, Lothric Castle, Kiln, Dreg Heap,
    Ringed City) have not been looked at in game.
  - No line for m38_00 (Catacombs / Smouldering Lake); its fog still ends at 70 m.
- **Boss arena lines for m38_00:**
  - `Old Demon King lands at 303.5 -328.7 -952.1 (8 m from the boss toward area ..., on the boss's floor + 0.5 m), entity 38109970; flags: defeated 38100830, entry 38105835, first encounter 0; 7 fight events and 3 fight flags reset`
  - `High Lord Wolnir lands at 364.2 -276.9 -680.5 (area ... + 1.5 m), entity 38109971; flags: defeated 38100800, entry 38105805, first encounter 0; 9 fight events and 8 fight flags reset; entry set once the player stands in area 38102800`
- **`darksign_bosses.tsv` has both m38_00 rows** (Old Demon King flag 1039292410, High Lord Wolnir 1039292411). The
  F1 menu lists "Catacombs of Carthus / Smouldering Lake (2 boss fights)".

## Step 1. High Wall: is the far sea hazed?

Sheet: `sheet-high-wall.jpg` (BEFORE = round 4's as-built 1.0.749 shots, AFTER = this build). Same route as round 4;
the air shots are framed identically.

| Patch | 1.0.749 as built (140 m) | Round 4 variant (391 m) | 1.0.753 as built (500 m) |
|---|---|---|---|
| Far sea (r g b) | 48 58 114 | 67 71 111 | 73 75 110 |
| Blue-minus-red gap gone | 0% | 33% | 44% |
| Sky just above the horizon | 209 198 162 | 201 190 153 | 198 186 149 |
| Sky, high | 190 178 141 | 188 176 139 | 188 176 139 |
| Castle, 150-300 m | 80 77 65 | 84 80 68 | 84 81 68 |
| Far towers, 1 km | 117 123 114 | 116 119 109 | 116 118 108 |

- Yes, the sea is hazed, and a step further than the 391 m variant, as expected from 500 m.
- The horizon sky dims by 12 of 198 (round 4's variant: 8). The castle is unchanged against the variant.
- The "gap gone" column is my own simple measure on these three shots (round 4's report used a different calculation
  and gave 26% for the 391 m variant on the same patch). Compare the columns with each other, not with round 4's figure.
- Ground shots: the hollow by the bonfire turned the camera again, so the ground pair is not framed alike and I did
  not measure it.

## Step 2. Smouldering Lake

### Boss warps

Sheet: `sheet-boss-warps.jpg`.

- **Old Demon King: lands and the fight starts.** About 3.5 s after the click the player stands in the arena, the bar
  "Old Demon King" is up, boss music starts (log: `music: playing m380000004.wav`), and the boss breathes fire and
  throws a fireball within 15 s. Done three times with the same result.
- **High Lord Wolnir: lands, but not in the room, and no fight.** After the loading screen the player stands on
  rubble on top of a stone vault with a wall in front; walking forward 12 s leads along the wall, not into the room.
  No boss bar, no music. Done twice (once with no-clip on, once off; same place). The landing is the middle of area
  38102800 plus 1.5 m (364.2, -276.9, -680.5). I did not find the goblet room from there.
- The log line `request flag ... cleared by the event after 152312 ms` (and 65281 ms) appeared when I asked for a
  second warp while already in the map. The first warp of a session took 3 to 4 s.
- Side observation: behind the roots of the arena and from the lake, bright white sky is visible. From outside (I
  flew out by accident) the cave is an open shell under a daytime sky. In DS3 those gaps are black.

### Reaching the lake

- Flying there failed. The position readout wraps every 16 m, no-clip `W` only walks at 1.6 m/s, and a 4.5 s
  `Home` flight (15 m/s) left the loaded area and reloaded the map at its start. A no-clip switch-off inside rock
  killed the player once.
- What worked: a copy of the built map with the warp landing points moved (`tools/MsbPlace`). The map warp and
  the boss warps then drop the player at fixed spots, facing the same way every time:
  - **Lake**: middle of the lake, 242, -329.5, -764 (collision h016100).
  - **Hall**: a Demon Ruins hall under the lake, 262, -346.4, -783 (collision h009500). 25 enemies within 70 m were
    moved out of the way for clean shots.
  - **Tomb**: the Abandoned Tomb bonfire room, 340.3, -318.6, -723.9.
- The brief asked for a cave tunnel and a lava area. I did not find a rock tunnel or lava; the hall and the tomb are
  the two cave interiors I have. The lake floor in the port is flat brown with black patches, no lava glow.

### Which gparam file is in force

Collisions name a draw param sub ID (`cols-m38_10_00_00.tsv`); the tests below confirm it per spot.

| Spot | Collision sub ID | File in force | Proof |
|---|---|---|---|
| Lake | 2 | `m38_10_0200` | haze appears when only this file is changed; nothing when only `_0000` is |
| Hall | none (-1) | `m38_10_0000` | haze appears when only this file is changed |
| Tomb | 1 (inferred) | `m38_10_0100` | no change from `_0000` or `_0200`; a slight lift (49 to 57) when `_0100` is changed too |

87 of 126 collisions use `_0000`, 25 use `_0200` (the lake, the arena, h012400 and h012600), 13 use `_0100`, 1 uses `_0600`.

VolumetricFog values as built (all four files: Enable on, EnableAnalyticalFog off, DrawTiming 1, FixedDensity 0,
NearDepth 0.1, DirLight StartDist 170):

| File | FarDepth = FogEndDepth | HeightFogDensity Scale | Distribution | Height offset | SkyColor (strength) | DirectColor / OppositeColor strength |
|---|---|---|---|---|---|---|
| `m38_10_0000` | 70 | 0.0145 | 0.0135 | -313.34 | 0.676 0.821 0.897 (0.05) | 0.3 / 0.05 |
| `m38_10_0200` | 90 | 0.004 | 0.0135 | -313.34 | 0.466 0.443 0.421 (0.05) | 0.3 / 0.05 |
| `m38_10_0100` | 2000 | 0.0015 | 0.01 | 0 | 0.235 0.227 0.196 (0.3) | 1.6 / 0.8 |
| `m38_10_0600` | 2000 | 0.0015 | 0.01 | 0 | 0.235 0.227 0.196 (0.3) | 1.6 / 0.8 |

DS3's own fog row 0 (`ds3-m38_00.txt`): `m38_00_0000` is a blue-grey (0.276, 0.335, 0.366) hiding 64% at 70 m;
`m38_00_0200` (the lake) is a warm grey (0.404, 0.384, 0.365) hiding 30% at 90 m; `_0100` and `_0600` have no fog rows.
So by DS3's data the deep blue haze belongs to the tunnels and halls, and the lake itself has a thinner warm-grey haze.

### Port against DS3

Sheet: `sheet-lake-vs-ds3.jpg`. Devin's own reference shots were not on the PC (no `ds3-compare` or `devin-refs`
folder anywhere on D:, and none on the repo's branches). I used the DS3 lake screenshot from the sky audit
(`Work\reports\sky-audit\reference\06-m38-smouldering-lake-01.jpg`).

- **DS3**: the far wall and the trees fade into a dark grey haze; the scene's mean colour is a neutral dark grey
  (53, 49, 47). Roots glow orange. No sky.
- **Port**: no haze at all. The far wall 100 m away is as crisp and as dark as the near one; the mean colour is a
  warmer brown (56, 45, 34) because nothing grey lies over it. Shadowed parts of the lake floor are pure black. White
  sky shows through two gaps.
- **Hall and tomb**: crisp and dark to black in the distance, where DS3's data asks for a 64% blue-grey veil at 70 m.

### Fog tries (one gparam file at a time, same spot, one game start each)

Mean colour of the far wall in the same framed shot. Sheets: `sheet-lake-fog.jpg`, `sheet-tunnel-fog.jpg`.

| Change | Lake far wall (`_0200`) | Hall, view 1 (`_0000`) | Hall, view 3 (`_0000`) |
|---|---|---|---|
| As built | 50 42 29 | 44 34 24 | 26 28 25 |
| (a) SkyColor strength 0.05 to 0.6 | 51 44 32 | 50 41 33 | 31 33 30 |
| (b) DirectColor and OppositeColor strength to 0.6 | 51 42 29 | 46 35 25 | 28 29 25 |
| (c) FixedDensity 0 to 0.003 | 61 55 45 | 53 48 41 | 32 36 35 |
| (a) + (c) | not run | **93 102 107** | **61 74 78** |
| (a) + (b) + (c) | **133 126 115** | **93 103 107** | **63 75 78** |

- **No single change does it.** (a) alone adds 1 to 7, (b) alone nothing, (c) alone about 10 of a dull grey.
- **(a) + (c) is the whole effect**: it matches all three together to within 2. (b) adds nothing, in the hall or on the lake.
- In the hall the result is a clear blue haze, close to what DS3's row asks for in colour. On the lake the same pair
  gives a warm grey haze, thicker than DS3's 30%; 0.003 is too much there.
- The fog needs something to scatter (a density that is really there) and light to show it. As built it has
  neither: FixedDensity is 0 and the height fog term gives almost nothing (see step 3), and the sky light is at 0.05.

## Step 3. Undead Settlement

Sheet: `sheet-undead-settlement.jpg`. Shots: ground sweep at the warp point and a level sweep 30 m up, same framing in every run.

- **File in force at the start: `m45_02_0000`.** 92 of 97 collisions name no sub ID; 5 (h006000, h006100, h006200,
  h007000, h007001) name override 1 (`m45_02_0100`). Changes to `m45_02_0000` show at the start, which confirms it.
- VolumetricFog values of every m45_02 file (`us-fog-values.txt`; all: Enable on, EnableAnalyticalFog on, DrawTiming 0,
  NearDepth 0.1, NearOffset 1, FixedDensity 0, SkyLight StartDist 20, DirLight StartDist 0):

| File | FarDepth | FogEndDepth | HeightFogDensity Scale | Distribution | Height offset | SkyColor (strength) |
|---|---|---|---|---|---|---|
| `m45_02_0000` | 65 | 450.5 | 0.0048 | 0.0249 | -179.574 | 0.386 0.444 0.457 (0.05) |
| `m45_02_0100` | 200 | 0 | 0.05 | 0.045 | 0 | 0.49 0.533 0.549 (0.05) |
| `s45_02_0000` | 65 | 65 | 0.0048 | 0.0249 | -179.574 | 0.386 0.444 0.457 (0.05) |
| `s45_02_0010` | 65 | 500 | 0.0003 | 0.0249 | -179.574 | 0 0 0 (0.05) |

  Against the High Wall's `m45_01_0000` the differences are: EnableAnalyticalFog (on, High Wall off), SkyLight StartDist
  (20, High Wall 0), and the numbers for density, distribution and height offset. Enable, DrawTiming, NearDepth,
  NearOffset are the same. The warp point is at height -194.9, 15 m below the height offset.

Mean brightness-colour of the round 4 patches:

| Run | Mid tower, 60-100 m | Far roofs, 150-300 m | Castle, 300-500 m | Sky at the horizon |
|---|---|---|---|---|
| As built (FogEndDepth 451) | 32 33 29 | 66 67 63 | 80 81 73 | 200 192 163 |
| HeightFogDensity Scale x10 | 36 37 35 | 67 69 66 | 80 82 74 | 198 189 161 |
| x10 + EnableAnalyticalFog off | 36 37 35 | 67 68 66 | 80 81 74 | 197 189 161 |
| SkyColor strength 0.6 | 35 36 33 | 67 69 65 | 82 83 75 | 200 191 163 |
| SkyColor 0.6 + height offset -100 (80 m higher) | 47 52 51 | 74 78 77 | 85 90 84 | 193 186 159 |
| SkyColor 0.6 + height offset -300 (120 m lower) | 33 33 29 | 66 67 63 | 80 80 73 | 200 192 163 |
| FixedDensity 0.003 + SkyColor 0.6 | 133 151 154 | 114 127 129 | 160 176 178 | 182 193 192 |

- **x10 does change the view, but only by 1 to 4 brightness steps.** The file is in force and the fog is alive; ten
  times the density should have been a wall of fog if the number meant what it says.
- **EnableAnalyticalFog makes no difference** (identical to x10 alone). Round 4's guess is ruled out.
- **Fog works in the slot**: fixed density plus sky light gives heavy blue-grey haze at once.
- **The height fog term is the weak part.** Moving its reference height 80 m up makes a visible but still light haze;
  moving it down removes even the trace. So its density falls off with height above the reference and the settlement
  gets only a small share. From these runs the as-built height fog acts like a density some tens of times smaller
  than its 0.0048 (rough estimate from two data points, not measured).
- I did not flip DrawTiming, NearDepth, FarDepth or the offsets one by one: they are equal to the High Wall's or were
  covered above, and the fixed-density run had already shown the fog responds.
- **Distance from DS3**: DS3's fog row 0 hides 27% of the view at 65 m in (0.358, 0.414, 0.456), a dark blue-grey. As
  built, the mid tower at 60 to 100 m is within 1 step of the run with the fog trace removed, so the port hides about
  0% there. This also explains round 4: stretching the end depth of a fog that is not there changes nothing.

## Limits and things that went wrong

- The game crashed twice on start (access violation, eldenring.exe offset 0x1e937f0, same as round 4) and eight
  starts stopped at the title; each was retried automatically. No data came from those starts.
- Lake, hall and tomb shots were taken with moved landing points and, for the hall, 25 enemies moved away. The fog
  files and everything drawn are as built.
- The lake comparison uses one web screenshot of DS3, not Devin's shots; the DS3 fog figures come from DS3's gparam files.
- Colour figures are after tone mapping, from screenshots. The Wolnir landing was judged from shots only.
- FixedDensity 0.003 and strength 0.6 are the brief's test values, not tuned ones. On the lake they are too strong.

## Open questions for the porter

1. Should the fog be carried by FixedDensity (which shows) instead of, or next to, the height fog term (which here does not)?
2. What sky light strength should the fog get? 0.05 leaves any fog nearly black; 0.6 was the test value.
3. Wolnir's landing: the middle of area 38102800 is not on the room's floor.
4. The far-haze rule now runs on 9 maps and ends at 500 m on four of them; six are untested in game.
5. The lake cave is open to Elden Ring's sky.

## PC state

- `End5`: 23 of 23 files match their hashes: 2 saves, GraphicsConfig, 19 gparam files of m45_01, m45_02 and m38_10,
  and `m38_10_00_00.msb.dcx`. Backup: `Work\scratch\night-1129\backup5`.
- eldenring.exe not running, F7 blocker stopped, launcher closed. Launcher and content are 1.0.753.

## Files

- Sheets: `sheet-high-wall.jpg`, `sheet-boss-warps.jpg`, `sheet-lake-vs-ds3.jpg`, `sheet-lake-fog.jpg`,
  `sheet-tunnel-fog.jpg`, `sheet-undead-settlement.jpg`. Shots used: `shots/`.
- `portlog-extract.txt`, `far-haze-lines.txt`: the port log lines of step 0.
- `cols-*.tsv`: collisions with their gparam sub IDs. `us-fog-values.txt`: m45_02 fog values. `ds3-m38_00.txt`,
  `ds3-m31_00.txt`: DS3's fog rows per draw param file.
- `tools/`: `Game5.ps1` (runs), `GparamSet5` (gparam edits with colour strength), `MsbPlace` (moves landing points),
  `ColGp` (collision list), `Ds3Gp` (DS3 draw param dump).
