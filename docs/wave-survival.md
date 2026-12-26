# Wave survival

A mode where the player holds out in one of the larger boss rooms (Elden Ring's by default, see below; or a ported
Dark Souls III arena) while a game master sends
waves of Dark Souls III and Elden Ring enemies, each wave larger than the last, with bosses every few waves. Between
waves the Fire Keeper and Melina stand in the arena: the Fire Keeper sells Dark Souls III weapons, Melina Elden Ring
ones (Devin, 9 Dec: "ds3 items/equipment only from the firekeeper and vice versa"), and both reforge and level the
character up. That shop exists only in this mode.

## Ramp, moves and mixing (Devin, 10 Dec)

"the first wave spawned is crazy hard, it needs to ramp gradually adding units and increasing thier difficulty mixing
ds3 and elden ring units. every 5 waves have it take you to another arena, bosses that can spawn are size dependant on
the arena".

- **Roster off at load**: the map script's constructor now switches each roster group off as the map loads (and
  after every wave's area reload). Before, every roster character, the three boss copies included, stood awake from
  the load until the flow event's first check, and for good if that event had stopped: the likely cause of the hard
  first wave. The flow event also never ends now (it waits for its run), so a second run or a move back finds it.
- **Gentle sizes**: wave 1 is one enemy on Normal and each early wave adds one or two (table below). The slots fill
  weakest kind first.
- **Toughness by wave**: SpEffects 39294130-135 on the roster group at each fight, multiplying with the difficulty:

| Waves | 1-3 | 4-6 | 7-9 | 10-14 | 15-19 | 20-29 | 30+ |
|---|---|---|---|---|---|---|---|
| Damage enemies take | x1.8 | x1.45 | x1.2 | x1 | x0.85 | x0.7 | x0.55 |
| Damage enemies deal | x0.45 | x0.6 | x0.8 | x1 | x1.15 | x1.3 | x1.5 |

- **Mixed games**: an Elden Ring room's roster takes half its kinds from the map's own enemies and half from the
  Dark Souls III enemies the map port placed (each spread over HP, then weakest first).
