using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's light set per map piece, object, floor and character (2026-11-19 playtest on 1.0.499: "sister friede's boss
/// room doesn't look right, there also isn't lighting like there is in the original game").
/// <para>Every DS3 part names the light set (LightSet group of the map's draw params, by ID) it is lit with. Most of
/// a map is on set 0, the outdoor light the slot's draw params already take (<see cref="MapAtmosphere"/>), but DS3
/// lights its rooms with sets of their own. Measured on the game files: Friede's hall in the Painted World (DS3 m45_00,
/// the box -262..-195, 15..60, -255..-205) is 132 map pieces and 135 objects on set 1, which DS3's draw params call
/// 暗闇用 ("for darkness"): no sun, no second light, no local light, so the hall is lit only by its candles, its
/// windows' light shafts and the baked light. 1,653 of the Painted World's parts are on set 1, 489 on set 10 (the
/// valley floor), and the bosses have their own (Friede 111, Ariandel 120: a warm light from the fire bowl). The High
/// Wall has 30 sets besides 0 (its rooms on 20 to 30, the plaza statues on 24 and 25), Firelink 14, Undead Settlement
/// 18. The port copied every part from a colosseum part that names set -1 (the default), so every DS3 room was lit by
/// the outdoor sun through its roof.</para>
/// <para>Now each ported part names DS3's set (<see cref="Carry"/>), the slot's draw params get every DS3 set the map
/// uses that the host lacks (<see cref="Add"/>: DS3's colours and angles, strengths on the same scale as set 0's), and
/// a part whose set the draw params still lack goes back to -1 (<see cref="Finish"/>). The host's own sets (0, 100,
/// 1000, 1100) take DS3's 0 and 100 (<see cref="HostSets"/>): both games' floors name 100 (92 of Stormveil's 111
/// collisions). DS3's floors name a character light per area, kept since 2026-12-05 (<see cref="Carry"/>).</para>
/// <para>2026-11-24 to 2026-12-01 the parts named Elden Ring's own sets instead (#281): the whole-screen flicker of
/// 1.0.614 was put down to parts naming different sets. That was disproven two days later (PR #310: the flicker came
/// from character meshes with two vertex buffers, and stayed with the host's own draw params and no DS3 set at all),
/// but the parts stayed on set 0, so every DS3 room was lit by the outdoor sun again: on 1.0.863 Friede's hall and
/// Darkeater Midir's cave (DS3 m51_00 set 2: no sun, a faint blue light; 387 pieces) "look so wrong". Map pieces and
/// objects name DS3's sets again (<see cref="Carry"/>) and the draw params give each its DS3 lights on the map's one
/// DS3 light scale (<see cref="Add"/>). Floors name DS3's since 2026-12-05, characters since 2026-12-24.</para>
/// </summary>
public static class MapLightSets
{
    public static MSB3.Part.GparamConfig? Ds3(MSB3.Part part) => part switch
    {
        MSB3.Part.MapPiece p => p.Gparam,
        MSB3.Part.ObjectBase o => o.Gparam,
        MSB3.Part.EnemyBase e => e.Gparam,
        MSB3.Part.Collision c => c.Gparam,
        _ => null,
    };

    public static MSBE.Part.GparamConfig? Er(MSBE.Part part) => part switch
    {
        MSBE.Part.MapPiece p => p.Gparam,
        MSBE.Part.Asset a => a.Gparam,
        MSBE.Part.DummyAsset d => d.Gparam,
        MSBE.Part.EnemyBase e => e.Gparam,
        MSBE.Part.Collision c => c.Gparam,
        _ => null,
    };

    /// <summary>
    /// The light set Elden Ring's own maps give a part of this kind (Stormveil, m10_00_00_00: map pieces and assets
    /// set 0, floors 100), used where DS3's part names the default. A character without a set of its own names
    /// none (-1) and stands in its floor's light, wherever it walks.
    /// </summary>
    public static int? ErSet(MSBE.Part part) => part switch
    {
        MSBE.Part.Collision => HostCharacterSet,
        MSBE.Part.MapPiece or MSBE.Part.Asset or MSBE.Part.DummyAsset => 0,
        MSBE.Part.EnemyBase => -1,
        _ => null,
    };

