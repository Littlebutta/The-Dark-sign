# Enemy glitch round 3 — offline look at the c4373 / c7140 behaviour (2026-11-29)

I didn't rebuild anything or start the game (the plan changed before step 1). The save, GraphicsConfig and Mods\ER are untouched, so nothing needed restoring.
Data: vanilla `c4370.*` / `c4373.*` taken from the ER archives (`DarkSignPorter extract er`), DS3 `c6080.*` (`extract ds3`), and the built 1.0.753 `Mods\ER\chr\c7140.*`, regulation and HKS. Tool: `BehProbe` (source in `behprobe/`), HKLib + SoulsFormats.

## Headline

1. **"Used but missing" clips are normal in the vanilla template.** Vanilla c4373 (which uses the anibnd of base c4370, `RetargetReferenceChrId=4370`) has the same generic `c9997.hkx` graph. 4264 clip names, of which **3843 have no TAE entry and no hkx**. Ported c7140 has **3817**. **Every clip that is missing in c7140 is also missing in vanilla** (0 exceptions). c7140 has 26 clips that vanilla lacks (DS3's 701-710, 1701-1707, a001_001700, ...). This weakens #356's premise: in the working Leyndell Foot Soldier, those same clips are empty too.
2. **43000 is not a state the Corvians "sit in". It is the always-on bottom layer.** `a00N_043000` is played only by `BasisAnim_CMSG`, in state `BasisAnim` of `BasisAnim_SM`. That is **layer 0 of `Master_LG`** (useMotion False), and `Master_LG` is child 19 of `Master_Blend`. The real graph (`Master_Script`) is layer 1 above it, followed by `OverwriteAnim1..10`, `LipSync`. Its only entry is the wildcard event `W_BasisAnim`. **Vanilla c4370/c4373 also have no 43000 (no TAE, no hkx)**, and neither does DS3 c6080. So ChrProbe reading 43000 most likely means that it reads the basis-layer slot. It is not evidence of a frozen state.
3. **New lead: section offset.** All six chapel Corvians (19700414/417/420/421/432/433) use NpcParam **71400005**. That row has resident SpEffect **700005404, "Animation ID Offset 1"** (DS3's 5404, renumbered). In DS3 that offset makes the CMSGs pick section **a001**. c7140 has **no a001_000700** (DS3 c6080 doesn't have it either; DS3 has a000_000700, a000_001700, a001_001700). The graph has no section variable (no `*Offset*`/`*Section*` variable or event), so the offset is set engine-side. Whether ER honours 700005404, and what an ER CMSG does with a missing section clip, I couldn't settle offline. Cheapest test: in a regulation copy, drop 700005404 from 71400005 (or point the chapel Corvians at 71400000) and look at them again.

## a) a000_043000 … a005_043000

- `CustomManualSelectorGenerator 'BasisAnim_CMSG'`: m_offsetType=AnimIdOffset, m_animId=43000, m_animeEndEventType=None, m_enableScript=True, m_enableTae=True, m_changeTypeOfSelectedIndexAfterActivate=UPDATE, m_checkAnimEndSlotNo=1, m_replanningAI=Disable, m_rideSync=RideSync_Disable, m_userData=18546688. Generators: a000..a005_043000 (MODE_LOOPING clips, internal ids 138-143).
- Chain: StateInfo 'BasisAnim' (id 0) ← hkbStateMachine 'BasisAnim_SM' (start state 0) ← hkbLayer (layer 0, useMotion False) ← hkbLayerGenerator 'Master_LG' ← hkbBlenderGeneratorChild (weight 1, worldFromModelWeight 1) ← 'Master_Blend'[19] ← hkbModifierGenerator ← hkbScriptGenerator 'Modifier_Script' (onGenerate `Modifier_onGenerate()`) ← StateInfo 'Master' (id 2) ← 'CommonRoot'.
- Transitions in: wildcard `W_BasisAnim` (event 1132) into BasisAnim; wildcard `W_Master` (137) into Master. There are no other transitions.
- Vanilla c4373 and ported c7140 graphs are identical here (the diff of the dump is empty, apart from the chr name).

## b) 700 and 1700

| | CMSG | state / SM | events into it | CMSG fields | clips |
|---|---|---|---|---|---|
| 700 | `IdleUnique700_CMSG` | `IdleUnique700` (id 0) in `IdleUniques_SM`, inside `IdleUniques` (id 5, start state) of `IdleUnique_SM` | wildcards `W_IdleUnique700` (405), `W_Event0700` (438); from `IdleToIdleUnique1750` by `IdleToIdleUnique1750_to_IdleUnique700` (609) | AnimIdOffset, animEnd None, changeType SELF_TRANSITION, checkAnimEndSlotNo -1, replanningAI Enable, rideSync Disable | a000..a005_000700, LOOPING |
| 1700 | `TransToIdles1700_CMSG` | `IdleUniqueToIdle1700` (id 0) in `IdleUniqueToIdle_SM`, inside `IdleUniqueToIdle` (id 6) of `IdleUnique_SM` | wildcards `W_IdleUniqueToIdle1700` (415), `W_Event1700` (428) | AnimIdOffset, animEnd **FireIdleEvent**, SELF_TRANSITION, checkAnimEndSlotNo 1, replanningAI Enable | a000..a005_001700, SINGLE_PLAY |

Files: vanilla c4370.tae has 700 (Standard, **ImportsHKX from 30010**, loop) and 1700 (**ImportsHKX from 20010**), with no own hkx. c7140.tae has 700 (own, loop, 8 events), 1700 (own, 29 events) and 1001700 (a001), plus hkx a000_000700, a000_001700 and a001_001700 in c7140_div00. Missing in c7140: a001..a005_000700 and a002..a005_001700.

## c) NpcParam

| row | behaviorVariationId | animIdOffset / 2 | RetargetReferenceChrId | normalChangeAnimChrId | normalChangeTexChrId | other change ids | resident SpEffects |
|---|---|---|---|---|---|---|---|
| vanilla 43730000 (all 48 rows 4373xxxx alike) | 43700 | 0 / 0 | **4370** | -1 | 4370 | -1 | 5400, 90030, 90060, 90161, 90200, 5261, 13651, 5800, 13693 (+7080/7090/7100/7120 = area scaling) |
| mod 71400000-71400008 | 71400 | 0 / 0 | -1 | -1 | -1 | -1 | 5400, 7100, 90030 … 5800, plus per row: 01 700005020, 02 700005024, 03 700013113, 04 700013114, **05 700005404 (+ 06: 700005023)**, 07 700005406, 08 700005405 |

700005404/5/6 = DS3 "Animation ID Offset 1/2/3" (5404-5406). ER's SpEffectParam def has no animation-offset column, so the offset (if any) comes from the SpEffect ID through engine or common-script code. c7140.hks is event-only (Event20000-20059/30000-30029, W_Event30000/30002, W_Idle, W_DeathIdleDefault), with no offset logic.

## d) Vanilla anibnd

c4373.anibnd has 1 file and no TAE. c4370.anibnd has the TAE: 700 → hkx of 30010, 1700 → hkx of 20010, **no 43000**. div00-02 hold 363 hkx in all. c4370 + c4373 together: TAE 421, hkx 363. Ported c7140: TAE 447, hkx 396. The template's files all come from its own base c4370 (the reference chr). I found no third chr supplying them.

## e) c7140's 3,817 used-but-missing clips

- By section: a000 464, a001 543, a002 709, a003 681, a004 710, a005 710. 714 distinct IDs.
- Most common ranges (clips / distinct IDs / IDs DS3 c6080 has in section 0): 8000s 439/88/27, 1000s 427/75/8, 9000s 379/74/17, 20000s 347/60/3, 3000s 279/55/15, 0-999 186/35/12, 4000s 186/31/0, 10000s 184/36/10, 30000s 171/30/2, 13000s 169/34/0, 5000s 148/28/4, 7000s 147/29/2, 6000s 137/24/0, 2000s 127/24/6, 11000s 118/24/2, 15000s 94/17/0, 41000s 66/11/0, 14000s 65/11/0, 42000s 60/10/0, 40000s 55/10/0.
- Single IDs tie (most have all 6 sections): 30, 711-729, ...
- **Of the 464 missing in a000, DS3 c6080 has 33 in section 0:** 2130, 8000-8003, 8010-8013, 8020-8023, 8122, 8123, 8600, 8601, 9001-9003, 9310-9315, 9320-9325, 10020. These are DS3 Corvian moves that the porter didn't carry over (falls/ladder-type 8000s, 9300s). That could be worth a look in its own right. The other 431 DS3 doesn't have either.

## Files

`out3/`: clip-c4373.txt, clip-c7140.txt, clip43-c4373.txt (with layer fields), node-master.txt (Master_LG layers, Master_Blend children), tae-*.txt, miss-c4373.txt / miss-c7140.txt (every clip without TAE+hkx), top-c7140.txt, npc-fields.tsv. `behprobe/`: Program.cs + csproj (needs HKLib `Res\HavokTypeRegistry*.xml` next to the exe).
