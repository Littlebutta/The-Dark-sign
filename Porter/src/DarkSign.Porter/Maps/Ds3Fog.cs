using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's distance fog as its own shader draws it, and the Elden Ring fog that draws the same. One rule for every map,
/// every place and every fog row.
/// <para>
/// <b>DS3</b> (GXLightComposite, read by the PC loop 2026-12-24, reports/ds3-shaders on claude/blue-shade-ab-reports):
/// <code>
/// amount = max * (1 - 2^(-(distance - start) * k))
/// target = colour * (1 + contrast * (luma(scene) - 1))
/// out    = scene * (1 - amount) + target * amount          (the lit scene, before the tone curve)
/// </code>
/// <b>Elden Ring</b> (GXVolumetricFog, same page): scene * T + light, T = exp(-density * distance), and the light is the
/// fog's own times (1 - T). Both are exponentials in distance, so density = max * k * ln 2 starting at DS3's start gives
/// DS3's slope there, and ending the fog where it hides max gives DS3's ceiling. In between Elden Ring's fog is a
/// little ahead of DS3's: at most by 34% of a max of 0.12, 23% of 0.55, 4% of 0.95.
/// </para>
/// <para>
/// DS3's distance fog knows nothing of height, sun or lamps, so Elden Ring's terms for them are off
/// (<see cref="Apply"/>): its height growth (up to twice the density below the play height; the High Wall's jail stood
/// at 2.09x), its sunward and shaded glow, and lamp light scattered in the fog.
/// </para>
/// <para>
/// <b>DS3's height fog</b> comes after the distance fog, over its result, with its own colour and the same contrast
/// (<see cref="Height"/>): it covers what lies above or below a height, however near. Elden Ring's fog can't do that, so it isn't
/// in the draw params.
/// </para>
/// <para>
/// <b>One row for all.</b> Elden Ring has one fog by distance, so every slot takes DS3's fog row 0, which DS3 draws nearly
/// everything with, the sky included (DS3's sky shaders have the same fog, and Elden Ring's covers the domes by what it
/// hides at its end: reports/night-1129/game6). Pieces that name a row of their own (the far seas and towers, 300 and 310, and
/// the domes of the Undead Settlement and Irithyll) can't get it from here: they have to be drawn with it. The far haze that stood in for them, ending the fog farther out, hid 0.28 of the High Wall's sky where DS3 hides 0.12.
/// </para>
/// <para>
/// <b>The colour.</b> DS3's shader gets the draw params' colour squared, channel by channel. Elden Ring reads its fog colour as an
/// sRGB colour, measured twice: opaque fog of 0.2 0.4 0.8 shows as 49 112 200 to 63 136 217 of 255 (sRGB: 51 102 204;
/// reports/night-1129/game6), and PR 517, which decoded the colour itself, had it decoded twice (Gael's arena, Filianore's
/// Rest and the Chapel room came out brighter from a darker light: FOG2). So the light is worked out in DS3's squares
/// and written sRGB-encoded.
/// </para>
/// </summary>
public static class Ds3Fog
{
    // ---- What DS3's CPU does to the draw params before the shader sees them. Read from frame captures of DS3 at the High
    // ---- Wall, the Painted World's snowfield and flower field, and Irithyll (2026-12-24, by the PC loop): all four agree.

    /// <summary>k times Fog-Dist: how many times the clear share halves over Fog-Dist.</summary>
    public const float HalvingsPerDist = 1;

    /// <summary>The shader's max: the colour's fourth value times fogAlpha (0.7 in Irithyll).</summary>
    public static float MaxOf(float colourW, float fogAlpha) => Math.Clamp(colourW * fogAlpha, 0, 1);

    /// <summary>The shader's contrast: fogContrast.</summary>
    public static float ContrastOf(float fogContrast) => Math.Clamp(fogContrast, 0, 1);

    /// <summary>The shader's colour, distance and height fog alike: the draw params' squared per channel. Values over 1 are
    /// kept (Irithyll's sky: 4 becomes 16).</summary>
    public static Vector3 LightOf(Vector4 colour) => new(colour.X * colour.X, colour.Y * colour.Y, colour.Z * colour.Z);

    /// <summary>The light DS3 mixes a view towards, before exposure: the fog's colour, following the view's own luminance
    /// (<paramref name="scene"/>, before exposure too) by the row's fogContrast. Distance and height fog alike.</summary>
    public static Vector3 Target(Vector4 colour, float fogContrast, float scene) =>
        LightOf(colour) * (1 + ContrastOf(fogContrast) * (scene - 1));

