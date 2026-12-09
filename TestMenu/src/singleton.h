/* FromSoftware singletons by name ("CSFeMan", "WorldChrMan"...), found the way Dasaav's from-singleton crate
   (github.com/Dasaav-dsv/from-singleton, crates.io 3.0.0, src/find.rs; MIT OR Apache-2.0; CREDITS.md) finds them: the game registers each
   singleton with Dantelion2 reflection in code shaped like

       mov rax, [rip+static] / test rax, rax / jnz ... / lea rcx, [rip+reflection] / call get_name-ish
       ... mov edx, imm32 / lea rcx|r8|r9 ... / call

   so scanning .text for that shape gives every singleton's static pointer and its name, without a byte pattern per
   game version. FD4DerivedSingletons name themselves with a string (lea r9); FD4Singletons are named by calling the
   game's reflection name getter, which is only safe once the game has started (call after a character loads). */
#ifndef DKSIGN_SINGLETON_H
#define DKSIGN_SINGLETON_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* The address of the static pointer that holds the singleton named name, or 0 when none is found. The first call
   scans the game's code (a second or two); later calls look the name up. Logs the scan's result once. */
uintptr_t dks_singleton_static(const char *name);

/* The singleton instance itself (the static pointer read), or 0 while the game hasn't made it yet. */
uintptr_t dks_singleton(const char *name);

#ifdef __cplusplus
}
#endif

#endif
