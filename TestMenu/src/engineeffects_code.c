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

void dks_light_code(const uint8_t original[DKS_LIGHT_CODE_SIZE], uint32_t effect, uint8_t code[DKS_LIGHT_CODE_SIZE])
{
    memcpy(code, original, DKS_LIGHT_CODE_SIZE);
    for (int i = 0; i < 4; i++)
        code[2 + i] = (uint8_t)(effect >> (8 * i));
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

/* Where the function asks for Elden Ring's rows 210-213: mov edx, row. */
static const uint8_t fall_rows[4] = {0x1B, 0xA0, 0xCA, 0xDB};

/* movd xmm6, [rbx+294h]: Dark Souls 3's vitality, which nobody can raise in Elden Ring; endurance, which carries the equipment
   load there, is the field before it. */
#define FALL_ATTRIBUTE 0xB2
#define ENDURANCE 0x90
static const uint8_t fall_attribute[8] = {0x66, 0x0F, 0x6E, 0xB3, 0x94, 0x02, 0x00, 0x00};

int dks_is_fall_function(const uint8_t code[DKS_FALL_CODE_SIZE])
{
    for (int i = 0; i < 4; i++) {
        const uint8_t row[5] = {0xBA, (uint8_t)(210 + i), 0, 0, 0};
        if (memcmp(code + fall_rows[i], row, sizeof row) != 0)
            return 0;
    }
    return memcmp(code + FALL_ATTRIBUTE, fall_attribute, sizeof fall_attribute) == 0;
}

void dks_fall_code(const uint8_t original[DKS_FALL_CODE_SIZE], uint32_t first_row, uint8_t code[DKS_FALL_CODE_SIZE])
{
    memcpy(code, original, DKS_FALL_CODE_SIZE);
    for (uint32_t i = 0; i < 4; i++)
        for (int k = 0; k < 4; k++)
            code[fall_rows[i] + 1 + k] = (uint8_t)((first_row + i) >> (8 * k));
    code[FALL_ATTRIBUTE + 4] = ENDURANCE;
}

/* The number after the name, 0 when the line is another's or the number is too high. */
static uint32_t number_of(const char *line, const char *name, unsigned long limit)
{
    size_t length = strlen(name);
    if (strncmp(line, name, length) != 0 || line[length] != '\t')
        return 0;
    unsigned long number = strtoul(line + length + 1, NULL, 10);
    return number < limit ? (uint32_t)number : 0;
}

uint32_t dks_falls_line(const char *line)
{
    return number_of(line, "falls", 1000000000ul);
}

uint8_t dks_wet_line(const char *line)
{
    return (uint8_t)number_of(line, "wet", 128);
}

uint32_t dks_souls_line(const char *line)
{
    return number_of(line, "souls", 1000000000ul);
}

uint32_t dks_light_line(const char *line)
{
    return number_of(line, "player light", 1000000000ul);
}
