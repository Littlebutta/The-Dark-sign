using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Offline checks for the 1.0.307 playtest's map 2: DS3's low-detail stand-ins drawn over the detailed pieces, and
/// the colosseum's red fog and colour grading over DS3's maps.
/// </summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> AtmosphereChecks()
    {
        yield return ("stand-ins: a skyline piece keeps the surface nothing else stands on, and the part over detail is cut from its model", StandInTrim);
        yield return ("stand-ins: a low-detail piece over detailed pieces it is never drawn with is left out; one with nothing under it stays", StandIns);
        yield return ("far views: a low-detail copy of an area with ordinary textures, drawn only from a lookout, is left out; the sky dome, a building shell and a piece drawn with most of what it covers stay", FarViews);
        yield return ("atmosphere: the slot's gparam takes DS3's sun and fog, no colour grading", Atmosphere);
        yield return ("atmosphere: the picture's edges darken as DS3's do", PictureEdges);
        yield return ("atmosphere: bright things glow as DS3's do", BrightGlow);
        yield return ("atmosphere: the sun and the moon throw DS3's rays", SkyRays);
        yield return ("atmosphere: far views and skies aren't blurred", NoLensBlur);
        yield return ("atmosphere: corners are shaded with DS3's numbers, where the map's file leaves them to the game's shared one", CornerShading);
        yield return ("atmosphere: the sun's direction turns with DS3's map offset, like the map's lamps and baked light", SunTurned);
        yield return ("light sets: every part names DS3's set (a character without one stands in its floor's), and the draw params write each of them with DS3's lights", LightSets);
        yield return ("light sets: set 0, every set a map piece names and DS3's places carry DS3's own sun, second and local lights on the map's light scale, each once", Ds3OwnLights);
        yield return ("places: a DS3 place file is its base file with the variant's values over it (Midir's cave kept no light set 2 and drew black)", PlaceMerge);
    }

    private static void CornerShading()
    {
        const string offset = "SSAO - Edit-Ver2 AO Offset", samples = "SSAO - Edit-Ver2 Sample Offset", normal = "SSAO - Edit-UseNormal", own = "SSAO - Elden Ring's own";
        static GPARAM Draw(params (string Name, GPARAM.ParamType Type, object Value)[] values)
        {
            var g = new GPARAM { Game = GPARAM.GPGame.Sekiro };
            g.Groups.Add(new GPARAM.Group("Tone Map", "Tone Map"));
            var group = new GPARAM.Group("SSAO Editor", "SSAO");
            foreach (var (name, type, value) in values)
            {
                var p = new GPARAM.Param(name, name, type);
                p.Values.Add(value);
                p.ValueIDs.Add(0);
                group.Params.Add(p);
            }
            g.Groups.Add(group);
            g.Unk3s.Add(new GPARAM.Unk3(1) { ValueIDs = values.Length > 0 ? [0] : [] });
            return g;
        }
        var bases = new MapCornerShading.Bases(
            Draw((samples, GPARAM.ParamType.Float, 5f), (offset, GPARAM.ParamType.Float, -0.25f), (normal, GPARAM.ParamType.BoolA, true), (own, GPARAM.ParamType.Float, 7f)),
            Draw((samples, GPARAM.ParamType.Float, 1.5f), (offset, GPARAM.ParamType.Float, 0f), (normal, GPARAM.ParamType.BoolA, true)));
        object? Value(GPARAM g, string name) => MapLightSets.ValueOf(MapAtmosphere.Group(g, "SSAO"), name, 0);
        var slot = Draw();
        var note = MapCornerShading.Apply(slot, Draw(), bases);
        Expect(Value(slot, samples) is 1.5f && Value(slot, offset) is 0f && Value(slot, normal) is true && Value(slot, own) is 7f && slot.Unk3s[0].ValueIDs.SequenceEqual([0]),
            $"an empty group takes Elden Ring's layout and DS3's shared numbers ({note})");
        Expect(note == "corner shading: DS3's (Sample Offset 1.5, AO Offset 0)", note);
        MapCornerShading.Apply(slot, Draw((samples, GPARAM.ParamType.Float, 3f)), bases);
        Expect(Value(slot, samples) is 3f && Value(slot, offset) is 0f, "a DS3 map's own number comes before the shared one");
        Expect(Value(bases.EldenRing, samples) is 5f, "Elden Ring's shared file is left as it is");
        var untouched = Draw();
        Expect(MapCornerShading.Apply(untouched, Draw(), null).Contains("mapbase.gparam wasn't found") && MapAtmosphere.Group(untouched, "SSAO")!.Params.Count == 0
               && MapCornerShading.Apply(new GPARAM(), Draw(), bases).Contains("no place for it"), "without the files or the group nothing is written, and the log says so");
    }

    private static void PictureEdges()
    {
        double corner = Math.Sqrt(1 + MapVignette.Side * MapVignette.Side);
        foreach (var power in new[] { 0.2f, 0.3f, 0.35f, 0.4f })
        {
            float er = MapVignette.PowerFor(power);
            double gap = Enumerable.Range(0, 101).Max(i => Math.Abs(MapVignette.Ds3(power, corner * i / 100) - MapVignette.EldenRing(er, MapVignette.Range, corner * i / 100)));
            Expect(gap < 0.007 && Math.Abs(MapVignette.Ds3(power, MapVignette.Side) - MapVignette.EldenRing(er, MapVignette.Range, MapVignette.Side)) < 1e-6,
                $"DS3's power {power} as Elden Ring's {er}: within {gap:0.0000} of the light everywhere, equal at the side edges");
        }
        Expect(MapVignette.PowerFor(0) == 0 && MapVignette.EldenRing(0, MapVignette.Range, corner) == 1, "no darkening where DS3 has none");
        // The light reference's own numbers, at the port's lens (tan 0.5225): nothing on the screen, as its even fog shows.
        Expect(MapVignette.EldenRing(0.4, 0.6, corner * 0.5225) == 1, "Elden Ring's formula agrees with the port's flat frames");

        static GPARAM.Param F(string name, params object[] values)
        {
            var p = new GPARAM.Param(name, name, GPARAM.ParamType.Float);
            for (int i = 0; i < values.Length; i++)
            {
                p.ValueIDs.Add(i * 10);
                p.Values.Add(values[i]);
            }
            return p;
        }
        static GPARAM Draw(params GPARAM.Param[] tone)
        {
            var g = new GPARAM();
            var group = new GPARAM.Group("Tone Map", "Tone Map");
            group.Params.AddRange(tone);
            g.Groups.Add(group);
            return g;
        }
        var slot = Draw(F("GS Presents - Vignetting Power", 0.4f, 0.2f), F("GS Presents - Vignetting Range", 0.6f), F("GS Presents - Vignetting Shape", 0.2f), F("GS Presents - Vignetting Fov Dependence", 1f));
        var note = MapVignette.Apply(slot, Draw(F("Yebis-Vignette Power", 0.35f)));
        var now = slot.Groups[0].Params.SelectMany(p => p.Values).Cast<float>().ToList();
        Expect(now.SequenceEqual([MapVignette.PowerFor(0.35f), MapVignette.PowerFor(0.35f), 2f, 0f, 0f]) && note!.Contains("side edges 76"), $"every value of the slot is DS3's: {string.Join(" ", now)} ({note})");
        Expect(MapVignette.Apply(slot, Draw()) == "picture edges: as bright as the middle, as in DS3" && (float)slot.Groups[0].Params[0].Values[0] == 0, "none without DS3's number");
        Expect(MapVignette.Apply(new GPARAM(), Draw()) is null && MapVignette.Apply(Draw(), Draw()) is null, "draw params without the numbers are left alone");
    }

    private static void BrightGlow()
    {
        static GPARAM.Param P(string name, GPARAM.ParamType type, object value, params int[] ids)
        {
            var p = new GPARAM.Param(name, name, type) { TimeOfDay = [.. ids.Select(_ => 0f)] };
            p.ValueIDs.AddRange(ids);
            p.Values.AddRange(ids.Select(_ => value));
            return p;
        }
        static GPARAM Draw(params (string Long, string Short, GPARAM.Param[] Params)[] groups)
        {
            var g = new GPARAM { Game = GPARAM.GPGame.Sekiro };
            foreach (var (name, shortName, ps) in groups)
            {
                g.Unk3s.Add(new GPARAM.Unk3(g.Groups.Count) { ValueIDs = [.. ps.SelectMany(p => p.ValueIDs).Distinct()] });
                var group = new GPARAM.Group(name, shortName);
                group.Params.AddRange(ps);
                g.Groups.Add(group);
            }
            return g;
        }
        // The High Wall's and Irithyll's numbers.
        static GPARAM Ds3(float luminance, float threshold, int levels, float radius, float contrast) => Draw(
            ("Bloom[Yebis]", "Bloom", [P("Yebis-GlareLuminance", GPARAM.ParamType.Float, luminance, 0), P("Yebis-GlareThreshold", GPARAM.ParamType.Float, threshold, 0),
                P("Yebis-GlareNumLevels", GPARAM.ParamType.IntA, levels, 0), P("Yebis-GlareBloomGaussianRadiusScale", GPARAM.ParamType.Float, radius, 0)]),
            ("Tone Map[Yebis]", "Tone Map", [P("Yebis-FilmicContrast", GPARAM.ParamType.Float, contrast, 0)]));
        var wall = MapBloom.For(Ds3(6, 0.3f, 8, 1.5f, 0.15f))!.Value;
        var irithyll = MapBloom.For(Ds3(3, 0.5f, 6, 0.5f, 0.3f))!.Value;
        Expect(Math.Abs(wall.Strength - 0.928) < 0.001 && Math.Abs(wall.Threshold - 0.366) < 0.001 && wall.Radius == 1.5f, $"the High Wall's glow: {wall}");
        Expect(Math.Abs(irithyll.Strength - 0.348) < 0.001 && Math.Abs(irithyll.Threshold - 0.59) < 0.001 && irithyll.Radius == 0.5f, $"Irithyll's glow: {irithyll}");

        var slot = Draw(("Tone Map[Yebis]", "Tone Map", [P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 1.4f, 0, 10)]), ("Bloom[Yebis]", "Bloom", []));
        var note = MapBloom.Apply(slot, Ds3(6, 0.3f, 8, 1.5f, 0.15f));
        MapBloom.Apply(slot, Ds3(6, 0.3f, 8, 1.5f, 0.15f));
        var back = GPARAM.Read(slot.Write());
        var bloom = MapAtmosphere.Group(back, "Bloom")!;
        var ids = back.Unk3s.Single(u => u.GroupIndex == back.Groups.IndexOf(bloom)).ValueIDs;
        Expect(bloom.Params.Count == 9 && ids.SequenceEqual([0, 10]) && bloom.Params.All(p => p.ValueIDs.SequenceEqual([0, 10]) && p.Values.Distinct().Count() == 1),
            $"nine values, once each, for every value ID of the tone curve: {bloom.Params.Count}, IDs {string.Join(" ", ids)}");
        var values = bloom.Params.Select(p => Convert.ToDouble(p.Values[0])).ToList();
        Expect(values.Zip([1, 8, wall.Strength, wall.Threshold, 1, 1.5, 0, 1, 0.8]).All(v => Math.Abs(v.First - v.Second) < 1e-5) && note!.Contains("strength 0.928"),
            $"DS3's glow after a write and a read: {string.Join(" ", values)} ({note})");
        Expect(MapBloom.Apply(slot, Draw()) == "glow: none, as in DS3" && Convert.ToInt32(MapAtmosphere.Group(slot, "Bloom")!.Params[0].Values[0]) == 0, "none without DS3's numbers");
        Expect(MapBloom.Apply(Draw(("Bloom[Yebis]", "Bloom", [])), Ds3(6, 0.3f, 8, 1.5f, 0.15f)) is null && MapBloom.Apply(new GPARAM(), Draw()) is null, "draw params without the groups are left alone");
    }

    private static void NoLensBlur()
    {
        var tone = new GPARAM.Param("GS Presents - ToneMap-Exposure", "Exposure", GPARAM.ParamType.Float) { TimeOfDay = [0f, 0f] };
        tone.ValueIDs.AddRange([0, 10]);
        tone.Values.AddRange([1.4f, 1.4f]);
        var slot = new GPARAM { Game = GPARAM.GPGame.Sekiro };
        slot.Groups.Add(new GPARAM.Group("Tone Map[Yebis]", "Tone Map"));
        slot.Groups[0].Params.Add(tone);
        slot.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 10] });
        Expect(MapLensBlur.Apply(slot) is null, "draw params without the group are left alone");
        slot.Groups.Add(new GPARAM.Group("[GS]Lens Simulation", "Lens Simulation"));
        var note = MapLensBlur.Apply(slot);
        var lens = MapAtmosphere.Group(GPARAM.Read(slot.Write()), "Lens Simulation")!;
        Expect(note is not null && lens.Params.Count == 27 && lens.Params[0].Name1 == "[GS]Lens Simulation Param  Enable"
               && lens.Params.All(p => p.ValueIDs.SequenceEqual([0, 10])) && lens.Params[0].Values.All(v => Convert.ToInt32(v) == 0),
            $"the blur is off for every value ID: {lens.Params.Count} settings, {string.Join(" ", lens.Params[0].Values)} ({note})");
    }

    private static void SkyRays()
    {
        static GPARAM.Param P(string name, GPARAM.ParamType type, object value)
        {
            var p = new GPARAM.Param(name, name, type) { TimeOfDay = [0f] };
            p.ValueIDs.Add(0);
            p.Values.Add(value);
            return p;
        }
        static GPARAM Draw(params (string Long, string Short, GPARAM.Param[] Params)[] groups)
        {
            var g = new GPARAM { Game = GPARAM.GPGame.Sekiro };
            foreach (var (name, shortName, ps) in groups)
            {
                g.Unk3s.Add(new GPARAM.Unk3(g.Groups.Count) { ValueIDs = [.. ps.SelectMany(p => p.ValueIDs).Distinct()] });
                var group = new GPARAM.Group(name, shortName);
                group.Params.AddRange(ps);
                g.Groups.Add(group);
            }
            return g;
        }
        static GPARAM Ds3(Vector4 colour, float length, float ratio, float depth, float angle, float noise, float up, float yaw, float luminance, float exposure, float contrast, byte on = 1) => Draw(
            ("Bloom[Yebis]", "Bloom", [P("Yebis-GlareLuminance", GPARAM.ParamType.Float, luminance)]),
            ("Tone Map[Yebis]", "Tone Map", [P("Yebis-FilmicContrast", GPARAM.ParamType.Float, contrast), P("Yebis-ToneMapExposure", GPARAM.ParamType.Float, exposure)]),
            ("LightShaft[Yebis]", "LightShaft", [P("Yebis-LightShaft Enable", GPARAM.ParamType.Byte, on), P("Yebis-ColorScale", GPARAM.ParamType.Float4, colour), P("Yebis-ShaftLength", GPARAM.ParamType.Float, length),
                P("Yebis-GlareRatio", GPARAM.ParamType.Float, ratio), P("Yebis-AngleAttenuation", GPARAM.ParamType.Float, angle), P("Yebis-NoiseMask", GPARAM.ParamType.Float, noise),
                P("Yebis-LighShaft RadX", GPARAM.ParamType.Float, up), P("Yebis-LighShaft RadY", GPARAM.ParamType.Float, yaw), P("Yebis-LighShaft DistanceZ", GPARAM.ParamType.Float, depth)]));
        // Irithyll's moon and the Ringed City's sun.
        var irithyll = Ds3(new(0.501961f, 0.784314f, 1, 10.006042f), 4, 0.95f, 2000, 20, 0, 17, -164, 3, 1.52f, 0.3f);
        var city = Ds3(new(1, 1, 0.501961f, 6), 0.8f, 0.99f, 1600, 0, 0, 20, 96, 6, 2, 0.3f);
        var moon = MapLightShafts.For(irithyll)!.Value;
        var sun = MapLightShafts.For(city)!.Value;
        // DS3's angles as written, up negative like a light set's sun.
        Expect(Math.Abs(moon.Angle.X + 0.2967f) < 1e-3f && Math.Abs(moon.Angle.Y + 2.8623f) < 1e-3f && Math.Abs(sun.Angle.Y - 1.6755f) < 1e-3f, $"the rays come from DS3's own direction: {moon.Angle}, {sun.Angle}");
        Expect(sun.Power == 0 && Math.Abs(sun.Sky - 0.65 * 0.708 * 0.8 * 0.035 * 6 * 6 * 0.99) < 1e-3, $"without a fall by the angle the strength is the formula's: {sun}");
        Expect(sun.Constant > 0 && Math.Abs(sun.Constant / sun.Sky - 0.01 / 0.99 * 2 * ToneCurves.FitOf(0.3).Gain) < 1e-4, "the part that isn't the sky's own light is DS3's exposure in the port's light");
        Expect(moon.Power is > 60 and < 150 && moon.Sky < 0.65 * 0.708 * 4 * 0.035 * 3 * 10 * 0.95 * 0.6, $"the moon's rays stay near it: {moon}");
        var (range, falloff) = (moon.Range, moon.FallOff);
        // Along one ray: Elden Ring's weights at DS3's places (u = 2^(octaves q) - 1). Its tail is longer; on DS3's captured frame and
        // pictures a steeper falloff that evens the averages out comes no closer.
        double octaves = Math.Log2(range), total = 0, er = 0, ds3 = 0, ds3Total = 0;
        for (double q = 0; q < 1; q += 0.001)
            (total, er) = (total + Math.Pow(2, -falloff * q), er + Math.Pow(2, -falloff * q) * (Math.Pow(2, octaves * q) - 1));
        for (double u = 0; u < 5; u += 0.001)
            (ds3Total, ds3) = (ds3Total + Math.Pow(2, -MapLightShafts.Halvings * u / 4), ds3 + Math.Pow(2, -MapLightShafts.Halvings * u / 4) * u);
        Expect(Math.Abs(er / total - ds3 / ds3Total) < 0.3 * ds3 / ds3Total, $"the rays are about as long as DS3's: {er / total:0.###} of the way from the light on average, DS3 {ds3 / ds3Total:0.###}");
        for (double degrees = 0; degrees <= 180; degrees += 5)
        {
            double t = Math.Clamp((degrees * Math.PI / 180 - MapLightShafts.FadeBegin) / (MapLightShafts.FadeEnd - MapLightShafts.FadeBegin), 0, 1);
            Expect(Math.Abs(1 - t * t * (3 - 2 * t) - Math.Clamp(Math.Cos(degrees * Math.PI / 180) + 0.3, 0, 1)) < 0.08, $"turned {degrees} degrees away the rays are as strong as DS3's");
        }
        Expect(MapLightShafts.NoiseMean(0) == 1 && Math.Abs(MapLightShafts.NoiseMean(1) - Math.Pow(0.75, 4)) < 1e-9 && MapLightShafts.NoiseMean(6) < MapLightShafts.NoiseMean(1), "more noise takes more of the rays away");

        var slot = Draw(("Tone Map", "Tone Map", [P("GS Presents - ToneMap-Contrast", GPARAM.ParamType.Float, 0.5f)]),
            ("LightShaft[Yebis]", "LightShaft", [P("GS Presents - LightShaft Enable", GPARAM.ParamType.BoolB, true), P("Another", GPARAM.ParamType.Float, 1f)]));
        var note = MapLightShafts.Apply(slot, irithyll);
        var back = MapAtmosphere.Group(GPARAM.Read(slot.Write()), "LightShaft")!;
        object Now(string name) => back.Params.Single(p => p.Name2 == name).Values.Single();
        Expect(back.Params.Count == 23 && Now("Enable") is true && Now("Sky Multiply Color") is Vector4 { W: > 0 } && (float)Now("ShaftBlurRange") == range && (float)Now("MaskDepthThreshold") == 2000 && note!.Contains("17 above the horizon"),
            $"the slot's group holds DS3's rays: {note}");
        var off = Ds3(Vector4.One, 3, 0.4f, 5000, 12, 1, 24, -48, 6, 2.2f, 0.12f, on: 0);
        Expect(MapLightShafts.Apply(slot, off) == "sun and moon rays: none, as in DS3" && MapAtmosphere.Group(slot, "LightShaft")!.Params[0].Values[0] is false, "none on the maps where DS3 turns them off");
        Expect(MapLightShafts.Apply(new GPARAM(), irithyll) is null, "draw params without the group are left alone");
    }

    /// <summary>
    /// Undead Settlement (map 3): DS3's light set 0 puts the sun at -0.51, 0.66 in the map's own space; the map offset
    /// turns the map -156 degrees into the layout, so the sun's yaw becomes 0.66 - 2.72 rad. Firelink Shrine (map 1)
    /// turns 28 degrees: its sun at yaw 89 degrees, which DS3's probes confirm in the map's space, comes out at 117.
    /// </summary>
    private static void SunTurned()
    {
        var m31 = MapAtmosphere.SunTurn(new Vector2(-0.51f, 0.66f), -156);
        Expect(m31.X == -0.51f && MathF.Abs(m31.Y - (0.66f - 156 * MathF.PI / 180)) < 1e-4f, $"map 3's sun yaw turned by the offset ({m31})");
        var m40 = MapAtmosphere.SunTurn(new Vector2(-0.58f, 1.55f), 28);
        Expect(MathF.Abs(m40.Y * 180 / MathF.PI - (1.55f * 180 / MathF.PI + 28)) < 0.01f, $"map 1's sun yaw 28 degrees on ({m40.Y * 180 / MathF.PI:0.0})");
        var wrap = MapAtmosphere.SunTurn(new Vector2(-0.5f, 3f), 90);
        Expect(wrap.Y >= -MathF.PI && wrap.Y <= MathF.PI && MathF.Abs(wrap.Y - (3f + MathF.PI / 2 - 2 * MathF.PI)) < 1e-4f, $"yaw kept within -pi..pi ({wrap.Y})");
        Expect(MapAtmosphere.SunTurn(new Vector2(-0.77f, -0.96f), 0) == new Vector2(-0.77f, -0.96f), "map 2 (no offset): DS3's angle as written");
        Expect(MathF.Abs(MapAtmosphere.SunHeight(new Vector2(-0.51f, 0)) - 29.2f) < 0.1f, "sun height in degrees");

        // Apply with the offset turns every value of the param.
        var host = new GPARAM();
        host.Groups.Add(G("LightSet", P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.873f, 0.873f), new Vector2(-0.873f, 0.873f))));
        var ds3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        ds3.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.51f, 0.66f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.97f, 0.95f, 0.93f, 1.5f))));
        var changes = MapAtmosphere.Apply(host, ds3, -156);
        var angles = MapAtmosphere.Group(host, "LightSet")!.Params.Single(p => p.Name1 == "Directional Light Angle0").Values;
        Expect(angles.All(v => (Vector2)v == m31), "every sun angle value is the turned one");
        Expect(changes.Any(c => c.Contains("turned -156 degrees with the map")), string.Join(" | ", changes));
    }

    /// <summary>
    /// Map 3 (m31_00) as DS3 lays it out: the settlement's detailed pieces are drawn from collisions 1 and 2, its far
    /// views (m903xxx: roofs and rock walls with ordinary textures) only from the lookout collision 3, which draws none of
    /// the settlement. The 1.0.366 playtest showed those far views as low-resolution polygons floating over the map.
    /// </summary>
    private static void FarViews()
    {
        var ds3 = new MSB3();
        for (int i = 0; i < 4; i++)
        {
            var c = new MSB3.Part.Collision { Name = $"h00000{i}_0000", ModelName = $"h00000{i}" };
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = 1u << i;
            ds3.Parts.Collisions.Add(c);
        }
        var meshes = new Dictionary<string, List<MapModelPort.MeshInfo>>(StringComparer.OrdinalIgnoreCase);
        void Piece(string name, Vector3 position, float half, float height, string albedo, int vertices, uint groups)
        {
            var model = name[..7];
            var p = new MSB3.Part.MapPiece { Name = name, ModelName = model, Position = position };
            Array.Clear(p.DrawGroups);
            p.DrawGroups[0] = groups;
            ds3.Parts.MapPieces.Add(p);
            meshes[MapPorter.ModelNumber(model)] = [new MapModelPort.MeshInfo("M[ARSN]_l", "opaque", vertices, new Vector3(2 * half, height, 2 * half), albedo)
                { Min = new Vector3(-half, 0, -half), Max = new Vector3(half, height, half) }];
        }
        // The settlement: 12 detailed pieces of 3,000 vertices, drawn from collisions 1 and 2.
        for (int i = 0; i < 12; i++)
            Piece($"m0000{i:D2}_1000", new Vector3(-110 + i * 20, 5, 0), 5, 10, "m31_00_roof_01_a", 3000, 0b0110);
        // Its far view: 2,000 vertices over the whole settlement, drawn only from the lookout (collision 3).
        Piece("m903400_9500", Vector3.Zero, 200, 100, "m30_00_m31_00_roof_01_a", 2000, 0b1000);
        // The sky dome covers everything too, but is drawn from collisions 0 to 2 (with the settlement).
        Piece("m009000_9000", Vector3.Zero, 9000, 3000, "m31_00_sky_a", 1600, 0b0111);
        // A building shell far from the settlement, drawn from the lookout, around 12 small inside pieces drawn
        // from collision 0: the inside has less than ten times its vertices, so it is not a stand-in for it.
        for (int i = 0; i < 12; i++)
            Piece($"m0001{i:D2}_1000", new Vector3(2000 + i * 2, 1, 0), 0.5f, 1, "m31_00_floor_a", 400, 0b0001);
        Piece("m002000_1000", new Vector3(2010, 0, 0), 30, 20, "m31_00_brickwall_11_a", 5000, 0b1000);
        // A cliff over 12 pieces it is never drawn with (60,000 vertices) and 30 it is drawn with (90,000).
        for (int i = 0; i < 12; i++)
            Piece($"m0002{i:D2}_1000", new Vector3(-4000 + i * 10, 5, 0), 2, 4, "m31_00_rock_a", 5000, 0b0010);
        for (int i = 0; i < 30; i++)
            Piece($"m0003{i:D2}_1000", new Vector3(-4000 + i * 4, 5, 20), 2, 4, "m31_00_rock_a", 3000, 0b0001);
        Piece("m009210_9000", new Vector3(-3900, 0, 0), 300, 100, "m31_00_enkei_cliff_00_a", 1000, 0b0001);

        var result = MapStandIns.Find(ds3, meshes, new HashSet<string>());
        var lines = string.Join(" | ", result.Lines);
        Expect(result.LeftOut.SetEquals(["m903400_9500"]) && result.FarViews.SetEquals(["m903400_9500"]), "only the far view is left out: " + lines);
        Expect(result.Verdicts.Single(v => v.Part == "m903400_9500") is { FarView: true, Covered: 12, CoveredVertices: 36000, InsideVertices: 36000 }, lines);
        Expect(result.Verdicts.All(v => v.Part != "m009000_9000"), "the sky dome, drawn with the settlement, is not even near the test: " + lines);
        Expect(result.Verdicts.Single(v => v.Part == "m002000_1000") is { LeftOut: false } shell && shell.Reason.Contains("10 times"), "the shell stays: " + lines);
        Expect(result.Verdicts.Single(v => v.Part == "m009210_9000") is { LeftOut: false, CoveredVertices: 60000, InsideVertices: 150000 } cliff
               && cliff.Reason.Contains("most of the detail"), "the cliff drawn with most of what it covers stays: " + lines);
        Expect(result.Summary.EndsWith("far views: 1 left out (m903400_9500)"), result.Summary);
        Expect(MapStandIns.IsFarView(100, 9, 100000, 100000).FarView == false && MapStandIns.IsFarView(100, 10, 1000, 1000).FarView, "the thresholds");

        var report = MapPorter.PieceReport(ds3, VisualPort().Port, new HashSet<string>(), result.LeftOut, result.FarViews);
        Expect(report.Split('\n').Any(l => l.StartsWith("m903400_9500\tm903400\tleft out: far view")), "the piece report names a far view");
    }

    private static void StandInTrim()
    {
        // A stand-in wall 80 m long (x 0..80), 8 quads of 10 m; a detailed wall 1 m in front of its first 40 m.
        static FLVER2 Wall(float from, float to, float z, float step)
        {
            var mesh = new FLVER2.Mesh();
            var faces = new FLVER2.FaceSet { Flags = FLVER2.FaceSet.FSFlags.None, TriangleStrip = false, Indices = [] };
            var lod = new FLVER2.FaceSet { Flags = FLVER2.FaceSet.FSFlags.LodLevel1, TriangleStrip = false, Indices = [] };
            for (float x = from; x < to; x += step)
            {
                int b = mesh.Vertices.Count;
                foreach (var p in new[] { new Vector3(x, 0, z), new Vector3(x + step, 0, z), new Vector3(x + step, 10, z), new Vector3(x, 10, z) })
                    { var v = new FLVER.Vertex(); v.Positions.Add(p); mesh.Vertices.Add(v); }
                faces.Indices.AddRange([b, b + 1, b + 2, b, b + 2, b + 3]);
                lod.Indices.AddRange([b, b + 1, b + 2]);
            }
            mesh.FaceSets.Add(faces);
            mesh.FaceSets.Add(lod);
            var f = new FLVER2();
            f.Meshes.Add(mesh);
            return f;
        }
        var standIn = Wall(0, 80, 0, 10);
        var detail = Wall(0, 40, 1, 40);
        var grid = new HashSet<long>();
        foreach (var t in MapStandInTrim.Triangles(detail, Matrix4x4.Identity))
            MapStandInTrim.Mark(grid, t, new Vector3(-10), new Vector3(100));
        var m = MapStandInTrim.Judge("m900000_1000", MapStandInTrim.Triangles(standIn, Matrix4x4.Identity), grid, 1);
        Expect(m.Triangles == 16 && m.CoveredTriangles == 8 && Math.Abs(m.Share - 0.5) < 0.01 && m.Cut && !m.LeftOut, m.Line);
        int cut = MapStandInTrim.Trim(standIn, Matrix4x4.Identity, grid);
        Expect(cut == 8 && standIn.Meshes[0].FaceSets[0].Indices.Count == 24 && standIn.Meshes[0].FaceSets[1].Indices.Count == 12,
            $"cut {cut}, close-up {standIn.Meshes[0].FaceSets[0].Indices.Count}, far {standIn.Meshes[0].FaceSets[1].Indices.Count}");
        Expect(standIn.Meshes[0].FaceSets[0].Indices.All(i => standIn.Meshes[0].Vertices[i].Position.X >= 40), "the part kept is the part with nothing in front of it");
        // Wholly covered: a true stand-in, left out; nothing near: kept whole; a face set cut to nothing keeps one flat triangle.
        var all = MapStandInTrim.Judge("a", MapStandInTrim.Triangles(Wall(0, 40, 0, 10), Matrix4x4.Identity), grid, 1);
        var none = MapStandInTrim.Judge("b", MapStandInTrim.Triangles(Wall(200, 240, 0, 10), Matrix4x4.Identity), grid, 1);
        Expect(all.LeftOut && !none.LeftOut && !none.Cut, all.Line + " | " + none.Line);
        var gone = Wall(0, 40, 0, 10);
        MapStandInTrim.Trim(gone, Matrix4x4.Identity, grid);
        Expect(gone.Meshes[0].FaceSets.All(f => f.Indices.SequenceEqual([0, 0, 0])), "an emptied face set keeps one flat triangle");
    }

    private static void StandIns()
    {
        var ds3 = new MSB3();
        for (int i = 0; i < 4; i++)
        {
            var c = new MSB3.Part.Collision { Name = $"h00000{i}_0000", ModelName = $"h00000{i}" };
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = 1u << i;
            ds3.Parts.Collisions.Add(c);
        }
        var meshes = new Dictionary<string, List<MapModelPort.MeshInfo>>(StringComparer.OrdinalIgnoreCase);
        void Piece(string model, Vector3 position, Vector3 min, Vector3 max, string albedo, int vertices, uint groups, float rotY = 0)
        {
            var p = new MSB3.Part.MapPiece { Name = model + "_1000", ModelName = model, Position = position, Rotation = new Vector3(0, rotY, 0) };
            Array.Clear(p.DrawGroups);
            p.DrawGroups[0] = groups;
            ds3.Parts.MapPieces.Add(p);
            meshes[MapPorter.ModelNumber(model)] = [new MapModelPort.MeshInfo("M[ARSN]_l", "opaque", vertices, max - min, albedo) { Min = min, Max = max }];
        }
        // As m30_00 has them: a hall stand-in drawn from collision 0, the detailed hall drawn from collisions 1 and 2.
        Piece("m900060", Vector3.Zero, new Vector3(-50, 0, -50), new Vector3(50, 30, 50), "m30_00_low_hall_01_a", 10000, 0b0001);
        for (int i = 0; i < 4; i++)
            Piece($"m00010{i}", new Vector3(-30 + i * 20, 5, 0), new Vector3(-5, 0, -5), new Vector3(5, 10, 5), "m30_00_wall_a", 3000, 0b0110);
        // A castle stand-in (m980xxx) with only far scenery inside, drawn from the same collision as the stand-in.
        Piece("m980000", new Vector3(500, 0, 0), new Vector3(-50, 0, -50), new Vector3(50, 80, 50), "m30_00_low_Castlewall_01_a", 20000, 0b0001);
        Piece("m000200", new Vector3(500, 10, 0), new Vector3(-5, 0, -5), new Vector3(5, 10, 5), "m30_00_tree_a", 2000, 0b1001);
        // A stand-in drawn from no collision, and one turned 90 degrees whose box is long on z only after turning.
        Piece("m900300", new Vector3(-500, 0, 0), new Vector3(-50, 0, -50), new Vector3(50, 30, 50), "m30_00_low_billding_01_a", 100, 0);
        Piece("m900400", new Vector3(0, 0, 1000), new Vector3(-100, 0, -5), new Vector3(100, 20, 5), "m30_00_low_etower_01_a", 1000, 0b0001, 90);
        for (int i = 0; i < 3; i++)
            Piece($"m00030{i}", new Vector3(0, 5, 950 + i * 40), new Vector3(-2, 0, -2), new Vector3(2, 4, 2), "m30_00_floor_a", 500, 0b1000);
        // A piece that is mostly ordinary texture with a little low detail is not a stand-in.
        ds3.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m900500_0000", ModelName = "m900500" });
        meshes["900500"] = [new("M[ARSN]_l", "opaque", 900, Vector3.One, "m30_00_ground_06_a") { Max = Vector3.One }, new("M[ARSN]_l", "opaque", 100, Vector3.One, "m30_00_low_x_a") { Max = Vector3.One }];

        Expect(MapStandIns.IsLowTexture("m30_00_low_hall_01_a") && MapStandIns.IsLowTexture("m30_00_o008814_low_tree_01_a")
               && !MapStandIns.IsLowTexture("m30_00_lower_wall_a") && !MapStandIns.IsLowTexture("m30_00_wall_a"), "low texture names");
        var result = MapStandIns.Find(ds3, meshes, new HashSet<string>());
        var left = result.LeftOut;
        Expect(left.Contains("m900060_1000"), "the hall stand-in over the detailed hall is left out: " + string.Join(" | ", result.Lines));
        Expect(!left.Contains("m980000_1000"), "the castle stand-in that shares a collision with what is inside it stays");
        Expect(!left.Contains("m900300_1000"), "a stand-in drawn from no collision stays");
        Expect(left.Contains("m900400_1000"), "a turned stand-in is placed by its rotation: " + string.Join(" | ", result.Lines));
        Expect(!left.Contains("m900500_0000") && result.Verdicts.All(v => v.Part != "m900500_0000"), "a mostly ordinary piece is not judged");
        Expect(result.Verdicts.Count == 4 && result.Summary.StartsWith("low-detail stand-ins: 2 left out, 2 kept"), result.Summary);
        Expect(MapStandIns.Find(ds3, meshes, new HashSet<string> { "m900060_1000" }).Verdicts.All(v => v.Part != "m900060_1000"), "a piece already left out is not judged");

        // The piece report says why.
        var report = MapPorter.PieceReport(ds3, VisualPort().Port, new HashSet<string>(), left);
        Expect(report.Split('\n').Any(l => l.StartsWith("m900060_1000\tm900060\tleft out: low detail stand-in")), "the piece report names a stand-in");
    }

    private static GPARAM.Param P(string name, GPARAM.ParamType type, params object[] values)
    {
        var p = new GPARAM.Param(name, name, type);
        for (int i = 0; i < values.Length; i++)
        {
            p.Values.Add(values[i]);
            p.ValueIDs.Add(i * 100);
        }
        return p;
    }

    private static GPARAM.Group G(string name, params GPARAM.Param[] ps)
    {
        var g = new GPARAM.Group(name + " ParamEditor", name);
        g.Params.AddRange(ps);
        return g;
    }

    /// <summary>
    /// m51_00_0200 (Darkeater Midir's cave) holds light set 100 and a blue fog 0 only. Laid over m51_00_0000 the place
    /// keeps sets 0 and 2 from the base file, takes the variant's set 100 and fog 0, keeps the base file's fog row 2,
    /// and an empty variant group changes nothing.
    /// </summary>
    private static void PlaceMerge()
    {
        static GPARAM.Param D(string name, GPARAM.ParamType type, params (int Id, object Value)[] values)
        {
            var p = new GPARAM.Param(name, name, type);
            foreach (var (id, v) in values)
            {
                p.Values.Add(v);
                p.ValueIDs.Add(id);
            }
            return p;
        }
        var baseFile = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        baseFile.Groups.Add(G("LightSet",
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(0.94f, 0.91f, 0.69f, 2)), (2, new Vector4(0.35f, 0.78f, 1, 0)), (100, new Vector4(1, 0.97f, 0.92f, 1.8f)))));
        baseFile.Groups[0].Comments.AddRange(["MAP_メイン:Outside", "闇ドラゴンエリア", "キャラ_メイン"]);
        baseFile.Groups.Add(G("FogParamEditor",
            D("Fog-Color", GPARAM.ParamType.Float4, (0, new Vector4(0.6f, 0.6f, 0.51f, 0.13f)), (2, new Vector4(0.2f, 0.31f, 0.37f, 0.65f)))));
        baseFile.Groups.Add(G("Env Map:Editor", D("Env Map: ColorScale", GPARAM.ParamType.Float, (100, 1f))));
        var variant = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        variant.Groups.Add(G("LightSet",
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (100, new Vector4(0.8f, 0.91f, 1, 0.5f)), (150, new Vector4(1, 1, 1, 0.2f)))));
        variant.Groups.Add(G("FogParamEditor",
            D("Fog-Color", GPARAM.ParamType.Float4, (0, new Vector4(0.12f, 0.24f, 0.39f, 0.8f)))));
        variant.Groups.Add(G("Env Map:Editor", D("Env Map: ColorScale", GPARAM.ParamType.Float)));

        var merged = MapAtmosphere.MergePlace(baseFile, variant);
        var light = MapAtmosphere.Group(merged, "LightSet")!.Params[0];
        Expect(light.ValueIDs.SequenceEqual([0, 2, 100, 150]), $"the place keeps the base file's sets 0 and 2 and adds the variant's 150 in order ({string.Join(",", light.ValueIDs)})");
        Expect(((Vector4)light.Values[2]).W == 0.5f && ((Vector4)light.Values[1]).Z == 1, "the variant's set 100 replaces the base file's; set 2 stays DS3's");
        Expect(MapAtmosphere.Group(merged, "LightSet")!.Comments.Count == 4, "the set names follow the added ID");
        var fog = MapAtmosphere.Group(merged, "FogParamEditor")!.Params[0];
        Expect(((Vector4)fog.Values[0]).W == 0.8f && ((Vector4)fog.Values[1]).W == 0.65f, "the variant's fog 0 replaces the base file's; fog row 2 stays");
        Expect(MapAtmosphere.Group(merged, "Env Map:Editor")!.Params[0].Values.Count == 1, "an empty variant group changes nothing");
    }

    /// <summary>
    /// The Cathedral of the Deep's case (BS3-4, 2026-12-23): DS3 set 0 has a pale blue second light of 0.3 and its
    /// second local light switched on but black; a room set (30, no sun) is lit by a local light of 1.7 alone; the
    /// place file turns set 0's second local light pale blue at 0.2 and its sun down from 3.8 to 1.5. The slot (the light
    /// reference's sets 0 and 100) has a second light of 0.25 and 0.5 and a second local light of 0.5 switched off. A
    /// map piece also names set 130 (the High Wall's 130 to 138), which DS3's numbering would call a character set.
    /// </summary>
    private static void Ds3OwnLights()
    {
        GPARAM Slot()
        {
            var h = new GPARAM { Game = GPARAM.GPGame.Sekiro, Unk0D = true, Unk40 = 6.5f, Unk50 = 24 };
            h.Groups.Add(G("LightSet",
                P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.52f, 1.57f), new Vector2(-0.52f, 1.57f)),
                P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.9f, 0.95f, 0.9f, 0.5f), new Vector4(0.9f, 0.95f, 0.9f, 0.5f)),
                P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.79f, 0.91f, 0.94f, 0.25f), new Vector4(0.68f, 0.78f, 1, 0.5f)),
                P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.79f, 0.91f, 0.94f, 0.25f), new Vector4(0.68f, 0.78f, 1, 0.5f)),
                P("Directional Light LocalLight DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.76f, 0.82f, 1, 0), new Vector4(0.76f, 0.82f, 1, 0)),
                P("Directional Light LocalLight DiffColor2", GPARAM.ParamType.Float4, new Vector4(0.845f, 0.871f, 1, 0.5f), new Vector4(0.885f, 0.845f, 1, 0.5f)),
                P("Directional Light LocalLight Angle2", GPARAM.ParamType.Float2, new Vector2(0, 0), new Vector2(0, 0)),
                P("Directional Light SsaoWeight0", GPARAM.ParamType.Float, 1f, 1f),
                P("Directional Light SsaoWeight1", GPARAM.ParamType.Float, 0f, 0f),
                P("Directional Light SsaoWeight2", GPARAM.ParamType.Float, 0.65f, 0.65f),
                P("Directional Light SsaoWeight3", GPARAM.ParamType.Float, 1f, 1f),
                P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, false, false),
                P("Directional Enable LocalLight2", GPARAM.ParamType.BoolA, false, false)));
            // A second value of set 0's switch, for another time of day (m45_00 has four).
            var local2 = h.Groups[0].Params.Single(p => p.Name1 == "Directional Enable LocalLight2");
            local2.ValueIDs.Add(0);
            local2.Values.Add(false);
            h.Groups[0].Comments.AddRange(["", ""]);
            h.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 100] });
            return h;
        }
        static GPARAM.Param D(string name, GPARAM.ParamType type, params (int Id, object Value)[] values)
        {
            var p = new GPARAM.Param(name, name, type);
            foreach (var (id, v) in values)
            {
                p.Values.Add(v);
                p.ValueIDs.Add(id);
            }
            return p;
        }
        GPARAM Ds3(bool place, float? sun = null)
        {
            var d = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
            d.Groups.Add(G("LightSet",
                D("Directional Light Angle0", GPARAM.ParamType.Float2, (0, new Vector2(-0.61f, -2.65f)), (30, new Vector2(-0.61f, -2.65f)), (100, new Vector2(-0.61f, -2.65f)), (130, new Vector2(-0.4f, 1))),
                D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(1, 0.82f, 0.65f, sun ?? (place ? 1.5f : 3.8f))), (30, new Vector4(1, 1, 1, 0)), (100, new Vector4(1, 0.93f, 0.83f, place ? 0.5f : 2)), (130, new Vector4(1, 0.9f, 0.8f, 40))),
                D("Directional Light DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.69f, 0.79f, 1, 0.3f)), (30, new Vector4(0.62f, 0.77f, 1, 0)), (100, new Vector4(0.79f, 0.89f, 1, 0.8f)), (130, new Vector4(0.5f, 0.6f, 1, 0.7f))),
                D("Directional Light SpecColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.69f, 0.79f, 1, 0.3f)), (30, new Vector4(0.62f, 0.77f, 1, 0))),
                D("Directional Light LocalLight DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0, 0, 0, 1)), (30, new Vector4(0.81f, 0.88f, 1, 1.7f))),
                D("Directional Light LocalLight DiffColor2", GPARAM.ParamType.Float4, (0, place ? new Vector4(0.752f, 0.907f, 1, 0.2f) : new Vector4(0, 0, 0, 1)), (30, new Vector4(0, 0, 0, 1))),
                D("Directional Light LocalLight Angle2", GPARAM.ParamType.Float2, (0, new Vector2(-1.2f, 0.4f)), (30, new Vector2(0, 0))),
                D("Directional Light SsaoWeight0", GPARAM.ParamType.Float, (0, 0.65f), (30, 1f)),
                D("Directional Light SsaoWeight1", GPARAM.ParamType.Float, (0, 0.5f), (30, 1f)),
                D("Directional Light SsaoWeight2", GPARAM.ParamType.Float, (0, 1f), (30, 0.4f)),
                D("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, (0, true), (30, true)),
                D("Directional Enable LocalLight2", GPARAM.ParamType.BoolA, (0, true), (30, false))));
            d.Groups[0].Comments.AddRange(["", ""]);
            return d;
        }
        var reference = Slot();
        float scale = MapLightScale.For(reference, null, Ds3(false)).Light;
        Expect(scale is > 0.3f and < 0.5f, $"the map's light scale {scale}");
        object V(GPARAM g, string name, int id) => MapLightSets.ValueOf(MapAtmosphere.Group(g, "LightSet")!, name, id)!;
        bool Near(float a, float b) => MathF.Abs(a - b) < 1e-3f;

        // The base file.
        var baseSlot = Slot();
        var baseChanges = MapAtmosphere.Apply(baseSlot, Ds3(false), 0, [0, 30, 130], characterSets: new HashSet<int>(), lightReference: reference);
        var sun = (Vector4)V(baseSlot, "Directional Light DiffColor0", 0);
        Expect(Near(sun.W, 3.8f * scale) && Near(sun.X, 1) && Near(sun.Y, 0.82f), $"set 0's sun is DS3's on the map's scale: {sun}");
        var shared = (Vector4)V(baseSlot, "Directional Light DiffColor0", 130);
        Expect(Near(shared.W, 40 * scale) && Near(shared.Y, 0.9f) && Near(((Vector4)V(baseSlot, "Directional Light DiffColor1", 130)).W, 0.7f * scale)
               && (Vector2)V(baseSlot, "Directional Light Angle0", 130) == new Vector2(-0.4f, 1),
            $"set 130, which a map piece names, has DS3's lights (no cap), not the character set's: {shared}");
        var noSun = Slot();
        MapAtmosphere.Apply(noSun, Ds3(false, sun: 0), 0, [0, 30], lightReference: reference);
        Expect(((Vector4)V(noSun, "Directional Light DiffColor0", 0)).W == 0, "a map whose sun DS3 leaves at 0 (the Catacombs) has none");
        var fill = (Vector4)V(baseSlot, "Directional Light DiffColor1", 0);
        Expect(Near(fill.W, 0.3f * scale) && fill.Z == 1 && Near(fill.X, 0.69f) && Near(((Vector4)V(baseSlot, "Directional Light SpecColor1", 0)).W, 0.3f * scale),
            $"set 0's second light is DS3's pale blue 0.3 on the map's scale, not the reference's 0.25 nor off: {fill}");
        Expect(MapLightSets.Strength((Vector4)V(baseSlot, "Directional Light LocalLight DiffColor2", 0)) < 1e-4f && (bool)V(baseSlot, "Directional Enable LocalLight2", 0),
            "set 0's second local light takes DS3's switch and DS3's black: it gives no light");
        Expect(Near(((Vector4)V(baseSlot, "Directional Light DiffColor1", 100)).W, 0.8f * scale) && Near(((Vector4)V(baseSlot, "Directional Light DiffColor0", 100)).W, 2 * scale),
            "set 100, the light of whoever stands on DS3's floors, has DS3's own set 100, not the reference's");
        var room = (Vector4)V(baseSlot, "Directional Light LocalLight DiffColor1", 30);
        Expect(Near(room.W, 1.7f * scale) && Near(room.X, 0.81f) && (bool)V(baseSlot, "Directional Enable LocalLight1", 30)
               && ((Vector4)V(baseSlot, "Directional Light DiffColor0", 30)).W == 0 && ((Vector4)V(baseSlot, "Directional Light DiffColor1", 30)).W == 0,
            $"the room (no sun, no second light) is lit by DS3's own local light on the map's scale: {room}");
        float[] Weights(int id) => [.. MapLightSets.SetLightParams.Select(l => (float)V(baseSlot, l.Occlusion, id))];
        Expect(Weights(0).SequenceEqual([0.65f, 0.5f, 1, 1]) && Weights(30).SequenceEqual([1, 1, 0.4f, 1]),
            $"corners dim each light by DS3's own weight, not the reference's 1, 0, 0.65, 1; one DS3 doesn't write stays: {string.Join(" ", Weights(0))} / {string.Join(" ", Weights(30))}");
        Expect(baseChanges.Any(c => c.StartsWith("the slot's own light sets take DS3's lights") && c.Contains("sun 1 0.82 0.65") && c.Contains("fill 0.69 0.79 1"))
               && baseChanges.Any(c => c.Contains("DS3's own lights x") && c.Contains("30 (local 1 0.81 0.88 1")),
            string.Join(" | ", baseChanges));

        // The place file: set 0's second local light is DS3's place's, not the reference's switched-off 0.5.
        var placeSlot = Slot();
        var placeDs3 = Ds3(true);
        MapAtmosphere.Apply(placeSlot, placeDs3, 0, [0, 30], lightReference: reference);
        var local2 = (Vector4)V(placeSlot, "Directional Light LocalLight DiffColor2", 0);
        Expect(Near(local2.W, 0.2f * scale) && Near(local2.Y, 0.907f) && (bool)V(placeSlot, "Directional Enable LocalLight2", 0),
            $"the place's pale blue 0.2 on the map's scale, switched on: {local2} (was the reference's 0.5)");
        var switches = MapAtmosphere.Group(placeSlot, "LightSet")!.Params.Single(p => p.Name1 == "Directional Enable LocalLight2");
        Expect(switches.Values.Where((_, i) => switches.ValueIDs[i] == 0).All(v => (bool)v), "DS3's switch goes to every time of day");
        Expect(Near(((Vector4)V(placeSlot, "Directional Light DiffColor1", 0)).W, 0.3f * scale), "the place's second light is DS3's, taken once");
        Expect(Near(((Vector4)V(placeSlot, "Directional Light DiffColor0", 0)).W, 1.5f * scale),
            $"the place's sun is DS3's 1.5, not that less the base's 3.8 again (none): {V(placeSlot, "Directional Light DiffColor0", 0)}");
        Expect(Near(((Vector4)V(placeSlot, "Directional Light DiffColor0", 100)).W, 0.5f * scale), "a place's set 100 (Midir's cave) is DS3's place's");
        var twin = Slot();
        foreach (var p in MapAtmosphere.Group(twin, "LightSet")!.Params)
            for (int i = 0; i < 2; i++)
            {
                p.ValueIDs.Add(1000 + 100 * i);
                p.Values.Add(p.Values[i]);
            }
        MapAtmosphere.Apply(twin, Ds3(false), 0, [0, 30], lightReference: reference);
        Expect(V(twin, "Directional Light DiffColor0", 1000).Equals(V(twin, "Directional Light DiffColor0", 0)) && V(twin, "Directional Light DiffColor1", 1100).Equals(V(twin, "Directional Light DiffColor1", 100)),
            "Elden Ring's second copies (1000, 1100) take the same lights as sets 0 and 100");
    }

    private static void LightSets()
    {
        // The Painted World: host m45_00 sets 0 and 100 (sun 0.6); DS3 m45_00 set 0 (sun 0.8), set 1 "for darkness"
        // (no light at all: Friede's hall), set 111 (Friede's own light) and a made-up set 4 with a sun far past set 0's.
        // Elden Ring's draw params read as the Sekiro format.
        var host = new GPARAM { Game = GPARAM.GPGame.Sekiro, Unk0D = true, Unk40 = 6.5f, Unk50 = 24 };
        host.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.52f, 1.57f), new Vector2(-0.52f, 1.57f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.94f, 0.9f, 0.6f), new Vector4(1, 0.94f, 0.9f, 0.6f)),
            P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.67f, 0.78f, 1, 0.1f), new Vector4(1, 1, 1, 0.05f)),
            P("Directional Light Sharpness0", GPARAM.ParamType.Float, 0.3f, 0.3f),
            P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, true, false)));
        host.Groups[0].Comments.AddRange(["", ""]);
        foreach (var p in host.Groups[0].Params)
            p.TimeOfDay = [.. p.Values.Select(_ => 0f)];
        host.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 100] });
        var ds3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        GPARAM.Param D(string name, GPARAM.ParamType type, params (int Id, object Value)[] values)
        {
            var p = new GPARAM.Param(name, name, type);
            foreach (var (id, v) in values)
            {
                p.Values.Add(v);
                p.ValueIDs.Add(id);
            }
            return p;
        }
        ds3.Groups.Add(G("LightSet",
            D("Directional Light Angle0", GPARAM.ParamType.Float2, (0, new Vector2(-0.79f, -1.22f)), (1, new Vector2(-0.51f, 0.66f)), (4, new Vector2(-0.3f, 0)), (111, new Vector2(-0.79f, -1.57f))),
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(0.81f, 0.9f, 1, 0.8f)), (1, new Vector4(1, 1, 1, 0)), (4, new Vector4(1, 0.86f, 0.66f, 13.4f)), (111, new Vector4(1, 1, 1, 0))),
            D("Directional Light DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.62f, 0.77f, 1, 0.3f)), (1, new Vector4(0.6f, 0.71f, 1, 0)), (4, new Vector4(0, 0, 0, 5)), (111, new Vector4(0.91f, 0.96f, 1, 0.8f))),
            D("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, (0, true), (1, true), (4, false), (111, true))));
        ds3.Groups[0].Comments.AddRange(["MAP_メイン:Outside", "暗闇用", "", "ボス_娘　戦闘"]);

        var changes = MapAtmosphere.Apply(host, ds3, 0, [0, 1, 4, 100, 111, 120, 999], characterSets: new HashSet<int> { 4, 111 });
        var light = MapAtmosphere.Group(host, "LightSet")!;
        Vector4 Colour(string name, int id) { var p = light.Params.Single(x => x.Name1 == name); return (Vector4)p.Values[p.ValueIDs.IndexOf(id)]; }
        Expect(light.Params.All(p => p.ValueIDs.SequenceEqual([0, 1, 4, 100, 111])), $"sets 1, 4 and 111 added in ID order; 100 stays the host's; 120 and 999 (not in DS3) left out ({string.Join(",", light.Params[0].ValueIDs)})");
        Expect(host.Unk3s[0].ValueIDs.SequenceEqual([0, 1, 4, 100, 111]) && light.Comments.Count == 5 && light.Comments[1].Contains("暗闇用"), "the group's ID list and comments follow");
        // Every set takes DS3's lights on the map's light scale; one DS3 gives no sun (1, Friede's hall) has none here
        // either. DS3 lacks set 100 here, so the host's takes DS3's set 0.
        float s = MapLightScale.For(null, null, ds3).Light;
        var ds3Sun = new Vector4(0.81f, 0.9f, 1, 0.8f * s);
        var ds3Fill = new Vector4(0.62f, 0.77f, 1, 0.3f * s);
        Expect(Colour("Directional Light DiffColor0", 0) == ds3Sun && Colour("Directional Light DiffColor1", 0) == ds3Fill,
            $"set 0's sun and second light are DS3's on the map's light scale ({Colour("Directional Light DiffColor0", 0)} / {Colour("Directional Light DiffColor1", 0)})");
        Expect(Colour("Directional Light DiffColor0", 1).W == 0 && Colour("Directional Light DiffColor1", 1) == new Vector4(0.6f, 0.71f, 1, 0),
            $"a room DS3 lights without a sun (1, Friede's dark hall) has no sun and DS3's own second light ({Colour("Directional Light DiffColor0", 1)} / {Colour("Directional Light DiffColor1", 1)})");
        Expect(Colour("Directional Light DiffColor0", 100) == ds3Sun && Colour("Directional Light DiffColor1", 100) == ds3Fill, "the host's set 100 takes DS3's set 0 where DS3 has no set 100");
        Expect(Colour("Directional Light DiffColor1", 111) == new Vector4(0.91f, 0.96f, 1, 0.8f * s) && Colour("Directional Light DiffColor0", 111).W == 0,
            "a boss's own set (111, Friede's) has DS3's lights: no sun, a pale second light");
        var enable = light.Params.Single(p => p.Name1 == "Directional Enable LocalLight1");
        Expect(enable.Values.Select((v, i) => (bool)v == (enable.ValueIDs[i] != 4)).All(ok => ok), "the local light switches are DS3's (off in set 4 alone)");
        var sharp = light.Params.Single(p => p.Name1 == "Directional Light Sharpness0");
        Expect(sharp.Values.All(v => (float)v == 0.3f), "sharpness stays the host's");
        var angle = light.Params.Single(p => p.Name1 == "Directional Light Angle0");
        Expect((Vector2)angle.Values[angle.ValueIDs.IndexOf(0)] == new Vector2(-0.79f, -1.22f) && (Vector2)angle.Values[angle.ValueIDs.IndexOf(1)] == new Vector2(-0.51f, 0.66f)
               && (Vector2)angle.Values[angle.ValueIDs.IndexOf(111)] == new Vector2(-0.79f, -1.57f), "each set keeps its own DS3 sun direction");
        Expect(changes.Any(c => c.Contains("DS3 light sets 1 (暗闇用), 4, 111 (ボス_娘　戦闘) added") && c.Contains("rooms without a sun: 1)") && c.Contains("character sets 4, 111 are copies of set 100")), string.Join(" | ", changes));
        var back = GPARAM.Read(host.Write());
        Expect(MapAtmosphere.Group(back, "LightSet")!.Params.All(p => p.Values.Count == 5), "the file reads back");

        var mixed = new MSBE();
        var hallPiece = new MSBE.Part.MapPiece();
        hallPiece.Gparam.LightSetID = 111;
        var friede = new MSBE.Part.Enemy();
        friede.Gparam.LightSetID = 111;
        var father = new MSBE.Part.Enemy();
        father.Gparam.LightSetID = 120;
        mixed.Parts.MapPieces.Add(hallPiece);
        mixed.Parts.Enemies.AddRange([friede, father]);
        Expect(MapLightSets.CharacterOnly(mixed).SetEquals([120]), "only sets no map piece names count as character sets");

        // A floor's set lights whoever stands on it, so it isn't a character set: it takes DS3's lights like a map set.
        var floorMsb = new MSBE();
        var hallFloor = new MSBE.Part.Collision();
        hallFloor.Gparam.LightSetID = 51;
        var guard = new MSBE.Part.Enemy();
        guard.Gparam.LightSetID = 110;
        floorMsb.Parts.Collisions.Add(hallFloor);
        floorMsb.Parts.Enemies.Add(guard);
        Expect(MapLightSets.CharacterOnly(floorMsb).SetEquals([110]) && MapLightSets.Wanted(floorMsb).SetEquals([51, 110]), "only sets nothing but characters names are character sets");

        // Parts: a map piece or object names DS3's set (DS3's default is the outdoor set 0), a floor Elden Ring's 100, a
        // character DS3's or none, which leaves it in its floor's light; one the draw params lack goes to -1.
        var piece = new MSB3.Part.MapPiece { Name = "m010701_5000", ModelName = "m010701" };
        piece.Gparam.LightSetID = 40;
        var ported = new MSBE.Part.MapPiece();
        ported.Gparam.LightSetID = -1;
        MapLightSets.Carry(piece, ported);
        var plain = new MSB3.Part.MapPiece { Name = "m010702_5000", ModelName = "m010702" };
        plain.Gparam.LightSetID = -1;
        var portedPlain = new MSBE.Part.MapPiece();
        portedPlain.Gparam.LightSetID = -1;
        MapLightSets.Carry(plain, portedPlain);
        var chair = new MSB3.Part.Object { Name = "o302590_0000", ModelName = "o302590" };
        chair.Gparam.LightSetID = 1;
        var portedChair = new MSBE.Part.Asset();
        MapLightSets.Carry(chair, portedChair);
        var floor = new MSB3.Part.Collision { Name = "h002000", ModelName = "h002000" };
        floor.Gparam.LightSetID = 51;
        var portedFloor = new MSBE.Part.Collision();
        MapLightSets.Carry(floor, portedFloor);
        var outdoorFloor = new MSB3.Part.Collision { Name = "h002705", ModelName = "h002705" };
        outdoorFloor.Gparam.LightSetID = -1;
        var portedOutdoorFloor = new MSBE.Part.Collision();
        MapLightSets.Carry(outdoorFloor, portedOutdoorFloor);
        var zeroFloor = new MSB3.Part.Collision { Name = "h002706", ModelName = "h002706" };
        zeroFloor.Gparam.LightSetID = 0;
        var portedZeroFloor = new MSBE.Part.Collision();
        MapLightSets.Carry(zeroFloor, portedZeroFloor);
        Expect(portedOutdoorFloor.Gparam.LightSetID == 100 && portedZeroFloor.Gparam.LightSetID == 0, "a floor on DS3's default names Elden Ring's 100, one on set 0 DS3's 0");
        var enemy = new MSB3.Part.Enemy { Name = "c6020_0000", ModelName = "c6020" };
        enemy.Gparam.LightSetID = 111;
        var portedEnemy = new MSBE.Part.Enemy();
        portedEnemy.Gparam.LightSetID = -1;
        MapLightSets.Carry(enemy, portedEnemy);
        var hollow = new MSB3.Part.Enemy { Name = "c1100_0000", ModelName = "c1100" };
        hollow.Gparam.LightSetID = -1;
        var portedHollow = new MSBE.Part.Enemy();
        portedHollow.Gparam.LightSetID = 110; // the Elden Ring enemy's it was copied from
        MapLightSets.Carry(hollow, portedHollow);
        var stray = new MSBE.Part.MapPiece();
        stray.Gparam.LightSetID = 999;
        var msb = new MSBE();
        msb.Parts.MapPieces.AddRange([ported, portedPlain, stray]);
        msb.Parts.Assets.Add(portedChair);
        msb.Parts.Collisions.Add(portedFloor);
        msb.Parts.Enemies.Add(portedEnemy);
        Expect(ported.Gparam.LightSetID == 40 && portedPlain.Gparam.LightSetID == 0 && portedChair.Gparam.LightSetID == 1
               && portedFloor.Gparam.LightSetID == 51 && portedEnemy.Gparam.LightSetID == 111 && portedHollow.Gparam.LightSetID == -1,
            "pieces and objects name DS3's sets (40, the default as 0, 1), floors DS3's floor set 51, a boss DS3's 111, a hollow without one none (not its template's 110)");
        Expect(MapLightSets.Wanted(msb).SetEquals([0, 1, 40, 51, 111, 999]), "the draw params are asked for the DS3 sets the parts name");
        var line = MapLightSets.Finish(msb, new HashSet<int> { 0, 100, 1000, 1100 });
        Expect(stray.Gparam.LightSetID == -1 && ported.Gparam.LightSetID == -1 && portedChair.Gparam.LightSetID == -1 && portedPlain.Gparam.LightSetID == 0
               && portedFloor.Gparam.LightSetID == -1 && portedEnemy.Gparam.LightSetID == -1 && line.Contains("5 on sets the draw params lack"), line);
    }

    private static void Atmosphere()
    {
        // The Caelid colosseum's values (m45_01_0000) and DS3's m30_00 light set 0 and fog 0.
        var host = new GPARAM();
        host.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.873f, 0.873f), new Vector2(-0.873f, 0.873f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.897f, 0.947f, 0.895f, 0.5f), new Vector4(0.897f, 0.947f, 0.895f, 0.5f)),
            P("Directional Light Hemi Color Up", GPARAM.ParamType.Float4, new Vector4(0.945f, 0.945f, 0.945f, 0.1f))));
        host.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 1), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 101)));
        host.Groups.Add(G("VolumetricFog",
            P("VolumetricFog NearDepth", GPARAM.ParamType.Float, 0.1f),
            P("VolumetricFog FarDepth", GPARAM.ParamType.Float, 2000f),
            P("VolumetricFog Global HeightFogOffset", GPARAM.ParamType.Float, -40f),
            P("VolumetricFog Global HeightFogDensity Scale", GPARAM.ParamType.Float, 0.003f),
            P("VolumetricFog Global FixedDensity", GPARAM.ParamType.Float, 0f),
            P("VolumetricFog Global LocalLightScale", GPARAM.ParamType.Float, 1f),
            P("VolumetricFog FogEndDepth", GPARAM.ParamType.Float, 2000f),
            P("VolumetricFog DirLight DirectColor", GPARAM.ParamType.Float4, new Vector4(0.533f, 0.243f, 0.184f, 1.6f)),
            P("VolumetricFog DirLight OppositeColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.05f)),
            P("VolumetricFog SkyLight SkyColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.5f)),
            P("VolumetricFog SkyLight StartDist", GPARAM.ParamType.Float, 3f)));
        var ds3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        ds3.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.768f, -0.96f), new Vector2(-0.209f, 0.367f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.945f, 0.869f, 1.23f), new Vector4(1, 0.963f, 0.948f, 3.265f))));
        ds3.Groups.Add(G("Fog",
            P("Fog-Color", GPARAM.ParamType.Float4, new Vector4(1, 0.932f, 0.814f, 0.12f)),
            P("Fog-heightColor", GPARAM.ParamType.Float4, new Vector4(0.899f, 0.885f, 1, 0))));

        var changes = MapAtmosphere.Apply(host, ds3);
        var light = MapAtmosphere.Group(host, "LightSet");
        var fog = MapAtmosphere.Group(host, "VolumetricFog");
        var sun = light!.Params.Single(p => p.Name1 == "Directional Light DiffColor0");
        Expect((Vector4)sun.Values[sun.ValueIDs.IndexOf(0)] == new Vector4(1, 0.945f, 0.869f, 1.23f * MapLightScale.For(null, null, ds3).Light)
               && ((Vector4)sun.Values[sun.ValueIDs.IndexOf(100)]).W == 3.265f * MapLightScale.For(null, null, ds3).Light,
            $"sets 0 and 100 have DS3's suns on the map's light scale ({string.Join(" / ", sun.Values)})");
        Expect(light.Params.Single(p => p.Name1 == "Directional Light Angle0").Values.SequenceEqual([new Vector2(-0.768f, -0.96f), new Vector2(-0.209f, 0.367f)]), "each set's sun comes from DS3's angle");
        Expect((Vector4)light.Params.Single(p => p.Name1 == "Directional Light Hemi Color Up").Values[0] == new Vector4(0.945f, 0.945f, 0.945f, 0.1f), "other light params stay the host's");
        // No Fog-Dist on this m30: Stormveil's 300 m. The fog's own checks are in FogChecks.
        Expect(MapAtmosphere.Value<float>(fog, "VolumetricFog Global FixedDensity") is { } fd && MathF.Abs(fd - 0.12f * MathF.Log(2) / Ds3Fog.DefaultDist) < 1e-7f
               && MapAtmosphere.Value<float>(fog, "VolumetricFog Global HeightFogDensity Scale") == 0, "the fog is DS3's, the host's height fog gone");
        Expect(MapAtmosphere.Value<int>(MapAtmosphere.Group(host, "ColorGrading"), "Yebis-ColorGrading-Enable") == 0, "colour grading off");
        Expect(changes.Count == 5 && changes[0].StartsWith("one light scale for every map") && changes[4] == "colour grading off", string.Join(" | ", changes));
        // A host whose group is empty (m45_02) takes the light reference's, which itself stays as it was.
        var emptyHost = new GPARAM();
        emptyHost.Groups.Add(G("LightSet"));
        emptyHost.Groups.Add(G("ColorGrading"));
        emptyHost.Unk3s.AddRange([new GPARAM.Unk3(0), new GPARAM.Unk3(1)]);
        var lender = new GPARAM();
        lender.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 0), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 101)));
        lender.Groups[0].Comments = ["base"];
        lender.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0] });
        MapAtmosphere.Apply(emptyHost, ds3, 0, lightReference: lender, gradingLut: 1);
        var filled = MapAtmosphere.Group(emptyHost, "ColorGrading");
        Expect(MapAtmosphere.Value<int>(filled, "Yebis-LutSourceId") == 1 && MapAtmosphere.Value<int>(filled, "Yebis-ColorGrading-Enable") == 1
               && filled!.Comments.Count == 1 && emptyHost.Unk3s[1].ValueIDs.SequenceEqual([0]) && emptyHost.Unk3s[0].ValueIDs.Count == 0
               && MapAtmosphere.Value<int>(MapAtmosphere.Group(lender, "ColorGrading"), "Yebis-LutSourceId") == 101,
            "colour grading: a host with an empty group still grades with DS3's table");
        // DS3's colour grading table (MapColourGrading): the slot keeps DS3's LUT number with grading on.
        var graded = new GPARAM();
        graded.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 1), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 101)));
        var gradedChanges = MapAtmosphere.Apply(graded, new GPARAM(), gradingLut: 3);
        Expect(MapAtmosphere.Value<int>(MapAtmosphere.Group(graded, "ColorGrading"), "Yebis-LutSourceId") == 3 && MapAtmosphere.Value<int>(MapAtmosphere.Group(graded, "ColorGrading"), "Yebis-ColorGrading-Enable") == 1
               && gradedChanges[^1] == "colour grading: DS3's table 3", "DS3's grading table kept: " + string.Join(" | ", gradedChanges));
        var ds3Graded = new GPARAM();
        ds3Graded.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 1), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 3)));
        Expect(MapColourGrading.Ds3Lut(ds3Graded) == 3 && MapColourGrading.Ds3Lut(new GPARAM()) is null && MapColourGrading.TableName(MapId.Parse("m45_00_00_00"), 3) == "m45_00_CGrading0003", "DS3 LUT number and table name");
        // The light reference (m45_01, the High Wall slot's) replaces a Leyndell host's (m45_00) light and exposure,
        // value ID by value ID; DS3's sun direction is still set after it; a param the reference lacks is kept.
        var leyndell = new GPARAM();
        leyndell.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.524f, 1.571f), new Vector2(-0.524f, 1.571f)),
            P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.667f, 0.741f, 0.843f, 0.2f), new Vector4(0.667f, 0.741f, 0.843f, 0.2f)),
            P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, true, true),
            P("Directional Light giOcclusionRate", GPARAM.ParamType.Float, 0.3f, 0.3f)));
        leyndell.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 3.9f), P("GS Presents - ToneMap-Enable AutoExposure", GPARAM.ParamType.Byte, (byte)1),
            P("GS Presents - ToneMap-ToneMapMode", GPARAM.ParamType.IntA, 8), P("GS Presents - ToneMap-Contrast", GPARAM.ParamType.Float, 0.5f)));
        var caelid = new GPARAM();
        caelid.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.873f, 0.873f), new Vector2(-0.873f, 0.873f)),
            P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.702f, 0.785f, 0.843f, 0), new Vector4(0.702f, 0.741f, 0.843f, 0)),
            P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, false, false)));
        caelid.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 3.15f), P("GS Presents - ToneMap-Enable AutoExposure", GPARAM.ParamType.Byte, (byte)0)));
        Expect(MapAtmosphere.UseReferenceLight(leyndell, caelid) > 0 && MapAtmosphere.UseReferenceLight(leyndell, caelid) == 0,
            "applying the reference twice changes nothing");
        var lit = MapAtmosphere.Apply(leyndell, ds3, lightReference: caelid);
        var leyLight = MapAtmosphere.Group(leyndell, "LightSet")!;
        Expect(leyLight.Params.Single(p => p.Name1 == "Directional Light SpecColor1").Values.All(v => ((Vector4)v).W == 0)
               && leyLight.Params.Single(p => p.Name1 == "Directional Enable LocalLight1").Values.All(v => !(bool)v),
            "the reference's fill light (no specular) and local light switches replace the host's");
        Expect(leyLight.Params.Single(p => p.Name1 == "Directional Light Angle0").Values.SequenceEqual([new Vector2(-0.768f, -0.96f), new Vector2(-0.209f, 0.367f)]), "DS3's sun directions still win over the reference's");
        Expect(MapAtmosphere.Value<float>(leyLight, "Directional Light giOcclusionRate") == 0.3f, "a param the reference lacks is kept");
        var tone = MapAtmosphere.Group(leyndell, "Tone Map");
        Expect(MapAtmosphere.Value<float>(tone, "GS Presents - ToneMap-Exposure") == MapAtmosphere.FixedExposure && tone!.Params.Single(p => p.Name1 == "GS Presents - ToneMap-Enable AutoExposure").Values[0] is (byte)0,
            "exposure fixed with auto exposure off");
        Expect(lit.Any(c => c.StartsWith("exposure: fixed at")), string.Join(" | ", lit));
        var ae = new GPARAM();
        ae.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-Enable AutoExposure", GPARAM.ParamType.Byte, (byte)1),
            P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 3.15f),
            P("GS Presents - ToneMap-AutoExposure Adaption Min", GPARAM.ParamType.Float, -8f),
            P("GS Presents - ToneMap-AutoExposure Adaption Max", GPARAM.ParamType.Float, 8f),
            P("GS Presents - ToneMap-AutoExposure Middle Gray", GPARAM.ParamType.Float, -6.4f)));
        var aeTone = MapAtmosphere.Group(ae, "Tone Map");
        Expect(MapAtmosphere.FixDs3Exposure(ae, null) == 2 && MapAtmosphere.Value<float>(aeTone, "GS Presents - ToneMap-Exposure") == MapAtmosphere.FixedExposure
               && aeTone!.Params.Single(p => p.Name1 == "GS Presents - ToneMap-Enable AutoExposure").Values[0] is (byte)0,
            "auto exposure off and exposure fixed (DS3 never moves its exposure)");
        // DS3's tone curve: its film curve at the map's contrast, DS3's saturation and value, no colour fringing; defaults without DS3's.
        GPARAM CurveHost()
        {
            var h = new GPARAM();
            h.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-ToneMapMode", GPARAM.ParamType.IntA, 8), P("GS Presents - ToneMap-Contrast", GPARAM.ParamType.Float, 0.5f),
                P("GS Presents - Chromatic Aberration Enable", GPARAM.ParamType.Byte, (byte)1),
                P("GS Presents - ColorS", GPARAM.ParamType.Float, 1f), P("GS Presents - ColorV", GPARAM.ParamType.Float, 1.2f)));
            return h;
        }
        var curve = CurveHost();
        var ds3Curve = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        ds3Curve.Groups.Add(G("Tone Map", P("Yebis-ColorS", GPARAM.ParamType.Float, 0.8f), P("Yebis-ColorV", GPARAM.ParamType.Float, 1f), P("Yebis-FilmicContrast", GPARAM.ParamType.Float, 0.3f)));
        var curveNote = MapAtmosphere.Ds3ToneCurve(curve, ds3Curve);
        var curveTone = MapAtmosphere.Group(curve, "Tone Map");
        Expect(MapAtmosphere.Value<int>(curveTone, "GS Presents - ToneMap-ToneMapMode") == ToneCurves.PortMode && MapAtmosphere.Value<float>(curveTone, "GS Presents - ToneMap-Contrast") is > 0.479f and < 0.481f
               && MapAtmosphere.Value<float>(curveTone, "GS Presents - ColorS") == 0.8f && MapAtmosphere.Value<float>(curveTone, "GS Presents - ColorV") == 1f
               && curveTone!.Params.Single(p => p.Name1 == "GS Presents - Chromatic Aberration Enable").Values[0] is (byte)0
               && curveNote == "tone curve as DS3's: film curve (mode 7) at contrast 0.48 for DS3's 0.3, ColorS 0.8, ColorV 1, chromatic aberration off",
            $"the slot's tone curve is DS3's: its film curve, DS3's saturation and value, no fringing ({curveNote})");
        var bare = CurveHost();
        MapAtmosphere.Ds3ToneCurve(bare, new GPARAM { Game = GPARAM.GPGame.DarkSouls3 });
        Expect(MapAtmosphere.Value<float>(MapAtmosphere.Group(bare, "Tone Map"), "GS Presents - ColorS") == 0.85f
               && MapAtmosphere.Value<float>(MapAtmosphere.Group(bare, "Tone Map"), "GS Presents - ColorV") == 1f,
            "without DS3's tone map the saturation and value are DS3's usual 0.85 and 1");
        Expect(MapAtmosphere.Value<float>(MapAtmosphere.Group(bare, "Tone Map"), "GS Presents - ToneMap-Contrast") is > 0.319f and < 0.321f, "without DS3's film contrast the curve is the High Wall's");
        Expect(lit.Any(c => c.StartsWith("tone curve as DS3's: film curve (mode 7)")) && MapAtmosphere.Value<int>(tone, "GS Presents - ToneMap-ToneMapMode") == ToneCurves.PortMode,
            "a slot with a light reference takes DS3's tone curve: " + string.Join(" | ", lit));


        // One DS3 light scale for every map (MapLightScale), set by the High Wall (DS3's values from its files).
        GPARAM Ds3Light(float sun, float exposure, float sh)
        {
            var g = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
            g.Groups.Add(G("LightSet", P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.9f, 0.8f, sun))));
            g.Groups.Add(G("Tone Map", P("Yebis-ToneMapExposure", GPARAM.ParamType.Float, exposure)));
            g.Groups.Add(G("Dominant Light", P("Dominant Param  SH Color Scale", GPARAM.ParamType.Float, sh)));
            return g;
        }
        var erRef = new GPARAM();
        erRef.Groups.Add(G("LightSet",
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.9f, 0.95f, 0.9f, 0.5f), new Vector4(0.9f, 0.95f, 0.9f, 0.5f)),
            P("Directional Light SpecColor0", GPARAM.ParamType.Float4, new Vector4(0.9f, 0.95f, 0.9f, 0.5f), new Vector4(0.9f, 0.95f, 0.9f, 0.5f)),
            P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(1, 1, 1, 0.25f), new Vector4(1, 1, 1, 0.25f))));
        var highWall = Ds3Light(1.23f, 2.3f, 0.5f);
        var hw = MapLightScale.For(erRef, highWall, highWall);
        Expect(MathF.Abs(hw.Light - 0.5f / 1.23f) < 1e-4f && hw.Sky == hw.Light,
            $"the High Wall keeps its own-sun scale ({hw.Text})");
        var cathedral = MapLightScale.For(erRef, highWall, Ds3Light(3.8f, 2.0f, 1));
        Expect(MathF.Abs(cathedral.Light - 0.5f / 1.23f * 2 / 2.3f) < 1e-4f && MathF.Abs(cathedral.Sky - 2 * cathedral.Light) < 1e-4f,
            $"the Cathedral: lamps on the High Wall's scale times exposure 2.0/2.3, sky light twice that (SH 1 vs 0.5) ({cathedral.Text})");
        var none = MapLightScale.For(null, null, null);
        Expect(MathF.Abs(none.Light - MapLightScale.ErReferenceSun / MapLightScale.Ds3ReferenceSun) < 1e-4f && none.Sky == none.Light,
            "without files the High Wall's measured values are used");
        // Writing is not checked here: a hand-built GPARAM lacks the sections a real one has. Checked on the real files
        // (2026-11-11): m45_00, m45_01 and m45_02_0000.gparam read and write back byte for byte, and read back changed.

        // DS3's per-place draw params: a collision's scene sub IDs carry over when the variant was written.
        var sceneDs3 = new MSB3();
        var foggy = new MSB3.Part.Collision { Name = "h004500", ModelName = "h004500" };
        foggy.SceneGparam.EventIDs[0] = 0;
        foggy.SceneGparam.EventIDs[1] = 3;
        foggy.SceneGparam.EventIDs[2] = -1;
        foggy.SceneGparam.EventIDs[3] = 0;
        foggy.SceneGparam.Unk40 = 2;
        var lacking = new MSB3.Part.Collision { Name = "h004600", ModelName = "h004600" };
        lacking.SceneGparam.EventIDs[1] = 9;
        sceneDs3.Parts.Collisions.AddRange([foggy, lacking, new MSB3.Part.Collision { Name = "h004700", ModelName = "h004700" }]);
        var sceneEr = new MSBE();
        foreach (var name in new[] { "h004500", "h004600", "h004700" })
        {
            var c = new MSBE.Part.Collision { Name = name, ModelName = name };
            c.SceneGparam.GparamSubID_Base = 5; // the host colosseum's own setting
            sceneEr.Parts.Collisions.Add(c);
        }
        Expect(MapAtmosphere.SceneSubs(foggy).SequenceEqual([3]), "sub IDs past none");
        var plainPlace = new MSB3.Part.Collision { Name = "h004800", ModelName = "h004800" };
        plainPlace.SceneGparam.EventIDs[0] = 4;
        for (int i = 1; i < 4; i++) plainPlace.SceneGparam.EventIDs[i] = -1;
        var baseOnly = new MSB3.Part.Collision { Name = "h004900", ModelName = "h004900" };
        for (int i = 1; i < 4; i++) baseOnly.SceneGparam.EventIDs[i] = -1;
        plainPlace.SceneGparam.Unk40 = -1;
        baseOnly.SceneGparam.Unk40 = 12;
        sceneDs3.Parts.Collisions.AddRange([plainPlace, baseOnly]);
        foreach (var name in new[] { "h004800", "h004900" })
            sceneEr.Parts.Collisions.Add(new MSBE.Part.Collision { Name = name, ModelName = name });
        Expect(MapAtmosphere.Name(sceneDs3, sceneEr, new HashSet<int> { 3, 4 }) == 2, "two collisions name a written variant");
        static string Ids(MSBE.Part.SceneGparamConfig s) => $"{s.GparamSubID_Base},{s.GparamSubID_Override1},{s.GparamSubID_Override2},{s.GparamSubID_Override3}";
        var sc = sceneEr.Parts.Collisions[0].SceneGparam;
        Expect(sc.GparamSubID_Base == 3 && sc.GparamSubID_Override1 == -1 && sc.GparamSubID_Override2 == -1 && sc.GparamSubID_Override3 == -1 && sc.TransitionTime == 2,
            $"DS3's [0,3,-1,0] -> base 3 (Elden Ring draws only the base), nothing else ({Ids(sc)})");
        Expect(Ids(sceneEr.Parts.Collisions[3].SceneGparam) == "4,-1,-1,-1", $"DS3's [4,-1,-1,-1] -> base 4 ({Ids(sceneEr.Parts.Collisions[3].SceneGparam)})");
        Expect(new[] { 1, 2, 4 }.All(i => sceneEr.Parts.Collisions[i].SceneGparam.GparamSubID_Base == -1 && sceneEr.Parts.Collisions[i].SceneGparam.GparamSubID_Override1 == -1),
            "a variant DS3 lacks, a collision with none and DS3's base-only [0,-1,-1,-1] name nothing (the map's own file, not the host's)");
        Expect(sceneEr.Parts.Collisions[3].SceneGparam.TransitionTime == MapAtmosphere.DefaultChangeTime && sceneEr.Parts.Collisions[4].SceneGparam.TransitionTime == 12
               && sceneEr.Parts.Collisions.All(c => c.SceneGparam.TransitionTime > 0),
            "DS3's change time of -1 becomes one Elden Ring finishes, its own times stay, floors without a place included");
        Expect(MapAtmosphere.GparamPath(new MapId(19, 70, 0, 0), 3) == "/param/drawparam/m19_70_0300.gparam.dcx", "variant file name");

        // Nothing to take from DS3: the host's values stay.
        var plain = new GPARAM();
        plain.Groups.Add(G("VolumetricFog", P("VolumetricFog FarDepth", GPARAM.ParamType.Float, 2000f)));
        MapAtmosphere.Apply(plain, new GPARAM());
        Expect(MapAtmosphere.Value<float>(MapAtmosphere.Group(plain, "VolumetricFog"), "VolumetricFog FarDepth") == 2000f, "no DS3 fog: the host's fog stays");
        Expect(MapAtmosphere.GparamPath(MapId.Parse("m45_01_00_00")) == "/param/drawparam/m45_01_0000.gparam.dcx", "slot gparam path");
    }
}
