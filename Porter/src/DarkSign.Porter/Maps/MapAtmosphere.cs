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
/// <item>VolumetricFog: the Elden Ring fog that draws DS3's distance fog (<see cref="Ds3Fog"/>).</item>
/// <item>The darker edges of DS3's picture (<see cref="MapVignette"/>).</item>
/// <item>Bloom: DS3's glow round bright things (<see cref="MapBloom"/>).</item>
/// <item>LightShaft: the rays of DS3's sun or moon (<see cref="MapLightShafts"/>).</item>
/// <item>Lens Simulation off: DS3 doesn't blur its far views and skies (<see cref="MapLensBlur"/>).</item>
/// <item>ColorGrading off, so no colosseum's tint is laid over DS3's colours.</item>
/// </list>
/// Every other group stays the host's.
/// </summary>
public static class MapAtmosphere
{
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
        var changes = Apply(gparam, ds3Draw, MapLighting.OffsetDegrees(ds3Msb), wanted, characters, reference, ds3Reference, floors,
            gradingLut: Grading(ds3Draw));
        var target = ctx.ModPath(MapPorter.ModParts(GparamPath(erId)));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, DcxPack.Compress(gparam.Write(), compression));
        if (lightSets is not null && Group(gparam, "LightSet") is { } written)
            lightSets.UnionWith(MapLightSets.Ids(written));
        if (layout is not null)
            changes.Add(WriteScenes(ctx, ds3, ds3Id, erId, ds3Msb, layout, hostBytes, compression, ds3.Read(source),
                (host, draw) => Apply(host, draw, MapLighting.OffsetDegrees(ds3Msb), wanted, characters, reference, ds3Reference, floors,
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
        byte[] hostBytes, DCX.CompressionInfo compression, byte[] ds3BaseBytes, Func<GPARAM, GPARAM, List<string>> apply)
    {
        var wanted = ds3Msb.Parts.Collisions.SelectMany(SceneSubs).Where(n => n <= 99).Distinct().Order().ToList();
        var written = new SortedSet<int>();
        var missing = new List<int>();
        foreach (var sub in wanted)
        {
            var source = Ds3GparamPaths(ds3Id, sub).FirstOrDefault(ds3.Contains);
            if (source is null)
            {
                missing.Add(sub);
                continue;
            }
            var gparam = GPARAM.Read(hostBytes);
            apply(gparam, MergePlace(GPARAM.Read(ds3BaseBytes), GPARAM.Read(ds3.Read(source))));
            var target = ctx.ModPath(MapPorter.ModParts(GparamPath(erId, sub)));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, DcxPack.Compress(gparam.Write(), compression));
            written.Add(sub);
        }
        int named = Name(ds3Msb, layout, written);
        if (wanted.Count == 0)
            return "places: DS3 changes no draw params by place on this map";
        return $"places: {written.Count} of DS3's per-place draw params written (sub IDs {string.Join(", ", written)}), named by {named} collisions"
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
    /// place as the base, the snowstorm showed in game. Unchanged: DS3's [0, -1, ...] stays -1, which in Elden Ring is the
    /// map's own file, as DS3's base 0 is.</para>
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

    /// <summary>
    /// The port's exposure in stops, held fixed (<see cref="FixDs3Exposure"/>): the one place it is set. It is the High Wall's;
    /// every other slot's differs by its curve's gain only (<see cref="ExposureOf"/>, 0.05 stops at most), because DS3's own exposure per
    /// map is in the lights already (<see cref="MapLightScale"/>). Everything that has to be as bright as in DS3 follows it by itself:
    /// skies, glows and effects (<see cref="MapUnlitLight.Scale"/>) and the fog (<see cref="Ds3Fog.Light"/>).
    /// <para>
    /// 4.44 is what DS3's numbers give: the light DS3 shows at exposure 2.3 on the High Wall, over what the port has of
    /// it (0.5 / 1.23 of the sun, spread over pi: 0.1295), times the gain of 1.22 that DS3's curve takes in Elden Ring
    /// (<see cref="ToneCurves.FitOf"/>). Up to 2026-12-23 it was m45_00's own 3.9, then 1.4 with a flat Reinhard curve.
    /// </para>
    /// </summary>
    public const float FixedExposure = 4.44f;

    /// <summary>The exposure of the slot of a DS3 map, in stops: <see cref="FixedExposure"/> and the difference its film contrast
    /// makes to the curve's gain.</summary>
    public static float ExposureOf(GPARAM? ds3) =>
        FixedExposure + (float)Math.Log2(ToneCurves.FitOf(FilmicContrastOf(ds3)).Gain / ToneCurves.ReferenceGain);

    /// <summary>A DS3 map's film contrast (0 to 0.30 by map), the High Wall's where the file has none.</summary>
    public static float FilmicContrastOf(GPARAM? ds3) =>
        (ds3 is null ? null : Value<float>(Group(ds3, "Tone Map"), "Yebis-FilmicContrast")) ?? ToneCurves.ReferenceContrast;

    /// <summary>The colour controls each slot takes from DS3's draw params (Elden Ring's name, DS3's, the value when DS3
    /// has none): saturation and value. DS3's hue stays out (0 on 12 maps, 1 on 2, its unit unknown in Elden Ring).</summary>
    public static readonly (string Er, string Ds3, float Default)[] Ds3ColourControls =
        [("GS Presents - ColorS", "Yebis-ColorS", 0.85f), ("GS Presents - ColorV", "Yebis-ColorV", 1f)];

    /// <summary>
    /// DS3's picture: its own film curve, its own saturation, no colour fringing. DS3 draws every map with Yebis' film curve at
    /// a contrast of the map's own (0 at the Undead Settlement, 0.15 on the High Wall, 0.30 in Irithyll and the Painted World).
    /// Elden Ring still has that kind of curve as ToneMapMode 7, with ToneMap-Contrast, so each slot takes it at the contrast that
    /// draws DS3's (<see cref="ToneCurves.FitOf"/>); the gain that goes with it is in the exposure (<see cref="ExposureOf"/>).
    /// <para>
    /// Before, every slot drew with Elden Ring's Reinhard curve (mode 8): the light reference's contrast of 1.32, far harder than
    /// DS3, then 0.75 with exposure 1.4, fitted to DS3's shots of 19 bonfires (2026-12-23). That one lifts black to 11 of 255 (DS3
    /// has 2), misses DS3's curve everywhere but in the middle, and hid lights that were wrong. With DS3's curve a light that is
    /// right looks right, and one that is wrong shows (reports/tone-curve on claude/blue-shade-ab-reports).
    /// </para>
    /// Returns a note for the log.
    /// </summary>
    public static string? Ds3ToneCurve(GPARAM gparam, GPARAM ds3)
    {
        if (Group(gparam, "Tone Map") is not { } tone)
            return null;
        var ds3Tone = Group(ds3, "Tone Map");
        var inv = CultureInfo.InvariantCulture;
        var notes = new List<string>();
        float ds3Contrast = FilmicContrastOf(ds3);
        float contrast = (float)ToneCurves.FitOf(ds3Contrast).Contrast;
        bool mode = SetAll(tone, "GS Presents - ToneMap-ToneMapMode", v => v switch
            {
                byte => (byte)ToneCurves.PortMode, sbyte => (sbyte)ToneCurves.PortMode, short => (short)ToneCurves.PortMode,
                int => ToneCurves.PortMode, uint => (uint)ToneCurves.PortMode, _ => v,
            }) > 0;
        bool set = SetAll(tone, "GS Presents - ToneMap-Contrast", v => v is float ? contrast : v) > 0;
        notes.Add(mode && set ? string.Create(inv, $"film curve (mode {ToneCurves.PortMode}) at contrast {contrast:0.###} for DS3's {ds3Contrast:0.##}")
            : "NO film curve: the draw params have no " + (mode ? "ToneMap-Contrast" : "ToneMap-ToneMapMode"));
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
        return "tone curve as DS3's: " + string.Join(", ", notes);
    }

    /// <summary>
    /// DS3 never moves the exposure: every base draw param file of the 16 ported maps has Yebis AutoExposure 0 (and GS
    /// auto exposure 0), and almost no per-place file carries a Tone Map group, so a DS3 map draws at one exposure inside
    /// and out (High Wall's m30_00_0100/0110 are the only DS3 files with it on). #332 gave every slot m45_00's auto
    /// exposure (3.9, -0.6..+0.5), so a dark view lifted itself up to half a step: Firelink's shrine floor measured luma
    /// 100 against DS3's 75-81 on 1.0.839, and 82 with auto exposure off at the same 3.9 (light1/L1). On 1.0.857 the same
    /// switch brought the Dreg Heap bonfire room to DS3's level (37 vs 34) and the Painted World start closer (light6f).
    /// The DS3 light scale (<see cref="MapLightScale"/>) already carries DS3's per-map exposure into the lamps, sky and
    /// sun, so the ER exposure stays one value for every slot but for the curve's gain (<see cref="ExposureOf"/>). Returns how many
    /// values changed.
    /// </summary>
    public static int FixDs3Exposure(GPARAM gparam, GPARAM? ds3)
    {
        if (Group(gparam, "Tone Map") is not { } tone)
            return 0;
        int n = SetAll(tone, "GS Presents - ToneMap-Enable AutoExposure", v => v switch
        {
            byte => (byte)0, sbyte => (sbyte)0, int => 0, uint => 0u, bool => false, _ => v,
        });
        float exposure = ExposureOf(ds3);
        n += SetAll(tone, "GS Presents - ToneMap-Exposure", v => v is float ? exposure : v);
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

    /// <summary>Gives <paramref name="gparam"/>'s group a copy of <paramref name="from"/>'s values (with its comments and its
    /// entry in the file's ID list) when it has the group but no value in it. False when there is nothing to fill or to take.</summary>
    public static bool FillEmptyGroup(GPARAM gparam, GPARAM from, string name)
    {
        if (Group(gparam, name) is not { } target || target.Params.Any(p => p.Values.Count > 0)
            || Group(from, name) is not { } source || source.Params.All(p => p.Values.Count == 0))
            return false;
        target.Params.Clear();
        foreach (var p in source.Params)
        {
            var copy = new GPARAM.Param(p.Name1, p.Name2, p.Type) { TimeOfDay = p.TimeOfDay is null ? null : [.. p.TimeOfDay] };
            copy.Values.AddRange(p.Values);
            copy.ValueIDs.AddRange(p.ValueIDs);
            target.Params.Add(copy);
        }
        target.Comments = [.. source.Comments];
        int at = gparam.Groups.IndexOf(target), fromAt = from.Groups.IndexOf(source);
        if (from.Unk3s.FirstOrDefault(u => u.GroupIndex == fromAt) is { } ids)
            foreach (var u in gparam.Unk3s.Where(u => u.GroupIndex == at))
                u.ValueIDs = [.. ids.ValueIDs];
        return true;
    }

    /// <summary>Changes the host's draw params in place. Returns what changed, for the log.</summary>
    /// <param name="lightSets">The light sets the layout's parts name: DS3's sets among them that the host lacks are
    /// added (<see cref="MapLightSets.Add"/>).</param>
    /// <param name="characterSets">The sets only characters name (<see cref="MapLightSets.CharacterOnly"/>).</param>
    /// <param name="floorSets">The sets only floors name (<see cref="MapLightSets.FloorOnly"/>).</param>
    public static List<string> Apply(GPARAM gparam, GPARAM ds3, float sunTurnDegrees = 0,
        IEnumerable<int>? lightSets = null, IReadOnlySet<int>? characterSets = null, GPARAM? lightReference = null,
        GPARAM? ds3Reference = null, IReadOnlySet<int>? floorSets = null,
        GPARAM? ds3Base = null, int? gradingLut = null)
    {
        var inv = CultureInfo.InvariantCulture;
        string C(Vector4 v) => string.Create(inv, $"{v.X:F2} {v.Y:F2} {v.Z:F2}");
        var changes = new List<string>();
        if (lightReference is not null && UseReferenceLight(gparam, lightReference) is var copied && copied > 0)
            changes.Add($"light and exposure from {LightReference} (the High Wall slot's, the map that looks right): {copied} values");
        if (lightReference is not null && FixDs3Exposure(gparam, ds3) is var fixedExposure && fixedExposure > 0)
            changes.Add(string.Create(inv, $"exposure: fixed at {ExposureOf(ds3):0.###} (the High Wall's {FixedExposure} and this curve's gain), auto exposure off (DS3 never moves its exposure)"));
        if (lightReference is not null && Ds3ToneCurve(gparam, ds3) is { } toneNote)
            changes.Add(toneNote);
        if (lightReference is not null && MapVignette.Apply(gparam, ds3) is { } edges)
            changes.Add(edges);
        if (lightReference is not null && MapBloom.Apply(gparam, ds3) is { } glow)
            changes.Add(glow);
        if (lightReference is not null && MapLightShafts.Apply(gparam, ds3) is { } rays)
            changes.Add(rays);
        if (lightReference is not null && MapLensBlur.Apply(gparam) is { } lens)
            changes.Add(lens);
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

        changes.Add(Ds3Fog.Apply(gparam, ds3));

        // The Limgrave colosseum (m45_02, the Undead Settlement's host) leaves its ColorGrading group empty, so DS3's table
        // was carried but nothing named it (found 2026-12-24): the values to set come from the light reference.
        if (gradingLut is not null && lightReference is not null && FillEmptyGroup(gparam, lightReference, "ColorGrading"))
            changes.Add($"colour grading group from {LightReference}: the host's is empty");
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
    internal static int SetAll(GPARAM.Group group, string name, Func<object, object> change)
    {
        var p = group.Params.FirstOrDefault(x => x.Name1 == name);
        if (p is null)
            return 0;
        for (int i = 0; i < p.Values.Count; i++)
            p.Values[i] = change(p.Values[i]);
        return p.Values.Count;
    }
}
