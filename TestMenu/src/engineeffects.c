/* What the game's own code does otherwise than DS3's, switched to DS3's way while the DS3 run flag is on. First, what it looks
   up by a number: switched to DS3's while the DS3 run flag is on
   (DKS_FLAG_DS3_RUN_ACTIVE) and back to Elden Ring's outside it. What DS3's numbers are stands in
   Mods\ER\darksign_engine_effects.tsv, which the porter writes; without a line there, or with other bytes at the place
   (another game version), that one stays Elden Ring's.

   Souls: a dead enemy's souls fly to the player who killed it as an effect the game plays by a number in its code: 50 in
   both games (51 where a script gives the souls; Elden Ring 2.7.2 +0x49bdb0, DS3 1.15.2 +0x87ed9d). Elden Ring's is golden,
   DS3's pale blue. No param names the number, so this swaps the one small function that gives it for one that gives DS3's,
   which the porter converted under numbers of its own (Porter Effects/ProgramEffects.cs).

   The player's light: both games play effect 300 on the player for as long as they can be seen, a light without a flame that
   goes along with them (+0x4a6e40, DS3 1.15.2 +0x8755c7). DS3's is dimmer and hangs in front of the chest. The number comes
   from a function of its own (+0x4a6df0, nothing else calls it), which gets to give DS3's, converted under a number of its own
   like the souls. It is asked for whenever the light starts, so a burning one changes with the next load.

   Wet bodies: water, a poison swamp and frost paint a character by a row of WetAspectParam (1 water, 2 swamp, 4 frost),
   which one small function looks up (+0xd59b70, called where the paint is set, +0x43c6d8, and by cutscenes). DS3's rows are in
   the same param, 30 higher (Porter Effects/WetLook.cs), and the function gets to add that.

   Items left on the ground: a script can ask what was dropped last and where (3[14], 3[15]), as Dark Souls 1's crow did, and
   Firelink's crow does again (Porter Maps/CrowTrades.cs). But the menu writes that record after the scripts have run, and
   the event manager clears it before they run again (+0x6002e0, called from +0x5e5e82), so no script ever sees a player's
   drop. The clearing starts with "is there one?": now that question also ages the record, and it is cleared at the eighth
   asking instead of the first. Nothing else reads it.

   Falls: in DS3 a drop of 5 m hurts already (player +0x634bc0, enemies +0x634b30), in Elden Ring only one of 16 m, where
   people jump (+0x68f060 asks "too low to hurt?" for both). Both kill a player from 20 m. An enemy loses
   (height / 15 m)^1.8 of its health in DS3, (height / 30 m)^1.8 in Elden Ring (+0x687fa0). The two heights are numbers in the
   program's data that nothing else reads. The player's share comes from the same four curves in both (+0x688030), rows 210-213
   of CalcCorrectGraph: DS3's are in the same param under numbers of their own (Porter FallCurves.cs). */
#include <windows.h>
#include <emmintrin.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "engineeffects.h"
#include "game.h"

/* xor eax,eax / test dl,dl / setne al / add eax,32h / mov [rcx],eax / mov rax,rcx / ret: once in the exe (2026-12-24). */
#define PAT_SOULS "33 C0 84 D2 0F 95 C0 83 C0 32 89 01 48 8B C1 C3"

/* mov dword [rcx],300 / mov rax,rcx / ret: once in the exe (2026-12-26). */
#define PAT_LIGHT "C7 01 2C 01 00 00 48 8B C1 C3"

/* mov rbx,rcx / mov edx,[rdx+4] / lea rcx,[rsp+20h] / call <the wet row> / nop / cmp qword [rsp+28h],0 / je: where the
   paint is set. The two places in the exe with the first four of these call the same function (2026-12-24). */
#define PAT_WET_CALL "48 8B D9 8B 52 04 48 8D 4C 24 20 E8 ?? ?? ?? ?? 90 48 83 7C 24 28 00 0F 84"
#define WET_CALL_OFFSET 11

/* push rbx / sub rsp,20h / cmp byte [rcx+3Ch],0 / mov rbx,rcx / je <ret> / xorps xmm0,xmm0: once in the exe (2026-12-25). */
#define PAT_DROP "40 53 48 83 EC 20 80 79 3C 00 48 8B D9 74 ?? 0F 57 C0"

