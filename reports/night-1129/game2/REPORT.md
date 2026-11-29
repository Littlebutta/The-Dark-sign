# Game test round 2, night 11-29 (installed content 1.0.749, no rebuild)

Run on Devin's PC, 28 Nov 2026 21:26-23:10 local (29 Nov 04:26-06:10Z). RT off for every shot. Diagnosis only: no porter
change, nothing pushed to main.

## Summary

| Item | Result |
|---|---|
| 1 Abyss Watchers | **The boss is there and the fight works, but it only starts once the player walks about 3-5 m into the arena.** After the F1 boss warp and the intro the main Watcher stands at its place with full HP and does nothing (282 s in one run) while the player stays at the warp point by the fog door. In 3 of 3 runs it was idle with the player 29 m away and attacking with the player 27 m away. **Cause not proven.** Event flow and flags are right; a sight swap test changed nothing. |
| 2 Blue slabs, High Wall | **Identified offline: DS3's own far sea.** Meshes of `m901000_9500` and `m901003_9500`, 400 m below the bonfire tower, texture `m30_00_water_50_a` (64x64, flat dark blue), on Elden Ring's plain opaque map material. Not a missing texture, not a water material, not a stand-in. **No close-up shots:** I could not fly down to it. |
| 2 Pale blocks | Low-detail DS3 far-view pieces (`m903100/903200/903300_9500`) and the far terrain (`m30_00_mountain_60_a`). All have their textures. |
| 2 Grand Archives slabs | **Not identified.** The Archives piece table has no piece with the sea or far-terrain textures. Not revisited in game. |
| 3 Undead Settlement | Pieces kept there: `m903300_9500` (8,827 of 62,064 triangles cut by the stand-in rule), `m903100`, `m903200`, `m903400`, `m903700` whole; `m903410_9500` left out. **Which mesh is the cone roof or the shard is not pinned down.** In 8 ground-level shots at the start (it has a bonfire) neither is visible. Bridge and other bonfires not reached. |
| 4 Fog reference | Catacombs: 4 ground shots at the warp point. **Smouldering Lake not reached:** the F1 menu has no boss warp for Old Demon King or Wolnir (no m38_00 row in `darksign_bosses.tsv`). Catacombs fog values read from the mod's gparam files. |
| 5 Twin Princes bed cut | Same blurred background with depth of field HIGH and with it DISABLED (setting confirmed in the config while the game ran). **Not settled** whether it is the cutscene's own blur or a blurred object; it is not empty space. |
| PC state | Saves, GraphicsConfig, `regulation.bin` and `darksign_people_flags.txt` restored, hashes match. Game, launcher, F7 blocker stopped. |

## 1. Abyss Watchers

### a. Ported event next to DS3's

Full dumps with every instruction and argument: `ds3-m33_00-emevd-all.txt`, `er-m45_04-emevd-all.txt`
(the two shared boss fog events: `ds3-common_func-boss-fog-events.txt`, `er-common_func-boss-fog-events.txt`).

| DS3 | Port | What |
|---|---|---|
| 13305810 | 1030297429 | first encounter, intro, boss on |
| 13305811 / 13305812 | 1030297430 / 1030297431 | 2nd / 3rd Watcher |
| 13305814 | 1030297432 | phase 2 |
| 13305829 | 1030297433 | fog wall setup |
| 13305800 | 1030297428 | death |
| (none) | common 1039291407 | F1 boss warp |
| (none) | 45049900-45049910 | arrive / respawn point |

13305810 has 44 lines in both. Lines that differ in more than renumbered IDs:

| Line | DS3 | Port |
|---|---|---|
| 0, 21, 28 | SKIP IF Number of Clients of Type | SKIP IF Map Has Permission To Update |
| 14, 24 | Set Map Sound State 3304805 on / off | **dropped** (WAIT 0) |
| 16, 35 | Set Character Animation State 3300801 off / on | **dropped** (WAIT 0) |
| 29 | Play Cutscene, playback method 10 | playback method 2 |

Everything else is there: AI off, enable/disable, the wait on flag 13305805 and region 3302800, cutscene, enable,
AI on, generator 3303800 on, boss bar, flags 13300801 and 13304810. ("13303800" in the brief is this generator,
ported as 45043800, not a flag.) Events 13305811/12/14 lost no line; SpEffect IDs are +700,000,000.

The F1 boss warp event turns off the ported 13300800, 13305805, 13300801, 13304810, 13305802 and the events' own flags,
then warps to region 45049970.

### b. State in game

Probes: the DLL's flag log (I swapped a 14-flag list into `darksign_people_flags.txt` for the test) and a new read-only
tool, `ChrProbe`, that finds a character by entity ID in the game's memory (HP, position, animation field, SpEffects).

Flags, run 1 (`watchers-run1-probe.txt`), seconds from the Fight click:

