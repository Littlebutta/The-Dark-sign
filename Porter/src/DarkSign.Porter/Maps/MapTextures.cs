using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Map textures for one Elden Ring area folder. DS3 keeps a map area's textures in split binders next to the area's
/// maps (map/m40/m40_0000.tpfbhd + .tpfbdt, one .tpf.dcx per texture), and a material finds its texture by name
/// alone. Elden Ring has no such binders, but loads map/mXX/common/mXX_0000.tpfbhd when a mod adds one (JortPob's
/// approach), so each texture the ported models use is copied there from DS3, in Elden Ring's TPF header.
/// </summary>
public sealed class MapTextures
{
    private readonly MapId _er;
    private readonly Dictionary<string, MapId> _needed = new(StringComparer.OrdinalIgnoreCase);
    // Every texture each DS3 map's models name, for the memory lines of the report.
    private readonly SortedDictionary<string, HashSet<string>> _byMap = new(StringComparer.Ordinal);

    /// <summary>
    /// DS3's texture goes in full, and a real low detail copy at half its width and height (a quarter of the memory),
    /// which is what JortPob's low detail copies are. The game holds the low copy of every texture of the map and the
    /// full one only for map pieces near the player (<see cref="MapDrawParams.TextureDistance"/>).
    /// </summary>
    public MapTextures(MapId er) => _er = er;

    public int Count => _needed.Count;

