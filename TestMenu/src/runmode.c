/* Run mode's new-game prompt, game side (see runmode.h). */
#include <windows.h>
#include <stdio.h>

#include "game.h"
#include "runmode.h"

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

int dks_runmode_tick(void)
{
    init();
    if (!g_enabled || g_offered || g_marked)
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

int dks_runmode_request(const char *action, const DksRunChoice *choice, const char *code)
{
    char json[256];
    if (dks_runmode_format(json, sizeof json, action, choice, code) < 0)
        return 0;
    FILE *f = _wfopen(g_request, L"wb");
    if (!f) {
        dks_log("run mode: request not written (can't open the file)");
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
