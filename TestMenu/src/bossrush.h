/* Boss rush mode (Devin, 2026-12-09): the player is moved from boss room to boss room, Dark Souls III bosses, Elden
   Ring bosses or both, in a random order. Chosen per launcher profile, nothing rebuilt between runs:

   - the boss rooms come from the content build: darksign_bosses.tsv (DS3, porter BossArenas: the F1 boss warps) and
     darksign_er_bosses.tsv (Elden Ring's own boss rooms, porter ErBossArenas), each with a warp request flag (an event
     in common.emevd resets the fight and warps) and the boss's defeated flag;
   - the way in: the launcher's profile option ("at game start"), or the "Boss rush: ..." entries at every Site of
     Grace (Melina) and the Roundtable Fire Keeper, which set request flags this file watches;
   - the launcher passes the mode (DKSIGN_BOSS_RUSH = ds3 | er | both) and the seed (DKSIGN_BOSS_RUSH_SEED); the order
     is a shuffle of the bosses of that mode by that seed, so a new seed is a new run and the same seed (co-op
     partners, a retry) the same order;
   - the runner (bossrush.c) warps to the first boss once a character is loaded, waits for its defeated flag, then
     warps to the next; a death warps back into the same boss room once the player is up again. Progress is kept in
     the profile's save folder (dksign_bossrush.txt), so quitting and loading the character goes on where it was.

   This file: the pure parts (list lines, shuffle, the step machine), tested on the host (tests/test_bossrush.c). */
#ifndef DKSIGN_BOSSRUSH_H
#define DKSIGN_BOSSRUSH_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define DKS_RUSH_MAX 640
#define DKS_RUSH_NAME 96

enum { DKS_RUSH_DS3 = 1, DKS_RUSH_ER = 2, DKS_RUSH_BOTH = 3 };

typedef struct {
    int game;              /* DKS_RUSH_DS3 or DKS_RUSH_ER */
    char name[DKS_RUSH_NAME];
    char map[16];
    uint32_t request_flag; /* set to warp (the event clears it) */
    uint32_t defeated_flag;
} DksRushBoss;

/* "ds3" / "er" / "both" (any case; also "elden", "eldenring", "all"); 0 for anything else (off). */
int dks_rush_parse_mode(const char *text);
const char *dks_rush_mode_name(int mode);

/* One line of darksign_bosses.tsv ("DS3 map, ER slot, map name, boss, request flag, defeated flag") or of
   darksign_er_bosses.tsv ("ER map, boss, defeated flag, request flag"). Comments, short lines and lines without both
   flags (lists from builds before the boss rush) give 0. */
int dks_rush_parse_ds3_line(const char *line, DksRushBoss *out);
int dks_rush_parse_er_line(const char *line, DksRushBoss *out);

/* The run's order: indexes into bosses[] of the mode's bosses, shuffled by seed (Fisher-Yates over splitmix64).
   Returns how many. */
int dks_rush_order(const DksRushBoss *bosses, int count, int mode, uint64_t seed, int *order, int cap);

/* ---- The step machine ---- */

typedef enum {
    DKS_RUSH_OFF,      /* no rush (mode off, no bosses) */
    DKS_RUSH_WAITING,  /* waiting for a loaded character to start / go on */
    DKS_RUSH_WARPING,  /* request flag set, waiting for the event to take it */
    DKS_RUSH_LOADING,  /* the warp was taken: waiting for the boss room to load with the boss back */
    DKS_RUSH_FIGHTING, /* in the room: waiting for the defeated flag (or the player's death) */
    DKS_RUSH_WON,      /* boss beaten: waiting for "Boss rush: next boss" at a grace, bonfire or the Fire Keeper */
    DKS_RUSH_DIED,     /* the player died: waiting until they are up again, then back into the room */
    DKS_RUSH_DONE      /* every boss beaten */
} DksRushState;

typedef struct {
    DksRushState state;
    int index;            /* position in the order */
    int total;            /* bosses in the order */
    int deaths;           /* in this run */
    uint64_t since;       /* ms when the state began */
    uint64_t alive_since; /* DIED / LOADING: ms the player has been seen alive since, 0 = not yet */
    int seen_defeated_off;
    int warp_tries;
    int refight;          /* position of a beaten boss being fought again for its runes, -1 = none (the run's own boss) */
} DksRush;