    /// <summary>
    /// A ported map piece or object names the light set its DS3 part names (DS3's default, -1, is the outdoor set 0),
    /// so a DS3 room is lit by its own set, not by the outdoor sun: Elden Ring reads the set per part as DS3 does (with
    /// #227's per-part sets Friede's hall went dark while the snowfield outside kept its sun, 1.0.52x to 1.0.61x; with
    /// every part on set 0 since #281 it is sunlit through its roof).
    /// <para>Characters too: 928 of the 2,542 enemies in DS3's 16 maps name a set of their own, nearly every boss among them
    /// (the Dancer and Gundyr 120, Friede 110 and 111, the Deacons 122, Gael 110) and whole kinds of enemies (the
    /// Cathedral's c1220, Irithyll's c1350, the Catacombs' c1070), and the rest stand in their floor's light. Until
    /// 2026-12-24 they kept the number of the Elden Ring enemy they were copied from, and the draw params made that a copy
    /// of set 100, because DS3's sets had lit bosses like a stage (#241). That was with the strengths of the time, up to 4
    /// times DS3's; set 100 has taken DS3's lights since #543 for the same reason (<see cref="HostSets"/>).</para>
    /// <para>A floor's set lights whoever stands on it. Floors named Elden Ring's 100 until 2026-12-05, so the player
    /// was lit by the outdoor sun everywhere: the ported map pieces cast no sun shadow (DS3 relied on its lightmaps), and
    /// in Firelink's dark halls the player "looks freakishly bright" (1.0.931) while the walls around are on DS3's
    /// sunless room sets. DS3 gives its floors a character light per area (m30_00: 61 floors on set 50, 22 on 51;
    /// m51_00: 89 of 166 on 100). A floor now keeps DS3's set (DS3's default is Elden Ring's 100), and since 2026-12-24
    /// the draw params give it DS3's own lights (<see cref="HostSets"/>, <see cref="Add"/>). Until then floor sets were
    /// copies of the light reference's set 100 with its fill switched off: on the High Wall's grass (floor set 50, DS3:
    /// sun 1.2, fill 0.3, a pale blue local light of 0.8) the player had the sun alone and stood too dark.</para>
    /// <para>#281 had put every part on Elden Ring's sets after the 1.0.614 playtest ("a lot of flickering from the
    /// lighting"), on the theory that Elden Ring lights the whole frame with one set. Disproven on Devin's PC
    /// (flicker-ab6 and 11, 2026-11-26): the flicker stayed with the host's own draw params and no DS3 set anywhere,
    /// and went away only when the three two-vertex-buffer meshes of one enemy model were removed (PR #310).</para>
    /// </summary>
    public static void Carry(MSB3.Part src, MSBE.Part part)
    {
        if (Er(part) is not { } to || ErSet(part) is not { } id)
            return;
        int ds3 = Ds3(src)?.LightSetID ?? -1;
        to.LightSetID = ds3 >= 0 ? ds3 : id;
    }

    /// <summary>Every light set a part of the layout names (-1, the default, left out).</summary>
    public static SortedSet<int> Wanted(MSBE msb) =>
        new(msb.Parts.GetEntries().Select(Er).Where(g => g is not null).Select(g => g!.LightSetID).Where(id => id >= 0));

    /// <summary>
    /// The light sets only characters name (each part of the layout that names it is an enemy, a person or a boss): DS3's
    /// numbers, as every part's (<see cref="Carry"/>).
    /// </summary>
    public static SortedSet<int> CharacterOnly(MSBE msb)
    {
        var others = new HashSet<int>();
        var characters = new HashSet<int>();
        foreach (var part in msb.Parts.GetEntries())
            if (Er(part) is { LightSetID: >= 0 } g)
                (part is MSBE.Part.EnemyBase ? characters : others).Add(g.LightSetID);
        return new(characters.Except(others));
    }

    /// <summary>
    /// The set Elden Ring's floors name, so the light its characters stand in; DS3's floors use the same number (m31 to
    /// m51: 928 of DS3's floors). A set only characters name is a copy of it (<see cref="Add"/>).
    /// </summary>
    public const int HostCharacterSet = 100;

