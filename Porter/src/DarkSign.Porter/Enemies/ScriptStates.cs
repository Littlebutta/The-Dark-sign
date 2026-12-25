using System.Buffers.Binary;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a DS3 character does in a scripted state (EventNNNNN_onUpdate in its action\script\cXXXX.hks), brought over whole.
/// <para>
/// A ported character runs the behaviour script of its Elden Ring template, and up to PR #596 only the name of the state a
/// move hands over to was taken from DS3's (<see cref="EventChains"/>). Where DS3's function chooses, or the template's does, the
/// template's stayed: on 47 characters of the 9 December build. Elden Ring's c3061 leaves its pose 30000 at once unless it carries
/// SpEffect 5838, which no DS3 enemy does, so hollow soldiers, slaves, wolves and Carthus swordsmen placed kneeling, sitting or asleep got
/// up as soon as they were loaded; the mimic never chose between waking, sleeping on and dying, Irithyll's giant slaves didn't
/// fall dead out of their work, and the Ancient Wyvern didn't pick its next breath by the marks its fight's script gives it.
/// </para>
/// <para>
/// DS3's compiled function is copied into the script as it is (both games' scripts are the same format, down to the file
/// header) and only what it names changes: the shared EventCommonFunction, which wants the state's number in Elden Ring; the
/// question "アニメ終了か" (has the animation ended), which Elden Ring's scripts ask by its number; a random number, a question Elden
/// Ring's program lost; and the SpEffects it asks for, whose ported rows have IDs a script's 32-bit floats can hold
/// (<see cref="ScriptRules.OwnBase"/>). The other questions have the same numbers in both programs: both keep a table of the
/// questions' names (DS3 1.15.2 .data +0x45af620, Elden Ring 2.7.2 .data +0x3b1dd70; read 2026-12-24). A function that asks for
/// anything not known to be the same is not taken, and the report says what it was.
/// </para>
/// </summary>
public static class ScriptStates
{
    private const string EventCommon = "EventCommonFunction", AnimEndedName = "アニメ終了か", OwnRandom = "DarkSign_Random";
    private const int GetSpEffect = 1116, GetRandomInt = 1003, AnimEnded = 339;

    // The questions both programs' tables give the same name.
    private static readonly HashSet<int> Questions =
    [
        105, 106, 107, 113, 114, 115, 116, 118, 120, 121, 122, 123, 124, 200, 201, 202, 205, 206, 207, 222, 224, 225, 227, 231, 232, 233, 234, 236, 237, 243, 245,
        246, 248, 251, 254, 256, 257, 258, 262, 263, 264, 267, 269, 270, 271, 273, 274, 275, 276, 277, 278, 279, 280, 281, 283, 284, 285, 287, 291, 292, 294, 295,
        299, 300, 301, 303, 304, 305, 306, 313, 315, 316, 317, 322, 323, 324, 326, 327, 328, 329, 330, 331, 333, 334, 335, 336, 337, 338, 339, 340, 342, 343, 344,
        345, 346, 347, 348, 349, 350, 353, 354, 355, 356, 357, 358, 360, 361, 1000, 1001, 1007, 1008, 1009, 1010, 1101, 1105, 1106, 1107, 1108, 1109, 1110, 1111,
        1112, 1113, 1114, 1115, 1116, 1117, 1118, 1119, 1120, 1121, 2000, 2002, 2003, 2010, 2011, 2012, 2016,
    ];

    // The values both shared scripts define alike.
    private static bool SameValue(string global) => global is "TRUE" or "FALSE"
        || global.StartsWith("DAMAGE_TYPE_", StringComparison.Ordinal) || global.StartsWith("DAMAGE_LEVEL_", StringComparison.Ordinal)
        || global.StartsWith("DEATH_TYPE_", StringComparison.Ordinal);

    private static volatile IReadOnlySet<int> _asked = new HashSet<int>();
    private static readonly object Learning = new();
    private static bool _learned;

    /// <summary>The DS3 SpEffects DS3's scripted states ask for: their ported rows need IDs a script can name.</summary>
    public static IReadOnlySet<int> Asked => _asked;

