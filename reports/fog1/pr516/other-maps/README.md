# The released fog (PR 516) on High Wall, Lothric Castle, Farron, Archives and Ringed City (2026-12-23)

This compares the released fog with the fog from before both fog fixes, everything else the same.

- **Released** is the full build b516, the same tree as main fab0ed3.
- **Old fog** is that build with the 111 draw param files of main a18e3bc, from before the fog fixes.
- Both use the same harness and framing, 21 spots at 4 headings. The numbers are player-masked. `fogab.jpg` shows DS3 | old fog | released.

| spot | DS3 | old fog | released | gap to DS3, old / released |
|---|---|---|---|---|
| 3001950 High Wall bonfire | 80.3 | 63.3 | 93.6 | 22.1 / 21.8 |
| 3001951 Consumed King's Garden | 30.6 | 33.2 | 43.1 | 8.5 / **12.5** |
| 3001952 High Wall jail | 28.0 | 27.7 | 52.6 | 3.5 / **24.6** |
| 3001954 Abandoned Storeroom (boss in frame) | 20.1 | 48.2 | 48.5 | 28.1 / 28.4 |
| 3001955 Knight's Rest | 63.3 | 41.0 | 53.2 | 22.3 / 19.3 |
| 3011950 Lothric Castle hall | 40.1 | 88.5 | 95.3 | 48.3 / **55.2** |
| 3011951 Lothric Castle | 55.9 | 88.1 | 98.7 | 32.2 / **42.8** |
| 3011952 Lothric Castle | 44.0 | 55.8 | 57.3 | 16.8 / 16.3 |
| 3301950 to 3301958 Farron and Road, 9 spots | | | | no change over 1.2 |
| 3411950 Archives, Throne Ascent | 62.2 | 73.7 | 81.7 | 11.5 / **19.5** |
| 3411951 Grand Archives | 26.6 | 39.6 | 47.2 | 13.1 / **20.7** |
| 5111950 Gael's arena | 54.2 | 63.2 | 79.2 | 9.1 / **25.0** |
| 5111951 Filianore's Rest | 20.6 | 23.7 | 28.7 | 8.0 / 10.1 |

Bold means further from DS3 than with the old fog by more than the run noise (3.4). That is 7 of 21 spots, and none is closer by that much. The mean gap goes from 13.8 to 17.2.

## Reading

- **The released fog is too bright on High Wall, Lothric Castle, Archives and Ringed City.** The clearest case is the jail: DS3 and the old fog are both black behind the arches, the released fog is grey there.
- **At the High Wall bonfire the fog causes the whole rise**, from 63 to 94. DS3 is between the two, at 80.
- **Farron did not change**, although its base file's fog is 2.7 times brighter. Its spots stand on places with their own files.
- **Lothric Castle's hall is not a fog problem.** It is already 88 with the old fog, against DS3's 40. Main a18e3bc had it at 16. The changes in between are the falloff (512), the live lamps (513), the tint (514) and the volume floor (515). The live lamps are the likely cause, but that wasn't tested.
