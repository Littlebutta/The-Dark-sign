using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Checks of DS3's fog in Elden Ring's terms (<see cref="Ds3Fog"/>, <see cref="ToneCurves"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> FogChecks()
    {
        yield return ("fog curve: DS3's start, slope and ceiling in Elden Ring's fog", FogCurve);
        yield return ("fog light: the snowfield as measured, dark fogs darker, DS3's colour on screen", FogLight);
        yield return ("fog draw params: DS3's fog and none of Elden Ring's own terms", FogDrawParams);
        yield return ("far haze: the fog goes on for DS3's far scenery rows", FogFarHaze);
    }

    // DS3's fog rows as its draw params have them (read 2026-12-24).
    private static readonly Ds3Fog.Row HighWallFog = new(new(1, 0.932f, 0.814f, 0.12f), 120, 20, 1, 0.3f),
        IrithyllFog = new(new(0.588f, 0.863f, 1, 1), 1000, 0.5f, 0.7f, 0.55f),
        GaelFog = new(new(0.188f, 0.196f, 0.204f, 0.55f), 120, 25, 1, 0.25f),
        SnowfieldFog = new(new(0.431f, 0.49f, 0.549f, 1), 12, 4, 1, 0);

    private static void FogCurve()
    {
        foreach (var row in new[] { HighWallFog, IrithyllFog, GaelFog, SnowfieldFog })
        {
            var ds3 = Ds3Fog.CurveOf(row);
            var er = Ds3Fog.ToEldenRing(ds3);
            string what = $"{row.Colour}: {ds3} -> {er}";
            Expect(ds3.Amount(ds3.Start) == 0 && er.Amount(er.Start) == 0 && er.Start == ds3.Start, "nothing hidden up to DS3's start; " + what);
            float step = row.Dist / 1000;
            Expect(MathF.Abs(er.Amount(er.Start + step) / ds3.Amount(ds3.Start + step) - 1) < 0.01f, "the same slope at the start; " + what);
            float far = Math.Min(er.End, Ds3Fog.MaxEnd);
            Expect(MathF.Abs(er.Amount(1e6f) - er.Amount(er.End)) < 1e-6f && (er.End >= Ds3Fog.MaxEnd || MathF.Abs(er.Amount(er.End) - Math.Min(ds3.Max, Ds3Fog.MaxHidden)) < 1e-3f),
                "DS3's ceiling, held past the end; " + what);
            for (float d = ds3.Start; d < far; d += far / 200)
                Expect(er.Amount(d) - ds3.Amount(d) is > -1e-3f and var over && over < 0.35f * ds3.Max, $"never far from DS3's curve at {d:0} m ({er.Amount(d):0.###} against {ds3.Amount(d):0.###}); " + what);
        }
        Expect(MathF.Abs(Ds3Fog.CurveOf(IrithyllFog).Max - 0.7f) < 1e-6f, "fogAlpha thins the fog");
        var none = Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(HighWallFog with { Colour = new(1, 1, 1, 0) }));
        Expect(none.Density == 0 && none.Amount(1000) == 0 && none.End > none.Start + 1, $"a DS3 fog of no strength is no fog, over a depth Elden Ring can slice ({none})");
        var zero = Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(new(new(0.5f, 0.5f, 0.5f, 0.3f), 0, 0, 1, 0)));
        Expect(zero.Start == Ds3Fog.MinStart && float.IsFinite(zero.Density) && zero.End > zero.Start, $"no Fog-Dist and no offset: Stormveil's reach from Elden Ring's near depth ({zero})");
    }

    private static void FogLight()
    {
        static double Screen(double y) => 255 * ToneCurves.ToScreen(y);
        // What each game shows for a view of DS3's median brightness (or another) under a share of this fog.
        static (double Ds3, double Port) Shown(Ds3Fog.Row row, float exposure, float filmic, double scene, double hidden)
        {
            double s = ToneCurves.Ds3Light(ToneCurves.FromScreen(scene / 255), filmic), c = Ds3Fog.ContrastOf(row.Contrast);
            double fog = exposure * Ds3Fog.LightPerColour * ToneCurves.Decode(row.Colour.Y) * (1 + c * (s / exposure - 1));
            var lit = Ds3Fog.Light(row, exposure, filmic);
            double port = ToneCurves.PortLight(ToneCurves.FromScreen(scene / 255)) * (1 - hidden)
                + hidden * Ds3Fog.PortLightPerColour * lit.W * ToneCurves.Decode(lit.Y);
            return (Screen(ToneCurves.Ds3((1 - hidden) * s + hidden * fog, filmic)), Screen(ToneCurves.Port(port)));
        }

        // The calibration point, which every change to the fog must keep: the snowfield's light is the one measured in
        // game, 1.6 of DS3's own colour (0.431 0.49 0.549) at exposure 1.4, written as the sRGB colour Elden Ring reads.
        // Another exposure takes that strength down by as much as it lifts the picture.
        float measured = Ds3Fog.WhiteoutStrength * MathF.Pow(2, Ds3Fog.WhiteoutToneExposure - MapAtmosphere.FixedExposure);
        var snow = Ds3Fog.Light(SnowfieldFog, 2, 0.3f);
        var decoded = new Vector3((float)ToneCurves.Decode(snow.X), (float)ToneCurves.Decode(snow.Y), (float)ToneCurves.Decode(snow.Z)) * snow.W;
        Expect(MathF.Abs(decoded.Y / (measured * (float)ToneCurves.Decode(0.49)) - 1) < 0.03f && MathF.Max(snow.X, MathF.Max(snow.Y, snow.Z)) is > 0.999f and < 1.001f,
            $"the snowfield's light {snow}, decoded {decoded}");
        var (whiteDs3, white) = Shown(SnowfieldFog, 2, 0.3f, 34, Ds3Fog.MaxHidden);
        Expect(Math.Abs(whiteDs3 - 125) < 2 && Math.Abs(white - whiteDs3) < 0.5, $"the whiteout shows DS3's own colour, 125 of 255: DS3 {whiteDs3:0.0}, port {white:0.0}");
        Expect(Math.Abs(Ds3Fog.PortLightPerColourAt(3.4) / Ds3Fog.PortLightPerColourAt(1.4) - 4) < 1e-6, "two stops more exposure give the same fog four times the light");

        // Every other fog: exact at DS3's median brightness under all its fog, close at the darkest and the brightest tenth.
        foreach (var (row, exposure, filmic) in new[] { (HighWallFog, 2.3f, 0.15f), (IrithyllFog, 1.52f, 0.3f), (GaelFog, 2f, 0.3f) })
        {
            double full = Math.Min(Ds3Fog.CurveOf(row).Max, Ds3Fog.MaxHidden);
            var (ds3, port) = Shown(row, exposure, filmic, 34, full);
            Expect(Math.Abs(ds3 - port) < 0.5, $"{row.Colour}: a median view under all the fog shows {port:0.0}, DS3 {ds3:0.0}");
            foreach (double scene in new[] { 16.0, 73 })
            {
                (ds3, port) = Shown(row, exposure, filmic, scene, full);
                Expect(Math.Abs(ds3 - port) < 8, $"{row.Colour}: a view of {scene} under all the fog shows {port:0.0}, DS3 {ds3:0.0}");
            }
        }
        // Gael's dark grey fog: DS3 darkens a bright view with it, and so must the port.
        var (_, dim) = Shown(GaelFog, 2, 0.3f, 73, 0.4);
        Expect(dim < 73, $"a dark fog darkens a bright view ({dim:0.0})");
        Expect(Ds3Fog.Light(new(new(0, 0, 0, 0.5f), 60, 10, 1, 0), 2, 0.3f) is { W: 0 } or { X: >= 0 }, "a black fog gives no negative light");
    }

    private static GPARAM FogHost()
    {
        var host = new GPARAM();
        host.Groups.Add(G("VolumetricFog",
            P("VolumetricFog NearDepth", GPARAM.ParamType.Float, 0.1f),
            P("VolumetricFog FarDepth", GPARAM.ParamType.Float, 2000f),
            P("VolumetricFog FogEndDepth", GPARAM.ParamType.Float, 2000f),
            P("VolumetricFog Global FixedDensity", GPARAM.ParamType.Float, 0f),
            P("VolumetricFog Global LocalLightScale", GPARAM.ParamType.Float, 1f),
            P("VolumetricFog Global HeightFogDensity Scale", GPARAM.ParamType.Float, 0.003f, 0.003f),
            P("VolumetricFog SkyLight SkyColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.5f)),
            P("VolumetricFog SkyLight StartDist", GPARAM.ParamType.Float, 3f),
            P("VolumetricFog DirLight DirectColor", GPARAM.ParamType.Float4, new Vector4(0.533f, 0.243f, 0.184f, 1.6f)),
            P("VolumetricFog DirLight OppositeColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.05f))));
        return host;
    }

    private static GPARAM FogDs3(Ds3Fog.Row row)
    {
        var ds3 = new GPARAM();
        ds3.Groups.Add(G("Fog", P("Fog-Color", GPARAM.ParamType.Float4, row.Colour), P("Fog-Dist", GPARAM.ParamType.Float, row.Dist),
            P("Fog-DistOffset", GPARAM.ParamType.Float, row.DistOffset), P("Fog-fogAlpha", GPARAM.ParamType.Float, row.Alpha),
            P("Fog-fogContrast", GPARAM.ParamType.Float, row.Contrast)));
        ds3.Groups.Add(G("Tone Map", P("Yebis-ToneMapExposure", GPARAM.ParamType.Float, 1.52f), P("Yebis-FilmicContrast", GPARAM.ParamType.Float, 0.3f)));
        return ds3;
    }

    private static void FogDrawParams()
    {
        var host = FogHost();
        var ds3 = FogDs3(IrithyllFog);
        Expect(Ds3Fog.Read(MapAtmosphere.Group(ds3, "Fog")) == IrithyllFog, "DS3's row read back");
        Expect(Ds3Fog.ToneOf(ds3) == (1.52f, 0.3f), "the map's own exposure and film contrast");
        var note = MapAtmosphere.Apply(host, ds3).Single(c => c.StartsWith("fog"));
        var fog = MapAtmosphere.Group(host, "VolumetricFog");
        float F(string name) => MapAtmosphere.Value<float>(fog, "VolumetricFog " + name) ?? float.NaN;
        Vector4 V(string name) => MapAtmosphere.Value<Vector4>(fog, "VolumetricFog " + name) ?? default;
        var want = Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(IrithyllFog));
        Expect(F("Global FixedDensity") == want.Density && F("NearDepth") == 0.5f && F("SkyLight StartDist") == 0.5f && F("FogEndDepth") == want.End && F("FarDepth") == want.End,
            $"density {F("Global FixedDensity")} from {F("NearDepth")} to {F("FogEndDepth")} m ({want})");
        Expect(fog!.Params.Single(p => p.Name1.EndsWith("HeightFogDensity Scale")).Values.All(v => (float)v == 0) && F("Global LocalLightScale") == 0
               && V("DirLight DirectColor").W == 0 && V("DirLight OppositeColor").W == 0, "no height growth, no sun and no lamps in the fog, in every row");
        Expect(V("SkyLight SkyColor") == Ds3Fog.Light(IrithyllFog, 1.52f, 0.3f), $"lit by the sky term alone ({V("SkyLight SkyColor")})");
        Expect(note.Contains("DS3 hides 0.7 from 0.5 m"), note);
    }

    private static void FogFarHaze()
    {
        // The High Wall's fog 0, its far sea (row 300) and far towers (row 310), and two near rows no far piece uses.
        var rows = G("Fog", P("Fog-Color", GPARAM.ParamType.Float4, HighWallFog.Colour, new Vector4(0.5f, 0.5f, 0.5f, 0.9f),
                new Vector4(0.5f, 0.5f, 0.5f, 0.9f), new Vector4(0.63f, 0.59f, 0.55f, 0.3f), new Vector4(0.59f, 0.55f, 0.51f, 0.5f)),
            P("Fog-Dist", GPARAM.ParamType.Float, 120f, 50f, 60f, 1850f, 850f), P("Fog-DistOffset", GPARAM.ParamType.Float, 20f, 10f, 10f, 1500f, 220f));
        foreach (var p in rows.Params)
            p.ValueIDs[4] = 310;
        var fog = Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(HighWallFog));
        Expect(Ds3Fog.FarHaze(rows, fog, new HashSet<int> { 300, 310 }) is { Row: 300, Hidden: 0.3f, End: Ds3Fog.MaxFarHazeEnd }, "the farthest far row sets the end, no farther than where the sky dims");
        var thick = fog with { Density = 0.001f };
        Expect(Ds3Fog.FarHaze(rows, thick, new HashSet<int> { 300, 310 }) is { Row: 300 } h && MathF.Abs(thick.Amount(1e6f) - 0.12f) < 0.08f
               && MathF.Abs((thick with { End = h.End }).Amount(1e6f) - 0.3f) < 1e-3f, "the fog ends where it hides the row's share");
        Expect(Ds3Fog.FarHaze(rows, fog, new HashSet<int> { 100, 200 }) is null && Ds3Fog.FarHaze(rows, fog, new HashSet<int>()) is null && Ds3Fog.FarHaze(rows, fog, null) is null,
            "near rows and rows no piece names don't count");
        Expect(Ds3Fog.FarHaze(rows, fog with { End = 900 }, new HashSet<int> { 300 }) is null, "a fog that already goes farther keeps its end");
    }
}
