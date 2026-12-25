/* darksign_boss_spawns.tsv lines (pure C, no Windows calls: the host tests run it). */
#include "bossfight.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* Copies the text up to the next tab (or end of line) into out; returns the text after the tab, or NULL at the end. */
static const char *field(const char *line, char *out, size_t size)
{
    size_t n = strcspn(line, "\t\r\n");
    size_t k = n < size - 1 ? n : size - 1;
    memcpy(out, line, k);
    out[k] = 0;
    return line[n] == '\t' ? line + n + 1 : NULL;
}

/* "cNNNN" -> NNNN; c0000 (a person) is 0, which the callers allow only with a look. */
static int model(const char *text, int *chr)
{
    char *end;
    if (text[0] != 'c' && text[0] != 'C')
        return 0;
    long v = strtol(text + 1, &end, 10);
    if (end == text + 1 || v < 0 || v > 9999)
        return 0;
    *chr = (int)v;
    return end - text == 5 ? 1 : 0;
}

/* "cNNNN:npc:think:dx:dy:dz:late[:look[:as]]"; *as is left alone without the last field. */
static int parse_char(char *text, DksFightChar *c, int *as)
{
    char *part[9];
    int n = 0;
    for (char *p = text; n < 9;) {
        part[n++] = p;
        char *colon = strchr(p, ':');
        if (!colon)
            break;
        *colon = 0;
        p = colon + 1;
    }
    if (n < 7 || !model(part[0], &c->chr))
        return 0;
    c->npc_param = atoi(part[1]);
    c->think_param = atoi(part[2]);
    for (int k = 0; k < 3; k++)
        c->offset[k] = (float)strtod(part[3 + k], NULL);
    c->late = atoi(part[6]) != 0;
    c->chara_init = n >= 8 ? atoi(part[7]) : 0;
    if (n == 9)
        *as = atoi(part[8]);
    if (c->chara_init < 0)
        c->chara_init = 0;
    /* A person without a look would spawn as Elden Ring's bare default human. */
    return c->npc_param > 0 && (c->chr > 0 || c->chara_init > 0);
}

static int parse_action(char *text, DksFightAction *a, int chars)
{
    memset(a, 0, sizeof *a);
    if (!text[0] || text[1] != ':')
        return 0;
    a->kind = text[0];
    char *rest = text + 2;
    if (a->kind == 'm') {
        size_t len = strlen(rest);
        if (!len || len >= sizeof a->file)
            return 0;
        memcpy(a->file, rest, len + 1);
        return 1;
    }
    if (a->kind == 'c')
        return sscanf(rest, "%d", &a->who) == 1 && a->who > 0 && a->who < chars;
    if (a->kind == 'b')
        return sscanf(rest, "%d:%d:%d", &a->who, &a->slot, &a->name) == 3 && a->who >= 0 && a->who < chars;
    return 0;
}

/* "when>action,action" */
static int parse_step(char *text, DksFightStep *s, int chars)
{
    memset(s, 0, sizeof *s);
    char *gt = strchr(text, '>');
    if (!gt)
        return 0;
    *gt = 0;
    if (!strcmp(text, "start"))
        s->when = DKS_WHEN_START;
    else if (sscanf(text, "hp:%d:%f", &s->who, &s->ratio) == 2)
        s->when = DKS_WHEN_HP;
    else if (sscanf(text, "fx:%d:%d", &s->who, &s->effect) == 2)
        s->when = DKS_WHEN_FX;
    else
        return 0;
    if (s->when != DKS_WHEN_START && (s->who < 0 || s->who >= chars))
        return 0;
    for (char *a = gt + 1; *a && s->actions_len < DKS_STEP_ACTIONS;) {
        char *comma = strchr(a, ',');
        if (comma)
            *comma = 0;
        if (parse_action(a, &s->actions[s->actions_len], chars))
            s->actions_len++;
        if (!comma)
            break;
        a = comma + 1;
    }
    return s->actions_len > 0;
}

