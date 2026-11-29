# Game test round 4, night 11-29: the far-haze rule on every map it touches (content 1.0.749, no rebuild)

Run on Devin's PC, 28 Nov 2026 23:25 to 29 Nov 00:35 local (29 Nov 06:25-07:35Z). RT off, the same save restored before
every game start. Diagnosis only: no porter change, nothing pushed to main. The rule is `MapAtmosphere.FarHaze` on branch
`claude/project-thread-2zbwup` (commit 36707b9); it was tested by writing its end depth into the built gparam files.

## Summary

- **The rule changes three of the 15 maps:** High Wall (140 to 391 m), Undead Settlement (65 to 451 m) and Cathedral
  of the Deep (40 to 121 m). Irithyll has a far row but its reach is already past 500 m, so it stays as built. The
  other 11 maps have no far row.
- **No map got too hazy.** No landmark lost anywhere near a third of its contrast.

| Map | Verdict | What changed |
|---|---|---|
| High Wall of Lothric | **good** | Far sea 26-34% fogged (DS3 asks 30%). Castle at 150-300 m keeps 92% of its contrast. Sky just above the horizon 4.5% darker, high sky 1%. |
| Undead Settlement | **no visible change** | Every patch within 1 of 255, including Lothric Castle and the sky. |
| Cathedral of the Deep | **no visible change**, with a gap | Outside views within 3 of 255. The outdoor approach on foot could not be reached (see below). |

- **High Wall half step (265 m):** tried because the horizon sky dims slightly. It halves the sky change but leaves
  the sea at 11-17%, well short of DS3's 30%. I would keep the rule's 391 m.
- **The rule does nothing on the Undead Settlement, and I do not know why.** Even at ground level, things 60-100 m away
  did not change by a single brightness step. That slot is the only one with `EnableAnalyticalFog` on, which is my
  guess for the cause. Not tested.
- PC state: 18 of 18 files restored and hash-checked (saves, GraphicsConfig, 15 gparam files). Game and F7 blocker
  stopped, launcher not running.

## 1. The table for all 15 maps

From the DS3 `*_0000` gparam fog rows (fog survey, `ds3-rows.tsv`) and the mod's `<slot>_0000.gparam.dcx`.
Full table with every fog row and file list: `haze-table.tsv` (tool: `tools/HazeTable.cs`).

| DS3 map | Slot | Far row | S | Row Dist+Offset | k | Reach | -ln(1-S)/k | New FogEndDepth |
|---|---|---|---|---|---|---|---|---|
| m40_00 Firelink | m45_00 | no far row | | | 0.003949 | 75 | | |
| m30_00 High Wall | m45_01 | 300 | 0.30 | 3350 m | 0.000913 | 140 | 390.6 | **390.6** |
| m31_00 Undead Settlement | m45_02 | 11 | 0.885 | 2000 m | 0.004791 | 65 | 451.4 | **451.4** |
| m45_00 Painted World | m19_70 | no far row | | | 0.009902 | 70 | | |
| m30_01 Lothric Castle | m45_03 | no far row | | | 0.003837 | 60 | | |
| m33_00 Road / Farron | m45_04 | no far row | | | 0.009573 | 45 | | |
| m35_00 Cathedral | m45_05 | 300 | 0.572 | 3533 m | 0.007028 | 40 | 120.7 | **120.7** |
| m38_00 Catacombs / Lake | m38_10 | no far row | | | 0.014476 | 70 | | |
| m37_00 Irithyll | m38_11 | 6 | 0.65 | 4000 m | 0.002301 | 1000.5 | 456.2 | unchanged (below the reach) |
| m39_00 Irithyll Dungeon | m38_12 | no far row | | | 0.003373 | 125 | | |
| m34_01 Grand Archives | m38_13 | no far row | | | 0.003837 | 60 | | |
| m32_00 Archdragon Peak | m38_14 | no far row | | | 0.001653 | 135 | | |
| m41_00 Kiln | m38_15 | no far row | | | 0.000160 | 320 | | |
| m50_00 Dreg Heap | m11_70 | no far row | | | 0.000798 | 132 | | |
| m51_00 Ringed City | m11_72 | no far row | | | 0.000663 | 210 | | |

Against what the fog survey expected:

- **m30_00:** rows 300 (0.30 at 3350 m) and 310 (0.50 at 1070 m) both qualify; 300 reaches farther, so it wins. As expected.
- **m31_00:** row 11 (0.885 at 2000 m, 25 parts). As expected. Rows 300 and 310 are named by parts but missing from the gparam.
- **m35_00:** row 300 (0.572 at 3533 m, one part). As expected. Row 301 (0.43, 71 parts) reaches only 297 m, so it does not count.
- **m37_00:** rows 6 (0.65 at 4000 m) and 8 (0.13 at 2001 m) qualify, 6 wins, but fog 0's reach there is 1000.5 m, so
  the result (456 m) is below the reach and nothing changes.
