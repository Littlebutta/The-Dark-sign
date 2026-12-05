// TalkDump (firelink-npcs-1205): read-only dumps for the Firelink NPC thread.
//   talk   <talkesdbnd[.dcx]> <out.txt> <tNNN> [tNNN...]   talk scripts as pseudo-code + flag / SpEffect summary
//   events <emevd[.dcx]> <out.txt>                          event file dump, same layout as reports/pull-1130 m11_70-851-events.txt
//   fmgs   <msgbnd[.dcx]>                                   list the text files in a msgbnd (local use)
// Uses the porter's TalkPort.Parse (DarkSign.Porter) for ESD expressions and SoulsFormats (JKAnderson, Meowmaritus,
// TKGP et al., soulsmods/SoulsFormatsNEXT) to read binders. ESD opcode meanings follow ESDLang (thefifthmatt).
using System.Text;
using DarkSign.Porter.Maps;
using SoulsFormats;
using static DarkSign.Porter.Maps.TalkPort;

SoulsFormats.Oodle.SearchPaths.Add(@"D:\The Dark sign\TheDarkSign\Work\cache\oodle");
SoulsFormats.Oodle.SearchPaths.Add(@"D:\The Dark sign\ELDEN RING\Game");

switch (args[0])
{
    case "talk": Talk(args[1], args[2], args[3..]); break;
    case "events": Events(args[1], args[2]); break;
    case "text": // local reading only: text <msgbnd> <from> <to>  (talk fmgs)
        foreach (var bf in BND4.Read(args[1]).Files.Where(f => f.Name.Contains("会話")))
            foreach (var en in FMG.Read(bf.Bytes).Entries.Where(e => e.ID >= int.Parse(args[2]) && e.ID <= int.Parse(args[3]) && e.Text != null))
                Console.WriteLine($"{en.ID}\t{en.Text.Replace("\n", " ")}");
        break;
    case "fmgs":
        foreach (var f in BND4.Read(args[1]).Files) Console.WriteLine($"{f.ID}\t{f.Name}\t{f.Bytes.Length}");
        break;
}

static void Events(string path, string outPath)
{
    var e = EMEVD.Read(path);
    var sb = new StringBuilder();
    sb.AppendLine($"# {path}  format {e.Format}  compression {e.Compression}  events {e.Events.Count}");
    foreach (var ev in e.Events)
    {
        sb.AppendLine($"event {ev.ID} rest {ev.RestBehavior}  ({ev.Instructions.Count} instr, {ev.Parameters.Count} params)");
        for (int i = 0; i < ev.Instructions.Count; i++)
        {
            var ins = ev.Instructions[i];
            var b = ins.ArgData;
            var ints = new List<string>();
            for (int k = 0; k + 4 <= b.Length; k += 4) ints.Add(BitConverter.ToInt32(b, k).ToString());
            if (b.Length % 4 != 0) ints.Add("+" + System.Convert.ToHexString(b[(b.Length / 4 * 4)..]));
            sb.AppendLine($"{i,5}: {ins.Bank}[{ins.ID:D2}] ({string.Join(", ", ints)}) hex {System.Convert.ToHexString(b)}");
        }
        foreach (var p in ev.Parameters)
            sb.AppendLine($"  param: instr {p.InstructionIndex} target {p.TargetStartByte} src {p.SourceStartByte} len {p.ByteCount}");
    }
    File.WriteAllText(outPath, sb.ToString());
    Console.WriteLine($"{outPath}: {e.Events.Count} events");
}

static void Talk(string binder, string outPath, string[] names)
{
    var bnd = BND4.Read(binder);
    var sb = new StringBuilder();
    sb.AppendLine($"# {binder}  ({bnd.Files.Count} scripts in binder)");
    foreach (var name in names)
    {
        var file = bnd.Files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f.Name).Equals(name, StringComparison.OrdinalIgnoreCase));
        if (file is null)
        {
            sb.AppendLine($"\n##### {name}: NOT IN BINDER. Binder holds: {string.Join(" ", bnd.Files.Select(f => Path.GetFileNameWithoutExtension(f.Name)))}");
            continue;
        }
        var esd = ESD.Read(file.Bytes);
        new Dumper(esd, sb).Run(name, file.Name);
    }
    File.WriteAllText(outPath, sb.ToString());
    Console.WriteLine(outPath);
}