    /// <summary>
    /// Reads every DS3 character's script for the SpEffects its states ask for, once. It has to come before the first effect
    /// is ported (<see cref="ChrEffects.SpEffectId"/>), so it is done when DS3's archives are opened.
    /// </summary>
    public static void Learn(Func<string, bool> contains, Func<string, byte[]> read)
    {
        lock (Learning)
        {
            if (_learned)
                return;
            _learned = true;
            int scripts = 0, unread = 0;
            var asked = new HashSet<int>();
            for (int chr = 1000; chr < 10_000; chr++)
            {
                var path = $"/action/script/c{chr:D4}.hks";
                if (chr == 9997 || !contains(path))
                    continue;
                try
                {
                    asked.UnionWith(AskedBy(BehaviourScript.Read(read(path))));
                    scripts++;
                }
                catch (Exception e) when (e is InvalidDataException or IOException or OverflowException or ArgumentException) { unread++; }
            }
            _asked = asked;
            Console.WriteLine($"enemy scripts: {scripts} DS3 characters' scripted states ask for {asked.Count} SpEffects" + (unread > 0 ? $"; FAIL {unread} scripts could not be read" : ""));
        }
    }

    /// <summary>The DS3 SpEffects a script's scripted states ask for that a ported script can name.</summary>
    public static IEnumerable<int> AskedBy(BehaviourScript script) =>
        script.Named().Where(p => EventChains.IsState(p.Key)).SelectMany(p => Calls(p.Value))
            .Where(c => c.Function == "env" && c.Args is [{ Number: GetSpEffect }, { Number: { } id }] && Nameable(id)).Select(c => (int)c.Args[1].Number!.Value).ToHashSet();

    private static bool Nameable(double id) => id > 0 && id == Math.Floor(id) && ScriptRules.OwnBase + id <= BehaviourCode.MaxId;

    // What a register holds when a call is made: a constant (its number or text, null for anything else) and the instruction that put it there.
    private sealed record Value(int At, double? Number, string? Text);
    private sealed record CallSite(int At, int NameAt, string? Function, IReadOnlyList<Value> Args);

    private static uint Word(BehaviourScript.Function f, int i) => BinaryPrimitives.ReadUInt32BigEndian(f.Code.AsSpan(i * 4));

    // The calls of a function, in order. The compiler loads what a call needs right before it, so the last value put in a register is the call's.
    private static List<CallSite> Calls(BehaviourScript.Function f)
    {
        var globals = new Dictionary<int, (int At, string? Name)>();
        var values = new Dictionary<int, Value>();
        var calls = new List<CallSite>();
        for (int i = 0; i < f.Instructions; i++)
        {
            uint w = Word(f, i);
            int op = (int)(w >> 25), a = (int)(w & 0xFF), b = (int)(w >> 17 & 0xFF), bx = (int)(w >> 8 & 0x1FFFF);
            var k = op is BehaviourCode.OpLoadK or BehaviourCode.OpGetGlobalMem && bx < f.Constants.Count ? f.Constants[bx] : null;
            switch (op)
            {
                case BehaviourCode.OpGetGlobalMem:
                    globals[a] = (i, k?.Text);
                    values.Remove(a);
                    break;
                case BehaviourCode.OpLoadK:
                    values[a] = new Value(i, k is { Type: 3, Raw.Length: 4 } ? BinaryPrimitives.ReadSingleBigEndian(k.Raw) : null, k is { Type: 4 } ? k.Text : null);
                    globals.Remove(a);
                    break;
                case BehaviourCode.OpCall or BehaviourCode.OpCallConstant or BehaviourCode.OpCallNoArgs:
                    calls.Add(new CallSite(i, globals.TryGetValue(a, out var g) ? g.At : -1, g.Name,
                        [.. Enumerable.Range(1, Math.Max(0, b - 1)).Select(n => values.GetValueOrDefault(a + n) ?? new Value(-1, null, null))]));
                    globals.Remove(a);
                    values.Remove(a);
                    break;
                case BehaviourCode.OpData or BehaviourCode.OpJmp or BehaviourCode.OpReturn or BehaviourCode.OpEq or BehaviourCode.OpLe or 5 or 56 or 57 or 59: // the comparisons' other forms
                    break;
                default: // something else is in the register now
                    globals.Remove(a);
                    values.Remove(a);
                    break;
            }
        }
        return calls;
    }

    /// <summary>The shared function's stand-in for a state: DS3's scripts call it without the state's number.</summary>
    private static string OwnCommon(int state) => $"DarkSign_EventCommon_{state}";

