using System.Buffers.Binary;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The deaths DS3 decides in its common enemy behaviour script (action\script\c9997.hks), carried into the map scripts.
///
/// DS3's c9997.hks <c>IsDead</c> and <c>ExecDeath</c> hold rules keyed on SpEffects: a character held at 1 HP by its
/// map script (Set Character Immortality) dies once it also has the right SpEffects, and the death animation it plays
/// is picked by SpEffects too. The Demon Prince fight runs on them (checked on DS3's files, 2026-11-30):
/// <list type="bullet">
/// <item>IsDead: HP &lt;= 1, SP_EFFECT_CRIMSONBAT (15200) and CRIMSONBAT_DEAD (15204) on, CRIMSONBAT_UNABLE_DEAD (15205)
/// and CRIMSONBAT_HU_DONE (15202) off -> dead;</item>
/// <item>ExecDeath: CRIMSONBAT_HU (15201) on and HU_DONE off -> W_Event20002 with CRIMSONBAT_BEAM (15045), else
/// W_Event20003;</item>
/// <item>NpcParam 502001 (Demon in Pain) carries 15045 and 15200, 502002 (Demon from Below) 15046 (BIT) and 15200.
/// m50's event 15005813 gives the first demon to reach 1 HP 15204, the other 15204 + 15201. The first one dies; the
/// last one plays 20002 / 20003, whose TAE sets 15202, and m50's 15005812 makes it the Demon Prince. Its AI (502000)
/// picks the Prince's moves by 15045 (laser) or 15046 (orbs): the demon killed last decides the moveset.</item>
/// </list>
/// Ported characters run Elden Ring's common behaviour script and a clone of the template's own (which only hands
/// event animations on), so none of these rules existed: both demons stood immortal at 1 HP, the fight never went
/// on to the Prince and never ended (1.0.640 to 1.0.792).
///
/// Here the rules are read from DS3's c9997.hks itself (<see cref="Parse"/>: every "if env(GetSpEffectID, X) ==
/// TRUE/FALSE" chain in the two functions that ends in a death event or "return TRUE" under "if hp &lt;= 1"), and for
/// every character a DS3 map script makes immortal and that can carry a rule's SpEffects (its NpcParam row's, plus
/// those the map script sets on it), the map script gets events that do what the behaviour script did
/// (<see cref="AddTo"/>): at HP &lt;= 1 with the IsDead SpEffects, play the ExecDeath rule's event animation (first rule
/// that matches, as the script's if-chain), or die (immortality off, Force Character Death) when none matches.
/// The events are added in DS3's own format before the map script is converted, so their entities, SpEffects and IDs
/// move with the rest of the script.
/// Reading HKS 0x51 bytecode: opcode table after katalash's DSLuaDecompiler (MIT, LuaDecompilerCore
/// HksDecompiler.cs: opcode = bits 25-31, A = bits 0-7, C = bits 8-16, B = bits 17-24, Bx = bits 8-24).
/// <para>The Abyss Watchers run on the same rules without any immortality in their script: SP_EFFECT_ZOMBIE_GUARDIAN
/// (6060) on their own rows makes IsDead true at 1 HP and ExecDeath plays 20002 / 20003, the rise whose TAE sets 12246
/// (the phase change, m33 13305814) and heals with 12245. On 1.0.961 the main sat at an empty bar with no phase 2 and a
/// fallen add never rose. A character whose own row carries a rule with a death animation is now held immortal while it
/// has the effects (<see cref="Guard"/>), and every animation event waits for the next death after it.</para>
/// </summary>
public sealed class Ds3DeathRules
{
    public const string Script = "/action/script/c9997.hks";

    /// <summary>One SpEffect test: the character has (or hasn't) the effect.</summary>
    public readonly record struct Cond(int SpEffect, bool Has);

