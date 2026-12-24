/* The parts of engineeffects.c that don't need the game (tests/test_engineeffects.c). */
#include <stdlib.h>
#include <string.h>

#include "engineeffects.h"

void dks_souls_code(uint32_t effect, uint8_t code[DKS_SOULS_CODE_SIZE])
{
    static const uint8_t template_code[DKS_SOULS_CODE_SIZE] = {
        0x0F, 0xB6, 0xC2,       /* movzx eax, dl   (0, or 1 for a script's reward) */
        0x05, 0, 0, 0, 0,       /* add eax, effect */
        0x89, 0x01,             /* mov [rcx], eax  */
        0x48, 0x8B, 0xC1,       /* mov rax, rcx    */
        0xC3,                   /* ret             */
        0x90, 0x90
    };
    memcpy(code, template_code, DKS_SOULS_CODE_SIZE);
    for (int i = 0; i < 4; i++)
        code[4 + i] = (uint8_t)(effect >> (8 * i));
}

uint32_t dks_souls_line(const char *line)
{
    if (strncmp(line, "souls\t", 6) != 0)
        return 0;
    char *end;
    unsigned long effect = strtoul(line + 6, &end, 10);
    return end != line + 6 && effect < 1000000000ul ? (uint32_t)effect : 0;
}
