using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Checks of DS3's fog in Elden Ring's terms (<see cref="Ds3Fog"/>, <see cref="ToneCurves"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> FogChecks()
    {
        yield return ("fog curve: DS3's start, slope and ceiling in Elden Ring's fog", FogCurve);
        yield return ("fog constants: the draw params give what DS3's frame captures hold", FogCaptures);
        yield return ("fog light: Elden Ring's as measured, DS3's picture under every fog", FogLight);
        yield return ("fog draw params: DS3's fog and none of Elden Ring's own terms", FogDrawParams);
    }

    // DS3's fog rows as its draw params have them (read 2026-12-24).
    private static readonly Ds3Fog.Row HighWallFog = new(new(1, 0.9324f, 0.8141f, 0.12f), 120, 20, 1, 0.3f),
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

    // The shader constants of DS3's own frames (PC loop, 2026-12-24).
    private static void FogCaptures()
    {
        static bool Near(float a, float b) => MathF.Abs(a - b) <= 0.002f * MathF.Max(1, MathF.Abs(b));
        foreach (var (row, max, start, k, colour) in new[]
        {
            (HighWallFog, 0.12f, 20f, 0.0083333f, new Vector3(1, 0.86936f, 0.66273f)),
            (SnowfieldFog, 1f, 4f, 0.0833333f, new Vector3(0.18608f, 0.24029f, 0.30142f)),
            (IrithyllFog, 0.7f, 0.5f, 0.001f, new Vector3(0.34602f, 0.74433f, 1)),
        })
        {
            var (curve, light) = (Ds3Fog.CurveOf(row), Ds3Fog.LightOf(row.Colour));
            Expect(Near(curve.Max, max) && Near(curve.Start, start) && MathF.Abs(curve.Halvings / k - 1) < 1e-3f, $"{row.Colour}: {curve}, DS3 {max} {start} {k}");
            Expect(Near(light.X, colour.X) && Near(light.Y, colour.Y) && Near(light.Z, colour.Z), $"{row.Colour}: light {light}, DS3 {colour}");
        }
        // Elden Ring's side, from the port's own High Wall frame: SkyColor 1 0.932394 0.814085 at 1.6.
        Expect(Near(1.6f * (float)ToneCurves.Decode(0.932394), 1.37468f) && Near(1.6f * (float)ToneCurves.Decode(0.814085), 1.02205f) && ToneCurves.Decode(1) == 1,
            "Elden Ring reads a fog colour in 8 bits, to the power 2.2");
        foreach (double light in new[] { 0.02, 0.24, 0.869 })
            Expect(Math.Abs(ToneCurves.Decode(ToneCurves.Encode(light)) / light - 1) < 0.03, $"a light of {light} written and read back: {ToneCurves.Decode(ToneCurves.Encode(light))}");
        // DS3's film curve at the two contrasts read: half light in, on screen.
        Expect(Math.Abs(ToneCurves.Ds3(0.5, 0.15) - 0.4907) < 1e-3 && Math.Abs(ToneCurves.Ds3(0.5, 0.3) - 0.4989) < 1e-3, "DS3's film curve");
        // Strength, offset (with the map's own) and slope.
        foreach (var (row, mapOffset, strength, offset, slope) in new[]
        {
            (new Ds3Fog.HeightRow(new(0.899f, 0.885f, 1, 0), 5, 100, -0.014104372f, 1), 0f, 0f, 100f, -0.0028209f),
            (SnowfieldHeight, 0f, 1f, 27f, 0.033333f),
            (new Ds3Fog.HeightRow(new(0.588f, 0.863f, 1, 0), 3, -22, -0.04f, 0.7f), IrithyllOffset, 0f, -263.76f, -0.013333f),
            (new Ds3Fog.HeightRow(new(0.515f, 0.654f, 0.8f, 0.21972f), 2000, 0, 1, 1), 0f, 0.21972f, 0f, 0.0005f),
        })
        {
            var height = Ds3Fog.Height(row, mapOffset);
            Expect(Near(height.Strength, strength) && Near(height.Offset, offset) && MathF.Abs(height.Slope / slope - 1) < 1e-3f, $"{row}: {height}, DS3 {strength} {offset} {slope}");
        }
        var snow = Ds3Fog.Height(SnowfieldHeight, 0);
        Expect(snow.Amount(22) == 0 && Near(snow.Amount(42), 0.5f) && snow.Amount(60) == 1, "the snowfield's height fog starts at 27 m and is full at 57 m");
        Expect(Ds3Fog.Height(SnowfieldHeight with { Dist = 0 }, 0).Amount(1000) == 0, "no heightDist, no height fog");
        // The fog follows the view behind it by its contrast: a dark view gets 1 - contrast of the colour, a view of light 1 all of it.
        Expect((Ds3Fog.Target(IrithyllFog.Colour, IrithyllFog.Contrast, 0) - 0.45f * Ds3Fog.LightOf(IrithyllFog.Colour)).Length() < 1e-4f
               && Ds3Fog.Target(IrithyllFog.Colour, IrithyllFog.Contrast, 1) == Ds3Fog.LightOf(IrithyllFog.Colour), "the fog's light follows the view by its contrast");
    }

    private static readonly Ds3Fog.HeightRow SnowfieldHeight = new(new(0.431f, 0.49f, 0.549f, 1), 0.3f, 27, 0.01f, 1);
    private const float IrithyllOffset = -241.76f;

    private static void FogLight()
    {
        static double Screen(double y) => 255 * ToneCurves.ToScreen(y);
        // What each game shows for a view of DS3's median brightness (or another) under a share of this fog.
        static (double Ds3, double Port) Shown(Ds3Fog.Row row, float exposure, float filmic, double scene, double hidden)
        {
            double s = ToneCurves.Ds3Light(ToneCurves.FromScreen(scene / 255), filmic);
            double fog = exposure * Ds3Fog.Target(row.Colour, row.Contrast, (float)(s / exposure)).Y;
            var lit = Ds3Fog.Light(row, exposure, filmic);
            double port = ToneCurves.PortLight(ToneCurves.FromScreen(scene / 255)) * (1 - hidden)
                + hidden * Ds3Fog.PortExposure(MapAtmosphere.FixedExposure) * lit.W * ToneCurves.Decode(lit.Y);
            return (Screen(ToneCurves.Ds3((1 - hidden) * s + hidden * fog, filmic)), Screen(ToneCurves.Port(port)));
        }

        // Elden Ring's own opaque fogs, 0.5 grey at four strengths (29 November, exposure 3.9, contrast 1.32): the High Wall's light
        // started 3 m out and the Undead Settlement's 20 m, in a fog of 0.05 per metre that hid from the camera on.
        foreach (var (start, shown) in new[] { (3, new[] { 70, 142, 219, 247 }), (20, new[] { 39, 86, 165, 233 }) })
            foreach (var (strength, screen) in new[] { 0.03, 0.125, 0.5, 2 }.Zip(shown))
            {
                double seen = Screen(ToneCurves.Port(Ds3Fog.PortExposure(3.9) * strength * ToneCurves.Decode(0.5) * Math.Exp(-0.05 * start), 1.32));
                Expect(Math.Abs(seen - screen) < 20, $"opaque grey fog of strength {strength} from {start} m shows {seen:0}, in game {screen}");
            }
        // The same grey at half strength, at the port's own exposure and curve: 142 to 144 on every map without a grading table
        // (24 December, 16 views at Irithyll, the Smouldering Lake, the snowfield and Gael's arena).
        double grey = Screen(ToneCurves.Port(Ds3Fog.PortExposure(1.4) * 0.5 * ToneCurves.Decode(0.5), 0.75));
        Expect(Math.Abs(grey - 143.5) < 1.5, $"an opaque grey fog of strength 0.5 shows {grey:0.0}, in game 142 to 144");
        var snow = Ds3Fog.Light(SnowfieldFog, 2, 0.3f);
        Expect(MathF.Max(snow.X, MathF.Max(snow.Y, snow.Z)) is > 0.999f and < 1.001f && snow.X < snow.Y && snow.Y < snow.Z, $"the snowfield's fog is written blue, its brightness as the strength ({snow})");

        // Every fog: exact at DS3's median brightness under all of it. At the darkest and the brightest tenth it is off by as much as
        // the port's tone curve differs from DS3's there (High Wall, a view of 73: 120 to DS3's 131).
        foreach (var (row, exposure, filmic) in new[] { (SnowfieldFog, 2f, 0.3f), (HighWallFog, 2.3f, 0.15f), (IrithyllFog, 1.52f, 0.3f), (GaelFog, 2f, 0.3f) })
        {
            double full = Math.Min(Ds3Fog.CurveOf(row).Max, Ds3Fog.MaxHidden);
            var (ds3, port) = Shown(row, exposure, filmic, 34, full);
            Expect(Math.Abs(ds3 - port) < 0.5, $"{row.Colour}: a median view under all the fog shows {port:0.0}, DS3 {ds3:0.0}");
            foreach (double scene in new[] { 16.0, 73 })
            {
                (ds3, port) = Shown(row, exposure, filmic, scene, full);
                Expect(Math.Abs(ds3 - port) < 12, $"{row.Colour}: a view of {scene} under all the fog shows {port:0.0}, DS3 {ds3:0.0}");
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
}