    /// <summary>Notes the textures one DS3 map's models use, and which of them are normal maps (<see cref="MapModelPort.Normals"/>).</summary>
    public void Need(IEnumerable<string> textures, MapId ds3, IReadOnlyDictionary<string, string>? normals = null)
    {
        foreach (var (normal, reflectance) in normals ?? new Dictionary<string, string>())
            MapModelPort.NoteNormal(_normals, normal, reflectance);
        if (!_byMap.TryGetValue(ds3.ToString(), out var ofMap))
            _byMap[ds3.ToString()] = ofMap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in textures)
        {
            _needed.TryAdd(t, ds3);
            ofMap.Add(t);
        }
    }

    // Every texture some ported material of the area reads as its normal map, and the reflectance map drawn with it ("" = none).
    private readonly Dictionary<string, string> _normals = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A DS3 normal map with its alpha made solid, or null when it already is (or can't be read).
    /// <para>
    /// DS3's layered materials (MultiBlend walls and ground, and the plain materials that share their textures) keep
    /// a height in the normal map's alpha, which the DS3 shader uses to shape the edge between layers: 25 of m40's
    /// 247 normal maps have a mean alpha under 250 (m40_00_wall_011_n 142, wall_012_n 59, ground_001_n 124; report
    /// textures-m40_00_00_00.tsv, 2026-11-12). Elden Ring's map normal maps carry no alpha at all (the opaque
    /// template's AET210_040_n is DXT1), and every surface in the port that reads one of those 25 drew as a flat,
    /// glossy sheet with no texture: the earth walls and ceilings of Firelink Shrine's lower halls (wall_011/012/013;
    /// Devin, 2026-11-28, 0.4 of 255 left of the picture on screen) and the ground of Gundyr's arena (ground_001/011),
    /// while the stone blocks beside them, whose normal maps are solid, drew right. So a ported normal map is written
    /// the way Elden Ring's are: alpha 255 everywhere, same size and format.
    /// </para>
    /// </summary>
    public static byte[]? OpaqueNormal(byte[] dds)
    {
        // Written back in the format DS3 gave it, so the TPF's own format byte stays true. DXT1 holds no height.
        if (dds.Length < 148 || WeaponTextures.AlbedoFormat(dds) is not { Format: BCnEncoder.Shared.CompressionFormat.Bc3 or BCnEncoder.Shared.CompressionFormat.Bc7 } fmt)
            return null;
        try
        {
            var (pixels, width, height) = WeaponTextures.Decode(dds);
            if (width <= 0 || height <= 0 || pixels.Length < width * height)
                return null;
            bool any = false;
            var rgba = new byte[width * height * 4];
            for (int i = 0; i < width * height; i++)
            {
                var p = pixels[i];
                any |= p.a < 250;
                rgba[i * 4] = p.r; rgba[i * 4 + 1] = p.g; rgba[i * 4 + 2] = p.b; rgba[i * 4 + 3] = 255;
            }
            return any ? WeaponTextures.Encode(rgba, width, height, fmt.Format, fmt.Dxgi) : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;   // a format the decoder doesn't know stays as DS3 made it
        }
    }

    private readonly Dictionary<string, TPF.Texture> _provided = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A texture that doesn't live in DS3's map area binders, with its data: DS3 objects carry their textures inside
    /// their own objbnd. It is written under its name like the others (see <see cref="Need"/> for who uses it).
    /// </summary>
    public void Provide(string name, TPF.Texture texture)
    {
        lock (_provided)
            _provided.TryAdd(name, texture);
    }

    /// <summary>The area binders of a DS3 map area: m40_0000 to m40_0009, whichever exist.</summary>
    public static IEnumerable<string> AreaBinders(GameArchives game, string areaFolder) =>
        Enumerable.Range(0, 10)
            .Select(n => $"/map/{areaFolder}/{areaFolder}_{n:D4}.tpfbhd")
            .Where(game.Contains);

    /// <summary>
    /// Where the ported textures go. Elden Ring ships no map area texture binders (its map textures are in the asset
    /// texture archives), but it loads map/mXX/common/mXX_0000.tpfbhd when one exists: JortPob puts its textures there.
    /// This is the first of the four files the game reads; what doesn't fit goes into the next (<see cref="MapTextureFiles"/>).
    /// </summary>
    public static string CommonBinder(string areaFolder) => MapTextureFiles.Header(areaFolder, 0);

    public string Write(PorterContext ctx, GameArchives ds3, GameArchives er)
    {
        var targets = MapTextureFiles.Paths(_er.AreaFolder).ToList();
        var paths = targets.Select(t => ctx.ModPath(MapPorter.ModParts(t))).ToList();
        // A full run (it deleted its outputs first) gets the area's binders from the build cache when an earlier build
        // made them from the same inputs: linked into the mod folder, not read from DS3, re-encoded and written again
        // (BuildCache.GetOrMakeFiles). A --only run adds to what an earlier run wrote, and Elden Ring's own binder (it has
        // none today) is read first: those are made here as before.
        if (targets.Any(er.Contains) || paths.Any(File.Exists))
            return WriteBinder(ctx, ds3, er, paths);
        return BuildCache.GetOrMakeFiles("area-textures", _er.AreaFolder, key => CacheKey(key, ds3), paths,
            files => WriteBinder(ctx, ds3, er, files));
    }

    /// <summary>
    /// Feeds everything the area's binders are made from into a build cache key, except DS3's texture binders themselves
    /// (gigabytes per area): those stand in as <see cref="GameArchives.Stamp"/>, and the code as the "AreaTextures"
    /// fingerprint (this file, the sky fades, mip levels, texture coding, compression) and SoulsFormats' source.
    /// </summary>
    private void CacheKey(System.Security.Cryptography.IncrementalHash key, GameArchives ds3)
    {
        key.Add(BuildCache.CodeFingerprint("AreaTextures"));
        key.Add(BuildCache.CodeFingerprint("AnimLibraries"));
        key.Add(typeof(BCnEncoder.Encoder.BcEncoder).Assembly.FullName ?? "");
        key.Add(ds3.Stamp);
        key.Add(_er.ToString());
        key.Add(DcxPack.KeyText(EntryCompression));
        static string V(System.Numerics.Vector2 v) => FormattableString.Invariant($"{v.X:R},{v.Y:R}");
        var paths = new Lazy<List<string>>(() => ds3.Entries.Select(e => e.Path).OfType<string>().ToList());
        foreach (var (name, map) in _needed.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            key.Add(name);
            key.Add(map.ToString());
            key.Add(_normals.TryGetValue(name, out var over) ? "normal over " + over : "");
            if (MapSkyFades.Recipes.TryGetValue(name, out var r))
            {
                key.Add($"{r.Kind}|{r.Albedo}|{V(r.AlbedoScale)}|{r.Mask1}|{V(r.Mask1Scale)}|{r.Mask2}|{V(r.Mask2Scale)}|{V(r.UvMin)}|{V(r.UvSpan)}" + (r.Repeats ? $"|repeats {V(r.AlbedoOffset)} {V(r.Mask2Uv.Same)}" : ""));
                key.Add(r.Fade);
            }
            if (MapBlendEdges.Recipes.TryGetValue(name, out var edge))
            {
                key.Add(edge.Source ?? "");
                key.Add(edge.Table);
            }
            if (MapSurfaces.Recipes.TryGetValue(name, out var pair))
                key.Add($"{pair.Colour}|{pair.Reflectance}");
            if (MapSlopeBlends.Recipes.TryGetValue(name, out var detail))
                key.Add($"{detail.Normal}|{detail.Gloss}");
            if (MapSandBlends.Recipes.TryGetValue(name, out var sand))
                key.Add(sand.Key);
            if (MapDs3Blends.Recipes.TryGetValue(name, out var own))
                key.Add($"{own.Source}|{own.Height}");
            if (MapLava.Recipes.TryGetValue(name, out var lava))
                key.Add(lava);
            if (MapEmbers.Recipes.TryGetValue(name, out var embers))
                key.Add(embers.Key);
            // The DS3 character or object binder a texture would be borrowed from (Borrowed), when it names one.
            if (name.Length > 1 && name[0] is 'c' or 'C' or 'o' or 'O' or 'm' or 'M')
                foreach (var source in BorrowSources(name, ds3.Contains, paths.Value))
                    key.Add(source);
        }
        foreach (var (map, names) in _byMap)
        {
            key.Add(map);
            foreach (var n in names.Order(StringComparer.Ordinal))
                key.Add(n);
        }
        lock (_provided)
            foreach (var (name, t) in _provided.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                key.Add($"{name}|{t.Name}|{t.Format}|{t.Flags1}|{t.Type}|{t.Mipmaps}");
                key.Add(t.Bytes);
            }
        // The flat textures every area binder holds (and the stand-in for a texture DS3 doesn't have).
        key.Add($"{MapModelPort.BlackMetallic}|{MapModelPort.FlatNormal}|{MapModelPort.LightmapDark}|{MapModelPort.LightmapEdge}|{MapFarFog.White}");
        key.Add(ModelPort.BlackBc4Dds());
        key.Add(ModelPort.FlatNormalDds());
        key.Add(FlatDullNormal());
        key.Add(ModelPort.SolidDxt1(MapModelPort.LightmapDarkRgb565));
        key.Add(ModelPort.SolidDxt1(0x8410));
        key.Add(ModelPort.SolidDxt1(0xFFFF));
    }

    /// <summary>
    /// <see cref="MapModelPort.FlatNormal"/>: straight up and no gloss (blue 0). DS3's shaders for materials with no normal map have no
    /// highlight either; up to 1.0.112x the flat map's blue was the 0.5 of a flat map's third axis, which Elden Ring reads
    /// as polished stone.
    /// </summary>
    private static byte[] FlatDullNormal() => ModelPort.SolidDxt1(0x8400);

    private string WriteBinder(PorterContext ctx, GameArchives ds3, GameArchives er, IReadOnlyList<string> writeTo)
    {
        // Every DS3 texture the models need, by name. A texture usually sits in its own map's area; DS3 map
        // textures are named after the area they come from (m40_00_...), so another area is tried by that prefix.
        // Only the textures this area needs (and the DS3 ones its sky layers are baked from) are kept from each DS3
        // binder read: a DS3 area's binders hold 243-667 MB, several are read per area, and four areas are written side
        // by side (the 12-21 builds peaked at 92 GB on a 64 GB PC here).
        var sources = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
        var skySources = _needed.Keys.Select(n => MapSkyFades.Recipes.TryGetValue(n, out var r) ? r : null).OfType<MapSkyFades.Recipe>()
            .SelectMany(r => new[] { r.Albedo, r.Mask1, r.Mask2 }).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        // The DS3 edge and mask textures the layered materials' edge textures are made from (MapBlendEdges).
        var edgeRecipes = _needed.Select(kv => (Name: kv.Key, Map: kv.Value, Recipe: MapBlendEdges.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Recipe is not null).ToList();
        skySources.UnionWith(edgeRecipes.SelectMany(x => MapBlendEdges.SourceNames(x.Recipe!, x.Map)));
        // The DS3 colour and reflectance maps the metal surfaces' textures are made from, and the reflectance maps the
        // normal maps' gloss is converted under (MapSurfaces).
        var surfaceRecipes = _needed.Select(kv => (Map: kv.Value, Recipe: MapSurfaces.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Recipe is not null)
            .DistinctBy(x => x.Recipe!.ColourName, StringComparer.OrdinalIgnoreCase).Select(x => (x.Map, Recipe: x.Recipe!)).ToList();
        skySources.UnionWith(surfaceRecipes.SelectMany(x => MapSurfaces.SourceNames(x.Recipe.Colour, x.Map).Concat(MapSurfaces.SourceNames(x.Recipe.Reflectance, x.Map))));
        skySources.UnionWith(_normals.Where(kv => kv.Value.Length > 0 && _needed.ContainsKey(kv.Key)).SelectMany(kv => MapSurfaces.SourceNames(kv.Value, _needed[kv.Key])));
        // The stone's second normal maps (MapSlopeBlends).
        var detailRecipes = _needed.Select(kv => (Name: kv.Key, Map: kv.Value, Recipe: MapSlopeBlends.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Recipe is not null).ToList();
        skySources.UnionWith(detailRecipes.SelectMany(x => MapSlopeBlends.SourceNames(x.Recipe!, x.Map)));
        // The desert's normal maps and masks (MapSandBlends).
        var sandRecipes = _needed.Select(kv => (Name: kv.Key, Map: kv.Value, Recipe: MapSandBlends.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Recipe is not null).ToList();
        skySources.UnionWith(sandRecipes.SelectMany(x => MapSandBlends.SourceNames(x.Recipe!, x.Map)));
        // The textures DS3's own shaders read (MapDs3Blends).
        var ownRecipes = _needed.Select(kv => (Name: kv.Key, Map: kv.Value, Recipe: MapDs3Blends.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Recipe is not null).ToList();
        skySources.UnionWith(ownRecipes.SelectMany(x => MapDs3Blends.SourceNames(x.Recipe!, x.Map)));
        // The lava's glow as a mask (MapLava).
        var lavaRecipes = _needed.Select(kv => (Name: kv.Key, Map: kv.Value, Glow: MapLava.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Glow is not null).ToList();
        skySources.UnionWith(lavaRecipes.SelectMany(x => MapSurfaces.SourceNames(x.Glow!, x.Map)));
        // The embers' masks (MapEmbers).
        var emberRecipes = _needed.Select(kv => (Name: kv.Key, Map: kv.Value, Recipe: MapEmbers.Recipes.GetValueOrDefault(kv.Key))).Where(x => x.Recipe is not null).ToList();
        skySources.UnionWith(emberRecipes.SelectMany(x => x.Recipe!.Sources.SelectMany(s => MapSurfaces.SourceNames(s, x.Map))));
        static bool Made(string name) => MapBlendEdges.Recipes.ContainsKey(name) || MapSurfaces.Recipes.ContainsKey(name) || MapSlopeBlends.Recipes.ContainsKey(name)
            || MapSandBlends.Recipes.ContainsKey(name) || MapDs3Blends.Recipes.ContainsKey(name) || MapLava.Recipes.ContainsKey(name) || MapEmbers.Recipes.ContainsKey(name);
        bool Wanted(string name) => _needed.ContainsKey(name) || skySources.Contains(name);
        var areasRead = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void ReadArea(string area)
        {
            if (!areasRead.Add(area))
                return;
            foreach (var bhd in AreaBinders(ds3, area))
                foreach (var f in BXF4.Read(ds3.Read(bhd), ds3.Read(bhd[..^3] + "bdt")).Files)
                    if (TextureNameOf(f.Name) is var name && Wanted(name))
                        sources.TryAdd(name, f);
        }
        foreach (var ds3Area in _needed.Values.Select(m => m.AreaFolder).Distinct())
            ReadArea(ds3Area);
        foreach (var name in _needed.Keys.Where(n => !sources.ContainsKey(n) && !Made(n)).ToList())
            if (name.Length > 3 && name[0] is 'm' or 'M' && char.IsDigit(name[1]) && char.IsDigit(name[2]))
                ReadArea("m" + name[1..3]);
        // Textures a map piece or object borrows from a character or an object (Father Ariandel's bowl o459050 has no
        // textures of its own in its objbnd; the Painted World's corpses wear c1399's): looked up in that binder.
        var borrowed = Borrowed(ds3, _needed.Keys.Where(n => !sources.ContainsKey(n) && !_provided.ContainsKey(n) && !Made(n))
            .Concat(surfaceRecipes.SelectMany(x => new[] { x.Recipe.Colour, x.Recipe.Reflectance }).Where(n => !sources.ContainsKey(n) && !_provided.ContainsKey(n) && Ds3Surface.FlatColour(n) is null))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList());

        var area = _er.AreaFolder;
        var target = CommonBinder(area);
        var textures = new SortedDictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        // Full copies read back from a binder an earlier run wrote: already at that run's size, never cut again.
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Keep(BXF4 bxf)
        {
            foreach (var f in bxf.Files)
            {
                var name = TextureNameOf(f.Name);
                if (name.EndsWith("_l", StringComparison.OrdinalIgnoreCase))
                    continue;
                var tex = TPF.Read(DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes).Textures.FirstOrDefault();
                if (tex is not null)
                {
                    textures[name] = tex;
                    kept.Add(name);
                }
            }
        }
        // Elden Ring's own binder when it has one (it doesn't today), then what an earlier --only run wrote.
        var headers = Enumerable.Range(0, MapTextureFiles.Parts).Select(n => MapTextureFiles.Header(area, n)).ToList();
        foreach (var path in headers.Where(er.Contains))
            Keep(BXF4.Read(er.Read(path), er.Read(MapTextureFiles.DataOf(path))));
        foreach (var path in headers.Select(h => ctx.ModPath(MapPorter.ModParts(h))))
            if (File.Exists(path) && File.Exists(MapTextureFiles.DataOf(path)))
                Keep(BXF4.Read(path, MapTextureFiles.DataOf(path)));

        // A DS3 texture by name, for the sky layers' baked textures (MapSkyFades), which are made from one or three.
        TPF.Texture? FindSource(string n)
        {
            if (_provided.TryGetValue(n, out var g) || borrowed.TryGetValue(n, out g))
                return g;
            if (!sources.ContainsKey(n) && n.Length > 3 && (n[0] is 'm' or 'M') && char.IsDigit(n[1]) && char.IsDigit(n[2]))
                ReadArea("m" + n[1..3]);
            if (!sources.TryGetValue(n, out var s))
                return null;
            var tpf = TPF.Read(DCX.Is(s.Bytes) ? DCX.Decompress(s.Bytes) : s.Bytes);
            return tpf.Textures.FirstOrDefault(t => t.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) ?? tpf.Textures.FirstOrDefault();
        }

        // The plain DS3 copies, read side by side (each is a DCX + TPF read of its own; the loop below used to do them one
        // at a time, a few minutes of a cold build per area). Sky layers stay in the loop: FindSource can read more areas.
        var decoded = new System.Collections.Concurrent.ConcurrentDictionary<string, TPF.Texture?>(StringComparer.OrdinalIgnoreCase);
        Parallel.ForEach(_needed.Keys.Where(n => !MapSkyFades.Recipes.ContainsKey(n) && !_provided.ContainsKey(n) && !borrowed.ContainsKey(n)
                                                 && sources.ContainsKey(n)).ToList(), Parallelism.Options, name =>
        {
            var source = sources[name];
            var tpf = TPF.Read(DCX.Is(source.Bytes) ? DCX.Decompress(source.Bytes) : source.Bytes);
            decoded[name] = tpf.Textures.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? tpf.Textures.FirstOrDefault();
        });

        // The layered materials' edge textures, each made from one DS3 texture (MapBlendEdges). Their sources are found one
        // at a time (that can read another area's binder), then decoded and encoded side by side.
        var edges = new System.Collections.Concurrent.ConcurrentDictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        int flatEdges = 0;
        {
            var found = edgeRecipes.ToDictionary(x => x.Name, x => MapBlendEdges.SourceNames(x.Recipe!, x.Map).Select(FindSource).FirstOrDefault(t => t is not null),
                StringComparer.OrdinalIgnoreCase);
            Parallel.ForEach(edgeRecipes, Parallelism.Options, x =>
            {
                edges[x.Name] = MapBlendEdges.Build(x.Name, x.Recipe!, found[x.Name], out bool flat);
                if (flat)
                    Interlocked.Increment(ref flatEdges);
            });
        }

        // The metal surfaces' colour and metal maps (MapSurfaces), and the reflectance map each normal map needs: found one
        // at a time for the same reason, then made side by side.
        var surfaces = new System.Collections.Concurrent.ConcurrentDictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        int metalPairs = 0, plainPairs = 0;
        {
            TPF.Texture? Of(string name, MapId map) =>
                Ds3Surface.FlatColour(name) is not null ? null : MapSurfaces.SourceNames(name, map).Select(FindSource).FirstOrDefault(t => t is not null);
            var found = surfaceRecipes.Select(x => (x.Recipe, Colour: Of(x.Recipe.Colour, x.Map), Reflectance: Of(x.Recipe.Reflectance, x.Map))).ToList();
            Parallel.ForEach(found, Parallelism.Options, x =>
            {
                if (MapSurfaces.Build(x.Recipe, x.Colour, x.Reflectance, out bool plain) is not { } made)
                    return;
                surfaces[x.Recipe.ColourName] = made.Colour;
                surfaces[x.Recipe.MetalName] = made.Metal;
                Interlocked.Increment(ref plain ? ref plainPairs : ref metalPairs);
            });
            var details = detailRecipes.Select(x => (x.Name, Normal: Of(x.Recipe!.Normal, x.Map), Gloss: x.Recipe.Gloss is { } g ? Of(g, x.Map) : null)).ToList();
            Parallel.ForEach(details, Parallelism.Options, x =>
            {
                if (MapSlopeBlends.Build(x.Name, x.Normal, x.Gloss) is { } made)
                    surfaces[x.Name] = made;
            });
            // One at a time: each is drawn and coded on every core by itself.
            foreach (var x in sandRecipes)
                if (MapSandBlends.Build(x.Name, x.Recipe!, n => Of(n, x.Map)) is { } made)
                    surfaces[x.Name] = made;
            foreach (var x in ownRecipes)
                if (MapDs3Blends.Build(x.Name, x.Recipe!, MapDs3Blends.SourceNames(x.Recipe!, x.Map).Select(FindSource).FirstOrDefault(t => t is not null)) is { } made)
                    surfaces[x.Name] = made;
            foreach (var x in lavaRecipes)
                if (MapLava.Build(x.Name, Of(x.Glow!, x.Map)) is { } made)
                    surfaces[x.Name] = made;
            foreach (var x in emberRecipes)
                if (MapEmbers.Build(x.Name, x.Recipe!, n => Of(n, x.Map)) is { } made)
                    surfaces[x.Name] = made;
        }
        var glossOver = new Dictionary<string, TPF.Texture?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (normal, reflectance) in _normals)
            if (reflectance.Length > 0 && Ds3Surface.FlatColour(reflectance) is null && _needed.TryGetValue(normal, out var map) && !glossOver.ContainsKey(reflectance))
                glossOver[reflectance] = MapSurfaces.SourceNames(reflectance, map).Select(FindSource).FirstOrDefault(t => t is not null);

        int added = 0, baked = 0;
        var missing = new List<string>();
        var bakeFailed = new List<string>();
        foreach (var name in _needed.Keys)
        {
            TPF.Texture? texture = null;
            if (MapSkyFades.Recipes.TryGetValue(name, out var recipe))
            {
                texture = MapSkyFades.Build(name, recipe, FindSource);
                if (texture is null)
                {
                    // Its DS3 albedo wasn't found: a fully see-through stand-in, never a solid grey sheet in the sky.
                    bakeFailed.Add(name);
                    textures[name] = new TPF.Texture(name, MapSkyFades.TpfAlphaFormat, 0, WeaponTextures.Encode(new byte[4 * 4 * 4], 4, 4,
                        BCnEncoder.Shared.CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
                    continue;
                }
                baked++;
            }
            else if (edges.TryGetValue(name, out var edge) || surfaces.TryGetValue(name, out edge))
                texture = edge;
            else if (_provided.TryGetValue(name, out var given) || borrowed.TryGetValue(name, out given))
                texture = new TPF.Texture(name, given.Format, given.Flags1, given.Bytes, TPF.TPFPlatform.PC) { Type = given.Type, Mipmaps = given.Mipmaps };
            else if (decoded.TryGetValue(name, out var read))
                texture = read;
            if (texture is null)
            {
                // Not in DS3's map binders (object and character textures some map pieces borrow, system textures).
                // A material must never name a texture that doesn't exist: nothing confirms Elden Ring gives up on
                // one instead of waiting for it while the map loads. It gets a flat mid-grey stand-in under its name
                // (the same 4x4 block serves as a flat normal map), unless an earlier run already wrote the real one.
                missing.Add(name);
                if (!textures.ContainsKey(name))
                    textures[name] = new TPF.Texture(name, 0, 0, ModelPort.FlatNormalDds(), TPF.TPFPlatform.PC);
                continue;
            }
            texture.Name = name;
            textures[name] = texture;
            kept.Remove(name);
            added++;
        }
        // Normal maps the way Elden Ring's are: its own gloss curve in blue (Ds3Surface), no height in alpha (OpaqueNormal).
        int opaqued = 0, glossed = 0, glossKept = 0;
        {
            var absent = missing.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var normals = textures.Where(kv => _normals.ContainsKey(kv.Key) && !kept.Contains(kv.Key) && !absent.Contains(kv.Key)).Select(kv => kv.Value).ToList();
            Parallel.ForEach(normals, Parallelism.Options, t =>
            {
                byte[]? shiny = null;
                var over = _normals[t.Name];
                try { shiny = Ds3Surface.Normal(t.Bytes, glossOver.GetValueOrDefault(over)?.Bytes, over.Length > 0 ? over : null); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Console.Error.WriteLine($"warning: {t.Name}: DS3's gloss kept as it is ({ex.GetType().Name}: {ex.Message})"); }
                if (shiny is null)
                    Interlocked.Increment(ref glossKept);
                else
                {
                    t.Bytes = shiny;
                    Interlocked.Increment(ref glossed);
                }
                // A height some shader walks through stays (MapDs3Blends).
                if (MapDs3Blends.Recipes.ContainsKey(t.Name) || OpaqueNormal(t.Bytes) is not { } solid)
                    return;
                t.Bytes = solid;
                if (t.Mipmaps != 0 && DdsMips.Read(solid) is { } info)
                    t.Mipmaps = (byte)info.Mips;
                Interlocked.Increment(ref opaqued);
            });
        }
        // The flat metallic map every ported map material points at (Elden Ring reads metallic, DS3 had none).
        textures[MapModelPort.BlackMetallic] = new TPF.Texture(MapModelPort.BlackMetallic, 103, 0, ModelPort.BlackBc4Dds(), TPF.TPFPlatform.PC);
        textures[MapModelPort.FlatNormal] = new TPF.Texture(MapModelPort.FlatNormal, 0, 0, FlatDullNormal(), TPF.TPFPlatform.PC);
        // The "lightmap" kind's second layer and blend edge (MapModelPort.Lightmaps).
        textures[MapModelPort.LightmapDark] = new TPF.Texture(MapModelPort.LightmapDark, 0, 0, ModelPort.SolidDxt1(MapModelPort.LightmapDarkRgb565), TPF.TPFPlatform.PC);
        textures[MapFarFog.White] = new TPF.Texture(MapFarFog.White, 0, 0, ModelPort.SolidDxt1(0xFFFF), TPF.TPFPlatform.PC);
        textures[MapModelPort.LightmapEdge] = new TPF.Texture(MapModelPort.LightmapEdge, 0, 0, ModelPort.SolidDxt1(0x8410), TPF.TPFPlatform.PC);

        // What the textures take in graphics memory (summed below), before the textures are let go.
        var memoryLines = _byMap.Select(kv => (Map: kv.Key, Names: kv.Value.Count,
            Size: Memory(kv.Value.Where(textures.ContainsKey).Select(n => textures[n]), 0, 1))).ToList();
        int texturesInAll = textures.Count, borrowedCount = borrowed.Count;
        // The DS3 binders read and the decoded copies are done with: let them go before the binder is made, and let
        // each texture go as soon as its entries are made (BuildBinder release), so the area holds its output and
        // little else. Four areas are written side by side; holding everything until the end took the 12-21 build to
        // 91.5 GB on a 64 GB PC (paging).
        var toWrite = textures.Values.ToList();
        textures.Clear();
        sources.Clear();
        decoded.Clear();
        borrowed.Clear();
        int parts = MapTextureFiles.Write(BuildBinder(toWrite, EntryCompression, 0, 1, kept, release: true), writeTo);
        var summary = $"textures {area}: {added} DS3 textures, {texturesInAll} in all, in {target.TrimStart('/')}"
                      + (parts > 1 ? $" and the {parts - 1} after it, since one file's index reaches 4096 MB" : "")
                      + $" ({string.Join(", ", writeTo.Where((_, i) => i % 2 == 1).Take(parts).Select(f => Mb(new FileInfo(f).Length)))} MB)";
        if (borrowedCount > 0)
            summary += $"; {borrowedCount} borrowed from DS3 character or object binders";
        if (baked > 0 || bakeFailed.Count > 0)
            summary += $"; {baked} sky layer textures with DS3's fade baked in"
                       + (bakeFailed.Count > 0 ? $" ({bakeFailed.Count} whose DS3 albedo wasn't found, written see-through: {string.Join(", ", bakeFailed.Take(20))})" : "");
        if (edges.Count > 0)
            summary += $"; {edges.Count} layer edge textures made from DS3's blend edges and masks"
                       + (flatEdges > 0 ? $" ({flatEdges} flat: they name no DS3 texture, or one that wasn't found)" : "");
        if (metalPairs + plainPairs > 0)
            summary += $"; {metalPairs} metal and wet surfaces made from DS3's colour and reflectance maps"
                       + (plainPairs > 0 ? $" ({plainPairs} more reflect no more than stone, or their reflectance map wasn't found)" : "");
        summary += $"; DS3's gloss converted to Elden Ring's in {glossed} normal maps" + (glossKept > 0 ? $" ({glossKept} in a format the porter can't change)" : "");
        summary += $"; {opaqued} normal maps with a DS3 layer height in alpha written solid, as Elden Ring's are";
        if (missing.Count > 0)
            summary += $"; {missing.Count} not found in DS3 and given a grey stand-in ({string.Join(", ", missing.Take(60))}{(missing.Count > 60 ? ", ..." : "")})";
        // What the textures take in graphics memory, per DS3 map: the low detail copy of every texture the map's
        // pieces name is held the whole time, the full copy only near the player. A map whose two numbers together
        // pass the graphics card's memory hitches as the card swaps textures in and out.
        summary += "\n  texture detail: full size textures, half size low detail copies";
        foreach (var (map, count, (full, low, large, unread)) in memoryLines)
        {
            summary += $"\n  texture memory {map}: {count} textures, {Mb(full)} MB full detail + {Mb(low)} MB low detail"
                       + $" ({large} are 4096 pixels or wider{(unread > 0 ? $"; {unread} in a format the porter can't size, kept whole in both copies" : "")})";
        }
        return summary;
    }

    /// <summary>
    /// The DS3 binders a texture name points at outside the map area binders: a character's (c1399_a: chr/c1399's
    /// texture and character binders) and an object's (o459050_..., m30_00_o309100_...: obj/o459050.objbnd).
    /// </summary>
    public static IEnumerable<string> BorrowSources(string name, Func<string, bool> exists, IEnumerable<string> paths)
    {
        var m = System.Text.RegularExpressions.Regex.Match(name, @"^(?:m\d\d_\d\d_)?([co])(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success)
            yield break;
        var digits = m.Groups[2].Value;
        if (char.ToLowerInvariant(m.Groups[1].Value[0]) == 'c' && digits.Length >= 4)
        {
            var chr = $"/chr/c{digits[..4]}";
            foreach (var p in paths.Where(p => p.StartsWith(chr, StringComparison.OrdinalIgnoreCase)
                                               && p.EndsWith(".texbnd.dcx", StringComparison.OrdinalIgnoreCase)
                                               && !p.EndsWith("_l.texbnd.dcx", StringComparison.OrdinalIgnoreCase)).Order())
                yield return p;
            if (exists(chr + ".chrbnd.dcx"))
                yield return chr + ".chrbnd.dcx";
        }
        else if (digits.Length is >= 4 and <= 6)
        {
            var obj = ObjectPort.ObjBndPath("o" + digits.PadLeft(6, '0'));
            if (exists(obj))
                yield return obj;
        }
    }

    // Reads each borrowed-from binder once and keeps only the textures asked for.
    private static Dictionary<string, TPF.Texture> Borrowed(GameArchives ds3, IReadOnlyCollection<string> names)
    {
        var found = new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0)
            return found;
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var paths = ds3.Entries.Select(e => e.Path).OfType<string>().ToList();
        var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
            foreach (var path in BorrowSources(name, ds3.Contains, paths))
            {
                if (found.ContainsKey(name))
                    break;
                if (!read.Add(path))
                    continue;
                try
                {
                    foreach (var f in BND4.Read(ds3.Read(path)).Files)
                    {
                        var bytes = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes;
                        if (!TPF.Is(bytes))
                            continue;
                        foreach (var t in TPF.Read(bytes).Textures)
                            if (wanted.Contains(t.Name))
                                found.TryAdd(t.Name, t);
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // An unreadable binder leaves its textures to the grey stand-in.
                }
            }
        return found;
    }

    private static string Mb(long bytes) => (bytes / 1048576.0).ToString("F0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The pixel bytes of a set of textures as the binder holds them: every full copy, every low detail copy, how
    /// many are 4096 pixels or wider, and how many are in a format <see cref="DdsMips"/> can't size.
    /// </summary>
    public static (long Full, long Low, int Large, int Unread) Memory(IEnumerable<TPF.Texture> textures, int fullDrop, int lowDrop)
    {
        long full = 0, low = 0;
        int large = 0, unread = 0;
        foreach (var t in textures)
        {
            if (DdsMips.Read(t.Bytes) is not { } info)
            {
                unread++;
                full += t.Bytes.Length;
                low += t.Bytes.Length;
                continue;
            }
            full += info.DataBytes(DdsMips.Droppable(info, fullDrop));
            low += info.DataBytes(DdsMips.Droppable(info, lowDrop));
            if (Math.Max(info.Width, info.Height) >= 4096)
                large++;
        }
        return (full, low, large, unread);
    }

    /// <summary>
    /// A texture binder laid out the way JortPob writes the ones Elden Ring loads (its Bind.cs BindTPF and
    /// Model/MaterialContext.cs): BXF4 version 07D7R6, and per texture a "{name}.tpf.dcx" holding one texture named
    /// "{name}" and a low detail "{name}_l.tpf.dcx" holding one named "{name}_l". Each entry is a DCX compressed
    /// TPF, as its ".dcx" name says: JortPob writes them Kraken compressed and its binder keeps them that way.
    /// (Up to 1.0.271 the port wrote bare TPFs under the ".dcx" names, with the low detail copy's inner name
    /// lacking "_l"; every map whose materials named these textures stopped loading while the game waited for them.)
    ///
    /// The low detail copy is a smaller texture, as JortPob's is (its Common/DDS.cs Scale: "exactly halfsize, since
    /// thats what we need for a low detail texture"): the same DDS without its <paramref name="lowDrop"/> largest
    /// mip levels (<see cref="DdsMips"/>). Up to 1.0.299 it was the full texture a second time, so a DS3 map sat in
    /// graphics memory twice at full size (hitching on the High Wall, the Undead Settlement close to unplayable).
    /// <paramref name="fullDrop"/> takes levels off the full copy as well.
    /// </summary>
    /// <param name="release">The caller is done with <paramref name="textures"/> (a list): each texture is dropped from it
    /// as soon as its entries are made, so its pixels can be collected while the rest are compressed.</param>
    public static BXF4 BuildBinder(IEnumerable<TPF.Texture> textures, DCX.CompressionInfo compression, int fullDrop = 0, int lowDrop = 1,
        IReadOnlySet<string>? alreadyCut = null, bool release = false)
    {
        var list = release && textures is List<TPF.Texture> given ? given : textures.ToList();
        var names = list.Select(t => t.Name).ToArray();
        var entries = new (byte[] Full, byte[] Low)[list.Count];
        Parallel.For(0, list.Count, Parallelism.Options, i =>
        {
            var t = list[i];
            if (release)
                list[i] = null!;
            byte[] Entry(string name, int drop)
            {
                var bytes = DdsMips.Drop(t.Bytes, drop);
                // The TPF's own level count follows the texture's (0 in a TPF that never set it stays 0).
                int dropped = bytes == t.Bytes || DdsMips.Read(t.Bytes) is not { } whole || DdsMips.Read(bytes) is not { } cut ? 0 : whole.Mips - cut.Mips;
                var tpf = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
                tpf.Textures.Add(new TPF.Texture(name, t.Format, t.Flags1, bytes, TPF.TPFPlatform.PC)
                    { Type = t.Type, Mipmaps = (byte)(t.Mipmaps > dropped ? t.Mipmaps - dropped : t.Mipmaps) });
                return DcxPack.Compress(tpf.Write(), compression);
            }
            // A full copy kept from an earlier run's binder is already cut: only the low copy's extra levels go.
            bool cut = alreadyCut?.Contains(t.Name) == true;
            entries[i] = (Entry(t.Name, cut ? 0 : fullDrop), Entry(t.Name + "_l", cut ? Math.Max(0, lowDrop - fullDrop) : lowDrop));
        });
        var bxf = new BXF4 { Version = "07D7R6" };
        var id = 0;
        for (int i = 0; i < list.Count; i++)
        {
            bxf.Files.Add(new BinderFile { ID = id++, Name = $"{names[i]}.tpf.dcx", Bytes = entries[i].Full });
            bxf.Files.Add(new BinderFile { ID = id++, Name = $"{names[i]}_l.tpf.dcx", Bytes = entries[i].Low });
        }
        return bxf;
    }

    /// <summary>Elden Ring's own compression (Kraken), which JortPob's texture entries use.</summary>
    public static readonly DCX.CompressionInfo EntryCompression = new DCX.DcxKrakCompressionInfo(DCX.KrakCompressionPreset.EldenRing);

    // "m40_00_wall_a.tpf.dcx" -> "m40_00_wall_a"
    public static string TextureNameOf(string binderName)
    {
        var leaf = ItemText.Leaf(binderName);
        foreach (var ext in new[] { ".tpf.dcx", ".tpf" })
            if (leaf.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return leaf[..^ext.Length];
        return Path.GetFileNameWithoutExtension(leaf);
    }
}
