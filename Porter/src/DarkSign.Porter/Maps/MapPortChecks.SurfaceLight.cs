using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for DS3's lightmaps (<see cref="MapSurfaceLight"/>): the decode and the points on a surface.</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> SurfaceLightChecks()
    {
        yield return ("lightmaps: DS3's scale, offset, HDR scale and atlas corners are read as DS3's shaders use them", SurfaceDecode);
        yield return ("lightmaps: points stand evenly on a placed mesh with the light of their own texel", SurfaceScatter);
        yield return ("lightmaps: Elden Ring reads each surface's own light back from the volume, in corners too, and the air keeps the probes'", SurfaceVolume);
        yield return ("lightmaps: a room without probes is lit from its surfaces", SurfaceRoom);
        yield return ("lightmaps: light from an atlas is turned by the map's offset, a piece's own lightmap isn't", SurfaceTurned);
        yield return ("lightmaps: surfaces and probes over a place's floors take that place's settings", SurfacePlaces);
        yield return ("sun shade: a wall shades by the side it shows the sun, and mask and geometry agree under DS3's sun", SunShade);
        yield return ("lightmaps: the turn that puts light in front of the surfaces it was baked on is found", SurfaceTurn);
    }

    private static void SurfaceDecode()
    {
        // Firelink Shrine's values (m40_00_0000), as its frame shows them: 1.2 x 0.6 / 0.8 / 1, offset 1.
        var gp = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        GPARAM.Param F(string name, float v) => P("Dominant Param  Dominant Sharpness " + name, GPARAM.ParamType.Float, v);
        gp.Groups.Add(G("Dominant Light", F("Offset", 1), F("RGB Scale", 1.2f), F("R Scale", 0.6f), F("G Scale", 0.8f), F("B Scale", 1)));
        var decode = MapSurfaceLight.DecodeOf(gp);
        Expect(Vector3.Distance(decode.Scale, new Vector3(0.72f, 0.96f, 1.2f)) < 1e-5f && decode.Offset == 1, $"Firelink: {decode}");
        Expect(MapSurfaceLight.DecodeOf(new GPARAM { Game = GPARAM.GPGame.DarkSouls3 }) == MapSurfaceLight.Decode.Plain, "a map without the group: plain numbers");
        var t = new TPF.Texture { FloatStruct = new TPF.FloatStruct { Unk00 = MapSurfaceLight.HdrScaleBlock, Values = [0.5f, 0.25f, 2] } };
        Expect(MapSurfaceLight.HdrScale(t) == new Vector3(0.5f, 0.25f, 2) && MapSurfaceLight.HdrScale(new TPF.Texture()) is null, "the HDR scale is the entry's float block 1020");

        var btab = new BTAB { Entries = [] };
        btab.Entries.Add(new BTAB.Entry { PartName = "m000110_1000", MaterialName = "stone", AtlasID = 1, UVOffset = new Vector2(0.5f, 0), UVScale = new Vector2(0.25f) });
        btab.Entries.Add(new BTAB.Entry { PartName = "m000110_1000", MaterialName = "moss", AtlasID = 2, UVOffset = new Vector2(0, 0.5f), UVScale = new Vector2(0.25f) });
        btab.Entries.Add(new BTAB.Entry { PartName = "m000110_1001", MaterialName = "stone", AtlasID = 3 });
        var corners = new MapSurfaceLight.Corners(btab);
        Expect(corners.Of("M000110_1000", "Moss")?.AtlasID == 2 && corners.Of("m000110_1000", "other") is null && corners.Of("m000110_1001", "other")?.AtlasID == 3
               && corners.Of("m000111_1000", "stone") is null, "each placement's material takes its own corner of the atlas");
    }

    private static (FLVER2.Mesh Mesh, MapSurfaceLight.Image Light, MapSurfaceLight.Image Direction) LitQuad()
    {
        // A 10 x 10 m floor whose second UV runs 0 to 1; the lightmap's left half is bright, its right half black.
        var mesh = new FLVER2.Mesh();
        foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) })
            mesh.Vertices.Add(new FLVER.Vertex { Positions = [new Vector3(c.X * 10, 0, c.Y * 10)], Normals = [Vector3.UnitY], UVs = [Vector3.Zero, new Vector3(c, 0)] });
        mesh.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, true, 0, [0, 1, 2, 0, 2, 3]));
        var first = Enumerable.Range(0, 64).Select(i => i % 8 < 4 ? new ColorRgba32(128, 128, 128, 255) : new ColorRgba32(0, 0, 0, 0)).ToArray();
        // Straight up: (0.5, 1, 0.5).
        var second = Enumerable.Repeat(new ColorRgba32(128, 255, 128, 51), 64).ToArray();
        return (mesh, new MapSurfaceLight.Image(first, 8, 8, new Vector3(2, 2, 2), false), new MapSurfaceLight.Image(second, 8, 8, Vector3.One, false));
    }

    private static void SurfaceScatter()
    {
        var (mesh, light, direction) = LitQuad();
        var points = new List<MapSurfaceLight.Point>();
        // Twice as large, moved by 100 m: 400 m2 at one point per 2 m2.
        MapSurfaceLight.Scatter(mesh, Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(100, 5, 0), 7, light, direction, Vector2.Zero, Vector2.One, _ => 2, points);
        Expect(Math.Abs(points.Count - 200) <= 1 && points.All(p => MathF.Abs(p.Position.Y - 5) < 1e-3f && p.Position.X is >= 100 and <= 120 && Vector3.Distance(p.Normal, Vector3.UnitY) < 1e-3f && p.Part == 7),
            $"{points.Count} points for 400 m2 at 2 m2 each");
        foreach (var x in new[] { 100, 110 })
            foreach (var z in new[] { 0, 10 })
                Expect(points.Count(p => p.Position.X >= x && p.Position.X < x + 10 && p.Position.Z >= z && p.Position.Z < z + 10) is >= 45 and <= 55, "spread evenly over the quarters");
        // 0.5 squared x the HDR scale 2.
        Expect(points.Where(p => p.Position.X is > 102 and < 108).All(p => MathF.Abs(p.Light.X - 0.504f) < 0.002f && p.SunMask == 1)
               && points.Where(p => p.Position.X is > 112 and < 118).All(p => p.Light == Vector3.Zero && p.SunMask == 0), "each point has its own texel's light, squared, times the HDR scale");
        var lit = points.First(p => p.Light.X > 0.4f);
        var (l, s) = lit.Decoded(new MapSurfaceLight.Decode(new Vector3(1, 0.5f, 1), 0.3f));
        Expect(MathF.Abs(s - 0.5f) < 1e-4f && MathF.Abs(l.Y / l.X - 0.5f) < 1e-4f && lit.Direction.Y > 0.99f, $"sharpness 0.2 + offset 0.3 ({s}), the map's colour, light from above");
        // One corner whose place in the lightmap is no number: the other triangle's points alone are left, all of them with a light.
        var (broken, _, _) = LitQuad();
        broken.Vertices[1].UVs[1] = new Vector3(float.NaN, 0, 0);
        var kept = new List<MapSurfaceLight.Point>();
        MapSurfaceLight.Scatter(broken, Matrix4x4.CreateScale(2), 7, light, direction, Vector2.Zero, Vector2.One, _ => 2, kept);
        Expect(kept.Count is > 90 and < 110 && kept.All(p => float.IsFinite(p.Light.X) && float.IsFinite(p.SunMask)), $"{kept.Count} points beside a broken corner");
        // A placement lit from the atlas's right half sees only black.
        Expect(points.All(p => !p.Atlas), "its own lightmap");
        points.Clear();
        MapSurfaceLight.Scatter(mesh, Matrix4x4.Identity, 0, light, direction, new Vector2(0.6f, 0), new Vector2(0.3f, 1), _ => 1, points, true);
        Expect(points.Count > 90 && points.All(p => p.Light == Vector3.Zero && p.Atlas), "the atlas corner moves and scales the lightmap UV");
    }

    private static void SunShade()
    {
        // A sun 45 degrees up over +x: a 4 m wall at x = 0 shades the ground from x = 0 back to x = -4.
        var angle = new Vector2(-MathF.PI / 4, MathF.PI / 2);
        var sun = MapSunShade.ToSun(angle);
        Expect(Vector3.Distance(sun, new Vector3(MathF.Sqrt(0.5f), MathF.Sqrt(0.5f), 0)) < 1e-5f, $"{sun}");
        FLVER2 Wall(Vector3 normal, string mtd, bool cull)
        {
            var flver = new FLVER2();
            flver.Materials.Add(new FLVER2.Material("wall", mtd, 0));
            var mesh = new FLVER2.Mesh { MaterialIndex = 0 };
            foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) })
                mesh.Vertices.Add(new FLVER.Vertex { Positions = [new Vector3(0, c.Y * 4, c.X * 20)], Normals = [normal], UVs = [Vector3.Zero] });
            mesh.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, cull, 0, [0, 1, 2, 0, 2, 3]));
            flver.Meshes.Add(mesh);
            return flver;
        }
        var ground = Enumerable.Range(0, 2000).Select(i => new Vector3(-10 + i % 50 * 0.4f, 0, i / 50 * 0.5f)).ToList();
        int By(Vector3 at, FLVER2 wall, bool only = false, bool big = false)
        {
            var view = new MapSunShade(sun, ground, 0.25f, 1_000_000);
            foreach (var face in MapSunShade.Faces(wall, Matrix4x4.Identity, only, big))
                view.Draw(face);
            return view.ShadedBy(at, Vector3.UnitY);
        }
        static int Bit(MapSunShade.Caster k) => 1 << (int)k;
        var behind = new Vector3(-2, 0, 10);
        Expect(By(behind, Wall(Vector3.UnitX, "M[ARSN]_l.mtd", true)) == Bit(MapSunShade.Caster.Front) && By(behind, Wall(-Vector3.UnitX, "M[ARSN]_l.mtd", true)) == Bit(MapSunShade.Caster.Back), "a wall drawn towards the sun, and one drawn away from it");
        Expect(By(behind, Wall(Vector3.UnitX, "M[ARSN]_l.mtd", false)) == (Bit(MapSunShade.Caster.Front) | Bit(MapSunShade.Caster.Back)) && By(behind, Wall(Vector3.UnitX, "M[ARSN]_l_e.mtd", true)) == Bit(MapSunShade.Caster.Cut)
               && By(behind, Wall(Vector3.UnitX, "M[ARSN]_l.mtd", true), only: true) == Bit(MapSunShade.Caster.Only) && By(behind, Wall(Vector3.UnitX, "M[ARSN]_l.mtd", true), big: true) == Bit(MapSunShade.Caster.Big)
               && By(behind, Wall(Vector3.UnitX, "M[A]_NoLight.mtd", true)) == 0, "two-sided, alpha-tested, shadow-only, large and unlit ones");
        Expect(By(new(-5, 0, 10), Wall(Vector3.UnitX, "M[ARSN]_l.mtd", true)) == 0 && By(new(2, 0, 10), Wall(Vector3.UnitX, "M[ARSN]_l.mtd", true)) == 0, "past the shade and before the wall");

        // The ground's own mask from that sun: the agreement is whole there, and not for a sun a quarter turn on.
        var points = ground.Where(p => p.X is < -4.5f or > -3.5f and < -0.5f or > 0.5f).Select(p => new MapSurfaceLight.Point(p, Vector3.UnitY, Vector3.Zero, Vector3.UnitY, 0, p.X is > -4 and < 0 ? 0 : 1, 1, 0)).ToList();
        double Agree(float turn)
        {
            var view = new MapSunShade(MapSunShade.ToSun(angle with { Y = angle.Y + turn }), ground, 0.25f, 1_000_000);
            foreach (var face in MapSunShade.Faces(Wall(Vector3.UnitX, "M[ARSN]_l.mtd", false), Matrix4x4.Identity, false, false))
                view.Draw(face);
            return MapSunShadeDiag.Agree(view, points);
        }
        Expect(Agree(0) > 0.98 && Agree(MathF.PI / 2) < 0.6 && Agree(MathF.PI) < 0.55, $"{Agree(0):0.00} {Agree(MathF.PI / 2):0.00} {Agree(MathF.PI):0.00}");
        var seen = new[] { new MapSunShadeDiag.Seen(2, 0, 0, 0, default), new MapSunShadeDiag.Seen(1, 1, Bit(MapSunShade.Caster.Front), 0, default), new MapSunShadeDiag.Seen(1, 0.5f, Bit(MapSunShade.Caster.Back), 0, default) };
        Expect(MapSunShadeDiag.Sum(seen, [MapSunShade.Caster.Front]) == (4, 1.5, 2.5, 1) && MapSunShadeDiag.Sum(seen, [MapSunShade.Caster.Front, MapSunShade.Caster.Back]) == (4, 1.5, 2, 1.5), "sun too much and too little");

        // The wall as the ground's spots see it: 2 m behind it the line to the sun meets it 2.83 m on; past its shade nothing.
        var rays = new MapSunShadeDiag.Rays(sun);
        rays.Add(new(-2, 0, 10), Vector3.UnitY);
        rays.Add(new(-9, 0, 10), Vector3.UnitY);
        foreach (var face in MapSunShade.Faces(Wall(Vector3.UnitX, "M[ARSN]_l.mtd", true), Matrix4x4.Identity, false, false))
            rays.Take("wall", 10, face);
        Expect(rays.Text(0, 1).Contains("up to 10 m 100.0%") && rays.Text(0, 1).Contains("wall 100.0% at 3 m") && rays.Text(1, 1).Contains("none 100.0%"), rays.Text(0, 2));

        // Two walls ahead at heading 90 (along -x): the nearer covers the farther's middle; one turned away isn't seen.
        List<MapSurfaceLight.Point> Card(float x, float half, Vector3 normal, int part) => [.. Enumerable.Range(0, 1600).Select(i =>
            new MapSurfaceLight.Point(new Vector3(x, 2 + (i / 40 / 39f * 2 - 1) * half, (i % 40 / 39f * 2 - 1) * half + (part == 1 ? 1 : 0)), normal, Vector3.Zero, Vector3.UnitY, 0, 1, half * half / 400, part))];
        List<MapSurfaceLight.Point> cards = [.. Card(-20, 6, Vector3.UnitX, 0), .. Card(-10, 1, Vector3.UnitX, 1), .. Card(-5, 6, -Vector3.UnitX, 2)];
        var dots = MapSunShadeDiag.Dots(cards, Vector3.Zero, MathF.PI / 2, 160, 90);
        int At(int x, int y) => dots[y * 160 + x] is var o && o < 0 ? -1 : cards[o].Part;
        Expect(!dots.Any(o => o >= 0 && cards[o].Part == 2) && At(80, 20) == 0 && Enumerable.Range(0, 160).Any(x => At(x, 45) == 1), "near over far, no backs");
        double middle = Enumerable.Range(0, 160).Where(x => At(x, 45) == 1).Average();
        Expect(middle > 82, $"looking west (along -x), north (+z) is on the right ({middle:0})");
    }

    private static void SurfaceTurn()
    {
        // Walls facing every way, each lit by light stored 28 degrees off (Firelink's map offset) and scattered by up to 60 degrees.
        var stored = Matrix4x4.CreateRotationY(-28 * MathF.PI / 180);
        var random = new Random(1);
        var points = Enumerable.Range(0, 2000).Select(i =>
        {
            var n = Vector3.TransformNormal(Vector3.UnitZ, Matrix4x4.CreateRotationY(i * 0.7f));
            var d = Vector3.TransformNormal(n, Matrix4x4.CreateRotationY((float)(random.NextDouble() * 2 - 1) * MathF.PI / 3));
            return (n, Vector3.TransformNormal(d, stored));
        }).ToList();
        var (degrees, leaning) = MapSurfaceLightDiag.Turn(points);
        Expect(MathF.Abs(degrees - 28) < 3 && leaning is > 0.7f and < 0.95f, $"found {degrees:0.0} degrees, leaning {leaning:0.00}");
    }

    private static void SurfaceTurned()
    {
        // Firelink's offset: DS3 turns the light of placements in an atlas by it, a piece's own lightmap not at all.
        var point = new MapSurfaceLight.Point(Vector3.Zero, Vector3.UnitZ, Vector3.One, Vector3.UnitZ * 0.8f, 0, 0, 1, 3);
        var offset = Matrix4x4.CreateRotationY(28 * MathF.PI / 180) * Matrix4x4.CreateTranslation(10, 20, 30);
        var lit = MapSurfaceLight.Light([point, point with { Part = 4, Atlas = true }], new MapSurfaceLight.Decode(Vector3.One, 1), offset, out int turned);
        Expect(turned == 1 && Vector3.Distance(lit[0].Directed, Vector3.UnitZ) < 1e-5f
               && Vector3.Distance(lit[1].Directed, new Vector3(MathF.Sin(28 * MathF.PI / 180), 0, MathF.Cos(28 * MathF.PI / 180))) < 1e-5f, $"{turned} turned: {lit[0].Directed}, {lit[1].Directed}");
        lit = MapSurfaceLight.Light([point with { Atlas = true }], MapSurfaceLight.Decode.Plain, null, out turned);
        Expect(turned == 0 && lit[0].Directed == Vector3.Zero && lit[0].Even == 1, "a map without an offset turns nothing");
    }

    private static void SurfacePlaces()
    {
        // Archdragon Peak's numbers: 0.9 with offset 0.85, its place 1 0.1 with 0.01 and here a darker exposure and half the probes.
        GPARAM File(float exposure, float scale, float offset, float sh)
        {
            var g = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
            GPARAM.Param F(string name, float v) => P("Dominant Param  " + name, GPARAM.ParamType.Float, v);
            g.Groups.Add(G("Dominant Light", F("Dominant Sharpness RGB Scale", scale), F("Dominant Sharpness Offset", offset), F("SH Color Scale", sh)));
            g.Groups.Add(G("Tone Map", P("Yebis-ToneMapExposure", GPARAM.ParamType.Float, exposure)));
            return g;
        }
        var map = File(2.4f, 0.9f, 0.85f, 1);
        Expect(MapLightPlaces.Of(2, map, File(2.4f, 0.9f, 0.85f, 1), null) is null, "a place with the map's own values is none");
        var place = MapLightPlaces.Of(1, map, File(1.2f, 0.1f, 0.01f, 0.5f), null)!.Value;
        Expect(MathF.Abs(place.Light - 0.5f) < 1e-4f && MathF.Abs(place.Probes - 0.25f) < 1e-4f && place.Decode.Offset == 0.01f, $"{place}");

        // Two floors side by side at y 0, the place's from x 0 on; the map's own passes under it at y -8.
        static IReadOnlyList<(Vector3, Vector3, Vector3)> Floor(float x0, float x1, float y) =>
            [(new(x0, y, 0), new(x1, y, 0), new(x1, y, 40)), (new(x0, y, 0), new(x1, y, 40), new(x0, y, 40))];
        var places = new MapLightPlaces([place], [(0, Floor(-40, 0, 0)), (1, Floor(0, 40, 0)), (0, Floor(0, 40, -8))]);
        Expect(places.At(new(20, 0, 20), Vector3.UnitY)?.Sub == 1 && places.At(new(20, 12, 20), -Vector3.UnitY)?.Sub == 1, "the place's floor and the ceiling over it");
        Expect(places.At(new(-20, 0, 20), Vector3.UnitY) is null && places.At(new(20, -8, 20), Vector3.UnitY) is null && places.At(new(20, -2, 20), -Vector3.UnitY) is null, "the map's floors beside and below it");
        Expect(places.At(new(0, 3, 20), Vector3.UnitX * 2)?.Sub == 1 && places.At(new(0, 3, 20), Vector3.UnitX * -2) is null, "a wall belongs to the room it faces");
        Expect(places.At(new(43, 1, 20))?.Sub == 1 && places.At(new(60, 1, 20)) is null, "a spot past the floor's edge takes the nearest floor, far from any the map's");
        var copied = new MapLightPlaces([place], [(0, Floor(0, 40, 0)), (1, Floor(0, 40, 0))]);
        Expect(copied.At(new(20, 1, 20))?.Sub == 1, "a floor lying on another that names no place");
        // A tile smaller than a cell still counts.
        var small = new MapLightPlaces([place], [(1, [(new(0.1f, 0, 0.1f), new(0.3f, 0, 0.1f), new(0.1f, 0, 0.3f))])]);
        Expect(small.At(new(0.2f, 1, 0.2f))?.Sub == 1, "a floor of small triangles");

        var point = new MapSurfaceLight.Point(new(20, 0, 20), Vector3.UnitY, Vector3.One, Vector3.UnitY, 0.19f, 0, 1, 0);
        var lit = MapSurfaceLight.Light([point, point with { Position = new(-20, 0, 20) }], MapSurfaceLight.DecodeOf(map), null, out _, places);
        Expect(MathF.Abs(lit[0].Light.X - 0.05f) < 1e-5f && MathF.Abs(lit[0].Even - 0.8f) < 1e-4f && MathF.Abs(lit[1].Light.X - 0.9f) < 1e-5f && lit[1].Even == 0,
            $"each by its own place's numbers: {lit[0]}, {lit[1]}");
    }

    /// <summary>A floor (y = 0, x and z -10 to 10) lit 1 from above and a wall (x = -10, facing +x) lit 0.1 evenly.</summary>
    private static List<MapSurfaceLight.Lit> Corner()
    {
        var points = new List<MapSurfaceLight.Lit>();
        for (float a = -9.75f; a < 10; a += 0.5f)
            for (float b = -9.75f; b < 10; b += 0.5f)
            {
                points.Add(new(new Vector3(a, 0, b), Vector3.UnitY, new Vector3(1, 0.5f, 0.25f), 0, Vector3.UnitY, 0.25f));
                points.Add(new(new Vector3(-10, b + 10, a), Vector3.UnitX, new Vector3(0.1f), 1, Vector3.Zero, 0.25f));
            }
        return points;
    }

    /// <summary>The light Elden Ring puts on a surface: the volume read one texel off it, max(n . XYZ + W, 0).</summary>
    private static Vector3 ReadVolume(float[] field, Vector3 position, Vector3 normal, Vector3 origin, Vector3 texel, int w, int h, int d)
    {
        var at = (position - origin) / texel + normal - new Vector3(0.5f);
        int x0 = (int)MathF.Floor(at.X), y0 = (int)MathF.Floor(at.Y), z0 = (int)MathF.Floor(at.Z);
        var result = Vector3.Zero;
        for (int ch = 0; ch < 3; ch++)
        {
            float sum = 0;
            for (int c = 0; c < 8; c++)
            {
                int x = Math.Clamp(x0 + (c & 1), 0, w - 1), y = Math.Clamp(y0 + (c >> 1 & 1), 0, h - 1), z = Math.Clamp(z0 + (c >> 2), 0, d - 1);
                float part = ((c & 1) == 0 ? 1 - (at.X - x0) : at.X - x0) * ((c & 2) == 0 ? 1 - (at.Y - y0) : at.Y - y0) * ((c & 4) == 0 ? 1 - (at.Z - z0) : at.Z - z0);
                int o = ((z * h + y) * w + x) * 12 + ch;
                sum += part * (field[o] + normal.X * field[o + 3] + normal.Y * field[o + 6] + normal.Z * field[o + 9]);
            }
            result[ch] = MathF.Max(sum, 0);
        }
        return result;
    }

    private static void SurfaceVolume()
    {
        const int n = 16;
        var origin = new Vector3(-12, -4, -12);
        var texel = new Vector3(1.5f);
        var field = new float[n * n * n * 12];
        for (int i = 0; i < field.Length; i += 12)
            field[i] = field[i + 1] = field[i + 2] = 0.02f;
        int laid = LightVolumeMath.LaySurfaces(field, Corner(), Matrix4x4.Identity, origin, texel, n, n, n, 2);
        Expect(laid is > 300 and < 1200, $"{laid} texels lit");
        var floor = ReadVolume(field, new Vector3(3, 0, 1), Vector3.UnitY, origin, texel, n, n, n);
        Expect(Vector3.Distance(floor, new Vector3(2, 1, 0.5f)) < 0.05f, $"the open floor gets its own light, in its own colour, at the scale ({floor})");
        var wall = ReadVolume(field, new Vector3(-10, 8, 1), Vector3.UnitX, origin, texel, n, n, n);
        Expect(MathF.Abs(wall.X - 0.2f) < 0.01f, $"the wall gets its own ({wall})");
        var foot = ReadVolume(field, new Vector3(-8.6f, 0, 1), Vector3.UnitY, origin, texel, n, n, n);
        var low = ReadVolume(field, new Vector3(-10, 1.4f, 1), Vector3.UnitX, origin, texel, n, n, n);
        Expect(MathF.Abs(foot.X - 2) < 0.3f && MathF.Abs(low.X - 0.2f) < 0.15f, $"in the corner, where both read the same texels, too: floor {foot.X:0.00}, wall {low.X:0.00}");
        var air = ReadVolume(field, new Vector3(3, 9, 1), Vector3.UnitY, origin, texel, n, n, n);
        Expect(MathF.Abs(air.X - 0.02f) < 1e-4f, $"the open air keeps the probes' light ({air})");
    }

    private static void SurfaceRoom()
    {
        // The corner as a room turned a quarter: its box's axes turn, its light stays the map's.
        var area = new MapLightAreas.Area(104, new Vector3(0, -2, 0), new Vector3(0, 90, 0), new Vector3(24, 24, 24), 5, -1, null);
        Expect(MapLightAreas.Bake(area, [], 0.01f, 800) is null, "nothing to light it with: no volume");
        var room = MapLightAreas.Bake(area, [], 0.01f, 800, new MapSurfaceLight.Surfaces(Corner(), 0.3f));
        Expect(room is not null, "surfaces alone give a room its volume");
        var level = room!.Levels["high"];
        var texel = new Vector3(area.Size.X / level.W, area.Size.Y / level.H, area.Size.Z / level.D);
        var volumes = "WXYZ".Select(c => MapLightDiag.DecodeVolume(MapBakedLight.VolumeDds(HostVolumeDds(1, 2, 3, 4), level.W, level.H, level.D, level.Bc7[c]))!.Value).ToArray();
        float Light(Vector3 position, Vector3 normal)
        {
            var toLocal = MapLightAreas.ToLocal(area.Position, area.Rotation);
            var at = (Vector3.Transform(position, toLocal) - room.Min) / texel + Vector3.TransformNormal(normal, toLocal);
            float C(int k)
            {
                var p = volumes[k].At((int)at.X, (int)at.Y, (int)at.Z);
                return MapBakedLight.Decode(p.r, p.a);
            }
            return MathF.Max(C(0) + normal.X * C(1) + normal.Y * C(2) + normal.Z * C(3), 0);
        }
        Expect(MathF.Abs(Light(new Vector3(4, 0, -5), Vector3.UnitY) - 0.3f) < 0.03f && MathF.Abs(Light(new Vector3(-10, 9, -5), Vector3.UnitX) - 0.03f) < 0.005f,
            $"floor {Light(new Vector3(4, 0, -5), Vector3.UnitY):0.000}, wall {Light(new Vector3(-10, 9, -5), Vector3.UnitX):0.000}");
    }
}
