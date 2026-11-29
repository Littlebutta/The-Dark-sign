# Enemy glitch round 4 — 700005404 swap test (2026-11-29)

## The in-game test did not run: a content rebuild started underneath it

At **16:32:14 local (23:32Z)** the launcher was started on this PC (not by my scripts). It self-updated 1.0.753 → **1.0.787** and began a full rebuild (port-weapons and port-maps, log `porter-port-*-20261129-163237.log`). The rebuild clears `Mods\ER\map`, `chr`, `event` and others first. My run began two minutes later (16:34:26), before I knew about it. As a result:

- The chapel map was gone, so the round-2 warp-spot maps had no directory to go into. The game booted (after one retry), but at the chapel all nine Corvians probed read **NOT LOADED**, in every probe. **Nothing about the Corvians can be concluded from this run.** The shots show nothing useful, so no JPEGs this round.
- The rebuild is still running (porter PIDs 4984/6024). I didn't touch it. It will install **1.0.787, which contains #356 (the nearest-move fallback Devin rejected)** and #355 (breakables).

### Restore
- Save (`ER0000.dksign` + `.bak`), both GraphicsConfig.xml copies, and `regulation.bin` were restored from `backup4` and match their hashes. `regulation.bin` is the 1.0.753 file again; the rebuild will replace it when it finishes.
- The 4 "mismatches" End4 reported were the round-2 test maps and `darksign_maps.tsv`, which didn't exist in `backup4` because the rebuild had deleted them. I cleaned that up by hand. I removed the three test maps my install had put in a freshly created `map\MapStudio` (the folder was empty before; the rebuild writes it later). I put the as-built 1.0.753 `darksign_maps.tsv` back in place of my test copy.
- I stopped my Elden Ring instance (it was still up after End4). F7Block is stopped and no input scripts are running.

## B) The test variant (ready for a rerun)

`Work\scratch\enemy-glitch-1129\reg4\regulation-no5404.bin` is made by `regset\RegSet.exe`. It is the 1.0.753 regulation with `spEffectID10` changed from 700005404 to -1 in **71400005** and **71400006**, the only 7140xxxx rows with it. No other file in the regulation changed. Runner: `EG4.ps1` / `Run4.ps1`. Note: this file only fits a 1.0.753 install. After 1.0.787 lands, regenerate it from the new regulation with `RegSet <in> <out> 71400000 71409999 700005404`, and redo the warp-spot maps with MsbPlace (chapel `c0000_9990=49.1,-63.72,-328.9,-53`, Archdragon `114.32,81.6,425.75,-135`).

## Supporting evidence I already had: ER does apply 700005404 as section +1

In round 2 (1.0.753), the Archdragon Giant Serpent-man **38140260** uses row **70400001**, which carries **700005404**. ChrProbe read its animation as **1003004**, i.e. **a001_003004**. A plain row would play a000. So the engine does turn the resident SpEffect 700005404 into animation offset +1, as DS3 does with 5404. That serpent fought normally because c7040 has its a001 clips.

The six chapel Corvians use 71400005 (700005404), so their forced 700 becomes **a001_000700**. c7140 has no file for that clip: no TAE entry and no hkx (DS3 c6080 has none either; DS3 falls back to a000). The graph's `IdleUnique700_CMSG` does name the clip (see D). So this is very likely the twisted, frozen pose: a state whose selected clip doesn't exist. The swap test above is the proof that is still missing.

## C) Other Corvians near the chapel (for the rerun)

From the built MSB (`round2/probe-out/msb-er.txt`), by distance from the chapel warp spot:
- On 71400005 (with 5404): 19700432 (3.4 m), 433 (3.5), 420 (7.9), 414 (9.5), 421 (13.5), 417 (14.6), 427, 416, 418, 440, 419, 424, 428.
- Without 5404: **19700491** (row 71400000, 16.9 m), **19700441** (71400000, 29.6 m), **19700467** (71400001, 32.7 m), 19700469 (71400002), 19700450 (71400000).
- With 700005406 or 700005405 (offset 3 or 2): 19700715 (71400007), 19700487 and 19700489 (71400008). Those would pick a003 or a002 clips, and c7140 has none of them for 700/1700.

Run4 already probes 19700491/441/467 next to the six.

## D) Graph check

- `IdleUnique700_CMSG` in the unmodified c7140 graph (from round 3, same 1.0.753 files): offsetType AnimIdOffset, animId 700. Generators in order: **a000_000700, a001_000700, a002_000700, a003_000700, a004_000700, a005_000700**. Only a000_000700 has a TAE entry and an hkx in c7140. `TransToIdles1700_CMSG`: a000..a005_001700; c7140 has a000 and a001.
- Other DS3 characters on rows with 700005404/5/6 (from the 1.0.753 NpcParam): ~95 rows over ~60 chrs. They include Hollow Soldiers (7006-7008), Carthus Swordsmen, Cathedral Knights, Lothric Knights, Black Knights, Serpent-men (7039/7040), Corvian Knight 71390002 (the round-2 chapel knight, which also never came), Farron Followers, Millwood Knights, Abyss Watcher 70860000, Pontiff 71130000, Gael, Midir and Nameless King. I couldn't check their graphs against their TAE this round: the rebuild had already emptied `Mods\ER\chr` (3 entries left). The check should be redone on 1.0.787. Any of these whose forced or idle moves lack an a00N clip for their offset would freeze the same way. Corvian Knight 19700401 (row 71390002, offset 1) is the next one to look at.