/* The start of the function that gives a player's share of health lost in a fall, up to its first row: once in the exe, as the
   next two (2026-12-25). */
#define PAT_FALL_PLAYER "48 8B C4 48 89 58 08 48 89 70 10 57 48 83 EC 70 0F 29 70 E8 48 8B DA 0F 29 78 D8 BA D2 00 00 00"

/* movss xmm1,[16.0] / comiss xmm1,xmm0 / seta al / ret: "too low to hurt?" */
#define PAT_FALL_HARMLESS "F3 0F 10 0D ?? ?? ?? ?? 0F 2F C8 0F 97 C0 C3"
#define FALL_HARMLESS_OFFSET 4

/* The start of the function that gives an enemy's share, up to divss xmm6,[30.0]. */
#define PAT_FALL_ENEMY "40 53 48 83 EC 40 0F 29 74 24 30 48 8B DA 0F 28 F0 0F 29 7C 24 20 F3 0F 5E 35 ?? ?? ?? ??"
#define FALL_ENEMY_OFFSET 26

#define LINE 16
_Static_assert(LINE == DKS_DROP_CODE_SIZE, "the drop record's change is one line");

static uint32_t g_souls, g_light;
static uint8_t g_wet;
static uint32_t g_falls;
static float *g_harmless, *g_full; /* the two heights of falls */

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
        if (!g_light)
            g_light = dks_light_line(line);
        if (!g_wet)
            g_wet = dks_wet_line(line);
        if (!g_falls)
            g_falls = dks_falls_line(line);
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

