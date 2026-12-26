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

    /* The light that goes along with the player: 300 in both games' code, DS3's here under 900000300 (0x35A4EA2C). */
    static const uint8_t er_light[DKS_LIGHT_CODE_SIZE] =
        {0xC7, 0x01, 0x2C, 0x01, 0x00, 0x00, 0x48, 0x8B, 0xC1, 0xC3, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC};
    static const uint8_t ds3_light[DKS_LIGHT_CODE_SIZE] =
        {0xC7, 0x01, 0x2C, 0xEA, 0xA4, 0x35, 0x48, 0x8B, 0xC1, 0xC3, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC};
    dks_light_code(er_light, 900000300u, code);
    CHECK(memcmp(code, ds3_light, sizeof code) == 0);
    CHECK(dks_light_line("player light\t900000300\r\n") == 900000300u);
    CHECK(dks_light_line("souls\t900000050") == 0 && dks_souls_line("player light\t900000300") == 0 && dks_light_line("player light") == 0);

    /* The wet look's function: with DS3's rows, 1-4 are looked up 30 higher, anything else as it is. */
    uint8_t wet[DKS_WET_CODE_SIZE] = {
        0x40, 0x53, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xD9, 0xC7, 0x01, 0xFF, 0xFF, 0xFF, 0xFF, 0x48,
        0xC7, 0x41, 0x08, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x84, 0x01, 0x00, 0x00, 0x48, 0x8B, 0xC3, 0x48};
    uint8_t ds3[DKS_WET_CODE_SIZE];
    CHECK(dks_is_wet_function(wet));
    dks_wet_code(wet, 30, ds3);
    CHECK(!dks_is_wet_function(ds3));
    CHECK(memcmp(ds3, wet, DKS_WET_ROOM) == 0 && memcmp(ds3 + DKS_WET_CALL, wet + DKS_WET_CALL, DKS_WET_CODE_SIZE - DKS_WET_CALL) == 0);
#if defined(__x86_64__) && defined(__linux__)
    uint8_t *place = mmap(0, 4096, 7, 0x22, -1, 0);
    if (place != (uint8_t *)-1) {
        /* The rest of the function (add rsp,20h / pop rbx / ret) and a stand-in for the lookup: mov [rcx],edx /
           mov [rcx+8],rcx / ret. */
        static const uint8_t rest[] = {0x83, 0xC4, 0x20, 0x5B, 0xC3};
        static const uint8_t lookup[] = {0x89, 0x11, 0x48, 0x89, 0x49, 0x08, 0xC3};
        struct { int32_t id; void *row; } got;
        void *(__attribute__((ms_abi)) *row)(void *, int32_t);
        memcpy(&row, &place, sizeof row);
        memcpy(place + DKS_WET_CODE_SIZE, rest, sizeof rest);
        memcpy(place + DKS_WET_CALL + 5 + 0x184, lookup, sizeof lookup);
        for (int version = 0; version < 3; version++) { /* Elden Ring's, DS3's, and the one that skips the changed bytes */
            memcpy(place, version == 1 ? ds3 : wet, DKS_WET_CODE_SIZE);
            if (version == 2) {
                place[DKS_WET_ROOM] = 0xEB;
                place[DKS_WET_ROOM + 1] = DKS_WET_CALL - DKS_WET_ROOM - 2;
            }
            for (int id = -1; id < 21; id++)
                CHECK(row(&got, id) == &got && got.row == &got && got.id == (version == 1 && id >= 1 && id <= 4 ? id + 30 : id));
        }
    }
#endif

    /* The record of the item dropped last: Elden Ring clears it at the first call, DS3's crow gets to see it seven times. */
    static const uint8_t clear[] = {
        0x40, 0x53, 0x48, 0x83, 0xEC, 0x20, 0x80, 0x79, 0x3C, 0x00, 0x48, 0x8B, 0xD9, 0x74, 0x0B, 0x0F,
        0x57, 0xC0, 0x48, 0xC7, 0x43, 0x10, 0, 0, 0, 0, /* xorps xmm0,xmm0 / mov qword [rbx+10h],0; 11 bytes from the 0F on */
        0x48, 0x83, 0xC4, 0x20, 0x5B, 0xC3};            /* add rsp,20h / pop rbx / ret */
    uint8_t keep[DKS_DROP_CODE_SIZE];
    dks_drop_code(clear, keep);
    for (int i = 0; i < DKS_DROP_CODE_SIZE; i++)
        CHECK((keep[i] != clear[i]) == (i == 6 || i == 7 || i == 9 || i == 13));