| Flag | Before | +0 s | +7 s | +54 s (intro over) | +282 s |
|---|---|---|---|---|---|
| 13300801 first encounter | **ON (from the save)** | off | off | ON | ON |
| 13305805 entered | off | off | ON | ON | ON |
| 13304810 intro done | off | off | off | ON | ON |
| 13300800 defeated, 13305802 phase 2 | off | off | off | off | off |

Boss 45040801 (c7086_9000, port of 3300801): loaded, HP 1660/1660, at its map place (31 m from the warp point), drawn
(`shots/w4-eyes5-door-2.jpg`). It did not move in 282 s. The animation field read -1 the whole time and an attack ID
(1003007/1003008) once it fought. I could not read the AI state or the idle pose directly.

Wake test (`watchers-w2.txt`, `-w3-eyes.txt`, `-w4-eyes5.txt`; `sheet-watchers-door-and-wake.jpg`):

| Run | Player 31 m (warp point), 20-30 s | 29.1 m | 27.0 m |
|---|---|---|---|
| w2 | idle | idle | **attacking, boss next to the player** |
| w3 | idle | idle | **attacking** |
| w4 | idle | idle | **attacking** |

After that the fight runs: `shots/g2-w1-near1.jpg` shows Watchers attacking with burning swords.

### c. Controls: not done

- **Walk in on foot without the boss warp: not done.** The map warp lands far from the arena and no-clip forward flight
  did not move the player this night.
- **First-encounter flag already on: not done.** The boss warp always clears it.

### d. Cause: not found

Ruled out:
- **Event flow.** The flags show the event ran to its last line.
- **Sight distance and angle.** With the boss's think row 70869005 set to eye distance 999 and 180/180 degrees
  (`regulation.bin` swap, restored) the result was the same (w4). My first swap (w3) edited row 70869000, which the main
  Watcher does not use, so w3 proves nothing.
- **A region check in the boss script.** `304020_battle.lua` names no region (`er-304020-battle-lua-constants.txt`).

What fits, untested:
1. The wake point is where the player leaves box region 45042800 (8 x 6 m, centred on the warp point). The big arena
   region 45042806 (58 x 58 m) already contains the warp point, so entering it is not the trigger.
2. All three Watchers are registered to collision `h006800`. The boss may only be updated while the player stands on
   that collision, and the warp point may be on the door-side piece. Test: one MSB swap that registers the three to no
   collision.
3. No navigation mesh under the warp point, so the boss has no path. Test: look at the built navmesh there.

A fly-in test (`watchers-w5-fly.txt`) failed: the player did not move in no-clip.

For the porter, once the cause is known: check it for every boss row of `darksign_bosses.tsv`, not for this arena alone.
A build-time check "boss warp point and boss stand on the same collision and navmesh" would cover causes 2 and 3.

Two test rounds are used up here. **We have hit the troubleshooting threshold for this thread. Please start a fresh chat
thread, paste this summary as context, and we will approach the architecture from a clean state to save credit usage.**

Seen on the way, not investigated:
- The main Watcher carries SpEffects 700005404, 700012240, 700012241 from the moment it loads and its sword burns in
  phase 1. DS3 adds 5404, 12240, 12241 in event 13305814 (phase 2).
- `darksign_enemies.tsv` lists ThinkParam 70869000 for the main Watcher; the built MSB part uses 70869005 (DS3: 304005).
- After a game restart with the save left in the arena, the boss warp and the intro replayed by themselves.
- The DLL logged "request flag cleared by the event after 219265 ms" and "567609 ms" although the warp happened at once.

## 2. Blue slabs and pale blocks (High Wall)

Files: `highwall-distant-piece-materials.txt` (every mesh: box, material, shader, textures),
`highwall-distant-textures.txt` (size, format, colour of the smallest mip).

Positions are map coordinates of m30_00 (bonfire tower at about y 0).

| What | Piece, mesh | Box (x, y, z) | Albedo / normal |
|---|---|---|---|
| Blue slab | `m901000_9500` mesh 2 | -2400..1142, -404..-363, -1682..674 | `m30_00_water_50_a` / `m30_00_water_53_n` |
| Blue slab | `m901003_9500` meshes 1-3 | -8612..0, -404..-253, -4126..5474 | `m30_00_water_50_a` |
| Pale ground | `m901000`-`m901005_9500` | y -523..-88 | `m30_00_mountain_60_a` |
| Pale blocks | `m903300_9500` meshes 4-9 | -377..342, -426..-315, -549..-77 | `m30_00_low_o319810_01..10_a` |
| Pale blocks | `m903200_9500` meshes 5-10 | y -488..-208 | `m30_00_m31_00_roof_01_a`, `..brickwall_03_a`, `low_o009055_*` |
| Pale blocks | `m903100_9500` | 269..809, -387..-85, -1274..-958 | `m30_00_low_o009050_00/01_a` |

