# The tone curve: why the port's black is grey (2026-12-24)

Read from both games' tone map shaders and draw params, plus a calculation on finished shots. **Nothing here is tested in game yet.**

## The two curves
x is the scene's light after exposure. Both games write the curve into a small table, addressed by t = x / (x + 0.2), then look colours up in it.

| | curve (then to the power 1/2.2) | where |
|---|---|---|
| Port now | (g·x)^c / (1 + (g·x)^c), c = 0.75 | Elden Ring's ToneMapMode 8, `ReinhardContrast` (#509) |
| DS3, probably | 0.85·(1 - 2^(-1.4427x)) + 0.15·(1 - 2^(-4.4567x))³ | `Yebis-ToneType` 2, `Yebis-FilmicContrast` 0.15, exposure 2.3 |

"Probably": DS3 draws this step with the Yebis library, whose shaders are not in the files read so far. The formula is the one DS3's own
fallback shader uses (`ToneMap_WriteSensitometricToneMappingTablePS`), and Yebis has a contrast setting of the same kind. The DS3 frame capture has to confirm it.

**Elden Ring still has the same shader**, with the same constants, and its draw params still have the setting it takes (`ToneMap-Contrast`).
If one of its `ToneMapMode` values selects it, the port can use DS3's curve as it is. The number is not known yet.

## The grey black
A black pixel reads the table's first entry, which stands for a little light, not none. With c = 0.75 the curve is very steep there. The
result then goes through the map's colour grading table (16 steps per colour), which maps black to black but pulls near-black up or down.

