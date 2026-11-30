# Demon Prince fight check, 2026-11-30 (launcher and content 1.0.839, main 63246a2)

## Result

**The fight could not be tested.** Every warp into The Dreg Heap (m50_00_00_00 in the m11_70_00_00 slot) froze the game on the loading screen. This happened three times out of three: Fight twice, then Warp here once. The test menu side worked. The click registered, the warp request was set, and the map event cleared it. After that the game stopped responding, with one thread spinning at 100% CPU. A control warp to High Wall (Ctrl+Shift+2) in a fresh session loaded normally. So the freeze happens only on this map, with this build.

That leaves the demon questions unanswered: whether both demons die at 1 HP, which one revives, whether the movesets differ and whether the fight ends.

## Build

| | |
|---|---|
| Launcher | 1.0.839 (self-updated from 1.0.837, release built from 63246a2) |
| Content | full Rebuild content, port-weapons 18:42, port-maps 1:13:24 (finished 03:17 local / 10:17Z), 16 maps, validation 0 FAIL / 56 WARN |
| Test menu DLL | carved from the 1.0.839 launcher exe: `Tools\Dlls\dksign_testmenu.dll`, 1148928 bytes, SHA-256 `61DBCBC317CD9938EDC14E58FBBF04FE85528BF65833DB54529D7547705A55FF` |
| Mods\ER | event 18, map 7637, cutscene 75, darksign_bonfires 78, darksign_music 52 files |

Porter log for this map: the death rules were read and attached.

```
death rules: 3 dies-at-1-HP and 13 death-animation rules read from DS3's /action/script/c9997.hks; 2 immortal characters carry them (m50_00_00_00 2)
enemies: boss Demon in Pain (entity 11700801) -> Demon in Pain (c7108, ported DS3 character)
enemies: boss Demon from Below (entity 11700802) -> Demon in Pain (c7108, ported DS3 character)
m11_70_00_00 (from m50_00_00_00): 68/68 events, 1447/1475 instructions converted, 28 no-ops, ...
```

## Steps

1. **Fight, try 1.** God mode was on. Path: F1 > DS3 run > The Dreg Heap > Fight, with the click held 110 ms. The button is now full-size and the Dreg Heap row responds, so the 1.0.831 dead-click bug is fixed.
   ```
   07:53:18 menu: mouse down on Fight (Demon in Pain)
   07:53:18 menu: mouse up on Fight (Demon in Pain)
   07:53:18 bosses: warp to Demon in Pain in The Dreg Heap (m50_00_00_00 as m11_70_00_00), request flag 1039292421
   07:53:18 ds3 run: set request flag 1039292421
   07:53:23 ds3 run: request flag 1039292421 cleared by the event after 4844 ms
   ```
   The request flag is **1039292421**, not 1039292418 as the brief expected. The event did pick it up.
   The game then stayed on the loading screen (`2-fight-hangs-loading.jpg`). For more than 2 minutes the window was "not responding" and working memory sat at 14.8 GB. The log wrote nothing after 07:53:23.
   During the hang, a read-only memory probe (ChrHp, below) found both demons loaded with full HP 8807/8807. Their SpEffects:
   - 11700801 carries 700015045 (BEAM, Demon in Pain) and 700015200.
   - 11700802 carries 700015046 (BIT, Demon from Below) and 700015200.

   The map's characters, and the NpcParam SpEffects the revival rules need, were therefore in memory. The freeze comes after that.
2. **Fight, try 2** (game restarted): same log lines at 07:57:46, flag cleared after 3828 ms, then the same freeze. Memory was 6.9 GB this time and stayed flat. One thread used 100% CPU the whole time. Instruction-pointer samples of that thread:
   - `eldenring.exe+588F03` in 34 of 40 samples
   - `+588F05` in 2
   - `+588F0F` in 1

   So it is a tight loop in the game's own code, not a crash. No crash event was logged.
3. **Warp here** (game restarted): the same freeze (`3-warp-here-hangs-loading.jpg`). The hot thread was again in `eldenring.exe+588F03` (24 of 30 samples; others +588826, +588F0F, +591978).
   ```
   08:02:10 menu: mouse down on Warp here (The Dreg Heap)
   08:02:11 maps: warp to The Dreg Heap (m50_00_00_00 as m11_70_00_00), request flag 1039292213
   08:02:14 ds3 run: request flag 1039292213 cleared by the event after 3812 ms
   ```
   Per the brief, I stopped the fight test here.
4. **Control** (fresh session): Ctrl+Shift+2 to High Wall loaded at once and the window stayed responsive (`4-control-high-wall-loads.jpg`).

## Likely cause and suggested next step

Since 1.0.831, the last build where the Dreg Heap loaded (see reports/triggers-1130), these commits touched this map:
- #374 adds death-rule events to m50's map script.
- #371 ports unseen characters on the invisible dummy.
- #372 adds the no-fall-damage floors.

The hang is in a loop during map load, after the characters exist. That fits a map-script or MSB problem better than a test-menu one.

The cheapest way to split this is an A/B test of single files in Mods\ER, on content 1.0.839 (I did not run it, because the brief said to stop):
1. Swap in `m11_70_00_00.emevd.dcx` from an older build. There are copies from 11-22/11-23 in `Work\scratch\modsER-backup-20261124\event\` and `Work\scratch\dsmaproot\...`, but they predate other event changes, so a better source is a porter run of main with #374 off.
2. If the map still hangs, swap the m11_70 MSB in the same way.

Whichever swap stops the hang names the commit to fix, at the generator level, so the fix covers every map it touched.

## Housekeeping

- The save (ER0000.dksign + .bak) and GraphicsConfig.xml were restored from `Work\scratch\demon-1130\backup`, and all three SHA-256 hashes match.
- No game, me3, launcher, porter or input-script process was left running.
- I did not press PLAY or Rebuild after the build, and wrote nothing in the Steam folder.
- The previous test-menu DLL is kept as `Work\scratch\demon-1130\dksign_testmenu.dll.bak-20261130-0025`.
- Full DLL logs of each try are in `Work\scratch\demon-1130\try1..try4-*.log`, with the RIP samples in `try2-hang-rip.txt`.
- New tool: `Work\scratch\demon-1130\ChrHp` is ChrProbe (night-1129) plus an optional `id=hp` write for offline tests. Its offsets come from TestMenu/src/spawn.c, which credits fromsoftware-rs (vswarte et al.) and EldenRingTool (Nordgaren / kh0nsu). In this run it was only used to read.
