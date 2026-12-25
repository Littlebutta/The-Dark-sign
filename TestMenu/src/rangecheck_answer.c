/* The parts of rangecheck.c without Windows calls, so the host tests can run them. */
#include "rangecheck.h"

#include <stdio.h>
#include <string.h>

int dks_name_pattern(const char *name, char out[DKS_NAME_PATTERN])
{
    size_t n = strlen(name);
    if (!n || (n + 2) * 3 > DKS_NAME_PATTERN)
        return 0;
    char *at = out + sprintf(out, "00");
    for (size_t i = 0; i <= n; i++) /* with the zero at its end */
        at += sprintf(at, " %02X", (unsigned char)name[i]);
    return 1;
}

uintptr_t dks_lea_target(uintptr_t instruction)
{
    int32_t distance;
    memcpy(&distance, (const void *)(instruction + 3), sizeof distance);
    return instruction + 7 + (intptr_t)distance;
}

int dks_range_left(uint32_t noted, int32_t slot, float mark)
{
    return mark >= DKS_PORTED_MARK && slot >= 0 && slot < 32 && ((noted >> slot) & 1);
}
