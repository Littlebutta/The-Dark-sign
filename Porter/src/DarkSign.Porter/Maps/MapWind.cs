using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's grass, bushes and tree crowns that move in the wind (every "_grass" material: M[ARSN]_e_grass, M[A]_e_grass and
/// their baked-light twins, about 2,600 placed pieces over all maps). Up to 12-24 they were drawn with Elden Ring's plain
/// cut-out material, which stands still, and the maps' wind boxes were left out (<see cref="MapSfx"/>), so nothing swayed.
///
/// <para>Both games bend a plant by the wind boxes it stands in (read from both games' shaders and programs, 12-24; the
/// numbers of the wind itself are converted in Effects/fxr-port.js, <c>plantWind</c>):</para>
/// <list type="bullet">
/// <item>DS3: x = falloff * E * F * (sin(2 pi phase - F^ . p + 10 speed t) + 10 bend) / sqrt(H), and the vertex moves
/// x / sqrt(1 + x^2) * bend * H metres. Phase, bend and speed are the second UV's bytes; H is the model's height.</item>
/// <item>Elden Ring (M[AMSN_V]_Grass, M[A]_Grass): x = 0.05 * falloff * W * L, moved x / sqrt(1 + x^2) * L metres, with
/// one number per vertex: the lever L, the second UV's second byte.</item>
/// </list>
/// So DS3's travel grows with bend * sqrt(H) * (10 bend + 1) and Elden Ring's with L^2: the lever is the square root of
/// the first over what the converted wind puts into the second (<see cref="WindStrength"/>, <see cref="Lean"/>).
///
/// <para>The two materials light a leaf as DS3 does but for its back: DS3 turns the normal round there, Elden Ring's plants
/// keep the front's. A mesh DS3 draws from both sides therefore gets its back as faces of its own
/// (<see cref="BackSides"/>).</para>
/// </summary>
public static class MapWind
{
    /// <summary>The template kinds: with a normal map, and without.</summary>
    public const string Kind = "grass", PlainKind = "grass-plain";

    /// <summary>
    /// How much stronger the converted wind's plant multiplier is than DS3's force, and its steady lean in units of its
    /// sway. Both as Effects/fxr-port.js writes them (WindStrength, Lean). The strength puts DS3's three winds into the range
    /// of Elden Ring's own, where a lever of 1 is a tall tree's crown; the lean is 10 times the usual bend of a DS3 leaf (0.4
    /// to 0.48).
    /// </summary>
    public const float WindStrength = 48, Lean = 4;

    private static readonly (string Kind, string Shader, string[] Matbins)[] Sources =
    [
        (Kind, "M[AMSN_V]_Grass", ["m10_00_185", "m11_00_271", "m11_00_422", "m12_00_711"]),
        (PlainKind, "M[A]_Grass", ["m10_00_215"]),
    ];

    /// <summary>GXMD's version and numbers of M[AMSN_V]_Grass: the tint and the metal offset. M[A]_Grass keeps its own in the MATBIN.</summary>
    private const int GxmdVersion = 136, Tint = 250, MetalOffset = 246;

