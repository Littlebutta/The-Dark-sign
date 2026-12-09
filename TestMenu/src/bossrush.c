/* The boss rush runner (bossrush.h): a background thread that looks at the game every 500 ms and drives the step
   machine (bossrush_core.c) with the warp request flags the porter's events listen to.

   Files: the lists next to the item list (DKSIGN_ITEMS's folder: darksign_bosses.tsv, darksign_er_bosses.tsv); the
   progress in the profile's save folder (DKSIGN_SAVE_DIR\dksign_bossrush.txt: "mode seed index total deaths
   elapsed_s"). A progress file for another mode, seed or boss count is a different run and is started over. */
#include "bossrush.h"

#include "game.h"
#include "spawn.h"

#include <windows.h>

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static DksRushBoss g_bosses[DKS_RUSH_MAX];
static int g_count;
static int g_order[DKS_RUSH_MAX];
static int g_mode;
static uint64_t g_seed;
static DksRush g_rush;
static unsigned g_elapsed_s;     /* time in the run before this session */
static ULONGLONG g_session_start; /* ms the run's clock started this session (0 = stopped) */
static char g_note[160];
static SRWLOCK g_lock = SRWLOCK_INIT;
static volatile LONG g_request; /* 1 retry, 2 skip, 3 restart (from the menu thread) */

static int folder_file(const wchar_t *variable, const wchar_t *file, int strip_leaf, wchar_t out[MAX_PATH])
{
    wchar_t path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(variable, path, MAX_PATH);
    if (!n || n >= MAX_PATH - 40)
        return 0;
    if (strip_leaf) {
        wchar_t *slash = wcsrchr(path, L'\\');
        if (!slash)
            return 0;
        *slash = 0;
    }
    _snwprintf(out, MAX_PATH, L"%ls\\%ls", path, file);
    out[MAX_PATH - 1] = 0;
    return 1;
}

static void load_list(const wchar_t *file, int ds3)
{
    wchar_t path[MAX_PATH];
    if (!folder_file(L"DKSIGN_ITEMS", file, 1, path))
        return;
    FILE *f = _wfopen(path, L"rb");
    if (!f) {
        dks_log("bossrush: %ls not found (no %s boss rooms in this build)", file, ds3 ? "DS3" : "Elden Ring");
        return;
    }
    char line[1024];
    int before = g_count, skipped = 0;
    while (fgets(line, sizeof line, f) && g_count < DKS_RUSH_MAX) {
        if (line[0] == '#' || line[0] == '\r' || line[0] == '\n')
            continue;
        if (ds3 ? dks_rush_parse_ds3_line(line, &g_bosses[g_count]) : dks_rush_parse_er_line(line, &g_bosses[g_count]))
            g_count++;
        else
            skipped++;
    }
    fclose(f);
    dks_log("bossrush: %d %s boss rooms from %ls%s", g_count - before, ds3 ? "DS3" : "Elden Ring", file,
            skipped ? " (some lines have no defeated flag: rebuild the content for the boss rush)" : "");
}

static unsigned elapsed_now(void)
{
    return g_elapsed_s + (g_session_start ? (unsigned)((GetTickCount64() - g_session_start) / 1000) : 0);
}

static void save_progress(void)
{
    wchar_t path[MAX_PATH];
    if (!folder_file(L"DKSIGN_SAVE_DIR", L"dksign_bossrush.txt", 0, path))
        return;
    FILE *f = _wfopen(path, L"wb");
    if (!f)
        return;
    fprintf(f, "%d %llu %d %d %d %u\n", g_mode, (unsigned long long)g_seed, g_rush.index, g_rush.total, g_rush.deaths, elapsed_now());
    fclose(f);
}

