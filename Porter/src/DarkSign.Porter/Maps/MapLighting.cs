using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What lights a ported DS3 map. Up to 1.0.284 a ported map was lit by one thing only, the host's weak secondary
/// light that shines straight down (0.1 to 0.25 against the sun's 0.5 to 0.6): top faces dim, every side face black,
/// no shadows anywhere (2026-11-10 playtests of all three slots). Three things were missing:
/// <list type="bullet">
/// <item>The sun. Elden Ring's map pieces cast shadows whatever their layout flags say (332 of Stormveil's 343
/// pieces have IsShadowSrc off), and DS3's sky is a map piece: an opaque dome some 9 km across around the whole
/// map, so the dome shadowed everything inside it. Unlit DS3 materials no longer cast shadows
/// (<see cref="MapModelPort.MatbinFiles"/>; DS3 lit its sky dome with nothing and let it shadow nothing).</item>
/// <item>Ambient light. Elden Ring takes it from environment maps, each applied inside a box region of the layout
/// (EnvironmentMapEffectBox, with the EnvironmentMapPoint it was captured at). The ported layout is built from
/// scratch and had no such region, and the colosseum's own box (246 x 316 x 350 m around the arena) ends 400 m
/// short of where the Cemetery of Ash begins. <see cref="AddAmbient"/> carries the host's regions over with the
/// box grown to hold the whole DS3 map, as Stormveil's first box holds all of Stormveil (4500 x 4500 x 3500 m).</item>
/// <item>Lamps. DS3 keeps a map's candles, bonfires and torches in a light file (.btl), as Elden Ring does, in
/// an older version of the same format. <see cref="PortLights"/> writes them in the host's version; the host's
/// own lamps (the colosseum's 35 arena lights) go, since they would hang in the air of the DS3 map. Each is marked
/// to be drawn live (<see cref="LiveLamp"/>); up to 1.0.1107 they carried Elden Ring's baked marking and none drew.</item>
/// </list>
/// The sun, sky colours, fog and exposure stay the host's (its draw params are untouched).
/// </summary>
public static class MapLighting
{
    // Stormveil's catch-all environment box, the smallest a ported map's box is made.
    private const float MinWidth = 4500, MinHeight = 3500;
    private const float Margin = 500;

    /// <summary>
    /// Copies the host's first environment map box and its capture point into the ported layout, the box grown to
    /// hold everywhere the DS3 map is played and never smaller than Stormveil's catch-all box. Returns a line for
    /// the log.
    /// </summary>
    public static string AddAmbient(MSBE msb, MSBE host, MSB3 ds3)
    {
        var points = host.Regions.EnvironmentMapPoints;
        var boxes = host.Regions.EnvironmentMapEffectBoxes;
        if (points.Count == 0 || boxes.Count == 0)
            return "ambient light: the host map has no environment map region to copy; the map keeps direct light only";

        // Where the map is played: start points, enemies, objects and regions. Map pieces don't say (most sit at
        // the origin with their place baked into the model, and the Cemetery's far mountains stand 7 km out).
        var positions = ds3.Parts.Players.Select(p => p.Position)
            .Concat(ds3.Parts.Enemies.Select(p => p.Position))
            .Concat(ds3.Parts.Objects.Select(p => p.Position))
            .Concat(ds3.Regions.GetEntries().Select(r => r.Position))
            .Append(points[0].Position)
            .ToList();
        var (min, max) = Bounds(positions);
        var size = max - min;
        float width = MathF.Max(MinWidth, size.X + 2 * Margin);
        float depth = MathF.Max(MinWidth, size.Z + 2 * Margin);
        float height = MathF.Max(MinHeight, size.Y + 2 * Margin);
        // A box region stands on its position: the centre of its bottom face.
        var centre = (min + max) / 2;
        var bottom = new Vector3(centre.X, centre.Y - height / 2, centre.Z);

        // One box and the point it was captured at are enough: every box would cover the same space.
        var point = (MSBE.Region.EnvironmentMapPoint)points[0].DeepCopy();
        var box = (MSBE.Region.EnvironmentMapEffectBox)boxes[0].DeepCopy();
        box.Shape = new MSB.Shape.Box { Width = width, Depth = depth, Height = height };
        box.Position = bottom;
        box.Rotation = Vector3.Zero;
        point.ActivationPartName = null;
        box.ActivationPartName = null;
        msb.Regions.EnvironmentMapPoints.Add(point);
        msb.Regions.EnvironmentMapEffectBoxes.Add(box);
        return $"ambient light: the host's environment map ({point.Name}) applies in a {width:F0} x {depth:F0} x {height:F0} m box around the map " +
               $"(the host's own box is {BoxText(boxes[0])})";
    }