/* "rounds:start:step:taken:step:done:step:entity:step|character,character" */
static void parse_scripts(char *text, DksFightScripts *s, int chars)
{
    DksFightScripts got = {0};
    char *bar = strchr(text, '|');
    if (!bar)
        return;
    *bar = 0;
    if (sscanf(text, "%d:%u:%u:%u:%u:%u:%u:%u:%u", &got.rounds, &got.start, &got.start_step, &got.taken, &got.taken_step, &got.done,
               &got.done_step, &got.entity, &got.entity_step) != 9 || got.rounds < 1 || !got.start || !got.taken || !got.done || !got.entity)
        return;
    for (char *c = bar + 1; c;) {
        char *comma = strchr(c, ',');
        if (comma)
            *comma = 0;
        int n = got.chars_len;
        if (n == DKS_SCRIPT_CHARS || n >= (int)got.entity_step)
            return;
        got.as[n] = -1;
        if (!parse_char(c, &got.chars[n], &got.as[n]) || got.as[n] >= chars)
            return; /* the scripts name every one of them */
        got.chars_len++;
        c = comma ? comma + 1 : NULL;
    }
    *s = got;
}

int dks_parse_fight_line(const char *line, DksFight *out)
{
    static char chars[2048], steps[8192], scripts[2048];
    char mdl[16], npc[16];
    memset(out, 0, sizeof *out);
    chars[0] = steps[0] = scripts[0] = 0;
    if (line[0] == '#' || !(line = field(line, mdl, sizeof mdl)) || !(line = field(line, npc, sizeof npc)) ||
        !(line = field(line, out->name, sizeof out->name)))
        return 0;
    if ((line = field(line, chars, sizeof chars)) && (line = field(line, steps, sizeof steps)))
        field(line, scripts, sizeof scripts);
    if (!model(mdl, &out->chr) || (out->npc_param = atoi(npc)) <= 0)
        return 0;
    int as;
    for (char *c = chars; *c && out->chars_len < DKS_FIGHT_CHARS;) {
        char *comma = strchr(c, ',');
        if (comma)
            *comma = 0;
        if (parse_char(c, &out->chars[out->chars_len], &as))
            out->chars_len++;
        else if (out->chars_len == 0)
            return 0; /* the boss itself must parse: indexes count from it */
        else
            break;   /* later indexes would shift: keep what came before */
        if (!comma)
            break;
        c = comma + 1;
    }
    if (out->chars_len == 0 || out->chars[0].chr != out->chr)
        return 0;
    for (char *s = steps; *s && out->steps_len < DKS_FIGHT_STEPS;) {
        char *semi = strchr(s, ';');
        if (semi)
            *semi = 0;
        if (parse_step(s, &out->steps[out->steps_len], out->chars_len))
            out->steps_len++;
        if (!semi)
            break;
        s = semi + 1;
    }
    parse_scripts(scripts, &out->scripts, out->chars_len);
    return 1;
}

int dks_fight_as_spawnable(const DksFight *fight, DksSpawnable *out)
{
    if (!fight || fight->chars_len < 1 || fight->chr != 0 || fight->chars[0].chara_init <= 0)
        return 0;
    const DksFightChar *c = &fight->chars[0];
    memset(out, 0, sizeof *out);
    strcpy(out->game, "DS3");
    out->chr = 0;
    out->npc_param = c->npc_param;
    out->think_param = c->think_param;
    out->boss = 1;
    out->body = DKS_BODY_DS3; /* the look is the person's own DS3 armour, ported */
    out->chara_init = c->chara_init;
    snprintf(out->name, sizeof out->name, "%s", fight->name);
    return 1;
}

void dks_fight_place(const float boss[3], float fx, float fz, const float offset[3], float out[3])
{
    /* ahead = (fx, fz); right = ahead turned 90 degrees clockwise seen from above: (fz, -fx) in Elden Ring's x/z. */
    out[0] = boss[0] + offset[2] * fx + offset[0] * fz;
    out[1] = boss[1] + offset[1];
    out[2] = boss[2] + offset[2] * fz - offset[0] * fx;
}
