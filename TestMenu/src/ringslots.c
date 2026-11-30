/* DS3 ring slots (Devin, 2026-11-30): DS3 wears four rings, Elden Ring up to four talismans (the ported rings are
   talismans, porter RingPort.cs). While the DS3 run flag (DKS_FLAG_DS3_RUN_ACTIVE, saved) is on, all four talisman
   slots are open; back in Elden Ring the character has their own count again.

   The count is PlayerGameData's extra talisman slot byte (0-3, one per Talisman Pouch), at +0xC6: the save's
   additional_talisman_slot_count at 0xBE (ClayAmore's ER-Save-Editor layout) plus the 8 bytes memory has ahead of the
   save's copy, as vigor (memory +0x3C, save 0x34) and level (+0x68, 0x60). Before anything is written the
   neighbouring fields must read as that layout says (name at +0x9C ending at +0xBC, gender 0/1 at +0xBE, the count
   0-3); otherwise the feature stays off for the session and says so in the log.

   The character's own count is remembered in DKSIGN_MOD_DIR\darksign_talisman_slots.txt ("name<TAB>count") before
   the slots open, so it comes back whether the run ends by leaving, by loading another save, or by quitting the game
   in a DS3 world (the save then holds four; the next load outside a run gives the count back). */
#include "ringslots.h"

#include "game.h"

#include <windows.h>

#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define NAME_OFFSET 0x9C   /* PlayerGameData -> character name, 16 UTF-16 characters */
#define NAME_END 0xBC      /* the name's terminator */
#define GENDER_OFFSET 0xBE /* 0 or 1 */
#define EXTRA_SLOTS 0xC6   /* extra talisman slots, 0-3 */
#define MAX_KEPT 64

static int read_bytes(uintptr_t addr, void *out, size_t n)
{
    SIZE_T got = 0;
    return addr && ReadProcessMemory(GetCurrentProcess(), (LPCVOID)addr, out, n, &got) && got == n;
}

static int write_byte(uintptr_t addr, uint8_t value)
{
    SIZE_T put = 0;
    return addr && WriteProcessMemory(GetCurrentProcess(), (LPVOID)addr, &value, 1, &put) && put == 1;
}

/* The character's name (UTF-8) if PlayerGameData reads as the layout above, with the extra slot count; 0 if not. */
static int read_character(uintptr_t pgd, char *name, size_t cap, int *slots)
{
    uint8_t raw[EXTRA_SLOTS + 1 - NAME_OFFSET];
    if (!read_bytes(pgd + NAME_OFFSET, raw, sizeof raw))
        return 0;
    wchar_t wide[17];
    memcpy(wide, raw, 32);
    wide[16] = 0;
    uint16_t end, gender = raw[GENDER_OFFSET - NAME_OFFSET];
    memcpy(&end, raw + (NAME_END - NAME_OFFSET), 2);
    int len = (int)wcslen(wide);
    if (len == 0 || end != 0 || gender > 1)
        return 0;
    for (int i = 0; i < len; i++)
        if (wide[i] < 0x20)
            return 0;
    *slots = raw[EXTRA_SLOTS - NAME_OFFSET];
    if (*slots > DKS_EXTRA_SLOTS_MAX)
        return 0;
    if (!WideCharToMultiByte(CP_UTF8, 0, wide, -1, name, (int)cap, NULL, NULL))
        return 0;
    for (char *c = name; *c; c++)
        if (*c == '\t')
            *c = ' ';
    return 1;
}

static wchar_t g_path[MAX_PATH];
static char g_names[MAX_KEPT][64];
static int g_counts[MAX_KEPT];
static int g_kept;

static void load_kept(void)
{
    g_kept = 0;
    FILE *f = _wfopen(g_path, L"rb");
    if (!f)
        return;
    char line[160];
    while (g_kept < MAX_KEPT && fgets(line, sizeof line, f)) {
        char *tab = strrchr(line, '\t');
        if (!tab || tab[1] < '0' || tab[1] > '3')
            continue;
        *tab = 0;
        snprintf(g_names[g_kept], sizeof g_names[0], "%s", line);
        g_counts[g_kept++] = tab[1] - '0';
    }
    fclose(f);
}

