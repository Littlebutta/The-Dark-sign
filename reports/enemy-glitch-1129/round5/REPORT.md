# Enemy glitch round 5: content 1.0.792 (incl. #357), 2026-11-30

I tested on the installed content 1.0.792. I didn't rebuild or update anything and changed no mod files. The game ran from 20:49 to 20:59 local (about 10 minutes).

## 1. enemy-port.tsv (1.0.792)

- **45 chrs** have the note "clips the behaviour plays that the template had from another character's files".
- **0 chrs** have "behaviour clips with no animation: left as they were".
- **c6080 Corvian Villager → c7140** (template c4373): "clips the behaviour plays that the template had from another character's files: 17 DS3 moves of the same ID given their own file (a000 x17 (8000,8001,8002,8003,8010,8011,...)), **394 section clips play DS3's base move of the same ID**; 3406 have no DS3 move of their ID and stay empty: a000 x447 (30,40,100,711,712,713,...) a001 x498 (30,711,712,...) a002 x620 (0,30,40,711,...) a003 x601 (30,40,711,...) a004 x620 (0,30,40,711,...) a005 x620 (0,30,40,711,...)". The same row also says: "7 template moves that borrowed another clip given DS3's own (700,1700,3002,3003,3004,3018,3019)", "20 DS3 poses and map-script moves added (701..710,1701..1707,20002,30000,30002)" and "267 are the nearest DS3 move in place of a template move DS3 has no match for".
- **c1391 Giant Serpent-man Chainaxe → c7040** (template c4910): "clips the behaviour plays that the template had from another character's files: 1 have no DS3 move of their ID and stay empty: a000 x1 (0)". It also says: "30 are the nearest DS3 move in place of a template move DS3 has no match for" and "4 template moves that borrowed another clip given DS3's own (700,701,1700,1701)".
- Offline reading: the "394 section clips play DS3's base move" note means a001..a005 clips that have a DS3 a000 move of the same ID now get that move. That covers the round-4 lead (Corvian a001_000700 with no file). Both rows still have "nearest DS3 move in place of a template move" counts (267 / 30). That is the nearest-move fallback Devin objected to (his 23:20Z message). Those moves don't play the DS3 move of their own ID.

## 2. Game

### Chapel Corvians: not observed (no conclusion)
- **The F1/hotkey warp to the Painted World didn't move me.** Ctrl+Shift+4 logged `hotkey: warp to a ported map (flag 1039292203): set` twice, but my position stayed at perf `-8.1 3.4 -6.1` in the save's snowy hall (`pw5-land.jpg`). ChrProbe showed all six chapel Corvians and the Corvian Knight as loaded, so the save is already in m19_70 and the warp seems to do nothing there. Per the brief I didn't make the round-4 MsbPlace map edit.
- No-clip flight to the chapel failed: Fly-To measured 1 m/s, "not moving".
- ChrProbe from about 290 m away: 19700414/417/420/421/432/433 are all alive at hp 259/259. They all carry resident SpEffect **700005404**. Anim reads **a -1** for all six (b 0 or -1). That is no animation reading at all, likely because they are inactive at this distance. It is **not** the 43000 reading from round 2 and not 1000700/700 either. Corvian Knight 19700401: hp 687/687, also 700005404, anim -1. **Pose, get-up and fight are untested.** `r5-chapel-a0.jpg` shows only the hall.

### F1 Spawn 'Giant Serpent-man - Chainaxe' (c7040, NpcParam 70400000): not idle, fights
- Spawned at 20:53:20 (hp 1711). Walk shots: it approaches with the chain swinging. Attack shots: it closes in and swings the chainaxe over the player (`r5-chainaxe-atk-3/4.jpg`).
- The watch log reads anim **1003012** (the a001 section of attack 3012) at the hit. After that it reads **3000** while it moves 3 m. It took a hit: hp 1711 → 1668.
- Sheet: `sheet-r5-chainaxe.jpg`. Before/after: `before-after-chainaxe.jpg` (BEFORE 1.0.753 round 1 / AFTER 1.0.792). I chose this pair because I have no chapel AFTER shot, so a chapel before/after would compare nothing.

## 3. Safety
- `backup5` (save pair + Saves GraphicsConfig.xml, SHA-256 in `backup5\hashes.tsv`; there is no `%APPDATA%` copy on this PC). Restored by End5: **3 files, 0 mismatches**. Elden Ring is closed, F7Block is stopped, and no input scripts are running.

## Next (needs a decision)
- To see the chapel Corvians, the player has to start near the chapel. That needs either the round-4 warp-spot MSB edit (MsbPlace `c0000_9990=49.1,-63.72,-328.9,-53` on m19_70; restore after) or a fix for map warps when the player is already in that map.
- The "nearest DS3 move" counts (267 for c6080, 30 for c1391) are the remaining stand-in moves. The owner's rule is to use what is ported from DS3 instead.
