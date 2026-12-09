/* Wave survival's runtime (waves.h): the run's states, the game master's spawns, the vendor and the shop. */
#include "waves.h"

#include <windows.h>
#include <math.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "bossfight.h"
#include "game.h"
#include "spawn.h"

#define UPDATE_MS 200
#define MAX_ARENAS 100
#define MAX_PICKS 48
#define VENDOR_REACH_M 3.5f
#define WARP_TIMEOUT_MS 120000
#define AUTOSTART_AFTER_MS 8000
#define CLEAR_AFTER_MS 3000      /* the arena must stay empty this long before a wave counts as cleared */
#define GONE_AFTER_MS 4000       /* no player this long during a run: died and reloaded, or warped away */
#define HOLD_TO_BEGIN_MS 2000    /* hold E this long (no run on) to begin one */
#define STUCK_AFTER_MS 150000    /* no enemy fell or came in for this long: the rest are stuck, cleared */

static int g_enabled = -1, g_profile; /* g_profile: the launcher's wave survival profile (DKSIGN_WAVES=1) */
static int g_pool = DKS_POOL_BOTH, g_boss_every = 5, g_break_s = 45, g_autostart, g_melina;
static char g_wanted_arena[64];
static uint32_t g_rng;

static DksArena g_arenas[MAX_ARENAS];
static int g_arenas_len, g_loaded;
static int g_arena = -1;

static const DksItem *g_items;
static int g_items_len;

static DksWavesState g_state = DKS_WAVES_IDLE;
static int g_wave;               /* the wave being fought, or the last one cleared */
static int g_best;
static int g_boss_wave;
static ULONGLONG g_last_update, g_since, g_break_until, g_empty_since, g_gone_since, g_loaded_since;
static int g_saw_pending;
static float g_centre[3], g_fx = 0, g_fz = 1;
static int g_autostarted;

/* The wave's characters still to come, in order (bosses last). */
static DksSpawnable g_picks[MAX_PICKS];
static int g_picks_len, g_picks_next;

/* The vendor: the Fire Keeper from the spawn list, or Melina from darksign_wave_vendors.tsv. */
static DksSpawnable g_vendor;
static int g_vendor_init, g_vendor_found;
static char g_vendor_name[DKS_NAME_MAX] = "Fire Keeper";
static uint32_t g_vendor_entity;
static float g_vendor_at[3];
static int g_near_vendor;
static int g_e_was_down;
static ULONGLONG g_e_down_since, g_progress_at;
static int g_progress_left = -1;

static const DksItem *g_stock[DKS_WAVE_STOCK];
static const DksItem *g_owned[DKS_WAVE_OWNED];
static int g_owned_level[DKS_WAVE_OWNED], g_owned_len;

static char g_status[256] = "Press Begin to start a wave survival run.";

/* The shop lent to another mode (boss rush, between bosses): open whatever this mode's state is, priced by that mode's
   round, under that mode's vendor name. Set and read on the render thread only. */
static int g_guest, g_guest_round = -1, g_guest_pool = DKS_POOL_BOTH;
static char g_guest_name[DKS_NAME_MAX];

static void set_status(const char *fmt, ...)
{
    va_list args;
    va_start(args, fmt);
    vsnprintf(g_status, sizeof g_status, fmt, args);
    va_end(args);
    dks_log("waves: %s", g_status);
}

const char *dks_waves_status(void) { return g_status; }

static int env_text(const wchar_t *name, char *out, size_t size)
{
    wchar_t v[128] = {0};
    DWORD n = GetEnvironmentVariableW(name, v, 128);
    if (!n || n >= 128) {
        out[0] = 0;
        return 0;
    }
    WideCharToMultiByte(CP_UTF8, 0, v, -1, out, (int)size, NULL, NULL);
    out[size - 1] = 0;
    return 1;
}

static int env_int(const wchar_t *name, int fallback, int lo, int hi)
{
    char v[32];
    if (!env_text(name, v, sizeof v) || !v[0])
        return fallback;
    int n = atoi(v);
    return n < lo ? lo : n > hi ? hi : n;
}

