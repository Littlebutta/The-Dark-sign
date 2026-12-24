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
            g["SetVariable"] = Say(a => Did.Add($"{a[0]}={a[1]}"));
            g["GetRandomIndex"] = (Host)(_ => 2.0);
            g["GetDeathType"] = (Host)(_ => 0.0);
            g["IsSpDamageAllowed"] = (Host)(_ => 1.0);
            g["math"] = new Dictionary<string, object?> { ["random"] = (Host)(_ => 1.0) };
            foreach (var f in ScriptRules.Rules.Select(r => r.Function).Distinct())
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
