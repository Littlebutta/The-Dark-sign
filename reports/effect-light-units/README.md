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