    /// <summary>The smallest and largest corner of a set of positions; both zero when it is empty.</summary>
    public static (Vector3 Min, Vector3 Max) Bounds(IReadOnlyCollection<Vector3> positions)
    {
        if (positions.Count == 0)
            return (Vector3.Zero, Vector3.Zero);
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var p in positions)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }

    /// <summary>True when a box region (standing on its position) holds a point. Rotation is not applied.</summary>
    public static bool Holds(MSBE.Region box, Vector3 p)
    {
        if (box.Shape is not MSB.Shape.Box b)
            return false;
        var o = box.Position;
        return MathF.Abs(p.X - o.X) <= b.Width / 2 && MathF.Abs(p.Z - o.Z) <= b.Depth / 2 && p.Y >= o.Y && p.Y <= o.Y + b.Height;
    }

    private static string BoxText(MSBE.Region r) =>
        r.Shape is MSB.Shape.Box b ? $"{b.Width:F0} x {b.Depth:F0} x {b.Height:F0} m" : r.Shape.GetType().Name;

    public static string Ds3LightPath(MapId id, int n) => $"/map/{id}/{id}_{n:D4}.btl.dcx";
    public static string ErLightPath(MapId id, int n = 0) => $"/map/{id.AreaFolder}/{id}/{id}_{n:D4}.btl.dcx";

    /// <summary>The light file format Elden Ring's maps use (every vanilla file read so far: version 18, long offsets),
    /// for a slot whose host has no light file to take it from.</summary>
    public const int ErLightVersion = 18;

    /// <summary>
    /// A lamp's four bake bytes (SoulsFormats' UnkC0; Smithbox names them BakesIrradianceVolumeDirect,
    /// BakesIrradianceVolumeIndirect, CachesShadow and BakesShadow) for a lamp Elden Ring draws live.
    /// <para>
    /// Elden Ring files every lamp of a map's light file in one of two lists by the first of these bytes (the register
    /// function, eldenring.exe+0x1A29480 on the PC's build, read in Ghidra on 2026-12-23): 0 puts it in the light
    /// manager's first list, which the renderer draws each frame and where the effects' lights go too; 1 puts it in a
    /// second list, read as light already baked into the map's irradiance volume, which is not drawn live. Every ported
    /// lamp had 1 (the bytes of Stormveil's lamps, all 216 of which are baked), so no DS3 lamp ever lit anything: x20
    /// strength, 160 added lamps and six of Makar's arena lamps moved in changed nothing in the slots (22-23 Dec
    /// tests), while the light manager held all of them (m45_01 184, m38_12 263, m45_00 44). Vanilla m39_20 has 79 live
    /// lamps and 114 baked ones; these are the bytes of a live one.
    /// </para>
    /// <para>
    /// A ported lamp is drawn live even where DS3 baked it: DS3 put those lamps' light into its lightmaps and light
    /// probes, and the port carries neither into the map pieces, so drawing them live is the only way their light (the
    /// blue fill of DS3's rooms) reaches the map. Once a map's pieces carry DS3's lightmaps, the lamps DS3 baked into
    /// them belong in the baked list again (<see cref="BakedLamp"/>), or their light counts twice.
    /// </para>
    /// </summary>
    public static readonly byte[] LiveLamp = [0, 1, 0, 0];

    /// <summary>The bake bytes of a baked lamp (every one of Stormveil's): kept in the second list and never drawn live.</summary>
    public static readonly byte[] BakedLamp = [1, 1, 0, 1];

    /// <summary>True when Elden Ring draws the lamp live (<see cref="LiveLamp"/>).</summary>
    public static bool IsLive(BTL.Light light) => light.UnkC0.Length > 0 && light.UnkC0[0] == 0;

    /// <summary>DS3 lamps whose first bake byte is set: the ones DS3 marked for its baked light.</summary>
    public static int Ds3Baked(IEnumerable<BTL.Light> ds3Lights) =>
        ds3Lights.Count(l => l.Type is BTL.LightType.Point or BTL.LightType.Spot && l.UnkC0.Length > 0 && l.UnkC0[0] != 0);

    /// <summary>
    /// Writes the DS3 map's lamps as the slot's light file, in the host file's version. Returns a line for the log.
    /// A map with no DS3 light file keeps the host's lights. A host with no light file of its own (m45_02, the
    /// colosseum map 3 stands on: up to 1.0.491 map 3 got no lamps at all) gets one in Elden Ring's format
    /// (<see cref="ErLightVersion"/>); that the game loads a light file for a map that ships none is unproven.
    /// <para>
    /// Only the map's own light file is ported: the first one, normally _0000. A DS3 map's further light files are
    /// the same lamps for another state of the map (m40's _0001 is the Untended Graves: 38 of its 41 lights sit on
    /// _0000's at the same strength, plus three "闇" (dark) variants), and DS3 loads one of them at a time. Up to
    /// 1.0.422 every file was written into one, so most lamps shone twice or more over each other.
    /// </para>
    /// <para>
    /// The lamps are moved by DS3's map offset (<see cref="MapNavmesh.MapOffset"/>): a light file is in the map's own
    /// space, like its collisions, while the ported layout keeps DS3's world space. Measured on DS3's files: m40's lamps
    /// sit a median 67 m from the nearest part as written and 3.8 m once moved (Firelink's interior lights were 175 m
    /// north-west of the shrine), m31's 184 m and 2.6 m; m30 has no offset.
    /// </para>
    /// <para>
    /// Their strengths are brought to Elden Ring's scale (<see cref="MapLampStrength"/>: the host's sun strength over
    /// DS3's, then no stronger than Elden Ring's own lamps). A host with no light file gets a new one.
    /// </para>
    /// </summary>
    public static string PortLights(PorterContext ctx, GameArchives ds3, GameArchives er, MapId ds3Id, MapId erId, MapId hostId,
        MSB3? ds3Msb = null)
    {
        var sources = Enumerable.Range(0, 10).Select(n => Ds3LightPath(ds3Id, n)).Where(ds3.Contains).ToList();
        if (sources.Count == 0)
            return "lamps: the DS3 map has no light file; the host's lights stay";

        var hostPath = ErLightPath(hostId);
        BTL? hostLights = null;
        DCX.CompressionInfo compression = MapTextures.EntryCompression;
        if (er.Contains(hostPath))
        {
            (var hostBytes, compression) = er.ReadWithCompression(hostPath);
            hostLights = BTL.Read(hostBytes);
        }
        var source = sources[0];
        var ds3Lights = BTL.Read(ds3.Read(source)).Lights;
        var offset = MapNavmesh.MapOffset(ds3Msb);
        var ported = Convert(ds3Lights, hostLights?.Version ?? ErLightVersion, hostLights?.LongOffsets ?? true, out var skipped, offset, OffsetDegrees(ds3Msb));
        // One DS3 light scale for every map (MapLightScale), not the map's own sun.
        float sunScale = MapLightScale.For(ds3, er, ds3Id).Light;
        var changes = ported.Lights.Select(l => MapLampStrength.Fit(l, sunScale)).OfType<MapLampStrength.Change>().ToList();
        var strengths = MapLampStrength.Describe(sunScale, changes, ported.Lights.Count);
        int ds3Baked = Ds3Baked(ds3Lights);
        var target = ctx.ModPath(MapPorter.ModParts(ErLightPath(erId)));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, DcxPack.Compress(ported.Write(), compression));
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return $"lamps: {ported.Lights.Count} DS3 lights ({ported.Lights.Count(l => l.Type == BTL.LightType.Point)} point, " +
               $"{ported.Lights.Count(l => l.Type == BTL.LightType.Spot)} spot) from {ItemText.Leaf(source)} " +
               (hostLights is null
                   ? $"written as a new light file (the host has none: {hostPath.TrimStart('/')})"
                   : $"replace the host's {hostLights.Lights.Count}") +
               $"; all drawn live ({ds3Baked} of them DS3 baked into its lightmaps, which the port doesn't carry)" +
               (skipped > 0 ? $"; {skipped} directional left out (the sun is the host's)" : "") +
               (sources.Count > 1 ? $"; {sources.Count - 1} light files of other map states left out ({string.Join(", ", sources.Skip(1).Select(ItemText.Leaf))})" : "") +
               (offset is null
                   ? "; the map has no map offset"
                   : string.Create(inv, $"; moved by DS3's map offset ({offset.Value.M41:0.#}, {offset.Value.M42:0.#}, {offset.Value.M43:0.#}, turned {OffsetDegrees(ds3Msb):0.#} degrees)")) +
               "; " + strengths;
    }

    /// <summary>The turn of DS3's map offset in degrees, 0 without one.</summary>
    public static float OffsetDegrees(MSB3? msb) =>
        msb?.Events.MapOffsets.FirstOrDefault(o => o.Position != Vector3.Zero || o.Degree != 0)?.Degree ?? 0;

    /// <summary>
    /// DS3 lights (file version 6) as an Elden Ring light file. What a lamp is (kind, colours, strength, reach,
    /// cone, place, flicker, sharpness) is DS3's. The fields Elden Ring's version adds, and the ones that hold one
    /// value in all 251 lights of Stormveil's and the colosseum's files but another in DS3, take Elden Ring's value,
    /// except the bake bytes: every lamp is written to be drawn live (<see cref="LiveLamp"/>).
    /// Directional lights are left out: the map's sun comes from the host's draw params. With <paramref name="offset"/>
    /// (DS3's map offset) each lamp is moved from the map's own space into the layout's, its yaw turned with it.
    /// </summary>
    public static BTL Convert(IEnumerable<BTL.Light> ds3Lights, int version, bool longOffsets, out int skipped,
        Matrix4x4? offset = null, float offsetDegrees = 0)
    {
        var btl = new BTL { Version = version, LongOffsets = longOffsets };
        skipped = 0;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in ds3Lights)
        {
            if (source.Type is not (BTL.LightType.Point or BTL.LightType.Spot))
            {
                skipped++;
                continue;
            }
            var light = source.Clone();
            // Two DS3 light files of one map can both hold a "light_000".
            var name = light.Name;
            for (int n = 2; !names.Add(name); n++)
                name = $"{light.Name}_{n}";
            light.Name = name;
            if (offset is { } m)
            {
                // Position into the layout's space; the yaw (radians) turns with the map.
                light.Position = Vector3.Transform(light.Position, m);
                var r = light.Rotation;
                float yaw = r.Y + offsetDegrees * MathF.PI / 180;
                yaw = MathF.IEEERemainder(yaw, 2 * MathF.PI);
                light.Rotation = new Vector3(r.X, yaw, r.Z);
            }
            bool spot = light.Type == BTL.LightType.Spot;
            light.Unk30 = 0;
            light.Unk54 = 0;
            light.Unk5C = -1;
            light.Unk64 = [0, 0, 0, 1];
            light.Unk68 = 0;
            light.Unk70 = 0;
            light.UnkA0 = [0, 0, 2, (byte)(spot ? 1 : 0)];
            light.UnkAC = 1;
            // Drawn live (LiveLamp): with the baked bytes Elden Ring never draws the lamp.
            light.UnkC0 = (byte[])LiveLamp.Clone();
            light.UnkC4 = 20;
            light.UnkC8 = 1;
            light.UnkCC = 1;
            light.UnkD0 = 0;
            light.UnkD4 = 0;
            light.UnkD8 = 0.2f;
            light.UnkDC = 0;
            light.UnkE0 = 0;
            light.UnkE4 = 1;
            btl.Lights.Add(light);
        }
        return btl;
    }
}
