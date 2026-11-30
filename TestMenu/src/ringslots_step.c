#include "ringslots.h"

DksRingSlotsStep dks_ring_slots_step(int in_ds3, int current, int recorded)
{
    DksRingSlotsStep step = {-1, DKS_RECORD_KEEP};
    if (in_ds3) {
        if (recorded < 0) {
            /* Entering a DS3 run: remember the character's own count, then open every slot. */
            if (current < DKS_EXTRA_SLOTS_MAX) {
                step.record = current;
                step.set_to = DKS_EXTRA_SLOTS_MAX;
            }
        } else if (current != DKS_EXTRA_SLOTS_MAX) {
            /* Still in the run (a load put the save's count back, or something lowered it): open them again. */
            step.set_to = DKS_EXTRA_SLOTS_MAX;
        }
        return step;
    }
    if (recorded >= 0) {
        /* Back in Elden Ring (left the run, or loaded a save that was quit in one): the character's own count. */
        if (current != recorded)
            step.set_to = recorded;
        step.record = DKS_RECORD_DROP;
    }
    return step;
}
