# How the porter would bake DS3 lightmaps into every map piece (Mb2 route), one page

Status: design only, to do **if** the swap test (D-mb2-plan.md) shows a variant that darkens the walls the way DS3's
lightmap does. The names below are the porter's own (Maps/MapModelPort.cs, Maps/MapTextures.cs).

## Where the data comes from
- **Which materials have a lightmap:** every DS3 map material whose MTD ends in `_l` (`M[ARSN]_l`, `_l_e`, `_l_env`,
  `MultiBlend*_lightmap`) names `g_DOLTexture1` / `g_DOLTexture2`. The MTD (mtd\allmaterialbnd.mtdbnd, which the porter
  already reads) says which UV each texture reads (`UVNumber`: albedo 1, DOL 3). In the vertex, DOL is the second UV:
  - plain materials: `UV0 Short4` second pair
  - MultiBlend: the `UV2 UByte4Norm` set
  
  The port drops that UV today in `Conform` ("only the first channel means the same in both games").
- **Unique pieces:** the per-piece textures `40000000_<model>_gi_0000_00_dol_00/01` sit in the area binders
  (`map/m40/m40_0000..0003.tpfbhd`). `MapTextures.AreaBinders` / `ReadArea` already open these binders, so reading them
  costs nothing new. The mix is luminance(dol_00) + luminance(dol_01) at the vertex's lightmap UV, times a gain,
  clamped to 0..1. The gain is 2.0 in the test.
- **Instanced pieces** (one model, many MSB parts, e.g. m000110 x many): the map's `mXX_..._0000.btab` (DS3 extract,
  next to the mapbnds) gives per **part instance + material** an atlas id, a UV offset and a UV scale: m40 has 3 559
  entries on 3 atlases. The atlas textures are named like `..._gi_0000_00_dol_00_atlas000` (seen for objects such as
  o401502). The exact name for map-piece atlases still needs checking before this part is built.

## How the porter would apply it
1. **Template:** `MapModelPort.Create` already searches vanilla flvers for templates by kind. It would add a kind
   `lightmap`: a vanilla `M[AMSN_V][Mb2]` mesh with `VertexColor0 + VertexColor1 + UV0 Short2 + UV1 UByte4Norm`. The test
   uses `m10_00_00_00_000004` mesh 16, matbin `m10_00_201`.
2. **Material:** in the per-material loop, a plain opaque DS3 material with a DOL texture takes that template.
   `NewMaterial` already carries `Albedo2`/`Normal2`, and `MatbinFiles` already fills `("albedo",1)` / `("normal",1)`, so:
   - layer 1 = the darkened albedo
   - Normal2 = the same normal
   - `_BlendEdge` = the flat edge texture (one more role in `MatbinFiles`)
   - group UV params 1,1
3. **Vertices:** `Conform` gains a "lightmap mix" input. The winning channel (colour0 RGB, colour0 A or the UByte4 UV) gets
   the mix and every other channel stays as in vanilla. The mix is computed in `Convert` before `Conform` drops DS3's
   second UV.
4. **Textures:** `MapTextures` gets one generated texture per baked albedo (`<albedo>_dk`, DS3's pixels x 0.15, same
   format). This is the same pattern as `MapSkyFades.Build`, which already bakes new textures from DS3 ones. Plus
   `dks_mb2_flat_edge` once per binder. `BuildBinder` writes the full and `_l` copies as for every other texture.
5. **Instanced models:** the port writes one flver per model, but the bake differs per instance.
   - First step: bake only models used by **exactly one** MSB part. That covers the big unique pieces: all 7 tunnel
     pieces have one part each. Multi-instance models stay on the plain template, as today.
   - Later, if needed: write one model copy per instance, so each MSB part points at its own copy, and bake each copy
     with its btab offset and scale. Most instanced models are small props, where it matters little.
6. **Multi-layer ground and walls** (DS3 `_2m/_3m/_4m`, already split into layers by the port) are out of scope for the
   first version. Each already uses the per-vertex weight, so the bake would need an Mb3 template there.

## Cost
- **Disk and VRAM:**
  - Each baked albedo gets a darkened copy: BC1 1024² = 0.7 MB full + 0.17 MB low. m40 names about 250 albedos, of
    which maybe 100 are on lightmapped plain materials, so about +90 MB in the binder.
  - Cheaper option, if the test shows the dark copy's detail doesn't matter at x0.15: one shared 4x4 near-black
    texture for every layer 1. That costs nothing.
  - Vertices: +8 bytes each (VertexColor0 + UByte4Norm UV) on baked meshes, about +25 % on those meshes and roughly
    +10-15 % on map piece files.
- **GPU:** Mb2 does two albedo/normal fetches plus an edge fetch per pixel, against one each for M[AMSN_V]. Vanilla ER
  puts Mb2 on large surfaces (1.1 M verts in the pieces surveyed), so this is within what ER is built for. One check
  belongs in the swap test: the frame time at the tunnel spots.
- **Port time:** about 300 lightmaps per DS3 map, decoded once each (BC7 1024², roughly 50 ms each). That's about
  15-30 s per map plus the dark copies, roughly 1 s per texture.

## Risks to watch in the test
- Elden Ring still lights the walls on top. Where ER's own shadows are dark, walls could come out doubly dark; the gain
  is the knob for that.
- Big triangles interpolate the mix coarsely and could look blotchy. The DS3 walls are dense (15-38 k verts per piece)
  but floors may not be.
- The blend edge texture shapes the mix in some way unknown offline. Flat 128 is the neutral guess.
