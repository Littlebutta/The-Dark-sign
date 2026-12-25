/* What the game's own code does otherwise than DS3's, switched to DS3's way while the DS3 run flag is on. First, what it looks
   up by a number: switched to DS3's while the DS3 run flag is on
   (DKS_FLAG_DS3_RUN_ACTIVE) and back to Elden Ring's outside it. What DS3's numbers are stands in
   Mods\ER\darksign_engine_effects.tsv, which the porter writes; without a line there, or with other bytes at the place
   (another game version), that one stays Elden Ring's.

   Souls: a dead enemy's souls fly to the player who killed it as an effect the game plays by a number in its code: 50 in
   both games (51 where a script gives the souls; Elden Ring 2.7.2 +0x49bdb0, DS3 1.15.2 +0x87ed9d). Elden Ring's is golden,
   DS3's pale blue. No param names the number, so this swaps the one small function that gives it for one that gives DS3's,
   which the porter converted under numbers of its own (Porter Effects/ProgramEffects.cs).

   Wet bodies: water, a poison swamp and frost paint a character by a row of WetAspectParam (1 water, 2 swamp, 4 frost),
   which one small function looks up (+0xd59b70, called where the paint is set, +0x43c6d8, and by cutscenes). DS3's rows are in
   the same param, 30 higher (Porter Effects/WetLook.cs), and the function gets to add that.

   Items left on the ground: a script can ask what was dropped last and where (3[14], 3[15]), as Dark Souls 1's crow did, and
   Firelink's crow does again (Porter Maps/CrowTrades.cs). But the menu writes that record after the scripts have run, and
   the event manager clears it before they run again (+0x6002e0, called from +0x5e5e82), so no script ever sees a player's
   drop. The clearing starts with "is there one?": now that question also ages the record, and it is cleared at the eighth
   asking instead of the first. Nothing else reads it. */
#include <windows.h>
#include <emmintrin.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "engineeffects.h"
#include "game.h"

/* xor eax,eax / test dl,dl / setne al / add eax,32h / mov [rcx],eax / mov rax,rcx / ret: once in the exe (2026-12-24). */
#define PAT_SOULS "33 C0 84 D2 0F 95 C0 83 C0 32 89 01 48 8B C1 C3"

/* mov rbx,rcx / mov edx,[rdx+4] / lea rcx,[rsp+20h] / call <the wet row> / nop / cmp qword [rsp+28h],0 / je: where the
   paint is set. The two places in the exe with the first four of these call the same function (2026-12-24). */
#define PAT_WET_CALL "48 8B D9 8B 52 04 48 8D 4C 24 20 E8 ?? ?? ?? ?? 90 48 83 7C 24 28 00 0F 84"
#define WET_CALL_OFFSET 11

/* push rbx / sub rsp,20h / cmp byte [rcx+3Ch],0 / mov rbx,rcx / je <ret> / xorps xmm0,xmm0: once in the exe (2026-12-25). */
#define PAT_DROP "40 53 48 83 EC 20 80 79 3C 00 48 8B D9 74 ?? 0F 57 C0"

#define LINE 16
_Static_assert(LINE == DKS_DROP_CODE_SIZE, "the drop record's change is one line");

static uint32_t g_souls;
static uint8_t g_wet;

static void read_list(void)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_MOD_DIR", path, MAX_PATH);
    if (!n || n + 40 >= MAX_PATH)
        return;
    wcscat(path, L"\\darksign_engine_effects.tsv");
    FILE *f = _wfopen(path, L"r");
    if (!f)
        return;
    char line[128];
    while (fgets(line, sizeof line, f)) {
        if (!g_souls)
            g_souls = dks_souls_line(line);
        if (!g_wet)
            g_wet = dks_wet_line(line);
    }
    fclose(f);
}

/* 16 bytes in one store: the game may run them at any moment. */
static int write_line(uintptr_t at, const uint8_t code[LINE])
{
    DWORD old = 0, ignored;
    if (!VirtualProtect((void *)at, LINE, PAGE_EXECUTE_READWRITE, &old)) {
        dks_log("engine effects: VirtualProtect failed (%lu); left as it is", GetLastError());
        return 0;
    }
    _mm_store_si128((__m128i *)at, _mm_loadu_si128((const __m128i *)code));
    VirtualProtect((void *)at, LINE, old, &ignored);
    FlushInstructionCache(GetCurrentProcess(), (void *)at, LINE);
    return 1;
}

