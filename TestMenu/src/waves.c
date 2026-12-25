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
static int g_arena_game = DKS_ARENAS_ER; /* DKSIGN_WAVES_ARENAS: er (default for now), ds3 or any */
static int g_boss_restored = 1;          /* the run's Elden Ring boss is back (or there was none to bring back) */
static void restore_boss(void);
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
/* The vendors (waves.h dks_vendor_pool): the Fire Keeper (DS3 wares) from the spawn list and Melina (Elden Ring
   wares) from darksign_wave_vendors.tsv, each with her own stock. g_talking: the one whose shop is open. */
typedef struct {
    DksSpawnable who;
    int init, found, pool;
    char name[DKS_NAME_MAX];
    uint32_t entity;
    float at[3];
    const DksItem *stock[DKS_WAVE_STOCK];
} Vendor;
static Vendor g_vendors[DKS_VENDORS] = {{.name = "Fire Keeper"}, {.name = "Melina"}};
static int g_talking;
/* Co-op runs (the arena's map-placed waves): the flags' bit order once learned (-1 not yet), the fighting flag last seen. */
static int g_coop, g_value_order = -1, g_was_fighting, g_solo_spawns, g_vendors_placed;
/* The profile's difficulty, and the run's (a co-op run takes the host's, from the flags). */
static int g_difficulty = DKS_DIFF_NORMAL, g_run_difficulty = DKS_DIFF_NORMAL;
static int g_near_vendor;
static int g_e_was_down;
static ULONGLONG g_e_down_since, g_progress_at;
static int g_progress_left = -1;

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
            g_solo_spawns = env_int(L"DKSIGN_WAVES_SPAWNS", 0, 0, 1);
            char diff[16];
            env_text(L"DKSIGN_WAVES_DIFFICULTY", diff, sizeof diff);
            g_difficulty = dks_wave_difficulty_parse(diff);
            dks_log("waves: difficulty %s", dks_wave_difficulty_name(g_difficulty));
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

static void find_vendors(void)
{
    const DksSpawnable *list;
    int from_file, n = dks_spawn_list(&list, &from_file);
    Vendor *fk = &g_vendors[DKS_VENDOR_FIRE_KEEPER], *mel = &g_vendors[DKS_VENDOR_MELINA];
    FILE *f = open_mod_file(L"darksign_wave_vendors.tsv");
    char line[512];
    while (f && !mel->found && fgets(line, sizeof line, f)) {
        char name[DKS_NAME_MAX] = {0}, model[16] = {0};
        int npc = 0, think = 0, init = 0;
        if (line[0] == '#' || sscanf(line, "%95[^\t]\t%15[^\t]\t%d\t%d\t%d", name, model, &npc, &think, &init) != 5)
            continue;
        if (!dks_name_matches(name, "Melina") || (model[0] != 'c' && model[0] != 'C'))
            continue;
        memset(&mel->who, 0, sizeof mel->who);
        strcpy(mel->who.game, "ER");
        mel->who.chr = atoi(model + 1);
        mel->who.npc_param = npc;
        mel->who.think_param = think;
        mel->who.body = DKS_BODY_ER;
        snprintf(mel->who.name, sizeof mel->who.name, "%s", name);
        mel->init = init;
        mel->found = 1;
    }
    if (f)
        fclose(f);
    if (!mel->found)
        dks_log("waves: no Melina in darksign_wave_vendors.tsv (rebuild the content, or she isn't placed in the maps the porter reads); the Fire Keeper sells both games' weapons");
    for (int i = 0; i < n && !fk->found; i++)
        if (!strcmp(list[i].game, "DS3") && dks_name_matches(list[i].name, "Fire Keeper")) {
            fk->who = list[i];
            fk->init = 0;
            fk->found = 1;
        }
    for (int v = 0; v < DKS_VENDORS; v++) {
        g_vendors[v].pool = dks_vendor_pool(v, g_pool, mel->found);
        if (g_vendors[v].found)
            dks_log("waves: vendor %s = c%04d NpcParam %d ThinkParam %d CharaInit %d, sells %s", g_vendors[v].name, g_vendors[v].who.chr,
                    g_vendors[v].who.npc_param, g_vendors[v].who.think_param, g_vendors[v].init,
                    g_vendors[v].pool == DKS_POOL_DS3 ? "DS3 weapons" : g_vendors[v].pool == DKS_POOL_ER ? "Elden Ring weapons"
                    : g_vendors[v].pool ? "both games' weapons" : "nothing this run (her game is left out)");
        else
            dks_log("waves: vendor %s not found%s", g_vendors[v].name, v == DKS_VENDOR_FIRE_KEEPER ? "; the shop opens from F1 > Wave survival" : "");
    }
    if (!fk->found && mel->found)
        g_talking = DKS_VENDOR_MELINA;
}

