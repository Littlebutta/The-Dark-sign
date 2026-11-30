# Part L: Firelink too bright (light1) - work in progress

Devin: "everything looks too bright like the global illumination is turned up". Goal: match DS3, not taste.
Content 1.0.792 for L0/L2; **content 1.0.824** (main a56bc81) installed 05:13Z for the L1 runs. **Status: L0 and L2 done; L1 waits for the PC** (other threads test first).

## L0 - DS3 references (`reference/`, `reference/SOURCES.md`)

12 pictures from the Dark Souls Wiki (Fandom) and Fextralife. Luma of fixed regions (`RegLuma.py`, Rec.709 on the stored 8-bit values, `ref-regions.tsv` -> `ref-luma.tsv`):

| Reference | View | frame mean | floor | walls | throne | shadow |
|---|---|---|---|---|---|---|
| fd-firelink-shrine-dsiii-01 (Fandom 4K) | entrance side over the unlit bonfire to the thrones | 30.5 | 81 | 13 | 41 | 7 |
| fd-firelinkinterior-ds3 (Fandom) | throne end | 30.8 | - | 17 | 35 | - |
| fx-firelink-5-thrones (Fextralife) | shrine floor facing thrones | 49.6 | 59 | 29 | 57 | 31 |
| fx-firelink-bonfire (Fextralife) | lit bonfire, Fire Keeper, thrones | 53.0 | 79 | 27 | 60 | 25 |
| fx-firelink-shrine (Fextralife, small) | thrones and bonfire ring | 57.0 | 88 | - | - | - |
| fx-firelink-andre (Fextralife) | Andre's corner | 36.7 | - | - | - | - |
| fx-firelink-shrine-outsides (Fextralife) | **outside**, path by the shrine | 98.1 | ground 37 | cliff 104 | sky 224 | - |

The two sites differ about 2x in the dark parts (walls 13-17 vs 27-29; shadows 7 vs 25-31): Fextralife's captures look gamma-lifted. DS3's inside is a dark frame (median 16-44) with bright snowy floor patches (floor ~60-90) and candle-lit thrones (35-60).

## L2 - port log, Firelink (DS3 m40_00_00_00 -> ER m45_00_00_00), 1.0.792 (`portlog-firelink-1.0.792.txt`)

- **Light scale / atmosphere:** light and exposure from m45_01_00_00 (85 values); exposure m45_00's own: 3.9 with auto exposure between 3.3 and 4.4; "one light scale for every map, set by the High Wall: DS3 exposure 2.3 (High Wall 2.3), lamps x0.407, sky light x0.813 (DS3 SH share 1, High Wall 0.5), sun 0.8 -> 0.325 (0.65 x the reference's 0.5)"; colour grading off; 0 of DS3's per-place draw params written (DS3 lacks 5).
- **Baked light:** 144,974 DS3 probes (88,840 without sun) in a 416 x 120 x 278 m volume, 2.0 m texels; DS3 open sky 877 = alpha 61, **median probe at 0.35 of open sky**; on the one light scale: 877 x 0.813 x 0.085 = **alpha 60.6** (the colosseum's own is 56); the even light past the probes and the reflections at 1.08 of the colosseum's.
- **Light areas:** 13 of DS3's 31 rooms got their own light volume and reflection cube, 16 more share one; reflections 0.024-0.905 of open sky (median 0.173). Room 101 (93x64x62 m, 10038 probes): median 0.296 of open sky.
- **Environment light:** 21 binders, 84 light volume textures and 21 reflection cubes made one even grey at 1.08 of the colosseum's strength.
- **Lamps:** 44 DS3 lights (38 point, 6 spot) replace the host's 35; strengths x0.407; 2 spots turned down (12 -> 3, 7 -> 2.44).
- Light sets: 4563 of 4619 parts name a light set (4518 on set 0; 100 x45).

## Which draw param files are in force inside the shrine

All 48 collisions of the built m45_00 map have scene gparam sub ID -1 (none) and light set 100, so **m45_00_0000** (value ID 100 of its LightSet) is the file in force everywhere in the map, inside and outside. The slot also has s45_00_0020, s45_00_0021 (identical to m45_00_0000) and s45_00_0040 (sun 0.17 instead of 0.325). L1 swaps all four, so whichever the game picks gets the variant. **Re-read on 1.0.824:** the four m45_00 files dump identically to the ones read on 1.0.792 (all groups, all values), and the rebuilt map's 48 collisions still name no scene gparam and light set 100. All 20 files of m45_00, m45_01 and m45_05 have the Tone Map exposure, auto exposure, ColorV, ColorS and Hemi Color Up values the variants change.

What m45_00_0000 holds against DS3's m40_00_0000 (value ID 100):

| Value | Built (from m45_01, Caelid colosseum) | DS3 m40_00 |
|---|---|---|
| Exposure | 3.9, auto exposure on (-0.6..+0.5, middle grey -6.2) | 2.3 fixed (Yebis exposure; another tone curve, not comparable 1:1) |
| Sun (DiffColor0 strength) | 0.325 | 0.8 |
| Sky fill (DiffColor1 strength) | 0.5 | 0.793 |
| **Hemi Color Up (ambient from above)** | **(0.945, 0.945, 0.945) strength 0.1** | **strength 0** |
| Hemi Color Down | 0 | 0 |
| ColorV (brightness of the grade) | 1.2 | 1.0 |
| ColorS (saturation) | 1.0 | 0.8 |

The only ambient/GI-like term found in the gparam is **Hemi Color Up**: an even light from above on every surface, which DS3 has at 0 and the port inherits from the ER host. So variant A4 = A2 + Hemi Color Up strength 0 (DS3's value), instead of halving the fill light. ColorV 1.2 (20 % brighter grade) and ColorS 1.0 are the other host values DS3 lacks (1.0 and 0.8); A5 tests them.

## L1 plan (`Light1.ps1`)

One game start per variant, Devin's own GraphicsConfig (ray tracing MAX), every gparam of m45_00, m45_01 and m45_05 swapped the same way. Shots: Firelink bonfire 4-way sweep (8 s settle per view for auto exposure), courtyard if a fixed flight works, 45 m above the shrine 4-way, High Wall bonfire 4-way, Cathedral start 4-way.

| Variant | Tone Map | LightSet |
|---|---|---|
| A0 | as built (3.9, auto exposure on) | as built |
| A1 | auto exposure off, 3.9 | as built |
| A2 | auto exposure off, 3.15 | as built |
| A3 | auto exposure off, 2.6 | as built |
| A4 | auto exposure off, 3.15 | Hemi Color Up strength 0 |
| A5 | A4 + DS3's grade: ColorV 1.0, ColorS 0.8 | Hemi Color Up strength 0 |
| A6 | as built (3.9, auto exposure on) | Hemi Color Up strength 0 only (that term alone at the built exposure) |

Fog round 7 (Part F) is prepared in `Fog7.ps1`: fresh backup, and round 6's test map made again from the installed m38_10 map (three warp points moved, 25 enemies sunk 5000 m, `sink-F7.txt`, `SinkArgs.py`); checked against 1.0.753 it reproduces round 6's test map exactly. Adds the DirLight StartDist variant (D).
