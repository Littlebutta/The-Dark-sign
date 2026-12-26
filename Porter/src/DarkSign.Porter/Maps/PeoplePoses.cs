using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The poses and gestures of DS3's people, the characters with the player's own body (c0000): Hawkwood on the steps of
/// Firelink, Greirat in his cell, Siegward asleep in the kitchen, Yoel among the dead, the bows and shrugs that go with
/// what they say.
/// <para>
/// DS3 never places a person in a pose (0 of 153 in its map files). It asks for one by the number of an animation, in
/// three places, and all three play the person's "W_Event" + number, as the player's scripted moves do
/// (<see cref="PlayerEventAnims"/>):
/// </para>
/// <list type="bullet">
/// <item>the map scripts (2003[18] Force Animation Playback, 2004[14] Rotate Character): 53 numbers;</item>
/// <item>the spoken lines: two pairs (a SpEffect the speaker must hold, an animation) in TalkParam, on 111 lines;</item>
/// <item>the talk scripts' own commands.</item>
/// </list>
/// <para>
/// Elden Ring's human body answers 5 of the 53, so up to 26 Dec 2026 nearly everybody just stood there, and nobody ever
/// held the marks these animations carry (SpEffects 150 to 159: "is still in the pose") or gave their signals (Gael's
/// 91110 tells his script when to take him away). <see cref="PlayerEventAnims"/> now brings them with the player's.
/// </para>
/// </summary>
public static class PeoplePoses
{
    /// <summary>The body of the player and of every person.</summary>
    public const string Body = "c0000";

    /// <summary>Where the numbers of the people's poses begin (90000 to 91230 in DS3); their gestures and seats have none below.</summary>
    public const int FirstPose = 90_000;

    /// <summary>
    /// DS3 numbers under which Elden Ring's human body has another motion, and the number DS3's gets here. Both games' clips
    /// of the numbers the scripts use were laid over each other (26 Dec 2026, the average difference of all bones): 60060,
    /// 60070, 60080, 60210, 60230, 60231, 60380, 60800, 69001 and 69003 are the same motion (0 to 4 degrees) and keep
    /// Elden Ring's, but the player's pull at the sword in Gundyr (60750) is 31 degrees off, Elden Ring's 69002 plays 67100
    /// (28 degrees off), and its 60220 (a lever), 90300 and 90400 are states with no animation. 63010 (leaving a world, 26 degrees off) stays Elden Ring's: its
    /// own scripts and effects go with it. Neither game has anything from 94000 to 97999.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int> OwnNumbers = new Dictionary<int, int> { [60220] = 95220, [60750] = 95750, [69002] = 95002, [90300] = 95300, [90400] = 95400 };

    /// <summary>The number a DS3 animation of the human body has in the port.</summary>
    public static int Number(int ds3) => OwnNumbers.GetValueOrDefault(ds3, ds3);

    /// <summary>Who DS3's map files place under which entity number, and under which group's.</summary>
    public sealed class Cast(IReadOnlyDictionary<long, string> models)
    {
        /// <summary>The model (cNNNN) of a DS3 entity, or of a group all of whose members have the same; else null.</summary>
        public string? ModelOf(long entity) => models.TryGetValue(entity, out var model) && model.Length > 0 ? model : null;

