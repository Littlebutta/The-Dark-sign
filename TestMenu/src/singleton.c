#include "singleton.h"

#include <windows.h>
#include <stdlib.h>
#include <string.h>

#include "game.h"
#include "singleton_scan.h"

#define MAX_HITS 2048
#define MAX_SCANS 3

typedef const char *(*GetNameFn)(const void *reflection);

static SRWLOCK g_lock = SRWLOCK_INIT;
static DksSingletonHit *g_hits;
static int g_hits_len, g_scans;
static uintptr_t g_base;

static int section(const IMAGE_NT_HEADERS64 *nt, const char *name, uint32_t *rva, uint32_t *len)
{
    const IMAGE_SECTION_HEADER *s = IMAGE_FIRST_SECTION(nt);
    for (int i = 0; i < nt->FileHeader.NumberOfSections; i++, s++)
        if (!strncmp((const char *)s->Name, name, IMAGE_SIZEOF_SHORT_NAME)) {
            *rva = s->VirtualAddress;
            *len = s->Misc.VirtualSize;
            return 1;
        }
    return 0;
}

/* Caller holds g_lock. */
static void scan_locked(void)
{
    if (g_hits_len || g_scans >= MAX_SCANS)
        return;
    g_scans++;
    g_base = (uintptr_t)GetModuleHandleW(NULL);
    const IMAGE_DOS_HEADER *dos = (const IMAGE_DOS_HEADER *)g_base;
    const IMAGE_NT_HEADERS64 *nt = (const IMAGE_NT_HEADERS64 *)(g_base + (uintptr_t)dos->e_lfanew);
    uint32_t text_rva, text_len, data_rva, data_len;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE || nt->Signature != IMAGE_NT_SIGNATURE || !section(nt, ".text", &text_rva, &text_len) ||
        !section(nt, ".data", &data_rva, &data_len)) {
        dks_log("singleton: the game's .text/.data sections weren't found; singletons unavailable");
        return;
    }
    if (!g_hits)
        g_hits = malloc(sizeof *g_hits * MAX_HITS);
    if (!g_hits)
        return;
    g_hits_len = dks_singleton_scan((const uint8_t *)g_base, text_rva, text_len, data_rva, data_rva + data_len, g_hits, MAX_HITS);
    int derived = 0;
    for (int i = 0; i < g_hits_len; i++)
        derived += g_hits[i].derived;
    dks_log("singleton: scan %d found %d singletons (%d named by string) in %u KB of code", g_scans, g_hits_len, derived,
            text_len / 1024);
}

static const char *name_of(const DksSingletonHit *h)
{
    if (h->derived)
        return (const char *)(g_base + h->name_rva);
    /* The reflection getter reads the game's Dantelion2 tables: callers only ask once a character is loaded. */
    GetNameFn get = (GetNameFn)(g_base + h->getter_rva);
    return get((const void *)(g_base + h->name_rva));
}

uintptr_t dks_singleton_static(const char *name)
{
    AcquireSRWLockExclusive(&g_lock);
    scan_locked();
    uintptr_t found = 0;
    /* Names written in the code first (no game call), then the reflection getter's. */
    for (int pass = 1; pass >= 0 && !found; pass--)
    for (int i = 0; i < g_hits_len && !found; i++) {
        if (g_hits[i].derived != pass)
            continue;
        const char *n = name_of(&g_hits[i]);
        if (n && !IsBadStringPtrA(n, 128) && !strcmp(n, name))
            found = g_base + g_hits[i].static_rva;
    }
    ReleaseSRWLockExclusive(&g_lock);
    return found;
}

uintptr_t dks_singleton(const char *name)
{
    uintptr_t at = dks_singleton_static(name);
    uintptr_t v = 0;
    SIZE_T got = 0;
    return at && ReadProcessMemory(GetCurrentProcess(), (LPCVOID)at, &v, sizeof v, &got) && got == sizeof v ? v : 0;
}
