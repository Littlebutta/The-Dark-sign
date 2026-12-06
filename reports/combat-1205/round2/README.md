# combat-1205 round 2: self-igniting Hollow, corpse-grub vs torch, cinders

Read-only pull on Devin's PC (2026-12-05), from the same mod build as round 1 (port log `porter-port-maps-20261205-135346.log`) and from DS3's own files. I started no game, launcher or porter build, and wrote nothing under Mods\ER or the Steam folders. I read Mods\ER files only by copying them into Work\scratch.

| File | What it holds |
|---|---|
| A-c1440-params.txt | DS3 NpcParam 144041/144040/144000 and their NpcThinkParam rows; BehaviorParam of variation 14400; DS3 SpEffects they name; DS3 Bullet and AtkParam_Npc rows; the MOD copies (NpcParam 70440006/005/000, think 70449040/041/000, BehaviorParam 70440, Bullet 69000470-484/657/658, AtkParam_Npc); the area-scaling SpEffects 7140/7540 (MOD) vs 7040/7440 (DS3) |
| A-c1440-ai.txt | 110050_battle (the battle goal of think 144040), every function with all its constants, DS3 and MOD |
| A-c1440-tae.txt | TAE events of 20005/20006 (the self-ignite moves) and 3000-3003/3007, DS3 c1100.anibnd (c1440 has none of its own) vs MOD c7044.anibnd |
| B-grub-torch-params.txt | DS3 grub NpcParam rows 218000/218001/218010/218110 and the MOD copies 70710000-004; DS3 Torch 23000000 and Follower Torch 23010000 (every field), vanilla and MOD ER Torch 24000000; SpEffects named torch/flame; SpEffects 401/403/404/5540/5700 in DS3, MOD and vanilla ER; searches for whatever applies 5540 |
| B-grub-ai.txt | DS3 218000_battle and 218010_battle, MOD 990018_battle (DS3's goal 218000 renumbered) and 218010_battle, every function with all its constants |
| B-grub-tae.txt | DS3 c2180 8600/8601/8602 vs MOD c7071 8700/20005/1008700, plus both files' full animation ID lists |
| C-cinders-goods.txt | MOD EquipParamGoods 4002123-126 every field; vanilla ER 1240 and Great Runes 191-197; goods that share sortId 204030 / sortGroupId 50 (vanilla and MOD); DS3 goods 2123-2126 |
| port-log-lines.txt | Port log lines naming c1440/144041/144040/c2180, plus the c1440/c2180 lines of enemy-ai.tsv and enemy-port.tsv |

## Findings

### A. Self-igniting Hollow (DS3 m35_00 c1440_0038, entity 3500238)

- **The mapping holds.** The part is MOD entity 45050238 in m45_05, NpcParam 70440006, think 70449040. The ported AI keeps DS3's test: `GetNpcThinkParamID() == 144040` became `== 70449040`, and the self-ignite branches still ask for 20005 (fn#12) and 20006 (fn#13).
- **The self-kill hit is ported.** DS3 20005 fires bullets with judges 750 (2.60 s), 751 and 752 (5.77 s). Bullet 1100752 hits with AtkParam_Npc 1100752: 375 phys + 375 fire, selfTarget=1. The MOD behaviours for variation 70440 point to bullets 69000471-473, which name AtkParam 1100750-752. MOD 1100752 keeps selfTarget=1 and 375/375.
- **TAE differences on MOD 20005.** It adds JumpTable 49 and 8 over 0-100 s and drops DS3's JumpTable 51 (2.47-5.80 s) and event 792 (5.73 s). It keeps SpEffect events 700000035/700005904 and the three bullet events. Those bullet events' bytes 16-19 read FFFF0000 in DS3 and 0000FF00 in the MOD.
- **Area scaling is probably not the cause.** MOD 70440006 has ER's Tier 15 scaling, 7140 (maxHpRate 6.563, physics/fire attack rate 3.53), where DS3 had 7040 (maxHpRate 1.6, attack rate 1.426). The hit scales up with the HP: DS3 does about 1070 damage to about 141 HP, the MOD about 2650 to about 578 HP. Both are well past lethal on paper. I first suspected scaling; this arithmetic rules it out as the main reason.
- **Still open:** whether ER applies selfTarget on an NPC bullet hit the way DS3 did, and what DS3's JumpTable 51 and event 792 do inside 20005. A 2-minute AI/param swap test (see the swap tools from 11-28) would settle it.
- The other MOD SpEffects on 70440006 (5400, 5362, 90000-90300, 5261, 7540) have no noDead.

### B. Corpse-grubs don't react to torch fire

- **The reaction chain in DS3.** Moves 8600, 8601 and 8602 (and 2008600/2008601) put SpEffect 5540 "NPC - Maggot Removal with Fire" (6 s) on the grub. Both grub AIs check `HasSpecialEffectId(TARGET_SELF, 5540)`, then `RegisterTriggerRegion`/`ClearSubGoal` with a 30 s timer. No AtkParam, Bullet or SpEffect row applies 5540, and neither c2180.hks nor c9997.hks names 8600. So the fire hit picks those moves through the behaviour graph.
- **Lead: SpEffect 5700 is lost.** Every DS3 grub NpcParam row carries SpEffect 5700 "_c2180 maggots for special damage assessment" (spEffectId5). It is an all-default marker row: apart from its ID it matches 30000 except for one disable flag. The port drops it. MOD 70710000-004 have no 700005700, and the MOD has no 700005700 row. The rule that drops it is `ChrEffects.NpcEffectWanted` (Porter src DarkSign.Porter\Enemies\ChrEffects.cs, line 556). That rule keeps an NpcParam effect only if it shows a visual, chains, heals or damages, changes damage rates or offsets animations, or if an AI script checks it (AiSpEffectIds). A marker that only the engine or the behaviour graph reads, like 5700, matches none of those. This is a systemic gap and may hit other DS3 marker effects the same way.
- **The moves moved.** The MOD c7071 (template c2041 Kindred of Rot Larva) has no 8600-8602. 700005540 is on 8700, 20005 and 1008700, and 8700 carries DS3 8600's events (500/113 and the 5540 window), merged with the template's own events. The ported AIs check 700005540, so the AI side lines up. What will play 8700 on a fire hit in ER is the template's behaviour, not DS3's.
- **The torches.** DS3 Torch 23000000 has resident SpEffect 401 (an empty row) and no spEffectBehaviorId. DS3 403 "Torches (for enemy sensing)" exists but no torch row names it. The ER Torch 24000000 (resident 415) is unchanged in the mod. No torch param applies 5540 directly, which fits the reaction coming from the fire damage hitting the grub, not from the torch itself.

### C. "Can't carry more" on the second cinder

- Each cinder lot gives a different goods ID: Abyss Watchers 4002123, Aldrich 4002124, Yhorm 4002125, Twin Princes 4002126. So the second pickup is not a duplicate of the same ID.
- MOD 4002123-126 are identical except iconId: maxNum 1, maxRepositoryNum 1, goodsType 1, isConsume 1, sortId 204030, sortGroupId 50. They are copies of ER 1240 (Shabriri Grape) with these changes:
  - maxNum is 1 where 1240 has 99/999.
  - enable_live/white/black/gray/multi are 1.
  - vagrant* are 0 where ER has -1.
- Great Rune 191 uses goodsType 15, isOnlyOne 1, refCategory 2. ER has no row 197.
- 67 MOD goods share sortId 204030 (all DS3 key items). In vanilla ER only 1240 has it. 106 vanilla rows share sortGroupId 50, so sortGroupId alone is not a carry cap.
- **Lead (not proven):** the identical sortId plus maxNum 1 across distinct IDs. One in-game check would test it: give 4002123-126 their own sortIds, or maxNum 99, and pick up two cinders.

Tools (scratch, not shipped): Work\scratch\combat-1205\{ParamDump,Ext,Hks,Lua} and r2\block.ps1, plus round 1's EvDump/EGProbe. They read through SoulsFormats (JKAnderson, soulsmods) and the porter's own readers (BehaviourScript, HksChunk, enemy-diag tae). Param definitions and names come from Paramdex (soulsmods).
