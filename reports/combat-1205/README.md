# combat-1205: read-only data pull for "Fix enemy and combat issues from playtest"

Pulled on Devin's PC on 2026-12-05 from the mod built that afternoon (port log `porter-port-maps-20261205-135346.log`, Mods\ER files from 15:14) and from DS3's own files. I started no game, launcher or porter build, and wrote nothing under Mods\ER or the Steam folders.

| File | What it holds |
|---|---|
| log-lines.txt | Port log lines that match the requested words (room collision, the five chr numbers, Cinders, drops:, script item lots, goods:) |
| reports-lines.txt | goods-port.tsv for 2123-2126, enemy-drops.tsv lines naming them, and enemy-port.tsv for c5260/c3160/c3080/c1230/c3021 |
| params.txt | 3a-3e: cinder goods, cinder lots (MOD and DS3), NpcParam lock/camera fields (MOD, DS3, vanilla ER bosses), SpEffects |
| c1230-ds3-tae.txt / c1230-mod-tae.txt | `enemy-diag tae` on DS3 c1230.anibnd and MOD c7020.anibnd |
| c1230-hks.txt | DS3 c1230.hks constants and hand-overs, plus c9997.hks constants for c1230's SpEffect numbers |
| yhorm.txt | Yhorm's MSB part and collision h011010 (DS3 m39_00 and MOD m38_12), plus the slot's room collisions |
| giant.txt | c3021 vs c7085 TAE IDs by section, SpEffects 5406/12341/12345/12346, NpcParam SpEffect lists |
| dsa.txt | c3160 vs c7098 and c3080 vs c7091 TAE IDs by section, and the attack numbers the DS3 AI scripts name |
| events.txt | Converted events 13015810-12 and 13505310-11 next to the DS3 originals |
| torches.txt | Torch carriers' fire attacks (DS3 vs ported), fire-attack counts, torch weapon rows |

## Findings

1. **Cinders of a Lord: the lord's soul lot is gone.** In DS3 each boss cinder lot has a second lot that shares its flag and gives the boss soul: 2040+2041 Twin Princes, 2100+2101 Abyss Watchers, 2130+2131 Aldrich, 2170+2171 Yhorm. The port keeps only the first lot of each pair (900004200/4700/5000/5300, ItemLotParam_map, flags 1032290215/220/223/226). The next MOD row is a different boss's soul (for example 900004300 Rotted Greatwood), and no MOD lot gives those four lord souls. No MOD ItemLotParam_enemy row holds a cinder, and no DS3 NpcParam row names those lots, so the event script awards them. The cinder goods rows 4002123-126 are copies of template 1240: goodsType 1, isConsume 1, maxNum 1, rarity 2.
2. **Lock-on/camera.** MOD Dragonslayer Armour rows 70980000 and 70980001 have lockGazePoint0=240, lockGazePoint1=90 and lockCameraParamId 900003161. Yhorm 71290000 and all three Giant Slave rows (70850000-002) have lockCameraParamId 4600, the Troll template's LockCam. The other ported rows and the vanilla ER bosses I sampled have -1 throughout. Only 50 of the 7045 vanilla NpcParam rows use lockGazePoint0, and 44 use overlapCameraDmypolyId.
3. **Cathedral Evangelist c1230 → c7020.** DS3's c1230 TAE has no self-damage or self-kill event. Its SpEffects are 5450 (Wait for Event), 31, 35 and 30, all harmless. Its behaviours include "Self-centered time bomb" 730/731 and "Magic Trigger Range explosion" 800, but DS3 has no Bullet or AtkParam row for those three, so DS3 itself never uses them. c1230.hks is trivial (Event states only). Two of the DS3 NpcParam SpEffects, 5362 (poise damage level) and 30200 (allow charm), have no MOD copy (700005362 and 700030200 are missing). The MOD c7020 TAE carries the template's ER effects (5980, 5039, 46, 14270...) alongside DS3's 700000031. Lead: the self-burning charger the playtest describes may be a different DS3 enemy. A name search turns up "c1070_ explosion" (behaviour 299900740) and the Pilgrim Butterfly's "high-speed explosion".
4. **Yhorm.** The MOD part c7129_9000 keeps CollisionPartName h011010, the same as DS3, at the same position. In DS3, h011010's ReflectPlaneHeight is 3 m below him, which matches it being the arena floor. In the slot, h011010's draw/display groups are bit 6. It is not one of the slot's room collisions (h000021, h000022, h000025, h020010).
5. **Giant Slave c3021 → c7085.** Row 302101 runs section a003 through SpEffect 5406 (animIdOffset 3000000), and the port keeps that as 700005406. Some DS3 section moves are missing from the mod: in a002, 3025-3031; in a003, 1700, 3025, 3030, 3031, 3032, 3036 and 4100; in a000, 8010-8013.
6. **Dragonslayer Armour c3160 → c7098.** Every attack number the DS3 AI asks for (3000-3026, 3200-3203) is in MOD a000. DS3 a001 moves 3017, 3018, 3021 and 3022 are missing from MOD a001, and DS3 a000 moves 30/40/1100/1101/1210/2030/2041-2043/2130/8xxx/9000-9003/11010/11011 are missing from MOD a000. **Pilgrim Butterfly c3080 → c7091:** all 21 DS3 entries are present, and so are the AI attacks 3000-3003.
7. **Events.** The converted events are complete and initialised in the same order as DS3's. The thread can read the instruction-level differences in events.txt; for example, DS3's 2004[39] Set Character Animation State is replaced by a 0-second wait.
8. **Torches.** In DS3's params, Peasant Hollow and Hollow Manservant have no attack with atkFire>0, so their torch fire does not come from AtkParam_Npc. Farron Follower's 10 fire attacks keep atkFire in the port. All 575 ported copies of DS3 fire attack rows keep atkFire>0. No DS3 item lot gives the Torch 23000000. ER Torch 24000000 in the mod matches vanilla: 54 physical, 97 fire, no SpEffects.

Tools (scratch, not shipped): Work\scratch\combat-1205\{ParamDump,Ext,Hks,Lua}, plus the earlier EvDump, MsbDump and EGProbe tools. All of them read files through SoulsFormats (JKAnderson, soulsmods) and use the porter's own readers. Param definitions and row names come from Paramdex (soulsmods), and EMEDF instruction names come from DarkScript3 (AinTunez, thefifthmatt).
