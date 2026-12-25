/* Standalone boss fights for F1-spawned DS3 bosses: partners, health bars, music and later stages (bossfight.h). */
#include "bossfight.h"

#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "game.h"
#include "music.h"
#include "singleton.h"
#include "spawn.h"
#include "spawnlookup.h"

/* fromsoftware-rs crates/eldenring/src/cs/fe_man.rs (Elden Ring 2.7.2.0): CSFeManImp's boss_health_displays, three
   BossHealthDisplayEntry { i32 fmg_id; u8 unk4[4]; FieldInsHandle field_ins_handle; i32 damage_taken; ... } of 0x20
   bytes, right before unk5c50; chr_ins.rs: ChrIns.field_ins_handle at 0x8 (after the vtable). An empty entry's
   handle selector is 0xFFFFFFFF (FieldInsHandle::is_empty). */
#define FE_BOSS_BARS 0x5BF0
#define FE_BAR_SIZE 0x20
#define FE_BAR_COUNT 3
#define FE_BAR_FMG 0x00
#define FE_BAR_HANDLE 0x08
#define CHR_HANDLE 0x08
#define EMPTY_SELECTOR 0xFFFFFFFFu

#define MAX_FIGHTS 128
#define MAX_ACTIVE 4
#define MAX_BARS 6
#define UPDATE_MS 250
#define BAR_AFTER_DEATH_MS 4000

typedef struct {
    int who;
    int name;
    int slot;          /* DS3's slot: the preferred entry */
    int fe;            /* the CSFeMan entry it is in, -1 while not shown */
    uint8_t saved[FE_BAR_SIZE];
    ULONGLONG dead_since;
    int done;
} Bar;

typedef struct {
    const DksFight *def;
    uint32_t entity[DKS_FIGHT_CHARS];
    int seen[DKS_FIGHT_CHARS];   /* was alive once (absent before that = not created yet) */
    float boss_at[3], fx, fz;
    int fired[DKS_FIGHT_STEPS];
    Bar bars[MAX_BARS];
    int bars_len;
    const char *music;
    ULONGLONG begun;
    int over;
    /* Run by its own scripts (dks_fight_begin_scripted). */
    const DksFightScripts *scripts; /* NULL: the menu runs it alone */
    int round, started;
    uint32_t stage[DKS_SCRIPT_CHARS]; /* the scripts' characters */
    ULONGLONG ended;                  /* the scripts said it is won, or nobody of it is left */
} Active;

static DksFight *g_fights;
static int g_fights_len, g_loaded;
static Active g_active[MAX_ACTIVE];
static ULONGLONG g_last_update;
static uintptr_t g_fe_static;
static int g_fe_checked, g_fe_ok, g_fe_tries;
static const char *g_music_now;

static void end_one(long index);

static int enabled(void)
{
    wchar_t v[8] = {0};
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_NO_BOSS_FIGHTS", v, 8);
    return !(n > 0 && n < 8 && v[0] == L'1');
}

void dks_fights_load(const wchar_t *spawn_list_path)
{
    if (g_loaded)
        return;
    g_loaded = 1;
    if (!enabled()) {
        dks_log("bossfight: off (DKSIGN_NO_BOSS_FIGHTS=1); bosses spawn alone");
        return;
    }
    wchar_t path[MAX_PATH];
    wcsncpy(path, spawn_list_path, MAX_PATH - 1);
    path[MAX_PATH - 1] = 0;
    wchar_t *slash = wcsrchr(path, L'\\');
    if (!slash || (size_t)(slash - path) + 32 >= MAX_PATH)
        return;
    wcscpy(slash + 1, L"darksign_boss_spawns.tsv");
    FILE *f = _wfopen(path, L"rb");
    if (!f) {
        dks_log("bossfight: no darksign_boss_spawns.tsv (rebuild the content); spawned bosses come alone, without bars or music");
        return;
    }
    g_fights = malloc(sizeof *g_fights * MAX_FIGHTS);
    static char line[12288];
    while (g_fights && g_fights_len < MAX_FIGHTS && fgets(line, sizeof line, f))
        if (dks_parse_fight_line(line, &g_fights[g_fights_len]))
            g_fights_len++;
    fclose(f);
    dks_log("bossfight: %d standalone boss fights from darksign_boss_spawns.tsv", g_fights_len);
}