static int save_kept(void)
{
    FILE *f = _wfopen(g_path, L"wb");
    if (!f)
        return 0;
    for (int i = 0; i < g_kept; i++)
        fprintf(f, "%s\t%d\n", g_names[i], g_counts[i]);
    return fclose(f) == 0;
}

static int find_kept(const char *name)
{
    for (int i = 0; i < g_kept; i++)
        if (!strcmp(g_names[i], name))
            return i;
    return -1;
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_MOD_DIR", g_path, MAX_PATH);
    if (!n || n + 40 >= MAX_PATH) {
        dks_log("ring slots: DKSIGN_MOD_DIR not set; DS3 ring slots off");
        return 0;
    }
    wcscat(g_path, L"\\darksign_talisman_slots.txt");
    load_kept();
    for (;;) {
        while (!dks_player_game_data() || dks_get_runes() < 0)
            Sleep(2000);
        Sleep(3000); /* let the load finish: the save's flags and count arrive */
        uintptr_t pgd = dks_player_game_data();
        char name[64];
        int slots;
        if (!read_character(pgd, name, sizeof name, &slots)) {
            uint8_t seen[0x40] = {0};
            read_bytes(pgd + 0x90, seen, sizeof seen);
            dks_log("ring slots: PlayerGameData doesn't read as expected (name starts %02X %02X, gender %02X, slots %02X); "
                    "DS3 ring slots off for this session", seen[NAME_OFFSET - 0x90], seen[NAME_OFFSET + 1 - 0x90], seen[GENDER_OFFSET - 0x90], seen[EXTRA_SLOTS - 0x90]);
            return 0;
        }
        dks_log("ring slots: character loaded, %d talisman slot(s)%s", slots + 1,
                find_kept(name) >= 0 ? ", own count remembered from a DS3 run" : "");
        while (dks_player_game_data() == pgd && dks_get_runes() >= 0) {
            int in_ds3 = dks_get_event_flag(DKS_FLAG_DS3_RUN_ACTIVE);
            if (in_ds3 >= 0 && read_character(pgd, name, sizeof name, &slots)) {
                int k = find_kept(name);
                DksRingSlotsStep step = dks_ring_slots_step(in_ds3, slots, k >= 0 ? g_counts[k] : -1);
                if (step.record >= 0) {
                    int added = k < 0;
                    if (added && g_kept == MAX_KEPT) {
                        /* The oldest entry goes (64 characters each left mid-run is far past real use). */
                        g_kept--;
                        memmove(g_names, g_names + 1, sizeof g_names[0] * g_kept);
                        memmove(g_counts, g_counts + 1, sizeof g_counts[0] * g_kept);
                    }
                    if (added)
                        k = g_kept++;
                    snprintf(g_names[k], sizeof g_names[0], "%s", name);
                    g_counts[k] = step.record;
                    /* Remembered on disk first: no slot opens unless the way back is written down. */
                    if (!save_kept()) {
                        dks_log("ring slots: can't write darksign_talisman_slots.txt; slots left as they are");
                        if (added)
                            g_kept--;
                        step.set_to = -1;
                    }
                }
                if (step.set_to >= 0 && write_byte(pgd + EXTRA_SLOTS, (uint8_t)step.set_to))
                    dks_log("ring slots: %s: %d -> %d talisman slots", in_ds3 ? "DS3 run" : "back in Elden Ring", slots + 1, step.set_to + 1);
                if (step.record == DKS_RECORD_DROP && k >= 0) {
                    memmove(g_names + k, g_names + k + 1, sizeof g_names[0] * (g_kept - k - 1));
                    memmove(g_counts + k, g_counts + k + 1, sizeof g_counts[0] * (g_kept - k - 1));
                    g_kept--;
                    save_kept();
                }
            }
            Sleep(1000);
        }
    }
}

void dks_ringslots_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