/* The saved index for this mode, seed and boss count, or 0 (a new run). */
static int load_progress(int total, int *deaths)
{
    wchar_t path[MAX_PATH];
    *deaths = 0;
    if (!folder_file(L"DKSIGN_SAVE_DIR", L"dksign_bossrush.txt", 0, path))
        return 0;
    FILE *f = _wfopen(path, L"rb");
    if (!f)
        return 0;
    int mode = 0, index = 0, saved_total = 0, d = 0;
    unsigned long long seed = 0;
    unsigned elapsed = 0;
    int got = fscanf(f, "%d %llu %d %d %d %u", &mode, &seed, &index, &saved_total, &d, &elapsed);
    fclose(f);
    if (got < 4 || mode != g_mode || seed != g_seed || saved_total != total) {
        dks_log("bossrush: saved progress is for another run (mode %d seed %llu, %d bosses): starting a new run", mode, seed, saved_total);
        return 0;
    }
    *deaths = d;
    g_elapsed_s = elapsed;
    return index;
}

static void describe(int position, char *out, size_t cap)
{
    if (position < 0 || position >= g_rush.total) {
        out[0] = 0;
        return;
    }
    const DksRushBoss *b = &g_bosses[g_order[position]];
    snprintf(out, cap, "%s (%s)", b->name, b->game == DKS_RUSH_DS3 ? "DS3" : "Elden Ring");
}

static const DksRushBoss *current(void)
{
    return g_rush.index >= 0 && g_rush.index < g_rush.total ? &g_bosses[g_order[g_rush.index]] : NULL;
}

static void begin_run(int index, int deaths)
{
    int total = dks_rush_order(g_bosses, g_count, g_mode, g_seed, g_order, DKS_RUSH_MAX);
    dks_rush_begin(&g_rush, total, index, GetTickCount64());
    g_rush.deaths = deaths;
    char first[DKS_RUSH_NAME + 32];
    describe(g_rush.index, first, sizeof first);
    dks_log("bossrush: %s, seed %llu: %d bosses, starting at %d (%s)", dks_rush_mode_name(g_mode), (unsigned long long)g_seed, total,
            g_rush.index + 1, first[0] ? first : "none");
    for (int i = 0; i < total; i++)
        dks_log("bossrush:   %3d. %s, %s (warp %u, defeated %u)", i + 1, g_bosses[g_order[i]].name, g_bosses[g_order[i]].map,
                g_bosses[g_order[i]].request_flag, g_bosses[g_order[i]].defeated_flag);
    if (total == 0)
        snprintf(g_note, sizeof g_note, "No boss rooms for this mode in the content build. Rebuild the content.");
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    if (!dks_wait_for_game_window(180000))
        dks_log("bossrush: no game window after 180 s; starting anyway");
    dks_scan_game();
    for (;;) {
        Sleep(500);
        LONG request = InterlockedExchange(&g_request, 0);
        AcquireSRWLockExclusive(&g_lock);
        ULONGLONG now = GetTickCount64();
        if (request == 1)
            dks_rush_retry(&g_rush, now);
        else if (request == 2) {
            dks_log("bossrush: skipped boss %d", g_rush.index + 1);
            dks_rush_skip(&g_rush, now);
            save_progress();
        } else if (request == 3) {
            g_seed++;
            g_elapsed_s = 0;
            g_session_start = 0;
            g_note[0] = 0;
            begin_run(0, 0);
            save_progress();
        }
        const DksRushBoss *b = current();
        DksRushInput in = {now, 0, 0, -1, -1};
        int32_t hp = 0, hp_max = 0;
        in.loaded = dks_player_hp(&hp, &hp_max) && hp_max > 0;
        in.hp = hp;
        if (b) {
            in.request_on = dks_get_event_flag(b->request_flag);
            in.defeated_on = dks_get_event_flag(b->defeated_flag);
        }
        DksRushState before = g_rush.state;
        int index_before = g_rush.index;
        DksRushAction action = dks_rush_step(&g_rush, &in);
        if (action == DKS_RUSH_SET_REQUEST && b) {
            DksResult r = dks_set_event_flag(b->request_flag, 1);
            dks_log("bossrush: %d/%d warp to %s in %s (request flag %u): %s", g_rush.index + 1, g_rush.total, b->name, b->map, b->request_flag,
                    r == DKS_OK ? "set" : r == DKS_NOT_KEPT ? "the flag did not stick" : "flags unavailable");
            if (!g_session_start)
                g_session_start = now;
        } else if (action == DKS_RUSH_FAILED_WARP && b) {
            dks_log("bossrush: %s never warped (request flag %u not taken by an event): skipped. Rebuild the content if this repeats.", b->name, b->request_flag);
            snprintf(g_note, sizeof g_note, "Skipped %s: its warp did nothing.", b->name);
            save_progress();
        } else if (action == DKS_RUSH_SAVE) {
            if (g_rush.state == DKS_RUSH_WON && b)
                dks_log("bossrush: %d/%d %s defeated (defeated flag %u) at %u s", index_before + 1, g_rush.total, b->name, b->defeated_flag, elapsed_now());
            else if (g_rush.state == DKS_RUSH_DIED)
                dks_log("bossrush: died at %s (death %d)", b ? b->name : "?", g_rush.deaths);
            else if (g_rush.state == DKS_RUSH_DONE) {
                dks_log("bossrush: COMPLETE: %d bosses in %u s with %d deaths", g_rush.total, elapsed_now(), g_rush.deaths);
                snprintf(g_note, sizeof g_note, "Boss rush complete: %d bosses, %u:%02u, %d deaths.", g_rush.total, elapsed_now() / 60, elapsed_now() % 60, g_rush.deaths);
            }
            save_progress();
        }
        if (g_rush.state == DKS_RUSH_DONE && g_session_start) {
            g_elapsed_s = elapsed_now();
            g_session_start = 0;
        }
        if (g_rush.state != before)
            dks_log("bossrush: %s -> %s", dks_rush_state_name(before), dks_rush_state_name(g_rush.state));
        ReleaseSRWLockExclusive(&g_lock);
    }
    return 0;
}