const DksFight *dks_fight_for(int chr, int npc_param)
{
    const DksFight *by_model = NULL;
    for (int i = 0; i < g_fights_len; i++)
        if (g_fights[i].chr == chr) {
            if (g_fights[i].npc_param == npc_param)
                return &g_fights[i];
            if (!by_model && chr != 0) /* people all wear c0000: only their own NpcParam is their fight */
                by_model = &g_fights[i];
        }
    return by_model;
}

const DksFight *dks_fight_of(int chr, int npc_param, int *leads)
{
    const DksFight *fight = dks_fight_for(chr, npc_param);
    *leads = fight != NULL;
    for (int i = 0; i < g_fights_len && !fight; i++)
        if (g_fights[i].scripts.rounds && g_fights[i].scripts.chars[0].chr == chr && g_fights[i].scripts.chars[0].npc_param == npc_param)
            fight = &g_fights[i];
    return fight;
}

int dks_fights(const DksFight **out)
{
    *out = g_fights;
    return g_fights ? g_fights_len : 0;
}

static DksSpawnable spawnable(const DksFight *fight, const DksFightChar *c)
{
    DksSpawnable s = {.chr = c->chr, .npc_param = c->npc_param, .think_param = c->think_param, .boss = 1, .body = DKS_BODY_DS3,
                      .chara_init = c->chara_init};
    strcpy(s.game, "DS3");
    snprintf(s.name, sizeof s.name, "%.40s (c%04d)", fight->name, c->chr);
    return s;
}

static void bring(Active *a, int who)
{
    if (a->entity[who])
        return;
    float at[3], base[3] = {a->boss_at[0], a->boss_at[1], a->boss_at[2]};
    uintptr_t boss = dks_spawned_chr(a->entity[0]);
    if (boss)
        dks_chr_position(boss, base);
    dks_fight_place(base, a->fx, a->fz, a->def->chars[who].offset, at);
    at[1] += 0.3f;
    DksSpawnable s = spawnable(a->def, &a->def->chars[who]);
    a->entity[who] = dks_spawn_queue_at(&s, at);
    dks_log("bossfight: %s brings c%04d (NpcParam %d) at %.1f %.1f %.1f, entity %u", a->def->name, s.chr, s.npc_param, at[0], at[1],
            at[2], a->entity[who]);
}

/* A slot for a new fight: a free one, else the oldest fight's. */
static Active *slot_for(const DksFight *fight, const float boss_at[3], float fx, float fz)
{
    Active *a = &g_active[0];
    for (int i = 0; i < MAX_ACTIVE; i++)
        if (!g_active[i].def || g_active[i].over || g_active[i].begun < a->begun) {
            a = &g_active[i];
            if (!g_active[i].def || g_active[i].over)
                break;
        }
    if (a->def)
        end_one(a - g_active);
    memset(a, 0, sizeof *a);
    a->def = fight;
    memcpy(a->boss_at, boss_at, sizeof a->boss_at);
    a->fx = fx, a->fz = fz;
    a->begun = GetTickCount64();
    return a;
}

/* The partners that are there from the beginning and nobody has spawned yet; returns how many. */
static int bring_partners(Active *a)
{
    int partners = 0;
    for (int i = 1; i < a->def->chars_len; i++)
        if (!a->def->chars[i].late && !a->entity[i]) {
            bring(a, i);
            partners++;
        }
    return partners;
}

uint32_t dks_fight_begin_scripted(const DksFight *fight, const float boss_at[3], float fx, float fz)
{
    if (!fight || !enabled() || !fight->scripts.rounds || !dks_scripts_see_spawns())
        return 0;
    const DksFightScripts *s = &fight->scripts;
    if (dks_spawn_queue_room() < s->chars_len)
        return 0;
    int round = 0;
    while (round < s->rounds && dks_get_event_flag(s->taken + (uint32_t)round * s->taken_step) != 0)
        round++;
    if (round == s->rounds) {
        dks_log("bossfight: %s spawns without its own scripts: %d fights have used theirs since the last load (any warp makes room)",
                fight->name, s->rounds);
        return 0;
    }
    if (dks_set_event_flag(s->taken + (uint32_t)round * s->taken_step, 1) != DKS_OK) {
        dks_log("bossfight: FAIL %s spawns without its own scripts: the game doesn't keep flag %u", fight->name,
                s->taken + (uint32_t)round * s->taken_step);
        return 0;
    }
    Active *a = slot_for(fight, boss_at, fx, fz);
    a->scripts = s;
    a->round = round;
    for (int i = 0; i < s->chars_len; i++) {
        float at[3];
        dks_fight_place(boss_at, fx, fz, s->chars[i].offset, at);
        at[1] += i ? 0.3f : 0.0f;
        DksSpawnable c = spawnable(fight, &s->chars[i]);
        a->stage[i] = s->entity + (uint32_t)round * s->entity_step + (uint32_t)i;
        dks_spawn_queue_as(&c, at, a->stage[i]);
        if (s->as[i] >= 0)
            a->entity[s->as[i]] = a->stage[i];
    }
    int partners = bring_partners(a);
    dks_log("bossfight: %s begins with its own scripts (round %d of %d): %d characters from entity %u, %d more partners, %d steps",
            fight->name, round + 1, s->rounds, s->chars_len, a->stage[0], partners, fight->steps_len);
    return a->stage[0];
}

