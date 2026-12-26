#include "items.h"
#include "rangecheck.h"

#include <stdio.h>
#include <string.h>

static int failures;
#define CHECK(cond) do { if (!(cond)) { printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #cond); failures++; } } while (0)

int main(void)
{
    /* A call's name is found whole: not inside a longer one, nor a longer one's beginning. */
    static const char memory[] = "\0xGetParam\0GetParamEx\0GetParam\0";
    char text[DKS_NAME_PATTERN];
    DksPattern pattern;
    CHECK(dks_name_pattern("GetParam", text) && strcmp(text, "00 47 65 74 50 61 72 61 6D 00") == 0);
    CHECK(dks_parse_pattern(text, &pattern) && dks_find_pattern((const uint8_t *)memory, sizeof memory, &pattern) == 21);
    CHECK(dks_name_pattern("IsTargetOutOfRangeInterruptSlot", text) && dks_parse_pattern(text, &pattern) && pattern.len == 33);
    CHECK(!dks_name_pattern("", text));
    char tooLong[DKS_NAME_PATTERN];
    memset(tooLong, 'a', sizeof tooLong);
    tooLong[sizeof tooLong - 1] = 0;
    CHECK(!dks_name_pattern(tooLong, text));

    /* lea r8,[rip+12h] and lea rdx,[rip-7]. */
    static const uint8_t code[] = {0x4C, 0x8D, 0x05, 0x12, 0, 0, 0, 0x48, 0x8D, 0x15, 0xF9, 0xFF, 0xFF, 0xFF};
    uintptr_t at = (uintptr_t)code;
    CHECK(dks_lea_target(at) == at + 7 + 0x12 && dks_lea_target(at + 7) == at + 7);

    /* Slots 1 and 31 were left. */
    uint32_t noted = 0x80000002u;
    for (int slot = -2; slot < 34; slot++) {
        CHECK(dks_range_left(noted, slot, DKS_PORTED_MARK) == (slot == 1 || slot == 31));
        CHECK(!dks_range_left(noted, slot, DKS_PORTED_MARK - 1) && !dks_range_left(noted, slot, 0));
    }
    CHECK(dks_range_left(noted, 1, DKS_PORTED_MARK + 5) && !dks_range_left(0, 1, DKS_PORTED_MARK));
    if (!failures)
        printf("rangecheck: all checks passed\n");
    return failures != 0;
}