int dks_waves_enabled(void)
{
    if (g_enabled < 0) {
        char v[16];
        /* Always reachable in game (the Roundtable Fire Keeper's "Wave survival"); the profile option adds autostart,
           hold-E-to-begin and its own choices. */
        g_enabled = 1;
        g_profile = env_text(L"DKSIGN_WAVES", v, sizeof v) && v[0] == '1';
        g_rng = (uint32_t)GetTickCount64() ^ 0xA5A5A5A5u;
        if (g_profile) {
            char pool[16], vendor[32];
            env_text(L"DKSIGN_WAVES_POOL", pool, sizeof pool);
            g_pool = dks_wave_pool_parse(pool);
            env_text(L"DKSIGN_WAVES_ARENA", g_wanted_arena, sizeof g_wanted_arena);
            env_text(L"DKSIGN_WAVES_VENDOR", vendor, sizeof vendor);
            g_melina = dks_name_matches(vendor, "melina") && vendor[0];
            g_boss_every = env_int(L"DKSIGN_WAVES_BOSS_EVERY", 5, 0, 50);
            g_break_s = env_int(L"DKSIGN_WAVES_BREAK", 45, 10, 600);
            g_autostart = env_int(L"DKSIGN_WAVES_AUTOSTART", 0, 0, 1);
            int seed = env_int(L"DKSIGN_WAVES_SEED", 0, 0, 0x7FFFFFFF);
            g_rng = seed ? (uint32_t)seed : (uint32_t)GetTickCount64() ^ 0xA5A5A5A5u;
            dks_log("waves: on (pool %s, arena \"%s\", vendor %s, a boss every %d waves, %d s breaks, autostart %d, seed %u)",
                    g_pool == DKS_POOL_DS3 ? "DS3" : g_pool == DKS_POOL_ER ? "Elden Ring" : "both", g_wanted_arena,
                    g_melina ? "Melina" : "Fire Keeper", g_boss_every, g_break_s, g_autostart, g_rng);
        }
    }
    return g_enabled;
}

/* A file next to the item list (DKSIGN_ITEMS). */
static FILE *open_mod_file(const wchar_t *name)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_ITEMS", path, MAX_PATH);
    wchar_t *slash = n && n < MAX_PATH ? wcsrchr(path, L'\\') : NULL;
    if (!slash || (size_t)(slash - path) + wcslen(name) + 2 >= MAX_PATH)
        return NULL;
    wcscpy(slash + 1, name);
    return _wfopen(path, L"rb");
}

