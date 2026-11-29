# Map-placed enemy glitch, round 2 (2026-11-29, content 1.0.753, nothing rebuilt)

Devin's report: map-placed enemies have twisted bodies, look frozen and never attack. F1-spawned enemies of the same kinds were fine in round 1.

## Short answer
1. **The event scripts are ported 1:1.** Every DS3 instruction that names these enemies (or their groups) is in the ER event files, with the same forced animation IDs and the same AI on/off logic. Only the IDs are moved. Nothing is missing or added.
2. **Every forced animation ID has a TAE entry and its own hkx clip** in the ported chr (c7039, c7040, c7140, c7139, c7132). None of them is an import, and the behbnd names each of them.
3. **In game, the Corvian villagers by the Ariandel chapel sit in animation 43000 the whole time.** Their script asks for 700/701. c7140 has **no TAE entry and no hkx file for a000_043000**, but its behbnd graph names it. c7140's behbnd is a big generic graph (4264 clip names, paths under `Model\chr\c9997\...`, 3817 of them with neither a TAE entry nor an hkx). The other 5 chrs have 0 or 1 such clip. **This is the strongest lead for "twisted, frozen":** a state whose clip doesn't exist. I could not tell what puts them in 43000; the events never request it.
4. **Archdragon Peak serpent-men DID react** once I came close: animation IDs changed (2300, 2003002, 1003004), and one of them (38140263) died (hp 299 -> 0, anim 10001). My injected attacks swung this time, at least the first one. Before I came close they sat in anim 0 (c7039) or 20 / 1000020 (c7040, AI off by script, as in DS3).
5. **c7040 (Giant Serpent-man) has no idle clip at all:** no TAE entry and no hkx for a000_000000, although its behbnd uses it. An enemy that the script holds with AI off would sit in a missing clip. This matches round 1 (it "spawns standing still, odd detached shadow blob").
6. The Consumed King's Garden serpent-man (DS3 3000651 -> ER 45010651) has **no event instructions at all** in DS3 or ER, so its state can't come from scripts. In game its animation field read -1 (does nothing) the whole time, but my moved landing point did not put me next to it (shots show a High Wall door). Not seen, only probed.

## Part A: game (round2 shots, `sh2-*.jpg`)
I moved the map-warp landing point `c0000_9990` next to the enemies in copies of the built maps (MsbPlace) and made Archdragon row 9 in a copy of `darksign_maps.tsv`. God mode on, no-clip off, "enemies ignore player" OFF. Per spot: 3 view shots, walk in 2 steps, lock-on, 3 LClick + 3 strong attacks, ChrProbe (memory read: hp, animation field, SpEffects) 3 times.

