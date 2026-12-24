using System.Text;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Converts a DS3 weapon model binder (parts\wp_a_NNNN.partsbnd) into an Elden Ring one under a new model ID.
/// Geometry and textures come from DS3; the binder layout and FLVER header come from the Elden Ring template weapon, the
/// materials and GX lists from Elden Ring's plain weapon materials (<see cref="WeaponMaterials"/>), since those are what
/// Elden Ring's renderer expects.
/// </summary>
public static class ModelPort
{
    public sealed record ConvertedModel(BND4 Binder, DCX.CompressionInfo Compression, List<Enemies.ChrMaterial> Materials)
    {
        /// <summary>For a shield: the turn ShieldShape chose from the main model (identity when none), for its LOD.</summary>
        public System.Numerics.Matrix4x4? ShapeTurn { get; init; }
    }

    /// <summary>A shield's shape turn: decided once from the binder's first model, then applied to every model in it.</summary>
    private sealed class ShapeState
    {
        public System.Numerics.Matrix4x4? Turn;
    }

    /// <summary>Which of the port's textures a MATBIN sampler type takes, or null if none.</summary>
    public static string? SlotKind(string samplerType) =>
        samplerType.Contains("Emissive", StringComparison.OrdinalIgnoreCase) ? "emissive"
        : samplerType.Contains("Albedo", StringComparison.OrdinalIgnoreCase) ? "albedo"
        : samplerType.Contains("Normal", StringComparison.OrdinalIgnoreCase) ? "normal"
        : samplerType.Contains("Metallic", StringComparison.OrdinalIgnoreCase) ? "metallic"
        : null;

    public static string PartsPath(int modelId, bool lod = false) =>
        $"/parts/wp_a_{modelId:D4}{(lod ? "_l" : "")}.partsbnd.dcx";