    // ---- How bright Elden Ring draws its fog: one measured point.

    /// <summary>
    /// The snowfield in game with PR 516 (2026-12-23): SkyColor 0.431 0.49 0.549 at strength 1.6 showed black rock far behind the
    /// fog as 127 of 255 (green), at these tone settings. Other settings follow from it: the contrast through
    /// <see cref="ToneCurves.Port"/>, the exposure through <see cref="PortLightPerColourAt"/>. UNPROVEN for the other maps: the same
    /// strength read 2 to 4 times brighter in Gael's arena. FOG3's run O (opaque grey fog in every slot) measures it.
    /// </summary>
    public const float MeasuredColour = 0.49f, MeasuredStrength = 1.6f, MeasuredScreen = 127 / 255f, MeasuredContrast = 0.75f, MeasuredExposure = 1.4f;

    /// <summary>
    /// The port's light (<see cref="ToneCurves.Port"/>'s x) for a fog of decoded colour 1 at strength 1, at an exposure
    /// (GS Presents ToneMap-Exposure). The exposure counts in stops: one more doubles all light, the fog's included. Seen
    /// where only the exposure changed (3.9, 3.15, 2.6; reports/night-1129/light1/L1): the floor's light changed by 1.64
    /// and 1.45 and the sky's by 1.63 and 1.41, where stops give 1.68 and 1.46 and a plain factor 1.24 and 1.21.
    /// </summary>
    public static double PortLightPerColourAt(double exposure) =>
        ToneCurves.PortLight(ToneCurves.FromScreen(MeasuredScreen), MeasuredContrast) / (MeasuredStrength * ToneCurves.Decode(MeasuredColour))
        * Math.Pow(2, exposure - MeasuredExposure);

    /// <summary><see cref="PortLightPerColourAt"/> the exposure every slot draws at.</summary>
    public static readonly double PortLightPerColour = PortLightPerColourAt(MapAtmosphere.FixedExposure);

    /// <summary>
    /// The scene brightness the fog is matched at: DS3's median, 34 of 255 on average over its shots of 19 bonfires on 12
    /// maps (2026-12-23). DS3's fog follows the scene behind it (contrast) and the games' tone curves differ, so one light
    /// can only be exact for one scene brightness.
    /// </summary>
    public const float SceneScreen = 34 / 255f;

    /// <summary>The most Elden Ring's fog hides: a DS3 fog of max 1 never quite gets there, and an exponential has no end
    /// at 1.</summary>
    public const float MaxHidden = 0.98f;

    /// <summary>The farthest the fog may end (the host files' own depth), and its nearest start (Elden Ring's own).</summary>
    public const float MaxEnd = 2000, MinStart = 0.1f;

    /// <summary>Fog-Dist when DS3 has none: Stormveil's reach.</summary>
    public const float DefaultDist = 300;

    /// <summary>One fog row of DS3's draw params, as written.</summary>
    public readonly record struct Row(Vector4 Colour, float Dist, float DistOffset, float Alpha, float Contrast);

    /// <summary>DS3's fog as its shader gets it.</summary>
    /// <param name="Halvings">k: the clear share halves this many times per metre.</param>
    public readonly record struct Curve(float Max, float Start, float Halvings)
    {
        /// <summary>The share of the view the fog takes at a distance.</summary>
        public float Amount(float distance) =>
            distance <= Start ? 0 : Math.Clamp(Max * (1 - MathF.Pow(2, -(distance - Start) * Halvings)), 0, 1);
    }

    /// <summary>Elden Ring's fog: constant density per metre from Start to End, the same share past it.</summary>
    public readonly record struct ErFog(float Density, float Start, float End)
    {
        /// <inheritdoc cref="Curve.Amount"/>
        public float Amount(float distance) => 1 - MathF.Exp(-Density * Math.Clamp(distance - Start, 0, End - Start));
    }

    /// <summary>A fog row of DS3's Fog group (0 is the map's own), or null when it has no colour.</summary>
    public static Row? Read(GPARAM.Group? ds3Fog, int id = 0)
    {
        if (At<Vector4>(ds3Fog, "Fog-Color", id) is not { } colour)
            return null;
        return new Row(colour, At<float>(ds3Fog, "Fog-Dist", id) ?? 0, At<float>(ds3Fog, "Fog-DistOffset", id) ?? 0,
            At<float>(ds3Fog, "Fog-fogAlpha", id) ?? 1, At<float>(ds3Fog, "Fog-fogContrast", id) ?? 0);
    }