#if defined(__x86_64__) && defined(__linux__)
    uint8_t *clearing = mmap(0, 4096, 7, 0x22, -1, 0);
    if (clearing != (uint8_t *)-1) {
        void (__attribute__((ms_abi)) *call)(void *);
        memcpy(&call, &clearing, sizeof call);
        for (int version = 0; version < 2; version++) {
            memcpy(clearing, clear, sizeof clear);
            if (version)
                memcpy(clearing, keep, sizeof keep);
            struct { uint8_t bytes[64]; } record;
            memset(&record, 0x5A, sizeof record);
            record.bytes[0x3C] = 0; /* nothing dropped: never touched */
            for (int i = 0; i < 20; i++)
                call(&record);
            CHECK(record.bytes[0x3C] == 0 && record.bytes[0x10] == 0x5A && record.bytes[0x3B] == 0x5A && record.bytes[0x3D] == 0x5A);
            record.bytes[0x3C] = 1;
            int looks = 0;
            for (call(&record); record.bytes[0x10] == 0x5A && looks < 100; call(&record))
                looks += record.bytes[0x3C] != 0;
            CHECK(looks == (version ? DKS_DROP_LOOKS : 0));
            CHECK(!version || record.bytes[0x3C] == 0);
        }
    }
#endif
    /* A player's fall: the four rows and the attribute change, nothing else does. */
    static const struct { int at; uint8_t code[8]; int size; } places[] = {
        {0x1B, {0xBA, 0xD2, 0, 0, 0}, 5}, {0xA0, {0xBA, 0xD3, 0, 0, 0}, 5}, {0xCA, {0xBA, 0xD4, 0, 0, 0}, 5}, {0xDB, {0xBA, 0xD5, 0, 0, 0}, 5},
        {0xB2, {0x66, 0x0F, 0x6E, 0xB3, 0x94, 0x02, 0, 0}, 8}};
    uint8_t fall[DKS_FALL_CODE_SIZE], ds3_fall[DKS_FALL_CODE_SIZE];
    memset(fall, 0x5A, sizeof fall);
    CHECK(!dks_is_fall_function(fall));
    for (int i = 0; i < 5; i++) {
        memcpy(fall + places[i].at, places[i].code, places[i].size);
        CHECK(places[i].at / 16 == (places[i].at + places[i].size - 1) / 16); /* one line each: written at once */
    }
    CHECK(dks_is_fall_function(fall));
    dks_fall_code(fall, 900210, ds3_fall); /* 0x000DBC72 */
    CHECK(!dks_is_fall_function(ds3_fall));
    for (int i = 0; i < 4; i++) {
        const uint8_t row[5] = {0xBA, (uint8_t)(0x72 + i), 0xBC, 0x0D, 0x00};
        CHECK(memcmp(ds3_fall + places[i].at, row, sizeof row) == 0);
    }
    CHECK(ds3_fall[0xB6] == 0x90);
    int changed = 0;
    for (int i = 0; i < DKS_FALL_CODE_SIZE; i++)
        changed += ds3_fall[i] != fall[i];
    CHECK(changed == 4 * 3 + 1);
    CHECK(dks_falls_line("falls\t900210\r\n") == 900210u);
    CHECK(dks_falls_line("falls") == 0 && dks_falls_line("falls\t") == 0 && dks_falls_line("wet\t30") == 0);

    CHECK(dks_wet_line("wet\t30\r\n") == 30);
    CHECK(dks_wet_line("wet\t300") == 0);
    CHECK(dks_wet_line("souls\t900000050") == 0 && dks_souls_line("wet\t30") == 0);
    if (!failures)
        printf("engineeffects: all checks passed\n");
    return failures != 0;
}
