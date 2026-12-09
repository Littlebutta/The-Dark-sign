# Wave survival

A mode where the player holds out in one of the larger ported Dark Souls III boss arenas while a game master sends
waves of Dark Souls III and Elden Ring enemies, each wave larger than the last, with bosses every few waves. Between
waves the Fire Keeper (or Melina) stands in the arena and sells weapons, reforges them and levels the character up.
That shop exists only in this mode.

## Ways in (no F1 menu needed)

- **The Roundtable Hold's Fire Keeper**: her menu has "Wave survival" next to "Travel to Lothric". Any profile.
- **A wave survival profile**: launcher, Profile row, "Wave survival…", tick "This profile plays wave survival". The
  run begins as soon as the character loads (or by holding E for 2 s with "begin at once" unticked). Holding E for 2 s
  also begins a new run after a death.
- **F1 > Wave survival** (test menu), for testing.

## How it works

| Part | Where | What |
|---|---|---|
| Wave warps | Porter `Maps/BossArenas.cs` (`AddWaveWarp`, `WaveRadius`) | Every ported DS3 boss arena gets a second warp in common.emevd, numbered in the arena range's upper half (request 2450+i, pending 450+i, events 1450+i / 3450+i): the fight's defeated flag on before the load (the map leaves the boss out and its fog walls down), a warp to a new player point at the boss's own spot, and after the load the boss's characters switched off and the pending flag cleared (the menu's arrival signal). `darksign_bosses.tsv` gains the wave flags and the arena's radius (boss to arrival point, or the fight area's half size, 8-60 m). The arena's normal F1 warp turns the defeated flag off again. |
| Fire Keeper entry | Porter `Maps/RoundtableKeeper.cs` | "Wave survival" sets `BossArenas.WaveModeRequest` (1039292499). |
| Vendors | Porter `Enemies/WaveVendors.cs` | `darksign_wave_vendors.tsv`: Elden Ring's friendly people with their CharaInitParam (Melina, when the porter's catalog maps place her). The Fire Keeper comes from the spawn list. |
| Game master | TestMenu `src/waves.c` | Picks the arena (named, else a random one of radius 18 m or more), waits for the warp, then runs breaks and waves: wave n has 3 + 2(n-1) + n²/10 enemies (at most 40), every 5th wave adds bosses (1, 2 from the 15th, 3 from the 30th) and halves the rest; at most 6 + n/3 in the arena at once, spawned on a ring at half the arena's radius. DS3 bosses bring their partners, bars and music (`bossfight.c`). Enemies that make no progress for 150 s are cleared as stuck. A cleared wave pays 300n + 25n² runes (x3 on boss waves) and refills HP and FP. Death ends the run; the best wave is kept in the save folder (`dksign_waves_best.txt`). |
| Shop | TestMenu `src/overlay.cpp` (`draw_shop`) | E at the vendor opens her window: 8 weapons from the pool (1200 runes, 2000 somber, +8% per wave), new stock for 300 + 50n, reforging weapons bought this run (250 or 900 runes per level; the reforged copy is new in the inventory) and leveling up at Elden Ring's own rune cost. |
| Options | Launcher `WaveSurvivalSettings` | Environment variables at launch (`DKSIGN_WAVES*`, see `waves.h`), so a new run never rebuilds. |

## Limits

- Seamless Co-op: single-player for now (debug-spawned waves are host-only). See `seamless-coop-compatibility.md`.
- Melina needs a placement the porter's catalog maps hold; otherwise the Fire Keeper stands in (logged).
- Elden Ring arenas are not offered yet: arenas come from the ported DS3 boss fights.
- Enemies spawn at the player's height on the ring; an arena with a sloped or broken floor may drop some (they die
  and count as cleared).