- Lothric Castle's row 300 (0.51) reaches only 110 m; Archdragon Peak's 300/310 reach 131-150 m; Dreg Heap's reach 132 m. None count.

### What the other gparam files of a slot hold

- `m<slot>_0N00` are DS3's per-place draw params (collisions name them by sub ID). They carry their own reach and density, e.g.
  Cathedral `m45_05_0100` and `_0300` end at 80 m (k 0.0036), `_0200` at 2000 m; High Wall `m45_01_0200` is byte-identical to `_0000`.
- `s<slot>_NNNN` are cutscene draw params. Most copy the map's fog 0 (same reach and density); a few differ
  (`s45_01_0010` ends at 40 m, `s45_01_9000` has k 0.0057, `s45_02_0010` has k 0.0003).
- The table above uses the `_0000` file only. The porter would run the rule per file with that file's own density, so
  place and cutscene files could come out differently from this test. The survey did not cover DS3's per-place files.

## 2. What was installed

The computed value went into every file of the slot whose `FogEndDepth` equals the old reach:

| Map | Files changed | Left as built |
|---|---|---|
| High Wall | m45_01_0000, m45_01_0200, s45_01_0000, _0020, _0030, _0040, _9000 | s45_01_0010 (40) |
| Undead Settlement | m45_02_0000, s45_02_0000, s45_02_0010 | m45_02_0100 (0) |
| Cathedral | m45_05_0000, s45_05_0000, _0001, _0050, _0051 | m45_05_0100 (80), _0200 (2000), _0300 (80) |

Shots, same route in every run:

- **Arrival:** four ground shots 90 degrees apart at the F1 / Ctrl+Shift warp point.
- **High viewpoint:** 30 m straight up (no-clip), four level shots and four pitched down.
- **Cathedral:** the warp lands indoors in the Deacons' arena. I added a fixed fly-out: up through the roof, a quarter
  turn, 45 s of flight (about 165 m), then four level and four pitched-down shots. That gives the cathedral from outside
  at about 150 m, an aqueduct and gate tower at 150-400 m, and the far mountains and sea.

## 3. Measurements

Mean sRGB of fixed patches (`patches.tsv`, patch boxes in `tools/patches4.txt`). "Contrast kept" is the linear-light gap
between the brightest and darkest tenth of the patch, against the before run. 100% minus that is the implied fog share on
the patch's own detail. Framing was identical between the runs compared, so the same boxes were used.

### High Wall of Lothric: good

Sheet: `sheet-high-wall.jpg`.

| Patch | Before (140) | After (391) | Half (265) | Implied fog share, after / half |
|---|---|---|---|---|
| Near round tower, 30 m | 78 | 79 | 79 | 0% / 0% |
| Town towers, 50-150 m | 107 | 105 | 107 | 9% / 4% (patch includes sky) |
| Castle, 150-300 m | 76 | 80 | 80 | 8% / 5% |
| Green far land, 300-600 m | 114 | 113 | 113 | 13% / 6% |
| Ruin on the far hill | 98 | 100 | 99 | 15% / 6% |
| Far towers, 1 km | 121 | 118 | 119 | 18% / 10% |
| Far pale town, 1 km | 150 | 144 | 147 | 14% / 7% |
| Far sea (colour) | 48,58,114 | 67,71,111 | 58,65,113 | 26% / 11% |
| Far sea, left edge (colour) | 48,59,116 | 71,75,111 | 62,68,114 | 34% / 17% |
| Sky just above the horizon | 198 | 189 | 194 | -9 (4.5%) / -4 |
| Sky, high | 178 | 176 | 176 | -2 / -1 |
| Sky, ground view | 203 | 202 | not taken | -1 |
| Lit tower at ground level, 40 m | 97 | 97 | not taken | 0% |

- Sea share is worked out as in round 3 (how much of the blue-minus-red gap is gone).
- The landmark (the castle) loses 8% of its contrast, far below the one-third limit.
- The sky does dim a little near the horizon: 9 of 198 from 30 m up, 1 of 203 from the ground. Side by side it is
  visible only by flipping the two images. By the brief's wording that is a flag, so the half step was run.
- **Half step:** sky change halves, but the sea drops to 11-17%. The rule's 391 m lands on DS3's 30%; I would keep it.

### Undead Settlement: no visible change

Sheet: `sheet-undead-settlement.jpg`.

