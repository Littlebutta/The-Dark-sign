using System.Collections.Concurrent;
using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's own baked light on its walls, floors and rocks: its lightmaps ("_gi_..._dol_00" and "_dol_01"), read as DS3's
/// shaders read them, as light at points of the map's surfaces. <see cref="MapBakedLight"/> fills the light volumes with it.
/// <para>
/// <b>Why.</b> DS3 lights nothing from a light volume (six frames, 2026-12-24: High Wall, Lothric hall, Cleansing Chapel,
/// Firelink, Irithyll, the snowfield): surfaces take their baked light from lightmaps, and only objects and characters
/// take a light probe. The volumes held the probes alone, so every wall and floor got the light of the air beside it,
/// which in a hall is none (Firelink's probes are 0 over the bonfire floor) and outside is the open sky's.
/// </para>
/// <para>
/// <b>The formula</b>, read from DS3's G-buffer shaders of the lightmapped map materials (M[ARSN]_l, _l_m and the lit
/// ground blends) and from the constants of the Firelink and Lothric hall frames:
/// <c>L = dol0.rgb^2 x HdrScale x (R, G, B Scale) x RGB Scale</c>, <c>S = saturate(dol1.a + Offset)</c>,
/// <c>D = normalize(2 dol1.rgb - 1)</c> turned about the vertical, and the light on a surface with normal N is
/// <c>L x ((1 - S) + S x saturate(N . D))</c>. HdrScale is three numbers per lightmap, kept in the file beside the
/// texture (the TPF entry's float block, id 1020; 0.0024 to 2.26 within Firelink). The scales and the offset are the
/// draw params' "Dominant Light" group. Six areas' direction textures (Firelink, High Wall and Lothric
/// Castle, Undead Settlement, Archdragon Peak, the Archives, the Cathedral) are darker than a direction can be: they read
/// as k (D + 1) / 2 with k well below 1 (0.39 and 0.32 on two floor pixels of Firelink's frame, whose D then points
/// straight up). DS3's shaders take them as they are, so D leans towards (-1, -1, -1) and most of those floors get next to
/// no baked light. That is DS3's picture (its frame has 0 on both pixels), and is kept. In a light volume's terms that is exactly even light W = L (1 - S) and
/// directed light XYZ = L S D: Elden Ring's shader adds up W + N . XYZ.
/// </para>
/// </summary>
public static class MapSurfaceLight
{
    /// <summary>The map's part of the formula: colour x strength, and the offset that makes the light directed.</summary>
    public readonly record struct Decode(Vector3 Scale, float Offset)
    {
        public static Decode Plain => new(Vector3.One, 0);
    }

    /// <summary>DS3's "Dominant Light" group of a map's draw params; plain numbers where a map has none.</summary>
    public static Decode DecodeOf(GPARAM? g)
    {
        var group = g is null ? null : MapAtmosphere.Group(g, "Dominant Light");
        if (group is null)
            return Decode.Plain;
        float V(string name, float otherwise) => MapAtmosphere.Value<float>(group, "Dominant Param  Dominant Sharpness " + name) ?? otherwise;
        return new Decode(new Vector3(V("R Scale", 1), V("G Scale", 1), V("B Scale", 1)) * V("RGB Scale", 1), V("Offset", 0));
    }

    /// <summary>
    /// One point of a surface with DS3's lightmap values there, before the map's decode. Atlas: the placement's light is
    /// a corner of a shared atlas.
    /// </summary>
    public readonly record struct Point(Vector3 Position, Vector3 Normal, Vector3 Light, Vector3 Direction, float Sharpness, float SunMask, float Area, int Part,
        bool Atlas = false)
    {
        /// <summary>Even (W) and directed (XYZ, one vector for all channels) light: L (1 - S) and L S D.</summary>
        public (Vector3 L, float S) Decoded(Decode d) => (Light * d.Scale, Math.Clamp(Sharpness + d.Offset, 0, 1));
    }

    /// <summary>A decoded lightmap with its HDR scale.</summary>
    public sealed class Image(ColorRgba32[] pixels, int width, int height, Vector3 hdr, bool srgb)
    {
        private static readonly float[] Linear = [.. Enumerable.Range(0, 256).Select(i => i / 255f <= 0.04045f ? i / 255f / 12.92f : MathF.Pow((i / 255f + 0.055f) / 1.055f, 2.4f))];

        public int Width => width;
        public int Height => height;
        public Vector3 Hdr => hdr;