- **One strength per run**: the rooms a run draws are of every area, from Stormveil (health x1.7 of the first area's) to
  Elphael (x7.3), so no roster is as strong as its room. Every enemy and boss stands on a copy of its row with the first
  area's level (`Maps/WaveStrength.cs`, `Enemies/AreaStrength.cs`), and the flow event adds the run's strength, 0 to 7
  steps by the character's level as the run starts, the same in every arena. A step is health x1.31, attack x1.19,
  souls x1.72; seven are the way from the first area to the last. The table above multiplies with it. The test menu
  writes the steps as a binary number in the saved flags 1039294123-125 (`dks_wave_strength_for_level`), the host's game
  passes them on with the difficulty, and the event sets SpEffects 39294140-142 (1, 2 and 4 steps). A boss without a level
  on his row (High Lord Wolnir) has his own area's strength in his values: he gets its steps taken off (39294143-145).

| Character's level | below 22 | 22 | 35 | 50 | 70 | 90 | 110 | 130 |
|---|---|---|---|---|---|---|---|---|
| Steps | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
| As strong as | Limgrave | Stormveil | Liurnia | Altus | Mt. Gelmir | Leyndell | Mountaintops | Haligtree |

- **They come for you**: a roster copy has the think row of the spot its kind was taken from. Most Dark Souls III kinds see
  15 m in a narrow cone there (the Ghrus lying in wait 2 m), start to fight later still and turn home past a distance, so
  in a room of 34 to 60 m part of a wave stood on its spot. The flow event puts SpEffect 39294146 on the roster
  (`Maps/WaveHunt.cs`): 150 m more sight, all round, made like the Cursed-Blood Pot's effect on spirits (3381). Two rules
  in the shared AI scripts (`Enemies/FightRules.cs`, `Enemies/FindStep.cs`) go by it: its wearer fights as soon as it
  sees you and never turns home. Solo (debug-spawn) waves don't have it.
- **No giants among the ordinary**: an enemy with more than 1,000 health (before its area's rate) or wider than 3 m is no
  kind for a wave: the High Wall's wyvern, the Cathedral's giant slaves, sandworms, trolls and dragons are on the same
  team as a hollow. Which kinds of the other game an Elden Ring map gets follows from the map's name.
- **Bosses by size**: boss slots hold the room's own boss and two others (one DS3, one Elden Ring when both fit) whose
  own arena is no larger than this room (its radius, boss to fog, +1 m). Midir's arena is huge, so he only comes to
  rooms as large.
- **Places to jump to** (`Maps/ArenaSpots.cs`): the Crystal Sage vanishes and comes back at one of twelve places of his
  room, in the second half with three copies of himself, and Aldrich dives and comes up at the corner across from you.
  Every room with a roster gets twelve places on its floor round the boss's spot (regions `boss_spot_NN_00` to `_11`) and
  four sides (`_12` to `_15`), and a fight's own go to those in the same direction. A randomized world uses them too, for
  a boss it moves into such a room. A boss from the F1 menu has none, and stays where he is.
- **Elden Ring's bosses keep their second half** (`Maps/ErBossKits.cs`): Elden Ring's map scripts run half of many fights
  too. 10002811 gives Godrick the dragon's arm and its fire; Malenia can't die before 15002811 has begun her second half,
  and 15002820 brings in her likenesses. A roster's bosses are copies the map's scripts don't know, so every one of them
  stopped at its first half, in its own room as well. Their events now travel as Dark Souls III's do, as templates in
  common_func.emevd, and a randomized world starts them in the arena such a boss moves to. A fight whose first stage the
  room's other scripts take part in stays behind (Rennala up in the air behind her students' shield): her second half comes
  alone, as before. `Work\reports\er-boss-arenas.txt` lists every boss with scripts of its own.
- **Moves**: after every 5 waves in one arena the flow event asks for the next arena's warp with a network-connected
  flag (every player's game warps together) and sets 1039294113 so that warp keeps the wave count. Waves fought in the
  arena: 3-bit value 1039294130. The arenas form a fixed shuffled ring (Elden Ring rooms; DS3 arenas in list order).
  The test menu follows the move, keeps the wave count and gives the room left behind its boss back.
- Solo (debug-spawn) waves start at 1 enemy too; their boss picks don't follow room size yet.

## Elden Ring boss rooms (the default for now)

Devin, 9 Dec: "for now have the wave based arena fights start in one of the elden ring larger boss arena's the original
boss should not be there during this time though." Porter `Maps/ErBossArenas.cs` (the boss rush's list of Elden Ring
boss rooms, found from Elden Ring's own scripts) gives every room at least 18 m from the boss to the fog wall (up to
the 50 largest) a wave point at the boss's spot (local 9940+), a co-op roster of the map's **own** ordinary enemies (Elden
Ring NpcParam HP and team; enemy teams first) and three copies of the room's boss for boss waves, and a ready circle at
the room's site of grace (AEG099_060 within reach) or in front of the arrival point. List: `darksign_wave_arenas_er.tsv`
(same columns as `darksign_bosses.tsv`, column 1 `ER`, plus the "already beaten" flag).

- **Which rooms**: a boss room is a defeat event (2003[12]) with the flag it sets next, plain (2003[66]) or over the network
  (2003[69], the Great Rune bosses': Godrick, Rennala, Malenia), and the fog wall the scripts start with that flag. The
  room's grace comes with the flag too and isn't the fog wall. A boss more than 60 m above or below his fog wall (Rennala's
  second stage) waits somewhere else, so his room has no waves.
- **The boss stays out**: the wave warp (event 1039293250+k) notes whether the boss was beaten before (flag
  1039294700+k), turns its defeated flag on so the map's own events leave the boss out and drop the fog on the load,
  turns the run on (1039294200+k; every other run off) and warps to the boss's spot. After the load the arrive event
  (1039293300+k) switches the boss off in case a map event still shows it. The flow event (1039293350+k) runs the
  waves exactly as in a DS3 arena.
- **The boss comes back** when the run ends (death, Leave, F1 End): the test menu turns the defeated flag off again
  unless the boss had been beaten before the run. The map reads it on the next load, so the boss is there on the next
  visit, not at once. The boss rush's warps turn every wave run off.
- **Choosing**: launcher Wave survival > Where (`DKSIGN_WAVES_ARENAS`: `er` default, `ds3`, `any`); the Fire Keeper's
  "Wave survival" entry uses Elden Ring rooms too. A name in Arena picks from either game. When no Elden Ring room was
  built (content older than this), DS3 arenas are used.
- Request flags 1039294500+k, pending 1039294600+k. Report: `Work\reports\er-boss-arenas.txt` lists each room's
  radius, roster kinds and where its ready circle went.

## Co-op waves (map-placed, synced)

Arenas whose map has ordinary DS3 enemies to copy get **co-op waves** (Porter `Maps/WaveRosters.cs`): the waves are
characters placed in the arena's own map, so every player in a Seamless Co-op session loads, sees and fights the same
enemies, and the wave flow runs in an event every player's game runs from the same flags.

- **Roster**: 16 copies of the map's ordinary enemies (up to 8 kinds spread over their HP; the first slots hold the
  weakest) and 3 copies of the map's bosses (the arena's own first), on a ring around the boss's spot, in one entity
  group (locals 9800-9859, group 7960+n: Elden Ring takes a number for a group only when its thousands digit is 5-7). Every copy is built from the arena boss's own part (same room, draw groups,
  gparam) with only the character taken from the kind it copies; no map event names them.
