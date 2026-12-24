using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// A DS3 character model in Elden Ring's FLVER layout, on its Elden Ring template: Elden Ring's header, GX list and
/// skeleton set, DS3's geometry and bones (whose bind pose the ported skeleton shares, see ChrPort), skin indices
/// into the node list instead of DS3's per-mesh palettes, one tangent, a vertex colour where Elden Ring's shaders
/// read one, Elden Ring's node flags and per-mesh culling boxes.
///
/// Materials: every DS3 material becomes a plain Elden Ring character material (C[AMSN].spx: albedo, metallic,
/// normal) with DS3's textures. Builds up to 1.0.255 copied the template's matching material instead, which drew DS3
/// knights with the template's own multi-layer shader (a beast skeleton's bone and mud detail layers).
/// </summary>
public static class ChrModel
{
    /// <summary>The samplers of Elden Ring's plain character shader, as its FLVERs and MATBINs name them.</summary>
    public const string PlainAlbedo = "C_AMSN__snp_Texture2D_2_AlbedoMap_0",
        PlainMetallic = "C_AMSN__snp_Texture2D_0_MetallicMap_0",
        PlainNormal = "C_AMSN__snp_Texture2D_7_NormalMap_4";

    /// <summary>From the last Convert on this thread: vertex colours changed to Elden Ring's, materials shown by their second layer.</summary>
    [ThreadStatic] public static int VertexColoursSet;
    [ThreadStatic] public static int SecondLayers;

    public static List<ChrMaterial> Convert(FLVER2 flver, FLVER2 template, int ds3Chr, int newChr, Func<string, long>? textureArea = null,
        ChrGlow.Template? glow = null, Func<string, string>? rename = null, IReadOnlyDictionary<string, ChrBlend.Ds3Draw>? ds3Mtds = null,
        ChrGlow.Template? seeThrough = null, IReadOnlySet<int>? cloth = null) =>
        Convert(flver, template, ds3Chr, newChr, true, true, textureArea, true, glow, rename, ds3Mtds, seeThrough, cloth);

    /// <summary>From the last Convert on this thread: DS3 materials drawn on the glowing material.</summary>
    [ThreadStatic] public static int Glowing;

    /// <summary>From the last Convert on this thread: DS3 materials drawn see-through (<see cref="ChrBlend"/>), and those DS3 blends that stayed solid.</summary>
    [ThreadStatic] public static int SeeThrough;
    [ThreadStatic] public static int SeeThroughSolid;

    /// <summary>From the last Convert on this thread: DS3 materials cut out by alpha only because their MTD, shader or colour texture is hair / an alpha-tested shader (<see cref="ChrBlend.CutsOut"/>).</summary>
    [ThreadStatic] public static int HairCutOut;

    /// <summary>From the last Convert on this thread: DS3 materials put on Elden Ring's flowing material (<see cref="ChrFlow"/>).</summary>
    [ThreadStatic] public static int Flowing;

    /// <param name="textureArea">Pixels of a texture by its new name (0 when unknown); picks the layer a two-layer material shows.</param>
    public static List<ChrMaterial> Convert(FLVER2 flver, FLVER2 template, int ds3Chr, int newChr, bool plainMaterials, bool erNodes,
        Func<string, long>? textureArea = null, bool erColours = true, ChrGlow.Template? glow = null, Func<string, string>? rename = null,
        IReadOnlyDictionary<string, ChrBlend.Ds3Draw>? ds3Mtds = null, ChrGlow.Template? seeThrough = null, IReadOnlySet<int>? cloth = null)
    {
        string oldTag = $"c{ds3Chr:D4}", newTag = $"c{newChr:D4}";
        return Convert(flver, template, newTag, rename ?? (n => TextureName(n, oldTag, newTag)), $@"N:\GR\data\Model\chr\{newTag}\tex\",
            plainMaterials, erNodes, textureArea, erColours, glow, ds3Mtds, seeThrough, cloth);
    }

