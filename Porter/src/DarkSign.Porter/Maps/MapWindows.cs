using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's lit rooms behind window glass (M[Interior]): 37 materials on 594 placed pieces, all in Irithyll. There is no room
/// in the model. The shader works out where the view through each pane would meet the walls of a box behind it, and reads
/// that wall from one picture that holds all five (cells of a sixth, one above the other).
/// <para>
/// Up to 2026-12-24 the port took Elden Ring to have no such shader and stuck the whole picture flat on the glass, ten
/// times too bright. Both games' compiled code, read that day, shows that Elden Ring has it still, as M[Interior], with the
/// same box, the same cells and the same bend of the view by the glass's normal map:
/// <code>light = room picture * colour * power          (DS3: also times 1 - the glass's reflectance)</code>
/// Two things differ. DS3 repeats the room over the mesh's UV by a number of its own (GXMD 147), Elden Ring takes the UV as
/// it is, so the port multiplies the UV and divides the glass's tiling by it. And DS3 dims the room by what the glass
/// reflects, which here goes into the power by the glass's mean.
/// </para>
/// </summary>
public static class MapWindows
{
    /// <summary>The template kind, and the Elden Ring shader it stands for.</summary>
    public const string Kind = "window";
    private const string Shader = "M[Interior]";

    /// <summary>Vanilla materials on that shader, tried in order (Stormveil, Raya Lucaria, Volcano Manor).</summary>
    public static readonly string[] Matbins = ["m10_00_855", "m14_00_651", "m14_00_652", "m16_00_206"];

    // ---- DS3's side ----

    // GXMD's numbers for the shader's parameters.
    private const int ColourId = 146, DepthId = 148, BendId = 127, RoomsId = 147;

    /// <summary>
    /// One window: its room picture, the glass's normal and reflectance map, the light's colour and power, how deep the room
    /// is (in rooms' widths), how much the glass bends the view, and how many rooms the UV goes over.
    /// </summary>
    public sealed record Spec(string Room, string? Normal, Vector2 NormalTiling, string? Reflectance, Vector2 ReflectanceTiling,
        Vector3 Colour, float Power, float Depth, Vector2 Bend, Vector2 Rooms)
    {
        /// <summary>The strength of the port's unlit light over DS3's (<see cref="MapUnlitLight.Scale(float?, float)"/>).</summary>
        public float Scale { get; init; } = 1;

        public string Key => string.Create(CultureInfo.InvariantCulture,
            $"{Room}|{Normal}*{NormalTiling.X:R},{NormalTiling.Y:R}|{Reflectance}*{ReflectanceTiling.X:R},{ReflectanceTiling.Y:R}|{Colour.X:R},{Colour.Y:R},{Colour.Z:R}x{Power:R}*{Scale:R}|{Depth:R}|{Bend.X:R},{Bend.Y:R}|{Rooms.X:R},{Rooms.Y:R}");
    }

