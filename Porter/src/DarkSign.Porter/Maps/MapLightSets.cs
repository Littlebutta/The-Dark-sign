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
/// 1000, 1100) stay the host's: Elden Ring's floors name 100 (92 of Stormveil's 111 collisions). DS3's floors name a
/// character light per area, kept since 2026-12-05 (<see cref="Carry"/>).</para>
/// <para>2026-11-24 to 2026-12-01 the parts named Elden Ring's own sets instead (#281): the whole-screen flicker of
/// 1.0.614 was put down to parts naming different sets. That was disproven two days later (PR #310: the flicker came
/// from character meshes with two vertex buffers, and stayed with the host's own draw params and no DS3 set at all),
/// but the parts stayed on set 0, so every DS3 room was lit by the outdoor sun again: on 1.0.863 Friede's hall and
/// Darkeater Midir's cave (DS3 m51_00 set 2: no sun, a faint blue light; 387 pieces) "look so wrong". Map pieces and
/// objects name DS3's sets again (<see cref="Carry"/>) and the draw params give each its DS3 lights on the map's one
/// DS3 light scale (<see cref="Add"/>). Characters keep their template's sets; floors name DS3's (2026-12-05).</para>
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
    /// set 0, floors 100), used where DS3's part names the default. Characters keep their template's.
    /// </summary>
    public static int? ErSet(MSBE.Part part) => part switch
    {
        MSBE.Part.Collision => HostCharacterSet,
        MSBE.Part.MapPiece or MSBE.Part.Asset or MSBE.Part.DummyAsset => 0,
        _ => null,
    };

    /// <summary>
    /// A ported map piece or object names the light set its DS3 part names (DS3's default, -1, is the outdoor set 0),
    /// so a DS3 room is lit by its own set, not by the outdoor sun: Elden Ring reads the set per part as DS3 does (with
    /// #227's per-part sets Friede's hall went dark while the snowfield outside kept its sun, 1.0.52x to 1.0.61x; with
    /// every part on set 0 since #281 it is sunlit through its roof). Characters keep their template's set (DS3's own
    /// character sets lit bosses like a stage, #241).
    /// <para>A floor's set lights whoever stands on it. Floors named Elden Ring's 100 until 2026-12-05, so the player
    /// was lit by the outdoor sun everywhere: the ported map pieces cast no sun shadow (DS3 relied on its lightmaps), and
    /// in Firelink's dark halls the player "looks freakishly bright" (1.0.931) while the walls around are on DS3's
    /// sunless room sets. DS3 gives its floors a character light per area (m30_00: 61 floors on set 50, 22 on 51;
    /// m51_00: 89 of 166 on 100). A floor now keeps DS3's set (DS3's default and 0 are Elden Ring's 100); the draw
    /// params make each a copy of set 100, without a sun where DS3's has none (<see cref="Add"/>).</para>
    /// <para>#281 had put every part on Elden Ring's sets after the 1.0.614 playtest ("a lot of flickering from the
    /// lighting"), on the theory that Elden Ring lights the whole frame with one set. Disproven on Devin's PC
    /// (flicker-ab6 and 11, 2026-11-26): the flicker stayed with the host's own draw params and no DS3 set anywhere,
    /// and went away only when the three two-vertex-buffer meshes of one enemy model were removed (PR #310).</para>
    /// </summary>
    public static void Carry(MSB3.Part src, MSBE.Part part)
    {
        if (Er(part) is not { } to || ErSet(part) is not { } id)
            return;
        // A floor keeps DS3's own floor set (the light whoever stands on it is lit with), except DS3's default and
        // its outdoor set 0, which are Elden Ring's 100.
        int ds3 = Ds3(src)?.LightSetID ?? -1;
        to.LightSetID = part is MSBE.Part.Collision ? (ds3 > 0 ? ds3 : id) : (ds3 >= 0 ? ds3 : id);
    }

    /// <summary>
    /// The light sets only floors (and characters) name, no map piece or object: DS3's character light per area
    /// (m30_00: 61 floors on set 50, 22 on 51). Each becomes a copy of <see cref="HostCharacterSet"/>; one DS3 gives no
    /// sun has none in the port either (<see cref="Add"/>).
    /// </summary>
    public static SortedSet<int> FloorOnly(MSBE msb)
    {
        var map = new HashSet<int>();
        var floors = new HashSet<int>();
        foreach (var part in msb.Parts.GetEntries())
            if (Er(part) is { LightSetID: >= 0 } g)
            {
                if (part is MSBE.Part.Collision)
                    floors.Add(g.LightSetID);
                else if (part is not MSBE.Part.EnemyBase)
                    map.Add(g.LightSetID);
            }
        return new(floors.Except(map));
    }

    /// <summary>Every light set a part of the layout names (-1, the default, left out).</summary>
    public static SortedSet<int> Wanted(MSBE msb) =>
        new(msb.Parts.GetEntries().Select(Er).Where(g => g is not null).Select(g => g!.LightSetID).Where(id => id >= 0));

    /// <summary>
    /// The light sets only characters and floors name (each part of the layout that names it is an enemy, a person, a
    /// boss or a floor): DS3's boss and character sets (m45_00 111 Friede, 120 Ariandel; m40_00 110 the Fire Keeper,
    /// 120 Gundyr) and DS3's floor sets (<see cref="FloorOnly"/>).
    /// </summary>
    public static SortedSet<int> CharacterOnly(MSBE msb)
    {
        var map = new HashSet<int>();
        var characters = new HashSet<int>();
        foreach (var part in msb.Parts.GetEntries())
            if (Er(part) is { LightSetID: >= 0 } g)
                (part is MSBE.Part.EnemyBase or MSBE.Part.Collision ? characters : map).Add(g.LightSetID);
        return new(characters.Except(map));
    }

    /// <summary>
    /// The set Elden Ring lights its own characters with (2026-11-20 playtest: "Father Ariandel's lighting is too
    /// bright just like the firekeeper in the firelink shrine"). Measured on the hosts' draw params: Elden Ring's
    /// characters name set 100, whose lights are the sun (0.6 on m45_00) and next to nothing else (a second light of
    /// 0.05 that follows the camera, a local light of 0.015): 0.665 in all, as diffuse and as specular light. DS3 gives
    /// its characters strong lights of their own besides the sun: Ariandel's set 120 has a second light of 1.6, local
    /// lights of 0.47 and 1.59 (2.74 in all on the slot's scale, 4.1 times Elden Ring's set 100), the Fire Keeper's
    /// set 110 0.4, 0.3 and 0.4 with specular light of 1 and 2 (2.7 as specular light). Elden Ring has no baked light
    /// to brighten the room around them as DS3 did, so they stood out lit like a stage. A character set DS3 adds is
    /// now a copy of this one (<see cref="Add"/>).
    /// </summary>
    public const int HostCharacterSet = 100;

    /// <summary>A light of an added set is kept within this many times the slot's sun (DS3's far-view sets go to 13 times).</summary>
    public const float MaxOverSun = 8f;

    /// <summary>The lights of a set whose colour and strength DS3 sets per light set: the sun and the second directional light.</summary>
    public static readonly string[] SetLights =
    [
        "Directional Light DiffColor0", "Directional Light SpecColor0", "Directional Light DiffColor1", "Directional Light SpecColor1",
    ];

    /// <summary>
    /// A DS3 light of set <paramref name="mine"/> on the slot's scale, where the slot's set 0 has <paramref name="slot"/>
    /// for DS3's <paramref name="outdoor"/> (set 0). A set with a sun is an outdoor variant: each light is the slot's
    /// own tinted by DS3's change of colour from set 0, its strength the slot's plus DS3's change from set 0 times
    /// <paramref name="scale"/>, so a set that matches set 0 in DS3 matches it in the port (the slot's fill light is
    /// stronger than DS3's, so a ratio would overshoot: Firelink's ladder set has 13 times set 0's). A set without a sun
    /// (<paramref name="room"/>) is a room: its lights are DS3's own colours at DS3's strength times
    /// <paramref name="scale"/> (the map's DS3 light scale, as for the lamps), never the slot's outdoor fill light.
    /// </summary>
    public static Vector4 SetLight(Vector4 slot, Vector4 outdoor, Vector4 mine, bool room, float scale, float cap)
    {
        static float Tint(float s, float o, float m) => o > 1e-4f ? Math.Clamp(s * m / o, 0f, 1f) : m;
        if (room || outdoor.W <= 1e-4f)
            return new Vector4(mine.X, mine.Y, mine.Z, Math.Min(mine.W * scale, cap));
        return new Vector4(Tint(slot.X, outdoor.X, mine.X), Tint(slot.Y, outdoor.Y, mine.Y), Tint(slot.Z, outdoor.Z, mine.Z),
            Math.Clamp(slot.W + (mine.W - outdoor.W) * scale, 0f, cap));
    }

    /// <summary>
    /// Adds to the slot's light sets every set in <paramref name="wanted"/> that DS3's draw params have and the host's
    /// lack: the sets DS3's map pieces and objects name (<see cref="Carry"/>) and the ones its cutscenes pick. Each new
    /// set starts as a copy of the slot's set 0 and takes from DS3's set the sun's direction (turned by the map offset
    /// like set 0's) and the colour and strength of the sun and of the second light (<see cref="SetLight"/>), so a room
    /// DS3 lights without a sun (m45_00 set 1 "暗闇用", Friede's hall; m51_00 set 2, Darkeater Midir's cave) has no sun
    /// in the port either. Everything else (sharpness, occlusion weights, sky colours) stays the
    /// slot's, except the local lights of a set map pieces name, which are DS3's (<see cref="LocalLights"/>). A set only
    /// characters name, or a character set by DS3's numbering (100 to 199), is a copy of the slot's
    /// <see cref="HostCharacterSet"/> with DS3's sun direction, as before (DS3's own character lights lit bosses like a
    /// stage, #241). Values are kept in ID order. Returns the IDs added and a line for the log (null when none).
    /// </summary>
    /// <param name="ds3Scale">The map's DS3 light scale (<see cref="MapLightScale.Scale.Light"/>); 0 = the slot's sun over DS3's.</param>
    public static (List<int> Added, string? Note) Add(GPARAM gparam, GPARAM ds3, IEnumerable<int> wanted, float sunTurnDegrees,
        IReadOnlySet<int>? characterSets = null, float ds3Scale = 0, IReadOnlySet<int>? floorSets = null)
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
        var rooms = new List<int>();
        var darkFloors = new List<int>();
        // DS3's value of a light for a set, and the slot's and DS3's sun of set 0 (the scale's fallback and the cap).
        Vector4? Ds3Value(string name, int id)
        {
            var source = ds3Light.Params.FirstOrDefault(x => x.Name1 == name);
            int si = source?.ValueIDs.IndexOf(id) ?? -1;
            return source is not null && si >= 0 && si < source.Values.Count && source.Values[si] is Vector4 v ? v : null;
        }
        Vector4? SlotValue(string name)
        {
            var own = light.Params.FirstOrDefault(x => x.Name1 == name);
            int oi = own is null ? -1 : Math.Max(0, own.ValueIDs.IndexOf(0));
            return own is not null && oi < own.Values.Count && own.Values[oi] is Vector4 v ? v : null;
        }
        bool? Ds3Switch(string name, int id)
        {
            var source = ds3Light.Params.FirstOrDefault(x => x.Name1 == name);
            int si = source?.ValueIDs.IndexOf(id) ?? -1;
            return source is not null && si >= 0 && si < source.Values.Count && source.Values[si] is bool b ? b : null;
        }
        Vector2? Ds3Angle(string name, int id)
        {
            var source = ds3Light.Params.FirstOrDefault(x => x.Name1 == name);
            int si = source?.ValueIDs.IndexOf(id) ?? -1;
            return source is not null && si >= 0 && si < source.Values.Count && source.Values[si] is Vector2 a ? a : null;
        }
        bool? SlotSwitch(string name)
        {
            var own = light.Params.FirstOrDefault(x => x.Name1 == name);
            int oi = own is null ? -1 : Math.Max(0, own.ValueIDs.IndexOf(0));
            return own is not null && oi < own.Values.Count && own.Values[oi] is bool b ? b : null;
        }
        var localNotes = new List<string>();
        float slotSun = SlotValue(SetLights[0])?.W ?? 0, ds3Sun = Ds3Value(SetLights[0], 0)?.W ?? 0;
        float scale = ds3Scale > 0 ? ds3Scale : slotSun > 0 && ds3Sun > 0 ? slotSun / ds3Sun : 1f;
        float cap = slotSun > 0 ? slotSun * MaxOverSun : float.MaxValue;

        foreach (var id in added)
        {
            bool character = hostIds.Contains(HostCharacterSet)
                             && ((characterSets?.Contains(id) ?? false) || id is >= 100 and < 200);
            if (character)
                asCharacter.Add(id);
            int baseId = character ? HostCharacterSet : 0;
            bool noSun = Ds3Value(SetLights[0], id) is { W: <= 1e-4f };
            bool room = !character && noSun;
            // A floor DS3 lights without a sun (a room's floor) lights whoever stands on it without one too: as a plain
            // copy of set 100 the player stood sunlit in Firelink's dark halls (1.0.931).
            bool darkFloor = character && noSun && (floorSets?.Contains(id) ?? false);
            if (room)
                rooms.Add(id);
            if (darkFloor)
                darkFloors.Add(id);
            // DS3's own local lights for a set its map pieces and objects name (LocalLights): a room's are DS3's at
            // the map's scale, an outdoor variant's the slot's plus DS3's change from its set 0.
            Dictionary<string, object> locals = character ? new() : LocalLights(id, room, scale, cap, Ds3Value, Ds3Switch, SlotValue, SlotSwitch, sunTurnDegrees, Ds3Angle);
            foreach (var (k, v) in locals.Where(l => l.Value is Vector4).Select(l => (l.Key, (Vector4)l.Value)))
                if ((k == SetLightParams[2].Diff || k == SetLightParams[3].Diff) && Strength(v) > 1e-4f)
                    localNotes.Add(string.Create(inv, $"{id} {(k == SetLightParams[2].Diff ? "1" : "2")}: {v.X:0.##} {v.Y:0.##} {v.Z:0.##} x{v.W:0.###}"));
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
                else if ((!character || darkFloor) && value is Vector4 slot && SetLights.Contains(p.Name1) && Ds3Value(p.Name1, id) is { } mine)
                    value = SetLight(slot, Ds3Value(p.Name1, 0) ?? default, mine, room || darkFloor, scale, cap);
                else if (locals.TryGetValue(p.Name1, out var local) && local.GetType() == value.GetType())
                    value = local;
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
        return (added, $"DS3 light sets {string.Join(", ", names)} added beside the host's {string.Join(", ", hostIds.Order())}: set 0 with DS3's sun direction and DS3's sun and second light"
            + string.Create(inv, $" (rooms without a sun at DS3's strengths x{scale:0.###}: {(rooms.Count > 0 ? string.Join(", ", rooms) : "none")}; the rest as set 0 plus DS3's change from its set 0)")
            + (asCharacter.Count > 0 ? $"; character and floor sets {string.Join(", ", asCharacter)} are copies of set {HostCharacterSet}" : "")
            + (darkFloors.Count > 0 ? $" (floors DS3 lights without a sun, so whoever stands on them has none: {string.Join(", ", darkFloors)})" : "")
            + (localNotes.Count > 0 ? $"; DS3's local lights (set light: colour x strength): {string.Join(", ", localNotes)}" : ""));
    }

    /// <summary>
    /// The local lights of a set DS3's map pieces and objects name, as the values to write over the copy of set 0
    /// (2026-12-23: DS3's dark rooms are lit blue-grey, the port's neutral or warm; Firelink Shrine red over green 0.87
    /// and blue over green 1.25 in DS3, 1.11 and 1.08 in the port).
    /// <para>
    /// Each DS3 light set has two local lights besides the sun and the second light: directional lights with their own
    /// colour, direction and strength and a switch each ("Directional Enable LocalLight1/2"), which light the whole of
    /// every part that names the set, map pieces included (soulsmodding wiki, "DS3 gparam basics": "local lights
    /// generally illuminate the whole asset (chr, obj, or mappiece)"; Elden Ring's draw params have the same lights and
    /// switches). DS3 lights its rooms with them: Firelink's halls (DS3 m40_00 sets 30, 31 and 32) have no sun, no second
    /// light and no light from above or below, only a pale blue local light each ((0.69, 0.87, 1) x0.3, (0.81, 0.88, 1)
    /// x1.7, (0.70, 0.83, 1) x1.5, switched on) slanting down from 23 degrees. Up to now every set the port added was a
    /// copy of the slot's set 0 with only DS3's sun and second light (<see cref="Add"/>), and set 0 is the light
    /// reference's, whose local lights are switched off (m45_01): the rooms DS3 lights blue had no light of their own
    /// left but the baked volume, and the warm effect lights and the reference's neutral sky light outweighed it.
    /// </para>
    /// A room (no sun, <paramref name="room"/>) takes DS3's local lights as they are, at DS3's strength times
    /// <paramref name="scale"/> (the map's DS3 light scale, as its second light, <see cref="SetLight"/>); a switched-off
    /// DS3 light is off. An outdoor variant takes the slot's set 0 light plus DS3's change from its set 0
    /// (<see cref="Shift"/>; a light DS3's set 0 has too adds nothing). A light that shines takes DS3's direction, turned
    /// with the map like the sun's. Sharpness and occlusion weights stay the slot's. Returns param name to value; empty
    /// when DS3 has no local lights.
    /// </summary>
    public static Dictionary<string, object> LocalLights(int id, bool room, float scale, float cap,
        Func<string, int, Vector4?> ds3Value, Func<string, int, bool?> ds3Switch, Func<string, Vector4?> slotValue, Func<string, bool?> slotSwitch,
        float sunTurnDegrees, Func<string, int, Vector2?> ds3Angle)
    {
        var result = new Dictionary<string, object>();
        static Vector4 Lit(Vector4 v, bool? on) => on == false ? v with { W = 0 } : v;
        foreach (var (diff, spec, angle, enable) in SetLightParams.Skip(2))
        {
            if (enable is null)
                continue;
            bool shines = false;
            foreach (var name in new[] { diff, spec })
            {
                if (ds3Value(name, id) is not { } mine)
                    continue;
                var mineLit = Lit(mine, ds3Switch(enable, id));
                var outdoorLit = Lit(ds3Value(name, 0) ?? default, ds3Switch(enable, 0));
                var slotLit = Lit(slotValue(name) ?? default, slotSwitch(enable));
                Vector4? v = room ? SetLight(slotLit, outdoorLit, mineLit, room: true, scale, cap) : Shift(slotLit, outdoorLit, mineLit, scale, cap);
                if (v is not { } value)
                    continue;
                result[name] = value;
                if (name == diff)
                    shines = Strength(value) > 1e-4f;
            }
            if (!result.ContainsKey(diff))
                continue;
            result[enable] = shines;
            if (shines && ds3Angle(angle, id) is { } a)
                result[angle] = MapAtmosphere.SunTurn(a, sunTurnDegrees);
        }
        return result;
    }

    /// <summary>The lights of a set: colour params (diffuse, specular), angle, and the switch that turns it on (none for the first two).</summary>
    public static readonly (string Diff, string Spec, string Angle, string? Enable)[] SetLightParams =
    [
        ("Directional Light DiffColor0", "Directional Light SpecColor0", "Directional Light Angle0", null),
        ("Directional Light DiffColor1", "Directional Light SpecColor1", "Directional Light Angle1", null),
        ("Directional Light LocalLight DiffColor1", "Directional Light LocalLight SpecColor1", "Directional Light LocalLight Angle1", "Directional Enable LocalLight1"),
        ("Directional Light LocalLight DiffColor2", "Directional Light LocalLight SpecColor2", "Directional Light LocalLight Angle2", "Directional Enable LocalLight2"),
    ];

    /// <summary>How much light a colour value gives: its largest channel times its strength (W).</summary>
    public static float Strength(Vector4 v) => MathF.Max(0, MathF.Max(v.X, MathF.Max(v.Y, v.Z))) * MathF.Max(0, v.W);

    /// <summary>
    /// A light of one of the host's own sets in a place file, moved by DS3's change from its base file to the place:
    /// the slot's strength plus (place - base) times <paramref name="scale"/> (strength = largest channel times W, so
    /// a light DS3 writes as black with W 1 counts as off), in the place's colour where it gives light. Null when DS3's
    /// place leaves the light as its base file has it.
    /// </summary>
    public static Vector4? Shift(Vector4 slot, Vector4 ds3Base, Vector4 place, float scale, float cap)
    {
        if (Vector4.DistanceSquared(ds3Base, place) < 1e-8f)
            return null;
        float e = Math.Clamp(Strength(slot) + (Strength(place) - Strength(ds3Base)) * scale, 0f, cap);
        var colour = Strength(place) > 1e-4f ? new Vector3(place.X, place.Y, place.Z) : new Vector3(slot.X, slot.Y, slot.Z);
        float max = MathF.Max(colour.X, MathF.Max(colour.Y, colour.Z));
        if (max <= 1e-4f)
            return new Vector4(0, 0, 0, 0);
        colour /= max;
        return new Vector4(colour, e);
    }

    /// <summary>
    /// A place file's change to the host's own light sets (2026-12-08 playtest of Darkeater Midir's cave: "the player
    /// and midir model's dont look like they are rendering according to the light at all"). DS3's place file of the
    /// cave, m51_00_0200, changes exactly one thing in the light sets: set 100, the light DS3's floors give whoever
    /// stands on them (all of Midir's floors h012100 to h012104 name it, and Midir stands there). Outdoors (m51_00_0000)
    /// set 100 is a sun of 1.8 and a fill light of 0.6; in the cave it is a sun of 0.5, a fill light of 1, a local light
    /// of 1 and a second local light of 0.3 (LightMask influence 0.65): characters in the dark cave are lit from all
    /// around, not by the sun. Set 100 is one of the host's own sets, so <see cref="Add"/> leaves it alone and the cave's
    /// place file kept Elden Ring's outdoor character light: the sun (0.6, which the cave's rock shades) and almost
    /// nothing else (fill 0.05, local light 0.015), so the player and Midir stood lit by the baked light alone.
    /// <para>Now each host set a place changes takes DS3's change on the map's one DS3 light scale (<see cref="Shift"/>),
    /// with DS3's direction for each light it changes (turned with the map) and DS3's switch for the local lights. The
    /// base file is untouched, so characters outdoors keep Elden Ring's character light (#241).</para>
    /// Returns a line for the log (null when no place changes a host set).
    /// </summary>
    public static string? PlaceShift(GPARAM gparam, GPARAM ds3Base, GPARAM place, IReadOnlySet<int> hostOwned, float sunTurnDegrees, float ds3Scale)
    {
        var light = MapAtmosphere.Group(gparam, "LightSet");
        var baseLight = MapAtmosphere.Group(ds3Base, "LightSet");
        var placeLight = MapAtmosphere.Group(place, "LightSet");
        if (light is null || baseLight is null || placeLight is null)
            return null;
        static GPARAM.Param? P(GPARAM.Group g, string name) => g.Params.FirstOrDefault(x => x.Name1 == name);
        static object? Get(GPARAM.Group g, string name, int id)
        {
            var p = P(g, name);
            int i = p?.ValueIDs.IndexOf(id) ?? -1;
            return p is not null && i >= 0 && i < p.Values.Count ? p.Values[i] : null;
        }
        static bool Put(GPARAM.Group g, string name, int id, object value)
        {
            var p = P(g, name);
            int i = p?.ValueIDs.IndexOf(id) ?? -1;
            if (p is null || i < 0 || i >= p.Values.Count || p.Values[i].GetType() != value.GetType())
                return false;
            p.Values[i] = value;
            return true;
        }
        float slotSun = Get(light, SetLights[0], 0) is Vector4 s0 ? s0.W : 0;
        float ds3Sun = Get(baseLight, SetLights[0], 0) is Vector4 d0 ? d0.W : 0;
        float scale = ds3Scale > 0 ? ds3Scale : slotSun > 0 && ds3Sun > 0 ? slotSun / ds3Sun : 1f;
        float cap = slotSun > 0 ? slotSun * MaxOverSun : float.MaxValue;
        var inv = CultureInfo.InvariantCulture;
        var notes = new List<string>();
        foreach (var id in hostOwned.Order())
        {
            var lights = new List<string>();
            for (int k = 0; k < SetLightParams.Length; k++)
            {
                var (diff, spec, angle, enable) = SetLightParams[k];
                bool changed = false;
                float diffuse = 0;
                foreach (var name in new[] { diff, spec })
                {
                    if (Get(light, name, id) is not Vector4 slot || Get(baseLight, name, id) is not Vector4 b || Get(placeLight, name, id) is not Vector4 m)
                        continue;
                    if (Shift(slot, b, m, scale, cap) is not { } v || !Put(light, name, id, v))
                        continue;
                    changed = true;
                    if (name == diff)
                    {
                        diffuse = v.W;
                        lights.Add(string.Create(inv, $"{(k == 0 ? "sun" : k == 1 ? "fill" : $"local {k - 1}")} {Strength(slot):0.###}->{v.W:0.###}"));
                    }
                }
                if (!changed)
                    continue;
                if (Get(placeLight, angle, id) is Vector2 a)
                    Put(light, angle, id, MapAtmosphere.SunTurn(a, sunTurnDegrees));
                if (k == 1 && Get(placeLight, "Directional LightLight1 FollowedCamera", id) is bool follow)
                    Put(light, "Directional LightLight1 FollowedCamera", id, follow);
                if (enable is not null && Get(placeLight, enable, id) is bool on)
                    Put(light, enable, id, on);
            }
            if (lights.Count > 0)
                notes.Add($"{id} ({string.Join(", ", lights)})");
        }
        return notes.Count == 0 ? null
            : string.Create(inv, $"the place changes the host's own light sets, moved by DS3's change from its base file x{scale:0.###}: ") + string.Join("; ", notes);
    }

    /// <summary>Every ID a group's params have a value for.</summary>
    public static HashSet<int> Ids(GPARAM.Group group) => [.. group.Params.SelectMany(p => p.ValueIDs)];

    /// <summary>
    /// After the draw params are written: a part whose light set they lack goes back to -1, the default. Returns a line for the log.
    /// </summary>
    public static string Finish(MSBE msb, IReadOnlySet<int> defined)
    {
        var kept = new SortedDictionary<int, int>();
        int reset = 0, parts = 0;
        foreach (var g in msb.Parts.GetEntries().Select(Er))
        {
            if (g is null)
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
        }
        var own = kept.Where(k => k.Key != 0).Select(k => $"{k.Key} x{k.Value}").ToList();
        return $"light sets: {kept.Values.Sum()} of {parts} parts name a light set; map pieces and objects name DS3's ({kept.GetValueOrDefault(0)} on set 0"
               + (own.Count > 0 ? $"; {string.Join(", ", own.Take(24))}{(own.Count > 24 ? ", ..." : "")}" : "") + ")"
               + (reset > 0 ? $"; {reset} on sets the draw params lack went back to the default" : "");
    }
}
