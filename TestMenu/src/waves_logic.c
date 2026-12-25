/* Wave survival's platform-independent parts (waves.h): sizes, prices, arena lines and positions. */
#include "waves.h"

#include <ctype.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int ieq(const char *a, const char *b)
{
    for (; *a && *b; a++, b++)
        if (tolower((unsigned char)*a) != tolower((unsigned char)*b))
            return 0;
    return *a == *b;
}

int dks_wave_pool_parse(const char *text)
{
    if (!text)
        return DKS_POOL_BOTH;
    if (ieq(text, "ds3"))
        return DKS_POOL_DS3;
    if (ieq(text, "er"))
        return DKS_POOL_ER;
    return DKS_POOL_BOTH;
}

static int game_in_pool(const char *game, int pool)
{
    if (!strcmp(game, "DS3"))
        return (pool & DKS_POOL_DS3) != 0;
    if (!strcmp(game, "ER"))
        return (pool & DKS_POOL_ER) != 0;
    return 0;
}

int dks_wave_spawnable(const DksSpawnable *s, int pool)
{
    if (!s || !game_in_pool(s->game, pool) || !dks_spawn_has_own_model(s))
        return 0;
    /* The porter's staged enemy tests ("TEST 1 Jailer: Elden Ring template files only", models c7995-c7999) are in the
       spawn list for the F1 menu only: half-built on purpose (the first stage has 524,287 HP), never a wave enemy. */
    if (!strncmp(s->name, "TEST ", 5))
        return 0;
    /* People and logic characters: nothing to fight. */
    static const char *const LEFT_OUT[] = {"Fire Keeper", "dummy", "Phantom", "Dark Spirit", "Shrine Handmaid", "Merchant"};
    for (size_t i = 0; i < sizeof LEFT_OUT / sizeof LEFT_OUT[0]; i++)
        if (dks_name_matches(s->name, LEFT_OUT[i]))
            return 0;
    return 1;
}

int dks_wave_sellable(const DksItem *item, int pool)
{
    return item && !strcmp(item->kind, "Weapon") && item->max_upgrade > 0 && game_in_pool(item->game, pool);
}

void dks_wave_size(int wave, int boss_every, int *normals, int *bosses)
{
    if (wave < 1)
        wave = 1;
    /* A gentle ramp (Devin 2026-12-10: "the first wave spawned is crazy hard"): 1, 2, 3, 4, 6, 7, 9, 10, 12, 15 ... */
    int n = 1 + wave * 2 / 3 + wave * wave / 12;
    if (n > 40)
        n = 40;
    int b = 0;
    if (boss_every > 0 && wave % boss_every == 0) {
        int nth = wave / boss_every;
        b = nth >= 6 ? 3 : nth >= 3 ? 2 : 1;
        n /= 2;
    }
    *normals = n;
    *bosses = b;
}

int dks_wave_cap(int wave)
{
    int cap = 6 + (wave > 0 ? wave : 0) / 3;
    return cap > 12 ? 12 : cap;
}

long long dks_wave_reward(int wave, int boss_wave)
{
    long long r = 300LL * wave + 25LL * wave * wave;
    return boss_wave ? r * 3 : r;
}

int dks_wave_difficulty_parse(const char *text)
{
    if (!text)
        return DKS_DIFF_NORMAL;
    if (ieq(text, "easy"))
        return DKS_DIFF_EASY;
    if (ieq(text, "hard"))
        return DKS_DIFF_HARD;
    if (ieq(text, "nightmare"))
        return DKS_DIFF_NIGHTMARE;
    return DKS_DIFF_NORMAL;
}

const char *dks_wave_difficulty_name(int d)
{
    return d == DKS_DIFF_EASY ? "Easy" : d == DKS_DIFF_HARD ? "Hard" : d == DKS_DIFF_NIGHTMARE ? "Nightmare" : "Normal";
}

uint32_t dks_wave_difficulty_flag(int d)
{
    return d == DKS_DIFF_EASY ? DKS_WAVE_EASY_FLAG : d == DKS_DIFF_HARD ? DKS_WAVE_HARD_FLAG : d == DKS_DIFF_NIGHTMARE ? DKS_WAVE_NIGHTMARE_FLAG : 0;
}

int dks_wave_difficulty_from_flags(int easy, int hard, int nightmare)
{
    return nightmare == 1 ? DKS_DIFF_NIGHTMARE : hard == 1 ? DKS_DIFF_HARD : easy == 1 ? DKS_DIFF_EASY : DKS_DIFF_NORMAL;
}