typedef struct {
    uint64_t now;         /* ms */
    int loaded;           /* a character is loaded and its HP reads (not the title screen, not a loading screen) */
    int hp;               /* the player's HP when loaded */
    int request_on;       /* the current boss's request flag: 1, 0, or -1 when flags can't be read */
    int defeated_on;      /* the current boss's defeated flag: 1, 0, -1 */
    int next_requested;   /* the player picked "Boss rush: next boss" at a grace / bonfire / the Fire Keeper just now */
    int shared_index;     /* co-op: the position a partner went on to (shared flags), -1 = none / unreadable */
} DksRushInput;

typedef enum {
    DKS_RUSH_NOTHING,
    DKS_RUSH_SET_REQUEST, /* set the current boss's request flag */
    DKS_RUSH_SAVE,        /* progress changed: write the state file */
    DKS_RUSH_FAILED_WARP  /* the event never took the request: the build has no warp for it (logged; skipped) */
} DksRushAction;

/* Timings (ms). */
#define DKS_RUSH_START_DELAY 6000   /* after a character loads, before the first warp */
#define DKS_RUSH_NEXT_DELAY 3000    /* after a boss falls, before a "next boss" pick counts (its banner) */
#define DKS_RUSH_UP_DELAY 4000      /* after a death, once the player is up again */
#define DKS_RUSH_WARP_TIMEOUT 15000 /* the event should take a request at once */
#define DKS_RUSH_LOAD_TIMEOUT 90000 /* a boss room that never loads with its boss back */

/* Starts the machine at index (resume) of total bosses; DONE if index >= total, OFF if total is 0. */
void dks_rush_begin(DksRush *r, int total, int index, uint64_t now);

/* One look at the game. Returns what to do; the caller then does it (and writes the state file on DKS_RUSH_SAVE).
   A failed warp moves to the next boss itself. */
DksRushAction dks_rush_step(DksRush *r, const DksRushInput *in);

/* The menu's buttons: warp to the current boss again, skip it. */
void dks_rush_retry(DksRush *r, uint64_t now);
void dks_rush_skip(DksRush *r, uint64_t now);

/* Fight an already beaten boss (position < index) again for its runes (Devin, 2026-12-09: "you can go fight previous
   bosses to farm runes"): only between bosses (WON, DONE). Its win (or a failed warp, or skip) comes back to the time
   between bosses without moving the run on. Returns 1 when accepted. */
int dks_rush_refight(DksRush *r, int position, uint64_t now);

/* The position whose boss the machine is warping to / fighting: the refight's, else index. */
int dks_rush_position(const DksRush *r);

const char *dks_rush_state_name(DksRushState s);

/* ---- Runtime (bossrush.c, Windows) ---- */

/* Reads DKSIGN_BOSS_RUSH / DKSIGN_BOSS_RUSH_SEED and the lists, resumes a saved run, and starts the runner thread
   (always: the talk entries, porter BossRushMenu flags 1039290170-173 for DS3 / Elden Ring / both / end, start or end
   a rush in any profile; a run started in game uses the day and the mode as its seed, so co-op partners who pick the
   same entry the same day get the same order, and it wins over the profile's option until it ends). */
void dks_bossrush_start(void);

/* For the F1 menu's Boss rush tab. */
typedef struct {
    int mode;          /* 0 = off */
    uint64_t seed;
    DksRushState state;
    int index, total, deaths;
    unsigned elapsed_s;
    char current[DKS_RUSH_NAME + 32]; /* "Vordt of the Boreal Valley (DS3)" */
    char next[DKS_RUSH_NAME + 32];
    char note[160];
} DksRushStatus;
void dks_bossrush_status(DksRushStatus *out);
void dks_bossrush_retry(void);
void dks_bossrush_skip(void);
/* Starts the same mode again from the first boss with a new order (seed + 1), keeping nothing of the old run. */
void dks_bossrush_restart(void);
/* The shop window's "Next boss": the same as picking "Boss rush: next boss" at a grace. */
void dks_bossrush_next(void);

/* The shop between bosses: "Boss rush: trade" while a run is between bosses asks the render thread to open the shop
   (waves.c dks_shop_guest_open). At a Site of Grace (flag 1039290175) Melina sells Elden Ring wares; at a DS3 bonfire or
   the Fire Keeper (1039290176) the Fire Keeper sells DS3 ones. Returns 1 once per request with the vendor and the
   bosses beaten. */
/* Fight a beaten boss again for its runes (the shop window's list): dks_rush_refight on the runner thread. */
void dks_bossrush_refight(int position);
/* The beaten boss at position (0 .. bosses beaten - 1): its name; 0 past the bosses beaten. */
int dks_bossrush_beaten(int position, char *out, size_t size);

int dks_bossrush_take_shop_request(char *vendor, size_t size, int *round);
int dks_bossrush_between_bosses(void);

#ifdef __cplusplus
}
#endif

#endif