| Patch | Before (65) | After (451) | Contrast kept |
|---|---|---|---|
| Near rock, 10 m | 88 | 88 | 100% |
| Mid tower, 60-100 m | 32 | 32 | 94% (one brightness step) |
| Far village roofs, 150-300 m | 66 | 66 | 101% |
| Lothric Castle, 300-500 m | 80 | 80 | 100% |
| Sky at the horizon | 191 | 191 | 99% |

- A 16x9 grid comparison of the shots shows exactly 0 change over almost every cell that has no moving grass or fire.
- With k 0.0048 the plain formula predicts about 60% fog at 200 m, so some change was expected. There is none.
  The slot's gparam is the only one in the mod with `EnableAnalyticalFog` on (both `m45_02` files); that may make the
  end depth irrelevant there. I did not test it.
- A lower viewpoint inside the village was tried and failed: the before run flew under the map and died, the after run
  did not get no-clip on and walked. The two are not comparable. The after-only shots from the village floor
  (`shots/g4-E-us-low-3.jpg`, `-4.jpg`) look crisp, which is weak evidence only.
- No half step was run: nothing to soften.

### Cathedral of the Deep: no visible change, with a gap

Sheet: `sheet-cathedral.jpg`.

| Patch | Before (40) | After (121) | Contrast kept |
|---|---|---|---|
| Cathedral from outside, about 150 m | 86 | 87 | 109% |
| Aqueduct and trees, 150-300 m | 85 | 85 | 100% |
| Gate tower landmark, 300-400 m | 121 | 122 | 110% |
| Far pale terrain, 500 m+ | 142 | 145 | 100% |
| Far mountains, 500 m+ | 136 | 140 | 100% |
| Far sea | 145 | 145 | 100% |
| Sky at the horizon | 249 | 249 | (sky is near white in both) |
| Arena wall, indoors, 30 m | 20 | 26 | 105% |

- Outside, everything is within 3 of 255. Nothing got hazier.
- The indoor arena differs by up to 12 in both directions across the frame. That arena has drifting blue mist, so I
  read it as the mist moving, not the rule. I have no repeat run to prove that (the repeat I took landed elsewhere).
- **Gap:** 41 of the slot's 119 collisions name per-place sub ID 1 (`m45_05_0100`, end depth 80, left as built), and
  the arena is among the interior ones. The player never stood on an outdoor collision, so the interior file was
  most likely still in force during the fly-out. The plain formula predicts a clear change at 150 m if `_0000` were in
  force, and there was almost none. So this test does not show what the rule does on the outdoor approach
  (first bonfire to the Cleansing Chapel). That needs a warp to an outdoor bonfire, which the test menu does not have.

## 4. Sheets

One per map, BEFORE in red and AFTER in green, with build number and end depth values:
`sheet-high-wall.jpg` (before / after / half), `sheet-undead-settlement.jpg`, `sheet-cathedral.jpg`.
The shots used are in `shots/`.

## Limits and things that went wrong

- The first after run on the High Wall was framed differently in the air: the hollow by the bonfire hits the player
  during the ground shots and turns the camera. I re-ran the High Wall three times (before, after, half) with the air
  shots taken first; those three are identically framed and are the ones measured. Ground shots come from the first pair.
- The game crashed once on start (access violation in eldenring.exe, offset 0x1e937f0, 5 s after launch, 00:01 local)
  and twice did not get past the title. Each time another console window had just opened on the PC and probably took
  the focus. A restart fixed all three; no data came from those starts.
- One half-step run lost its no-clip key press and took its shots from the ground; it was repeated.
- Position readings wrap once the player is far from the warp point, so the Cathedral fly-out is a timed route, not a
  measured one. It landed on the same framing in the before and after runs (grid difference 0-4).
- Brightness figures are after the game's tone mapping; the fog shares are estimates from screenshots.
- No-clip and god mode were on for the air shots. RT off, depth of field off, as in round 3.

## Open questions for the rule's author

1. Undead Settlement: does `EnableAnalyticalFog` make `FogEndDepth` irrelevant? If so the rule is harmless there but
   also does nothing, and row 11's far scenery stays as it is.
2. Should the rule also run on the per-place `m<slot>_0N00` files? In the Cathedral most of the map plays under one.
3. Cathedral outdoors is untested (see the gap above).

## Files

- `haze-table.tsv`: the 15-map table with all fog rows and the files of each slot.
- `patches.tsv`: every patch and run. `run-log.txt`: the game runs' logs.
- `tools/`: `Game4.ps1` (runs), `HazeTable.cs`, `Measure4.ps1`, `Diff4.ps1`, `patches4.txt`.
- Backup with hashes on the PC: `Work\scratch\night-1129\backup4`.