void dks_bossrush_start(void)
{
    char mode_text[32] = {0}, seed_text[32] = {0};
    GetEnvironmentVariableA("DKSIGN_BOSS_RUSH", mode_text, sizeof mode_text);
    GetEnvironmentVariableA("DKSIGN_BOSS_RUSH_SEED", seed_text, sizeof seed_text);
    g_mode = dks_rush_parse_mode(mode_text);
    if (!g_mode)
        return;
    g_seed = strtoull(seed_text, NULL, 10);
    load_list(L"darksign_bosses.tsv", 1);
    load_list(L"darksign_er_bosses.tsv", 0);
    int total = dks_rush_order(g_bosses, g_count, g_mode, g_seed, g_order, DKS_RUSH_MAX), deaths = 0;
    begin_run(load_progress(total, &deaths), deaths);
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}

void dks_bossrush_status(DksRushStatus *out)
{
    memset(out, 0, sizeof *out);
    out->mode = g_mode;
    if (!g_mode)
        return;
    AcquireSRWLockShared(&g_lock);
    out->seed = g_seed;
    out->state = g_rush.state;
    out->index = g_rush.index;
    out->total = g_rush.total;
    out->deaths = g_rush.deaths;
    out->elapsed_s = elapsed_now();
    describe(g_rush.index, out->current, sizeof out->current);
    describe(g_rush.index + 1, out->next, sizeof out->next);
    snprintf(out->note, sizeof out->note, "%s", g_note);
    ReleaseSRWLockShared(&g_lock);
}

void dks_bossrush_retry(void) { InterlockedExchange(&g_request, 1); }
void dks_bossrush_skip(void) { InterlockedExchange(&g_request, 2); }
void dks_bossrush_restart(void) { InterlockedExchange(&g_request, 3); }
