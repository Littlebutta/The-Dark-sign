/* Wave survival, begun from the Roundtable Hold Fire Keeper's "Wave survival" entry, a launcher profile with the
   "Wave survival" option (DKSIGN_WAVES=1: at once on load, or by holding E for 2 s), or F1 > Wave survival. The player is warped into one of the
   larger ported DS3 boss arenas with its boss beaten (the porter's wave warps, Maps/BossArenas.cs), and a game master
   spawns waves of Dark Souls III and Elden Ring enemies around them, each wave larger than the last, with bosses every
   few waves (DS3 bosses bring their partners, bars and music through bossfight.c). Between waves the Fire Keeper (or
   Melina) stands in the arena: walk up and press E (her own window; no F1 menu needed) to buy weapons, upgrade the
   ones bought here and level up with the runes the waves give. The shop exists only in this mode. Players begin a run
   without the F1 menu too: at once on load (autostart), or by holding E for 2 s, which also begins a new run after a
   death. Enemies that can't reach the player (no wave progress for 150 s) are cleared by the game master.

   Every choice is read at launch from environment variables the launcher writes from the profile, so a new run never
   needs a content rebuild:
     DKSIGN_WAVES=1              a wave survival profile (autostart, hold E to begin); the mode works without it
     DKSIGN_WAVES_POOL           both (default), ds3 or er: whose enemies and weapons
     DKSIGN_WAVES_ARENA          part of an arena's boss or map name; empty = a random large arena
     DKSIGN_WAVES_VENDOR         firekeeper (default) or melina
     DKSIGN_WAVES_BOSS_EVERY     a boss wave every N waves (default 5)
     DKSIGN_WAVES_BREAK          seconds between waves (default 45; the vendor's Ready starts the next one sooner)
     DKSIGN_WAVES_SEED           0 or unset = a new seed every run
     DKSIGN_WAVES_AUTOSTART=1    begin the run once a character is loaded (else F1 > Wave survival > Begin)
     DKSIGN_WAVES_DIFFICULTY     easy, normal (default), hard or nightmare
     DKSIGN_WAVES_SPAWNS=1       solo waves (debug spawns) even where the arena has co-op waves

   The pure parts (wave sizes, prices, the ER level-up cost, arena lines, positions) are platform independent and
   tested on the build machine (tests/test_waves.c); the runtime is waves.c. */
#ifndef DKSIGN_WAVES_H
#define DKSIGN_WAVES_H

#include <stdint.h>

#include "items.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- pure ---- */

enum { DKS_POOL_DS3 = 1, DKS_POOL_ER = 2, DKS_POOL_BOTH = 3 };

/* "both" / "ds3" / "er" (case-insensitive); anything else is both. */
int dks_wave_pool_parse(const char *text);

/* 1 if a spawn list entry may appear in a wave of this pool: the game matches, a DS3 entry wears its own DS3 model
   (one on an Elden Ring body would look like that Elden Ring enemy), and it is no person or logic character (the
   Fire Keeper, target dummies, phantoms). */
int dks_wave_spawnable(const DksSpawnable *s, int pool);

/* 1 if an item may be sold in this pool: an upgradable weapon (not ammunition), from a game the pool holds. */
int dks_wave_sellable(const DksItem *item, int pool);

/* How many ordinary enemies and bosses wave n (1-based) holds: 3 + 2(n-1) + n^2/10 ordinary ones (at most 40); every
   boss_every-th wave adds 1 boss (2 from the third such wave, 3 from the sixth) and halves the ordinary ones. */
void dks_wave_size(int wave, int boss_every, int *normals, int *bosses);

/* Difficulty (launcher DKSIGN_WAVES_DIFFICULTY: easy / normal / hard / nightmare; Porter WaveRosters.Difficulty).
   Co-op waves: the run's flag (none for Normal) picks the porter's wave sizes, boss frequency and the SpEffect the
   enemies wear (damage taken from players x1.4 / 0.7 / 0.5, dealt x0.7 / 1.3 / 1.6); the host's flags reach every
   player. Solo waves: wave sizes scale (x0.7 / 1.4 / 1.9) and bosses come every 5 / 5 / 4 / 3 waves. Runes scale
   with it (x0.75 / 1.5 / 2.25) either way. */
enum { DKS_DIFF_EASY = 0, DKS_DIFF_NORMAL = 1, DKS_DIFF_HARD = 2, DKS_DIFF_NIGHTMARE = 3 };
#define DKS_WAVE_EASY_FLAG 1039294120u
#define DKS_WAVE_HARD_FLAG 1039294121u
#define DKS_WAVE_NIGHTMARE_FLAG 1039294122u
int dks_wave_difficulty_parse(const char *text);      /* anything unknown is normal */
const char *dks_wave_difficulty_name(int difficulty);
uint32_t dks_wave_difficulty_flag(int difficulty);   /* 0 for normal */
/* From the three flags' values (1 on); Normal when none (or more than one: the hardest wins). */
int dks_wave_difficulty_from_flags(int easy, int hard, int nightmare);
/* The run's strength (Porter WaveStrength): 0-7 steps by the character's level as the run starts, the same in every arena.
   Flag + bit is on for each bit of the number; the host's game passes them on with the difficulty. */