    /// <summary>A rule: its SpEffect tests, and the event animation it plays (0: an IsDead rule, no animation).</summary>
    public sealed record Rule(IReadOnlyList<Cond> Conds, int Animation)
    {
        public IEnumerable<int> Needed => Conds.Where(c => c.Has).Select(c => c.SpEffect);
    }

    /// <summary>IsDead's rules under "hp &lt;= 1".</summary>
    public IReadOnlyList<Rule> Dies { get; }
    /// <summary>ExecDeath's SpEffect rules, in the script's order (first match wins).</summary>
    public IReadOnlyList<Rule> Deaths { get; }

    public Ds3DeathRules(IReadOnlyList<Rule> dies, IReadOnlyList<Rule> deaths) => (Dies, Deaths) = (dies, deaths);

    /// <summary>
    /// The SpEffects whose death the map events carry by themselves (<see cref="AddTo"/>, <see cref="Guard"/>): those of
    /// a dies-at-1-HP rule whose own effects also pick a death animation (DS3's 6060 ZOMBIE_GUARDIAN: dies at 1 HP and
    /// rises with 20002 / 20003). The Demon rules (15200 + 15204 die, the animation needs 15201 too) and the skeletons'
    /// 5830 (no animation) are not in it. DS3 also marks 6060 with the revival state 143; the SpEffect port leaves it
    /// off these, since the events already hold the character at 1 HP.
    /// </summary>
    public IReadOnlySet<int> HeldByEvents => _held ??= Dies
        .Where(d => Deaths.Any(r => r.Needed.Any() && r.Needed.All(d.Needed.Contains)))
        .SelectMany(d => d.Needed).ToHashSet();

    private IReadOnlySet<int>? _held;

    /// <summary>DS3's rules once <see cref="Load"/> has read them, else null.</summary>
    public static Ds3DeathRules? Loaded => _loaded;

    /// <summary>Every SpEffect the rules test.</summary>
    public IEnumerable<int> SpEffects => Dies.Concat(Deaths).SelectMany(r => r.Conds).Select(c => c.SpEffect).Distinct();

    // HKS 0x51 opcodes used here (DSLuaDecompiler's LuaHksOps).
    private const int OpEq = 4, OpLoadK = 25, OpSetGlobal = 27, OpJmp = 28, OpCallI = 2, OpReturn = 9, OpLe = 58, OpLt = 56,
        OpTest = 1, OpData = 76, OpGetGlobalMem = 91, OpGetGlobal = 6, OpAdd = 40;
    private const int EnvGetSpEffect = 1116;

    private readonly record struct Op(int Code, int A, int B, int C, int Bx);

    private static List<Op> Decode(BehaviourScript.Function f)
    {
        var ops = new List<Op>();
        for (int i = 0; i + 4 <= f.Code.Length; i += 4)
        {
            uint ins = BinaryPrimitives.ReadUInt32BigEndian(f.Code.AsSpan(i));
            ops.Add(new Op((int)(ins >> 25), (int)(ins & 0xFF), (int)((ins & 0x1FE0000) >> 17), (int)((ins & 0x1FF00) >> 8), (int)((ins & 0x1FFFF00) >> 8)));
        }
        return ops;
    }

    private static string? Text(BehaviourScript.Function f, int k) => k >= 0 && k < f.Constants.Count ? f.Constants[k].Text : null;

    private static float? Number(BehaviourScript.Function f, int k) =>
        k >= 0 && k < f.Constants.Count && f.Constants[k] is { Type: 3, Raw.Length: 4 } c ? BinaryPrimitives.ReadSingleBigEndian(c.Raw) : null;

    /// <summary>Reads the rules from DS3's c9997.hks.</summary>
    public static Ds3DeathRules Parse(byte[] hks)
    {
        var script = BehaviourScript.Read(hks);
        var globals = Globals(script.Main);
        var named = script.Main.All().Where(f => f.Name is not null).GroupBy(f => f.Name!).ToDictionary(g => g.Key, g => g.First());
        var dies = named.TryGetValue("IsDead", out var isDead) ? Walk(isDead, globals, deathEvents: false) : [];
        var deaths = named.TryGetValue("ExecDeath", out var exec) ? Walk(exec, globals, deathEvents: true) : [];
        return new Ds3DeathRules(dies, deaths);
    }