    /// <summary>Whether a DS3 material is such a window, with its room picture named.</summary>
    public static bool Is(FLVER2.Material m) => Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? "")).StartsWith(Shader, StringComparison.OrdinalIgnoreCase) && Slot(m, "EmissiveMap_0") is not null;

    private static FLVER2.Texture? Slot(FLVER2.Material m, string name) =>
        m.Textures.FirstOrDefault(t => t.ParamName.EndsWith(name, StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0);

    /// <summary>A window's numbers; what its GX list doesn't say is the DS3 shader's own default.</summary>
    /// <param name="look">A texture's mean, for the glass's reflectance (<see cref="MapModelPort.TextureLook"/>).</param>
    public static Spec Of(FLVER2.Material m, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, MapWaters.Texel?>? look = null)
    {
        var values = MapUnlitLight.ParamsOf(gxLists, m);
        float[] Read(int id, int type, params float[] missing) =>
            values.FirstOrDefault(p => p.Id == id && p.Type == type) is { Values: { } v } && v.Length >= missing.Length && v.All(float.IsFinite) ? v : missing;
        var (colour, bend, rooms) = (Read(ColourId, 11, 1, 1, 1, 1, 1), Read(BendId, 2, 0.1f, 0.1f), Read(RoomsId, 2, 1, 1));
        var many = new Vector2(rooms[0], rooms[1]);
        if (many.X <= 0 || many.Y <= 0)
            many = Vector2.One;
        var (normal, glass) = (Slot(m, "NormalMap_0"), Slot(m, "ReflectanceMap_0"));
        static Vector2 Tiling(FLVER2.Texture? t) => t is null ? Vector2.One : MapLayeredMaterials.Tiling(t);
        // Clear glass, where the map can't be read.
        var mean = glass is null ? new Vector3(0.04f) : look?.Invoke(glass.Path)?.Colour ?? new Vector3(0.04f);
        float reflects = Math.Clamp((mean.X + mean.Y + mean.Z) / 3, 0, 1);
        return new Spec(MapLayeredMaterials.Name(Slot(m, "EmissiveMap_0")!), normal is null ? null : MapLayeredMaterials.Name(normal), Tiling(normal) / many,
            glass is null ? null : MapLayeredMaterials.Name(glass), Tiling(glass) / many,
            new Vector3(colour[0], colour[1], colour[2]), MathF.Max(0, colour[4]) * (1 - reflects), Read(DepthId, 1, 1)[0], new Vector2(bend[0], bend[1]), many);
    }

    /// <summary>Lays a window's UV over its rooms as DS3's shader does (before the mesh is rebuilt in Elden Ring's layout).</summary>
    public static void Prepare(FLVER2 flver, Func<FLVER2.Material, bool> drawn)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || flver.Materials[mesh.MaterialIndex] is not { } m || !Is(m) || !drawn(m))
                continue;
            var many = Of(m, flver.GXLists).Rooms;
            if (many == Vector2.One)
                continue;
            foreach (var v in mesh.Vertices.Where(v => v.UVs.Count > 0))
                v.UVs[0] = new Vector3(v.UVs[0].X * many.X, v.UVs[0].Y * many.Y, v.UVs[0].Z);
        }
    }

    // ---- Elden Ring's side ----

    // By texture number: the room and the glass are both named "AlbedoMap".
    private const string NormalSlot = "_Texture2D_0_", RoomSlot = "_Texture2D_1_", GlassSlot = "_Texture2D_2_";

    /// <summary>The template these MATBINs have, laid out as the shader's inputs ask (they are the plain map material's).</summary>
    public static MapModelPort.MaterialTemplate? Template(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var name in Matbins)
        {
            if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(matbin))
                continue;
            // Its numbers are in the MATBIN, so its GX list has no GXMD.
            var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
            gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
            return new MapModelPort.MaterialTemplate(Kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, MapSurfaces.Layout());
        }
        return null;
    }

    private static bool Usable(MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shader, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(matbin.SourcePath)
        && matbin.Samplers.Count == 3 && new[] { NormalSlot, RoomSlot, GlassSlot }.All(s => matbin.Samplers.Any(x => x.Type.Contains(s, StringComparison.Ordinal)))
        && matbin.Params.Any(p => IsParam(p, "color_0") && p.Value is float[] { Length: 5 }) && matbin.Params.Any(p => IsParam(p, "float_0") && p.Value is float)
        && matbin.Params.Any(p => IsParam(p, "float2_0") && p.Value is float[] { Length: 2 });

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes a window into a copy of the template's MATBIN.</summary>
    public static void Fill(MATBIN matbin, Spec window)
    {
        foreach (var sampler in matbin.Samplers)
            (sampler.Path, sampler.Unk14) = sampler.Type.Contains(RoomSlot, StringComparison.Ordinal) ? (window.Room, Vector2.One)
                : sampler.Type.Contains(NormalSlot, StringComparison.Ordinal) ? (window.Normal ?? MapModelPort.FlatNormal, window.NormalTiling)
                // Without a map of its own the glass reflects as black does: 0.04.
                : (window.Reflectance ?? MapModelPort.BlackMetallic, window.ReflectanceTiling);
        foreach (var param in matbin.Params)
            if (param.Name.StartsWith("group_", StringComparison.Ordinal) && param.Name.EndsWith("CommonUV-UVParam", StringComparison.Ordinal) && param.Value is float[] { Length: 2 })
                param.Value = new[] { 1f, 1f };
            else if (param.Name == "g_DiffuseMapColor" && param.Value is float[] { Length: 3 })
                param.Value = new[] { 1f, 1f, 1f };
            else if (IsParam(param, "color_0"))
                param.Value = new[] { window.Colour.X, window.Colour.Y, window.Colour.Z, 1f, window.Power * window.Scale };
            else if (IsParam(param, "float_0"))
                param.Value = window.Depth;
            else if (IsParam(param, "float2_0"))
                param.Value = new[] { window.Bend.X, window.Bend.Y };
    }

    /// <summary>What the windows of one map became, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>Material uses drawn with depth.</summary>
        public int Deep;

        /// <summary>DS3's numbers, by room picture.</summary>
        public readonly ConcurrentDictionary<string, string> Looks = new(StringComparer.OrdinalIgnoreCase);

        internal void Took(Spec w)
        {
            Interlocked.Increment(ref Deep);
            Looks.TryAdd(string.Create(CultureInfo.InvariantCulture, $"{w.Room} {w.Colour.X:0.##} {w.Colour.Y:0.##} {w.Colour.Z:0.##} x{w.Power * w.Scale:0.###}, {w.Depth:0.##} deep, {w.Rooms.X:0.##} x {w.Rooms.Y:0.##} rooms"), "");
        }

        public string Summary => $"windows: {Deep} material uses show DS3's lit rooms with their depth, on Elden Ring's {Shader} ("
            + string.Join("; ", Looks.Keys.Order(StringComparer.OrdinalIgnoreCase).Take(12)) + (Looks.Count > 12 ? "; ..." : "") + ")";
    }
}
