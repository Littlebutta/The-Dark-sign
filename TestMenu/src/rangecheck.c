/* DS3's enemies change their move the moment you step out of its reach, or into it, or round their side. A script gives a
   move a range (goal:SetTargetRange(slot, nearest, farthest), SetTargetAngle), the game watches it while the move runs and
   wakes the script when you leave it, and the script asks which range it was: IsTargetOutOfRangeInterruptSlot(slot),
   IsTargetOutOfAngleInterruptSlot(slot). 48 of DS3's battle scripts live by it, bosses' among them (Gundyr, Friede, the
   Greatwood): they drop a combo you walked away from, or answer you when you come close while they circle.

   Elden Ring's program still does all of that, and still notes the slots, but both questions got an empty answer: "no"
   (2.7.2, eldenring.exe+0x301d20 and +0x301d30: xor al,al / ret). Its own enemies hardly ask, so nobody missed it, but ported
   enemies carried on as if you hadn't moved. This gives the two questions their answer back, for ported enemies only.

   No code of the game is changed. It keeps one object per script call: [0] how to call it, [8] the function, and that second
   number is swapped. The object is found by the call's name, which stands beside it where the game registers its calls:
   lea r9,[..] / lea r8,[the name] / lea rdx,[the object]. */
#include <windows.h>
#include <stdint.h>
#include <string.h>

#include "game.h"
#include "rangecheck.h"

/* What the script's calls get as "this": [8] = the enemy's AI. */
typedef struct { void *vtable; uint8_t *ai; } script_ai;
typedef float (*get_excel_param)(script_ai *self, int32_t field);
typedef uint8_t (*ask_slot)(script_ai *self, int32_t slot);

/* lea r8,[rip+?] / lea rdx,[rip+?] */
#define PAT_REGISTER "4C 8D 05 ?? ?? ?? ?? 48 8D 15 ?? ?? ?? ??"
/* lea rcx,[rbx+<the watched ranges>] / lea rdx,[rbx+78h] / call <look at them> / mov rax,[rbx+80h] / or [rbx+78h],rax:
   where the AI gathers what woke its script in this frame. */
#define PAT_WATCH "48 8D 8B ?? ?? ?? ?? 48 8D 53 78 E8 ?? ?? ?? ?? 48 8B 83 80 00 00 00 48 09 43 78"
/* movzx ecx,[r8] / cmp cl,FFh / je / mov eax,1 / shl eax,cl / or [rdx+308h],eax / ret: a left range is noted as one bit of
   308h, a left angle (the same code) as one bit of 30Ch. */
#define PAT_NOTE_RANGE "41 0F B6 08 80 F9 FF 74 0D B8 01 00 00 00 D3 E0 09 82 08 03 00 00 C3"
#define PAT_NOTE_ANGLE "41 0F B6 08 80 F9 FF 74 0D B8 01 00 00 00 D3 E0 09 82 0C 03 00 00 C3"
#define RANGES_LEFT 0x308
#define ANGLES_LEFT 0x30C

#define TRIES 60 /* seconds the game gets to register its calls */

static uint32_t g_watch; /* the watched ranges' place in the AI */
static get_excel_param g_param;
static volatile LONG g_ranges, g_angles;

static int answer(script_ai *self, int32_t slot, uint32_t noted_at, volatile LONG *given)
{
    if (!self || !self->ai)
        return 0;
    uint32_t noted;
    memcpy(&noted, self->ai + g_watch + noted_at, sizeof noted);
    if (!noted || !dks_range_left(noted, slot, g_param(self, DKS_MARK_FIELD)))
        return 0;
    InterlockedIncrement(given);
    return 1;
}

static uint8_t range_left(script_ai *self, int32_t slot)
{
    return (uint8_t)answer(self, slot, RANGES_LEFT, &g_ranges);
}

static uint8_t angle_left(script_ai *self, int32_t slot)
{
    return (uint8_t)answer(self, slot, ANGLES_LEFT, &g_angles);
}

static int names_it(uintptr_t hit, void *name)
{
    return dks_lea_target(hit) == *(const uintptr_t *)name;
}

/* The object of a script call, 0 = not found. */
static uintptr_t *call_object(const char *name)
{
    char pattern[DKS_NAME_PATTERN];
    uintptr_t text = dks_name_pattern(name, pattern) ? dks_find_in_game(pattern) : 0;
    if (!text)
        return NULL;
    text++; /* past the zero before it */
    uintptr_t site = dks_find_in_game_where(PAT_REGISTER, names_it, &text);
    return site ? (uintptr_t *)dks_lea_target(site + 7) : NULL;
}

/* Whether the call still answers "no" to everything: xor al,al / ret. */
static int says_no(const uintptr_t *object)
{
    static const uint8_t code[] = {0x32, 0xC0, 0xC3};
    return memcmp((const void *)object[1], code, sizeof code) == 0;
}

static DWORD WINAPI run(LPVOID unused)
{
    (void)unused;
    uintptr_t base = (uintptr_t)GetModuleHandleW(NULL);
    uintptr_t *range = NULL, *angle = NULL, *param = NULL, watch = 0;
    for (int i = 0; i < TRIES; i++, Sleep(1000)) {
        if (!range)
            range = call_object("IsTargetOutOfRangeInterruptSlot");
        if (range && !angle)
            angle = call_object("IsTargetOutOfAngleInterruptSlot");
        if (angle && !param)
            param = call_object("GetExcelParam");
        if (param && range[1] && angle[1] && param[1])
            break;
    }
    if (!param || !range[1] || !angle[1] || !param[1]) {
        dks_log("ranges: the scripts' calls weren't found (another game version?); ported enemies don't notice you leaving a "
                "move's reach");
        return 0;
    }
    watch = dks_find_in_game(PAT_WATCH);
    if (!says_no(range) || !says_no(angle) || !watch || !dks_find_in_game(PAT_NOTE_RANGE) || !dks_find_in_game(PAT_NOTE_ANGLE)) {
        dks_log("ranges: the game's own code is another than expected (another game version?); left as it is");
        return 0;
    }
    memcpy(&g_watch, (const void *)(watch + 3), sizeof g_watch);
    g_param = (get_excel_param)param[1];
    InterlockedExchangePointer((void *volatile *)&range[1], (void *)range_left);
    InterlockedExchangePointer((void *volatile *)&angle[1], (void *)angle_left);
    dks_log("ranges: ported enemies notice you leaving a move's reach (calls at eldenring.exe+%llx and +%llx, ranges at AI+%x)",
            (unsigned long long)((uintptr_t)range - base), (unsigned long long)((uintptr_t)angle - base), g_watch);
    for (LONG told = 0;; Sleep(60000)) {
        LONG ranges = g_ranges, angles = g_angles;
        if (ranges + angles == told)
            continue;
        told = ranges + angles;
        dks_log("ranges: %ld times so far a ported enemy was told you left a move's reach, %ld times its front", ranges, angles);
    }
}

void dks_rangecheck_start(void)
{
    HANDLE thread = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (thread)
        CloseHandle(thread);
}
