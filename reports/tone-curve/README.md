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
A black pixel reads the table's first entry, which stands for a little light, not none. With c = 0.75 the curve is very steep there:

| table size | DS3's curve | port, c = 0.75 | c = 1.0 | c = 1.32 (before #509) |
|---|---|---|---|---|
| 2048 | 2.6 | 8.6 | 2.8 | 0.7 |
| 4096 | 1.9 | 6.8 | 2.0 | 0.4 |

(of 255) In the shots, DS3's black is 2,2,2 and the port's 8,8,8. The colour grading tables are ruled out: all five map black to black.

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