        /// <summary>The texel values at a UV as the shader gets them: 0 to 1, bilinear, tiling.</summary>
        public Vector4 Sample(Vector2 uv)
        {
            float fx = (uv.X - MathF.Floor(uv.X)) * width - 0.5f, fy = (uv.Y - MathF.Floor(uv.Y)) * height - 0.5f;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
            float tx = fx - x0, ty = fy - y0;
            return Vector4.Lerp(Vector4.Lerp(At(x0, y0), At(x0 + 1, y0), tx), Vector4.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
        }

        private Vector4 At(int x, int y)
        {
            var p = pixels[(y % height + height) % height * width + (x % width + width) % width];
            return srgb ? new Vector4(Linear[p.r], Linear[p.g], Linear[p.b], p.a / 255f) : new Vector4(p.r, p.g, p.b, p.a) / 255f;
        }
    }

    /// <summary>An area's lightmaps as stored (/map/mXX/gi_env_mXX.tpfbhd), read one at a time.</summary>
    public sealed class Store
    {
        private readonly BXF4Reader? _reader;
        private readonly Dictionary<string, BinderFileHeader> _files = new(StringComparer.OrdinalIgnoreCase);

        public Store(GameArchives ds3, string areaFolder)
        {
            var bhd = $"/map/{areaFolder}/gi_env_{areaFolder}.tpfbhd";
            if (!ds3.Contains(bhd))
                return;
            _reader = new BXF4Reader(ds3.Read(bhd), ds3.Read(bhd[..^3] + "bdt"));
            foreach (var f in _reader.Files)
                if (MapTextures.TextureNameOf(f.Name) is var name && name.Contains("_dol_", StringComparison.OrdinalIgnoreCase))
                    _files.TryAdd(name, f);
        }

        public IReadOnlyCollection<string> Names => _files.Keys;
        public bool Contains(string name) => _files.ContainsKey(name);

        /// <summary>A lightmap's TPF entry, or null.</summary>
        public TPF.Texture? Entry(string name)
        {
            if (!_files.TryGetValue(name, out var header))
                return null;
            byte[] bytes;
            lock (_files)
                bytes = _reader!.ReadFile(header);
            return TPF.Read(DCX.Is(bytes) ? DCX.Decompress(bytes) : bytes).Textures.FirstOrDefault();
        }

        public Image? Load(string name) => Entry(name) is { } t ? Read(t) : null;
    }

    /// <summary>A lightmap from its TPF entry: its first level, with the HDR scale of its float block (1 without one).</summary>
    public static Image? Read(TPF.Texture texture)
    {
        var (pixels, w, h) = MapSkyFades.Decode(texture.Bytes);
        return pixels is null || w <= 0 || h <= 0 ? null : new Image(pixels, w, h, HdrScale(texture) ?? Vector3.One, MapSkyFades.IsSrgb(texture.Bytes));
    }

    /// <summary>The TPF float block's id that holds a lightmap's HDR scale (three floats).</summary>
    public const int HdrScaleBlock = 1020;

    public static Vector3? HdrScale(TPF.Texture texture) =>
        texture.FloatStruct is { Unk00: HdrScaleBlock, Values.Count: >= 3 } f ? new Vector3(f.Values[0], f.Values[1], f.Values[2]) : null;

    /// <summary>Where a placement finds its light: DS3's .btab gives placements of one model a corner of a shared atlas.</summary>
    public sealed class Corners
    {
        private readonly Dictionary<(string Part, string Material), BTAB.Entry> _exact = [];
        private readonly Dictionary<string, List<BTAB.Entry>> _parts = [];

        public Corners(BTAB? btab)
        {
            foreach (var e in btab?.Entries ?? [])
            {
                _exact.TryAdd((e.PartName.ToLowerInvariant(), e.MaterialName.ToLowerInvariant()), e);
                var key = e.PartName.ToLowerInvariant();
                if (!_parts.TryGetValue(key, out var list))
                    _parts[key] = list = [];
                list.Add(e);
            }
        }

        public int Count => _exact.Count;

        /// <summary>The corner of a placement's material; a part whose entries name no such material has one only when all agree.</summary>
        public BTAB.Entry? Of(string part, string material)
        {
            if (_exact.TryGetValue((part.ToLowerInvariant(), material.ToLowerInvariant()), out var e))
                return e;
            return _parts.TryGetValue(part.ToLowerInvariant(), out var all)
                   && all.All(o => o.AtlasID == all[0].AtlasID && o.UVOffset == all[0].UVOffset && o.UVScale == all[0].UVScale) ? all[0] : null;
        }
    }