- **Ready circle**: a 3.5 m region (local 9880+n) at the arena's bonfire (a DS3 bonfire within 30 m, which becomes a
  grace and is lit once the boss is beaten), else 5-8 m in front of the arrival point. The two vendors stand 5.5 m to
  either side of it.
- **Break**: every roster character is off. The next wave begins when **every player stands in the ready circle at
  once** (IF All Players In/Outside Area), or a player presses Ready (test menu), or another player's game began it
  (a flag set with Set Network-Connected Event Flag, which reaches every player).
- **Begin**: the wave count (an 8-bit event value, flags 1039294100-107) goes up, Bonfire-like Recovery refills
  everyone, and Trigger Area Reload brings back what the last wave killed (a short loading screen, like resting).
- **Fight**: ordinary slot k is on from the wave its threshold names (Normal: 1 enemy at wave 1, 2 at waves 2-3, 3, 4, 5, 6, 7 ... all 16 by wave 14); boss slot
  j on every 5th wave from wave 5(j+1), and on every wave past 60. The wave ends when every slot switched on is dead,
  or after 6 minutes (one stuck out of reach).
- **Flags** (saved range 4000-4999 of the run block): run on per arena 1039294000+i, wave value 1039294100, fighting
  1039294110, begin (network) 1039294111, Ready request 1039294112. Event 1039293200+i per arena.
- The test menu follows the fighting flag for its HUD, pays each cleared wave's runes to its own player, and places
  the vendors in its own game (each player trades with their own runes; nothing to sync). Death, Leave, or any other
  arena warp ends the run (its flag off). `DKSIGN_WAVES_SPAWNS=1` forces the solo debug-spawn waves instead.
- Arenas without a roster (no ordinary enemy in the map) keep the solo waves below.

### Co-op scaling and difficulty

