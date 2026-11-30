# Part L1: Firelink lighting variants in game (content 1.0.839, 2026-11-30 09:02-10:00Z)

Devin: Firelink looks "too bright, like the global illumination is turned up". Goal: match DS3.

**Setup:** content 1.0.839, ray tracing MAX (Devin's own GraphicsConfig). One game start per variant. Only `Mods\ER\param\drawparam\m45_00_0000.gparam.dcx` was changed; it is the draw param file every collision of the Firelink map uses (light set 100, no scene gparam).
- The High Wall (map 2) and Cathedral of the Deep (map 7) were shot unchanged in every start as controls. Their frame means stayed within the enemy-movement noise (High Wall 90-113, Cathedral 40-43).
- Shots per start:
  - Firelink bonfire: the as-built map warp, 4 views 90 degrees apart, with 8 s settle per view for auto exposure.
  - Courtyard: the warp point moved to a character spot outside the shrine (203.7, -62.3, 589.5), facing the shrine; 4 views.
  - High Wall: map warp, 4 views.
  - Cathedral of the Deep: map warp, 4 views.
- Framing was identical between starts.
- The map file was swapped only to move the warp point, and restored after every use.
- **Restore:** all 5 files hash-verified (saves, GraphicsConfig, gparam, map); 0 mismatches. Nothing left running.

| Variant | Change to m45_00_0000 |
|---|---|
| A0 | as built: exposure 3.9, auto exposure on (-0.6..+0.5) |
| A1 | auto exposure off, 3.9 |
| A2 | auto exposure off, 3.15 |
| A3 | auto exposure off, 2.6 |
| A4 | A2 + Hemi Color Up strength 0 (DS3 has 0) |
| A5 | A4 + DS3's grade: ColorV 1.0 (built 1.2), ColorS 0.8 (built 1.0) |
| A6 | as built + Hemi Color Up strength 0 only |

## Results (`game-luma.tsv`, regions in `game-regions.tsv`, the same tool and method as `../ref-luma.tsv`)

Inside the shrine (mean 8-bit luma; floor = snow, 4 views; walls 3 views; throne candles 2 views):

| | floor | walls | throne | shadow | frame median | frame p90 | RMS stops vs DS3 mid | vs Fandom | vs Fextralife |
|---|---|---|---|---|---|---|---|---|---|
| **DS3 Fandom (4K)** | 81 | 15 | 38 | 7 | 20 | 51-77 | | | |
| **DS3 Fextralife** | 75 | 28 | 59 | 28 | 46 | 77-92 | | | |
| A0 as built | **100** | 18 | 45 | 16 | 53 | **124** | 0.37 | 0.85 | 0.54 |
| A1 AE off 3.9 | 82 | 15 | 45 | 17 | 45 | 103 | **0.32** | 0.79 | 0.56 |
| A2 AE off 3.15 | 62 | 14 | 44 | 10 | 36 | 80 | 0.49 | **0.51** | 0.85 |
| A3 AE off 2.6 | 50 | 9 | 42 | 7 | 31 | 66 | 0.89 | 0.56 | 1.25 |
| A4 A2 + Hemi 0 | 62 | 11 | 44 | 11 | 36 | 80 | 0.55 | 0.57 | 0.90 |
| A5 A4 + DS3 grade | 56 | 11 | 41 | 15 | 32 | 72 | 0.53 | 0.67 | 0.84 |
| A6 A0 + Hemi 0 | 101 | 18 | 44 | 16 | 54 | 124 | 0.38 | 0.85 | 0.55 |

RMS stops = root mean square of log2(game / reference) over floor, walls, throne, shadow and frame median (`score.txt`). The views are similar, not identical, to the references, so the region values are the fairer comparison.

Outside (courtyard; not the same spot as DS3's outside reference, which is sky 224, frame 98):

| | A0 | A1 | A2 | A3 | A4 | A5 | A6 |
|---|---|---|---|---|---|---|---|
| sky | 217 | 200 | 173 | 152 | 173 | 163 | 217 |
| frame | 77 | 67 | 55 | 46 | 53 | 50 | 77 |

## What it shows

1. **The brightness comes from auto exposure, not from the light terms.**
   - As built (A0), auto exposure lifts the dark shrine about 0.3 stops above the fixed 3.9 exposure (A1): snow floor 100 vs 82, bright end p90 124 vs 103.
   - The snowy floor and other bright surfaces are where A0 overshoots DS3: floor 100 against DS3's 75-81, p90 124 against 77-92.
   - Walls, throne candles and shadows are already inside DS3's range in A0.
2. **Hemi Color Up (the even light from above) does almost nothing measurable.**
   - A6 = A0 within 1 luma everywhere.
   - A4 vs A2: walls -3, shadows +1.
   - So it is not the "GI turned up" look.
3. **DS3's grade (A5 vs A4):** floor -6 and the throne a little dimmer; small.
4. **Best match:**
   - Inside: **A1 (auto exposure off, exposure 3.9)**, 0.32 stops RMS from the middle of the two DS3 sources. Floor 82 equals DS3's, and the frame bright end drops from 124 to 103.
   - A2 (3.15) matches the darker Fandom capture best (0.51) but puts the floor at 62, under both sources.
   - A3 is too dark everywhere.
   - Outside: A0/A1 keep the sky at DS3's level (217/200 vs 224); A2 already dims it to 173.
   - **Recommendation: A1, fixed exposure 3.9 with auto exposure off for the Firelink slot.** A2 is the step to try if Devin still finds it bright.
5. **What exposure does not fix, seen in the BEFORE/AFTER sheets:**
   - DS3's shrine has deep blacks and bright pools around the candles: frame p90/p10 is 77 in the Fandom capture.
   - The port's shrine is evenly lit: p90/p10 is about 9-12 in every variant.
   - The snow is lit the same everywhere, so the room reads flat at any exposure. This is the baked light / light volume side (`../portlog-firelink-1.0.792.txt`: median probe at 0.35 of open sky, alpha 60.6 vs the colosseum's 56, environment light at 1.08), not the tone map.
   - Changing that is a porter change, not tested here.

Sheets (`sheets/`, BEFORE red = A0 as built, AFTER green = variant):
- `L1-DS3-vs-A0-A1-A2.jpg`: DS3 references against A0, A1 and A2, same two views.
- `L1-A0-vs-A1.jpg` through `L1-A0-vs-A6.jpg`: bonfire towards the thrones, a side view, and the courtyard.
- Shots in `shots/`: all four bonfire views, two courtyard views, and one view each of the High Wall and the Cathedral of the Deep, per variant.

## Fire Keeper kneel check (A0 start): **FAIL**

Steps: map warp to Firelink, warp point moved in front of the Fire Keeper. Talk (3 dialogue lines), Level Up (she speaks, the Level Up screen opens), Q closes it back to her menu, Q closes the menu.

Result (`sheets/L1-firekeeper-kneel-FAIL.jpg`):
- The player **kneels** when the Level Up screen closes.
- The player **stays kneeling** after her menu is closed: at 6 s and again about 60 s later ("E: Talk" prompt shown, still kneeling).

`people:` log lines for flags 1030290996-1030290999 (`fk-flags.txt`):
```
09:11:59 551.1 s flag 1030290996 off -> ON  (c7041_9000 (45000700), event 1038291042 line 2 IF Event Flag)
09:11:59 551.1 s flag 1030290997 off -> ON  (c7041_9000, event 1038291043 line 2 IF Event Flag)
09:11:59 551.1 s flag 1030290999 off -> ON  (c7041_9000, event 1038291043 line 3 Set Event Flag)
09:12:02 554.3 s flag 1030290996 ON -> off  (event 1038291042 line 2)
09:12:02 554.3 s flag 1030290997 ON -> off  (event 1038291043 line 2)
```
- **1030290998 never changed.**
- 1030290999 went ON and stayed ON.
- So the kneel sequence started (996/997/999), but whatever 998 stands for (likely the "stand up" step) never fired.

## Folded items (A0 start)

- **#376 ambient sound banks:** `Mods\ER\sd\cs_m45_000.bnk` ... `cs_m45_004.bnk` exist (the port log: cs_m45_000 has 1 looping sound for Firelink, cs_m45_001 has 10 for the High Wall).
  - The me3 log of this run (Firelink, High Wall and Cathedral visited) has **no override line for any cs_m45_*.bnk**.
  - It has overrides for cs_main.bnk, cs_c7054.bnk, vc9xx.bnk and aeg990_001.bnk.
  - So the game never asked for the map banks: **not working on 1.0.839**, or the game requests them under another name.
- **#369 validator:** `Work\reports\validate-mod.txt` (02:23, the 1.0.839 build) shows 309 errors, 0 warnings:
  - 283 Play_c sound events missing from cs_main.bnk.
  - 12 animation files that the animation track plays but no player animation binder has.
  - 11 more animation files no player animation binder has.
  - 3 bad event times.
  - Same as 1.0.824 and 1.0.831.
- **Not done** (kept the slot to the lighting runs; they need F1 menu rows I have not mapped on the #379 menu): F1 warps to Dancer and Wolnir (#370), Roundtable Fire Keeper travel (#373), Twin Princes helper (#371).
