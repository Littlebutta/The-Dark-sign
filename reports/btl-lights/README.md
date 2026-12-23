# How Elden Ring makes and draws map lamps (.btl), and why ported DS3 lamps never show

Written 2026-12-23 for the thread "Make DS3 map lamps light rooms". Elden Ring 1.16 eldenring.exe (MD5 47014bd5...),
Ghidra 12.2 headless without auto-analysis. All addresses are RVAs (add 0x140000000 for Ghidra's image base).
Decompiled C is in `c/` (26 functions, one file each) and the call tree is in `tree/tree*.txt` (one per Ghidra pass).

Credit: the .btl reader address (0x1419F8E20) and light maker (0x141A29690) came from Smithbox (vawser), its
LightGameReader notes. File fields are named as SoulsFormats (SoulsFormatsNEXT) names them.

## Short answer

1. **Ported lamps ARE loaded and made.** The game's light manager holds every lamp of a ported slot's .btl
   (memory read in game, ER-fo1 build): High Wall m45_01 184 (the whole file), Irithyll Dungeon m38_12 263 and
   m38_11 523, Firelink m45_00 44. Their positions are right: they sit in the same player-relative frame as the
   effect lights that do draw.
2. **They all land in the manager's second list (+0x38)**, which the frame never draws as live lights. Effect lights
   (which do draw) sit in the first list (+0x18).
3. **The list comes from the record's UnkC0 byte 0** (light +0xE0 = record +0xC0; 0 -> list +0x18, else +0x38, in the
   register function 0x1A29480). The port writes UnkC0 = 01-01-00-01 for every lamp. DS3's own files have
   00-00-00-00 for all 2,418 lamps of the 17 ported maps (`ds3-lamp-unkc0.tsv`).
4. **In Elden Ring, 01-01-00-01 marks a bake-only "Static:" lamp.** Makar's arena (m39_20) has 193 lamps: all 114 with
   UnkC0[0] = 1 are named `Static:Light_...` and are copies of live lamps (`touch_R_030` vs `FakeLight_touch_R_063`);
   the 79 live lamps have 00-01-00-00 (50) or 00-00-00-00 (29). See `m39_20-live-vs-baked.md`.
   This also explains the 12-22 control test: the six Makar lamps moved into a ported slot were bake-only ones.
5. **In game, UnkC0 00-01-00-00 (PR #513's bytes) makes the lamps draw.** Every lamp of the six changed slots moves
   to list +0x18 (list +0x38 empty there), and the rooms gain DS3's cool fill light. With the falloff fix (#512, now
   on main), player-masked gaps to DS3 over the 6 spots drop from R/G .097, B/G .110, p50 9.6 to R/G .074,
   B/G .090, p50 8.6, with no brightness bias (+0.2). Details in "In-game test" below.

## In-game test (2026-12-23, 11:05-11:40 local)

Overlay of ER-rv3 (main a18e3bc, lightmaps off, as on main) with the six slots' lamp files (m45_00, m45_01, m45_04,
m45_05, m38_12, m38_15) rewritten with UnkC0 00-01-00-00 (`lvtest unkc0`; nothing else changed), the same thing
PR #513 writes. Two game starts: DYN (lamps only) and P25DYN (lamps plus the effect-light falloff fix, the effect
binder that #512 merged). Seven spots, four headings each (`Work\loop\RunDyn.ps1`). Shots in `erref\dyn-DYN`,
`erref\dyn-P25DYN`; light dumps `lights-<id>.txt` there.

**Lists.** With the new bytes, list +0x38 holds 0 lamps at every changed slot (High Wall: list +0x18 316 lights incl.
the 184 lamps; Firelink 323 incl. 44; Farron 87 incl. 63; Cathedral 506/458 incl. 80; Kiln 21 incl. 15). At Irithyll
Dungeon the unchanged neighbour m38_11 keeps its 523 lamps in +0x38, the changed m38_12's 263 moved.

**Numbers** (`dyn-numbers-mask.txt`, `dyn-numbers-full.txt`; LookScore, player-masked, mean absolute gap to DS3):