- **Co-op scaling**: every roster character switched on gets Activate Multiplayer-dependant Buffs (2009[04]), the call
  Elden Ring's own boss fights make on their boss, so health and damage follow the number of players in the session.
  (Seamless Co-op's own scaling settings apply on top, as for any enemy.)
- **Difficulty** (launcher: Wave survival > Difficulty, `DKSIGN_WAVES_DIFFICULTY`): the test menu turns one flag on for
  the run (Easy 1039294120, Hard 121, Nightmare 122; Normal none). The host's game passes its flags to every player
  at each break (Set Network-Connected Event Flag), so everyone fights the host's difficulty. The flow event holds one
  block of slot lines per difficulty and runs the run's:

| | Easy | Normal | Hard | Nightmare |
|---|---|---|---|---|
| Ordinary enemies in wave w (max 16) | 1 + w/3 + w²/40 | 1 + w/2 + w²/24 | 2 + w/2 + w²/16 | 2 + w + w²/10 |
| Boss waves | every 5th | every 5th | every 4th | every 3rd |
| Damage enemies take from players | x1.4 | x1 | x0.7 | x0.5 |
| Damage enemies deal to players | x0.7 | x1 | x1.3 | x1.6 |
| Runes per wave | x0.75 | x1 | x1.5 | x2.25 |

  The damage rates are SpEffects 39294120-122 the porter adds to SpEffectParam (defPlayerDmgCorrectRate /
  atkPlayerDmgCorrectRate, lasting), given by the event as each character comes on. Solo waves scale their sizes
  (x0.7 / 1.4 / 1.9), boss interval and runes the same way, without the damage rates.
  Every wave effect starts from the values most of Elden Ring's effects have. Up to PR #635 their other fields were
  0, also the share of a blow their wearer takes and deals, so only waves 10 to 14 on Normal were a real fight.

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
| Vendors | Porter `Enemies/WaveVendors.cs` | `darksign_wave_vendors.tsv`: Elden Ring's friendly people with their CharaInitParam (Melina, when the porter's catalog maps place her). The Fire Keeper comes from the spawn list. Both come to every break, each with her own stock: the Fire Keeper DS3 weapons, Melina Elden Ring ones (a one-game run brings only that game's vendor; without Melina the Fire Keeper sells both). |
| Game master | TestMenu `src/waves.c` | Picks the arena (named, else a random one of radius 18 m or more), waits for the warp, then runs breaks and waves: wave n has 3 + 2(n-1) + n²/10 enemies (at most 40), every 5th wave adds bosses (1, 2 from the 15th, 3 from the 30th) and halves the rest; at most 6 + n/3 in the arena at once, spawned on a ring at half the arena's radius. DS3 bosses bring their partners, bars and music (`bossfight.c`). Enemies that make no progress for 150 s are cleared as stuck. A cleared wave pays 300n + 25n² runes (x3 on boss waves) and refills HP and FP. Death ends the run; the best wave is kept in the save folder (`dksign_waves_best.txt`). |
| Shop | TestMenu `src/overlay.cpp` (`draw_shop`) | E at the vendor opens her window: 8 weapons from the pool (1200 runes, 2000 somber, +8% per wave), new stock for 300 + 50n, reforging weapons bought this run (250 or 900 runes per level; the reforged copy is new in the inventory) and leveling up at Elden Ring's own rune cost. |
| Options | Launcher `WaveSurvivalSettings` | Environment variables at launch (`DKSIGN_WAVES*`, see `waves.h`), so a new run never rebuilds. |

## Limits

- Seamless Co-op: co-op waves (above) are synced; solo waves (arenas without a roster, or `DKSIGN_WAVES_SPAWNS=1`)
  are host-only. Untested in game: whether Seamless passes network-connected flags and Trigger Area Reload to every
  player, and what the reload looks like. See `seamless-coop-compatibility.md`.
- The vendors are debug spawns in each player's own game, with an E-key window, not talk menus yet.
- Melina needs a placement the porter's catalog maps hold; otherwise the Fire Keeper stands in (logged).
- Elden Ring arenas are not offered yet: arenas come from the ported DS3 boss fights.
- Enemies spawn at the player's height on the ring; an arena with a sloped or broken floor may drop some (they die
  and count as cleared).