    public static Corners ReadCorners(GameArchives ds3, MapId id)
    {
        var path = $"/map/{id}/{id}_0000.btab.dcx";
        return new Corners(ds3.Contains(path) ? BTAB.Read(ds3.Read(path)) : null);
    }

    /// <summary>The lightmap a material names in a slot (texture name without folder or extension), or null.</summary>
    public static string? LightmapName(FLVER2.Material material, string slot)
    {
        var path = material.Textures.FirstOrDefault(t => t.ParamName == slot && t.Path.Length > 0)?.Path;
        var name = path is null ? "" : Path.GetFileNameWithoutExtension(ItemText.Leaf(path));
        return name.Contains("_dol_", StringComparison.OrdinalIgnoreCase) ? name : null;
    }

    public const string FirstSlot = "g_DOLTexture1", SecondSlot = "g_DOLTexture2";

    /// <summary>What reading a map's lightmaps came across, for the port log and map-diag.</summary>
    public sealed class Tally
    {
        public int Pieces, Lit, OwnMaps, AtlasMaps, Missing, Unlit, NoUv;
        public double Area;
        public readonly ConcurrentDictionary<string, byte> MissingNames = new(StringComparer.OrdinalIgnoreCase);
        public string Line => FormattableString.Invariant(
            $"{Lit} of {Pieces} map pieces carry DS3's lightmaps ({OwnMaps} materials with one of their own, {AtlasMaps} in atlases, {Area:N0} m2)")
            + (Missing > 0 ? $"; {Missing} lightmaps not in DS3's files ({string.Join(", ", MissingNames.Keys.Order().Take(3))})" : "");
    }

    /// <summary>The map pieces whose light the port's volumes hold: the ones DS3 draws in the map's base state.</summary>
    public static List<MSB3.Part.MapPiece> Pieces(MSB3 ds3)
    {
        bool layerOk = MsbPort.BaseLayerMeans(ds3);
        return ds3.Parts.MapPieces.Where(p => MsbPort.HelperKind(p, layerOk) is null).ToList();
    }

    /// <summary>A mesh of a placed piece with DS3's lightmaps on it: their UV is <c>UV 1 x Scale + Offset</c>.</summary>
    /// <param name="Second">The direction texture, null when it wasn't asked for.</param>
    public readonly record struct LitMesh(FLVER2 Flver, FLVER2.Mesh Mesh, Matrix4x4 World, int Part, Image First, Image? Second, Vector2 Offset, Vector2 Scale, bool Atlas);

    /// <summary>
    /// Hands over every mesh of <paramref name="pieces"/> that carries a lightmap, from many threads, those of one model
    /// (<c>Group</c>, below the returned number) on one. Works model by model, so only the models in flight hold their textures.
    /// </summary>
    /// <param name="directions">Whether the direction textures are wanted too.</param>
    public static int Each(GameArchives ds3, MapId id, IReadOnlyList<MSB3.Part.MapPiece> pieces, Tally tally, bool directions, Action<int, LitMesh> take)
    {
        var store = new Store(ds3, id.AreaFolder);
        var corners = ReadCorners(ds3, id);
        tally.Pieces = pieces.Count;
        var groups = pieces.Select((p, i) => (Piece: p, Index: i)).GroupBy(x => MapPorter.ModelNumber(x.Piece.ModelName), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        Parallel.For(0, groups.Count, Parallelism.Options, g =>
        {
            var path = MapPorter.Ds3MapBndPath(id, groups[g].Key);
            if (!ds3.Contains(path))
                return;
            List<FLVER2> models;
            try { models = BND4.Read(ds3.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)).Select(f => FLVER2.Read(f.Bytes)).ToList(); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return; }
            var images = new Dictionary<string, Image?>(StringComparer.OrdinalIgnoreCase);
            Image? Find(string name)
            {
                if (images.TryGetValue(name, out var image))
                    return image;
                try { image = store.Load(name); }
                catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { image = null; }
                return images[name] = image;
            }
            foreach (var (piece, index) in groups[g])
            {
                bool lit = false;
                var world = MapStandInTrim.World(piece);
                foreach (var flver in models)
                    foreach (var mesh in flver.Meshes)
                    {
                        if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || mesh.Vertices.Count == 0)
                            continue;
                        var material = flver.Materials[mesh.MaterialIndex];
                        if (LightmapName(material, FirstSlot) is not { } first || LightmapName(material, SecondSlot) is not { } second)
                        {
                            Interlocked.Increment(ref tally.Unlit);
                            continue;
                        }
                        if (mesh.Vertices.Any(v => v.UVs.Count < 2))
                        {
                            Interlocked.Increment(ref tally.NoUv);
                            continue;
                        }
                        Vector2 offset = Vector2.Zero, scale = Vector2.One;
                        bool atlas = false;
                        if (corners.Of(piece.Name, material.Name) is { } corner && store.Contains($"{first}_atlas{corner.AtlasID:000}"))
                        {
                            (offset, scale, atlas) = (corner.UVOffset, corner.UVScale, true);
                            first += $"_atlas{corner.AtlasID:000}";
                            second += $"_atlas{corner.AtlasID:000}";
                            Interlocked.Increment(ref tally.AtlasMaps);
                        }
                        else
                            Interlocked.Increment(ref tally.OwnMaps);
                        var direction = directions ? Find(second) : null;
                        if (Find(first) is not { } light || directions && direction is null)
                        {
                            Interlocked.Increment(ref tally.Missing);
                            tally.MissingNames.TryAdd(first, 0);
                            continue;
                        }
                        take(g, new LitMesh(flver, mesh, world, index, light, direction, offset, scale, atlas));
                        lit = true;
                    }
                if (lit)
                    Interlocked.Increment(ref tally.Lit);
            }
        });
        return groups.Count;
    }

