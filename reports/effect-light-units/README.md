# How bright DS3's effect lights (flames, candles) are, 2026-12-24

From the saved DS3 frame of the Cleansing Chapel, bonfire 3501950 **heading 0** (there is none at heading 90 yet), the point light buffer its lamp pass reads:
36 lamps, all in `ds3-3501950-heading0-lamps.txt`. Per row: distance to the camera, reach, position in the map, then the 16 raw floats:
view position (0-2), 1/R^2 (3), diffuse rgb (4-6), 7, specular rgb (8-10), 11, sharpness (12), 13-14, R (15).

**The rule**, from the candle f839010 (no flicker, so exact):

    diffuse light = (file colour)^2 x file alpha x 25.5        (all three multipliers of the file 10, as in 46 of the Cathedral's 47 light effects)
    specular      = the same with the specular colour's own alpha

| | file | in the frame |
|---|---|---|
| f839010 diffuse | 0.4706 0.3137 0.1961, alpha 0.03922 (10/255) | 0.22145 0.09842 0.03845 = colour^2 x 1.000 |
| f839010 specular | same colour, alpha 0.23529 (60/255) | 1.3287 0.5905 0.2307 = colour^2 x 6.000 |
| f614420 to f614423, bowls | 1 0.6314 0.3686, alpha 0.06275 (16/255), flicker on | colour^2 x 1.13 (x1.6 without flicker, by the rule) |
| lamp 004 of the .btl | 255 198 157, x1, R 6 | 1 0.6029 0.3791 = colour^2 x 1 |

- `unk_ds3_p2_0` is the sharpness (float 12: 0.01 on candles, 1 on the bowls), `unk_ds3_f2_12` is float 7 (0.5 on candles, 0.1 on the bowls).
- Not known: how the light changes with multipliers other than 10 (one effect has 20). The other light effects of the map all hold 10.
- **The torch f612311 is not in this frame.** Its file: 1 0.6314 0.3686, alpha 0 to 0.25098 (64/255) and back to 0 over a particle's life, R 4,
  unk_ds3_p2_0 0.01, unk_ds3_f2_12 0.2, multipliers 10, no flicker. By the rule one particle peaks at colour^2 x 6.4 = 6.4 2.55 0.87. To be checked at heading 90.

Reader: `lamps.py` (RenderDoc Python API, MIT, Baldur Karlsson). Effect files read with the fxr library (EvenTorset).

## Answers to the questions of 13:02Z that need no game

**B.** `effect-lights.json`: every field of the point light, 839010 and 612311 from DS3's files, 900839010 from the port (build b1224, the one the E shots
were made with). The candle's light differs from DS3's file only in these fields:

| field | DS3 | port |
|---|---|---|
| diffuseMultiplier, specularMultiplier | 10 | 100 |
| unk_ds3_p2_0 (Elden Ring: size of the source) | 0.01 | 0.25 |
| adaptationExponent | 0 | 1 |
| volumeDensity | 0 | 0.5 |
| unk_ds3_f2_12 | 0.5 | 1 |

So the light is in the ported file, and stronger than DS3's. Why it lights nothing isn't answered by the file; that takes question A's frame.

**f612311 is not in the port at all.** It isn't in the common effect binder, and not in the port's list of map and object effects (`map-sfx.tsv`): none of the Cathedral's
SFX regions names it, nor do the effects the port found on its objects. Only 30 of the 184 effects in DS3's m35 binder are in the port. So where the port's wall torches light a wall, that light is probably
the map's own lamp. I haven't found what plays f612311 in DS3.

**C.** f612200, reach 0.7 m: `unk_ds3_p1_7`, `_8` and `_9` are 20 there and 10 in the other 46. Its diffuseMultiplier and specularMultiplier are 10 like all others.

## Second effects of DS3's objects (asked 13:06Z)

`ds3-model-sfx-rows.tsv`: DS3's ModelSfxParam, the seven of the nine rows that exist. A row holds up to **ten** effects, not four; 27 of the 129 rows name more than one.

| row | effects (at dummy point) |
|---|---|
| 1240000 Candle ver00 | 839010 (200) |
| 1240001 Candle Ver01 | 899999 (200), 34 (202), 34 (210), 34 (212, fifth place; the fourth is empty) |
| 1240002 Candle Ver02 | 899999 (210), 34 (211), 34 (212), 34 (213, fifth place) |
| 350010000 Cathedral candlestick A | 835040 (200) |
| 350013000 Cathedral candlestick B | 835042 (200), 34 (201), 34 (202) |
| 4665000 | 800022 (200) |
| 4665001 | 851002 (200) |
| 1240003, 350010001 | not in DS3's param |

A reader that stops at the first empty place misses 1240001's and 1240002's last effect.

**f614420 to f614423 are not in the port's files I have.** The installed test build b1224 (its one common effect binder, 1,291 ported effects) has no effect numbered 6144xx, and the list the
running build wrote at 05:48 (`map-sfx.tsv`) doesn't name them either. To be checked again when that build is done.

`3501951/`: DS3's and the port's pictures at the four headings. The port's are from 12-23 12:46, a test build with the fog of PR 517, which was taken back since; there is
none from a newer build yet.

## All of DS3's object effect rows, and the wall torch (13:10Z)

- `ds3-model-sfx-rows.tsv` now has all 129 rows with all ten places. `ds3-model-sfx-effects.tsv` turns it round: each of the 64 effects named, the DS3 effect files that hold it,
  whether the port has it (build b1224), and the rows that name it.
- **The wall torch, row 352000000 "Cathedral Church _ Indoor Torches": one effect, f800022** (200). Its light: 1 0.6275 0.3529, alpha rising to 0.03922 (10/255) over 5 s, specular alpha
  0.11765 (30/255), reach 5 m, sharpness 1, float 7 0.6, flicker 0.875. By the rule that is colour^2 x 1 and x 3 for the specular, times the flicker. The DS3 frame has it: lamps 6, 8, 9,
  11 and 13, reach 5, colour^2 x 0.88 to 0.98, specular exactly x 3. The port has this effect.
- **f899999 exists in none of DS3's effect files** (common and the 14 maps I listed), and **f34 only in the Dreg Heap's**. So rows 1240001 and 1240002 can light nothing in the
  Cathedral, and there is no light of f899999 to print; f34 has no light at all. 13 of the 64 effects named have no file.
- In DS3's files but not in the port: 800062, 831020, 838040, 850000.
