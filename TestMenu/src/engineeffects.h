/* DS3's own effects where the game plays one by a number in its code (see engineeffects.c). */
#ifndef DKSIGN_ENGINEEFFECTS_H
#define DKSIGN_ENGINEEFFECTS_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* The function that gives the number of the "souls fly to the player" effect, as long as the game's own. */
#define DKS_SOULS_CODE_SIZE 16

/* Writes that function's code for this effect number (and the next one, for a script's reward). Pure, for the tests. */
void dks_souls_code(uint32_t effect, uint8_t code[DKS_SOULS_CODE_SIZE]);

/* Reads one line of Mods\ER\darksign_engine_effects.tsv ("souls<TAB>900000050"); the effect number, 0 = not that line. */
uint32_t dks_souls_line(const char *line);

/* Starts the background thread that switches the effect with the DS3 run (Windows only). */
void dks_engineeffects_start(void);

#ifdef __cplusplus
}
#endif

#endif
