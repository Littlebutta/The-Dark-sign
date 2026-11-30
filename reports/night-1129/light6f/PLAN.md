# Slot 6f plan (prepared offline 2026-11-30; no game run yet)

**Improved = A1:** auto exposure off at exposure 3.9 (Tone Map `Enable AutoExposure=0`, `Exposure=3.9`) in every draw param file of every ported slot. That is 111 files across m11_70, m11_72, m11_73, m19_70, m38_10-15 and m45_00-05. All 111 are 3.9 with auto exposure on in 1.0.851 (`orig-tone.tsv`).
- Working copies are on the PC: `night-1129\light6f\orig` (the 1.0.851 files with hashes) and `light6f\A1` (re-read: 111 x AE 0, 111 x 3.9).

**Run (`Light6f.ps1`):** two game starts with Devin's GraphicsConfig (ray tracing MAX) and F7Block on.
- **Original start:** `L6-Boot orig`, then `L6-ShotsA orig` and `L6-ShotsB orig`.
- **Improved start:** `L6-Boot A1`, then `L6-ShotsA A1` and `L6-ShotsB A1`.
- **End:** `L6-End` restores and hash-checks saves, GraphicsConfig, the Firelink map and all 111 draw params.
- Each spot is a 4-view sweep with 8 s settle per view.

| Spot | How | DS3 reference (final pick after the original shots) |
|---|---|---|
| Firelink bonfire | Ctrl+Shift+1 (as-built warp point) | Fandom "Firelink Shrine (DSIII) - 01" / Fextralife "Firelink bonfire" |
| Firelink courtyard | warp point moved to (203.7, -62.3, 589.5) in a copy of the map, Ctrl+Shift+1 | Fandom "Cemetery of Ash - 08" (the shrine from the courtyard path) / Fextralife "firelink shrine outsides" |
| High Wall | Ctrl+Shift+2 | Fandom "High Wall of Lothric - 06" / Fextralife "High wall of lothric" |
| Cathedral of the Deep | Ctrl+Shift+7 | Fandom Fire Fades 20180307131623 (cathedral floor) or AiQcX7p (Deacons) |
| Painted World start | Ctrl+Shift+4 | Fextralife "ariandel access" / Fandom "Priscilla Statue Ariandel" / Fandom 1280w snow bridge |
| Lothric Castle | Ctrl+Shift+5 | Fandom "Lothriccastle" / "Lothric Castle - 07" |
| Dreg Heap start | F1 > DS3 run tab > row 13 > Warp here (last, in case it hangs) | Fextralife "Dreg heap location" / Fandom WGFbC6Q |

**Output:** one image per spot: ORIGINAL (red bar) | IMPROVED A1 (green bar) | DS3 reference, using Sheet.ps1 with 3 columns. Luma of matching regions goes in a table.

**References:** URLs and credits are in `SOURCES.md`. The pictures stay on the PC (`night-1129\light6fref`, 33 files) because this repository is public.
