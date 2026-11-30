# Content build 1.0.857 (slot 6i, 2026-11-30)

**Installed:** content build 1.0.857, launcher-v1.0.857, built from main **01fdfbf**. It includes:
- #387: no waiting on DS3 player animations that end in a held pose (the Fire Keeper kneel).
- 47c9a94: DS3's own cancel / super-armour windows (Demon Prince revival).
- 01fdfbf: the run start is kept out of boss fight start areas (the Dreg Heap arrival).

Origin/main was fetched right before the start; 01fdfbf was the head.
- The launcher shows `v1.0.857` and "content build 1.0.857", mod code 5BFE1989 (regulation SHA-256 5BFE19898DF96065...).
- Route: launcher self-update 1.0.851 -> 1.0.857, then **Rebuild content** through UI Automation. PLAY was never pressed. No game focus was needed while the Windows Security prompt was up.
- Timing: started 19:17:41Z, finished 20:33:46Z. Weapons 19:19, maps 1:16:05, 76.1 min in all.

## Verification
- **Weapons validator:** 298 errors, 0 warnings, the same as 1.0.851:
  - 272 sound events missing from cs_main.bnk
  - 12 + 11 player animation files missing
  - 3 bad event times

  Effects left out: 2 conversion failures (700014, 738204), 2 with no Elden Ring material, 52 with no DS3 file.
- **Maps:** 16 maps, 0 ERROR, **59 WARN** (58 in 1.0.851).
  - The new one: `m11_70_00_00: the nearest collision part is 265 m from the run start`.
  - The Dreg Heap run start moved, as 01fdfbf intends, from the boss floor (176.75, -325.02, 65.52) to the top bonfire's spawn point (62.54, 214.6, 257.78) = DS3's 5000971 by the first bonfire.
  - The 265 m warning is the port check's distance to the nearest collision *part position* (a part's origin, not its mesh), the same kind as 7 other maps. **A first warp there should check that the player lands on ground.**
  - Still there from 1.0.851: "event(s) started that the script doesn't have" for m38_15 (45005829) and m11_70 (1038291022).
- **Mods\ER:** event 18, cutscene 75, darksign_bonfires 78, darksign_music 52, map 7637 (mapstudio 19), as before.
- **Test-menu DLL:** carved from the 1.0.857 launcher with Carve.ps1, no PLAY. SHA-256 **0C6DB19F78767209010E89666B708662632D229E23AC8B44AC9D36048B4F78A7** (1,148,928 B). It is byte-identical to 1.0.851's: this launcher's test menu didn't change. The copy taken before is in `night-1129\backupB6i`.
- **Saves and GraphicsConfig (RT MAX):** hashed before and after the build (`night-1129\backupB6i\hashes.txt`), unchanged.
- **PC state:** game, launcher, porter, me3 and F7Block are not running.
