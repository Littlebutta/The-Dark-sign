# Content build 1.0.861 (slot 6k, 2026-11-30)

**Installed:** content build 1.0.861, launcher-v1.0.861, built from main **f589f7a** (#391 fixed exposure). It includes 3ee49e7 (#390 rings and goods IDs below 0x800000). It does **not** include 4bdabbb (#392, the Painted World fog volume); that goes into the next build.
- Origin/main was fetched right before; f589f7a was the head and the newest release.
- The launcher shows `v1.0.861` and "content build 1.0.861", mod code CC6FD76B (regulation SHA-256 CC6FD76B8FE96F60...).
- Route: launcher self-update 1.0.857 -> 1.0.861, then **Rebuild content** (UI Automation). PLAY was never pressed.
- Timing: started 21:57:49Z, finished 23:12:24Z. Weapons 18:17, maps 1:14:34, 74.6 min in all.

## Verification
- **Weapons validator:** 298 errors, 0 warnings, the same as 1.0.857 (272 cs_main.bnk sound events, 12 + 11 player animation files, 3 bad event times).
- **Rings and goods:** "rings: 116 of 133 DS3 rings ported as talismans". In the item list the rings now have talisman IDs 1,000,000 + DS3 ID (Life Ring 0x0F9060 = 1,020,000, Chloranthy Ring 0x0F906A = 1,020,010), below 0x800000. Ported goods too: Titanite Shard 0x3D0CE8 = 4,001,000.
- **Maps:** 16 maps, 0 ERROR, 59 WARN, the same kinds and counts as 1.0.857.
- **#391 in place:** all 16 maps log `exposure: fixed at 3.9, auto exposure off (DS3 never moves its exposure)`.
- **Mods\ER:** event 18, cutscene 75, darksign_bonfires 78, darksign_music 52, map 7637, as before.
- **Test-menu DLL:** carved with Carve.ps1, no PLAY. SHA-256 0C6DB19F78767209010E89666B708662632D229E23AC8B44AC9D36048B4F78A7 (unchanged since 1.0.851).
- **Saves and GraphicsConfig (RT MAX):** unchanged (hashes before and after in `night-1129\backupB6k`).
- **PC state:** nothing running.