    // The main chunk's "NAME = number" lines (LOADK r, k; SETGLOBAL r, name).
    private static Dictionary<string, int> Globals(BehaviourScript.Function main)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        var registers = new Dictionary<int, float>();
        foreach (var op in Decode(main))
        {
            if (op.Code == OpLoadK && Number(main, op.Bx) is { } n)
                registers[op.A] = n;
            else if (op.Code == OpSetGlobal && Text(main, op.Bx) is { } name && registers.TryGetValue(op.A, out var v))
                values[name] = (int)v;
            else if (op.Code != OpData)
                registers.Remove(op.A);
        }
        return values;
    }

    private sealed record Active(Cond? Cond, bool Hp, int Until);

    // A symbolic walk of an if-chain: each test followed by a JMP is in force until the JMP's target.
    private static List<Rule> Walk(BehaviourScript.Function f, Dictionary<string, int> globals, bool deathEvents)
    {
        var ops = Decode(f).Select((op, i) => (op, i)).Where(x => x.op.Code != OpData).ToList();
        var rules = new List<Rule>();
        var active = new List<Active>();
        for (int n = 0; n < ops.Count; n++)
        {
            var (op, i) = ops[n];
            active.RemoveAll(a => a.Until <= i);
            int Target(int at) => ops[at].i + 1 + ops[at].op.Bx - 0xFFFF;
            // env(1116, SP) == TRUE / FALSE: GETGLOBAL env, LOADK 1116, GETGLOBAL SP, CALL_I, GETGLOBAL TRUE|FALSE, EQ, JMP.
            if (op.Code == OpGetGlobalMem && Text(f, op.Bx) == "env" && n + 6 < ops.Count
                && ops[n + 1].op.Code == OpLoadK && Number(f, ops[n + 1].op.Bx) == EnvGetSpEffect)
            {
                int k = n + 2;
                bool known = ops[k].op.Code == OpGetGlobalMem && Text(f, ops[k].op.Bx) is { } sp && globals.ContainsKey(sp);
                int spId = known ? globals[Text(f, ops[k].op.Bx)!] : 0;
                k++;
                if (k < ops.Count && ops[k].op.Code == OpAdd)
                {
                    known = false; // an offset ID (SKELETON_NO_DEAD + 1): not followed
                    k++;
                }
                if (k + 3 < ops.Count && ops[k].op.Code == OpCallI && ops[k + 1].op.Code == OpGetGlobalMem
                    && Text(f, ops[k + 1].op.Bx) is "TRUE" or "FALSE" && ops[k + 2].op.Code == OpEq && ops[k + 3].op.Code == OpJmp)
                {
                    bool equalTrue = Text(f, ops[k + 1].op.Bx) == "TRUE";
                    bool has = equalTrue ^ (ops[k + 2].op.A == 1);
                    active.Add(new Active(known ? new Cond(spId, has) : null, false, Target(k + 3)));
                    n = k + 3;
                    continue;
                }
            }
            // A test whose meaning isn't followed (hp <= 1 is the one kept): rules under it are left out.
            if (op.Code is OpEq or OpLe or OpLt or OpTest && n + 1 < ops.Count && ops[n + 1].op.Code == OpJmp)
            {
                bool hp = op.Code == OpLe && op.A == 0 && (op.C & 0x100) != 0 && Number(f, op.C & 0xFF) == 1f;
                active.Add(new Active(null, hp, Target(n + 1)));
                n++;
                continue;
            }
            bool emit = deathEvents
                ? op.Code == OpLoadK && Text(f, op.Bx) is { } ev && ev.StartsWith("W_Event", StringComparison.Ordinal)
                : op.Code == OpGetGlobalMem && Text(f, op.Bx) == "TRUE" && n + 1 < ops.Count && ops[n + 1].op.Code == OpReturn;
            if (!emit || active.Any(a => a.Cond is null && !a.Hp))
                continue;
            var conds = active.Where(a => a.Cond is not null).Select(a => a.Cond!.Value).ToList();
            if (!conds.Any(c => c.Has))
                continue;
            if (deathEvents && int.TryParse(Text(f, op.Bx)!["W_Event".Length..], out int anim))
                rules.Add(new Rule(conds, anim));
            else if (!deathEvents && active.Any(a => a.Hp))
                rules.Add(new Rule(conds, 0));
        }
        return rules;
    }

    /// <summary>The events <see cref="AddTo"/> gives a map script and starts from its event 0 (the script is changed).</summary>
    public List<EMEVD.Event> Events(EMEVD script, MSB3 msb, MapId map, Func<int, IEnumerable<int>> npcEffects)
    {
        var had = script.Events.ToHashSet();
        AddTo(script, msb, map, npcEffects);
        var started = script.Events.Where(e => e.ID == 0).SelectMany(e => e.Instructions)
            .Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8).Select(i => (long)BitConverter.ToUInt32(i.ArgData, 4)).ToHashSet();
        return script.Events.Where(e => !had.Contains(e) && started.Contains(e.ID)).ToList();
    }

    /// <summary>
    /// Adds the death events to one DS3 map script (DS3 format, before conversion) and starts them from its event 0.
    /// <paramref name="npcEffects"/>: a DS3 NpcParam row's SpEffects. Returns the number of characters given events.
    /// </summary>
    public int AddTo(EMEVD script, MSB3 msb, MapId map, Func<int, IEnumerable<int>> npcEffects)
    {
        // Literal (not passed-in) "Set Character Immortality" on and "Set SpEffect" lines of the map's own events.
        var immortal = new HashSet<int>();
        var given = new Dictionary<int, HashSet<int>>();
        var used = new HashSet<long>(script.Events.Select(e => e.ID));
        foreach (var e in script.Events)
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                for (int b = 0; b + 4 <= ins.ArgData.Length; b += 4)
                    used.Add(BitConverter.ToUInt32(ins.ArgData, b));
                if (e.Parameters.Any(p => p.InstructionIndex == k) || ins.Bank != 2004 || ins.ArgData.Length < 5)
                    continue;
                int entity = BitConverter.ToInt32(ins.ArgData, 0);
                if (ins.ID == 12 && ins.ArgData[4] == 1)
                    immortal.Add(entity);
                else if (ins.ID == 8 && ins.ArgData.Length >= 8)
                    (given.TryGetValue(entity, out var s) ? s : given[entity] = []).Add(BitConverter.ToInt32(ins.ArgData, 4));
            }
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            return 0;
        var groupMembers = msb.Parts.Enemies.Where(p => p.EntityID > 0).SelectMany(p => p.EntityGroups.Where(g => g > 0).Select(g => (g, p.EntityID)))
            .GroupBy(x => x.g).ToDictionary(g => g.Key, g => g.Select(x => x.EntityID).ToList());
        long next = map.Ds3FlagBase + 5960;
        long NewId()
        {
            while (used.Contains(next) && next < map.Ds3FlagBase + 9999)
                next++;
            used.Add(next);
            return next++;
        }
        int characters = 0;
        var guarded = new List<(int Entity, List<Rule> Dies)>();
        foreach (var part in msb.Parts.Enemies.Where(p => p.EntityID > 0).GroupBy(p => p.EntityID).Select(g => g.First()))
        {
            var carried = npcEffects(part.NPCParamID).Concat(given.GetValueOrDefault(part.EntityID) ?? []).ToHashSet();
            var dies = Dies.Where(r => r.Needed.All(carried.Contains)).ToList();
            if (dies.Count == 0)
                continue;
            var candidates = Deaths.Where(r => r.Needed.All(carried.Contains)).Take(7).ToList();
            // A character the map script doesn't make immortal is kept from dying here only when its own row's effects
            // give it a death animation (ZOMBIE_GUARDIAN 6060 on the Abyss Watchers: 20002 / 20003, the rise that sets
            // 12246 for the phase change); a rule that only lets it die (the skeletons' 5821) changes nothing.
            if (!immortal.Contains(part.EntityID))
            {
                var own = npcEffects(part.NPCParamID).ToHashSet();
                dies = dies.Where(r => r.Needed.All(own.Contains)).ToList();
                candidates = candidates.Where(r => r.Needed.All(own.Contains)).ToList();
                if (dies.Count == 0 || candidates.Count == 0)
                    continue;
                guarded.Add((part.EntityID, dies));
            }
            characters++;
            foreach (var die in dies)
                for (int choice = 0; choice <= candidates.Count; choice++)
                {
                    var e = new EMEVD.Event(NewId(), EMEVD.Event.RestBehaviorType.Restart);
                    // IF Character HP Value (4[14]): group, entity, <= (5), 1, comparison, count.
                    e.Instructions.Add(new EMEVD.Instruction(4, 14, (sbyte)0, part.EntityID, (byte)5, 1, (sbyte)0, 1f));
                    foreach (var c in die.Conds.Concat(choice < candidates.Count ? candidates[choice].Conds : []).Distinct())
                        e.Instructions.Add(HasSpEffect(0, part.EntityID, c));
                    // Not an earlier rule: one OR group of its tests turned round.
                    for (int j = 0; j < choice; j++)
                    {
                        sbyte group = (sbyte)-(j + 1);
                        foreach (var c in candidates[j].Conds)
                            e.Instructions.Add(HasSpEffect(group, part.EntityID, c with { Has = !c.Has }));
                        e.Instructions.Add(new EMEVD.Instruction(0, 0, (sbyte)0, (byte)1, group));
                    }
                    if (choice < candidates.Count)
                    {
                        // Force Animation Playback (2003[18], DS3's form): entity, animation, loop, wait, ignore transition.
                        e.Instructions.Add(new EMEVD.Instruction(2003, 18, part.EntityID, candidates[choice].Animation, (byte)0, (byte)0, (byte)0));
                        // DS3 plays the animation at every death: once the character is back above 1 HP (the Watchers'
                        // 20002 heals with 12245), wait for the next one. IF Character HP Value > 1; END (restart).
                        e.Instructions.Add(new EMEVD.Instruction(4, 14, (sbyte)0, part.EntityID, (byte)2, 1, (sbyte)0, 1f));
                        e.Instructions.Add(RunEvents.Make(1000, 4, (byte)1)); // not new Instruction(1000, 4, (byte)1): binds the layer-mask overload
                    }
                    else
                    {
                        e.Instructions.Add(new EMEVD.Instruction(2004, 12, part.EntityID, (byte)0));
                        e.Instructions.Add(new EMEVD.Instruction(2004, 4, part.EntityID, (byte)0));
                    }
                    script.Events.Add(e);
                    // Initialize Event: slot, event, no arguments. Not new Instruction(2000, 0, 0, ...): a literal 0 third binds to
                    // the layer-mask overload and the line starts event 0 itself, hanging the map's load (1.0.839 Dreg Heap).
                    constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));
                }
        }
        if (guarded.Count > 0)
            Guard(script, constructor, guarded, groupMembers, NewId);
        return characters;
    }

    /// <summary>
    /// Characters DS3's behaviour script alone keeps from dying (<see cref="AddTo"/>: no "Set Character Immortality" in
    /// the map script) are immortal while they carry a dies-at-1-HP rule's effects, so the death events above can play
    /// the animation: Elden Ring's own death would otherwise take them at 0 HP (the Abyss Watcher sat at an empty bar
    /// with no phase 2, 1.0.961). Once an effect is cleared (the phase change clears 6060), immortality goes off. The map
    /// script's own literal Force Character Death of such a character (or its group) becomes a start of an event that
    /// turns immortality off first and then kills it, one line for one line so its skips still count right.
    /// </summary>
    private static void Guard(EMEVD script, EMEVD.Event constructor, List<(int Entity, List<Rule> Dies)> guarded,
        Dictionary<int, List<int>> groupMembers, Func<long> newId)
    {
        foreach (var (entity, dies) in guarded)
        {
            var e = new EMEVD.Event(newId(), EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.Add(new EMEVD.Instruction(2004, 12, entity, (byte)1));
            // Any needed effect gone (an OR group of "hasn't"): mortal again.
            foreach (var sp in dies.SelectMany(r => r.Needed).Distinct())
                e.Instructions.Add(HasSpEffect(-1, entity, new Cond(sp, false)));
            e.Instructions.Add(new EMEVD.Instruction(0, 0, (sbyte)0, (byte)1, (sbyte)-1));
            // DS3 heals before it clears the effect (the Watchers' phase change: 12245, then 6060 cleared 0.3 s later).
            // Stay immortal until the heal has landed, or 5 s at most: IF Character HP Value > 1 OR Elapsed Seconds 5.
            e.Instructions.Add(new EMEVD.Instruction(4, 14, (sbyte)-2, entity, (byte)2, 1, (sbyte)0, 1f));
            e.Instructions.Add(new EMEVD.Instruction(1, 0, (sbyte)-2, 5f));
            e.Instructions.Add(new EMEVD.Instruction(0, 0, (sbyte)0, (byte)1, (sbyte)-2));
            e.Instructions.Add(new EMEVD.Instruction(2004, 12, entity, (byte)0));
            script.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));
        }
        var targets = guarded.Select(g => g.Entity).ToHashSet();
        foreach (var ev in script.Events.ToList())
            for (int k = 0; k < ev.Instructions.Count; k++)
            {
                var ins = ev.Instructions[k];
                if (ins.Bank != 2004 || ins.ID != 4 || ins.ArgData.Length < 5 || ev.Parameters.Any(p => p.InstructionIndex == k))
                    continue;
                int who = BitConverter.ToInt32(ins.ArgData, 0);
                if (!targets.Contains(who) && !GroupsOf(who))
                    continue;
                var kill = new EMEVD.Event(newId(), EMEVD.Event.RestBehaviorType.Default);
                kill.Instructions.Add(new EMEVD.Instruction(2004, 12, who, (byte)0));
                kill.Instructions.Add(new EMEVD.Instruction(2004, 4, who, ins.ArgData[4]));
                script.Events.Add(kill);
                ev.Instructions[k] = RunEvents.Make(2000, 0, 0, (uint)kill.ID, 0u);
            }

        bool GroupsOf(int who) => groupMembers.TryGetValue(who, out var members) && members.Any(targets.Contains);
    }

    // IF Character Has SpEffect (4[05]): group, entity, SpEffect, has, comparison, count.
    private static EMEVD.Instruction HasSpEffect(sbyte group, int entity, Cond c) =>
        new(4, 5, group, entity, c.SpEffect, (byte)(c.Has ? 1 : 0), (sbyte)0, 1f);

    private static Ds3DeathRules? _loaded;
    private static readonly object Lock = new();

    /// <summary>DS3's rules, read once; null (with nothing added) when the script can't be read.</summary>
    public static Ds3DeathRules? Load(GameArchives ds3)
    {
        lock (Lock)
        {
            if (_loaded is not null)
                return _loaded;
            try
            {
                return _loaded = ds3.Contains(Script) ? Parse(ds3.Read(Script)) : null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Console.WriteLine($"death rules: DS3's {Script} not read ({ex.Message}); deaths it decides are not carried");
                return null;
            }
        }
    }
}
