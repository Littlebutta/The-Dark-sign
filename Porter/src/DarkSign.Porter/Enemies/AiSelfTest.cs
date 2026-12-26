using DarkSign.Porter.Maps;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Part of enemy-selftest: the AI port (<see cref="HksChunk"/>, <see cref="AiPort"/>), the extra DS3 attacks
/// (<see cref="ChrMoves"/>), the template effect filter (<see cref="TemplateEffects"/>) and the chr map's think lines,
/// on hand-made files (no game files needed).
/// </summary>
public static class AiSelfTest
{
    private static readonly byte[] Header = [0x1B, (byte)'L', (byte)'u', (byte)'a', 0x50, .. new byte[17]];

    private static uint Get(int k, int a = 0) => 5u | ((uint)k << 6) | ((uint)a << 24);
    private static uint Closure(int f, int a = 0) => (uint)HksChunk.ClosureOp | ((uint)f << 6) | ((uint)a << 24);

    /// <summary>A flat list of "name = number" (goal_list / logic_list layout).</summary>
    private static byte[] List(params (string, double)[] globals)
    {
        var chunk = new HksChunk { Header = Header, Main = new HksChunk.Function { Name = "=(none)", Instructions = [HksChunk.Return] } };
        chunk.AddNumericGlobals(globals);
        return chunk.Write();
    }

    /// <summary>A function that reads the given globals.</summary>
    private static HksChunk.Function Reads(params string[] globals) => new()
    {
        Constants = globals.Select(HksChunk.Constant.Text).ToList(),
        Instructions = [.. globals.Select((_, k) => Get(k)), HksChunk.Return],
    };

    /// <summary>A function that only loads a number (a marching order's place).</summary>
    private static HksChunk.Function Places(double place) => new() { Constants = [HksChunk.Constant.Number(place)], Instructions = [HksChunk.LoadK(0), HksChunk.Return] };

    /// <summary>A script: optional GETGLOBAL pairs in its main chunk (registrations), then "function name() ... end" per function.</summary>
    private static byte[] Script(string[] mainReads, params (string Name, HksChunk.Function Body)[] functions)
    {
        var main = new HksChunk.Function { Name = "=(none)" };
        foreach (var r in mainReads)
        {
            main.Instructions.Add(Get(main.Constants.Count, 1));
            main.Constants.Add(HksChunk.Constant.Text(r));
        }
        for (int i = 0; i < functions.Length; i++)
        {
            main.Functions.Add(functions[i].Body);
            main.Instructions.Add(Closure(i));
            main.Instructions.Add(HksChunk.SetGlobal(main.Constants.Count));
            main.Constants.Add(HksChunk.Constant.Text(functions[i].Name));
        }
        main.Instructions.Add(HksChunk.Return);
        return new HksChunk { Header = Header, Main = main }.Write();
    }

    /// <summary>A function that reads the given globals and upvalue 0 (Fixed byte 4 = 1 upvalue).</summary>
    private static HksChunk.Function ReadsUpvalue(params string[] globals)
    {
        var f = Reads(globals);
        f.Fixed[4] = 1;
        f.Instructions.Insert(0, 4u);   // GETUPVAL R0, U0
        return f;
    }

    /// <summary>
    /// A script like DS3's common_battle_func.lua: "local MAX = 99" (LOADK R0), then each function made with CLOSURE R1
    /// and, for one with an upvalue, the MOVE pseudo-instruction binding R0. <paramref name="changed"/> sets R0 again
    /// after the functions are made (the local is no constant then).
    /// </summary>
    private static byte[] UpvalueScript(double local, bool changed, params (string Name, HksChunk.Function Body)[] functions)
    {
        var main = new HksChunk.Function { Name = "=(none)" };
        main.Fixed[7] = 2;
        main.Constants.Add(HksChunk.Constant.Number(local));
        main.Instructions.Add(HksChunk.LoadK(0));
        for (int i = 0; i < functions.Length; i++)
        {
            main.Functions.Add(functions[i].Body);
            main.Instructions.Add(Closure(i, 1));
            for (int u = 0; u < HksChunk.Upvalues(functions[i].Body); u++)
                main.Instructions.Add(0u);   // MOVE pseudo-instruction: upvalue = R0
            main.Instructions.Add(HksChunk.SetGlobal(main.Constants.Count) | (1u << 24));
            main.Constants.Add(HksChunk.Constant.Text(functions[i].Name));
        }
        if (changed)
        {
            main.Instructions.Add(HksChunk.LoadK(main.Constants.Count));
            main.Constants.Add(HksChunk.Constant.Number(local + 1));
        }
        main.Instructions.Add(HksChunk.Return);
        return new HksChunk { Header = Header, Main = main }.Write();
    }

    private static BND4 Binder(params (int Id, string Leaf, byte[] Bytes)[] files)
    {
        var bnd = new BND4 { Version = "07D7R6", Format = SoulsFormats.Binder.Format.IDs | SoulsFormats.Binder.Format.Names1 | SoulsFormats.Binder.Format.Names2 | SoulsFormats.Binder.Format.Compression, Unicode = true, Extended = 4 };
        foreach (var (id, leaf, bytes) in files)
            bnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, id, @"N:\GR\data\INTERROOT_win64\script\ai\out\bin\" + leaf, bytes));
        return bnd;
    }

