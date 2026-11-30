# In-game check: safe drops (Dreg Heap) and Painted World snow, 2026-11-30

Installed content 1.0.831 (main a78f92c, includes PR #372). Game started through me3 with the usual test DLL, god mode on,
"enemies ignore player" on, F7 blocker running. Time used: about 45 minutes, plus 10 minutes for this report.

Safety: before the run I backed up the save (ER0000.dksign + .bak) and GraphicsConfig.xml with SHA-256 hashes
(`Work\scratch\triggers-1130\backup`). At the end I closed the game, restored all three files and checked the hashes:
**3 files, 0 mismatches**. No eldenring/me3 process and no input script (F7Block, ER-Input) is left running. I wrote
nothing in the game folder or in `Mods\ER`.

## Result in short

| Test | Result |
|---|---|
| A. Where the DS3 safe floor is (offline) | **Done.** The whole Demon Prince arena floor is DS3 material 49 (one body, about 20,000 m², y -326..-317). |
| A. Jump onto the safe floor in game | **Not done.** The F1 menu's Dreg Heap "Warp here" and "Fight" buttons did nothing (3 tries, no log line). Ctrl+Shift+N only reaches rows 1-9. |
| A. Control drop | **Not done** (it was to be a comparison with the drop above). |
| A. SpEffect 700004080 on landing | **Not measured.** ChrProbe cannot find the player (entity 10000): its rows for 10000 come back with no HP or position. |
| B. Weak snow outside | **Works.** Falling flakes outside the Painted World respawn cave, none inside it. |
| B. Blizzard in the snowfield region | **Not reached.** No-clip flights went the wrong way twice (see below). |
| B. Offline | The event and the SFX regions are in the built map: details below. |

## Test A: Dreg Heap safe drop

### Where DS3's no-fall-damage floor is

I wrote `Work\scratch\triggers-1130\hitprobe` (read-only). It reads DS3's `m50_00_00_00` h-collision through the porter's
`GameArchives` and `CollisionPort.ReadDs3`. Then it places every body with the MSB collision parts (the same maths as
`map-diag collision`) and gives each body its hit materials from the `fsnpCustomMeshParameter` primitive data.

Limit: I could not tag single triangles with their material. The tree's primitive data runs are all 0xFFFF. The
fsnp triangle-data list does not follow the decoded triangle order: neighbouring triangles share vertices the same way
in only about 40% of cases. So a material is exact only for bodies that have a single material. A per-triangle hit
material decoder is still to be written (see the end of this report).

Bodies in the box x 40..260, y -360..-150, z -80..140 that have materials 47/48/49:

| File / body | Triangle centres | Materials (triangle count) |
|---|---|---|
| h012000 `?n??A001` (floor A001) | x 75..240, y -326..-317, z -52..105 | **49 x 2635 (only material)**. Horizontal area: 16,467 m² at y≈-325, 3,300 m² at y≈-320 |
| h512000 | x 74..239, y -327..-303, z -52..104 | 2 x 3990, **49 x 1320**, 149 x 18 (the arena's other state) |
| h512100 | x 175..255, y -342..-311, z 52..116 | 2 x 18267, **47 x 417, 49 x 46, 147 x 98** |
| h012100 | x 182..255, y -342..-285, z 56..116 | 2 x 31832, **47 x 775, 147 x 48** |
| h011100 / h009501 / h010000 / h011300 / h008700 | x 46..124, y -262..-150, z -80..140 | mostly **47** (thousands each), some 48 |

My reading of this: the arena floor DS3 lands you on (y ≈ -325) is material 49 nearly everywhere. Above it, the
pit's slopes and walls between y -150 and -262 on the west side (x 46..124) are material 47. Those are the surfaces a
player hits while falling down the hole. The intermediate ledges in the arena walls (bodies m030205..m030208, y -250..-290)
are material 2, an ordinary floor.

### In game

- From the save's start position (an interior hall) I opened F1 > DS3 run > The Dreg Heap (the row expands and shows
  "m50_00_00_00, in Elden Ring's m11_70_00_00 slot, Warp here" and "Demon in Pain, Fight").
- I clicked "Warp here" twice and "Fight" once: no warp, and no line in `dksign_testmenu.log` (`a1-dreg-heap-menu-no-warp.jpg`).
  The same click method worked in the same session for the DS3 run tab, the area row and the "Enemies ignore player"
  checkbox. Ctrl+Shift+4 (Painted World) warped at once. So either rows past 9 do not warp from the menu, or the menu
  button does not log and its flag is not handled. I did not check which: that needs the flag watch, which means
  editing `Mods\ER\darksign_people_flags.txt`, and this run was not allowed to touch `Mods\ER`. **Worth a look.**
- Because of this, the drop, the control drop and the SpEffect check did not happen. ChrProbe could not have shown
  SpEffects either: it does not find the player's ChrIns by entity 10000.

## Test B: Painted World snow (m19_70_00_00)

### Offline (built mod)

- Event `1030297138` (DS3 14505525) is in `event\m19_70_00_00.emevd.dcx` and is started by event 0. It spawns map SFX
  `19703521` when flag `1030297221` (DS3 14505521) is off and the player is outside all of regions
  `19702650..19702669`. When the player enters one of them, it deletes the SFX. This is the same as DS3.
  Event `1030297137` does the same for `19703520` (the strong blizzard).
- The MSB has SFX regions `19703520` (EffectID 900845001) and `19703521` (EffectID 900845003), both StartDisabled=1, at
  position 0,0,0 with a point shape. It has all 20 "no blizzard" regions, for example `19702650` (width 100) at
  168.2, 16.55, -207.43, `19702653` (width 122) at -201.7, -0.45, -237.0 (the chapel) and `19702669` (width 11) at
  0.26, -2, -155.05 (the respawn cave).
- The port-maps log says: "m45_00_00_00 -> m19_70_00_00: 148 SFX regions added", with none left out.

### In game

1. **Weak snow works.** I came out of the respawn cave (Painted World death respawn, near 1, -2, -153, inside
   no-blizzard region 19702669) into the open. Small white flakes fall over the dark rock, and they move between two
   shots 0.3 s apart (`b1-weak-snow-outside-cave-1.jpg`, `b2-weak-snow-outside-cave-2.jpg`). Inside the cave there are
   none (`b3-inside-cave-no-snow.jpg`). This is falling snow, not drifting ground snow (845000/845010 would lie low
   along the ground).
2. **The chapel warp point** (Ctrl+Shift+4 lands inside the chapel, in no-blizzard region 19702653) has no flakes in the
   air. Its doorway has a large falling-snow curtain (`b4-chapel-door-snow-curtain.jpg`). I think this is a
   fixed placed SFX, not the camera snow.
3. **A tall grey snow column** stands in the landscape. I saw it while flying east of the chapel (on the right,
   `b5-grey-column-far-view.jpg`) and again after flying 180 m south-west (on the left, `b6-grey-column-again.jpg`). Its
   texture looks like the doorway curtain. I could not place it exactly (the DLL's position readout wraps every 16-32 m).
   One possibility to check: the strong blizzard SFX 19703520/845001 drawn at its region's point 0,0,0 instead of
   following the camera. I have not proven this. A DS3 reference image of the snowfield would settle it, and I did not
   have one at hand.
4. **Snowfield blizzard region (168, 16.5, -207): not reached.** No-clip End-flights kept their direction when I turned
   the camera (a mouse turn of -124° changed the flight heading by 0°). Twice the flight went west or south-west instead
   of east, then the player fell under the map and respawned in the cave.

## Files

JPEGs in this folder:
- `a1-dreg-heap-menu-no-warp.jpg`
- `b1-weak-snow-outside-cave-1.jpg`, `b2-weak-snow-outside-cave-2.jpg`, `b3-inside-cave-no-snow.jpg`
- `b4-chapel-door-snow-curtain.jpg`, `b5-grey-column-far-view.jpg`, `b6-grey-column-again.jpg`

Scripts (in `Work\scratch\triggers-1130`, not pushed):
- `Trig.ps1`: helpers, BootT/EndT with the hash check
- `s1..s16.ps1`: the steps of this run
- `hitprobe\`: the DS3 hit-material probe
- `m50-arena.tsv`: the probe's triangle dump, 312k rows

## Next steps I suggest

1. Find out why the F1 Dreg Heap "Warp here" and "Fight" do nothing. Rows 10-16 cannot be reached any other way. With
   that fixed, Test A is a 5-minute job: Fight -> no-clip up 30 m -> no-clip off -> land on the material-49 floor.
   Control: the same from 30 m onto High Wall (Ctrl+Shift+2).
2. Find the grey column's SFX: list the placed SFX regions near the chapel and the snowfield, then compare with a DS3
   screenshot.
3. A per-triangle hit material decoder (shape key -> fsnp triangle data) would make it possible to check every safe
   floor offline after a build.