    /// <summary>
    /// The same conversion for any skinned model (DS3 armour too): <paramref name="newTag"/> names the materials,
    /// <paramref name="rename"/> gives a DS3 texture name its new name, and plain materials say their textures are
    /// in <paramref name="textureFolder"/>.
    /// </summary>
    /// <param name="cloth">The meshes a cloth of the character moves (<see cref="ClothPort.MeshesOf"/>): drawn by the cloth twin of their shader.</param>
    public static List<ChrMaterial> Convert(FLVER2 flver, FLVER2 template, string newTag, Func<string, string> rename, string textureFolder,
        bool plainMaterials, bool erNodes, Func<string, long>? textureArea = null, bool erColours = true, ChrGlow.Template? glow = null,
        IReadOnlyDictionary<string, ChrBlend.Ds3Draw>? ds3Mtds = null, ChrGlow.Template? seeThrough = null, IReadOnlySet<int>? cloth = null)
    {
        // A material belongs to cloth meshes or to others, in every DS3 file (its MTD says _Cloth).
        var clothMaterials = (cloth ?? new HashSet<int>()).Select(mesh => flver.Meshes[mesh].MaterialIndex).ToHashSet();
        GlowDark = GlowLive = 0;
        if (!ChrPort.HasBody(template) || flver.Materials.Count == 0)
            throw new InvalidDataException("the template or the DS3 model has nothing to draw");
        var bboxMin = flver.Header.BoundingBoxMin;
        var bboxMax = flver.Header.BoundingBoxMax;
        flver.Header = template.Header;
        flver.Header.BoundingBoxMin = bboxMin;
        flver.Header.BoundingBoxMax = bboxMax;

        ChrPort.GlobalBoneIndices(flver);
        if (erNodes)
        {
            SetNodeFlags(flver);
            foreach (var mesh in flver.Meshes)
                Maps.MapModelPort.SetBoundingBox(mesh, flver.Header.Version);
        }
        flver.Skeletons = new FLVER2.SkeletonSet { BaseSkeleton = SkeletonFromNodes(flver), AllSkeletons = SkeletonFromNodes(flver) };
        // DS3's own GX lists, read before the template's replace them: they hold each material's glow strength (Ds3Glow).
        var ds3GxLists = flver.GXLists.ToList();
        flver.GXLists = [template.GXLists[0]];

        var materials = new List<ChrMaterial>();
        int secondLayers = 0;
        var plain = new Dictionary<(string?, string?, string?, bool, string?, System.Numerics.Vector2, (int, bool), (int, int), Ds3Glow.Look, ChrFlow.Look?, ChrFur.Look?, ChrGhost.Look?, ChrCrystal.Look?, ChrMail.Look?, ChrVeil.Look?, bool), string>();
        HashSet<int> furry = [], crystals = [];
        var glowGx = new Dictionary<string, int>();
        var ghosts = new Dictionary<int, ChrGhost.Look>();
        var veils = new Dictionary<int, ChrVeil.Look>();
        var embers = new Dictionary<int, ChrEmber.Look>();
        int glowing = 0, seeThroughGx = -1, blended = 0, blendedSolid = 0, cutByShader = 0, flowing = 0, mailed = 0;
        for (int i = 0; i < flver.Materials.Count; i++)
        {
            var m = flver.Materials[i];
            FLVER2.Texture? Ds3Slot(params string[] names) => m.Textures.FirstOrDefault(t => t.Path.Length > 0
                && names.Any(n => t.ParamName.Equals(n, StringComparison.Ordinal) || t.ParamName.EndsWith(n, StringComparison.Ordinal)));
            string? Ds3Texture(params string[] names) => Ds3Slot(names) is { } t
                ? rename(Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path)))
                : null;
            // DS3's special shaders name their slots without the layer number (the Pus of Man's body,
            // C[FlowVertexOffset]: FlowmapVertexOffset_snp_Texture2D_..._AlbedoMap), and tile their textures: that
            // body's 128x128 albedo repeats 35 x 15 times. The plain material's UV scale takes the albedo's tiling;
            // up to 1.0.368 it was 1, so the texture stretched once over the whole body.
            var albedoSlot = Ds3Slot("g_DiffuseTexture", "_AlbedoMap_0", "_AlbedoMap");
            var albedo = Ds3Texture("g_DiffuseTexture", "_AlbedoMap_0", "_AlbedoMap");
            var normal = Ds3Texture("g_BumpmapTexture", "_NormalMap_0", "_NormalMap");
            var specular = Ds3Texture("g_SpecularTexture", "_ReflectanceMap_0", "_ReflectanceMap");
            // A two-layer DS3 material (C[ARSN]_m: Pontiff Sulyvahn's body is a 512 "Corrosion" layer over the 2048
            // skin) blends by vertex alpha; the plain shader has one layer. The layer with the larger colour texture
            // is the surface itself, the smaller one a tiling overlay: up to 1.0.299 the first was taken whatever it was.
            // DS3's fur (C[Fur], Ariandel's wolf): layer 0 on the first UV set is the strand atlas whose alpha cuts the
            // fur cards out (g_AlphaRef 50), layer 1 on the second UV set the body texture that tints them: Elden Ring's
            // fur material draws both (ChrFur). Up to 1.0.422 the larger layer won: the body texture over the strand
            // UVs, uncut, drawn as white shards; from then on the strands alone, in their own mid grey.
            bool fur = IsFur(m.MTD);
            // DS3's chain mail, on Elden Ring's (ChrMail): its maps are made already, the second layer's are the links.
            var mail = plainMaterials ? ChrMail.Of(m, rename) : null;
            if (!fur && mail is null && erColours && textureArea is not null && Ds3Texture("g_DiffuseTexture2", "_AlbedoMap_1") is { } albedo2
                && (albedo is null || textureArea(albedo2) > textureArea(albedo)))
            {
                albedo = albedo2;
                albedoSlot = Ds3Slot("g_DiffuseTexture2", "_AlbedoMap_1");
                normal = Ds3Texture("g_BumpmapTexture2", "_NormalMap_1") ?? normal;
                specular = Ds3Texture("g_SpecularTexture2", "_ReflectanceMap_1") ?? specular;
                secondLayers++;
            }
            var metallic = specular is not null && specular.EndsWith("_r", StringComparison.OrdinalIgnoreCase) ? specular[..^2] + "_m" : mail is not null ? rename(ChrMail.Metal(m)) : null;
            var uvScale = albedoSlot?.TilingScale is { X: > 0, Y: > 0 } tiling ? tiling : System.Numerics.Vector2.One;
            // How DS3 draws it, from its own MTD (ChrBlend): see-through, cut out, or solid.
            ChrBlend.Ds3Draw? draw = ds3Mtds is not null && ds3Mtds.TryGetValue(ChrBlend.Key(m.MTD), out var d) ? d : null;
            // DS3's crawling embers, drawn by a copy of the mesh once this one is done (ChrEmber). Not on cloth: nothing
            // moves the copy with it, so its embers would hang in the air where the cape rests. Only with the maps the port
            // draws for them (ChrEmber.Bake): all of DS3's armour names embers too, at strength 0, and no effect of DS3's lights them.
            if (plainMaterials && !clothMaterials.Contains(i) && ChrEmber.Of(m, ds3GxLists, rename, name => textureArea is not null && textureArea(name) > 0) is { } ember)
                embers.Add(i, ember);
            // DS3's ghosts, on Elden Ring's ghost material (ChrGhost): neither their glow map nor their colour matters.
            var ghost = !plainMaterials ? null : ChrGhost.Of(m, ds3GxLists, draw, DrawsSecondLayer(flver, i), rename, name => textureArea is null || textureArea(name) > 0);
            // DS3's veils, whose colour changes with the angle they are seen at, on the Elden Ring shaders that mix one in (ChrVeil).
            var veil = !plainMaterials ? null : ChrVeil.Of(m, ds3GxLists, draw, rename, name => textureArea is null || textureArea(name) > 0);
            // DS3's glow map (the Jailer's lantern, the Soul of Cinder's body and sword), if it is a texture the character
            // has, at DS3's strength. An ember map's strength is one a SpEffect can change while it lasts, so it goes on the
            // Elden Ring material a SpEffect reaches, also when DS3 draws it at 0 until then (the Abyss Watchers' swords).
            string? emissive = null;
            Ds3Glow.Look shine = default;
            var lamp = glow;
            if (ghost is null && veil is null && glow is not null && Ds3Glow.Slot(m) is { } glowSlot && rename(Path.GetFileNameWithoutExtension(ItemText.Leaf(glowSlot.Path))) is var glowMap
                && (textureArea is null || textureArea(glowMap) > 0))
            {
                if (Ds3Glow.IsEmber(m, ds3GxLists))
                    lamp = glow.Live ?? glow;
                shine = Ds3Glow.Of(m, ds3GxLists, draw);
                if (shine.Strength > 0 || lamp == glow.Live)
                    (emissive, GlowLive) = (glowMap, GlowLive + (lamp == glow.Live ? 1 : 0));
                else
                    (shine, GlowDark) = (default, GlowDark + 1);
            }
            // A glowing material DS3 draws see-through stays see-through (the Pilgrim Angel's feather fringe,
            // C[ARSN]_em_al_Glow, was drawn solid and glowing in 1.0.894); a plain one goes to the see-through material.
            bool glowBlend = emissive is not null && draw is { Blended: true } && !fur;
            bool blend = draw is { Blended: true } && !fur && emissive is null && ghost is null && veil is null;
            if (blend && (seeThrough is null || !plainMaterials))
            {
                blendedSolid++;
                blend = false;
            }
            // Hair cuts out by alpha (ChrBlend.CutsOut): its MTD or shader says hair, or its colour texture is a hair
            // atlas ("_hair_a", "HR_"): up to 1.0.792 hair cards whose MTD had no g_AlphaRef drew solid, as ribbons.
            bool hairCut = !IsAlphaTested(m.MTD) && !fur && draw is not { AlphaTested: true }
                && (ChrBlend.CutsOut(m.MTD) || IsHairTexture(albedo));
            bool alphaTest = IsAlphaTested(m.MTD) || fur || draw is { AlphaTested: true } || hairCut;
            int blendMode = veil is not null ? 2 : blend || glowBlend || ghost is not null ? draw!.Value.ErBlendMode : 0;
            bool noDepth = blendMode > 0 && draw!.Value.NoDepth;
            var (alphaRef, alphaSpread) = blendMode > 0 ? (Math.Max(1, draw!.Value.AlphaRef), 0) : alphaTest ? (draw ?? default).Cut : (0, 0);
            if (blendMode > 0)
                alphaTest = false;
            else if (hairCut || (draw is { AlphaTested: true } && !IsAlphaTested(m.MTD) && !fur))
                cutByShader++;
            // DS3's flowing goo (Gundyr's second phase) on Elden Ring's flowing material; one that glows or is
            // see-through has no such Elden Ring shader and stays on that material.
            var flow = blend || emissive is not null ? null : ChrFlow.Of(m, ds3GxLists, rename);
            var coat = !plainMaterials || emissive is not null ? null : ChrFur.Of(m, ds3GxLists, rename, name => textureArea is null || textureArea(name) > 0);
            // DS3's crystals are glass with the scene behind them, on Elden Ring's crystal material (ChrCrystal).
            var crystal = !plainMaterials || emissive is not null || ghost is not null ? null : ChrCrystal.Of(m, ds3GxLists, draw, rename, name => textureArea is null || textureArea(name) > 0);
            // "#01#": the display mask the mesh belongs to (NpcParam modelDispMask1), the same in both games.
            m.Name = $"{MaskPrefix(m.Name)}{newTag}_{i}";
            m.GXIndex = 0;
            if (plainMaterials)
            {
                // Meshes with the same textures share one material file.
                var key = (albedo, normal, specular, alphaTest, emissive is null ? null : $"{lamp!.Matbin} {emissive}", uvScale, (blendMode, noDepth), (alphaRef, alphaSpread), shine, flow, coat, ghost, crystal, mail, veil, clothMaterials.Contains(i));
                if (!plain.TryGetValue(key, out var name))
                {
                    plain[key] = name = $"C[{newTag}]_ds3_{plain.Count}";
                    materials.Add(new ChrMaterial(emissive is not null ? lamp!.Matbin : blend ? seeThrough!.Matbin : coat is not null ? ChrFur.Matbin : ghost is not null ? ChrGhost.Matbin : crystal is not null ? ChrCrystal.Matbin : mail is not null ? ChrMail.Matbin : veil is not null ? ChrVeil.Matbin(veil) : ChrMaterial.PlainSource, name, albedo, normal, metallic)
                        { Plain = true, Cloth = clothMaterials.Contains(i), AlphaTest = alphaTest, Reflectance = specular, TextureFolder = textureFolder, Emissive = emissive, UvScale = uvScale, BlendMode = blendMode, NoDepth = noDepth, AlphaRef = alphaRef, AlphaSpread = alphaSpread, Glow = shine, Flow = flow, Fur = coat, Ghost = ghost, Crystal = crystal, Mail = mail, Veil = veil });
                }
                m.MTD = $@"N:\GR\data\Material\mtd\Chr\matxml\{name}.matxml";
                if (blend)
                {
                    // The see-through material is drawn with the GX list of Elden Ring's own (ChrBlend.TemplateOf).
                    if (seeThroughGx < 0)
                    {
                        seeThroughGx = flver.GXLists.Count;
                        flver.GXLists.Add(seeThrough!.GX);
                    }
                    m.GXIndex = seeThroughGx;
                    m.Textures = seeThrough!.Samplers.Select(n => new FLVER2.Texture(n, "", uvScale, 0, 0, 0, 0, 0)).ToList();
                    blended++;
                    continue;
                }
                if (emissive is not null)
                {
                    // The glowing material is drawn with the GX list its own character uses for it.
                    if (!glowGx.TryGetValue(lamp!.Matbin, out var lampGx))
                    {
                        glowGx[lamp.Matbin] = lampGx = flver.GXLists.Count;
                        flver.GXLists.Add(lamp.GX);
                    }
                    m.GXIndex = lampGx;
                    m.Textures = lamp.Samplers.Select(n => new FLVER2.Texture(n, "", System.Numerics.Vector2.One, 0, 0, 0, 0, 0)).ToList();
                    glowing++;
                    continue;
                }
                if (flow is not null)
                {
                    m.Textures = ChrFlow.Textures(uvScale);
                    flowing++;
                    continue;
                }
                if (coat is not null)
                {
                    m.Textures = ChrFur.Textures();
                    furry.Add(i);
                    continue;
                }
                if (ghost is not null)
                {
                    m.Textures = ChrGhost.Textures();
                    ghosts.Add(i, ghost);
                    continue;
                }
                if (crystal is not null)
                {
                    m.Textures = ChrCrystal.Textures();
                    crystals.Add(i);
                    continue;
                }
                if (mail is not null)
                {
                    m.Textures = ChrMail.Textures();
                    mailed++;
                    continue;
                }
                if (veil is not null)
                {
                    m.Textures = ChrVeil.Textures(veil);
                    veils.Add(i, veil);
                    continue;
                }
                m.Textures = new[] { PlainAlbedo, PlainMetallic, PlainNormal }
                    .Select(n => new FLVER2.Texture(n, "", uvScale, 0, 0, 0, 0, 0)).ToList();
                continue;
            }
            // The template material whose name shares the most with this one (body, cloth, hair...), else its first.
            var templateMaterial = template.Materials.MaxBy(t => SharedWords(t.Name, m.Name)) ?? template.Materials[0];
            var templateMatbin = ModelPort.MatbinName(templateMaterial.MTD);
            var newMatbin = $"{templateMatbin}_{newTag}_{i}";
            m.MTD = templateMaterial.MTD.Replace(templateMatbin, newMatbin, StringComparison.OrdinalIgnoreCase);
            m.Textures = templateMaterial.Textures
                .Select(t => new FLVER2.Texture(t.ParamName, "", t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C))
                .ToList();
            materials.Add(new ChrMaterial(templateMatbin, newMatbin, albedo, normal, metallic));
        }

        foreach (var layout in flver.BufferLayouts)
            layout.RemoveAll(lm => lm.Semantic == FLVER.LayoutSemantic.Tangent && lm.Index > 0);
        foreach (var vertex in flver.Meshes.SelectMany(mesh => mesh.Vertices))
            if (vertex.Tangents.Count > 1)
                vertex.Tangents.RemoveRange(1, vertex.Tangents.Count - 1);
        // Elden Ring's character shaders read the vertex colour of index 1. DS3's do too, but for its chain mail's, 0.
        foreach (var layout in flver.BufferLayouts)
            if (!layout.Any(lm => lm.Semantic == FLVER.LayoutSemantic.VertexColor && lm.Index == 1) && layout.Find(lm => lm.Semantic == FLVER.LayoutSemantic.VertexColor) is { } only)
                only.Index = 1;
        var changed = new HashSet<FLVER2.BufferLayout>();
        foreach (var mesh in flver.Meshes)
        {
            var layouts = mesh.VertexBuffers.Select(b => flver.BufferLayouts[b.LayoutIndex]).ToList();
            if (layouts.Count == 0 || layouts.Any(l => l.Any(lm => lm.Semantic == FLVER.LayoutSemantic.VertexColor)))
                continue;
            var first = layouts[0];
            int uv = first.FindIndex(lm => lm.Semantic == FLVER.LayoutSemantic.UV);
            first.Insert(uv < 0 ? first.Count : uv, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1));
            changed.Add(first);
        }
        foreach (var mesh in flver.Meshes)
        {
            var layouts = mesh.VertexBuffers.Select(b => flver.BufferLayouts[b.LayoutIndex]).ToList();
            if (!layouts.Any(changed.Contains))
                continue;
            int colors = layouts.Sum(l => l.Count(lm => lm.Semantic == FLVER.LayoutSemantic.VertexColor));
            foreach (var vertex in mesh.Vertices)
                while (vertex.Colors.Count < colors)
                    vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 1f, 1f));
        }
        // Elden Ring's character meshes carry the vertex colour 1 0 0 1 (red, opaque) on every material but fur
        // (read off c3250, c3570, c3900, c4340, c4353). DS3's carry 1 0 1 1, blend materials their layer weight in
        // alpha (Pontiff's body goes down to 0), and meshes without colours (all of the Soul of Cinder's body) were
        // given white: on Elden Ring's shader those drew blank. Every ported vertex now carries Elden Ring's value.
        VertexColoursSet = 0;
        if (erColours)
            foreach (var vertex in flver.Meshes.SelectMany(mesh => mesh.Vertices))
                for (int c = 0; c < vertex.Colors.Count; c++)
                {
                    var old = vertex.Colors[c];
                    if (old.A != 1f || old.R != 1f || old.G != 0f || old.B != 0f)
                        VertexColoursSet++;
                    vertex.Colors[c] = new FLVER.VertexColor(1f, 1f, 0f, 0f);
                }
        ChrFur.Vertices(flver, flver.Meshes.Where(mesh => furry.Contains(mesh.MaterialIndex)));
        ChrGhost.Vertices(flver, ghosts);
        ChrCrystal.Vertices(flver, flver.Meshes.Where(mesh => crystals.Contains(mesh.MaterialIndex)));
        ChrVeil.Vertices(flver, veils);
        BuffersJoined = OneVertexBuffer(flver);
        var burning = embers.Values.Distinct().Select((look, number) => (look, Name: $"C[{newTag}]_ds3_ember{number}")).ToDictionary(e => e.look, e => e.Name);
        materials.AddRange(burning.Select(e => new ChrMaterial(ChrEmber.Matbin, e.Value, null, null, null) { Plain = true, TextureFolder = textureFolder, Ember = e.Key }));
        Embers = ChrEmber.Shells(flver, embers.ToDictionary(e => e.Key, e => burning[e.Value]));
        ClothPort.ThreeBuffers(flver, cloth ?? new HashSet<int>());
        Furry = furry.Count;
        Ghosts = ghosts.Count;
        Crystals = crystals.Count;
        Mailed = mailed;
        Veiled = veils.Count;
        SecondLayers = secondLayers;
        Glowing = glowing;
        SeeThrough = blended;
        SeeThroughSolid = blendedSolid;
        HairCutOut = cutByShader;
        Flowing = flowing;
        return materials;
    }

    /// <summary>From the last Convert on this thread: meshes whose vertex buffers were joined into one (<see cref="OneVertexBuffer"/>).</summary>
    [ThreadStatic] public static int BuffersJoined;

    /// <summary>
    /// Every mesh keeps its vertices in one vertex buffer (2026-11-26, Devin's 1.0.667 and 1.0.681: with Elden Ring's
    /// ray tracing on, the sunlight on the whole scene outside Firelink Shrine switched on and off from frame to
    /// frame and the frame rate halved). DS3 stores some meshes' vertices in two buffers (the Cemetery of Ash
    /// hollow, c1430, ported as c7043: its cape, chestpiece and tunic, buffer layouts 3 and 5); the port kept that
    /// split. Proven on Devin's PC from a save standing at a flickering spot, the same place and camera on every load
    /// (Work\reports\flicker-ab11): as built it flickered on 10 of 10 loads at 34 to 55 fps with the GPU at 84 to
    /// 100 %; with every c7043 off the map, with another model's FLVER in c7043's binder, or with only those three
    /// meshes deleted it was steady at 60 fps and 52 %, each time between two flickering as-built loads. One such
    /// character anywhere on the map was enough, on screen or not. The map's light values, its sky, map pieces and
    /// objects made no difference (rounds 6 to 10). With the three meshes kept and their buffers joined by this
    /// method (flicker-ab12) it was steady at 60 fps with one hollow and with all 25, each time between flickering
    /// as-built loads, and the hollow drew whole.
    /// <para>How common: 107 of the 162 ported characters had such meshes (467 of 1,871), mostly as the hollow's pair
    /// (position, normal, tangent / bitangent, skin, colour, UV); ported armour too; no map piece or object in the
    /// samples. Elden Ring's own characters keep a mesh in one buffer or in three (the third holds a second position,
    /// normal and tangent), never in two (60 vanilla characters read). Those three are a mesh a cloth moves, and so are
    /// DS3's two: <see cref="ClothPort.ThreeBuffers"/> splits the ones a cloth draws again.</para>
    /// <para>The members of a mesh's buffers are joined in buffer order into one layout (shared by every mesh with the
    /// same pair), and the mesh names one buffer with it. SoulsFormats keeps a mesh's vertices once whatever the
    /// buffers, so the vertex data itself does not change. Returns how many meshes were joined.</para>
    /// </summary>
    public static int OneVertexBuffer(FLVER2 flver)
    {
        var joined = new Dictionary<string, int>(StringComparer.Ordinal);
        int meshes = 0;
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.VertexBuffers.Count < 2)
                continue;
            var key = string.Join("+", mesh.VertexBuffers.Select(b => b.LayoutIndex));
            if (!joined.TryGetValue(key, out int index))
            {
                var layout = new FLVER2.BufferLayout();
                foreach (var member in mesh.VertexBuffers.SelectMany(b => flver.BufferLayouts[b.LayoutIndex]))
                    layout.Add(new FLVER.LayoutMember(member.Type, member.Semantic, member.Index));
                index = flver.BufferLayouts.Count;
                flver.BufferLayouts.Add(layout);
                joined[key] = index;
            }
            mesh.VertexBuffers = [new FLVER2.VertexBuffer(index)];
            meshes++;
        }
        return meshes;
    }

    /// <summary>The texture names (no folder, no extension) a DS3 model's materials use.</summary>
    public static HashSet<string> TextureNames(FLVER2 flver) =>
        flver.Materials.SelectMany(m => m.Textures).Where(t => t.Path.Length > 0)
            .Select(t => Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path))).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The paths of the DS3 maps a ported character is drawn with: colour, reflectance, normal, glow, and flowing goo's flow and height (not the detail, blood and shininess ones).</summary>
    public static List<string> DrawnTextures(FLVER2 flver) =>
        flver.Materials.SelectMany(m => m.Textures)
            .Where(t => t.Path.Length > 0 && !(t.ParamName.Contains("Emissive", StringComparison.Ordinal) && t.Path.Contains("SYSTEX", StringComparison.OrdinalIgnoreCase))
                        && System.Text.RegularExpressions.Regex.IsMatch(t.ParamName, @"g_(Diffuse|Specular|Bumpmap|Emissive)Texture2?$|_(Albedo|Reflectance|Normal|Emissive|Flow|Displacement)Map(_\d)?$|_Equip_Cm_\w*_(Opacity|BlendEdge)Texture$"))
            .Select(t => t.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The other characters whose textures a DS3 model uses, from its texture paths (chr\c2029\tex) and names (c6089_n).</summary>
    public static List<int> TextureOwners(FLVER2 flver, int ownChr)
    {
        var owners = new SortedSet<int>();
        foreach (var t in flver.Materials.SelectMany(m => m.Textures).Where(t => t.Path.Length > 0))
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(t.Path, @"(?:^|[\\/])c(\d{4})[\\/_]", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                if (int.Parse(match.Groups[1].Value) is var chr && chr != ownChr)
                    owners.Add(chr);
        return owners.ToList();
    }

    /// <summary>The "#NN#" a material name starts with (its display mask), or "".</summary>
    public static string MaskPrefix(string materialName) =>
        System.Text.RegularExpressions.Regex.Match(materialName, @"^\s*(#\d+#)").Groups[1].Value;

    /// <summary>
    /// A DS3 material file that cuts out by alpha: "_e" (edge), "_Edge", "_Alp" or "_al" after the shader's name
    /// ("C[ARSN]_e_Decal.mtd", hair, fur, cloth edges). Elden Ring's plain shader cuts out when its g_AlphaRef is set.
    /// </summary>
    // Which of a DS3 material's two layers its meshes show: their vertex colour's alpha is the second one's share.
    private static bool DrawsSecondLayer(FLVER2 flver, int material)
    {
        var shares = flver.Meshes.Where(mesh => mesh.MaterialIndex == material).SelectMany(mesh => mesh.Vertices)
            .Where(v => v.Colors.Count > 0).Select(v => v.Colors[0].A).ToList();
        return shares.Count > 0 && shares.Average() >= 0.5f;
    }

    /// <summary>DS3's fur shader (C[Fur].mtd, Fur_FDP.spx): two layers on two UV sets, see <see cref="ChrFur"/>.</summary>
    public static bool IsFur(string mtd) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(mtd)).StartsWith("C[Fur]", StringComparison.OrdinalIgnoreCase);

    /// <summary>A colour texture of hair strands: "c6040_Hair_01_a", "HR_F_1000_a" (DS3's hair parts), "..._hair_a".</summary>
    public static bool IsHairTexture(string? albedo) =>
        albedo is not null && (albedo.Contains("hair", StringComparison.OrdinalIgnoreCase)
                               || System.Text.RegularExpressions.Regex.IsMatch(albedo, @"(^|_)HR_[MFA]_\d{4}", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

    public static bool IsAlphaTested(string mtd)
    {
        var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(mtd));
        int close = name.IndexOf(']');
        return name[(close < 0 ? 0 : close + 1)..].Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Any(w => w.ToLowerInvariant() is "e" or "edge" or "alp" or "al");
    }

    /// <summary>
    /// Node flags as Elden Ring's character models carry them (read off vanilla c2100, c3060, c4300; DS3 leaves them
    /// 0): a node vertices are skinned to is a Bone (8), a node a dummy point hangs on a DummyOwner (2, both = 10),
    /// a mesh's own node a Mesh (4), and what nothing uses is Disabled (1). A node that only carries used nodes
    /// below it counts as a Bone. Ported weapons with flags 0 took no part in hits and showed their dummy points at
    /// the origin (ModelPort.SetNodeFlags); characters had the same flags until 1.0.255.
    /// </summary>
    public static void SetNodeFlags(FLVER2 flver)
    {
        var flags = new FLVER.Node.NodeFlags[flver.Nodes.Count];
        void Add(int node, FLVER.Node.NodeFlags flag)
        {
            if (node >= 0 && node < flags.Length)
                flags[node] |= flag;
        }
        foreach (var mesh in flver.Meshes)
        {
            Add(mesh.NodeIndex, FLVER.Node.NodeFlags.Mesh);
            foreach (var palette in mesh.BoneIndices)
                Add(palette, FLVER.Node.NodeFlags.Bone);
            foreach (var v in mesh.Vertices)
                for (int i = 0; i < 4; i++)
                    if (i == 0 || v.BoneWeights[i] > 0)
                        Add(v.BoneIndices[i], FLVER.Node.NodeFlags.Bone);
        }
        foreach (var dummy in flver.Dummies)
        {
            Add(dummy.ParentBoneIndex, FLVER.Node.NodeFlags.DummyOwner);
            Add(dummy.AttachBoneIndex, FLVER.Node.NodeFlags.DummyOwner);
        }
        for (int i = 0; i < flags.Length; i++)
        {
            if (flags[i] == 0)
                continue;
            for (int p = flver.Nodes[i].ParentIndex, guard = 0; p >= 0 && p < flags.Length && guard < flags.Length; p = flver.Nodes[p].ParentIndex, guard++)
                if (flags[p] == 0)
                    flags[p] = FLVER.Node.NodeFlags.Bone;
        }
        for (int i = 0; i < flags.Length; i++)
            flver.Nodes[i].Flags = flags[i] == 0 ? FLVER.Node.NodeFlags.Disabled : flags[i];
    }

    private static int SharedWords(string a, string b)
    {
        var words = (string s) => s.ToLowerInvariant().Split(['_', ' ', '[', ']', '#', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 1 && !(w[0] == 'c' && w.Skip(1).All(char.IsDigit))).ToHashSet();
        return words(a).Intersect(words(b)).Count();
    }

    internal static List<FLVER2.SkeletonSet.Bone> SkeletonFromNodes(FLVER2 flver) =>
        flver.Nodes.Select((node, i) => new FLVER2.SkeletonSet.Bone(i)
        {
            ParentIndex = node.ParentIndex,
            FirstChildIndex = node.FirstChildIndex,
            NextSiblingIndex = node.NextSiblingIndex,
            PreviousSiblingIndex = node.PreviousSiblingIndex,
        }).ToList();

    /// <summary>
    /// A shipped texture's name under its own model's tag: "c1100_0203_a" in the port of c1105 as c7007 becomes
    /// "c7007_c1100_0203_a", "dummy_n" in c7094 "c7094_dummy_n". Names that already start with the tag (the model's
    /// own, renamed by <see cref="TextureName"/>) stay.
    /// <para>The game finds a texture by its name alone, across every texture binder it has loaded. Up to 1.0.410 a
    /// texture DS3 borrows from another character (c1100's, which six DS3 hollows wear) or names generically kept its
    /// DS3 name, so several ported characters, and Elden Ring's own c3060 and c3900, held the same name: 70 names
    /// shared with Elden Ring's files and 304 between ported models (texture-names, 2026-11-12). When one of them
    /// unloaded, the others could lose that texture.</para>
    /// </summary>
    public static string Owned(string name, string tag) =>
        name.StartsWith(tag, StringComparison.OrdinalIgnoreCase) ? name : $"{tag}_{name}";

    /// <summary>
    /// <paramref name="rename"/>, then <see cref="Owned"/> for the DS3 textures this model ships (<paramref name="shipped"/>,
    /// DS3 names). A texture the model names but doesn't ship keeps the plain rename (it is found elsewhere, or not at all).
    /// </summary>
    public static Func<string, string> OwnedNames(Func<string, string> rename, string tag, IReadOnlySet<string> shipped) =>
        name => shipped.Contains(name) ? Owned(rename(name), tag) : rename(name);

    /// <summary>A DS3 texture name under the new character ID ("c1020_body_a" -> "c7003_body_a").</summary>
    public static string TextureName(string name, string oldTag, string newTag) =>
        name.Replace(oldTag, newTag, StringComparison.OrdinalIgnoreCase);

    public static bool IsDds(byte[]? bytes) => bytes is { Length: >= 128 } && bytes[0] == 'D' && bytes[1] == 'D' && bytes[2] == 'S' && bytes[3] == ' ';

    /// <summary>DS3 textures renamed to the new ID (<see cref="ConvertSurfaces"/> then turns them into Elden Ring's).</summary>
    public static TPF ConvertTpf(TPF tpf, int ds3Chr, int newChr, List<string>? leftOut = null)
    {
        string oldTag = $"c{ds3Chr:D4}", newTag = $"c{newChr:D4}";
        return ConvertTpf(tpf, n => TextureName(n, oldTag, newTag), leftOut);
    }

    /// <summary>The same for any texture binder: <paramref name="rename"/> gives each texture its new name.</summary>
    public static TPF ConvertTpf(TPF tpf, Func<string, string> rename, List<string>? leftOut = null)
    {
        // A texture that isn't a DDS file stops the whole binder's write (SoulsFormats reads each PC texture's DDS
        // header): 1.0.347, c6330 Big Locust ("%)!") and c6331 Small Locust ("??|") built on Elden Ring bodies.
        // A console texture gets its DDS header back; anything else is left out and named.
        foreach (var t in tpf.Textures.ToList())
        {
            if (IsDds(t.Bytes))
                continue;
            byte[]? headed = null;
            if (t.Platform != TPF.TPFPlatform.PC)
                try { headed = t.Headerize(); }
                catch (Exception e) when (e is not OutOfMemoryException) { }
            if (headed is not null && IsDds(headed))
            {
                t.Bytes = headed;
                continue;
            }
            tpf.Textures.Remove(t);
            leftOut?.Add($"{t.Name} ({tpf.Platform}, format {t.Format}, flags {t.Flags1}, {t.Bytes.Length} bytes, starts {System.Convert.ToHexString(t.Bytes.AsSpan(0, Math.Min(8, t.Bytes.Length)))})");
        }
        foreach (var t in tpf.Textures)
        {
            t.Name = rename(t.Name);
            t.Platform = TPF.TPFPlatform.PC;
        }
        return tpf;
    }

    /// <summary>
    /// Turns the DS3 textures the materials draw with into Elden Ring's (<see cref="Ds3Surface"/>), in <paramref name="textures"/>,
    /// and gives the materials with the colour and metal textures they now use. Every one gets a metal map: an unset
    /// sampler, or one that names a texture no file has, is drawn with whatever the game last had there.
    /// </summary>
    public static List<ChrMaterial> ConvertSurfaces(TPF textures, List<ChrMaterial> materials)
    {
        static Ds3Surface.Surface? Of(ChrMaterial m) => m is { Plain: true, Albedo: not null, Hair: null, Ghost: null, Mail: null, Veil: null } ? new(m.Albedo, m.Reflectance, m.Normal) : null;
        var before = new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in textures.Textures)
            before.TryAdd(t.Name, t);
        var made = Ds3Surface.Convert(textures, materials.Select(Of).OfType<Ds3Surface.Surface>());
        return [.. materials.Select(m => Of(m) is { } surface && made.TryGetValue(surface, out var now) ? m with { Albedo = now.Colour, Metallic = now.Metal } : m)
            .Select(m => m.Fur is { } fur ? m with { Fur = ChrFur.Maps(textures, fur, before) } : m)
            .Select(m => m.Ghost is { } ghost ? m with { Ghost = ChrGhost.Maps(textures, ghost, m.Character) } : m)
            .Select(m => m.Veil is { } veil ? m with { Veil = ChrVeil.Maps(textures, veil, m, before) } : m)
            .Select(m => m.Ember is { } ember ? m with { Ember = ember with { White = ChrMaps.White(textures, m.Character) } } : m)
            .Zip(materials, (m, old) => m.Crystal is { } crystal ? m with { Crystal = ChrCrystal.Maps(textures, crystal, old, before) } : m)];
    }

    /// <summary>
    /// The low-quality copy of a character's textures, as Elden Ring keeps it in cXXXX_l.texbnd: every texture under
    /// its name + "_l", two sizes down (the Imp's 1024 body is 256 there).
    /// </summary>
    public static TPF LowTpf(TPF high)
    {
        var low = new TPF { Platform = high.Platform, Encoding = high.Encoding, Flag2 = high.Flag2 };
        foreach (var t in high.Textures)
            low.Textures.Add(new TPF.Texture(t.Name + "_l", t.Format, t.Flags1, DropMips(t.Bytes, 2), TPF.TPFPlatform.PC));
        return low;
    }

    /// <summary>Bytes per 4x4 block of a block-compressed DDS (8 or 16), 0 for anything else.</summary>
    private static int BlockBytes(byte[] dds)
    {
        var fourCc = System.Text.Encoding.ASCII.GetString(dds, 84, 4);
        if (fourCc == "DX10")
        {
            if (dds.Length < 148 || BitConverter.ToInt32(dds, 140) > 1 || (BitConverter.ToInt32(dds, 136) & 0x4) != 0)
                return 0; // texture arrays and cube maps are left alone
            return BitConverter.ToInt32(dds, 128) switch
            {
                >= 70 and <= 72 => 8,   // BC1
                >= 73 and <= 78 => 16,  // BC2, BC3
                >= 79 and <= 81 => 8,   // BC4
                >= 82 and <= 84 => 16,  // BC5
                >= 94 and <= 99 => 16,  // BC6H, BC7
                _ => 0,
            };
        }
        return fourCc switch
        {
            "DXT1" or "ATI1" or "BC4U" or "BC4S" => 8,
            "DXT2" or "DXT3" or "DXT4" or "DXT5" or "ATI2" or "BC5U" or "BC5S" => 16,
            _ => 0,
        };
    }

    /// <summary>
    /// A block-compressed DDS without its <paramref name="drop"/> largest mip levels (fewer when it has too few, or
    /// would get smaller than 4 pixels). Anything else (uncompressed, cube map, a length that doesn't add up) is
    /// returned as it is.
    /// </summary>
    public static byte[] DropMips(byte[] dds, int drop)
    {
        if (dds.Length < 128 || dds[0] != 'D' || dds[1] != 'D' || dds[2] != 'S' || BlockBytes(dds) is not (> 0 and var block))
            return dds;
        if ((BitConverter.ToInt32(dds, 112) & 0x200) != 0)
            return dds; // legacy cube map
        int header = System.Text.Encoding.ASCII.GetString(dds, 84, 4) == "DX10" ? 148 : 128;
        int height = BitConverter.ToInt32(dds, 12), width = BitConverter.ToInt32(dds, 16), mips = Math.Max(1, BitConverter.ToInt32(dds, 28));
        long MipSize(int level) => (long)Math.Max(1, ((width >> level) + 3) / 4) * Math.Max(1, ((height >> level) + 3) / 4) * block;
        long total = 0;
        for (int m = 0; m < mips; m++)
            total += MipSize(m);
        if (header + total != dds.Length)
            return dds;
        int n = 0;
        while (n < drop && n + 1 < mips && (width >> (n + 1)) >= 4 && (height >> (n + 1)) >= 4)
            n++;
        if (n == 0)
            return dds;
        long skip = 0;
        for (int m = 0; m < n; m++)
            skip += MipSize(m);
        var result = new byte[dds.Length - skip];
        Array.Copy(dds, 0, result, 0, header);
        Array.Copy(dds, header + skip, result, header, dds.Length - header - skip);
        BitConverter.GetBytes(height >> n).CopyTo(result, 12);
        BitConverter.GetBytes(width >> n).CopyTo(result, 16);
        BitConverter.GetBytes((int)MipSize(n)).CopyTo(result, 20);
        BitConverter.GetBytes(mips - n).CopyTo(result, 28);
        return result;
    }
    /// <summary>From the last Convert on this thread: fur materials on Elden Ring's fur shader (<see cref="ChrFur"/>).</summary>
    [ThreadStatic] public static int Furry;
    /// <summary>From the last Convert on this thread: ghosts on Elden Ring's ghost shader (<see cref="ChrGhost"/>).</summary>
    [ThreadStatic] public static int Ghosts;
    /// <summary>From the last Convert on this thread: crystals on Elden Ring's crystal shader (<see cref="ChrCrystal"/>).</summary>
    [ThreadStatic] public static int Crystals;
    /// <summary>From the last Convert on this thread: chain mail on Elden Ring's (<see cref="ChrMail"/>).</summary>
    [ThreadStatic] public static int Mailed;
    /// <summary>From the last Convert on this thread: meshes copied for DS3's crawling embers (<see cref="ChrEmber"/>).</summary>
    [ThreadStatic] public static int Embers;
    /// <summary>From the last Convert on this thread: DS3 veils on Elden Ring's cloth, crystal and ghost shaders (<see cref="ChrVeil"/>).</summary>
    [ThreadStatic] public static int Veiled;
    /// <summary>From the last Convert on this thread: glow maps left out because DS3 draws them at strength 0.</summary>
    [ThreadStatic] public static int GlowDark;

    /// <summary>From the last Convert on this thread: glow maps on the shader whose strength a SpEffect can change (<see cref="ChrGlow.Template.Live"/>).</summary>
    [ThreadStatic] public static int GlowLive;
}

/// <summary>
/// A material a ported character needs: a copy of an Elden Ring MATBIN whose albedo, normal and metallic samplers
/// name DS3's textures. Plain: the copy is of a plain character material (C[AMSN].spx) with neutral values and all
/// three samplers set (none = no texture). Otherwise it is the template's material, where null keeps the template's
/// texture for that sampler and shared detail maps stay.
/// </summary>
public sealed record ChrMaterial(string TemplateMatbin, string NewMatbin, string? Albedo, string? Normal, string? Metallic)
{
    private const string Target = "/material/allmaterial_dlc02.matbinbnd.dcx";

    /// <summary>The vanilla material plain ones are copied from (Torrent's body: C[AMSN].spx, three own textures, neutral values).</summary>
    public const string PlainSource = "C[c3250]_Horse_Body";
    private const string PlainShader = @"\C[AMSN].spx";

    public bool Plain { get; init; }
    public bool AlphaTest { get; init; }
    /// <summary>DS3's reflectance map by its new name, before <see cref="ChrModel.ConvertSurfaces"/> made the metal map of it.</summary>
    public string? Reflectance { get; init; }
    /// <summary>DS3 draws it see-through: the Elden Ring blend mode (2 alpha, 4 additive) and alpha cut its copy gets (<see cref="ChrBlend"/>); 0 = solid.</summary>
    public int BlendMode { get; init; }
    public int AlphaRef { get; init; }
    /// <summary>A see-through material that leaves the depth alone, as DS3's file says (<see cref="ChrBlend.Ds3Draw"/>).</summary>
    public bool NoDepth { get; init; }
    /// <summary>g_AlphaRef's second value, on a cut-out material (<see cref="ChrBlend.Ds3Draw.Cut"/>).</summary>
    public int AlphaSpread { get; init; }
    /// <summary>How strongly the glow map is drawn and blooms (<see cref="Ds3Glow"/>).</summary>
    public Ds3Glow.Look Glow { get; init; }
    /// <summary>DS3's glow map: the material is a copy of Elden Ring's glowing character material (<see cref="ChrGlow"/>).</summary>
    public string? Emissive { get; init; }
    /// <summary>Where a plain material's samplers say its textures are (the game finds them by file name).</summary>
    public string TextureFolder { get; init; } = "";
    /// <summary>How many times a plain material's textures repeat across the UVs (DS3's albedo tiling; 1 1 for most).</summary>
    public System.Numerics.Vector2 UvScale { get; init; } = System.Numerics.Vector2.One;

    /// <summary>DS3's flowing goo: the material is Elden Ring's flowing character material (<see cref="ChrFlow"/>).</summary>
    public ChrFlow.Look? Flow { get; init; }
    /// <summary>DS3's fur: the material is Elden Ring's fur material (<see cref="ChrFur"/>).</summary>
    public ChrFur.Look? Fur { get; init; }
    /// <summary>A DS3 ghost: the material is Elden Ring's ghost material (<see cref="ChrGhost"/>).</summary>
    public ChrGhost.Look? Ghost { get; init; }
    /// <summary>A DS3 crystal: the material is Elden Ring's crystal material (<see cref="ChrCrystal"/>).</summary>
    public ChrCrystal.Look? Crystal { get; init; }
    /// <summary>DS3 chain mail: the material is Elden Ring's (<see cref="ChrMail"/>), and the maps are in their final form.</summary>
    public ChrMail.Look? Mail { get; init; }
    /// <summary>A DS3 veil: the material is the Elden Ring one its kind is drawn with (<see cref="ChrVeil"/>).</summary>
    public ChrVeil.Look? Veil { get; init; }
    /// <summary>DS3's crawling embers: the material of a copy of the mesh that draws them alone (<see cref="ChrEmber"/>).</summary>
    public ChrEmber.Look? Ember { get; init; }
    /// <summary>A person's hair, eyebrows or beard: the material is Elden Ring's for them (<see cref="ChrHair"/>), and the maps are in their final form.</summary>
    public ChrHair.Look? Hair { get; init; }
    /// <summary>A cloth moves the meshes drawn with it: the material is the cloth twin of its shader (<see cref="ClothPort.ClothShader"/>).</summary>
    public bool Cloth { get; init; }
    /// <summary>The character it was made for: the name between the brackets of <see cref="NewMatbin"/> (c7128).</summary>
    public string Character => NewMatbin.IndexOf('[') is >= 0 and var from && NewMatbin.IndexOf(']') is var to && to > from ? NewMatbin[(from + 1)..to] : NewMatbin;

    /// <summary>The new material, made from <paramref name="matbin"/> (changed in place), and how many samplers now name a DS3 texture.</summary>
    public int Apply(MATBIN matbin)
    {
        int swapped = Fur is not null ? ChrFur.Apply(matbin, this, Fur)
            : Ghost is not null ? ChrGhost.Apply(matbin, this, Ghost)
            : Crystal is not null ? ChrCrystal.Apply(matbin, this, Crystal)
            : Mail is not null ? ChrMail.Apply(matbin, this, Mail)
            : Veil is not null ? ChrVeil.Apply(matbin, this, Veil)
            : Ember is not null ? ChrEmber.Apply(matbin, this, Ember)
            : Hair is not null ? ChrHair.Apply(matbin, this, Hair)
            : Fill(matbin);
        if (Cloth)
            ClothPort.ClothShader(matbin);
        matbin.SourcePath = matbin.SourcePath.Replace(ModelPort.MatbinName(matbin.SourcePath), NewMatbin, StringComparison.OrdinalIgnoreCase);
        return swapped;
    }

    private int Fill(MATBIN matbin)
    {
        int swapped = 0;
        foreach (var sampler in matbin.Samplers)
        {
            var texture = sampler.Type.Contains("Emissive", StringComparison.OrdinalIgnoreCase) ? Emissive
                : sampler.Type.Contains("Albedo", StringComparison.OrdinalIgnoreCase) ? Albedo
                : sampler.Type.Contains("Normal", StringComparison.OrdinalIgnoreCase) ? Normal
                : sampler.Type.Contains("Metallic", StringComparison.OrdinalIgnoreCase) ? Metallic
                : null;
            if (Plain)
            {
                sampler.Path = texture is null ? "" : $"{TextureFolder}{texture}.tif";
                swapped += texture is null ? 0 : 1;
                continue;
            }
            // Only the template's own textures are swapped; shared detail maps (Model\parts\tex) stay. Until 1.0.255
            // this skipped every path with "\tex\" in it, which is all of them: ported enemies wore their template's textures.
            if (texture is null || sampler.Path.Length == 0 || !IsOwnTexture(sampler.Path))
                continue;
            var leaf = ItemText.Leaf(sampler.Path);
            sampler.Path = sampler.Path[..^leaf.Length] + texture + Path.GetExtension(leaf);
            swapped++;
        }
        if (Plain)
        {
            Ds3Glow.Neutral(matbin, Glow);
            foreach (var p in matbin.Params)
                switch (p.Name)
                {
                    case "g_AlphaRef": p.Value = new[] { AlphaRef, AlphaSpread }; break;
                    case "g_BlendMode": p.Value = BlendMode; break;
                    case "g_GX_bDisableDepthWrite" when BlendMode > 0: p.Value = NoDepth; break;
                    case "group_1_CommonUV-UVParam": p.Value = new[] { UvScale.X, UvScale.Y }; break;
                }
        }
        if (Plain && Flow is not null)
        {
            ChrFlow.Apply(matbin, Flow, TextureFolder);
            swapped++;
        }
        return swapped;
    }

    /// <summary>A character's own texture (Model\chr\cNNNN\tex), not a shared detail map (Model\parts\tex).</summary>
    public static bool IsOwnTexture(string samplerPath) =>
        !samplerPath.Contains(@"\parts\tex\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Adds the materials to the DLC02 material binder, starting from the one port-weapons already wrote to the mod
    /// folder (its weapon materials stay; a material of the same name from an earlier build is replaced), and returns
    /// the file written.
    /// </summary>
    public static string Write(PorterContext ctx, GameArchives er, IEnumerable<ChrMaterial> materials)
    {
        var templates = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var binder in Explore.MaterialBinders)
            foreach (var f in BND4.Read(er.Read(binder)).Files)
                templates.TryAdd(Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)), f);
        var modPath = ctx.ModPath("material", ItemText.Leaf(Target));
        var (_, compression) = er.ReadWithCompression(Target);
        var bnd = BND4.Read(File.Exists(modPath) ? DCX.Decompress(File.ReadAllBytes(modPath)) : er.Read(Target));
        // Vanilla binders hold a few names twice (C[Ghost]); the first one counts.
        var existing = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in bnd.Files)
            existing.TryAdd(Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)), f);
        int nextId = bnd.Files.Max(f => f.ID) + 1, added = 0, replaced = 0, missing = 0, plain = 0, textures = 0;
        BinderFile? plainSource = null;
        // Characters convert side by side and hand their materials over as they finish: in that order the binder's
        // files (and their IDs) came out in another order every build (warm8 to warm10, 12-21). Sorted by name, then by
        // what each one names, the same port writes the same binder.
        var sorted = materials
            .OrderBy(m => m.NewMatbin, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.NewMatbin, StringComparer.Ordinal)
            .ThenBy(m => m.TemplateMatbin, StringComparer.Ordinal).ThenBy(m => m.Albedo, StringComparer.Ordinal)
            .ThenBy(m => m.Normal, StringComparer.Ordinal).ThenBy(m => m.Metallic, StringComparer.Ordinal);
        foreach (var m in sorted.DistinctBy(m => m.NewMatbin, StringComparer.OrdinalIgnoreCase))
        {
            if (!templates.TryGetValue(m.TemplateMatbin, out var templateFile) && m is { Plain: true, Fur: null, Ghost: null, Crystal: null, Mail: null, Veil: null, Ember: null, Hair: null })
                // Not this game version's name for it: any plain character material will do, its values are reset.
                templateFile = plainSource ??= templates.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => t.Value)
                    .FirstOrDefault(f => MATBIN.Read(f.Bytes) is var mb && mb.ShaderPath.EndsWith(PlainShader, StringComparison.OrdinalIgnoreCase) && mb.Samplers.Count == 3);
            if (templateFile is null)
            {
                missing++;
                continue;
            }
            var matbin = MATBIN.Read(templateFile.Bytes);
            textures += m.Apply(matbin);
            plain += m.Plain ? 1 : 0;
            var sourceName = Path.GetFileNameWithoutExtension(ItemText.Leaf(templateFile.Name));
            var name = templateFile.Name.Replace(sourceName, m.NewMatbin, StringComparison.OrdinalIgnoreCase);
            if (existing.TryGetValue(m.NewMatbin, out var old))
            {
                old.Bytes = matbin.Write();
                replaced++;
                continue;
            }
            var file = new BinderFile(templateFile.Flags, nextId++, name, matbin.Write());
            bnd.Files.Add(file);
            existing[m.NewMatbin] = file;
            added++;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(modPath)!);
        File.WriteAllBytes(modPath, DcxPack.Compress(bnd.Write(), compression));
        Console.WriteLine($"enemies: materials: {added} added to {ItemText.Leaf(Target)}, {replaced} replaced; {plain} plain character materials, {textures} DS3 textures named"
            + (missing > 0 ? $"; FAIL: {missing} source materials not found, those meshes will not draw right" : ""));
        return modPath;
    }
}
