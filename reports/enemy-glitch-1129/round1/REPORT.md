# DS3 enemy glitch observation, 2026-11-29 (content 1.0.753, nothing rebuilt)

Where: F1 > Spawn enemies (Dark Souls III list), one at a time, in the Deacons arena (map warp Ctrl+Shift+7). God mode on, no-clip off, **"Enemies ignore player" OFF** (the default) for every run.
I left the save's own spot (a snowy hall with Sister Friede attacking) and High Wall (a map hollow kept attacking), because the extra enemies made the shots impossible to read.
Shots: `eN-<enemy>-idle-1..2`, `-walk-1..4` (walking at it, ~10 s), `-atk-1..4`, `-hit-1..4` (lock-on + 4 injected strong attacks), `-after`. `sheet-<enemy>.jpg` = all of one enemy on one page.

**Damage could not be judged:** the injected strong attacks don't make the player swing, so no enemy HP ever changed (DLL watch log). "Takes damage" below is "not tested".

| # | Enemy (F1 entry) | What I saw |
|---|---|---|
| 1 | Serpent-man - Dagger - Archdragon Peak (c7039, hp 299) | Model looks whole: hunched, ragged cloak, long thin arms, two curved blades. Not stretched or spiky, no T-pose. Moves, chases, attacks and hits the player (blood). Damage not tested. |
| 2 | Giant Serpent-man - Chainaxe (c7040, hp 1711) | Spawns standing still, facing away (stays like that until I walk up; its shadow on the floor is an odd detached blob). Then it engages normally: walks, swings a chained axe and hits. Big cloaked model looks right. Damage not tested. |
| 3 | Serpent-man Summoner (c7038, hp 265) | Stays in one place (~15 m away) and casts: gold and dark sorcery bursts reach and hit the player. Model seen only far away (`e3-serpent-summoner-seen.jpg`): an upright hooded figure, nothing visibly wrong. Lock-on didn't pick it at that range. |
| 4 | Millwood Knight - Earthseeker - Ariandel (c7143, hp 828; the only Millwood entry) | Looks right: dark cloaked knight with a great axe. Engages at once, does ground-smash attacks (dust cloud, player knocked into the air), chases. No visible model glitch. |
| 5 | Farron Follower - Torch - Ariandel (c7132, hp 693; the only Follower entry, no Sabre) | **Run 1 (spawned near the arena steps): fell straight through the floor at once** (falling animation, y -2.9 -> -35 -> -627, "died" at hp 0, kept falling to y -2501). **Run 2 (arena centre, `e5b-`): stays up and attacks, but its body is almost never visible** (only a pale hood shape right in front of the player under the lock-on bar). Its torch fire comes out as **long flame jets sideways, left and right**, across the whole screen, not at the player. Hits the player. |
| 6 | Corvian Knight - Rapier - Ariandel (c7139, hp 852) | Engages and attacks with the rapier (player bleeds). Model reads small and balled-up with long thin legs, but it may just be its crouched pose. **The DLL watch reported it "still" at one spot the whole time while it was clearly fighting.** **After "Clear enemies spawned from this menu" logged "Cleared 1 spawned enemy (killed)", a pale crouching Corvian was still alive and attacking during the next (Lothric Knight) run** (`e7-...-atk-1`, `-hit-3`). |
| 7 | Control: Lothric Knight - Sword - High Wall (c7025, hp 1084) | Looks normal: red cape, sword, shield. Walks in, attacks, causes blood loss. Fine, as expected. |

Other notes
- F1-spawned enemies here appear 5-15 m from the player, often to the side or behind, not straight in front.
- The DLL's x/z position reads wrap every 16 m (known), so the watch positions are unreliable for distance.
- No crash. The me3 log has no ERROR lines. The F1 log has no crash/error/fail lines.

Files in this folder: 133 JPEG shots, 8 sheets, `dksign_testmenu.log` (F1 log of this session), `me3-2026-11-29_13-55-46.log`.
Restore: game closed, save pair + GraphicsConfig restored from `Work\scratch\enemy-glitch-1129\backup`, SHA-256 check 3/3 OK (whole Saves folder also copied there). F7Block stopped (the one still running from 10:17 was stopped too). No input scripts are left running.
