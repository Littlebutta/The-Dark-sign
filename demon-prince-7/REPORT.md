# Slot 6j: Demon Prince and kneel re-check on content 1.0.857 (main 01fdfbf), 2026-11-30 21:42-21:57Z

Game run with Devin's save and GraphicsConfig (RT MAX), F7Block on, god mode on. Restore: save, .bak, GraphicsConfig and the Firelink map (swapped once to land in front of the Fire Keeper) all hash-checked, 4 files, 0 mismatches. Nothing left running. HP reads and writes by `ChrHp` (night-1129 ChrProbe + HP write); `probe-6j.txt` has every reading.

## 1. Warp into the Dreg Heap (F1 > DS3 run > The Dreg Heap > Warp here)

- **Landing: PASS for place and ground.** The player lands in the first bonfire room at the top (the ruined room with the arch), standing on the floor.
  - Port log: `note: start: c0000_0002 (DS3 entity 5000971) at 63 215 258; ... boss fight start areas kept clear: 5002800, 15005801`.
- **No boss bars: FAIL.** A **"Demon in Pain" health bar shows** at the bottom of the screen right after the landing (shots `j6-land-1/2`).
  - The two demons are not near: probe positions differ, and their animation field is -1 (idle).
  - No Demon music: the DLL log only shows the Firelink music fading out.
  - So the bar comes from a boss-bar event that runs on map load, not from the fight start region.

## 2. Below killed first, then Pain to 1 HP (F1 Fight)

- The fight loads: both demons at 8807/8807, fighting (anims 3017/3020), with fx 700015025/700015026 and 700015050.
- 11700802 (Demon from Below) set to 0 HP: plays 10001 (death), gains 700015043, 700015047, 700015100, 700015204, 700015207.
- At the same time 11700801 (Demon in Pain) gains 700015047, 700015204, 700015201.
- 11700801 set to 1 HP at 14:49:48 (anim 1003015). Within 10 s it is at **0 HP playing 1010001** (death, section a001).
  - It has 700015202 and 700015207, the two effects DS3's 20002 entry applies at 0.0-0.1 s and 0-21 s.
  - **It never plays 20002 / 1020002, HP never comes back to 8807.**
  - At about 20 s the game shows **"Soul of the Demon Prince x1"** and a "Demon Prince" name: the fight ends as won.
  - 700015207 is gone by +24 s. **No revival: FAIL.**

## 3. Reset (Fight again), Pain killed first, then Below to 1 HP

- 11700801 set to 0: death 10001.
- 11700802 set to 1 HP at 14:52:56. HP right after 15202 appears (the next reading, +2 s): **0/8807, anim 10101** (death).
- Fx 700015202 and 700015207 are present again. At +20 s (reading +27 s): still 0/8807, anim 10101.
- **No 20003, no refill to 8807, no fire orbs: FAIL**, the same as order 2.

So on 1.0.857 the last demon dies: the revival's start effects (15202, 15207) are applied, but the 20002/20003 move doesn't play, and HP doesn't return.

## 4. Port log

- The c7108 section-fallback line: **not in the 1.0.857 port-maps log or the port-weapons log** (`grep "section fallback"` finds nothing). So N = 0, or the note isn't printed. #388's change is in this build (01fdfbf has 47c9a94).
- The only c7108 lines: `enemies: boss Demon in Pain (entity 11700801) -> Demon in Pain (c7108, ported DS3 character)` and the same for 11700802. The second also says "Demon in Pain" (one model for both).
- Ordinary enemies chaining / breaking off attacks: not checked this slot (time went to 2 and 3).
- `held player poses: 1 line(s) no longer wait for an animation that ends in a held pose (69070 90250 90270 90280 90290 91010 91011 91013)`.

## 5. Kneel re-check (#387): **PASS**

- Steps: land in front of the Fire Keeper (map warp point moved there in a copy of the map, restored after), talk, Level Up, close the Level Up screen (Q), close her menu (Q).
- The player stands normally 0, 5 and 15 s after the menu closes (shots `j6-fk-4..6`).
- Flags (`fk-flags.txt`): 996, 997, 999 go ON at 804.4 s.
  - **1030290998 now goes ON at 804.7 s** (event 1038291042 line 29). On 1.0.839 it never changed.
  - Then 996, 998, 997 go off at 804.9 s.
- The kneel pose itself was not caught on a still (the shots were taken before and after the menu), but the flags show the full sequence ran and the player is up.
