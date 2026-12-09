/* DS3's music on the ported maps: the DLL plays the DS3 track whose map flag is on (see music.cpp). */
#ifndef DKSIGN_MUSIC_H
#define DKSIGN_MUSIC_H

#ifdef __cplusplus
extern "C" {
#endif

/* Starts the music thread when the porter wrote darksign_music.tsv (unless DKSIGN_NO_MAP_MUSIC=1). */
void dks_music_init(void);

/* A spawned boss's track (bossfight.c): file names a darksign_music WAV ("m000371000.wav") that plays instead of
   whatever the map's flags want, until called again with another file or NULL. A file the music list doesn't have
   is logged once and leaves the map's music playing. */
void dks_music_boss(const char *file);

#ifdef __cplusplus
}
#endif

#endif
