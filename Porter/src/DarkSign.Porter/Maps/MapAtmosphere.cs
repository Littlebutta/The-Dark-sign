using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The colour of a slot's light and air. A slot used to keep its Elden Ring colosseum's draw params (gparam), made
/// for a small arena: Caelid's red fog lit at 1.6 (map 2 looked red), Leyndell's golden colour grading (LUT 101) and
/// thick fog out to 2 km (map 1's mountains hidden). This writes the slot's own gparam from the host's, so every
/// format detail and every setting not named here stays Elden Ring's, with:
/// <list type="bullet">
/// <item>LightSet and Tone Map: the light reference's (<see cref="LightReference"/>, m45_01, the same for every slot),
/// with the sun's direction from DS3's light set 0 (the one nearly every DS3 map piece names), turned by DS3's map
/// offset (<see cref="SunTurn"/>).</item>
/// <item>VolumetricFog: lit and as thick as comes closest on screen to DS3's fog 0 (<see cref="FogMatch"/>), with
/// the sunward glow from <see cref="FogColours"/>; it reaches as far as DS3's (<see cref="Reach"/>), starts where
/// DS3's starts (<see cref="FogStart"/>) and hides its share at the height the map is played at
/// (<see cref="DepthFog"/>).</item>
/// <item>ColorGrading off, so no colosseum's tint is laid over DS3's colours.</item>
/// </list>
/// Bloom and every other group stay the host's.
/// </summary>
public static class MapAtmosphere
{
    // Stormveil Castle m10_00_0000.gparam, first time of day (read 2026-11-11).
    public const float FogFarDepth = 300, FogEndDepth = 300, FogDistribution = 0.06f, FogDensity = 0.004f;
    public const float FogDirectStrength = 0.3f;

    /// <summary>
    /// Elden Ring's fog light (SkyColor and OppositeColor, colour times W) that shows on screen as white, per unit of
    /// light (<see cref="FogMatch"/>). Measured on the Painted World's Ariandel snowfield, where DS3's place 1 fog
    /// hides everything past 16 m and the screen shows its colour (0.431 0.49 0.549): lit at 1.6 per unit of that
    /// colour, the whiteout matched DS3's (p50 122 to 133, DS3 109 to 166; at Stormveil's 0.05 it was 51 to 71, at
    /// 0.4 87 to 100; in game 2026-12-23, reports/fog-audit). Green 0.49 on screen is 0.205 of white's light, so
    /// white is 1.6 x 0.49 / 0.205 = 3.83.
    /// </summary>
    public const float Ds3FogLight = 3.83f;

    /// <summary>How Elden Ring's fog is set to look like one DS3 fog row: the share of the view it hides at DS3's
    /// reach (<see cref="DepthFog"/>) and its light (SkyColor and OppositeColor).</summary>
    public readonly record struct FogLook(float Hidden, Vector4 Light);