static void load(void)
{
    if (g_loaded)
        return;
    g_loaded = 1;
    char line[512];
    /* Elden Ring's boss rooms first (ErBossArenas), then DS3's (BossArenas). */
    static const wchar_t *const lists[] = { L"darksign_wave_arenas_er.tsv", L"darksign_bosses.tsv" };
    for (int l = 0; l < 2; l++) {
        FILE *f = open_mod_file(lists[l]);
        while (f && g_arenas_len < MAX_ARENAS && fgets(line, sizeof line, f))
            if (dks_parse_arena_line(line, &g_arenas[g_arenas_len]))
                g_arenas_len++;
        if (f)
            fclose(f);
    }
    char game[16] = "";
    env_text(L"DKSIGN_WAVES_ARENAS", game, sizeof game);
    g_arena_game = dks_arena_game_parse(game);
    int with_wave = 0;
    for (int i = 0; i < g_arenas_len; i++) {
        with_wave += g_arenas[i].wave_flag != 0;
        dks_log("waves: %s arena %s (%s): wave flag %u, radius %.1f m%s", g_arenas[i].er ? "Elden Ring" : "DS3", g_arenas[i].boss,
                g_arenas[i].map, g_arenas[i].wave_flag, g_arenas[i].radius, g_arenas[i].coop_flag ? ", co-op roster" : "");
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
    find_vendors();
}

DksWavesState dks_waves_state(void) { return g_state; }
int dks_waves_wave(void) { return g_state == DKS_WAVES_FIGHT ? g_wave : g_wave + 1; }
int dks_waves_best(void) { return g_best; }
const char *dks_waves_vendor_name(void) { return g_guest ? g_guest_name : g_vendors[g_talking].name; }
int dks_waves_near_vendor(void) { return g_near_vendor; }
int dks_waves_coop(void) { return g_coop; }
const char *dks_waves_difficulty_name(void)
{
    return dks_wave_difficulty_name(g_state == DKS_WAVES_IDLE ? g_difficulty : g_run_difficulty);
}

float dks_waves_ready_distance(void)
{
    float me[3], quat[4];
    if (!g_coop || g_arena < 0 || !dks_player_place(me, quat))
        return -1;
    const float *r = g_arenas[g_arena].ready;
    float dx = r[0] - me[0], dz = r[2] - me[2];
    return sqrtf(dx * dx + dz * dz);
}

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
    for (int v = 0; v < DKS_VENDORS; v++)
        if (g_vendors[v].entity && dks_spawned_chr(g_vendors[v].entity)) {
            int32_t hp = 0, max = 0;
            if (dks_chr_hp(dks_spawned_chr(g_vendors[v].entity), &hp, &max) && hp > 0)
                alive--;
        }
    return alive < 0 ? 0 : alive;
}

int dks_waves_enemies_left(void)
{
    if (g_state != DKS_WAVES_FIGHT || g_coop)
        return g_coop && g_state == DKS_WAVES_FIGHT ? -1 : 0; /* co-op: the map's own enemies, not counted here */
    return wave_alive() + (g_picks_len - g_picks_next);
}

/* ---- the shop ---- */