    /// <summary>
    /// Elden Ring's draw params carry every light set twice: 0 and 100, and the same two again as 1000 and 1100, which
    /// differ only in having the second local light on (m10_00, m45_00 to m45_02).
    /// </summary>
    public const int SecondCopy = 1000;

    /// <summary>
    /// Adds to the slot's light sets every set in <paramref name="wanted"/> that DS3's draw params have and the host's
    /// lack: the sets DS3's map pieces and objects name (<see cref="Carry"/>) and the ones its cutscenes pick. Each new
    /// set starts as a copy of the slot's set 0 and takes all four of DS3's lights (<see cref="TakeDs3Lights"/>), so a
    /// room DS3 lights without a sun (m45_00 set 1 "暗闇用", Friede's hall; m51_00 set 2, Darkeater Midir's cave) has no
    /// sun in the port either, and one it lights by a local light alone (Firelink's halls, sets 30 to 32, pale blue; the
    /// High Wall's grass, sets 20 to 29) has that. Everything else (sharpness, sky colours) stays the
    /// slot's. Floor sets are no exception: they light whoever stands there. A set only characters name is a copy of the
    /// slot's <see cref="HostCharacterSet"/> instead, with DS3's lights as well. Values are kept in ID order. Returns the IDs added and a line for the log
    /// (null when none).
    /// </summary>
    /// <param name="scale">The map's DS3 light scale (<see cref="MapLightScale.Scale.Light"/>).</param>
    public static (List<int> Added, string? Note) Add(GPARAM gparam, GPARAM ds3, IEnumerable<int> wanted, float sunTurnDegrees,
        float scale, IReadOnlySet<int>? characterSets = null)
    {
        var added = new List<int>();
        var light = MapAtmosphere.Group(gparam, "LightSet");
        var ds3Light = MapAtmosphere.Group(ds3, "LightSet");
        if (light is null || ds3Light is null || light.Params.Count == 0)
            return (added, null);
        var hostIds = Ids(light);
        var ds3Ids = Ids(ds3Light);
        foreach (var id in wanted.Where(id => id >= 0 && !hostIds.Contains(id) && ds3Ids.Contains(id)).Distinct().Order())
            added.Add(id);
        if (added.Count == 0)
            return (added, null);

        // DS3's comments name each set (m45_00: 0 "MAP_メイン:Outside", 1 "暗闇用").
        var first = ds3Light.Params[0];
        string Ds3Name(int id)
        {
            int i = first.ValueIDs.IndexOf(id);
            return i >= 0 && ds3Light.Comments.Count == first.Values.Count ? ds3Light.Comments[i].Trim() : "";
        }
        int ownComments = light.Params[0].Values.Count == light.Comments.Count ? light.Comments.Count : -1;
        var inv = CultureInfo.InvariantCulture;
        var asCharacter = new List<int>();
        var ownLights = new List<string>();
        var rooms = new List<int>();
        foreach (var id in added)
        {
            bool character = hostIds.Contains(HostCharacterSet) && (characterSets?.Contains(id) ?? false);
            if (character)
                asCharacter.Add(id);
            int baseId = character ? HostCharacterSet : 0;
            if (!character && ValueOf(ds3Light, SetLightParams[0].Diff, id) is Vector4 { W: <= 1e-4f })
                rooms.Add(id);
            int at = -1;
            foreach (var p in light.Params)
            {
                if (p.Values.Count == 0)
                    continue;
                int baseIndex = p.ValueIDs.IndexOf(baseId);
                if (baseIndex < 0)
                    baseIndex = Math.Max(0, p.ValueIDs.IndexOf(0));
                var value = p.Values[baseIndex];
                if (p.Name1 == "Directional Light Angle0" && value is Vector2)
                {
                    var source = ds3Light.Params.FirstOrDefault(x => x.Name1 == p.Name1);
                    int si = source?.ValueIDs.IndexOf(id) ?? -1;
                    if (source is not null && si >= 0 && si < source.Values.Count && source.Values[si] is Vector2 a)
                        value = MapAtmosphere.SunTurn(a, sunTurnDegrees);
                }
                // After every value whose ID is lower, so the IDs stay in order.
                int insert = p.ValueIDs.Count;
                for (int i = 0; i < p.ValueIDs.Count; i++)
                    if (p.ValueIDs[i] > id)
                    {
                        insert = i;
                        break;
                    }
                p.Values.Insert(insert, value);
                p.ValueIDs.Insert(insert, id);
                if (p.TimeOfDay is { } tod && tod.Count >= baseIndex + 1)
                    tod.Insert(Math.Min(insert, tod.Count), tod[baseIndex]);
                if (p == light.Params[0])
                    at = insert;
            }
            // DS3's own lights at DS3's strengths on the map's scale.
            if (TakeDs3Lights(light, ds3Light, id, id, scale, sunTurnDegrees) is { Count: > 0 } own)
                ownLights.Add($"{id} ({string.Join(", ", own)})");
            if (ownComments >= 0 && at >= 0)
            {
                var name = Ds3Name(id);
                light.Comments.Insert(Math.Min(at, light.Comments.Count), $"DS3 light set {id}" + (name.Length > 0 ? $": {name}" : ""));
            }
        }

        // The group's ID list (Unk3 in SoulsFormats), as every Elden Ring draw param file keeps one per group.
        int groupIndex = gparam.Groups.IndexOf(light);
        foreach (var u in gparam.Unk3s.Where(u => u.GroupIndex == groupIndex))
            u.ValueIDs = [.. Ids(light).Order()];

        var names = added.Select(id => Ds3Name(id) is { Length: > 0 } n ? $"{id} ({n})" : id.ToString(inv));
        return (added, $"DS3 light sets {string.Join(", ", names)} added beside the host's {string.Join(", ", hostIds.Order())}"
            + $" (rooms without a sun: {(rooms.Count > 0 ? string.Join(", ", rooms) : "none")})"
            + (asCharacter.Count > 0 ? $"; character sets {string.Join(", ", asCharacter)} are copies of set {HostCharacterSet}" : "")
            + string.Create(inv, $"; DS3's own lights x{scale:0.###}: {(ownLights.Count > 0 ? string.Join("; ", ownLights) : "none give light")}"));
    }