    /// <summary>
    /// DS3's lightmap light over the surfaces of <paramref name="pieces"/>: one point per <paramref name="areaPer"/> (a
    /// place in the map -> square metres), spread evenly along each mesh's close-up triangles. Directions are as stored
    /// (<see cref="Light"/> turns them).
    /// </summary>
    public static List<Point> Read(GameArchives ds3, MapId id, IReadOnlyList<MSB3.Part.MapPiece> pieces, Func<Vector3, float> areaPer, Tally tally)
    {
        var read = new ConcurrentDictionary<int, List<Point>>();
        Each(ds3, id, pieces, tally, true, (group, m) =>
            Scatter(m.Mesh, m.World, m.Part, m.First, m.Second!, m.Offset, m.Scale, areaPer, read.GetOrAdd(group, _ => []), m.Atlas));
        var result = read.OrderBy(r => r.Key).SelectMany(r => r.Value).ToList();
        tally.Area = result.Sum(p => (double)p.Area);
        return result;
    }

    /// <summary>
    /// Points spread evenly over a mesh's close-up triangles: walking along them, one each time the area passed reaches
    /// the next point's share, so small triangles share a point and large ones get many, each standing for its share.
    /// </summary>
    public static void Scatter(FLVER2.Mesh mesh, Matrix4x4 world, int part, Image light, Image direction, Vector2 offset, Vector2 scale,
        Func<Vector3, float> areaPer, List<Point> points, bool atlas = false)
    {
        if (MapStandInTrim.MainFaces(mesh) is not { } faces)
            return;
        var at = new Vector3[mesh.Vertices.Count];
        var normal = new Vector3[at.Length];
        var uv = new Vector2[at.Length];
        for (int i = 0; i < at.Length; i++)
        {
            var v = mesh.Vertices[i];
            at[i] = Vector3.Transform(v.Position, world);
            normal[i] = Vector3.TransformNormal(v.Normal, world);
            uv[i] = new Vector2(v.UVs[1].X, v.UVs[1].Y);
        }
        var idx = MapStandInTrim.Indices(mesh, faces);
        double passed = 0.5;
        int n = 0;
        for (int i = 0; i + 2 < idx.Count; i += 3)
        {
            int a = idx[i], b = idx[i + 1], c = idx[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= at.Length || b >= at.Length || c >= at.Length)
                continue;
            float area = Vector3.Cross(at[b] - at[a], at[c] - at[a]).Length() / 2;
            if (!(area > 0))
                continue;
            float share = areaPer((at[a] + at[b] + at[c]) / 3);
            if (!(share > 0))
                continue;
            for (passed += area / share; passed >= 1; passed--)
            {
                // An even two-number sequence (Roberts' R2) folded into the triangle.
                n++;
                float s = (float)(n * 0.7548776662466927 % 1), t = (float)(n * 0.5698402909980532 % 1);
                if (s + t > 1)
                    (s, t) = (1 - s, 1 - t);
                float r = 1 - s - t;
                var up = normal[a] * r + normal[b] * s + normal[c] * t;
                float length = up.Length();
                if (!(length > 1e-6f))
                    continue;
                var where = (uv[a] * r + uv[b] * s + uv[c] * t) * scale + offset;
                // A UV that is no number would make the light of a whole volume texel one.
                if (!float.IsFinite(where.X) || !float.IsFinite(where.Y))
                    continue;
                var first = light.Sample(where);
                var second = direction.Sample(where);
                var rgb = new Vector3(first.X, first.Y, first.Z);
                points.Add(new Point(at[a] * r + at[b] * s + at[c] * t, up / length, rgb * rgb * light.Hdr,
                    new Vector3(second.X, second.Y, second.Z) * 2 - Vector3.One, second.W, first.W, share, part, atlas));
            }
        }
    }