/* New stock for the vendor whose shop is open (a guest shop: the guest's pool). */
static void restock(void)
{
    const DksItem **stock = g_vendors[g_talking].stock;
    int sellable = 0, pool = g_guest ? g_guest_pool : g_vendors[g_talking].pool;
    for (int i = 0; i < g_items_len; i++)
        sellable += dks_wave_sellable(&g_items[i], pool);
    for (int k = 0; k < DKS_WAVE_STOCK; k++) {
        stock[k] = NULL;
        if (!sellable)
            continue;
        int pick = dks_rng_below(&g_rng, sellable);
        for (int i = 0; i < g_items_len; i++)
            if (dks_wave_sellable(&g_items[i], pool) && pick-- == 0) {
                stock[k] = &g_items[i];
                break;
            }
    }
}

const DksItem *dks_waves_stock_item(int index)
{
    return index >= 0 && index < DKS_WAVE_STOCK && (g_state == DKS_WAVES_BREAK || g_guest) ? g_vendors[g_talking].stock[index] : NULL;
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
        set_status("The %s only trades between waves.", g_vendors[g_talking].name);
        return 0;
    }
    return 1;
}

int dks_waves_buy(int k)
{
    const DksItem **stock = g_vendors[g_talking].stock;
    if (!shop_open() || k < 0 || k >= DKS_WAVE_STOCK || !stock[k])
        return 0;
    const DksItem *item = stock[k];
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
    stock[k] = NULL;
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
    set_status("The %s brings out other weapons.", dks_waves_vendor_name());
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
    for (int v = 0; v < DKS_VENDORS; v++) {
        Vendor *d = &g_vendors[v];
        uintptr_t chr = d->entity ? dks_spawned_chr(d->entity) : 0;
        if (chr) {
            float far_below[3] = {d->at[0], d->at[1] - 200.0f, d->at[2]};
            dks_chr_set_position(chr, far_below);
        }
        d->entity = 0;
    }
    g_near_vendor = 0;
    g_vendors_placed = 0;
}

/* Both vendors who come to this run: beside the ready circle in a co-op run (outside it, so standing with them isn't
   readying), else a few metres in front of the player; the Fire Keeper on the left, Melina on the right. Each player's
   own game shows its own vendors (debug spawns are local), and the shop is the player's own: nothing to sync. */
static void vendor_here(void)
{
    float base[3] = {g_centre[0] + g_fx * 2.5f, g_centre[1], g_centre[2] + g_fz * 2.5f}, side = 1.8f;
    if (g_coop && g_arena >= 0) {
        memcpy(base, g_arenas[g_arena].ready, sizeof base);
        side = 5.5f;
    }
    g_vendors_placed = 1;
    for (int v = 0; v < DKS_VENDORS; v++) {
        Vendor *d = &g_vendors[v];
        if (!d->found || !d->pool)
            continue;
        float s = v == DKS_VENDOR_FIRE_KEEPER ? -side : side;
        d->at[0] = base[0] - g_fz * s;
        d->at[1] = base[1] + 0.3f;
        d->at[2] = base[2] + g_fx * s;
        d->entity = dks_spawn_queue_person(&d->who, d->at, d->init);
    }
}

static void start_break(void)
{
    g_state = DKS_WAVES_BREAK;
    g_break_until = GetTickCount64() + (ULONGLONG)g_break_s * 1000;
    if (!g_coop)
        dks_player_refill(); /* co-op: the wave's begin refills everyone (Bonfire-like Recovery) */
    for (int v = 0; v < DKS_VENDORS; v++)
        if (g_vendors[v].pool) {
            int was = g_talking;
            g_talking = v;
            restock();
            g_talking = was;
        }
    vendor_here();
}

