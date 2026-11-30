# Grey tunnel walls: Mb2 lightmap-bake swap test, plan (rebuilt 2026-11-30 from the queue-6b live files, not run yet)

**Goal:** see in game whether DS3's baked lightmap can be carried by Elden Ring's two-layer blend shader
(`M[AMSN_V][Mb2]`), and which vertex channel drives the mix. Background: B-materials.md (the walls lose DS3's lightmap) and
C-er-shaders.md (no ER shader has a lightmap slot; only Mb2 varies a per-vertex weight).

## What was built (offline, from the live files of rebuild 6b (2026-11-30 11:18), which were only read)
Folder: `Work\scratch\grey-tunnels\mb2` (tools mirrored in `mb2/` on this branch; build log `mb2/build.log`, manifest
`mb2/manifest.tsv`).

**Template:** vanilla `m10_00_00_00_000004` mesh 16, matbin `m10_00_201` (`M[AMSN_V][Mb2]`).
- Layout: `Position | Normal UByte4 | Tangent UByte4 | VertexColor0 | VertexColor1 | UV0 Short2 | UV1 UByte4Norm`.
- The GX list (2 items) and layout are copied exactly.
- Samplers: AlbedoMap_0/1, NormalMap_0/1, `_BlendEdge`.

**Walls baked:** 15 meshes in 7 pieces, every `wall_block_001/005/010` mesh of
m004200, m004511, m004530, m004540, m004550, m004555, m004560.
- Each of these models is used by exactly one MSB part, so a per-vertex bake is exact.
- DS3 meshes are matched to port meshes by vertex count + positions (the port inserts extra meshes for blend layers).

| setting | value |
|---|---|
| layer 0 | the wall's albedo and normal (unchanged names) |
| layer 1 | `<albedo>_dk`: DS3's pixels Ã— 0.15, BC1 sRGB 1024, + `_l` low copy; same normal |
| blend edge | `dks_mb2_flat_edge`: 64Ã—64 BC1, flat 128 |
| matbins | `DKS_mb2_wall_block_001_a/005_a/010_a`, copies of `m10_00_201` with group UV params 1,1 and `g_DiffuseMapColor` 1,1,1, appended to a copy of the live allmaterial |
| mix per vertex | clamp((lum(dol_00) + lum(dol_01)) / 255 Ã— 2.0, 0, 1), bilinear at the vertex's DS3 lightmap UV (UV0 Short4 second pair). 1 = fully lit, 0 = dark. No btab atlas applies to these pieces. |

Mix values (per mesh, from the build log): mean 0.22-0.51, median 0.07-0.43, p90 0.68-1.
Typically 10-30 % of vertices are at 1 and 5-24 % at 0. Same spread as DS3's own wall lighting (B-materials.md).

## Variants (only the 7 map pieces differ; matbins and textures are shared)
| variant | channel carrying the mix | other channels |
|---|---|---|
| `A_c0rgb` (best guess) | VertexColor0 R=G=B = mix | VertexColor0 A 1, VertexColor1 = 1,0,0,1 (ER's usual), UV1/UV2 = 0 |
| `B_c0alpha` | VertexColor0 A = mix | VertexColor0 RGB 1, VertexColor1 1,0,0,1, UVs 0 |
| `C_uv1` | UV1.U (8-bit blend UV) = mix | VertexColor0 1,1,1,1, VertexColor1 1,0,0,1 |
| `D_c0rgb_inv` | VertexColor0 RGB = 1 - mix | as A (polarity check: if A comes out inverted, D is right) |

Why A first: across 148 vanilla `M[AMSN_V][Mb2]` meshes, VertexColor0 RGB is the channel that varies (grey 0..1, mean
0.93). VertexColor1 stays 1,0,0,1 and the 8-bit UVs are mostly 0.

## How to run (only when the coordinator says the PC slot is ours)
1. `Mb2Run.ps1` makes one game start:
   - It backs up the live msb and swaps the shared files + variant A in with `Mb2Swap.ps1 -Variant A_c0rgb`.
   - It boots, then for **live, A, B, C, D** switches only the 7 pieces (`Mb2Swap.ps1 -PiecesOf <v> -WhileRunning`) and
     reloads map 1 via map 2.
   - At each variant it takes 6 shots at Irina's spot (269,-59.5,631) and 6 at Yoel's (280,-59.5,580).
   - Shots go to `Work\reports\grey-tunnels\mb2\mb2-<v>-<spot>-<n>.png`, plus contact sheets `sheet-<v>-<spot>.png`.
   - 3-panel sheets per spot per variant: `compare-<spot>-<v>.png` = BEFORE (live) | AFTER (variant) | DS3 REFERENCE (`refs\<spot>.jpg`, see `mb2/refs/SOURCES.md`; a placeholder panel while none is found).
   - At the end: game closed, msb restored (hash-checked), `Mb2Swap.ps1 -Restore` (all 10 live files hash-checked against
     the build manifest).
   - Expected about 15 min.
2. Fallback if switching pieces while the game runs misbehaves (that part is untested):
   `Mb2Swap.ps1 -Variant <v>` with the game closed, one start per variant (`GreyRun`-style), about 7 min each.
3. Safety in `Mb2Swap.ps1`:
   - It refuses to swap if any live file's hash differs from build time (then rerun Mb2Build, which takes 91 s).
   - It refuses to run while ER is running, except `-PiecesOf ... -WhileRunning`.
   - Backups are moves into `mb2\backup`.
   - Dry run done on a copy of the scratch port: swap, switch, pieces-only, restore, with all hashes matching.

## What to look for
- **Good:** walls show dark joints and recesses and lighter patches where DS3 had lamp light; no longer a flat grey sheet.
  One variant clearly differs from live; the others look like live or fully dark or fully lit.
- **A all dark, D right:** the polarity is reversed; use D's convention.
- **No variant differs from live:** Mb2's weight isn't on any of these channels (or the edge texture overrides it).
  Next would be a flat white/black edge texture, or `[Mb2][Ov_N]`.
- Also note: frame time at the spots (Mb2 does more texture fetches), and blotchiness on big triangles.

## Porter version
See `mb2/PORTER-NOTE.md` (data sources, instanced/atlased parts, cost).

