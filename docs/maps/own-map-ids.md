# Loading the DS3 maps under their own map IDs

**Answered again 2026-11-19 (see "Third look" at the end): the executable does not keep a list of allowed map IDs.**
It builds its map table at boot from the map registry, in fixed-size arrays. The m50 probe crashed the boot because
area numbers 50-88 are open-world areas and the game has room for exactly the six it ships, not because m50 is
unknown. New blocks of dungeon areas the game already has fit, within the arrays' sizes, and the porter now adds them
to port the rest of DS3 (`MapSlots.WorldSlots`, `MapRegistry.Write`). The sections
before "Third look" are the history.

Devin's question (2026-11-08): would the ported maps load better as their own maps, instead of taking over the
colosseum arenas (m45_00-02) and their names and logic? This note is the assessment and the plan. It is written
before any rewrite; the decisive facts come from one in-game test described below.

## What is in place already

The porter has had both methods since PR #46 and #56:

- **A (default): colosseum slots.** Cemetery of Ash -> m45_00, High Wall -> m45_01, Undead Settlement -> m45_02,
  plus a **probe**: the Cemetery again under **m50_00_00_00**, a map ID Elden Ring doesn't ship, built from m45_00's
  file formats. The F1 menu's fourth warp (Ctrl+Shift+4, request flag 1039292203) goes there.
- **B: new map IDs.** Every DS3 map under its own new ID (m50_00, m51_00, m52_00), (no longer selectable: every option was removed on 2026-11-23).

So "load them as their own maps" needs no rewrite: the code exists, and the probe is the test of whether the game
accepts it. **The probe has never been warped to**: `dksign_testmenu.log` on Devin's PC (2026-11-08) shows the
flagcheck, two item gives and one "Start DS3 run" request, no warp request.

## What the game told us so far

The in-game flag check (dksign_testmenu.dll, run once a character loads) asks the game to keep one flag per block
the port uses. Result in Devin's 2026-11-08 log:

| Blocks | Result |
|---|---|
| 45000-45029 (the three colosseum slots' map flags) | kept, except 45006, 45016, 45026 |
| 50000-50009 (the m50 probe's map flags) | **all MISSING: "the game has no such block"** |
| 1030290, 1039290, 1039292 (JortPob-style sea-tile flags) | kept |

So the game keeps no flags for a map it doesn't know, and today it doesn't know m50. The map check of the same build
also printed the first bytes of Elden Ring's flag allocation lists, which turned out to be **plain text**:

```
legacymap.eventflagalloclist.dcx         ...\r\n0,m10_00_00_00,0\r\n1,m10_01_00_00,...
openmap.eventflagalloclist.dcx           ...\r\n200,m60_41_38_00,...
openmap_dlc02.eventflagalloclist.dcx     ...\r\n350,m61_53_46_...
```

One line per map, `index,mAA_BB_CC_DD,type`, numbered across the four files. That is the first concrete hook for a
new map ID: a map gets flag blocks by being listed. `FlagAlloc.WriteForNewIds` (this PR) now adds a line for every
new-ID slot of a build (the m50 probe included), copied from its template's line, and the map check reads the lists
properly instead of scanning them for binary values (its nine "format unconfirmed" warnings were noise).

Whether the game also **loads** a map it doesn't list is a separate question. Every map the game ships has a block
in its world tables; the flag check suggests those tables are built from data files the mod can extend, but the
warp is the only proof. The crashes seen so far don't bear on it: the 1.0.217 map crash was 6530 map piece meshes
pointing at a bone that doesn't exist, plus 15 collisions dropped by a threading bug (PR #90). Both would crash the
same way under any map ID.

## How other modders do it (RULE 3)

- **JortPob** (infernoplus, the Morrowind port) reuses existing IDs: it rebuilds Elden Ring's own m60 open-world
  tiles and keeps its saved flags in the empty sea tiles along the bottom edge of the world. It adds no map ID.
  Its flag layout is what our run and global flags already follow (CREDITS.md).
- **Dark Souls III**: the Souls Modding map list marks m36_00 "God Grave (Cut)" as an ID the game ships with no
  content; IDs like that are the community's home for extra maps. No DS3 mod loading an unshipped ID was found either.
- No published Elden Ring mod was found that loads a brand-new legacy map ID. Map for Goblins' notes and libER
  document the world structures but say nothing about adding maps. The Souls Modding Elden Ring map list names
  three maps with "Unknown" contents (m11_70, m11_72, m19_70): IDs the game ships and single-player never visits,
  candidate slots if new IDs turn out not to load.
- **Seamless Co-op** (ersc-docs) asks only that every player run the same mods and the same regulation; nothing
  about map IDs. Players on a map the game doesn't ship is untested with it, which is one more reason to prove the
  probe before moving every map.

## What each method costs

| | A: colosseum slots | B: own map IDs |
|---|---|---|
| Proven to load | the warp happens and the load reached the map (crashed on content, since fixed) | unknown until the probe |
| Flags | kept (blocks exist) | kept once the map is in the allocation list (this PR) |
| Leftover host files | the arena's `.nva`, `.mfr`, `.btl` lights, envmaps, `breakgeom`, `onav` still describe the colosseum; WorldMapLegacyConvParam and any arena-specific engine behaviour come along | none: the map starts clean; anything the game requires per map (and we don't write) is simply absent |
| Slots | 3 arenas, then "Unknown" IDs m11_70/m11_72/m19_70, then sea tiles the JortPob way | one per DS3 map, no limit |
| Locked save | Rescue save loads the vanilla arena under the same ID | nothing to fall back to; a save left in a crashing new-ID map needs the save file edited |
| Co-op | map IDs every client knows | untested |

## First probe result (1.0.230, 2026-11-08)

Devin pressed Ctrl+Shift+4 on a throwaway character: **endless loading screen, no crash**. The me3 log of that
launch shows the game asking for none of the m50 files (it did ask for the m45 ones in the launches before), and
the build log shows the flag-allocation line was never written: `m45_00_00_00 (the template of m50_00_00_00) is in
no flag allocation list`. Reading the lists out of the game archives (porter `extract`) explained both:

- **`/map/worldmsblist.worldloadlistlist.dcx`** (plus `_dlc01`, `_dlc02`) is Elden Ring's **map registry**: plain
  text, one `map:/MapStudio/mAA_BB_CC_DD.msb ` line per map (trailing space; `,testmap=1` on test maps). Every map
  the game ships is in it, m45_00-02 included, and so are IDs with no files (m11_70, m19_70, test maps m70, m80,
  m88). m50 was not. An unlisted map is never looked up, which is the loading screen Devin saw.
- The **flag allocation lists** do not name the colosseums at all (83 legacy maps, m17 and m34_12 among them, no
  m45), yet the game keeps the colosseums' flags. So the registry decides a map's flag blocks too, and the allocation
  lists mean something else (open-world tiles carry types 1 and 2). PR #93's "add a line" fix was aimed at the wrong
  file; it now only mirrors the template (no line when the template has none).

**Attempt 2 (PR #95; it crashed the boot, see "Second probe result")** registered a new-ID slot the way the game's own maps are set up: a registry line
(`MapRegistry.WriteForNewIds`), the template's per-map files the port doesn't write (f-collision binder, mfr, nva,
btl, ivinfo binders, breakgeom, onav, draw params) copied under the new ID with binder entry names renamed
(`NewIdFiles.Copy`), and the map check fails a slot that isn't registered. If the m50 warp still doesn't load after
this, the game keeps a map table in the executable as well, and own map IDs stop here under RULE 2: the remaining
slots then come from IDs the registry already names and single-player never visits (m11_70, m11_72, m19_70, the
m70/m80/m88 test maps) or from sea tiles.

## Second probe result (1.0.238, 2026-11-09): the registry line crashes the boot

Devin's two launches of 1.0.238 (10:49 and 10:50 local, a fresh character on the second) crashed before any
character or map loaded. The me3 logs end on the last file the game asked for: `map\worldmsblist.worldloadlistlist.dcx`,
the registry copy with the m50 line. The 1.0.230 log, with no registry override, goes straight on from
`chr\c0000.behbnd.dcx` to `event\common_func.emevd.dcx`. The crash dumps (`%LOCALAPPDATA%\CrashDumps\eldenring.exe.3716.dmp`
and `.5620.dmp`, read with `Porter/tools/parse_minidump.py`) agree with each other:

| | |
|---|---|
| Exception | access violation reading address **0xC0**, `rax = 0` |
| Site | eldenring.exe+**0xAED000**, called straight from the task runner (+0x1ED97EE) |
| Code before the site | `mov rax,[rcx]; mov rdx,rsi; call [rax+0xC0]` on the object at big-manager+0xB3630 |

That is a virtual call through a null vtable: the per-map entry the registry line told the game to use was never
constructed, because the executable's own table of maps doesn't have m50. So Elden Ring knows its map IDs from the
executable, and the registry only selects among them: an ID outside the table crashes the boot when registered and
never loads when not. The porter therefore:

- builds no probe by default (`MapSlots.Colosseums` is the three arenas),
- never writes `worldmsblist*.worldloadlistlist.dcx`; a full `port-maps` run deletes the copy an older build left,
  and `map-validate` fails if one is still in the mod folder,
- skips any slot whose ID the shipped registry doesn't name (a `SKIPPED` line in the report),
- gives map-slots B registered, never-visited IDs instead of m50-m52: **m11_70, m11_72, m19_70** (the Souls Modding
  map list's "Unknown" maps). The template's per-map files and flag-list lines are copied under them as before.
  Whether the executable's table has anything odd for those three IDs is untested; the m70/m80/m88 `testmap=1`
  IDs and the sea tiles are the next candidates if it does.
- (2026-11-12) The three are not file-less: the archive index lists a layout, map pieces, collision, navmesh, envmaps
  and lights for each. The Painted World of Ariandel now uses m19_70 by default (template m45_00), the first of these
  IDs to be built for the default run.

The second crash of the day was then not the map-load crash at all: the Cemetery and High Wall loads (PR #98's
motion-properties fix) are untested on 1.0.238 and later, because the game never got that far.

## Recommendation (2026-11-08, superseded above)

Don't rewrite anything yet. Decide with one test, on a **throwaway character** (a save stuck on the loading screen
is deleted, not rescued), in the next playtest build:

1. Load the throwaway character, wait for the pre-flight's flagcheck lines. If block 50000 now reads **ok**, the
   registry is also what allocates a map's flags.
2. Press **Ctrl+Shift+4** (warp to "Cemetery of Ash (new map ID test)"). Three outcomes:
   - **Loads and looks like the Cemetery:** switch the default to method B (one line in `MapSlots.All`), give every
     DS3 map its own ID, and drop the colosseum handling (Rescue save, empty arena scripts). Also extend Rescue save
     to a new-ID save: write a tiny valid map under that ID for one launch.
   - **Endless loading again:** the executable gates map IDs too. Stay on A, and take the extra slots from IDs the
     registry names: first the three "Unknown" maps and the test maps, then sea tiles.
   - **Crash:** send the Save test report; the crash offset says whether it died in map lookup (ID refused) or in
     content (same bugs as the colosseum slot, which then say nothing about IDs).
3. Whatever the outcome, keep fixing map content under the method that loads: those bugs are the same under both.

## Third look (2026-11-19): what the game really keeps

Devin asked for every DS3 map, loaded and joined like DS3. That needs about a dozen more map IDs than the
colosseums and the three spare IDs give, so the 1.0.238 crash was read again, this time in the executable itself
(Devin's eldenring.exe 2.7.2, disassembled with capstone; struct names from vswarte/fromsoftware-rs,
`crates/eldenring/src/cs/field_area.rs`):

| What | Where (RVA) | Size | Vanilla use |
|---|---|---|---|
| Dungeon ("legacy") area entries, one per distinct area number | WorldInfo +0x10, filled by +0x66CE10 | 28 x 0x50 | 27 (m10-16, 18-22, 25, 28, 30-32, 34, 35, 38-43, 45, 49) |
| Block entries, one per registry line | +0x148 / +0xB790 | 192 x 0xE0 | 111 |
| Open-world grid area entries, one per area number 50-88 | +0x20 / +0xB780, filled by +0x66D0A0 | 6 x 0xF80 | 6 (m60, m61, m62, m70, m80, m88) |
| Base list's dungeon IDs ("is a base game map", +0x621EF0) | WorldRes +0xB31D8, filled by +0x66C4D0 | 96 x 4, DL_PANIC past 0x60 | 90 |

The area/grid split is `area - 50 <= 38` (+0x662270, +0x66C709). None of the fill loops checks the array sizes. The
m50 line made a seventh grid area: its 0xF80-byte entry was written past the end of the grid array, over the object
at owner+0xB3630 (the crash function +0xAECFC0 calls `[rcx+0xB3630]->vtable[0xC0/8]`), so its vtable was zero and the
call read address 0xC0. That is exactly the 1.0.238 dump. The endless loading of 1.0.230 was simply the unlisted ID.

So a new map needs an area number below 50 (or above 88), and the totals must stay within 28 areas, 192 blocks and
96 base-list dungeon lines. The porter adds new blocks of areas the game already has:

| DS3 | Elden Ring | How it is listed |
|---|---|---|
| m30_01 Lothric Castle | m45_03 | added (shares m45's texture binder with the High Wall) |
| m33_00 Road of Sacrifices / Farron Keep | m45_04 | added |
| m35_00 Cathedral of the Deep | m45_05 | added |
| m38_00 Catacombs of Carthus / Smouldering Lake | m38_10 | listed by the game (a test map, `testmap=1`) |
| m37_00 Irithyll of the Boreal Valley | m38_11 | listed (test map) |
| m39_00 Irithyll Dungeon | m38_12 | listed (test map) |
| m34_01 Grand Archives | m38_13 | added |
| m32_00 Archdragon Peak | m38_14 | added |
| m41_00 Kiln of the First Flame | m38_15 | added |
| m50_00 The Dreg Heap | m11_70 | listed, never visited |
| m51_00 The Ringed City | m11_72 | listed, never visited |
| m51_01 Filianore's Rest | m11_73 | added to the **dlc02** list (2026-11-29): the six free base-list lines are used |

All of them are built from m45_00's formats and side files, like the Painted World in m19_70. `MapRegistry.Write`
writes the base list with the added lines (and, once its 96 dungeon lines are full, the Shadow of the Erdtree list
`worldmsblist_dlc02`, which fills the same area and block arrays but not the 96-entry base-map array, so a line
there costs one block of 192; its maps count as DLC maps), compressed like the game's copy; `map-validate` fails a mod list that
names a new open-world area or goes past an array. Untested in game. What `testmap=1` changes for m38_10-12 is not
known. If the boot crashes with this build, read the dump:
a crash at +0xAED000 again means an array is fuller than counted here.

**Joining the maps.** DS3 places every map in one world space: each map's parts carry its MSB MapOffset (m31 at
50, -155, -580 turned -156 degrees), and a connect collision names the neighbour whose parts lie right there. The port
keeps every part's DS3 position, so ported neighbours are already in the same space, and connect collisions to any
ported map are kept (`MsbPort`). Elden Ring lists linked legacy maps in WorldMapLegacyConvParam with one point in each
map's coordinates; maps built in one space have the same point on both sides (Leyndell and the Shunning-Grounds, rows
12 and 110). `MapLinks` adds such a pair of rows for every two ported maps a DS3 connect collision joins (rows 9000+).

## Fourth look (2026-11-20): the game's own link rows for the test maps

Elden Ring's WorldMapLegacyConvParam ships rows 234 (m38_10 at 0,0,-416 = m38_11 at 0,0,256) and 235 (m38_11 at
0,0,-160 = m38_12 at 0,0,256) for its test maps, the IDs the Catacombs, Irithyll and Irithyll Dungeon use. They come
before the port's rows (9000+) and put the maps hundreds of metres apart, where DS3 has them in one space. The
1.0.53x playtest walked from the Catacombs into Irithyll (game file log: m38_11 loaded without a warp) and found
Irithyll's geometry "totally broken". `MapLinks.WriteRows` now takes out every vanilla row that names a map ID the
port fills. The same log shows the joins themselves work: Lothric Castle, the Grand Archives and Road of Sacrifices
were all loaded as neighbours, without a warp.