static uintptr_t find_light(void)
{
    uintptr_t at = g_light ? dks_find_in_game(PAT_LIGHT) : 0;
    if (at && at % LINE == 0)
        return at;
    dks_log("player light: %s; Elden Ring's is kept", g_light ? "the function wasn't found (another game version?)" : "not in darksign_engine_effects.tsv");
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

/* What the last four bytes of an instruction point at, counted from its end. */
static uintptr_t points_at(uintptr_t distance_at)
{
    int32_t distance;
    memcpy(&distance, (const void *)distance_at, sizeof distance);
    return distance_at + sizeof distance + (intptr_t)distance;
}

static uintptr_t find_wet(void)
{
    uintptr_t site = g_wet ? dks_find_in_game(PAT_WET_CALL) : 0;
    uintptr_t at = site ? points_at(site + WET_CALL_OFFSET + 1) : 0;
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

static uintptr_t find_falls(void)
{
    static const DksFallHeights er = DKS_ER_FALL_HEIGHTS;
    if (!g_falls) {
        dks_log("falls: not in darksign_engine_effects.tsv; Elden Ring's are kept");
        return 0;
    }
    uintptr_t player = dks_find_in_game(PAT_FALL_PLAYER), harmless = dks_find_in_game(PAT_FALL_HARMLESS), enemy = dks_find_in_game(PAT_FALL_ENEMY);
    if (player && harmless && enemy && player % LINE == 0 && dks_is_fall_function((const uint8_t *)player)) {
        g_harmless = (float *)points_at(harmless + FALL_HARMLESS_OFFSET);
        g_full = (float *)points_at(enemy + FALL_ENEMY_OFFSET);
        if ((uintptr_t)g_harmless % sizeof(float) == 0 && (uintptr_t)g_full % sizeof(float) == 0 && *g_harmless == er.harmless && *g_full == er.full)
            return player;
    }
    dks_log("falls: the functions weren't found (another game version?); Elden Ring's are kept");
    return 0;
}

static int write_height(float *at, float metres)
{
    DWORD old = 0, ignored;
    if (!VirtualProtect(at, sizeof *at, PAGE_READWRITE, &old)) {
        dks_log("falls: VirtualProtect failed (%lu); left as they are", GetLastError());
        return 0;
    }
    *(volatile float *)at = metres;
    VirtualProtect(at, sizeof *at, old, &ignored);
    return 1;
}

/* Each changed number lies within one 16-byte line, and each on its own is a fall the game can work out. */
static int write_falls(uintptr_t at, const uint8_t code[DKS_FALL_CODE_SIZE])
{
    static const DksFallHeights er = DKS_ER_FALL_HEIGHTS, ds3 = DKS_DS3_FALL_HEIGHTS;
    const DksFallHeights *heights = dks_is_fall_function(code) ? &er : &ds3;
    for (int line = 0; line < DKS_FALL_CODE_SIZE; line += LINE)
        if (memcmp((const void *)(at + line), code + line, LINE) != 0 && !write_line(at + line, code + line))
            return 0;
    return write_height(g_harmless, heights->harmless) && write_height(g_full, heights->full);
}

/* One thing that is switched: where it is (0 = not found, or it couldn't be written), its bytes in both games, and what writes
   them. */
struct part {
    const char *name;
    int (*write)(uintptr_t at, const uint8_t *code);
    uintptr_t at;
    uint8_t er[DKS_FALL_CODE_SIZE], ds3[DKS_FALL_CODE_SIZE]; /* the longest */
};

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    static struct part souls = {.name = "souls", .write = write_line}, light = {.name = "player light", .write = write_line}, wet = {.name = "wet bodies", .write = write_wet},
                       drop = {.name = "items on the ground", .write = write_line}, falls = {.name = "falls", .write = write_falls};
    struct part *parts[] = {&souls, &light, &wet, &drop, &falls};
    enum { PARTS = sizeof parts / sizeof *parts };
    read_list();
    uintptr_t base = (uintptr_t)GetModuleHandleW(NULL);
    if ((souls.at = find_souls()) != 0) {
        memcpy(souls.er, (const void *)souls.at, DKS_SOULS_CODE_SIZE);
        dks_souls_code(g_souls, souls.ds3);
        dks_log("souls effect: eldenring.exe+%llx, DS3's is %u", (unsigned long long)(souls.at - base), g_souls);
    }
    if ((light.at = find_light()) != 0) {
        memcpy(light.er, (const void *)light.at, DKS_LIGHT_CODE_SIZE);
        dks_light_code(light.er, g_light, light.ds3);
        dks_log("player light: eldenring.exe+%llx, DS3's is %u", (unsigned long long)(light.at - base), g_light);
    }
    if ((wet.at = find_wet()) != 0) {
        memcpy(wet.er, (const void *)wet.at, DKS_WET_CODE_SIZE);
        dks_wet_code(wet.er, g_wet, wet.ds3);
        dks_log("wet look: eldenring.exe+%llx, DS3's rows are %u higher", (unsigned long long)(wet.at - base), g_wet);
    }
    if ((drop.at = find_drop()) != 0) {
        memcpy(drop.er, (const void *)drop.at, DKS_DROP_CODE_SIZE);
        dks_drop_code(drop.er, drop.ds3);
        dks_log("items left on the ground: eldenring.exe+%llx, scripts get to see them", (unsigned long long)(drop.at - base));
    }
    if ((falls.at = find_falls()) != 0) {
        memcpy(falls.er, (const void *)falls.at, DKS_FALL_CODE_SIZE);
        dks_fall_code(falls.er, g_falls, falls.ds3);
        dks_log("falls: eldenring.exe+%llx, heights at +%llx and +%llx, DS3's curves are rows %u-%u", (unsigned long long)(falls.at - base),
                (unsigned long long)((uintptr_t)g_harmless - base), (unsigned long long)((uintptr_t)g_full - base), g_falls, g_falls + 3);
    }
    int found = 0;
    for (int i = 0; i < PARTS; i++)
        found |= parts[i]->at != 0;
    for (int applied = 0; found; Sleep(1000)) {
        int in_ds3 = dks_get_event_flag(DKS_FLAG_DS3_RUN_ACTIVE);
        if (in_ds3 < 0 || (in_ds3 != 0) == applied) /* no character loaded, or right already */
            continue;
        applied = in_ds3 != 0;
        char names[96] = "";
        found = 0;
        for (int i = 0; i < PARTS; i++) {
            struct part *part = parts[i];
            if (part->at && !part->write(part->at, applied ? part->ds3 : part->er))
                part->at = 0;
            if (part->at)
                snprintf(names + strlen(names), sizeof names - strlen(names), "%s%s", found++ ? ", " : "", part->name);
        }
        dks_log("engine effects: %s as in %s", names, applied ? "DS3 (a DS3 run)" : "Elden Ring");
    }
    return 0;
}

void dks_engineeffects_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