    /// <summary>
    /// The lights of a set: colour params (diffuse, specular), angle, how much the screen's occlusion picture (the soft
    /// shade in corners) dims it, and the switch that turns it on (none for the first two). Both games' shaders dim each
    /// light by 1 + weight x (occlusion - 1).
    /// </summary>
    public static readonly (string Diff, string Spec, string Angle, string Occlusion, string? Enable)[] SetLightParams =
    [
        ("Directional Light DiffColor0", "Directional Light SpecColor0", "Directional Light Angle0", "Directional Light SsaoWeight0", null),
        ("Directional Light DiffColor1", "Directional Light SpecColor1", "Directional Light Angle1", "Directional Light SsaoWeight1", null),
        ("Directional Light LocalLight DiffColor1", "Directional Light LocalLight SpecColor1", "Directional Light LocalLight Angle1", "Directional Light SsaoWeight2", "Directional Enable LocalLight1"),
        ("Directional Light LocalLight DiffColor2", "Directional Light LocalLight SpecColor2", "Directional Light LocalLight Angle2", "Directional Light SsaoWeight3", "Directional Enable LocalLight2"),
    ];

    /// <summary>The switch that makes the second light follow the camera (Elden Ring's character sets have it on).</summary>
    public const string FollowCamera = "Directional LightLight1 FollowedCamera";

    private static GPARAM.Param? ParamOf(GPARAM.Group g, string name) => g.Params.FirstOrDefault(x => x.Name1 == name);

    /// <summary>A param's value for light set <paramref name="id"/>, or null.</summary>
    public static object? ValueOf(GPARAM.Group? g, string name, int id)
    {
        var p = g is null ? null : ParamOf(g, name);
        int i = p?.ValueIDs.IndexOf(id) ?? -1;
        return p is not null && i >= 0 && i < p.Values.Count ? p.Values[i] : null;
    }

