/* A dead enemy's souls fly to the player who killed it as an effect the game plays by a number in its code: 50 in both
   games (51 where a script gives the souls; Elden Ring 2.7.2 +0x49bdb0, DS3 1.15.2 +0x87ed9d). Elden Ring's is golden,
   DS3's pale blue. No param names the number, so while the DS3 run flag is on (DKS_FLAG_DS3_RUN_ACTIVE) this swaps the
   one small function that gives it for one that gives DS3's, which the porter converted under numbers of its own
   (Mods\ER\darksign_engine_effects.tsv, Porter Effects/ProgramEffects.cs). Back in Elden Ring's own worlds the
   original bytes go back. Without the list, or with other bytes at that place, nothing is written. */
#include <windows.h>
#include <emmintrin.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "engineeffects.h"
#include "game.h"

/* xor eax,eax / test dl,dl / setne al / add eax,32h / mov [rcx],eax / mov rax,rcx / ret: once in the exe (2026-12-24). */
#define PAT_SOULS "33 C0 84 D2 0F 95 C0 83 C0 32 89 01 48 8B C1 C3"

static uint32_t read_list(void)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_MOD_DIR", path, MAX_PATH);
    if (!n || n + 40 >= MAX_PATH)
        return 0;
    wcscat(path, L"\\darksign_engine_effects.tsv");
    FILE *f = _wfopen(path, L"r");
    if (!f)
        return 0;
    char line[128];
    uint32_t effect = 0;
    while (!effect && fgets(line, sizeof line, f))
        effect = dks_souls_line(line);
    fclose(f);
    return effect;
}

/* The whole function in one 16-byte store: the game may call it at any moment. */
static int write_function(uintptr_t at, const uint8_t code[DKS_SOULS_CODE_SIZE])
{
    DWORD old = 0, ignored;
    if (!VirtualProtect((void *)at, DKS_SOULS_CODE_SIZE, PAGE_EXECUTE_READWRITE, &old))
        return 0;
    _mm_store_si128((__m128i *)at, _mm_loadu_si128((const __m128i *)code));
    VirtualProtect((void *)at, DKS_SOULS_CODE_SIZE, old, &ignored);
    FlushInstructionCache(GetCurrentProcess(), (void *)at, DKS_SOULS_CODE_SIZE);
    return 1;
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    uint32_t effect = read_list();
    if (!effect) {
        dks_log("souls effect: no darksign_engine_effects.tsv; Elden Ring's is kept");
        return 0;
    }
    uintptr_t site = dks_find_in_game(PAT_SOULS);
    if (!site || site % DKS_SOULS_CODE_SIZE) {
        dks_log("souls effect: the function wasn't found (another game version?); Elden Ring's is kept");
        return 0;
    }
    uint8_t original[DKS_SOULS_CODE_SIZE], ds3[DKS_SOULS_CODE_SIZE];
    memcpy(original, (const void *)site, sizeof original);
    dks_souls_code(effect, ds3);
    dks_log("souls effect: eldenring.exe+%llx, DS3's is %u", (unsigned long long)(site - (uintptr_t)GetModuleHandleW(NULL)), effect);
    for (int applied = 0;; Sleep(1000)) {
        int in_ds3 = dks_get_event_flag(DKS_FLAG_DS3_RUN_ACTIVE);
        if (in_ds3 < 0 || (in_ds3 != 0) == applied) /* no character loaded, or right already */
            continue;
        if (!write_function(site, in_ds3 ? ds3 : original)) {
            dks_log("souls effect: VirtualProtect failed (%lu); left as it is", GetLastError());
            return 0;
        }
        applied = in_ds3 != 0;
        dks_log("souls effect: %s", applied ? "DS3's (in a DS3 run)" : "Elden Ring's");
    }
}

void dks_engineeffects_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
