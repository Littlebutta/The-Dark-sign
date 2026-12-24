# Haze and smoke: DS3's map effects were about 7 times too bright (2026-12-24)

Game runs on ER-b516 with the corrected lamps (#519) in every variant. 13 bonfires, 4 views each, median brightness (0 to 255) against DS3.

| effects drawn at | mean gap | average difference | R/G gap | B/G gap |
|---|---|---|---|---|
| DS3's strength (now) | 15.1 | +6.9 | 0.062 | 0.063 |
| 0.38 | 13.7 | +5.0 | 0.061 | 0.059 |
| **0.13** | **12.4** | **+0.1** | 0.068 | 0.062 |

0.13 is not fitted. Both games draw an effect's colour the same way, so an effect keeps its place in the picture only if it is scaled like the
light around it. The port lights DS3's maps at 0.407 of DS3's sun, and Elden Ring divides that light by pi where DS3 does not: 0.407 / pi = 0.13.

- Closer by more than the run noise (3.4) at 5 spots: Cleansing Chapel 43 -> 26 (DS3 24), Grand Archives 44 -> 34 (27), Lothric hall 57 -> 47 (44) among them.
- Further at 2: Rosaria 38 -> 27 (DS3 49) and Knight's Rest 51 -> 39 (DS3 63). Haze hid that both places are too dark.
- Side effect found: with every layer dimmed, the heat shimmer painted a black square round bonfires. It draws the scene itself, so it must keep its value.

**The fix** (branch claude/effect-strength): only the effects DS3's maps use, and the ones they play, at 0.13. Heat shimmer, blur and Multiply layers
keep theirs. Weapons, spells and enemies keep DS3's strength, because they also show in Elden Ring's own world, whose effects are 2 to 6 times
stronger than DS3's. Its self-tests pass. **Not yet seen in game in this form**: the table above dimmed every effect and every layer.

Numbers per view: `numbers-mask.txt`.
