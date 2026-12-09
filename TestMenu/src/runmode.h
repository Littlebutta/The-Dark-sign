#pragma once
/* Run mode's new-game prompt (Devin 2026-12-09: "at the game start"). When a new character first loads in, the
   overlay asks whether to play a randomized run. The answer is written as a small JSON request for the launcher
   (DKSIGN_RUNMODE_REQUEST); the launcher makes the world (seconds, no rebuild) and starts the game again in it, same
   save. The game reads items and enemy placements at boot, so a restart is how a world gets in, and it keeps
   Seamless Co-op in sync: every player boots the same files (friends join with the host's co-op code).

   Launcher environment:
     DKSIGN_RUNMODE_REQUEST  where to write the request (unset: run mode off, no prompt)
     DKSIGN_RUNMODE_WORLD    co-op code of the world this launch loads ("" = the normal game)
     DKSIGN_RUNMODE_MARK=1   this launch follows an answer: mark the character answered, don't ask again

   A character counts as new while its level is at most a starting class's (9) and DKS_FLAG_RUNMODE_ASKED (saved) is
   off; the flag is set once the player answers, so each character is asked once. */
#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

/* Saved event flag (block 1039290xxx, 0-999 saved), set once this character has answered the prompt. */
#define DKS_FLAG_RUNMODE_ASKED 1039290130u
#define DKS_RUNMODE_MAX_NEW_LEVEL 9

typedef struct {
    int items, cross_items, enemies, bosses;
    unsigned long long seed; /* 0 = the launcher picks one */
} DksRunChoice;

/* Pure rules (tests/test_runmode.c). */
int dks_runmode_should_offer(int enabled, int mark, int level, int asked_flag);
/* action "new" (choice), "join" (code), "off". Returns the length written, or -1 if it didn't fit. */
int dks_runmode_format(char *buf, size_t size, const char *action, const DksRunChoice *choice, const char *code);

/* Game side (runmode.c's dks_runmode_tick): call about once a second from the render thread. Returns 1 the moment the
   prompt should open (once per load). */
int dks_runmode_tick(void);
int dks_runmode_enabled(void);
const char *dks_runmode_world(void); /* "" = normal game */
/* Marks the character answered (the flag). */
void dks_runmode_mark(void);
/* Writes the request and marks the character; 1 on success. */
int dks_runmode_request(const char *action, const DksRunChoice *choice, const char *code);
/* Ends the game process so the launcher can start it again in the new world. */
void dks_runmode_restart_now(void);

#ifdef __cplusplus
}
#endif