| build (6 spots, 24 shots) | p50 gap | R/G gap | B/G gap | p50 bias | R/G bias | B/G bias |
|---|---|---|---|---|---|---|
| main before #512 (rv3) | 10.1 | .204 | .138 | +6.2 | +.178 | -.102 |
| main + falloff fix (fo1, = main now) | 9.6 | .097 | .110 | -0.8 | +.062 | -.015 |
| lamps only (DYN) | 8.7 | .175 | .129 | +6.6 | +.159 | -.092 |
| **lamps + falloff fix (P25DYN)** | **8.6** | **.074** | **.090** | **+0.2** | **+.015** | **+.004** |

Full frame: P25DYN R/G .079, B/G .082, p50 9.2 (fo1 .100 / .097 / 9.8). With Irithyll Dungeon (7 spots, 28
shots): P25DYN p50 7.7, R/G .068, B/G .084.

Per spot, mean of 4 headings, masked (p50 / R/G / B/G):

| spot | DS3 | before (fo1) | after (P25DYN) |
|---|---|---|---|
| Firelink 4001950 | 16.4 / .91 / 1.19 | 22.7 / 1.02 / 1.11 | 24.8 / 1.00 / 1.13 |
| Farron 3301953 | 21.3 / .88 / 1.16 | 15.0 / 1.11 / 1.01 | **21.4 / .98 / 1.06** |
| Kiln 4101950 | 5.3 / 1.04 / 1.25 | 5.8 / 1.14 / 1.48 | 5.8 / 1.10 / 1.47 |
| High Wall 3001950 | 80.3 / 1.05 / .83 | 76.2 / .99 / .89 | 71.2 / .98 / .90 |
| Cleansing Chapel 3501950 | 24.1 / .97 / 1.28 | 38.9 / .93 / 1.17 | 39.5 / .88 / 1.20 |
| Rosaria 3501952 | 49.4 / .90 / 1.22 | 33.5 / .93 / 1.19 | 35.2 / .90 / 1.21 |
| Irithyll Dungeon 3901950 | 15.3 / .94 / .97 | 8.5 / 1.02 / .83 (rv3) | **14.4 / .95 / .94** |

Sheets (`sheets/<id>.jpg`): DS3 | BEFORE (main + falloff fix; Irithyll Dungeon: main before #512) | AFTER (+ live
lamps), one row per heading. Farron and Irithyll Dungeon show the clearest change: blue-grey fill on the walls and
pillars where the port was near black. The Chapel stays too bright and Rosaria too dark (not lamp-related).

## The chain (load to registration)

| Step | RVA | What it does | Conditions found |
|---|---|---|---|
| Resource request | 0x666B40 -> 0x7218D0 -> 0xE06310 | builds `map:/%s/%s/%s_%04d.btl` (or `map_dlc2:`) for ANY map id; handle kept at map +0x170 | none on the map id |
| Load hook | 0x204550 -> 0x19F8E20 | the .btl reader: pointer fix-ups only | size/version switch (<2.1 0x88, version 18 0xC8, ...) |
| Map step | 0x72C9B0 | decides when a loaded map makes its lamps | map+0xB8 set; map+0x48 set; global 0x67A380 ([0x3D709A8]+0xDAE / +0xDB4) is 0; open-world LOD nibble 0 (areas 50-88 only); map+0x40 == 0 or map+0x41 == 0 |
| Step callers | 0x723EC0, 0x733290, 0x7334B0 | the last two find a per-area handler in the singleton [0x3D713B0] | areas present in game: 10 11 12 13 14 15 16 18 19 20 21 22 25 28 30 31 32 34 35 38 39 40 41 42 43 45 49 60 61 62 70 80 88 (38 and 45 are there: not a gate) |
| Map lamps | 0x72ED70 (map+0x88 btl, data +0xA0) / 0x72FE60 (indexed btl) | hands each record to the maker | none per record |
| Light maker | 0x1A29690 | manager = [[0x47F67C8]+0xC518]; name = map name + index; mask param {1,1}, bit 0x80 from record +0xA1 | version 18 branch: every type 0/1 record becomes a light, no skips |
| Point / spot | 0x1A2C040 / 0x1A2C260 | fill the light | - |
| Register | 0x1A29480 -> vector push 0x1A2CD10 | **light +0xE0 = record +0xC0 picks the list**: 0 -> mgr+0x18, else mgr+0x38 | UnkC0 byte 0 |
| Unload | 0x730220 | removes lights by map name | - |