    /// <summary>Sets a param's value for light set <paramref name="id"/> at every time of day: some of a slot's params hold
    /// one value per time (m45_00's LocalLight2 switch: four for each set), DS3's hold one. False when there is none.</summary>
    private static bool SetValue(GPARAM.Group g, string name, int id, object value)
    {
        if (ParamOf(g, name) is not { } p)
            return false;
        bool set = false;
        for (int i = 0; i < p.Values.Count && i < p.ValueIDs.Count; i++)
            if (p.ValueIDs[i] == id && p.Values[i].GetType() == value.GetType())
            {
                p.Values[i] = value;
                set = true;
            }
        return set;
    }

    /// <summary>
    /// Set <paramref name="id"/> of the slot's light sets takes DS3's set <paramref name="ds3Id"/>'s lights
    /// (<see cref="SetLightParams"/>: the sun, the second light and the two local lights, all directional; only the sun
    /// casts a shadow): DS3's colours at DS3's strengths times <paramref name="scale"/>, the map's one DS3 light scale
    /// its lamps are on (<see cref="MapLightScale"/>), with DS3's switches, directions (turned with the map) and
    /// occlusion weights.
    /// <para>The weights (2026-12-24): every set had the light reference's, 1 for the sun, 0 for the second light and 0.65
    /// and 1 for the local ones. DS3's are its own per set, most often 0.6 to 0.8 for the sun outdoors, 0.5 to 0.77 for
    /// the second light and 1 for both in rooms, so corners in the sun were too dark and the second light filled them.</para>
    /// <para>The sun too (2026-12-24): its strength was the light reference's times DS3's change from the High Wall, kept
    /// between 0.25 and 3 times, and in a place file DS3's change from the base file was added on top of the place's own
    /// sun, so it counted twice. The Cathedral's places with a sun of 1.5 (the base 3.8), Farron's with 0.5 (1),
    /// Irithyll's with 0.4 (1.2) and the Painted World's with 0.2 (0.8) had no sun at all, Irithyll Dungeon's with 2
    /// (1.5) had 2.5; and the Catacombs, whose sun DS3 leaves at 0, had the High Wall's.</para>
    /// <para>Before, every set kept the light reference's (Caelid colosseum's) for the others, and #511 switched its second
    /// light (0.25, half its sun) off everywhere because it lit DS3's rooms 2 to 4 times as brightly as DS3: DS3's own
    /// were never carried. DS3's are weaker and its own per set: the High Wall's and Firelink's set 0 have a second
    /// light of 0.1, the Cathedral of the Deep's 0.3 to 0.42 (pale blue in every set), and DS3 lights rooms with local
    /// lights where its sun is off (Firelink's halls, sets 30 to 32: pale blue at 0.3, 1.7 and 1.5). A light DS3 writes
    /// black with strength 1 stays black, so it gives none.</para>
    /// Returns a note per light that gives light.
    /// </summary>
    public static List<string> TakeDs3Lights(GPARAM.Group light, GPARAM.Group ds3Light, int id, int ds3Id, float scale, float sunTurnDegrees)
    {
        var inv = CultureInfo.InvariantCulture;
        var notes = new List<string>();
        for (int k = 0; k < SetLightParams.Length; k++)
        {
            var (diff, spec, angle, occlusion, enable) = SetLightParams[k];
            Vector4? given = null;
            foreach (var name in new[] { diff, spec })
            {
                if (ValueOf(ds3Light, name, ds3Id) is not Vector4 m || ValueOf(light, name, id) is not Vector4)
                    continue;
                var v = m with { W = MathF.Max(0f, m.W * scale) };
                if (SetValue(light, name, id, v) && name == diff)
                    given = v;
            }
            if (ValueOf(ds3Light, angle, ds3Id) is Vector2 a)
                SetValue(light, angle, id, MapAtmosphere.SunTurn(a, sunTurnDegrees));
            if (ValueOf(ds3Light, occlusion, ds3Id) is float weight)
                SetValue(light, occlusion, id, weight);
            if (k == 1 && ValueOf(ds3Light, FollowCamera, ds3Id) is bool follow)
                SetValue(light, FollowCamera, id, follow);
            if (enable is not null && ValueOf(ds3Light, enable, ds3Id) is bool on)
                SetValue(light, enable, id, on);
            bool lit = enable is null || ValueOf(light, enable, id) is true;
            if (given is { } g && lit && Strength(g) > 1e-4f)
                notes.Add(string.Create(inv, $"{LightName(k)} {g.X:0.##} {g.Y:0.##} {g.Z:0.##} x{g.W:0.###}"));
        }
        return notes;
    }