#define DKS_WAVE_STRENGTH_FLAG 1039294123u
#define DKS_WAVE_STRENGTH_BITS 3
int dks_wave_strength_for_level(int level);
/* Solo waves at a difficulty: dks_wave_size scaled, the boss interval for it (0 stays 0). */
void dks_wave_size_at(int wave, int boss_every, int difficulty, int *normals, int *bosses);
int dks_wave_boss_every_at(int boss_every, int difficulty);
/* dks_wave_reward scaled for the difficulty. */
long long dks_wave_reward_at(int wave, int boss_wave, int difficulty);

/* How many of the wave may be in the arena at once (the rest come in as others fall): 6 + n/3, at most 12. */
int dks_wave_cap(int wave);

/* Runes for clearing wave n: 300 n + 25 n^2, tripled on a boss wave. */
long long dks_wave_reward(int wave, int boss_wave);

/* Runes from level to level + 1, Elden Ring's own curve as the community wikis give it:
   x = max(0, (L + 81 - 92) * 0.02); cost = floor((x + 0.1) * (L + 81)^2) + 1. Level 1 -> 2 costs 673. */
long long dks_level_cost(int level);

/* A weapon in the shop: 1200 runes, 2000 for a somber one (+10 at most), plus 8% per wave survived. */
long long dks_weapon_price(const DksItem *item, int wave);

/* Upgrading a weapon from +level to +level+1: 250 (level+1) runes, 900 (level+1) for a somber one; -1 at its maximum. */
long long dks_upgrade_price(int level, int max_upgrade);

/* Rerolling the shop's stock. */
long long dks_reroll_price(int wave);

/* One line of darksign_bosses.tsv (BossArenas.ListLines):
   "DS3 map\tElden Ring slot\tmap name\tboss\twarp flag\tdefeated flag[\twave warp flag\twave pending flag\tradius]". A line without the
   wave columns (content built before wave survival) parses with wave_flag 0. Returns 1 if valid. */
typedef struct {
    char map[64];
    char boss[64];
    uint32_t warp_flag, wave_flag, pending_flag;
    float radius;
    /* Co-op waves (Porter WaveRosters, columns 10-15): the arena's run flag, the wave number (an event value of
       value_bits flags from value_flag), the fighting flag, the Ready request flag and the ready circle. 0: none (the
       arena has no map-placed waves, or the content predates them): the solo waves (debug spawns) run there. */
    uint32_t coop_flag, value_flag, fighting_flag, ready_flag;
    int value_bits;
    float ready[3];
    /* Elden Ring boss rooms (darksign_wave_arenas_er.tsv, Porter ErBossArenas: column 0 "ER", no F1 boss warp): the
       boss's defeated flag (column 6; the wave warp turns it on so the boss stays out) and column 16, on when the boss
       was already beaten before the run; when it wasn't, the run's end turns the defeated flag back off. */
    int er;
    uint32_t defeated_flag, beaten_flag;
} DksArena;
int dks_parse_arena_line(const char *line, DksArena *out);

/* An event value read from its flags (bits[i] = flag value_flag + i, 0/1). The game's bit order isn't documented, so
   the runtime learns it from wave 1 (exactly one flag on): msb_first = 1 when that is the last flag (value_flag is the
   value's highest bit), 0 when it is the first. */
int dks_event_value(const int *bits, int count, int msb_first);
/* The order from the flags of a known value 1: 1 (msb first), 0 (lsb first) or -1 (not exactly one flag at an end). */
int dks_event_value_order(const int *bits, int count);

/* The two vendors (Devin 2026-12-09: "DS3 items/equipment only from the Fire Keeper and vice versa"): the Fire Keeper
   sells Dark Souls III weapons, Melina Elden Ring ones. A vendor whose game the run's pool leaves out doesn't come;
   when Melina can't be found (no row for her in the build) the Fire Keeper sells both games' so nothing is lost. */
enum { DKS_VENDOR_FIRE_KEEPER = 0, DKS_VENDOR_MELINA = 1, DKS_VENDORS = 2 };
/* The pool a vendor sells from, or 0 when that vendor doesn't come to this run. */
int dks_vendor_pool(int vendor, int run_pool, int melina_found);

/* The arena for a run: the first whose boss or map name holds "wanted" (if any does), else a random one of radius
   >= DKS_LARGE_ARENA_M among those with a wave warp, else the largest with one. -1 when no arena has a wave warp.
   game limits the choice (not a name match) to Elden Ring's boss rooms (DKS_ARENAS_ER, the default for now: Devin
   2026-12-09) or DS3's (DKS_ARENAS_DS3); when none of that game has a wave warp, any arena. */