static uintptr_t find_souls(void)
{
    uintptr_t at = g_souls ? dks_find_in_game(PAT_SOULS) : 0;
    if (at && at % LINE == 0)
        return at;
    dks_log("souls effect: %s; Elden Ring's is kept", g_souls ? "the function wasn't found (another game version?)" : "not in darksign_engine_effects.tsv");
    return 0;
}

static uintptr_t find_drop(void)
{
    uintptr_t at = dks_find_in_game(PAT_DROP);
    if (at && at % LINE == 0)
        return at;
    dks_log("items left on the ground: the function wasn't found (another game version?); Firelink's crow won't trade");
    return 0;
}

static uintptr_t called_from(uintptr_t call)
{
    int32_t distance;
    memcpy(&distance, (const void *)(call + 1), sizeof distance);
    return call + 5 + (intptr_t)distance;
}

static uintptr_t find_wet(void)
{
    uintptr_t site = g_wet ? dks_find_in_game(PAT_WET_CALL) : 0;
    uintptr_t at = site ? called_from(site + WET_CALL_OFFSET) : 0;
    if (at && at % LINE == 0 && dks_is_wet_function((const uint8_t *)at))
        return at;
    dks_log("wet look: %s; Elden Ring's is kept", g_wet ? "the function wasn't found (another game version?)" : "not in darksign_engine_effects.tsv");
    return 0;
}

/* The changed bytes lie across two 16-byte lines. First the function skips them (which changes nothing it gives back), then
   the second line is written, then the first: whoever runs it meets one whole version or the other. */
static int write_wet(uintptr_t at, const uint8_t code[DKS_WET_CODE_SIZE])
{
    uint8_t skip[LINE];
    memcpy(skip, (const void *)at, sizeof skip);
    skip[DKS_WET_ROOM] = 0xEB; /* jmp to the call */
    skip[DKS_WET_ROOM + 1] = DKS_WET_CALL - DKS_WET_ROOM - 2;
    if (!write_line(at, skip))
        return 0;
    Sleep(100);
    if (!write_line(at + LINE, code + LINE))
        return 0;
    Sleep(100);
    return write_line(at, code);
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    read_list();
    uintptr_t base = (uintptr_t)GetModuleHandleW(NULL), souls = find_souls(), wet = find_wet(), drop = find_drop();
    uint8_t er_drop[DKS_DROP_CODE_SIZE], ds3_drop[DKS_DROP_CODE_SIZE];
    uint8_t er_souls[DKS_SOULS_CODE_SIZE], ds3_souls[DKS_SOULS_CODE_SIZE], er_wet[DKS_WET_CODE_SIZE], ds3_wet[DKS_WET_CODE_SIZE];
    if (souls) {
        memcpy(er_souls, (const void *)souls, sizeof er_souls);
        dks_souls_code(g_souls, ds3_souls);
        dks_log("souls effect: eldenring.exe+%llx, DS3's is %u", (unsigned long long)(souls - base), g_souls);
    }
    if (wet) {
        memcpy(er_wet, (const void *)wet, sizeof er_wet);
        dks_wet_code(er_wet, g_wet, ds3_wet);
        dks_log("wet look: eldenring.exe+%llx, DS3's rows are %u higher", (unsigned long long)(wet - base), g_wet);
    }
    if (drop) {
        memcpy(er_drop, (const void *)drop, sizeof er_drop);
        dks_drop_code(er_drop, ds3_drop);
        dks_log("items left on the ground: eldenring.exe+%llx, scripts get to see them", (unsigned long long)(drop - base));
    }
    for (int applied = 0; souls || wet || drop; Sleep(1000)) {
        int in_ds3 = dks_get_event_flag(DKS_FLAG_DS3_RUN_ACTIVE);
        if (in_ds3 < 0 || (in_ds3 != 0) == applied) /* no character loaded, or right already */
            continue;
        applied = in_ds3 != 0;
        if (souls && !write_line(souls, applied ? ds3_souls : er_souls))
            souls = 0;
        if (wet && !write_wet(wet, applied ? ds3_wet : er_wet))
            wet = 0;
        if (drop && !write_line(drop, applied ? ds3_drop : er_drop))
            drop = 0;
        dks_log("engine effects:%s%s%s as in %s", souls ? " souls" : "", wet ? " wet bodies" : "", drop ? " items on the ground" : "", applied ? "DS3 (a DS3 run)" : "Elden Ring");
    }
    return 0;
}

void dks_engineeffects_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
