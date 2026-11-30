# Slot 6c: Demon Prince fight, respawn, enemy moves (2026-11-30, content 1.0.851 / main 5bc594a)

The setup was content 1.0.851 with launcher 1.0.851. The test-menu DLL was the one copied from the launcher, SHA-256 `0C6DB19F78767209010E89666B708662632D229E23AC8B44AC9D36048B4F78A7`.
I did not press PLAY or Rebuild, and wrote nothing in the Steam folder.

**How damage was dealt:** every HP change in this report came from **ChrHp memory writes** (`Work\scratch\demon-1130\ChrHp`). Each demon was set to HP 1; no demon was hit by a weapon. The player's own deaths in C were also writes (player HP set to 0, after turning god mode off).
ChrHp's watch mode (`CHRHP_WATCH=s`) logs HP, animation and the 70001xxxx SpEffects at about 30 ms intervals.

## Summary

| Step | Expected | Seen |
|---|---|---|
| Load | the Dreg Heap loads (#384) | **pass**: Fight loads in about 30 s, both boss bars show |
| A1: Demon from Below to 1 HP first | dies normally | **pass**: HP 0, anim 10001; Demon in Pain gets 15204 + 15201 |
| A2: Demon in Pain to 1 HP (it was last) | plays 20002 and becomes the Demon Prince with beams | **fail**: stays at HP 1 with 15045/15200/15201/15204 and no 15202; anim 20002 never seen (the 30 ms watch logged only 3018 and 3004 in 6 s); no Prince and no end to the fight |
| B0: F1 Fight again | the fight resets | **pass**: both demons back at 8807/8807 |
| B1: Demon in Pain to 1 HP first | dies | **pass**: HP 0, anim 1010101; Demon from Below gets 15201 + 15204 |
| B2: Demon from Below to 1 HP (it was last) | plays 20003, becomes the Prince, uses fire orbs | **partial**: it revived. 15202 (HU_DONE, set by 20003's TAE) appeared and a "Demon Prince" boss bar replaced the two bars. But the Prince was **at 0 HP within about 5 s** (anim 10001), so I never saw fire orbs. The fight ended: boss music stopped and "Soul of the Demon Prince" was given |
| C1: death in a DS3 map (god mode off) | DS3 bonfire | **pass**: respawned in the Dreg Heap at a DS3 bonfire (coiled sword), not at an ER grace |
| C2: Leave DS3 run, then death in ER | Roundtable Hold | **pass**: Leave warped me to the Roundtable Hold, and the death respawned me there, with the rune stain at my feet |
| D: template-move lines | saved | `template-moves-4.txt` (from `Work\reports\enemy-port.tsv`; the porter logs had no such line) |
| D: in-game hits on a Corvian Villager and a Hollow Soldier | flinch, turn, attack, die | **not done**: the Corvian Villager spawned, walked (2000-2003) and attacked (3005) with no frozen pose. My automated swings missed it (it stayed at 444/444; the sheet shows the player swinging at air). I skipped the Hollow Soldier because the slot ran out of time |

## A: the Demon in Pain never revives

All the death-rule conditions of event 1030299024 hold on 11700801, but its revival (2003[18] anim 20002) never shows. See `probe.txt` (A2 lines):
```
A2+20s 11700801 hp 1/8807 anim a 1003014 ... fx[700015045,700015200,700015150,700015026,700015204,700015201,700015047]
```
- Condition chain: HP<=1, no 15205, no 15202, plus 15200, 15204, 15201 and 15045. All hold.
- Event 1030299024 is started in 1.0.851: event 0 line 229 `2000[00] (0, 1030299024, 0)`, from the dump `m11_70-851-events.txt` on the PC.

**Lead:** the Demon in Pain runs its moves in TAE section 1. Its animations show as 1003xxx (for example 1003014, 1003016, 1003017, 1003005), mixed with some 30xx. The Demon from Below runs in section 0 (3030, 3035).
The ported `c7108.tae` has both entries:
- 20002 with 80 events (the full revival, whose TAE sets 15202)
- 1020002 with only 14 events (a stub)

So for a character in that section, ForceAnimation 20002 may resolve to the stub, or to nothing. The Demon from Below's 20003 is in section 0, and its revival did play (15202 appeared).
Worth checking: which section the game uses for a forced animation on a character whose behavior variation is 1, and whether the porter should give 1020002/1020003 the section-0 revival TAE events (or name the section-1 ID in the event).

## B: the Prince dies as soon as it appears

After 20003 played (15202 on) and the boss bar became "Demon Prince", its HP stayed at 1/8807 and it died within about 5 s. In DS3, event 15005812 turns the revived demon into the Prince and the Prince fight starts from full HP.
Here nothing raised its HP, and something then killed it at 1 HP. Our five death-rule events all need "no 15202", so they should not have fired. Likely candidates:
- the ported 15005812 / Prince events (immortality turned off with the HP still at 1), or
- Elden Ring's own c9997 death handling.

I didn't chase this further. Next step: dump m11_70 events 1030298775 and 1030298842 and the Prince setup event (on the PC: `EvTool dump`), and watch HP right after 15202 appears.

The ChrHp probe lines from every stage are in `probe.txt`. Final state, B:
```
11700802 hp 0 anim 10001 fx 15043,15046,15047,15150,15200,15201,15202,15204,15207
```

## Log lines

```
11:23:13 menu: mouse down on Fight (Demon in Pain)
11:23:13 bosses: warp to Demon in Pain in The Dreg Heap (m50_00_00_00 as m11_70_00_00), request flag 1039292421
11:23:17 ds3 run: request flag 1039292421 cleared by the event after 3844 ms
11:31:06 menu: mouse down on Fight (Demon in Pain)            (B reset)
11:31:14 music: playing m500000001.wav for m11_70_00_00 boss BGM (flag 1039295100)
11:32:56 music: flag 1039295100 off ... fading out m500000001.wav   (B: the fight ended)
11:34:54 ds3 run: set request flag 1039292101                  (Leave DS3 run)
11:38:54 spawn: asked for c7140 NpcParam 71400000 ThinkParam 71409000 entity 1039295000
11:39:30 watch: 1039295000 moving: hp 444/444, a? 3005           (Corvian attacking)
```

## Housekeeping

- The save (.dksign + .bak) and GraphicsConfig.xml were backed up with SHA-256 hashes in `Work\scratch\demon-1130\6c` and restored at the end. **All 3 hashes match.**
- No game, me3, launcher, porter or input-script process is left running.
- New on the PC:
  - `ChrHp` watch mode
  - `EvTool bnd|tae` (lists BND files and TAE entries)
  - `6c\PHp.cs` (player HP read/write through WorldChrMan +0x1E508; the offsets are the same as r8probe HpWatch, from the community ER Cheat Engine tables)
  - `6c\SpawnHit.ps1`