void dks_fight_begin(const DksFight *fight, uint32_t boss_entity, const float boss_at[3], float fx, float fz)
{
    if (!fight || !enabled())
        return;
    Active *a = slot_for(fight, boss_at, fx, fz);
    a->entity[0] = boss_entity;
    int partners = bring_partners(a);
    dks_log("bossfight: %s begins: %d partners, %d later, %d steps", fight->name, partners, fight->chars_len - 1 - partners,
            fight->steps_len);
}

/* ---- Elden Ring's boss bars ---- */

static int read_mem(uintptr_t addr, void *out, size_t size)
{
    SIZE_T got = 0;
    return addr > 0x10000 && ReadProcessMemory(GetCurrentProcess(), (LPCVOID)addr, out, size, &got) && got == size;
}

static int write_mem(uintptr_t addr, const void *data, size_t size)
{
    SIZE_T put = 0;
    return addr > 0x10000 && WriteProcessMemory(GetCurrentProcess(), (LPVOID)addr, data, size, &put) && put == size;
}

/* The boss bar entries, or 0 when CSFeMan isn't there or its layout doesn't look like this game version's. */
static uintptr_t bars_base(void)
{
    if (!g_fe_static) {
        if (g_fe_tries >= 3)
            return 0;
        g_fe_tries++;
        g_fe_static = dks_singleton_static("CSFeMan");
        if (!g_fe_static) {
            dks_log("bossfight: CSFeMan not found (try %d); no health bars for spawned bosses", g_fe_tries);
            return 0;
        }
    }
    uintptr_t fe = 0;
    if (!read_mem(g_fe_static, &fe, sizeof fe) || !fe)
        return 0;
    uintptr_t base = fe + FE_BOSS_BARS;
    if (!g_fe_checked) {
        /* Every entry must be empty or hold a name and a handle: anything else means the offsets don't fit. */
        uint8_t raw[FE_BAR_SIZE * FE_BAR_COUNT];
        if (!read_mem(base, raw, sizeof raw))
            return 0;
        g_fe_checked = 1;
        g_fe_ok = 1;
        for (int i = 0; i < FE_BAR_COUNT; i++) {
            int32_t fmg;
            uint32_t selector;
            memcpy(&fmg, raw + i * FE_BAR_SIZE + FE_BAR_FMG, 4);
            memcpy(&selector, raw + i * FE_BAR_SIZE + FE_BAR_HANDLE, 4);
            if (selector != EMPTY_SELECTOR && fmg <= 0)
                g_fe_ok = 0;
        }
        char hex[FE_BAR_SIZE * FE_BAR_COUNT * 3 + 1];
        for (size_t k = 0; k < sizeof raw; k++)
            snprintf(hex + k * 3, 4, "%02x ", raw[k]);
        dks_log("bossfight: CSFeMan +%llx, boss bars at +%x %s: %s", (unsigned long long)(g_fe_static - (uintptr_t)GetModuleHandleW(NULL)),
                FE_BOSS_BARS, g_fe_ok ? "look right" : "DON'T look like boss bars (game version?), left alone", hex);
    }
    return g_fe_ok ? base : 0;
}

