using System.Text;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's AI for the ported enemies, so they choose DS3's attacks (Devin, 2026-11-12 playtest: "many of the ported
/// enemies use elden ring attacks and movesets"). Until now a ported enemy kept its Elden Ring template's NpcThinkParam
/// row, so the template's battle goal picked the moves by the template's animation IDs.
///
/// DS3 and Elden Ring run the same compiled Havok Script files (<see cref="HksChunk"/>), the same way: an
/// NpcThinkParam row names a battle goal and a logic by number, the goal scripts register themselves under a
/// GOAL_ global that aicommon's goal_list.lua sets to that number, and they call aicommon's shared functions. The port,
/// the same for every enemy:
/// <list type="bullet">
/// <item>Each DS3 NpcThinkParam row of a ported character (its ID / 100 is the character ID, as in both games) gets a
/// row of its own: the template's row with DS3's senses and distances (fields of the same name and kind) and DS3's
/// battle goal and logic.</item>
/// <item>The DS3 script that registers the battle goal (found in DS3's aicommon and map luabnds) goes into a binder
/// of its own, /script/NNNNNN_battle.luabnd.dcx, as Elden Ring ships one per goal: the script, its .luagnl (the
/// globals it assigns) and its .luainfo entries. Logics likewise as NNNNNN_logic. A goal keeps DS3's number when
/// Elden Ring doesn't use it, else it takes a free one from 990000 up; goal_list.lua and logic_list.lua learn the
/// new names.</item>
/// <item>DS3 aicommon files a ported script needs that Elden Ring lacks (DS3's enemy step, multi-attack and
/// keep-distance goals...) are added to Elden Ring's aicommon.luabnd, but only those that don't assign a global
/// Elden Ring's own common scripts assign: Elden Ring's common functions are never replaced, so its own enemies
/// can't change. A script that would replace one is left out and its character keeps the template's AI.</item>
/// </list>
/// What a script needs that can't come along (a function only another map's script defines, an engine goal Elden
/// Ring may not have) is listed in Work\reports\enemy-ai.tsv, with the engine names no Elden Ring common script uses.
/// Method (RULE 3): the file layout follows katalash's DSLuaDecompiler (HKS reader for DS3, Sekiro and Elden Ring)
/// and SoulsFormats' LUAGNL / LUAINFO; the per-goal binder layout is Elden Ring's own (300000_battle.luabnd).
/// </summary>
public sealed class AiPort
{
    public const string ThinkCall = "GetNpcThinkParamID";

    /// <summary>Script calls whose second argument (after the target) is a SpEffect ID.</summary>
    public static readonly string[] SpEffectCalls = ["HasSpecialEffectId", "AddObserveSpecialEffectAttribute", "DeleteObserveSpecialEffectAttribute"];
    public const string ObserveCall = "AddObserveSpecialEffectAttribute";
    /// <summary>Returns the SpEffect ID that woke an observing script; it is compared with the observed IDs.</summary>
    public const string InterruptCall = "GetSpecialEffectActivateInterruptType";

    /// <summary>
    /// The Elden Ring row of a DS3 SpEffect a script asks about, null for one the port has no row for (the script then keeps
    /// DS3's number). Null itself (the effect port is off): the scripts keep every number.
    /// </summary>
    public Func<int, int?>? SpEffectRow { get; set; }

    /// <summary>
    /// The row a script's SpEffect number stands for, whoever it asks about: Elden Ring's own of the same meaning
    /// (<see cref="ScriptMarks"/>: rolling, standing in water), the one the weapon, spell or item that gives it has
    /// (<see cref="SpEffectPort.ReadReport(PorterContext)"/>), or the enemy port's (<see cref="ChrEffects.SpEffectId"/>).
    /// </summary>
    /// <param name="ds3Has">Whether DS3's SpEffectParam has it.</param>
    /// <param name="items">What DS3's weapons, moves, spells and items give, DS3 ID to Elden Ring row.</param>
    public static int? RowOf(int ds3Id, Func<int, bool> ds3Has, IReadOnlyDictionary<int, int> items) =>
        !ds3Has(ds3Id) ? null
        : ScriptMarks.ErId(ds3Id) ?? (items.TryGetValue(ds3Id, out var item) ? item : ChrEffects.SpEffectId(ds3Id) is > 0 and var id ? id : null);

    public const string ReportFile = "enemy-ai.tsv";
    public const string CommonPath = "/script/aicommon.luabnd.dcx";
    /// <summary>Where goals and logics Elden Ring already uses the DS3 number of are moved to (six digits, as the binder names are).</summary>
    public const int FirstRemapped = 990000, LastRemapped = 999999;
    public const int ThinkOffset = 9000;

    public static string BattlePath(int goal) => $"/script/{goal:D6}_battle.luabnd.dcx";
    public static string LogicPath(int logic) => $"/script/{logic:D6}_logic.luabnd.dcx";

    /// <summary>One compiled script in one of DS3's luabnds.</summary>
    public sealed class Script
    {
        public required string Binder;
        public required BinderFile File;
        public required HksChunk Chunk;
        public string Leaf => ItemText.Leaf(File.Name);
        public HashSet<string> Assigns = new(StringComparer.Ordinal);
        public List<string> AssignOrder = [];
        public HashSet<string> Reads = new(StringComparer.Ordinal);
        /// <summary>The GOAL_ names the main chunk registers (RegisterTableGoal / REGISTER_GOAL*(GOAL_X, ...)).</summary>
        public List<string> Registers = [];
        /// <summary>
        /// The GOAL_ names this script gives a goal to: RegisterTableGoal(GOAL_X, ...), or goal functions / a .luainfo
        /// entry of its own. A REGISTER_GOAL_NO_SUB_GOAL(GOAL_X, true) alone only sets an option on a goal another
        /// script defines (DS3's SkeletonKingDefault_Battle.lua still names the Nameless King's goal that way).
        /// </summary>
        public HashSet<string> Defines = new(StringComparer.Ordinal);
        public List<LUAINFO.Goal> Info = [];
        public bool Common;
    }

    /// <summary>One ported NpcThinkParam row. Battle / Logic null: the template's stays.</summary>
    public sealed record Think(int Ds3Think, int ErThink, int? Battle, int? Logic, string Note);

    /// <summary>A ported character's AI: its rows, and the one its NpcParam rows and the F1 spawn list use.</summary>
    public sealed record ChrAi(int Ds3Chr, IReadOnlyList<Think> Rows, int Primary)
    {
        /// <summary>Whether Elden Ring's shared scripts were taught DS3's acts for a way that ends short (<see cref="PathActs"/>).</summary>
        public bool PathActs { get; init; }
    }

    // ---- Elden Ring ----
    private readonly BND4 _erCommon;
    private readonly DCX.CompressionInfo _compression;
    private readonly Func<string, bool> _erHas;
    private readonly HksChunk _erGoalList, _erLogicList;
    private readonly Dictionary<string, double> _erGoals, _erLogics;
    private readonly HashSet<int> _takenGoals = [], _takenLogics = [];
    private readonly HashSet<string> _erCommonGlobals = new(StringComparer.Ordinal);
    /// <summary>What Elden Ring's common scripts define when they load (main chunk assignments): the globals a port must not replace.</summary>
    private readonly HashSet<string> _erCommonDefs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HksChunk.Function> _erFunctions = new(StringComparer.Ordinal);
    /// <summary>Globals Elden Ring's common scripts assign in more than one file (per-file scratch such as GetWellSpace_Odds): reassigning them replaces nothing.</summary>
    private readonly HashSet<string> _erScratch = new(StringComparer.Ordinal) { "Goal" };
    private readonly HashSet<string> _erStrings = new(StringComparer.Ordinal);
    private readonly HashSet<string> _erLeaves = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Whole numbers Elden Ring's shared AI scripts name (aicommon files other than an enemy's own battle/logic).</summary>
    private readonly HashSet<int> _erCommonNumbers = [];
    private readonly LUAINFO? _erInfo;

    // ---- DS3 ----
    private readonly List<Script> _ds3 = [];
    private readonly Dictionary<string, double> _ds3Goals = new(StringComparer.Ordinal), _ds3Logics = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Script> _ds3Library = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ds3Assigned = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LUAINFO.Goal> _ds3CommonInfo = new(StringComparer.Ordinal);

    // ---- The port ----
    private readonly Dictionary<string, int> _newGoals = new(StringComparer.Ordinal), _newLogics = new(StringComparer.Ordinal);
    private readonly Dictionary<int, (int? Er, string Note)> _battles = [], _logics = [];
    private readonly List<Script> _libraries = [];
    private readonly HashSet<Script> _libraryTried = [];
    private readonly Dictionary<int, int> _libraryGoals = [];
    private readonly Dictionary<string, (Script Script, HksChunk.Function Function)> _ds3Functions = new(StringComparer.Ordinal);
    private readonly Dictionary<Script, List<(string Name, HksChunk.Function Function)>> _lifted = [];
    private readonly SortedDictionary<string, int> _renameRewrites = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _liftedNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _ds3Constants = new(StringComparer.Ordinal), _liftedConstants = new(StringComparer.Ordinal);
    /// <summary>The per-goal binders, made in <see cref="Finish"/> once every character's think rows are known.</summary>
    private readonly List<(string Path, Func<byte[]> Bytes)> _outputs = [];
    /// <summary>Each ported battle script: its per-goal binder's path and the (DS3, Elden Ring) goal numbers it registers.</summary>
    private readonly Dictionary<Script, (string Path, List<(int Ds3, int Er)> Ids)> _battleScripts = [];
    /// <summary>
    /// Battle scripts another ported script names the goal of (<see cref="ShareGoal"/>): they also go into aicommon,
    /// which is always loaded.
    /// </summary>
    private readonly HashSet<int> _sharedGoals = [];
    private readonly SortedSet<string> _sharedNotes = new(StringComparer.Ordinal);
    /// <summary>DS3 NpcThinkParam row -> its ported Elden Ring row, for the scripts that check which row they run under.</summary>
    private readonly Dictionary<int, int> _thinkIds = [];
    private readonly SortedDictionary<string, int> _thinkRewrites = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, int> _spEffectRewrites = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, int> _placeRewrites = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<int, int> _places = [];
    private readonly SortedSet<int> _spEffectIds = [], _itemEffectIds = [];
    private int _spEffectSkipped;

    /// <summary>The DS3 SpEffects the written scripts were pointed at the ported rows of: the params step ports their rows.</summary>
    public IReadOnlyCollection<int> SpEffectIds => _spEffectIds;
    public readonly List<string> Report = [];
    public readonly SortedDictionary<string, SortedSet<string>> Missing = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, SortedSet<string>> Unknown = new(StringComparer.Ordinal);

    public IReadOnlyList<Script> Libraries => _libraries;
    public IReadOnlyDictionary<string, int> NewGoals => _newGoals;
    public IReadOnlyDictionary<string, int> NewLogics => _newLogics;

    /// <summary>Whether Elden Ring's shared scripts know DS3's acts for a way that ends short (<see cref="PathActs"/>).</summary>
    private readonly bool _pathActs;

    private const int BackToChest = 11710;
    private readonly bool _mimicsReturn, _idles, _fights, _finds, _passed, _summonsStay, _reacts;
    private readonly List<string> _listedOnly = [];

    /// <param name="erCommon">Elden Ring's aicommon.luabnd.</param>
    /// <param name="erHas">Whether Elden Ring's archives hold this path (for free goal numbers).</param>
    /// <param name="ds3Binders">DS3's luabnds, aicommon first, then in the order a script is looked for.</param>
    /// <param name="erGoalsInUse">
    /// The battle goals Elden Ring's NpcThinkParam rows use: a goal script in aicommon no row uses (920090_battle.lua,
    /// which holds copies of DS3's hollow soldier functions) is never run, so replacing what it defines costs nothing.
    /// </param>
    public AiPort(BND4 erCommon, DCX.CompressionInfo compression, Func<string, bool> erHas, IEnumerable<(string Name, BND4 Bnd)> ds3Binders,
        IReadOnlySet<int>? erGoalsInUse = null)
    {
        _erCommon = erCommon;
        _compression = compression;
        _erHas = erHas;
        _erGoalList = HksChunk.Read(erCommon.Files.First(f => ItemText.Leaf(f.Name).Equals("goal_list.lua", StringComparison.OrdinalIgnoreCase)).Bytes);
        _erLogicList = HksChunk.Read(erCommon.Files.First(f => ItemText.Leaf(f.Name).Equals("logic_list.lua", StringComparison.OrdinalIgnoreCase)).Bytes);
        _erGoals = _erGoalList.NumericGlobals();
        _erLogics = _erLogicList.NumericGlobals();
        _takenGoals.UnionWith(_erGoals.Values.Select(v => (int)v));
        _takenLogics.UnionWith(_erLogics.Values.Select(v => (int)v));
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        // Elden Ring's shared scripts, taught what DS3's do. A rule that finds a script of another shape leaves it alone.
        bool[] Teach(string leaf, params Func<HksChunk, bool>[] rules)
        {
            if (erCommon.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals(leaf, StringComparison.OrdinalIgnoreCase)) is not { } file || !HksChunk.Is(file.Bytes))
                return new bool[rules.Length];
            var script = HksChunk.Read(file.Bytes);
            var before = LuaCheck.Refused(script).ToHashSet();
            var taught = rules.Select(rule => rule(script)).ToArray();
            // A file the game would refuse stays as Elden Ring ships it: without it none of its enemies would do anything.
            if (LuaCheck.Refused(script).FirstOrDefault(r => !before.Contains(r)) is { } refused)
            {
                _refused.Add($"{leaf}, left as it was: {refused}");
                return new bool[rules.Length];
            }
            if (taught.Contains(true))
                file.Bytes = script.Write();
            return taught;
        }
        var logic = Teach(PathActs.Leaf, PathActs.Patch, FightRules.Patch, FindStep.Patch, OnlyEldenRing.PatchLogic);
        (_pathActs, _fights, _finds) = (logic[0], logic[1], logic[2]);
        _passed = Teach(OnlyEldenRing.TopLeaf, OnlyEldenRing.PatchTop)[0] & Teach(OnlyEldenRing.CommonLogicLeaf, OnlyEldenRing.PatchOrders)[0] & logic[3];
        // Elden Ring's shared idle script still sends whoever carries DS3's 11710 back into its chest (a mimic: move 3020),
        // but its own row of that number is something else that nothing gives, so it is asked about the ported one.
        var idling = Teach(IdleActs.Leaf, idle => RenumberSpEffectIds(idle, id => id == BackToChest ? ChrEffects.SpEffectId(id) : null, null, out _) > 0, IdleActs.Patch);
        (_mimicsReturn, _idles) = (idling[0], idling[1]);
        _reacts = Teach(Reactions.Leaf, Reactions.Patch)[0];
        foreach (var f in erCommon.Files)
        {
            _erLeaves.Add(ItemText.Leaf(f.Name));
            if (ItemText.Leaf(f.Name) is var leaf && Regex.Match(leaf, @"^(\d{6})_(battle|logic)\.lua$") is { Success: true } m)
                (m.Groups[2].Value == "battle" ? _takenGoals : _takenLogics).Add(int.Parse(m.Groups[1].Value));
            if (!HksChunk.Is(f.Bytes))
                continue;
            var chunk = HksChunk.Read(f.Bytes);
            _erCommonGlobals.UnionWith(chunk.AssignedGlobals());
            if (!Regex.IsMatch(ItemText.Leaf(f.Name), @"^\d{6}_(battle|logic)\.lua$"))
                _erCommonNumbers.UnionWith(Numbers([chunk], 0, int.MaxValue));
            if (erGoalsInUse is not null && Regex.Match(ItemText.Leaf(f.Name), @"^(\d{6})_battle\.lua$") is { Success: true } unused
                && !erGoalsInUse.Contains(int.Parse(unused.Groups[1].Value)))
                continue;
            foreach (var g in chunk.DefinedGlobals())
            {
                _erCommonDefs.Add(g);
                counts[g] = counts.GetValueOrDefault(g) + 1;
            }
            foreach (var (name, fn) in chunk.GlobalFunctions())
                _erFunctions[name] = fn;
            _erStrings.UnionWith(chunk.Strings());
        }
        _erScratch.UnionWith(counts.Where(c => c.Value > 1).Select(c => c.Key));
        if (erCommon.Files.FirstOrDefault(f => f.Name.EndsWith(".luainfo", StringComparison.OrdinalIgnoreCase)) is { } info)
        {
            _erInfo = LUAINFO.Read(info.Bytes);
            _takenGoals.UnionWith(_erInfo.Goals.Select(g => g.ID));
        }

        var ds3All = ds3Binders.ToList();
        LastDefinitions(ds3All.Select(b => b.Bnd));
        foreach (var (name, bnd) in ds3All)
        {
            bool common = name.Contains("aicommon", StringComparison.OrdinalIgnoreCase);
            var goals = bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".luainfo", StringComparison.OrdinalIgnoreCase)) is { } i ? LUAINFO.Read(i.Bytes).Goals : [];
            foreach (var f in bnd.Files.OrderBy(f => f.ID))
            {
                if (!f.Name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) || !HksChunk.Is(f.Bytes))
                    continue;
                var s = new Script { Binder = name, File = f, Chunk = HksChunk.Read(f.Bytes), Common = common };
                foreach (var g in s.Chunk.AssignedGlobals())
                    if (s.Assigns.Add(g))
                        s.AssignOrder.Add(g);
                s.Reads.UnionWith(s.Chunk.ReadGlobals());
                s.Registers.AddRange(Registered(s.Chunk));
                s.Defines.UnionWith(Registered(s.Chunk, tablesOnly: true));
                s.Info.AddRange(goals.Where(g => Owns(s, g.Name)));
                _ds3.Add(s);
                _ds3Assigned.UnionWith(s.Assigns);
                foreach (var (fname, fn) in s.Chunk.GlobalFunctions())
                    _ds3Functions.TryAdd(fname, (s, fn));
                if (common)
                    foreach (var (cname, value) in Constants(s.Chunk))
                        _ds3Constants.TryAdd(cname, value);
                if (common)
                {
                    if (s.Leaf.Equals("goal_list.lua", StringComparison.OrdinalIgnoreCase))
                        foreach (var kv in s.Chunk.NumericGlobals()) _ds3Goals[kv.Key] = kv.Value;
                    else if (s.Leaf.Equals("logic_list.lua", StringComparison.OrdinalIgnoreCase))
                        foreach (var kv in s.Chunk.NumericGlobals()) _ds3Logics[kv.Key] = kv.Value;
                    if (!s.Leaf.EndsWith("_list.lua", StringComparison.OrdinalIgnoreCase))
                        foreach (var g in s.Assigns)
                            _ds3Library.TryAdd(g, s);
                }
            }
            if (common)
                foreach (var g in goals)
                    _ds3CommonInfo.TryAdd(g.Name, g);
        }
        // Goals written as functions (Name_Activate, Name_Update...) are registered by their .luainfo entry, not by a
        // call: the script that owns the entry registers every GOAL_ name with the entry's number.
        // The functions are named after the goal (GOAL_COMMON_ApproachTarget_AlwaysGuard: ApproachTarget_AlwaysGuard_Activate).
        var byValue = _ds3Goals.GroupBy(g => (int)g.Value).ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList());
        var byActivate = _ds3Goals.Keys.GroupBy(n => GoalStem(n) + "_Activate", StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        foreach (var s in _ds3)
            foreach (var name in s.Assigns.SelectMany(a => byActivate.GetValueOrDefault(a, [])))
            {
                s.Defines.Add(name);
                if (!s.Registers.Contains(name))
                    s.Registers.Add(name);
            }
        // Failing that, the entry's number (an entry's name can be shorter than the goal's: 2014 "ApproachTarget").
        var registered = _ds3.SelectMany(s => s.Registers).ToHashSet(StringComparer.Ordinal);
        foreach (var s in _ds3)
            foreach (var name in s.Info.Where(g => !g.LogicInterrupt).SelectMany(g => byValue.GetValueOrDefault(g.ID, [])))
                if (!registered.Contains(name) && !s.Registers.Contains(name))
                {
                    s.Registers.Add(name);
                    s.Defines.Add(name);
                }
        // The script that defines a goal is its library, before one that only names it in a REGISTER_GOAL_ option call.
        foreach (var s in _ds3.Where(s => s.Common))
            foreach (var name in s.Defines)
                _ds3Library.TryAdd(name, s);
        foreach (var s in _ds3.Where(s => s.Common))
            foreach (var name in s.Registers)
                _ds3Library.TryAdd(name, s);
        // DS3's own rule for summoned phantoms, beside Elden Ring's in the goal both games share.
        if (_ds3.FirstOrDefault(s => s.Common && SummonRules.Ds3Rule(s.Chunk) is not null) is { } summons && SummonRules.Ds3Rule(summons.Chunk) is { } rule
            && HksChunk.Liftable(summons.Chunk, rule) && Teach(SummonRules.Leaf, SummonRules.Patch)[0])
        {
            _summonsStay = true;
            LiftAs(SummonRules.Rule, summons, rule);
        }
    }

    /// <summary>The DS3 functions that another script of the same luabnd replaces, by script: "139010_battle.lua: SnakeAssasin139010_Act01".</summary>
    private readonly SortedSet<string> _replaced = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gives each DS3 script the functions its enemies really run in DS3.
    /// <para>DS3 loads every script of a map's luabnd into one place, in order, so when two define a function of the same
    /// name the last one counts for both. Elden Ring loads a goal's script alone, when an enemy needs it. The serpent-men of
    /// Archdragon Peak are the case: 139020_battle.lua is a copy of 139010_battle.lua made for the ones with axes, with other
    /// distances, combos and dodges, and its functions kept the names of the first. No enemy uses goal 139020, all of them run
    /// 139010 with the copy's functions; ported they ran the first's. The Greatwood's second script registers the first's
    /// after-attack goal 518005 the same way, and its version forgets to note that he has attacked.</para>
    /// Found by running all 524 of DS3's fight goals beside their ported copies (2026-12-25): the only two that differed.
    /// </summary>
    private void LastDefinitions(IEnumerable<BND4> binders)
    {
        static IEnumerable<((string Goal, string Name) Key, HksChunk.Function Function)> made(HksChunk chunk) =>
            chunk.GlobalFunctions().Select(f => (("", f.Key), f.Value)).Concat(chunk.TableGoals().Select(g => (g.Key, g.Value)));
        var files = binders.Select(b => b.Files.OrderBy(f => f.ID)
            .Where(f => f.Name.EndsWith("_battle.lua", StringComparison.OrdinalIgnoreCase) && HksChunk.Is(f.Bytes))
            .Select(f => (File: f, Leaf: ItemText.Leaf(f.Name), Chunk: HksChunk.Read(f.Bytes))).ToList()).ToList();
        // What each script's function is in each map that holds a rival of it. The Cathedral Evangelists' three scripts
        // are in another order in every map (one of them has a rule for one more enemy): no one order, so each keeps its own.
        var ends = new Dictionary<(string Leaf, string Goal, string Name), List<HksChunk.Function>>();
        foreach (var binder in files)
            foreach (var rivals in binder.SelectMany(s => made(s.Chunk).Select(m => (s.Leaf, m.Key, m.Function))).GroupBy(m => m.Key))
                if (rivals.DistinctBy(r => r.Leaf).Count() > 1)
                    foreach (var r in rivals.DistinctBy(r => r.Leaf))
                    {
                        var key = (r.Leaf, r.Key.Goal, r.Key.Name);
                        if (!ends.TryGetValue(key, out var list))
                            ends[key] = list = [];
                        list.Add(rivals.Last().Function);
                    }
        var last = ends.Where(e => e.Value.All(f => HksChunk.SameCode(f, e.Value[0]))).ToDictionary(e => e.Key, e => e.Value[0]);
        // Every copy of the script, whichever map's the port picks.
        foreach (var s in files.SelectMany(b => b))
        {
            bool changed = false;
            foreach (var (key, function) in made(s.Chunk).ToList())
                if (last.TryGetValue((s.Leaf, key.Goal, key.Name), out var with) && !HksChunk.SameCode(function, with) && s.Chunk.Replace(function, with))
                {
                    changed = true;
                    _replaced.Add($"{s.Leaf}: {(key.Goal.Length > 0 ? key.Goal + "." : "")}{key.Name}");
                }
            if (changed)
                s.File.Bytes = s.Chunk.Write();
        }
    }

    /// <summary>A DS3 function brought into aicommon under a name of the port's own, with what it needs.</summary>
    private void LiftAs(string name, Script from, HksChunk.Function function)
    {
        if (!_lifted.TryGetValue(from, out var list))
            _lifted[from] = list = [];
        list.Add((name, function));
        _liftedNames.Add(name);
        Needs(HksChunk.ReadGlobals(function), new HashSet<string>(StringComparer.Ordinal) { name },
            function.All().SelectMany(f => f.Constants).Select(c => c.AsString).OfType<string>(), $"{from.Leaf} ({name})", null);
    }

    /// <summary>
    /// Every whole number from <paramref name="min"/> to <paramref name="max"/> that DS3's AI scripts name (a numeric
    /// constant of any function of any script): the animation IDs the AI may ask for, among other numbers.
    /// </summary>
    public HashSet<int> NamedNumbers(int min, int max) => Numbers(_ds3.Select(s => s.Chunk), min, max);

    /// <summary>
    /// The whole numbers one DS3 character's AI may ask for (<see cref="ChrStandIns"/>): those named by the scripts of
    /// its own NpcThinkParam rows' battle goals and logics, by the non-common scripts those read globals from (one
    /// script's helper functions in another), by DS3's common AI files and by Elden Ring's shared AI scripts. Up to
    /// 1.0.851 every DS3 script's numbers counted for every enemy, which names nearly every attack ID (PR #381 left
    /// out 0-3 moves per enemy).
    /// </summary>
    public HashSet<int> AskableFor(int ds3Chr, PARAM ds3Think, int min, int max, IEnumerable<int>? borrowed = null)
    {
        var scripts = new HashSet<Script>(_ds3.Where(s => s.Common));
        var own = new List<Script>();
        foreach (var row in RowsOf(ds3Chr, ds3Think, borrowed))
        {
            int battle = IntCell(row, "battleGoalId"), logic = IntCell(row, "logicId");
            if (battle > 0)
            {
                var names = _ds3Goals.Where(g => (int)g.Value == battle).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
                if ((_ds3.FirstOrDefault(s => s.Defines.Any(names.Contains)) ?? _ds3.FirstOrDefault(s => s.Registers.Any(names.Contains))
                     ?? _ds3.FirstOrDefault(s => s.Leaf.Equals($"{battle:D6}_battle.lua", StringComparison.OrdinalIgnoreCase))) is { } b)
                    own.Add(b);
            }
            if (logic > 0 && (_ds3.FirstOrDefault(s => s.Leaf.Equals($"{logic:D6}_logic.lua", StringComparison.OrdinalIgnoreCase))
                              ?? _ds3.FirstOrDefault(s => s.Info.Any(g => g.ID == logic && g.LogicInterrupt))) is { } l)
                own.Add(l);
        }
        // A global many scripts assign (per-file scratch such as Goal) ties no script to another.
        var assigners = _ds3.SelectMany(s => s.Assigns).GroupBy(n => n, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var queue = new Queue<Script>(own.Where(scripts.Add));
        while (queue.Count > 0)
        {
            var s = queue.Dequeue();
            var reads = s.Reads.Where(r => assigners.GetValueOrDefault(r) is > 0 and <= 2).ToHashSet(StringComparer.Ordinal);
            foreach (var other in _ds3.Where(o => !scripts.Contains(o) && o.Assigns.Overlaps(reads)))
                if (scripts.Add(other))
                    queue.Enqueue(other);
        }
        var numbers = Numbers(scripts.Select(s => s.Chunk), min, max);
        numbers.UnionWith(_erCommonNumbers.Where(n => n >= min && n <= max));
        return numbers;
    }

    private static HashSet<int> Numbers(IEnumerable<HksChunk> chunks, int min, int max) =>
        chunks.SelectMany(c => c.Main.All()).SelectMany(f => f.Constants)
            .Where(k => k.AsNumber is double d && d >= min && d <= max && d == Math.Floor(d))
            .Select(k => (int)k.AsNumber!.Value).ToHashSet();

    /// <summary>Reads Elden Ring's aicommon and every DS3 luabnd from the archives (aicommon, DS3's maps m30-m51, then the rest).</summary>
    public static AiPort Create(GameArchives er, GameArchives ds3, PARAM? erThink)
    {
        var (bytes, compression) = er.ReadWithCompression(CommonPath);
        var erCommon = BND4.Read(bytes);
        var binders = ScriptPaths(ds3).OrderBy(BinderOrder).ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(p => (p, BND4.Read(ds3.Read(p)))).ToList();
        if (!binders.Any(b => b.p.Contains("aicommon", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("DS3's /script/aicommon.luabnd.dcx was not found");
        var inUse = erThink?.Rows.Select(r => IntCell(r, "battleGoalID")).Where(g => g > 0).ToHashSet();
        return new AiPort(erCommon, compression, er.Contains, binders, inUse);
    }

    /// <summary>aicommon first, DS3's own maps (m30-m51) next, test maps last.</summary>
    public static int BinderOrder(string path)
    {
        var leaf = ItemText.Leaf(path);
        if (leaf.StartsWith("aicommon", StringComparison.OrdinalIgnoreCase))
            return 0;
        return Regex.Match(leaf, @"^m(\d\d)_") is { Success: true } m && int.Parse(m.Groups[1].Value) is >= 30 and < 60 ? 1 : 2;
    }

    /// <summary>The GOAL_ globals a main chunk registers: a GETGLOBAL of a Register function followed by one of GOAL_X.</summary>
    public static IEnumerable<string> Registered(HksChunk chunk, bool tablesOnly = false)
    {
        var f = chunk.Main;
        string? last = null;
        foreach (var i in f.Instructions)
        {
            if (HksChunk.Op(i) != 5 || HksChunk.Bx(i) >= f.Constants.Count || f.Constants[HksChunk.Bx(i)].AsString is not { } name)
                continue;
            if (last is not null && name.StartsWith("GOAL_", StringComparison.Ordinal) &&
                (last.Equals("RegisterTableGoal", StringComparison.Ordinal) || (!tablesOnly && last.StartsWith("REGISTER_GOAL", StringComparison.Ordinal))))
                yield return name;
            last = name;
        }
    }

    /// <summary>The numbers a main chunk sets globals to (LOADK R, K(number); SETGLOBAL R, K(name)), as ai_define.lua does.</summary>
    public static IEnumerable<(string Name, double Value)> Constants(HksChunk chunk)
    {
        var f = chunk.Main;
        for (int i = 0; i + 1 < f.Instructions.Count; i++)
        {
            uint a = f.Instructions[i], b = f.Instructions[i + 1];
            if (HksChunk.Op(a) == 1 && HksChunk.Op(b) == 7 && HksChunk.A(a) == HksChunk.A(b) && HksChunk.Bx(a) < f.Constants.Count && HksChunk.Bx(b) < f.Constants.Count
                && f.Constants[HksChunk.Bx(a)].AsNumber is { } value && f.Constants[HksChunk.Bx(b)].AsString is { } name)
                yield return (name, value);
        }
    }

    /// <summary>Whether a .luainfo entry is this script's: it names a global the script assigns (a logic), or the stem of its goal functions.</summary>
    private static bool Owns(Script s, string infoName) =>
        s.Assigns.Contains(infoName) || s.Assigns.Contains(infoName + "_Activate") || s.Assigns.Contains(infoName + "_Update");

    /// <summary>The stem of a goal's function names: GOAL_COMMON_X and GOAL_X are X.</summary>
    public static string GoalStem(string goal) =>
        goal.StartsWith("GOAL_COMMON_", StringComparison.Ordinal) ? goal["GOAL_COMMON_".Length..]
        : goal.StartsWith("GOAL_", StringComparison.Ordinal) ? goal["GOAL_".Length..] : goal;

    // ---- One character ----

    /// <summary>
    /// The NpcThinkParam rows DS3's maps give a character that are neither its own (row / 100 = character) nor any
    /// other ported character's: row 0, DS3's row without a battle goal (Rosaria's Fingers as grubs, the naked hollow of
    /// Firelink Shrine, the Stray Demon that only heats up, Filianore as a husk: 7 placements), and the Undead dogs'
    /// 202201 on two Irithyll dogs. Up to the full build b1224c such a placement took the character's first row, so the
    /// ones DS3 leaves idle attacked. A row that is another ported character's is found with that one (ChrMap.ThinkAny).
    /// </summary>
    public static List<int> Borrowed(int ds3Chr, IEnumerable<int> placed, IReadOnlySet<int> portedChrs, PARAM ds3Think) =>
        placed.Where(id => id >= 0 && id / 100 != ds3Chr && (id == 0 || !portedChrs.Contains(id / 100)) && ds3Think[id] is not null).Distinct().Order().ToList();

    private static List<PARAM.Row> RowsOf(int ds3Chr, PARAM ds3Think, IEnumerable<int>? borrowed) =>
        ds3Think.Rows.Where(r => r.ID / 100 == ds3Chr).OrderBy(r => r.ID)
            .Concat((borrowed ?? []).Select(id => ds3Think[id]).OfType<PARAM.Row>().Where(r => r.ID / 100 != ds3Chr)).ToList();

    /// <summary>
    /// The AI of one fully ported character: a row for each of DS3's NpcThinkParam rows of the character, with the
    /// goal and logic scripts ported (once each, however many characters share them). <paramref name="thinkTaken"/>
    /// says whether Elden Ring's NpcThinkParam already has a row ID. <paramref name="borrowed"/>: rows of no ported
    /// character that DS3's maps give this one (<see cref="Borrowed"/>), numbered after its own.
    /// </summary>
    public ChrAi? Port(int ds3Chr, int newChr, string name, PARAM ds3Think, Func<int, bool> thinkTaken, IEnumerable<int>? borrowed = null)
    {
        var rows = new List<Think>();
        int lent = 0;
        foreach (var row in RowsOf(ds3Chr, ds3Think, borrowed))
        {
            int erThink = newChr * 10000 + ThinkOffset + (row.ID / 100 == ds3Chr ? row.ID % 100 : 100 + lent++);
            if (thinkTaken(erThink))
            {
                Report.Add(Line(ds3Chr, name, row.ID, -1, "-", "-", "Elden Ring already has NpcThinkParam " + erThink));
                continue;
            }
            // Row 0 is every idle character's: a script that names 0 means no row.
            if (row.ID > 0)
                _thinkIds.TryAdd(row.ID, erThink);
            int battle = IntCell(row, "battleGoalId"), logic = IntCell(row, "logicId");
            var (erBattle, battleNote) = battle > 0 ? PortBattle(battle) : (battle, "");
            // A goal no DS3 script defines did nothing in DS3 either (the rows numbered x50/x90/x98/x99 that map
            // scripts switch to): no battle goal (Elden Ring's -1), not the template's Elden Ring battle AI, which
            // up to 1.0.6xx ran on 29 DS3 think rows and asked the DS3 body for the template's attacks.
            if (erBattle is null && battleNote.StartsWith(NoScriptNote, StringComparison.Ordinal))
            {
                erBattle = NoBattleGoal;
                battleNote += ": no battle goal, as in DS3";
            }
            var (erLogic, logicNote) = logic > 0 ? PortLogic(logic) : (logic, "");
            var note = string.Join("; ", new[] { battleNote, logicNote }.Where(n => n.Length > 0));
            rows.Add(new Think(row.ID, erThink, erBattle, erLogic, note));
            Report.Add(Line(ds3Chr, name, row.ID, erThink, $"{battle}->{erBattle?.ToString() ?? "template"}", $"{logic}->{erLogic?.ToString() ?? "template"}", note));
        }
        if (rows.Count == 0)
            return null;
        var primary = rows.FirstOrDefault(r => r.Battle is > 0) ?? rows[0];
        return new ChrAi(ds3Chr, rows, primary.ErThink) { PathActs = _pathActs };
    }

    private static string Line(int chr, string name, int ds3Think, int erThink, string battle, string logic, string note) =>
        string.Join('\t', $"c{chr:D4}", name.Replace('\t', ' '), ds3Think, erThink, battle, logic, note);

    private const string NoScriptNote = "no DS3 script registers goal";

    /// <summary>Elden Ring's "no battle goal" (Paramdex default of NpcThinkParam.battleGoalID).</summary>
    public const int NoBattleGoal = -1;

    /// <summary>A DS3 battle goal in Elden Ring: its new number, or null with the reason (the template's stays).</summary>
    public (int? Er, string Note) PortBattle(int ds3Goal)
    {
        if (_battles.TryGetValue(ds3Goal, out var done))
            return done;
        var result = PortBattleUncached(ds3Goal);
        _battles[ds3Goal] = result;
        return result;
    }

    private (int? Er, string Note) PortBattleUncached(int ds3Goal)
    {
        var names = _ds3Goals.Where(g => (int)g.Value == ds3Goal).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        // The script that defines the goal, not the first that names it: DS3's aicommon SkeletonKingDefault_Battle.lua
        // (High Lord Wolnir) calls REGISTER_GOAL_NO_SUB_GOAL on the Nameless King's goal 501000 and was taken for its
        // script, so the Nameless King had no goal and stood still (1.0.735 playtest, 2026-11-28).
        var script = _ds3.FirstOrDefault(s => s.Defines.Any(names.Contains))
                     ?? _ds3.FirstOrDefault(s => s.Registers.Any(names.Contains))
                     ?? _ds3.FirstOrDefault(s => s.Leaf.Equals($"{ds3Goal:D6}_battle.lua", StringComparison.OrdinalIgnoreCase));
        if (script is null)
            return (null, $"{NoScriptNote} {ds3Goal}");
        // Elden Ring has this very goal (same name, same number, its own script): use Elden Ring's.
        var mine = script.Registers.Where(names.Contains).ToList();
        if (mine.Count > 0 && mine.All(n => _erGoals.TryGetValue(n, out var v) && (int)v == ds3Goal)
            && (_erHas(BattlePath(ds3Goal)) || _erLeaves.Contains($"{ds3Goal:D6}_battle.lua")))
            return (ds3Goal, "Elden Ring's goal of the same name");
        if (Clash(script) is { } clash)
            return (null, $"{script.Leaf} would replace Elden Ring's {clash}");
        var registered = Allocate(script, out var conflict);
        if (conflict is not null)
            return (null, conflict);
        int er = mine.Count > 0 && registered.TryGetValue(mine[0], out var v2) ? v2 : AllocateGoal(ds3Goal);
        Needs(script);
        var ids = registered.Select(r => ((int)_ds3Goals[r.Key], r.Value)).Append((ds3Goal, er)).ToList();
        _battleScripts[script] = (BattlePath(er), ids);
        _outputs.Add((BattlePath(er), () => MakeBinder(script, BattlePath(er), $"{er:D6}_battle", ids)));
        return (er, er == ds3Goal ? "" : $"goal {ds3Goal} is {er} in Elden Ring");
    }

    /// <summary>A DS3 logic in Elden Ring: its new number, or null with the reason (the template's stays).</summary>
    public (int? Er, string Note) PortLogic(int ds3Logic)
    {
        if (_logics.TryGetValue(ds3Logic, out var done))
            return done;
        var result = PortLogicUncached(ds3Logic);
        _logics[ds3Logic] = result;
        return result;
    }

    private (int? Er, string Note) PortLogicUncached(int ds3Logic)
    {
        var name = _ds3Logics.FirstOrDefault(l => (int)l.Value == ds3Logic).Key;
        // Elden Ring's list still names logics it has no script for: DS3's Massive Giant Slaves (302100, the two in the
        // Cathedral of the Deep) were left to one, had no logic at all and only stood there. Those are DS3's to bring.
        bool listed = name is not null && _erLogics.TryGetValue(name, out var same) && (int)same == ds3Logic,
            scripted = _erHas(LogicPath(ds3Logic)) || _erLeaves.Contains($"{ds3Logic:D6}_logic.lua");
        if (listed && scripted)
            return (ds3Logic, "");
        var script = _ds3.FirstOrDefault(s => s.Leaf.Equals($"{ds3Logic:D6}_logic.lua", StringComparison.OrdinalIgnoreCase))
                     ?? _ds3.FirstOrDefault(s => s.Info.Any(g => g.ID == ds3Logic && g.LogicInterrupt));
        if (script is null)
            return (null, $"no DS3 script for logic {ds3Logic}");
        if (Clash(script) is { } clash)
            return (null, $"{script.Leaf} would replace Elden Ring's {clash}");
        if (name is not null && _erLogics.ContainsKey(name) && !listed)
            return (null, $"Elden Ring's {name} is another logic");
        int er = ds3Logic;
        if (listed)
            _listedOnly.Add($"{name}={er}");
        else if (_takenLogics.Contains(er) || _erHas(LogicPath(er)))
            er = Enumerable.Range(FirstRemapped, LastRemapped - FirstRemapped + 1).First(n => !_takenLogics.Contains(n) && !_erHas(LogicPath(n)));
        _takenLogics.Add(er);
        if (name is not null && !listed)
            _newLogics[name] = er;
        Needs(script);
        if (script.Reads.Contains(OwnLogic.Shared) && OwnLogic.Calls.All(_erFunctions.ContainsKey))
        {
            _ownLogics.Add(script.Leaf);
            _liftedNames.Add(OwnLogic.Name);
        }
        _outputs.Add((LogicPath(er), () => MakeBinder(script, LogicPath(er), $"{er:D6}_logic", [(ds3Logic, er)])));
        return (er, er == ds3Logic ? "" : $"logic {ds3Logic} is {er} in Elden Ring");
    }

    /// <summary>
    /// The first global the script assigns that one of Elden Ring's common scripts defines when it loads, unless it is
    /// per-file scratch (defined by several of them) or the script defines it as the very same function (Elden Ring
    /// kept a few DS3 functions, such as the hollow soldiers' MoujaSoldier110000_Act15 in its 920090_battle.lua).
    /// </summary>
    private string? Clash(Script s)
    {
        var mine = s.Chunk.GlobalFunctions();
        return s.AssignOrder.FirstOrDefault(g => _erCommonDefs.Contains(g) && !_erScratch.Contains(g)
            && !(mine.TryGetValue(g, out var f) && _erFunctions.TryGetValue(g, out var e) && HksChunk.SameCode(f, e)));
    }

    /// <summary>
    /// Numbers for the goals a script registers: Elden Ring's where it has the same name and number, DS3's where Elden
    /// Ring leaves it free, else a free one. A name Elden Ring gives another number is a conflict (re-registering it
    /// would take the goal from Elden Ring's own enemies).
    /// </summary>
    private Dictionary<string, int> Allocate(Script s, out string? conflict)
    {
        conflict = null;
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in s.Registers.Distinct())
        {
            if (!_ds3Goals.TryGetValue(name, out var ds3Value))
                continue;
            if (_erGoals.TryGetValue(name, out var erValue))
            {
                if ((int)erValue != (int)ds3Value)
                {
                    conflict = $"{s.Leaf} registers {name}, which is goal {(int)erValue} in Elden Ring and {(int)ds3Value} in DS3";
                    return result;
                }
                result[name] = (int)erValue;
                continue;
            }
            if (!_newGoals.TryGetValue(name, out var v))
                _newGoals[name] = v = AllocateGoal((int)ds3Value);
            result[name] = v;
        }
        return result;
    }

    private int AllocateGoal(int ds3Value)
    {
        int v = ds3Value;
        if (_takenGoals.Contains(v) || _erHas(BattlePath(v)))
            v = Enumerable.Range(FirstRemapped, LastRemapped - FirstRemapped + 1).First(n => !_takenGoals.Contains(n) && !_erHas(BattlePath(n)));
        _takenGoals.Add(v);
        return v;
    }

    /// <summary>
    /// What a ported script reads that Elden Ring doesn't define: DS3 common files that can come along are added to
    /// aicommon (and what they read in turn), goal and logic numbers to the lists, the rest goes in the report.
    /// </summary>
    private void Needs(Script s) => Needs(s.Reads, s.Assigns, s.Chunk.Strings(), s.Leaf, s);

    private void Needs(IEnumerable<string> reads, IReadOnlySet<string> own, IEnumerable<string> strings, string by, Script? self)
    {
        foreach (var g in reads.Order(StringComparer.Ordinal))
        {
            // A goal another DS3 script defines (Friede's phase-3 logic picks her phase-1 goal): that script must be
            // loaded whoever runs this one (ShareGoal).
            if (self is not null && g.StartsWith("GOAL_", StringComparison.Ordinal) && !self.Defines.Contains(g) && !self.Registers.Contains(g)
                && _ds3Goals.TryGetValue(g, out var named)
                && _ds3.FirstOrDefault(d => !d.Common && d != self && d.Defines.Contains(g)) is { } definer)
                ShareGoal(definer, (int)named, g, self.Leaf);
            // ... or that one of DS3's common scripts defines (the bow goal of the knights of Lothric Castle). The number
            // alone, which every script that names it can read, isn't the goal.
            else if (self is not null && !_erGoals.ContainsKey(g) && _ds3Library.TryGetValue(g, out var common) && common != self && common.Defines.Contains(g) && !self.Defines.Contains(g))
                AddLibrary(common);
            if (!own.Contains(g) && Differs(g) && LiftRenamed(g))
                continue;
            if (own.Contains(g) || Defined(g))
                continue;
            if (_ds3Library.TryGetValue(g, out var lib) && lib != self && AddLibrary(lib))
                continue;
            if (_ds3Goals.TryGetValue(g, out var goal))
            {
                // A goal no DS3 script registers is the engine's own (C++): it keeps its number or doesn't exist.
                if (!_takenGoals.Contains((int)goal))
                {
                    _newGoals[g] = (int)goal;
                    _takenGoals.Add((int)goal);
                    Note(Unknown, $"engine goal {g} ({(int)goal})", by);
                }
                else
                    Note(Missing, $"{g} (DS3 goal {(int)goal}, a number Elden Ring uses for another goal)", by);
                continue;
            }
            if (_ds3Logics.TryGetValue(g, out var logic) && !_takenLogics.Contains((int)logic))
            {
                _newLogics[g] = (int)logic;
                _takenLogics.Add((int)logic);
                continue;
            }
            if (Lift(g))
                continue;
            if (_ds3Assigned.Contains(g))
                Note(Missing, g + (_ds3Library.TryGetValue(g, out var l) ? $" (in DS3's {l.Leaf}, {WhyNot(l)})" : " (only another DS3 script defines it)"), by);
        }
        foreach (var name in strings.Distinct())
            if (EngineCalls.TryGetValue(name, out var engineCall))
            {
                _engineCalls.Add(name);
                _liftedNames.Add(engineCall);
            }
            else if (name == PersonMoves.Leap)
                _liftedNames.Add(PersonMoves.Function);
            else if (Regex.IsMatch(name, "^[A-Z][A-Za-z0-9_]{3,}$") && !_erStrings.Contains(name) && !_ds3Assigned.Contains(name) && !Defined(name)
                && !name.StartsWith("GOAL_", StringComparison.Ordinal))
                Note(Unknown, name, by);
    }

    /// <summary>
    /// A function a ported script calls that only a file that can't come along defines (DS3's common_func.lua would
    /// replace Elden Ring's functions of the same names): the function alone, lifted into a file of its own
    /// (<see cref="HksChunk.Lifted"/>), with what it needs in turn.
    /// </summary>
    private bool Lift(string name)
    {
        if (_ds3Constants.TryGetValue(name, out var constant))
        {
            _liftedConstants[name] = constant;
            _liftedNames.Add(name);
            return true;
        }
        if (!_ds3Functions.TryGetValue(name, out var found) || !HksChunk.Liftable(found.Script.Chunk, found.Function))
            return false;
        if (!_lifted.TryGetValue(found.Script, out var list))
            _lifted[found.Script] = list = [];
        list.Add((name, found.Function));
        _liftedNames.Add(name);
        Needs(HksChunk.ReadGlobals(found.Function), new HashSet<string>(StringComparer.Ordinal) { name },
            found.Function.All().SelectMany(f => f.Constants).Select(c => c.AsString).OfType<string>(), $"{found.Script.Leaf} ({name})", null);
        return true;
    }

    /// <summary>
    /// The engine calls (methods of the AI object, not Lua functions) DS3's program has and Elden Ring's lacks, with a
    /// function that does the same through calls Elden Ring has. A script calling one stopped at it with an error, so the
    /// enemy picked no act: the wolves of Ariandel (604000) ask <c>IsLockOnTarget(TARGET_ENE_0, TARGET_SELF)</c> whenever
    /// their target is 8 to 20 m away, to circle a player who has them locked on. Found by looking up every method both
    /// games' AI scripts call in both programs (2026-12-24): it is the only one an enemy reaches (IsLanding and
    /// ChangeMoveAnimParam are in scripts no DS3 NpcThinkParam row names).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> EngineCalls = new Dictionary<string, string> { ["IsLockOnTarget"] = Ds3Prefix + "IsLockOnTarget" };

    /// <summary>
    /// The engine calls both programs have but Elden Ring's takes one value more of: the values DS3's scripts give and the
    /// number to add. Elden Ring checks the count first (the call object's own +0x2f1af0, 2.7.2: "is it 2?") and refuses
    /// the call otherwise, so the script stopped there: <c>ai:ChangeEquipItem(slot)</c>, with which 55 of DS3's people's
    /// scripts take an item in hand before the use input, never drank Estus, threw a knife or cast Halflight's spears.
    /// Elden Ring's own use_item.lua adds ITEM_SLOTTYPE_SHORTCUT (0, the quick items; 1 is the pouch). Found by comparing
    /// the count of every call in DS3's AI scripts with the counts both programs register (2026-12-24); the only other
    /// one, CheckDoesExistPath, is in four shared scripts Elden Ring has its own copies of.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (int Given, double Added)> LongerCalls =
        new Dictionary<string, (int, double)> { ["ChangeEquipItem"] = (1, 0) };

    /// <summary>
    /// DS3's gestures by number and Elden Ring's gesture of the same name or meaning. A person's script asks for a gesture
    /// with NPC_ATK_GestureNN, and in both games NN is the gesture's item less 9000, but the lists differ: DS3's 0 beckons and
    /// 3 bows, Elden Ring's 0 bows and 3 curtsies, so the 49 people whose scripts gesture bowed where they beckon the player on and
    /// curtsied where they bow. These are all the gestures DS3's people use (the names of both lists: Paramdex).
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int> Gestures = new Dictionary<int, int>
    {
        [0] = 14,   // Beckon
        [3] = 0,    // Bow
        [4] = 27,   // Jump for joy
        [8] = 12,   // Point up: Point Upwards
        [15] = 6,   // Welcome: Warm Welcome
        [16] = 28,  // Joy: Triumphant Delight
        [18] = 28,  // Rejoice: the same
    };

    private static readonly IReadOnlyDictionary<string, string> GestureNames =
        Gestures.ToDictionary(g => $"NPC_ATK_Gesture{g.Key:00}", g => $"NPC_ATK_Gesture{g.Value:00}", StringComparer.Ordinal);

    /// <summary>The ported logics that hand over to Elden Ring's shared one, by way of <see cref="OwnLogic"/>'s function.</summary>
    private readonly SortedSet<string> _ownLogics = new(StringComparer.OrdinalIgnoreCase);

    private readonly SortedDictionary<string, int> _gestureRewrites = new(StringComparer.OrdinalIgnoreCase);

    private readonly SortedDictionary<string, int> _longerCallRewrites = new(StringComparer.OrdinalIgnoreCase);
    private int _longerCallsLeft;

    /// <summary>People's leaping attacks (<see cref="PersonMoves"/>).</summary>
    private readonly SortedDictionary<string, int> _leapRewrites = new(StringComparer.OrdinalIgnoreCase);
    private int _leapsLeft;

    /// <summary>The engine calls of <see cref="EngineCalls"/> ported scripts make.</summary>
    private readonly SortedSet<string> _engineCalls = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _engineCallRewrites = new(StringComparer.OrdinalIgnoreCase);
    private int _engineCallsLeft;

    /// <summary>
    /// <code>function Ds3_IsLockOnTarget(ai, looker) return ai:IsInsideTargetEx(TARGET_SELF, looker, AI_DIR_TYPE_F, 45, 30) end</code>
    /// A player who has an enemy locked on faces it: the enemy is in the 45 degrees in front of the player, within lock
    /// distance. The only thing not told apart is a player who looks straight at the enemy without locking on.
    /// </summary>
    public static HksChunk.Function LockedOn(HksChunk.Function like)
    {
        const uint self = 11, call = 25, ret = 27;
        static uint reg(int a) => (uint)a << 24;
        var f = new HksChunk.Function
        {
            Constants = [HksChunk.Constant.Text("IsInsideTargetEx"), HksChunk.Constant.Text("TARGET_SELF"), HksChunk.Constant.Text("AI_DIR_TYPE_F"),
                HksChunk.Constant.Number(45), HksChunk.Constant.Number(30)],
            Instructions =
            [
                self | reg(2) | ((uint)MaxStack << 6),             // R2, R3 = ai.IsInsideTargetEx, ai (R0)
                OpGetGlobal | reg(4) | (1u << 6),
                reg(5) | (1u << 15),                               // R5 = looker (R1)
                OpGetGlobal | reg(6) | (2u << 6),
                HksChunk.LoadK(3) | reg(7),
                HksChunk.LoadK(4) | reg(8),
                call | reg(2) | (7u << 15) | (2u << 6),
                ret | reg(2) | (2u << 15),
                HksChunk.Return,
            ],
            Name = like.Name, Fixed = (byte[])like.Fixed.Clone(),
        };
        (f.Fixed[4], f.Fixed[5], f.Fixed[6], f.Fixed[7]) = (0, 2, 0, 9);   // no upvalues, two parameters, no "...", nine registers
        return f;
    }

    /// <summary>The prefix a DS3 common function gets when it comes along beside Elden Ring's different one.</summary>
    public const string Ds3Prefix = "Ds3_";

    /// <summary>DS3 common functions ported scripts use under a name of their own (DS3 name -> new name).</summary>
    private readonly SortedDictionary<string, string> _ds3Renamed = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, string> Ds3Renamed => _ds3Renamed;

    /// <summary>
    /// Whether both games' common files define <paramref name="g"/> as a function, with different code. Ported DS3
    /// scripts then called Elden Ring's, written for Elden Ring's scripts. DS3's Common_Battle_Activate takes the act
    /// functions its scripts wrapped with DS3's REGIST_FUNC; Elden Ring's wraps them itself (REGIST_FUNC, errorAct), so a
    /// DS3 boss script picked no act and the boss stood still in plain view: Sister Friede (602000 -> 990057) fought at
    /// once with only her battle goal swapped for Gundyr's (2026-11-27, 1.0.706), whose script doesn't call it.
    /// </summary>
    private bool Differs(string g) =>
        !_erScratch.Contains(g) && _erFunctions.TryGetValue(g, out var er) && _ds3Functions.TryGetValue(g, out var ds3)
        && !HksChunk.SameCode(ds3.Function, er);

    /// <summary>
    /// DS3's function <paramref name="name"/>, lifted out under <see cref="Ds3Prefix"/> + name; ported scripts read that
    /// name instead (<see cref="Renumbered"/>). False when it can't be lifted (an upvalue that isn't a file constant):
    /// Elden Ring's stays, and the report's missing list says so.
    /// The two that mattered most have an upvalue: DS3's common_battle_func.lua starts with "local MAX = 99", and its
    /// Common_Battle_Activate and Common_Clear_Param read acts 1-99 through it. Until 2026-11-27 they couldn't be lifted,
    /// so ported scripts kept Elden Ring's, which only looks at acts 1-50: Friede's opening act is 70 (her side steps
    /// 76-89), so her chance total was 0, no act ran and she stood still (#322 renamed nothing for that reason).
    /// </summary>
    private bool LiftRenamed(string name)
    {
        if (_ds3Renamed.ContainsKey(name))
            return true;
        var found = _ds3Functions[name];
        if (!HksChunk.Liftable(found.Script.Chunk, found.Function))
        {
            Note(Missing, $"{name} (DS3's differs from Elden Ring's but uses upvalues that can't be lifted; Elden Ring's stays)", found.Script.Leaf);
            return false;
        }
        var renamed = Ds3Prefix + name;
        _ds3Renamed[name] = renamed;
        LiftAs(renamed, found.Script, found.Function);
        return true;
    }

    /// <summary>
    /// A battle goal one ported script names while another DS3 script defines it: that script also goes into aicommon
    /// (its own binder stays, for the think rows that name it; loading it twice only registers the same goal again).
    /// <para>DS3 loads a map's whole luabnd, so any script there can switch to any goal in it. Elden Ring loads a goal's
    /// own binder (/script/NNNNNN_battle.luabnd) only for the think rows that name it; none of its 70 logics switches
    /// to a goal of another binder, and the goals it keeps available to everyone are the 128 in aicommon (checked on
    /// vanilla files, 2026-12-06). Sister Friede's phase-2/3 think row (DS3 602001) runs logic 602010, which picks
    /// her phase-1 goal 602000 once 20001/20002 give her 13139: "if HasSpecialEffectId(13139) then
    /// AddTopGoal(GOAL_BossDaughter_602000_Battle)". Only phase-1 Friede's row named 602000 (990057 in the port), and
    /// she is disabled at the phase-2 start, so phase-3 Friede stood still in her idle with a full Blackflame bar
    /// (1.0.961, R6). Every such goal, for every enemy, now loads with aicommon.</para>
    /// <para>DS3 ships 602000_battle.lua twice, in m45_00_00_00.luabnd and in aicommon.luabnd. Up to 1.0.973 the check
    /// took the first script defining the goal, the aicommon copy, and skipped it as a common file, so #443 never
    /// shared Friede's goal (enemy-ai.tsv listed 4 shared goals, none hers). The check now looks for a non-common copy,
    /// and the shared binders are found by goal number, whichever copy PortBattle ported.</para>
    /// </summary>
    private void ShareGoal(Script definer, int ds3Goal, string goal, string by)
    {
        _sharedNotes.Add($"{goal} ({definer.Leaf}, named by {by})");
        if (_sharedGoals.Add(ds3Goal))
            PortBattle(ds3Goal);
    }

    private string WhyNot(Script lib) =>
        _erLeaves.Contains(lib.Leaf) ? "a file name Elden Ring's aicommon has"
        : Clash(lib) is { } clash ? $"which would replace Elden Ring's {clash}"
        : "which registers a goal Elden Ring numbers otherwise";

    private bool Defined(string g) =>
        _erCommonGlobals.Contains(g) || _erGoals.ContainsKey(g) || _erLogics.ContainsKey(g) || _newGoals.ContainsKey(g) || _newLogics.ContainsKey(g)
        || _liftedNames.Contains(g) || _libraries.Any(l => l.Assigns.Contains(g));

    private static void Note(SortedDictionary<string, SortedSet<string>> into, string what, string by)
    {
        if (!into.TryGetValue(what, out var set))
            into[what] = set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        set.Add(by);
    }

    /// <summary>Adds a DS3 common file to Elden Ring's aicommon, if it replaces nothing of Elden Ring's.</summary>
    private bool AddLibrary(Script lib)
    {
        if (_libraries.Contains(lib))
            return true;
        if (!_libraryTried.Add(lib) || _erLeaves.Contains(lib.Leaf) || Clash(lib) is not null)
            return false;
        var registered = Allocate(lib, out var conflict);
        if (conflict is not null)
        {
            Note(Missing, conflict, lib.Leaf);
            return false;
        }
        foreach (var name in lib.Registers)
            if (_ds3Goals.TryGetValue(name, out var d) && registered.TryGetValue(name, out var e))
                _libraryGoals[(int)d] = e;
        _libraries.Add(lib);
        Needs(lib);
        return true;
    }

    /// <summary>A per-goal binder as Elden Ring ships them: the script (ID 1000), its .luagnl and, if it has any, its .luainfo entries.</summary>
    private byte[] MakeBinder(Script s, string path, string stem, IEnumerable<(int Ds3, int Er)> ids)
    {
        var map = ids.GroupBy(i => i.Ds3).ToDictionary(g => g.Key, g => g.First().Er);
        string dir = $@"N:\GR\data\INTERROOT_win64\script\ai\out\each\{stem}\{stem}";
        var bnd = NewBinder();
        bnd.Files.Add(Flagged(path, bnd, new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 1000, dir + ".lua", Checked(Renumbered(s.File.Bytes, s.Leaf), s.Leaf))));
        var gnl = new LUAGNL(false, true);
        gnl.Globals.AddRange(s.AssignOrder);
        bnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 1000000, dir + ".luagnl", gnl.Write()));
        if (s.Info.Count > 0)
        {
            var info = new LUAINFO(false, true);
            info.Goals.AddRange(s.Info.Select(g => new LUAINFO.Goal(map.GetValueOrDefault(g.ID, g.ID), g.Name, g.BattleInterrupt, g.LogicInterrupt, g.LogicInterruptName)));
            bnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 1000001, dir + ".luainfo", info.Write()));
        }
        return Compress(bnd.Write());
    }

    /// <summary>The written scripts that name event flags of DS3's maps, which have no Elden Ring number yet.</summary>
    private readonly List<(string Path, BND4 Binder, BinderFile Script)> _flagged = [];

    private BinderFile Flagged(string path, BND4 binder, BinderFile script)
    {
        if (HksChunk.Is(script.Bytes) && MapNumbers.FlagsOf(HksChunk.Read(script.Bytes)).Count > 0)
            _flagged.Add((path, binder, script));
        return script;
    }

    /// <summary>
    /// The binders of <see cref="Finish"/> whose scripts name DS3's event flags, again, with the numbers the converted map
    /// scripts use for them (<paramref name="move"/>; <paramref name="found"/> gets them). The maps' step calls it once those
    /// are settled (<see cref="Maps.MapEvents.EnemyFlags"/>).
    /// </summary>
    public List<(string Path, byte[] Bytes)> WithFlags(Func<int, int> move, IDictionary<int, int> found)
    {
        foreach (var (_, _, script) in _flagged)
        {
            var chunk = HksChunk.Read(script.Bytes);
            if (MapNumbers.RenumberFlags(chunk, move, found) > 0)
                script.Bytes = chunk.Write();
        }
        var changed = _flagged.GroupBy(f => f.Path).Select(g => (g.Key, Compress(g.First().Binder.Write()))).ToList();
        _flagged.Clear();
        return changed;
    }

    /// <summary>The Elden Ring row a DS3 person's think row stands on, for the scripts that ask which row they run under.</summary>
    public void PersonThink(int ds3Think, int erThink) => _thinkIds.TryAdd(ds3Think, erThink);

    /// <summary>
    /// A compiled script with the DS3 think rows, SpEffects and places
    /// it names renumbered to the ported ones; the same bytes when none.
    /// </summary>
    private byte[] Renumbered(byte[] bytes, string leaf)
    {
        bool thinks = _thinkIds.Count > 0;
        if (!HksChunk.Is(bytes))
            return bytes;
        var chunk = HksChunk.Read(bytes);
        int r = chunk.RenameGlobalReads(_ds3Renamed);
        if (r > 0)
            _renameRewrites[leaf] = r;
        int o = _ownLogics.Contains(leaf) ? chunk.RenameGlobalReads(new Dictionary<string, string> { [OwnLogic.Shared] = OwnLogic.Name }) : 0;
        int b = chunk.RenameGlobalReads(GestureNames);
        if (b > 0)
            _gestureRewrites[leaf] = b;
        int e = chunk.ReplaceMethodCalls(EngineCalls, out int left);
        _engineCallsLeft += left;
        if (e > 0)
            _engineCallRewrites[leaf] = e;
        int g = chunk.AddArguments(LongerCalls, out int refused);
        _longerCallsLeft += refused;
        if (g > 0)
            _longerCallRewrites[leaf] = g;
        int l = PersonMoves.Rewrite(chunk, out int otherwise);
        _leapsLeft += otherwise;
        if (l > 0)
            _leapRewrites[leaf] = l;
        int n = thinks ? RenumberThinkIds(chunk, _thinkIds) : 0;
        if (n > 0)
            _thinkRewrites[leaf] = n;
        int m = 0;
        if (SpEffectRow is { } rowOf)
        {
            var found = new SortedDictionary<int, int>();
            m = RenumberSpEffectIds(chunk, rowOf, found, out int skipped);
            _spEffectSkipped += skipped;
            if (m > 0)
            {
                _spEffectRewrites[leaf] = m;
                foreach (var (id, row) in found)
                    (row == ChrEffects.SpEffectId(id) ? _spEffectIds : _itemEffectIds).Add(id);
            }
        }
        int p = MapNumbers.Renumber(chunk, _places);
        if (p > 0)
            _placeRewrites[leaf] = p;
        return r + o + b + e + g + l + n + m + p == 0 ? bytes : chunk.Write();
    }

    // Lua 5.0 instructions (the AI files' "\x1bLua" 0x50 header): opcode bits 0-5, C bits 6-14, B bits 15-23, A bits
    // 24-31, Bx = bits 6-23; a B or C of 250 (MAXSTACK) and up names constant (value - 250) instead of a register.
    private const int MaxStack = 250;
    private const int OpMove = 0, OpLoadK = 1, OpLoadNil = 3, OpGetGlobal = 5, OpGetTable = 6, OpSetTable = 9, OpSelf = 11,
        OpEq = 21, OpLe = 23, OpCall = 25, OpTailCall = 26, OpForLoop = 28, OpTForPrep = 30;
    private static int B(uint i) => (int)((i >> 15) & 0x1FF);
    private static int C(uint i) => (int)((i >> 6) & 0x1FF);

    internal enum Field { Bx, B, C }

    /// <summary>
    /// Renumbers the DS3 SpEffect IDs the chunk's scripts ask about to <paramref name="rowOf"/>'s rows:
    /// <list type="bullet">
    /// <item>the ID argument of <see cref="SpEffectCalls"/> (self:HasSpecialEffectId(TARGET_SELF, 5020)), loaded inside the
    /// call as a number constant;</item>
    /// <item>a number compared with <see cref="InterruptCall"/>'s result (== 13020) when the chunk observes that ID.</item>
    /// </list>
    /// It makes no difference who is asked about. Up to PR #607 only the script's own side was renumbered (itself, its event
    /// target, its leader, its friends) and a question about the opponent kept DS3's number, as if the player still carried
    /// DS3's effects: Gundyr never followed up on a hit that marked the player (12301, 12302), Midir's bridge fire (16571 to
    /// 16576) went unseen, the crabs of the Road of Sacrifices never knew anyone in their water.
    /// Only the instructions that pass the ID are changed: a number constant the function also uses for something else
    /// (an animation ID) keeps its value there, the ported number becomes a constant of its own. Returns how many
    /// instructions changed; <paramref name="found"/> gets the DS3 IDs and their rows, <paramref name="skipped"/> counts
    /// comparisons left alone because the new constant couldn't be named by the instruction.
    /// </summary>
    public static int RenumberSpEffectIds(HksChunk chunk, Func<int, int?> rowOf, IDictionary<int, int>? found, out int skipped)
    {
        var (calls, compares) = Asked(chunk);
        int Row(int id) => rowOf(id) is { } row && row != id ? row : -1;
        var observed = calls.Where(c => c.Observe).Select(c => c.Id).ToHashSet();
        var edits = calls.Select(c => (c.F, c.At, c.Field, c.Id))
            .Concat(compares.Where(c => observed.Contains(c.Id)))
            .Where(e => Row(e.Id) > 0).Distinct().ToList();
        return Rewrite(edits, Row, found, out skipped);
    }

    /// <summary>
    /// Gives the instructions named another number: in the constant itself where nothing else of the function uses it, else in
    /// a constant of its own. Returns how many changed.
    /// </summary>
    internal static int Rewrite(IEnumerable<(HksChunk.Function F, int At, Field Field, int Id)> edits, Func<int, int> row, IDictionary<int, int>? found, out int skipped)
    {
        skipped = 0;
        int n = 0;
        foreach (var group in edits.GroupBy(e => e.F))
        {
            var f = group.Key;
            foreach (var byConstant in group.GroupBy(e => KIndex(f.Instructions[e.At], e.Field)))
            {
                int k = byConstant.Key, id = byConstant.First().Id, newId = row(id);
                int uses = Uses(f, k);
                int target;
                if (uses == byConstant.Count())
                {
                    f.Constants[k] = HksChunk.Constant.Number(newId);
                    target = k;
                }
                else
                {
                    target = f.Constants.FindIndex(c => c.AsNumber == newId);
                    if (target < 0)
                    {
                        target = f.Constants.Count;
                        f.Constants.Add(HksChunk.Constant.Number(newId));
                    }
                }
                foreach (var e in byConstant)
                {
                    uint code = f.Instructions[e.At];
                    if (target != k)
                    {
                        if (e.Field == Field.Bx ? target >= 1 << 18 : target + MaxStack > 0x1FF)
                        {
                            skipped++;
                            continue;
                        }
                        code = e.Field switch
                        {
                            Field.Bx => (code & ~(0x3FFFFu << 6)) | ((uint)target << 6),
                            Field.B => (code & ~(0x1FFu << 15)) | ((uint)(target + MaxStack) << 15),
                            _ => (code & ~(0x1FFu << 6)) | ((uint)(target + MaxStack) << 6),
                        };
                        f.Instructions[e.At] = code;
                    }
                    if (found is not null)
                        found[e.Id] = newId;
                    n++;
                }
            }
        }
        return n;
    }

    private static (List<(HksChunk.Function F, int At, Field Field, int Id, bool Observe)> Calls, List<(HksChunk.Function F, int At, Field Field, int Id)> Compares) Asked(HksChunk chunk)
    {
        var calls = new List<(HksChunk.Function, int, Field, int, bool)>();
        var compares = new List<(HksChunk.Function, int, Field, int)>();
        foreach (var f in chunk.Main.All().Where(f => f.Constants.Any(c => c.AsString is { } s && (SpEffectCalls.Contains(s) || s == InterruptCall))))
            Scan(f, calls, compares);
        return (calls, compares);
    }

    /// <summary>The DS3 SpEffects the scripts of these files ask about, of anyone.</summary>
    public static SortedSet<int> AskedEffects(IEnumerable<BND4> scripts) =>
        [.. scripts.SelectMany(b => b.Files).Where(f => HksChunk.Is(f.Bytes)).SelectMany(f => Asked(HksChunk.Read(f.Bytes)).Calls).Select(c => c.Id)];

    /// <summary>The same for all of DS3's AI scripts.</summary>
    public static SortedSet<int> AskedEffects(GameArchives ds3) => AskedEffects(ScriptPaths(ds3).Select(p => BND4.Read(ds3.Read(p))));

    private static IEnumerable<string> ScriptPaths(GameArchives ds3) => ds3.Entries.Select(e => e.Path).OfType<string>()
        .Where(p => p.StartsWith("/script/", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".luabnd.dcx", StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    private static int KIndex(uint code, Field field) => field switch { Field.Bx => HksChunk.Bx(code), Field.B => B(code) - MaxStack, _ => C(code) - MaxStack };

    // How many instructions of the function name constant k: LOADK, and the B / C operands that take a constant.
    private static int Uses(HksChunk.Function f, int k)
    {
        int n = 0;
        foreach (var code in f.Instructions)
        {
            int op = HksChunk.Op(code);
            if (op == OpLoadK)
                n += HksChunk.Bx(code) == k ? 1 : 0;
            else if (op == OpGetTable || op == OpSelf)
                n += C(code) == k + MaxStack ? 1 : 0;
            else if (op == OpSetTable || op is >= 12 and <= 16 || op is >= OpEq and <= OpLe)
                n += (B(code) == k + MaxStack ? 1 : 0) + (C(code) == k + MaxStack ? 1 : 0);
        }
        return n;
    }

    // One pass over the function's instructions, in order, knowing for each register what last wrote it: a global
    // (GETGLOBAL), a number constant (LOADK), a method looked up by SELF, or InterruptCall's result.
    private static void Scan(HksChunk.Function f, List<(HksChunk.Function, int, Field, int, bool)> calls, List<(HksChunk.Function, int, Field, int)> compares)
    {
        const int Regs = 256;
        var global = new string?[Regs];
        var method = new string?[Regs];
        var loadK = new int[Regs];
        var written = new int[Regs];
        var interrupt = new bool[Regs];
        Array.Fill(loadK, -1);
        Array.Fill(written, -1);
        void Clear(int r)
        {
            if (r is < 0 or >= Regs)
                return;
            global[r] = null;
            method[r] = null;
            loadK[r] = -1;
            interrupt[r] = false;
        }
        void ClearFrom(int r)
        {
            for (int j = Math.Max(r, 0); j < Regs; j++)
                Clear(j);
        }
        int? Number(int k) => k >= 0 && k < f.Constants.Count && f.Constants[k].AsNumber is { } d && d == Math.Floor(d) && d is > 0 and < int.MaxValue ? (int)d : null;
        for (int i = 0; i < f.Instructions.Count; i++)
        {
            uint code = f.Instructions[i];
            int op = HksChunk.Op(code), a = HksChunk.A(code), b = B(code), c = C(code);
            switch (op)
            {
                case OpMove:
                    if (b < Regs)
                    {
                        // A copy keeps where the value came from, so an argument copied from a local doesn't count as
                        // loaded inside the call.
                        (global[a], method[a], loadK[a], interrupt[a], written[a]) = (global[b], method[b], loadK[b], interrupt[b], written[b]);
                    }
                    else
                        Clear(a);
                    break;
                case OpLoadK:
                    Clear(a);
                    loadK[a] = i;
                    written[a] = i;
                    break;
                case OpGetGlobal:
                    Clear(a);
                    global[a] = HksChunk.Bx(code) < f.Constants.Count ? f.Constants[HksChunk.Bx(code)].AsString : null;
                    written[a] = i;
                    break;
                case OpLoadNil:
                    for (int r = a; r <= b && r < Regs; r++)
                        Clear(r);
                    break;
                case OpSelf:
                    Clear(a);
                    Clear(a + 1);
                    if (c >= MaxStack && c - MaxStack < f.Constants.Count)
                        method[a] = f.Constants[c - MaxStack].AsString;
                    written[a] = i;
                    break;
                case OpCall:
                {
                    string? name = method[a];
                    int self = written[a];
                    if (name is not null && SpEffectCalls.Contains(name) && (b == 0 || b >= 4) && a + 3 < Regs
                        && loadK[a + 3] is var at and >= 0 && at > self && written[a + 2] > self && Number(HksChunk.Bx(f.Instructions[at])) is { } id)
                        calls.Add((f, at, Field.Bx, id, name == ObserveCall));
                    ClearFrom(a);
                    if (name == InterruptCall && c != 1)
                    {
                        interrupt[a] = true;
                        written[a] = i;
                    }
                    break;
                }
                case OpEq:
                    if (b < MaxStack && c >= MaxStack && interrupt[b] && Number(c - MaxStack) is { } right)
                        compares.Add((f, i, Field.C, right));
                    else if (c < MaxStack && b >= MaxStack && interrupt[c] && Number(b - MaxStack) is { } left)
                        compares.Add((f, i, Field.B, left));
                    break;
                case OpTailCall:
                case >= OpForLoop and <= OpTForPrep:
                    ClearFrom(a);
                    break;
                // SETGLOBAL, SETUPVAL, SETTABLE, JMP, EQ, LT, LE, RETURN, SETLIST(O), CLOSE write no register.
                case 7 or 8 or OpSetTable or 20 or 22 or OpLe or 27 or 31 or 32 or 33:
                    break;
                default:
                    Clear(a);
                    written[a] = i;
                    break;
            }
        }
    }

    /// <summary>
    /// In every function of the chunk that calls <see cref="ThinkCall"/> (the method name is one of its constants),
    /// each number constant that is a ported DS3 think row becomes its Elden Ring row. Returns how many changed.
    /// </summary>
    public static int RenumberThinkIds(HksChunk chunk, IReadOnlyDictionary<int, int> thinkIds)
    {
        int n = 0;
        foreach (var f in chunk.Main.All().Where(f => f.Constants.Any(c => c.AsString == ThinkCall)))
            for (int i = 0; i < f.Constants.Count; i++)
                if (f.Constants[i].AsNumber is { } d && d == Math.Floor(d) && d is > 0 and < int.MaxValue && thinkIds.TryGetValue((int)d, out var er))
                {
                    f.Constants[i] = HksChunk.Constant.Number(er);
                    n++;
                }
        return n;
    }

    private BND4 NewBinder() => new()
    {
        Version = _erCommon.Version, Format = _erCommon.Format, Unicode = _erCommon.Unicode, Extended = _erCommon.Extended,
        BigEndian = _erCommon.BigEndian, BitBigEndian = _erCommon.BitBigEndian, Unk04 = _erCommon.Unk04, Unk05 = _erCommon.Unk05,
    };

    private byte[] Compress(byte[] bytes) => _compression.Type == DCX.Type.None ? bytes : DcxPack.Compress(bytes, _compression);

    // ---- The shared files ----

    /// <summary>
    /// The per-goal binders and, when anything was added to it, Elden Ring's aicommon.luabnd with the new goal and
    /// logic numbers and the DS3 common files (after Elden Ring's own, in DS3's order).
    /// </summary>
    public List<(string Path, byte[] Bytes)> Finish()
    {
        // By goal number, not by script: the script PortBattle ports can be another copy of the file the check found
        // (ShareGoal).
        var shared = _battleScripts.Where(b => b.Value.Ids.Any(i => _sharedGoals.Contains(i.Ds3))).Select(b => b.Key)
            .OrderBy(s => _battleScripts[s].Path, StringComparer.Ordinal).ToList();
        var outputs = _outputs.Select(o => (o.Path, o.Bytes())).ToList();
        var orders = MarchingOrders();
        if (_newGoals.Count == 0 && _newLogics.Count == 0 && _libraries.Count == 0 && _liftedNames.Count == 0 && shared.Count == 0 && orders.Count == 0 && !_pathActs && !_mimicsReturn && !_fights && !_finds && !_passed && !_idles && !_reacts)
            return outputs;
        var bnd = _erCommon;
        var goalFile = bnd.Files.First(f => ItemText.Leaf(f.Name).Equals("goal_list.lua", StringComparison.OrdinalIgnoreCase));
        var logicFile = bnd.Files.First(f => ItemText.Leaf(f.Name).Equals("logic_list.lua", StringComparison.OrdinalIgnoreCase));
        var goals = HksChunk.Read(goalFile.Bytes);
        goals.AddNumericGlobals(_newGoals.OrderBy(g => g.Value).Select(g => (g.Key, (double)g.Value)));
        goalFile.Bytes = goals.Write();
        var logics = HksChunk.Read(logicFile.Bytes);
        logics.AddNumericGlobals(_newLogics.OrderBy(g => g.Value).Select(g => (g.Key, (double)g.Value)));
        logicFile.Bytes = logics.Write();
        string dir = goalFile.Name[..(goalFile.Name.Length - ItemText.Leaf(goalFile.Name).Length)];
        int id = bnd.Files.Where(f => f.ID < 1000000).Max(f => f.ID) + 1;
        var added = new List<string>();
        if (_liftedConstants.Count > 0)
        {
            // DS3's constants first: the DS3 files after them may use them as they load.
            var list = new HksChunk { Header = goals.Header, Main = new HksChunk.Function { Name = goals.Main.Name, Fixed = goals.Main.Fixed, Instructions = [HksChunk.Return] } };
            list.AddNumericGlobals(_liftedConstants.Select(c => (c.Key, c.Value)));
            bnd.Files.Add(new BinderFile(goalFile.Flags, id++, dir + "ai_define_ds3.lua", list.Write()));
            added.AddRange(_liftedConstants.Keys);
        }
        if (_engineCalls.Count > 0)
        {
            var functions = _engineCalls.Select(c => (EngineCalls[c], LockedOn(goals.Main))).ToList();
            bnd.Files.Add(new BinderFile(goalFile.Flags, id++, dir + "engine_calls_ds3.lua", HksChunk.Lifted(goals, functions).Write()));
            added.AddRange(functions.Select(f => f.Item1));
        }
        if (_liftedNames.Contains(PersonMoves.Function))
        {
            bnd.Files.Add(new BinderFile(goalFile.Flags, id++, dir + "person_moves_ds3.lua", HksChunk.Lifted(goals, [(PersonMoves.Function, PersonMoves.Build(goals.Main))]).Write()));
            added.Add(PersonMoves.Function);
        }
        if (_ownLogics.Count > 0)
        {
            bnd.Files.Add(new BinderFile(goalFile.Flags, id++, dir + "own_logic_ds3.lua", HksChunk.Lifted(goals, [(OwnLogic.Name, OwnLogic.Build(goals.Main))]).Write()));
            added.Add(OwnLogic.Name);
        }
        // Lifted functions before the DS3 files that came along whole: those files' main chunks call some of them as they
        // load (Gunda_battle.lua registers Gundyr's goal with RegisterTableGoal), and the binder loads in ID order. Up to
        // 2026-11-27 the lifted files came last, a nil call stopped Gunda_battle.lua loading, and Gundyr stood still.
        // A lifted file only defines functions, so loading it first needs nothing.
        foreach (var (source, functions) in _lifted.OrderBy(l => l.Key.Common ? 0 : 1).ThenBy(l => l.Key.Leaf, StringComparer.OrdinalIgnoreCase))
        {
            var leaf = Path.GetFileNameWithoutExtension(source.Leaf) + "_ds3.lua";
            bnd.Files.Add(Flagged(CommonPath, bnd, new BinderFile(goalFile.Flags, id++, dir + leaf, Renumbered(HksChunk.Lifted(source.Chunk, functions).Write(), leaf))));
            added.AddRange(functions.Select(f => f.Name));
        }
        foreach (var lib in _libraries.OrderBy(l => l.File.ID))
        {
            bnd.Files.Add(Flagged(CommonPath, bnd, new BinderFile(goalFile.Flags, id++, dir + lib.Leaf, Renumbered(lib.File.Bytes, lib.Leaf))));
            added.AddRange(lib.AssignOrder);
        }
        // Goals another script switches to (ShareGoal): after the libraries, whose functions they call as they load.
        foreach (var s in shared)
        {
            var leaf = _erLeaves.Contains(s.Leaf) || bnd.Files.Any(f => ItemText.Leaf(f.Name).Equals(s.Leaf, StringComparison.OrdinalIgnoreCase))
                ? Path.GetFileNameWithoutExtension(s.Leaf) + "_ds3.lua" : s.Leaf;
            bnd.Files.Add(Flagged(CommonPath, bnd, new BinderFile(goalFile.Flags, id++, dir + leaf, Renumbered(s.File.Bytes, s.Leaf))));
            added.AddRange(s.AssignOrder);
        }
        // The marching orders of DS3's groups (GroupLeaders): the engine calls them by name.
        foreach (var (order, script) in orders)
        {
            bnd.Files.Add(new BinderFile(goalFile.Flags, id++, $"{dir}{GroupLeaders.OrderFor(order):D6}_platoon.lua", script.Write()));
            added.AddRange(script.DefinedGlobals());
        }
        bnd.Files.Sort((a, b) => a.ID.CompareTo(b.ID));
        if (bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".luagnl", StringComparison.OrdinalIgnoreCase)) is { } gnlFile)
        {
            var gnl = LUAGNL.Read(gnlFile.Bytes);
            var have = gnl.Globals.ToHashSet(StringComparer.Ordinal);
            gnl.Globals.AddRange(_newGoals.OrderBy(g => g.Value).Select(g => g.Key).Concat(_newLogics.OrderBy(g => g.Value).Select(g => g.Key))
                .Concat(added).Where(have.Add));
            gnlFile.Bytes = gnl.Write();
        }
        if (_erInfo is not null && bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".luainfo", StringComparison.OrdinalIgnoreCase)) is { } infoFile)
        {
            var have = _erInfo.Goals.Select(g => g.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var lib in _libraries.OrderBy(l => l.File.ID))
                foreach (var g in _ds3CommonInfo.Values.Where(g => Owns(lib, g.Name) && have.Add(g.Name)))
                    _erInfo.Goals.Add(new LUAINFO.Goal(_libraryGoals.GetValueOrDefault(g.ID, g.ID), g.Name, g.BattleInterrupt, g.LogicInterrupt, g.LogicInterruptName));
            foreach (var s in shared)
            {
                var map = _battleScripts[s].Ids.GroupBy(i => i.Ds3).ToDictionary(g => g.Key, g => g.First().Er);
                foreach (var g in s.Info.Where(g => have.Add(g.Name)))
                    _erInfo.Goals.Add(new LUAINFO.Goal(map.GetValueOrDefault(g.ID, g.ID), g.Name, g.BattleInterrupt, g.LogicInterrupt, g.LogicInterruptName));
            }
            infoFile.Bytes = _erInfo.Write();
        }
        foreach (var f in bnd.Files)
            Checked(f.Bytes, ItemText.Leaf(f.Name));
        outputs.Add((CommonPath, Compress(bnd.Write())));
        return outputs;
    }

    /// <summary>
    /// DS3's marching orders that Elden Ring has no script for, or another one under the same number (see
    /// <see cref="GroupLeaders.Order"/>), by their DS3 number.
    /// </summary>
    private List<(int Order, HksChunk Script)> MarchingOrders()
    {
        var result = new List<(int, HksChunk)>();
        _orderNotes.Clear();
        var pattern = _erCommon.Files.FirstOrDefault(f => GroupLeaders.OrderOf(ItemText.Leaf(f.Name)) == GroupLeaders.SharedOrder);
        foreach (var (order, script) in _ds3.Select(s => (Order: GroupLeaders.OrderOf(s.Leaf), Script: s))
                     .Where(s => s.Order is { } n && GroupLeaders.OrderFor(n) != n).DistinctBy(s => s.Order).OrderBy(s => s.Order).Select(s => (s.Order!.Value, s.Script)))
            if (pattern is not null && HksChunk.Is(pattern.Bytes) && GroupLeaders.Order(pattern.Bytes, script.Chunk, order) is { } chunk)
            {
                result.Add((order, chunk));
                _orderNotes.Add($"{order} as {GroupLeaders.OrderFor(order)}");
            }
            else
                _orderNotes.Add($"{order} NOT ported ({(pattern is null ? "Elden Ring's order 100 was not found" : "its script is not built as expected")}): its groups don't keep their places");
        return result;
    }

    private readonly List<string> _orderNotes = [];

    /// <summary>Notes what the game would refuse of a script the port writes (<see cref="LuaCheck"/>); hands the script on as it is.</summary>
    private byte[] Checked(byte[] script, string leaf)
    {
        if (HksChunk.Is(script) && LuaCheck.Refused(HksChunk.Read(script)).FirstOrDefault() is { } refused)
            _refused.Add($"{leaf}: {refused}");
        return script;
    }

    private readonly SortedSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Work\reports\enemy-ai.tsv: one line per ported NpcThinkParam row, then what was added and what is missing.</summary>
    public IEnumerable<string> ReportLines()
    {
        yield return "# DS3 chr\tname\tDS3 think\tER think\tbattle goal (DS3->ER)\tlogic (DS3->ER)\tnote";
        foreach (var l in Report)
            yield return l;
        yield return $"# {_libraries.Count} DS3 common files added to aicommon: {string.Join(", ", _libraries.Select(l => l.Leaf))}";
        yield return $"# {_liftedNames.Count} DS3 functions lifted out of files that can't come along: {string.Join(", ", _lifted.SelectMany(l => l.Value.Select(f => $"{f.Name} ({l.Key.Leaf})")).Concat(_liftedConstants.Keys))}";
        yield return $"# {_ds3Renamed.Count} DS3 common functions used under their own code beside Elden Ring's different ones: {string.Join(", ", _ds3Renamed.Select(r => $"{r.Key} -> {r.Value}"))}; reads renamed in {_renameRewrites.Count} scripts";
        yield return $"# {_engineCalls.Count} engine calls Elden Ring lacks, replaced with a function of the same meaning: {string.Join(", ", _engineCalls.Select(c => $"{c} -> {EngineCalls[c]}"))} in {string.Join(", ", _engineCallRewrites.Select(r => $"{r.Key} ({r.Value})"))}" +
                     (_engineCallsLeft > 0 ? $"; {_engineCallsLeft} calls of a shape the port can't replace (HksChunk.ReplaceMethodCalls): those scripts stop there" : "");
        yield return $"# {_longerCallRewrites.Values.Sum()} calls in {_longerCallRewrites.Count} scripts given the value Elden Ring asks for on top of DS3's ({string.Join(", ", LongerCalls.Keys)}): " +
                     $"{string.Join(", ", _longerCallRewrites.Select(r => $"{r.Key} ({r.Value})"))}" +
                     (_longerCallsLeft > 0 ? $"; FAIL {_longerCallsLeft} calls with another number of values (HksChunk.AddArguments): Elden Ring refuses them and those scripts stop there" : "");
        yield return $"# {_ownLogics.Count} logics of DS3's own start as Elden Ring's common one does (notes cleared, ladders, falls, sleep): {string.Join(", ", _ownLogics)}";
        yield return $"# {_replaced.Count} DS3 functions another script of the same map replaces, ported as the last one: {string.Join(", ", _replaced)}";
        yield return $"# {_gestureRewrites.Values.Sum()} gestures in {_gestureRewrites.Count} people's scripts asked for by Elden Ring's number for DS3's gesture: {string.Join(", ", _gestureRewrites.Select(r => $"{r.Key} ({r.Value})"))}";
        yield return $"# {_leapRewrites.Values.Sum()} leaping attacks in {_leapRewrites.Count} people's scripts done as Elden Ring's people do them, a jump and a strong attack" +
                     (_leapsLeft > 0 ? $"; {_leapsLeft} of a shape the port can't replace (HksChunk.CallInstead): a strong attack where they stand" : "");
        yield return _pathActs ? "# DS3's acts for a way that ends short of the target (wait, walk about) added to Elden Ring's shared scripts"
            : $"# {PathActs.Leaf} doesn't hold the functions expected: enemies that can't reach their target carry on as if they could";
        yield return _fights ? "# DS3's enemies turn back from a chase by their own row's distances, and its giant crabs leave you alone on dry land until they are hurt, and without a target they look again after their row's time (mostly a second), not after thirty (added to Elden Ring's shared fight logic)"
            : $"# FAIL {PathActs.Leaf}: Elden Ring's shared fight logic isn't the one expected, DS3's enemies chase you as far as Elden Ring's do and its giant crabs come for you on dry land too";
        yield return _finds ? "# DS3's enemies that see you from farther away than they fight walk up, run up, stare or back away, and they do DS3's about a noise or a target they remember (added to Elden Ring's shared fight logic)"
            : $"# FAIL {PathActs.Leaf}: Elden Ring's shared fight logic isn't the one expected, DS3's enemies do nothing about you until you are near enough to fight";
        yield return _passed ? "# DS3's enemies below a ledge you stand on stay there instead of running for cover or charging when hit, and the map script's orders reach their own scripts, not Elden Ring's shared one"
            : $"# FAIL {PathActs.Leaf}, {OnlyEldenRing.TopLeaf} or {OnlyEldenRing.CommonLogicLeaf} isn't the one expected: DS3's enemies below a ledge run for cover or charge when hit, or walk home when their map's script gives them an order";
        yield return _mimicsReturn ? $"# mimics left alone go back into their chest: Elden Ring's shared idle script asks about the ported mark ({BackToChest})"
            : $"# FAIL {IdleActs.Leaf} doesn't ask about {BackToChest}: mimics left alone don't go back into their chest";
        yield return _idles ? "# DS3's enemies without a fight keep close to their place in a marching group, leave it when their map's script tells them to and wander no farther than DS3's, and settle where a way home ends short (added to Elden Ring's shared idle script)"
            : $"# FAIL {IdleActs.Leaf} isn't the one expected: DS3's enemies march by fits and starts, stay in their group when their map's script sends them away and wander 12 m from their spot";
        yield return _refused.Count == 0 ? "# Every script passes the check Elden Ring does when it loads it"
            : $"# FAIL {_refused.Count} scripts Elden Ring refuses to load, their enemies stand still: {string.Join("; ", _refused)}";
        yield return _reacts ? "# DS3's enemies that change their plan in answer to something begin the new one at once, also where their script calls it no answer (added to Elden Ring's shared goal script)"
            : $"# FAIL {Reactions.Leaf} isn't the one expected: some of DS3's enemies finish what they were doing before they react";
        yield return $"# {_listedOnly.Count} logics Elden Ring lists but has no script for, brought from DS3: {string.Join(", ", _listedOnly)}";
        yield return $"# {_orderNotes.Count} DS3 marching orders of groups added to aicommon: {string.Join(", ", _orderNotes)}";
        yield return $"# {_sharedNotes.Count} goals another script switches to, also loaded with aicommon: {string.Join(", ", _sharedNotes)}";
        yield return $"# {_newGoals.Count} goal numbers added to goal_list: {string.Join(", ", _newGoals.OrderBy(g => g.Value).Select(g => $"{g.Key}={g.Value}"))}";
        yield return $"# {_newLogics.Count} logic numbers added to logic_list: {string.Join(", ", _newLogics.OrderBy(g => g.Value).Select(g => $"{g.Key}={g.Value}"))}";
        yield return $"# {_places.Count} places of DS3's maps the scripts name, renumbered to the ported maps' in {_placeRewrites.Count} scripts: {string.Join(", ", _placeRewrites.Select(r => $"{r.Key} ({r.Value})"))}";
        yield return _summonsStay ? "# summoned phantoms come back to you from 15 m away, as in DS3 (added to the goal both games share)"
            : $"# FAIL {SummonRules.Leaf} isn't the one expected: summoned phantoms leave you behind up to 70 m, as Elden Ring's do";
        yield return $"# DS3 think rows the scripts check for ({ThinkCall}), renumbered to the ported rows in {_thinkRewrites.Count} scripts: {string.Join(", ", _thinkRewrites.Select(r => $"{r.Key} ({r.Value})"))}";
        yield return SpEffectRow is null
                ? "# DS3 SpEffects the scripts check for kept as DS3's: the enemy effect port is off, no ported rows to point at"
                : $"# {_spEffectIds.Count} DS3 SpEffects the scripts ask about, renumbered to the ported rows (700,000,000 + ID) and {_itemEffectIds.Count} to the rows of what gives them (items, spells, weapon moves, Elden Ring's own: {string.Join(", ", _itemEffectIds)}) in {_spEffectRewrites.Count} scripts" +
                  $"{(_spEffectSkipped > 0 ? $" ({_spEffectSkipped} comparisons left as DS3's: no room for the constant)" : "")}: " +
                  $"{string.Join(", ", _spEffectRewrites.Select(r => $"{r.Key} ({r.Value})"))}; IDs {string.Join(", ", _spEffectIds)}";
        foreach (var (what, by) in Missing)
            yield return $"missing\t{what}\tneeded by {string.Join(", ", by)}";
        foreach (var (what, by) in Unknown)
            yield return $"unknown\t{what}\tnamed by {string.Join(", ", by.Take(8))}{(by.Count > 8 ? $" and {by.Count - 8} more" : "")}";
    }

    public string Summary =>
        $"AI: {Report.Count(l => !l.StartsWith('#'))} DS3 NpcThinkParam rows, {_battles.Values.Count(b => b.Er is not null)} of {_battles.Count} battle goals and " +
        $"{_logics.Values.Count(b => b.Er is not null)} of {_logics.Count} logics ported, {_libraries.Count} DS3 common files added, {Missing.Count} missing names";

    // ---- Params ----

    /// <summary>
    /// The NpcThinkParam rows: the template's row with DS3's values in the fields both games have under the same name
    /// and kind (whole numbers or decimals), and the ported battle goal and logic. Returns how many were added.
    /// </summary>
    public static int ApplyParams(PARAM erThink, PARAM? ds3Think, int templateThink, ChrAi ai, List<string>? notes = null)
    {
        if (erThink[templateThink] is not { } template)
        {
            notes?.Add($"c{ai.Ds3Chr:D4}: template NpcThinkParam {templateThink} is missing; the template's AI stays");
            return 0;
        }
        var targets = erThink.AppliedParamdef.Fields.Select((f, i) => (f, i)).GroupBy(x => Norm(x.f.InternalName)).ToDictionary(g => g.Key, g => g.First().i);
        int added = 0;
        foreach (var t in ai.Rows)
        {
            if (erThink[t.ErThink] is not null)
                continue;
            var row = new PARAM.Row(t.ErThink, template.Name ?? "", erThink.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
            if (ds3Think?[t.Ds3Think] is { } source)
            {
                row.Name = $"[DS3] {source.Name}";
                CopyFields(row, source, targets);
                ApplySenses(row, source);
                SetInt(row, "actTypeOnFailedPath", ai.PathActs ? PathActs.Of(IntCell(source, "changeStateAction_ToInterest")) : 0);
            }
            if (ClearTemplateThink(row) > 0 && notes is not null && !notes.Any(n => n.StartsWith($"c{ai.Ds3Chr:D4} think:", StringComparison.Ordinal)))
                notes.Add($"c{ai.Ds3Chr:D4} think: the template's weapon on/off, sound reactions or ranged-attack moves turned off (template row {templateThink})");
            if (t.Battle is { } battle)
                SetInt(row, "battleGoalID", battle);
            if (t.Logic is { } logic)
                SetInt(row, "logicId", logic);
            erThink.Rows.Add(row);
            added++;
        }
        erThink.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return added;
    }

    /// <summary>
    /// DS3's think values on an Elden Ring think row, as a ported character's row gets them (<see cref="ApplyParams"/>):
    /// every field both games have under the same name and kind, except the goals and logic (the row keeps its own
    /// AI scripts), then the senses the copy by name misses (<see cref="ApplySenses"/>).
    /// </summary>
    public static void CopyDs3Think(PARAM erThink, PARAM.Row row, PARAM.Row ds3)
    {
        CopyFields(row, ds3, erThink.AppliedParamdef.Fields.Select((f, i) => (f, i)).GroupBy(x => Norm(x.f.InternalName)).ToDictionary(g => g.Key, g => g.First().i));
        ApplySenses(row, ds3);
    }

    /// <summary>
    /// Elden Ring-only NpcThinkParam fields that name the template's own moves, effects and reactions, with the value
    /// that turns each off. DS3's think row has none of them, so the ported row kept its template's (1.0.640 playtest:
    /// Crystal Sage looped a small move in place and the Abyss Watchers stood with their swords down, never attacking).
    /// Both are on the Soldier of Godrick (c4311), whose row has enableWeaponOnOff 1 with weapon-off SpEffect 13065 and
    /// draw / sheathe moves 20021 / 20020: Elden Ring's AI waits for the sheathed weapon to be drawn by the template's
    /// own draw move before it attacks, and a DS3 character has no such move (its 20021 is a DS3 clip that never casts
    /// 13064). The sound reactions (soundBehaviorId, 431000-431002 there, 397000 on the Azula Beastman the Demon
    /// Prince is built on), the surprise move and the ranged-attack shift are the template's too. Only ported characters
    /// (DS3 model and moves) lose them: a stand-in keeps its Elden Ring body and moves, so its own draw move still works.
    /// </summary>
    internal static readonly (string Field, int Off)[] TemplateThinkFields =
    [
        ("enableWeaponOnOff", 0), ("weaponOffSpecialEffectId", -1), ("weaponOnSpecialEffectId", -1),
        ("weaponOffAnimId", -1), ("weaponOnAnimId", -1), ("surpriseAnimId", -1),
        ("soundBehaviorId01", -1), ("soundBehaviorId02", -1), ("soundBehaviorId03", -1), ("soundBehaviorId04", -1),
        ("soundBehaviorId05", -1), ("soundBehaviorId06", -1), ("soundBehaviorId07", -1), ("soundBehaviorId08", -1),
        ("spEffectId_RangedAttack", -1), ("shiftAnimeId_RangedAttack", -1), ("rangedAttackId", -1),
    ];

    /// <summary>The SpEffects a think row turns on and off with the weapon (weapon on/off), which its character carries from the start.</summary>
    public static IEnumerable<int> WeaponStateEffects(PARAM.Row think) =>
        new[] { IntCell(think, "weaponOffSpecialEffectId"), IntCell(think, "weaponOnSpecialEffectId") }.Where(id => id > 0);

    /// <summary>Turns <see cref="TemplateThinkFields"/> off on a ported think row; returns how many changed.</summary>
    public static int ClearTemplateThink(PARAM.Row row)
    {
        int changed = 0;
        foreach (var (field, off) in TemplateThinkFields)
            if (Cell(row, field) is { Value: not null and not byte[] } cell && Convert.ToInt32(cell.Value) != off)
            {
                SetInt(row, field, off);
                changed++;
            }
        return changed;
    }

    /// <summary>
    /// DS3 names in Paramdex's def that belong to another field: DS3's row is Elden Ring's 4 bytes earlier all the way
    /// (<see cref="ApplySenses"/>), and what the def calls these is empty in every DS3 row. Copied by name, they made
    /// DS3's enemies begin to see at their own middle, do nothing when they lost sight of the player and play a look-around
    /// (1810) after every fight.
    /// </summary>
    private static readonly HashSet<string> Misnamed = new[] { "eye_BackOffsetDist", "eye_BeginDist", "actTypeOnFailedPath", "goalAction_ToDisappear",
        "changeStateAction_ToNormal", "disableLocalSteering" }.Select(Norm).ToHashSet();

    private static string Norm(string s) => s.Replace("_", "").ToLowerInvariant();

    private static void CopyFields(PARAM.Row row, PARAM.Row source, IReadOnlyDictionary<string, int> targets)
    {
        foreach (var cell in source.Cells)
        {
            var key = Norm(cell.Def.InternalName);
            if (key is "logicid" or "battlegoalid" || key.StartsWith("pad") || key.Contains("reserve") || Misnamed.Contains(key) || !targets.TryGetValue(key, out var at))
                continue;
            var to = row.Cells[at];
            if (cell.Value is byte[] || to.Value is byte[] || IsDecimal(cell.Value) != IsDecimal(to.Value))
                continue;
            try
            {
                to.Value = (cell.Value, to.Value) switch
                {
                    // The same bytes where only the sign is another: DS3's -1 in a distance is Elden Ring's 65535, no limit
                    // (Irithyll's Fire Witches never turn back from a chase). It didn't fit, so the template's stayed.
                    (short v, ushort) => unchecked((ushort)v),
                    (ushort v, short) => unchecked((short)v),
                    (sbyte v, byte) => unchecked((byte)v),
                    (byte v, sbyte) => unchecked((sbyte)v),
                    _ => Convert.ChangeType(cell.Value, to.Value.GetType()),
                };
            }
            catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException) { }
        }
    }

    /// <summary>
    /// The senses the copy by name misses ("aggro can be pulled from a long ways away", 1.0.470). Read from both
    /// games' real rows (749 DS3, 2,215 Elden Ring):
    /// <list type="bullet">
    /// <item>Paramdex's DS3 def mislabels four fields. Its f32 "goalID_ToCaution" holds 8 / 9999 / 5 / 7 where Elden
    /// Ring's SightTargetForgetTime (same place in the row, after BackHomeLife_OnHitEneWal) holds 8 / 9999 / 15 / 20;
    /// its f32 "goalID_toFind" holds 0.1 in 698 rows where Elden Ring's ear_dist holds 0.1 in 2,154; its two s16
    /// "SightTargetForgetTime" + "SoundTargetForgetTime" are one f32 (0 + 16448 = 3.0, 15360 + 17948 = 9999.0), Elden
    /// Ring's SoundTargetForgetTime; and its last f32 "Unk7" holds 2 / 5 / 9999 as Elden Ring's
    /// MemoryTargetForgetTime does. None of them reached the ported row, which kept its template's.</item>
    /// <item>Elden Ring has a second, "search" sight DS3 has not (searchEye_dist, up to 35 m on the Giant Beast
    /// Skeleton that 29 ported rows are built on): an enemy that sees the player inside it walks over to look. A
    /// ported row has none (500 Elden Ring rows have 0 too), nor Elden Ring's wider sight once in battle
    /// (isUpdateBattleSight), and its sight is not cut by darkness (DS3's eyeDist_ForDark is 0 in every row).</item>
    /// </list>
    /// </summary>
    public static void ApplySenses(PARAM.Row row, PARAM.Row ds3)
    {
        float? Ds3Float(string name) => Cell(ds3, name)?.Value is float f && float.IsFinite(f) ? f : null;
        if (Ds3Float("goalID_ToCaution") is { } sight and >= 0)
            SetCell(row, "SightTargetForgetTime", sight);
        if (Ds3Float("goalID_toFind") is { } ear and >= 0)
            SetCell(row, "ear_dist", ear);
        if (Cell(ds3, "SightTargetForgetTime")?.Value is short low && Cell(ds3, "SoundTargetForgetTime")?.Value is short high
            && BitConverter.Int32BitsToSingle((ushort)low | (high << 16)) is var sound && float.IsFinite(sound) && sound >= 0)
            SetCell(row, "SoundTargetForgetTime", AfterTheWay(sound));
        if (Ds3Float("Unk7") is { } memory and >= 0)
            SetCell(row, "MemoryTargetForgetTime", AfterTheWay(memory));
        foreach (var name in new[] { "searchEye_dist", "searchEye_angX", "searchEye_angY", "isUpdateBattleSight", "battleEye_updateDist", "battleEye_updateAngX", "battleEye_updateAngY",
                     // Elden Ring's own habits the template's row brought: walking home behind its shield, a place in a
                     // caravan, a spirit's mind, walking through giants, leaping gaps (DS3's enemies have no such move).
                     "isGuard_Act", "caravanRole", "isBuddyAI", "isNoAvoidHugeEnemy", "enableJumpMove", "enableJumpMove_onBattle", "backToHomeStuckAct" })
            SetCell(row, name, 0);
        SetCell(row, "disableDark", 1);
        SetCell(row, "ear_listenLevel", 128); // as 2,107 of Elden Ring's 2,215 rows; the others hear less or nothing
        // What the enemy does when it has half noticed the player and isn't fighting yet. Both games' ai_define.lua
        // number the think fields the scripts read (AI_EXCEL_THINK_PARAM_TYPE__), and both games' common_logic_func.lua
        // turn the same action numbers into the same goals (0-5: stay, turn, walk over, back off...). DS3's target
        // states rise NONE, CAUTION, FIND, BATTLE, with goalAction_ToCaution (25) and goalAction_ToFind (27); Elden
        // Ring dropped FIND for two search levels (SEARCH, SEARCH2) read as goalAction_ToSearchLv1 / Lv2 (29, 30). The
        // ported row kept the template's search actions (Elden Ring's, 15 / 16 on the 50 rows built on trolls and
        // dragons), so a DS3 enemy that half noticed the player went searching the way its Elden Ring template does.
        // Now the first search level takes DS3's caution action and the second DS3's find action, marked as a ported
        // enemy's (FindStep): the shared logic acts by it when the enemy sees you from farther away than it fights.
        double? Action(string name) => Cell(ds3, name)?.Value is { } v and not byte[]
            ? System.Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture) : null;
        if (Action("goalAction_ToCaution") is { } caution)
            SetCell(row, "goalAction_ToSearchLv1", caution);
        if (Action("goalAction_ToFind") is { } find)
            SetCell(row, "goalAction_ToSearchLv2", FindStep.Of((int)find));
        // The rest of DS3's row under the names Paramdex gives other fields, by place (each is 4 bytes further in Elden
        // Ring). Both programs' tables behind GetExcelParam prove the three actions (DS3 +0xe35800, Elden Ring
        // +0xd44a4d: 24 ToDisappear 0x9A / 0x9E, 26 ToCautionImportant 0x8F / 0x93, 28 ToNormal 0x9B / 0x9F), and both
        // sight checks read the two distances in the same order (DS3 0x8A, 0x8C, Elden Ring 0x8E, 0x90): sight starts
        // that far behind the enemy, and what is nearer to that point than the second isn't seen. 3 and 3 m on nearly
        // every row, so the cone is several metres wide where the enemy stands.
        foreach (var (from, to) in new[] { ("ear_angX", "eye_BackOffsetDist"), ("ear_angY", "eye_BeginDist"), ("changeStateAction_ToNormal", "goalAction_ToCautionImportant"),
                     ("Unk5", "goalAction_ToDisappear"), ("Unk6", "changeStateAction_ToNormal") })
            if (Action(from) is { } value and >= 0)
                SetCell(row, to, value);
        // What it does without a target when the way ends short (0x94 / 0x98: 0 stay, 1 walk about, in both games'
        // ai_define.lua), and whether it walks straight at others instead of round them (0x99 / 0x9D).
        SetCell(row, "actTypeOnNonBtlFailedPath", Ds3Float("Unk3") is { } about ? BitConverter.SingleToInt32Bits(about) & 0xFF : 0);
        SetCell(row, "disableLocalSteering", Cell(ds3, "Unk4")?.Value is short straight ? straight >> 8 & 0xFF : 0);
        // Whether it drops off ledges. DS3 marks the ground at a ledge (navmesh face data 0x40) and lets an enemy onto it
        // by enableNaviFlg_Edge once it searches or fights, and by the last bit of the same byte before that (+0x3c0273).
        // Paramdex's DS3 def calls that bit "reserve0" and the one before it "EdgeOrdinary"; Elden Ring's names, by place,
        // are Edge_Ordinary and Lava. It is on for 743 of DS3's 749 rows (up to PR 691 the wrong bit was read, off in every
        // row, so no unalerted enemy ever dropped off a ledge: on its way home, or on its rounds). Elden Ring asks at the
        // drop itself (+0x2e2e57), with one field for either state: 0 never, 1 at a cost, 2 freely.
        SetCell(row, "useFall_onSearchBattle", Action("enableNaviFlg_Edge") > 0 ? 2 : 0);
        SetCell(row, "useFall_onNormalCaution", Action("enableNaviFlg_reserve0") > 0 ? 2 : 0);
    }

    /// <summary>
    /// How many seconds Elden Ring lets an enemy walk to a noise, or to where it last saw its target, before it begins to
    /// forget, in a DS3 run (EnemyCommonParam, laid over by <see cref="Maps.RunRows"/>). DS3 begins at once (+0x41a18f:
    /// 3 s for a noise, 2 s for a target it lost, on most rows). Elden Ring begins when the enemy gets there or after this
    /// time (+0x339a81), 30 s of its own, so up to PR #718 a ported enemy that heard a step walked all the way to it, and
    /// went after a player it had lost half a minute longer. The field is a whole number, and 0 means no limit.
    /// </summary>
    public const int SecondsOnTheWay = 1;

    /// <summary>DS3's time to forget, less what the way takes first; never 0, which would be never.</summary>
    internal static double AfterTheWay(float seconds) => seconds <= 0 ? seconds : Math.Max(seconds - SecondsOnTheWay, Math.Min(seconds, 0.1f));

    private static PARAM.Cell? Cell(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static void SetCell(PARAM.Row row, string name, double value)
    {
        if (Cell(row, name) is { Value: not byte[] } cell)
            cell.Value = System.Convert.ChangeType(value, cell.Value.GetType(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool IsDecimal(object? v) => v is float or double;

    public static int IntCell(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Value: { } v } ? Convert.ToInt32(v) : -1;

    private static void SetInt(PARAM.Row row, string name, int value)
    {
        if (row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Value: { } v } cell)
            cell.Value = Convert.ChangeType(value, v.GetType());
    }
}