        public bool IsPerson(long entity) => string.Equals(ModelOf(entity), Body, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly ConditionalWeakTable<GameArchives, ConcurrentDictionary<MapId, List<(long Entity, string Model)>>> Read = new();

    /// <summary>The characters of the DS3 maps' files; each file is read once per run.</summary>
    public static Cast CastOf(GameArchives ds3, IEnumerable<MapId> maps, List<string>? notes = null)
    {
        var read = Read.GetOrCreateValue(ds3);
        return CastOf(maps.Distinct().SelectMany(id => read.GetOrAdd(id, map =>
        {
            var path = MapPorter.MsbPath(map);
            if (!ds3.Contains(path))
                return [];
            try { return Placed(MSB3.Read(ds3.Read(path))); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes?.Add($"{map}: characters not read ({ex.Message})");
                return [];
            }
        })));
    }

    internal static Cast CastOf(IEnumerable<(long Entity, string Model)> placed)
    {
        var models = new Dictionary<long, string>();
        foreach (var (entity, model) in placed)
            if (!models.TryAdd(entity, model) && !models[entity].Equals(model, StringComparison.OrdinalIgnoreCase))
                models[entity] = "";
        return new Cast(models);
    }

    internal static List<(long Entity, string Model)> Placed(MSB3 msb)
    {
        var placed = new List<(long, string)>();
        foreach (var part in msb.Parts.Enemies.Where(p => !string.IsNullOrEmpty(p.ModelName)))
            foreach (var number in part.EntityGroups.Prepend(part.EntityID).Where(n => n > 0).Distinct())
                placed.Add((number, part.ModelName));
        return placed;
    }

    // ---- The spoken lines ----

    /// <summary>One of a DS3 line's two gestures: the SpEffect the speaker must hold (-1: any time) and the animation.</summary>
    public readonly record struct Gesture(int Effect, int Anim);

    /// <summary>
    /// The gestures of a DS3 line, in the order DS3 looks at them: it plays the first whose SpEffect the speaker holds, once,
    /// while the line runs (DarkSoulsIII.exe 1.15.2 +0xf083a0, called every frame of a line from +0xf08800).
    /// </summary>
    public static List<Gesture> GesturesOf(PARAM.Row ds3)
    {
        var found = new List<Gesture>();
        for (int i = 0; i < 2; i++)
            if (PeopleArmour.Cell(ds3, $"AnimationId{i}") is > 0 and var anim && PeopleArmour.Cell(ds3, $"SpEffectId{i}") is var effect && effect is -1 or > 0)
                found.Add(new Gesture(effect, anim));
        return found;
    }

    /// <summary>
    /// The one gesture an Elden Ring line can hold (<see cref="Write"/>): the last DS3 would come to, among those whose
    /// SpEffect has a row here. It is the usual one, as the first is for a special state: 9 lines (12000000 and on) have 20002
    /// while the speaker holds 151 and otherwise 20009, with 150; two (13000200, 13000400) have 20 with 152, otherwise 20000.
    /// </summary>
    public static (int Condition, int Anim)? Usual(IReadOnlyList<Gesture> gestures, Func<long, long?>? spEffect)
    {
        foreach (var g in gestures.Reverse())
        {
            if (g.Effect == -1)
                return (-1, Number(g.Anim));
            if (spEffect?.Invoke(g.Effect) is > 0 and <= int.MaxValue and var row)
                return ((int)row, Number(g.Anim));
        }
        return null;
    }

    /// <summary>
    /// Puts a gesture into an Elden Ring line. Elden Ring 2.7.2 still runs DS3's routine every frame of a line (+0xe9d960,
    /// called from +0xe9d27c, picks with +0xe9d4b0), but its rows gained a field in front and the routine still reads the old
    /// places: what it takes for the first pair is the voice (as the SpEffect) and <c>spEffectId0</c> (as the animation), and
    /// for the second <c>motionId0</c> and <c>spEffectId1</c>. All 10,309 lines of its own have -1 there, so it never shows.
    /// So a line with a voice carries its gesture as the second pair (nobody holds a SpEffect with a voice's number), and a
    /// line without one (-1, which means "any time") as the first, which can't ask for a SpEffect.
    /// </summary>
    /// <returns>Whether the line has the gesture now.</returns>
    public static bool Write(PARAM.Row line, (int Condition, int Anim) gesture)
    {
        if (PeopleArmour.Cell(line, "voiceId") > 0)
        {
            PeopleArmour.SetCell(line, "motionId0", gesture.Condition);
            PeopleArmour.SetCell(line, "spEffectId1", gesture.Anim);
            return true;
        }
        if (gesture.Condition != -1)
            return false;
        PeopleArmour.SetCell(line, "spEffectId0", gesture.Anim);
        return true;
    }

    /// <summary>Gives the ported lines their gestures; the report line.</summary>
    internal static string WriteAll(IReadOnlyCollection<(PARAM.Row Row, List<Gesture> Ds3)> lines, Func<long, long?>? spEffect)
    {
        int done = 0;
        var left = new List<string>();
        foreach (var (row, gestures) in lines)
        {
            if (Usual(gestures, spEffect) is not { } usual)
                left.Add($"{row.ID}: no row for SpEffect {string.Join("/", gestures.Select(g => g.Effect))}");
            else if (!Write(row, usual))
                left.Add($"{row.ID}: no voice, and its gesture {usual.Anim} asks for a SpEffect");
            else
                done++;
        }
        return $"people talk: {done} of {lines.Count} lines with a gesture of the speaker's in DS3 have it ({lines.Count(l => l.Ds3.Count > 1)} have two in DS3 and keep the usual one)"
               + (left.Count > 0 ? $"; without: {string.Join("; ", left.Take(12))}{(left.Count > 12 ? " ..." : "")}" : "");
    }

    /// <summary>The animations DS3's lines play, by DS3's numbers.</summary>
    public static SortedSet<int> OfLines(PARAM talk) => [.. talk.Rows.SelectMany(GesturesOf).Select(g => g.Anim)];

    // ---- The talk scripts ----

    /// <summary>
    /// The people's animations the maps' talk scripts name: every whole number in a command that is one of
    /// <paramref name="poses"/>. Which command it is doesn't matter, as no other number of theirs (flags, lines, texts, shops)
    /// is that small.
    /// </summary>
    public static SortedSet<int> OfTalkScripts(GameArchives ds3, IEnumerable<MapId> maps, IReadOnlySet<int> poses)
    {
        var found = new SortedSet<int>();
        foreach (var path in maps.Distinct().Select(TalkPort.TalkPath).Where(ds3.Contains))
            foreach (var file in BND4.Read(ds3.Read(path)).Files.Where(f => TalkPort.ScriptId(f.Name) is not null))
                try { found.UnionWith(Named(ESD.Read(file.Bytes), poses)); }
                catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException) { } // the talk port reports a script it can't read
        return found;
    }

    internal static IEnumerable<int> Named(ESD talk, IReadOnlySet<int> poses) =>
        talk.StateGroups.Values.SelectMany(g => g.Values).SelectMany(TalkPort.Commands).SelectMany(c => c.Arguments)
            .SelectMany(a => TalkPort.Numbers(a)).Where(n => n is > 0 and < int.MaxValue && poses.Contains((int)n)).Select(n => (int)n);
}