static int g_moving; /* the run moved on to another arena: the wave count goes on */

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
    int moved = g_moving;
    g_moving = 0;
    if (!moved)
        g_wave = 0;
    g_owned_len = 0;
    g_coop = g_arena >= 0 && g_arenas[g_arena].coop_flag && !g_solo_spawns;
    g_was_fighting = 0;
    if (g_arena >= 0 && g_arenas[g_arena].coop_flag && g_solo_spawns) {
        dks_set_event_flag(g_arenas[g_arena].coop_flag, 0); /* DKSIGN_WAVES_SPAWNS=1: the map's waves stand down */
        dks_log("waves: DKSIGN_WAVES_SPAWNS=1: solo waves (debug spawns) in an arena with map-placed waves");
    }
    start_break();
    if (moved)
        set_status("On to %s after wave %d. Stand in the ready circle together for wave %d; the Fire Keeper and Melina trade (E).",
                   dks_waves_arena_name(), g_wave, g_wave + 1);
    else if (g_coop)
        set_status("In %s. Co-op waves: every player stands in the ready circle (at the bonfire) to begin wave 1. "
                   "The Fire Keeper sells Dark Souls III weapons, Melina Elden Ring ones (E).", dks_waves_arena_name());
    else
        set_status("In %s. Wave 1 in %d s: speak with the %s (E) to prepare, or press Ready.", dks_waves_arena_name(), g_break_s,
                   dks_waves_vendor_name());
}

/* Reads the co-op wave number from its flags; learns the game's bit order at wave 1. -1 when unread. */
static int coop_wave_value(void)
{
    const DksArena *a = &g_arenas[g_arena];
    int bits[16];
    for (int i = 0; i < a->value_bits; i++) {
        int b = dks_get_event_flag(a->value_flag + (uint32_t)i);
        if (b < 0)
            return -1;
        bits[i] = b;
    }
    if (g_value_order < 0) {
        int order = dks_event_value_order(bits, a->value_bits);
        if (order < 0)
            return -1;
        g_value_order = order;
        dks_log("waves: co-op wave count bit order learned: %s", order ? "first flag highest" : "first flag lowest");
    }
    return dks_event_value(bits, a->value_bits, g_value_order);
}