    /// <summary>
    /// Elden Ring's fog for a DS3 fog colour (Fog-Color: a colour and, as the fourth value, how much of the view it
    /// takes at DS3's reach). DS3 mixes its fog colour into the finished picture: on screen, a pixel goes that share
    /// of the way to the colour. Elden Ring's fog is light added before the picture is finished: it hides a share of
    /// the scene's light and adds its own. One can't copy the other exactly, so the hidden share and the light are
    /// the pair that comes closest to DS3's mix over every screen brightness from black to white (least squares in
    /// screen values, <see cref="FogMixError"/>), with the light no brighter than DS3's colour. The colour is DS3's
    /// turned from a screen colour into light; <see cref="Ds3FogLight"/> sets how bright that is. A channel over 1
    /// (DS3 writes some in rows other than fog 0, the Catacombs' 2.837 3.036 3.213) can't show brighter than white on
    /// screen, so it counts as 1.
    /// <para>Where DS3's fog hides everything (the snowfield, strength 1) the screen shows its colour and this is
    /// exact. A dark fog hides a little more and is lit far darker than its screen colour suggests; a thin bright fog
    /// (the High Wall's cream at 0.12) hides much less, lit up to its colour.</para>
    /// <para>Why (2026-12-23, after PR 516 lit every fog at 1.6 per unit of its DS3 colour, measured against DS3 at
    /// 21 spots of other maps, reports/fog1/pr516/other-maps): 7 spots came out further from DS3 and none closer, the
    /// mean gap 13.8 to 17.2. The High Wall jail went from 28 to 53 (DS3 28): its darkest tenth of pixels rose from
    /// 12 to 27 at every heading, as did the Consumed King's Garden's, a grey veil DS3 doesn't have. The port fed
    /// DS3's screen colour in as light. The snowfield shows it: DS3's fog colour is red over green 0.88 and blue over
    /// green 1.12, DS3's snowfield shows 0.87 to 0.89 and 1.10 to 1.13, and the port's showed 0.93 to 0.94 and 1.06,
    /// what that colour gives when taken as light (0.945 and 1.05). Added as light, a fog lifts dark pixels far more
    /// than DS3's mix does: 2 % of the High Wall's cream as the port lit it lifts black to 25 on screen, where DS3's mix gives 5.
    /// Fitted to DS3's mix (green light, Elden Ring's units), the High Wall's fog hides 0.03 at 140 m (was 0.12) lit
    /// at 3.3 (was 1.5), the Ringed City's dark grey 0.72 (was 0.55) lit at 0.11 (was 0.31), the Archives' grey 0.195
    /// lit at 0.41 (was 0.77), the chapel cellar's 0.965 lit at 0.2 (was 0.41), Champion's Gravetender's 0.5 lit at
    /// 0.89 (was 0.92); the snowfield is unchanged in brightness (0.78) and takes DS3's blue.</para>
    /// </summary>
    public static FogLook FogMatch(Vector4 ds3Colour)
    {
        var key = ds3Colour;
        if (FogLooks.TryGetValue(key, out var known))
            return known;
        var screen = Vector3.Clamp(new Vector3(ds3Colour.X, ds3Colour.Y, ds3Colour.Z), Vector3.Zero, Vector3.One);
        var light = new Vector3(ToLight(screen.X), ToLight(screen.Y), ToLight(screen.Z));
        float grey = 0.2126f * light.X + 0.7152f * light.Y + 0.0722f * light.Z;
        float share = Math.Clamp(ds3Colour.W, 0, 1);
        float hidden = 0, greyLight = grey;
        if (share > 0 && grey > 0)
            (hidden, greyLight) = FitMix(share, ToScreen(grey), grey);
        var lit = light * (grey > 0 ? greyLight / grey : 0) * Ds3FogLight;
        float max = Math.Max(lit.X, Math.Max(lit.Y, lit.Z));
        var look = new FogLook(hidden, max > 0 ? new Vector4(lit / max, max) : Vector4.Zero);
        FogLooks[key] = look;
        return look;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Vector4, FogLook> FogLooks = new();

    /// <summary>Screen brightnesses <see cref="FitMix"/> compares DS3's mix and Elden Ring's fog at (black to white).</summary>
    private const int MixSteps = 50;

    /// <summary>
    /// How far, in screen values (0 to 1, root mean square over black to white), Elden Ring's fog hiding
    /// <paramref name="hidden"/> of the scene and adding <paramref name="light"/> (in units of white's light) comes
    /// out from DS3 mixing <paramref name="share"/> of the way to screen colour <paramref name="colour"/>.
    /// </summary>
    public static float FogMixError(float share, float colour, float hidden, float light)
    {
        double sum = 0;
        for (int i = 0; i <= MixSteps; i++)
        {
            float s = i / (float)MixSteps;
            float ds3 = Math.Min(1, (1 - share) * s + share * colour);
            float er = ToScreen((1 - hidden) * ToLight(s) + hidden * light);
            sum += (er - ds3) * (er - ds3);
        }
        return (float)Math.Sqrt(sum / (MixSteps + 1));
    }

    /// <summary>The hidden share (0 to 1, steps of 0.005) and light (0 to <paramref name="maxLight"/>) with the least
    /// <see cref="FogMixError"/>.</summary>
    private static (float Hidden, float Light) FitMix(float share, float colour, float maxLight)
    {
        (float Error, float Hidden, float Light) best = (float.MaxValue, 0, maxLight);
        for (int step = 0; step <= 200; step++)
        {
            float hidden = step / 200f, lo = 0, hi = maxLight;
            for (int i = 0; i < 40; i++)
            {
                float a = lo + (hi - lo) * 0.382f, b = lo + (hi - lo) * 0.618f;
                if (FogMixError(share, colour, hidden, a) < FogMixError(share, colour, hidden, b))
                    hi = b;
                else
                    lo = a;
            }
            float light = (lo + hi) / 2, error = FogMixError(share, colour, hidden, light);
            if (error < best.Error - 1e-7f)
                best = (error, hidden, light);
        }
        return (best.Hidden, best.Light);
    }

    /// <summary>A screen value (sRGB, 0 to 1; DS3 writes some colours over 1) as light.</summary>
    public static float ToLight(float screen) =>
        screen <= 0.04045f ? Math.Max(0, screen) / 12.92f : MathF.Pow((screen + 0.055f) / 1.055f, 2.4f);

    /// <summary>Light as a screen value (sRGB), clamped to 0 to 1.</summary>
    public static float ToScreen(float light) =>
        light <= 0.0031308f ? Math.Max(0, light) * 12.92f : Math.Min(1, 1.055f * MathF.Pow(light, 1 / 2.4f) - 0.055f);

    /// <summary>
    /// Where Elden Ring's fog starts: DS3's Fog-DistOffset (its distance fog starts that far from the camera: the
    /// Painted World 10 m, its places 3 to 25 m), at most half the reach, at least Elden Ring's own 0.1. Elden Ring
    /// fills the air from the camera out (NearDepth 0.1): with the brighter fog light (<see cref="Ds3FogLight"/>) the
    /// whiteout hid the player 3 m away and a hut DS3 shows clear stood in grey fog (p50 73 to 76, DS3 14 to 31).
    /// Starting at DS3's distance kept the player clear and the snowstorm beyond, and the hut fell to 42 to 44 (in
    /// game 2026-12-23).
    /// <para>The fog's light starts there too (SkyLight StartDist, Elden Ring's distance before which the air takes no
    /// sky light; the hosts' 3 m): NearDepth is where Elden Ring's fog volume begins, and the hall still had a pale
    /// veil over its near walls (p10 16 to 30) where DS3's fog only starts 15 m out.</para>
    /// </summary>
    public static float FogStart(GPARAM.Group? ds3Fog, float reach) =>
        Math.Clamp(Value<float>(ds3Fog, "Fog-DistOffset") ?? 0, MinFogStart, Math.Max(MinFogStart, reach / 2));

    public const float MinFogStart = 0.1f;

    /// <summary>
    /// The strength (fourth value) of DS3's fog 0 colour on the maps whose fog looked right after the port took DS3's
    /// colours: m40_00 0.256, m31_00 0.268 (read 2026-11-13). DS3 keeps a colour and how strongly it applies apart, as
    /// Elden Ring does with its light colours. m30_00's fog colour is a bright cream (1, 0.932, 0.814) at 0.12, less
    /// than half that: written as the colour alone, map 2's haze came out more than twice as bright as maps 1 and 3
    /// and cream-yellow where DS3 shows a dim neutral one. The colour is scaled by its strength over this.
    /// </summary>
    public const float Ds3FogStrength = 0.26f;

    /// <summary>
    /// DS3's fog colours with their own strengths applied: the distance colour times its strength over
    /// <see cref="Ds3FogStrength"/>, the height colour times its strength (DS3 writes 1 or nearly where it draws height
    /// fog). A height colour of strength 0 means DS3 draws no height fog there (m30_00), so the rest of the fog takes
    /// the distance colour. No channel goes above 1. Only the first (the sunward glow, DirectColor) is still written:
    /// the fog's own light is <see cref="FogMatch"/>'s.
    /// </summary>
    public static (Vector4 Direct, Vector4 Others) FogColours(Vector4 colour, Vector4? height)
    {
        static Vector4 Scaled(Vector4 c, float by)
        {
            var v = new Vector3(c.X, c.Y, c.Z) * Math.Max(0, by);
            var max = Math.Max(v.X, Math.Max(v.Y, v.Z));
            if (max > 1)
                v /= max;
            return new Vector4(v, c.W);
        }
        var direct = Scaled(colour, colour.W / Ds3FogStrength);
        var rest = height is { } h && h.W > 0 ? Scaled(h, Math.Min(1, h.W)) : direct;
        return (direct, rest);
    }

    public static string GparamPath(MapId id) => $"/param/drawparam/m{id.Area:D2}_{id.Block:D2}_0000.gparam.dcx";

    /// <summary>DS3's own draw params of a map, by archive path (the .dcx form first).</summary>
    public static IEnumerable<string> Ds3GparamPaths(MapId id)
    {
        yield return $"/param/drawparam/m{id.Area:D2}_{id.Block:D2}_0000.gparam.dcx";
        yield return $"/param/drawparam/m{id.Area:D2}_{id.Block:D2}_0000.gparam";
    }

    /// <summary>port-maps step: writes the slot's gparam. Returns a line for the log.</summary>
    public static string Write(PorterContext ctx, GameArchives ds3, GameArchives er, MapId ds3Id, MapId erId, MapId hostId, MSB3 ds3Msb,
        MSBE? layout = null, ISet<int>? lightSets = null)
    {
        var hostPath = GparamPath(hostId);
        if (!er.Contains(hostPath))
            return $"atmosphere: the host has no draw params ({hostPath.TrimStart('/')}); nothing written";
        var source = Ds3GparamPaths(ds3Id).FirstOrDefault(ds3.Contains);
        if (source is null)
            return "atmosphere: the DS3 map has no draw params; the host's stay";
        var (hostBytes, compression) = er.ReadWithCompression(hostPath);
        var gparam = GPARAM.Read(hostBytes);
        var ds3Draw = GPARAM.Read(ds3.Read(source));
        var reference = ReadLightReference(er);
        var ds3Reference = MapLightScale.ReadDs3(ds3, MapLightScale.Ds3Reference);
        var wanted = layout is null ? null : MapLightSets.Wanted(layout);
        var characters = wanted is null ? null : MapLightSets.CharacterOnly(layout!);
        var floors = wanted is null ? null : MapLightSets.FloorOnly(layout!);
        var changes = Apply(gparam, ds3Draw, GroundHeight(ds3Msb), MapLighting.OffsetDegrees(ds3Msb), wanted, Layer(ds3Msb), characters, reference, ds3Reference, FarFogRows(ds3Msb), floors,
            gradingLut: Grading(ds3Draw));
        var target = ctx.ModPath(MapPorter.ModParts(GparamPath(erId)));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, DcxPack.Compress(gparam.Write(), compression));
        if (lightSets is not null && Group(gparam, "LightSet") is { } written)
            lightSets.UnionWith(MapLightSets.Ids(written));
        if (layout is not null)
            changes.Add(WriteScenes(ctx, ds3, ds3Id, erId, ds3Msb, layout, hostBytes, compression, ds3.Read(source),
                (host, draw, sub) => Apply(host, draw, GroundHeight(ds3Msb), MapLighting.OffsetDegrees(ds3Msb), wanted, PlaceLayer(ds3Msb, sub), characters, reference, ds3Reference, FarFogRows(ds3Msb), floors,
                    ds3Base: GPARAM.Read(ds3.Read(source)), gradingLut: Grading(draw))));
        return "atmosphere: " + string.Join("; ", changes);

        // DS3's colour grading table for these draw params, carried to the slot's area file (MapColourGrading).
        int? Grading(GPARAM ds3Params) => MapColourGrading.Take(ds3, ds3Id, erId, MapColourGrading.Ds3Lut(ds3Params));
    }

