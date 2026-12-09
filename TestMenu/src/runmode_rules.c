/* Run mode's pure rules (see runmode.h); no game calls, so the host tests build it alone. */
#include <stdio.h>
#include <string.h>

#include "runmode.h"

int dks_runmode_should_offer(int enabled, int mark, int level, int asked_flag)
{
    /* asked_flag -1: the flag manager isn't there yet (title screen); level <= 0: no character loaded. */
    return enabled && !mark && asked_flag == 0 && level >= 1 && level <= DKS_RUNMODE_MAX_NEW_LEVEL;
}

static int safe_code(const char *code)
{
    for (const char *c = code; *c; c++)
        if (!((*c >= '0' && *c <= '9') || (*c >= 'A' && *c <= 'Z') || (*c >= 'a' && *c <= 'z') || *c == '-' || *c == ' '))
            return 0;
    return 1;
}

int dks_runmode_format(char *buf, size_t size, const char *action, const DksRunChoice *choice, const char *code)
{
    int n;
    if (strcmp(action, "new") == 0 && choice)
        n = snprintf(buf, size,
                     "{\"Action\":\"new\",\"Seed\":%llu,\"Items\":%s,\"CrossGameItems\":%s,\"Enemies\":%s,\"Bosses\":%s}\n",
                     choice->seed, choice->items ? "true" : "false", choice->cross_items ? "true" : "false",
                     choice->enemies ? "true" : "false", choice->bosses ? "true" : "false");
    else if (strcmp(action, "join") == 0 && code && safe_code(code))
        n = snprintf(buf, size, "{\"Action\":\"join\",\"Code\":\"%s\"}\n", code);
    else if (strcmp(action, "off") == 0)
        n = snprintf(buf, size, "{\"Action\":\"off\"}\n");
    else
        return -1;
    return n < 0 || (size_t)n >= size ? -1 : n;
}