/* A co-op run's break and fight follow the arena's flow event (Porter WaveRosters) through the fighting flag. */
static void coop_update(ULONGLONG now)
{
    (void)now;
    const DksArena *a = &g_arenas[g_arena];
    int fighting = dks_get_event_flag(a->fighting_flag);
    if (fighting < 0)
        return;
    if (fighting && !g_was_fighting) {
        int w = coop_wave_value();
        g_wave = w > 0 ? w : g_wave + 1;
        g_run_difficulty = dks_wave_difficulty_from_flags(dks_get_event_flag(DKS_WAVE_EASY_FLAG), dks_get_event_flag(DKS_WAVE_HARD_FLAG),
                                                          dks_get_event_flag(DKS_WAVE_NIGHTMARE_FLAG));
        int every = dks_wave_boss_every_at(5, g_run_difficulty); /* the porter's boss slots: every 5th wave, Hard 4th, Nightmare 3rd */
        g_boss_wave = g_wave % every == 0;
        vendor_away();
        g_state = DKS_WAVES_FIGHT;
        set_status("Wave %d%s (%s): the arena's own enemies are out for every player.", g_wave, g_boss_wave ? " (boss wave)" : "",
                   dks_wave_difficulty_name(g_run_difficulty));
    } else if (!fighting && g_was_fighting) {
        long long reward = dks_wave_reward_at(g_wave, g_boss_wave, g_run_difficulty);
        long long runes = dks_get_runes();
        if (runes >= 0)
            dks_set_runes(runes + reward);
        if (g_wave > g_best) {
            g_best = g_wave;
            save_best();
        }
        start_break();
        set_status("Wave %d cleared: %lld runes. Stand in the ready circle together for wave %d; the Fire Keeper and Melina trade (E).",
                   g_wave, reward, g_wave + 1);
    }
    g_was_fighting = fighting;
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
    restore_boss(); /* the last run's room, if its end couldn't yet */
    g_run_difficulty = g_difficulty;
    g_arena = dks_pick_arena(g_arenas, g_arenas_len, g_wanted_arena, &g_rng, g_arena_game);
    g_saw_pending = 0;
    g_boss_restored = 1;
    if (g_arena < 0) {
        set_status("No arena has a wave warp yet (rebuild the content once); the run starts where you stand.");
        arrived();
        return;
    }
    if (g_wanted_arena[0] && !dks_name_matches(g_arenas[g_arena].boss, g_wanted_arena) && !dks_name_matches(g_arenas[g_arena].map, g_wanted_arena))
        dks_log("waves: no arena matches \"%s\"; picked another", g_wanted_arena);
    /* The run's difficulty: one flag on (none for Normal). In co-op the host's game passes its flags to everyone. */
    for (int d = DKS_DIFF_EASY; d <= DKS_DIFF_NIGHTMARE; d++)
        if (dks_wave_difficulty_flag(d))
            dks_set_event_flag(dks_wave_difficulty_flag(d), d == g_difficulty);
    g_run_difficulty = g_difficulty;
    /* How strong everyone is from here to the run's end, whichever arenas it goes through. */
    int attrs[DKS_ATTRIBUTES], level = 0;
    if (dks_get_attributes(attrs, &level) != DKS_OK)
        dks_log("waves: the character's level didn't read; the run has the first area's strength");
    int strength = dks_wave_strength_for_level(level);
    for (int bit = 0; bit < DKS_WAVE_STRENGTH_BITS; bit++)
        dks_set_event_flag(DKS_WAVE_STRENGTH_FLAG + bit, strength >> bit & 1);
    dks_log("waves: level %d, strength %d of %d for the run", level, strength, (1 << DKS_WAVE_STRENGTH_BITS) - 1);
    g_boss_restored = !g_arenas[g_arena].er; /* the wave warp beats an Elden Ring room's boss for the run */
    g_moving = 0;
    dks_set_event_flag(DKS_WAVE_CONTINUE_FLAG, 0); /* a new run: its first warp clears the wave count */
    dks_log("waves: arena %s (%s, %s)", g_arenas[g_arena].boss, g_arenas[g_arena].map, g_arenas[g_arena].er ? "Elden Ring boss room" : "DS3 arena");
    if (dks_set_event_flag(g_arenas[g_arena].wave_flag, 1) != DKS_OK) {
        g_boss_restored = 1;
        set_status("The wave warp's request flag didn't stick; the run starts where you stand.");
        g_arena = -1;
        arrived();
        return;
    }
    g_state = DKS_WAVES_WARPING;
    g_since = GetTickCount64();
    set_status("Warping to %s...", dks_waves_arena_name());
}

/* An Elden Ring room's boss comes back once the run is over, unless it was beaten before the run (the wave warp noted
   that in the arena's "already beaten" flag). The defeated flag is read as the map loads: the boss is there on the
   next visit, not at once. */
static void restore_boss(void)
{
    if (g_boss_restored || g_arena < 0)
        return;
    const DksArena *a = &g_arenas[g_arena];
    int beaten = a->beaten_flag ? dks_get_event_flag(a->beaten_flag) : -1;
    if (beaten < 0)
        return; /* flags unreadable now (loading): tried again next frame */
    g_boss_restored = 1;
    if (dks_arena_restores_boss(a, beaten)) {
        dks_set_event_flag(a->defeated_flag, 0);
        dks_log("waves: %s is back in its room (defeated flag %u off)", a->boss, a->defeated_flag);
    } else
        dks_log("waves: %s stays beaten (it was before the run)", a->boss);
}

void dks_waves_end(void)
{
    if (g_state == DKS_WAVES_IDLE)
        return;
    vendor_away();
    dks_spawn_clear();
    g_picks_len = g_picks_next = 0;
    if (g_coop && g_arena >= 0)
        dks_set_event_flag(g_arenas[g_arena].coop_flag, 0); /* the arena's flow event switches the waves off and ends */
    g_coop = 0;
    g_state = DKS_WAVES_IDLE;
    int er = g_arena >= 0 && g_arenas[g_arena].er;
    restore_boss();
    set_status(er ? "Run ended after wave %d (best %d). The room's boss is back on your next visit (unless you had beaten it already)."
                  : "Run ended after wave %d (best %d). The arena's boss stays beaten until its F1 boss warp is used.", g_wave, g_best);
}

