using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's people talk. Up to 1.0.47x every ported person stood silent (TalkID 0): DS3's talk scripts were never
/// brought over. A talk script (script/talk/mAA_BB_CC_DD.talkesdbnd, one tNNNNNN.esd per person) is a state machine
/// of numbered commands and functions, and Elden Ring's engine kept DS3's numbering: of the 105 commands and 62
/// functions DS3's scripts for the ported maps use, all but a few exist in Elden Ring's scripts under the same
/// number with the same argument count (measured on both games' files, 2026-11-19). So each DS3 script is converted
/// rather than replaced:
/// <list type="bullet">
/// <item>Every command and function is checked against the ones Elden Ring's own talk scripts use
/// (<see cref="Vocabulary"/>, read from the game's files at port time, not a hand-written list). A command Elden
/// Ring doesn't have is left out; one with another argument count gets Elden Ring's (missing arguments take the
/// values Elden Ring's scripts pass most often); a function Elden Ring doesn't have reads as 0.</item>
/// <item>Event flags move exactly as the converted event scripts moved them (<see cref="EventPort.Move"/>), so a
/// talk script and the map's events still read each other's flags.</item>
/// <item>Dialogue lines: DS3's TalkParam rows and their text are added to Elden Ring's TalkParam and TalkMsg text
/// under <see cref="TextBase"/> + the DS3 number; menu and dialog text (DS3's event text) to Elden Ring's
/// EventTextForTalk the same way. There is no voice yet: the lines are subtitles only.</item>
/// <item>Shops: every lineup range a script opens is added to ShopLineupParam at <see cref="ShopBase"/> + the DS3
/// number, selling the ported weapon or the Elden Ring item of the same name (the drops' rule); items with
/// neither are left off the shelf.</item>
/// <item>Gifts (DS3 item lots) and effects cast on the player (DS3 SpEffects) are left out: the same numbers are
/// other things in Elden Ring.</item>
/// </list>
/// What a value means (flag, line, text, shop) is known where it is used, and followed back through the arguments
/// the script's state groups pass each other (<see cref="Kinds"/>). The converted script is t(<see cref="TalkIdBase"/>
/// + DS3's number) in the ported map's own talk binder, and the placed person names it. Unproven in game
/// (2026-11-19): that Elden Ring shows a line with no voice for a readable time.
/// </summary>
public sealed class TalkPort
{
    /// <summary>
    /// Elden Ring finds an NPC's spoken lines in the voice bank named after the first three digits of its talk script
    /// (t204101000 speaks from vc204: every voiceId of Elden Ring's TalkParam starts with its bank's number, measured
    /// on soundbanksinfo, 2026-11-19), the line being Play_v&lt;voiceId, nine digits&gt;. So each converted script gets
    /// a prefix of its own from 900 up (t9PP + DS3's six-digit number), and its lines a voice bank vc9PP. Elden Ring
    /// has a bank vc999, so 999 is never used; past 99 scripts the prefixes are shared (their banks hold both).
    /// </summary>
    public const int FirstPrefix = 900, PrefixCount = 99;

    /// <summary>Elden Ring's talk scripts are 9 digits from 1xxxxxxxx to 8xxxxxxxx; DS3's are 6 digits.</summary>
    public const int TalkIdBase = 900_000_000;
    /// <summary>TalkParam rows and talk text: Elden Ring's stay below a thousand million, DS3's below a hundred million.</summary>
    public const int TextBase = 1_000_000_000;
    /// <summary>ShopLineupParam rows: Elden Ring's end at 9,999,002.</summary>
    public const int ShopBase = 20_000_000;
    public const string ReportFile = "people-talk.tsv";

    public static string TalkPath(MapId id) => $"/script/talk/{id}.talkesdbnd.dcx";
    public static bool IsOurs(int talkId) => talkId >= TalkIdBase && talkId < TextBase;

    // ---- Expressions ----

    /// <summary>One node of a script expression (the bytecode is a stack machine; a node is what one stack slot holds).</summary>
    public abstract class Node;
    /// <summary>A whole number.</summary>
    public sealed class Lit(long value) : Node { public long Value = value; }
    /// <summary>Anything else that pushes one value and is kept byte for byte (a float, a string, a register read...).</summary>
    public sealed class Raw(byte[] bytes) : Node { public byte[] Bytes = bytes; }
    /// <summary>A function call: the function number, then its arguments.</summary>
    public sealed class Call(Node func, List<Node> args) : Node { public Node Func = func; public List<Node> Args = args; }
    /// <summary>An operator over the nodes before it, or a marker that follows a node and leaves the stack as it is.</summary>
    public sealed class Op(byte code, List<Node> kids) : Node { public byte Code = code; public List<Node> Kids = kids; }

    private const byte StateArg = 0xB8;

    /// <summary>Reads an expression into its nodes (bottom of the stack first). Throws on a byte it doesn't know.</summary>
    public static List<Node> Parse(byte[] b)
    {
        var stack = new List<Node>();
        Node Pop()
        {
            if (stack.Count == 0)
                throw new InvalidDataException("expression underflow");
            var n = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            return n;
        }
        int i = 0;
        while (i < b.Length)
        {
            byte o = b[i];
            if (o <= 0x7F)
            {
                stack.Add(new Lit(o - 64));
                i++;
            }
            else if (o == 0x82)
            {
                stack.Add(new Lit(BitConverter.ToInt32(b, i + 1)));
                i += 5;
            }
            else if (o is 0x80 or 0x81)
            {
                int len = o == 0x80 ? 5 : 9;
                stack.Add(new Raw(b[i..(i + len)]));
                i += len;
            }
            else if (o == 0xA5)
            {
                int j = i + 1;
                while (b[j] != 0 || b[j + 1] != 0)
                    j += 2;
                stack.Add(new Raw(b[i..(j + 2)]));
                i = j + 2;
            }
            else if (o is >= 0x84 and <= 0x8A)
            {
                int n = o - 0x84;
                var args = new Node[n];
                for (int k = n - 1; k >= 0; k--)
                    args[k] = Pop();
                stack.Add(new Call(Pop(), args.ToList()));
                i++;
            }
            else if (o is 0x8D or 0x9A or StateArg)
            {
                stack.Add(new Op(o, [Pop()])); // negate, not, state group argument
                i++;
            }
            else if (o is >= 0x8C and <= 0x99)
            {
                var r = Pop();
                var l = Pop();
                stack.Add(new Op(o, [l, r]));
                i++;
            }
            else if (o is 0xA1 or 0xA6 or 0xB7 or (>= 0xA7 and <= 0xAE))
            {
                // end, continuation, abort-if-false, store in a register: the value before them stays where it is
                stack.Add(stack.Count > 0 ? new Op(o, [Pop()]) : new Op(o, []));
                i++;
            }
            else if (o is (>= 0xAF and <= 0xB6) or 0xB9 or 0xBA or 0xBB)
            {
                stack.Add(new Raw([o])); // register read, call result, call ongoing
                i++;
            }
            else
                throw new InvalidDataException($"unknown expression byte 0x{o:X2}");
        }
        return stack;
    }

    public static byte[] Emit(IEnumerable<Node> nodes)
    {
        var o = new List<byte>();
        foreach (var n in nodes)
            Emit(n, o);
        return o.ToArray();
    }

    private static void Emit(Node n, List<byte> o)
    {
        switch (n)
        {
            case Lit l when l.Value is >= -64 and <= 63:
                o.Add((byte)(l.Value + 64));
                break;
            case Lit l:
                o.Add(0x82);
                o.AddRange(BitConverter.GetBytes((int)l.Value));
                break;
            case Raw r:
                o.AddRange(r.Bytes);
                break;
            case Call c:
                Emit(c.Func, o);
                foreach (var a in c.Args)
                    Emit(a, o);
                o.Add((byte)(0x84 + c.Args.Count));
                break;
            case Op p:
                foreach (var k in p.Kids)
                    Emit(k, o);
                o.Add(p.Code);
                break;
        }
    }

    /// <summary>The value node of an argument or condition, under its trailing markers (end, continuation...).</summary>
    private static Node Core(Node n)
    {
        while (n is Op { Kids.Count: 1 } p && p.Code is 0xA1 or 0xA6 or 0xB7 or (>= 0xA7 and <= 0xAE))
            n = ((Op)n).Kids[0];
        return n;
    }

    /// <summary>The state group argument number a node reads ("arg[2]"), or -1.</summary>
    private static int ArgIndex(Node n) => Core(n) is Op { Code: StateArg } p && p.Kids[0] is Lit l ? (int)l.Value : -1;