    /// <summary>Converts one DS3 weapon binder onto its Elden Ring template's. A non-null <paramref name="hold"/> marks a
    /// shield (WeaponHold): each model gets its part's hold turn, and when the shield hangs on the template's dummy its
    /// shape is then laid on the template's (ShieldShape), or turned by <paramref name="shapeTurn"/> when the main model
    /// already decided it (the LOD).</summary>
    public static ConvertedModel? Convert(GameArchives ds3, GameArchives er, int ds3Model, int templateModel, int newModel, bool lod,
        WeaponHold.Hold? hold = null, System.Numerics.Matrix4x4? shapeTurn = null, IReadOnlyCollection<string>? mainMatbins = null)
    {
        var shape = hold is { MatchShape: true } ? new ShapeState { Turn = shapeTurn } : null;
        var ds3Path = PartsPath(ds3Model, lod);
        var erPath = PartsPath(templateModel, lod);
        if (!ds3.Contains(ds3Path) || !er.Contains(erPath))
            return null;

        var source = BND4.Read(ds3.Read(ds3Path));
        var (templateBytes, compression) = er.ReadWithCompression(erPath);
        var template = BND4.Read(templateBytes);
        var templateFlver = template.Files.Where(f => FLVER2.Is(f.Bytes)).Select(f => FLVER2.Read(f.Bytes)).First();
        var templateFlverName = template.Files.First(f => FLVER2.Is(f.Bytes)).Name;
        string oldTag = $"WP_A_{ds3Model:D4}", tmplTag = $"WP_A_{templateModel:D4}", newTag = $"WP_A_{newModel:D4}";
        var folder = templateFlverName[..(templateFlverName.Replace('/', '\\').LastIndexOf('\\') + 1)].Replace(tmplTag, newTag);

        var materials = new List<Enemies.ChrMaterial>();
        var files = new List<BinderFile>();
        var clothFiles = new List<BinderFile>();
        var moving = new HashSet<int>();
        var ds3Mtds = Enemies.ChrBlend.Ds3Mtds(ds3);
        var seeThrough = source.Files.Where(f => FLVER2.Is(f.Bytes)).SelectMany(f => FLVER2.Read(f.Bytes).Materials)
            .Any(m => ds3Mtds.TryGetValue(Enemies.ChrBlend.Key(m.MTD), out var draw) && draw.Blended) ? Enemies.ChrBlend.Find(er) : null;
        // Parts DS3 hides with each model's idle animation (the Black Blade's scabbard), for the models that animation doesn't
        // come along for: see WeaponHiddenParts. A LOD binder has no anibnd of its own; the main binder's says what to hide.
        var hiddenByPart = new Dictionary<int, HashSet<string>>();
        BND4? mainParts = null;
        HashSet<string> HiddenBones(int part)
        {
            if (hiddenByPart.TryGetValue(part, out var known))
                return known;
            var bones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IBinder parts = source;
            if (WeaponHiddenParts.AnibndFor(source, part) is null && lod && ds3.Contains(PartsPath(ds3Model)))
                parts = mainParts ??= BND4.Read(ds3.Read(PartsPath(ds3Model)));
            bones = WeaponHiddenParts.IdleHiddenBones(parts, part, out var note);
            if (note.Length > 0)
                Console.WriteLine($"models: {oldTag}{(lod ? " LOD" : "")} model {part}: hidden parts not read: {note}");
            return hiddenByPart[part] = bones;
        }
        foreach (var file in source.Files)
        {
            var leaf = ItemText.Leaf(file.Name).Replace(oldTag, newTag, StringComparison.OrdinalIgnoreCase);
            if (FLVER2.Is(file.Bytes))
            {
                var flver = FLVER2.Read(file.Bytes);
                var stem = Path.GetFileNameWithoutExtension(leaf);
                int part = WeaponHiddenParts.PartOf(file.Name);
                // The model moves by its own bones: DS3's animations come along (WeaponAnimPort) and hide what DS3 hides. The
                // others get their nodes baked in, and what DS3's idle animation hides pulled together: a LOD, which has no
                // animations of its own, and a shield turned onto Elden Ring's hold, which DS3's bones would move in DS3's.
                bool turned = hold is { MatchShape: true } || hold is not null && !hold.TurnFor(part).IsIdentity;
                bool moves = WeaponAnimPort.Ds3Binder(source, part) is not null;
                if (moves && turned)
                {
                    moves = false;
                    Console.WriteLine($"models: {oldTag} -> {newTag} {ItemText.Leaf(file.Name)}: keeps its idle pose: it is turned onto Elden Ring's shield hold, and DS3's animations are not");
                }
                if (moves)
                    moving.Add(part);
                if (moves && WeaponAnimPort.Weigh(flver) is > 0 and var weighed)
                    Console.WriteLine($"models: {oldTag} -> {newTag} {ItemText.Leaf(file.Name)}: {weighed} meshes weighted to the node they hang on, which DS3's animations move");
                var (clothHkx, clothLists) = part == 0 && !turned ? Enemies.ClothPort.FilesOf(source) : default;
                var (cloth, clothMeshes, clothNote) = Enemies.ClothPort.Prepare(clothHkx, clothLists, flver);
                if (clothNote is not null)
                    Console.WriteLine($"models: {oldTag} -> {newTag}{(lod ? " LOD" : "")}: {clothNote}");
                var hiddenMeshes = new List<int>();
                var hiddenBones = moves ? [] : HiddenBones(part);
                if (WeaponHiddenParts.Collapse(flver, hiddenBones, hiddenMeshes) is > 0 and var moved)
                    Console.WriteLine($"models: {oldTag} -> {newTag}{(lod ? " LOD" : "")} {ItemText.Leaf(file.Name)}: hid {moved} vertices in meshes " +
                                      $"{string.Join(", ", hiddenMeshes)} on bones DS3's idle animation hides ({string.Join(", ", hiddenBones.Order())})");
                ConvertFlver(flver, templateFlver, stem, oldTag, newTag, materials, WeaponMaterials.Find(er), ds3Mtds, seeThrough, hold?.TurnFor(part), shape,
                    lod ? mainMatbins ?? [] : null, clothMeshes);
                FlverMaterialNumbers.Apply(flver);
                // One vertex buffer per mesh: DS3's two-buffer meshes made Elden Ring's ray tracing flicker (ChrModel.OneVertexBuffer).
                // The ones a cloth moves have the three Elden Ring's cloth writes to.
                Enemies.ChrModel.OneVertexBuffer(flver);
                Enemies.ClothPort.ThreeBuffers(flver, clothMeshes ?? []);
                files.Add(new BinderFile(file.Flags, file.ID, folder + leaf, flver.Write()));
                if (cloth is not null)
                {
                    Enemies.ClothPort.MeshesOf(flver, cloth.Meshes, out var lost);
                    if (lost.Count > 0)
                        throw new InvalidDataException($"the converted model lacks {lost.Count} of the meshes its cloth moves ({lost[0].Node})");
                    clothFiles = Enemies.ClothPort.PartFiles(cloth, clothLists!, flver, file.Flags, folder, newTag);
                }
            }
            else if (TPF.Is(file.Bytes))
            {
                files.Add(new BinderFile(file.Flags, file.ID, folder + leaf, ConvertTpf(TPF.Read(file.Bytes), oldTag, newTag).Write()));
            }
        }
        // DS3's own skeletons and idle animations; its moves come once the moveset port has numbered them (WeaponAnimPort). A
        // cloth hangs on the same skeleton, so its own copy goes only where DS3 has no other.
        var skeletons = WeaponAnimPort.Skeletons(source, moving, files.FirstOrDefault()?.Flags ?? SoulsFormats.Binder.FileFlags.Flag1, folder, newTag);
        files.AddRange(skeletons);
        files.AddRange(clothFiles.Where(f => !skeletons.Exists(s => s.ID == f.ID)));
        files.Sort((a, b) => a.ID.CompareTo(b.ID));

        template.Files = files;
        return new ConvertedModel(template, compression, materials) { ShapeTurn = shape?.Turn };
    }