    /// <summary>The draw params file of a map's place variant <paramref name="sub"/> (1-99: mAA_BB_0N00), the one a
    /// collision's scene setting switches to while the player stands on it.</summary>
    public static string GparamPath(MapId id, int sub) => $"/param/drawparam/m{id.Area:D2}_{id.Block:D2}_{sub:D2}00.gparam.dcx";

    /// <summary>DS3's own draw params of a map's place variant, by archive path (the .dcx form first).</summary>
    public static IEnumerable<string> Ds3GparamPaths(MapId id, int sub)
    {
        yield return $"/param/drawparam/m{id.Area:D2}_{id.Block:D2}_{sub:D2}00.gparam.dcx";
        yield return $"/param/drawparam/m{id.Area:D2}_{id.Block:D2}_{sub:D2}00.gparam";
    }

    /// <summary>The place variants a DS3 collision's scene setting names (the four slots, -1 or 0 for none past the first).</summary>
    public static IEnumerable<int> SceneSubs(MSB3.Part.Collision c) =>
        c.SceneGparam?.EventIDs?.Where(id => id > 0).Select(id => (int)id) ?? [];

    /// <summary>
    /// DS3's draw params per place (2026-11-21 playtest: "the painted world is too clear, it looks like it doesn't
    /// have any of its weather effects"). DS3 changes a map's fog and light from place to place: a collision's scene
    /// setting (MSB3 SceneGparam: four sub IDs, read 2026-11-21) names a variant file mAA_BB_0N00.gparam the game
    /// switches to while the player stands on it. The Painted World ships eight (m45_00_0100 to 0800, fog reaching
    /// 12 to 100 m at 0.25 to 1 of the view, far thicker than its base file's) and 77 of its 187 collisions name one.
    /// The port read only the base file (mAA_BB_0000), so the whole map had its one, lightest fog. Elden Ring has the
    /// same switch (MSBE collision SceneGparam: base and three overrides, the "hundredths place" of the gparam file),
    /// so each variant DS3 names is written for the slot from the host's base file with the variant's colours and fog
    /// (<paramref name="apply"/>, the same conversion as the base file), and each ported collision takes DS3's sub
    /// IDs. A variant DS3 lacks is not named. Every other ported collision gets "none", so no collision keeps the host
    /// colosseum's settings. Returns a line for the log.
    /// <para>A DS3 variant holds only what it changes (<see cref="MergePlace"/>), so it is laid over DS3's base file
    /// first: written alone, the place files lacked every light set the variant leaves out.</para>
    /// </summary>
    public static string WriteScenes(PorterContext ctx, GameArchives ds3, MapId ds3Id, MapId erId, MSB3 ds3Msb, MSBE layout,
        byte[] hostBytes, DCX.CompressionInfo compression, byte[] ds3BaseBytes, Func<GPARAM, GPARAM, int, List<string>> apply)
    {
        var wanted = ds3Msb.Parts.Collisions.SelectMany(SceneSubs).Where(n => n <= 99).Distinct().Order().ToList();
        var written = new SortedSet<int>();
        var missing = new List<int>();
        var heights = new List<string>();
        foreach (var sub in wanted)
        {
            var source = Ds3GparamPaths(ds3Id, sub).FirstOrDefault(ds3.Contains);
            if (source is null)
            {
                missing.Add(sub);
                continue;
            }
            var gparam = GPARAM.Read(hostBytes);
            apply(gparam, MergePlace(GPARAM.Read(ds3BaseBytes), GPARAM.Read(ds3.Read(source))), sub);
            var target = ctx.ModPath(MapPorter.ModParts(GparamPath(erId, sub)));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, DcxPack.Compress(gparam.Write(), compression));
            written.Add(sub);
            var place = PlaceLayer(ds3Msb, sub);
            heights.Add(string.Create(CultureInfo.InvariantCulture, $"{sub} at {place.Height:F0}"));
        }
        int named = Name(ds3Msb, layout, written);
        if (wanted.Count == 0)
            return "places: DS3 changes no draw params by place on this map";
        return $"places: {written.Count} of DS3's per-place draw params written (sub IDs {string.Join(", ", written)}), named by {named} collisions; their fog from where each is played ({string.Join(", ", heights)}; the map at {Layer(ds3Msb).Height:F0})"
               + (missing.Count > 0 ? $"; DS3 lacks {string.Join(", ", missing)}" : "");
    }

    /// <summary>
    /// DS3's draw params of a place: its base file with the variant's values laid over it. A DS3 variant file holds
    /// only what it changes (m51_00_0200, the place file of Darkeater Midir's cave: light set 100 only, fog row 0
    /// blue at 0.8 of the view, no Env Map or light scattering values). The port converted the variant alone, so
    /// the place file it wrote lacked every light set DS3 keeps from the base file: in the cave (all of Midir's
    /// collisions name place 2) the 387 pieces on DS3's set 2 named a set the active file did not have, and the cave
    /// drew near black (1.0.877 to 1.0.894, after #394 gave pieces DS3's sets). Each value the variant has replaces
    /// the base file's value of the same param and ID; a param or group only the variant has is added.
    /// <paramref name="baseFile"/> is changed and returned.
    /// </summary>
    public static GPARAM MergePlace(GPARAM baseFile, GPARAM variant)
    {
        foreach (var vg in variant.Groups)
        {
            var bg = baseFile.Groups.FirstOrDefault(g => g.Name1 == vg.Name1);
            if (bg is null)
            {
                if (vg.Params.Any(p => p.Values.Count > 0))
                    baseFile.Groups.Add(vg);
                continue;
            }
            foreach (var vp in vg.Params.Where(p => p.Values.Count > 0))
            {
                var bp = bg.Params.FirstOrDefault(p => p.Name1 == vp.Name1);
                if (bp is null)
                {
                    bg.Params.Add(vp);
                    continue;
                }
                bool comments = bg.Params.Count > 0 && bg.Params[0] == bp && bg.Comments.Count == bp.Values.Count;
                for (int i = 0; i < vp.Values.Count && i < vp.ValueIDs.Count; i++)
                {
                    int at = bp.ValueIDs.IndexOf(vp.ValueIDs[i]);
                    if (at >= 0 && at < bp.Values.Count)
                    {
                        bp.Values[at] = vp.Values[i];
                        continue;
                    }
                    // Keep IDs in order, as the files do.
                    int insert = bp.ValueIDs.FindIndex(id => id > vp.ValueIDs[i]);
                    if (insert < 0)
                        insert = bp.ValueIDs.Count;
                    bp.ValueIDs.Insert(insert, vp.ValueIDs[i]);
                    bp.Values.Insert(insert, vp.Values[i]);
                    bp.TimeOfDay?.Insert(insert, vp.TimeOfDay is { } t && i < t.Count ? t[i] : 0f);
                    if (comments)
                        bg.Comments.Insert(insert, "");
                }
            }
        }
        return baseFile;
    }

    /// <summary>
    /// Sets each ported collision's scene setting from its DS3 collision (same name): Elden Ring's base sub ID is the
    /// last place DS3 names that was written (<paramref name="available"/>); every other collision gets none (-1, the
    /// map's own draw params). Returns how many collisions name a variant.
    /// <para>Why only the base (in game 2026-12-23, Painted World): DS3 writes most of its places as [0, n] (the
    /// Painted World 77 collisions, Irithyll 39, the High Wall 20; Farron Keep, the Cathedral and the Ringed City
    /// write [n] instead). The port copied that as base 0 and Override1 n, and Elden Ring never drew the place: the
    /// Ariandel snowfield kept the map's own haze where DS3 has its place 1 whiteout (fog out to 16 m). Vanilla Elden
    /// Ring never names an override or base 0 (m10_00, m11_00, m16_00: base -1 or a place, overrides all -1); with the
    /// place as the base, and the fog lit as <see cref="Ds3FogLight"/> says, the snowstorm showed in game. Unchanged: DS3's [0, -1, ...] stays -1, which in Elden Ring
    /// is the map's own file, as DS3's base 0 is.</para>
    /// </summary>
    public static int Name(MSB3 ds3Msb, MSBE layout, IReadOnlySet<int> available)
    {
        var byName = ds3Msb.Parts.Collisions.GroupBy(c => c.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        int named = 0;
        foreach (var part in layout.Parts.Collisions)
        {
            var scene = new MSBE.Part.SceneGparamConfig();
            if (byName.TryGetValue(part.Name, out var src) && src.SceneGparam?.EventIDs is { } ids
                && ids.LastOrDefault(id => id > 0 && available.Contains(id)) is var place and > 0)
            {
                scene.GparamSubID_Base = place;
                scene.TransitionTime = src.SceneGparam.Unk40;
                named++;
            }
            part.SceneGparam = scene;
        }
        return named;
    }

    /// <summary>
    /// Where the DS3 map's ground is: the height that only one in twenty of its enemies and player points stand
    /// below. Elden Ring's height fog thickens below its offset, and DS3's maps sit far from height 0 (Firelink Shrine
    /// near -60, m31_00 near -200), so the fog starts there instead of at Stormveil's 0 and the
    /// places the player walks get Stormveil's thickness or less. Collisions can't tell: m30_00's all stand at 0
    /// with their floors in the model, m40_00's all at 7. Measured: m40_00 -98, m30_00 -44, m31_00 -209.
    /// </summary>
    public static float GroundHeight(MSB3 ds3)
    {
        var heights = ds3.Parts.Enemies.Select(e => e.Position.Y).Concat(ds3.Parts.Players.Select(p => p.Position.Y)).Order().ToList();
        return heights.Count == 0 ? 0 : heights[heights.Count / 20];
    }

    /// <summary>
    /// The sun's angle (elevation, yaw in radians) in the layout's space: DS3's yaw turned by the map offset's
    /// <paramref name="offsetDegrees"/>. DS3 keeps a map's lighting in the map's own space, like its lamps (.btl) and
    /// light probes (.btpb), which the map offset moves into place (<see cref="MapLighting.PortLights"/>,
    /// <see cref="MapBakedLight.ReadProbes"/>); the map pieces themselves are already placed in the layout. Measured on
    /// Firelink Shrine's probes (map 1, offset 28 degrees), whose first-order terms carry DS3's baked sunlight: in the
    /// map's own space their sunward pull peaks at a yaw of 90 to 100 degrees, where light set 0 puts the sun (89),
    /// not at the 61 the unturned angle would mean there (<see cref="MapBakedLight.SunYawFromProbes"/>). Up to this
    /// change the sun kept DS3's angle as written, so on Undead Settlement (map 3, offset -156 degrees) it shone from
    /// almost the opposite side to the one DS3's baked shade was made for: the realtime shadows fell where DS3's
    /// baked light (now the rooms' and streets' light volumes) is brightest, and the shade DS3 baked lay where Elden
    /// Ring's sun shines, so roofs seemed to cast shade in some places and none in others. Map 2 has no offset.
    /// </summary>
    public static Vector2 SunTurn(Vector2 angle, float offsetDegrees)
    {
        var yaw = angle.Y + offsetDegrees * MathF.PI / 180f;
        // Kept within -pi to pi like DS3's and Elden Ring's own values.
        yaw = MathF.IEEERemainder(yaw, 2 * MathF.PI);
        return angle with { Y = yaw };
    }

    /// <summary>
    /// Why the light set keeps the host's values (2026-11-25): Devin's map 1 and map 2 flickered over the whole screen
    /// with Elden Ring's ray tracing on (1.0.614 to 1.0.640). Up to then the port gave the light sets DS3's colours for
    /// the sun and second light, DS3's share of the sun for the lights without shadows (the second directional light
    /// and the two local lights), Stormveil's occlusion weights (1, 1, 1 where m45_00 has 0.5, 0, 0) and, for DS3's
    /// extra sets, DS3's lights scaled to the slot. Proven on Devin's PC with map 1's draw params swapped in, no
    /// rebuild (reports/flicker-ab2..5 on reports/boss-start): ray tracing off, steady; ray tracing on with the host's
    /// light-set values and DS3's sun direction, steady (scripted capture, 0 jumps, and Devin by eye after a restart)
    /// and brighter; as built, or with only the occlusion weights or only the local lights put back, still
    /// flickering; the sun's direction and the per-part light sets (#281) made no difference. Which value the ray
    /// tracer reacts to is not known, so none of them is changed. The sun's direction is kept, because the shadows
    /// must fall the way DS3's baked light expects.
    /// <para>Later rounds (flicker-ab6 and 11, 2026-11-26) overturned this: the flicker stayed with the host's own draw
    /// params and came from character meshes with two vertex buffers (PR #310). Set 0 still keeps the light
    /// reference's strengths and exposure (<see cref="LightReference"/>), because that is the look Devin finds right;
    /// since 2026-12-23 its sun and second light have DS3's colours (<see cref="Ds3LightColours"/>: the goal is DS3's
    /// look, and the reference's colours put a cyan cast on every map). The sets DS3's rooms name are added with DS3's
    /// sun and second light (<see cref="MapLightSets.Add"/>).</para>
    /// </summary>
    public const string Lights = "the light reference's (m45_01) light strengths, DS3's sun direction, light colours and tone curve, no second (fill) light";

    /// <summary>
    /// The Elden Ring draw params every slot takes its light and exposure from (2026-11-27, Devin: "Map 2 looks better
    /// lighting and effect wise than other maps. Find out why."). Each slot used to keep its own host's light-set values
    /// and tone map (<see cref="Lights"/>, PR #295), and the hosts differ (vanilla gparams read 2026-11-27):
    /// <list type="bullet">
    /// <item>m45_01 (Caelid colosseum, High Wall only): fixed exposure 3.15 (no auto exposure); sun 0.5; the
    /// straight-down sky fill light 0.25 with no specular (SpecColor1 W 0); both local lights off; no light from below
    /// (Hemi Down 0); saturation (ColorV) 1.2.</item>
    /// <item>m45_00 (Leyndell colosseum, Firelink and the 12 world maps built from its formats): auto exposure on with a
    /// -0.6..+0.5 window around 3.9; sun 0.6; the straight-down fill only 0.1 but with a specular of 0.2, a second
    /// light (LocalLight1) with specular 0.23 and a grey light from below: an even sheen from above on every surface (wet
    /// looking ground, shiny trees) and a flat, auto-metered frame.</item>
    /// <item>m45_02 (Limgrave colosseum, Undead Settlement): fill 0.4 with specular 0.3, LocalLight1 on, light from
    /// below 0.05, exposure 3.5.</item>
    /// </list>
    /// So the one map Devin finds right is the only one lit by m45_01's values. PR #295 kept each host's values to stop the
    /// ray-traced flicker, which was later proven to come from two-vertex-buffer character meshes (PR #310), not light
    /// sets, so nothing ties a slot to its host's light. Every slot now takes m45_01's LightSet values (DS3's sun
    /// direction still set by <see cref="Apply"/>) and its Tone Map group; the baked light and lamps are scaled against the
    /// one DS3 light scale for every map (<see cref="MapLightScale"/>).
    /// </summary>
    public static readonly MapId LightReference = MapId.Parse("m45_01_00_00");

    /// <summary>The light reference's draw params (<see cref="LightReference"/>), or null when the game lacks them.</summary>
    public static GPARAM? ReadLightReference(GameArchives er)
    {
        var path = GparamPath(LightReference);
        if (!er.Contains(path))
            return null;
        try { return GPARAM.Read(er.Read(path)); }
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }

    /// <summary>The exposure every slot draws at, held fixed (<see cref="FixDs3Exposure"/>): m45_00's own 3.9 up to
    /// 2026-12-23, now 1.4 with DS3's flatter tone curve (<see cref="Ds3ToneCurve"/>), which lifts the midtones.</summary>
    public const float FixedExposure = 1.4f;

    /// <summary>The contrast of the tone curve every slot draws with (GS Presents ToneMap-ReinhardContrast; Elden Ring's
    /// own maps use 1.4 to 1.65, the light reference 1.32). See <see cref="Ds3ToneCurve"/>.</summary>
    public const float ToneContrast = 0.75f;

    /// <summary>The colour controls each slot takes from DS3's draw params (Elden Ring's name, DS3's, the value when DS3
    /// has none): saturation and value. DS3's hue stays out (0 on 12 maps, 1 on 2, its unit unknown in Elden Ring).</summary>
    public static readonly (string Er, string Ds3, float Default)[] Ds3ColourControls =
        [("GS Presents - ColorS", "Yebis-ColorS", 0.85f), ("GS Presents - ColorV", "Yebis-ColorV", 1f)];

    /// <summary>
    /// DS3's picture: a flat tone curve, its own saturation, no colour fringing. Every slot drew with the light
    /// reference's (Caelid colosseum's) curve: contrast 1.32, saturation 1, value 1.2 and chromatic aberration on. Against
    /// DS3's own shots of the same places (Work\loop\ds3ref; 19 bonfires on 12 maps, 4 views each, 2026-12-23, scored by
    /// Work\loop\tools\LookScore.ps1) the port had far more contrast than DS3 everywhere: its darkest tenth of each
    /// frame (p10) averaged luma 6 against DS3's 16 while the brightest tenth matched (78 and 73), ln(p90/p10) 2.54
    /// against DS3's 1.55, and midtones 22 against 34. Swapping only the draw params in game: contrast 0.9 at
    /// exposure 3.9 lifted the shadows to DS3's (17) but the midtones past it (44); contrast 0.75 matches DS3's spread at
    /// any exposure (1.58 to 1.62), and at exposure 1.4 its p10/p50/p90 (16/37/78) sit on DS3's (16/34/73). The
    /// average per-place gap in p10/p50/p90 went from 14/21/37 to 10/18/29 and the red and blue casts closed a little
    /// (saturation 0.85, DS3's own). Places DS3 lights by lamps or lightmaps the port cannot draw stay off either way.
    /// Returns a note for the log.
    /// </summary>
    public static string? Ds3ToneCurve(GPARAM gparam, GPARAM ds3)
    {
        if (Group(gparam, "Tone Map") is not { } tone)
            return null;
        var ds3Tone = Group(ds3, "Tone Map");
        var inv = CultureInfo.InvariantCulture;
        var notes = new List<string>();
        if (SetAll(tone, "GS Presents - ToneMap-ReinhardContrast", v => v is float ? ToneContrast : v) > 0)
            notes.Add(string.Create(inv, $"contrast {ToneContrast}"));
        foreach (var (er, d, fallback) in Ds3ColourControls)
        {
            float value = Value<float>(ds3Tone, d) ?? fallback;
            if (SetAll(tone, er, v => v is float ? value : v) > 0)
                notes.Add(string.Create(inv, $"{er.Replace("GS Presents - ", "")} {value}"));
        }
        if (SetAll(tone, "GS Presents - Chromatic Aberration Enable", v => v switch
            {
                byte => (byte)0, sbyte => (sbyte)0, int => 0, uint => 0u, bool => false, _ => v,
            }) > 0)
            notes.Add("chromatic aberration off");
        return notes.Count == 0 ? null : "tone curve as DS3's: " + string.Join(", ", notes);
    }

    /// <summary>
    /// DS3 never moves the exposure: every base draw param file of the 16 ported maps has Yebis AutoExposure 0 (and GS
    /// auto exposure 0), and almost no per-place file carries a Tone Map group, so a DS3 map draws at one exposure inside
    /// and out (High Wall's m30_00_0100/0110 are the only DS3 files with it on). #332 gave every slot m45_00's auto
    /// exposure (3.9, -0.6..+0.5), so a dark view lifted itself up to half a step: Firelink's shrine floor measured luma
    /// 100 against DS3's 75-81 on 1.0.839, and 82 with auto exposure off at the same 3.9 (light1/L1). On 1.0.857 the same
    /// switch brought the Dreg Heap bonfire room to DS3's level (37 vs 34) and the Painted World start closer (light6f).
    /// The DS3 light scale (<see cref="MapLightScale"/>) already carries DS3's per-map exposure into the lamps, sky and
    /// sun, so the ER exposure stays one value for every slot. Returns how many values changed.
    /// </summary>
    public static int FixDs3Exposure(GPARAM gparam)
    {
        if (Group(gparam, "Tone Map") is not { } tone)
            return 0;
        int n = SetAll(tone, "GS Presents - ToneMap-Enable AutoExposure", v => v switch
        {
            byte => (byte)0, sbyte => (sbyte)0, int => 0, uint => 0u, bool => false, _ => v,
        });
        n += SetAll(tone, "GS Presents - ToneMap-Exposure", v => v is float ? FixedExposure : v);
        return n;
    }

    /// <summary>The groups the light reference gives every slot.</summary>
    public static readonly string[] ReferenceGroups = ["LightSet", "Tone Map"];

    /// <summary>
    /// Copies the reference's LightSet and Tone Map values into <paramref name="gparam"/>, param by param (same name),
    /// each value ID taking the reference's value of the same ID, else of its first. Params or groups the reference
    /// lacks are kept, and so is the sun's direction (DS3's, set by <see cref="Apply"/>). Returns how many values changed.
    /// </summary>
    public static int UseReferenceLight(GPARAM gparam, GPARAM reference)
    {
        int changed = 0;
        foreach (var name in ReferenceGroups)
        {
            if (Group(gparam, name) is not { } target || Group(reference, name) is not { } from)
                continue;
            foreach (var p in target.Params)
            {
                // The sun's direction is DS3's (Apply), never the reference arena's.
                if (p.Name1 == "Directional Light Angle0")
                    continue;
                var src = from.Params.FirstOrDefault(x => x.Name1 == p.Name1);
                if (src is null || src.Values.Count == 0 || src.Type != p.Type)
                    continue;
                for (int i = 0; i < p.Values.Count; i++)
                {
                    int at = src.ValueIDs.IndexOf(p.ValueIDs[i]);
                    var value = src.Values[at >= 0 ? at : 0];
                    if (!Equals(p.Values[i], value))
                    {
                        p.Values[i] = value;
                        changed++;
                    }
                }
            }
        }
        return changed;
    }

    /// <summary>Changes the host's draw params in place. Returns what changed, for the log.</summary>
    /// <param name="lightSets">The light sets the layout's parts name: DS3's sets among them that the host lacks are
    /// added (<see cref="MapLightSets.Add"/>).</param>
    /// <param name="characterSets">The sets only characters name (<see cref="MapLightSets.CharacterOnly"/>).</param>
    /// <param name="floorSets">The sets only floors name (<see cref="MapLightSets.FloorOnly"/>).</param>
    public static List<string> Apply(GPARAM gparam, GPARAM ds3, float ground, float sunTurnDegrees = 0,
        IEnumerable<int>? lightSets = null, FogLayer? layer = null, IReadOnlySet<int>? characterSets = null, GPARAM? lightReference = null,
        GPARAM? ds3Reference = null, IReadOnlySet<int>? farFogRows = null, IReadOnlySet<int>? floorSets = null,
        GPARAM? ds3Base = null, int? gradingLut = null)
    {
        var inv = CultureInfo.InvariantCulture;
        string C(Vector4 v) => string.Create(inv, $"{v.X:F2} {v.Y:F2} {v.Z:F2}");
        var changes = new List<string>();
        if (lightReference is not null && UseReferenceLight(gparam, lightReference) is var copied && copied > 0)
            changes.Add($"light and exposure from {LightReference} (the High Wall slot's, the map that looks right): {copied} values");
        if (lightReference is not null && FixDs3Exposure(gparam) is var fixedExposure && fixedExposure > 0)
            changes.Add(string.Create(inv, $"exposure: fixed at {FixedExposure}, auto exposure off (DS3 never moves its exposure)"));
        if (lightReference is not null && Ds3ToneCurve(gparam, ds3) is { } toneNote)
            changes.Add(toneNote);
        float ds3Scale = 0;
        if (lightReference is not null)
        {
            // DS3's light values are on one scale across maps (MapLightScale): the sun is DS3's on that scale, before
            // the other light sets start from set 0 (MapLightSets.Add below).
            var scale = MapLightScale.For(lightReference, ds3Reference, ds3);
            MapLightScale.ScaleSun(gparam, scale.Sun);
            changes.Add(scale.Text);
            ds3Scale = scale.Light;
        }

        var ds3Light = Group(ds3, "LightSet");
        var sunAngle = Value<Vector2>(ds3Light, "Directional Light Angle0");
        var light = Group(gparam, "LightSet");
        if (light is not null && ds3Light is not null && Ds3LightColours(light, ds3Light) is { Count: > 0 } coloured)
            changes.Add("light colours of set 0 from DS3's set 0 (strengths kept): " + string.Join("; ", coloured));
        if (light is not null && ds3Light is not null)
        {
            // Set 0: only the sun's direction comes from DS3; its other values are the light reference's (see Lights).
            var turned = sunAngle is { } a0 ? SunTurn(a0, sunTurnDegrees) : (Vector2?)null;
            if (turned is { } angle)
                SetAll(light, "Directional Light Angle0", v => v is Vector2 ? angle : v);
            changes.Add(sunAngle is { } sa && turned is { } ta
                ? string.Create(inv, $"sun direction {sa.X:F2},{sa.Y:F2} from DS3 light set 0")
                  + (sunTurnDegrees != 0 ? string.Create(inv, $", turned {sunTurnDegrees:0.#} degrees with the map to {ta.X:F2},{ta.Y:F2} (sun yaw {ta.Y * 180 / MathF.PI:0} degrees, {SunHeight(ta):0} above the horizon)") : "")
                  + "; the light strengths and occlusion weights are the light reference's"
                : "light set: DS3 has no sun direction; the host's kept");
            var hostOwned = MapLightSets.Ids(light);
            // After set 0 is done: the other sets start from it.
            if (lightSets is not null && MapLightSets.Add(gparam, ds3, lightSets, sunTurnDegrees, characterSets, ds3Scale, floorSets).Note is { } sets)
                changes.Add(sets);
            // A place file (ds3 = DS3's base with the place's values laid over it): the host's own sets the place
            // changes take DS3's change (MapLightSets.PlaceShift).
            if (ds3Base is not null && MapLightSets.PlaceShift(gparam, ds3Base, ds3, hostOwned, sunTurnDegrees, ds3Scale) is { } shifted)
                changes.Add(shifted);
            if (lightReference is not null && FillLightsOff(light) is var off && off > 0)
                changes.Add($"second light (an even sky fill with no shadow) off on {off} light sets: the baked light carries the sky (MapAtmosphere.FillLightsOff)");
        }
        else
            changes.Add("light set: none in " + (light is null ? "the host" : "DS3") + "; kept");

        var ds3Fog = Group(ds3, "Fog");
        var fogColour = Value<Vector4>(ds3Fog, "Fog-Color");
        var heightColour = Value<Vector4>(ds3Fog, "Fog-heightColor");
        var fog = Group(gparam, "VolumetricFog");
        if (fog is not null && fogColour is { } ds3Colour)
        {
            var (direct, _) = FogColours(ds3Colour, heightColour);
            var look = FogMatch(ds3Colour);
            var lit = look.Light;
            SetAll(fog, "VolumetricFog DirLight DirectColor", _ => new Vector4(direct.X, direct.Y, direct.Z, FogDirectStrength));
            SetAll(fog, "VolumetricFog DirLight OppositeColor", _ => lit);
            SetAll(fog, "VolumetricFog SkyLight SkyColor", _ => lit);
            var reach = Reach(ds3Fog);
            SetAll(fog, "VolumetricFog FarDepth", _ => reach);
            var start = FogStart(ds3Fog, reach);
            SetAll(fog, "VolumetricFog NearDepth", _ => start);
            SetAll(fog, "VolumetricFog SkyLight StartDist", _ => start);
            var depth = layer is { } l ? DepthFog(look.Hidden, l, reach) : ((float Density, float Distribution, float Offset)?)null;
            var (density, distribution, offset) = depth ?? (FogDensity, FogDistribution, ground);
            // DS3's far scenery has fog rows of its own; Elden Ring's fog keeps thickening to its end depth instead.
            var farHaze = depth is null ? null : FarHaze(ds3Fog, density, reach, farFogRows);
            SetAll(fog, "VolumetricFog FogEndDepth", _ => farHaze?.End ?? reach);
            SetAll(fog, "VolumetricFog Global HeightFogDistribution", _ => distribution);
            SetAll(fog, "VolumetricFog Global HeightFogDensity Scale", _ => density);
            SetAll(fog, "VolumetricFog Global HeightFogOffset", _ => offset);
            SetAll(fog, "VolumetricFog Global HeightFogReferenceOffset", _ => offset);
            var thickness = depth is null
                ? string.Create(inv, $"Stormveil's thickness (density {FogDensity}, out to {FogFarDepth} m) from height {ground:F0}")
                : string.Create(inv, $"{Math.Clamp(look.Hidden, MinHaze, MaxHaze):0.###} of the view hidden at {reach:0} m (density {density:0.#####}) through the height the map is played at ({layer!.Value.Height:F0}, halving every {MathF.Log(2) / distribution:F0} m up)");
            if (farHaze is { } fh)
                changes.Add(string.Create(inv, $"far haze: DS3 fog {fh.Row} hides {fh.Strength:0.###} of its far scenery (matched on screen) (out to {fh.Far:0} m), so the fog keeps thickening to {fh.End:0} m instead of stopping at {reach:0} m"));
            changes.Add(string.Create(inv, $"fog as close on screen as it comes to DS3's mix of {C(ds3Colour)} into {ds3Colour.W:0.###} of the view: lit {C(lit)} at {lit.W:0.###} (sunward glow {C(direct)}), starting {start:0.#} m out, ") + thickness);
        }
        else
            changes.Add("fog: " + (fog is null ? "no volumetric fog in the host" : "no fog colour in DS3") + "; kept");

        if (Group(gparam, "ColorGrading") is { } grading)
        {
            if (gradingLut is { } lut && SetAll(grading, "Yebis-LutSourceId", v => v is int ? lut : v) > 0)
            {
                SetAll(grading, "Yebis-ColorGrading-Enable", v => v is int ? 1 : v);
                changes.Add($"colour grading: DS3's table {lut}");
            }
            else if (SetAll(grading, "Yebis-ColorGrading-Enable", v => v is int ? 0 : v) > 0)
                changes.Add("colour grading off");
        }
        return changes;
    }

    /// <summary>Where a DS3 map is played: the middle height of its enemies and player points, and the height
    /// between the lowest and highest twentieth of them.</summary>
    public readonly record struct FogLayer(float Height, float Span);

    /// <summary>The height a map is played at (<see cref="FogLayer"/>); 0 and 0 for a map with no entities.</summary>
    public static FogLayer Layer(MSB3 ds3)
    {
        var heights = ds3.Parts.Enemies.Select(e => e.Position.Y).Concat(ds3.Parts.Players.Select(p => p.Position.Y)).Order().ToList();
        if (heights.Count == 0)
            return new FogLayer(0, 0);
        return new FogLayer(heights[heights.Count / 2], heights[Math.Min(heights.Count - 1, heights.Count * 19 / 20)] - heights[heights.Count / 20]);
    }

    /// <summary>
    /// Where a DS3 place (a per-place draw params file, <see cref="WriteScenes"/>) is played: the middle height of the
    /// enemies and objects standing on the collisions that name it, and their span, or the whole map's
    /// (<see cref="Layer"/>) when none stands on them. A place file is only active while the player stands on its
    /// collisions, so its fog belongs at their height.
    /// <para>Why (2026-12-04, Darkeater Midir's cave too dark on 1.0.913 after #394 and #415): every place file took the
    /// whole map's height. The Ringed City (m51_00) is played at -107 m (port log: "halving every 52 m up"); Midir's cave,
    /// place 2 (m51_00_0200, named by h012100 to h012104), lies at -272, 165 m lower, where Elden Ring's height fog is
    /// 2^(165/52) = 9 times as thick. Place 2's fog is DS3's thickest (0.8 of the view hidden at 136 m: density
    /// 0.0118), so the cave got 0.107 per metre: half the view gone at 6.5 m, 96% at 30 m, the walls and Midir lost in a
    /// fog that the cave's missing sun leaves dark. At the cave's own height it hides 0.8 at 136 m, as DS3 draws it.</para>
    /// </summary>
    public static FogLayer PlaceLayer(MSB3 ds3, int sub)
    {
        var collisions = ds3.Parts.Collisions.Where(c => SceneSubs(c).Contains(sub)).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var heights = ds3.Parts.Enemies.Where(e => e.CollisionName is { } n && collisions.Contains(n)).Select(e => e.Position.Y)
            .Concat(ds3.Parts.Objects.Where(o => o.CollisionName is { } n && collisions.Contains(n)).Select(o => o.Position.Y))
            .Order().ToList();
        if (heights.Count == 0)
            return Layer(ds3);
        return new FogLayer(heights[heights.Count / 2], heights[Math.Min(heights.Count - 1, heights.Count * 19 / 20)] - heights[heights.Count / 20]);
    }

    /// <summary>The least and most of the view DS3's haze may hide (DS3's fog 0 strength, clamped).</summary>
    public const float MinHaze = 0.02f, MaxHaze = 0.9f;

    /// <summary>The play height's span below which the fog's change with height is spread as over this one.</summary>
    public const float MinFogSpan = 50;

    /// <summary>
    /// DS3's depth haze (2026-11-20 playtest, Irithyll beside DS3: "look at all the lighting differences"; the port's
    /// far cathedral and Anor Londo stood sharp and black where DS3's fade into blue). DS3's distance fog hides up to
    /// its fog 0 strength (the fourth value of Fog-Color: m30_00 0.12, m40_00 0.26, m31_00 0.27) of what lies past its
    /// reach, wherever the camera stands; its height fog is a separate layer. The port gave every map Stormveil's
    /// height fog (density 0.004, falling to half every 12 m above the map's ground: the twentieth lowest entity), so
    /// a map played well above its lowest point had next to no haze: Irithyll's ground is -278 and its bridge some 130 m
    /// higher, where that fog is 1/2000 as thick. Now the fog is as thick at the height the map is played at (the
    /// middle of its entities) as hides DS3's share of the view at the fog's reach (<see cref="FogFarDepth"/>), and it
    /// changes four times over the map's played heights (twice as thick at the lowest twentieth, half at the
    /// highest), so it thins out into the sky above. Returns the density, the height distribution and the offset.
    /// <para>The share passed in is the one matched on screen (<see cref="FogMatch"/>'s Hidden), not DS3's strength
    /// as it is: DS3 mixes on screen, Elden Ring's fog adds light (since 2026-12-23).</para>
    /// </summary>
    public static (float Density, float Distribution, float Offset) DepthFog(float share, FogLayer layer, float reach = FogFarDepth)
    {
        float hidden = Math.Clamp(share, MinHaze, MaxHaze);
        float density = -MathF.Log(1 - hidden) / reach;
        float distribution = MathF.Log(4) / Math.Max(MinFogSpan, layer.Span);
        return (density, distribution, layer.Height);
    }

    /// <summary>The fog rows the DS3 layout's map pieces name (other than 0 and -1): the rows DS3 really draws scenery with.</summary>
    public static HashSet<int> FarFogRows(MSB3 ds3Msb) =>
        ds3Msb.Parts.MapPieces.Select(p => p.Gparam.FogParamID).Where(id => id > 0).ToHashSet();

    /// <summary>A DS3 fog row counts as far scenery's when it reaches its strength this far out or farther.</summary>
    public const float FarRowDistance = 800;

    /// <summary>The farthest the fog may keep thickening for far scenery (<see cref="FarHaze"/>).</summary>
    public const float MaxFarHazeEnd = 500;

    /// <summary>
    /// The far haze. DS3 fogs its far scenery by fog rows of its own, set on those pieces: the High Wall's far sea
    /// (m9010xx, fog 300) is hidden 0.3 towards grey and its far towers (fog 310) 0.5, while fog 0 hides 0.12 of what
    /// is past 140 m. Elden Ring has no fog per piece, and the port ended the fog at fog 0's reach, so far scenery
    /// got fog 0's share only: the sea below the High Wall showed as flat bright blue slabs (1.0.749).
    /// <para>
    /// Measured in game on the High Wall (reports/night-1129/game3, end depth changed in the built gparam): Elden
    /// Ring's fog keeps thickening by distance out to FogEndDepth. With the port's density (0.12 at 140 m) the far
    /// sea was 0% hidden at 140, 42% at 500, 85% at 1000 and all of it at 2000; near walls did not change at any
    /// value; the sky at the horizon was untouched at 500 and dimmed from 1000 up. FarDepth, analytical fog and the
    /// height density did not move the far view.
    /// </para>
    /// <para>
    /// So the end depth is set where the fog, at its own density, hides the share DS3's farthest far-scenery row
    /// hides (the row reaching its strength farthest out, at <see cref="FarRowDistance"/> or more): end =
    /// -ln(1 - strength) / density, no nearer than the reach and no farther than <see cref="MaxFarHazeEnd"/> (the
    /// sky). The row's strength is matched on screen as fog 0's is (<see cref="FogMatch"/>: the far sea's 0.3 of
    /// 0.588 hides 0.27); with fog 0's matched density (the High Wall's 0.03 at 140 m, 0.000218) the High Wall's far
    /// haze ends at the sky's 500 m. Before (DS3's 0.12 and 0.3 as they are): 0.3 at density 0.000913 = 390 m. Scenery nearer than that gets less than its own row asks
    /// (the far towers about 0.2 of DS3's 0.5): fog by distance cannot give nearer pieces more than farther ones.
    /// Null when the map has no far-scenery row. Only rows the map's own pieces name count (<see cref="FarFogRows"/>):
    /// the files hold rows no piece uses, and counting them gave nine maps a far haze where DS3 has three (1.0.753:
    /// the High Wall took unused row 320 and 500 m; Firelink, the Painted World and others got one they never had).
    /// </para>
    /// </summary>
    public static (int Row, float Strength, float Far, float End)? FarHaze(GPARAM.Group? ds3Fog, float density, float reach, IReadOnlySet<int>? usedRows)
    {
        if (ds3Fog is null || density <= 0 || usedRows is null || usedRows.Count == 0)
            return null;
        var colour = ds3Fog.Params.FirstOrDefault(x => x.Name1 == "Fog-Color");
        var dist = ds3Fog.Params.FirstOrDefault(x => x.Name1 == "Fog-Dist");
        var offset = ds3Fog.Params.FirstOrDefault(x => x.Name1 == "Fog-DistOffset");
        if (colour is null || dist is null)
            return null;
        static T? At<T>(GPARAM.Param? p, int id) where T : struct =>
            p is not null && p.ValueIDs.IndexOf(id) is >= 0 and var i && i < p.Values.Count && p.Values[i] is T t ? t : null;
        (int Row, float Strength, float Far)? best = null;
        foreach (int id in colour.ValueIDs.Where(id => id != 0 && usedRows.Contains(id)).Distinct())
        {
            if (At<Vector4>(colour, id) is not { } c || At<float>(dist, id) is not { } d)
                continue;
            float far = d + Math.Max(0, At<float>(offset, id) ?? 0);
            float hidden = FogMatch(c).Hidden;
            if (far < FarRowDistance || hidden <= 0 || (best is { } b && b.Far >= far))
                continue;
            best = (id, hidden, far);
        }
        if (best is not { } row)
            return null;
        float end = Math.Clamp(-MathF.Log(1 - Math.Clamp(row.Strength, MinHaze, MaxHaze)) / density, reach, Math.Max(reach, MaxFarHazeEnd));
        return end > reach ? (row.Row, row.Strength, row.Far, end) : null;
    }

    /// <summary>The nearest and farthest the fog's reach may be set (<see cref="Reach"/>).</summary>
    public const float MinReach = 40, MaxReach = 2000;

    /// <summary>
    /// How far DS3's fog 0 takes to reach its full strength: Fog-DistOffset (where it starts) plus Fog-Dist (how
    /// far it then thickens), clamped to <see cref="MinReach"/>..<see cref="MaxReach"/>. DS3's distance fog reaches
    /// its strength (the fourth value of Fog-Color) there and hides that share of everything farther, the sky
    /// included. Read 2026-11-21: Painted World (m45_00) 10 + 60 = 70 m at 0.5, Firelink (m40_00) 15 + 60 = 75 m at
    /// 0.26, High Wall (m30_00) 20 + 120 = 140 m at 0.12, Undead Settlement (m31_00) 15 + 50 = 65 m at 0.27. The port
    /// gave every map Stormveil's 300 m (Elden Ring's fog keeps what it hides at its end depth for everything past
    /// it, as DS3 does at its reach), so DS3's haze only arrived four times farther out than DS3 draws it: the
    /// Painted World's snowy air hid half the view at 300 m instead of 70 m and the map looked clear (2026-11-21
    /// playtest). Elden Ring's fog depth and end depth now take DS3's reach.
    /// </summary>
    public static float Reach(GPARAM.Group? ds3Fog)
    {
        if (Value<float>(ds3Fog, "Fog-Dist") is not { } dist || dist <= 0)
            return FogFarDepth;
        var offset = Math.Max(0, Value<float>(ds3Fog, "Fog-DistOffset") ?? 0);
        return Math.Clamp(dist + offset, MinReach, MaxReach);
    }

    /// <summary>The group whose short name (Name2, trimmed) is <paramref name="name"/>.</summary>
    public static GPARAM.Group? Group(GPARAM gparam, string name) =>
        gparam.Groups.FirstOrDefault(g => (g.Name2 ?? "").Trim().Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The first value (ID 0 where there is one) of a param named by its long name.</summary>
    /// <summary>Degrees above the horizon of a sun angle (DS3 and Elden Ring write it as a negative pitch).</summary>
    public static float SunHeight(Vector2 angle) => -angle.X * 180 / MathF.PI;

    public static T? Value<T>(GPARAM.Group? group, string name) where T : struct
    {
        var p = group?.Params.FirstOrDefault(x => x.Name1 == name);
        if (p is null || p.Values.Count == 0)
            return null;
        int i = Math.Max(0, p.ValueIDs.IndexOf(0));
        return p.Values[i] is T t ? t : null;
    }

    /// <summary>
    /// The lights whose colour set 0 takes from DS3's set 0 (<see cref="Ds3LightColours"/>): the sun and the second
    /// directional light, diffuse and specular.
    /// </summary>
    public static readonly string[] Ds3ColouredLights = MapLightSets.SetLights;

    /// <summary>
    /// Gives set 0's sun and second light DS3's colours, keeping their strengths (W, the light reference's on the one
    /// light scale, <see cref="MapLightScale"/>). Up to now set 0 kept the light reference's colours too (see
    /// <see cref="Lights"/>), Caelid colosseum's: a green-white sun (0.90 0.95 0.89) and a blue fill (0.79 0.91 0.94)
    /// on every map, where DS3's High Wall has a warm sun (1 0.95 0.87) and a grey-blue fill (0.70 0.78 0.87). Against
    /// DS3's own shots of the same places (Work\loop\ds3ref, 2026-12-23) the port's sunlit ground had a cyan cast: red
    /// over green 0.83 where DS3 has 0.92, blue over green 0.96 against 0.92; DS3's sun over the reference's moves red
    /// over green by 1.12 and blue over green by 0.97, which is that gap. The other sets start from set 0
    /// (<see cref="MapLightSets.Add"/>: an outdoor variant is set 0 tinted by DS3's change from set 0), so they take
    /// DS3's colours with it. Returns a note per light changed.
    /// </summary>
    public static List<string> Ds3LightColours(GPARAM.Group light, GPARAM.Group ds3Light)
    {
        var inv = CultureInfo.InvariantCulture;
        var notes = new List<string>();
        foreach (var name in Ds3ColouredLights)
        {
            if (Value<Vector4>(ds3Light, name) is not { } c || light.Params.FirstOrDefault(x => x.Name1 == name) is not { } p)
                continue;
            Vector4? before = null;
            for (int i = 0; i < p.Values.Count; i++)
                if (p.ValueIDs[i] == 0 && p.Values[i] is Vector4 old)
                {
                    before ??= old;
                    p.Values[i] = new Vector4(c.X, c.Y, c.Z, old.W);
                }
            if (before is { } b)
                notes.Add(string.Create(inv, $"{name.Replace("Directional Light ", "")} {b.X:F2} {b.Y:F2} {b.Z:F2} -> {c.X:F2} {c.Y:F2} {c.Z:F2}"));
        }
        return notes;
    }

    /// <summary>The second directional light's colours (diffuse and specular): an even light from the sky, no shadow.</summary>
    public static readonly string[] FillLights = ["Directional Light DiffColor1", "Directional Light SpecColor1"];

    /// <summary>
    /// Switches the second directional light off on every light set (strength, the colour's W, to 0; its colour kept).
    /// It casts no shadow and has no baked mask in Elden Ring, so it lights a room as brightly as open ground: the
    /// light reference's 0.25 (half its sun) lit Firelink Shrine's halls, the Kiln and the Wolnir tomb 2 to 4 times as
    /// brightly as DS3 (in game, 2026-12-23; with it off they are on DS3's). DS3's own second light is weak (0.1 beside
    /// a sun of 0.8 to 3.8) and DS3 masks its lights with the baked light, which Elden Ring cannot draw. Elden Ring's
    /// own maps leave it at 0 too (Stormveil's set 0), and light the open sky through the light volume, which knows
    /// where a roof is: DS3's baked sky light (<see cref="MapBakedLight"/>, made brighter for it,
    /// <see cref="MapBakedLight.AlphaPerDs3Sky"/>). Returns how many light sets had it on.
    /// </summary>
    public static int FillLightsOff(GPARAM.Group light)
    {
        var on = new HashSet<int>();
        foreach (var name in FillLights)
            if (light.Params.FirstOrDefault(x => x.Name1 == name) is { } p)
                for (int i = 0; i < p.Values.Count; i++)
                    if (p.Values[i] is Vector4 c && c.W != 0)
                    {
                        on.Add(p.ValueIDs[i]);
                        p.Values[i] = c with { W = 0 };
                    }
        return on.Count;
    }

    /// <summary>Sets every value (each ID and time of day) of a param. Returns how many were set.</summary>
    private static int SetAll(GPARAM.Group group, string name, Func<object, object> change)
    {
        var p = group.Params.FirstOrDefault(x => x.Name1 == name);
        if (p is null)
            return 0;
        for (int i = 0; i < p.Values.Count; i++)
            p.Values[i] = change(p.Values[i]);
        return p.Values.Count;
    }
}
