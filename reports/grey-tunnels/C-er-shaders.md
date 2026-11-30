# Can an Elden Ring map shader carry DS3's lightmap? (offline survey, 2026-11-30)

I read vanilla Elden Ring through the porter's `GameArchives` (read-only): `allmaterial.matbinbnd.dcx` (every matbin) and
**621 map pieces**: all of m10_00, m11_00, m12_01, m16_00, plus 400 m60 tiles (m60_40..44_36..39_00). I also read DS3's
`m40_00_00_00_0000.btab`.
Tool: `tools/ErProbe/Program.cs` (SoulsFormatsNEXT, the porter's GameArchives with the UXM keys and dictionary). Raw output:
`C-raw.md` (sections 1-2) and `C-extra.md` (blend params, blend UVs, btab).
Caveat: the live `Mods\ER\material\allmaterial.matbinbnd.dcx` was missing during this run (another thread had it out).
The port's wall matbin params below come from the B run (B-raw.md), when it was there.

## 1. Vertex colour in vanilla ER map pieces

| shader | meshes | verts | R min/mean/max | G | B | A | meshes with R varying |
|---|---|---|---|---|---|---|---|
| M[AMSN_V][Ov_N] | 1 358 | 6.34 M | 0/1/1 | 0 | 0 | 0/0.98/1 | 4 |
| M[AMSN_V][Mb3][3Mask][Ov_N] | 107 | 2.77 M | 1 | 0 | 0 | 1 | 0 |
| M[AMSN][Ov_N] | 184 | 1.77 M | 1 | 0 | 0 | 0/1/1 | 0 |
| **M[AMSN_V]** (the port's plain template) | 454 | 1.60 M | 0/1/1 | 0 | 0 | 0/0.99/1 | 2 |
| M[AMSN_V][Mb2][Ov_N] | 279 | 1.10 M | 0/1/1 | 0 | 0 | 0/1/1 | 0 |
| M[AMSN] | 72 | 0.70 M | 1 | 0 | 0 | 1 | 0 |
| **M[AMSN_V][Mb2]** colour0 | 148 | 234 k | **0/0.93/1** | **0/0.88/1** | **0/0.88/1** | 0/1/1 | 7 |
| M[AMSN_V][Mb2] colour1 | 148 | 234 k | 0/1/1 | 0 | 0 | 0/1/1 | 1 |
| M[AMSN][Mb2] colour0 | 8 | 26 k | 0/0.71/1 | 0/0.7/1 | 0/0.7/1 | 1 | 5 |
| M[A] | 155 | 44 k | 0/0.99/1 | 0 | 0 | 0/1/1 | 3 |
(about 60 families in all; full table in C-raw.md)

- On lit opaque map pieces, ER's vertex colour is **always (1, 0, 0, ~1)**. R is constant on 99.9 % of meshes. The handful of
  exceptions are 4-60-vertex cards. corr(R, normal.y) is about 0 in every family, and nothing tracks occlusion.
  **No ER plain map shader reads vertex colour as AO or as a tint.** The port already writes 1,0,0,1, which is ER's own convention.
- The only meshes whose RGB varies are the two-layer `[Mb2]` blends. Their colour0 is grey (R=G=B, 0..1) with a second
  colour set beside it. That grey is the per-vertex blend weight between the two layers, not lighting
  (m16_00 `m16_00_516`: R mean 0.34-0.89, sd 0.3-0.5).
- Alpha varies (0..1) on M[AMSN_V] / [Ov_N] / [Ov_AN] meshes. What it drives (probably overlay or fade strength) isn't
  readable offline.
- A `[VC]` family exists (`M[AMSN_V][Mb3][VC][3Mask][Ov_N][Cover]`, 31 matbins, assets only, e.g. AEG004_041), but none of
  the pieces I read use it.

## 2. Samplers on a second UV set (mask / AO / light / detail)

- There is **no sampler named for a lightmap, AO, DOL or light** in any of ER's matbins. The extra textures that exist are:
  - `Mask1Map_N` and `Mask3Map_N`: 1- and 3-channel masks, `*_1m` / `*_3m` textures such as `AET210_400_1m`.
  - `[Mb2]`'s `GSBlendMap__BlendEdge`: the blend-edge noise, e.g. `AET210_164_1m`.
  - A second `NormalMap_0`, which is the overlay detail normal (`AET210_896_n`, tiled 4x).
- Their UVs come from `group_N_CommonUV-UVParam` scale params, e.g. `[Mb2][Ov_N]` has group_1 1.5,1.5 / group_2 1.5,1.5 /
  group_3 2,6. The sampler's own scale field (`unk14`) is set on masks and overlays (1.5,1.5; 4,4; 0.2,0.3). All of these
  read the main UV scaled. None reads a unique, atlas-style second UV.
- Vertex layouts:
  - Plain shaders (`M[AMSN_V]`, `[Ov_N]`, `[Ov_AN]`, `M[AMSN]`, `M[A]`) all have **one UV set** (`UV0 Short2`), the same as the port.
  - Blends (`[Mb2]`, `[Mb3]`, `[Mb2][Ov_N]`, the ColorAdjust variants) add `UV1 UByte4Norm` (two more 0..1 sets at 8-bit
    precision). In m10 their values are low-res weights, not texture coordinates: often 0 everywhere, or a few dozen to a
    few hundred distinct values, with the third set's V = 0 throughout. `M[AMSN_V][Mb2]` additionally carries
    `VertexColor0 + VertexColor1`.
- 8-bit UVs with tens of distinct values can't address a 512-1024 px lightmap atlas. So even the blend layouts give no
  slot for DS3's lightmap UV.

## 3. Params

**Port's plain wall** (`DKS_40_00_00_00_A82B3792`, M[AMSN_V], from the B run) is identical to vanilla `m10_00_004`
(M[AMSN_V]):
`g_GX_bOverrideCAParam=True; g_GX_bMeshDecal=False; g_GX_bEnabledEnvIDWriting=False; g_GX_PaintDecalSlotNo=0;
g_GX_bDisableShadowCasting=False; g_GX_ShadowCullingMode=0; g_GX_DisplayableLodLevel=65535; g_GX_MaterialID=0;
g_GX_bDisableDecal=False; g_GX_bDisableDepthWrite=False; g_GX_bEnableSSR=False; g_GX_PrimCullNone=False; g_BlendMode=0;
g_AlphaRef=0,0; g_DiffuseMapColor=1,1,1; group_1_CommonUV-UVParam=1,1; g_GX_CameraFadeParamId=0`.
Samplers are `AlbedoMap_0` and `NormalMap_0`.

**Vanilla `M[AMSN_V][Mb2]`** (`m10_00_005`) has the same params plus `group_2_CommonUV-UVParam=1,1`. Its samplers are
AlbedoMap_0/1, NormalMap_0/1 and `GSBlendMap__BlendEdge` (`AET210_164_1m`, scale 1,1). Across its 281 matbins only these
params vary: DisableDecal, EnableSSR, BlendMode, AlphaRef, **g_DiffuseMapColor (15 values, e.g. 0.784 grey)** and the two UV
scales.

**`M[AMSN_V][Mb2][Ov_N]`** adds `..._snp_0_float_1` (1) and `..._snp_0_float_4` (0.25), group_3 UV, and `Mask1Map_4`.
**`M[AMSN_V][Ov_N]`** (1 000 matbins, the most used map shader) adds `..._snp_0_float_4` (0.6, overlay normal strength)
and a tiled detail normal. Full lists are in C-extra.md.

`g_DiffuseMapColor` is ER's own per-material albedo multiplier. Vanilla uses it across 51 values in `[Ov_N]` alone,
e.g. 0.549,0.51,0.471 or 0.784 grey.

## 4. DS3 lightmap atlas (.btab)

`m40_00_00_00_0000.btab` (LongFormat) has 3 559 entries, one per **part instance**, e.g.
`m000110_1001 / Material #230: atlas 0, offset (0.375,0.188), scale (0.062,0.062)`. There are 3 atlases (0 x3519, 1 x31, 2 x9).
It covers the small instanced pieces that share one model. The big unique tunnel pieces (m004555_1000, m004560_1000) aren't
in it, because they have their own `40000000_m0045xx_gi_..._dol_00/01` textures on their second UV directly.
So in DS3 the same model can be lit differently per instance. Any per-vertex bake would have to be done per instance, which
means duplicating instanced models.

## Most telling facts

1. ER has **no lightmap, AO or DOL sampler and no unique second UV** on any map shader. Plain map shaders have one UV set.
   The blends' extra UVs are 8-bit weights.
2. ER's map vertex colour is a fixed (1,0,0,~1) on lit opaque pieces. **No plain map shader reads it as AO or tint.** The
   port's 1,0,0,1 matches that.
3. The only per-vertex RGB that ER varies is the **`[Mb2]` blend weight** (colour0, grey 0..1, per vertex), mixing two
   albedo/normal layers.
4. ER tints whole materials with **`g_DiffuseMapColor`**, widely used (dozens of values), but it's one value per material.
5. DS3's lightmap is per piece (dol_00/01 on UV 2) plus a per-instance atlas (btab) for shared models.

## Recommended route

Of the three routes in the brief, I'd test the vertex-colour one, through `[Mb2]` rather than plain vertex colour.
The mask/AO-texture route doesn't exist in ER: no shader has the slot.

1. **Per-vertex bake through `M[AMSN_V][Mb2]`** (main candidate). Write each wall mesh as a two-layer blend:
   - layer 0: DS3's albedo and normal
   - layer 1: the same normal and a pre-darkened copy of the albedo (or a near-black albedo)
   - blend weight per vertex (colour0 grey): 1 - the DS3 lightmap sampled at that vertex's lightmap UV (dol_00, or
     dol_00 x dol_01 luminance, through the btab for instanced parts)
   - BlendEdge: a flat texture, so the mix follows the vertex weight only
   
   This uses a shader ER already drives per vertex. DS3 walls are dense enough for it: 15-38 k verts per piece.
   Instanced models need one copy per instance, or the bake skipped for them.
   Open questions for one swap test: which colour set/channel drives the weight (colour0 RGB vs colour1), and how
   BlendEdge shapes the mix.
2. **Fallback, cheap and coarse:** set `g_DiffuseMapColor` per material from the mean lightmap over that material's
   vertices. It's ER-native and zero risk, but it gives no variation inside a mesh. On its own it can't bring back the
   wall detail.
3. A quick control in the same test run: put the lightmap into colour0 R or A on the existing `M[AMSN_V]` template. I
   expect no visible effect (vanilla never varies it), but it costs nothing to rule out.

All three need a game run (one-map swap test on m40), so they wait for a PC slot.
