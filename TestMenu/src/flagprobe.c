/* Event flag probe for tests that need a flag in a known state or its value at a known time (1.0.877: nothing on the
   test PC could read or set a flag, so "is this flag on at load?" and Gundyr's second-visit path couldn't be tried).

   DKSIGN_FLAG_SET   = "45000802=1,45000801=1,45000800=0"   set once, after a character has loaded
   DKSIGN_FLAG_WATCH = "45005805,45005810,1030292037"       logged once (the value read), then on every change

   Both are optional; with neither set nothing runs. Lines go to dksign_testmenu.log as "flagprobe:". A set flag is
   read back, so a flag in a block the game doesn't have says so. The set happens a few seconds after the character
   loads, which is after the map's events have started: an event that reads the flag as the map loads sees the new
   value only on the next load (saved flags stay set through "quit to menu, continue"; reset-on-load flags don't). */
#include <windows.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#include "flagprobe.h"
#include "game.h"

#define MAX_FLAGS 64

typedef struct { uint32_t id; int value; } Flag;

/* "id=v,id=v" or "id,id" (v defaults to 1); returns the count. Anything that isn't a number is skipped. */
static int parse(const wchar_t *name, Flag *out)
{
    wchar_t text[1024];
    DWORD n = GetEnvironmentVariableW(name, text, 1024);
    if (!n || n >= 1024)
        return 0;
    int count = 0;
    for (wchar_t *p = text; *p && count < MAX_FLAGS;) {
        while (*p && (*p < L'0' || *p > L'9'))
            p++;
        if (!*p)
            break;
        wchar_t *end;
        unsigned long id = wcstoul(p, &end, 10);
        int value = 1;
        if (*end == L'=') {
            value = wcstoul(end + 1, &end, 10) != 0;
        }
        if (id)
            out[count++] = (Flag){(uint32_t)id, value};
        p = end;
    }
    return count;
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    static Flag set[MAX_FLAGS], watch[MAX_FLAGS];
    int sets = parse(L"DKSIGN_FLAG_SET", set), watches = parse(L"DKSIGN_FLAG_WATCH", watch);
    if (!sets && !watches)
        return 0;
    dks_log("flagprobe: %d flag(s) to set, %d to watch; waiting for a character", sets, watches);
    for (int i = 0; i < 720 && dks_get_runes() < 0; i++)
        Sleep(1000);
    if (dks_get_runes() < 0) {
        dks_log("flagprobe: no character loaded; nothing done");
        return 0;
    }
    /* The watched flags as the save and the load left them, before anything is set. */
    for (int i = 0; i < watches; i++) {
        watch[i].value = dks_get_event_flag(watch[i].id);
        dks_log("flagprobe: %u reads %d at load%s", watch[i].id, watch[i].value, watch[i].value < 0 ? " (flag functions not found)" : "");
    }
    Sleep(3000); /* let the load finish */
    for (int i = 0; i < sets; i++) {
        int before = dks_get_event_flag(set[i].id);
        DksResult r = dks_set_event_flag(set[i].id, set[i].value);
        int after = dks_get_event_flag(set[i].id);
        dks_log("flagprobe: set %u to %d: was %d, now reads %d%s", set[i].id, set[i].value, before, after,
                r == DKS_OK && after == set[i].value ? "" : r == DKS_NOT_KEPT ? " (the game has no block for it)" : " (NOT set)");
    }
    /* Changes, for as long as the game runs. At the title screen the flags read -1; that is logged as a change too,
       so a "quit to menu, continue" shows what the save brought back. */
    for (;;) {
        Sleep(100);
        for (int i = 0; i < watches; i++) {
            int now = dks_get_event_flag(watch[i].id);
            if (now != watch[i].value) {
                dks_log("flagprobe: %u %d -> %d", watch[i].id, watch[i].value, now);
                watch[i].value = now;
            }
        }
    }
}

void dks_flagprobe_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
