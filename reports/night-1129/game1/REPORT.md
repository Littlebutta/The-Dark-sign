# Game test round 1, night 11-29 (content 1.0.739 -> 1.0.749)

Run on Devin's PC, 28 Nov 2026 18:05-21:30 local (29 Nov 01:07-04:30Z). RT off for every shot.
BEFORE = content 1.0.739 (built 28 Nov 06:42). AFTER = content 1.0.749 (launcher 1.0.749, PRs #338 + #339).

## Summary

| Item | Result |
|---|---|
| Castle skyline at the High Wall bonfire | **Drawn in both builds** from above the bonfire tower. 1.0.749 adds more towers and roofs in the middle distance. On the wall itself (AFTER only) the castle, bridges and towers are all drawn. |
| Low-detail slabs near the High Wall bonfire | **Not fixed:** flat bright-blue slabs and pale untextured blocks far below, to the south and north-west, in both builds. None seen on the wall walk or the tower roofs. |
| Undead Settlement | One blocky blue-grey roof and one long flat shard float beside the start (seen from 30 m up). Rest clean. |
| Road of Sacrifices / Farron | No slabs. Above the trees the sky is blue with Elden Ring's sea; the castle on the cliff is drawn. |
| Grand Archives | Hall clean. From 75 m up: the same bright-blue flat slabs far below. |
| Archdragon Peak | Clean at all three heights. |
| Twin Princes intro s34_01_0010 | Hall drawn in every cut **except the bed cut** ("Welcome, Unkindled one"): blurred grey-green background, same in both builds. **Not fixed.** |
| Twin Princes s34_01_0000 | Plays. It shows the intro cuts first, a black frame, then the phase 2 cuts. Hall drawn in all phase 2 cuts. |
| Abyss Watchers s33_00_0010 | Arena drawn in every cut, same in both builds. |
| Abyss Watchers boss warp | Intro cutscene plays, then the boss bar and fog wall appear. **No Watcher came to the player in about 2.5 minutes**; only the kneeling bodies are in the arena. |
| Vordt boss warp | Intro plays, fight starts, Vordt attacks. |
| Dancer boss warp | **Not in the menu** (no Dancer row in `darksign_bosses.tsv`). Dragonslayer Armour used instead: fight starts, boss attacks. |
| Rebuild | 75.0 min. No new failures. |
| PC state | Saves and GraphicsConfig restored, hashes match the backup. Game, launcher and F7 blocker stopped. |

## Rebuild to 1.0.749

- Launcher self-updated 1.0.739 -> 1.0.749 at 18:33; Rebuild clicked at 18:34.
- port-weapons finished after 11:16; port-maps after 1:15:01; "Content built in 75.0 min" at 19:49.
  (1.0.739 took 54.5 min.)
- port-weapons validate: 3020 errors, 0 warnings. The 1.0.739 build had the same 3020. All are
  "attack has no hitbox" rows.
- map-validate: 0 FAIL, 53 WARN (same as 1.0.739).
- Other "failed" lines, not compared with 1.0.739: 2 weapon effects left out (700014, 738204),
  57 object models not converted, no DS3 audio for 3 music tracks (m350000002, m400000010, m410000010).

## B1 / A1: High Wall bonfire skyline

The bonfire is inside a tower room, so the shots are taken with no-clip straight up from the warp point:
2.0 s up (30 m, reading y 31.4 / 31.3) and then 14 m down (y 17.4 / 17.3). Four shots 90 degrees apart at each
height. Positions differ by about 2 m between the builds.

- `sheet-skyline-before-after.jpg`: labelled pairs.
- The castle skyline (keep, bridges, spires) is drawn in 1.0.739 already from these spots. I did not take a
  ground-level BEFORE shot, so I cannot say whether the castle was missing on the wall itself in 1.0.739.
- 1.0.749 shows more red-roofed towers and wall towers between the bonfire tower and the castle.
- Both builds: a flat bright-blue slab area and pale untextured block shapes far below to the south and
  north-west (`before-1.0.739/g1-b-sky-1.jpg`, `after-1.0.749/g1-a-sky-1.jpg`).
- On the wall (AFTER, `sheet-highwall-ground-after.jpg`): castle, bridge arches, towers and the dragon-side
  roofs are drawn; no holes or floating fragments. Pale untextured blocks are visible far below over the edge
  (view 4).
- First courtyard: not reached on foot. Covered only from above (16 m shots).
- Vordt's arena (seen during the boss warp) has thick dark roots or branches crossing it
  (`after-1.0.749/g1-a3-vordt-12.jpg`). I do not know whether they belong there.

## B2: fog colour reference (incomplete)

- **Smouldering Lake: not reached.** The menu has no warp for it and two attempts to fly there failed.
- **Catacombs: the BEFORE and AFTER shots are not the same place.** In the BEFORE run I warped with no-clip on,
  and the player ended up outside the map (open pale sky, black bars). The AFTER shots are at the real warp
  point, a dark tomb hall. `sheet-cat.jpg` shows both; do not read it as a fog change.

## A1: the four maps changed by #339

Each: 4 ground shots at the warp point, 4 shots from 30 m up (Archives and Peak also from 75 m up).

- Undead Settlement (`sheet-us.jpg`, `after-1.0.749/g1-a-us-up-4.jpg`): a smooth blue-grey cone roof with no
  detail and a long flat shard float next to the start area. Lothric's castle is drawn on the horizon.
- Road of Sacrifices / Farron Keep (`sheet-road.jpg`): the first two ground shots are load screens. No slabs.
  From 30 m up: blue Elden Ring sky and sea, a cathedral roof close by, a castle on a cliff.
- Grand Archives (`sheet-arch.jpg`): hall and vault clean. From 75 m: towers, mountains, and bright-blue flat
  slabs below (`after-1.0.749/g1-a-arch-top-3.jpg`, `-4.jpg`).
- Archdragon Peak (`sheet-peak.jpg`): clean.

## A2: cutscenes from the F1 Cutscenes tab (a shot every 4 s)

- `sheet-princes-intro-before-after.jpg`: six matching cuts, BEFORE and AFTER.
- s34_01_0010 intro: `sheet-csB-intro.jpg` (1.0.739), `sheet-csA-intro.jpg` (1.0.749). The bed cut has no hall
  behind it in either build. In the AFTER run the first cut is on screen again at about +56 s
  (shot 14); the BEFORE run was back in gameplay at that point. The AFTER run started about 8 s earlier, so
  this may only be timing.
- s34_01_0000: `sheet-csA-phase2.jpg` (AFTER only; the BEFORE click hit the intro row instead).
- s33_00_0010: `sheet-csB-abyss.jpg`, `sheet-csA-abyss.jpg`.

## A3: boss warps (F1 > DS3 run > Fight)

- Abyss Watchers (`sheet-a3-abyss.jpg`): arrival, intro cutscene (shots 2-10), then the boss bar. Shots 11-40
  (about 2 minutes) are identical: the player stands untouched. I then turned around and walked 3 s towards the
  centre: fog wall up, kneeling bodies, no Watcher moving (`after-1.0.749/g1-a3-abyss-walk-2.jpg`).
  God mode was on, so damage would not show, but nothing came into view.
- Vordt (`sheet-a3-vordt.jpg`): intro, area banner, Vordt attacks from shot 11.
- Dragonslayer Armour (`sheet-a3-armour.jpg`): boss attacks at once; the player was knocked off the bridge at
  shot 29 and respawned.

## A4: port log

`portlog-lines.txt`: every "drawn from:", "stand-ins measured on their surface" block (with the map line above
it), "neighbour" and "low-detail copies" line of `porter-port-maps-20261128-183418.log`.

- drawn from: 192 of 216 cuts name the collision DS3 cast in them.
- Stand-ins measured on their surface: High Wall 11 (2 left out), Undead Settlement 2 (1), Road 3 (1),
  Grand Archives 4 (0), Archdragon Peak 10 (5). Every other map 0.
- Low-detail copies of a neighbour: High Wall 33 (was 29 in 1.0.739), Lothric Castle 31, Undead Settlement 1
  (was 0), Road 3, Grand Archives 9, Cathedral 1, Firelink 4. Neighbour copies: 83 of 83 models built.

## Safety

- Backup before anything: `Work\scratch\night-1129\backup` (ER0000.dksign, .bak, GraphicsConfig.xml, hashes.txt).
- F7Block.ps1 ran during all game sessions.
- End state: all three files restored, SHA-256 equal to the backup; no eldenring, launcher or input script running.
- The installed content is now 1.0.749.

## Files

- `before-1.0.739\`, `after-1.0.749\`: single JPEG shots.
- `sheet-*.jpg`: contact sheets. `csA.txt`, `csB.txt`: cutscene run logs.