    /// <summary>A light of <see cref="SetLightParams"/> by its place in the list, for the log.</summary>
    private static string LightName(int k) => k switch { 0 => "sun", 1 => "fill", _ => $"local {k - 1}" };

    /// <summary>How much light a colour value gives: its largest channel times its strength (W).</summary>
    public static float Strength(Vector4 v) => MathF.Max(0, MathF.Max(v.X, MathF.Max(v.Y, v.Z))) * MathF.Max(0, v.W);

    /// <summary>
    /// The slot's own light sets take DS3's lights (<see cref="TakeDs3Lights"/>): 0 (the outdoor light), 100 (the floors'
    /// set, so the light of whoever stands there) and their second copies (<see cref="SecondCopy"/>); set 0's where DS3
    /// lacks one. In a place file they are DS3's place's, as <paramref name="ds3Light"/> is DS3's base file with the
    /// place laid over it (Darkeater Midir's cave changes set 100 alone: a sun of 0.5, a fill of 1 and local lights of 1
    /// and 0.3, where outdoors it is a sun of 1.8 and a fill of 0.6).
    /// <para>Set 100 kept Elden Ring's lights before (the sun and next to nothing else), because DS3's lit Father Ariandel
    /// and the Fire Keeper like a stage (2026-11-20, #241). That was measured with the strengths then scaled to the
    /// slot's sun, up to 4 times what the map's one light scale gives (<see cref="MapLightScale"/>), and with rooms that
    /// had no baked light; characters are lit on the same scale as the room around them now.</para>
    /// Returns a note per set.
    /// </summary>
    public static List<string> HostSets(GPARAM.Group light, GPARAM.Group ds3Light, float scale, float sunTurnDegrees)
    {
        var ds3Ids = Ids(ds3Light);
        var notes = new List<string>();
        foreach (var id in Ids(light).Order())
        {
            int own = id >= SecondCopy ? id - SecondCopy : id;
            int ds3Id = ds3Ids.Contains(own) ? own : 0;
            var given = TakeDs3Lights(light, ds3Light, id, ds3Id, scale, sunTurnDegrees);
            notes.Add($"{id}{(ds3Id != own ? $" as DS3's {ds3Id}" : "")} ({(given.Count > 0 ? string.Join(", ", given) : "no light")})");
        }
        return notes;
    }

    /// <summary>Every ID a group's params have a value for.</summary>
    public static HashSet<int> Ids(GPARAM.Group group) => [.. group.Params.SelectMany(p => p.ValueIDs)];

    /// <summary>
    /// After the draw params are written: a part whose light set they lack goes back to -1, the default. Returns a line for the log.
    /// </summary>
    public static string Finish(MSBE msb, IReadOnlySet<int> defined)
    {
        var kept = new SortedDictionary<int, int>();
        int reset = 0, parts = 0, characters = 0;
        foreach (var part in msb.Parts.GetEntries())
        {
            if (Er(part) is not { } g)
                continue;
            parts++;
            if (g.LightSetID < 0)
                continue;
            if (!defined.Contains(g.LightSetID))
            {
                g.LightSetID = -1;
                reset++;
                continue;
            }
            kept[g.LightSetID] = kept.GetValueOrDefault(g.LightSetID) + 1;
            characters += part is MSBE.Part.EnemyBase ? 1 : 0;
        }
        var own = kept.Where(k => k.Key != 0).Select(k => $"{k.Key} x{k.Value}").ToList();
        return $"light sets: {kept.Values.Sum()} of {parts} parts name a light set, all DS3's ({characters} characters; {kept.GetValueOrDefault(0)} on set 0"
               + (own.Count > 0 ? $"; {string.Join(", ", own.Take(24))}{(own.Count > 24 ? ", ..." : "")}" : "") + ")"
               + (reset > 0 ? $"; {reset} on sets the draw params lack went back to the default" : "");
    }
}
