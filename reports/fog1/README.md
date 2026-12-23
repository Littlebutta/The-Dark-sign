# Fog fix (claude/ds3-place-fog 8091a55): 72-spot audit against DS3 (2026-12-23)

The audit compares the full build fog1 (porter 8091a55 = main a18e3bc plus the fog fix) with rv3, the full build of main a18e3bc. Both were shot at the same spots, 4 headings each, with DS3's reference shots as the target.

The run stopped at 72 of 78 spots when Devin took his PC back. The 6 spots left (Ringed City end, Kiln) were not shot.

## Numbers

These are the mean gap to DS3 over 288 shots each (`numbers-full.txt`, `numbers-mask.txt`):

| | full p50 gap | p50 bias | R/G bias |
|---|---|---|---|
| main (rv3) | 19.0 | -6.3 | 0.055 |
| fog fix | 19.5 | 0.0 | 0.043 |

17 spots got closer to DS3 by more than the noise floor (3.4), and 20 got further away.

## What the sheets show

**The Painted World outdoors now matches DS3.** `painted-world.jpg` and `worst-best.jpg` show it:

| spot | p50 main | p50 fog fix | p50 DS3 |
|---|---|---|---|
| Ariandel snowfield (4501951) | 60 | 121 | 128 |

4501954 and 4501952 also get DS3's snow haze. This was the fix's goal.

**Painted World interiors now have a grey haze that DS3 doesn't have.** At the chapel cellar (4501953) and the hut (4501955), the fog fills rooms DS3 shows clear:

| spot | gap main | gap fog fix |
|---|---|---|
| 4501953 | 8.5 | 21.5 |
| 4501955 | 7.2 | 21.5 |

The place fog now shows, but it reaches places where DS3 has none.

**Most other big moves are not fog.** They are boss fights or pickup windows in frame, so these spots compare badly in any build:

- Lorian at 3411950;
- Demon in Pain at 5001950;
- the abyss effects at 3301952;
- the DS3 item window at 3701950.

## Status

Not opened as a PR, because the interior haze would be a visible regression.

This was the second attempt on the place fog. RULE 2 summary:

- **Attempt 1 (12-23, layout test P):** DS3's per-place draw params were made the base in game. The places then applied, but the Snowfield came out darker than DS3's white blizzard (gap p50 34 to 42).
- **Attempt 2 (this one):** DS3's place fog became the base, lit at 1.6 in DS3's colour and starting at DS3's distance. The outdoor snowstorm now matches, but the fog also covers interiors DS3 keeps clear.
