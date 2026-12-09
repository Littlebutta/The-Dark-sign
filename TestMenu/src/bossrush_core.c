/* The boss rush's pure parts: list lines, the shuffle and the step machine (bossrush.h). No Windows calls, so the
   host tests build it as it is. */
#include "bossrush.h"

#include <ctype.h>
#include <stdlib.h>
#include <string.h>

static int equals_nocase(const char *a, const char *b)
{
    for (; *a && *b; a++, b++)
        if (tolower((unsigned char)*a) != tolower((unsigned char)*b))
            return 0;
    return *a == *b;
}

int dks_rush_parse_mode(const char *text)
{
    if (!text)
        return 0;
    if (equals_nocase(text, "ds3") || equals_nocase(text, "darksouls3"))
        return DKS_RUSH_DS3;
    if (equals_nocase(text, "er") || equals_nocase(text, "elden") || equals_nocase(text, "eldenring"))
        return DKS_RUSH_ER;
    if (equals_nocase(text, "both") || equals_nocase(text, "all"))
        return DKS_RUSH_BOTH;
    return 0;
}

const char *dks_rush_mode_name(int mode)
{
    switch (mode) {
    case DKS_RUSH_DS3: return "Dark Souls III bosses";
    case DKS_RUSH_ER: return "Elden Ring bosses";
    case DKS_RUSH_BOTH: return "Dark Souls III and Elden Ring bosses";
    default: return "off";
    }
}

/* Splits a copy of line at tabs; returns the column count (at most cap). */
static int split(char *copy, char **cols, int cap)
{
    copy[strcspn(copy, "\r\n")] = 0;
    int n = 0;
    cols[n++] = copy;
    for (char *p = copy; *p && n < cap; p++)
        if (*p == '\t') {
            *p = 0;
            cols[n++] = p + 1;
        }
    return n;
}

static void copy_text(char *dst, size_t cap, const char *src)
{
    size_t n = strlen(src);
    if (n >= cap)
        n = cap - 1;
    memcpy(dst, src, n);
    dst[n] = 0;
}

static uint32_t flag_of(const char *text)
{
    char *end = NULL;
    unsigned long v = strtoul(text, &end, 10);
    return end && end != text ? (uint32_t)v : 0;
}

int dks_rush_parse_ds3_line(const char *line, DksRushBoss *out)
{
    if (!line || line[0] == '#' || strlen(line) >= 1024)
        return 0;
    char copy[1024], *cols[8];
    strcpy(copy, line);
    if (split(copy, cols, 8) < 6)
        return 0;
    memset(out, 0, sizeof *out);
    out->game = DKS_RUSH_DS3;
    out->request_flag = flag_of(cols[4]);
    out->defeated_flag = flag_of(cols[5]);
    copy_text(out->name, sizeof out->name, cols[3]);
    copy_text(out->map, sizeof out->map, cols[0]);
    return out->request_flag && out->defeated_flag && out->name[0];
}

int dks_rush_parse_er_line(const char *line, DksRushBoss *out)
{
    if (!line || line[0] == '#' || strlen(line) >= 1024)
        return 0;
    char copy[1024], *cols[6];
    strcpy(copy, line);
    if (split(copy, cols, 6) < 4)
        return 0;
    memset(out, 0, sizeof *out);
    out->game = DKS_RUSH_ER;
    out->defeated_flag = flag_of(cols[2]);
    out->request_flag = flag_of(cols[3]);
    copy_text(out->name, sizeof out->name, cols[1]);
    copy_text(out->map, sizeof out->map, cols[0]);
    return out->request_flag && out->defeated_flag && out->name[0];
}

/* splitmix64 (Sebastiano Vigna's public-domain generator). */
static uint64_t next_random(uint64_t *state)
{
    uint64_t z = (*state += 0x9E3779B97F4A7C15ull);
    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ull;
    z = (z ^ (z >> 27)) * 0x94D049BB133111EBull;
    return z ^ (z >> 31);
}

