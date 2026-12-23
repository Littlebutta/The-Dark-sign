# Blue shade, third start: BS3-2 per-spot measurements (2026-12-23)

A measurement only, with no fix in it. It covers six bonfires and three parts:

- **A.** DS3's probes near each bonfire.
- **B.** The port's light volumes and reflection cubes at the same place.
- **C.** In-game shots with parts of the lighting switched off.

## Build and tools

The port build is main d6a1480: #511, #512 falloff 0.25, #513 live lamps and #514 Dominant Light tint. For these six spots it is the A/B overlay `P25-100/A/A/DYN/DOM`:

- the rv3 full build (main a18e3bc);
- falloff 0.25;
- lamp records with UnkC0 00-01-00-00;
- the m45_00 and m45_04 envmap binders from a one-map port at 0f03e2f (the #514 tint).

`tool/` is `bs3`, a small program built against the porter's own code (`MapBakedLight`, `MapLightAreas`, `MapLightDiag`, `MapEnvironment`) at main d6a1480. It has three modes:

- `probes <ds3 map> <entity> 4` (A)
  - Reads the map's btpb with `MapBakedLight.ReadProbes`, which moves the probes by the MSB map offset, and takes `OpenSky` from it.
  - Lists the probes within 4 m of the bonfire part plus the 8 nearest.
- `envspot <mod> <slot> x y z` (B)
  - Lists every environment box holding the point, the winner first (largest UnkT34).
  - For each box: the W texel of the box's own volume at the point (box-local position over the volume's extent), and the reflection cube's grey.
  - The volume colour is decoded the way `MapBakedLight.Encode` writes it (127.5 + 127.5·c/max).
  - Brightness = (alpha / the map's open-sky alpha)^2.2.
- `blackcubes <binder> <out>` (C, B0C): every GILM cube in a binder set to black BC6H, with the volumes kept.

The ER position is the DS3 reference position (MSB part space = ER world space for these slots).

## A and B side by side

Brightness is over the map's open sky. The colour columns are R/G and B/G.

| spot | DS3 probes (≤4 m) | DS3 bright | DS3 R/G | DS3 B/G | winning box (UnkT34) | volume bright | vol R/G | vol B/G | map-wide 900 bright | 900 R/G | 900 B/G | cube grey (winner / 900 / host 000) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 4001950 Firelink | 63 | 0.078 | 0.89 | 1.38 | Env_Box406 (20), room | 0.125 | 0.67 | 1.65 | 0.088 | 0.69 | 1.65 | 0.0007 / 0.0098 / 0.0275 |
| 3301953 Farron | 9 | 0.471 | 0.91 | 1.53 | Env_Box320 (15), room | 0.527 | 0.65 | 1.50 | 0.162 | 0.58 | 1.65 | 0.0072 / 0.0105 / 0.0195 |
| 4101950 Flameless | 26 | 0.109 | 0.95 | 1.11 | Env_Box102 (10), room | 0.212 | 0.95 | 1.09 | 0.182 | 0.93 | 1.09 | 0.0001 / 0.0093 / 0.0200 |
| 3001950 High Wall | 238 | 0.585 | 0.93 | 1.35 | Env_Box100 (12), room | 0.597 | 0.94 | 1.34 | 0.597 | 0.94 | 1.34 | 0.0098 / 0.0019 / 0.0167 |
| 3501950 Chapel | 33 | ~0.001 (all 0 or 1) | - | - | Env_Box007 (13), room | 0 (alpha 0) | - | - | 0 (alpha 0) | - | - | 0.0000 / 0.0010 / 0.0095 |
| 3501952 Rosaria | 28 | 0 (all 0) | - | - | Env_Box904 (13), room | 0 (alpha 0) | - | - | 0 (alpha 0) | - | - | 0.0000 / 0.0010 / 0.0095 |

Every spot also sits in the host slot's own catch-all box **Env_Box000** (UnkT34 0, size 4500 m). Its GIIV0000 is grey, with RGB 252/252/252. Its brightness against the map's open sky is:

| spot | Env_Box000 brightness |
|---|---|
| Firelink | 0.91 |
| Farron | 0.93 |
| Flameless | 0.93 |
| High Wall | 0.85 |
| Chapel | 0.90 |
| Rosaria | 0.90 |

The full lines are in `B-port-volumes.txt` and `A-ds3-probes.txt`. The "baked light:" and "light areas:" log lines are in `B-port-log-lines.txt`:

- the rv3 full build, for the maps where the overlay keeps rv3's volumes;
- the 0f03e2f one-map ports, for m40 and m33.

## C. In game: 6 spots × 4 headings

The variants:

- **M** (as built) is `erref/dom-DOM`.
- **B0**:
  - effect lights off (bnd-L0);
  - sun and fog off (dp-XSF: sun 0, HeightFogDensity scale 0);
  - map lamps not drawn (rv3's lamp bytes, bake-only);
  - volumes and cubes as built.
- **B0C** is B0 with every GILM cube of the five slots black (`files-B0C`).

Each cell is the mean over 4 headings of p50, then R/G, then B/G. The noise floor between identical runs is up to 3.4 in p50 and 0.03 in R/G.

| spot | DS3 | M | B0 | B0C |
|---|---|---|---|---|
| Firelink | 16.4 .91 1.19 | 24.3 .97 1.17 | 21.8 .94 1.18 | 22.1 .94 1.19 |
| Farron | 21.3 .88 1.16 | 21.3 .97 1.06 | 13.8 1.02 1.04 | 13.0 1.03 1.04 |
| Flameless | 5.3 1.04 1.25 | 5.8 1.10 1.46 | 5.1 1.13 1.53 | 4.9 1.14 1.54 |
| High Wall | 80.3 1.05 .83 | 68.8 .98 .90 | 46.7 .96 .93 | 49.5 .96 .92 |
| Chapel | 24.1 .97 1.28 | 37.0 .88 1.20 | 37.7 .83 1.22 | 32.3 .84 1.24 |
| Rosaria | 49.4 .90 1.22 | 31.8 .93 1.21 | 29.4 .87 1.25 | 33.5 .84 1.25 |

These numbers are player-masked. The full-frame numbers are in `C-numbers-full.txt` and follow the same pattern. Per heading, see `C-numbers-mask.txt`. `sheets/<id>.jpg` shows DS3 | M | B0 | B0C per heading.

## What the numbers say

1. **The volumes' brightness at the spot follows DS3's probes.** The pairs are:

   | spot | volume | DS3 probes |
   |---|---|---|
   | High Wall | 0.60 | 0.59 |
   | Farron | 0.53 | 0.47 |
   | Firelink | 0.13 | 0.08 |
   | Flameless | 0.21 | 0.11 |
   | Cathedral | 0 | 0 |

   The bake reproduces what DS3's probes hold.

2. **The volumes' colour matches DS3's where there is no tint.** High Wall and Flameless match. At m40 and m33 the #514 tint makes the volume bluer or less red than DS3's probes:
   - Firelink B/G is 1.65 against 1.38.
   - Farron R/G is 0.65 against 0.91.

3. **That colour does not reach the frame.** With only the volumes and cubes left (B0):
   - Farron's frame is B/G 1.04, from a volume at 1.50. DS3's frame is 1.16.
   - Firelink's frame is 1.18, from 1.65.
   - Flameless's frame is 1.53, from a volume at 1.09. It is bluer than its volume.

   The frame's colour comes mostly from something other than the volume's colour.

4. **The reflection cubes barely matter at these spots.** Black cubes (B0C) move colour by 0.03 at most. They move masked p50 by:
   - -0.8 to +0.3 at Firelink, Farron and Flameless;
   - +2.8 at High Wall;
   - -5.4 at the Chapel and +4.1 at Rosaria.

   The two Cathedral spots share the same cubes but move in opposite directions, so the only results past the 3.4 noise floor have no consistent sign. The cubes are neutral grey and dim, 0.0001 to 0.03.

5. **Cathedral is lit by something that isn't DS3's light.**
   - DS3's probes at both Cathedral spots are 0. DS3 lights them with lamps and lightmaps, not probes.
   - The port's room and map-wide volumes there have alpha 0. The 3% floor is alpha 1.26 at m35, and BC7 rounds it to 0.
   - Even so, with effects, lamps, sun and height fog off, the Chapel frame is p50 37.7 against DS3's 24.1 (too bright). A blue-grey haze fills the room in every port column of `sheets/3501950.jpg`, and no DS3 column has it.
   - Two candidates are left once everything we switched off is gone:
     - the host's catch-all GIIV0000, which is grey at about 0.9 of open sky at every spot, if ER falls through to it when the winning box's texel is alpha 0 or blends boxes at all;
     - that haze, which `dp-XSF` doesn't remove, so it isn't HeightFog.

6. **What effects, lamps, sun and fog add (M − B0):**

   | spot | p50 added |
   |---|---|
   | Farron | +7.5 |
   | High Wall | +22 (sun) |
   | Firelink | +2.5 |
   | Rosaria | +2.4 |
   | Chapel | about 0 |
   | Flameless | +0.7 |

   Rosaria's DS3 frame (49.4) is far above anything the port puts there. Its gap is DS3's lamps and lightmap, which no part measured here carries.

Possible next measurements, not run:

- **B0H**: B0 with the GIIV0000 W alpha zeroed in the five slots. It answers whether the catch-all reaches the rooms.
- **A haze toggle at the Chapel**: the slot's fog volume file and the draw params' volumetric fog off.
