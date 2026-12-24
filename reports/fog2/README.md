# FOG2: PR 517's fog in game (2026-12-24)

The build is ER-fog2, a full build of PR 517 (26cf60f), the same tree as main 65edf0c. Validation: 0 FAIL, 48 WARN. 38 spots at 4 headings, player-masked. Enemies ignore the player.

| run | what |
|---|---|
| b516 | the build before: main fab0ed3 (PR 516) |
| P | PR 517 as built |
| F0 | P with `VolumetricFog Enable` false in every slot's draw params |
| N60 | P with NearDepth, SkyLight StartDist and DirLight StartDist at 60 on High Wall (m45_01) |
| old fog | b516 with the draw params from before both fog fixes |

## Regressions first

Median brightness, then the mean gap per heading to DS3, b516 / PR 517. These are the spots that got further from DS3 by more than the run noise (3.4).

| spot | DS3 | old fog | b516 | PR 517 | no fog | gap |
|---|---|---|---|---|---|---|
| 5111950 Gael's arena | 54 | 63 | 79 | **93** | 64 | 25.0 / 38.5 |
| 5111951 Filianore's Rest | 21 | 24 | 29 | **38** | 22 | 10.1 / 17.8 |
| 4501956 Gravetender valley | 126 | 45* | 92 | **59** | 38 | 34.0 / 66.6 |
| 4501955 Ariandel Chapel room | 23 | 28* | 35 | **41** | 29 | 12.8 / 18.6 |
| 4501954 Mountain Pass | 52 | 39* | 57 | 60 | 49 | 7.1 / 12.4 |
| 4501951 Snowfield | 126 | 58* | 122 | 129 | 74 | 12.0 / 18.8 |
| 4501950 Friede (bosses in frame) | 32 | 51* | 27 | 57 | 37 | not comparable |

*Main a18e3bc, not b516 with the old fog.

## Better

| spot | DS3 | b516 | PR 517 | gap |
|---|---|---|---|---|
| 3001950 High Wall bonfire | 80 | 94 | 91 | 21.8 / 15.0 |
| 3001951 King's Garden | 31 | 43 | 36 | 12.5 / 6.4 |
| 3001955 Knight's Rest | 63 | 53 | 51 | 19.3 / 13.9 |

**Colour is much closer in the Painted World.** The Snowfield is R/G 0.89 and B/G 1.11, against DS3's 0.88 and 1.12 (b516: 0.93 and 1.06). The Rope Bridge Cave, Mountain Pass, Gravetender and Depths move the same way.

## Overall

| spots | b516 | PR 517 | no fog |
|---|---|---|---|
| 21 on other maps, mean gap | 17.2 | 16.7 | **12.2** |
| 8 in the Painted World, mean gap | 23.1 | 31.1 | 38.1 |

- **Outside the Painted World, no fog at all is still closer to DS3 than either fog.** 11 of 21 spots are closer without it than with b516's, and none is further.
- **The Painted World needs its fog.** Without it the Snowfield drops to 74.
- The nine Farron and Road spots don't change with the fog on or off.

## How much of each spot is fog

| spot | DS3 | PR 517 | no fog |
|---|---|---|---|
| High Wall jail | 28 | 49 | 22 |
| Grand Archives | 27 | 45 | 30 |
| Throne Ascent | 62 | 79 | 74 |
| Lothric Castle hall | 40 | 93 | 82 |
| Lothric Castle 3011951 / 3011952 | 56 / 44 | 97 / 54 | 91 / 48 |

Lothric Castle stays too bright without any fog. That part is the live lamps.

## High Wall with the fog from 60 m (N60)

| spot | DS3 | PR 517 | N60 | no fog |
|---|---|---|---|---|
| jail 3001952 | 28 | 49 | 32 | 22 |
| bonfire 3001950 | 80 | 91 | 84 | 76 |
| King's Garden 3001951 | 31 | 36 | 34 | 27 |
| Knight's Rest 3001955 | 63 | 51 | 50 | 49 |
| storeroom 3001954 (boss in frame) | 20 | 48 | 44 | 44 |

Elden Ring respects the start distances. In the jail the fog adds 28, and starting it at 60 m removes 17 of that. This run can't say whether the other 10 or so is geometry beyond 60 m or fog light added nearer.

## Irithyll

| spot | DS3 | main a18e3bc | PR 517 | no fog |
|---|---|---|---|---|
| 3701950 Church of Yorshka | 14 | 19 | **110** | **107** |
| 3701951 (boss in frame) | 53 | 35 | 77 | 76 |
| 3701952 (boss in frame) | 43 | 18 | 55 | 53 |
| 3701953 | 87 | 81 | 102 | 92 |
| 3701954 | 66 | 56 | 85 | 53 |
| 3701955 | 20 | 14 | 25 | 25 |
| 3701956 (beast in frame) | 26 | 17 | 41 | 41 |
| 3701957 | 68 | 63 | 78 | 65 |
| 3701958 | 98 | 63 | 95 | 75 |

- DS3's frame at the church, heading 0, is an item window, so the 14 is too low. Its other three headings average 19, and the port's average 108 there.
- **The fog's colour is off in Irithyll:** DS3's distance is a dark grey-teal, PR 517's is a light sky blue (`irithyll.jpg`, 3701953, 3701954 and 3701957).
- The church and 3701956 are not fog: they stay the same without it. The live lamps are the likely cause; the lamp test covers the church.
- Outdoors the fog adds 10 to 32. 3701958 needs it. 3701953, 3701954 and 3701957 overshoot with it.
- b516 was not shot in Irithyll, so there is no before for PR 517 alone.

## Files

`regressions-first.jpg`, `irithyll.jpg`, `high-wall-n60.jpg`, and the numbers per heading in `*-mask.txt`. The thick smoke in many frames is not this fog: it stays with the fog off. It is DS3's placed haze effects, which the port draws too strongly (see `reports/blue-shade-3/per-spot/round2`).