    private static void ConvertFlver(FLVER2 flver, FLVER2 template, string stem, string oldTag, string newTag,
        List<Enemies.ChrMaterial> materials, WeaponMaterials.Set erMaterials, IReadOnlyDictionary<string, Enemies.ChrBlend.Ds3Draw> ds3Mtds,
        Enemies.ChrGlow.Template? seeThrough, System.Numerics.Matrix4x4? holdTurn = null, ShapeState? shape = null,
        IReadOnlyCollection<string>? lodOfMain = null, IReadOnlySet<int>? clothMeshes = null)
    {
        var bboxMin = flver.Header.BoundingBoxMin;
        var bboxMax = flver.Header.BoundingBoxMax;
        flver.Header = template.Header;
        flver.Header.BoundingBoxMin = bboxMin;
        flver.Header.BoundingBoxMax = bboxMax;

        // Node transforms baked into the meshes, unique node names (WeaponNodes).
        if (WeaponNodes.Bake(flver) is { } baked)
            Console.WriteLine($"models: {stem}: {baked}");
        if (WeaponNodes.UniqueNames(flver) is > 0 and var renamed)
            Console.WriteLine($"models: {stem}: renamed {renamed} nodes whose names repeated ignoring case");
        // Shields: turned from DS3's hold frame onto Elden Ring's (WeaponHold).
        if (holdTurn is { } turn && !turn.IsIdentity && !WeaponHold.Apply(flver, turn))
            Console.WriteLine($"models: {stem}: shield hold turn skipped (its nodes still place the meshes)");
        // Shields: laid on the shape of the Elden Ring shield they are built on (ShieldShape).
        if (shape is not null)
        {
            if (shape.Turn is null)
            {
                shape.Turn = System.Numerics.Matrix4x4.Identity;
                var mine = ShieldShape.Measure(ShieldShape.Points(flver));
                var theirs = ShieldShape.Measure(ShieldShape.Points(template));
                if (mine is null || theirs is null)
                    Console.WriteLine($"models: {stem}: shield shape: too few vertices to measure, left as it is");
                else
                {
                    var match = ShieldShape.Match(mine, theirs);
                    if (match.Turn is { } m)
                        shape.Turn = m;
                    Console.WriteLine($"models: {stem}: shield shape: {match.Note} (ported {mine}; template {theirs})");
                }
            }
            if (!shape.Turn.Value.IsIdentity && !WeaponHold.Apply(flver, shape.Turn.Value))
                Console.WriteLine($"models: {stem}: shield shape turn skipped (its nodes still place the meshes)");
        }

        // FLVER 0x20017+ stores a skeleton set, which DS3 models (0x20014) lack. Elden Ring weapons use one bone
        // per node with the node's own hierarchy, in both the base and the full skeleton.
        flver.Skeletons = new FLVER2.SkeletonSet
        {
            BaseSkeleton = SkeletonFromNodes(flver),
            AllSkeletons = SkeletonFromNodes(flver),
        };

        SetNodeFlags(flver);

        materials.AddRange(WeaponMaterials.Convert(flver, stem, name => TextureName(name, oldTag, newTag), erMaterials, seeThrough, ds3Mtds, lodOfMain, clothMeshes));

        // Elden Ring vertices carry one tangent; DS3's second tangent (and its layout member) is dropped.
        foreach (var layout in flver.BufferLayouts)
            layout.RemoveAll(m => m.Semantic == FLVER.LayoutSemantic.Tangent && m.Index > 0);
        foreach (var vertex in flver.Meshes.SelectMany(m => m.Vertices))
            if (vertex.Tangents.Count > 1)
                vertex.Tangents.RemoveRange(1, vertex.Tangents.Count - 1);

        // Elden Ring's weapon shader reads VertexColor1; some DS3 layouts have none. Meshes can share layouts, so
        // first add the member once to the first layout of each color-less mesh, then pad the colors of every
        // vertex whose layouts now carry more color members than it has.
        var changed = new HashSet<FLVER2.BufferLayout>();
        foreach (var mesh in flver.Meshes)
        {
            var layouts = mesh.VertexBuffers.Select(b => flver.BufferLayouts[b.LayoutIndex]).ToList();
            if (layouts.Count == 0 || layouts.Any(l => l.Any(m => m.Semantic == FLVER.LayoutSemantic.VertexColor)))
                continue;
            var first = layouts[0];
            int uv = first.FindIndex(m => m.Semantic == FLVER.LayoutSemantic.UV);
            first.Insert(uv < 0 ? first.Count : uv,
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1));
            changed.Add(first);
        }
        foreach (var mesh in flver.Meshes)
        {
            var layouts = mesh.VertexBuffers.Select(b => flver.BufferLayouts[b.LayoutIndex]).ToList();
            if (!layouts.Any(changed.Contains))
                continue;
            int colors = layouts.Sum(l => l.Count(m => m.Semantic == FLVER.LayoutSemantic.VertexColor));
            foreach (var vertex in mesh.Vertices)
                while (vertex.Colors.Count < colors)
                    vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 1f, 1f));
        }

        // Culling boxes in Elden Ring's form, from the (baked) vertices.
        WeaponNodes.SetBounds(flver);

        // Elden Ring's weapons all carry one vertex colour, (1,0,0,1), and its plain shader reads the red. DS3's mean
        // something else (most are (1,0,0.41,1)), so every ported vertex takes Elden Ring's.
        foreach (var vertex in flver.Meshes.SelectMany(m => m.Vertices))
            for (int c = 0; c < vertex.Colors.Count; c++)
                vertex.Colors[c] = new FLVER.VertexColor(1f, 1f, 0f, 0f);
    }

    /// <summary>
    /// Elden Ring's FLVER (0x2001A) flags every node with its role: DummyOwner on the nodes dummy polys hang on
    /// (Dummy_Plan, Dummy_SFX), Mesh and Bone on the node the mesh is bound to (its own weapon models: WP_A_0612's
    /// "WP_A_0612" is Mesh | Bone, its dummy nodes DummyOwner). DS3's FLVER (0x20014) left the field 0 on every node
    /// but a Disabled one, and the converted models kept 0, so the game had no owner for the hit spheres (dummy
    /// polys 100-140) and weapon effects: ported weapons hit nothing and their hit effects played off the weapon.
    /// </summary>
    internal static void SetNodeFlags(FLVER2 flver)
    {
        var dummyOwners = flver.Dummies.SelectMany(d => new[] { (int)d.ParentBoneIndex, (int)d.AttachBoneIndex }).Where(i => i >= 0).ToHashSet();
        var meshNodes = flver.Meshes.Select(m => m.NodeIndex).Where(i => i >= 0).ToHashSet();
        // A weighted mesh names its bones in its vertices (its own list is empty in both games' weapons), and a bone hangs on
        // the ones above it: all of those are bones, its own node is a mesh only (Elden Ring's WP_A_0800 and WP_A_0882).
        var rigid = flver.Meshes.Where(m => !m.UseBoneWeights).Select(m => m.NodeIndex).ToHashSet();
        var bones = flver.Meshes.SelectMany(m => m.BoneIndices).Where(i => i >= 0).ToHashSet();
        foreach (var mesh in flver.Meshes.Where(m => m.UseBoneWeights && m.BoneIndices.Count == 0))
            foreach (var v in mesh.Vertices)
                for (int k = 0; k < 4; k++)
                    if (v.BoneWeights[k] > 0)
                        for (int n = v.BoneIndices[k]; n >= 0 && n < flver.Nodes.Count && bones.Add(n); n = flver.Nodes[n].ParentIndex) { }
        for (int i = 0; i < flver.Nodes.Count; i++)
        {
            var node = flver.Nodes[i];
            if (node.Flags.HasFlag(FLVER.Node.NodeFlags.Disabled))
                continue;
            var flags = (FLVER.Node.NodeFlags)0;
            if (dummyOwners.Contains(i))
                flags |= FLVER.Node.NodeFlags.DummyOwner;
            if (meshNodes.Contains(i))
                flags |= FLVER.Node.NodeFlags.Mesh | (rigid.Contains(i) ? FLVER.Node.NodeFlags.Bone : 0);
            if (bones.Contains(i))
                flags |= FLVER.Node.NodeFlags.Bone;
            node.Flags = flags;
        }
    }

    internal static List<FLVER2.SkeletonSet.Bone> SkeletonFromNodes(FLVER2 flver) =>
        flver.Nodes.Select((n, i) => new FLVER2.SkeletonSet.Bone(i)
        {
            ParentIndex = n.ParentIndex,
            FirstChildIndex = n.FirstChildIndex,
            NextSiblingIndex = n.NextSiblingIndex,
            PreviousSiblingIndex = n.PreviousSiblingIndex,
        }).ToList();

    /// <summary>
    /// Renames textures to the new model and adds an _m (metallic) map for each _r (reflectance) map, since Elden
    /// Ring's weapon shader reads metallic where DS3's read reflectance (see <see cref="Ds3Surface"/>).
    /// </summary>
    private static TPF ConvertTpf(TPF tpf, string oldTag, string newTag)
    {
        foreach (var t in tpf.Textures)
            t.Name = TextureName(t.Name, oldTag, newTag);
        Ds3Surface.Convert(tpf);
        return tpf;
    }

    /// <summary>
    /// A DS3 texture name under the new model: "WP_A_0201_a" -> "WP_A_9020_a". A LOD texture keeps the LOD mark at
    /// the end ("WP_A_0201_a_l" -> "WP_A_9020_a_l"), as Elden Ring's and DS3's own LOD binders name them (wp_a_0100_l:
    /// WP_A_0100_a_l, WP_A_0100_1_n_l).
    /// </summary>
    public static string TextureName(string ds3Name, string oldTag, string newTag)
    {
        return ds3Name.Replace(oldTag, newTag, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The main model's MATBIN a LOD material draws with: its own name without the LOD mark
    /// ("P[WP_A_9250_L]_Metal" -> "P[WP_A_9250]_Metal") when the main model made it, else the main MATBIN of the same
    /// part and suffix, else the main model's first of the same part; null (a MATBIN of its own) when the main model
    /// made none of that part.</summary>
    public static string? LodMatbin(string lodMatbin, string lodStem, string suffix, IReadOnlyCollection<string> mainMatbins)
    {
        if (!lodStem.EndsWith("_L", StringComparison.OrdinalIgnoreCase))
            return null;
        string mainStem = lodStem[..^2];
        var wanted = lodMatbin.Replace("[" + lodStem + suffix + "]", "[" + mainStem + suffix + "]", StringComparison.OrdinalIgnoreCase);
        if (mainMatbins.Contains(wanted, StringComparer.OrdinalIgnoreCase))
            return mainMatbins.First(n => n.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        return mainMatbins.FirstOrDefault(n => TagIn(n).Equals(mainStem + suffix, StringComparison.OrdinalIgnoreCase))
               ?? mainMatbins.FirstOrDefault(n => TagIn(n).Equals(mainStem, StringComparison.OrdinalIgnoreCase)
                                                 || TagIn(n).StartsWith(mainStem + "_mat", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A 4x4, single-mip BC4 DDS that decodes to all zero (black).</summary>
    public static byte[] BlackBc4Dds()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("DDS "));
        w.Write(124);                          // header size
        w.Write(0x1 | 0x2 | 0x4 | 0x1000 | 0x80000); // caps | height | width | pixelformat | linearsize
        w.Write(4); w.Write(4);                // height, width
        w.Write(8);                            // linear size: one BC4 block
        w.Write(0); w.Write(1);                // depth, mip count
        for (int i = 0; i < 11; i++) w.Write(0);
        w.Write(32); w.Write(0x4);             // pixel format: size, FOURCC
        w.Write(Encoding.ASCII.GetBytes("DX10"));
        for (int i = 0; i < 5; i++) w.Write(0);
        w.Write(0x1000);                       // caps: texture
        for (int i = 0; i < 4; i++) w.Write(0);
        w.Write(80);                           // DXGI_FORMAT_BC4_UNORM
        w.Write(3);                            // D3D10_RESOURCE_DIMENSION_TEXTURE2D
        w.Write(0); w.Write(1); w.Write(0);    // misc, array size, misc2
        w.Write(new byte[8]);                  // the block: both endpoints 0
        return ms.ToArray();
    }

    /// <summary>A 4x4 DXT1 texture of one colour, (128, 128, 128): a normal map that bends nothing, mid roughness.</summary>
    public static byte[] FlatNormalDds() => SolidDxt1(0x8410);

    /// <summary>A 4x4 DXT1 texture of one colour (R5G6B5).</summary>
    public static byte[] SolidDxt1(ushort rgb565) => Dxt1(4, (_, _) => rgb565);

    /// <summary>
    /// A 64x64 DXT1 checkerboard: 8x8 squares of the colour and black (8 squares per texture repeat). Diagnostic: a
    /// surface drawn with it shows its colour (the texture is bound) and squares (its texture coordinates vary); one
    /// flat colour means every pixel reads the same texel.
    /// </summary>
    public static byte[] CheckerDxt1(ushort rgb565) => Dxt1(64, (bx, by) => ((bx / 2 + by / 2) & 1) == 0 ? rgb565 : (ushort)0);

    /// <summary>A square DXT1 texture, one mip, each 4x4 block a single colour (R5G6B5) from block column/row.</summary>
    private static byte[] Dxt1(int size, Func<int, int, ushort> block)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int blocks = size / 4;
        w.Write(Encoding.ASCII.GetBytes("DDS "));
        w.Write(124);                          // header size
        w.Write(0x1 | 0x2 | 0x4 | 0x1000 | 0x80000); // caps | height | width | pixelformat | linearsize
        w.Write(size); w.Write(size);          // height, width
        w.Write(blocks * blocks * 8);          // linear size: 8 bytes per DXT1 block
        w.Write(0); w.Write(1);                // depth, mip count
        for (int i = 0; i < 11; i++) w.Write(0);
        w.Write(32); w.Write(0x4);             // pixel format: size, FOURCC
        w.Write(Encoding.ASCII.GetBytes("DXT1"));
        for (int i = 0; i < 5; i++) w.Write(0);
        w.Write(0x1000);                       // caps: texture
        for (int i = 0; i < 4; i++) w.Write(0);
        for (int by = 0; by < blocks; by++)
            for (int bx = 0; bx < blocks; bx++)
            {
                var c = block(bx, by);
                w.Write(c); w.Write(c);        // both endpoints the colour (0x8410 = R5G6B5 16, 32, 16)
                w.Write(0);                    // every pixel the first endpoint
            }
        return ms.ToArray();
    }

    /// <summary>
    /// Adds a MATBIN for each new material (<see cref="WeaponMaterials"/>) to Elden Ring's DLC02 material binder.
    /// </summary>
    public static void WriteMaterials(PorterContext ctx, GameArchives er, IEnumerable<Enemies.ChrMaterial> materials)
    {
        const string Target = "/material/allmaterial_dlc02.matbinbnd.dcx";
        var (bytes, compression) = er.ReadWithCompression(Target);
        var bnd = BND4.Read(bytes);
        int nextId = bnd.Files.Max(f => f.ID) + 1;
        var built = BuildMaterials(er, materials);
        foreach (var (file, _) in built)
        {
            file.ID = nextId++;
            bnd.Files.Add(file);
        }
        File.WriteAllBytes(ctx.ModPath(["material", ItemText.Leaf(Target)]), DcxPack.Compress(bnd.Write(), compression));
        Console.WriteLine($"materials: {built.Count} added to {ItemText.Leaf(Target)}");
    }

    /// <summary>The new MATBINs (binder files without IDs yet, and the MATBIN itself) for the ported materials.</summary>
    public static List<(BinderFile File, MATBIN Matbin)> BuildMaterials(GameArchives er, IEnumerable<Enemies.ChrMaterial> materials)
    {
        // Every template MATBIN, by name, from all three binders.
        var templates = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var binder in Explore.MaterialBinders)
            foreach (var f in BND4.Read(er.Read(binder)).Files)
                templates.TryAdd(Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)), f);

        var built = new List<(BinderFile, MATBIN)>();
        foreach (var m in materials.DistinctBy(m => m.NewMatbin, StringComparer.OrdinalIgnoreCase))
        {
            if (!templates.TryGetValue(m.TemplateMatbin, out var templateFile))
            {
                Console.Error.WriteLine($"warning: no MATBIN {m.TemplateMatbin}; {m.NewMatbin} will render untextured");
                continue;
            }
            var matbin = MATBIN.Read(templateFile.Bytes);
            m.Apply(matbin);
            var name = templateFile.Name.Replace(m.TemplateMatbin, m.NewMatbin, StringComparison.OrdinalIgnoreCase);
            built.Add((new BinderFile(templateFile.Flags, 0, name, matbin.Write()), matbin));
        }
        return built;
    }

    // "N:\GR\...\matxml\P[WP_A_0200]_Metal.matxml" -> "P[WP_A_0200]_Metal"
    public static string MatbinName(string mtd) => Path.GetFileNameWithoutExtension(ItemText.Leaf(mtd));

    // "WP_A_9000_1_L" -> "WP_A_9000"
    public static string ModelTag(string stem) => stem.Length >= 9 ? stem[..9] : stem;

    // The model tag inside a material name: "P[WP_A_0200]_Metal" -> "WP_A_0200".
    public static string TagIn(string matbin)
    {
        int open = matbin.IndexOf('['), close = matbin.IndexOf(']');
        return open >= 0 && close > open ? matbin[(open + 1)..close] : matbin;
    }
}
