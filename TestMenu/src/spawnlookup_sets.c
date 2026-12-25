/* The search through the game's sets of characters (pure C, no Windows calls: the host tests run it). */
#include "spawnlookup.h"

#include <string.h>

static uintptr_t in_set(DksChrSet *set, uint32_t entity)
{
    int32_t places = set->calls->count(set);
    for (int32_t i = 0; i < places; i++) {
        uintptr_t chr = set->calls->at(set, i);
        uint32_t id;
        if (!chr)
            continue;
        memcpy(&id, (const void *)(chr + DKS_CHR_ENTITY_ID), sizeof id);
        if (id == entity)
            return chr;
    }
    return 0;
}

uintptr_t dks_sets_find(const DksChrSetEntry *sets, int32_t count, uint32_t entity, DksChrSet **last)
{
    for (int32_t i = 0; i < count; i++) {
        DksChrSet *set = sets[i].set;
        if (!set || (*last && set != *last))
            continue;
        uintptr_t chr = in_set(set, entity);
        if (chr) {
            *last = set;
            return chr;
        }
    }
    return 0;
}
