/* The pure part of runrows.c (no Windows calls), so the host tests can run it on hand-made params. */
#include "runrows.h"

#include <stdio.h>
#include <string.h>

/* The params as Elden Ring ships and loads them: 0x0A the number of rows, 0x10 where the type's name is, 0x2D/0x2E the kind
   of file, and from 0x40 on 24 bytes a row: ID, where its values are, where its name is. The game's own look-up (2.7.2
   +0xd30120) reads the same bytes. */
#define ROW_COUNT 0x0A
#define TYPE_OFFSET 0x10
#define KIND 0x2D
#define ROWS 0x40
#define ROW_ENTRY 24

static uint64_t u64(const uint8_t *p)
{
    uint64_t v;
    memcpy(&v, p, sizeof v);
    return v;
}

int dks_run_row_line(const char *line, DksRunRow *out)
{
    return sscanf(line, "%39[A-Z0-9_]\t%d\t%d\t%39[^\t\r\n]", out->type, &out->row, &out->source, out->what) == 4;
}

int dks_param_is(const uint8_t *file, const char *type)
{
    int kind = file[KIND] & 0x7F;
    if ((kind != 4 && kind != 5) || !(file[KIND] & 0x80) || !(file[KIND + 1] & 2)) /* long rows, the type's name elsewhere */
        return 0;
    uint64_t at = u64(file + TYPE_OFFSET);
    return at && at < 0x10000000 && !strcmp((const char *)file + at, type);
}

int dks_param_row(const uint8_t *file, int32_t id, uint32_t *at, uint32_t *size)
{
    uint16_t count;
    memcpy(&count, file + ROW_COUNT, sizeof count);
    uint64_t found = 0, last = 0, smallest = 0;
    for (int i = 0; i < count; i++) {
        const uint8_t *entry = file + ROWS + (size_t)i * ROW_ENTRY;
        int32_t here;
        memcpy(&here, entry, sizeof here);
        uint64_t values = u64(entry + 8);
        if (here == id && !found)
            found = values;
        uint64_t gap = values > last ? values - last : last - values;
        if (i && gap && (!smallest || gap < smallest))
            smallest = gap;
        last = values;
    }
    if (!found || !smallest || found > UINT32_MAX || smallest > 0x4000)
        return 0;
    *at = (uint32_t)found;
    *size = (uint32_t)smallest;
    return 1;
}