- Material: DS3 `M[ARSN]` (the port log's "opaque") written as an Elden Ring matbin `DKS_30_00_00_00_<hash>` on shader
  `M[AMSN_V].spx`, diffuse colour 1,1,1. 51 of the 58 meshes use that shader, 5 the Edge and 2 the Alpha variant.
- Textures: all present in `map\m45\common\m45_0000.tpfbhd`.
- **Why flat bright blue:** `m30_00_water_50_a` is a 64x64 BC1 texture of one colour, about rgb(4, 26, 86). The port
  draws it as a matte opaque surface in full daylight. It is DS3's far sea, 400 m down.
- **Why pale:** the far-view textures are mid grey (rgb 65-150), 256 to 1024 px, on models of a few hundred vertices.
  They are textured; from 300-500 m they read as plain pale shapes.
- My reading, not measured: DS3 hides both under its distance fog; the port shows them clear.

Close-ups: **not obtained.** Going straight down in no-clip the player died (lowest position read: y -29), and forward flight did not work.
`sheet-highwall-below-the-wall.jpg` is from below wall level; view 3 shows the blue plane past the wall.
The same sea shows from 13 m above the Undead Settlement start (`shots/g2-us-up-2.jpg`); that map carries the same
`m901000/m901003_9500`.

## 3. Undead Settlement

- From the port log: `m903300_9500` "3% of its surface (8,827 of 62,064 triangles) ... kept, that part cut from its
  model"; `m903410_9500` "78% ... a stand-in, left out".
- So the answer to "is it m903300_9500 or another kept piece": both are possible. `m903300_9500` is kept with a part
  cut out, which could leave a shard; `m903100`, `m903200`, `m903400`, `m903700_9500` are written whole.
  I did not get close enough to match a mesh.
- Ground level (`sheet-settlement-ground-at-start.jpg`, 4 level and 4 pitched-up shots, no-clip off): houses, scaffold,
  cliff, a real tower with a textured cone roof. No smooth blue-grey roof, no shard.
- From 13 m up (`sheet-settlement-13m-up.jpg`): the castle on its cliff, clouds, the blue sea plane.
- Bridge and other bonfires: not reached.

## 4. Fog reference

- Catacombs (`sheet-catacombs-ground.jpg`): 4 shots at the warp point, a dark tomb hall with candle stairs. No visible
  fog colour at this spot.
- Smouldering Lake: not reached (see summary). It needs a warp point or a boss row for m38_00 first.
- Gparam (`catacombs-gparam-fog.txt`): the mod has `m38_10_0000`, `_0100`, `_0200`, `_0600.gparam`. Which one is active
  at a spot I could not read. `m38_10_0000` VolumetricFog: enabled, FarDepth 70, FogEndDepth 70, HeightFogDistribution
  0.0135, HeightFogOffset -313.34, HeightFogDensity Scale 0.0145, SkyColor (0.676, 0.821, 0.897) x 0.05,
  DirLight DirectColor same colour x 0.3.

## 5. Twin Princes intro, bed cut

- `sheet-princes-bed-cut-dof-high.jpg`: shots 1.5 s apart; the bed cut is shots 7-10.
- `sheet-princes-bed-cut-dof-disabled.jpg`: same cut with `DepthOfField=DISABLE` (the config still read DISABLE while
  the game ran; the token `OFF` is rewritten to HIGH by the game, so my first two tries were with it on).
- The background is the same in both: a soft grey-green and brown mass with a paler horizontal band. Bed posts, cloth and
  hands are sharp. The hall's orange banners are not in it.
- So the graphics option does not remove it. Either the cutscene applies its own blur regardless, or the thing behind the
  bed is itself blurry. Missing geometry would show sky or black, and this is neither.
- The F1 menu has no depth-of-field switch.

## Safety

- Backup before anything: `Work\scratch\night-1129\backup2` (save, .bak, GraphicsConfig, later `regulation.bin` and
  `darksign_people_flags.txt`, with hashes).
- Temporary swaps in `Mods\ER`, all restored and hash-checked: `darksign_people_flags.txt` (flag watch list),
  `regulation.bin` (two think-row variants).
- F7Block.ps1 ran during all game sessions.
- The player died several times in one session (falls below the High Wall with god mode on); the save was restored.
- End state: 5 of 5 files equal to the backup; no eldenring, launcher, me3 or input script running.

## Tools made (all in `Work\scratch\night-1129\`, read-only unless noted)

- `EvDump`: emevd with instruction names and typed arguments (names from DarkScript3's EMEDF, AinTunez / thefifthmatt).
- `ChrProbe`: a loaded character by entity ID from the running game (offsets from TestMenu `spawn.c`, which credits
  fromsoftware-rs and EldenRingTool).
- `MsbDump`, `PieceMats`, `TexAvg`, `GparamFog`: map parts and regions, piece materials, texture colour, gparam fog.
- `ThinkSet`: writes a regulation copy with NpcThinkParam cells changed (swap tests).
- `Game2.ps1`, `WRun.ps1`, `Cs2.ps1`: this round's drivers. All file reading is SoulsFormats (JKAnderson, soulsmods).