sealed class Dumper(ESD esd, StringBuilder sb)
{
    // where a flag / effect is used: (value text, how, group, state, context)
    private readonly List<(string Value, string How, long Group, long State, string Ctx)> _uses = [];
    private readonly HashSet<(long Group, int Arg)> _flagArgs = [], _effectArgs = [];
    private readonly List<(long Caller, long CallerState, long Target, List<List<Node>> Args)> _groupCalls = [];

    static string G(long g) => g >= 0x7FFF0000 ? $"0x{g:X}" : g.ToString();

    static string Fn(long id) => id switch
    {
        15 => "f15_Flag",
        101 => "f101_FlagBits",
        56 => "f56_InButtonArea",
        59 => "f59_MenuOpen",
        60 => "f60_SpeakerHasSpEffect",
        _ => $"f{id}",
    };

    static string Cmd(int bank, int id) => (bank, id) switch
    {
        (1, 1) => "c1_1_SayLine",
        (1, 11) => "c1_11_SetFlag",
        (5, 11) => "c5_11_SetFlagIf",
        (1, 17) => "c1_17_Dialog",
        (1, 19) => "c1_19_AddMenuEntry",
        (5, 19) => "c5_19_AddMenuEntryIf",
        (1, 22) => "c1_22_OpenShop",
        (1, 111) => "c1_111_OpenShop2",
        (1, 104) => "c1_104_GiveItemLot",
        (1, 107) => "c1_107_DrawOutTrueStrength",
        (1, 31) => "c1_31_LevelUpMenu",
        (1, 62) => "c1_62_PlayerSpEffect",
        (6, _) => $"CALL_GROUP_{G(id)}",
        _ => $"c{bank}_{id}",
    };

    static string Ex(Node n) => n switch
    {
        Lit l => l.Value.ToString(),
        Raw r => RawText(r.Bytes),
        Call c => c.Func is Lit f ? $"{Fn(f.Value)}({string.Join(", ", c.Args.Select(Ex))})" : $"call[{Ex(c.Func)}]({string.Join(", ", c.Args.Select(Ex))})",
        Op p => OpText(p),
        _ => "?",
    };

    static string RawText(byte[] b) => b[0] switch
    {
        0x80 => BitConverter.ToSingle(b, 1).ToString("0.###") + "f",
        0x81 => BitConverter.ToDouble(b, 1).ToString("0.###"),
        0xA5 => "\"" + Encoding.Unicode.GetString(b, 1, b.Length - 3) + "\"",
        >= 0xAF and <= 0xB6 => $"reg{b[0] - 0xAF}",
        0xB9 => "op_B9",
        0xBA => "op_BA",
        0xBB => "op_BB",
        _ => "raw:" + System.Convert.ToHexString(b),
    };

    static string OpText(Op p)
    {
        string K(int i) => i < p.Kids.Count ? Ex(p.Kids[i]) : "_";
        return p.Code switch
        {
            0x8C => $"({K(0)} + {K(1)})",
            0x8D => $"-{K(0)}",
            0x8E => $"({K(0)} - {K(1)})",
            0x8F => $"({K(0)} * {K(1)})",
            0x90 => $"({K(0)} / {K(1)})",
            0x91 => $"({K(0)} <= {K(1)})",
            0x92 => $"({K(0)} >= {K(1)})",
            0x93 => $"({K(0)} < {K(1)})",
            0x94 => $"({K(0)} > {K(1)})",
            0x95 => $"({K(0)} == {K(1)})",
            0x96 => $"({K(0)} != {K(1)})",
            0x98 => $"({K(0)} && {K(1)})",
            0x99 => $"({K(0)} || {K(1)})",
            0x9A => $"!{K(0)}",
            0xB8 => $"arg[{K(0)}]",
            0xA1 => K(0),
            0xA6 => $"{K(0)} ~cont",
            0xB7 => $"abortIfFalse({K(0)})",
            >= 0xA7 and <= 0xAE => $"reg{p.Code - 0xA7} = {K(0)}",
            _ => $"op{p.Code:X2}({string.Join(", ", p.Kids.Select(Ex))})",
        };
    }

