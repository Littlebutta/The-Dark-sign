/* DS3 ring slots: all four talisman slots open while the player is in a DS3 run, the character's own count back in
   Elden Ring (see ringslots.c). */
#ifndef DKSIGN_RINGSLOTS_H
#define DKSIGN_RINGSLOTS_H

#ifdef __cplusplus
extern "C" {
#endif

/* Elden Ring's most talisman pouches: the extra slot count goes 0-3 (1-4 slots). DS3 has four ring slots. */
#define DKS_EXTRA_SLOTS_MAX 3

/* What one look at the character does. set_to: the extra slot count to write, or -1 to leave it. record: the
   character's own count to remember (0-3), DKS_RECORD_KEEP to leave the remembered count as it is, or
   DKS_RECORD_DROP to forget it (it has been given back). */
#define DKS_RECORD_KEEP (-2)
#define DKS_RECORD_DROP (-1)
typedef struct {
    int set_to;
    int record;
} DksRingSlotsStep;

/* in_ds3: the DS3 run flag is on. current: the extra slot count the game holds now. recorded: the count remembered
   for this character, or -1 if none (it isn't in a DS3 run, or had all four slots already). Pure, for the tests. */
DksRingSlotsStep dks_ring_slots_step(int in_ds3, int current, int recorded);

/* Starts the background thread that keeps the slots right (Windows only). */
void dks_ringslots_start(void);

#ifdef __cplusplus
}
#endif

#endif
