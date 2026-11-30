# Slot 6f: original vs A1 (auto exposure off at 3.9) on every ported map, content 1.0.857 (2026-11-30)

Two game starts, ray tracing MAX (Devin's GraphicsConfig), F7Block on.
- **Original:** the 111 as-built draw param files (exposure 3.9, auto exposure on).
- **A1:** the same 111 files with auto exposure off at 3.9.

Restore: 115 files hash-checked (saves, GraphicsConfig, Firelink map, 111 draw params), 0 mismatches. Nothing left running. The Dreg Heap warp (F1 run tab) loaded both times, at the new run start by the first bonfire.

**Side-by-side images** (BEFORE original | AFTER A1 | DS3 reference, one per spot) are on the PC in `Work\scratch\night-1129\light6f\sheets\6f-1-fl.jpg` ... `6f-7-dh.jpg`. They are not pushed: they contain wiki screenshots and this repository is public. Reference sources are in `SOURCES.md`.

## Luma (8-bit, Rec.709; mean / p10 / median / p90 of the whole frame; `luma-6f.tsv`)

| Spot (view) | Original | A1 | DS3 reference | Closer to DS3 |
|---|---|---|---|---|
| Firelink bonfire (fl-1) | 66 / 12 / 67 / 124 | 56 / 14 / 56 / 103 | 31 / 1 / 16 / 77 (Fandom 4K, unlit bonfire) | **A1** (both still brighter, the room is lit flat) |
| Firelink courtyard (yard-3) | 86 / 36 / 74 / 151 | 76 / 30 / 65 / 132 | 121 / 19 / 104 / 246 (sun shafts, other view) | original |
| High Wall (hw-1) | 113 / 16 / 106 / 223 | 105 / 15 / 96 / 215 | 134 / 27 / 123 / 241 (wide vista) | original |
| Cathedral of the Deep (cd-1) | 42 / 8 / 32 / 87 | 38 / 11 / 33 / 73 | 56 / 17 / 50 / 101 (Deacons floor, candles, top-down) | original, slightly |
| Painted World start (pw-2) | 64 / 22 / 39 / 159 | 55 / 18 / 32 / 139 | 52 / 27 / 39 / 90 (chapel inside; not the same hall) | A1 (mean and bright end) |
| Lothric Castle (lc-2) | 113 / 37 / 100 / 214 | 105 / 33 / 90 / 203 | 130 / 71 / 119 / 201 (castle front, golden sky) | original |
| Dreg Heap start (dh-1) | 46 / 12 / 25 / 110 | 37 / 9 / 19 / 89 | 34 / 10 / 25 / 67 (the first bonfire room, same room) | **A1** |

The 4-view means move the same way. A1 is 8-15 % darker everywhere:

| | Firelink | courtyard | High Wall | Cathedral | Painted World | Lothric | Dreg Heap |
|---|---|---|---|---|---|---|---|
| original | 63 | 78 | 112 | 41 | 60 | 100 | 49 |
| A1 | 53 | 67 | 98 | 36 | 51 | 91 | 40 |

## Verdict per map

The references are similar views, not the same spots (except the Dreg Heap bonfire room and the Firelink shrine). So read these as directions, not exact targets.
- **Firelink inside (m45_00): A1.** It confirms L1, where A1 matched DS3 best on the floor/walls/throne regions. The remaining difference is flat lighting, not exposure.
- **Dreg Heap (m11_70): A1.** It is the same room as the reference; A1's mean 37 and p90 89 are closer to DS3's 34 / 67 than the original's 46 / 110.
- **Painted World (m19_70): A1, tentatively.** The reference is a different interior.
- **High Wall (m45_01), Lothric Castle (m45_03), Firelink courtyard (outdoors on m45_00): keep auto exposure.** These bright outdoor views are already at or below DS3, and A1 makes them darker.
- **Cathedral of the Deep (m45_05): keep auto exposure, low confidence.**
  - Both versions are darker than the reference, which shows a candle-lit floor from above.
  - The warp view itself shows a round, tiered arena. It looks more like Elden Ring's colosseum than DS3's cathedral nave. Worth a look by whoever owns the map port.

So auto exposure off is right for the dark interiors and wrong for bright outdoor maps. One global setting doesn't fit both.
- Per slot: A1 for interior maps (Firelink, the Dreg Heap, likely the Painted World), auto exposure kept for the outdoor ones.
- Firelink itself has both its shrine (interior) and its courtyard in one draw param file. A1 there costs the courtyard about 10 % brightness (86 -> 76 against DS3's 121, a different view).
