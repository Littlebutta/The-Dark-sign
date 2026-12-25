/* "You just left the reach of this move": the answer Elden Ring's program no longer gives an enemy's script
   (see rangecheck.c). */
#ifndef DKSIGN_RANGECHECK_H
#define DKSIGN_RANGECHECK_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* The mark of an enemy ported from DS3: its think row's goalAction_ToSearchLv2 is this or more (the porter's FindStep.Own).
   30 is that field's number for the scripts' GetExcelParam. */
#define DKS_PORTED_MARK 100
#define DKS_MARK_FIELD 30

/* Room for the pattern text of a script call's name. */
#define DKS_NAME_PATTERN 160

/* The pattern text that finds a script call's name in the game's memory: the name between two zero bytes. 0 = no room. */
int dks_name_pattern(const char *name, char out[DKS_NAME_PATTERN]);

/* Where a "lea reg,[rip+distance]" at this address points. */
uintptr_t dks_lea_target(uintptr_t instruction);

/* The answer: whether the game noted this slot (0-31) among the ranges left in this frame, for a DS3 enemy. An enemy of
   Elden Ring's own hears "no" as ever. */
int dks_range_left(uint32_t noted, int32_t slot, float mark);

/* Starts the background thread that puts the answers in place (Windows only). */
void dks_rangecheck_start(void);

#ifdef __cplusplus
}
#endif

#endif
