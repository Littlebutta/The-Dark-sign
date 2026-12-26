/* Rows of Elden Ring's params that its program picks by a number in its code, so nothing ported can name others: the camera
   that follows the player (LockCamParam 0), how far a blow pushes the player (KnockBackParam 1), what the prompts at a bonfire,
   at lost souls and at a summon sign say (ActionButtonParam), what stands over the picture when a bonfire is lit
   (FeTextEffectParam 11) and what the player's levels give (CalcCorrectGraph 100, 101 and 104). DS3 has other values in them.
   And what the ported weapons gain by upgrades and attributes, some thousand rows: DS3's enemies are made for DS3's numbers.
   While the DS3 run flag is on (DKS_FLAG_DS3_RUN_ACTIVE) they hold DS3's, outside it Elden Ring's again.

   The porter puts DS3's values into the same params under numbers of their own and lists both numbers in
   Mods\ER\darksign_run_rows.tsv (Porter Maps/RunRows.cs). Here the bytes of one row are laid over the other's, in the params
   the game keeps in memory. It looks rows up each time it needs them, or keeps where they are, so the change shows at once.

   The params: the singleton SoloParamRepository has 72 bytes for each table: at +0x80 how many files it holds, at +0x88 the
   first; there +0x80 leads to its data, and +0x80 of that to the file (2.7.2: +0xd500f0 and +0xd30175). */
#include "runrows.h"

#include <windows.h>

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "game.h"
#include "singleton.h"

#define MAX_SWAPS 65536
#define MAX_ROW 4096
#define TABLES 0xC2
#define TABLE_SIZE 72
#define TABLE_FILES 0x80
#define TABLE_FIRST 0x88
#define TO_FILE 0x80

struct swap {
    DksRunRow line;
    uintptr_t at, from; /* the row and the one with DS3's values, in memory; 0 = not found */
    uint32_t size;
    uint8_t *er; /* what the row held before */
};

static struct swap *g_swaps;
static int g_count;

static void read_list(void)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"DKSIGN_MOD_DIR", path, MAX_PATH);
    if (!n || n + 40 >= MAX_PATH)
        return;
    wcscat(path, L"\\darksign_run_rows.tsv");
    FILE *f = _wfopen(path, L"r");
    if (!f)
        return;
    char line[160];
    int room = 0;
    while (g_count < MAX_SWAPS && fgets(line, sizeof line, f)) {
        if (g_count == room) {
            struct swap *more = realloc(g_swaps, sizeof *more * (size_t)(room += 1024));
            if (!more)
                break;
            g_swaps = more;
        }
        memset(&g_swaps[g_count], 0, sizeof *g_swaps);
        g_count += dks_run_row_line(line, &g_swaps[g_count].line);
    }
    fclose(f);
}

static int read_bytes(uintptr_t at, void *out, size_t n)
{
    SIZE_T got = 0;
    return at && ReadProcessMemory(GetCurrentProcess(), (LPCVOID)at, out, n, &got) && got == n;
}

static uintptr_t follow(uintptr_t at)
{
    uintptr_t to;
    return read_bytes(at, &to, sizeof to) ? to : 0;
}

/* The param of this type, as the game loaded it. */
static uintptr_t find_param(uintptr_t repository, const char *type)
{
    for (int i = 0; i < TABLES; i++) {
        uintptr_t table = repository + (uintptr_t)i * TABLE_SIZE;
        uint32_t files;
        if (!read_bytes(table + TABLE_FILES, &files, sizeof files) || !files)
            continue;
        uintptr_t first = follow(table + TABLE_FIRST), data = first ? follow(first + TO_FILE) : 0, file = data ? follow(data + TO_FILE) : 0;
        uint8_t head[0x40];
        if (read_bytes(file, head, sizeof head) && dks_param_is((const uint8_t *)file, type))
            return file;
    }
    return 0;
}

/* Finds the rows and keeps both versions; how many are ready. */
static int find_rows(void)
{
    uintptr_t repository = dks_singleton("SoloParamRepository");
    if (!repository)
        repository = dks_singleton("SoloParamRepositoryImp");
    if (!repository) {
        dks_log("run rows: the game's params weren't found; the camera, the prompts' words and what levels and upgrades give stay Elden Ring's");
        return 0;
    }
    int ready = 0;
    const char *type = "", *missed = "";
    uintptr_t file = 0;
    for (int i = 0; i < g_count; i++) {
        struct swap *swap = &g_swaps[i];
        if (strcmp(type, swap->line.type)) /* one param's rows follow each other */
            file = find_param(repository, type = swap->line.type);
        uint32_t row, source, size;
        if (file && dks_param_row((const uint8_t *)file, swap->line.row, &row, &size) &&
            dks_param_row((const uint8_t *)file, swap->line.source, &source, &size) && size <= MAX_ROW && (swap->er = malloc(size)) != NULL) {
            swap->at = file + row;
            swap->from = file + source;
            swap->size = size;
            memcpy(swap->er, (const void *)swap->at, size);
            ready++;
        } else if (strcmp(missed, swap->line.what)) { /* said once for all of a kind */
            missed = swap->line.what;
            dks_log("run rows: %s stays Elden Ring's (%s %s)", missed, swap->line.type, file ? "lacks a row" : "not found");
        }
    }
    return ready;
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    read_list();
    if (!g_count) {
        dks_log("run rows: no darksign_run_rows.tsv; the camera, the prompts' words and what levels and upgrades give stay Elden Ring's");
        return 0;
    }
    int looked = 0;
    /* Often, so the rows are DS3's before the first map of a run makes its people: they take their weapons once. */
    for (int applied = 0;; Sleep(200)) {
        int in_ds3 = dks_get_event_flag(DKS_FLAG_DS3_RUN_ACTIVE);
        if (in_ds3 < 0 || (in_ds3 != 0) == applied) /* no character loaded, or right already */
            continue;
        if (!looked && !find_rows())
            return 0;
        looked = 1;
        applied = in_ds3 != 0;
        char names[600] = "";
        int of_kind = 0;
        for (int i = 0; i < g_count; i++) {
            struct swap *swap = &g_swaps[i];
            const char *what = swap->line.what;
            SIZE_T put = 0;
            if (swap->at && !(WriteProcessMemory(GetCurrentProcess(), (LPVOID)swap->at, applied ? (LPCVOID)swap->from : swap->er, swap->size, &put) && put == swap->size)) {
                dks_log("run rows: %s couldn't be written (%lu); left as it is", what, GetLastError());
                swap->at = 0;
            }
            of_kind += swap->at != 0;
            if (i + 1 < g_count && !strcmp(what, g_swaps[i + 1].line.what))
                continue; /* rows of a kind are named once */
            size_t used = strlen(names);
            if (of_kind > 1)
                snprintf(names + used, sizeof names - used, "%s%s (%d rows)", used ? ", " : "", what, of_kind);
            else if (of_kind)
                snprintf(names + used, sizeof names - used, "%s%s", used ? ", " : "", what);
            of_kind = 0;
        }
        dks_log("run rows: %s as in %s", names, applied ? "DS3 (a DS3 run)" : "Elden Ring");
    }
}

void dks_runrows_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
