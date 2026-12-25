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

static const uint8_t wet_function[DKS_WET_CALL + 1] = {
    0x40, 0x53,                                     /* push rbx                  */
    0x48, 0x83, 0xEC, 0x20,                         /* sub rsp, 20h              */
    0x48, 0x8B, 0xD9,                               /* mov rbx, rcx              */
    0xC7, 0x01, 0xFF, 0xFF, 0xFF, 0xFF,             /* mov dword [rcx], -1       */
    0x48, 0xC7, 0x41, 0x08, 0, 0, 0, 0,             /* mov qword [rcx+8], 0      */
    0xE8                                            /* call: writes both, always */
};

int dks_is_wet_function(const uint8_t code[DKS_WET_CODE_SIZE])
{
    return memcmp(code, wet_function, sizeof wet_function) == 0;
}

void dks_wet_code(const uint8_t original[DKS_WET_CODE_SIZE], uint8_t shift, uint8_t code[DKS_WET_CODE_SIZE])
{
    const uint8_t higher[DKS_WET_CALL - DKS_WET_ROOM] = {
        0x8D, 0x42, 0xFF,       /* lea eax, [rdx-1] */
        0x83, 0xF8, 0x03,       /* cmp eax, 3       */
        0x77, 0x03,             /* ja  past the add */
        0x83, 0xC2, shift,      /* add edx, shift   */
        0x90, 0x90, 0x90
    };
    memcpy(code, original, DKS_WET_CODE_SIZE);
    memcpy(code + DKS_WET_ROOM, higher, sizeof higher);
}

void dks_drop_code(const uint8_t original[DKS_DROP_CODE_SIZE], uint8_t code[DKS_DROP_CODE_SIZE])
{
    memcpy(code, original, DKS_DROP_CODE_SIZE);
    code[6] = 0xD0; code[7] = 0x61; code[8] = 0x3C; /* cmp byte [rcx+3Ch],0  ->  shl byte [rcx+3Ch],1 */
    code[9] = 0x90;                                 /*                           nop                  */
    code[13] = 0x73;                                /* je <ret>              ->  jnc <ret> (the mov between leaves the carry) */
}

uint8_t dks_wet_line(const char *line)
{
    if (strncmp(line, "wet\t", 4) != 0)
        return 0;
    char *end;
    unsigned long shift = strtoul(line + 4, &end, 10);
    return end != line + 4 && shift < 128 ? (uint8_t)shift : 0;
}

uint32_t dks_souls_line(const char *line)
{
    if (strncmp(line, "souls\t", 6) != 0)
        return 0;
    char *end;
    unsigned long effect = strtoul(line + 6, &end, 10);
    return end != line + 6 && effect < 1000000000ul ? (uint32_t)effect : 0;
}