    public static int Run(Action<string, bool> check)
    {
        int before = 0;
        void Check(string what, bool ok) { check(what, ok); if (!ok) before++; }

        // ---- HksChunk ----
        var list = HksChunk.Read(List(("GOAL_A", 100), ("GOAL_B", 200)));
        Check("HKS: a goal list reads back its numbers", list.NumericGlobals() is { Count: 2 } g && g["GOAL_A"] == 100 && g["GOAL_B"] == 200);
        Check("HKS: adding to a goal list skips names it has", list.AddNumericGlobals([("GOAL_A", 5), ("GOAL_C", 300)]) == 1
            && HksChunk.Read(list.Write()).NumericGlobals() is { Count: 3 } g2 && g2["GOAL_A"] == 100 && g2["GOAL_C"] == 300);
        var lib = HksChunk.Read(Script([], ("F1", Reads("X")), ("F2", Reads("Y", "Z"))));
        var functions = lib.GlobalFunctions();
        var lifted = HksChunk.Read(HksChunk.Lifted(lib, [("F2", functions["F2"])]).Write());
        Check("HKS: a function lifted out of its file is defined alone and is the same code",
            functions.Count == 2 && lifted.GlobalFunctions() is { Count: 1 } l && HksChunk.SameCode(l["F2"], functions["F2"])
            && lifted.AssignedGlobals().SequenceEqual(["F2"]) && HksChunk.ReadGlobals(l["F2"]).Order().SequenceEqual(["Y", "Z"]));
        // DS3's common_battle_func.lua: "local MAX = 99" read as an upvalue by Common_Battle_Activate (acts 1-99).
        var withLocal = HksChunk.Read(UpvalueScript(99, false, ("Plain", Reads("X")), ("Common_Battle_Activate", ReadsUpvalue("REGIST_FUNC"))));
        var cba = withLocal.GlobalFunctions()["Common_Battle_Activate"];
        var liftedCba = HksChunk.Read(HksChunk.Lifted(withLocal, [("Ds3_Common_Battle_Activate", cba)]).Write());
        var lm = liftedCba.Main;
        Check("HKS: a function whose upvalue is a file constant is lifted with that constant bound again",
            HksChunk.UpvalueConstants(withLocal, cba) is [{ AsNumber: 99 }]
            && liftedCba.GlobalFunctions() is { Count: 1 } lc && HksChunk.SameCode(lc["Ds3_Common_Battle_Activate"], cba)
            && lm.Instructions.Count == 5 && HksChunk.Op(lm.Instructions[0]) == 1 && HksChunk.A(lm.Instructions[0]) == 1
            && lm.Constants[HksChunk.Bx(lm.Instructions[0])].AsNumber == 99
            && HksChunk.Op(lm.Instructions[1]) == HksChunk.ClosureOp && lm.Instructions[2] == (1u << 15)
            && HksChunk.Op(lm.Instructions[3]) == 7 && lm.Instructions[4] == HksChunk.Return && lm.Fixed[7] >= 2
            && HksChunk.Liftable(withLocal, withLocal.GlobalFunctions()["Plain"]));
        var changedLocal = HksChunk.Read(UpvalueScript(99, true, ("Common_Battle_Activate", ReadsUpvalue())));
        Check("HKS: a function whose upvalue changes after it is made is not liftable",
            !HksChunk.Liftable(changedLocal, changedLocal.GlobalFunctions()["Common_Battle_Activate"]));
        var onLine9 = Reads("REGISTER_GOAL"); onLine9.Fixed[0] = 9;
        var onLine40 = Reads("REGISTER_GOAL"); onLine40.Fixed[0] = 40;
        Check("HKS: the same function on another line is the same code (DS3's and Elden Ring's RegisterTableGoal)",
            HksChunk.SameCode(onLine9, onLine40) && !HksChunk.SameCode(onLine9, Reads("REGISTER_GOAL", "X")));
        Check("HKS: registrations are a Register call's GOAL_ argument",
            AiPort.Registered(HksChunk.Read(Script(["RegisterTableGoal", "GOAL_A", "GOAL_B"]))).SequenceEqual(["GOAL_A"]));

        // DS3's scripts check which think row they run under: a ported row has another number.
        var checks = new HksChunk { Header = Header, Main = new HksChunk.Function { Name = "=(none)", Instructions = [HksChunk.Return] } };
        checks.Main.Functions.Add(new HksChunk.Function
        {
            Constants = [HksChunk.Constant.Text(AiPort.ThinkCall), HksChunk.Constant.Number(110054), HksChunk.Constant.Number(3010), HksChunk.Constant.Number(144040)],
            Instructions = [HksChunk.Return],
        });
        checks.Main.Functions.Add(new HksChunk.Function { Constants = [HksChunk.Constant.Number(110054)], Instructions = [HksChunk.Return] });
        int renumbered = AiPort.RenumberThinkIds(checks, new Dictionary<int, int> { [110054] = 70069054 });
        var reread = HksChunk.Read(checks.Write());
        Check("AI: a DS3 think row a script checks for becomes the ported row, only where the script asks for its row",
            renumbered == 1 && reread.Main.Functions[0].Constants.Select(c => c.AsNumber).SequenceEqual(new double?[] { null, 70069054, 3010, 144040 })
            && reread.Main.Functions[1].Constants[0].AsNumber == 110054);

        // DS3's scripts check their own state effects by DS3's numbers; a ported enemy's are 700,000,000 + DS3 ID.
        // Lua 5.0: op | C << 6 | B << 15 | A << 24, a B / C of 250 + k names constant k.
        static uint Op(int op, int a, int b = 0, int c = 0) => (uint)op | ((uint)c << 6) | ((uint)b << 15) | ((uint)a << 24);
        static uint LoadK(int a, int k) => 1u | ((uint)k << 6) | ((uint)a << 24);
        const int K = 250;
        // K: 0 "HasSpecialEffectId", 1 "TARGET_SELF", 2 5020, 3 "TARGET_ENE_0", 4 3000 (an animation), 5 "AddObserveSpecialEffectAttribute",
        // 6 13020, 7 "GetSpecialEffectActivateInterruptType", 8 0, 9 "AddSubGoal", 10 100 (an effect DS3 doesn't have)
        var spFn = new HksChunk.Function
        {
            Constants = [HksChunk.Constant.Text("HasSpecialEffectId"), HksChunk.Constant.Text("TARGET_SELF"), HksChunk.Constant.Number(5020),
                HksChunk.Constant.Text("TARGET_ENE_0"), HksChunk.Constant.Number(3000), HksChunk.Constant.Text(AiPort.ObserveCall),
                HksChunk.Constant.Number(13020), HksChunk.Constant.Text(AiPort.InterruptCall), HksChunk.Constant.Number(0),
                HksChunk.Constant.Text("AddSubGoal"), HksChunk.Constant.Number(100)],
            Instructions =
            [
                // self:HasSpecialEffectId(TARGET_SELF, 5020)            -> 700005020
                Op(11, 2, 0, K + 0), Get(1, 4), LoadK(5, 2), Op(25, 2, 4, 2),
                // self:HasSpecialEffectId(TARGET_ENE_0, 3000)           -> 690004600: the row of the item that gives it
                Op(11, 2, 0, K + 0), Get(3, 4), LoadK(5, 4), Op(25, 2, 4, 2),
                // goal:AddSubGoal(TARGET_SELF, 3000)                    -> kept: not an effect check
                Op(11, 2, 1, K + 9), Get(1, 4), LoadK(5, 4), Op(25, 2, 4, 1),
                // self:HasSpecialEffectId(TARGET_SELF, 3000)            -> the same, while the AddSubGoal's 3000 stays
                Op(11, 2, 0, K + 0), Get(1, 4), LoadK(5, 4), Op(25, 2, 4, 2),
                // self:HasSpecialEffectId(TARGET_SELF, 100)             -> kept: DS3 has no such effect
                Op(11, 2, 0, K + 0), Get(1, 4), LoadK(5, 10), Op(25, 2, 4, 2),
                // self:AddObserveSpecialEffectAttribute(TARGET_SELF, 13020)
                Op(11, 2, 0, K + 5), Get(1, 4), LoadK(5, 6), Op(25, 2, 4, 1),
                // local r3 = self:GetSpecialEffectActivateInterruptType(0); if r3 == 13020
                Op(11, 3, 0, K + 7), LoadK(5, 8), Op(25, 3, 3, 2), Op(21, 0, 3, K + 6),
                HksChunk.Return,
            ],
        };
        var spConstants = spFn.Constants.ToList();
        var spChunk = new HksChunk { Header = Header, Main = new HksChunk.Function { Name = "=(none)", Instructions = [HksChunk.Return] } };
        spChunk.Main.Functions.Add(spFn);
        var spFound = new SortedDictionary<int, int>();
        int? Row(int id) => AiPort.RowOf(id, e => e != 100, new Dictionary<int, int> { [3000] = 690_004_600 });
        int spRenumbered = AiPort.RenumberSpEffectIds(spChunk, Row, spFound, out int spSkipped);
        var spRead = HksChunk.Read(spChunk.Write()).Main.Functions[0];
        double? LoadedAt(int i) => spRead.Constants[HksChunk.Bx(spRead.Instructions[i])].AsNumber;
        double? ComparedAt(int i) => spRead.Constants[(int)((spRead.Instructions[i] >> 6) & 0x1FF) - K].AsNumber;
        Check("AI: a DS3 SpEffect a script asks about becomes its row, whoever carries it: the enemy port's (700,000,000 + ID) or the item's that gives it; other numbers and effects DS3 lacks stay",
            spRenumbered == 5 && spSkipped == 0 && spFound.SequenceEqual(new SortedDictionary<int, int> { [3000] = 690_004_600, [5020] = 700_005_020, [13020] = 700_013_020 })
            && LoadedAt(2) == 700005020 && LoadedAt(6) == 690004600 && LoadedAt(10) == 3000 && LoadedAt(14) == 690004600 && LoadedAt(18) == 100
            && LoadedAt(22) == 700013020 && ComparedAt(27) == 700013020 && spRead.Constants[4].AsNumber == 3000);
        var othersChunk = new HksChunk { Header = Header, Main = new HksChunk.Function { Name = "=(none)", Instructions = [HksChunk.Return] } };
        othersChunk.Main.Functions.Add(new HksChunk.Function
        {
            Constants = spConstants,
            Instructions = [Op(11, 2, 0, K + 5), Get(3, 4), LoadK(5, 6), Op(25, 2, 4, 1), Op(11, 3, 0, K + 7), LoadK(5, 8), Op(25, 3, 3, 2), Op(21, 0, 3, K + 6), HksChunk.Return],
        });
        Check("AI: what a script asks: its effects are listed once each, observed ones of the player too",
            AiPort.AskedEffects([new BND4 { Files = [new BinderFile { ID = 1, Name = "a_battle.lua", Bytes = othersChunk.Write() }] }]).SequenceEqual([13020])
            && AiPort.RenumberSpEffectIds(othersChunk, Row, null, out _) == 2);
        Check("AI: what the player does by itself has one row in both games: rolling 440 is Elden Ring's 430, water 4300 is 4190, lying down stays 90; a weapon move's port knows them too",
            Row(440) == 430 && Row(4300) == 4190 && Row(90) == 90 && Row(4101) == 4101 && Row(100) is null && ScriptMarks.OfPlayer(440) && !ScriptMarks.OfPlayer(30));
        Check("AI: what the shared scripts read off an enemy at rest (run on patrol, stop at each point, leave the formation) keeps its number for DS3's map scripts too",
            new[] { 5000, 5001, 5002 }.All(id => ChrEffects.SpEffectId(id) == id && !ScriptMarks.OfPlayer(id)));
        Check("effects: the report port-weapons leaves names each effect's row; skipped ones and the header are none",
            SpEffectPort.ReadReport(["DS3 effect\tDS3 name\tElden Ring effect\thow\tdetail", "103504000\tMiracle - Replenishment\t690050400\tvalues\t", "3020\t\t-1\tskipped\tx"])
                .SequenceEqual(new Dictionary<int, int> { [103504000] = 690050400 }));

        // ---- AiPort ----
        // Elden Ring: goal 223000 is its own; logic 10000 is the same as DS3's; Common_Func is Elden Ring's.
        var erCommon = Binder(
            (1000, "goal_list.lua", List(("GOAL_COMMON_Wait", 2000), ("GOAL_ErOwn_223000_Battle", 223000))),
            (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))),
            (1002, "common_func.lua", Script([], ("Common_Func", Reads("A")))),
            (1003, "000100_platoon.lua", Script([], ("Platoon000100_Initialize", Reads()), ("Platoon000100_Activate", Places(1)), ("Platoon000100_Update", Reads("Platoon_Common_Act")))),
            (1005, "010000_logic.lua", Script([], ("Common10000_Logic", Reads()))),
            (1000000, "aiCommon.luagnl", new LUAGNL(false, true) { Globals = ["GOAL_COMMON_Wait", "Common_Func"] }.Write()),
            (1000001, "aiCommon.luainfo", new LUAINFO(false, true) { Goals = [new LUAINFO.Goal(2000, "Wait", false, false)] }.Write()));
        // DS3: the Jailer's goal is 223000 too; its battle script needs DS3's enemy step goal (a function goal in its
        // own common file) and a helper only DS3's common_func.lua has, which can't come whole (it would replace
        // Elden Ring's Common_Func with other code).
        var ds3Common = Binder(
            (1000, "goal_list.lua", List(("GOAL_Jailer_223000_Battle", 223000), ("GOAL_EnemyStep", 2603))),
            (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))),
            // DS3's Common_Func reads a file-level local as an upvalue, like DS3's Common_Battle_Activate (MAX = 99).
            (1002, "common_func.lua", UpvalueScript(99, false, ("Common_Func", ReadsUpvalue("B")), ("DS3Only_Helper", Reads("C_Unknown")))),
            (1003, "enemy_step.lua", Script([], ("EnemyStep_Activate", Reads("Common_Func")))),
            (1000000, "aiCommon.luagnl", new LUAGNL(false, true) { Globals = ["GOAL_Jailer_223000_Battle"] }.Write()));
        var ds3Map = Binder((1100, "223000_battle.lua", Script(["RegisterTableGoal", "GOAL_Jailer_223000_Battle"],
            ("Jailer223000_Act01", Reads("GOAL_EnemyStep", "DS3Only_Helper", "Common_Func")))),
            (1101, "000300_platoon.lua", Script([], ("Platoon000300_Activate", Places(3.5)), ("Platoon000300_Update", Reads("Platoon_Common_Act")))));
        var ai = new AiPort(erCommon, new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", ds3Common), ("/script/m39_00_00_00.luabnd.dcx", ds3Map)]);
        var (battle, note) = ai.PortBattle(223000);
        Check($"AI: a DS3 goal whose number Elden Ring uses moves to a free one ({battle}, {note})", battle == AiPort.FirstRemapped);
        Check("AI: the logic both games have under one name and number stays", ai.PortLogic(10000).Er == 10000);
        Check("AI: the DS3 common file the script needs comes along, its function goal keeps DS3's free number",
            ai.Libraries.Select(s => s.Leaf).SequenceEqual(["enemy_step.lua"]) && ai.NewGoals.GetValueOrDefault("GOAL_EnemyStep") == 2603);
        Check("AI: the goal list learns the moved goal", ai.NewGoals.GetValueOrDefault("GOAL_Jailer_223000_Battle") == AiPort.FirstRemapped);
        Check("AI: nothing is missing (the helper is lifted out of the file that can't come)", ai.Missing.Count == 0);

        // DS3's aicommon SkeletonKingDefault_Battle.lua (High Lord Wolnir) still calls REGISTER_GOAL_NO_SUB_GOAL on the
        // Nameless King's goal; the goal's script is the one that gives it a table (m32's 501000_battle.lua).
        string[] strayCall = ["REGISTER_GOAL_NO_SUB_GOAL", "GOAL_King_501000_Battle", "RegisterTableGoal", "GOAL_Wolnir_516001_Battle"];
        Check("HKS: a REGISTER_GOAL_ option call names a goal, only RegisterTableGoal defines one",
            AiPort.Registered(HksChunk.Read(Script(strayCall))).SequenceEqual(["GOAL_King_501000_Battle", "GOAL_Wolnir_516001_Battle"])
            && AiPort.Registered(HksChunk.Read(Script(strayCall)), tablesOnly: true).SequenceEqual(["GOAL_Wolnir_516001_Battle"]));
        var strayCommon = Binder(
            (1000, "goal_list.lua", List(("GOAL_King_501000_Battle", 501000), ("GOAL_Wolnir_516001_Battle", 516001))),
            (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))),
            (1002, "WolnirDefault_Battle.lua", Script(strayCall, ("Wolnir_Act01", Reads()))));
        var strayMap = Binder((1100, "501000_battle.lua", Script(["RegisterTableGoal", "GOAL_King_501000_Battle"], ("King_Act01", Reads()))));
        var strayAi = new AiPort(erCommon, new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", strayCommon), ("/script/m32_00_00_00.luabnd.dcx", strayMap)]);
        var (kingGoal, kingNote) = strayAi.PortBattle(501000);
        var kingBinder = kingGoal is { } kg ? strayAi.Finish().FirstOrDefault(o => o.Path.Equals(AiPort.BattlePath(kg), StringComparison.OrdinalIgnoreCase)).Bytes : null;
        var kingScript = kingBinder is null ? null : BND4.Read(kingBinder).Files.FirstOrDefault(f => f.Name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase));
        Check($"AI: a goal's script is the one that defines it, not one that only sets an option on it ({kingGoal}, {kingNote})",
            kingScript is not null && HksChunk.Read(kingScript.Bytes).DefinedGlobals().SequenceEqual(["King_Act01"]));
        var outputs = ai.Finish();
        var goalBinder = outputs.FirstOrDefault(o => o.Path == AiPort.BattlePath(AiPort.FirstRemapped));
        Check("AI: the goal gets a binder of its own with the script and its global list",
            goalBinder.Bytes is not null && BND4.Read(goalBinder.Bytes) is var gb && gb.Files.Count == 2 && gb.Files[0].ID == 1000
            && LUAGNL.Read(gb.Files[1].Bytes).Globals.SequenceEqual(["Jailer223000_Act01"]));
        var common = outputs.FirstOrDefault(o => o.Path == AiPort.CommonPath);
        var commonBnd = common.Bytes is null ? null : BND4.Read(common.Bytes);
        var leaves = commonBnd?.Files.Select(f => ItemText.Leaf(f.Name)).ToList() ?? [];
        Check($"AI: aicommon gets DS3's common file and the lifted helper, never DS3's common_func.lua whole ({string.Join(",", leaves)})",
            leaves.Contains("enemy_step.lua") && leaves.Contains("common_func_ds3.lua") && leaves.Count(l => l == "common_func.lua") == 1);
        // A group's marching order (GroupLeaders): DS3's 300 is another one than Elden Ring's.
        var order = commonBnd?.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "900300_platoon.lua") is { } orderFile ? HksChunk.Read(orderFile.Bytes) : null;
        var shared100 = commonBnd?.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "000100_platoon.lua") is { } sharedFile ? HksChunk.Read(sharedFile.Bytes) : null;
        Check($"AI: a DS3 group's marching order comes under a number of its own, with DS3's places and Elden Ring's functions ({string.Join(",", order?.DefinedGlobals() ?? [])})",
            order is not null && order.DefinedGlobals().SequenceEqual(["Platoon900300_Initialize", "Platoon900300_Activate", "Platoon900300_Update"])
            && order.GlobalFunctions()["Platoon900300_Activate"].Constants.Single().AsNumber == 3.5
            && shared100?.GlobalFunctions()["Platoon000100_Activate"].Constants.Single().AsNumber == 1
            && LUAGNL.Read(commonBnd!.Files.First(f => f.ID == 1000000).Bytes).Globals.Contains("Platoon900300_Activate"));
        // DS3 files that come along whole call lifted functions as they load (Gunda_battle.lua: RegisterTableGoal):
        // the binder loads in ID order, so lifted files must come first (Gundyr stood still on 1.0.718).
        var byLeaf = commonBnd?.Files.ToDictionary(f => ItemText.Leaf(f.Name), f => f.ID) ?? [];
        Check("AI: lifted DS3 functions load before the DS3 files that came along whole",
            byLeaf.TryGetValue("common_func_ds3.lua", out var liftedId) && byLeaf.TryGetValue("enemy_step.lua", out var libId) && liftedId < libId);
        Check("AI: aicommon's goal list and global list carry the new names, Elden Ring's numbers untouched",
            commonBnd is not null && HksChunk.Read(commonBnd.Files.First(f => f.ID == 1000).Bytes).NumericGlobals() is var goals
            && goals["GOAL_ErOwn_223000_Battle"] == 223000 && goals["GOAL_Jailer_223000_Battle"] == AiPort.FirstRemapped && goals["GOAL_EnemyStep"] == 2603
            && LUAGNL.Read(commonBnd.Files.First(f => f.ID == 1000000).Bytes).Globals is var gnl && gnl.Contains("DS3Only_Helper") && gnl.Contains("EnemyStep_Activate"));

        // Sister Friede: her phase-2/3 row's logic (602010) switches to her phase-1 goal (602000) once she has 13139. Elden
        // Ring loads a goal's binder only for rows naming it, and only phase-1 Friede's row (disabled by then) named it,
        // so phase-3 Friede stood still (1.0.961). A goal another script names also loads with aicommon.
        var friedeCommon = Binder(
            (1000, "goal_list.lua", List(("GOAL_P1_602000_Battle", 602000), ("GOAL_P2_602010_Battle", 602010))),
            (1001, "logic_list.lua", List(("LOGIC_ID_P2_602010", 602010))));
        var friedeMap = Binder(
            (1100, "602000_battle.lua", Script(["RegisterTableGoal", "GOAL_P1_602000_Battle"], ("P1_Act01", Reads()))),
            (1101, "602010_battle.lua", Script(["RegisterTableGoal", "GOAL_P2_602010_Battle"], ("P2_Act01", Reads()))),
            (1102, "602010_logic.lua", Script([], ("P2_602010_Logic", Reads("GOAL_P1_602000_Battle", "GOAL_P2_602010_Battle")))));
        var friedeAi = new AiPort(erCommon, new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", friedeCommon), ("/script/m45_00_00_00.luabnd.dcx", friedeMap)]);
        var p2Battle = friedeAi.PortBattle(602010).Er;
        var p2Logic = friedeAi.PortLogic(602010).Er;
        var friedeOut = friedeAi.Finish();
        var friedeCommonBnd = friedeOut.FirstOrDefault(o => o.Path == AiPort.CommonPath).Bytes is { } fc ? BND4.Read(fc) : null;
        var friedeLeaves = friedeCommonBnd?.Files.Select(f => ItemText.Leaf(f.Name)).ToList() ?? [];
        Check($"AI: a goal a logic switches to (Friede's phase-1 goal from her phase-3 logic) loads with aicommon; binders stay ({string.Join(",", friedeLeaves)})",
            p2Battle == 602010 && p2Logic == 602010 && friedeLeaves.Contains("602000_battle.lua") && friedeLeaves.Contains("602010_battle.lua")
            && !friedeLeaves.Contains("602010_logic.lua")
            && friedeOut.Any(o => o.Path == AiPort.BattlePath(602010)) && friedeOut.Any(o => o.Path == AiPort.BattlePath(602000))
            && friedeCommonBnd is not null && LUAGNL.Read(friedeCommonBnd.Files.First(f => f.ID == 1000000).Bytes).Globals.Contains("P1_Act01")
            && friedeAi.ReportLines().Any(l => l.Contains("GOAL_P1_602000_Battle (602000_battle.lua, named by 602010_logic.lua)")));
        // The Cathedral's giants: Elden Ring's list still has their logic's name and number, but no script for it. And a goal
        // of DS3's common scripts that the enemy's own script sets options for (the castle knights' bow).
        var giantCommon = Binder(
            (1000, "goal_list.lua", List(("GOAL_Giant_302100_Battle", 302100), ("GOAL_KnightBow", 2700))),
            (1001, "logic_list.lua", List(("LOGIC_ID_Giant_302100", 302100), ("LOGIC_ID_Common10000", 10000))),
            (1003, "knight_bow.lua", Script([], ("KnightBow_Activate", Reads("GOAL_COMMON_Wait")))));
        var giantMap = Binder(
            (1100, "302100_battle.lua", Script(["RegisterTableGoal", "GOAL_Giant_302100_Battle", "REGISTER_GOAL_NO_SUB_GOAL", "GOAL_KnightBow"], ("Giant_Act01", Reads("GOAL_KnightBow")))),
            (1101, "302100_logic.lua", Script([], ("Giant_302100_Logic", Reads("GOAL_Giant_302100_Battle")))));
        var listsGiant = Binder((1000, "goal_list.lua", List(("GOAL_COMMON_Wait", 2000))), (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000), ("LOGIC_ID_Giant_302100", 302100))));
        var giantAi = new AiPort(listsGiant, new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", giantCommon), ("/script/m35_00_00_00.luabnd.dcx", giantMap)]);
        int? giantLogic = giantAi.PortLogic(302100).Er, giantBattle = giantAi.PortBattle(302100).Er;
        Check("AI: a logic Elden Ring only lists by name is DS3's script under the same number, one it has a script for stays its own",
            giantLogic == 302100 && giantBattle == 302100 && giantAi.Finish().Any(o => o.Path == AiPort.LogicPath(302100)) && giantAi.ReportLines().Any(l => l.Contains("LOGIC_ID_Giant_302100=302100"))
            && new AiPort(listsGiant, new DCX.NoCompressionInfo(), path => path == AiPort.LogicPath(302100), [("/script/aicommon.luabnd.dcx", giantCommon), ("/script/m35_00_00_00.luabnd.dcx", giantMap)])
                is var has && has.PortLogic(302100).Er == 302100 && !has.Finish().Any(o => o.Path == AiPort.LogicPath(302100)));
        Check("AI: the DS3 common script of a goal comes along also when the enemy's script only sets that goal's options",
            giantAi.Libraries.Select(l => l.Leaf).SequenceEqual(["knight_bow.lua"]) && giantAi.NewGoals.GetValueOrDefault("GOAL_KnightBow") == 2700);
        var jailerOnly = ai.ReportLines().FirstOrDefault(l => l.Contains("goals another script switches to")) ?? "";
        Check($"AI: a goal only its own row names stays out of aicommon ({jailerOnly})", jailerOnly.StartsWith("# 0 ", StringComparison.Ordinal));

        // Common_Func is in both games with other code (DS3 reads B, Elden Ring A): ported scripts and DS3's files that
        // came along read DS3's under a name of its own; Elden Ring's own scripts keep theirs (Friede, 2026-11-27).
        var jailerChunk = goalBinder.Bytes is null ? null : HksChunk.Read(BND4.Read(goalBinder.Bytes).Files[0].Bytes);
        var step = commonBnd?.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "enemy_step.lua") is { } sf ? HksChunk.Read(sf.Bytes) : null;
        var liftedFile = commonBnd?.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "common_func_ds3.lua") is { } lf ? HksChunk.Read(lf.Bytes) : null;
        var erFunc = commonBnd?.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "common_func.lua") is { } ef ? HksChunk.Read(ef.Bytes) : null;
        Check("AI: a common function both games define with other code is DS3's under Ds3_ for ported scripts and DS3 files, Elden Ring's stays for its own",
            ai.Ds3Renamed.GetValueOrDefault("Common_Func") == "Ds3_Common_Func"
            && jailerChunk is not null && jailerChunk.ReadGlobals().Contains("Ds3_Common_Func") && !jailerChunk.ReadGlobals().Contains("Common_Func")
            && step is not null && step.ReadGlobals().Contains("Ds3_Common_Func") && !step.ReadGlobals().Contains("Common_Func")
            && liftedFile is not null && liftedFile.GlobalFunctions() is var liftedFns && liftedFns.ContainsKey("Ds3_Common_Func") && liftedFns.ContainsKey("DS3Only_Helper")
            && HksChunk.ReadGlobals(liftedFns["Ds3_Common_Func"]).Contains("B") && HksChunk.UpvalueConstants(liftedFile, liftedFns["Ds3_Common_Func"]) is [{ AsNumber: 99 }]
            && erFunc is not null && erFunc.GlobalFunctions().ContainsKey("Common_Func") && HksChunk.ReadGlobals(erFunc.GlobalFunctions()["Common_Func"]).Contains("A"));
        var renameChunk = HksChunk.Read(Script([], ("F", Reads("Common_Func", "Other"))));
        Check("HKS: renaming a global read changes only reads of that name",
            renameChunk.RenameGlobalReads(new Dictionary<string, string> { ["Common_Func"] = "Ds3_Common_Func" }) == 1
            && renameChunk.ReadGlobals().OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(["Ds3_Common_Func", "Other"]) && renameChunk.AssignedGlobals().Contains("F"));

        // An engine call only DS3's program has (AiPort.EngineCalls): the wolves of Ariandel ask whether the player has
        // them locked on, "local r = ai:IsLockOnTarget(TARGET_ENE_0, TARGET_SELF)" with ai in R1 (604000_battle.lua).
        HksChunk.Function asks(string second) => new()
        {
            Constants = [HksChunk.Constant.Text("IsLockOnTarget"), HksChunk.Constant.Text("TARGET_ENE_0"), HksChunk.Constant.Text(second)],
            Instructions = [Op(11, 12, 1, 250), Get(1, 14), Get(2, 15), Op(25, 12, 4, 2), HksChunk.Return],
        };
        var wolfDs3 = Binder((1000, "goal_list.lua", List(("GOAL_Wolf_604000_Battle", 604000))), (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))));
        var wolfMap = Binder((1100, "604000_battle.lua", Script(["RegisterTableGoal", "GOAL_Wolf_604000_Battle"], ("Wolf_Act", asks("TARGET_SELF")), ("Other_Act", asks("TARGET_FRI_0")),
            ("Greet_Act", Reads("NPC_ATK_Gesture03", "NPC_ATK_Gesture00", "NPC_ATK_R1")))));
        var wolfAi = new AiPort(erCommon, new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", wolfDs3), ("/script/m45_00_00_00.luabnd.dcx", wolfMap)]);
        var wolfGoal = wolfAi.PortBattle(604000).Er ?? 0;
        var wolfOut = wolfAi.Finish();
        var wolf = HksChunk.Read(BND4.Read(wolfOut.First(o => o.Path == AiPort.BattlePath(wolfGoal)).Bytes).Files[0].Bytes).GlobalFunctions();
        var act = wolf["Wolf_Act"];
        Check("AI: a call only DS3's program has becomes a call of a function Elden Ring can run, in place (ai and the first argument passed); one of another shape stays",
            act.Instructions.Count == 5 && act.Instructions[0] == Op(0, 13, 1, 0) && HksChunk.Op(act.Instructions[1]) == 5 && HksChunk.A(act.Instructions[1]) == 12
            && act.Constants[HksChunk.Bx(act.Instructions[1])].AsString == "Ds3_IsLockOnTarget" && act.Instructions[2] == Get(1, 14) && act.Instructions[3] == Op(25, 12, 3, 2)
            && wolf["Other_Act"].Instructions[0] == Op(11, 12, 1, 250) && wolfAi.ReportLines().Any(l => l.Contains("1 engine calls Elden Ring lacks") && l.Contains("1 calls of a shape")));
        Check("AI: a person's script asks for Elden Ring's number of the gesture DS3's number means (3 bows, 0 beckons), once each",
            HksChunk.ReadGlobals(wolf["Greet_Act"]).Order(StringComparer.Ordinal).SequenceEqual(["NPC_ATK_Gesture00", "NPC_ATK_Gesture14", "NPC_ATK_R1"])
            && wolf["Greet_Act"].Instructions[0] is var bow && wolf["Greet_Act"].Constants[HksChunk.Bx(bow)].AsString == "NPC_ATK_Gesture00"
            && wolfAi.ReportLines().Any(l => l.Contains("2 gestures in 1 people's scripts")));
        var wolfCommon = BND4.Read(wolfOut.First(o => o.Path == AiPort.CommonPath).Bytes);
        var lockedOn = wolfCommon.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "engine_calls_ds3.lua") is { } ec ? HksChunk.Read(ec.Bytes).GlobalFunctions().GetValueOrDefault("Ds3_IsLockOnTarget") : null;
        Check("AI: the function asks whether the enemy is in front of who looks at it, through a call Elden Ring's own scripts use; aicommon's global list names it",
            lockedOn is { } lo && lo.Fixed[5] == 2 && lo.Constants[0].AsString == "IsInsideTargetEx" && lo.Instructions[0] == Op(11, 2, 0, 250) && lo.Instructions[6] == Op(25, 2, 7, 2)
            && lo.Instructions[7] == Op(27, 2, 2, 0) && lo.Constants[HksChunk.Bx(lo.Instructions[1])].AsString == "TARGET_SELF" && lo.Instructions[2] == Op(0, 5, 1, 0)
            && LUAGNL.Read(wolfCommon.Files.First(f => f.ID == 1000000).Bytes).Globals.Contains("Ds3_IsLockOnTarget") && !ai.ReportLines().Any(l => l.Contains("engine_calls")));

        // A logic of a DS3 enemy's own starts as Elden Ring's common one does (OwnLogic): notes cleared, ladders seen to.
        BND4 startCommon(params string[] functions) => Binder((1000, "goal_list.lua", List(("GOAL_COMMON_Wait", 2000))), (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))),
            (1002, "common_logic_func.lua", Script([], [.. functions.Select(f => (f, Reads()))])), (1000000, "aiCommon.luagnl", new LUAGNL(false, true).Write()));
        var ownDs3 = Binder((1000, "goal_list.lua", List(("GOAL_COMMON_Wait", 2000))), (1001, "logic_list.lua", List(("LOGIC_ID_Wolf604000", 604000), ("LOGIC_ID_Hole123000", 123000))),
            (1002, "common_logic_func.lua", Script([], (OwnLogic.Shared, Reads()))));
        var ownMap = Binder((1100, "604000_logic.lua", Script([], ("Wolf604000_Logic", Reads(OwnLogic.Shared)))), (1101, "123000_logic.lua", Script([], ("Hole123000_Logic", Reads("GOAL_COMMON_Wait")))));
        (AiPort Ai, string[] Wolf, HksChunk.Function? Start, bool Listed) started(params string[] functions)
        {
            var port = new AiPort(startCommon(functions), new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", ownDs3), ("/script/m45_00_00_00.luabnd.dcx", ownMap)]);
            port.PortLogic(604000);
            port.PortLogic(123000);
            var files = port.Finish();
            var common = files.FirstOrDefault(o => o.Path == AiPort.CommonPath).Bytes is { } c ? BND4.Read(c) : null;
            return (port, [.. HksChunk.ReadGlobals(HksChunk.Read(BND4.Read(files.First(o => o.Path == AiPort.LogicPath(604000)).Bytes).Files[0].Bytes).GlobalFunctions()["Wolf604000_Logic"])],
                common?.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "own_logic_ds3.lua") is { } o ? HksChunk.Read(o.Bytes).GlobalFunctions().GetValueOrDefault(OwnLogic.Name) : null,
                common is not null && LUAGNL.Read(common.Files.First(f => f.ID == 1000000).Bytes).Globals.Contains(OwnLogic.Name));
        }
        var ownStart = started([.. OwnLogic.Calls]);
        Check("AI: a DS3 logic that hands over to the shared one clears the notes and sees to ladders first, as Elden Ring's common logic does; one that doesn't hand over stays",
            ownStart.Wolf.SequenceEqual([OwnLogic.Name]) && ownStart.Listed && ownStart.Ai.ReportLines().Any(l => l.Contains("1 logics of DS3's own start") && l.Contains("604000_logic.lua"))
            && ownStart.Start is { } start && start.Fixed[5] == 1 && start.Fixed[7] == 3
            && start.Instructions.Where(i => HksChunk.Op(i) == 5).Select(i => start.Constants[HksChunk.Bx(i)].AsString).SequenceEqual(OwnLogic.Calls)
            // "if the second says it did something, that was all": true goes on to the jump over the last call.
            && start.Instructions[5] == Op(25, 1, 2, 2) && start.Instructions[6] == Op(24, 1, 1, 0) && start.Instructions[7] == PathActs.JumpTo(7, 9)
            && start.Instructions[8] == PathActs.JumpTo(8, 12) && start.Instructions[12] == HksChunk.Return && start.Instructions.Count == 13);
        var ownMissing = started(OwnLogic.Shared);
        Check("AI: ... and hands over as before when Elden Ring's shared scripts lack those two", ownMissing.Wolf.SequenceEqual([OwnLogic.Shared]) && ownMissing.Start is null);

        // DS3 loads a map's scripts into one place: of two functions of one name the last counts for both (AiPort.LastDefinitions).
        // The serpent-men's second script comes after the first in their map; two maps that disagree settle nothing.
        byte[] serpent(string act, string dodge) => Script(["RegisterTableGoal", "GOAL_Serpent_139010_Battle"], ("Serpent_Act", Reads(act)), ("Serpent_Dodge", Reads(dodge)));
        byte[] copied(string act, string dodge) => Script([], ("Serpent_Act", Reads(act)), ("Serpent_Dodge", Reads(dodge)));
        var serpentAi = new AiPort(erCommon, new DCX.NoCompressionInfo(), _ => false,
        [
            ("/script/aicommon.luabnd.dcx", Binder((1000, "goal_list.lua", List(("GOAL_Serpent_139010_Battle", 139010))), (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))))),
            ("/script/m30_00_00_00.luabnd.dcx", Binder((1058, "139010_battle.lua", serpent("FirstAct", "FirstDodge")))),
            ("/script/m32_00_00_00.luabnd.dcx", Binder((1212, "139020_battle.lua", copied("SecondAct", "SecondDodge")), (1211, "139010_battle.lua", serpent("FirstAct", "FirstDodge")))),
            ("/script/m35_00_00_00.luabnd.dcx", Binder((1100, "139030_battle.lua", Script([], ("Serpent_Dodge", Reads("ThirdDodge")))), (1101, "139010_battle.lua", serpent("FirstAct", "FirstDodge")))),
        ]);
        var serpentGoal = serpentAi.PortBattle(139010).Er ?? 0;
        var serpentMan = HksChunk.Read(BND4.Read(serpentAi.Finish().First(o => o.Path == AiPort.BattlePath(serpentGoal)).Bytes).Files[0].Bytes).GlobalFunctions();
        Check("AI: a function a later script of the same DS3 map replaces is ported as the last one, unless the maps disagree",
            HksChunk.ReadGlobals(serpentMan["Serpent_Act"]).SequenceEqual(["SecondAct"]) && HksChunk.ReadGlobals(serpentMan["Serpent_Dodge"]).SequenceEqual(["FirstDodge"])
            && serpentAi.ReportLines().Any(l => l.Contains("DS3 functions another script") && l.Contains("139010_battle.lua: Serpent_Act") && !l.Contains("139010_battle.lua: Serpent_Dodge")));

        // A call Elden Ring takes one value more of (AiPort.LongerCalls): "if r1 == 7 then ai:ChangeEquipItem(2) end; ai:Go()"
        // of a DS3 person, with a jump to the call itself ("x and 2 or 3" ends on one) and one over it.
        static uint jump(int from, int to) => Op(20, 0) | (uint)(to - from - 1 + 131071) << 6;
        HksChunk.Function picks(int values) => new()
        {
            Constants = [HksChunk.Constant.Text("ChangeEquipItem"), HksChunk.Constant.Number(2), HksChunk.Constant.Number(7), HksChunk.Constant.Text("Go")],
            Instructions =
            [
                Op(21, 0, 1, 252), jump(1, 7), Op(11, 3, 0, 250), LoadK(5, 1), jump(4, 6), LoadK(5, 2), Op(25, 3, values + 2, 1),
                Op(11, 3, 0, 253), Op(25, 3, 2, 1), jump(9, 1), HksChunk.Return,
            ],
        };
        var thief = HksChunk.Read(Script([], ("Thief_Act", picks(1)), ("Odd_Act", picks(2))));
        int given = thief.AddArguments(AiPort.LongerCalls, out int notGiven);
        var drink = thief.GlobalFunctions()["Thief_Act"];
        Check("AI: a call Elden Ring takes one value more of gets it (a person's ChangeEquipItem: the quick items), and every jump still goes where it went",
            given == 1 && notGiven == 1 && drink.Instructions.Count == 12 && HksChunk.Op(drink.Instructions[6]) == 1 && HksChunk.A(drink.Instructions[6]) == 6
            && drink.Constants[HksChunk.Bx(drink.Instructions[6])].AsNumber == 0 && drink.Instructions[7] == Op(25, 3, 4, 1) && drink.Fixed[7] >= 7
            && drink.Instructions[1] == jump(1, 8) && drink.Instructions[4] == jump(4, 6) && drink.Instructions[10] == jump(10, 1)
            && thief.GlobalFunctions()["Odd_Act"].Instructions.SequenceEqual(picks(2).Instructions));

        // A person's leaping attack (PersonMoves): "if r1 == 7 then r0:AddSubGoal(<kind>, 10, NPC_ATK_Up_R2, <target>, 999, 0, 0) end; r0:Go()".
        HksChunk.Function leaps(string key, int values) => new()
        {
            Constants = [HksChunk.Constant.Text("AddSubGoal"), HksChunk.Constant.Text("GOAL_COMMON_AttackTunableSpin"), HksChunk.Constant.Number(10), HksChunk.Constant.Text(key),
                HksChunk.Constant.Text("TARGET_ENE_0"), HksChunk.Constant.Number(999), HksChunk.Constant.Number(0), HksChunk.Constant.Number(7), HksChunk.Constant.Text("Go")],
            Instructions =
            [
                Op(21, 0, 1, 257), jump(1, 11), Op(11, 3, 0, 250), Op(5, 5) | 1u << 6, LoadK(6, 2), Op(5, 7) | 3u << 6, Op(5, 8) | 4u << 6, LoadK(9, 5), LoadK(10, 6), LoadK(11, 6),
                Op(25, 3, values + 2, 1), Op(11, 3, 0, 258), Op(25, 3, 2, 1), jump(13, 2), HksChunk.Return,
            ],
        };
        var knight = HksChunk.Read(Script([], ("Leap_Act", leaps(PersonMoves.Leap, 7)), ("Light_Act", leaps("NPC_ATK_R1", 7)), ("Odd_Act", leaps(PersonMoves.Leap, 6))));
        int leapt = PersonMoves.Rewrite(knight, out int notLeapt);
        var leapAct = knight.GlobalFunctions()["Leap_Act"];
        Check("AI: a DS3 person's leaping attack calls the function that jumps first, with the values it had, and every jump still goes where it went",
            leapt == 1 && notLeapt == 1 && leapAct.Instructions.Count == 16 && leapAct.Instructions[2] == Op(0, 4) && HksChunk.Op(leapAct.Instructions[3]) == 5 && HksChunk.A(leapAct.Instructions[3]) == 3
            && leapAct.Constants[HksChunk.Bx(leapAct.Instructions[3])].AsString == PersonMoves.Function && leapAct.Instructions[11] == Op(25, 3, 9, 1)
            && leapAct.Instructions[1] == jump(1, 12) && leapAct.Instructions[14] == jump(14, 2)
            && knight.GlobalFunctions()["Light_Act"].Instructions.SequenceEqual(leaps("NPC_ATK_R1", 7).Instructions));
        var leap = PersonMoves.Build(HksChunk.Read(Script([], ("Any", leaps("NPC_ATK_R1", 7)))).Main);
        Check("AI: the leaping attack of DS3's people is Elden Ring's own: a jump forward, then the strong attack",
            HksChunk.ReadGlobals(leap).SequenceEqual(["GOAL_COMMON_AttackTunableSpin", "NPC_ATK_Up_Jump", "NPC_ATK_R2"])
            && leap.Instructions.Count(i => HksChunk.Op(i) == 25) == 2 && leap.Fixed[5] == 8 && leap.Fixed[7] == 17);

        // A way that ends short of the target: the shared functions of common_logic_func.lua learn DS3's acts.
        HksChunk.Function Acts(bool home)
        {
            // number == 0 / 1 / 3 as Elden Ring tests them: EQ, a jump to the next test, AddSubGoal(<the goal for it>).
            var f = new HksChunk.Function { Constants = [HksChunk.Constant.Text("GetActTypeOnFailedPathEnd"), HksChunk.Constant.Number(1), HksChunk.Constant.Number(3),
                HksChunk.Constant.Text("AddSubGoal"), HksChunk.Constant.Text("home"), HksChunk.Constant.Text("sideways")] };
            f.Fixed[7] = 18;
            const int to = 131071;
            f.Instructions = [Op(21, 0, K + 1, 2), 20u | (uint)(to + 3) << 6, Op(11, 6, 1, K + 3), Get(4, 8), 20u | (uint)(to + 4) << 6,
                Op(21, 0, K + 2, 2), 20u | (uint)(to + 2) << 6, Op(11, 6, 1, K + 3), Get(5, 8), HksChunk.Return];
            if (home)
                f.Constants[3] = HksChunk.Constant.Text("AddTopGoal");
            return f;
        }
        string? Asked(HksChunk.Function f, int number)
        {
            string? goal = null;
            for (int at = 0, steps = 0; steps < 100; at++, steps++)
            {
                uint i = f.Instructions[at];
                if (i == HksChunk.Return)
                    return goal;
                if (HksChunk.Op(i) == 21 && f.Constants[HksChunk.B(i) - K].AsNumber == number)
                    at++;
                else if (HksChunk.Op(i) == 20)
                    at += HksChunk.Bx(i) - 131071;
                else if (HksChunk.Op(i) == 5)
                    goal = f.Constants[HksChunk.Bx(i)].AsString;
                else if (HksChunk.Op(i) == 1 && HksChunk.A(i) == 9)
                    goal += " " + f.Constants[HksChunk.Bx(i)].AsNumber;
            }
            return "no end";
        }
        var pathLogic = HksChunk.Read(Script([], ("_COMMON_Add_On_FailedPathGoal", Acts(false)), ("_COMMON_AddReturnLimitGoal", Acts(true))));
        bool taught = PathActs.Patch(pathLogic);
        var pathFunctions = HksChunk.Read(pathLogic.Write()).GlobalFunctions();
        Check("AI: an enemy that can't reach its target waits, walks about or walks home as DS3's number says, and Elden Ring's own numbers stay",
            taught && new[] { 0, 1, 3, 11, 12, 13 }.Select(n => Asked(pathFunctions["_COMMON_Add_On_FailedPathGoal"], n)).SequenceEqual([null, "home", "sideways",
                "GOAL_COMMON_Wait_On_FailedPath -1", "GOAL_COMMON_Wait_On_FailedPath 2", "GOAL_COMMON_WalkAround_On_FailedPath -1"])
            && Enumerable.Range(0, 5).Select(PathActs.Of).SequenceEqual([0, 11, 12, 13, 1]));
        Check("AI: at the end of its range it walks home whatever DS3's number is; scripts of another shape are left alone",
            new[] { 1, 3, 11, 12, 13 }.Select(n => Asked(pathFunctions["_COMMON_AddReturnLimitGoal"], n)).SequenceEqual(["home", "sideways", "home", "home", "home"])
            && !PathActs.Patch(HksChunk.Read(Script([], ("_COMMON_Add_On_FailedPathGoal", Reads("TARGET_SELF")), ("_COMMON_AddReturnLimitGoal", Acts(true))))));

        // The shared fight logic in little: a target, or a search for one, is a fight.
        HksChunk.Function FightLogic(string asks) => new()
        {
            Fixed = [.. new byte[7], 8, .. new byte[12]],
            Constants = [HksChunk.Constant.Text("IsSearchTarget"), HksChunk.Constant.Text("TARGET_ENE_0"), HksChunk.Constant.Text(asks), HksChunk.Constant.Text("Fights"),
                HksChunk.Constant.Text("_COMMON_AddNonBattleGoal"), HksChunk.Constant.Number(30), HksChunk.Constant.Number(-1)],
            Instructions = [Op(11, 1, 0, K), Get(1, 3), Op(25, 1, 2, 2), Op(2, 2, 1, 0), Op(21, 1, 1, 2), PathActs.JumpTo(5, 10), Op(11, 2, 0, K + 2), Op(25, 2, 2, 2), Op(24, 2, 2, 0),
                PathActs.JumpTo(9, 13), Get(3, 2), Op(25, 2, 1, 1), HksChunk.Return,
                Get(4, 2), Op(0, 3, 0, 0), LoadK(4, 5), LoadK(5, 6), Op(2, 6, 1, 0), Op(25, 2, 5, 1), HksChunk.Return],
        };
        // What it does for an enemy with a target or none, its own effects, its target's and its health: the last global it calls.
        static string Does(HksChunk.Function f, bool target, int own, int targets, double health, int action = 0, int state = 0, double distance = 0, double level = 0, double range = 0, List<string>? all = null)
        {
            var r = new object?[32];
            (r[0], r[1]) = ("ai", level);
            string does = "nothing";
            object? Value(int i) => i < K ? r[i] : (object?)f.Constants[i - K].AsString ?? f.Constants[i - K].AsNumber;
            string Doing(string what)
            {
                all?.Add(what);
                return does = what;
            }
            for (int at = 0, steps = 0; steps < 200; at++, steps++)
            {
                uint i = f.Instructions[at];
                int a = HksChunk.A(i), b = HksChunk.B(i), c = HksChunk.C(i);
                switch (HksChunk.Op(i))
                {
                    case 0: r[a] = r[b]; break;
                    case 1: r[a] = f.Constants[HksChunk.Bx(i)].AsNumber; break;
                    case 2: r[a] = b != 0; break;
                    case 5: r[a] = f.Constants[HksChunk.Bx(i)].AsString; break;
                    case 6: r[a] = Value(c); break;
                    case 11: (r[a], r[a + 1]) = (Value(c), "ai"); break;
                    case 13: r[a] = (double)Value(b)! - (double)Value(c)!; break;
                    case 20: at += HksChunk.Bx(i) - 131071; break;
                    case 21: at += Equals(Value(b), Value(c)) != (a != 0) ? 1 : 0; break;
                    case 22: at += (double)Value(b)! < (double)Value(c)! != (a != 0) ? 1 : 0; break;
                    case 23: at += (double)Value(b)! <= (double)Value(c)! != (a != 0) ? 1 : 0; break;
                    case 24: at += (bool)r[b]! == (c != 0) ? 0 : 1; break;
                    case 25:
                        object? result = r[a] switch
                        {
                            "IsSearchTarget" or "IsInterupt" or "Interrupt" => target,
                            "IsInterruptSubGoalChanged" => own == 1,
                            "GetLatestSoundTargetRank" => targets == 1 ? "AI_SOUND_RANK__IMPORTANT" : "another",
                            "IsSearchLowState" => false,
                            "IsValidPlatoon" => own == 1, "IsPlatoonLeader" => targets == 1,
                            "HasSpecialEffectId" => (double)r[a + 3]! == ((string)r[a + 2]! == "TARGET_SELF" ? own : targets),
                            "GetHpRate" => health,
                            "GetEventRequest" => 100.0,
                            "GetExcelParam" => (string)r[a + 2]! switch
                            {
                                "AI_EXCEL_THINK_PARAM_TYPE__maxBackhomeDist" => 75.0,
                                "AI_EXCEL_THINK_PARAM_TYPE__backhomeDist" => 50,
                                "AI_EXCEL_THINK_PARAM_TYPE__backhomeBattleDist" => 6,
                                "AI_EXCEL_THINK_PARAM_TYPE__nonBattleActLife" => 5,
                                "AI_EXCEL_THINK_PARAM_TYPE__goalAction_ToCaution" => 2,
                                "AI_EXCEL_THINK_PARAM_TYPE__goalAction_ToCautionImportant" => 3,
                                "AI_EXCEL_THINK_PARAM_TYPE__goalAction_ToDisappear" => 1,
                                _ => action,
                            },
                            "GetMovePointEffectRange" => range,
                            "GetCurrTargetState" => state == 2 ? "AI_TARGET_STATE__AWARE" : "another",
                            "IsMemoryState" => state == 1,
                            "GetDist" => distance,
                            var name => Doing(name + (b == 1 ? "" : " " + string.Join(" ", r[(a + 1)..(a + b)]))),
                        };
                        if (c > 1)
                            r[a] = result;
                        break;
                    default: return does + (b == 2 ? $", returns {r[a]}" : "");
                }
            }
            return "no end";
        }
        var fightLogic = HksChunk.Read(Script([], ("_COMMON_SetBattleActLogic", FightLogic("IsSearchLowState"))));
        bool calm = FightRules.Patch(fightLogic);
        var fight = HksChunk.Read(fightLogic.Write()).GlobalFunctions()["_COMMON_SetBattleActLogic"];
        const int Crab = 700_012_043;
        const string ignores = "_COMMON_AddNonBattleGoal ai 1 -1 False, returns True";
        Check("AI: DS3's giant crab leaves you alone on dry land while it has three quarters of its health; in the water, where the map's script says so, hurt or without the mark it fights",
            calm && Does(fight, true, Crab, 0, 1) == ignores && Does(fight, true, Crab, 0, 0.75) == ignores
            && new[] { Does(fight, true, Crab, 4190, 1), Does(fight, true, Crab, 700_004_310, 1), Does(fight, true, Crab, 0, 0.74), Does(fight, true, 0, 0, 1) }.All(d => d == "Fights")
            && Does(fight, false, Crab, 0, 1) == "_COMMON_AddNonBattleGoal ai 30 -1 True");
        Check("AI: a DS3 enemy without a target looks again after its own row's seconds, Elden Ring's own after thirty",
            Does(fight, false, 0, 0, 1, 102) == "_COMMON_AddNonBattleGoal ai 5 -1 True" && Does(fight, false, 0, 0, 1, 2) == "_COMMON_AddNonBattleGoal ai 30 -1 True");
        string Chases(double range, double distance, int action = 101) => Does(fight, true, 0, 0, 1, action, distance: distance, range: range);
        const string chases = "_COMMON_AddBattleGoal ai, returns True";
        Check("AI: a DS3 enemy turns back from a chase by its own row's distances, Elden Ring's own by Elden Ring's rule",
            Chases(50, 40) == chases && Chases(51, 5) == chases && Chases(75, 5) == chases && Chases(51, 6) == "_COMMON_AddNonBattleGoal ai 5 6 False, returns True"
            && Chases(76, 1) == "_COMMON_AddNonBattleGoal ai 5 -1 False, returns True" && Chases(76, 1, 2) == "Fights");
        // A crab out of a wave too, on dry land and in full health; no one without a target.
        Check("AI: an enemy out of a wave comes for you however far from home it is, whichever game it is from",
            new[] { 101, 2 }.All(a => Does(fight, true, Maps.WaveHunt.Effect, 0, 1, a, distance: 30, range: 900) == chases) && Does(fight, false, Maps.WaveHunt.Effect, 0, 1) == "_COMMON_AddNonBattleGoal ai 30 -1 True");
        Check("AI: a fight logic of another shape is left alone", !FightRules.Patch(HksChunk.Read(Script([], ("_COMMON_SetBattleActLogic", FightLogic("IsBattleState"))))));

        // What an enemy does that sees you from farther away than it fights: Elden Ring's function in little (it asks for
        // the states it knows, then carries on), and the one that acts by the higher search level's action.
        const string level2 = "AI_EXCEL_THINK_PARAM_TYPE__goalAction_ToSearchLv2";
        static HksChunk.Function Carrying(string asks) => new()
        {
            Fixed = [.. new byte[7], 9, .. new byte[12]],
            Constants = [HksChunk.Constant.Text(asks), HksChunk.Constant.Text("Remembers"), HksChunk.Constant.Text("_COMMON_AddNonBattleGoal"), HksChunk.Constant.Number(-1)],
            Instructions = [Op(11, 4, 0, K), Op(25, 4, 2, 2), Op(24, 4, 4, 0), PathActs.JumpTo(3, 7), Get(1, 4), Op(25, 4, 1, 1), PathActs.JumpTo(6, 13),
                Get(2, 4), Op(0, 5, 0, 0), 1u | 3u << 6 | 6u << 24, 1u | 3u << 6 | 7u << 24, Op(2, 8, 1, 0), Op(25, 4, 5, 1), HksChunk.Return],
        };
        var searching = new HksChunk.Function
        {
            Fixed = [.. new byte[7], 6, .. new byte[12]],
            Constants = [HksChunk.Constant.Text("GetExcelParam"), HksChunk.Constant.Text(level2), HksChunk.Constant.Number(0), HksChunk.Constant.Text("Searches")],
            Instructions = [Op(11, 3, 0, K), Get(1, 5), Op(25, 3, 3, 2), 1u | 2u << 6 | 4u << 24, Get(3, 4), Op(0, 5, 3, 0), Op(25, 4, 2, 1), HksChunk.Return],
        };
        var findLogic = HksChunk.Read(Script([], ("_COMMON_AddBattleGoal", Carrying("IsMemoryState")), ("_COMMON_AddCautionAndFindGoal", searching)));
        bool finds = FindStep.Patch(findLogic);
        var findFunctions = HksChunk.Read(findLogic.Write()).GlobalFunctions();
        string Sees(int action, double distance = 20, int state = 2) => Does(findFunctions["_COMMON_AddBattleGoal"], true, 0, 0, 1, action, state, distance);
        const string carriesOn = "_COMMON_AddNonBattleGoal ai -1 -1 True", stares = "AddTopGoal ai GOAL_COMMON_Stay 1 0 TARGET_ENE_0";
        Check("AI: a DS3 enemy that sees you from farther away than it fights stares, walks up, runs up, backs away or does nothing, as DS3's number says",
            finds && Sees(101) == stares && Sees(104) == stares && Sees(100) == "_COMMON_AddNonBattleGoal ai 1 -1 False"
            && Sees(102) == "AddTopGoal ai GOAL_COMMON_MoveToSomewhere -1 TARGET_ENE_0 AI_DIR_TYPE_CENTER 1 TARGET_SELF True"
            && Sees(103) == "AddTopGoal ai GOAL_COMMON_MoveToSomewhere -1 TARGET_ENE_0 AI_DIR_TYPE_CENTER 1 TARGET_SELF False"
            && Sees(102, 1.5) == stares && Sees(103, 1.2) == stares && Sees(105) == stares && Sees(105, 1) == stares
            && Sees(105, 0.5) == "AddTopGoal ai GOAL_COMMON_LeaveTarget -1 TARGET_ENE_0 1 TARGET_ENE_0 True -1"
            && Sees(105, 0.4) == "AddTopGoal ai GOAL_COMMON_LeaveTarget -1 TARGET_ENE_0 1 TARGET_SELF False -1");
        Check("AI: an enemy out of a wave fights as soon as it sees you, whichever game it is from, and does what it did in any other state",
            new[] { 101, 100, 2 }.All(a => Does(findFunctions["_COMMON_AddBattleGoal"], true, Maps.WaveHunt.Effect, 0, 1, a, 2, 20) == $"AddTopGoal ai {a} -1")
            && Does(findFunctions["_COMMON_AddBattleGoal"], true, Maps.WaveHunt.Effect, 0, 1, 102, 1, 20) == "Remembers" && Does(findFunctions["_COMMON_AddBattleGoal"], true, Maps.WaveHunt.Effect, 0, 1, 102, 0, 20) == carriesOn);
        Check("AI: Elden Ring's own enemies carry on there, a DS3 one does in any other state, and both search by the number they had",
            Sees(2) == carriesOn && Sees(16) == carriesOn && Sees(102, state: 0) == carriesOn && Sees(102, state: 1) == "Remembers"
            && Does(findFunctions["_COMMON_AddCautionAndFindGoal"], true, 0, 0, 1, 103, level: 4) == "Searches 3" && Does(findFunctions["_COMMON_AddCautionAndFindGoal"], true, 0, 0, 1, 16) == "Searches 16"
            && !FindStep.Patch(HksChunk.Read(Script([], ("_COMMON_AddBattleGoal", Carrying("IsBattleState")), ("_COMMON_AddCautionAndFindGoal", searching)))));

        string Notices(int state, bool loud = false, double distance = 20, int action = 101) =>
            Does(findFunctions["_COMMON_AddCautionAndFindGoal"], true, 0, loud ? 1 : 0, 1, action, distance: distance, level: state);
        Check("AI: a DS3 enemy that hears something walks to within a metre and then looks at it, runs to a loud noise and stares where its target was, each by DS3's own numbers",
            Notices(1) == "AddTopGoal ai GOAL_COMMON_MoveToSomewhere -1 TARGET_ENE_0 AI_DIR_TYPE_CENTER 1 TARGET_SELF True" && Notices(1, distance: 1.5) == stares
            && Notices(1, loud: true) == "AddTopGoal ai GOAL_COMMON_MoveToSomewhere -1 TARGET_ENE_0 AI_DIR_TYPE_CENTER 1 TARGET_SELF False" && Notices(0) == stares
            && Notices(1, action: 16) == "Searches 16" && Notices(0, action: 16) == "Searches 16");

        // Elden Ring's InterruptTableGoal_Common: if table.Interrupt(table, ai, goal) then result = true end return result.
        var reacts = HksChunk.Read(Script([], ("InterruptTableGoal_Common", new HksChunk.Function
        {
            Fixed = [.. new byte[7], 9, .. new byte[12]],
            Constants = [HksChunk.Constant.Text("Interrupt")],
            Instructions = [Op(2, 3, 0, 0), Op(6, 5, 4, K), Op(0, 6, 4, 0), Op(0, 7, 0, 0), Op(0, 8, 1, 0), Op(25, 5, 4, 2), Op(24, 5, 5, 0), PathActs.JumpTo(7, 9), Op(2, 3, 1, 0), Op(27, 3, 2, 0), HksChunk.Return],
        })));
        bool asksAgain = Reactions.Patch(reacts);
        var reaction = HksChunk.Read(reacts.Write()).GlobalFunctions()["InterruptTableGoal_Common"];
        bool Reacted(bool says, bool changed, int action = 102) => Does(reaction, says, changed ? 1 : 0, 0, 1, action) == "nothing, returns True";
        Check("AI: a DS3 enemy that changed its plan has reacted, whatever its script says; Elden Ring's own only when it says so",
            asksAgain && Reacted(true, false) && Reacted(false, true) && !Reacted(false, false) && !Reacted(false, true, 2) && Reacted(true, false, 2) && !Reactions.Patch(findLogic));

        // The two interruptions only Elden Ring raises: if ai:IsInterupt(that) then Answers() end; Asks the next.
        static HksChunk.Function Interrupted(string by) => new()
        {
            Fixed = [.. new byte[7], 5, .. new byte[12]],
            Constants = [HksChunk.Constant.Text("IsInterupt"), HksChunk.Constant.Text(by), HksChunk.Constant.Text("Answers"), HksChunk.Constant.Text("Goes on")],
            Instructions = [Op(11, 2, 0, K), Get(1, 4), Op(25, 2, 3, 2), Op(24, 2, 2, 0), PathActs.JumpTo(4, 8), Get(2, 2), Op(25, 2, 1, 1), HksChunk.Return, Get(3, 2), Op(25, 2, 1, 1), HksChunk.Return],
        };
        const string below = "INTERUPT_FindUnfavorableFailedPoint", hitBelow = "INTERUPT_UnfavorableAttack";
        HksChunk interrupts = HksChunk.Read(Script([], ("COMMON_Interrupt", Interrupted(below)))), top = HksChunk.Read(Script([], ("TopGoal_Interupt", Interrupted(hitBelow))));
        bool passedOver = OnlyEldenRing.PatchLogic(interrupts) & OnlyEldenRing.PatchTop(top);
        var answers = new[] { interrupts, top }.SelectMany(c => HksChunk.Read(c.Write()).GlobalFunctions().Values).ToList();
        Check("AI: a DS3 enemy below a ledge doesn't run for cover or charge when hit there; Elden Ring's own do",
            passedOver && answers.Count == 2 && answers.All(f => Does(f, true, 0, 0, 1, 102) == "Goes on" && Does(f, true, 0, 0, 1, 2) == "Answers")
            && !OnlyEldenRing.PatchLogic(HksChunk.Read(Script([], ("COMMON_Interrupt", Interrupted("INTERUPT_Damaged"))))));
        var orders = HksChunk.Read(Script([], ("common10000_Logic", new HksChunk.Function
        {
            Fixed = [.. new byte[7], 5, .. new byte[12]],
            Constants = [HksChunk.Constant.Text("GetEventRequest"), HksChunk.Constant.Number(100), HksChunk.Constant.Text("Goes home"), HksChunk.Constant.Text("COMMON_EasySetup3")],
            Instructions = [Op(11, 1, 0, K), Op(25, 1, 2, 2), Op(21, 0, 1, K + 1), PathActs.JumpTo(3, 7), Get(2, 1), Op(25, 1, 1, 1), HksChunk.Return, Get(3, 1), Op(0, 2, 0, 0), Op(25, 1, 2, 1), HksChunk.Return],
        })));
        bool ordered = OnlyEldenRing.PatchOrders(orders);
        var byOrder = HksChunk.Read(orders.Write()).GlobalFunctions()["common10000_Logic"];
        Check("AI: a map script's order goes to a DS3 enemy's own scripts, Elden Ring's own walks home by it",
            ordered && Does(byOrder, true, 0, 0, 1, 102) == "COMMON_EasySetup3 ai" && Does(byOrder, true, 0, 0, 1, 2) == "Goes home" && !OnlyEldenRing.PatchOrders(interrupts));

        // Without a fight, Elden Ring's idle script in little: in a marching group it stands within a metre of its place, or
        // walks there; alone it wanders (move type 6, here the second value) or stands, and goes home from too far away.
        static HksChunk.Function Idle(string[] names, double[] numbers, params uint[] instructions) => new()
        {
            Fixed = [.. new byte[7], 11, .. new byte[12]],
            Constants = [.. names.Select(HksChunk.Constant.Text), .. numbers.Select(HksChunk.Constant.Number)],
            Instructions = [.. instructions],
        };
        static uint Load(int constant, int to) => 1u | (uint)constant << 6 | (uint)to << 24;
        var idleScript = HksChunk.Read(Script([],
            ("NonBattleAct_Activate", Idle(["IsValidPlatoon", "PLAN_PLATOON_COMMAND__MOVE", "GetDist", "TARGET_TEAM_LEADER", "GOAL_COMMON_Stay", "TARGET_SELF",
                    "GOAL_COMMON_MoveToSomewhere", "AI_DIR_TYPE_CENTER", "NonBattleAct_Common", "SetStringIndexedNumber", "NonBattleAct_FailedPathMove"], [1, 0],
                Op(11, 3, 0, K + 9), Get(10, 5), Load(12, 6), Op(25, 3, 4, 1),
                Op(11, 3, 0, K), Op(25, 3, 2, 2), Get(1, 5), Op(11, 6, 0, K + 2), Get(3, 8), Op(25, 6, 3, 2), Load(11, 7), Op(22, 0, 6, 7), PathActs.JumpTo(12, 17),
                Get(4, 8), Get(5, 9), Op(25, 8, 2, 1), HksChunk.Return,
                Get(6, 8), Get(7, 9), Op(0, 10, 7, 0), Op(25, 8, 3, 1), HksChunk.Return,
                Get(8, 8), Op(0, 9, 0, 0), Op(25, 8, 2, 1), HksChunk.Return)),
            ("NonBattleAct_Common", Idle(["GetMovePointEffectRange", "Goes home", "Wanders", "Stands"], [6, 12, 2],
                Op(11, 2, 0, K), Op(25, 2, 2, 2), Op(21, 0, 1, K + 4), PathActs.JumpTo(3, 12), Op(23, 0, K + 5, 2), PathActs.JumpTo(5, 9),
                Get(1, 3), Op(25, 3, 1, 1), HksChunk.Return, Get(2, 3), Op(25, 3, 1, 1), HksChunk.Return,
                Op(11, 2, 0, K), Op(25, 2, 2, 2), Load(6, 3), Op(22, 0, 3, 2), PathActs.JumpTo(16, 20),
                Get(1, 4), Op(25, 4, 1, 1), HksChunk.Return, Get(3, 4), Op(25, 4, 1, 1), HksChunk.Return)),
            ("NonBattleAct_Interupt", Idle(["IsInterupt", "INTERUPT_MovedEnd_OnFailedPath", "SetNonBattleWalkAroundMode", "Gives up", "ClearSubGoal", "Goes on"], [],
                Op(11, 3, 0, K), Get(1, 5), Op(25, 3, 3, 2), Op(24, 3, 3, 0), PathActs.JumpTo(4, 12), Op(11, 3, 0, K + 2), Op(25, 3, 2, 1), Get(3, 3), Op(25, 3, 1, 1),
                Op(11, 3, 1, K + 4), Op(25, 3, 2, 1), HksChunk.Return, Get(5, 3), Op(25, 3, 1, 1), HksChunk.Return))));
        bool idlesAsDs3 = IdleActs.Patch(idleScript);
        var idling = HksChunk.Read(idleScript.Write()).GlobalFunctions();
        string Marches(int own, double distance, int action = 102) => Does(idling["NonBattleAct_Activate"], true, own, 0, 1, action, 0, distance);
        string Alone(double type, double range, int action = 102) => Does(idling["NonBattleAct_Common"], true, 0, 0, 1, action, level: type, range: range);
        string Ends(bool grouped, bool leads = false, int action = 102)
        {
            var all = new List<string>();
            Does(idling["NonBattleAct_Interupt"], true, grouped ? 1 : 0, leads ? 1 : 0, 1, action, all: all);
            return string.Join(", ", all);
        }
        const string givesUp = "SetNonBattleWalkAroundMode ai, Gives up", settles = "ResetInitialPosition ai, ClearSubGoal ai";
        Check("AI: where its way ends short a DS3 enemy in a marching group sets out again and its leader goes on; one without a group gives up and makes that place its home, Elden Ring's own only give up",
            Ends(true) == settles && Ends(true, true) == "Goes on" && Ends(false) == $"{givesUp}, {settles}"
            && new[] { Ends(true, action: 2), Ends(true, true, 2), Ends(false, action: 2) }.All(e => e == $"{givesUp}, ClearSubGoal ai"));
        List<string> stood = [], stoodEr = [];
        Does(idling["NonBattleAct_Activate"], true, 0, 0, 1, 102, all: stood);
        Does(idling["NonBattleAct_Activate"], true, 0, 0, 1, 2, all: stoodEr);
        Check("AI: a DS3 enemy remembers that its way ended short, Elden Ring's own forgets it and tries again",
            stoodEr.Contains("SetStringIndexedNumber ai NonBattleAct_FailedPathMove 0") && !stood.Any(w => w.StartsWith("SetStringIndexedNumber", StringComparison.Ordinal)) && stood.Count == stoodEr.Count - 1);
        Check("AI: a DS3 enemy its map's script takes out of a marching group (5002) goes its own way, the others and Elden Ring's own march on",
            idlesAsDs3 && Marches(5002, 8) == "NonBattleAct_Common ai" && Marches(5002, 8, 2) == "GOAL_COMMON_MoveToSomewhere AI_DIR_TYPE_CENTER 1" && !IdleActs.Patch(interrupts));
        Check("AI: a DS3 enemy in a marching group walks right up to its place and faces it there, Elden Ring's own stop a metre away",
            Marches(0, 8) == "GOAL_COMMON_MoveToSomewhere AI_DIR_TYPE_CENTER 0.1" && Marches(0, 0.5) == "GOAL_COMMON_Stay TARGET_TEAM_FORMATION" && Marches(0, 0.5, 2) == "GOAL_COMMON_Stay TARGET_SELF");
        Check("AI: a DS3 enemy wanders 5 m from its spot and goes back to it from 5 m, Elden Ring's own 12 m and 2 m",
            Alone(6, 4) == "Wanders" && Alone(6, 5) == "Wanders" && Alone(6, 6) == "Goes home" && Alone(6, 6, 2) == "Wanders" && Alone(6, 12, 2) == "Goes home"
            && Alone(0, 4) == "Stands" && Alone(0, 6) == "Goes home" && Alone(0, 4, 2) == "Goes home" && Alone(0, 1, 2) == "Stands");

        // Every one of these is a function of a script Elden Ring loads for all its enemies; its loader refuses one that doesn't end with a return.
        var written = new[] { pathLogic, fightLogic, findLogic, interrupts, top, orders, reacts, idleScript }.SelectMany(c => HksChunk.Read(c.Write()).GlobalFunctions()).ToList();
        Check($"AI: the game's own check takes every shared function a rule was added to ({string.Join("; ", written.Select(w => LuaCheck.Refusal(w.Value) is { } why ? $"{w.Key}: {why}" : "").Where(w => w != ""))})",
            written.Count == 12 && written.All(w => LuaCheck.Refusal(w.Value) is null));
        HksChunk.Function Small(params uint[] code) => new() { Fixed = [.. new byte[7], 3, .. new byte[12]], Constants = [HksChunk.Constant.Number(1), HksChunk.Constant.Text("A")], Instructions = [.. code] };
        Check("AI: ... and refuses a function that ends with a jump, jumps out, asks for registers or constants it doesn't have or doesn't follow a question with a jump",
            LuaCheck.Refusal(Small(Get(1), LoadK(1, 0), Op(25, 0, 2, 1), HksChunk.Return)) is null
            && new[] { Small(HksChunk.Return, PathActs.JumpTo(1, 0)), Small(PathActs.JumpTo(0, 2), HksChunk.Return), Small(Get(1, 3), HksChunk.Return), Small(LoadK(0, 2), HksChunk.Return),
                Small(Get(0), HksChunk.Return), Small(Op(24, 0, 0, 0), HksChunk.Return, HksChunk.Return), Small(Get(1), Op(25, 0, 4, 1), HksChunk.Return), Small(Op(4, 0, 0), HksChunk.Return), Small() }
                .All(f => LuaCheck.Refusal(f) is not null));

        // Regions of the Cathedral (3502310), Archdragon Peak (32043xx) and the Archives (3412870) and an animation as large as one
        // (3003000): asked about, listed, counted from, passed to a script's own function; flag 13500320 and a map the port leaves out.
        var places = new HksChunk.Function
        {
            Constants = [HksChunk.Constant.Text("IsInsideTargetRegion"), HksChunk.Constant.Text("TARGET_SELF"), HksChunk.Constant.Number(3502310), HksChunk.Constant.Text("SetCoolTime"),
                HksChunk.Constant.Number(3003000), HksChunk.Constant.Text("Hellkite_314000_TurnToEntity"), HksChunk.Constant.Number(3204310), HksChunk.Constant.Number(3412870),
                HksChunk.Constant.Text("IsInsideMsbRegion"), HksChunk.Constant.Text("IsEventFlag"), HksChunk.Constant.Number(13500320), HksChunk.Constant.Number(9912214)],
            Instructions =
            [
                Op(11, 2, 0, K), Get(1, 4), LoadK(5, 2), Op(25, 2, 4, 2),              // ai:IsInsideTargetRegion(TARGET_SELF, 3502310)
                Get(3, 2), LoadK(3, 4), LoadK(4, 2), Op(25, 2, 3, 1),                  // SetCoolTime(3003000, 3502310): an animation and a number of its own
                Get(5, 2), Op(0, 3, 0, 0), LoadK(4, 6), Op(25, 2, 3, 1),               // Hellkite_314000_TurnToEntity(ai, 3204310)
                Op(10, 2, 2, 0), LoadK(3, 6), LoadK(4, 2), 31u | 2u << 24 | 1u << 6,   // { 3204310, 3502310 }
                Op(11, 2, 0, K + 8), Op(12, 4, K + 7, 1), Op(25, 2, 3, 2),             // ai:IsInsideMsbRegion(3412870 + r1)
                Op(11, 2, 0, K + 9), LoadK(4, 10), Op(25, 2, 3, 2),                    // ai:IsEventFlag(13500320)
                Op(11, 2, 0, K), Get(1, 4), LoadK(5, 11), Op(25, 2, 4, 2),             // ai:IsInsideTargetRegion(TARGET_SELF, 9912214)
                HksChunk.Return,
            ],
        };
        var named = HksChunk.Read(Script([], ("Act", places)));
        var movedPlaces = new SortedDictionary<int, int>();
        int renamedPlaces = MapNumbers.Renumber(named, movedPlaces);
        double? At(int i) => named.GlobalFunctions()["Act"] is var f ? f.Constants[HksChunk.Op(f.Instructions[i]) == 1 ? HksChunk.Bx(f.Instructions[i]) : HksChunk.B(f.Instructions[i]) - K].AsNumber : null;
        int giants = MapNumbers.Place(3502310)!.Value, perch = MapNumbers.Place(3204310)!.Value, bridge = MapNumbers.Place(3412870)!.Value;
        Check("AI: a place of DS3's map a script names gets the ported map's number wherever the script hands it on; an animation, a flag or a map that isn't ported doesn't",
            giants == MapSlots.ForDs3(MapId.Parse("m35_00_00_00"))!.Er.EntityBase + 2310 && perch % 10_000 == 4310 && MapNumbers.Place(3500000) is null && MapNumbers.Place(9912214) is null
            && renamedPlaces == 5 && At(2) == giants && At(5) == 3003000 && At(6) == 3502310 && At(10) == perch && At(13) == perch && At(14) == giants && At(17) == bridge && At(20) == 13500320
            && At(24) == 9912214 && movedPlaces.Keys.SequenceEqual([3204310, 3412870, 3502310]) && MapNumbers.Renumber(named) == 0);
        Check("AI: an event flag a script asks about gets the map scripts' number",
            MapNumbers.FlagsOf(named).SequenceEqual([13500320]) && MapNumbers.RenumberFlags(named, f => f + 1000) == 1 && At(20) == 13501320 && At(5) == 3003000 && At(2) == giants);

        // The summoned phantom's goal both games share: RegisterTableGoal(GOAL_X, "X"); Goal.Activate = function(self, ai, goal).
        byte[] Phantoms(HksChunk.Function choice, string goal = "GOAL_NPC_WhiteGhost_Battle") => new HksChunk
        {
            Header = Header,
            Main = new HksChunk.Function
            {
                Name = "=(none)", Functions = [choice],
                Constants = [HksChunk.Constant.Text("RegisterTableGoal"), HksChunk.Constant.Text(goal), HksChunk.Constant.Text("Goal"), HksChunk.Constant.Text("Activate")],
                Instructions = [Get(0), Get(1, 1), LoadK(2, 1), Op(25, 0, 3, 1), Get(2), Closure(0, 1), Op(9, 0, K + 3, 1), HksChunk.Return],
            },
        }.Write();
        HksChunk.Function Chooses(string what, params string[] more) => new()
        {
            Fixed = [.. new byte[5], 3, 0, 5, .. new byte[12]],
            Constants = [HksChunk.Constant.Text(what), .. more.Select(HksChunk.Constant.Text)],
            Instructions = [Get(0, 3), Op(25, 3, 1, 1), .. more.Select((_, i) => Get(i + 1, 3)), HksChunk.Return],
        };
        var phantoms = HksChunk.Read(Phantoms(Chooses("Stays within 70 m")));
        bool handedOver = SummonRules.Patch(phantoms);
        var choice = HksChunk.Read(phantoms.Write()).TableGoals()[("GOAL_NPC_WhiteGhost_Battle", "Activate")];
        Check("AI: a DS3 phantom chooses what to do by DS3's rule, Elden Ring's by its own",
            handedOver && Does(choice, true, 0, 0, 1, 102).StartsWith(SummonRules.Rule + " ai ", StringComparison.Ordinal) && Does(choice, true, 0, 0, 1, 2) == "Stays within 70 m"
            && !SummonRules.Patch(HksChunk.Read(Phantoms(Chooses("Stays"), "GOAL_Another"))) && !SummonRules.Patch(HksChunk.Read(Script([], ("Activate", Chooses("Stays"))))));

        // The same through a whole port: DS3's rule comes along beside Elden Ring's, a phantom's script knows the row it stands on, and
        // the flags follow once the maps' scripts have theirs.
        var knowsItself = new HksChunk.Function
        {
            Constants = [HksChunk.Constant.Text(AiPort.ThinkCall), HksChunk.Constant.Number(27320), HksChunk.Constant.Text("IsEventFlag"), HksChunk.Constant.Number(13500320)],
            Instructions = [Op(11, 2, 0, K), Op(25, 2, 2, 2), Op(21, 0, 2, K + 1), PathActs.JumpTo(3, 7), Op(11, 2, 0, K + 2), LoadK(4, 3), Op(25, 2, 3, 1), HksChunk.Return],
        };
        var summonEr = Binder((1000, "goal_list.lua", List(("GOAL_NPC_WhiteGhost_Battle", 20001))), (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))),
            (1145, "npc_whiteghost_battle.lua", Phantoms(Chooses("Stays within 70 m"))));
        var summonDs3 = Binder((1000, "goal_list.lua", List(("GOAL_SwordMaster27300_Battle", 27300), ("GOAL_NPC_WhiteGhost_Battle", 20001))), (1001, "logic_list.lua", List(("LOGIC_ID_Common10000", 10000))),
            (1127, "NPC_WhiteGhost_battle.lua", Phantoms(Chooses("Stays within 15 m"))), (9125, "027300_battle.lua", Script(["RegisterTableGoal", "GOAL_SwordMaster27300_Battle"], ("SwordMaster_Act", knowsItself))));
        var summonAi = new AiPort(summonEr, new DCX.NoCompressionInfo(), _ => false, [("/script/aicommon.luabnd.dcx", summonDs3)]);
        int swordGoal = summonAi.PortBattle(27300).Er ?? 0;
        summonAi.PersonThink(27320, QuietStandIns.PersonRowBase + 27320);
        var summonOut = summonAi.Finish();
        var ruleFile = BND4.Read(summonOut.First(o => o.Path == AiPort.CommonPath).Bytes).Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == "NPC_WhiteGhost_battle_ds3.lua");
        HksChunk.Function? Knows(IEnumerable<(string Path, byte[] Bytes)> files) =>
            files.Where(o => o.Path == AiPort.BattlePath(swordGoal)).Select(o => HksChunk.Read(BND4.Read(o.Bytes).Files[0].Bytes).GlobalFunctions()["SwordMaster_Act"]).FirstOrDefault();
        var settled = new SortedDictionary<int, int>();
        var again = summonAi.WithFlags(f => f + 1000, settled);
        Check("AI: DS3's rule for phantoms comes along under a name of its own, and a phantom's script knows its row by the number the port gave it",
            ruleFile is not null && HksChunk.Read(ruleFile.Bytes).GlobalFunctions().GetValueOrDefault(SummonRules.Rule) is { } ds3Rule && Does(ds3Rule, true, 0, 0, 1) == "Stays within 15 m"
            && Knows(summonOut) is { } first && first.Constants[1].AsNumber == QuietStandIns.PersonRowBase + 27320 && first.Constants[3].AsNumber == 13500320
            && summonAi.ReportLines().Any(l => l.Contains("15 m away")) && ai.ReportLines().Any(l => l.StartsWith("# FAIL " + SummonRules.Leaf, StringComparison.Ordinal)));
        Check("AI: only the script files that name flags are written again, with the map scripts' numbers",
            again.Count == 1 && Knows(again) is { } later && later.Constants[3].AsNumber == 13501320 && later.Constants[1].AsNumber == QuietStandIns.PersonRowBase + 27320
            && settled.Count == 1 && settled[13500320] == 13501320 && summonAi.WithFlags(f => f + 1000, settled).Count == 0);

        // Think rows: DS3's senses (same name and kind), the ported goal; a decimal field doesn't take a whole number.
        var erDef = new PARAMDEF { ParamType = "NPC_THINK_PARAM_ST", Fields = [] };
        foreach (var (name, type) in new[] { ("battleGoalID", PARAMDEF.DefType.s32), ("logicId", PARAMDEF.DefType.s32), ("eye_dist", PARAMDEF.DefType.u16), ("ear_dist", PARAMDEF.DefType.f32),
                     ("SightTargetForgetTime", PARAMDEF.DefType.f32), ("SoundTargetForgetTime", PARAMDEF.DefType.f32), ("MemoryTargetForgetTime", PARAMDEF.DefType.f32),
                     ("searchEye_dist", PARAMDEF.DefType.u16), ("searchEye_angY", PARAMDEF.DefType.u8), ("isUpdateBattleSight", PARAMDEF.DefType.u8), ("disableDark", PARAMDEF.DefType.u8),
                     ("goalAction_ToSearchLv1", PARAMDEF.DefType.u8), ("goalAction_ToSearchLv2", PARAMDEF.DefType.u8),
                     ("eye_BackOffsetDist", PARAMDEF.DefType.u16), ("eye_BeginDist", PARAMDEF.DefType.u16), ("actTypeOnFailedPath", PARAMDEF.DefType.u8), ("goalAction_ToCautionImportant", PARAMDEF.DefType.u8),
                     ("actTypeOnNonBtlFailedPath", PARAMDEF.DefType.u8), ("disableLocalSteering", PARAMDEF.DefType.u8), ("goalAction_ToDisappear", PARAMDEF.DefType.u8),
                     ("changeStateAction_ToNormal", PARAMDEF.DefType.u8), ("isGuard_Act", PARAMDEF.DefType.u8),
                     ("useFall_onNormalCaution", PARAMDEF.DefType.u8), ("useFall_onSearchBattle", PARAMDEF.DefType.u8), ("maxBackhomeDist", PARAMDEF.DefType.u16),
                     ("enableWeaponOnOff", PARAMDEF.DefType.u8), ("weaponOffSpecialEffectId", PARAMDEF.DefType.s32), ("weaponOnSpecialEffectId", PARAMDEF.DefType.s32),
                     ("weaponOffAnimId", PARAMDEF.DefType.s32), ("weaponOnAnimId", PARAMDEF.DefType.s32), ("soundBehaviorId01", PARAMDEF.DefType.s32) })
            erDef.Fields.Add(new PARAMDEF.Field(erDef, type, name));
        var ds3Def = new PARAMDEF { ParamType = "NPC_THINK_PARAM_ST", Fields = [] };
        foreach (var (name, type) in new[] { ("battleGoalId", PARAMDEF.DefType.s32), ("logicId", PARAMDEF.DefType.s32), ("eye_dist", PARAMDEF.DefType.s16), ("ear_dist", PARAMDEF.DefType.s16),
                     // Paramdex's DS3 names for Elden Ring's SightTargetForgetTime, ear_dist, the two halves of SoundTargetForgetTime and MemoryTargetForgetTime.
                     ("goalID_ToCaution", PARAMDEF.DefType.f32), ("goalID_toFind", PARAMDEF.DefType.f32), ("SightTargetForgetTime", PARAMDEF.DefType.s16),
                     ("SoundTargetForgetTime", PARAMDEF.DefType.s16), ("Unk7", PARAMDEF.DefType.f32), ("goalAction_ToCaution", PARAMDEF.DefType.u8), ("goalAction_ToFind", PARAMDEF.DefType.u8),
                     ("eye_BackOffsetDist", PARAMDEF.DefType.s16), ("goalAction_ToDisappear", PARAMDEF.DefType.u8), ("actTypeOnFailedPath", PARAMDEF.DefType.u8), ("ear_angX", PARAMDEF.DefType.s16), ("ear_angY", PARAMDEF.DefType.s16),
                     ("changeStateAction_ToInterest", PARAMDEF.DefType.u8), ("changeStateAction_ToNormal", PARAMDEF.DefType.u8), ("Unk3", PARAMDEF.DefType.f32), ("Unk4", PARAMDEF.DefType.s16),
                     ("Unk5", PARAMDEF.DefType.u8), ("Unk6", PARAMDEF.DefType.u8), ("enableNaviFlg_Edge", PARAMDEF.DefType.u8), ("enableNaviFlg_EdgeOrdinary", PARAMDEF.DefType.u8),
                     ("enableNaviFlg_reserve0", PARAMDEF.DefType.u8), ("maxBackhomeDist", PARAMDEF.DefType.s16) })
            ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, type, name));
        var erThink = new PARAM { Rows = [] };
        erThink.ApplyParamdef(erDef);
        var template = new PARAM.Row(39010000, "template", erDef);
        template["battleGoalID"]!.Value = 390000; template["logicId"]!.Value = 10000; template["eye_dist"]!.Value = (ushort)30; template["ear_dist"]!.Value = 0.5f;
        template["SightTargetForgetTime"]!.Value = 20f; template["SoundTargetForgetTime"]!.Value = 5f; template["MemoryTargetForgetTime"]!.Value = 7f;
        template["searchEye_dist"]!.Value = (ushort)35; template["searchEye_angY"]!.Value = (byte)20; template["isUpdateBattleSight"]!.Value = (byte)1;
        template["isGuard_Act"]!.Value = (byte)1; template["actTypeOnFailedPath"]!.Value = (byte)3; template["eye_BackOffsetDist"]!.Value = (ushort)9;
        template["useFall_onNormalCaution"]!.Value = (byte)1; template["maxBackhomeDist"]!.Value = (ushort)85;
        template["goalAction_ToSearchLv1"]!.Value = (byte)15; template["goalAction_ToSearchLv2"]!.Value = (byte)16;
        // The Soldier of Godrick's (c4311) sheathed weapon and sound reactions, as Crystal Sage's and the Abyss Watchers' rows had them in 1.0.640.
        template["enableWeaponOnOff"]!.Value = (byte)1; template["weaponOffSpecialEffectId"]!.Value = 13065; template["weaponOnSpecialEffectId"]!.Value = 13064;
        template["weaponOffAnimId"]!.Value = 20020; template["weaponOnAnimId"]!.Value = 20021; template["soundBehaviorId01"]!.Value = 431000;
        erThink.Rows.Add(template);
        var ds3Think = new PARAM { Rows = [] };
        ds3Think.ApplyParamdef(ds3Def);
        foreach (var (id, goal) in new[] { (223000, 223000), (223005, 555555) })
        {
            var r = new PARAM.Row(id, "Jailer", ds3Def);
            r["battleGoalId"]!.Value = goal; r["logicId"]!.Value = 10000; r["eye_dist"]!.Value = (short)18; r["ear_dist"]!.Value = (short)7;
            r["goalID_ToCaution"]!.Value = 8f; r["goalID_toFind"]!.Value = 0.1f; r["SightTargetForgetTime"]!.Value = (short)0; r["SoundTargetForgetTime"]!.Value = (short)16448; r["Unk7"]!.Value = 2f; r["goalAction_ToCaution"]!.Value = (byte)1; r["goalAction_ToFind"]!.Value = (byte)3;
            r["ear_angX"]!.Value = (short)3; r["ear_angY"]!.Value = (short)2; r["changeStateAction_ToInterest"]!.Value = (byte)2; r["changeStateAction_ToNormal"]!.Value = (byte)4;
            r["Unk3"]!.Value = BitConverter.Int32BitsToSingle(1); r["Unk4"]!.Value = (short)256; r["Unk5"]!.Value = (byte)3; r["Unk6"]!.Value = (byte)0;
            r["maxBackhomeDist"]!.Value = (short)-1; r["enableNaviFlg_Edge"]!.Value = (byte)1; r["enableNaviFlg_reserve0"]!.Value = (byte)(id == 223000 ? 1 : 0);
            ds3Think.Rows.Add(r);
        }
        var chrAi = ai.Port(2230, 7071, "Jailer", ds3Think, erThink.Rows.Select(r => r.ID).ToHashSet().Contains);
        Check("AI: a think row per DS3 row of the character, the first with a ported goal is the one the spawn list uses",
            chrAi is { Rows.Count: 2 } && chrAi.Primary == 7071 * 10000 + AiPort.ThinkOffset && chrAi.Rows[1].Battle == AiPort.NoBattleGoal);
        // Rows DS3's maps lend a character: row 0 (idle) and one of a character that isn't ported; not another ported one's.
        var idle = new PARAM.Row(0, "", ds3Def);
        idle["battleGoalId"]!.Value = 555555; idle["logicId"]!.Value = 10000;
        ds3Think.Rows.Insert(0, idle);
        var lent = AiPort.Borrowed(2290, [0, 223000, 229000, 777700], new HashSet<int> { 2290 }, ds3Think);
        var lentAi = ai.Port(2290, 7080, "Dog", ds3Think, _ => false, lent);
        Check("AI: a character also gets the rows DS3's maps lend it, numbered after its own; another ported character's stays with that one",
            lent.SequenceEqual([0, 223000]) && AiPort.Borrowed(2290, [0, 223000], new HashSet<int> { 2290, 2230 }, ds3Think).SequenceEqual([0])
            && lentAi is { Rows.Count: 2 } && lentAi.Rows[0] is { Ds3Think: 0, Battle: AiPort.NoBattleGoal } && lentAi.Rows[0].ErThink == 7080 * 10000 + AiPort.ThinkOffset + 100
            && lentAi.Rows[1].ErThink == 7080 * 10000 + AiPort.ThinkOffset + 101 && lentAi.Primary == lentAi.Rows[1].ErThink);
        ds3Think.Rows.Remove(idle);
        int rows = chrAi is null ? 0 : AiPort.ApplyParams(erThink, ds3Think, 39010000, chrAi);
        var row = erThink[70719000];
        Check("AI: the think row is the template's with DS3's senses and the ported goal and logic; a goal no DS3 script defines is no goal, not the template's",
            rows == 2 && row is not null && Convert.ToInt32(row["battleGoalID"]!.Value) == AiPort.FirstRemapped && Convert.ToInt32(row["logicId"]!.Value) == 10000
            && Convert.ToInt32(row["eye_dist"]!.Value) == 18
            && erThink[70719005] is { } kept && Convert.ToInt32(kept["battleGoalID"]!.Value) == AiPort.NoBattleGoal);

        Check("AI: DS3's hearing and forget times come from the fields Paramdex's DS3 def mislabels; no Elden Ring search sight, battle sight or darkness",
            row is not null && (float)row["ear_dist"]!.Value == 0.1f && (float)row["SightTargetForgetTime"]!.Value == 8f && (float)row["SoundTargetForgetTime"]!.Value == 2f
            && (float)row["MemoryTargetForgetTime"]!.Value == 1f && Convert.ToInt32(row["searchEye_dist"]!.Value) == 0 && Convert.ToInt32(row["searchEye_angY"]!.Value) == 0
            && Convert.ToInt32(row["isUpdateBattleSight"]!.Value) == 0 && Convert.ToInt32(row["disableDark"]!.Value) == 1);
        Check("AI: a noise and a lost target are forgotten after DS3's time, the second on the way counted in; a short time stays above none, and none stays none",
            new[] { 3f, 9999f, 1f, 0.01f, 0f }.Select(AiPort.AfterTheWay).SequenceEqual([2d, 9998d, 0.1f, 0.01f, 0d]));
        int Think(string field) => Convert.ToInt32(row![field]!.Value);
        Check($"AI: DS3's -1 for a distance without a limit is Elden Ring's 65535, not the template's distance ({(row is null ? -1 : Think("maxBackhomeDist"))})", row is not null && Think("maxBackhomeDist") == 65535);
        Check("AI: where sight starts and what an enemy does when it loses its target, hears something or can't get there come from DS3's places, not Paramdex's names",
            row is not null && Think("eye_BackOffsetDist") == 3 && Think("eye_BeginDist") == 2 && Think("goalAction_ToCautionImportant") == 4 && Think("goalAction_ToDisappear") == 3
            && Think("changeStateAction_ToNormal") == 0 && Think("actTypeOnNonBtlFailedPath") == 1 && Think("disableLocalSteering") == 1 && Think("isGuard_Act") == 0 && Think("actTypeOnFailedPath") == 0);
        Check("AI: an enemy drops off ledges in a search or fight as DS3's Edge flag says, and before that as the last bit of the same byte does",
            row is not null && Think("useFall_onSearchBattle") == 2 && Think("useFall_onNormalCaution") == 2
            && Convert.ToInt32(erThink[70719005]!["useFall_onNormalCaution"]!.Value) == 0);
        AiPort.ApplyParams(erThink, ds3Think, 39010000, new AiPort.ChrAi(2230, [new AiPort.Think(223000, 1, null, null, "")], 1) { PathActs = true });
        Check("AI: DS3's act for a way that ends short only goes on rows whose shared scripts know it", erThink[1] is { } knows && Convert.ToInt32(knows["actTypeOnFailedPath"]!.Value) == PathActs.WaitShortly);
        erThink.Rows.RemoveAll(r => r.ID == 1);
        Check("AI: no template weapon on/off (draw move 20021, weapon-off effect 13065) or template sound reactions on a ported think row",
            row is not null && Convert.ToInt32(row["enableWeaponOnOff"]!.Value) == 0 && Convert.ToInt32(row["weaponOffSpecialEffectId"]!.Value) == -1
            && Convert.ToInt32(row["weaponOnSpecialEffectId"]!.Value) == -1 && Convert.ToInt32(row["weaponOnAnimId"]!.Value) == -1
            && Convert.ToInt32(row["weaponOffAnimId"]!.Value) == -1 && Convert.ToInt32(row["soundBehaviorId01"]!.Value) == -1
            && AiPort.WeaponStateEffects(template).Order().SequenceEqual([13064, 13065]));
        Check("AI: Elden Ring's search levels take DS3's caution and find actions, not the template's search",
            row is not null && Convert.ToInt32(row["goalAction_ToSearchLv1"]!.Value) == 1 && Convert.ToInt32(row["goalAction_ToSearchLv2"]!.Value) == 103);

        // The chr map carries the think rows, by DS3 row and model; the map port gives a placement its own.
        var map = EnemyPort.ChrMap.Parse(["chr\tc2230\tc7071\t70710000\t70719000\tJailer", "think\t223005\tc7071\t70719005\tJailer"]);
        var chooser = new EnemyPort.Chooser([], map);
        var jailer = map.Find(new EnemyPort.Ds3Enemy("c2230", 0, "Jailer", false, false))!;
        Check("chr map: a placement's own DS3 think row picks its ported row, others the character's",
            chooser.ThinkFor(jailer, 223005) == 70719005 && chooser.ThinkFor(jailer, 223000) == 70719000 && map.Think(223005, "c9999") is null);

        // ---- ChrMoves ----
        var plan = ChrMoves.Plan([3000, 3010, 3033], new HashSet<int> { 3000, 3001, 3002 }, new HashSet<int> { 3000, 3001, 3002 }, new HashSet<int> { 3002 });
        Check("extra attacks: only DS3 attacks the template lacks, each with its nearest whole attack",
            plan.SequenceEqual([new ChrMoves.Added(3010, 3001), new ChrMoves.Added(3033, 3001)]));
        var idlePlan = ChrMoves.Plan([702, 1702, 9760, 20005, 30001, 3010], new HashSet<int> { 700, 701, 1700, 20004, 3001 },
            new HashSet<int> { 700, 701, 1700, 20004, 3001 }, new HashSet<int>());
        Check("extra moves: waiting poses, getting-up moves and map-script moves get a donor of their own family (none for a family the template lacks)",
            idlePlan.SequenceEqual([new ChrMoves.Added(702, 701), new ChrMoves.Added(1702, 1700), new ChrMoves.Added(3010, 3001), new ChrMoves.Added(20005, 20004)])
            && ChrMoves.Wanted(702, false) && !ChrMoves.Wanted(3010, false) && ChrMoves.Wanted(3010, true) && !ChrMoves.Wanted(5000, true) && !ChrMoves.Wanted(9760, true));
        // The Dancer's AI asks for 1500 (her phase change) as an attack: it takes a state cloned from the nearest whole
        // attack, as a move the template has an entry but no file for does (its entry gets a file of its own).
        var namedBefore = ChrMoves.AiNamed;
        ChrMoves.AiNamed = new HashSet<int> { 1500, 1600 };
        var phasePlan = ChrMoves.Plan([1500, 1600, 1702, 3010], new HashSet<int> { 1600, 1700, 3000, 3020 }, new HashSet<int> { 1700, 3000, 3020 }, new HashSet<int>());
        Check("AI moves: moves DS3's AI asks for outside 3000-3999 (phase changes) take the nearest whole attack as donor, only with DS3's AI naming them",
            phasePlan.SequenceEqual([new ChrMoves.Added(1500, 3000), new ChrMoves.Added(1600, 3000, OwnEntry: true), new ChrMoves.Added(1702, 1700), new ChrMoves.Added(3010, 3000)])
            && ChrMoves.Wanted(1500, true) && !ChrMoves.Wanted(1500, false) && !ChrMoves.Wanted(1510, true) && ChrMoves.FamilyOf(1702)?.Name == "getting up"
            && ChrMoves.FamilyOf(1500)?.Machine == "Attack_SM");
        ChrMoves.AiNamed = namedBefore;
        // Elden Ring's c3061 plays other moves' clips for its waiting poses (700 imports 30016): DS3's 700 gets a file
        // of its own, its other poses take a 700s entry as donor, and a family with no entry at all stays out.
        var borrowedPlan = ChrMoves.Plan([700, 702, 1702, 3010], new HashSet<int> { 700, 701, 1700, 1701, 3000 },
            new HashSet<int> { 3000 }, new HashSet<int>());
        Check("extra moves: a template pose that borrows another clip gets DS3's own file, other DS3 poses a donor of the family without a file",
            borrowedPlan.SequenceEqual([new ChrMoves.Added(700, 700, true), new ChrMoves.Added(702, 701), new ChrMoves.Added(1702, 1701), new ChrMoves.Added(3010, 3000)]));
        var borrowTae = new TAE { Format = TAE.TAEFormat.SDT, Animations = [], Flags = new byte[8], SkeletonName = "skeleton.hkt", SibName = "c7000.sib", ID = 200007000 };
        borrowTae.Animations.Add(new TAE.Animation(700, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 30016 }, "a000_030016.hkt"));
        borrowTae.Animations.Add(new TAE.Animation(701, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 10001 }, "a000_010001.hkt"));
        borrowTae.Animations.Add(new TAE.Animation(1700, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 20003 }, "a000_020003.hkt"));
        borrowTae.Animations.Add(new TAE.Animation(1701, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 20000 }, "a000_020000.hkt"));
        borrowTae.Animations.Add(new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkt"));
        const string folder = @"N:\GR\data\INTERROOT_win64\chr\c7000\hkx_div00_compendium\";
        var borrowMain = new BND4();
        borrowMain.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 5000000, @"N:\GR\data\INTERROOT_win64\chr\c7000\tae\c7000.tae", borrowTae.Write()));
        var borrowBnd = new BND4();
        borrowBnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 1000003000, folder + "a000_003000.hkx", [1, 2, 3]));
        var borrowAdded = ChrMoves.AddAnimations([borrowMain, borrowBnd], borrowedPlan, new HashSet<int> { 3000 });
        var borrowBack = TAE.Read(borrowMain.Files[0].Bytes);
        Check("extra moves: the borrowed pose and the new ones get files copied from a whole template clip, and their entries play them",
            borrowAdded.Count == 4 && borrowBnd.Files.Any(f => f.ID == 1000000700 && f.Name == folder + "a000_000700.hkx" && f.Bytes.SequenceEqual(new byte[] { 1, 2, 3 }))
            && borrowBnd.Files.Any(f => f.ID == 1000000702) && borrowBnd.Files.Any(f => f.ID == 1000001702)
            && borrowBack.Animations.First(a => a.ID == 700) is { AnimFileName: "a000_000700.hkt", MiniHeader: TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false } }
            && borrowBack.Animations.First(a => a.ID == 702) is { AnimFileName: "a000_000702.hkt", MiniHeader: TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false } }
            && borrowBack.Animations.First(a => a.ID == 701).MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true, ImportHKXSourceAnimID: 10001 });

        var group = new TAE.EventGroup(0);
        var donorEntry = new TAE.Animation(3001, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003001.hkt");
        donorEntry.EventGroups.Add(group);
        donorEntry.Events.Add(new TAE.Event(0.1f, 0.5f, 1, 0, new byte[16], false) { Group = group });
        var clone = ChrMoves.CloneEntry(donorEntry, 3033);
        Check("extra attacks: the TAE entry is the donor's under the new ID, with groups of its own",
            clone.ID == 3033 && clone.AnimFileName == "a000_003033.hkt" && clone.Events.Count == 1 && clone.Events[0].Group is { } cg
            && !ReferenceEquals(cg, group) && clone.EventGroups.Contains(cg));
        var graph = Graph();
        int states = ChrMoves.AddStates(graph, [new ChrMoves.Added(3033, 3001)]);
        var all = HavokGraph.All(graph);
        var sm = all.OfType<hkbStateMachine>().First();
        var strings = all.OfType<hkbBehaviorGraphStringData>().First();
        var added = sm.m_states.FirstOrDefault(s => s.m_name == "Attack3033");
        var clip = (added?.m_generator as CustomManualSelectorGenerator)?.m_generators.OfType<hkbClipGenerator>().ToList();
        Check("extra attacks: a behaviour state per attack, playing the new clip (registered in the animation list), with both wildcard events",
            states == 1 && added is not null && clip is { Count: 1 } && clip[0].m_animationName == "a000_003033" && clip[0].m_animationInternalId == 2
            && strings.m_animationNames[2] == @"..\Model\chr\c7000\hkx\a000_003033.hkx"
            && sm.m_wildcardTransitions!.m_transitions.Where(t => t.m_toStateId == added.m_stateId).Select(t => strings.m_eventNames[t.m_eventId]).Order()
                .SequenceEqual(["W_Attack3033", "W_Event3033"])
            && all.OfType<hkbBehaviorGraphData>().First().m_eventInfos.Count == strings.m_eventNames.Count);

        var phaseGraph = Graph();
        int phaseStates = ChrMoves.AddStates(phaseGraph, [new ChrMoves.Added(1500, 3001)]);
        var phaseAll = HavokGraph.All(phaseGraph);
        var phaseSm = phaseAll.OfType<hkbStateMachine>().First();
        var phaseStrings = phaseAll.OfType<hkbBehaviorGraphStringData>().First();
        var phase = phaseSm.m_states.FirstOrDefault(st => st.m_name == "Attack1500");
        Check("AI moves: a phase change gets an Attack_SM state playing its own clip, reached by W_Attack1500 (what the AI's attack request fires)",
            phaseStates == 1 && phase?.m_generator is CustomManualSelectorGenerator { m_name: "Attack1500_CMSG", m_animId: 1500 } pg
            && pg.m_generators.OfType<hkbClipGenerator>().Single().m_animationName == "a000_001500"
            && phaseSm.m_wildcardTransitions!.m_transitions.Where(t => t.m_toStateId == phase.m_stateId).Select(t => phaseStrings.m_eventNames[t.m_eventId]).Order()
                .SequenceEqual(["W_Attack1500", "W_Event1500"]));

        var ownTae = new TAE { Format = TAE.TAEFormat.SDT, Animations = [], Flags = new byte[8], SkeletonName = "skeleton.hkt", SibName = "c7000.sib", ID = 200007000 };
        ownTae.Animations.Add(new TAE.Animation(1600, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 3000 }, "a000_003000.hkt"));
        ownTae.Animations.Add(new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkt"));
        var ownMain = new BND4();
        ownMain.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 5000000, @"N:\GR\data\INTERROOT_win64\chr\c7000\tae\c7000.tae", ownTae.Write()));
        var ownBnd = new BND4();
        ownBnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 1000003000, folder + "a000_003000.hkx", [1, 2, 3]));
        var ownAdded = ChrMoves.AddAnimations([ownMain, ownBnd], [new ChrMoves.Added(1500, 3000), new ChrMoves.Added(1600, 3000, OwnEntry: true)], new HashSet<int> { 3000 });
        var ownBack = TAE.Read(ownMain.Files[0].Bytes);
        Check("AI moves: a phase change gets a file and an entry; one the template has an entry for keeps it, pointed at its own file",
            ownAdded.Count == 2 && ownBnd.Files.Any(f => f.ID == 1000001500) && ownBnd.Files.Any(f => f.ID == 1000001600)
            && ownBack.Animations.Count(a => a.ID == 1600) == 1 && ownBack.Animations.Any(a => a.ID == 1500 && a.AnimFileName == "a000_001500.hkt")
            && ownBack.Animations.First(a => a.ID == 1600) is { AnimFileName: "a000_001600.hkt", MiniHeader: TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false } });

        var idleGraph = IdleGraph();
        int idleStates = ChrMoves.AddStates(idleGraph, [new ChrMoves.Added(702, 700)]);
        var idleAll = HavokGraph.All(idleGraph);
        var idles = idleAll.OfType<hkbStateMachine>().First(m => m.m_name == "IdleUniques_SM");
        var idleStrings = idleAll.OfType<hkbBehaviorGraphStringData>().First();
        var pose = idles.m_states.FirstOrDefault(st => st.m_name == "IdleUnique702");
        Check("extra moves: a waiting pose gets a state in the idle machine, named as Elden Ring names them, reached by its own wildcard only",
            idleStates == 1 && pose?.m_generator is CustomManualSelectorGenerator { m_name: "IdleUnique702_CMSG", m_animId: 702 } ps
            && ps.m_generators.OfType<hkbClipGenerator>().Single().m_animationName == "a000_000702"
            && idles.m_wildcardTransitions!.m_transitions.Where(t => t.m_toStateId == pose.m_stateId).Select(t => idleStrings.m_eventNames[t.m_eventId]).SequenceEqual(["W_IdleUnique702"])
            && idleAll.OfType<hkbStateMachine>().First(m => m.m_name == "Attack_SM").m_states.Count == 1);

        // ---- TemplateEffects ----
        var npcDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        for (int k = 0; k < TemplateEffects.Slots; k++)
            npcDef.Fields.Add(new PARAMDEF.Field(npcDef, PARAMDEF.DefType.s32, $"spEffectID{k}"));
        var npc = new PARAM { Rows = [] };
        npc.ApplyParamdef(npcDef);
        for (int chr = 0; chr < 10; chr++)
        {
            var r = new PARAM.Row(40000000 + chr * 10000, "", npcDef);
            r["spEffectID0"]!.Value = 90030;
            r["spEffectID1"]!.Value = 7140;
            r["spEffectID2"]!.Value = 5261;
            npc.Rows.Add(r);
        }
        var skeleton = new PARAM.Row(30610000, "Giant Beast Skeleton", npcDef);
        skeleton["spEffectID0"]!.Value = 5832; skeleton["spEffectID1"]!.Value = 90030; skeleton["spEffectID2"]!.Value = 12540;
        skeleton["spEffectID3"]!.Value = 7140; skeleton["spEffectID4"]!.Value = 5261;
        npc.Rows.Add(skeleton);
        var spDef = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", Fields = [] };
        spDef.Fields.Add(new PARAMDEF.Field(spDef, PARAMDEF.DefType.u16, "stateInfo"));
        spDef.Fields.Add(new PARAMDEF.Field(spDef, PARAMDEF.DefType.f32, "maxHpRate"));
        var sp = new PARAM { Rows = [] };
        sp.ApplyParamdef(spDef);
        var revive = new PARAM.Row(5832, "revive", spDef);
        revive["stateInfo"]!.Value = (ushort)143;
        sp.Rows.Add(revive);
        var area = new PARAM.Row(7140, "Area Scaling - Tier 15 (Farum Azula)", spDef);
        area["maxHpRate"]!.Value = 6.563f;
        sp.Rows.Add(area);
        var fx = new TemplateEffects(npc, sp);
        var ported = new PARAM.Row(70050000, "", npcDef);
        for (int k = 0; k < 5; k++)
            ported[$"spEffectID{k}"]!.Value = skeleton[$"spEffectID{k}"]!.Value;
        var dropped = fx.Strip(ported, 30610000, "Giant Beast Skeleton");
        Check("template effects: the skeleton's revival, its own effects, its area's scaling and the golden eyes come off, shared ones stay (first slot)",
            dropped.Order().SequenceEqual([5261, 5832, 7140, 12540]) && TemplateEffects.Effects(ported).SequenceEqual([90030]));
        return before;
    }

    /// <summary>A master machine over an Attack_SM and an IdleUniques_SM with IdleUnique700 (its wildcard and a named blend into it).</summary>
    private static hkbBehaviorGraph IdleGraph()
    {
        var attack = (hkbStateMachine)Graph().m_rootGenerator!;
        var strings = new hkbBehaviorGraphStringData
        {
            m_eventNames = ["W_Attack3001", "W_Event3001", "W_IdleUnique700", "IdleToIdleUnique1750_to_IdleUnique700"],
            m_animationNames = [@"..\Model\chr\c7000\hkx\a000_003001.hkx", @"..\Model\chr\c7000\hkx\a001_003001.hkx", @"..\Model\chr\c9997\hkx\a000\a000_000700.hkx"],
        };
        var data = new hkbBehaviorGraphData { m_stringData = strings, m_eventInfos = [new hkbEventInfo(), new hkbEventInfo(), new hkbEventInfo(), new hkbEventInfo()] };
        var idle = new hkbStateMachine
        {
            m_name = "IdleUniques_SM",
            m_states =
            [
                new hkbStateMachine.StateInfo
                {
                    m_name = "IdleUnique700", m_stateId = 0,
                    m_generator = new CustomManualSelectorGenerator
                    {
                        m_name = "IdleUnique700_CMSG", m_animId = 700,
                        m_generators = [new hkbClipGenerator { m_animationName = "a000_000700", m_name = "a000_000700_hkx_AutoSet_00", m_animationInternalId = 2 }],
                    },
                },
            ],
            m_wildcardTransitions = new hkbStateMachine.TransitionInfoArray
            {
                m_transitions = [new hkbStateMachine.TransitionInfo { m_eventId = 2, m_toStateId = 0 }, new hkbStateMachine.TransitionInfo { m_eventId = 3, m_toStateId = 0 }],
            },
        };
        var master = new hkbStateMachine
        {
            m_name = "Master_SM",
            m_states = [new hkbStateMachine.StateInfo { m_name = "Attack", m_stateId = 0, m_generator = attack }, new hkbStateMachine.StateInfo { m_name = "IdleUnique", m_stateId = 1, m_generator = idle }],
        };
        return new hkbBehaviorGraph { m_rootGenerator = master, m_data = data };
    }

    /// <summary>An Attack_SM with Attack3001 (two clips, a000 and a001) and its two wildcard transitions.</summary>
    private static hkbBehaviorGraph Graph()
    {
        var strings = new hkbBehaviorGraphStringData
        {
            m_eventNames = ["W_Attack3001", "W_Event3001"],
            m_animationNames = [@"..\Model\chr\c7000\hkx\a000_003001.hkx", @"..\Model\chr\c7000\hkx\a001_003001.hkx"],
        };
        var data = new hkbBehaviorGraphData { m_stringData = strings, m_eventInfos = [new hkbEventInfo(), new hkbEventInfo()] };
        var selector = new CustomManualSelectorGenerator
        {
            m_name = "Attack3001_CMSG", m_animId = 3001,
            m_generators =
            [
                new hkbClipGenerator { m_animationName = "a000_003001", m_name = "a000_003001_hkx_AutoSet_01", m_animationInternalId = 0 },
                new hkbClipGenerator { m_animationName = "a001_003001", m_name = "a001_003001_hkx_AutoSet_01", m_animationInternalId = 1 },
            ],
        };
        var sm = new hkbStateMachine
        {
            m_name = "Attack_SM",
            m_states = [new hkbStateMachine.StateInfo { m_name = "Attack3001", m_stateId = 1, m_generator = selector }],
            m_wildcardTransitions = new hkbStateMachine.TransitionInfoArray
            {
                m_transitions = [new hkbStateMachine.TransitionInfo { m_eventId = 0, m_toStateId = 1 }, new hkbStateMachine.TransitionInfo { m_eventId = 1, m_toStateId = 1 }],
            },
        };
        return new hkbBehaviorGraph { m_rootGenerator = sm, m_data = data };
    }
}
