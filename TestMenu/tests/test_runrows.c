#include "runrows.h"

#include <stdio.h>
#include <string.h>

static int failures;
#define CHECK(cond) do { if (!(cond)) { printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #cond); failures++; } } while (0)

/* A param of three rows (0, 6 and 900000000) of 12 bytes, laid out as Elden Ring's. */
static void make(uint8_t file[256], int rows)
{
    static const int32_t ids[] = {0, 6, 900000000};
    memset(file, 0, 256);
    file[0x0A] = (uint8_t)rows;
    file[0x10] = 0xC0; /* the type's name */
    file[0x2D] = 0x85;
    file[0x2E] = 7;
    for (int i = 0; i < rows; i++) {
        memcpy(file + 0x40 + 24 * i, &ids[i], 4);
        file[0x48 + 24 * i] = (uint8_t)(0x90 + 12 * i);
    }
    strcpy((char *)file + 0xC0, "LOCK_CAM_PARAM_ST");
}

int main(void)
{
    DksRunRow line;
    CHECK(dks_run_row_line("LOCK_CAM_PARAM_ST\t0\t900000000\tthe camera\r\n", &line));
    CHECK(!strcmp(line.type, "LOCK_CAM_PARAM_ST") && line.row == 0 && line.source == 900000000 && !strcmp(line.what, "the camera"));
    CHECK(!dks_run_row_line("souls\t900000050\n", &line));
    CHECK(!dks_run_row_line("", &line));

    uint8_t file[256];
    uint32_t at = 0, size = 0;
    make(file, 3);
    CHECK(dks_param_is(file, "LOCK_CAM_PARAM_ST"));
    CHECK(!dks_param_is(file, "LOCK_CAM_PARAM"));
    CHECK(dks_param_row(file, 0, &at, &size) && at == 0x90 && size == 12);
    CHECK(dks_param_row(file, 900000000, &at, &size) && at == 0xA8 && size == 12);
    CHECK(!dks_param_row(file, 5, &at, &size));
    /* One row: its length isn't known. Another kind of file: not read at all. */
    make(file, 1);
    CHECK(!dks_param_row(file, 0, &at, &size));
    file[0x2D] = 0x84;
    CHECK(dks_param_is(file, "LOCK_CAM_PARAM_ST"));
    file[0x2D] = 0x05;
    CHECK(!dks_param_is(file, "LOCK_CAM_PARAM_ST"));
    file[0x2D] = 0x83;
    CHECK(!dks_param_is(file, "LOCK_CAM_PARAM_ST"));
    if (!failures)
        printf("runrows: all checks passed\n");
    return failures != 0;
}