| Spot | Enemies probed | What happened |
|---|---|---|
| Archdragon Peak `ap-` (ER m38_14) | 38140263/266/267 (c7039), 38140260/261/262 (c7040), 38140269 (c7039) | Camera faced a wall, so the enemies are mostly off screen (`ap-a2`, `ap-hit-2/3` show a figure at the right edge). Start: c7039 anim 0, c7040 anims 1000020 / 20. After the approach: 38140263 **hp 0, anim 10001** (killed), 266 anim 2300, 269 anim 2003002, 260 anim 1003004 (all moving/attacking). `ap-after` = a big fire blast on the player. **These reacted normally.** |
| Ariandel chapel `pw-` (ER m19_70) | Corvians 19700414/417/420/421/432/433 (c7140), Corvian Knight 19700401 (c7139) | All 6 Corvians **anim 43000 in all 3 reads** (before, after walking in, after attacks); hp unchanged; they moved 1-4 m. None attacked. `pw-after`: a hunched long-haired Corvian right next to the player, not attacking. Knight 19700401: anim 1030001 all 3 reads, hp unchanged, didn't come. |
| High Wall slot `hw-` (ER m45_01) | 45010651 (Garden serpent, c7039) | Landed indoors at a door (the move didn't put me there). Enemy anim -1, hp 299/299, never changed. Not seen. |

Lock-on picked targets at Archdragon and the chapel. LClick made the player swing (`ap-lc-1`, `hw-lc-1`). Strong attacks didn't. No crash. DLL log: 3 warps logged, no errors (`dksign_testmenu.log`). The F1 menu doesn't show animation IDs; ChrProbe gave them.

## Part B: probe (EGProbe, `probe-out\`)
Built from main f00a4ea (Release).
- `ev-ds3-m32.txt` / `ev-er-m38_14.txt` (Archdragon, 41 serpent-men): DS3 `common_func` 20005119/20005120/20005110/20005132/20005140 = **AI off until the player is in a trigger area / within 4-20 m / hits it, then AI on**; 20005190 = SpEffect 99006 until triggered; 20005205 (3200225, 3200226) and 20005213 (3200210) = gravity off + map hit off + **loop 701 (700), then 1701 (1700)** on trigger; 20005111 = 3003 / 3010 on trigger; 13205260 = six serpents AI off until c1390_0045 (3200269) reaches AI state 3. ER: the same, called as 1038291060 etc. Areas 32022xx -> 38142xx exist in the ER map. SpEffect 3710 -> 700003710. `Character Damaged By` -> `IF Damage Type`.
- `ev-ds3-m45.txt` / `ev-er-m19_70.txt` (Ariandel, 133 enemies): same 1:1. The Corvians use 20005201 -> ER 1038291009 (e.g. `19700414, 700, 1700, area 19702440`); the Knight uses 14505400 -> 1030294141 (`19700401, 30001, 20001, 19702401`). Forced anim counts match exactly (c6080/c7140: 700 x15, 701 x8, 702, 703, 705, 707, 708 ... 1700-1707, 3015, 3016, 20000).
- `ev-ds3-m30.txt` / `ev-er-m45_01.txt`: 3000651 / 45010651: **0 instructions**.
- MSB (`msb-ds3.txt`, `msb-er.txt`): DS3 3000651 Think 139000, NPC 139050, walk route `walk_route_c1390_0001_2168`, BackupEventAnimID -1, UnkT84 1. ER 45010651 Think 70399000, NPC 70390004, the same walk route (PatrolInfo with 4 points exists in ER), BackupEventAnimID -1, ChrActivateCondParamID 0, EntityGroupIDs all 0. Archdragon serpents: group 3205701 -> 38145701 (giants also 3205290 -> 38145290).
- `tae-er.txt`, `tae-er-2.txt`: all forced IDs present (Standard, ImportsHKX False, own hkx in div00/div01, named in behbnd). Missing: c7040 anim 0; c7140 43000; c7139/c7143 have no 700/1700 (not used on them).
- `missing-clips.txt`: behbnd clip names without TAE+hkx: c7039 0, c7040 1 (a000_000000), **c7140 3817 of 4264**, c7139 0, c7132 0, c7143 0. `behstr-c7140-43000.txt`: the c7140 graph holds a000..a005_043000 clips with `Model\chr\c9997` paths.

## Suggested next step
Find where c7140's behbnd comes from in the porter (a generic/template graph instead of DS3 c6080's own) and what enters state 43000 (NpcParam/think idle, or the graph's default state). Separately, give c7040 its a000_000000. Then retest the chapel Corvians and an Archdragon giant (warp spot files are in `probe-out`).

## Files
`sh2-ap/pw/hw.jpg` (all shots of a spot on one sheet), 27 single JPEG shots, `run2.log` (with ChrProbe lines), `dksign_testmenu.log`, `probe-out\` (probe output, EGProbe source + README, EG2.ps1/Run2.ps1).
Restore: game closed; save pair, GraphicsConfig, the 3 map files and darksign_maps.tsv restored from `Work\scratch\enemy-glitch-1129\backup2`, **SHA-256 check 7/7 OK**. F7Block stopped. No input scripts left running.