int dks_rush_order(const DksRushBoss *bosses, int count, int mode, uint64_t seed, int *order, int cap)
{
    int n = 0;
    for (int i = 0; i < count && n < cap; i++)
        if (bosses[i].game & mode)
            order[n++] = i;
    uint64_t state = seed;
    for (int i = n - 1; i > 0; i--) {
        int j = (int)(next_random(&state) % (uint64_t)(i + 1));
        int t = order[i];
        order[i] = order[j];
        order[j] = t;
    }
    return n;
}

static void enter(DksRush *r, DksRushState s, uint64_t now)
{
    r->state = s;
    r->since = now;
    r->alive_since = 0;
}

void dks_rush_begin(DksRush *r, int total, int index, uint64_t now)
{
    memset(r, 0, sizeof *r);
    r->total = total;
    r->index = index < 0 ? 0 : index;
    r->refight = -1;
    enter(r, total <= 0 ? DKS_RUSH_OFF : r->index >= total ? DKS_RUSH_DONE : DKS_RUSH_WAITING, now);
}

/* Up and alive (HP > 0) for at least ms: tracks alive_since. */
static int up_for(DksRush *r, const DksRushInput *in, uint64_t ms)
{
    if (!in->loaded || in->hp <= 0) {
        r->alive_since = 0;
        return 0;
    }
    if (!r->alive_since)
        r->alive_since = in->now ? in->now : 1;
    return in->now - r->alive_since >= ms;
}

static DksRushAction warp(DksRush *r, uint64_t now)
{
    enter(r, DKS_RUSH_WARPING, now);
    r->warp_tries++;
    return DKS_RUSH_SET_REQUEST;
}

/* Back to the time between bosses after a refight (won, unreachable or skipped): the run's place is unchanged. */
static void end_refight(DksRush *r, uint64_t now)
{
    r->refight = -1;
    r->warp_tries = 0;
    enter(r, r->index >= r->total ? DKS_RUSH_DONE : DKS_RUSH_WON, now);
    r->since = now > DKS_RUSH_NEXT_DELAY ? now - DKS_RUSH_NEXT_DELAY : 0; /* "next boss" counts at once */
}

int dks_rush_position(const DksRush *r) { return r->refight >= 0 ? r->refight : r->index; }

/* The current boss can't be reached: on to the next. */
static void give_up(DksRush *r, uint64_t now)
{
    if (r->refight >= 0) {
        end_refight(r, now);
        return;
    }
    r->index++;
    r->warp_tries = 0;
    enter(r, r->index >= r->total ? DKS_RUSH_DONE : DKS_RUSH_WAITING, now);
}