#define DKS_LARGE_ARENA_M 18.0f
enum { DKS_ARENAS_ANY = 0, DKS_ARENAS_ER = 1, DKS_ARENAS_DS3 = 2 };
int dks_arena_game_parse(const char *text);
int dks_pick_arena(const DksArena *arenas, int count, const char *wanted, uint32_t *rng, int game);
/* Whether the run's end puts the room's boss back (an Elden Ring room whose boss wasn't beaten before the run):
   beaten = the "already beaten" flag's value (0/1, -1 unread). */
int dks_arena_restores_boss(const DksArena *a, int beaten);
/* Co-op runs move to another arena every few waves (Porter WaveRosters.MoveEvery): the porter's flow event asks for
   the next arena's warp and sets this flag so that warp keeps the wave count. Off at a new run. */
#define DKS_WAVE_CONTINUE_FLAG 1039294113u
#define DKS_WAVE_MOVE_EVERY 5
/* The arena a co-op run moved to: the one other than "current" whose run flag is on (flags[i] = its coop flag's
   value, -1 unread), or -1. */
int dks_moved_arena(const DksArena *arenas, const int *flags, int count, int current);

/* xorshift32; a zero state is replaced by a fixed seed. */
uint32_t dks_rng_next(uint32_t *state);
int dks_rng_below(uint32_t *state, int n);

/* Where the n-th of count spawns goes: on a ring of the given radius around centre, evenly spread from angle0
   (radians), at the centre's height plus half a metre. */
void dks_ring_position(const float centre[3], float radius, int n, int count, float angle0, float out[3]);

/* The ring the waves come in on, from the arena's radius: half of it, 6-22 m. */
float dks_wave_ring(float arena_radius);

/* ---- runtime (waves.c) ---- */

typedef enum { DKS_WAVES_IDLE, DKS_WAVES_WARPING, DKS_WAVES_BREAK, DKS_WAVES_FIGHT, DKS_WAVES_OVER } DksWavesState;

/* 1 once the mode's choices are read (always: the mode is reachable in game). */
int dks_waves_enabled(void);

/* Drives the run; the render thread calls it every frame (it works every 200 ms). keys = the game has focus and the
   F1 menu is closed (E near the vendor counts then). Returns 1 when the shop should open (E pressed at the vendor). */
int dks_waves_update(int keys);

DksWavesState dks_waves_state(void);
/* 1 when the HUD should show: a run is on, or a character is loaded and a run can be begun (hold E for 2 s). */
int dks_waves_hud_wanted(void);
void dks_waves_begin(void);   /* start a run (warp to the arena) */
void dks_waves_end(void);     /* end it: clear the arena, vendor gone */
void dks_waves_ready(void);   /* the break is over: next wave now */
void dks_waves_clear_rest(void); /* kill what is left of this wave (stuck enemies); the wave then counts as cleared */

/* For the HUD and the tab. */
int dks_waves_wave(void);              /* the wave being fought, or the next one during a break */
int dks_waves_best(void);              /* best wave reached on this save folder */
int dks_waves_enemies_left(void);      /* in the arena or still to come */
int dks_waves_break_left(void);        /* seconds */
int dks_waves_near_vendor(void);       /* 1 when the player stands within talking reach of a vendor */
/* 1 when the run is co-op (the arena's map-placed waves, synced to every player): the next wave begins when every
   player stands in the ready circle (or Ready), not on a timer. */
int dks_waves_coop(void);
/* How far the player stands from the ready circle (m), -1 when there is none. */
float dks_waves_ready_distance(void);
const char *dks_waves_arena_name(void);
const char *dks_waves_vendor_name(void);   /* the vendor spoken with last (the shop's), or the first who came */
const char *dks_waves_status(void);
const char *dks_waves_difficulty_name(void); /* the run's (the host's in co-op), else the profile's */

/* The shop (only during a break). */
#define DKS_WAVE_STOCK 8
#define DKS_WAVE_OWNED 32
const DksItem *dks_waves_stock_item(int index); /* an item on sale, NULL when sold or empty (0..DKS_WAVE_STOCK-1) */
int dks_waves_owned(const DksItem **items, int *levels, int max); /* weapons bought this run and their +N */
long long dks_waves_runes(void);
int dks_waves_buy(int stock_index);
int dks_waves_upgrade(int owned_index);
int dks_waves_reroll(void);
/* attribute 0-7 (Vigor ... Arcane) +1 for dks_level_cost(level) runes. */
int dks_waves_level_up(int attribute);

/* The same shop lent to another mode (boss rush between bosses; Devin 2026-12-09: "have the Fire Keeper and the Elden
   Ring alt act as the shopkeeper in these modes"): open under that mode's vendor name, priced by its round (bosses
   beaten), selling only pool's game (Devin: DS3 items only from the Fire Keeper, Elden Ring ones only from Melina). A new round brings new stock; a lower round (a new run) forgets the weapons bought. Refused while a wave
   run is on. Render thread only. */
int dks_shop_guest_open(const char *vendor, int round, int pool);
void dks_shop_guest_close(void);
int dks_shop_guest(void);
int dks_shop_round(void);   /* the round prices follow (wave survived, or the guest's round) */
const char *dks_shop_status(void);

#ifdef __cplusplus
}
#endif

#endif
