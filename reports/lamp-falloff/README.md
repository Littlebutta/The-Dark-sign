# DS3's lamps in Elden Ring: falloff and strength (2026-12-24)

The change is branch claude/lamp-falloff. The formulas come from both games' shaders and are written up in `reports/ds3-shaders`.

- **Falloff:** every ported lamp gets Sharpness = 0.28 x its reach. In Elden Ring that field is the size of the light source, and this is the closest fit to DS3's (1 - d/R)^2.
- **Strength:** the light scale over pi. Elden Ring divides its directional lights by pi and its lamps not; the scale is set on the sun.
- **The limits on strong lamps are gone.**

## In game

File swaps on the full build b516 (the same draw params as main 6bf2fab). 15 spots, 4 headings, player-masked. The Cathedral haze is dropped where a variant was shot for this test and at the two Cathedral spots of the baseline.

| variant | falloff | strength |
|---|---|---|
| main | DS3's Sharpness copied | light scale, strong lamps limited |
| C28 | 0.28 x reach | light scale |
| H28 | 0.28 x reach | light scale x 0.5 |
| **P28** (the change) | 0.28 x reach | light scale / pi |

Mean gap to DS3 over 52 views at 13 spots:

| | p10 | p50 | p90 | R/G | B/G |
|---|---|---|---|---|---|
| main | 13.6 | 19.0 | 19.6 | .076 | .082 |
| C28 | 12.9 | 18.6 | 20.1 | .058 | .074 |
| H28 | 11.9 | 15.0 | 18.0 | .063 | .070 |
| **P28** | 11.4 | **12.9** | 18.8 | .067 | .071 |

Median brightness per spot:

| spot | DS3 | main | P28 |
|---|---|---|---|
| 3011950 Lothric Castle hall | 40 | 95 | 53 |
| 3011952 Lothric Castle | 44 | 57 | 56 |
| 3701951 Irithyll (boss in frame) | 53 | 77 | 56 |
| 4001950 Firelink | 16 | 27 | **34** |
| 3301953 Farron Keep | 21 | 21 | 24 |
| 3301955 Old Wolf of Farron | 16 | 31 | 32 |
| 3501950 Cleansing Chapel | 24 | 22 | 21 |
| 3501952 Rosaria | 49 | 22 | 24 |
| 3411951 Grand Archives | 27 | 47 | 45 |
| 3001950 High Wall bonfire | 80 | 97 | 79 |
| 3001952 High Wall jail | 28 | 53 | 49 |
| 3101950 Undead Settlement | 26 | 43 | 43 |
| 3901950 Irithyll Dungeon | 15 | 15 | 16 |

## Left out of the means

- **3411950 Throne Ascent:** P28's heading 0 is a loading screen. Its other three headings are 70 to 76, against DS3's 62 and main's 82 to 83.
- **3701950 Church of Yorshka:** DS3's reference is bad. Heading 0 is an item window, and the next three get steadily brighter (12, 21, 24), so the game was probably still fading in. The port goes from 110 to 60 there.

## Reading

- **The lamps' light now has DS3's shape.** `p28.jpg`: the lit patches round Lothric Castle's arches and Farron Keep's blue columns sit where DS3's do.
- **Firelink's bonfire is the one spot that got worse.** Its lamps used to add almost nothing. The baked volumes alone already put it above DS3 (BS3-4: 24 with volumes only, DS3 16), so the lamps now come on top of too much.
- What is left at Lothric Castle, the jail and the Archives is mostly fog and haze, which this doesn't touch.
- The C28 column is why the strength had to change too: right shapes and the best colours, but 2 to 3 times too bright in linear light.