DksRushAction dks_rush_step(DksRush *r, const DksRushInput *in)
{
    uint64_t now = in->now, in_state = now - r->since;
    switch (r->state) {
    case DKS_RUSH_OFF:
    case DKS_RUSH_DONE:
        return DKS_RUSH_NOTHING;
    case DKS_RUSH_WAITING:
        if (!up_for(r, in, DKS_RUSH_START_DELAY))
            return DKS_RUSH_NOTHING;
        r->warp_tries = 0;
        return warp(r, now);
    case DKS_RUSH_WARPING:
        if (in->request_on == 0) {
            enter(r, DKS_RUSH_LOADING, now);
            r->seen_defeated_off = 0;
            return DKS_RUSH_NOTHING;
        }
        if (in_state < DKS_RUSH_WARP_TIMEOUT)
            return DKS_RUSH_NOTHING;
        if (r->warp_tries < 2)
            return warp(r, now);
        give_up(r, now);
        return DKS_RUSH_FAILED_WARP;
    case DKS_RUSH_LOADING:
        /* The event turned the defeated flag off before its warp; the room counts as reached once the player has
           stood in a loaded map (after the warp's load) with the flag still off for a moment. */
        if (in->defeated_on == 0)
            r->seen_defeated_off = 1;
        if (r->seen_defeated_off && in->defeated_on == 0 && up_for(r, in, 1500)) {
            enter(r, DKS_RUSH_FIGHTING, now);
            return DKS_RUSH_NOTHING;
        }
        if (in_state < DKS_RUSH_LOAD_TIMEOUT)
            return DKS_RUSH_NOTHING;
        if (r->warp_tries < 3)
            return warp(r, now);
        give_up(r, now);
        return DKS_RUSH_FAILED_WARP;
    case DKS_RUSH_FIGHTING:
        if (in->defeated_on == 1 && r->refight >= 0) {
            end_refight(r, now);
            return DKS_RUSH_SAVE;
        }
        if (in->defeated_on == 1) {
            r->index++;
            r->warp_tries = 0;
            enter(r, DKS_RUSH_WON, now);
            return DKS_RUSH_SAVE;
        }
        if (in->loaded && in->hp <= 0) {
            r->deaths++;
            enter(r, DKS_RUSH_DIED, now);
            return DKS_RUSH_SAVE;
        }
        return DKS_RUSH_NOTHING;
    case DKS_RUSH_WON:
        /* The last boss: done. Otherwise the player rests (the room's grace or bonfire, the Fire Keeper: level up,
           shop) and picks "Boss rush: next boss" when ready, every partner in their own time. */
        if (r->index >= r->total) {
            enter(r, DKS_RUSH_DONE, now);
            return DKS_RUSH_SAVE;
        }
        if (in_state < DKS_RUSH_NEXT_DELAY || !up_for(r, in, 0))
            return DKS_RUSH_NOTHING;
        /* Co-op: a partner went on to a later boss (the shared flags): follow them there. */
        if (in->shared_index >= r->index && in->shared_index < r->total) {
            r->index = in->shared_index;
            return warp(r, now);
        }
        if (!in->next_requested)
            return DKS_RUSH_NOTHING;
        return warp(r, now);
    case DKS_RUSH_DIED:
        if (!up_for(r, in, DKS_RUSH_UP_DELAY))
            return DKS_RUSH_NOTHING;
        r->warp_tries = 0;
        return warp(r, now);
    }
    return DKS_RUSH_NOTHING;
}

void dks_rush_retry(DksRush *r, uint64_t now)
{
    if (r->state == DKS_RUSH_OFF || r->state == DKS_RUSH_DONE)
        return;
    r->warp_tries = 0;
    enter(r, DKS_RUSH_WAITING, now);
    r->alive_since = now > DKS_RUSH_START_DELAY ? now - DKS_RUSH_START_DELAY : 1; /* warps on the next look */
}

void dks_rush_skip(DksRush *r, uint64_t now)
{
    if (r->state == DKS_RUSH_OFF || r->state == DKS_RUSH_DONE)
        return;
    if (r->refight >= 0) {
        end_refight(r, now);
        return;
    }
    if (r->state != DKS_RUSH_WON)
        r->index++;
    r->warp_tries = 0;
    if (r->index >= r->total) {
        enter(r, DKS_RUSH_DONE, now);
        return;
    }
    enter(r, DKS_RUSH_WAITING, now);
    r->alive_since = now > DKS_RUSH_START_DELAY ? now - DKS_RUSH_START_DELAY : 1;
}

int dks_rush_refight(DksRush *r, int position, uint64_t now)
{
    if ((r->state != DKS_RUSH_WON && r->state != DKS_RUSH_DONE) || position < 0 || position >= r->index || position >= r->total)
        return 0;
    r->refight = position;
    r->warp_tries = 0;
    enter(r, DKS_RUSH_WAITING, now);
    r->alive_since = now > DKS_RUSH_START_DELAY ? now - DKS_RUSH_START_DELAY : 1; /* warps on the next look */
    return 1;
}

const char *dks_rush_state_name(DksRushState s)
{
    switch (s) {
    case DKS_RUSH_OFF: return "off";
    case DKS_RUSH_WAITING: return "waiting for a loaded character";
    case DKS_RUSH_WARPING: return "warping";
    case DKS_RUSH_LOADING: return "loading the boss room";
    case DKS_RUSH_FIGHTING: return "fighting";
    case DKS_RUSH_WON: return "boss defeated: rest at a Site of Grace or bonfire and pick \"Boss rush: next boss\"";
    case DKS_RUSH_DIED: return "died, back into the room once you are up";
    case DKS_RUSH_DONE: return "complete";
    }
    return "?";
}
