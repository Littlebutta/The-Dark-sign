# Full build b1224c (claude/loop-build-1224c, 8075a22), first shots, 2026-12-24

- `highwall-ds3-old-new.jpg`: 3001950, four headings: DS3 | build b1224 | this build. `first/`: the shots themselves; `3001950-180-60s.jpg` is a minute after the game's first warp.
- **Lothric Castle (m45_03) did not load** when warped to from the High Wall in the same game: loading screen from 07:12 to 07:30, when I closed the game. One try; cause not looked at.
  The game still answered. So there are no shots of any other map yet.
- Build: 0 failed checks, 57 warnings (48 in the build before). 97 minutes, 55 of them for the first map textures.

## 23 spots, 92 views (09:08 to 09:26; Lothric Castle and the m38 maps left out: they hang, see below)

`shots/` = the pictures, `sheet-*-ds3-new.jpg` = DS3 left, this build right, `look-c2.txt` = the numbers per view (0 to 255, the picture's middle).

| build | gap in dark parts | in median brightness | in bright parts | red/green | blue/green |
|---|---|---|---|---|---|
| 23 Dec (rv3) | 15.4 | 25.2 | 38.3 | 0.132 | 0.126 |
| 23 Dec (fog trial of PR 517, 84 views) | 13.5 | 21.3 | 32.2 | 0.130 | 0.121 |
| **this build** | **9.2** | **16.7** | **28.2** | **0.064** | 0.096 |

By eye, still wrong:
- **Flames light nothing or almost nothing**: the Cathedral's torches and candles, the Ringed City's braziers (5101953, 5101954). L is meant for this.
- **Undead Settlement's sky is orange and too bright** (3101950, 3101953, 3101954); DS3's is a dark grey green. At 3101954-180 the castle's rock is paler and a flat grey plate lies in the sea at the right.
- Halfway Fortress 3301950-0: the rock wall is still orange (the shade cards are not in this build).
- 3301956-0: sky in the arch where DS3 has a closed door; the columns are in shade where DS3 has sun.
- 5001952: DS3's grey haze is missing; the view is much darker.
- 3001955, 3501951, 3501952: the camera stood turned or tilted, so their numbers say little. 4001951: DS3's reference picture is a night shot.

## The hang

Slot m38's texture file is 4.12 GiB and Elden Ring's index reaches only 4 GiB. Warps to Lothric Castle (whose doorways load m38_13) and to the Catacombs (m38_10) stay on the loading screen.
Firelink, High Wall, Undead Settlement, Farron, Cathedral, Painted World, Dreg Heap and Ringed City load.
