# Fog and look audit, 78 DS3 reference spots (12-23)

The build is the full main build of a18e3bc (launcher 1.0.1105 content). Each spot was shot at DS3's 4 headings and compared with DS3's own shots.
- Scores: `reports/rv3all-score.txt` (luma p10/p50/p90, red/green, blue/green).
- Per spot: `reports/rv3all-gap.txt` (mean |ln p50 ratio| and the mean ratio).

**Overall:** the mean |ln p50 ratio| is 0.52 over all 78 spots. The 17 bonfires tuned so far are at 0.25.

## Fog findings
1. **DS3's per-place draw params never apply on 4 maps.**
   - On those maps, DS3's collisions name a place as `[0, n, -1, -1]`. The port writes that as Elden Ring base 0 plus Override1 n. The affected collisions are:

     | Slot | Map | Collisions |
     |---|---|---|
     | m19_70 | Painted World | 77 |
     | m38_11 | Irithyll | 43 |
     | m45_01 | High Wall | 2 |
     | m45_02 | Undead Settlement | 5 |

   - Vanilla Elden Ring never uses the override slots: every collision in m10, m11, m16, m35 and m60_42_36 has -1 there (lvtest erscenes).
   - In game, moving the place to the base slot (lvtest scenebase, test only) changes the Painted World a lot: Corvian Settlement p50 dropped from 64 to 35. So the places work once they are the base, and on main they never apply.
   - The look got darker, though, and still isn't DS3's white blizzard. The Snowfield's p50 is 108 to 178 in DS3, 79 to 83 on main and 51 to 72 with the place as base.
   - **Next:** convert DS3's place fog: place 1 fogs out at 12 m at full strength, colour 0.43 0.49 0.55.
2. **The Ariandel Snowfield (4501951) is missing DS3's dense white snow fog.** It is half DS3's brightness (see 1).
3. **Irithyll (3701953) is hazier than DS3's crisp night view.** DS3's p90 is 170 to 180, ours 88 to 125.
4. **Archdragon Peak (3201950) has a washed-out haze.** p10 is 78 to 136, against DS3's 48 to 65.
5. **The Cemetery of Ash reference shots show a black sky** (4001951, 4001952 and 4001954). That may be DS3's Untended Graves state, so those references are suspect.
6. **Some reference spots don't line up.**
   - 4501957 (Depths of the Painting) and 4501954 stand somewhere else in Elden Ring.
   - Several Elden Ring shots carry item popups.
   - The Ringed City 5111950 viewpoint is wrong.

## Brightness outliers (mean ratio to DS3)
- **Too dark:**

  | Spot | Ratio |
  |---|---|
  | Scribe's Retreat 3501953 | 0.14 |
  | Depths of the Painting 4501957 | 0.20 (spot mismatch) |
  | Champion's Gravetender 4501956 | 0.30 |
  | Earthen Peak Ruins 5001952 | 0.30 |
  | Midir 5101951 | 0.35 |
  | Swamp of Sin 3901951 | 0.36 |
  | Lothric Castle 3011950 | 0.40 |

- **Too bright:**

  | Spot | Ratio |
  |---|---|
  | Cemetery of Ash 4001951 | 2.84 (reference suspect) |
  | Archdragon Peak 3201950 | 2.72 (DS3 heading 0 is a menu screen) |
  | Abandoned Tomb 3801951 | 2.51 |
  | Catacombs 3801956 | 2.38 |
  | Overgrown Sanctum 4001952 | 2.31 |
  | Champion Gundyr 4001954 | 2.26 |