int dks_wave_strength_for_level(int level)
{
    /* The level a character usually has where Elden Ring's enemies are that strong: Stormveil 1, Liurnia 2, Altus 3, Mt. Gelmir 4,
       Leyndell and the Forbidden Lands 5, the Mountaintops 6, Farum Azula, the Haligtree and beyond 7. */
    static const int FROM[] = {22, 35, 50, 70, 90, 110, 130};
    int steps = 0;
    while (steps < (int)(sizeof FROM / sizeof *FROM) && level >= FROM[steps])
        steps++;
    return steps;
}

int dks_wave_boss_every_at(int boss_every, int d)
{
    if (boss_every <= 0)
        return 0;
    int at = d == DKS_DIFF_HARD ? 4 : d == DKS_DIFF_NIGHTMARE ? 3 : boss_every;
    return at < boss_every ? at : boss_every;
}

void dks_wave_size_at(int wave, int boss_every, int d, int *normals, int *bosses)
{
    dks_wave_size(wave, dks_wave_boss_every_at(boss_every, d), normals, bosses);
    int scale = d == DKS_DIFF_EASY ? 70 : d == DKS_DIFF_HARD ? 140 : d == DKS_DIFF_NIGHTMARE ? 190 : 100;
    int n = (*normals * scale + 50) / 100;
    *normals = n < 1 ? 1 : n > 60 ? 60 : n;
}

long long dks_wave_reward_at(int wave, int boss_wave, int d)
{
    long long r = dks_wave_reward(wave, boss_wave);
    return d == DKS_DIFF_EASY ? r * 3 / 4 : d == DKS_DIFF_HARD ? r * 3 / 2 : d == DKS_DIFF_NIGHTMARE ? r * 9 / 4 : r;
}

long long dks_level_cost(int level)
{
    if (level < 1)
        level = 1;
    double l = level + 81.0;
    double x = (l - 92.0) * 0.02;
    if (x < 0)
        x = 0;
    return (long long)floor((x + 0.1) * l * l) + 1;
}

long long dks_weapon_price(const DksItem *item, int wave)
{
    long long base = item && item->max_upgrade == 10 ? 2000 : 1200;
    if (wave < 0)
        wave = 0;
    return base + base * 8 * wave / 100;
}

long long dks_upgrade_price(int level, int max_upgrade)
{
    if (level < 0 || level >= max_upgrade)
        return -1;
    return (max_upgrade == 10 ? 900LL : 250LL) * (level + 1);
}

long long dks_reroll_price(int wave) { return 300 + 50LL * (wave > 0 ? wave : 0); }

static char *next_field(char **at)
{
    char *start = *at;
    if (!start)
        return NULL;
    char *tab = strchr(start, '\t');
    if (tab) {
        *tab = 0;
        *at = tab + 1;
    } else
        *at = NULL;
    return start;
}

int dks_parse_arena_line(const char *line, DksArena *out)
{
    char buf[512];
    if (!line || line[0] == '#')
        return 0;
    snprintf(buf, sizeof buf, "%s", line);
    buf[strcspn(buf, "\r\n")] = 0;
    char *at = buf;
    char *cols[16] = {0};
    int n = 0;
    while (n < 16 && (cols[n] = next_field(&at)) != NULL)
        n++;
    if (n < 5)
        return 0;
    memset(out, 0, sizeof *out);
    out->er = strcmp(cols[0], "ER") == 0;
    snprintf(out->map, sizeof out->map, "%s", cols[2]);
    snprintf(out->boss, sizeof out->boss, "%s", cols[3]);
    out->warp_flag = (uint32_t)strtoul(cols[4], NULL, 10);
    if (n >= 6)
        out->defeated_flag = (uint32_t)strtoul(cols[5], NULL, 10);
    if (!out->warp_flag && !out->er)
        return 0;
    if (n >= 9) {
        out->wave_flag = (uint32_t)strtoul(cols[6], NULL, 10);
        out->pending_flag = (uint32_t)strtoul(cols[7], NULL, 10);
        out->radius = (float)atof(cols[8]);
        if (!out->pending_flag)
            out->wave_flag = 0;
    }
    if (n >= 15 && out->wave_flag) {
        out->coop_flag = (uint32_t)strtoul(cols[9], NULL, 10);
        out->value_flag = (uint32_t)strtoul(cols[10], NULL, 10);
        out->value_bits = atoi(cols[11]);
        out->fighting_flag = (uint32_t)strtoul(cols[12], NULL, 10);
        out->ready_flag = (uint32_t)strtoul(cols[13], NULL, 10);
        if (sscanf(cols[14], "%f %f %f", &out->ready[0], &out->ready[1], &out->ready[2]) != 3)
            out->ready[0] = out->ready[1] = out->ready[2] = 0;
        if (!out->coop_flag || !out->value_flag || !out->fighting_flag || out->value_bits < 1 || out->value_bits > 16)
            out->coop_flag = 0;
    }
    if (out->er) {
        if (n >= 16)
            out->beaten_flag = (uint32_t)strtoul(cols[15], NULL, 10);
        if (!out->wave_flag)
            return 0; /* an Elden Ring line is only for wave survival */
    }
    return 1;
}