static int best_path(wchar_t out[MAX_PATH])
{
    wchar_t dir[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_SAVE_DIR", dir, MAX_PATH);
    if (!n || n >= MAX_PATH - 40)
        return 0;
    _snwprintf(out, MAX_PATH, L"%ls\\dksign_waves_best.txt", dir);
    out[MAX_PATH - 1] = 0;
    return 1;
}

static void save_best(void)
{
    wchar_t path[MAX_PATH];
    if (!best_path(path))
        return;
    FILE *f = _wfopen(path, L"wb");
    if (f) {
        fprintf(f, "%d\r\n", g_best);
        fclose(f);
    }
}

static void find_vendor(void)
{
    const DksSpawnable *list;
    int from_file, n = dks_spawn_list(&list, &from_file);
    if (g_melina) {
        FILE *f = open_mod_file(L"darksign_wave_vendors.tsv");
        char line[512];
        while (f && !g_vendor_found && fgets(line, sizeof line, f)) {
            char name[DKS_NAME_MAX] = {0}, model[16] = {0};
            int npc = 0, think = 0, init = 0;
            if (line[0] == '#' || sscanf(line, "%95[^\t]\t%15[^\t]\t%d\t%d\t%d", name, model, &npc, &think, &init) != 5)
                continue;
            if (!dks_name_matches(name, "Melina") || (model[0] != 'c' && model[0] != 'C'))
                continue;
            memset(&g_vendor, 0, sizeof g_vendor);
            strcpy(g_vendor.game, "ER");
            g_vendor.chr = atoi(model + 1);
            g_vendor.npc_param = npc;
            g_vendor.think_param = think;
            g_vendor.body = DKS_BODY_ER;
            snprintf(g_vendor.name, sizeof g_vendor.name, "%s", name);
            g_vendor_init = init;
            g_vendor_found = 1;
            snprintf(g_vendor_name, sizeof g_vendor_name, "Melina");
        }
        if (f)
            fclose(f);
        if (!g_vendor_found)
            dks_log("waves: no Melina in darksign_wave_vendors.tsv (rebuild the content, or she isn't placed in the maps the porter reads); the Fire Keeper stands in");
    }
    for (int i = 0; i < n && !g_vendor_found; i++)
        if (!strcmp(list[i].game, "DS3") && dks_name_matches(list[i].name, "Fire Keeper")) {
            g_vendor = list[i];
            g_vendor_init = 0;
            g_vendor_found = 1;
            snprintf(g_vendor_name, sizeof g_vendor_name, "Fire Keeper");
        }
    if (g_vendor_found)
        dks_log("waves: vendor %s = c%04d NpcParam %d ThinkParam %d CharaInit %d", g_vendor_name, g_vendor.chr, g_vendor.npc_param,
                g_vendor.think_param, g_vendor_init);
    else
        dks_log("waves: no vendor character found; the shop opens from F1 > Wave survival");
}

static void load(void)
{
    if (g_loaded)
        return;
    g_loaded = 1;
    FILE *f = open_mod_file(L"darksign_bosses.tsv");
    char line[512];
    while (f && g_arenas_len < MAX_ARENAS && fgets(line, sizeof line, f))
        if (dks_parse_arena_line(line, &g_arenas[g_arenas_len]))
            g_arenas_len++;
    if (f)
        fclose(f);
    int with_wave = 0;
    for (int i = 0; i < g_arenas_len; i++) {
        with_wave += g_arenas[i].wave_flag != 0;
        dks_log("waves: arena %s (%s): wave flag %u, radius %.1f m", g_arenas[i].boss, g_arenas[i].map, g_arenas[i].wave_flag,
                g_arenas[i].radius);
    }
    dks_log("waves: %d boss arenas, %d with a wave warp%s", g_arenas_len, with_wave,
            with_wave ? "" : " (content built before wave survival: rebuild once; runs then start where the player stands)");
    DksItem *items = NULL;
    g_items_len = dks_load_items(&items);
    g_items = items;
    wchar_t path[MAX_PATH];
    if (best_path(path)) {
        FILE *b = _wfopen(path, L"rb");
        if (b) {
            if (fscanf(b, "%d", &g_best) != 1)
                g_best = 0;
            fclose(b);
        }
    }
    find_vendor();
}

DksWavesState dks_waves_state(void) { return g_state; }
int dks_waves_wave(void) { return g_state == DKS_WAVES_FIGHT ? g_wave : g_wave + 1; }
int dks_waves_best(void) { return g_best; }
const char *dks_waves_vendor_name(void) { return g_guest ? g_guest_name : g_vendor_name; }
int dks_waves_near_vendor(void) { return g_near_vendor; }

const char *dks_waves_arena_name(void)
{
    static char name[140];
    if (g_arena < 0)
        return g_state == DKS_WAVES_IDLE ? "not chosen yet" : "where you stood";
    snprintf(name, sizeof name, "%s's arena (%s)", g_arenas[g_arena].boss, g_arenas[g_arena].map);
    return name;
}

int dks_waves_break_left(void)
{
    if (g_state != DKS_WAVES_BREAK)
        return 0;
    ULONGLONG now = GetTickCount64();
    return now >= g_break_until ? 0 : (int)((g_break_until - now + 999) / 1000);
}

static int wave_alive(void)
{
    int alive = dks_spawn_alive();
    if (g_vendor_entity && dks_spawned_chr(g_vendor_entity)) {
        int32_t hp = 0, max = 0;
        if (dks_chr_hp(dks_spawned_chr(g_vendor_entity), &hp, &max) && hp > 0)
            alive--;
    }
    return alive < 0 ? 0 : alive;
}

int dks_waves_enemies_left(void)
{
    if (g_state != DKS_WAVES_FIGHT)
        return 0;
    return wave_alive() + (g_picks_len - g_picks_next);
}

/* ---- the shop ---- */

static void restock(void)
{
    int sellable = 0, pool = g_guest ? g_guest_pool : g_pool;
    for (int i = 0; i < g_items_len; i++)
        sellable += dks_wave_sellable(&g_items[i], pool);
    for (int k = 0; k < DKS_WAVE_STOCK; k++) {
        g_stock[k] = NULL;
        if (!sellable)
            continue;
        int pick = dks_rng_below(&g_rng, sellable);
        for (int i = 0; i < g_items_len; i++)
            if (dks_wave_sellable(&g_items[i], pool) && pick-- == 0) {
                g_stock[k] = &g_items[i];
                break;
            }
    }
}

const DksItem *dks_waves_stock_item(int index)
{
    return index >= 0 && index < DKS_WAVE_STOCK && (g_state == DKS_WAVES_BREAK || g_guest) ? g_stock[index] : NULL;
}

int dks_waves_owned(const DksItem **items, int *levels, int max)
{
    int n = g_owned_len < max ? g_owned_len : max;
    for (int i = 0; i < n; i++) {
        items[i] = g_owned[i];
        levels[i] = g_owned_level[i];
    }
    return n;
}

long long dks_waves_runes(void) { return dks_get_runes(); }

static int pay(long long price, const char *what)
{
    long long runes = dks_get_runes();
    if (runes < 0) {
        set_status("No character loaded.");
        return 0;
    }
    if (runes < price) {
        set_status("Not enough runes for %s: %lld needed, %lld held.", what, price, runes);
        return 0;
    }
    if (dks_set_runes(runes - price) != DKS_OK) {
        set_status("Couldn't take the runes (this game version's rune counter wasn't found).");
        return 0;
    }
    return 1;
}

/* The round prices follow: the wave survived, or the guest mode's round. */
static int shop_round(void) { return g_guest ? g_guest_round : g_wave; }
int dks_shop_round(void) { return shop_round(); }

int dks_shop_guest_open(const char *vendor, int round, int pool)
{
    dks_waves_enabled();
    load();
    if (!g_items_len) {
        set_status("No weapons to sell: the content build has no item list.");
        return 0;
    }
    if (g_state != DKS_WAVES_IDLE && g_state != DKS_WAVES_OVER) {
        set_status("A wave survival run is on: its own shop trades between waves.");
        return 0;
    }
    g_guest = 1;
    snprintf(g_guest_name, sizeof g_guest_name, "%s", vendor && vendor[0] ? vendor : "Fire Keeper");
    if (round < g_guest_round)
        g_owned_len = 0; /* a new run: what was bought before isn't this run's */
    if (round != g_guest_round || pool != g_guest_pool) {
        g_guest_round = round;
        g_guest_pool = pool;
        restock();
    }
    set_status("The %s will trade.", g_guest_name);
    dks_log("waves: shop lent out: %s, round %d, %s wares", g_guest_name, round, pool == DKS_POOL_DS3 ? "DS3" : pool == DKS_POOL_ER ? "Elden Ring" : "both games'");
    return 1;
}

void dks_shop_guest_close(void) { g_guest = 0; }
int dks_shop_guest(void) { return g_guest; }
const char *dks_shop_status(void) { return g_status; }

static int shop_open(void)
{
    if (g_guest)
        return 1;
    if (g_state != DKS_WAVES_BREAK) {
        set_status("The %s only trades between waves.", g_vendor_name);
        return 0;
    }
    return 1;
}

int dks_waves_buy(int k)
{
    if (!shop_open() || k < 0 || k >= DKS_WAVE_STOCK || !g_stock[k])
        return 0;
    const DksItem *item = g_stock[k];
    long long price = dks_weapon_price(item, shop_round());
    if (!pay(price, item->name))
        return 0;
    if (dks_give_item(dks_item_give_id(item, 0, 0), 1) != DKS_OK) {
        dks_set_runes(dks_get_runes() + price);
        set_status("Couldn't give %s (the game's item function wasn't found); runes returned.", item->name);
        return 0;
    }
    if (g_owned_len < DKS_WAVE_OWNED) {
        g_owned[g_owned_len] = item;
        g_owned_level[g_owned_len++] = 0;
    }
    g_stock[k] = NULL;
    set_status("Bought %s for %lld runes.", item->name, price);
    return 1;
}

int dks_waves_upgrade(int i)
{
    if (!shop_open() || i < 0 || i >= g_owned_len)
        return 0;
    const DksItem *item = g_owned[i];
    long long price = dks_upgrade_price(g_owned_level[i], item->max_upgrade);
    if (price < 0) {
        set_status("%s is fully upgraded.", item->name);
        return 0;
    }
    if (!pay(price, "the upgrade"))
        return 0;
    int to = g_owned_level[i] + 1;
    if (dks_give_item(dks_item_give_id(item, 0, to), 1) != DKS_OK) {
        dks_set_runes(dks_get_runes() + price);
        set_status("Couldn't give %s +%d; runes returned.", item->name, to);
        return 0;
    }
    g_owned_level[i] = to;
    set_status("%s reforged to +%d for %lld runes. The new one is in your inventory: equip it.", item->name, to, price);
    return 1;
}

int dks_waves_reroll(void)
{
    if (!shop_open() || !pay(dks_reroll_price(shop_round()), "new stock"))
        return 0;
    restock();
    set_status("The %s brings out other weapons.", g_vendor_name);
    return 1;
}

int dks_waves_level_up(int attribute)
{
    static const char *const NAMES[DKS_ATTRIBUTES] = {"Vigor", "Mind", "Endurance", "Strength", "Dexterity", "Intelligence", "Faith", "Arcane"};
    if (!shop_open() || attribute < 0 || attribute >= DKS_ATTRIBUTES)
        return 0;
    int attrs[DKS_ATTRIBUTES], level = 0;
    if (dks_get_attributes(attrs, &level) != DKS_OK) {
        set_status("Couldn't read the character's attributes.");
        return 0;
    }
    if (attrs[attribute] >= DKS_ATTRIBUTE_MAX) {
        set_status("%s is already %d.", NAMES[attribute], DKS_ATTRIBUTE_MAX);
        return 0;
    }
    long long price = dks_level_cost(level);
    if (!pay(price, "a level"))
        return 0;
    attrs[attribute]++;
    if (dks_set_attributes(attrs) != DKS_OK) {
        dks_set_runes(dks_get_runes() + price);
        set_status("Couldn't set the attributes; runes returned.");
        return 0;
    }
    set_status("Level %d: %s %d (%lld runes).", level + 1, NAMES[attribute], attrs[attribute], price);
    return 1;
}

/* ---- the run ---- */

static void vendor_away(void)
{
    uintptr_t chr = g_vendor_entity ? dks_spawned_chr(g_vendor_entity) : 0;
    if (chr) {
        float far_below[3] = {g_vendor_at[0], g_vendor_at[1] - 200.0f, g_vendor_at[2]};
        dks_chr_set_position(chr, far_below);
    }
    g_vendor_entity = 0;
    g_near_vendor = 0;
}

static void vendor_here(void)
{
    if (!g_vendor_found)
        return;
    g_vendor_at[0] = g_centre[0] + g_fx * 2.5f - g_fz * 1.5f;
    g_vendor_at[1] = g_centre[1] + 0.3f;
    g_vendor_at[2] = g_centre[2] + g_fz * 2.5f + g_fx * 1.5f;
    g_vendor_entity = dks_spawn_queue_person(&g_vendor, g_vendor_at, g_vendor_init);
}

static void start_break(void)
{
    g_state = DKS_WAVES_BREAK;
    g_break_until = GetTickCount64() + (ULONGLONG)g_break_s * 1000;
    dks_player_refill();
    restock();
    vendor_here();
}

static void arrived(void)
{
    float quat[4];
    if (!dks_player_place(g_centre, quat)) {
        set_status("No character in the world after the warp.");
        g_state = DKS_WAVES_IDLE;
        return;
    }
    dks_facing(quat, &g_fx, &g_fz);
    dks_spawn_clear();
    g_wave = 0;
    g_owned_len = 0;
    start_break();
    set_status("In %s. Wave 1 in %d s: speak with the %s (E) to prepare, or press Ready.", dks_waves_arena_name(), g_break_s, g_vendor_name);
}

void dks_waves_begin(void)
{
    if (!dks_waves_enabled())
        return;
    load();
    if (g_state == DKS_WAVES_BREAK || g_state == DKS_WAVES_FIGHT || g_state == DKS_WAVES_WARPING)
        dks_waves_end();
    float pos[3], quat[4];
    if (!dks_player_place(pos, quat)) {
        set_status("Load your character first.");
        return;
    }
    g_arena = dks_pick_arena(g_arenas, g_arenas_len, g_wanted_arena, &g_rng);
    g_saw_pending = 0;
    if (g_arena < 0) {
        set_status("No arena has a wave warp yet (rebuild the content once); the run starts where you stand.");
        arrived();
        return;
    }
    if (g_wanted_arena[0] && !dks_name_matches(g_arenas[g_arena].boss, g_wanted_arena) && !dks_name_matches(g_arenas[g_arena].map, g_wanted_arena))
        dks_log("waves: no arena matches \"%s\"; picked another", g_wanted_arena);
    if (dks_set_event_flag(g_arenas[g_arena].wave_flag, 1) != DKS_OK) {
        set_status("The wave warp's request flag didn't stick; the run starts where you stand.");
        g_arena = -1;
        arrived();
        return;
    }
    g_state = DKS_WAVES_WARPING;
    g_since = GetTickCount64();
    set_status("Warping to %s...", dks_waves_arena_name());
}

void dks_waves_end(void)
{
    if (g_state == DKS_WAVES_IDLE)
        return;
    vendor_away();
    dks_spawn_clear();
    g_picks_len = g_picks_next = 0;
    g_state = DKS_WAVES_IDLE;
    set_status("Run ended after wave %d (best %d). The arena's boss stays beaten until its F1 boss warp is used.", g_wave, g_best);
}

static void plan_wave(void)
{
    const DksSpawnable *list;
    int from_file, n = dks_spawn_list(&list, &from_file);
    int normals, bosses;
    dks_wave_size(g_wave, g_boss_every, &normals, &bosses);
    g_boss_wave = bosses > 0;
    int ok_normal = 0, ok_boss = 0;
    for (int i = 0; i < n; i++)
        if (dks_wave_spawnable(&list[i], g_pool) && !dks_spawn_crashed(list[i].chr)) {
            if (list[i].boss)
                ok_boss++;
            else
                ok_normal++;
        }
    g_picks_len = g_picks_next = 0;
    for (int pass = 0; pass < 2; pass++) {
        int want = pass ? bosses : normals, have = pass ? ok_boss : ok_normal;
        for (int k = 0; k < want && have && g_picks_len < MAX_PICKS; k++) {
            int pick = dks_rng_below(&g_rng, have);
            for (int i = 0; i < n; i++)
                if (dks_wave_spawnable(&list[i], g_pool) && !dks_spawn_crashed(list[i].chr) && (list[i].boss != 0) == (pass != 0) &&
                    pick-- == 0) {
                    g_picks[g_picks_len++] = list[i];
                    break;
                }
        }
    }
    dks_log("waves: wave %d plan: %d enemies, %d bosses (of %d and %d spawnable)", g_wave, normals, bosses, ok_normal, ok_boss);
}

int dks_waves_hud_wanted(void)
{
    return g_state != DKS_WAVES_IDLE || (g_profile && g_loaded_since != 0);
}

static void start_wave(void)
{
    g_progress_left = -1;
    vendor_away();
    g_wave++;
    plan_wave();
    g_state = DKS_WAVES_FIGHT;
    g_empty_since = 0;
    set_status("Wave %d%s: %d enem%s.", g_wave, g_boss_wave ? " (boss wave)" : "", g_picks_len, g_picks_len == 1 ? "y" : "ies");
}

void dks_waves_clear_rest(void)
{
    if (g_state != DKS_WAVES_FIGHT)
        return;
    int left = dks_waves_enemies_left();
    g_picks_next = g_picks_len;
    dks_spawn_clear();
    set_status("Cleared the %d enem%s left in wave %d (stuck or out of reach).", left, left == 1 ? "y" : "ies", g_wave);
}

void dks_waves_ready(void)
{
    if (g_state == DKS_WAVES_BREAK)
        g_break_until = GetTickCount64();
}

static void feed_wave(void)
{
    float radius = dks_wave_ring(g_arena >= 0 ? g_arenas[g_arena].radius : 12.0f);
    int cap = dks_wave_cap(g_wave);
    while (g_picks_next < g_picks_len && wave_alive() + dks_spawn_pending() < cap) {
        const DksSpawnable *who = &g_picks[g_picks_next];
        float at[3];
        float angle0 = (float)dks_rng_below(&g_rng, 628) / 100.0f;
        dks_ring_position(g_centre, radius, g_picks_next, g_picks_len, angle0, at);
        uint32_t entity = dks_spawn_queue_at(who, at);
        if (!entity)
            break;
        /* A DS3 boss brings its fight: partners, bars, music, later stages (bossfight.c), facing the arena's middle. */
        const DksFight *fight = who->boss && !strcmp(who->game, "DS3") ? dks_fight_for(who->chr, who->npc_param) : NULL;
        if (fight) {
            float dx = g_centre[0] - at[0], dz = g_centre[2] - at[2], len = dx * dx + dz * dz;
            if (len > 0.01f) {
                float inv = 1.0f / sqrtf(len);
                dks_fight_begin(fight, entity, at, dx * inv, dz * inv);
            }
        }
        dks_log("waves: wave %d spawns %s (%s c%04d) at %.1f %.1f %.1f", g_wave, who->name, who->game, who->chr, at[0], at[1], at[2]);
        g_picks_next++;
    }
}

static void check_vendor(int keys)
{
    g_near_vendor = 0;
    uintptr_t chr = g_vendor_entity ? dks_spawned_chr(g_vendor_entity) : 0;
    float me[3], quat[4], v[3];
    if (chr && dks_chr_position(chr, v) && dks_player_place(me, quat)) {
        float dx = v[0] - me[0], dy = v[1] - me[1], dz = v[2] - me[2];
        g_near_vendor = dx * dx + dy * dy + dz * dz <= VENDOR_REACH_M * VENDOR_REACH_M;
    }
    (void)keys;
}

int dks_waves_update(int keys)
{
    if (!dks_waves_enabled())
        return 0;
    /* E at the vendor: checked every frame so a short press isn't missed. */
    int e_down = (GetAsyncKeyState('E') & 0x8000) != 0;
    int talk = keys && e_down && !g_e_was_down && g_state == DKS_WAVES_BREAK && g_near_vendor;
    g_e_was_down = e_down;
    if (talk)
        dks_log("waves: speaking with the %s", g_vendor_name);
    /* Holding E with no run on begins one (a wave survival profile's way in, and again after a death). */
    if (g_profile && (g_state == DKS_WAVES_IDLE || g_state == DKS_WAVES_OVER) && keys && e_down) {
        if (!g_e_down_since)
            g_e_down_since = GetTickCount64();
        else if (GetTickCount64() - g_e_down_since > HOLD_TO_BEGIN_MS && g_loaded_since) {
            g_e_down_since = 0;
            dks_log("waves: E held: beginning a run");
            dks_waves_begin();
            return 0;
        }
    } else
        g_e_down_since = 0;

    ULONGLONG now = GetTickCount64();
    if (now - g_last_update < UPDATE_MS)
        return talk;
    g_last_update = now;
    load();

    int32_t hp = 0, max = 0;
    int present = dks_player_hp(&hp, &max);
    if (present && !g_loaded_since)
        g_loaded_since = now;
    if (!present)
        g_loaded_since = 0;

    /* The Roundtable Hold Fire Keeper's "Wave survival" entry (Porter RoundtableKeeper, BossArenas.WaveModeRequest). */
    if (present && (g_state == DKS_WAVES_IDLE || g_state == DKS_WAVES_OVER) && dks_get_event_flag(DKS_FLAG_WAVE_MODE_REQUEST) == 1) {
        dks_set_event_flag(DKS_FLAG_WAVE_MODE_REQUEST, 0);
        dks_log("waves: the Fire Keeper's Wave survival entry was picked");
        dks_waves_begin();
        return talk;
    }
    if (g_state == DKS_WAVES_IDLE) {
        if (g_autostart && !g_autostarted && g_loaded_since && now - g_loaded_since > AUTOSTART_AFTER_MS) {
            g_autostarted = 1;
            dks_waves_begin();
        }
        return talk;
    }
    if (g_state == DKS_WAVES_OVER)
        return talk;

    if (g_state == DKS_WAVES_WARPING) {
        int pending = dks_get_event_flag(g_arenas[g_arena].pending_flag);
        if (pending == 1)
            g_saw_pending = 1;
        if (g_saw_pending && pending == 0 && present)
            arrived();
        else if (now - g_since > WARP_TIMEOUT_MS) {
            set_status("The warp never reported its arrival (pending flag %u); the run starts where you stand.", g_arenas[g_arena].pending_flag);
            arrived();
        }
        return talk;
    }

    /* Break or fight. */
    if (present && hp <= 0) {
        if (g_wave > g_best) {
            g_best = g_wave;
            save_best();
        }
        vendor_away();
        dks_spawn_clear();
        g_state = DKS_WAVES_OVER;
        set_status("You fell in wave %d (best %d). Begin again from F1 > Wave survival.", g_wave, g_best);
        return 0;
    }
    if (!present) {
        if (!g_gone_since)
            g_gone_since = now;
        else if (now - g_gone_since > GONE_AFTER_MS) {
            g_state = DKS_WAVES_OVER;
            g_picks_len = g_picks_next = 0;
            g_vendor_entity = 0;
            set_status("The run ended: you left the arena (a loading screen) during wave %d.", g_wave);
        }
        return 0;
    }
    g_gone_since = 0;

    if (g_state == DKS_WAVES_BREAK) {
        check_vendor(keys);
        if (now >= g_break_until)
            start_wave();
        return talk;
    }

    /* Fight. */
    feed_wave();
    int left = dks_waves_enemies_left();
    if (left != g_progress_left) {
        g_progress_left = left;
        g_progress_at = now;
    } else if (left > 0 && now - g_progress_at > STUCK_AFTER_MS) {
        dks_log("waves: no progress for %d s with %d left: clearing them as stuck", STUCK_AFTER_MS / 1000, left);
        dks_waves_clear_rest();
        g_progress_left = -1;
    }
    if (g_picks_next >= g_picks_len && !dks_spawn_pending() && wave_alive() == 0) {
        if (!g_empty_since)
            g_empty_since = now;
        else if (now - g_empty_since > CLEAR_AFTER_MS) {
            long long reward = dks_wave_reward(g_wave, g_boss_wave);
            long long runes = dks_get_runes();
            if (runes >= 0)
                dks_set_runes(runes + reward);
            if (g_wave > g_best) {
                g_best = g_wave;
                save_best();
            }
            start_break();
            set_status("Wave %d cleared: %lld runes. Wave %d in %d s; speak with the %s (E).", g_wave, reward, g_wave + 1, g_break_s, g_vendor_name);
        }
    } else
        g_empty_since = 0;
    return talk;
}
