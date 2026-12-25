/* Lets Elden Ring's event scripts find the characters the F1 menu spawns.

   Every script line that means a character finds it by its entity number through one function of the game (2.7.2,
   eldenring.exe+508d80; 180 places come through it): it asks each set of characters WorldChrMan holds for its own list of
   entity numbers. The debug creator, which makes the menu's characters, puts them in a set of their own and never fills
   that set's list, so scripts saw none of them (since 1.0.410) and a spawned DS3 boss had to do without the scripts of its
   fight. The function is hooked: when no set knows one of the menu's own numbers, the sets' characters are looked through
   for it. Every other number gets the game's own answer. */
#ifndef DKSIGN_SPAWNLOOKUP_H
#define DKSIGN_SPAWNLOOKUP_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* The entity numbers of the menu's characters (spawn.c). The last hundred are the boss kits' (Porter Maps/SpawnKits.cs).
   The thousands digit must not be 5, 6 or 7: scripts take such a number for a group and never ask for the character itself
   (eldenring.exe+5c67f0). */
#define DKS_ENTITY_BASE 1039298000u
#define DKS_ENTITY_COUNT 1000u
#define DKS_ENTITY_COUNTED 900u /* the ones handed out one after the other */
#define DKS_CHR_ENTITY_ID 0x1E8

/* A set of characters as the game's own code uses it: [0] how many places it has, [1] the character in a place (0 = none). */
typedef struct DksChrSet DksChrSet;
typedef struct {
    int32_t (*count)(DksChrSet *set);
    uintptr_t (*at)(DksChrSet *set, int32_t place);
} DksChrSetCalls;
struct DksChrSet { const DksChrSetCalls *calls; };

/* The sets WorldChrMan lists, 0x18 bytes apart. */
typedef struct { DksChrSet *set; uint64_t rest[2]; } DksChrSetEntry;

/* The character with this entity number in one of the sets, 0 when none has it. *last is the set the search before found
   its character in (NULL: none yet): only that one is asked again while it is
   among the sets, since the creator puts all of them in one. */
uintptr_t dks_sets_find(const DksChrSetEntry *sets, int32_t count, uint32_t entity, DksChrSet **last);

/* 1 once the scripts find the menu's characters; hooks the game's function the first time it is called. 0 when the game's
   code is another than expected (logged once). The menu's thread. */
int dks_scripts_see_spawns(void);

/* How many times a script line was given one of the menu's characters. */
long dks_spawns_looked_up(void);

#ifdef __cplusplus
}
#endif

#endif
