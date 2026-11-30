# Content build 1.0.851 (slot 6b, 2026-11-30)

**Installed:** content build 1.0.851, launcher-v1.0.851, built from main **5bc594a** (#386; includes #381, #382, #384, #385, #386 and the earlier #383). Origin/main was fetched right before the start and 5bc594a was the head. The launcher shows `v1.0.851` and "content build 1.0.851", mod code 0C5E6A7F. Build id 8880AE49...95367.

Route: launcher self-update (1.0.839 -> 1.0.851), then **Rebuild content** (PLAY was never pressed).
Started 17:03:58Z, finished 18:18:24Z. Weapons 17:58, maps 1:14:26, 74.4 min in all.

## Verification
- **Weapons validator** (`Work\reports\validate-mod.txt`): **298 errors, 0 warnings** (309 on 1.0.824-1.0.839):
  - 272 Play_c sound events missing from cs_main.bnk (was 283).
  - 12 animation files that the animation track plays but no player animation binder has.
  - 11 more animation files no player animation binder has.
  - 3 bad event times.
- **Weapons step, otherwise the same as 1.0.839:** 0 of 286 weapon models failed, 4 of 454 armour models failed. Effects left out: 2 conversion failures (700014, 738204) and 2 with no Elden Ring material (300084, 300074).
- **Maps:** 16 maps ported, 0 ERROR, **58 WARN** (56 before). Both new lines are "event(s) started that the script doesn't have":
  - `m38_15_00_00: 45005829` (Kiln of the First Flame).
  - `m11_70_00_00: 1038291022` (**Dreg Heap**).
  - They are likely from #384 (event 0 starts the death events); worth a look before the next Dreg Heap test.
- **Mods\ER file counts:** event 18, cutscene 75, darksign_bonfires 78, darksign_music 52, map 7637 (mapstudio 19). The same as 1.0.839.
- **Dreg Heap in the content:**
  - `darksign_maps.tsv` row m50_00_00_00 -> m11_70_00_00 "The Dreg Heap".
  - `map\mapstudio\m11_70_00_00.msb.dcx` 192,624 B; `event\m11_70_00_00.emevd.dcx` 8,928 B.
  - Port checks OK: 3653 map pieces, 125 collisions, 187 enemies, 4021 regions; 4 enemies have no collision under them.
- **Test-menu DLL** (`Tools\Dlls\dksign_testmenu.dll`):
  - Carved from the 1.0.851 launcher exe with `Work\scratch\demon-1130\Carve.ps1`, no PLAY.
  - Old: 2026-11-30 07:50:48 local, 1,148,928 B, SHA-256 61DBCBC3...705A55FF (kept as `night-1129\backupB6\dksign_testmenu.dll.old`).
  - New: 1,148,928 B, SHA-256 **0C6DB19F78767209010E89666B708662632D229E23AC8B44AC9D36048B4F78A7**.
  - Contains 'mouse down at' and 'set request flag'.
  - Not changed: the launcher's embedded save-redirect DLL (SHA-256 9B6E9F00...) differs from the installed `dksign_saveredirect.dll` (9099470E...). It is refreshed on the next PLAY, or can be carved the same way (first MZ, 41,984 B).
- **Saves and GraphicsConfig (RT MAX):** hashed before (`night-1129\backupB6\hashes.txt`) and after, unchanged.
- **PC state:** game, launcher, porter, me3 and F7Block are not running.
