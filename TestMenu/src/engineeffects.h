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

/* The function that gives the number of the light that goes along with the player: mov dword [rcx],300 / mov rax,rcx / ret, and
   what stands behind it up to the next 16 bytes. */
#define DKS_LIGHT_CODE_SIZE 16

/* Its code for this effect number; the rest stays. Pure, for the tests. */
void dks_light_code(const uint8_t original[DKS_LIGHT_CODE_SIZE], uint32_t effect, uint8_t code[DKS_LIGHT_CODE_SIZE]);

/* Reads one line of the list ("player light<TAB>900000300"); the effect number, 0 = not that line. */
uint32_t dks_light_line(const char *line);

/* The function that looks up the look of wet bodies (WetAspectParam) by its number: 9 bytes that stay, 14 bytes that fill in
   an answer the function it calls overwrites, and that call. The 14 make room for "DS3's rows are so much higher". */
#define DKS_WET_CODE_SIZE 32
#define DKS_WET_ROOM 9
#define DKS_WET_CALL 23

/* Whether these bytes are that function's. Pure, for the tests. */
int dks_is_wet_function(const uint8_t code[DKS_WET_CODE_SIZE]);

/* Its code for looking up the rows of water, poison swamp, mud and frost (1-4) this much higher. Pure, for the tests. */
void dks_wet_code(const uint8_t original[DKS_WET_CODE_SIZE], uint8_t shift, uint8_t code[DKS_WET_CODE_SIZE]);

/* Reads one line of the list ("wet<TAB>30"); how much higher DS3's rows are, 0 = not that line. */
uint8_t dks_wet_line(const char *line);

/* The start of the function that clears the record of the item dropped last, before the scripts look at it: "if (valid) ...". */
#define DKS_DROP_CODE_SIZE 16

/* How many times that function lets a drop's record be before it clears it. */
#define DKS_DROP_LOOKS 7

/* Its code for letting the record be that often: the "valid" byte is 1 at first, and shifted left until it falls out.
   Pure, for the tests. */
void dks_drop_code(const uint8_t original[DKS_DROP_CODE_SIZE], uint8_t code[DKS_DROP_CODE_SIZE]);

/* What a fall does to the player: a share of all health by the height, times what the equipment load, one attribute and
   dexterity make of it; the four are rows of CalcCorrectGraph whose numbers stand in the code, one after the other. */
#define DKS_FALL_CODE_SIZE 224

/* The two heights it goes by, in metres: below the first a fall hurts nobody, and from the second an enemy loses all its
   health (a player dies from 20 m in both games). */
typedef struct { float harmless, full; } DksFallHeights;
#define DKS_ER_FALL_HEIGHTS {16.0f, 30.0f}
#define DKS_DS3_FALL_HEIGHTS {5.0f, 15.0f}

/* Whether these bytes are that function's. Pure, for the tests. */
int dks_is_fall_function(const uint8_t code[DKS_FALL_CODE_SIZE]);

/* Its code for DS3's four rows, the first of which this is; the attribute becomes endurance. Pure, for the tests. */
void dks_fall_code(const uint8_t original[DKS_FALL_CODE_SIZE], uint32_t first_row, uint8_t code[DKS_FALL_CODE_SIZE]);

/* Reads one line of the list ("falls<TAB>900210"); DS3's first row, 0 = not that line. */
uint32_t dks_falls_line(const char *line);

/* Starts the background thread that switches all of them with the DS3 run (Windows only). */
void dks_engineeffects_start(void);

#ifdef __cplusplus
}
#endif

#endif
