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

## Follow-up 2: strength, adaptation and the map lamp check (falloff 1 in every effect variant)

| Variant | Effects (common binder) | Lamps |
|---|---|---|
| F10 | multiplier /10 = DS3's own (bonfire 10, not 100); adaptation 1, volume 0.5 | main |
| F30 | multiplier x0.3 (3x DS3); adaptation 1, volume 0.5 | main |
| F10A0 | as F10, adaptation 0 | main |
| XL | point lights off (as X) | every lamp in the slot light files of Firelink (m45_00, 44 lamps), Farron (m45_04, 63) and the Cathedral (m45_05, 80) at x10 strength (lvtest scale, reach x1) |

**Files:**
- `strength-numbers-full.txt` and `strength-numbers-mask.txt`: A, F, F10, F30, F10A0, X and XL.
- `strength-means.txt`: means over the 4 headings.
- `sheets/pools-closeup.jpg`: close-ups of the light pools, DS3 | A | F | F10 | F30 | F10A0 | X | XL. It covers the Firelink, Farron and Kiln bonfires, the Cleansing Chapel wall torch and Rosaria's candelabra. DS3's camera frames each spot a little differently, so its crop has its own box. The Firelink DS3 crop misses the fire.
- `Crop-Pools.ps1`: the cropping script.

**Gaps to DS3, player masked, 24 shots:**

| Variant | p50 | p90 | R/G | B/G | p50 bias | R/G bias |
|---|---|---|---|---|---|---|
| A | 10.0 | 14.6 | .199 | .139 | +6.3 | +.174 |
| F | 8.4 | 10.2 | .180 | .135 | +3.9 | +.154 |
| F10 | 9.7 | 14.1 | .115 | .102 | -1.7 | +.049 |
| F30 | 7.5 | 12.7 | .134 | .115 | -0.6 | +.095 |
| F10A0 | 9.1 | 13.7 | .132 | .113 | +1.3 | +.080 |
| X | 9.1 | 14.8 | .098 | .103 | -3.8 | +.011 |
| XL | 9.2 | 14.9 | .100 | .105 | -3.4 | +.009 |

**Per spot (masked means: p50, R/G, B/G):**

| Spot | DS3 | A | F10 | F30 | F10A0 | X |
|---|---|---|---|---|---|---|
| Farron | 21.3 .88 1.16 | 23.5 1.34 .94 | 15.4 1.13 1.00 | 17.2 1.21 .98 | 16.6 1.18 .99 | 13.9 1.04 1.02 |
| Rosaria | 49.4 .90 1.22 | 54.5 1.08 1.01 | 36.8 .91 1.20 | 40.8 .97 1.14 | 39.7 .96 1.15 | 29.5 .85 1.26 |
| Chapel | 24.1 .98 1.28 | 44.3 .96 1.13 | 41.5 .86 1.20 | 34.9 .93 1.19 | 44.0 .88 1.18 | 31.9 .85 1.23 |
| Firelink | 17.0 .90 1.20 | 27.5 1.11 1.06 | 22.0 1.02 1.12 | 24.0 1.05 1.09 | 25.4 1.04 1.10 | 22.9 .98 1.14 |
| Kiln | 5.3 1.04 1.26 | 6.2 1.30 1.31 | 5.8 1.15 1.47 | 5.8 1.17 1.45 | 5.8 1.18 1.44 | 5.8 1.12 1.50 |

**What it shows:**
- **Strength sets the warm cast.**
  - F10, DS3's own strength, takes away most of it. The red/green bias goes from +.174 to +.049, and Rosaria's colour lands on DS3's (.91/1.20 against .90/1.22).
  - The rooms are darker than DS3 at F10: Rosaria p50 is 37 against 49, Farron 15 against 21.
  - F30 sits halfway: brightness closest to DS3 (p50 gap 7.5) but warmer (bias +.095).
- **Adaptation 0 (F10A0)** acts like a strength of about x2-3 over F10. It is brighter and warmer than F10, close to F30.
- **The pools in the close-ups:**
  - F10: the bonfire and torch pools barely read as lit. The flame sprite glows, but the floor and wall around it stay dark.
  - F30 and F10A0: small pools and a faint warm patch on the Chapel wall.
  - A: the whole wall or floor is orange, wider than DS3's pools.
  - DS3's pools are small and bright: warm floor around the Farron and Kiln bonfires, a warm wall patch at the Chapel torch, a warm wall behind Rosaria's candelabra.
  - None of the strengths gives DS3's small-but-bright shape. A stronger light also spreads its warmth further.
- **XL measures the same as X** at every spot (mean gaps within 0.03, per-spot p50 within the shot noise). The x10 lamps in the Firelink, Farron and Cathedral slot light files are not drawn.

**Where "map lamps never drawn" comes from:** in-game tests in this loop on 2026-12-22 (~22:10-23:40Z), with the tool loop/tools/lvtest and the overlay scratch/lvtest/ER-lv.
- 20x strength and 2x reach on every lamp in the Undead Settlement (m45_02), High Wall (m45_01) and Irithyll Dungeon (m38_12) slot .btl files changed nothing.
- 160 added lamps at the Settlement's candles changed nothing.
- Six of Elden Ring's own lamps moved from Makar's arena into m38_12, 3 m from the test spot, changed nothing.
- The same 20x edit on Makar's arena itself (m39_20, an Elden Ring map) lit it up white.
- The game does open every slot .btl (me3 log). Ruled out: compression, light record fields, name prefix, the .mfr sphere, LightSet draw params.
- The cause is still open. Today's XL repeats the result on three more slots.

