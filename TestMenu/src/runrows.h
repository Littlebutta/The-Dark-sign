/* DS3's values in the rows of Elden Ring's params that the program picks by a number in its code (see runrows.c). */
#ifndef DKSIGN_RUNROWS_H
#define DKSIGN_RUNROWS_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* One line of Mods\ER\darksign_run_rows.tsv: "LOCK_CAM_PARAM_ST<TAB>0<TAB>900000000<TAB>camera": in the param of this type,
   row 0 holds row 900000000's values while a DS3 run is on. */
typedef struct {
    char type[40], what[40];
    int32_t row, source;
} DksRunRow;

/* Reads a line; 0 = not one. Pure, for the tests. */
int dks_run_row_line(const char *line, DksRunRow *out);

/* Whether a param in memory (the file as the game loaded it) is laid out as Elden Ring's are and has this type. Pure. */
int dks_param_is(const uint8_t *file, const char *type);

/* Where that param's row with this ID has its values, from the param's start, and how long a row is (the smallest distance
   between two rows). 0 = no such row, or a param of one row, whose length can't be told. Pure. */
int dks_param_row(const uint8_t *file, int32_t id, uint32_t *at, uint32_t *size);

/* Starts the background thread that switches the rows with the DS3 run (Windows only). */
void dks_runrows_start(void);

#ifdef __cplusplus
}
#endif

#endif
