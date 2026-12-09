/* Run mode's new-game prompt, game side (see runmode.h). */
#include <windows.h>
#include <stdio.h>

#include "game.h"
#include "runmode.h"
#include "spawn.h"

static int g_init, g_enabled, g_mark, g_offered, g_marked;
static wchar_t g_request[MAX_PATH];
static char g_world[64];

static void init(void)
{
    if (g_init)
        return;
    g_init = 1;
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_RUNMODE_REQUEST", g_request, MAX_PATH);
    g_enabled = n > 0 && n < MAX_PATH;
    wchar_t mark[8];
    n = GetEnvironmentVariableW(L"DKSIGN_RUNMODE_MARK", mark, 8);
    g_mark = n > 0 && n < 8 && mark[0] == L'1';
    n = GetEnvironmentVariableA("DKSIGN_RUNMODE_WORLD", g_world, sizeof g_world);
    if (n == 0 || n >= sizeof g_world)
        g_world[0] = 0;
    dks_log("run mode: %s%s, world %s", g_enabled ? "prompt on" : "off", g_mark ? " (marking after an answer)" : "",
            g_world[0] ? g_world : "normal game");
}

int dks_runmode_enabled(void)
{
    init();
    return g_enabled;
}

const char *dks_runmode_world(void)
{
    init();
    return g_world;
}

void dks_runmode_mark(void)
{
    if (dks_set_event_flag(DKS_FLAG_RUNMODE_ASKED, 1) == DKS_OK) {
        g_marked = 1;
        dks_log("run mode: character marked answered (flag %u)", DKS_FLAG_RUNMODE_ASKED);
    }
}

/* 1 once a character has stood in the world for SETTLE_MS: a name in PlayerGameData (the title screen's is blank, at
   level 9), the save's runes, and a living main player. 1.0.1023 asked on the title screen, 4 s before the save's flags
   arrived, and the "answered" flag it set there was overwritten by the save's own, so every load asked again. */
#define SETTLE_MS 8000
static int character_settled(void)
{
    static ULONGLONG since;
    uintptr_t pgd = dks_player_game_data();
    wchar_t first = 0;
    SIZE_T got = 0;
    int32_t hp = 0, max = 0;
    int here = pgd && ReadProcessMemory(GetCurrentProcess(), (LPCVOID)(pgd + 0x9C), &first, sizeof first, &got)
               && got == sizeof first && first != 0 && dks_get_runes() >= 0 && dks_player_hp(&hp, &max) && hp > 0;
    if (!here) {
        since = 0;
        return 0;
    }
    if (!since)
        since = GetTickCount64();
    return GetTickCount64() - since >= SETTLE_MS;
}

int dks_runmode_tick(void)
{
    init();
    if (!g_enabled || g_offered || g_marked)
        return 0;
    if (!character_settled())
        return 0;
    int attributes[DKS_ATTRIBUTES], level = 0;
    if (dks_get_attributes(attributes, &level) != DKS_OK)
        return 0;
    int asked = dks_get_event_flag(DKS_FLAG_RUNMODE_ASKED);
    if (g_mark && asked == 0) {
        dks_runmode_mark(); /* the answer came in the launch before this one */
        return 0;
    }
    if (!dks_runmode_should_offer(g_enabled, g_mark, level, asked))
        return 0;
    g_offered = 1;
    dks_log("run mode: new character (level %d), offering a randomized run", level);
    return 1;
}

/* Makes every folder above the request file. A fresh install has no TheDarkSign\Randomizer until the launcher has
   made a randomized world, and _wfopen makes no folders: 1.0.1023 logged "can't open the file" on every answer. */
static void make_parent_folders(const wchar_t *path)
{
    wchar_t dir[MAX_PATH];
    size_t n = wcslen(path);
    if (n >= MAX_PATH)
        return;
    wcscpy(dir, path);
    for (size_t i = 3; i < n; i++) /* past "D:\\" */
        if (dir[i] == L'\\' || dir[i] == L'/') {
            wchar_t keep = dir[i];
            dir[i] = 0;
            CreateDirectoryW(dir, NULL); /* an existing folder just fails */
            dir[i] = keep;
        }
}

int dks_runmode_request(const char *action, const DksRunChoice *choice, const char *code)
{
    char json[256];
    if (dks_runmode_format(json, sizeof json, action, choice, code) < 0)
        return 0;
    make_parent_folders(g_request);
    FILE *f = _wfopen(g_request, L"wb");
    if (!f) {
        dks_log("run mode: request not written (can't open %ls, error %lu)", g_request, GetLastError());
        return 0;
    }
    fputs(json, f);
    fclose(f);
    dks_log("run mode: request written: %s", json);
    dks_runmode_mark();
    return 1;
}

void dks_runmode_restart_now(void)
{
    dks_log("run mode: ending the game so the launcher starts it in the new world");
    TerminateProcess(GetCurrentProcess(), 0);
}
