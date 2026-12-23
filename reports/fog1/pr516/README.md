# PR 516 (rooms kept clear of outdoor fog) in game: 8 Painted World spots (2026-12-23)

Full build b516: main 5029f40 (with PR 515) merged locally with PR 516 at 9c93d0c. Tree 0631aa8. Validation: 0 FAIL, 48 WARN.

Each spot was shot at 4 headings. The numbers are player-masked: the median brightness (p50) and its mean gap per heading to DS3. `painted-world.jpg` shows DS3 | main | first fix | PR 516.

| spot | DS3 | main (rv3) | first fix (8091a55) | PR 516 | gap main / first fix / PR 516 |
|---|---|---|---|---|---|
| 4501951 Snowfield | 126.3 | 58.1 | 124.0 | 121.9 | 68.2 / 12.2 / 12.0 |
| 4501954 Mountain Pass | 52.1 | 38.5 | 57.9 | 57.3 | 13.5 / 8.6 / 7.1 |
| 4501952 Rope Bridge Cave | 34.0 | 22.8 | 36.0 | 33.6 | 11.2 / 7.5 / 6.5 |
| 4501953 Corvian Settlement (room) | 18.9 | 27.1 | 43.0 | 27.2 | 9.4 / 24.1 / 8.2 |
| 4501955 Ariandel Chapel (room) | 22.5 | 27.9 | 46.7 | 35.3 | 8.7 / 24.2 / 12.8 |
| 4501956 Gravetender | 126.0 | 44.5 | 69.7 | 92.0 | 81.5 / 56.3 / 34.0 |
| 4501957 Depths | 132.2 | 27.9 | 42.4 | 42.1 | 104.3 / 89.9 / 90.1 |
| 4501950 Friede | 31.9 | 50.6 | 57.4 | 26.9 | not comparable: bosses in frame |

Mean gap over the 8 spots: main 39.4, first fix 31.0, PR 516 23.1.

## Reading

- **The snowfield is still white**, as in the first fix.
- **The Corvian Settlement room is clear again.** Its brightness is back at main's, and the haze is gone.
- **The chapel room is mostly clear.** It is still 7 brighter than main and 13 brighter than DS3. This is the only spot further from DS3 than main by more than the run noise (3.4), and by 4.1 only.
- **The Gravetender valley is twice as bright as on main**, as the PR predicted for place 4, and is still short of DS3.
- **The Depths barely change.** The port's spot has no ice cave around it, so that gap is not fog.

## Differences between the runs

- The rv3 and first-fix frames have an item window over the lower middle at most of these spots. The PR 516 frames don't: enemies now ignore the player in these runs, so none are killed.
- Devin's display changed to 125% scale during the day. The screenshot tool and the game start were fixed for it before these frames were taken. The camera in the Corvian frames still looks slightly further down than in the older ones.
