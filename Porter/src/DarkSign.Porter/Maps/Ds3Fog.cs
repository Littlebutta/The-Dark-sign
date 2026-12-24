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
/// at 2.09x), its sunward and shaded glow, and lamp light scattered in the fog. DS3's own height fog (Fog-height...) is
/// a second layer with its own colour; it isn't ported.
/// </para>
/// <para>
/// <b>The colour.</b> Both games read their fog colour as an sRGB colour. For Elden Ring this was measured twice: opaque
/// fog of 0.2 0.4 0.8 shows as 49 112 200 to 63 136 217 of 255 (sRGB: 51 102 204; reports/night-1129/game6), and PR 517,
/// which decoded the colour itself, had it decoded twice (Gael's arena, Filianore's Rest and the Chapel room came
/// out brighter from a darker light: FOG2). So the colour is written encoded.
/// </para>
/// </summary>
public static class Ds3Fog
{
    // ---- What DS3's CPU does to the draw params before the shader sees them. Not in the shader, so not read yet: the
    // ---- DS3 frame captures (High Wall, snowfield, Irithyll) give these. Everything else here follows from them.

    /// <summary>k times Fog-Dist: how many times the clear share halves over Fog-Dist. UNPROVEN: 1 fits the
    /// snowfield (its fog was right at 0.0576 per metre, this gives 0.0578), where a thicker fog would look the same.</summary>
    public const float HalvingsPerDist = 1;

    /// <summary>The shader's max. UNPROVEN: the colour's fourth value times fogAlpha (0.7 in Irithyll, 1 on the other
    /// maps' fog 0).</summary>
    public static float MaxOf(float colourW, float fogAlpha) => Math.Clamp(colourW * fogAlpha, 0, 1);

    /// <summary>The shader's contrast. UNPROVEN: fogContrast, 0 on exactly the two places with the whiteout's plain
    /// colour and 0.15 to 0.55 elsewhere.</summary>
    public static float ContrastOf(float fogContrast) => Math.Clamp(fogContrast, 0, 1);

    /// <summary>
    /// DS3's fog light for a decoded colour of 1, before exposure. Solved, not read: DS3's whiteout (0.431 0.49 0.549,
    /// contrast 0, exposure 2) shows as its own colour (126 of 255 for 0.49, red over green 0.88, blue over green 1.12), and
    /// this is what DS3's film curve needs for that.
    /// </summary>
    public static readonly double LightPerColour =
        ToneCurves.Ds3Light(ToneCurves.FromScreen(WhiteoutGrey), WhiteoutFilmicContrast) / (WhiteoutExposure * ToneCurves.Decode(WhiteoutGrey));

    // ---- The one measured point both games share: the Painted World's snowfield (place 1), all fog.

    /// <summary>The snowfield's fog colour (green), and the exposure and film contrast DS3 draws the Painted World with.</summary>
    public const float WhiteoutGrey = 0.49f, WhiteoutExposure = 2, WhiteoutFilmicContrast = 0.3f;

    /// <summary>
    /// The SkyColor strength at which Elden Ring shows that colour as DS3 does (p50 122 to DS3's 126, PR 516 in game
    /// 2026-12-23), and the tone settings it was measured with. Other settings follow from it: the contrast through
    /// <see cref="ToneCurves.Port"/>, the exposure through <see cref="PortLightPerColourAt"/>. UNPROVEN for the other maps: the
    /// same strength read 2 to 4 times brighter in Gael's arena. FOG3's run O (opaque grey fog in every slot) measures it.
    /// </summary>
    public const float WhiteoutStrength = 1.6f, WhiteoutToneContrast = 0.75f, WhiteoutToneExposure = 1.4f;

