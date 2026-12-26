using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's RockBlend: a surface whose tops wear another texture than its sides, ash on a ledge, grass on a cornice, sand on
/// a rock. No vertex says where: the shader asks every pixel's normal, in the world, how far it faces a direction. It is
/// the stone of the whole Ringed City, the Dreg Heap and Gael's arena, about 4,000 placed meshes.
/// <para>
/// Until 2026-12-24 the port took it as a one-layer material, so every floor and ledge of those maps wore the wall's
/// texture. Elden Ring still has the shader: M[Rock][m12], the rock of its underground rivers. What both read was taken from
/// their compiled code:
/// <list type="bullet">
/// <item><b>DS3</b>: d = N . D; top layer's share = sat((1 + b) (d - 0.01 a (1 - d))), with a, b and D the GXMD's 27, 28 and
/// 95. N holds both normal maps, laid over each other as Photoshop's "overlay" does, which near flat is their sum. The
/// gloss is the first normal map's blue.</item>
/// <item><b>Elden Ring</b>: top layer's share = sat(float_0 + N . float3_0), the same straight line. N is the first normal map
/// plus float_1 times the second. The roughness goes from the first map's blue to the second's by float_1 too, so at 1 it
/// is the second's (<see cref="Recipe"/> gives the second the right one). Two albedo maps, base and top.</item>
/// </list>
/// One thing differs: Elden Ring lays the second normal map from three sides by world position, one tile in 20 m, not on
/// the mesh's UV. So the normal map that belongs to the base picture stays on the mesh's UV, and the other, always a tiling
/// one (rock grain, grass), gets the tiling that gives it the size it has in DS3 on that mesh.
/// </para>
/// </summary>
public static class MapSlopeBlends
{
    /// <summary>The template kind, and the Elden Ring shader it stands for.</summary>
    public const string Kind = "slope";
    private const string Shader = "M[Rock][m12]";

    /// <summary>Vanilla materials on that shader, tried in order.</summary>
    public static readonly string[] Matbins = ["m12_00_402", "m12_00_208", "m12_00_220", "m12_00_225", "m12_00_693", "m11_00_223", "m13_00_602"];

