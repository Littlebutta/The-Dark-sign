#include "ringslots.h"

#include <stdio.h>

static int failures;
#define CHECK(cond) do { if (!(cond)) { printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #cond); failures++; } } while (0)

static int is(DksRingSlotsStep s, int set_to, int record) { return s.set_to == set_to && s.record == record; }

int main(void)
{
    /* Entering a DS3 run with 1 slot (extra 0): remember 0, open all four. */
    CHECK(is(dks_ring_slots_step(1, 0, -1), 3, 0));
    CHECK(is(dks_ring_slots_step(1, 2, -1), 3, 2));
    /* Already four slots: nothing to remember or change, in or out of a run. */
    CHECK(is(dks_ring_slots_step(1, 3, -1), -1, DKS_RECORD_KEEP));
    CHECK(is(dks_ring_slots_step(0, 3, -1), -1, DKS_RECORD_KEEP));
    /* In the run with the count remembered: kept open, reopened if a load put the save's count back. */
    CHECK(is(dks_ring_slots_step(1, 3, 1), -1, DKS_RECORD_KEEP));
    CHECK(is(dks_ring_slots_step(1, 1, 1), 3, DKS_RECORD_KEEP));
    /* Back in Elden Ring (left, or loaded a save quit in a run): own count back, forgotten. */
    CHECK(is(dks_ring_slots_step(0, 3, 1), 1, DKS_RECORD_DROP));
    CHECK(is(dks_ring_slots_step(0, 3, 0), 0, DKS_RECORD_DROP));
    CHECK(is(dks_ring_slots_step(0, 1, 1), -1, DKS_RECORD_DROP));
    /* Elden Ring with nothing remembered: the game's own count is never touched. */
    CHECK(is(dks_ring_slots_step(0, 0, -1), -1, DKS_RECORD_KEEP));
    CHECK(is(dks_ring_slots_step(0, 2, -1), -1, DKS_RECORD_KEEP));
    if (!failures)
        printf("ringslots: all checks passed\n");
    return failures != 0;
}
