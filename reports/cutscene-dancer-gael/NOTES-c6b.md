# C6 rest, 1.0.886, testsave-mod, fresh game start (2026-12-01 06:31-06:43 local)
- **"no item" cause:** C6.ps1 clicked rowY-11 (the Ck +5/-11 offset). Rows are ~16 px apart, so the press landed in the gap above the Play button, or on the row above. The DLL logs "mouse down at x,y (on the menu, no item)". The same thing happened on the Midir Fight button in A4. Clicking at the button's centre (pass row+11) played every time. Not a DLL bug.
- s45_01_0000 (High Wall intro, 45 s): plays, lit, wyvern flight over the castle; one dark frame near the end (fade). Ends, control back at the High Wall bonfire. No teal/grey sheets, no T-poses.
- s45_01_0010 (Dancer, 47 s): plays; cathedral dark but lit; **the player's own body is visible in the room** (frame 11). Dancer rendered bright gold (frames 31-33). Ends, control back.
- s45_01_0040 (Oceiros, 53 s): plays, lit, subtitles show, no T-pose seen. Ends, control back.
- s11_73_0005 (Gael, Filianore's Rest): **flat grey void backdrop the whole cut** (no sky/terrain; Gael and soldiers float in grey). After it: **"YOU DIED"** in the grey void (god mode on), then respawn at The Ringed City. Audio peak 0.06-0.94 during 10-90 s (audible), 0.03 after.
- s45_04_0010 (Abyss Watchers, 46 s): plays, lit, fire sword fx fine. Ends, control back (Farron area). Audio peak 0.81-0.94 at 10-30 s, 0.3-0.4 after (fight music).
- Files: cutscene-end\r6\c6-s4501-00{00,10,40}-*, c6-s1173-0005-*, c6-s4504-0010-*, sheet-*.jpg, *-audio.txt