static void bar_show(Bar *b, uintptr_t chr)
{
    uintptr_t base = bars_base();
    uint64_t handle = 0;
    if (!base || !read_mem(chr + CHR_HANDLE, &handle, 8))
        return;
    if (b->fe >= 0) {
        uint64_t now = 0;
        read_mem(base + b->fe * FE_BAR_SIZE + FE_BAR_HANDLE, &now, 8);
        if (now == handle)
            return;
        if ((uint32_t)now != EMPTY_SELECTOR) {
            dks_log("bossfight: bar %d was taken by the game's own boss bar", b->fe);
            b->fe = -1;
            return;
        }
    }
    /* DS3's slot if it is free, else the first free one. */
    int pick = -1;
    for (int k = 0; k < FE_BAR_COUNT && pick < 0; k++) {
        int i = ((b->slot > 0 ? b->slot : 0) + k) % FE_BAR_COUNT;
        uint32_t selector = 0;
        if (b->fe == i || (read_mem(base + i * FE_BAR_SIZE + FE_BAR_HANDLE, &selector, 4) && selector == EMPTY_SELECTOR))
            pick = i;
    }
    if (pick < 0)
        return;
    uintptr_t entry = base + pick * FE_BAR_SIZE;
    if (b->fe != pick)
        read_mem(entry, b->saved, FE_BAR_SIZE);
    int32_t name = b->name, zero = 0;
    if (write_mem(entry + FE_BAR_FMG, &name, 4) && write_mem(entry + FE_BAR_HANDLE, &handle, 8) && write_mem(entry + 0x10, &zero, 4)) {
        if (b->fe != pick)
            dks_log("bossfight: health bar %d shows name %d", pick, b->name);
        b->fe = pick;
    }
}

static void bar_hide(Bar *b, uintptr_t chr_handle_owner)
{
    (void)chr_handle_owner;
    uintptr_t base = bars_base();
    if (b->fe < 0 || !base)
        return;
    uintptr_t entry = base + b->fe * FE_BAR_SIZE;
    int32_t name = 0;
    read_mem(entry + FE_BAR_FMG, &name, 4);
    if (name == b->name) /* still ours */
        write_mem(entry, b->saved, FE_BAR_SIZE);
    b->fe = -1;
}

/* ---- steps ---- */

static int alive(uintptr_t chr, float *ratio)
{
    int32_t hp = 0, max = 0;
    if (!chr || !dks_chr_hp(chr, &hp, &max) || hp <= 0)
        return 0;
    if (ratio)
        *ratio = max > 0 ? (float)hp / (float)max : 1.0f;
    return 1;
}

static int holds(Active *a, const DksFightStep *s)
{
    if (s->when == DKS_WHEN_START)
        return 1;
    uintptr_t chr = a->entity[s->who] ? dks_spawned_chr(a->entity[s->who]) : 0;
    float ratio = 1.0f;
    if (!alive(chr, &ratio))
        return s->when == DKS_WHEN_HP && a->seen[s->who]; /* killed outright: past every share of its health */
    if (s->when == DKS_WHEN_HP)
        return ratio <= s->ratio;
    return dks_chr_has_effect(chr, s->effect) == 1;
}

static void fire(Active *a, int k)
{
    const DksFightStep *s = &a->def->steps[k];
    a->fired[k] = 1;
    dks_log("bossfight: %s step %d (%s) fires: %d actions", a->def->name, k,
            s->when == DKS_WHEN_START ? "begin" : s->when == DKS_WHEN_HP ? "HP" : "SpEffect", s->actions_len);
    for (int i = 0; i < s->actions_len; i++) {
        const DksFightAction *act = &s->actions[i];
        if (act->kind == 'm')
            a->music = act->file;
        else if (act->kind == 'c')
            bring(a, act->who);
        else if (act->kind == 'b') {
            int have = 0;
            for (int j = 0; j < a->bars_len; j++)
                have |= a->bars[j].who == act->who;
            if (!have && a->bars_len < MAX_BARS)
                a->bars[a->bars_len++] = (Bar){.who = act->who, .name = act->name, .slot = act->slot, .fe = -1};
        }
    }
}

static void end_fight(Active *a)
{
    for (int j = 0; j < a->bars_len; j++)
        bar_hide(&a->bars[j], 0);
    a->over = 1;
    a->music = NULL;
}

static void end_one(long index)
{
    if (index >= 0 && index < MAX_ACTIVE && g_active[index].def)
        end_fight(&g_active[index]);
}