    /// <summary>
    /// The port's light (<see cref="ToneCurves.Port"/>'s x) for a fog of decoded colour 1 at strength 1, at an exposure
    /// (GS Presents ToneMap-Exposure). The exposure counts in stops: one more doubles all light, the fog's included. Seen
    /// where only the exposure changed (3.9, 3.15, 2.6; reports/night-1129/light1/L1): the floor's light changed by 1.64
    /// and 1.45 and the sky's by 1.63 and 1.41, where stops give 1.68 and 1.46 and a plain factor 1.24 and 1.21.
    /// </summary>
    public static double PortLightPerColourAt(double exposure) =>
        ToneCurves.PortLight(ToneCurves.FromScreen(WhiteoutGrey), WhiteoutToneContrast) / (WhiteoutStrength * ToneCurves.Decode(WhiteoutGrey))
        * Math.Pow(2, exposure - WhiteoutToneExposure);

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
        double hidden = Math.Clamp(MaxOf(row.Colour.W, row.Alpha), 0.01, MaxHidden), contrast = ContrastOf(row.Contrast);
        double scene = ToneCurves.Ds3Light(ToneCurves.FromScreen(SceneScreen), filmicContrast);
        double Port(double ds3Light) => ToneCurves.PortLight(ToneCurves.Ds3(ds3Light, filmicContrast));
        float Channel(float colour)
        {
            double fog = exposure * LightPerColour * ToneCurves.Decode(colour) * (1 + contrast * (scene / exposure - 1));
            double mixed = Port((1 - hidden) * scene + hidden * Math.Max(0, fog));
            return (float)(Math.Max(0, (mixed - (1 - hidden) * Port(scene)) / hidden) / PortLightPerColour);
        }
        var light = new Vector3(Channel(row.Colour.X), Channel(row.Colour.Y), Channel(row.Colour.Z));
        float strength = Math.Max(light.X, Math.Max(light.Y, light.Z));
        if (strength <= 0)
            return Vector4.Zero;
        light /= strength;
        return new Vector4((float)ToneCurves.Encode(light.X), (float)ToneCurves.Encode(light.Y), (float)ToneCurves.Encode(light.Z), strength);
    }

    /// <summary>The exposure and film contrast a DS3 map is drawn with (<see cref="MapLightScale.ExposureOf"/>); the High
    /// Wall's where the file has none.</summary>
    public static (float Exposure, float FilmicContrast) ToneOf(GPARAM ds3) => (
        MapLightScale.ExposureOf(ds3) is > 0 and var e ? e : MapLightScale.Ds3ReferenceExposure,
        MapAtmosphere.Value<float>(MapAtmosphere.Group(ds3, "Tone Map"), "Yebis-FilmicContrast") ?? 0.15f);

    /// <summary>The fog rows the DS3 layout's map pieces name (other than 0 and -1): the rows DS3 really draws scenery with.</summary>
    public static HashSet<int> FarRows(MSB3 ds3Msb) =>
        ds3Msb.Parts.MapPieces.Select(p => p.Gparam.FogParamID).Where(id => id > 0).ToHashSet();

    /// <summary>A DS3 fog row counts as far scenery's when its Fog-DistOffset plus Fog-Dist is this far out or farther.</summary>
    public const float FarRowDistance = 800;

    /// <summary>The farthest the fog may keep thickening for far scenery: at 1000 m the sky at the horizon dimmed.</summary>
    public const float MaxFarHazeEnd = 500;

    /// <summary>
    /// The far haze: where the fog ends so that DS3's far scenery is hazed too. DS3 fogs it by rows of its own, set on
    /// those pieces: the High Wall's far sea (m9010xx, fog 300) at up to 0.3, its far towers (fog 310) at up to 0.5, while
    /// fog 0 stops at 0.12. Elden Ring has one fog by distance, so it goes on, at its own density, until it hides what the
    /// row reaching farthest hides, no farther than <see cref="MaxFarHazeEnd"/>. Null when the map has no such row; only rows
    /// the map's own pieces name count (<see cref="FarRows"/>), as the files hold rows no piece uses.
    /// <para>FogEndDepth is what moves the far view (in game on the High Wall, reports/night-1129 game3 and game6): the far
    /// sea was 0% hidden with the end at 140 m, 42% at 500, 85% at 1000 and all of it at 2000, near walls never changed,
    /// and FarDepth and analytical fog did nothing.</para>
    /// </summary>
    public static (int Row, float Hidden, float End)? FarHaze(GPARAM.Group? ds3Fog, ErFog fog, IReadOnlySet<int>? usedRows)
    {
        if (ds3Fog is null || fog.Density <= 0 || usedRows is null || usedRows.Count == 0)
            return null;
        (int Id, float Hidden, float Far)? best = null;
        foreach (int id in usedRows.Where(id => id != 0).Order())
        {
            if (Read(ds3Fog, id) is not { Dist: > 0 } row)
                continue;
            float far = row.Dist + Math.Max(0, row.DistOffset), hidden = Math.Min(MaxOf(row.Colour.W, row.Alpha), MaxHidden);
            if (far >= FarRowDistance && hidden > 0 && !(best is { } b && b.Far >= far))
                best = (id, hidden, far);
        }
        if (best is not { } used)
            return null;
        float end = Math.Min(EndFor(used.Hidden, fog.Density, fog.Start), MaxFarHazeEnd);
        return end > fog.End ? (used.Id, used.Hidden, end) : null;
    }

    /// <summary>Writes DS3's fog into Elden Ring draw params in place, or keeps the host's when either side has none.
    /// Returns a note for the log.</summary>
    public static string Apply(GPARAM gparam, GPARAM ds3, IReadOnlySet<int>? farRows = null)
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
        var far = FarHaze(ds3Fog, er, farRows);
        float end = far?.End ?? er.End;

        void Set(string name, object value) => MapAtmosphere.SetAll(fog, "VolumetricFog " + name, _ => value);
        Set("Global FixedDensity", er.Density);
        Set("NearDepth", er.Start);
        Set("FarDepth", end);
        Set("FogEndDepth", end);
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
        return string.Create(inv, $"fog: DS3 hides {curve.Max:0.##} from {curve.Start:0.#} m, halving every {1 / curve.Halvings:0.#} m, in {C(row.Colour)} at contrast {row.Contrast:0.##} (exposure {exposure:0.##}) -> density {er.Density:0.#####} to {er.End:0} m, lit {C(light)} at {light.W:0.###}")
               + (far is { } f ? string.Create(inv, $"; far haze: DS3 fog {f.Row} hides {f.Hidden:0.##} of its far scenery, so the fog goes on to {f.End:0} m") : "");
    }
}