Light fields seen: +0x10C = 1 for .btl lamps (0 for effect lights); +0xE0 list flag; +0xB4/+0xB0 from record
+0xA2/+0xA3; colour +0x70; radius +0x9C; 4x4 matrix +0x150.

Not found: the per-frame gather/cull. The 22 functions that read the manager (+0xC518, list in
`c518-funcs.txt`, decompiled in btl-lights5) are creation and removal helpers only. Given the
Static/live split below, list +0x38 is most likely the bake list that the runtime never draws.

## In-game memory proof (ertool `lights`, ER-fo1 = main + falloff fix)

| Spot | Map | Lamps made (list +0x38) | File |
|---|---|---|---|
| High Wall | m45_01_00_00_0000 | 184 | 184 |
| Irithyll Dungeon | m38_12_00_00_0000 | 263 | 263 |
| Irithyll Dungeon | m38_11_00_00_0000 | 523 | - |
| Firelink | m45_00_00_00_0000 | 44 | 44 |

Raw fields, first m38_12 lamp vs an effect light: both have the identity matrix at +0x150; +0xE0 = 0 1 1 0 for both;
the lamp has +0x10C = 1 and mask 0x100000001, the effect light 0 and 0x10000003F. Position: the lamp's +0x190 is
(-65.85, -91.65, 223.83) = record position (78.15, -411.65, -656.17) minus the player's chunk origin (144, -320, -880),
the same frame as the effect lights (-20.28, -5.62, -5.82). So positions are right; the earlier "wrong space" lead is
closed.

## m39_20 live vs bake-only lamps (vanilla Elden Ring)

From `m39_20-live-vs-baked.md`:

| field | live, UnkC0[0] = 0 (79) | bake-only, UnkC0[0] = 1 (114) |
|---|---|---|
| UnkC0 | 00-01-00-00: 50; 00-00-00-00: 29 | 01-01-00-01: 114 |
| name | FakeLight_..., Spot_..., others (no prefix) | all `Static:Light_...` |
| UnkC4 (view distance) | 40: 46; 160: 31; 80: 2 | 160: 65; 40: 49 |
| UnkD0 | 0: 42; 1: 31; 8: 5; 10: 1 | 1: 65; 0: 49 |
| CastShadows | True: 5; False: 74 | False: 114 |
| Type | Point 73, Spot 6 | Point 114 |
| UnkC8, UnkCC, UnkD8, UnkE0, UnkE4, UnkA0 | 1, 1, 0.2, 0, 1, 00-00-02-00 (all) | same |

So only UnkC0 (and the name) split the two kinds; UnkC4, UnkD0 and the rest overlap. The port writes UnkC4 20 and
UnkD0 0 (ported m38_12); both values occur, or are near values that occur, on live lamps.

## Tools

- `Work\loop\tools\ertool`: `lights [filter|*] [max] [raw]` walks the manager's two lists and prints each map's lamps
  (name, colour, mask, +0x10C, list); `areas` lists the per-area handlers.
- `Work\loop\tools\ErRef.ps1`: with `$env:ERREF_LIGHTS = "*"` each spot also writes `lights-<id>.txt`.
- `Work\loop\tools\lvtest`: `fields <btl|er:path>`, `unkc0 <in> <out> <hex>` (sets every lamp's UnkC0),
  `ds3c0 <maps>` (DS3's own lamp bytes).
- `Work\ghidra\scripts`: `CallTree.java` (callees from the decompiler's CALL ops, callers from an E8/E9 scan with .pdata
  starts), `Refs.java` (string and RIP-relative references), `DecompileList.java`.