/* A wave may pick this one. A DS3 boss only with its own fight (darksign_boss_spawns.tsv): that brings its bar, partners
   and later stages. The spawn list also holds characters that are only a part of another boss's fight (Nameless King,
   King of the Storm's second stage; Father Ariandel, Friede's partner): picked alone they came out with no bar and
   no fight (seen in game 2026-12-22, wave 1 Nameless King). They still appear in waves inside their own fights. */
static int wave_pickable(const DksSpawnable *s)
{
    if (!dks_wave_spawnable(s, g_pool) || dks_spawn_crashed(s->chr))
        return 0;
    return !s->boss || strcmp(s->game, "DS3") || dks_fight_for(s->chr, s->npc_param) != NULL;
}

static void plan_wave(void)
{
    const DksSpawnable *list;
    int from_file, n = dks_spawn_list(&list, &from_file);
    int normals, bosses;
    dks_wave_size_at(g_wave, g_boss_every, g_run_difficulty, &normals, &bosses);
    g_boss_wave = bosses > 0;
    int ok_normal = 0, ok_boss = 0;
    for (int i = 0; i < n; i++)
        if (wave_pickable(&list[i])) {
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
                if (wave_pickable(&list[i]) && (list[i].boss != 0) == (pass != 0) &&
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
    if (g_coop) {
        set_status("Co-op waves are the map's own enemies: the wave ends by itself after %d minutes if one is stuck.", 6);
        return;
    }
    int left = dks_waves_enemies_left();
    g_picks_next = g_picks_len;
    dks_spawn_clear();
    set_status("Cleared the %d enem%s left in wave %d (stuck or out of reach).", left, left == 1 ? "y" : "ies", g_wave);
}

void dks_waves_ready(void)
{
    if (g_state != DKS_WAVES_BREAK)
        return;
    if (g_coop) {
        /* The arena's flow event begins the wave and tells every other player's game (a network-connected flag). */
        dks_set_event_flag(g_arenas[g_arena].ready_flag, 1);
        set_status("Ready: beginning wave %d for everyone.", g_wave + 1);
        return;
    }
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
        /* A DS3 boss brings its fight: partners, bars, music, later stages (bossfight.c), facing the arena's middle. */
        int leads = 0;
        const DksFight *fight = who->boss && !strcmp(who->game, "DS3") ? dks_fight_of(who->chr, who->npc_param, &leads) : NULL;
        float dx = g_centre[0] - at[0], dz = g_centre[2] - at[2], len = dx * dx + dz * dz;
        float inv = len > 0.01f ? 1.0f / sqrtf(len) : 0.0f;
        uint32_t entity = inv > 0.0f ? dks_fight_begin_scripted(fight, at, dx * inv, dz * inv) : 0;
        if (!entity) {
            entity = dks_spawn_queue_at(who, at);
            if (!entity)
                break;
            if (leads && inv > 0.0f)
                dks_fight_begin(fight, entity, at, dx * inv, dz * inv);
        }
        dks_log("waves: wave %d spawns %s (%s c%04d) at %.1f %.1f %.1f", g_wave, who->name, who->game, who->chr, at[0], at[1], at[2]);
        g_picks_next++;
    }
}

static void check_vendor(int keys)
{
    /* The nearest vendor within reach is the one E speaks with (her shop, her wares). */
    g_near_vendor = 0;
    float me[3], quat[4], best = VENDOR_REACH_M * VENDOR_REACH_M;
    if (!dks_player_place(me, quat))
        return;
    for (int i = 0; i < DKS_VENDORS; i++) {
        uintptr_t chr = g_vendors[i].entity ? dks_spawned_chr(g_vendors[i].entity) : 0;
        float v[3];
        if (!chr || !dks_chr_position(chr, v))
            continue;
        float dx = v[0] - me[0], dy = v[1] - me[1], dz = v[2] - me[2], d = dx * dx + dy * dy + dz * dz;
        if (d <= best) {
            best = d;
            g_near_vendor = 1;
            g_talking = i;
        }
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
        dks_log("waves: speaking with the %s", g_vendors[g_talking].name);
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
    if (g_state == DKS_WAVES_OVER) {
        restore_boss();
        return talk;
    }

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
        if (g_coop) /* this player's run ends: their game switches the map's waves off */
            dks_set_event_flag(g_arenas[g_arena].coop_flag, 0);
        g_coop = 0;
        g_state = DKS_WAVES_OVER;
        set_status("You fell in wave %d (best %d). Begin again from F1 > Wave survival.", g_wave, g_best);
        return 0;
    }
    if (!present && g_coop) {
        /* Each wave begins with an area reload (a loading screen): the run goes on once the character is back. */
        g_gone_since = 0;
        g_near_vendor = 0;
        for (int v = 0; v < DKS_VENDORS; v++)
            g_vendors[v].entity = 0; /* the reload took the spawned vendors */
        g_vendors_placed = 0;
        return 0;
    }
    if (!present) {
        if (!g_gone_since)
            g_gone_since = now;
        else if (now - g_gone_since > GONE_AFTER_MS) {
            g_state = DKS_WAVES_OVER;
            g_picks_len = g_picks_next = 0;
            for (int v = 0; v < DKS_VENDORS; v++)
                g_vendors[v].entity = 0;
            set_status("The run ended: you left the arena (a loading screen) during wave %d.", g_wave);
        }
        return 0;
    }
    g_gone_since = 0;

    if (g_coop) {
        if (dks_get_event_flag(g_arenas[g_arena].coop_flag) == 0) {
            /* Moved on (every few waves the flow event warps the session to the next arena)? */
            int flags[MAX_ARENAS];
            for (int i = 0; i < g_arenas_len; i++)
                flags[i] = g_arenas[i].coop_flag ? dks_get_event_flag(g_arenas[i].coop_flag) : 0;
            int next = dks_moved_arena(g_arenas, flags, g_arenas_len, g_arena);
            if (next >= 0) {
                vendor_away();
                dks_log("waves: after wave %d the run moves from %s to %s", g_wave, g_arenas[g_arena].boss, g_arenas[next].boss);
                restore_boss(); /* the room left behind gets its boss back (unless it was beaten before) */
                g_arena = next;
                g_boss_restored = !g_arenas[next].er;
                g_moving = 1;
                g_saw_pending = 1; /* its warp turned pending on before switching the run flags */
                g_state = DKS_WAVES_WARPING;
                g_since = now;
                set_status("Wave %d cleared: on to %s...", g_wave, dks_waves_arena_name());
                return talk;
            }
            vendor_away();
            g_coop = 0;
            g_state = DKS_WAVES_OVER;
            set_status("The co-op run ended after wave %d (another warp, or a player's game ended it).", g_wave);
            return talk;
        }
        coop_update(now);
        if (g_state == DKS_WAVES_BREAK) {
            if (!g_vendors_placed)
                vendor_here(); /* back after a reload */
            check_vendor(keys);
        }
        return talk;
    }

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
            long long reward = dks_wave_reward_at(g_wave, g_boss_wave, g_run_difficulty);
            long long runes = dks_get_runes();
            if (runes >= 0)
                dks_set_runes(runes + reward);
            if (g_wave > g_best) {
                g_best = g_wave;
                save_best();
            }
            start_break();
            set_status("Wave %d cleared: %lld runes. Wave %d in %d s; speak with the Fire Keeper or Melina (E).", g_wave, reward, g_wave + 1, g_break_s);
        }
    } else
        g_empty_since = 0;
    return talk;
}
