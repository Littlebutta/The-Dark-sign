# Painted World grey block: the fog-volume file (.fvb) (slot 6h, 2026-11-30, offline)

**Result: the 5 fog boxes are Elden Ring's own fog volumes for map m19_70_00_00. They are in the vanilla file `/map/m19/m19_70_00_00/m19_70_00_00_0000.fvb.dcx`. The mod does not replace that file, so the game still loads it under the ported Painted World.** They are not the Royal Colosseum's: vanilla m45_00 has no .fvb at all.

Nothing was run except a read-only `DarkSignPorter extract ER` of two vanilla files into `Work\extract\ER` and a string search of `eldenring.exe` (read only). No game, no rebuild, no porter port run, no installed files changed.
Note: while I worked, a launcher PLAY rebuild was running (DarkSignPorter started 14:57, not by me). `Mods\ER\map` was mid-wipe (mapstudio empty), so the installed-file list below comes from the porter source plus the archive index, not from a finished mod folder.

## 1. Where .fvb files are
- **Installed (`TheDarkSign\Mods\ER`): none** (searched every folder, `*fvb*`). The porter source writes no .fvb either: the only mention is a comment in `Maps\NewIdFiles.cs`.
- **Vanilla Elden Ring: 55** (archive index `Work\index\ER.tsv`, 2026-10-30), all named `/map/mAA/mAA_BB_CC_DD/mAA_BB_CC_DD_NNNN.fvb.dcx`. Base game in Data2, Shadow of the Erdtree in DLC. Examples: m10_00 (362 B compressed / 488 B raw), m19_00 (344 / 504), **m19_70 (435 / 848)**, m60_00_00_99 (4001), m61_00_00_99 (7105). Extracted: `Work\extract\ER\map\m19\m19_70_00_00\m19_70_00_00_0000.fvb` and `...\m19_00_00_00\m19_00_00_00_0000.fvb` (m10_00's was already there).
- **No vanilla .fvb for the colosseums m45_00, m45_01, m45_02**, so NewIdFiles has no .fvb to copy from the template.

## 2. Decoded m19_70_00_00_0000.fvb (848 bytes, 5 entries)
Layout (worked out from m19_70, m19_00 and m10_00; field names are mine):
- **Header 0x00:** u32 1, u32 1, **u32 entryCount** (5), u32 entry-table offset relative to 0x3C (0x134, so entries start at 0x170), u32 0, **u32 entrySize = 0x60**, then zero padding to 0x3C.
- **Name table at 0x3C:** records each holding a UTF-16 name plus u32 links (offsets relative to 0x3C) and 0xFFFFFFFF terminators. Names: `Fog_Box_遠景_191_001`, `Fog_Box_遠景_191_002`, `Fog_Box_192`, `Fog_Box190…`, `Fog_Box_遠景_191_000` (遠景 = distant view). In m10_00 the names are `Fog_エンバラ下水` etc.
- **Entry (0x60 bytes):** 16-byte GUID; +0x10 u32 name-table offset; 2×u32 0; +0x1C u32 1; **+0x20 u32 fog-param id** (190/191/192); 3×u32 0; **+0x30 float3 position**; u32 0; **+0x40 float rotation Y (radians)**; u32 0; **+0x48 float3 half extents**; +0x54 u32 1; +0x58 u32 name-table offset; u32 0.

The 5 entries against the RenderDoc boxes (render centre = file position + (240, -56, 224), the same offset as the sky dome's mWorld in the capture):
| entry | param id | file position | rot Y | half extents | RenderDoc box | render centre (computed = captured) |
|---|---|---|---|---|---|---|
| 1 @0x170 | 191 | 252.14, 14.72, -509.04 | -0.6545 (-37.5 deg) | 37.5, 250, 114 | C | 492.1, -41.3, -285.0 |
| 2 @0x1D0 | 191 | 75.45, 14.72, -644.62 | -0.6545 | 37.5, 250, 117 | D | 315.5, -41.3, -420.6 |
| 3 @0x230 | 192 | 236.38, 14.72, -676.76 | -0.6545 | 152.14, 240.53, 35.18 | B | 476.4, -41.3, -452.8 |
| 4 @0x290 | 190 | 96.91, 78.90, -493.84 | -0.6545 | 35, 18, 30 | E | 336.9, 22.9, -269.8 |
| 5 @0x2F0 | 191 | 258.71, 14.72, -705.85 | -0.6545 | 130, 250, 46.875 | A | 498.7, -41.3, -481.9 |
All 12 half-extent numbers and all 5 centres match exactly. The rotation matches the capture's mWorld (rows 103.136/79.139 = 130 x cos/sin 37.5 deg). The camera fits as well: render (-2.7, 25.5, -3.6) minus the offset gives file x/z (-242.7, -227.6), next to the F1 start (-240, 27, -230). The perlin threshold -0.5, density 1, etc. are not in the .fvb. They come from the fog param ids 190/191/192 (a fog-volume param; not in the regulation Paramdex defs; probably the map's gparam, not checked).

## 3. Which ported slots carry an .fvb
- Ported Elden Ring IDs: m19_70 (Painted World), m45_00..05 (colosseum slots), legacy m11_70/m11_72, and m11_73/m38_10..15 (envmap folders present).
- Vanilla .fvb exists **only for m19_70** among them. m45_xx, m11_70, m11_71 and m11_72 have none; m11_73 and m38_xx are not in the vanilla index.
- So **the Painted World is the only ported map that shows a vanilla fog volume**, and it is m19_70's own, not a copy of the colosseum's. Nothing to compare byte for byte with m45_00, because m45_00 has no .fvb.
- Why it survives (porter source, `Work\src-eg5`): the Painted World slot is Host m45_00 (DS3) -> Er m19_70, template m45_00 (`MapId.cs:100`). `NewIdFiles.Copy` copies the template's per-map files under m19_70. Any **vanilla m19_70 file the template does not have is left in place**, and the game reads it from the base archives. Checked against the index, vanilla m19_70's kinds not covered by m45_00 are **only `m19_70_00_00_0000.fvb.dcx`** (and the m19_70 gparams, which the port writes itself). The same check for m11_72 would leave its `relationinfobnd` and `envmap_*_high_01` files, but that slot is no longer used.

## 4. How the game finds the file, and whether it can be missing
- `eldenring.exe` (read-only string search) has `map:/%s/%s/%s_%04d.fvb` and `map_dlc2:/%s/%s/%s_%04d.fvb`, plus class `CS::FvbFileCap`. That is `map:/mAA/mAA_BB_CC_DD/mAA_BB_CC_DD_NNNN.fvb(.dcx)`. NNNN is a 4-digit index: m31_06 ships 0000 and 0002, and the m12_09 folder also holds an m12_08_…_0000.fvb.
- **A missing .fvb is normal.** In the index, 81 of the 132 non-overworld maps with a layout have no .fvb in their folder. That includes every catacomb and cave (m30_00..20, m31_00..22 except m31_06, m32_00/01/04/07), the colosseums m45_00..02, m11_70..72, m40_02, m42_01 and all `_99` variants. Those maps load fine, so the game does not wait for the file.
- A mod package can't delete a base-game file, though. To remove these fog boxes, `Mods\ER` has to provide its own `map\m19\m19_70_00_00\m19_70_00_00_0000.fvb.dcx`. That could be one with 0 entries (header only; untested in game), or the 5 entries with their extents zeroed (also untested).
- DS3 has no .fvb files (0 in `Work\index\DS3.tsv`), so there is no DS3 fog volume to port in its place.

## Systemic fix (proposal, not done)
Wherever a slot reuses a map ID Elden Ring already ships, the port should override every vanilla per-map file under that ID that it doesn't write or copy itself. For .fvb, write an empty one (count 0). The list can come from the archive index, as in section 3: for m19_70 today that is only the .fvb. An in-game check is needed first to confirm that a 0-entry .fvb loads (or else use zero-extent entries).
