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
static int g_origin;              /* 0: the launcher's profile option, 1: chosen in game (Fire Keeper / grace menu) */
static int g_launcher_mode;       /* the profile's mode, 0 = off */
static uint64_t g_launcher_seed;
static SRWLOCK g_lock = SRWLOCK_INIT;
static volatile LONG g_request; /* 1 retry, 2 skip, 3 restart, 4 next boss (from the menu thread) */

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
    fprintf(f, "%d %llu %d %d %d %u %d\n", g_mode, (unsigned long long)g_seed, g_rush.index, g_rush.total, g_rush.deaths, elapsed_now(), g_origin);
    fclose(f);
}

/* The saved run: mode, seed, index, total, deaths, elapsed, origin (0 if the file has none). 0 when there is no file. */
typedef struct {
    int mode, index, total, deaths, origin;
    unsigned long long seed;
    unsigned elapsed;
} Saved;

static int read_progress(Saved *out)
{
    wchar_t path[MAX_PATH];
    memset(out, 0, sizeof *out);
    if (!folder_file(L"DKSIGN_SAVE_DIR", L"dksign_bossrush.txt", 0, path))
        return 0;
    FILE *f = _wfopen(path, L"rb");
    if (!f)
        return 0;
    int got = fscanf(f, "%d %llu %d %d %d %u %d", &out->mode, &out->seed, &out->index, &out->total, &out->deaths, &out->elapsed, &out->origin);
    fclose(f);
    return got >= 4;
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
    int at = dks_rush_position(&g_rush);
    return at >= 0 && at < g_rush.total ? &g_bosses[g_order[at]] : NULL;
}

