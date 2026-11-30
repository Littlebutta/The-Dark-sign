# Test build for 2026-11-29 evening (content 1.0.792)

**Installed:** content build 1.0.792 (release launcher-v1.0.792, main fa42c2a, includes #357 and #358).
The launcher shows `v1.0.792` and "content build 1.0.792". Build id 61AD7B38...B2CB35. Mod code 4AA004B3.

**Finished:** 01:53:29Z on 2026-11-30 (18:53 Denver). Rebuild started 00:39:22Z: weapons 18:20, maps 1:14:06 (74.1 min in all).

## Timeline
- 23:23Z: safety check. Game, launcher, porter and F7Block were not running.
  Fog round 7 had not restored its files: 46 of the 49 files in `night-1129\backup7` differed
  (saves ER0000.dksign + .bak, GraphicsConfig.xml with RaytracingQuality MAX changed to DISABLE,
  the m38_10 test map and 42 fog gparams). backup5, backup6 and backup7 held identical copies.
  I restored all 46 from backup7 and hash-checked: backup6 and backup7 both 0 differences.
- 23:32Z: the enemy-glitch investigation had pushed `round3/REPORT.md`, so I started the rebuild early (launcher self-updated to 1.0.787).
- 00:38Z: stopped the 1.0.787 rebuild during its maps step, on request, to take 1.0.792 instead. Launcher self-updated to 1.0.792 and the rebuild started again from scratch.

## Rebuild errors and warnings
- port-weapons validator: **3554 errors, up from 3020** in every earlier build (#358 movesets, most likely).
  By kind (validate-mod.txt): 2846 "plays the file of N, which c0000_a9x doesn't have"; 401 "TAE plays its own animation but
  c0000_a9x has no file with that ID"; 283 sound events missing from cs_main.bnk; 20 swings without a hitbox; 3 bad event times.
- port-weapons: 4 of 454 armour models failed, 2 effects not converted (700014, 738204); 0 of 286 weapon models failed.
- port-maps: 0 ERROR lines; 56 WARN lines (53 in 1.0.753). These are the known kinds: run start far from collision, enemies with no collision under them,
  63 object models not converted, behaviour scripts not read.

## PC state at the end
- Game, launcher, porter and F7Block are not running.
- Saves (ER0000.dksign + .bak) and GraphicsConfig.xml match backup7 (Devin's originals); the rebuild did not change them.
