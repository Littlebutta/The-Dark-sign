using System.Buffers.Binary;
using static DarkSign.Porter.Enemies.BehaviourCode;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Offline checks of <see cref="BehaviourCode"/> and <see cref="ScriptRules"/>: the written script is run by a small machine for the
/// instructions it uses, with stand-ins for the game and for the shared script's functions.
/// </summary>
internal static class ScriptRulesSelfTest
{
    private delegate object? Host(object?[] args);
    private sealed record Closure(BehaviourScript.Function Code);

    /// <summary>Runs the instructions <see cref="BehaviourCode"/> writes; anything else is an error.</summary>
    private sealed class Machine
    {
        public readonly Dictionary<string, object?> Globals = new(StringComparer.Ordinal);
        private int _calls;

        public object? Call(string function, params object?[] args)
        {
            _calls = 0;
            return Invoke(Globals.GetValueOrDefault(function), args);
        }

        public object? Invoke(object? f, object?[] args)
        {
            if (++_calls > 10_000)
                throw new InvalidOperationException("endless calls");
            return f switch { Closure c => Run(c.Code, args), Host h => h(args), _ => throw new InvalidOperationException($"call of {f ?? "nil"}") };
        }

        public object? Run(BehaviourScript.Function f, object?[] args)
        {
            uint Word(byte[] b, int i) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i));
            var r = new object?[Word(f.Head, 9)];
            args.AsSpan(0, Math.Min(args.Length, (int)Word(f.Head, 4))).CopyTo(r);
            object? K(int i) => f.Constants[i] switch
            {
                { Type: 3 } c => (double)BinaryPrimitives.ReadSingleBigEndian(c.Raw), { Type: 4 } c => c.Text, { Type: 0 } => null, _ => throw new InvalidOperationException("constant"),
            };
            for (int pc = 0; ;)
            {
                uint w = Word(f.Code, pc++ * 4);
                int op = (int)(w >> 25), a = (int)(w & 0xFF), b = (int)(w >> 17 & 0xFF), c = (int)(w >> 8 & 0x1FF), bx = (int)(w >> 8 & 0x1FFFF);
                switch (op)
                {
                    case OpGetGlobalMem:
                        uint cache = Word(f.Code, pc++ * 4);
                        if (cache >> 25 != OpData || K((int)(cache >> 8 & 0x1FFFF)) is not null)
                            throw new InvalidOperationException("no cache behind a global");
                        r[a] = Globals.GetValueOrDefault((string)K(bx)!);
                        break;
                    case OpLoadK: r[a] = K(bx); break;
                    case OpSetGlobal: Globals[(string)K(bx)!] = r[a]; break;
                    case OpMove: r[a] = r[b]; break;
                    case OpClosure: r[a] = new Closure(f.Functions[bx]); break;
                    case OpGetField: r[a] = ((Dictionary<string, object?>)r[b]!)[(string)K(c)!]; pc += 2; break;
                    case OpCall or OpCallNoArgs:
                        if (op == OpCallNoArgs != (b == 1))
                            throw new InvalidOperationException("the wrong call");
                        var result = Invoke(r[a], r[(a + 1)..(a + b)]);
                        if (c == 2)
                            r[a] = result;
                        break;
                    case OpEq or OpLe:
                        var right = c >= 0x100 ? K(c & 0xFF) : r[c];
                        bool holds = op == OpEq ? Equals(r[b], right) : (double)r[b]! <= (double)right!;
                        if (holds != (a == 1))
                            pc++;
                        break;
                    case OpJmp: pc += bx - 0xFFFF; break;
                    case OpReturn: return b == 2 ? r[a] : null;
                    default: throw new InvalidOperationException($"instruction {op}");
                }
            }
        }
    }

    /// <summary>A character of the game's: what its env answers, what it was told to do.</summary>
    private sealed class Body
    {
        public readonly Machine Script = new();
        public readonly HashSet<int> Effects = [];
        public readonly Dictionary<int, double> Env = [];
        public readonly List<string> Did = [];
        /// <summary>The moves it has, for the functions that look.</summary>
        public readonly HashSet<int> Moves = [];

        /// <summary>The game's shared functions as stand-ins that only say they were asked, with what.</summary>
        public void LoadShared()
        {
            var g = Script.Globals;
            Host Say(Action<object?[]> what) => args => { what(args); return null; };
            g["TRUE"] = 1.0;
            g["FALSE"] = 0.0;
            g["ANIME_ID_SPECIAL_DAMAGE_RANDOM"] = 8600.0;
            g["env"] = (Host)(a => (int)(double)a[0]! is 1116 ? Effects.Contains((int)(double)a[1]! - ScriptRules.OwnBase) ? 1.0 : 0.0 : Env.GetValueOrDefault((int)(double)a[0]!));
            g["act"] = Say(a => Did.Add("act " + string.Join(" ", a)));
            g["Fire"] = Say(a => Did.Add((string)a[0]!));
            g["Replanning"] = Say(_ => Did.Add("replan"));
            g["ExecAttack"] = Say(a => Did.Add($"attack {a[0]}"));
            g["SetVariable"] = Say(a => Did.Add($"{a[0]}={a[1]}"));
            g["GetRandomIndex"] = (Host)(_ => 2.0);
            g["GetDeathType"] = (Host)(_ => 0.0);
            g["IsSpDamageAllowed"] = (Host)(_ => 1.0);
            g["IsExistAnime"] = (Host)(a => Moves.Contains((int)(double)a[0]!) ? 1.0 : 0.0);
            // The side it was hit from (222: 3 = behind, the move after the front one), or the front, or none.
            double Side(int first) => Env.GetValueOrDefault(222) == 3 && Moves.Contains(first + 1) ? 3 : Moves.Contains(first) ? 2 : -1;
            g["GetDirOfPlayableDamage"] = (Host)(a => Side((int)(double)a[0]!));
            g["ExecDamageDefault"] = (Host)(a =>
            {
                int first = 7990 + 10 * (int)(double)a[0]!;
                var side = Side(first);
                if (side >= 0)
                    Did.Add($"flinch {first}{(side == 3 ? " from behind" : "")}");
                return side >= 0 ? 1.0 : 0.0;
            });
            g["math"] = new Dictionary<string, object?> { ["random"] = (Host)(_ => 1.0) };
            foreach (var f in ScriptRules.Rules.Concat(ScriptRules.Reactions).Concat(ScriptRules.Always).Select(r => r.Function).Distinct())
                g[f] = (Host)(a => { if (f != "IsDead") Did.Add($"shared {f}({string.Join(",", a)})"); return f == "IsDead" ? Env.GetValueOrDefault(1000) <= 0 ? 1.0 : 0.0 : 7.0; });
        }

        public string Ask(string function, object?[] args, int[] effects, params (int Env, double Value)[] now)
        {
            Effects.Clear();
            Effects.UnionWith(effects);
            Env.Clear();
            foreach (var (k, v) in now.Prepend((1000, 500.0)))
                Env[k] = v;
            Did.Clear();
            var back = Script.Call(function, args);
            return string.Join(", ", Did.Append(back is null ? "nothing" : $"= {back}"));
        }
    }

    // A script whose main chunk only returns, as a character's own does at its end.
    private static byte[] Own(params BehaviourScript.Function[] functions)
    {
        var main = BehaviourCode.Build("(main chunk)", 0, []);
        main.Functions.AddRange(functions);
        var header = new byte[18];
        new byte[] { 0x1B, (byte)'L', (byte)'u', (byte)'a', 0x51, 0x0E, 0, 4, 8, 4, 4, 0, 3, 0 }.CopyTo(header, 0);
        return new BehaviourScript { Header = header, Main = main, Footer = [0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0] }.Write();
    }

    public static void Run(Action<string, bool> check)
    {
        var (bytes, note) = ScriptRules.Apply(Own(), null, ScriptRules.Rules);
        var script = BehaviourScript.Read(bytes!);
        check($"script rules: a script with every rule in it is written and read back byte for byte ({script.Main.Functions.Count} functions)",
            script.Write().AsSpan().SequenceEqual(bytes) && !note.Contains("FAIL", StringComparison.Ordinal) && script.Main.Functions.Count == ScriptRules.Rules.Select(r => r.Function).Distinct().Count());

        var body = new Body();
        body.LoadShared();
        body.Script.Run(script.Main, []);
        const string Hit = "replan, act 141 3, ";
        (int, double)[] large = [(256, 1), (236, 3), (1120, 3), (222, 2)];
        object?[] two = [0.0, 1.0];
        void Expect(string what, string want, string function, object?[] args, int[] effects, params (int, double)[] now)
        {
            var got = body.Ask(function, args, effects, now);
            check($"script rules: {what}{(got == want ? "" : $" ({got}, want {want})")}", got == want);
        }
        Expect("a character without a mark is left to the shared script, its arguments and answer passed through", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [], large);
        Expect("a hit breaks the Ringed City's black knight apart", Hit + "W_Event20000, = 1", "ExecDamage", two, [5741], large);
        Expect("... not when it is parried", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [5741], [.. large, (202, 1012)]);
        Expect("... and not before anything hit it", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [5741], (202, 99999));
        Expect("a Storm Ruler blast to Yhorm's head puts DS3's 6071 on him and goes on", "act 2002 16006071, shared ExecDamage(0,1), = 7", "ExecDamage", two, [6070, 11420], [.. large[..2], (1120, 6)]);
        Expect("... to his leg it doesn't", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [6070, 11420], large);
        Expect("Vordt's flinch is taken off: the shared rule is asked with damage level none", "shared ExecNoSyncAddDamage(0,1), = 7", "ExecNoSyncAddDamage", [3.0, 1.0], [5710], large);
        Expect("... his head recoils from a light hit", "replan, act 141 3, IndexDamageRandom=2, W_DamageSpecial, = 1", "ExecSpDamage", [], [5710], (256, 1), (236, 2), (1120, 1));
        Expect("... not from a large one", "shared ExecSpDamage(), = 7", "ExecSpDamage", [], [5710], (256, 1), (236, 3), (1120, 1));
        Expect("a Corvian Knight counters a hit", Hit + "W_Event20003, = 1", "ExecSpDamage", [], [5722], large);
        Expect("... not one that bounced off", "shared ExecSpDamage(), = 7", "ExecSpDamage", [], [5722], [.. large, (202, 1009)]);
        Expect("a Hollow Cleric's guard breaks towards the side it was hit from", "replan, act 141 14, W_Event20003, = 1", "ExecGuardBlock", [1001.0, 0.0], [16291], (222, 1));
        Expect("... from behind", "replan, act 141 14, W_Event20001, = 1", "ExecGuardBlock", [1001.0, 0.0], [16291], (222, 3));
        Expect("... and holds against a blow that doesn't break it", "shared ExecGuardBlock(3,0), = 7", "ExecGuardBlock", [3.0, 0.0], [16291], (222, 1));
        Expect("a crystal lizard turns to the blow and dies the shared death", "act 159 0, shared ExecDeath(), = 7", "ExecDeath", [], [5902], (1000, 0));
        Expect("a Corvian villager has a death of its own", "W_Event20002, = 1", "ExecDeath", [], [5723], (1000, 0));
        Expect("... and none while it lives", "shared ExecDeath(), = 7", "ExecDeath", [], [5723]);
        Expect("... and none when it is put into its death pose", "shared ExecDeath(), = 7", "ExecDeath", [], [5723], (1000, 0), (202, 8));
        Expect("a grown locust preacher is dead at 1 health, once its script allows", "= 1", "IsDead", [], [16258], (1000, 1));
        Expect("... not before", "= 0", "IsDead", [], [16258, 5027], (1000, 1));
        Expect("the Greatwood lands into its own move", "replan, W_Event20000, = 1", "ExecLand", [0.0], [5840], (201, 1));
        Expect("... not while it falls", "shared ExecLand(0), = 7", "ExecLand", [0.0], [5840], (201, 0));
        Expect("Friede doesn't die of a critical hit while she can rise again", "nothing", "ThrowDef_onUpdate", [], [13132], (276, 1), (1000, 1));
        Expect("... and does in her last stage", "shared ThrowDef_onUpdate(), nothing", "ThrowDef_onUpdate", [], [], (276, 1), (1000, 0));

        // The game loads a character's script again: over the shared functions' own script, or without it.
        body.Script.Run(script.Main, []);
        Expect("the script run twice asks the shared function once", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [], large);
        body.LoadShared();
        body.Script.Run(script.Main, []);
        Expect("the script run again after the shared one has its rules in front again", Hit + "W_Event20000, = 1", "ExecDamage", two, [5741], large);

        // DS3's reactions to a hit, for every character: which move, from the moves it has.
        var (reacting, reactingNote) = ScriptRules.Apply(Own(), null, [.. ScriptRules.For(new HashSet<int> { 5710 }), .. ScriptRules.Reactions]);
        var hollow = new Body();
        hollow.LoadShared();
        // The shared functions that find nothing to play.
        foreach (var f in (string[])["ExecDamageExLarge", "ExecSpDamage", "ExecWeakDamage"])
            hollow.Script.Globals[f] = (Host)(_ => 0.0);
        hollow.Script.Run(BehaviourScript.Read(reacting!).Main, []);
        void Reacts(string what, string want, string function, object?[] args, int[] moves, int[] effects, params (int, double)[] now)
        {
            hollow.Moves.Clear();
            hollow.Moves.UnionWith(moves);
            var got = hollow.Ask(function, args, effects, now);
            check($"hit reactions: {what}{(got == want ? "" : $" ({got}, want {want})")}", got == want);
        }
        int[] all = [8000, 8001, 8010, 8011, 8020, 8021, 8100, 8101, 8700, 8701], few = [8020, 8021];
        Reacts("a light hit is DS3's small flinch", "flinch 8000, = 1", "ExecNewDamageDefault", [1.0], all, []);
        Reacts("... from behind", "flinch 8000 from behind, = 1", "ExecNewDamageDefault", [1.0], all, [], (222, 3));
        Reacts("... nothing for a character DS3 gives only the large one", "= 0", "ExecNewDamageDefault", [1.0], few, []);
        Reacts("... the large one for a large hit", "flinch 8020, = 1", "ExecNewDamageDefault", [3.0], few, []);
        Reacts("the lightest hit makes no one flinch", "= 0", "ExecNewDamageDefault", [2.0], all, [], (236, 8));
        Reacts("Vordt's own rule comes first", "= 0", "ExecNewDamageDefault", [3.0], all, [5710]);
        Reacts("a jump attack is no more than its hit", "= 0", "ExecJumpDamage", [4.0, 0.0, 1.0], all, [], (1116, 1));
        Reacts("a small blow throws a body that has only the large fall", "act 141 5, act 159 0, replan, W_DamageLargeBlow, = 1", "ExecDamageExLarge", [7.0], [8101], []);
        Reacts("a large blow, one that has only the small", "act 141 4, act 159 0, replan, W_DamageSmallBlow, = 1", "ExecDamageExLarge", [4.0], [8100], []);
        Reacts("a broken stance staggers from the side of the hit", "IndexDamageDirection=3, act 141 3, replan, W_SABreak, = 1", "ExecSaBreakDamage", [1.0, 1.0], all, [], (329, 1), (222, 3));
        Reacts("... without a move for it, the largest flinch there is", "flinch 8020, = 1", "ExecSaBreakDamage", [1.0, 1.0], few, [], (329, 1));
        Reacts("... or a smaller one", "flinch 8000, = 1", "ExecSaBreakDamage", [1.0, 1.0], [8000], [], (329, 1));
        Reacts("... or nothing", "= 0", "ExecSaBreakDamage", [1.0, 1.0], [], [], (329, 1));
        Reacts("... Vordt keeps his", "= 0", "ExecSaBreakDamage", [1.0, 1.0], all, [5710], (329, 1));
        Reacts("a stance that holds is left to the shared script", "shared ExecSaBreakDamage(1,1), = 7", "ExecSaBreakDamage", [1.0, 1.0], all, []);
        Reacts("... and so is a fall the character has", "= 0", "ExecDamageExLarge", [7.0], all, []);
        check($"hit reactions: the report counts them ({reactingNote})", reactingNote.Contains($", {ScriptRules.Reactions.Count} of them its reactions to a hit", StringComparison.Ordinal));
        check("hit reactions: none without every shared function they need",
            !ScriptRules.CanReact(Own(BehaviourCode.Build("ExecNewDamageDefault", 1, []))) && !ScriptRules.CanReact([1, 2, 3]) && ScriptRules.CanReact(null)
            && ScriptRules.CanReact(Own([.. new[] { ("ExecNewDamageDefault", 1), ("ExecJumpDamage", 3), ("ExecDamageExLarge", 1), ("ExecSaBreakDamage", 2),
                ("ExecDamageDefault", 1), ("GetDirOfPlayableDamage", 2), ("IsExistAnime", 1) }.Select(f => BehaviourCode.Build(f.Item1, f.Item2, []))])));

        // What every character does DS3's way, whatever moves it has.
        var (always, alwaysNote) = ScriptRules.Apply(Own(), null, ScriptRules.Always);
        var waiting = new Body();
        waiting.LoadShared();
        waiting.Script.Run(BehaviourScript.Read(always!).Main, []);
        void Waits(string what, string want, string function, object?[] args, int[] effects, params (int, double)[] now)
        {
            var got = waiting.Ask(function, args, effects, now);
            check($"every character: {what}{(got == want ? "" : $" ({got}, want {want})")}", got == want);
        }
        const int Seen = ScriptRules.SeenMark - ScriptRules.OwnBase;
        Waits("a praying hollow that notices someone, or wants to move, stays on its knees", "= 0", "ExecTransToBattleFromIdleUnique", [700.0], [], (1008, 6), (106, 3000));
        Waits("... and gets up when put to sleep, as Elden Ring's do", "shared ExecTransToBattleFromIdleUnique(700), = 7", "ExecTransToBattleFromIdleUnique", [700.0], [], (362, 1));
        const string Passive = "shared ExecPassiveTransition(1,0,0,0), = 7";
        Waits("one that sees its target from afar is marked for the map's scripts", $"act 2002 {ScriptRules.SeenMark}, {Passive}", "ExecPassiveTransition", [1.0, 0.0, 0.0, 0.0], [], (1008, 2));
        Waits("... once while the mark lasts", Passive, "ExecPassiveTransition", [1.0, 0.0, 0.0, 0.0], [Seen], (1008, 2));
        Waits("... not one that fights already", Passive, "ExecPassiveTransition", [1.0, 0.0, 0.0, 0.0], [], (1008, 6));
        Waits("a guard attack is made from any stance", "attack 3104, = 1", "ExecAIAttack", [3104.0, 0.0], []);
        Waits("... every other attack is the shared script's", "shared ExecAIAttack(3000,0), = 7", "ExecAIAttack", [3000.0, 0.0], []);
        Waits("a landing from 30 m doesn't kill what has health left", "= 0", "IsDead", [], [], (201, 1), (224, 3000));
        Waits("... what has none is dead", "= 1", "IsDead", [], [], (201, 1), (224, 3000), (1000, 0));
        Waits("one that is killed in the air falls on", "= 0", "ExecLand", [0.0], [], (201, 0), (224, 3000), (1000, 0), (256, 1));
        Waits("... and dies after 60 m, alive or not", "W_DeathStartDefault, = 1", "ExecLand", [0.0], [], (201, 0), (224, 6100));
        Waits("... not before", "= 0", "ExecLand", [0.0], [], (201, 0), (224, 5900));
        Waits("... unless an effect forbids it", "= 0", "ExecLand", [0.0], [], (201, 0), (224, 6100), (305, 1));
        Waits("... one that fell off a ladder dead is the shared script's", "shared ExecLand(4), = 7", "ExecLand", [4.0], [], (201, 0), (224, 6100));
        Waits("... and so is a landing, and a place where falling kills", "shared ExecLand(0), = 7", "ExecLand", [0.0], [], (201, 1), (224, 3000));
        Waits("... where falling kills", "shared ExecLand(0), = 7", "ExecLand", [0.0], [], (201, 0), (202, 2));
        Waits("a step off a low ledge needs no landing", "act 158, W_Idle, = 1", "ExecLand", [0.0], [], (201, 1), (224, 150));
        Waits("... unless the drop killed it", "shared ExecLand(0), = 7", "ExecLand", [0.0], [], (201, 1), (224, 150), (1000, 0));
        Waits("... or a script waits to move it", "shared ExecLand(0), = 7", "ExecLand", [0.0], [], (201, 1), (224, 150), (346, 1));
        Waits("... a higher one does", "shared ExecLand(0), = 7", "ExecLand", [0.0], [], (201, 1), (224, 250));
        const int Pushed = 6000 - ScriptRules.OwnBase, NotPushed = 6020 - ScriptRules.OwnBase;
        Waits("a small deacon a big one walks into steps aside, to the right", Hit + "W_Event20003, = 1", "ExecDamage", two, [Pushed], (334, 1), (222, 1), (236, 8));
        Waits("... or away from it", Hit + "W_Event20000, = 1", "ExecDamage", two, [Pushed], (334, 1), (222, 2), (236, 8));
        Waits("... not while nothing pushes it", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [Pushed, NotPushed], (334, 1), (222, 2), (236, 8));
        Waits("... and nobody else does", "shared ExecDamage(0,1), = 7", "ExecDamage", two, [], (334, 1), (222, 2), (236, 8));
        check($"every character: the report counts them ({alwaysNote})", alwaysNote.EndsWith($", {ScriptRules.Always.Count} its waiting pose, alert state, guard attacks, falls and shoves", StringComparison.Ordinal));

        check("script rules: a character gets the rules of the marks it carries, all of them",
            ScriptRules.For(new HashSet<int> { 5741, 400 }).Select(r => r.Function).SequenceEqual(["ExecDamage", "ExecDeath"]) && ScriptRules.For(new HashSet<int> { 5712 }).Count == 0);
        check("script rules: no mark is both one of Elden Ring's own rows and one of these; every number fits a script's 32-bit float",
            !ScriptMarks.All.Any(ScriptRules.Names) && ScriptRules.Rules.SelectMany(r => r.Named).All(id => (float)(ScriptRules.OwnBase + id) == ScriptRules.OwnBase + id && ScriptRules.OwnBase + id < MaxId)
            && ScriptRules.Names(6071) && ScriptRules.Names(11420) && !ScriptRules.Names(6060));
        var shared = Own(BehaviourCode.Build("ExecDamage", 2, []), BehaviourCode.Build("ExecDeath", 1, []));
        var (some, lost) = ScriptRules.Apply(Own(), shared, ScriptRules.For(new HashSet<int> { 5741 }));
        check("script rules: a rule whose shared function a game update changed is left out and named",
            some is not null && lost.Contains("FAIL 1 left out", StringComparison.Ordinal) && lost.Contains("(ExecDeath)", StringComparison.Ordinal) && BehaviourScript.Read(some).Main.Functions.Count == 1);
        check("script rules: a script whose main chunk isn't as expected is left alone and said so",
            ScriptRules.Apply(EventChains.Synthetic(("Event20000_onUpdate", ["W_Idle"])), null, ScriptRules.Rules) is (null, var why) && why.StartsWith("FAIL", StringComparison.Ordinal));
    }
}
