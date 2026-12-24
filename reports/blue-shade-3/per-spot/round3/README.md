# Blue shade, third start: BS3-4, what lights the walls (2026-12-23)

A measurement, not a fix. The build is b516, the same tree as main fab0ed3. Six spots, 4 headings, player-masked, each variant its own game start. Every variant drops the Cathedral haze: the 76 regions that place effect 900835030, and no others.

## Short answers

1. **At Firelink the baked volumes light the walls and their colour gets through.** At Farron and Flameless they give very little.
2. **What is left with every light off is not fog.** At Firelink and Farron it is mostly a raised black: the port's black is 8,8,8 where DS3's is 2,2,2. In the Cathedral a directional light is still on.
3. **The Cathedral's leftover light is probably "LocalLight2".** The port's place files for that slot switch it on at strength 0.5.
4. **900835030 alone is the haze.** Dropping only its regions gives the Chapel p50 21.6 and Rosaria 21.9. Dropping all 92 effects in BS3-3 gave 21.6 and 22.0.

## Each source's light

Mean linear R G B x1000, by subtraction between variants. Tone mapping is not linear, so read these as rough shares.

| spot | DS3 | as built (N) | lamps (N-NL0) | effect lights (N-NE0) | volumes (B0-B0V0) | left with all off (B0V0) |
|---|---|---|---|---|---|---|
| Firelink | 18.1 19.2 23.1 | 17.9 16.7 19.5 | 1.0 1.2 1.6 | 3.9 1.9 1.1 | **5.9 7.8 11.1** | 7.2 6.0 5.7 |
| Farron | 15.4 15.6 17.7 | 12.0 11.9 12.7 | 2.5 4.3 5.5 | 1.2 0.4 0.2 | 1.4 1.7 1.6 | 6.5 5.3 5.2 |
| Flameless | 10.0 8.2 8.0 | 6.7 5.7 7.4 | 0.3 0.4 0.6 | 0.4 0.1 0.1 | 0.0 0.2 0.3 | 5.1 3.7 4.7 |
| High Wall | 188.7 160.2 100.8 | 228.3 223.6 181.2 | 4.5 4.1 3.2 | 17.9 12.9 7.7 | 4.4 5.7 6.2 | 117.2 114.9 83.5 (sky in frame) |
| Chapel | 20.4 17.5 22.7 | 27.7 20.7 21.1 | 1.1 0.6 0.6 | 12.2 6.1 3.0 | 0.3 0.3 0.3 | **14.2 13.5 17.1** |
| Rosaria | 48.5 48.4 64.5 | 20.1 17.2 20.5 | 1.4 1.5 2.2 | 4.1 2.2 1.2 | 0.3 0.3 0.3 | **14.3 13.1 16.7** |

All variants with p10, p50, mean R G B, R/G and B/G are in `table-mask.md` and `table-full.md`. The numbers per heading are in `numbers-*.txt`. `sheets/<id>.jpg` shows DS3 | N | B0 | B0V0 | B0W | B0B.

## Does the volume's colour reach the frame?

B/G of the volumes' own share (variant minus B0V0):

| spot | volume B/G as built | frame, as built | frame, white volumes (B0W) | frame, blue volumes, B/G 3 (B0B) |
|---|---|---|---|---|
| Firelink | 1.65 | 1.42 | 0.99 | 2.17 |
| Farron | 1.50 | 0.94 | 0.76 | 1.47 |
| High Wall | 1.34 | 1.09 | 1.06 | 1.56 |

- **Firelink:** white volumes give white light and blue ones blue light, so Elden Ring reads the colour the way the porter writes it.
- **Farron:** the walls take about a quarter of the blue away (white light comes back at 0.76), and the volumes' share is small.
- **Flameless, Chapel, Rosaria:** the volumes' share is too small to measure a colour.

**Brightness does not follow the volumes across spots.** Farron's volume is four times Firelink's against open sky (alpha 65 against 47), but gives a fifth of the light. Flameless has nearly Firelink's alpha (44) and gives almost none. This run doesn't say why. Darker wall textures or a different box in use are both possible.

## The raised black

With every light off, half of Firelink's upper frame is exactly 8,8,8, and Farron's is 8,8,10.

| spot | DS3's darkest 1% | port's darkest 1%, lights off | port as built |
|---|---|---|---|
| Firelink, 90 | 2.0 | 8.0 | 11.1 |
| Farron, 0 | 5.9 | 8.0 | 8.1 |
| Flameless, 0 | 0.3 | 3.6 | 7.6 |
| Chapel, 0 | 12.4 | 3.6 | 6.1 |

At Firelink and Farron the port cannot draw darker than 8. That adds an even grey to every dark pixel and pulls dark blue toward grey. It comes after lighting, so it must be the tone curve or the grading table; which one wasn't tested.

## The Cathedral's leftover light

- With volumes, lamps, effect lights, sun and fog all off, the Chapel's walls are still lit and shaded (p50 14.8, B/G 1.27). `sheets/3501950.jpg` shows it in column B0V0.
- m45_05's place files 0100, 0200 and 0300 have `Directional Enable LocalLight2` = True in their first light set, with DiffColor2 = 0.845 0.871 1 at **0.5**. In the other four slots every room light set has it off; only the character and floor sets, 1000 and 1100, have it on, as they do in all slots.
- DS3 has that light too, as light sets 100 and up in m35_00_0000: 0.752 0.907 1 at **0.2**. Its set 0 has the switch on but the colour black.
- The variants here did not switch LocalLight2 off, so this is a strong lead and not a proof. A run with it off would settle it.

## Also seen in DS3's files

DS3's second directional light (`DiffColor1`) is blue in every light set printed for m35: 0.69 0.79 1 at 0.3, 0.56 0.74 1 at 0.37, 0.73 0.79 1 at 0.42. The port writes it with strength 0 on every slot (PR 511, "no second (fill) light"). That is one place DS3's blue on walls could come from. It wasn't tested here.

## Notes

- One shot was black and is left out: B0W at the Chapel, heading 90.
- High Wall still has its sky and sunlit distance in B0V0, so its last column isn't room light.
- `port-log-lines.txt` has the "lamps:" and "one light scale" lines for the five DS3 maps. The lamps line is only the first 0000 light file of each map; other map states are left out by the porter.
