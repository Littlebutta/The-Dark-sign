# A/B: DS3's Dominant Light colour on the baked light volumes (2026-12-23)

Change: claude/project-thread-7hdv48 0f03e2f (rebased as 872c3c9, same change). Each map's baked light volumes take
the map's DS3 Dominant Light R/G/B. Only two ported maps have a tilt today:

- m40 Firelink (slot m45_00): R/G/B 0.6/0.8/1, so the volumes are tinted x0.777/1.036/1.295 at the same brightness.
- m33 Farron (slot m45_04): R/G/B 0.8/1.1/1.1, so the volumes are tinted x0.772/1.062/1.062.

## How it was run

- **Base** = main with the live lamps (PR #513's bytes) and the falloff fix (#512). These are the overlay shots
  `erref\dyn-P25DYN`, taken about an hour before on the same overlay of ER-rv3.
- **Test** = the same, plus the 42 envmap binders of m45_00 and m45_04 from one-map ports with the 0f03e2f porter.
  Shots are in `erref\dom-DOM` (`Work\loop\RunDom.ps1`; Run-Multi.ps1 gained a 5th part, `files-<X>`).
- **Control:** a one-map port of m40 with main's porter gives envmap binders identical to ER-rv3's (21 of 21 the same).
  So the swapped files differ only by the tint.
- The six spots were used. The Cathedral torch spot is 3501950, which is one of the six. Its map (m35) has no DS3
  tilt, so it is unchanged.
- Measures are LookScore's player-masked and full-frame p50, R/G and B/G, against DS3 (`numbers-mask.txt`,
  `numbers-full.txt`).

## Results

Masked, per spot (mean of 4 headings), and the mean absolute gap to DS3 (p50 / R/G / B/G):

| spot | DS3 | before | after | gap before | gap after |
|---|---|---|---|---|---|
| **Firelink 4001950 (tinted)** | 16.4 / .91 / 1.19 | 24.8 / 1.00 / 1.13 | 24.3 / .97 / 1.17 | 8.3 / .092 / .060 | **7.9 / .062 / .030** |
| **Farron 3301953 (tinted)** | 21.3 / .88 / 1.16 | 21.4 / .98 / 1.06 | 21.3 / .97 / 1.06 | 2.9 / .105 / .100 | 2.8 / .095 / .100 |
| Kiln 4101950 (unchanged) | 5.3 / 1.04 / 1.25 | 5.8 / 1.10 / 1.47 | 5.8 / 1.10 / 1.46 | 1.0 / .052 / .210 | 1.0 / .057 / .205 |
| High Wall 3001950 (unchanged) | 80.3 / 1.05 / .83 | 71.2 / .98 / .90 | 68.8 / .98 / .90 | 10.0 / .068 / .065 | 13.9 / .065 / .063 |
| Cleansing Chapel 3501950 (unchanged, torch spot) | 24.1 / .97 / 1.28 | 39.5 / .88 / 1.20 | 37.0 / .88 / 1.20 | 15.4 / .100 / .080 | 13.0 / .103 / .080 |
| Rosaria 3501952 (unchanged) | 49.4 / .90 / 1.22 | 35.2 / .90 / 1.21 | 31.8 / .93 / 1.21 | 14.2 / .027 / .028 | 17.6 / .060 / .020 |

Full frame, Firelink: the gap goes from .115 / .085 to .087 / .052 (R/G / B/G). Farron: from .115 / .102 to
.105 / .102.

All six spots, masked: p50 gap 8.6 to 9.4, R/G .075 to .074, B/G .092 to .084.

## Reading

- At Firelink, the colour moves toward DS3: R/G 1.00 to .97 (DS3 .91) and B/G 1.13 to 1.17 (DS3 1.19). The colour
  gaps drop by about a third. Farron moves a little: R/G .98 to .97, with B/G unchanged.
- **Noise:** the four unchanged spots moved by up to 3.4 in p50 and .03 in R/G (Rosaria) between the two runs, with
  no file change. So the all-spot p50 change (8.6 to 9.4) is noise, and Farron's change is within it.
- At Firelink, the B/G gain (.060 to .030 masked, .085 to .052 full) is about the size of that noise. It goes the
  right way on all 4 headings, and the sheet shows slightly cooler stone at the 90 and 180 headings.
- Verdict: a small, correct-direction colour change on the two tinted maps, with no harm elsewhere. It is not a
  large effect on its own, because the volume tint only scales the baked fill.

Sheets: `sheets/<id>.jpg` show DS3 | BEFORE (main + live lamps) | AFTER (+ Dominant Light tint).
