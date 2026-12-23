# Blue shade, third start: BS3-3 (2026-12-23)

A measurement, not a fix. Question: does the host's grey catch-all volume GIIV0000 light the port's dark rooms, or does something else?

**Answer: neither the catch-all nor alpha-0 volumes light them. The Cathedral's extra light is a placed haze effect, 900835030 (DS3's 835030).**

## Setup

The build is b516: main 5029f40 plus PR 516, the same tree as main fab0ed3. It includes PR 515, so black volume texels are now alpha 1. Every variant is a file swap on that build and its own game start. Each spot was shot at 4 headings. Enemies ignore the player, so no fights or item windows are in frame.

| variant | what it is |
|---|---|
| M | as built |
| MH | M with GIIV0000's W alpha at 0 in the five slots |
| B0 | effect lights, map lamps, sun and height fog off; volumes and cubes as built (black = alpha 1) |
| B0A0 | B0 with the volumes from before PR 515 (black = alpha 0) |
| B0H | B0 with GIIV0000's W alpha at 0 |
| MVF | M with `VolumetricFog Enable` false in the Cathedral slot's draw params (Cathedral only) |
| MNS | M without the 92 SFX regions of the Cathedral slot's layout (Cathedral only) |

- **There is no fog volume variant.** No m45 slot has a .fvb file, in vanilla Elden Ring or in the port.
- **B0Z became B0 against B0A0.** PR 515 already writes the alpha-1 floor. `alphas-old-new.txt` counts the texels: the Chapel's room volume went from 35,505 texels at alpha 0 to none.
- **In MH and B0H only W is zeroed.** GIIV0000's X, Y and Z are as built.

## Numbers

Each cell is the mean over 4 headings, player-masked: p50, then R/G, then B/G. The full-frame numbers in `numbers-full.txt` show the same.

| spot | DS3 | M | MH | B0 | B0A0 | B0H |
|---|---|---|---|---|---|---|
| Firelink | 16.4 .91 1.19 | 26.5 .97 1.15 | 26.1 .97 1.16 | 23.9 .94 1.17 | 21.2 .95 1.17 | 21.6 .94 1.17 |
| Farron | 21.3 .88 1.16 | 21.2 .97 1.06 | 21.2 .97 1.06 | 13.7 1.03 1.04 | 13.7 1.03 1.04 | 13.7 1.03 1.04 |
| Flameless | 5.3 1.04 1.25 | 9.1 .99 1.40 | 9.1 .98 1.40 | 4.9 1.15 1.59 | 5.1 1.15 1.57 | 5.0 1.15 1.59 |
| High Wall | 80.3 1.05 .83 | 95.6 .99 .92 | 97.5 .99 .92 | 37.7 .95 .95 | 52.3 .96 .92 | 43.7 .96 .93 |
| Chapel | 24.1 .97 1.28 | 41.6 .95 1.17 | 44.3 .92 1.16 | 40.0 .81 1.23 | 38.7 .83 1.24 | 39.5 .82 1.24 |
| Rosaria | 49.4 .90 1.22 | 35.9 .93 1.20 | 40.2 .91 1.19 | 37.6 .84 1.24 | 39.4 .82 1.23 | 34.4 .85 1.25 |

| spot | DS3 | M | MVF | MNS |
|---|---|---|---|---|
| Chapel | 24.1 .97 1.28 | 41.6 .95 1.17 | 43.1 .95 1.16 | **21.6 1.10 1.12** |
| Rosaria | 49.4 .90 1.22 | 35.9 .93 1.20 | 40.3 .91 1.20 | **22.0 1.05 1.19** |

Farron and Flameless repeat to within 0.2 between variants that change nothing there. The Cathedral moves by about 4 because its haze drifts. High Wall moves by up to 15 in the B0 variants; I didn't find out why, so read nothing into its B0 columns.

## What it shows

1. **GIIV0000 does not light these rooms.** Taking it out changes nothing at Farron or Flameless and stays inside the run-to-run spread elsewhere (M to MH, B0 to B0H).
2. **Elden Ring does not fall through on alpha 0.** The Chapel is 40.0 with black at alpha 1 and 38.7 with black at alpha 0. PR 515 is still right to keep the floor, but it isn't what makes the Chapel bright.
3. **The Cathedral haze is a placed effect, not fog.**
   - Volumetric fog off leaves it as it was.
   - The layout without its SFX regions has none, and the Chapel's brightness drops from 41.6 to 21.6, against DS3's 24.1.
   - The layout places effect 900835030 at 8 points within 60 m of the Chapel's bonfire (nearest 2 m) and at 9 points around Rosaria's (nearest 6 m).
4. **The port draws that effect differently from DS3.** See `sheets/cathedral-haze.jpg`: DS3 has a smooth, faint veil, the port has separate thick puffs.
5. **With the haze gone, the port's walls are neutral and DS3's are blue.** Without the haze the Chapel is R/G 1.10 and B/G 1.12, against DS3's 0.97 and 1.28. Today the haze supplies most of the port's blue there. Correcting the haze alone will make both rooms less blue, and Rosaria darker still (22.0 against 49.4).

## Not tested

- MNS removes all 92 SFX regions, not only 900835030. That this effect is the haze rests on it being nearly the only one placed near both rooms. The others within 60 m are one 900830050 at 48 m from the Chapel and one 900800081 at 34 m from Rosaria.
- Why the port's version is thicker. The effect's conversion was not looked at here.