    /// <summary>The two plant templates these MATBINs have, laid out as Elden Ring's plants are: a second UV in bytes.</summary>
    public static IEnumerable<MapModelPort.MaterialTemplate> Templates(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var (kind, shader, names) in Sources)
            foreach (var name in names)
            {
                if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(kind, shader, matbin))
                    continue;
                var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
                if (kind == Kind)
                    gx.Add(new FLVER2.GXItem("GXMD", GxmdVersion, MapLayeredMaterials.Gxmd((Tint, [1, 1, 1, 1, 1]), (MetalOffset, [0]))));
                gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
                var layout = MapSurfaces.Layout();
                layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1));
                yield return new MapModelPort.MaterialTemplate(kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, layout);
                break;
            }
    }

    private static bool Usable(string kind, string shader, MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(shader, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(matbin.SourcePath)
        && matbin.Samplers.Select(s => MapModelPort.Role(s.Type)).ToHashSet().SetEquals(kind == Kind ? [("albedo", 0), ("normal", 0)] : [("albedo", 0)]);

    /// <summary>Whether a DS3 material is a plant the wind bends.</summary>
    public static bool Is(string? mtd) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(mtd ?? "")).Contains("grass", StringComparison.OrdinalIgnoreCase);

    public static bool IsKind(string kind) => kind is Kind or PlainKind;

    /// <summary>The lever of a vertex DS3 bends by <paramref name="bend"/> on a model <paramref name="height"/> metres high.</summary>
    public static float Lever(float bend, float height) =>
        !(bend > 0) || !(height > 0) ? 0
        : Math.Clamp(MathF.Sqrt(MathF.Sqrt(height) * bend * (10 * bend + 1) / (0.05f * WindStrength * (Lean + 1))), 0, 1);

    /// <summary>
    /// Elden Ring's lever for each vertex of a DS3 plant, read while DS3's second UV is still there. All zero (the plant
    /// stands still) where nobody painted it: a second UV that is missing, or the full bend on every vertex, down
    /// to the foot, which would push the whole mesh about instead of bending it (the branches of m40 000052).
    /// </summary>
    public static float[] Levers(FLVER2.Mesh mesh, float height)
    {
        var levers = new float[mesh.Vertices.Count];
        // The byte UV is written as two: phase and bend, then speed.
        if (mesh.Vertices.Any(v => v.UVs.Count < 3) || mesh.Vertices.All(v => v.UVs[1].Y >= 1))
            return levers;
        for (int i = 0; i < levers.Length; i++)
            levers[i] = Lever(mesh.Vertices[i].UVs[1].Y, height);
        return levers;
    }

    /// <summary>Writes the levers into vertices already in a plant template's layout (<see cref="MapModelPort.Conform"/>).</summary>
    public static void Write(FLVER2.Mesh mesh, float[] levers)
    {
        for (int i = 0; i < mesh.Vertices.Count; i++)
            mesh.Vertices[i].UVs[1] = new Vector3(0, levers[i], 0);
    }

    /// <summary>
    /// Gives a mesh that is drawn from both sides its back as faces of its own, turned round, with the normal DS3's shader
    /// uses there: the front's, turned round, over the same bumps (the tangent stays, so its sign turns with the normal).
    /// False when the mesh shows its front alone and stays as it is.
    /// </summary>
    public static bool BackSides(FLVER2.Mesh mesh)
    {
        if (mesh.FaceSets.Count == 0 || mesh.FaceSets.Any(f => f.CullBackfaces))
            return false;
        int count = mesh.Vertices.Count;
        bool restarts = count < ushort.MaxValue;
        foreach (var set in mesh.FaceSets)
        {
            var front = set.Triangulate(restarts);
            var both = new List<int>(front.Count * 2);
            both.AddRange(front);
            for (int i = 0; i + 2 < front.Count; i += 3)
                both.AddRange([front[i] + count, front[i + 2] + count, front[i + 1] + count]);
            (set.Indices, set.TriangleStrip, set.CullBackfaces) = (both, false, true);
        }
        mesh.Vertices.Capacity = Math.Max(mesh.Vertices.Capacity, count * 2);
        for (int i = 0; i < count; i++)
        {
            var back = new FLVER.Vertex(mesh.Vertices[i]);
            for (int n = 0; n < back.Normals.Count; n++)
                back.Normals[n] = -back.Normals[n];
            for (int t = 0; t < back.Tangents.Count; t++)
                back.Tangents[t] = back.Tangents[t] with { W = -back.Tangents[t].W };
            mesh.Vertices.Add(back);
        }
        return true;
    }

    /// <summary>What the plants of one map became, for the port log.</summary>
    public sealed class Stats
    {
        public int Meshes, Still, Backs;
        private readonly ConcurrentBag<float> _peaks = [];

        internal void Took(float[] levers, bool back)
        {
            Interlocked.Increment(ref Meshes);
            if (back)
                Interlocked.Increment(ref Backs);
            float peak = levers.DefaultIfEmpty(0).Max();
            if (peak > 0)
                _peaks.Add(peak);
            else
                Interlocked.Increment(ref Still);
        }

        public string Summary
        {
            get
            {
                var peaks = _peaks.Order().ToList();
                return string.Create(CultureInfo.InvariantCulture, $"plants: {Meshes} meshes bend in the wind as DS3's grass and leaves do, {Still} of them stand still (not painted to move)")
                    + (peaks.Count == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"; lever at the tip {peaks[0]:0.00} to {peaks[^1]:0.00}, usually {peaks[peaks.Count / 2]:0.00}, {peaks.Count(p => p >= 1)} at the most Elden Ring takes"))
                    + $"; {Backs} drawn from both sides got a back of their own";
            }
        }
    }
}
