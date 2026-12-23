# DS3's local lights on the port's light sets: in-game A/B (2026-12-23)

Branch tested: claude/project-thread-6v8fa4 at a7be382 (MapLightSets.LocalLights). The base was main a18e3bc, which is launcher 1.0.1105 content.

## How it was tested
- One-map ports of m40 Firelink, m33 Farron Keep, m41 Kiln and m30 High Wall were made with the branch's porter (map-selftest passes).
- Compared with main, the branch's draw params differ only in the LightSet local light values and switches: LocalLight Angle, Diff and Spec 1/2, and Enable LocalLight1/2. This was checked with a param-by-param diff of each slot's base file.
- Each variant is a draw-param swap on a hard-link copy of the full main build (rv3). Only the 15 draw param files of the 4 slots differ.
- The game was started once per variant on the mod-only test save. The ErRef tester shot DS3's 4 reference headings at each spot.
- The variants:

  | Variant | Draw params |
  |---|---|
  | A | main |
  | L | the branch |
  | L3 | the branch, with LocalLight DiffColor1/2 W x1/3 on every set of the 4 slots |
  | LH | the branch, with Hemi Color Up/Down W 0 on every set of the 4 slots |

## Files
- `ab-numbers.txt` holds the luma p10/p50/p90 (0-255), red/green and blue/green per spot and heading, plus the mean gaps to DS3.
- `port-log-local-lights.txt` holds each map's port log line, which includes "DS3's local lights".
- `ds3-lightsets.tsv` is DS3's whole LightSet group for all 113 DS3 map draw param files (lvtest lsdump). It covers every ID, with the sun and second light, both local lights (colour, angle, switch), the hemisphere colours, giOcclusionRate and LightMask Influence. A `#` line starts each column layout. m21 and m22 use an older layout.
- `ds3-lightset-use.tsv` counts how many map pieces, objects and collisions of each DS3 map's MSB name each light set (lvtest lsuse).
- `ds3-sets-near-test-spots.txt` lists the light sets of the DS3 parts whose origin is within 40 m of each test spot.
- `sheets/<spot>-ds3-before-after.jpg` shows DS3 | main | branch at the 4 headings.

## Result
- The colour didn't move. Firelink blue/green is 1.06-1.10 in all four variants (DS3 1.16-1.28), and red/green 1.02-1.16 (DS3 0.84-0.93).
- Farron Keep and the Kiln are the same.
- The local lights show only as a little more light in Firelink's darkest tenth: p10 18.6 -> 22.1 at 0 deg, 16.1 -> 25.1 at 90 deg.
- At the Firelink spot, most nearby DS3 pieces use set 0 (176 pieces), not the blue room sets: 30 has 44 pieces, 40 has 39 and 31 has 4. Set 30's light is the weakest of the three (x0.3 in DS3, x0.122 after the map scale).