    /// <summary>The value of a row. Row 0 falls back to the first value, as a file may number its only row otherwise.</summary>
    private static T? At<T>(GPARAM.Group? group, string name, int id) where T : struct
    {
        var p = group?.Params.FirstOrDefault(x => x.Name1 == name);
        if (p is null)
            return null;
        int i = p.ValueIDs?.IndexOf(id) ?? -1;
        if (i < 0 && id == 0)
            i = 0;
        return i >= 0 && i < p.Values.Count && p.Values[i] is T value ? value : null;
    }

    public static Curve CurveOf(Row row) => new(
        MaxOf(row.Colour.W, row.Alpha),
        Math.Clamp(row.DistOffset, MinStart, MaxEnd),
        HalvingsPerDist / (row.Dist > 0 ? row.Dist : DefaultDist));

    /// <summary>The Elden Ring fog with DS3's start, slope and ceiling.</summary>
    public static ErFog ToEldenRing(Curve ds3)
    {
        float hidden = Math.Min(ds3.Max, MaxHidden);
        float density = ds3.Max * ds3.Halvings * MathF.Log(2);
        if (hidden <= 0 || density <= 0)
            return new ErFog(0, ds3.Start, ds3.Start + DefaultDist);
        return new ErFog(density, ds3.Start, Math.Clamp(EndFor(hidden, density, ds3.Start), ds3.Start + 1, Math.Max(ds3.Start + 1, MaxEnd)));
    }

    /// <summary>Where a fog of <paramref name="density"/> per metre from <paramref name="start"/> hides a share.</summary>
    public static float EndFor(float hidden, float density, float start) => start - MathF.Log(1 - hidden) / density;

    /// <summary>
    /// The fog's light as Elden Ring's SkyColor (an sRGB colour and a strength): what makes a view of DS3's median
    /// brightness (<see cref="SceneScreen"/>), under all the fog DS3 lays over it, show as it does in DS3. DS3's side is
    /// its own formula, exposure and film curve; the port's side is the port's curve. While the two curves differ the
    /// result isn't a plain factor: the port's curve lifts dark light (reports/tone-curve), so a dark fog needs less light
    /// than its colour says. With DS3's curve in the port it becomes the colour times its contrast share, exact for every
    /// view; until then a dark view under little of a bright fog comes out too light (16 of 255 under a quarter of the High
    /// Wall's fog: 56 to DS3's 47).
    /// </summary>
    public static Vector4 Light(Row row, float exposure, float filmicContrast)
    {
        double hidden = Math.Clamp(MaxOf(row.Colour.W, row.Alpha), 0.01, MaxHidden), median = MedianLight(exposure, filmicContrast), scene = median * exposure;
        double Port(double ds3Light) => ToneCurves.PortLight(ToneCurves.Ds3(ds3Light, filmicContrast));
        float Channel(float colour)
        {
            double mixed = Port((1 - hidden) * scene + hidden * exposure * Math.Max(0, colour));
            return (float)(Math.Max(0, (mixed - (1 - hidden) * Port(scene)) / hidden) / PortLightPerColour);
        }
        var ds3 = Target(row.Colour, row.Contrast, (float)median);
        var light = new Vector3(Channel(ds3.X), Channel(ds3.Y), Channel(ds3.Z));
        float strength = Math.Max(light.X, Math.Max(light.Y, light.Z));
        if (strength <= 0)
            return Vector4.Zero;
        light /= strength;
        return new Vector4((float)ToneCurves.Encode(light.X), (float)ToneCurves.Encode(light.Y), (float)ToneCurves.Encode(light.Z), strength);
    }

    /// <summary>The light, before exposure, that DS3 shows as its median brightness (<see cref="SceneScreen"/>).</summary>
    public static double MedianLight(float exposure, float filmicContrast) =>
        ToneCurves.Ds3Light(ToneCurves.FromScreen(SceneScreen), filmicContrast) / exposure;

    /// <summary>One row of DS3's height fog, as written. The colour's fourth value is its strength.</summary>
    public readonly record struct HeightRow(Vector4 Colour, float Dist, float Offset, float Intensity, float Alpha);

    /// <summary>DS3's height fog as its shader gets it: it grows from the height <paramref name="Offset"/>, upwards when
    /// <paramref name="Slope"/> is over 0 and downwards when it is under.</summary>
    public readonly record struct HeightCurve(float Strength, float Offset, float Slope)
    {
        /// <summary>The share of the view the fog takes at a height, at any distance.</summary>
        public float Amount(float y) => Math.Clamp(Math.Clamp((y - Offset) * Slope, 0, 1) * Strength, 0, 1);
    }