/* Turns the fight's start flag on once everyone its scripts name stands. Returns 1 once they run. */
static int scripts_started(Active *a)
{
    if (a->started)
        return 1;
    int standing = 0;
    for (int i = 0; i < a->scripts->chars_len; i++)
        standing += dks_spawned_chr(a->stage[i]) != 0;
    if (standing < a->scripts->chars_len && dks_spawn_pending())
        return 0;
    if (standing < a->scripts->chars_len)
        dks_log("bossfight: FAIL %s: only %d of its scripts' %d characters came", a->def->name, standing, a->scripts->chars_len);
    uint32_t flag = a->scripts->start + (uint32_t)a->round * a->scripts->start_step;
    DksResult set = dks_set_event_flag(flag, 1);
    dks_log("bossfight: %s: its scripts start (flag %u%s)", a->def->name, flag, set == DKS_OK ? "" : ", FAIL: not kept");
    a->started = 1;
    return 1;
}

/* Whether the scripts' fight is over: a moment after they say it is won, or nobody of it lives. Who is left then goes. */
static int scripts_over(Active *a, ULONGLONG now)
{
    int left = 0;
    for (int i = 0; i < a->scripts->chars_len; i++)
        left += alive(dks_spawned_chr(a->stage[i]), NULL);
    int won = dks_get_event_flag(a->scripts->done + (uint32_t)a->round * a->scripts->done_step) == 1;
    if (!won && left) {
        a->ended = 0;
        return 0;
    }
    if (!a->ended) {
        a->ended = now;
        dks_log("bossfight: %s: %s; its scripts asked for spawned characters %ld times so far", a->def->name,
                won ? "its scripts say it is won" : "nobody of it is left", dks_spawns_looked_up());
    }
    if (now - a->ended <= BAR_AFTER_DEATH_MS)
        return 0;
    for (int i = 0; i < a->scripts->chars_len; i++) {
        uintptr_t chr = dks_spawned_chr(a->stage[i]);
        if (alive(chr, NULL))
            dks_chr_kill(chr); /* the scripts hid it for good (Pontiff's clone) */
    }
    return 1;
}

static void update_one(Active *a, ULONGLONG now)
{
    if (a->scripts && !scripts_started(a))
        return;
    for (int i = 0; i < a->def->chars_len; i++)
        if (a->entity[i] && alive(dks_spawned_chr(a->entity[i]), NULL))
            a->seen[i] = 1;
    for (int k = 0; k < a->def->steps_len; k++)
        if (!a->fired[k] && holds(a, &a->def->steps[k]))
            fire(a, k);
    /* Bars: shown while their character lives, gone a moment after it dies. */
    int barred_alive = 0, barred = 0;
    for (int j = 0; j < a->bars_len; j++) {
        Bar *b = &a->bars[j];
        if (b->done)
            continue;
        barred++;
        uintptr_t chr = a->entity[b->who] ? dks_spawned_chr(a->entity[b->who]) : 0;
        if (alive(chr, NULL)) {
            barred_alive++;
            b->dead_since = 0;
            bar_show(b, chr);
        } else if (a->seen[b->who] || !a->entity[b->who]) {
            if (!b->dead_since)
                b->dead_since = now;
            if (now - b->dead_since > BAR_AFTER_DEATH_MS) {
                bar_hide(b, 0);
                b->done = 1;
            }
        } else
            barred_alive++; /* still being created */
    }
    /* The fight is over once every barred character (or the boss, with no bars) is dead or gone. */
    int boss_alive = alive(dks_spawned_chr(a->entity[0]), NULL) || !a->seen[0];
    if (a->scripts ? scripts_over(a, now) : barred ? !barred_alive : !boss_alive) {
        dks_log("bossfight: %s is over", a->def->name);
        end_fight(a);
    }
}

void dks_fights_update(void)
{
    ULONGLONG now = GetTickCount64();
    if (now - g_last_update < UPDATE_MS)
        return;
    g_last_update = now;
    const char *music = NULL;
    ULONGLONG newest = 0;
    for (int i = 0; i < MAX_ACTIVE; i++) {
        Active *a = &g_active[i];
        if (!a->def || a->over)
            continue;
        update_one(a, now);
        if (!a->over && a->music && a->begun >= newest)
            music = a->music, newest = a->begun;
    }
    if (music != g_music_now) {
        g_music_now = music;
        dks_music_boss(music);
    }
}

void dks_fights_end(void)
{
    for (int i = 0; i < MAX_ACTIVE; i++)
        if (g_active[i].def && !g_active[i].over)
            end_fight(&g_active[i]);
    if (g_music_now) {
        g_music_now = NULL;
        dks_music_boss(NULL);
    }
}