    /// <summary>The top layer's share of a pixel with normal N is <paramref name="Start"/> + N . <paramref name="Direction"/>, held to 0..1.</summary>
    public sealed record Step(Vector3 Direction, float Start)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Direction.X:R},{Direction.Y:R},{Direction.Z:R},{Start:R}");
        public float Share(Vector3 normal) => Math.Clamp(Start + Vector3.Dot(normal, Direction), 0, 1);
    }

    /// <summary>DS3's step, from its shader: the reference <see cref="StepOf"/> is held to.</summary>
    public static float Ds3Share(float a, float b, Vector3 direction, Vector3 normal)
    {
        float d = Vector3.Dot(normal, direction);
        return Math.Clamp((1 + b) * (d - 0.01f * a * (1 - d)), 0, 1);
    }

    /// <summary>DS3's three numbers as Elden Ring's two.</summary>
    public static Step StepOf(float a, float b, Vector3 direction) =>
        new(direction * ((1 + b) * (1 + 0.01f * a)), -(1 + b) * 0.01f * a);

    /// <summary>Whether a DS3 material is drawn by RockBlend (its texture slots carry the shader's name).</summary>
    public static bool Is(FLVER2.Material m) => m.Textures.Any(t => t.ParamName.StartsWith("RockBlend_", StringComparison.OrdinalIgnoreCase));

    // ---- The models ----

    /// <summary>What <see cref="Apply"/> did, for the port log.</summary>
    public sealed class Stats
    {
        public int Meshes, Vertices, Plain;
        public readonly ConcurrentDictionary<string, byte> Tops = new(StringComparer.OrdinalIgnoreCase);

        public string Summary =>
            $"stone with other tops: {Meshes} meshes ({Vertices:N0} vertices) on Elden Ring's {Shader}, their floors and ledges in {Tops.Count} textures of their own"
            + (Tops.IsEmpty ? "" : $" ({string.Join(", ", Tops.Keys.Order(StringComparer.OrdinalIgnoreCase).Take(8))}{(Tops.Count > 8 ? ", ..." : "")})")
            + (Plain > 0 ? $"; {Plain} meshes drawn with the base texture alone (no template, or a texture missing)" : "");
    }

    /// <summary>Puts every RockBlend mesh of a DS3 model on the slope shader (before the materials are converted).</summary>
    public static void Apply(FLVER2 flver, Stats stats, MapLayeredMaterials.Plan plan)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || mesh.Vertices.Count == 0)
                continue;
            var material = flver.Materials[mesh.MaterialIndex];
            if (plan.Materials.ContainsKey(material) || !Is(material))
                continue;
            if (!plan.Takes(Kind) || SpecOf(flver, mesh, material) is not { } spec)
            {
                Interlocked.Increment(ref stats.Plain);
                continue;
            }
            Interlocked.Increment(ref stats.Meshes);
            Interlocked.Add(ref stats.Vertices, mesh.Vertices.Count);
            stats.Tops.TryAdd(spec.Layers[1].Albedo, 0);
            plan.Keep(flver, mesh, spec, null);
        }
    }

    private static MapLayeredMaterials.Spec? SpecOf(FLVER2 flver, FLVER2.Mesh mesh, FLVER2.Material material)
    {
        FLVER2.Texture? Slot(string role) => material.Textures.FirstOrDefault(t => t.ParamName.EndsWith("GSBlendMap_" + role, StringComparison.OrdinalIgnoreCase)
            && t.Path.Length > 0 && !MapLayeredMaterials.Name(t).StartsWith("SYSTEX", StringComparison.OrdinalIgnoreCase));
        if (Slot("AlbedoMap_0") is not { } side || Slot("AlbedoMap_1") is not { } top)
            return null;
        FLVER2.Texture? first = Slot("NormalMap_0"), second = Slot("NormalMap_1");
        var (own, detail) = second is not null && (first is null || OwnNormal(side, first, second) == second) ? (second, first) : (first, second);
        // The second normal map also gives the roughness, which in DS3 is the first one's.
        var detailName = detail is null ? null : detail == first ? MapLayeredMaterials.Name(detail) : Register(MapLayeredMaterials.Name(detail), first is null ? null : MapLayeredMaterials.Name(first));
        var values = MapUnlitLight.ParamsOf(flver.GXLists, material);
        float F(int id, float missing) => values.FirstOrDefault(p => p.Id == id && p.Type == 1) is { Values: { } v } && float.IsFinite(v[0]) ? v[0] : missing;
        // What stands in for a list that can't be read is what most of the Ringed City's pieces hold.
        var up = values.FirstOrDefault(p => p.Id == 95 && p.Type == 3) is { Values: { } d } ? new Vector3(d[0], d[1], d[2]) : new Vector3(0, 2, 0);
        return new([
                new(MapLayeredMaterials.Name(side), own is null ? null : MapLayeredMaterials.Name(own), MapLayeredMaterials.Tiling(side), MapLayeredMaterials.Tiling(own), "DKS_tint_blue"),
                new(MapLayeredMaterials.Name(top), detailName, MapLayeredMaterials.Tiling(top), WorldTiling(mesh, MapLayeredMaterials.Tiling(detail)), "DKS_tint_orange"),
            ], null, Vector2.One, 1, 0, 1, StepOf(F(27, 1), F(28, 1), up));
    }

    /// <summary>
    /// The normal map that has to stay on the mesh's UV: a shape carved for the whole piece (repeated far less than the
    /// other: a rock's own, the desert's dunes), else the one drawn for the base picture ("Building_02_n" for
    /// "Building_02_a"), else the one repeated less.
    /// </summary>
    private static FLVER2.Texture OwnNormal(FLVER2.Texture albedo, FLVER2.Texture first, FLVER2.Texture second)
    {
        static float Repeats(FLVER2.Texture t) => MapLayeredMaterials.Tiling(t) is var s ? MathF.Sqrt(s.X * s.Y) : 1;
        var less = Repeats(second) < Repeats(first) ? second : first;
        if (Repeats(less) * CarvedRatio <= MathF.Max(Repeats(first), Repeats(second)))
            return less;
        static string Stem(FLVER2.Texture t) => MapLayeredMaterials.Name(t) is var n && n.LastIndexOf('_') is > 0 and var at ? n[..at] : n;
        var picture = Stem(albedo);
        bool Belongs(FLVER2.Texture n) => picture.StartsWith(Stem(n), StringComparison.OrdinalIgnoreCase);
        return Belongs(first) == Belongs(second) ? less : Belongs(first) ? first : second;
    }

    // DS3's carved shapes are at tiling 1 under a grain at 8 to 100; a wall's own map and what grows on it differ by 4 at most.
    private const float CarvedRatio = 6;

    /// <summary>One tile of the second normal map in Elden Ring's shader, at tiling 1.</summary>
    private const float TileMetres = 20;

    /// <summary>
    /// The tiling that makes a texture laid by world position as large as DS3's <paramref name="tiling"/> makes it on this
    /// mesh's UV, on average over its surface. In steps of a quarter octave, so like meshes share a material.
    /// </summary>
    public static Vector2 WorldTiling(FLVER2.Mesh mesh, Vector2 tiling)
    {
        float units = mesh.Vertices.Max(v => v.UVs.Count == 0 ? 0 : MathF.Max(MathF.Abs(v.UVs[0].X), MathF.Abs(v.UVs[0].Y))) > MapModelPort.ShortUvLimit ? 1 / 2048f : 1;
        double world = 0, both = 0;
        if (mesh.FaceSets.Count > 0 && mesh.Vertices.All(v => v.UVs.Count > 0 && v.Positions.Count > 0))
        {
            var faces = mesh.FaceSets[0].Triangulate(mesh.Vertices.Count < ushort.MaxValue);
            for (int i = 0; i + 2 < faces.Count; i += 3)
            {
                if (faces[i] >= mesh.Vertices.Count || faces[i + 1] >= mesh.Vertices.Count || faces[i + 2] >= mesh.Vertices.Count)
                    continue;
                var (a, b, c) = (mesh.Vertices[faces[i]], mesh.Vertices[faces[i + 1]], mesh.Vertices[faces[i + 2]]);
                double area = Vector3.Cross(b.Positions[0] - a.Positions[0], c.Positions[0] - a.Positions[0]).Length();
                var (p, q) = ((b.UVs[0] - a.UVs[0]) * units, (c.UVs[0] - a.UVs[0]) * units);
                world += area;
                both += Math.Sqrt(area * Math.Abs((double)p.X * q.Y - (double)p.Y * q.X));
            }
        }
        // Tiles per metre: the root of UV area over surface, averaged by surface.
        double rate = world > 0 ? both / world * Math.Sqrt(tiling.X * tiling.Y) : 0;
        if (!double.IsFinite(rate) || rate <= 0)
            return new Vector2(5);
        return new Vector2(Math.Clamp((float)Math.Pow(2, Math.Round(Math.Log2(rate * TileMetres) * 4) / 4), 0.25f, 128));
    }

    // ---- Elden Ring's side ----

    /// <summary>What a sampler of the shader holds, by texture number (its names all end in _0), or null for one it doesn't have.</summary>
    public static (string Role, int Layer)? SlotOf(string sampler) =>
        sampler.Contains("_Texture2D_2_", StringComparison.OrdinalIgnoreCase) ? ("albedo", 0)
        : sampler.Contains("_Texture2D_1_", StringComparison.OrdinalIgnoreCase) ? ("normal", 0)
        : sampler.Contains("_Texture2D_0_", StringComparison.OrdinalIgnoreCase) ? ("albedo", 1)
        : sampler.Contains("_Texture2D_4_", StringComparison.OrdinalIgnoreCase) ? ("normal", 1)
        : null;

    /// <summary>The template these MATBINs have, laid out as the shader's inputs ask (they are the plain map material's).</summary>
    public static MapModelPort.MaterialTemplate? Template(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var name in Matbins)
        {
            if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(matbin))
                continue;
            // Its numbers are in the MATBIN, so its GX list has no GXMD, like [Mb3]'s.
            var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
            gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
            return new MapModelPort.MaterialTemplate(Kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, MapSurfaces.Layout());
        }
        return null;
    }

    private static bool Usable(MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shader, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(matbin.SourcePath) && matbin.Samplers.Count == 4
        && matbin.Samplers.Select(s => SlotOf(s.Type)).ToHashSet().SetEquals([("albedo", 0), ("albedo", 1), ("normal", 0), ("normal", 1)])
        && matbin.Params.Any(p => IsParam(p, "float_0") && p.Value is float) && matbin.Params.Any(p => IsParam(p, "float_1") && p.Value is float)
        && matbin.Params.Any(p => IsParam(p, "float3_0") && p.Value is float[] { Length: 3 });

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes a material's step into a copy of the template's MATBIN (its textures: <see cref="MapLayeredMaterials.Fill"/>).</summary>
    public static void Fill(MATBIN matbin, Step step)
    {
        foreach (var param in matbin.Params)
            if (IsParam(param, "float_0"))
                param.Value = step.Start;
            else if (IsParam(param, "float_1"))
                param.Value = 1f;
            else if (IsParam(param, "float3_0"))
                param.Value = new[] { step.Direction.X, step.Direction.Y, step.Direction.Z };
    }

    // ---- The second normal map with the first one's gloss ----

    /// <summary>A normal map with one gloss all over: the mean of DS3's normal map <paramref name="Gloss"/> (null: none).</summary>
    public sealed record Recipe(string Normal, string? Gloss);

    /// <summary>Every such normal map some ported material reads, by name.</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    private static string Register(string normal, string? gloss)
    {
        var name = "DKSd_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{normal}|{gloss}".ToLowerInvariant())), 0, 6).ToLowerInvariant() + "_n";
        Recipes.TryAdd(name, new Recipe(normal, gloss));
        return name;
    }

    /// <summary>The DS3 textures a recipe is made from, under every name they can have.</summary>
    public static IEnumerable<string> SourceNames(Recipe recipe, MapId map) =>
        new[] { recipe.Normal, recipe.Gloss }.OfType<string>().SelectMany(n => MapSurfaces.SourceNames(n, map));

    /// <summary>
    /// Bakes a recipe. The blue is still DS3's gloss: <see cref="MapTextures"/> turns it into Elden Ring's roughness as it
    /// does for every normal map. A texture that can't be read keeps its own gloss.
    /// </summary>
    public static TPF.Texture? Build(string name, TPF.Texture? normal, TPF.Texture? gloss)
    {
        if (normal is null)
            return null;
        var own = new TPF.Texture(name, normal.Format, normal.Flags1, normal.Bytes, TPF.TPFPlatform.PC) { Type = normal.Type, Mipmaps = normal.Mipmaps };
        if (gloss is null)
            return own;
        var (pixels, w, h) = MapSkyFades.Decode(normal.Bytes);
        // A small mip level has the mean, and reads hundreds of times faster than the largest.
        int levels = DdsMips.Read(gloss.Bytes) is { } info ? Math.Max(0, (int)MathF.Ceiling(MathF.Log2(Math.Max(info.Width, info.Height) / 64f))) : 0;
        var (glossy, gw, gh) = MapSkyFades.Decode(DdsMips.Drop(gloss.Bytes, levels));
        if (pixels is null || glossy is null || w <= 0 || h <= 0 || gw <= 0 || gh <= 0 || pixels.Length < w * h)
            return own;
        byte mean = (byte)Math.Clamp(Math.Round(glossy.Average(p => (double)p.b)), 0, 255);
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (pixels[i].r, pixels[i].g, mean, 255);
        return new TPF.Texture(name, MapSkyFades.TpfAlphaFormat, 0, WeaponTextures.Encode(rgba, w, h, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
    }
}
