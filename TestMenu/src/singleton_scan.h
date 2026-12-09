/* The pure part of singleton.c (no Windows calls), so the host tests can run it on hand-made code bytes. */
#ifndef DKSIGN_SINGLETON_SCAN_H
#define DKSIGN_SINGLETON_SCAN_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* What the scan finds, as offsets from the image base (RVAs):
   derived = 1: an FD4DerivedSingleton, name_rva = its name string;
   derived = 0: an FD4Singleton, name_rva = its reflection object, getter_rva = the game's name getter. */
typedef struct {
    uint32_t static_rva;
    uint32_t name_rva;
    uint32_t getter_rva;
    int derived;
} DksSingletonHit;

/* Scans the code at image + text_rva (text_len bytes) for singleton registrations whose static pointer lies in
   [data_lo, data_hi). Each static is reported once (the first registration found), at most max hits. Returns the
   number written to out. */
int dks_singleton_scan(const uint8_t *image, uint32_t text_rva, uint32_t text_len, uint32_t data_lo, uint32_t data_hi,
                       DksSingletonHit *out, int max);

#ifdef __cplusplus
}
#endif

#endif
