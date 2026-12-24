#include "engineeffects.h"

#include <stdio.h>
#include <string.h>

static int failures;
#define CHECK(cond) do { if (!(cond)) { printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #cond); failures++; } } while (0)

int main(void)
{
    /* 900000050 = 0x35A4E932. */
    static const uint8_t expected[DKS_SOULS_CODE_SIZE] =
        {0x0F, 0xB6, 0xC2, 0x05, 0x32, 0xE9, 0xA4, 0x35, 0x89, 0x01, 0x48, 0x8B, 0xC1, 0xC3, 0x90, 0x90};
    uint8_t code[DKS_SOULS_CODE_SIZE];
    dks_souls_code(900000050u, code);
    CHECK(memcmp(code, expected, sizeof code) == 0);
#if defined(__x86_64__) && defined(__linux__)
    /* The function itself, called as the game does (rcx = where to, dl = a script's reward). */
    extern void *mmap(void *, unsigned long, int, int, int, long);
    uint8_t *page = mmap(0, 4096, 7, 0x22, -1, 0);
    if (page != (uint8_t *)-1) {
        memcpy(page, code, sizeof code);
        uint32_t *(__attribute__((ms_abi)) *souls)(uint32_t *, uint8_t);
        memcpy(&souls, &page, sizeof souls);
        uint32_t got = 0;
        CHECK(souls(&got, 0) == &got && got == 900000050u);
        CHECK(souls(&got, 1) == &got && got == 900000051u);
    }
#endif
    CHECK(dks_souls_line("souls\t900000050\r\n") == 900000050u);
    CHECK(dks_souls_line("souls\t") == 0);
    CHECK(dks_souls_line("other\t5") == 0);
    CHECK(dks_souls_line("") == 0);
    if (!failures)
        printf("engineeffects: all checks passed\n");
    return failures != 0;
}
