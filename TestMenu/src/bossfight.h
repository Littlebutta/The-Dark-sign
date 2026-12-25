/* Standalone boss fights for bosses the F1 menu spawns (Porter Maps/BossSpawns.cs writes darksign_boss_spawns.tsv).
   Elden Ring's event scripts don't see characters the debug creator spawns by themselves (1.0.410), so a spawned DS3
   boss came alone, with no health bar and no music, and its later stages never arrived. The menu does those itself:

   - the boss's fight partners (the Twin Princes, both demons, the Watchers' second) are spawned with it, placed
     around it as DS3's map had them, turned to face the way the player faces;
   - each step DS3's map script runs (porter-read: "as the fight begins", "a character's HP ratio at or below x",
     "a character has SpEffect n") fires once its condition holds and shows that step's health bars (Elden Ring's own
     boss bars, CSFeMan's boss_health_displays: fmg id + character handle, fromsoftware-rs fe_man.rs; CREDITS.md),
     plays its boss music (the DS3 track the music player has, music.cpp) or spawns its later character;
   - a bar goes once its character has been dead for a moment; the music fades once every barred character is dead.

   A fight with scripts of its own in DS3 (Pontiff's clone, Friede's three stages, the Nameless King; Porter Maps/
   SpawnKits.cs) runs those: spawnlookup.c lets the scripts see the menu's characters, the menu spawns everyone the
   scripts name under the numbers they were given, turns the fight's start flag on, and keeps the bars and the music.

   Off with DKSIGN_NO_BOSS_FIGHTS=1 (bosses then spawn alone, as before). */
#ifndef DKSIGN_BOSSFIGHT_H
#define DKSIGN_BOSSFIGHT_H

#include <stddef.h>
#include <stdint.h>

#include "items.h"

#ifdef __cplusplus
extern "C" {
#endif

#define DKS_FIGHT_CHARS 12
#define DKS_FIGHT_STEPS 16
#define DKS_STEP_ACTIONS 8
#define DKS_FIGHT_NAME 64
#define DKS_SCRIPT_CHARS 10

enum { DKS_WHEN_START = 0, DKS_WHEN_HP = 1, DKS_WHEN_FX = 2 };

typedef struct {
    int chr, npc_param, think_param;
    float offset[3]; /* in the boss's frame: x right, y up, z ahead (metres) */
    int late;        /* 1: a step brings it in */
    int chara_init;  /* a person's look (CharaInitParam): people (c0000, chr 0) wear it; 0 = none */
} DksFightChar;

typedef struct {
    char kind;       /* 'b' bar, 'm' music, 'c' character */
    int who;         /* character index (b, c) */
    int slot, name;  /* b: DS3's bar slot, Elden Ring NpcName number */
    char file[40];   /* m: darksign_music WAV */
} DksFightAction;

typedef struct {
    int when;        /* DKS_WHEN_* */
    int who;         /* character index (hp, fx) */
    float ratio;     /* hp */
    int effect;      /* fx: SpEffect ID */
    int actions_len;
    DksFightAction actions[DKS_STEP_ACTIONS];
} DksFightStep;

/* A fight's own scripts in common.emevd: they can be started once per round, each round with its flags and entity
   numbers ("first" is round 0's, "step" how far the next round's are). */
typedef struct {
    int rounds; /* 0: the fight has none */
    uint32_t start, start_step;   /* turned on once the characters stand */
    uint32_t taken, taken_step;   /* on while the round is used; every flag is off again after a load */
    uint32_t done, done_step;     /* the scripts turn it on when the fight is won */
    uint32_t entity, entity_step; /* the first character's number, the others' follow */
    int chars_len;
    DksFightChar chars[DKS_SCRIPT_CHARS]; /* the first stage, then its partners; places as seen from the first */
    int as[DKS_SCRIPT_CHARS];             /* its index among the fight's characters, -1 = only the scripts have it */
} DksFightScripts;

typedef struct {
    int chr, npc_param; /* the boss (character 0) */
    char name[DKS_FIGHT_NAME];
    int chars_len;
    DksFightChar chars[DKS_FIGHT_CHARS];
    int steps_len;
    DksFightStep steps[DKS_FIGHT_STEPS];
    DksFightScripts scripts;
} DksFight;

/* One line of darksign_boss_spawns.tsv: "model\tNpcParam\tname\tcharacters\tsteps[\tscripts]" (BossSpawns.cs; the scripts'
   column is SpawnKits.cs Column; one that doesn't parse whole leaves the fight without scripts). Returns 1 if valid. Characters or steps that don't parse are skipped; a step whose condition names a character beyond the list
   is dropped. A character is "cNNNN:NpcParam:ThinkParam:dx:dy:dz:late[:look]": a person (c0000: the Champion's
   Gravetender, Halflight) needs its look (CharaInitParam), else it doesn't parse; a fight led by one is valid only
   with that look. */
int dks_parse_fight_line(const char *line, DksFight *out);

/* A fight led by a person (Halflight) as a spawn list entry: the spawn list has no row for people, whose look comes
   from the map placement the porter read, so the menu lists such a fight's boss as a DS3 boss itself. Returns 1 and
   fills out for a person-led fight, else 0. */
int dks_fight_as_spawnable(const DksFight *fight, DksSpawnable *out);

/* Rotates a character's offset (boss frame) by the facing (fx, fz: the way "ahead" points on the ground) and adds
   it to the boss's position. */
void dks_fight_place(const float boss[3], float fx, float fz, const float offset[3], float out[3]);

/* Runtime (bossfight.c). Loads the table from the folder that holds the spawn list (path = the list's full path). */
void dks_fights_load(const wchar_t *spawn_list_path);

/* The standalone fight of a spawnable DS3 boss (by NpcParam, else model; a person only by NpcParam: people share
   c0000), or NULL. */
const DksFight *dks_fight_for(int chr, int npc_param);

/* The loaded fights (dks_fights_load); returns how many. */
int dks_fights(const DksFight **out);

/* The fight a boss begins: dks_fight_for, or the one whose scripts have it as their first stage (Gael, whose fight is
   listed under his second); *leads is 0 for the latter, which only its scripts can run. */
const DksFight *dks_fight_of(int chr, int npc_param, int *leads);

/* Spawns a whole fight whose own scripts run it: its first stage at boss_at, facing (fx, fz). Returns the first stage's
   entity, or 0 when it has none or can't (no round left before the next load, the scripts can't see spawns): then the
   caller spawns the boss and calls dks_fight_begin. */
uint32_t dks_fight_begin_scripted(const DksFight *fight, const float boss_at[3], float fx, float fz);

/* A fight begins: its boss was just queued with entity boss_entity at boss_at, facing (fx, fz). Queues the partners
   (spawn.c) and remembers the fight. */
void dks_fight_begin(const DksFight *fight, uint32_t boss_entity, const float boss_at[3], float fx, float fz);

/* Checks the fights' steps, bars and music; spawn.c calls it every frame (it works every 250 ms). */
void dks_fights_update(void);

/* Ends every fight (bars hidden, music off): the menu's Clear. */
void dks_fights_end(void);

#ifdef __cplusplus
}
#endif

#endif