    /// <summary>
    /// A point of a surface with its light as a volume holds it: <paramref name="Light"/> x (<paramref name="Even"/> +
    /// max(n . <paramref name="Directed"/>, 0)), where Even is 1 - S and Directed S x D.
    /// </summary>
    public readonly record struct Lit(Vector3 Position, Vector3 Normal, Vector3 Light, float Even, Vector3 Directed, float Area);

    /// <summary>A map's lightmap light, and Elden Ring volume light per unit of it.</summary>
    public sealed record Surfaces(IReadOnlyList<Lit> Points, float Scale);

    /// <summary>
    /// The points of one piece after another with the map's decode applied. DS3 turns the light directions of placements
    /// lit from a shared atlas by the map's offset (<see cref="MapNavmesh.MapOffset"/>) and leaves those of a piece with
    /// a lightmap of its own as they are: Firelink's frame has 28 degrees on all of its atlas pieces (m002050, m004650,
    /// m004651, m004670, m004676) and 0 on all the others (m004603, m004630, m004677). So do Cleansing Chapel's (59
    /// degrees on 40 atlas draws, 0 on 90 others) and Irithyll's (179 on 121, 0 on 66). A surface over the floor of one
    /// of the map's <paramref name="places"/> takes that place's decode.
    /// </summary>
    public static List<Lit> Light(IReadOnlyList<Point> points, Decode decode, Matrix4x4? offset, out int turnedPieces, MapLightPlaces? places = null)
    {
        turnedPieces = offset is null ? 0 : points.Where(p => p.Atlas).Select(p => p.Part).Distinct().Count();
        var result = new Lit[points.Count];
        Parallel.For(0, points.Count, Parallelism.Options, i =>
        {
            var p = points[i];
            var place = places?.At(p.Position, p.Normal);
            var (light, s) = p.Decoded(place?.Decode ?? decode);
            var d = p.Direction.LengthSquared() > 1e-8f ? Vector3.Normalize(p.Direction) : Vector3.Zero;
            if (p.Atlas && offset is { } turn)
                d = Vector3.TransformNormal(d, turn);
            result[i] = new Lit(p.Position, p.Normal, light * (place?.Light ?? 1), 1 - s, d * s, p.Area);
        });
        return [.. result];
    }

    /// <summary>
    /// port-maps step (inside <see cref="MapBakedLight.Build"/>): the map's lightmap light on the port's light scale. Like
    /// every light that isn't a directional one it takes the lamps' share (<see cref="MapLampStrength.LampShare"/>).
    /// </summary>
    public static (Surfaces? Surfaces, string Line) Build(GameArchives ds3, MapId id, MSB3 msb, Func<Vector3, float> areaPer, float lightScale, MapLightPlaces? places = null)
    {
        var tally = new Tally();
        var points = Read(ds3, id, Pieces(msb), areaPer, tally);
        if (points.Count == 0)
            return (null, $"lightmaps: none read ({tally.Line}); surfaces keep the probes' light");
        var decode = DecodeOf(MapLightScale.ReadDs3(ds3, id));
        var lit = Light(points, decode, MapNavmesh.MapOffset(msb), out int turned, places);
        return (new Surfaces(lit, lightScale * MapLampStrength.LampShare), "lightmaps: " + tally.Line + FormattableString.Invariant(
            $"; {points.Count:N0} points; DS3's scale {decode.Scale.X:0.##}/{decode.Scale.Y:0.##}/{decode.Scale.Z:0.##}, offset {decode.Offset:0.##}; {turned} pieces' light turned by the map's offset"));
    }
}
