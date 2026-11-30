# Grey tunnel walls: DS3 materials vs the port (offline analysis, 2026-11-30)

Read-only: DS3 extract (`Work\extract\DS3`: msb, mapbnds, `mtd\allmaterialbnd.mtdbnd`), DS3 game archives for
textures (the extract only holds `m40_0000/0001`; the walls' textures are in `m40_0002/0003`), and the live
`Mods\ER` (`m45_00_00_00_*.mapbnd.dcx`, `material\allmaterial.matbinbnd.dcx`, `map\m45\common\m45_0000.tpfbhd`).
Nothing was written outside the scratch folder; no game, launcher or port run.
Tool: `tools/MatProbe/Program.cs` (SoulsFormatsNEXT by TKGP and contributors; BCnEncoder.NET by Nominom;
the porter's own `GameArchives` for the DS3 archives). Full dump: `B-raw.md` (every piece, material, mesh, texture).

## Which surfaces are "the walls"

Pieces whose rotated bounding box is within 15 m of Irina's spot (269,-60,631) or Yoel's (280,-60,580): 85 parts
(list at the top of `B-raw.md`). In the tunnel pieces (m004511, m004530, m004540, m004550, m004555, m004560)
the walls and ceiling are, by vertex count:

| material | MTD | albedo | verts (m004560 / m004555) | tint run colour |
|---|---|---|---|---|
| `o324102_08` | `M[ARSN]_l` | `m40_00_wall_block_001_a` | 22 190 / 15 726 | teal (plain) |
| `o329212` | `M[ARSN]_l` | `m40_00_wall_block_010_a` | 38 419 / 7 460 | teal |
| `o324102_05` | `M[ARSN]_l` | `m40_00_wall_block_005_a` | 15 589 / 2 675 | teal |
| `Material #27` | `MultiBlend\M[ARSN]_2m_l` | `wall_011_a` + `wall_013_a`, mask `mask_image_000` | 1 157 / 1 792 | blue/orange (terrain blend) |
| `Material #149482067` (m004540 only) | `M[ARSN]_l` | `m40_00_wall_012_a` | 193 | teal |

So the teal checker walls of the tint run are the three **`wall_block_*` plain materials**; `wall_011/012/013`
are only small blend patches (~1-2 k verts per piece). Floor comparison: `o329219_03` (`M[ARSN]_l`,
`ground_002_a`, 106-2 872 verts) and the 4m blends `Material #4` (ground_001/002/...).

## 1. MTDs and texture slots

Every slot has tiling scale (1,1), Repeat/Repeat (dummy128: None/None). No material here carries a per-slot scale.

**`M[ARSN]_l.mtd`** - shader `GXFlver_ColDifSpcBumpDOL.spx`, "[MAP] Albedo/Reflectance/Shininess/Normal/Lightmap".
Walls *and* the plain floor use this same MTD.
- slots: `g_DiffuseTexture` (uv1), `g_SpecularTexture` (uv1), `g_ShininessTexture` (uv1), `g_BumpmapTexture` (uv1),
  `g_DisplacementTexture` (dummy128), **`g_DOLTexture1` / `g_DOLTexture2` (uv3 = the lightmap UV)**.
- params: `g_GXFT_DominantLightMap=True`, `g_DiffuseMapColor=1,1,1`, `g_SpecularMapColor=1,1,1`, `g_SpecularPower=256`,
  `g_BaseReflectance=0.04`, `g_AmbientReflectionRate=0.5`, `g_DetailBumpCoordScale=32,32` (a param only: there is
  **no detail texture slot**), `g_SSAOFactor=1`, `g_BlendMode=0`, `g_AlphaRef=0,0`, tessellation/displacement off.
- No detail map, no blend mask, no vertex-colour switch.

**`M[ARSN]_2m_l.mtd`** - `MultiBlend2_et1_lightmap.spx`, `g_SATBlendShader=True`, `g_GXFT_DominantLightMap=True`:
AlbedoMap_0/1, NormalMap_0/1, ReflectanceMap_0/1, ShininessMap_0/1, BlendEdgeTexture (`m40_00_mask_image_000`,
2048 DXT1), DOLTexture1/2. (`_4m_l` is the same with 4 layers; floors.)

Lightmap textures per piece: `40000000_m0045xx_gi_0000_00_dol_00` (BC7, 512-1024 px, greyscale) and `_dol_01`
(BC7, half size, coloured), from `map/m40/m40_000N` in the archives.

## 2. Vertex layout, colours, UVs

Plain walls and plain floor have the **same** layout: `Position Float3 | Normal UByte4 | Tangent UByte4 |
VertexColor(1) UByte4Norm | UV Short4` (= two UV sets).

| mesh | colour (R,G,B,A) | uv0 (albedo) | uv1 (lightmap) |
|---|---|---|---|
| wall_block_001 (m004560) | constant 1,0,1,1 (1 distinct) | 0.003..0.995, **194 distinct** / 22 190 verts | 0..1, 16 049 distinct |
| wall_block_010 (m004560) | constant 1,0,1,1 | 0..1 x 0..0.5, 394 distinct / 38 419 | 0..1, 22 412 distinct |
| wall_block_005 (m004560) | constant 1,0,1,1 | 0..1, 154 distinct / 15 589 | 0..1, 14 052 distinct |
| floor ground_002 (m004555) | R,G,B constant 1,0,1; **A 0..1, mean 0.91, 57 distinct** | -2.1..3.5, 1 272 distinct / 2 872 | 0..0.6, 1 721 distinct |

- **DS3 does not paint colour or shade per vertex on the walls**: the colour is the same constant on every wall
  vertex. (The floor varies only in alpha.)
- Wall albedo UVs stay inside 0..1 with a few hundred distinct values: every stone block is mapped onto the same
  island of the block texture (trim-sheet style), so the texture repeats once per block (~0.5-1 m; matches the
  checker squares of the tint run). Not a decoding fault: the port's UVs are identical (below).
- The 2m blend patches use a different layout (`VertexColor0 | Normal Half4 | UV0 Float2 | UV1 Float2 | UV2 UByte4Norm`)
  whose UV0/UV1 hold large values (-8 522..11 116) - not plain texture UVs; vertex colour 0.27..1 (7 distinct).

## 3. Textures (top mip, per channel mean ± sd, 0-255)

| texture | format | size / mips | R | G | B | A |
|---|---|---|---|---|---|---|
| wall_block_001_a | BC1 sRGB (DXGI 72) | 1024 / 11 | 144.2±13.7 | 141.8±13.8 | 139.4±13.5 | 255 |
| wall_block_005_a | BC1 sRGB | 1024 / 11 | 126.6±25.7 | 126.6±25.7 | 126.6±25.7 | 255 |
| wall_block_010_a | BC1 sRGB | 1024 / 11 | 126.5±11.0 | 122.9±11.3 | 117.8±11.3 | 255 |
| wall_011_a | BC1 sRGB | 1024 / 11 | 137.3±11.5 | 134.2±12.1 | 131.3±12.1 | 255 |
| wall_012_a | BC1 sRGB | 1024 / 11 | 118.2±16.5 | 116.7±16.0 | 111.7±14.9 | 255 |
| wall_013_a | BC1 sRGB | 1024 / 11 | 125.4±36.9 | 122.2±32.9 | 108.7±42.3 | 255 |
| **ground_002_a (floor)** | BC1 sRGB | 1024 / 11 | **94.8±12.1** | **85.7±10.1** | **76.0±8.9** | 255 |
| ground_001_a (floor blend) | BC1 sRGB | 1024 / 11 | 89.6±17.5 | 82.2±17.4 | 61.7±23.4 | 255 |
| wall_block_001_n | BC7 (98) | 512 / 10 | 127.9±23.1 | 127.4±28.1 | 25.1±6.6 | 255 |
| wall_011_n / wall_013_n | BC7 | 512 / 10 | 127.1±34.2 | 128.6±39.0 | 25.3±6.1 | **141.5±58.8** |
| wall_012_n | BC7 | 512 / 10 | 130.1±45.7 | 130.6±58.9 | 56.2±11.0 | **58.8±35.2** |
| ground_002_n (floor) | BC7 | 512 / 10 | 125.1±31.9 | 128.1±33.0 | 124.8±47.1 | 255 |
| wall_block_001_r | BC1 sRGB | 128 / 8 | 57.7±2.6 | 57.4±2.3 | 57.7±2.6 | 255 |
| ground_002_r (floor) | BC1 sRGB | 128 / 8 | 52.4±4.9 | 52.1±5.0 | 52.4±4.9 | 255 |
| m004560 dol_00 (lightmap) | BC7 | 1024 / 11 | 18.5±38.5 | 18.5±38.7 | 18.6±39.0 | 8.5±40.4 |
| m004560 dol_01 | BC7 | 512 / 10 | 20.7±36.3 | 21.1±36.6 | 12.1±18.2 | 2.7±6.6 |

`*_s` (shininess) textures exist nowhere in DS3's m40 binders (0000-0003, gi_env_m40): the game falls back on a default.

- Wall albedos are **light, nearly neutral grey with low contrast** (sd 11-14 of 255 for block_001/010; block_005 is
  pure greyscale). Contrast is about the same as the floor's (sd 9-12): the floor differs by being **darker and
  brown**, not by being more detailed.
- **The lightmap carries the contrast.** Sampling `dol_00` at each wall vertex's lightmap UV (and albedo at uv0):

| surface (piece) | lightmap mean / sd / p10 / p90 | albedo mean / sd | albedo × lightmap mean / sd |
|---|---|---|---|
| wall_block_001 (m004560) | 40 / 57 / 0 / 143 | 131 / 11.5 | 21 / 29 |
| wall_block_001 (m004550) | 54 / 75 / 0 / 185 | 131 / 11.7 | 28 / 39 |
| wall_block_005 (m004560) | 27 / 42 / 0 / 95 | 120 / 28.5 | 13 / 21 |
| wall_block_010 (m004550) | 48 / 73 / 0 / 182 | 130 / 10.6 | 24 / 37 |
| floor ground_002 (m004555) | 15.5 / 17 / 0 / 28 | 87 / 10.2 | 5 / 6 |
| floor ground_002 (m004540) | 9 / 23 / 0 / 19 | 88 / 10.2 | 3 / 8 |

  On the walls the baked light swings from 0 to ~140-185 (sd 4-6x the albedo's), so in DS3 most of what reads as
  "texture" on a tunnel wall - dark joints and recesses, bright pools near the lamps - is the lightmap multiplied
  into an almost uniform grey stone. The floor's lightmap is low and even, so the floor looks about the same with
  or without it. (2m blend patches: the per-vertex sample of their albedo is not meaningful because of their odd UV0.)

## 4. The same meshes in the port (live Mods\ER)

- Every material of these pieces, walls and floor alike, became a matbin `DKS_40_00_00_00_<hash>` on
  **`M[AMSN_V].spx`** with exactly two samplers, `..._AlbedoMap_0` and `..._NormalMap_0` (sampler scale fields 0,0),
  params `g_DiffuseMapColor=1,1,1`, `group_1_CommonUV-UVParam=1,1`, `g_BlendMode=0`. **No lightmap, reflectance or
  shininess sampler.** The wall and floor matbins are identical apart from their texture names.
- Port layout: `Position | Normal | Tangent | VertexColor(1) UByte4Norm | UV Short2` - **one UV set**: DS3's albedo UV
  is kept exactly (same ranges and distinct counts as above), the lightmap UV is dropped. Vertex colour is constant
  1,0,0,1 on every ported mesh (walls and floor).
- Textures in `m45_0000.tpfbhd`: every albedo is **byte-identical** to DS3's (SHA-256 prefix: wall_block_001_a
  `19B1823E74E1A300`, wall_block_005_a `9260D74EEA1BD2FA`, wall_block_010_a `B794D37E29D77487`, wall_011_a
  `CB219F1BAC1B937C`, wall_013_a `1ABC5C5865EF7089`, ground_002 likewise), same format byte, size and mips.
  Normal maps are identical where DS3's alpha was solid (wall_block_001_n `1E451CDE21EBC4C6`); wall_011/012/013_n were
  rewritten with alpha 255 (`MapTextures.OpaqueNormal`, same size/format, RGB stats unchanged).
- The `MultiBlend2` wall patch is split into one plain `M[AMSN_V]` material per layer (wall_011_a in mat6,
  wall_013_a in mat9 of m004560).

## What differs between walls and floor

1. Albedo: walls light neutral grey (mean ~125-145), floor dark brown (~76-95); both low contrast.
2. Lightmap: on the walls DS3's `dol_00` varies hugely (sd 40-75, 0 to ~180); on the floor it is low and flat.
   The port drops it everywhere, which removes most of the walls' visible variation and almost none of the floor's.
3. Vertex colour: walls constant; floor `o329219_03` varies in alpha only. Nothing per-vertex shades the walls in DS3.
4. Normal maps: wall_block_*_n blue channel ~25, ground_002_n ~125, ground_003_n ~238. If `M[AMSN_V]` uses the
   blue channel as Z (rather than rebuilding it from RG), wall normals would point into the surface and light badly.
   The floor rendering right with B≈125 suggests Z is rebuilt, but this is **not confirmed** (needs one swap test).
5. MTD, slots, tiling, matbin template, UV handling and texture bytes: **the same** for walls and floor.

## Reading

Nothing is lost or corrupted on the way: the wall albedo, its UVs and normal map reach Elden Ring unchanged. DS3's
wall look is "uniform light-grey stone × a strongly varying baked lightmap (`g_DOLTexture1/2` on the second UV set)",
and the port keeps only the first factor; the floor survives because its look lives in its brown albedo and blend
layers, not in its (flat) lightmap. Candidate systemic fixes to test, in order: (a) carry the lightmap. It can't be
baked into the albedo texture, because the walls share trim-sheet UVs (one texel serves many blocks). It needs either an
Elden Ring matbin with a second UV set + lightmap/AO slot, or baking the lightmap into vertex colour (if `M[AMSN_V]`
multiplies albedo by vertex colour - its "_V" suggests it does, and the port currently writes 1,0,0,1 everywhere,
which deserves a check of its own); (b) carry DS3's reflectance (_r ≈ 57/255) into the matbin so walls don't read as
a matte flat sheet; (c) one swap test for the normal-map blue channel question.