Entries of the grading tables the port uses (DS3's own, copied as they are; read 2026-12-24):

| map (slot) | table | entry 0,0,0 | entry 1,1,1 |
|---|---|---|---|
| Firelink (m45_00) | m40 3 | 0 0 0 | 12 12 14 |
| Farron (m45_04) | m33 2 | 0 0 0 | 13 13 15 |
| Cathedral and Cleansing Chapel (m45_05) | m35 1 | 0 0 0 | 7 7 12 |
| Flameless Shrine (m38_15) | m41 1 | 0 0 0 | 7 7 12 |
| High Wall (m45_01) | m30 2 | 0 0 0 | 7 10 15 |

One size of the tone table explains all the floors seen in the shots with every light off, **1024 entries**. (An earlier version of this page
said 2048 or 4096, because it left the grading out.)

| | black before grading | Firelink | Farron | Flameless |
|---|---|---|---|---|
| port, c = 0.75 | 10.9 | 7.7 7.7 9.0 | 8.3 8.3 9.6 | 4.5 4.5 7.7 |
| **seen in the port** | | **8 8 8** | **8 8 10** | **4 3 8** |
| DS3's curve | 3.6 | 2.5 2.5 3.0 | 2.8 2.8 3.2 | 1.5 1.5 2.5 |

DS3's own black in the shots is 2 2 2. So the curve alone explains the grey, and the grading tables are right as they are.

## DS3's settings per map
Exposure and contrast differ by map, the curve type (2) and gamma (2.2) do not. The port uses one value for all.

| contrast | maps |
|---|---|
| 0 | Undead Settlement |
| 0.10 to 0.13 | Lothric Castle, Archdragon, Archives, Kiln, Dreg Heap |
| 0.15 | High Wall, Cathedral, Catacombs, Irithyll Dungeon, Firelink |
| 0.25 to 0.30 | Farron, Irithyll, Painted World, Ringed City |

Exposure runs from 1.52 (Irithyll) to 2.4 (Archdragon); most maps have 2.0 to 2.3.

## What to expect
`ToneSim.py` undoes the port's curve on the haze test's shots (13 spots, 52 views, effects at 0.13) and applies another one at its best exposure:

| curve | p10 gap | p50 gap | p90 gap | sum |
|---|---|---|---|---|
| now (c = 0.75) | 9.2 | 12.4 | 20.7 | 42.2 |
| DS3's | 7.0 | 13.8 | 22.1 | 42.8 |
| c = 0.9 | 7.4 | 12.2 | 20.7 | 40.3 |

So the curve alone does not bring the average closer: the shadows get better and the rest a little worse. c = 0.75 was fitted on 12-23, before
the lamps, effects and baked light were corrected, and it hides part of what is still wrong with them. DS3's curve is still the one to aim for,
because with it a wrong light shows up as a wrong light.

## Next
`RunTone3.ps1`: the same view with modes 1 to 9, to find the one that draws DS3's curve; then that mode at three exposures.

# Update, 2026-12-24 in the morning: DS3's real curve, and the mode that can draw it

**DS3's curve**, read from its own shader (Yebis) and constants in captured frames. It replaces the "probably" above:

    x = scene x exposure x vignette, at least 0.000061
    y = (1 - e^(-a x)) (1 - b e^(-a x))^2, then bloom, ColorS, ^(1/2.2), the grading table

| FilmicContrast | a | b | Elden Ring's contrast that fits | gain | misses by (of 255) |
|---|---|---|---|---|---|
| 0.12 (Lothric Castle) | 2.030 | 0.348 | 0.28 | 1.23 | 1.4 |
| 0.15 (High Wall) | 2.110 | 0.380 | 0.32 | 1.22 | 1.5 |
| 0.30 (Painted World) | 2.399 | 0.514 | 0.48 | 1.18 | 1.5 |

For the other maps a and b are interpolated: contrast 0 -> 0.14, 0.10 -> 0.26, 0.13 -> 0.29, 0.25 -> 0.43. Only 0, the Undead Settlement, lies outside the
three measured points.

**ToneMapMode 7 is Elden Ring's sensitometric curve**, and `ToneMap-Contrast` is its contrast. Each mode was shot on another map in one game start and
compared with mode 8 at the same views (`ToneMode2.py`, which undoes the grading table and mode 8's curve first):

| mode | picture | best match |
|---|---|---|
| 0 | yes | filmic, misses by 0.7 |
| **7** | yes | **sensitometric with the contrast set, misses by 0.6** |
| 8 | yes | Reinhard with contrast (the port today) |
| 1, 2, 3, 6 | yes | not matched cleanly |
| 4, 5, 9, 10, 11 | black | |

## Exposure on mode 7, shot in game on 2026-12-24

4.44 stops (the High Wall's gain of 1.22 included) is kept. 3.40 was calculated from the 4.44 shots (1.04 stops less light), not shot.
`Patches.py` measures patches of floor, wall, carpet and snow with no sky or flame in them, in stops of light against DS3 (0 = the same).

| version | patches | median | mean | average miss |
|---|---|---|---|---|
| installed lights, 4.44 | 11 | +0.50 | +0.39 | 1.10 |
| E lights, 4.44 | 13 | +0.50 | -0.02 | 0.82 |
| installed lights, 3.40 (calculated) | 11 | -0.54 | -0.65 | 1.11 |
| E lights, 3.40 (calculated) | 13 | -0.54 | -1.06 | 1.06 |

The camera stood turned at 3501950-0 with the installed lights (two patches left out above, still in `patches44.txt`) and at 3001950-270 with E (not measured).
DS3's darker picture edges are not taken out. Skies, effects and fog in these shots are still written for 1.4 stops and look too bright.

## The three light versions on this curve (2026-12-24, 4.44 stops, 9 spots, 36 views; `fer/`)

F = DS3's own lights, E = F + DS3's baked light, R = E + DS3's reflection cubes. Patches of lit surface in stops of light against DS3 (0 = the same).
Two of the 17 patches in `patches-FER.txt` are left out here because they didn't compare the same thing: "wall in the dark" 3501950-90 (DS3's haze effect stands in
front of it and was left out of the port's shots) and "bench wall" 3501952-0 (another wall).

| | F | E | R |
|---|---|---|---|
| median | +0.70 | **+0.50** | +0.60 |
| mean | +0.70 | **+0.39** | +0.47 |
| average miss | 0.77 | **0.53** | 0.55 |

E is in the full build of 2026-12-24. The same two patches also stand in the exposure table above, and without them E at 4.44 reads +0.4 to +0.5 stops, so a little too
bright. DS3's darker picture edges (in the full build, not in these shots) take part of that away. To be measured again on the full build before the exposure is touched.