    /// <summary>
    /// DS3's function of a scripted state as Elden Ring's script can run it, or null with what it asks for that isn't known to
    /// be the same.
    /// </summary>
    /// <param name="idOf">The ported row of a DS3 SpEffect.</param>
    public static BehaviourScript.Function? Translate(BehaviourScript.Function ds3, int state, Func<int, int> idOf, out string why)
    {
        why = "";
        var w = new BehaviourCode.Writer(ds3);
        for (int i = 0; i < ds3.Instructions; i++)
            w.Code.Add(Word(ds3, i));
        if (w.Code.Any(x => x >> 25 is 6 or BehaviourCode.OpSetGlobal or BehaviourCode.OpClosure) || ds3.Functions.Count > 0)
        {
            why = "a form of instruction no other state has";
            return null;
        }
        if (ds3.Constants.Where((c, i) => c.Type == 4 && w.Code.Any(x => x >> 25 == BehaviourCode.OpGetGlobalMem && (x >> 8 & 0x1FFFF) == i))
                .FirstOrDefault(c => c.Text is not ("env" or "Fire" or EventCommon) && !SameValue(c.Text!)) is { } unknown)
        {
            why = unknown.Text!;
            return null;
        }
        foreach (var call in Calls(ds3))
            switch (call.Function)
            {
                case EventCommon when call.Args.Count == 0:
                    w.Rename(call.NameAt, OwnCommon(state));
                    break;
                case "Fire":
                    break;
                case "env" when call.Args is [{ Text: AnimEndedName }, ..]:
                    w.Reload(call.Args[0].At, AnimEnded);
                    break;
                case "env" when call.Args is [{ Number: GetSpEffect }, { Number: { } id }]:
                    int row = Nameable(id) ? idOf((int)id) : 0;
                    if (row is <= 0 or > BehaviourCode.MaxId)
                    {
                        why = $"SpEffect {id}, whose row {row} a script can't name";
                        return null;
                    }
                    w.Reload(call.Args[1].At, row);
                    break;
                case "env" when call.Args is [{ Number: GetRandomInt }, _, _]:
                    w.Rename(call.NameAt, OwnRandom);
                    break;
                case "env" when call.Args is [{ Number: { } question }, ..] && question != GetSpEffect && Questions.Contains((int)question):
                    break;
                default:
                    why = $"{call.Function ?? "a call"}({string.Join(", ", call.Args.Select(a => a.Text ?? a.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"))})";
                    return null;
            }
        return new BehaviourScript.Function { Name = ds3.Name, Head = ds3.Head, Instructions = ds3.Instructions, Code = w.Bytes(), Constants = w.Constants, Tail = ds3.Tail, Functions = ds3.Functions };
    }

    /// <summary>Puts the functions translated ones call into the script.</summary>
    public static void AddHelpers(BehaviourScript script, IEnumerable<BehaviourScript.Function> translated)
    {
        var used = translated.SelectMany(f => f.Constants).Select(c => c.Text).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var helpers = used.Where(u => u.StartsWith(OwnCommon(0)[..^1], StringComparison.Ordinal)).Order(StringComparer.Ordinal)
            .Select(name => Returning(name, 0, new BehaviourCode.Call(EventCommon, new BehaviourCode.Num(int.Parse(name.AsSpan(OwnCommon(0).Length - 1), System.Globalization.CultureInfo.InvariantCulture))))).ToList();
        if (used.Contains(OwnRandom)) // its first argument is the question's number
            helpers.Add(Returning(OwnRandom, 3, new BehaviourCode.Call("math.random", new BehaviourCode.Arg(1), new BehaviourCode.Arg(2))));
        BehaviourCode.Define(script, helpers);
    }

    // ---- Self-test ----

    /// <summary>A mimic's sleep as DS3 writes it, in a template whose pose ends at once.</summary>
    internal static void SelfTest(Action<string, bool> check)
    {
        static BehaviourCode.Call Env(params BehaviourCode.Expr[] a) => new("env", a);
        static BehaviourCode.Num N(double n) => new(n);
        var yes = new BehaviourCode.Glob("TRUE");
        BehaviourCode.Step Go(string to, params BehaviourCode.Test[] when) => new([.. when.Select(t => new[] { t })], [new BehaviourCode.Call("Fire", new BehaviourCode.Str(to))], BehaviourCode.End.Return);
        BehaviourScript Script(params BehaviourScript.Function[] functions)
        {
            var script = BehaviourScript.Read(EventChains.Synthetic());
            BehaviourCode.Define(Ending(script), functions);
            return script;
        }
        // The small script's main chunk with two registers and the return every compiled one ends in.
        static BehaviourScript Ending(BehaviourScript script)
        {
            BinaryPrimitives.WriteUInt32BigEndian(script.Main.Head.AsSpan(9), 2);
            BinaryPrimitives.WriteUInt32BigEndian(script.Main.Code.AsSpan(script.Main.Code.Length - 4), (uint)BehaviourCode.OpReturn << 25 | 1 << 17);
            return script;
        }
        const string pose = "Event30000_onUpdate";
        var template = Script(BehaviourCode.Build(pose, 0, [Go("W_Event20000", new BehaviourCode.Test(Env(N(1116), N(5838)), new BehaviourCode.Glob("FALSE"))),
            new([[new(new BehaviourCode.Call(EventCommon, N(30000)), yes)]], [], BehaviourCode.End.Return)]));
        var ds3 = Script(BehaviourCode.Build(pose, 0,
        [
            new([[new(new BehaviourCode.Call(EventCommon), yes)]], [], BehaviourCode.End.Return),
            Go("W_Event20010", new BehaviourCode.Test(Env(N(1116), N(11730)), yes)),
            Go("W_Event20011", new BehaviourCode.Test(Env(N(1003), N(1), N(100)), N(50), AtMost: true), new BehaviourCode.Test(Env(new BehaviourCode.Str(AnimEndedName), N(1)), yes)),
        ]), BehaviourCode.Build("Event1020003_onUpdate", 0, [Go("W_Idle")]));
        check("scripted states: what they ask for is read from DS3's script", AskedBy(ds3).SequenceEqual([11730]) && !AskedBy(template).Except([5838]).Any());

        var clone = BehaviourScript.Read(template.Write());
        var result = EventChains.Port(clone, ds3, _ => true, id => ScriptRules.OwnBase + id);
        var own = BehaviourScript.Read(clone.Write()).Named();
        var asked = own.TryGetValue(pose, out var f) ? Calls(f) : [];
        check($"scripted states: a pose runs DS3's choices, not the template's ({result.Summary()})", result.Taken.SequenceEqual([pose]) && result.NotTaken.Count == 0
            && EventChains.HandOvers(f!).SequenceEqual(["W_Event20010", "W_Event20011"]));
        check("scripted states: the shared function, the effect, the dice and the animation's end are asked for as Elden Ring's scripts do",
            string.Join(" ", asked.Select(c => c.Function + "(" + string.Join(",", c.Args.Select(a => a.Text ?? $"{a.Number}")) + ")"))
                == "DarkSign_EventCommon_30000() env(1116,16011730) Fire(W_Event20010) DarkSign_Random(1003,1,100) env(339,1) Fire(W_Event20011)");
        check("scripted states: the stand-ins are in the script and hand on what they are for",
            own.TryGetValue("DarkSign_EventCommon_30000", out var common) && Calls(common) is [{ Function: EventCommon, Args: [{ Number: 30000 }] }] && own.ContainsKey(OwnRandom));
        check("scripted states: a state only DS3 has is named", result.Extra.SequenceEqual(["Event1020003_onUpdate"]));

        // A question Elden Ring's program doesn't have, and a state the graph lacks.
        BehaviourScript Asking(params BehaviourCode.Expr[] question) => Script(BehaviourCode.Build(pose, 0, [Go("W_Event20010", new BehaviourCode.Test(Env(question), yes))]));
        var stays = EventChains.Port(BehaviourScript.Read(template.Write()), Asking(N(1002)), _ => true);
        var lacks = EventChains.Port(BehaviourScript.Read(template.Write()), Asking(N(256)), to => to != "W_Event20010");
        check($"scripted states: one that asks for something unknown keeps the template's, and the report says so ({stays.Summary()})",
            stays.Taken.Count == 0 && stays.NotTaken is [(pose, "env(1002)")] && stays.Summary().Contains("FAIL 1 states", StringComparison.Ordinal));
        check("scripted states: one whose next state isn't in the graph too", lacks.Taken.Count == 0 && lacks.NotTaken is [(pose, "W_Event20010 is not in the graph")]);
    }

    private static BehaviourScript.Function Returning(string name, int parameters, BehaviourCode.Expr value) =>
        BehaviourCode.Build(name, parameters, [new BehaviourCode.Step([], [], BehaviourCode.End.ReturnValue, value)]);
}