## Follow-up 3: falloff x strength (adaptation 1, volume 0.5 throughout)

| Variant | Falloff | Strength |
|---|---|---|
| P5-30 | 0.5 | x30 |
| P5-100 | 0.5 | x100 (main) |
| P25-100 | 0.25 | x100 |
| P25-300 | 0.25 | x300 |

Main itself is radius/4 at x100, and F30 is 1 at x30.

**Files:**
- `shape-numbers-full.txt` and `shape-numbers-mask.txt`: A, F, F30, the four new variants and X.
- `shape-means.txt`: means over the 4 headings.
- `sheets/pools-shape.jpg`: pool close-ups, DS3 | A | F30 | P5-30 | P5-100 | P25-100 | P25-300 | X.

**Gaps to DS3, player masked, 24 shots:**

| Variant | p50 | p90 | R/G | B/G | p50 bias | R/G bias |
|---|---|---|---|---|---|---|
| A | 10.0 | 14.6 | .199 | .139 | +6.3 | +.174 |
| F30 | 7.5 | 12.7 | .134 | .115 | -0.6 | +.095 |
| P5-30 | 9.0 | 14.5 | .108 | .100 | -2.4 | +.051 |
| P5-100 | 6.9 | 12.8 | .128 | .113 | -0.8 | +.092 |
| P25-100 | 8.1 | 13.6 | .103 | .101 | -1.8 | +.040 |
| P25-300 | 8.4 | 14.6 | .126 | .113 | -0.2 | +.075 |
| X | 9.1 | 14.8 | .098 | .103 | -3.8 | +.011 |

**What it shows:**
- **The falloff value sets how far a light spreads.** A smaller value gives a tighter pool. Whole-room colour and brightness move little between the four variants. The pools in the close-ups move a lot:
  - **P25-300** gives the Chapel wall torch a bright warm patch close around the torch with dark wall beyond it. Of all variants so far, that is the shape nearest DS3's.
  - **P25-100** gives Farron's and Kiln's bonfires a small warm floor ring and keeps the rest of the room blue-grey (Farron R/G 1.11, against 1.34 on A).
  - **The 0.5 variants** sit between that and F30.
- **P25-100 is the best colour of the lit variants:** R/G gap .103, bias +.040, close to lights-off X (+.011), while its pools still read as lit.
- **P5-100 is the best brightness** (p50 gap 6.9), but warmer.
- **The rooms stay darker than DS3 overall** at Rosaria and Farron, whatever the lights do (Rosaria p50 about 38 against 49). That part isn't from the effect lights.

## Full build check of the fix (claude/project-thread-6v8fa4 afe08eb, 2026-12-23)

The fix (effect-light falloff 0.25 where DS3's is below 0.5, so P25-100) built in full (`fo1`: weapons 11.3 min,
maps 22.2 min, 0 FAIL, 48 WARN, the same as main) and shot at the same 6 spots, 4 headings each, same tools.
Before = `mx-A` (main a18e3bc as built), the overlay test of the same setting = `mx2-P25-100`.

Means over 24 shots:

| | p50 gap | R/G gap | R/G bias | B/G gap | p50 bias |
|---|---|---|---|---|---|
| player masked: before (main) | 10.0 | .199 | +.174 | .139 | +6.3 |
| player masked: P25-100 overlay | 8.1 | .103 | +.040 | .101 | -1.8 |
| player masked: **after (full build)** | 9.6 | **.098** | +.062 | .111 | -0.8 |
| full frame: before (main) | 9.1 | .207 | +.188 | .134 | +4.2 |
| full frame: **after (full build)** | 9.7 | **.101** | +.071 | .098 | -2.7 |

Per spot, player masked (p50 brightness, R/G):

| Spot | DS3 | before | after |
|---|---|---|---|
| Firelink Shrine 4001950 | 16.5, 0.91 | 27.5, 1.11 | 22.7, 1.02 |
| Farron Keep 3301953 | 21.3, 0.88 | 23.5, 1.34 | 15.0, 1.11 |
| Flameless Shrine 4101950 | 5.3, 1.05 | 6.2, 1.30 | 5.9, 1.14 |
| High Wall 3001950 | 80.3, 1.05 | 79.0, 1.02 | 76.3, 0.99 |
| Rosaria's Bed Chamber 3501952 | 49.4, 0.90 | 54.5, 1.09 | 33.5, 0.93 |
| Cleansing Chapel 3501950 | 24.1, 0.98 | 44.3, 0.96 | 38.9, 0.93 |

Result: the full build does what the overlay test showed. The warm red-orange cast over dark rooms is gone (R/G gap
halved, .199 to .098; the bonfires now light a small pool instead of the whole room). What it does not do: the rooms
are now neutral grey-dark, not DS3's blue (B/G gap .139 to .111; DS3's R/G 0.88 to 0.91 at Farron and Firelink against
1.11 and 1.02 after), and two rooms lost light they need (Farron p50 23.5 to 15.0, DS3 21.3; Rosaria 54.5 to 33.5,
DS3 49.4). The Flameless Shrine spot hit a slow load on this run (log: still loading after the wait at the first
heading); its shots are all usable.

Sheets (DS3 | before | after, 4 headings): `sheets/fo1/<spot id>.jpg`. Numbers: `fo1-numbers-full.txt`,
`fo1-numbers-mask.txt`.
