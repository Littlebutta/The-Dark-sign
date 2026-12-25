/* The hook that lets event scripts find the menu's characters (spawnlookup.h). */
#include "spawnlookup.h"

#include <windows.h>

#include "MinHook.h"
#include "game.h"

/* The whole search: mov [rsp+10h],rbx / mov [rsp+18h],rbp / push rsi / sub rsp,20h / xor ebx,ebx / mov rbp,rdx / mov rsi,rcx /
   cmp [rdx],ebx (no number) / je / cmp [rcx+<how many sets>],ebx / jle / mov [rsp+30h],rdi / lea rdi,[rcx+<the sets>]. */
#define PAT_LOOKUP \
    "48 89 5C 24 10 48 89 6C 24 18 56 48 83 EC 20 33 DB 48 8B EA 48 8B F1 39 1A 74 48 39 99 ?? ?? ?? ?? 7E 40 48 89 7C 24 30 48 8D B9 ?? ?? ?? ??"
#define COUNT_AT 29
#define SETS_AT 43

typedef uintptr_t (*lookup_fn)(uintptr_t world_chr_man, const uint32_t *entity);

static lookup_fn o_lookup;
static uint32_t g_count_offset, g_sets_offset;
static int g_state; /* 0 not tried, 1 in place, -1 not possible */
static uintptr_t g_world;
static DksChrSet *g_set;
static volatile LONG g_given;

static uintptr_t h_lookup(uintptr_t world, const uint32_t *entity)
{
    uintptr_t chr = o_lookup(world, entity);
    if (chr || !world || !entity || *entity - DKS_ENTITY_BASE >= DKS_ENTITY_COUNT)
        return chr;
    DksChrSet *last = g_world == world ? g_set : NULL;
    chr = dks_sets_find((const DksChrSetEntry *)(world + g_sets_offset), *(const int32_t *)(world + g_count_offset), *entity, &last);
    if (chr) {
        g_set = last;
        g_world = world;
        InterlockedIncrement(&g_given);
    }
    return chr;
}

int dks_scripts_see_spawns(void)
{
    if (g_state)
        return g_state > 0;
    g_state = -1;
    uintptr_t hit = dks_find_in_game(PAT_LOOKUP);
    if (!hit) {
        dks_log("spawnlookup: FAIL the game's search for an entity number wasn't found (another game version?); spawned bosses do "
                "without their fight's own scripts");
        return 0;
    }
    g_count_offset = *(const uint32_t *)(hit + COUNT_AT);
    g_sets_offset = *(const uint32_t *)(hit + SETS_AT);
    if (MH_CreateHook((LPVOID)hit, (LPVOID)h_lookup, (LPVOID *)&o_lookup) != MH_OK || MH_EnableHook((LPVOID)hit) != MH_OK) {
        dks_log("spawnlookup: FAIL the game's search for an entity number can't be hooked; spawned bosses do without their fight's "
                "own scripts");
        return 0;
    }
    g_state = 1;
    dks_log("spawnlookup: event scripts find the menu's characters (search at eldenring.exe+%llx, sets at WorldChrMan+%x)",
            (unsigned long long)(hit - (uintptr_t)GetModuleHandleW(NULL)), g_sets_offset);
    return 1;
}

long dks_spawns_looked_up(void) { return g_given; }