    private static IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        var kids = n switch { Call c => c.Args.Prepend(c.Func), Op p => p.Kids, _ => Enumerable.Empty<Node>() };
        foreach (var k in kids)
            foreach (var d in Walk(k))
                yield return d;
    }

    // ---- What Elden Ring's scripts use ----

    /// <summary>The commands and functions Elden Ring's own talk scripts call, with the argument counts they use.</summary>
    public sealed class Vocabulary
    {
        /// <summary>(bank, command) -> argument count -> the constant argument lists seen, by how often.</summary>
        private readonly Dictionary<(int, int), Dictionary<int, Dictionary<string, int>>> _commands = [];
        private readonly HashSet<long> _functions = [];
        public int Scripts { get; private set; }
        public int CommandCount => _commands.Count;
        public int FunctionCount => _functions.Count;

        public void Add(ESD esd)
        {
            Scripts++;
            foreach (var state in esd.StateGroups.Values.SelectMany(g => g.Values))
            {
                foreach (var c in Commands(state))
                {
                    if (!_commands.TryGetValue((c.CommandBank, c.CommandID), out var byCount))
                        _commands[(c.CommandBank, c.CommandID)] = byCount = [];
                    if (!byCount.TryGetValue(c.Arguments.Count, out var seen))
                        byCount[c.Arguments.Count] = seen = [];
                    var key = string.Join(' ', c.Arguments.Select(System.Convert.ToHexString));
                    seen[key] = seen.GetValueOrDefault(key) + 1;
                    foreach (var a in c.Arguments)
                        AddFunctions(a);
                }
                foreach (var cond in state.Conditions.SelectMany(Flatten))
                    AddFunctions(cond.Evaluator);
            }
        }

        private void AddFunctions(byte[] expression)
        {
            try
            {
                foreach (var call in Parse(expression).SelectMany(Walk).OfType<Call>())
                    if (call.Func is Lit f)
                        _functions.Add(f.Value);
            }
            catch (InvalidDataException)
            {
                // an Elden Ring expression this reader doesn't know adds nothing
            }
        }

        public bool HasFunction(long id) => _functions.Contains(id);
        public bool HasCommand(int bank, int id) => _commands.ContainsKey((bank, id));

        /// <summary>
        /// The argument count Elden Ring wants for a command given DS3's count: the same if Elden Ring uses it, else
        /// the nearest larger one, else the largest; with the constant arguments Elden Ring passes most often at that count.
        /// </summary>
        public (int Count, List<byte[]>? Usual) Shape(int bank, int id, int ds3Count)
        {
            var byCount = _commands[(bank, id)];
            if (byCount.ContainsKey(ds3Count))
                return (ds3Count, null);
            var larger = byCount.Keys.Where(k => k > ds3Count).ToList();
            int count = larger.Count > 0 ? larger.Min() : byCount.Keys.Max();
            var usual = byCount[count].Where(kv => kv.Key.Length > 0 || count == 0).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(System.Convert.FromHexString).ToList())
                .FirstOrDefault(l => l.Count == count && l.All(IsConstant));
            return (count, usual);
        }

        private static bool IsConstant(byte[] expression)
        {
            try
            {
                var nodes = Parse(expression);
                return nodes.Count == 1 && Core(nodes[0]) is Lit or Raw { Bytes.Length: > 1 };
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        public static Vocabulary Scan(GameArchives er)
        {
            var v = new Vocabulary();
            foreach (var path in er.Entries.Select(e => e.Path).Where(p => p?.StartsWith("/script/talk/") == true && p.EndsWith(".talkesdbnd.dcx")).OrderBy(p => p, StringComparer.Ordinal))
                foreach (var file in BND4.Read(er.Read(path!)).Files)
                    v.Add(ESD.Read(file.Bytes));
            return v;
        }
    }

    public static IEnumerable<ESD.CommandCall> Commands(ESD.State state) =>
        state.EntryCommands.Concat(state.ExitCommands).Concat(state.WhileCommands).Concat(state.Conditions.SelectMany(Flatten).SelectMany(c => c.PassCommands));

    private static IEnumerable<List<ESD.CommandCall>> CommandLists(ESD.State state) =>
        new[] { state.EntryCommands, state.ExitCommands, state.WhileCommands }.Concat(state.Conditions.SelectMany(Flatten).Select(c => c.PassCommands));

    public static IEnumerable<ESD.Condition> Flatten(ESD.Condition c) => c.Subconditions.SelectMany(Flatten).Prepend(c);

    // ---- What a value means ----

    public enum Kind { None, Flag, Line, Text, ShopStart, ShopEnd, Button, ItemLot, Gesture }

    private const int GroupBank = 6;

    /// <summary>Where DS3's talk commands take a flag, a dialogue line (TalkParam), menu text or a shop range.</summary>
    private static readonly Dictionary<(int Bank, int Id), Kind[]> CommandKinds = new()
    {
        [(1, 1)] = [Kind.Line],                           // say a line
        [(1, 11)] = [Kind.Flag],                          // set a flag
        [(1, 17)] = [Kind.None, Kind.Text],               // open a dialog
        [(1, 19)] = [Kind.None, Kind.Text],               // add a menu entry
        [(5, 19)] = [Kind.None, Kind.None, Kind.Text],    // add a menu entry if
        [(5, 11)] = [Kind.None, Kind.Flag],               // set a flag if
        [(1, 22)] = [Kind.ShopStart, Kind.ShopEnd],       // open a shop
        [(1, 111)] = [Kind.ShopStart, Kind.ShopEnd],      // open a shop (second kind)
        [(1, 104)] = [Kind.ItemLot],                      // give an item lot (a gift)
        [(1, 66)] = [Kind.Gesture],                       // teach a gesture (TeachGesture)
    };

    private static readonly Dictionary<long, Kind[]> FunctionKinds = new()
    {
        [15] = [Kind.Flag],   // flag state
        [101] = [Kind.Flag],  // flag value over several bits
        [56] = [Kind.Button], // inside an action button's area
    };

    /// <summary>
    /// DS3 commands left out although Elden Ring has the number: 1:62 casts a SpEffect on the player, and DS3's
    /// effect numbers are other effects in Elden Ring. 1:104 (give an item lot: Yoel's, Irina's, Andre's gifts) was
    /// left out the same way until DS3's lots had rows of their own (darksign_script_lots.tsv, PR #348); it now
    /// gives the ported lot (<see cref="Convert"/>'s moveLot) and is left out only when there is no lookup.
    /// </summary>
    private static readonly HashSet<(int, int)> LeftOut = [(1, 62)];

    /// <summary>
    /// DS3's "teach a gesture" (1:66, DS3's gesture number, from 0 up) and Elden Ring's (1:131, a
    /// <see cref="Gestures.Param"/> row), which also shows its own "gesture learned" message: DS3's scripts show theirs
    /// with 1:65, which Elden Ring lacks.
    /// </summary>
    private static readonly (int Bank, int Id) TeachGesture = (1, 66);

    private const int TeachGestureEr = 131;

    /// <summary>
    /// DS3 menus Elden Ring has no command for, opened through the nearest Elden Ring menu instead: (DS3 command) ->
    /// (the menu number DS3's script then waits on with f59, Elden Ring command, its menu number). 1:107 is DS3's
    /// "Draw out true strength" (Yoel of Londor's free level up, menu 17; t400150 group 0x7FFFFFE1 waits on f59(17))
    /// and becomes Elden Ring's level up 1:31 (menu 10, the one DS3's own Fire Keeper opens with 1:31 and waits on
    /// with f59(10) in t400120). Elden Ring's level up costs runes, which DS3's free one didn't.
    /// </summary>
    private static readonly Dictionary<(int Bank, int Id), (int Menu, int ErId, int ErMenu)> MenuStandIns = new()
    {
        [(1, 107)] = (17, 31, 10),
    };

    /// <summary>What each state group's arguments mean, followed back from where they end up being used.</summary>
    public sealed class Kinds
    {
        private readonly Dictionary<(long Group, int Arg), Kind> _kinds = [];
        public Kind Of(long group, int arg) => _kinds.GetValueOrDefault((group, arg));
        public int Count => _kinds.Count;

        public static Kinds Infer(Dictionary<long, List<(ESD.CommandCall? Command, List<Node> Nodes)>> expressions)
        {
            var kinds = new Kinds();
            bool changed = true;
            for (int pass = 0; changed && pass < 32; pass++)
            {
                changed = false;
                foreach (var (group, list) in expressions)
                    foreach (var (command, nodes) in list)
                    {
                        void Mark(Node n, Kind kind)
                        {
                            int arg = ArgIndex(n);
                            if (kind != Kind.None && arg >= 0 && kinds._kinds.TryAdd((group, arg), kind))
                                changed = true;
                        }
                        foreach (var call in nodes.SelectMany(Walk).OfType<Call>())
                            if (call.Func is Lit f && FunctionKinds.TryGetValue(f.Value, out var fk))
                                for (int i = 0; i < Math.Min(fk.Length, call.Args.Count); i++)
                                    Mark(call.Args[i], fk[i]);
                    }
                foreach (var (group, list) in expressions)
                {
                    // a command's arguments are its expressions in order
                    foreach (var byCommand in list.Where(e => e.Command is not null).GroupBy(e => e.Command!))
                    {
                        var c = byCommand.Key;
                        var args = byCommand.Select(e => e.Nodes).ToList();
                        for (int i = 0; i < args.Count; i++)
                        {
                            var kind = c.CommandBank == GroupBank ? kinds.Of(c.CommandID, i)
                                : CommandKinds.TryGetValue((c.CommandBank, c.CommandID), out var ck) && i < ck.Length ? ck[i] : Kind.None;
                            int arg = args[i].Count == 1 ? ArgIndex(args[i][0]) : -1;
                            if (kind != Kind.None && arg >= 0 && kinds._kinds.TryAdd((group, arg), kind))
                                changed = true;
                        }
                    }
                }
            }
            return kinds;
        }
    }

    // ---- One script ----

    public sealed class Stats
    {
        public int Flags, Lines, Texts, Shops, Buttons, CommandsLeftOut, CommandsReshaped, FunctionsZeroed, EngineFlags, PoseEffects, EffectsMoved,
            Gifts, GiftsLeftOut, MenusStoodIn, YoelCounts, YoelDrawsCounted, HollowingChecks, Gestures;
        public SortedDictionary<string, int> LeftOutCommands = new(StringComparer.Ordinal), ZeroedFunctions = new(StringComparer.Ordinal);
    }

    /// <summary>What a converted script needs written beside it.</summary>
    public sealed class Needs
    {
        public SortedSet<int> Lines = [], Texts = [];
        public SortedSet<(int Start, int End)> Shops = [];
    }

    /// <summary>
    /// Converts one DS3 talk script in place. <paramref name="moveFlag"/> moves a DS3 flag; <paramref name="hasButton"/>
    /// says whether Elden Ring has an action button row. Throws when an expression can't be read (the script is then
    /// left out and its person stays silent).
    /// </summary>
    /// <param name="engineDone">DS3 flags that only DS3's engine turns on (<see cref="EngineFlags"/>): read as on.</param>
    /// <param name="poseEffect">DS3 SpEffects that only DS3's people animations put on the speaker (<see cref="PoseEffects"/>):
    /// "does the speaker have it" reads as yes.</param>
    /// <param name="moveEffect">Any other SpEffect the speaker is asked about: its ported number (<see cref="Enemies.ChrEffects.SpEffectId"/>).</param>
    /// <param name="moveLot">A DS3 item lot's ported ItemLotParam_map row, or null (<see cref="Ds3Ids.ItemLot"/>). With
    /// no lookup at all, gifts are left out as before.</param>
    public static Stats Convert(ESD esd, Vocabulary er, Func<long, long> moveFlag, Func<int, bool> hasButton, Needs needs,
        Func<long, bool>? engineDone = null, Func<long, bool>? poseEffect = null, Func<long, long>? moveEffect = null,
        Func<long, long?>? moveLot = null)
    {
        var stats = new Stats();
        var drawOuts = StandInMenus(esd, er, stats);
        // Every expression of every group, parsed once: (the command it is an argument of, its nodes).
        var parsed = new Dictionary<long, List<(ESD.CommandCall? Command, List<Node> Nodes)>>();
        var conditions = new List<(ESD.Condition Condition, List<Node> Nodes)>();
        foreach (var (group, states) in esd.StateGroups)
        {
            var list = parsed[group] = [];
            foreach (var state in states.Values)
            {
                foreach (var c in Commands(state))
                    foreach (var a in c.Arguments)
                        list.Add((c, Parse(a)));
                foreach (var cond in state.Conditions.SelectMany(Flatten))
                {
                    var nodes = Parse(cond.Evaluator);
                    list.Add((null, nodes));
                    conditions.Add((cond, nodes));
                }
            }
        }
        var kinds = Kinds.Infer(parsed);

        void Rewrite(Node n, Kind kind)
        {
            // A gesture's number starts at 0 (Beckon). What teaches one is only kept where the numbers are known (below).
            if (kind == Kind.Gesture && Core(n) is Lit { Value: >= 0 } g && Maps.Gestures.Row(g.Value) is { } gesture)
            {
                g.Value = gesture;
                stats.Gestures++;
                return;
            }
            if (Core(n) is not Lit lit || lit.Value <= 0)
                return;
            int v = (int)Math.Min(lit.Value, int.MaxValue);
            switch (kind)
            {
                case Kind.Flag:
                    lit.Value = moveFlag(lit.Value);
                    stats.Flags++;
                    break;
                case Kind.Line when v < TextBase:
                    needs.Lines.Add(v);
                    lit.Value = TextBase + v;
                    stats.Lines++;
                    break;
                case Kind.Text when v < TextBase:
                    needs.Texts.Add(v);
                    lit.Value = TextBase + v;
                    stats.Texts++;
                    break;
                case Kind.ShopStart or Kind.ShopEnd when v < ShopBase:
                    lit.Value = ShopBase + v;
                    break;
                case Kind.Button when !hasButton(v):
                    lit.Value = 6000; // "Talk" in both games
                    stats.Buttons++;
                    break;
                case Kind.ItemLot when moveLot is not null:
                    if (moveLot(v) is { } lot)
                    {
                        lit.Value = lot;
                        stats.Gifts++;
                    }
                    else
                    {
                        lit.Value = 0; // no ported lot: the gift gives nothing rather than an Elden Ring lot of the same number
                        stats.GiftsLeftOut++;
                    }
                    break;
            }
        }

        bool EngineRead(Node n) => Core(n) is Call { Func: Lit { Value: 15 }, Args: [var a] } && Core(a) is Lit l && engineDone!(l.Value);

        Node Engine(Node n)
        {
            switch (n)
            {
                // A handshake flag compared with a number passes whichever way it is asked: the Fire Keeper's level-up
                // first waits for 74000137 and 74000138 to be off (t400120 group 0x7FFFFFF7 state 11, before it turns the
                // request 74000135 on) and then for both to be on. Read as a plain 1, the first wait never ended and
                // she just sat there (1.0.640-1.0.667, "a window did not appear").
                case Op { Code: 0x95 or 0x96, Kids: [var x, var y] } when engineDone is not null
                    && (EngineRead(x) && Core(y) is Lit || EngineRead(y) && Core(x) is Lit):
                    stats.EngineFlags++;
                    return new Lit(1);
                case Call { Func: Lit { Value: 15 }, Args: [var a] } when engineDone is not null && Core(a) is Lit l && engineDone(l.Value):
                    stats.EngineFlags++;
                    return new Lit(1);
                case Call { Func: Lit { Value: SelfSpEffect }, Args: [var a] } when poseEffect is not null && Core(a) is Lit l && poseEffect(l.Value):
                    stats.PoseEffects++;
                    return new Lit(1);
                case Call { Func: Lit { Value: SelfSpEffect }, Args: [var a] } c when moveEffect is not null && Core(a) is Lit { Value: > 0 } l:
                    {
                        long moved = moveEffect(l.Value);
                        if (moved > 0 && moved != l.Value)
                        {
                            l.Value = moved;
                            stats.EffectsMoved++;
                        }
                        return c;
                    }
                case Call c:
                    for (int i = 0; i < c.Args.Count; i++)
                        c.Args[i] = Engine(c.Args[i]);
                    return c;
                case Op p:
                    for (int i = 0; i < p.Kids.Count; i++)
                        p.Kids[i] = Engine(p.Kids[i]);
                    return p;
                default:
                    return n;
            }
        }

        void Functions(List<Node> nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
                nodes[i] = Engine(nodes[i]);
            foreach (var call in nodes.SelectMany(Walk).OfType<Call>())
                if (call.Func is Lit f && FunctionKinds.TryGetValue(f.Value, out var fk))
                    for (int i = 0; i < Math.Min(fk.Length, call.Args.Count); i++)
                        Rewrite(call.Args[i], fk[i]);
            // A function Elden Ring doesn't have reads as 0 (DS3's "is something in the way of talking" checks).
            for (int i = 0; i < nodes.Count; i++)
                nodes[i] = Zero(nodes[i]);
        }

        Node Zero(Node n)
        {
            switch (n)
            {
                case Call { Func: Lit { Value: PlayerStatus }, Args: [var s, var cmp, var v] } when Core(s) is Lit { Value: YoelStatus or HollowingStatus } st
                    && Core(cmp) is Lit { Value: >= 0 and <= 5 } c && er.HasFunction(FlagValue):
                    {
                        v = Zero(v);
                        if (st.Value == YoelStatus)
                        {
                            // remaining cmp v  <=>  drawn cmp' 5 - v
                            stats.YoelCounts++;
                            Node rest = Core(v) is Lit lv ? new Lit(EventPort.YoelLevels5 - lv.Value) : new Op(0x8E, [new Lit(EventPort.YoelLevels5), v]);
                            return new Op(CompareOp(EventPort.Mirror((int)c.Value)), [Drawn(), rest]);
                        }
                        stats.HollowingChecks++;
                        return new Op(CompareOp((int)c.Value), [new Op(0x8F, [Drawn(), new Op(0x8C, [Drawn(), new Lit(1)])]), v]);
                    }
                case Call { Func: Lit f } when !er.HasFunction(f.Value):
                    stats.FunctionsZeroed++;
                    var name = $"f{f.Value}";
                    stats.ZeroedFunctions[name] = stats.ZeroedFunctions.GetValueOrDefault(name) + 1;
                    return new Lit(0);
                case Call c:
                    for (int i = 0; i < c.Args.Count; i++)
                        c.Args[i] = Zero(c.Args[i]);
                    return c;
                case Op p:
                    for (int i = 0; i < p.Kids.Count; i++)
                        p.Kids[i] = Zero(p.Kids[i]);
                    return p;
                default:
                    return n;
            }
        }

        foreach (var (cond, nodes) in conditions)
        {
            Functions(nodes);
            cond.Evaluator = Emit(nodes);
        }
        foreach (var (group, states) in esd.StateGroups)
            foreach (var state in states.Values)
                foreach (var list in CommandLists(state))
                    for (int n = list.Count - 1; n >= 0; n--)
                    {
                        var c = list[n];
                        bool engine = c.CommandBank is not (GroupBank or 7), gesture = (c.CommandBank, c.CommandID) == TeachGesture && Maps.Gestures.Current is not null;
                        if (engine && !gesture && (TeachGesture == (c.CommandBank, c.CommandID) || LeftOut.Contains((c.CommandBank, c.CommandID)) || !er.HasCommand(c.CommandBank, c.CommandID)
                                       || (c.CommandBank, c.CommandID) == (1, 104) && moveLot is null))
                        {
                            list.RemoveAt(n);
                            stats.CommandsLeftOut++;
                            var name = $"c{c.CommandBank}_{c.CommandID}";
                            stats.LeftOutCommands[name] = stats.LeftOutCommands.GetValueOrDefault(name) + 1;
                            continue;
                        }
                        var args = c.Arguments.Select(Parse).ToList();
                        Kind KindOf(int i) => c.CommandBank == GroupBank ? kinds.Of(c.CommandID, i)
                            : CommandKinds.TryGetValue((c.CommandBank, c.CommandID), out var ck) && i < ck.Length ? ck[i] : Kind.None;
                        // A shop range, given here or handed on to the state group that opens it.
                        for (int i = 0; i + 1 < args.Count; i++)
                            if (KindOf(i) == Kind.ShopStart && KindOf(i + 1) == Kind.ShopEnd && args[i].Count == 1 && args[i + 1].Count == 1
                                && Core(args[i][0]) is Lit { Value: > 0 and < ShopBase } s && Core(args[i + 1][0]) is Lit { Value: > 0 and < ShopBase } e)
                            {
                                needs.Shops.Add(((int)s.Value, (int)e.Value));
                                stats.Shops++;
                            }
                        for (int i = 0; i < args.Count; i++)
                        {
                            if (args[i].Count == 1)
                                Rewrite(args[i][0], KindOf(i));
                            Functions(args[i]);
                        }
                        c.Arguments = args.Select(a => Emit(a)).ToList();
                        if (gesture)
                            c.CommandID = TeachGestureEr; // one number in both games
                        else if (engine)
                        {
                            var (count, usual) = er.Shape(c.CommandBank, c.CommandID, c.Arguments.Count);
                            if (count != c.Arguments.Count)
                            {
                                stats.CommandsReshaped++;
                                while (c.Arguments.Count > count)
                                    c.Arguments.RemoveAt(c.Arguments.Count - 1);
                                while (c.Arguments.Count < count)
                                    c.Arguments.Add(usual is not null ? usual[c.Arguments.Count] : Emit([new Op(0xA1, [new Lit(0)])]));
                            }
                        }
                    }
        // Each draw Yoel makes is counted (EventPort.YoelDrawnFlag): his menu stand-in turns the counting pulse on.
        if (drawOuts.Count > 0 && er.HasCommand(1, SetFlagCommand))
            foreach (var state in esd.StateGroups.Values.SelectMany(g => g.Values))
                foreach (var list in CommandLists(state))
                    for (int n = list.Count - 1; n >= 0; n--)
                        if (drawOuts.Contains(list[n]))
                        {
                            list.Insert(n + 1, new ESD.CommandCall(1, SetFlagCommand,
                                Emit([new Op(0xA1, [new Lit(EventPort.YoelDrawPulse)])]), Emit([new Op(0xA1, [new Lit(1)])])));
                            stats.YoelDrawsCounted++;
                        }
        return stats;
    }

    /// <summary>
    /// Opens DS3 menus Elden Ring lacks through the nearest one (<see cref="MenuStandIns"/>): the command becomes Elden
    /// Ring's, and the "is that menu open" checks (f59) of the same state ask for Elden Ring's menu number.
    /// </summary>
    private static HashSet<ESD.CommandCall> StandInMenus(ESD esd, Vocabulary er, Stats stats)
    {
        var drawOuts = new HashSet<ESD.CommandCall>(ReferenceEqualityComparer.Instance);
        foreach (var state in esd.StateGroups.Values.SelectMany(g => g.Values))
        {
            var menus = new Dictionary<long, long>();
            foreach (var list in CommandLists(state))
                foreach (var c in list)
                    if (MenuStandIns.TryGetValue((c.CommandBank, c.CommandID), out var to) && !er.HasCommand(c.CommandBank, c.CommandID)
                        && er.HasCommand(c.CommandBank, to.ErId))
                    {
                        if ((c.CommandBank, c.CommandID) == YoelDrawOut)
                            drawOuts.Add(c);
                        c.CommandID = to.ErId;
                        c.Arguments.Clear();
                        menus[to.Menu] = to.ErMenu;
                        stats.MenusStoodIn++;
                    }
            if (menus.Count == 0)
                continue;
            foreach (var cond in state.Conditions.SelectMany(Flatten))
            {
                var nodes = Parse(cond.Evaluator);
                bool changed = false;
                foreach (var call in nodes.SelectMany(Walk).OfType<Call>())
                    if (call.Func is Lit { Value: MenuOpen } && call.Args.Count > 0 && Core(call.Args[0]) is Lit m && menus.TryGetValue(m.Value, out var erMenu))
                    {
                        m.Value = erMenu;
                        changed = true;
                    }
                if (changed)
                    cond.Evaluator = Emit(nodes);
            }
        }
        return drawOuts;
    }

    /// <summary>DS3's "Draw out true strength" command (Yoel's levels), counted as it opens (<see cref="EventPort.YoelDrawnFlag"/>).</summary>
    private static readonly (int, int) YoelDrawOut = (1, 107);

    /// <summary>Talk command 1:11, set an event flag (flag, state), both games.</summary>
    private const int SetFlagCommand = 11;

    /// <summary>Talk function 45: compare a player status (status, comparison 0 == 1 != 2 &gt; 3 &lt; 4 &gt;= 5 &lt;=, value).</summary>
    private const long PlayerStatus = 45;

    /// <summary>
    /// DS3 player status 34: Yoel's levels left to draw out. Read in a ported script as 5 - the drawn count the mod
    /// keeps (<see cref="EventPort.YoelDrawnFlag"/>), through function 101 (a flag value over several bits).
    /// </summary>
    private const long YoelStatus = 34;

    /// <summary>
    /// DS3 player status 31: hollowing. Elden Ring has none; a ported script reads it as d x (d + 1) for d levels
    /// drawn from Yoel (0, 2, 6, 12, 20): DS3 hollows a player through the Dark Sigils his levels give, and
    /// t400150 offers each next level at hollowing 0, 2, 6 and 12 (passed in as arg[0]-arg[3]). Before this the
    /// check went to Elden Ring's own status 31, whatever that is, so "Draw out true strength" could never show.
    /// </summary>
    private const long HollowingStatus = 31;

    /// <summary>Talk function 101: the value of several flags read as one number (base flag, bit count), both games.</summary>
    private const long FlagValue = 101;

    private static Node Drawn() => new Call(new Lit(FlagValue), [new Lit(EventPort.YoelDrawnFlag), new Lit(EventPort.YoelDrawnBits)]);

    /// <summary>The script operator for a comparison type (0 == 1 != 2 &gt; 3 &lt; 4 &gt;= 5 &lt;=).</summary>
    private static byte CompareOp(int comparison) => comparison switch
    {
        0 => 0x95, 1 => 0x96, 2 => 0x94, 3 => 0x93, 4 => 0x92, _ => 0x91,
    };

    /// <summary>Talk function 59: is a menu of this number open (DS3 and Elden Ring both).</summary>
    private const long MenuOpen = 59;

    /// <summary>The DS3 item lots a talk script gives as gifts (1:104), literal or handed to the group that gives them.</summary>
    public static HashSet<int> GiftLots(ESD esd)
    {
        var parsed = new Dictionary<long, List<(ESD.CommandCall? Command, List<Node> Nodes)>>();
        foreach (var (group, states) in esd.StateGroups)
        {
            var list = parsed[group] = [];
            foreach (var state in states.Values)
            {
                foreach (var c in Commands(state))
                    foreach (var a in c.Arguments)
                        list.Add((c, Parse(a)));
                foreach (var cond in state.Conditions.SelectMany(Flatten))
                    list.Add((null, Parse(cond.Evaluator)));
            }
        }
        var kinds = Kinds.Infer(parsed);
        var lots = new HashSet<int>();
        foreach (var state in esd.StateGroups.Values.SelectMany(g => g.Values))
            foreach (var c in Commands(state))
                for (int i = 0; i < c.Arguments.Count; i++)
                {
                    var kind = c.CommandBank == GroupBank ? kinds.Of(c.CommandID, i)
                        : CommandKinds.TryGetValue((c.CommandBank, c.CommandID), out var ck) && i < ck.Length ? ck[i] : Kind.None;
                    if (kind != Kind.ItemLot)
                        continue;
                    var nodes = Parse(c.Arguments[i]);
                    if (nodes.Count == 1 && Core(nodes[0]) is Lit { Value: > 0 and < int.MaxValue } l)
                        lots.Add((int)l.Value);
                }
        return lots;
    }

    /// <summary>The gift lots of every talk script of these DS3 maps (so they get ported rows with the scripts' lots).</summary>
    public static HashSet<int> GiftLots(GameArchives ds3, IEnumerable<MapId> ds3Maps)
    {
        var lots = new HashSet<int>();
        foreach (var map in ds3Maps.Distinct())
        {
            if (!ds3.Contains(TalkPath(map)))
                continue;
            foreach (var file in BND4.Read(ds3.Read(TalkPath(map))).Files)
                try
                {
                    lots.UnionWith(GiftLots(ESD.Read(file.Bytes)));
                }
                catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException)
                {
                    // a script the reader can't follow gives nothing (Convert leaves it out too)
                }
        }
        return lots;
    }

    /// <summary>
    /// The flags DS3's engine sets for a map's talk scripts, which nothing ported sets: a talk script waits for them,
    /// no talk script of the map turns them on or off, the map's events never turn them on but do reset them, and the
    /// state group that waits for one turns on a flag within 3 of it (the request it answers). DS3's Fire Keeper is the
    /// case found (1.0.479, "can't level up at the firekeeper"): her level-up entry sets 74000135/136 and waits for
    /// 74000137 and 74000138. DS3's common events 20006005 and 20006006 turn those on (the flags are passed in, so
    /// no line names them) once the player's kneel and her gesture play, and off again when either pose breaks.
    /// Those poses are DS3 event animations, which the player and the bodies here don't have, so the answers never
    /// came or didn't last. A check of such a flag against a number passes whichever way it asks (on or off), so the
    /// menu opens once she is asked. Firelink has two more of the same handshake (74000391/392 and
    /// 74000432/433, read off m40's talk binder 2026-11-20).
    /// </summary>
    public static HashSet<long> EngineFlags(IEnumerable<ESD> scripts, IEnumerable<EMEVD> events)
    {
        var read = new HashSet<long>();
        var on = new HashSet<long>();
        var off = new HashSet<long>();
        static long? Lit1(byte[] e)
        {
            try { return Core(Parse(e).LastOrDefault() ?? new Lit(0)) is Lit l ? l.Value : null; }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException) { return null; }
        }
        // Candidates per state group: flags it waits for next to a flag it turns on (the request they answer).
        var waited = new HashSet<long>();
        var talkOff = new HashSet<long>();
        foreach (var esd in scripts)
            foreach (var group in esd.StateGroups.Values)
            {
                var groupRead = new HashSet<long>();
                var groupOn = new HashSet<long>();
                foreach (var state in group.Values)
                {
                    foreach (var cond in state.Conditions.SelectMany(Flatten))
                        try
                        {
                            foreach (var call in Parse(cond.Evaluator).SelectMany(Walk).OfType<Call>())
                                if (call.Func is Lit { Value: 15 } && call.Args.Count == 1 && Core(call.Args[0]) is Lit f)
                                    groupRead.Add(f.Value);
                        }
                        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException) { _ = ex; }
                    foreach (var c in Commands(state))
                    {
                        int flagAt = (c.CommandBank, c.CommandID) switch { (1, 11) => 0, (5, 11) => 1, _ => -1 };
                        if (flagAt < 0 || c.Arguments.Count < flagAt + 2 || Lit1(c.Arguments[flagAt]) is not long flag)
                            continue;
                        // A value that isn't a plain number (an argument, an expression) may be on.
                        bool isOff = Lit1(c.Arguments[flagAt + 1]) == 0;
                        (isOff ? talkOff : on).Add(flag);
                        if (!isOff)
                            groupOn.Add(flag);
                    }
                }
                waited.UnionWith(groupRead.Where(f => groupOn.Any(r => r != f && Math.Abs(r - f) <= 3)));
                read.UnionWith(groupRead);
            }
        foreach (var e in events.SelectMany(s => s.Events).SelectMany(e => e.Instructions))
        {
            var a = e.ArgData;
            if (e.Bank == 2003 && e.ID == 66 && a.Length >= 9)         // Set Event Flag (type, flag, state)
                (a[8] == 0 ? off : on).Add(BitConverter.ToUInt32(a, 4));
            else if (e.Bank == 2003 && e.ID == 22 && a.Length >= 9)    // Batch Set Event Flags (start, end, state)
            {
                uint from = BitConverter.ToUInt32(a, 0), to = BitConverter.ToUInt32(a, 4);
                if (to >= from && to - from < 1000)
                    for (uint f = from; f <= to; f++)
                        (a[8] == 0 ? off : on).Add(f);
            }
            else if (e.Bank == 2003 && e.ID is 69 or 41 && a.Length >= 8)   // flag changes by other means: may be on
                on.Add(BitConverter.ToUInt32(a, a.Length >= 12 ? 4 : 0));
        }
        read.IntersectWith(off);
        read.ExceptWith(on);
        read.IntersectWith(waited);
        // A flag a talk script turns off itself is one it takes as a one-time signal: left as it is.
        read.ExceptWith(talkOff);
        read.RemoveWhere(f => f <= 0);
        return read;
    }

    /// <summary>
    /// Talk function 60: does the speaker have this SpEffect (Elden Ring's scripts ask it of 9625-9627 the same way).
    /// </summary>
    public const int SelfSpEffect = 60;

    /// <summary>
    /// The SpEffects DS3's people event animations put on whoever plays them (TAE events 66/67 in DS3's c0000 binder,
    /// animations 90000-99999). DS3's
    /// talk scripts wait for them before a menu goes on: the Fire Keeper's level-up asks only once she has 150 or 152
    /// (t400120 group 0x7FFFFFE6, "f60(150) or f60(152)", then 74000136), and 14 more of Firelink's, Undead
    /// Settlement's and the Ringed City's scripts greet or answer only with 150 or 151 (the standing/sitting talk
    /// poses a90250-a91170 cast them for their whole length; 159 likewise). The ported people stand on Elden Ring's
    /// bodies and animations, which never cast them, so those menus waited forever and the person just stood there
    /// (1.0.640, "Fire Keeper doesn't let me level up"). Read off DS3's own animations, 2026-11-25: 35, 150, 151,
    /// 152, 153, 155, 158, 159, 100200; talk scripts ask about 150, 151, 152 and 159.
    /// </summary>
    public static HashSet<long> PoseEffects(BND4 peopleAnimations)
    {
        var found = new HashSet<long>();
        foreach (var f in peopleAnimations.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
        {
            TAE tae;
            try { tae = TAE.Read(f.Bytes); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _ = ex; continue; }
            // Only DS3's event animations (a?_09xxxx: the poses people talk in, play when spoken to, sit or kneel in).
            foreach (var e in tae.Animations.Where(a => a.ID % 1_000_000 is >= 90_000 and < 100_000).SelectMany(a => a.Events).Where(e => e.Type is 66 or 67))
            {
                var p = e.GetParameterBytes(false);
                if (p.Length >= 4 && BitConverter.ToInt32(p, 0) is > 0 and var id)
                    found.Add(id);
            }
        }
        return found;
    }

    /// <summary>
    /// The dialogue rows a talk script's lines stand for. A script names only the first row of a speech; the game
    /// goes on through the rows numbered after it (12000000, 12000001 ... 12000011 is one speech of Greirat's) for as
    /// long as they exist. Both games do this: of the rows their talk scripts name, DS3's 417 and Elden Ring's 552 are
    /// all first rows, and 2,012 of DS3's 3,114 rows (7,135 of Elden Ring's 10,309) follow on from the one before
    /// (counted on both games' params and talk binders, 2026-11-25). Up to 1.0.64x only the named rows were ported,
    /// so every person said the first line of each speech and stopped. <paramref name="exists"/> says whether DS3
    /// has a row.
    /// </summary>
    public static SortedDictionary<int, int> Chains(IEnumerable<int> named, Func<int, bool> exists, int longest = 99)
    {
        // row -> the named row whose speech it belongs to
        var rows = new SortedDictionary<int, int>();
        var heads = named.ToHashSet();
        foreach (var head in heads.Order())
        {
            rows[head] = head;
            // A row a script names itself starts a speech of its own.
            for (int next = head + 1, n = 0; n < longest && exists(next) && !heads.Contains(next); next++, n++)
                rows[next] = head;
        }
        return rows;
    }

    // ---- The plan and the files ----

    /// <summary>DS3 map -> the talk scripts its binder holds that can be read.</summary>
    private readonly Dictionary<MapId, HashSet<int>> _readable = [];
    /// <summary>DS3 map -> the talk scripts placed people name.</summary>
    private readonly Dictionary<MapId, SortedSet<int>> _used = [];
    /// <summary>DS3 talk script -> its prefix (<see cref="FirstPrefix"/>), in the order people are placed.</summary>
    private readonly Dictionary<int, int> _prefix = [];

    /// <summary>The Elden Ring script number for a DS3 script: t + prefix (900-998) + DS3's six digits.</summary>
    public int IdFor(int ds3Talk)
    {
        if (!_prefix.TryGetValue(ds3Talk, out var prefix))
            _prefix[ds3Talk] = prefix = FirstPrefix + _prefix.Count % PrefixCount;
        return prefix * 1_000_000 + ds3Talk % 1_000_000;
    }
    public List<string> Notes { get; } = [];
    public int UsedCount => _used.Values.Sum(u => u.Count);

    /// <summary>A plan in which these scripts of one map can be converted, for the self-tests.</summary>
    internal static TalkPort Readable(MapId ds3Map, params int[] scripts) => new() { _readable = { [ds3Map] = [.. scripts] } };

    /// <summary>Reads which DS3 talk scripts of the given maps can be converted (before the people are placed).</summary>
    public static TalkPort Plan(GameArchives ds3, IEnumerable<MapId> ds3Maps)
    {
        var plan = new TalkPort();
        foreach (var map in ds3Maps.Distinct())
        {
            if (!ds3.Contains(TalkPath(map)))
            {
                plan.Notes.Add($"{map}: DS3 has no talk binder");
                continue;
            }
            var ok = plan._readable[map] = [];
            int unreadable = 0;
            foreach (var file in BND4.Read(ds3.Read(TalkPath(map))).Files)
            {
                if (ScriptId(file.Name) is not int id)
                    continue;
                try
                {
                    var esd = ESD.Read(file.Bytes);
                    foreach (var state in esd.StateGroups.Values.SelectMany(g => g.Values))
                    {
                        foreach (var a in Commands(state).SelectMany(c => c.Arguments))
                            Parse(a);
                        foreach (var cond in state.Conditions.SelectMany(Flatten))
                            Parse(cond.Evaluator);
                    }
                    ok.Add(id);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    unreadable++;
                    plan.Notes.Add($"{map} t{id}: not readable ({ex.Message}); its person stays silent");
                }
            }
            plan.Notes.Add($"{map}: {ok.Count} DS3 talk scripts readable{(unreadable > 0 ? $", {unreadable} not" : "")}");
        }
        return plan;
    }

    /// <summary>"...\t400170.esd" -> 400170.</summary>
    public static int? ScriptId(string name)
    {
        var leaf = Path.GetFileNameWithoutExtension(ItemText.Leaf(name));
        return leaf.Length > 1 && leaf[0] is 't' or 'T' && int.TryParse(leaf.AsSpan(1), out var id) ? id : null;
    }

    /// <summary>The TalkID a placed person gets for DS3's, or 0 when DS3's script can't be converted.</summary>
    public int For(MapId ds3Map, int ds3Talk)
    {
        if (ds3Talk <= 0 || !_readable.TryGetValue(ds3Map, out var ok) || !ok.Contains(ds3Talk))
            return 0;
        (_used.TryGetValue(ds3Map, out var used) ? used : _used[ds3Map] = []).Add(ds3Talk);
        return IdFor(ds3Talk);
    }

    /// <summary>
    /// Converts and writes every used script, its lines, text and shops; returns the report lines.
    /// <paramref name="items"/> maps a DS3 shop row's (equipType, item) to the Elden Ring item, or null.
    /// </summary>
    public string Write(PorterContext ctx, GameArchives ds3, GameArchives er, IReadOnlyList<MapSlots.Slot> slots, ParamStore regulation,
        ParamStore? ds3Params, Func<long, long> moveFlag, Func<int, int, int?> items)
    {
        var lines = new List<string>();
        var vocabulary = Vocabulary.Scan(er);
        lines.Add($"people talk: Elden Ring's {vocabulary.Scripts} talk scripts use {vocabulary.CommandCount} commands and {vocabulary.FunctionCount} functions");
        var buttons = regulation.Get("ActionButtonParam")?.Rows.Select(r => r.ID).ToHashSet() ?? [];
        var needs = new Needs();
        // Which voice bank (talk script prefix) speaks each line: the first script that says it.
        var lineBank = new Dictionary<int, int>();
        var report = new StringBuilder("DS3 map\tDS3 talk script\tElden Ring map\tElden Ring talk script\tstate groups\tflags moved\tlines\tmenu texts\tshops\tcommands left out\tcommands reshaped\tfunctions read as 0\n");
        int written = 0, failed = 0, poseReads = 0, effectsMoved = 0, gifts = 0, giftsLeftOut = 0, menusStoodIn = 0, yoelCounts = 0, yoelDraws = 0, hollowing = 0, gestures = 0;
        HashSet<long> poses = [];
        try
        {
            poses = PoseEffects(BND4.Read(ds3.Read(PeopleAnimations)));
            lines.Add($"people talk: {poses.Count} SpEffects DS3's people animations cast (talk poses), read as on when a script asks the speaker: {string.Join(" ", poses.Order().Take(16))}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            lines.Add($"people talk: DS3's people animations not read ({ex.GetType().Name}: {ex.Message}); menus that wait for a talk pose may hang");
        }
        var leftOut = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var zeroed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var templatePath = er.Entries.Select(e => e.Path).Where(p => p?.StartsWith("/script/talk/") == true && p.EndsWith(".talkesdbnd.dcx"))
            .OrderBy(p => p, StringComparer.Ordinal).FirstOrDefault() ?? throw new InvalidDataException("Elden Ring has no talk binders");
        foreach (var slot in slots)
        {
            if (!_used.TryGetValue(slot.Ds3, out var used) || used.Count == 0)
                continue;
            var allScripts = BND4.Read(ds3.Read(TalkPath(slot.Ds3))).Files;
            var source = allScripts.Where(f => ScriptId(f.Name) is int id && used.Contains(id)).ToList();
            HashSet<long> engine = [];
            try
            {
                var events = new[] { MapEvents.ScriptPath(slot.Ds3), "/event/common.emevd.dcx" }.Where(ds3.Contains).Select(p => EMEVD.Read(ds3.Read(p)));
                engine = EngineFlags(allScripts.Select(f => { try { return ESD.Read(f.Bytes); } catch (Exception ex) when (ex is not OutOfMemoryException) { _ = ex; return null; } })
                    .OfType<ESD>(), events);
                if (engine.Count > 0)
                    lines.Add($"  people talk: {slot.Ds3}: {engine.Count} flags only DS3's characters set, read as on ({string.Join(" ", engine.Order().Take(12))})");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                lines.Add($"  people talk: {slot.Ds3}: engine flags not worked out ({ex.Message}); menus that wait on a character may hang");
            }
            var modPath = ctx.ModPath(MapPorter.ModParts(TalkPath(slot.Er)));
            var (vanilla, compression) = er.ReadWithCompression(er.Contains(TalkPath(slot.Er)) ? TalkPath(slot.Er) : templatePath!);
            var bnd = BND4.Read(File.Exists(modPath) ? DCX.Decompress(File.ReadAllBytes(modPath)) : vanilla);
            var flags = bnd.Files.FirstOrDefault()?.Flags ?? Binder.FileFlags.Flag1;
            // Another map's binder is only the container: its own scripts don't belong to this map.
            if (!File.Exists(modPath) && !er.Contains(TalkPath(slot.Er)))
                bnd.Files.Clear();
            bnd.Files.RemoveAll(f => ScriptId(f.Name) is int id && IsOurs(id));
            foreach (var file in source.OrderBy(f => ScriptId(f.Name)))
            {
                int ds3Id = ScriptId(file.Name)!.Value, id = IdFor(ds3Id);
                try
                {
                    var esd = ESD.Read(file.Bytes);
                    var before = needs.Lines.ToHashSet();
                    var stats = Convert(esd, vocabulary, moveFlag, buttons.Contains, needs, engine.Contains, poses.Contains,
                        e => Enemies.ChrEffects.SpEffectId((int)Math.Clamp(e, 0, int.MaxValue)),
                        Ds3Ids.Current is { } ids ? lot => ids.ItemLot(lot) : null);
                    gifts += stats.Gifts;
                    giftsLeftOut += stats.GiftsLeftOut;
                    menusStoodIn += stats.MenusStoodIn;
                    yoelCounts += stats.YoelCounts;
                    yoelDraws += stats.YoelDrawsCounted;
                    hollowing += stats.HollowingChecks;
                    gestures += stats.Gestures;
                    poseReads += stats.PoseEffects;
                    effectsMoved += stats.EffectsMoved;
                    foreach (var line in needs.Lines.Where(l => !before.Contains(l)))
                        lineBank.TryAdd(line, id / 1_000_000);
                    esd.Name = $"t{id}";
                    bnd.Files.Add(new BinderFile(flags, 0, $@"N:\GR\data\INTERROOT_win64\script\talk\{slot.Er}\t{id}.esd", esd.Write()));
                    written++;
                    foreach (var (k, v) in stats.LeftOutCommands)
                        leftOut[k] = leftOut.GetValueOrDefault(k) + v;
                    foreach (var (k, v) in stats.ZeroedFunctions)
                        zeroed[k] = zeroed.GetValueOrDefault(k) + v;
                    report.AppendLine(string.Join('\t', slot.Ds3, $"t{ds3Id}", slot.Er, $"t{id}", esd.StateGroups.Count, stats.Flags, stats.Lines, stats.Texts,
                        stats.Shops, stats.CommandsLeftOut, stats.CommandsReshaped, stats.FunctionsZeroed));
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    failed++;
                    lines.Add($"  people talk: {slot.Ds3} t{ds3Id}: not converted ({ex.GetType().Name}: {ex.Message}); its person has nothing to say");
                }
            }
            bnd.Files = bnd.Files.OrderBy(f => ScriptId(f.Name) ?? int.MaxValue).ToList();
            for (int i = 0; i < bnd.Files.Count; i++)
                bnd.Files[i].ID = i;
            Directory.CreateDirectory(Path.GetDirectoryName(modPath)!);
            File.WriteAllBytes(modPath, DcxPack.Compress(bnd.Write(), compression));
        }
        lines.Insert(1, $"people talk: {written} DS3 talk scripts converted for {_used.Count(u => u.Value.Count > 0)} maps{(failed > 0 ? $", {failed} failed" : "")}"
                        + (leftOut.Count > 0 ? $"; commands left out: {string.Join(", ", leftOut.Select(kv => $"{kv.Key} x{kv.Value}"))}" : "")
                        + (zeroed.Count > 0 ? $"; functions Elden Ring lacks read as 0: {string.Join(", ", zeroed.Select(kv => $"{kv.Key} x{kv.Value}"))}" : "")
                        + $"; {poseReads} talk-pose checks read as on, {effectsMoved} speaker SpEffect checks moved to the ported effects ({Enemies.ChrEffects.SpEffectBase}+)"
                        + $"; {gifts} gifts give their ported item lot ({giftsLeftOut} with no ported lot give nothing); {menusStoodIn} DS3 menus Elden Ring lacks open its nearest (Yoel's free level up: Elden Ring's level up)"
                        + $"; Yoel's count: {yoelCounts} reads, {yoelDraws} draws counted, {hollowing} hollowing reads; {gestures} gestures taught");
        lines.AddRange(WriteLines(ctx, ds3, er, regulation, ds3Params, needs, lineBank));
        lines.Add(WriteShops(regulation, ds3Params, needs, items, moveFlag));
        regulation.Save(ctx.ModPath("regulation.bin"));
        Directory.CreateDirectory(ctx.WorkPath("reports"));
        File.WriteAllText(ctx.WorkPath("reports", ReportFile), report.ToString());
        return string.Join(Environment.NewLine, lines);
    }

    // ---- Lines and text ----

    /// <summary>DS3's people animations (<see cref="PoseEffects"/>).</summary>
    public const string PeopleAnimations = "/chr/c0000.anibnd.dcx";

    private const string Ds3Menu = "/msg/engus/menu_dlc2.msgbnd.dcx", Ds3MenuBase = "/msg/engus/menu.msgbnd.dcx";

    /// <summary>DS3's text by number: the files whose name has one of <paramref name="first"/> win, then any other file.</summary>
    public static Dictionary<int, string> LoadDs3Text(GameArchives ds3, params string[] first) => LoadDs3Text(ds3, null, first);

    /// <summary>
    /// <see cref="LoadDs3Text(GameArchives, string[])"/>, also collecting in <paramref name="wordless"/> the numbers
    /// the <paramref name="first"/> files give a blank text (DS3 writes one space) and no file gives words.
    /// </summary>
    public static Dictionary<int, string> LoadDs3Text(GameArchives ds3, ISet<int>? wordless, params string[] first)
    {
        var all = new Dictionary<int, string>();
        foreach (var pass in new[] { true, false })
            foreach (var path in new[] { Ds3Menu, Ds3MenuBase }.Where(ds3.Contains))
                foreach (var f in BND4.Read(ds3.Read(path)).Files.Where(f => f.Name.EndsWith(".fmg", StringComparison.OrdinalIgnoreCase)
                                                                             && first.Any(n => ItemText.Leaf(f.Name).Contains(n, StringComparison.OrdinalIgnoreCase)) == pass))
                    foreach (var e in FMG.Read(f.Bytes).Entries)
                        if (!string.IsNullOrWhiteSpace(e.Text))
                            all.TryAdd(e.ID, e.Text);
                        else if (pass && e.Text is not null)
                            wordless?.Add(e.ID);
        wordless?.ExceptWith(all.Keys);
        return all;
    }

    /// <summary>
    /// The words of a DS3 line, or null when the line is left out. A line DS3 gives a blank text is a voice with no
    /// subtitle: a cry, a grunt, a laugh, a death rattle (Judicator Argo's summoning cry 78000600 and his hurt and
    /// death sounds 78000400-78000500, the first row of two of his speeches). Up to 1.0.739 every such line was left
    /// out as "without DS3 text" (314 of them), and a talk script that names one named a row that wasn't there: no
    /// sound, and the rest of that speech lost with it. It keeps DS3's blank subtitle and gets its voice like any
    /// other line.
    /// </summary>
    public static string? WordsOf(int message, IReadOnlyDictionary<int, string> text, IReadOnlySet<int> wordless) =>
        message <= 0 ? null : text.TryGetValue(message, out var words) ? words : wordless.Contains(message) ? Wordless : null;

    /// <summary>The subtitle of a line that is only a voice: DS3's own blank text.</summary>
    public const string Wordless = " ";

    /// <summary>How long a line with no DS3 voice stays: its reading time, or a moment for a line with no words.</summary>
    public static float SilenceFor(string words) => string.IsNullOrWhiteSpace(words) ? WordlessSilence : ReadingTime(words);

    /// <summary>A voice-only line DS3 has no voice file for holds its speech up no longer than this (seconds).</summary>
    public const float WordlessSilence = 0.5f;

    private static IEnumerable<string> WriteLines(PorterContext ctx, GameArchives ds3, GameArchives er, ParamStore regulation, ParamStore? ds3Params, Needs needs,
        IReadOnlyDictionary<int, int> lineBank)
    {
        var voiceLog = new List<string>();
        var modMenuPath = ctx.ModPath(MapPorter.ModParts(ActionButtons.ModMenu));
        var (vanillaMenu, compression) = er.ReadWithCompression(ActionButtons.ModMenu);
        var menu = BND4.Read(File.Exists(modMenuPath) ? DCX.Decompress(File.ReadAllBytes(modMenuPath)) : vanillaMenu);
        BinderFile Fmg(string stem) =>
            menu.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).StartsWith(stem, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"{ItemText.Leaf(ActionButtons.ModMenu)} has no {stem} file");
        var talkFile = Fmg("TalkMsg");
        var eventFile = Fmg("EventTextForTalk");
        var talkMsg = FMG.Read(talkFile.Bytes);
        var eventText = FMG.Read(eventFile.Bytes);
        // From TextBase up to the cutscenes' subtitles (CutsceneSubtitles.RowBase), which the cutscene port wrote earlier.
        talkMsg.Entries.RemoveAll(e => e.ID >= TextBase && !CutsceneSubtitles.IsOurs(e.ID));
        eventText.Entries.RemoveAll(e => e.ID >= TextBase && !CutsceneSubtitles.IsOurs(e.ID));

        // DS3 names its text files in Japanese: 会話 = conversation, イベントテキスト = event text.
        var wordless = new HashSet<int>();
        var ds3Talk = LoadDs3Text(ds3, wordless, "会話", "Conversation", "TalkMsg");
        var ds3Event = LoadDs3Text(ds3, "イベントテキスト", "EventText");
        int texts = 0, noText = 0;
        foreach (var id in needs.Texts)
            if (ds3Event.TryGetValue(id, out var words))
            {
                eventText.Entries.Add(new FMG.Entry(TextBase + id, words));
                texts++;
            }
            else
                noText++;

        var talkParam = regulation.Get("TalkParam") ?? throw new InvalidDataException("Elden Ring has no TalkParam");
        var ds3TalkParam = ds3Params?.Get("TalkParam");
        talkParam.Rows.RemoveAll(r => r.ID >= TextBase && !CutsceneSubtitles.IsOurs(r.ID));
        // The row to copy: one of Elden Ring's with a line and, if there is one, no voice.
        var template = talkParam.Rows.Where(r => PeopleArmour.Cell(r, "msgId") > 0).OrderBy(r => PeopleArmour.Cell(r, "voiceId") > 0 ? 1 : 0).ThenBy(r => r.ID).FirstOrDefault()
                       ?? throw new InvalidDataException("Elden Ring's TalkParam has no row with a line");
        int rows = 0, noRow = 0, noWords = 0, voiceOnly = 0;
        // Each bank's lines: (row, voiceId, DS3 line number, reading time).
        var banks = new SortedDictionary<int, List<(PARAM.Row Row, int Voice, int Ds3Line, float Seconds)>>();
        // The rows each named line goes on through (Chains); without DS3's params, its text numbers stand for them.
        var speech = Chains(needs.Lines, ds3TalkParam is not null ? r => ds3TalkParam[r] is not null : r => ds3Talk.ContainsKey(r) || wordless.Contains(r));
        int following = speech.Count - needs.Lines.Count;
        foreach (var (id, head) in speech)
        {
            // DS3's row names the text; without DS3's params the line's number is the text's (as DS3's rows have it).
            int message = id;
            if (ds3TalkParam is not null)
            {
                if (ds3TalkParam[id] is not { } source)
                {
                    noRow++;
                    continue;
                }
                message = PeopleArmour.Cell(source, "msgId");
                if (message <= 0)
                    message = PeopleArmour.Cell(source, "PcGenderFemale1");
            }
            if (WordsOf(message, ds3Talk, wordless) is not { } words)
            {
                noWords++;
                continue;
            }
            if (ReferenceEquals(words, Wordless))
                voiceOnly++;
            var row = new PARAM.Row(TextBase + id, "", talkParam.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
            PeopleArmour.SetCell(row, "msgId", TextBase + id);
            PeopleArmour.SetCell(row, "msgId_female", TextBase + id);
            PeopleArmour.SetCell(row, "voiceId", -1);
            PeopleArmour.SetCell(row, "voiceId_female", -1);
            // Elden Ring's one voiceless row is a disabled one; ours are live, and stay up long enough to read.
            PeopleArmour.SetCell(row, "disableParam_NT", 0);
            PeopleArmour.SetCell(row, "isForceDisp", 1);
            if (row.Cells.FirstOrDefault(c => c.Def.InternalName == "timeout") is { } timeout)
                timeout.Value = SilenceFor(words);
            talkParam.Rows.Add(row);
            talkMsg.Entries.Add(new FMG.Entry(TextBase + id, words));
            rows++;
            if (lineBank.TryGetValue(head, out var prefix))
            {
                var list = banks.TryGetValue(prefix, out var l) ? l : banks[prefix] = [];
                list.Add((row, prefix * 1_000_000 + list.Count + 1, id, SilenceFor(words)));
            }
        }
        voiceLog.AddRange(WriteVoices(ctx, ds3, er, banks));
        talkParam.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        talkFile.Bytes = talkMsg.Write();
        eventFile.Bytes = eventText.Write();
        Directory.CreateDirectory(Path.GetDirectoryName(modMenuPath)!);
        File.WriteAllBytes(modMenuPath, DcxPack.Compress(menu.Write(), compression));
        yield return $"people talk: {rows} dialogue lines (TalkParam {TextBase}+; {needs.Lines.Count} named by scripts, {following} following on in their speeches){(noRow > 0 ? $", {noRow} without a DS3 row" : "")}"
               + $"{(voiceOnly > 0 ? $", {voiceOnly} of them a voice with no subtitle (cries, grunts: DS3's blank text)" : "")}{(noWords > 0 ? $", {noWords} without DS3 text" : "")}{(ds3TalkParam is null ? " (DS3's TalkParam unreadable: line numbers used as text numbers)" : "")}; "
               + $"{texts} menu and dialog texts{(noText > 0 ? $", {noText} without DS3 text" : "")}";
        foreach (var v in voiceLog)
            yield return v;
    }

    /// <summary>
    /// Builds each talk script prefix's voice bank (vc9PP, <see cref="FirstPrefix"/>) and points the lines' rows at it.
    /// A line DS3 has no voice for, or whose voice doesn't decode, gets silence of its reading time: Elden Ring ends a
    /// line when its voice ends, and at once when there is none (1.0.501). A bank that can't be built leaves its lines
    /// voiceless (subtitles for their timeout, as before).
    /// </summary>
    private static List<string> WriteVoices(PorterContext ctx, GameArchives ds3, GameArchives er,
        SortedDictionary<int, List<(PARAM.Row Row, int Voice, int Ds3Line, float Seconds)>> banks)
    {
        var log = new List<string>();
        // Banks of an earlier run with more prefixes are taken away first.
        for (int p = FirstPrefix; p < FirstPrefix + PrefixCount; p++)
            foreach (var path in CutsceneSound.VoiceBankPaths(ctx, $"vc{p}"))
                if (!banks.ContainsKey(p) && File.Exists(path))
                    File.Delete(path);
        if (banks.Count == 0)
            return log;
        var notes = new List<string>();
        CutsceneSound? sound = null;
        try { sound = CutsceneSound.Create(ctx, ds3, er, notes); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"{ex.GetType().Name}: {ex.Message}"); }
        if (sound is null)
            return [$"people talk: no voice banks ({string.Join("; ", notes)}); lines are subtitles only"];
        int spokenBanks = 0, voiced = 0;
        var built = new List<string>();
        foreach (var (prefix, lines) in banks)
        {
            try
            {
                var voiceLines = lines.Select(l => new CutsceneSound.VoiceLine(l.Voice, sound.Voice(l.Ds3Line) is int v ? $"v{v:D9}" : null, l.Seconds)).ToList();
                var (summary, done) = sound.BuildVoiceBank($"vc{prefix}", voiceLines);
                foreach (var l in lines.Where(l => done.Contains(l.Voice)))
                {
                    PeopleArmour.SetCell(l.Row, "voiceId", l.Voice);
                    PeopleArmour.SetCell(l.Row, "voiceId_female", l.Voice);
                    // A line with a voice ends when the voice does, as every one of Elden Ring's own 10,309 rows says
                    // (timeout -1). Up to 1.0.863 these rows kept the reading time of their text (3-14 s), shorter than
                    // the voice on most lines (25 of Judicator Argo's 27: 5.0 s for a 9.4 s line), and the line was cut
                    // off there (Devin's Halflight fight). The reading time stays only on rows left without a voice.
                    if (l.Row.Cells.FirstOrDefault(c => c.Def.InternalName == "timeout") is { } timeout)
                        timeout.Value = -1f;
                    voiced++;
                }
                spokenBanks++;
                built.Add(summary);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                built.Add($"vc{prefix} FAILED ({ex.GetType().Name}: {ex.Message}): its lines are subtitles only");
            }
        }
        string index;
        try { index = sound.WriteIndex(er); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { index = $"index FAILED ({ex.Message})"; }
        log.Add($"people talk: voices: {voiced} lines in {spokenBanks} voice banks (sd\\vc9PP.bnk, Play_v<voiceId>; a line DS3 has no voice for is silence of its reading time); {index}");
        log.Add("  people talk: voice banks " + sound.VoiceTemplateNote);
        log.AddRange(sound.VoiceTemplateTrace.Take(8).Select(t => "  people talk: voice template not used: " + t));
        log.AddRange(built.Select(b => "  people talk: voice bank " + b));
        return log;
    }

    /// <summary>Seconds a voiceless line stays up (TalkParam timeout): about 15 characters a second, 3 to 14 seconds.</summary>
    public static float ReadingTime(string words) => Math.Clamp(1.5f + words.Length / 15f, 3f, 14f);

    // ---- Shops ----

    private static string WriteShops(ParamStore regulation, ParamStore? ds3Params, Needs needs, Func<int, int, int?> items, Func<long, long>? moveFlag = null)
    {
        if (needs.Shops.Count == 0)
            return "people talk: no shops opened by the converted scripts";
        var shop = regulation.Get("ShopLineupParam") ?? throw new InvalidDataException("Elden Ring has no ShopLineupParam");
        shop.Rows.RemoveAll(r => r.ID >= ShopBase);
        if (ds3Params?.Get("ShopLineupParam") is not { } ds3Shop)
            return $"people talk: {needs.Shops.Count} shops opened but DS3's ShopLineupParam is unreadable: their shelves are empty";
        // The row to copy: a plain goods row sold for runes.
        var template = shop.Rows.Where(r => PeopleArmour.Cell(r, "equipType") == 3 && PeopleArmour.Cell(r, "costType") <= 0 && PeopleArmour.Cell(r, "mtrlId") <= 0)
                           .OrderBy(r => r.ID).FirstOrDefault() ?? shop.Rows.OrderBy(r => r.ID).First();
        int sold = 0, noItem = 0, limited = 0, listPrice = 0;
        var done = new HashSet<int>();
        foreach (var (start, end) in needs.Shops)
            foreach (var source in ds3Shop.Rows.Where(r => r.ID >= start && r.ID <= end))
            {
                if (!done.Add(source.ID))
                    continue;
                int type = PeopleArmour.Cell(source, "equipType"), item = PeopleArmour.Cell(source, "equipId");
                if (type is < 0 or > 3 || items(type, item) is not int erItem)
                {
                    noItem++;
                    continue;
                }
                var row = new PARAM.Row(ShopBase + source.ID, source.Name ?? "", shop.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                    row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
                PeopleArmour.SetCell(row, "equipId", erItem);
                PeopleArmour.SetCell(row, "equipType", type);
                PeopleArmour.SetCell(row, "value", ShopPrice(ds3Params, source, ref listPrice));
                PeopleArmour.SetCell(row, "mtrlId", -1);
                // DS3's stock: a ware sold a set number of times counts its sales in a flag (DS3 EventFlag), moved with
                // the scripts' flags (ShopFlag). Up to 1.0.57x every ware sold without limit (one-of-a-kind rings,
                // weapons and keys bought again and again). What a shop offers when (ashes handed over) is the talk
                // script's choice of lineup range, which the converted script keeps.
                int stockFlag = ShopFlag(PeopleArmour.Cell(source, "EventFlag"), moveFlag);
                int quantity = PeopleArmour.Cell(source, "sellQuantity");
                // Only one-of-a-kind wares: one flag says "sold". A count above one is kept in more than that flag in
                // a way not checked yet, so those stay unlimited as before.
                bool once = stockFlag > 0 && quantity == 1;
                PeopleArmour.SetCell(row, "sellQuantity", once ? 1 : -1);
                PeopleArmour.SetCell(row, "eventFlag_forStock", once ? stockFlag : 0);
                PeopleArmour.SetCell(row, "eventFlag_forRelease", 0);
                shop.Rows.Add(row);
                sold++;
                if (once)
                    limited++;
            }
        shop.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"people talk: {needs.Shops.Count} shops, {sold} wares on the shelves ({limited} sold once, as in DS3; {listPrice} at the item's list price) (ShopLineupParam {ShopBase}+: ported weapons and Elden Ring items of the same name), "
               + $"{noItem} DS3 wares with no Elden Ring item yet left off";
    }

    /// <summary>
    /// DS3's price of a shop row. A value of -1 (most DS3 wares, every one of the Stone-humped Hag's) means "the item's
    /// list price", which DS3 keeps in the item's own row: EquipParamWeapon shopPrice, EquipParamProtector Unk9,
    /// EquipParamAccessory Costvalue, EquipParamGoods shopId (names as the paramdefs spell them; checked against DS3's
    /// shops: Ember 2000, Titanite Shard 800, Chain Helm 500). Elden Ring never uses -1 and has no such rule, so the
    /// price is written out. Up to 1.0.9xx the -1 was copied as is.
    /// </summary>
    internal static int ShopPrice(ParamStore? ds3Params, PARAM.Row source, ref int listPrice)
    {
        int value = PeopleArmour.Cell(source, "value");
        if (value >= 0)
            return value;
        var (param, field) = PeopleArmour.Cell(source, "equipType") switch
        {
            0 => ("EquipParamWeapon", "shopPrice"),
            1 => ("EquipParamProtector", "Unk9"),
            2 => ("EquipParamAccessory", "Costvalue"),
            3 => ("EquipParamGoods", "shopId"),
            _ => ("", ""),
        };
        int id = PeopleArmour.Cell(source, "equipId");
        if (ds3Params?.Get(param)?.Rows.FirstOrDefault(r => r.ID == id) is not { } item || PeopleArmour.Cell(item, field) is not (var price and >= 0))
            return value; // no list price found: left as DS3 wrote it
        listPrice++;
        return price;
    }

    /// <summary>A DS3 shop flag as Elden Ring's (0: none). Without a flag mover (offline checks) there is none.</summary>
    internal static int ShopFlag(int ds3Flag, Func<long, long>? moveFlag) =>
        ds3Flag > 0 && moveFlag?.Invoke(ds3Flag) is var er and > 0 and < int.MaxValue ? (int)er : 0;

    /// <summary>Takes the talk scripts off every placed person (the scripts couldn't be written).</summary>
    public static int Revert(PorterContext ctx, IEnumerable<MapSlots.Slot> slots)
    {
        int reverted = 0;
        foreach (var slot in slots)
        {
            var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(slot.Er)));
            if (!File.Exists(path))
                continue;
            var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
            int here = 0;
            foreach (var e in msb.Parts.Enemies.Where(e => IsOurs(e.TalkID)))
            {
                e.TalkID = 0;
                here++;
            }
            if (here > 0)
                File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
            reverted += here;
        }
        return reverted;
    }
}