    static List<Node> P(byte[] b)
    {
        try { return Parse(b); } catch (Exception e) { return [new Raw(Encoding.ASCII.GetBytes("PARSE-ERROR " + e.Message))]; }
    }

    static string Exs(List<Node> ns) => string.Join(" ; ", ns.Select(Ex));

    static IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        var kids = n switch { Call c => c.Args.Prepend(c.Func), Op p => p.Kids, _ => Enumerable.Empty<Node>() };
        foreach (var k in kids) foreach (var d in Walk(k)) yield return d;
    }

    static Node Core(Node n)
    {
        while (n is Op { Kids.Count: 1 } p && (p.Code is 0xA1 or 0xA6 or 0xB7 || (p.Code >= 0xA7 && p.Code <= 0xAE)))
            n = p.Kids[0];
        return n;
    }

    static int ArgIdx(Node n) => Core(n) is Op { Code: 0xB8 } p && p.Kids[0] is Lit l ? (int)l.Value : -1;

    void Scan(List<Node> nodes, long g, long s, string ctx)
    {
        foreach (var call in nodes.SelectMany(Walk).OfType<Call>())
        {
            if (call.Func is not Lit f || call.Args.Count == 0) continue;
            bool flag = f.Value is 15 or 101, eff = f.Value == 60;
            if (!flag && !eff) continue;
            var a = Core(call.Args[0]);
            int ai = ArgIdx(a);
            if (ai >= 0) (flag ? _flagArgs : _effectArgs).Add((g, ai));
            _uses.Add((ai >= 0 ? $"arg[{ai}] of group {G(g)}" : Ex(a), flag ? $"reads {Fn(f.Value)}" : "asks f60 (speaker has SpEffect)", g, s, ctx));
        }
    }

    void ScanCmd(ESD.CommandCall c, List<List<Node>> args, long g, long s, string ctx)
    {
        if (c.CommandBank == 6) { _groupCalls.Add((g, s, c.CommandID, args)); return; }
        int fi = (c.CommandBank, c.CommandID) switch { (1, 11) => 0, (5, 11) => 1, _ => -1 };
        if (fi >= 0 && fi < args.Count)
        {
            var a = Core(args[fi].LastOrDefault() ?? new Lit(0));
            int ai = ArgIdx(a);
            if (ai >= 0) _flagArgs.Add((g, ai));
            _uses.Add((ai >= 0 ? $"arg[{ai}] of group {G(g)}" : Ex(a), $"sets ({Cmd(c.CommandBank, c.CommandID)})", g, s, ctx));
        }
        foreach (var a in args) Scan(a, g, s, ctx);
    }

    string CmdText(ESD.CommandCall c, out List<List<Node>> args)
    {
        args = c.Arguments.Select(P).ToList();
        return $"{Cmd(c.CommandBank, c.CommandID)}({string.Join(", ", args.Select(Exs))})";
    }

    void Cond(ESD.Condition c, long g, long s, string indent)
    {
        var ev = P(c.Evaluator);
        var t = Exs(ev);
        sb.AppendLine($"{indent}if {t}  ->  {(c.TargetState is long ts ? "state " + ts : "(sub)")}" + (Environment.GetEnvironmentVariable("TD_HEX") == "1" ? "   hex " + System.Convert.ToHexString(c.Evaluator) : ""));
        Scan(ev, g, s, "if " + t);
        foreach (var pc in c.PassCommands)
        {
            var txt = CmdText(pc, out var a);
            sb.AppendLine($"{indent}    pass: {txt}");
            ScanCmd(pc, a, g, s, txt);
        }
        foreach (var sc in c.Subconditions) Cond(sc, g, s, indent + "    ");
    }

    public void Run(string name, string fileName)
    {
        sb.AppendLine($"\n##### {name}  ({fileName})  {esd.StateGroups.Count} state groups");
        foreach (var (g, states) in esd.StateGroups.OrderBy(kv => kv.Key))
        {
            sb.AppendLine($"\n=== group {G(g)}  ({states.Count} states)");
            foreach (var (s, st) in states.OrderBy(kv => kv.Key))
            {
                sb.AppendLine($"  state {s}:");
                foreach (var (label, list) in new[] { ("entry", st.EntryCommands), ("while", st.WhileCommands), ("exit", st.ExitCommands) })
                    foreach (var c in list)
                    {
                        var txt = CmdText(c, out var a);
                        sb.AppendLine($"    {label}: {txt}");
                        ScanCmd(c, a, g, s, txt);
                    }
                foreach (var c in st.Conditions) Cond(c, g, s, "    ");
            }
        }

        // Follow flag / effect arguments back through state-group calls to the literal values callers pass.
        var resolved = new List<(string Value, string How, long Group, long State, string Ctx)>();
        for (int pass = 0; pass < 16; pass++)
        {
            bool changed = false;
            foreach (var (caller, cs, target, args) in _groupCalls)
                for (int i = 0; i < args.Count; i++)
                    foreach (var (set, kind) in new[] { (_flagArgs, "flag"), (_effectArgs, "SpEffect") })
                    {
                        if (!set.Contains((target, i)) || args[i].Count == 0) continue;
                        var a = Core(args[i][^1]);
                        int ai = ArgIdx(a);
                        if (ai >= 0) changed |= set.Add((caller, ai));
                        else if (pass == 0)
                            resolved.Add((Ex(a), $"{kind} passed as arg[{i}] to group {G(target)}", caller, cs, ""));
                    }
            if (!changed) break;
        }

        sb.AppendLine($"\n--- {name}: flags and SpEffects (literal values; arg[n] = passed in by a caller, resolved below)");
        sb.AppendLine("value\thow\tgroup\tstate\tcontext");
        foreach (var u in _uses.OrderBy(u => u.How).ThenBy(u => u.Value))
            sb.AppendLine($"{u.Value}\t{u.How}\t{G(u.Group)}\t{u.State}\t{u.Ctx}");
        foreach (var u in resolved.Distinct().OrderBy(u => u.How).ThenBy(u => u.Value))
            sb.AppendLine($"{u.Value}\t{u.How}\t{G(u.Group)}\t{u.State}\t(call site)");

        var flags = _uses.Where(u => u.How.StartsWith("reads") && long.TryParse(u.Value, out _)).Select(u => u.Value)
            .Concat(resolved.Where(r => r.How.StartsWith("flag")).Select(r => r.Value)).Distinct().OrderBy(v => long.TryParse(v, out var x) ? x : 0);
        var sets = _uses.Where(u => u.How.StartsWith("sets") && long.TryParse(u.Value, out _)).Select(u => u.Value).Distinct().OrderBy(v => long.Parse(v));
        var effs = _uses.Where(u => u.How.Contains("f60") && long.TryParse(u.Value, out _)).Select(u => u.Value)
            .Concat(resolved.Where(r => r.How.StartsWith("SpEffect")).Select(r => r.Value)).Distinct();
        sb.AppendLine($"flags read or passed as flags ({flags.Count()}): {string.Join(" ", flags)}");
        sb.AppendLine($"flags set ({sets.Count()}): {string.Join(" ", sets)}");
        sb.AppendLine($"SpEffects asked with f60 ({effs.Count()}): {string.Join(" ", effs)}");
    }
}