    /// <summary>A height fog row of DS3's Fog group, or null when it has no height colour.</summary>
    public static HeightRow? ReadHeight(GPARAM.Group? ds3Fog, int id = 0) =>
        At<Vector4>(ds3Fog, "Fog-heightColor", id) is not { } colour ? null
            : new HeightRow(colour, At<float>(ds3Fog, "Fog-heightDist", id) ?? 0, At<float>(ds3Fog, "Fog-HeightOffset", id) ?? 0,
                At<float>(ds3Fog, "Fog-heightFogIntencity", id) ?? 0, At<float>(ds3Fog, "Fog-fogAlpha", id) ?? 1);

    /// <summary>
    /// DS3's height fog in the world. Read from the same captures: the slope is heightFogIntencity / heightDist, and the
    /// height counts from the map's own offset (MapOffset; Irithyll -22 in the file, -241.76 of offset, -263.76 in the shader).
    /// The layout's own heights are world heights as they are (the camera stood at -261.9 by Irithyll's bonfire 3700954, -263.4
    /// in the layout), so only the fog's height takes the offset.
    /// <para>UNPROVEN: fogAlpha thins it as it does the distance fog (1 wherever the captures had a height fog), and a heightDist of
    /// 0, which only rows with untouched values have, is no height fog.</para>
    /// </summary>
    public static HeightCurve Height(HeightRow row, float mapOffsetY) => row.Dist > 0
        ? new HeightCurve(MaxOf(row.Colour.W, row.Alpha), row.Offset + mapOffsetY, row.Intensity / row.Dist)
        : new HeightCurve(0, row.Offset + mapOffsetY, 0);

    /// <summary>The exposure and film contrast a DS3 map is drawn with (<see cref="MapLightScale.ExposureOf"/>); the High
    /// Wall's where the file has none.</summary>
    public static (float Exposure, float FilmicContrast) ToneOf(GPARAM ds3) => (
        MapLightScale.ExposureOf(ds3) is > 0 and var e ? e : MapLightScale.Ds3ReferenceExposure,
        MapAtmosphere.Value<float>(MapAtmosphere.Group(ds3, "Tone Map"), "Yebis-FilmicContrast") ?? 0.15f);

    /// <summary>Writes DS3's fog into Elden Ring draw params in place, or keeps the host's when either side has none.
    /// Returns a note for the log.</summary>
    public static string Apply(GPARAM gparam, GPARAM ds3)
    {
        var fog = MapAtmosphere.Group(gparam, "VolumetricFog");
        var ds3Fog = MapAtmosphere.Group(ds3, "Fog");
        if (fog is null)
            return "fog: no volumetric fog in the host; kept";
        if (Read(ds3Fog) is not { } row)
            return "fog: no fog colour in DS3; kept";
        var curve = CurveOf(row);
        var er = ToEldenRing(curve);
        var (exposure, filmic) = ToneOf(ds3);
        var light = Light(row, exposure, filmic);

        void Set(string name, object value) => MapAtmosphere.SetAll(fog, "VolumetricFog " + name, _ => value);
        Set("Global FixedDensity", er.Density);
        Set("NearDepth", er.Start);
        Set("FarDepth", er.End);
        Set("FogEndDepth", er.End);
        Set("SkyLight SkyColor", light);
        // The light starts where the density does: air that hides without giving light would darken the view.
        Set("SkyLight StartDist", er.Start);
        // Nothing DS3's distance fog doesn't have.
        Set("Global HeightFogDensity Scale", 0f);
        Set("DirLight DirectColor", light with { W = 0 });
        Set("DirLight OppositeColor", light with { W = 0 });
        Set("Global LocalLightScale", 0f);

        var inv = CultureInfo.InvariantCulture;
        string C(Vector4 v) => string.Create(inv, $"{v.X:F2} {v.Y:F2} {v.Z:F2}");
        return string.Create(inv, $"fog: DS3 hides {curve.Max:0.##} from {curve.Start:0.#} m, halving every {1 / curve.Halvings:0.#} m, in {C(row.Colour)} at contrast {row.Contrast:0.##} (exposure {exposure:0.##}) -> density {er.Density:0.#####} to {er.End:0} m, lit {C(light)} at {light.W:0.###}");
    }
}
