/* Singleton registrations in the game's code: a C port of from-singleton 3.0.0's src/find.rs (Dasaav, github.com/Dasaav-dsv/from-singleton, MIT OR Apache-2.0;
   CREDITS.md). See singleton.h for the code shape.

   Ported under the MIT licence: Copyright (c) 2025 Dasaav https://github.com/Dasaav-dsv. Permission is hereby granted,
   free of charge, to any person obtaining a copy of this software and associated documentation files (the
   "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy,
   modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
   Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission
   notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS",
   WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
   FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR
   ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
   CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE. */
#include "singleton_scan.h"

#include <string.h>

enum { I_MOV_EDX, I_LEA_RCX, I_LEA_R8, I_LEA_R9, I_MOV_R9 };

static const uint8_t LEA_RCX[3] = {0x48, 0x8d, 0x0d};
static const uint8_t LEA_R8[3] = {0x4c, 0x8d, 0x05};
static const uint8_t LEA_R9[3] = {0x4c, 0x8d, 0x0d};
static const uint8_t MOV_R9[3] = {0x4c, 0x8b, 0xc8};
#define CALL 0xe8
#define MOV_EDX 0xba
#define REX_W 0x48
#define REX_MASK 0xf8 /* !(0x4f ^ 0x48): the REX prefix with W set, any R/X/B */

static int ins_len(int kind) { return kind == I_MOV_EDX ? 5 : kind == I_MOV_R9 ? 3 : 7; }

static int kind_at(const uint8_t *p)
{
    if (!memcmp(p, LEA_RCX, 3))
        return I_LEA_RCX;
    if (!memcmp(p, LEA_R8, 3))
        return I_LEA_R8;
    if (!memcmp(p, LEA_R9, 3))
        return I_LEA_R9;
    if (!memcmp(p, MOV_R9, 3))
        return I_MOV_R9;
    return -1;
}

/* The jnz just before pos (short 75 xx, or 0F 85 rel32): its position, or -1. */
static long cond_jump(const uint8_t *text, long pos)
{
    if (pos >= 2 && text[pos - 2] == 0x75)
        return pos - 2;
    if (pos >= 6 && text[pos - 6] == 0x0f && text[pos - 5] == 0x85)
        return pos - 6;
    return -1;
}

/* "mov reg, [rip+static]" then "test reg, reg" ending at jump: the static's displacement position, or -1. */
static long static_load(const uint8_t *text, long jump)
{
    long t = jump - 3;
    if (t < 0)
        return -1;
    uint8_t test_rex = text[t], test_modrm = text[t + 2];
    int test_rexb = test_rex & 1, reg1 = test_modrm & 7, reg2 = (test_modrm >> 3) & 7;
    if ((test_rex & REX_MASK) != REX_W || (test_modrm & 0xc0) != 0xc0 || reg1 != reg2)
        return -1;
    for (int pad = 0; pad <= 3; pad++) {
        long m = t - (7 + pad);
        if (m < 0)
            return -1;
        uint8_t mov_rex = text[m], mov_modrm = text[m + 2];
        int mov_rexr = (mov_rex >> 2) & 1;
        if ((mov_rex & REX_MASK) == REX_W && (mov_modrm & 0xc0) == 0 && (mov_modrm & 7) == 5 && mov_rexr == test_rexb &&
            ((mov_modrm >> 3) & 7) == reg1)
            return m + 3;
    }
    return -1;
}

static uint32_t target(uint32_t text_rva, const uint8_t *text, long disp_pos)
{
    int32_t disp;
    memcpy(&disp, text + disp_pos, 4);
    return (uint32_t)(text_rva + (uint32_t)disp_pos + 4u + (uint32_t)disp);
}

static int known(const DksSingletonHit *out, int n, uint32_t rva)
{
    for (int i = 0; i < n; i++)
        if (out[i].static_rva == rva)
            return 1;
    return 0;
}

int dks_singleton_scan(const uint8_t *image, uint32_t text_rva, uint32_t text_len, uint32_t data_lo, uint32_t data_hi,
                       DksSingletonHit *out, int max)
{
    const uint8_t *text = image + text_rva;
    int n_out = 0;
    for (long pos = 0; pos + 5 <= (long)text_len && n_out < max; pos++) {
        if (text[pos] != MOV_EDX)
            continue;
        int kind[4], n = 1;
        long at[4];
        kind[0] = I_MOV_EDX;
        at[0] = pos;
        int bad = 0;
        while (n < 4) {
            long next = at[n - 1] + ins_len(kind[n - 1]);
            if (next + 3 > (long)text_len) {
                bad = 1;
                break;
            }
            int k = kind_at(text + next);
            if (k >= 0) {
                kind[n] = k;
                at[n++] = next;
            } else if (text[next] == CALL)
                break;
            else {
                bad = 1;
                break;
            }
        }
        while (!bad && n < 4) {
            long prev = at[0] - 7;
            if (prev < 0) {
                bad = 1;
                break;
            }
            int k = kind_at(text + prev);
            long put = prev;
            if (k == I_MOV_R9 || k < 0) {
                /* A 7-byte lea, else a 3-byte "mov r9, rax" ending where the next one starts. */
                if (!memcmp(text + prev + 4, MOV_R9, 3)) {
                    k = I_MOV_R9;
                    put = prev + 4;
                } else {
                    bad = 1;
                    break;
                }
            }
            memmove(kind + 1, kind, sizeof kind[0] * (size_t)n);
            memmove(at + 1, at, sizeof at[0] * (size_t)n);
            kind[0] = k;
            at[0] = put;
            n++;
        }
        if (bad)
            continue;
        int mask = 0;
        long r9 = -1;
        for (int i = 0; i < n; i++) {
            if (kind[i] == I_LEA_RCX)
                mask |= 1;
            else if (kind[i] == I_LEA_R8)
                mask |= 2;
            else if (kind[i] == I_LEA_R9)
                mask |= 4, r9 = at[i] + 3;
            else if (kind[i] == I_MOV_R9)
                mask |= 8;
        }
        long start = at[0];
        DksSingletonHit hit = {0};
        if (mask == 7) {
            long jump = cond_jump(text, start);
            long cap1 = jump >= 0 ? static_load(text, jump) : -1;
            if (cap1 < 0)
                continue;
            hit.static_rva = target(text_rva, text, cap1);
            hit.name_rva = target(text_rva, text, r9);
            hit.derived = 1;
        } else if (mask == 11) {
            long cap1 = -1, cap2 = -1, cap3 = -1;
            for (int pad = 0; pad <= 1 && cap1 < 0; pad++) {
                long call = start - (5 + pad);
                if (call < 7 || text[call] != CALL)
                    continue;
                long lea = call - 7;
                if (memcmp(text + lea, LEA_RCX, 3))
                    continue;
                long jump = cond_jump(text, lea);
                if (jump < 0)
                    continue;
                long load = static_load(text, jump);
                if (load < 0)
                    continue;
                cap1 = load, cap2 = lea + 3, cap3 = call + 1;
            }
            if (cap1 < 0)
                continue;
            hit.static_rva = target(text_rva, text, cap1);
            hit.name_rva = target(text_rva, text, cap2);
            hit.getter_rva = target(text_rva, text, cap3);
            if (hit.getter_rva < text_rva || hit.getter_rva >= text_rva + text_len)
                continue;
        } else
            continue;
        if (hit.static_rva < data_lo || hit.static_rva >= data_hi || hit.static_rva % 8 || known(out, n_out, hit.static_rva))
            continue;
        out[n_out++] = hit;
    }
    return n_out;
}
