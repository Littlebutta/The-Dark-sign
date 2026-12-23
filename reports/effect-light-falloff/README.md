# Effect light falloff, effect lights, sun and volumetric fog: in-game measurement (2026-12-23)

This is a measurement, not a fix. The build is the full main build of a18e3bc (launcher 1.0.1105 content). Each variant swaps the common effect binder (sfxbnd_commoneffects) and/or all 111 draw param files on a hard-link copy of that build. One game start per variant on the mod test save.

| Variant | Effects (common binder) | Draw params |
|---|---|---|
| A | main: lights x10, falloff (unk_ds3_p2_0) = radius/4, adaptation 1, volume 0.5 | main |
| F | falloff = 1 on every point light (435 effects), the rest as main | main |
| FV | falloff = 1 and volume density 0 | main |
| X | point lights off (multipliers x0) | main |
| XS | lights off | sun W 0 (DiffColor0/SpecColor0) on every light set |
| XSF | lights off | sun W 0 and VolumetricFog Global HeightFogDensity Scale 0 |

**Spots:**

| Spot | Place |
|---|---|
| 4001950 | Firelink |
| 3301953 | Farron Keep |
| 4101950 | Kiln |
| 3001950 | High Wall (outdoor control) |
| 3501950 | Cathedral Cleansing Chapel (the wall torch spot) |
| 3501952 | Cathedral, Rosaria's chamber (candelabra) |

## Files
- `falloff-numbers-full.txt` covers the whole frame. Note that Elden Ring's shots include the HUD and a slim taskbar strip at the bottom.
- `falloff-numbers-mask.txt` covers the whole frame without the player: the centre third of the columns over the lower two thirds of the rows.
- Each file has, per spot, heading and variant, luma p10/p50/p90 (0-255), red/green and blue/green, plus the mean gaps to DS3.
- `falloff-means.txt` holds the same values as means over the 4 headings.
- `effect-lights.txt` lists DS3's point light values against the port's:
  - the bonfire effects 1010/1011/1012/1040;
  - the Cathedral flame effects 612311/612313/611000.
- `sheets/heading-0.jpg` and `sheets/heading-180.jpg` show DS3 | A | F | X | XSF.

## What it shows (player masked, means over 4 headings)
- **The warm cast is the effect lights.** With them off (X), the colour comes close to DS3's everywhere. Over the 6 spots the red/green gap goes 0.199 -> 0.098 and the red/green bias 0.174 -> 0.011.

  | Spot | DS3 R/G, B/G | A | X |
  |---|---|---|---|
  | Rosaria 3501952 | 0.90, 1.22 | 1.08, 1.01 | 0.85, 1.26 |
  | Farron 3301953 | 0.88, 1.16 | 1.34, 0.94 | 1.04, 1.02 |
  | Firelink 4001950 | 0.90, 1.20 | 1.11, 1.06 | 0.98, 1.14 |

- **Rooms lose light without them.** p50 values:

  | Spot | DS3 | A | X |
  |---|---|---|---|
  | Farron | 21.3 | 23.5 | 13.9 |
  | Rosaria | 49.4 | 54.5 | 29.5 |

  The candelabras and the Cleansing Chapel wall torch lose their warm pools.
- **Falloff 1 (F)** helps a little: red/green gap 0.199 -> 0.180, p90 gap 14.6 -> 10.2. Volume density 0 (FV) changes nothing measurable.
- **DS3's own falloff** for the bonfire lights is 0.01. The port writes radius/4: 0.75 for radius 3, 1.5 for radius 6. A falloff-0.01 variant (DS3's own value) was not in this run.
- **The baked ambient alone (XSF)** is blue at the Cathedral (B/G 1.23-1.25) and the Kiln (1.53). It is near neutral at Firelink (1.13) and Farron (1.02).
- **Sun off and volumetric fog off** change nothing indoors. On the High Wall, the sun is about a third of the light (p50 70 -> 52), and the volumetric fog lifts the mid tones (52 -> 36 without it).

## Notes
- The Cathedral flame effects 612311/612313 appear in the port only inside sfxbnd_c7020, at DS3's own values. 611000 is not found in the port.
- An earlier pass of F..XSF ran at the wrong spots (a script variable clash); it was redone. The two Discord focus steals (13:50Z, 14:31Z) left no visibly broken shot.

## Follow-up: F01, falloff 0.01 (DS3's own value), rest as main
- Files: `falloff01-numbers-full.txt`, `falloff01-numbers-mask.txt` and `falloff01-means-mask.txt`, holding A, F, F01 and X.
- **F01 measures the same as X (lights off) at every spot.** Masked means over the 4 headings, all 6 spots:

  | Variant | p50 gap | R/G gap | R/G bias |
  |---|---|---|---|
  | F01 | 12.0 | .101 | +.007 |
  | X | 9.1 | .098 | +.011 |

  Per spot p50, F01 against X:

  | Spot | F01 | X |
  |---|---|---|
  | Farron | 14.1 | 13.9 |
  | Rosaria | 29.0 | 29.5 |
  | Firelink | 23.1 | 22.9 |
  | Kiln | 5.8 | 5.8 |

- So in Elden Ring, falloff 0.01 puts the light out entirely. ER doesn't read this field the way DS3 does, and DS3's value can't be copied over as is.
- The Cleansing Chapel is the one exception: F01 p50 46 against X 32, with R/G .81. Its wall torch keeps some light, but turns blue-white instead of warm. The shot noise there is high (see XS above).