static void begin_run(int index, int deaths)
{
    if (!g_mode) {
        dks_rush_begin(&g_rush, 0, 0, GetTickCount64());
        return;
    }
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

/* The talk entries' requests (porter BossRushMenu: Fire Keeper, every Site of Grace): DS3, Elden Ring, both, end. */
#define DKS_FLAG_RUSH_REQUEST 1039290170u
#define DKS_RUSH_REQUESTS 4
#define DKS_FLAG_RUSH_NEXT 1039290174u /* "Boss rush: next boss" */
/* "Boss rush: trade": at a Site of Grace Melina sells Elden Ring wares; at a DS3 bonfire or the Fire Keeper she sells
   DS3 ones (porter BossRushMenu.FireKeeperTradeFlag). */
#define DKS_FLAG_RUSH_SHOP_MELINA 1039290175u
#define DKS_FLAG_RUSH_SHOP_KEEPER 1039290176u

/* The shop request for the render thread: 0 none, 1 Fire Keeper, 2 Melina. */
static volatile LONG g_shop_request;
static volatile LONG g_refight_request; /* position + 1 of a beaten boss to fight again (from the shop window) */

/* Co-op: the position the group went on to, as ten saved flags 1039290180-189 holding position + 1 (0 = none). Every
   player's DLL writes it when it warps on to the run's next boss and follows a later one it reads while between
   bosses. If Seamless Co-op shares these flags across the session, one player's "next boss" moves the whole group;
   if it doesn't, each player still goes on with their own pick. */
#define DKS_FLAG_RUSH_SHARED 1039290180u
#define DKS_RUSH_SHARED_BITS 10

static int read_shared(void)
{
    int value = 0;
    for (int i = 0; i < DKS_RUSH_SHARED_BITS; i++) {
        int on = dks_get_event_flag(DKS_FLAG_RUSH_SHARED + i);
        if (on < 0)
            return -1;
        value |= (on == 1) << i;
    }
    return value - 1;
}

static void write_shared(int position)
{
    for (int i = 0; i < DKS_RUSH_SHARED_BITS; i++)
        dks_set_event_flag(DKS_FLAG_RUSH_SHARED + i, ((position + 1) >> i) & 1);
}

/* Between bosses: a run is on and no fight or warp is under way. Called with the lock held. */
static int between_bosses(void)
{
    return g_mode && g_rush.refight < 0
           && (g_rush.state == DKS_RUSH_WON || g_rush.state == DKS_RUSH_WAITING || g_rush.state == DKS_RUSH_DIED || g_rush.state == DKS_RUSH_DONE);
}

/* The seed of a run chosen in game: the day (UTC) and the mode, so partners in a co-op session who pick the same
   entry on the same day get the same order without the two games talking to each other. */
static uint64_t day_seed(int mode)
{
    SYSTEMTIME t;
    GetSystemTime(&t);
    return ((uint64_t)t.wYear * 10000 + t.wMonth * 100 + t.wDay) * 10 + (uint64_t)mode;
}

/* Called with the lock held. */
static void handle_talk_requests(void)
{
    for (int i = 0; i < DKS_RUSH_REQUESTS; i++) {
        if (dks_get_event_flag(DKS_FLAG_RUSH_REQUEST + i) != 1)
            continue;
        dks_set_event_flag(DKS_FLAG_RUSH_REQUEST + i, 0);
        if (i == 3) {
            if (g_mode && g_rush.state != DKS_RUSH_DONE) {
                dks_log("bossrush: ended from the talk menu at boss %d of %d", g_rush.index + 1, g_rush.total);
                g_rush.index = g_rush.total;
                g_rush.state = DKS_RUSH_DONE;
                save_progress();
            }
            g_mode = 0;
            snprintf(g_note, sizeof g_note, "Boss rush ended.");
            dks_rush_begin(&g_rush, 0, 0, GetTickCount64());
            continue;
        }
        int mode = i == 0 ? DKS_RUSH_DS3 : i == 1 ? DKS_RUSH_ER : DKS_RUSH_BOTH;
        g_mode = mode;
        g_seed = day_seed(mode);
        g_origin = 1;
        g_elapsed_s = 0;
        g_session_start = 0;
        g_note[0] = 0;
        dks_log("bossrush: started from the talk menu: %s", dks_rush_mode_name(mode));
        write_shared(-1);
        begin_run(0, 0);
        save_progress();
    }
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
        } else if (request == 3 && g_mode) {
            write_shared(-1);
            g_seed++;
            g_elapsed_s = 0;
            g_session_start = 0;
            g_note[0] = 0;
            begin_run(0, 0);
            save_progress();
        }
        handle_talk_requests();
        const DksRushBoss *b = current();
        DksRushInput in = {now, 0, 0, -1, -1, 0, -1};
        if (g_mode && g_rush.state == DKS_RUSH_WON) {
            in.shared_index = read_shared();
            if (in.shared_index >= g_rush.index && in.shared_index < g_rush.total)
                dks_log("bossrush: sync: a partner went on to boss %d; following", in.shared_index + 1);
        }
        if (dks_get_event_flag(DKS_FLAG_RUSH_NEXT) == 1) {
            dks_set_event_flag(DKS_FLAG_RUSH_NEXT, 0);
            in.next_requested = 1;
            if (g_rush.state != DKS_RUSH_WON)
                dks_log("bossrush: \"next boss\" picked while %s: nothing to do", dks_rush_state_name(g_rush.state));
        }
        for (int er = 0; er < 2; er++) {
            uint32_t flag = er ? DKS_FLAG_RUSH_SHOP_MELINA : DKS_FLAG_RUSH_SHOP_KEEPER;
            if (dks_get_event_flag(flag) != 1)
                continue;
            dks_set_event_flag(flag, 0);
            if (between_bosses()) {
                InterlockedExchange(&g_shop_request, er ? 2 : 1);
                dks_log("bossrush: shop asked for after boss %d of %d (%s)", g_rush.index, g_rush.total, er ? "Melina" : "Fire Keeper");
            } else
                dks_log("bossrush: \"trade\" picked while %s: the shop is only open between bosses",
                        g_mode ? dks_rush_state_name(g_rush.state) : "no rush is on");
        }
        LONG refight = InterlockedExchange(&g_refight_request, 0);
        if (refight > 0) {
            char who[DKS_RUSH_NAME + 32];
            describe((int)refight - 1, who, sizeof who);
            if (dks_rush_refight(&g_rush, (int)refight - 1, now))
                dks_log("bossrush: fighting %s again (boss %ld) for its runes", who, refight);
            else
                dks_log("bossrush: can't fight %s again now (%s)", who, dks_rush_state_name(g_rush.state));
        }
        if (request == 4) {
            in.next_requested = 1;
            dks_log("bossrush: \"next boss\" from the shop window");
        }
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
            if (g_rush.refight < 0)
                write_shared(g_rush.index);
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
    g_launcher_mode = dks_rush_parse_mode(mode_text);
    g_launcher_seed = strtoull(seed_text, NULL, 10);
    load_list(L"darksign_bosses.tsv", 1);
    load_list(L"darksign_er_bosses.tsv", 0);
    // A run chosen in game and not finished goes on (it wins over the profile's option until it ends); else the
    // profile's option, resumed when the saved run is the same one.
    Saved saved;
    int have = read_progress(&saved);
    if (have && saved.origin == 1 && saved.mode && saved.index < saved.total) {
        g_mode = saved.mode;
        g_seed = saved.seed;
        g_origin = 1;
    } else {
        g_mode = g_launcher_mode;
        g_seed = g_launcher_seed;
        g_origin = 0;
    }
    int index = 0, deaths = 0;
    if (g_mode) {
        int total = dks_rush_order(g_bosses, g_count, g_mode, g_seed, g_order, DKS_RUSH_MAX);
        if (have && saved.mode == g_mode && saved.seed == g_seed && saved.total == total) {
            index = saved.index;
            deaths = saved.deaths;
            g_elapsed_s = saved.elapsed;
        } else if (have)
            dks_log("bossrush: saved progress is for another run (mode %d seed %llu, %d bosses): starting a new run", saved.mode, saved.seed, saved.total);
    }
    begin_run(index, deaths);
    // Always running: the Fire Keeper's and the graces' entries can start a rush in any profile.
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}

void dks_bossrush_status(DksRushStatus *out)
{
    memset(out, 0, sizeof *out);
    AcquireSRWLockShared(&g_lock);
    out->mode = g_mode;
    snprintf(out->note, sizeof out->note, "%s", g_note);
    if (!g_mode) {
        ReleaseSRWLockShared(&g_lock);
        return;
    }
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
void dks_bossrush_next(void) { InterlockedExchange(&g_request, 4); }
void dks_bossrush_refight(int position) { InterlockedExchange(&g_refight_request, position + 1); }

int dks_bossrush_beaten(int position, char *out, size_t size)
{
    AcquireSRWLockShared(&g_lock);
    int ok = g_mode && position >= 0 && position < g_rush.index && position < g_rush.total;
    if (ok)
        describe(position, out, size);
    ReleaseSRWLockShared(&g_lock);
    return ok;
}

int dks_bossrush_take_shop_request(char *vendor, size_t size, int *round)
{
    LONG who = InterlockedExchange(&g_shop_request, 0);
    if (!who)
        return 0;
    snprintf(vendor, size, "%s", who == 2 ? "Melina" : "Fire Keeper");
    AcquireSRWLockShared(&g_lock);
    *round = g_rush.index;
    ReleaseSRWLockShared(&g_lock);
    return 1;
}

int dks_bossrush_between_bosses(void)
{
    AcquireSRWLockShared(&g_lock);
    int yes = between_bosses();
    ReleaseSRWLockShared(&g_lock);
    return yes;
}