int dks_arena_game_parse(const char *text)
{
    if (!text || !*text || ieq(text, "er"))
        return DKS_ARENAS_ER;
    if (ieq(text, "ds3"))
        return DKS_ARENAS_DS3;
    return DKS_ARENAS_ANY;
}

int dks_moved_arena(const DksArena *arenas, const int *flags, int count, int current)
{
    for (int i = 0; i < count; i++)
        if (i != current && arenas[i].coop_flag && flags[i] == 1)
            return i;
    return -1;
}

int dks_arena_restores_boss(const DksArena *a, int beaten)
{
    return a && a->er && a->defeated_flag && a->beaten_flag && beaten == 0;
}

int dks_event_value(const int *bits, int count, int msb_first)
{
    int v = 0;
    for (int i = 0; i < count; i++) {
        int b = bits[msb_first ? i : count - 1 - i] ? 1 : 0;
        v = (v << 1) | b;
    }
    return v;
}

int dks_event_value_order(const int *bits, int count)
{
    int on = 0;
    for (int i = 0; i < count; i++)
        on += bits[i] != 0;
    if (on != 1 || count < 2)
        return -1;
    return bits[count - 1] ? 1 : bits[0] ? 0 : -1;
}

int dks_vendor_pool(int vendor, int run_pool, int melina_found)
{
    if (vendor == DKS_VENDOR_MELINA)
        return melina_found && (run_pool & DKS_POOL_ER) ? DKS_POOL_ER : 0;
    if (!(run_pool & DKS_POOL_DS3))
        return melina_found ? 0 : run_pool; /* an Elden Ring run without Melina: the Fire Keeper stands in for her */
    return melina_found && (run_pool & DKS_POOL_ER) ? DKS_POOL_DS3 : run_pool;
}

uint32_t dks_rng_next(uint32_t *state)
{
    uint32_t x = *state ? *state : 0x9E3779B9u;
    x ^= x << 13;
    x ^= x >> 17;
    x ^= x << 5;
    return *state = x;
}

int dks_rng_below(uint32_t *state, int n) { return n > 0 ? (int)(dks_rng_next(state) % (uint32_t)n) : 0; }

static int arena_of_game(const DksArena *a, int game)
{
    return a->wave_flag && (game == DKS_ARENAS_ANY || (game == DKS_ARENAS_ER) == (a->er != 0));
}

int dks_pick_arena(const DksArena *arenas, int count, const char *wanted, uint32_t *rng, int game)
{
    if (wanted && *wanted)
        for (int i = 0; i < count; i++)
            if (arenas[i].wave_flag && (dks_name_matches(arenas[i].boss, wanted) || dks_name_matches(arenas[i].map, wanted)))
                return i;
    if (game != DKS_ARENAS_ANY) {
        int any = 0;
        for (int i = 0; i < count && !any; i++)
            any = arena_of_game(&arenas[i], game);
        if (!any)
            game = DKS_ARENAS_ANY;
    }
    int large = 0, best = -1;
    for (int i = 0; i < count; i++) {
        if (!arena_of_game(&arenas[i], game))
            continue;
        if (arenas[i].radius >= DKS_LARGE_ARENA_M)
            large++;
        if (best < 0 || arenas[i].radius > arenas[best].radius)
            best = i;
    }
    if (!large)
        return best;
    int k = dks_rng_below(rng, large);
    for (int i = 0; i < count; i++)
        if (arena_of_game(&arenas[i], game) && arenas[i].radius >= DKS_LARGE_ARENA_M && k-- == 0)
            return i;
    return best;
}

void dks_ring_position(const float centre[3], float radius, int n, int count, float angle0, float out[3])
{
    if (count < 1)
        count = 1;
    float a = angle0 + 6.28318531f * (float)n / (float)count;
    out[0] = centre[0] + radius * sinf(a);
    out[1] = centre[1] + 0.5f;
    out[2] = centre[2] + radius * cosf(a);
}

float dks_wave_ring(float arena_radius)
{
    float r = arena_radius * 0.5f;
    return r < 6.0f ? 6.0f : r > 22.0f ? 22.0f : r;
}
