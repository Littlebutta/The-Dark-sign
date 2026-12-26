using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// enemy-selftest: offline checks of the enemy porter's planning and conversion steps (no game files needed): template
/// choice, character and NpcParam IDs, archive renames, skin indices, the chr map it writes (read back by the map
/// port), TAE section keys and the TAE merge.
/// </summary>
public static class EnemySelfTest
{
    public static int Run()
    {
        int failures = 0;
        void Check(string what, bool ok)
        {
            Console.WriteLine($"enemy-selftest: {(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }

        // Template choice: the template that has DS3's bones, stands as big and is the same kind wins.
        ChrPort.Shape Sk(float size, params (string, int)[] b) => new(b.Select(x => x.Item1).ToList(), b.Select(x => (short)x.Item2).ToList(), size);
        var human = Sk(2.0f, ("Master", -1), ("Pelvis", 0), ("Spine", 1), ("Neck", 2), ("Head", 3), ("L_Thigh", 1), ("R_Thigh", 1));
        var imp = Sk(1.1f, ("Master", -1), ("Pelvis", 0), ("Spine", 1), ("Neck", 2), ("Head", 3), ("L_Thigh", 1), ("R_Thigh", 1));
        var dog = Sk(1.2f, ("Master", -1), ("Pelvis", 0), ("Tail1", 1), ("Tail2", 2), ("FrontLeg_L", 1), ("FrontLeg_R", 1));
        var knight = new EnemyPort.ErEnemy("c4300", 43000000, 43000000, "Banished Knight", false, "test");
        var soldier = new EnemyPort.ErEnemy("c4310", 43100000, 43100000, "Godrick Soldier", false, "test");
        var hound = new EnemyPort.ErEnemy("c4410", 44100000, 44100000, "Wolf", false, "test");
        var impEnemy = new EnemyPort.ErEnemy("c3080", 30800000, 30800000, "Imp", false, "test");
        var shapes = new Dictionary<string, ChrPort.Shape> { ["c4300"] = human, ["c4310"] = human, ["c4410"] = dog, ["c3080"] = imp };
        // Behaviour variations stay five digits (both games' highest: Elden Ring 91000, DS3 99900). Up to 1.0.368 a
        // ported enemy got its character ID * 100 (Pontiff c7105 = 710500, rows 910500010...) and no hit found its row.
        Check("attack variation: a ported enemy gets its character ID * 10, the next free one of its ten when taken, never six digits, else from 9001 and never a round hundred (the game answers for the other ninety-nine from there)",
            AttackParamPort.ChooseVariation(new HashSet<int>(), 7105 * 10) == 71050
            && AttackParamPort.ChooseVariation(new HashSet<int> { 70000 }, 7000 * 10) == 70001
            && AttackParamPort.ChooseVariation(new HashSet<int> { 71050 }, 7105 * 10) == 71051
            && AttackParamPort.ChooseVariation(new HashSet<int>(), 7105 * 100) == 9001
            && AttackParamPort.RowId(2, 71050, 10) == 271050010 && AttackParamPort.RowId(2, 710500, 10) == -1);
        PARAM.Row BehaviourRow(int id, int variation, int judge)
        {
            var def = new PARAMDEF { ParamType = "TEST" };
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, "variationId"));
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, "behaviorJudgeId"));
            var row = new PARAM.Row(id, "", def);
            row["variationId"].Value = variation;
            row["behaviorJudgeId"].Value = judge;
            return row;
        }
        Check("attack rows: a row an effect asks for by its own number (the Jailers' drain, 1090) isn't one of a move's",
            AttackParamPort.Prefix(BehaviourRow(1090, 22300, 700)) == -1 && AttackParamPort.Prefix(BehaviourRow(222300798, 22300, 798)) == 2);
        // Material numbers as Elden Ring's models carry them (vanilla c4340: 0-12, 2, 14-17). DS3 leaves 0 in every
        // material, and up to 1.0.383 ported models kept those 0s: enemies drew untextured until frostbite redrew them.
        var numbered = new FLVER2();
        foreach (var (name, mtd, tex) in new[] { ("body", "C[a].matxml", ""), ("head", "C[b].matxml", ""), ("wire", "C[c].matxml", ""),
                     ("wire2", "c[C].MATXML", ""), ("other", "C[c].matxml", "x.tif") })
        {
            var m = new FLVER2.Material(name, mtd, 0);
            m.Textures.Add(new FLVER2.Texture("g_DiffuseTexture", tex, System.Numerics.Vector2.One, 0, 0, 0, 0, 0));
            numbered.Materials.Add(m);
        }
        int renumbered = FlverMaterialNumbers.Apply(numbered);
        Check("material numbers: each material gets the position of the first one with the same material file, as Elden Ring's own models (0 1 2 2 4)",
            string.Join(" ", numbered.Materials.Select(m => m.Index)) == "0 1 2 2 4" && renumbered == 4 && FlverMaterialNumbers.Apply(numbered) == 0);
        Check("kept bones: equal skeletons keep all, names are case-insensitive",
            ChrPort.KeptBones(human, Sk(2, ("master", -1), ("PELVIS", 0), ("Spine", 1))) == 3);
        Check("kept bones: a bone under another parent that comes earlier is kept, under a new bone it is not",
            ChrPort.KeptBones(human, Sk(2, ("Master", -1), ("Pelvis", 0), ("Spine", 0), ("Neck1", 2), ("Neck", 3))) == 3);
        Check("kept bones without parents count the names both have", ChrPort.KeptBones(new ChrPort.Shape(["A", "B"], []), new ChrPort.Shape(["B", "C"], [])) == 1);
        Check("size match: equal 1, half 0.5, unknown 0.5", ChrPort.SizeMatch(2, 2) == 1 && ChrPort.SizeMatch(1, 2) == 0.5 && ChrPort.SizeMatch(0, 2) == 0.5);
        var ds3Knight = new ChrPort.Ds3Chr(1100, "Lothric Knight", false, [110000]);
        var pick = ChrPort.PickTemplate(ds3Knight, human, [hound, impEnemy, soldier, knight], e => shapes[e.Model]);
        Check($"a DS3 knight gets the knight, not the Imp with the same bone names or the soldier ({pick?.Template.Model})", pick?.Template.Model == "c4300" && pick?.Match == 1);
        var ds3Jailer = new ChrPort.Ds3Chr(2230, "Jailer", false, [223000]);
        Check("a man-sized DS3 enemy with no kind gets a man-sized template, not the Imp",
            ChrPort.PickTemplate(ds3Jailer, human, [impEnemy, soldier], e => shapes[e.Model])?.Template.Model == "c4310");
        var dragon = new EnemyPort.ErEnemy("c4500", 45000000, 45000000, "Flying Dragon", false, "test");
        var skeletonEnemy = new EnemyPort.ErEnemy("c3500", 35000000, 35000000, "Large Skeleton", false, "test");
        var other = Sk(2.0f, ("Root", -1), ("Hips", 0), ("Chest", 1));
        shapes["c4500"] = human with { Size = 60 };
        shapes["c3500"] = other;
        var ranked = ChrPort.RankTemplates(new ChrPort.Ds3Chr(1070, "Skeleton", false, [107000]), human, [dragon, skeletonEnemy], e => shapes[e.Model]);
        Check("a template of a wholly different size comes last even with every bone (a dragon's files for a skeleton), and the pick then has too few bones for the DS3 model",
            ranked[0].Template.Model == "c3500" && ranked[0].Match < ChrPort.MinBoneMatch && ranked[1].Match == 1);
        Check("a template with DS3's bones comes before a better-scoring one that cannot carry the DS3 model",
            ChrPort.PickTemplate(new ChrPort.Ds3Chr(1310, "Outrider Knight", false, [131000]), human with { Size = 4 }, [knight, skeletonEnemy], e => e.Model == "c4300" ? human : other with { Size = 4 })?.Template.Model == "c4300");
        // Whose moves a character plays (MoveOwners): the NpcParam row it is placed with names them, not its number, and a binder may name a second one.
        var ownerDef = new PARAMDEF { ParamType = "NPC_PARAM_ST" };
        ownerDef.Fields.Add(new PARAMDEF.Field(ownerDef, PARAMDEF.DefType.s16, MoveOwners.Field));
        var owners = new PARAM { Rows = [] };
        foreach (var (id, owner) in new[] { (107100, -1), (107300, 1070), (110000, -1), (110500, -1), (110600, 1105), (128000, 1280), (128010, -1), (613000, 2270) })
        {
            var row = new PARAM.Row(id, "", ownerDef);
            row.Cells[0].Value = (short)owner;
            owners.Rows.Add(row);
        }
        MoveOwners.Learn(owners, [(1071, [107300]), (1105, [110500])]);
        var opened = new List<int>();
        List<BinderFile> OwnerBinder(int chr)
        {
            opened.Add(chr);
            return chr == 1105 ? [new BinderFile(Binder.FileFlags.Flag1, MoveOwners.SecondFile, @"N:\FDP\data\chr\ref_c1100.txt", []), new BinderFile(Binder.FileFlags.Flag1, 1_000_003_000, "a000_003000.hkx", [1])]
                : [new BinderFile(Binder.FileFlags.Flag1, 1_000_003_000, "a000_003000.hkx", [2])];
        }
        var (ownerFiles, ownerSources) = MoveOwners.Read(1106, OwnerBinder);
        bool ownersOk = MoveOwners.Of(1071) == 1070 && MoveOwners.Of(1106) == 1105 && MoveOwners.Of(1105) == 1105 && MoveOwners.Of(1280) == 1280 && MoveOwners.Of(6130) == 2270 && MoveOwners.Of(9999) == 9999;
        MoveOwners.Learn(null);
        Check("whose moves: DS3's row names the character whose files are opened in place of its own, and that binder a second one, whose moves come after",
            ownersOk && ownerSources.SequenceEqual([1105, 1100]) && opened.SequenceEqual([1105, 1100]) && ownerFiles.Select(f => f.Bytes.FirstOrDefault()).SequenceEqual(new byte[] { 0, 1, 2 })
            && MoveOwners.Of(1106) == 1106 && MoveOwners.Second([new BinderFile(Binder.FileFlags.Flag1, 6_000_000, @"c1100.txt", [])]) is null);
        Check("a move's file: the a999 placeholder of an empty binder is none",
            ChrPort.IsMoveFile("a000_003000.hkx") && !ChrPort.IsMoveFile("a999_999999.hkx") && !ChrPort.IsMoveFile("skeleton.hkx"));
        var lostMoves = new Dictionary<(int Section, int Id), ChrPort.Ds3Move>
        {
            [(0, 0)] = new([], (0, 0)), [(0, 3000)] = new([], (0, 3000)), [(0, 3001)] = new([], (0, 3000)),
            [(0, 3005)] = new([], (0, 3005)), [(0, 6001)] = new([], (0, 6001)), [(1, 3005)] = new([], (1, 3005)),
        };
        var lost = ChrPort.LostMoves(lostMoves, lostMoves.Keys, [(0, 0), (0, 3000)]);
        Check($"lost moves: a DS3 move whose clip plays nowhere is listed, one that shares a played clip or sits in a variant section is not ({ChrPort.LostSummary(lost)})",
            lost.SequenceEqual([3005, 6001]) && ChrPort.LostSummary(lost) == "3xxx x1 (3005) 6xxx x1 (6001)");
        var markerDir = Path.Combine(Path.GetTempPath(), "darksign-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(markerDir);
        try
        {
            var marker = Path.Combine(markerDir, "ItemlotParam.xml.missing");
            File.WriteAllText(marker, "https://x/ER/Defs/ItemlotParam.xml");
            Check("download cache: a not-found marker answers only for its own address (Windows reads ItemLotParam.xml.missing as ItemlotParam.xml.missing)",
                ExternalData.MarkedMissing(marker, "https://x/ER/Defs/ItemlotParam.xml") && !ExternalData.MarkedMissing(marker, "https://x/ER/Defs/ItemLotParam.xml")
                && !ExternalData.MarkedMissing(Path.Combine(markerDir, "none.missing"), "https://x/ER/Defs/ItemlotParam.xml"));
        }
        finally
        {
            Directory.Delete(markerDir, true);
        }
        Check("size: by head height when both have a head, by the box otherwise",
            ChrPort.SizeMatch(new ChrPort.Shape([], [], 2, 1), new ChrPort.Shape([], [], 2, 2)) == 0.5 && ChrPort.SizeMatch(new ChrPort.Shape([], [], 2, 0), new ChrPort.Shape([], [], 2, 2)) == 1);
        var rest = ChrPort.RestSize(["Master", "Pelvis", "Head", "Throw_Target2"], [-1, 0, 1, 0],
            [(System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity), (new(0, 1, 0), System.Numerics.Quaternion.Identity), (new(0, 0.7f, 0), System.Numerics.Quaternion.Identity), (new(0, 30, 0), System.Numerics.Quaternion.Identity)]);
        Check($"rest size: head height adds up the chain ({rest.Head})", Math.Abs(rest.Head - 1.7f) < 1e-5);
        var ds3Dog = new ChrPort.Ds3Chr(1300, "Hound Rat", false, [130000]);
        Check("a DS3 four-legged enemy gets the four-legged template",
            ChrPort.PickTemplate(ds3Dog, dog, [knight, hound], e => shapes[e.Model])?.Template.Model == "c4410");
        Check("no candidates with a skeleton means no template", ChrPort.PickTemplate(ds3Dog, dog, [knight], _ => null) is null);

        // Moves: DS3's own move of the same ID, else the nearest DS3 move of the same kind, never the template's.
        var have = new HashSet<(int, int)> { (0, 0), (0, 2000), (0, 2001), (0, 3000), (0, 3004), (0, 3006), (0, 5000), (0, 5001), (0, 8000), (0, 8001), (0, 8021), (0, 10000), (1, 8000) };
        Check("moves: the same ID wins, in its section first", ChrPort.ChooseMove((0, 3004), have) == (0, 3004) && ChrPort.ChooseMove((1, 8000), have) == (1, 8000)
            && ChrPort.ChooseMove((1, 3000), have) == (0, 3000));
        Check("moves: a template attack DS3 lacks plays the nearest DS3 attack, same last digit first (3016 -> 3006, 3003 -> 3004)",
            ChrPort.ChooseMove((0, 3016), have) == (0, 3006) && ChrPort.ChooseMove((0, 3003), have) == (0, 3004));
        Check("moves: being hit from a side keeps the side (8031 -> 8021), a dodge plays a step (6001 -> 5001), a second death the first (11010 -> 10000)",
            ChrPort.ChooseMove((0, 8031), have) == (0, 8021) && ChrPort.ChooseMove((0, 6001), have) == (0, 5001) && ChrPort.ChooseMove((0, 11010), have) == (0, 10000));
        Check("moves: a kind DS3 has nothing of plays its idle (13000 -> 0)", ChrPort.ChooseMove((0, 13000), have) == (0, 0));

        // Section fallback (Demon in Pain, 1.0.851): a section entry borrowing another move's file plays DS3's same-ID move.
        {
            var ds3Files = new Dictionary<(int, int), (int, int)> { [(0, 20002)] = (0, 20002), [(0, 20003)] = (0, 20002), [(0, 3000)] = (0, 3000), [(1, 3000)] = (1, 3000) };
            (int, int)? hkxOf((int, int) k) => ds3Files.TryGetValue(k, out var f) ? f : null;
            // Template files: a000_020002 filled with DS3 20002, a000_003000 with 3000, a001_003000 with DS3 a001 3000, a000_020100 with 20002 too.
            var chosenFiles = new Dictionary<(int, int), (int, int)> { [(0, 20100)] = (0, 20002), [(0, 20002)] = (0, 20002), [(0, 3000)] = (0, 3000), [(1, 3000)] = (1, 3000) };
            var holders = ChrPort.SameIdHolders(chosenFiles, k => ds3Files[k]);
            Check("section fallback: a DS3 animation is held by the file of its own ID first", holders[(0, 20002)] == (0, 20002));
            Check("section fallback: 1020002 borrowing 3000's file plays 20002's (base) file",
                ChrPort.SectionFallback((1, 20002), 0, (0, 3000), hkxOf, holders) == (0, 20002));
            Check("section fallback: 20003 already on 20002's file (DS3 borrows it too) is left alone",
                ChrPort.SectionFallback((0, 20003), 0, (0, 20002), hkxOf, holders) is null);
            Check("section fallback: a section move DS3 has of its own wins over the base",
                ChrPort.SectionFallback((1, 3000), 0, (0, 3000), hkxOf, holders) == (1, 3000));
            Check("section fallback: an ID DS3 has no move of is left alone", ChrPort.SectionFallback((1, 9999), 0, (0, 3000), hkxOf, holders) is null);
            Check("section fallback: no cross-section borrow from a section's own TAE file", ChrPort.SectionFallback((1, 20002), 1, (1, 3000), hkxOf, holders) is null);
        }

        // Cancel and super armor windows come from the DS3 move (ChrTae.JumpTable).
        {
            static TAE.Event Flag(float a, float b, int id) => new(a, b, 0, 0, [.. BitConverter.GetBytes(id), 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 6, 0, 0, 0], false);
            var template = new TAE.Animation(20003, new TAE.Animation.AnimMiniHeader.Standard(), "a000_020003.hkt");
            var group = new TAE.EventGroup(0);
            template.EventGroups = [group];
            foreach (var e in new[] { Flag(0, 2, 28), Flag(2, 3.3f, 23), Flag(2.1f, 3.3f, 86), Flag(2.1f, 3.3f, 24) })
            {
                e.Group = group;
                template.Events.Add(e);
            }
            var ds3 = new List<TAE.Event> { Flag(0, 21, 24), Flag(21.9f, 22, 23), Flag(21.9f, 22, 86) };
            var revival = ChrTae.Merge(ds3, template, new Dictionary<int, int> { [0] = 16 }, new Dictionary<int, TAE.EventGroup>(), 22, 3.3f);
            var jts = revival.Select(e => (ChrTae.JumpTableId(e), e.StartTime)).ToList();
            Check("cancels: the template's AI cancels and super armor go, DS3's come at DS3's times; the engine's foot IK flag stays (scaled)",
                jts.Count == 4 && jts.Contains((24, 0f)) && jts.Contains((23, 21.9f)) && jts.Contains((86, 21.9f))
                && jts.Any(j => j.Item1 == 28) && revival.All(e => e.Group == group));
        }

        // Move windows (ChrTae.JumpTable) and turn speeds (224) come from the DS3 move too (Friede's attacks, 1.0.973).
        {
            static TAE.Event Flag(float a, float b, int id) => new(a, b, 0, 0, [.. BitConverter.GetBytes(id), 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 6, 0, 0, 0], false);
            static TAE.Event Turn(float a, float b, float speed, byte unk) => new(a, b, 224, 0, [.. BitConverter.GetBytes(speed), 0, unk, 0, 0], false);
            var template = new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkt");
            var jtGroup = new TAE.EventGroup(0);
            var turnGroup = new TAE.EventGroup(224);
            template.EventGroups = [jtGroup, turnGroup];
            foreach (var e in new[] { Flag(0, 1, 5), Flag(0, 1, 28) })
            {
                e.Group = jtGroup;
                template.Events.Add(e);
            }
            foreach (var e in new[] { Turn(0, 0.5f, 90, 0xFF), Turn(0.5f, 3, 0, 0xFF) })
            {
                e.Group = turnGroup;
                template.Events.Add(e);
            }
            foreach (var e in new[] { Flag(0, 1, 132), Flag(0, 1, 39), Flag(0.2f, 0.4f, 67) })
            {
                e.Group = jtGroup;
                template.Events.Add(e);
            }
            // DS3's guard window names the guard row's BehaviorParam judge (910, the Lothric Knight's spear) and has
            // leftovers in ArgD (0x55); its flag 0 does nothing.
            var guard = new TAE.Event(0.2f, 2.8f, 0, 0, [3, 0, 0, 0, 0, 0, 0, 0, .. BitConverter.GetBytes(910), 6, 0x55, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], false);
            var ds3 = new List<TAE.Event> { Flag(0.6f, 0.7f, 5), Flag(0.6f, 1.5f, 113), guard, Flag(0, 3, 0), Turn(0, 0.8f, 360, 0), Turn(0.8f, 1.5f, 45, 0) };
            var attack = ChrTae.Merge(ds3, template, new Dictionary<int, int> { [0] = 16, [224] = 8 }, new Dictionary<int, TAE.EventGroup>(), 3, 3);
            var turns = attack.Where(e => e.Type == 224).Select(e => (e.StartTime, BitConverter.ToSingle(e.GetParameterBytes(false), 0), e.GetParameterBytes(false)[5], e.GetParameterBytes(false).Length)).ToList();
            var jts = attack.Where(e => e.Type == 0).Select(e => (ChrTae.JumpTableId(e), e.StartTime)).ToList();
            var guardBytes = attack.FirstOrDefault(e => ChrTae.JumpTableId(e) == 3)?.GetParameterBytes(false);
            Check("move windows: DS3's guard (3) comes with its behaviour judge at Elden Ring's length, the unused byte cleared",
                guardBytes is { Length: 16 } && BitConverter.ToInt32(guardBytes, 8) == 910 && guardBytes[12] == 6 && guardBytes[13] == 0);
            Check("move windows: DS3's parry (5) and height correction (113) at DS3's times; the template's parry, jump, hurtbox and invincibility windows gone, its foot IK flag kept, DS3's empty flag left out",
                jts.Count == 4 && jts.Contains((5, 0.6f)) && jts.Contains((113, 0.6f)) && jts.Any(j => j.Item1 == 28) && !jts.Contains((5, 0f)));
            Check("turn speed: DS3's 360/45 deg/s at DS3's times, Elden Ring's 0xFF byte, template length; the template's turns gone",
                turns.Count == 2 && turns.Contains((0f, 360f, (byte)0xFF, 8)) && turns.Contains((0.8f, 45f, (byte)0xFF, 8))
                && attack.Where(e => e.Type == 224).All(e => e.Group == turnGroup));
        }

        // Stand-ins (ChrStandIns): a clip whose state only number-named events enter is asked for; any other entry plays it.
        {
            static HKLib.hk2018.hkbClipGenerator Clip(string name) => new() { m_animationName = name };
            static HKLib.hk2018.hkbStateMachine.StateInfo State(int id, params string[] clips) =>
                new() { m_stateId = id, m_generator = new HKLib.hk2018.CustomManualSelectorGenerator { m_generators = [.. clips.Select(Clip)] } };
            static HKLib.hk2018.hkbStateMachine.TransitionInfo To(int state, int ev) => new() { m_toStateId = state, m_eventId = ev };
            var damage = State(1, "a000_008031");
            damage.m_transitions = new() { m_transitions = [To(2, 2)] };
            var inner = new HKLib.hk2018.hkbStateMachine { m_states = [State(0, "a000_000700")], m_wildcardTransitions = new() { m_transitions = [To(0, 4)] } };
            var sm = new HKLib.hk2018.hkbStateMachine
            {
                m_states = [State(0, "a000_003016", "a001_003016"), damage, State(2, "a000_003000"), State(3, "a000_003999"), new() { m_stateId = 4, m_generator = inner }],
                m_wildcardTransitions = new() { m_transitions = [To(0, 0), To(0, 1), To(1, 3), To(2, 5)] },
            };
            var graph = new HKLib.hk2018.hkbBehaviorGraph
            {
                m_rootGenerator = new HKLib.hk2018.CustomManualSelectorGenerator { m_generators = [sm, Clip("a000_043000")] },
                m_data = new() { m_stringData = new() { m_eventNames = ["W_Attack3016", "W_Event3016", "W_DamageSmall", "W_Damage8031", "W_Event700", "W_Attack3000"] } },
            };
            var asked = ChrStandIns.AskedOnly(graph);
            Check($"stand-ins: W_Attack3016/W_Event3016 only -> asked (3016); a blend from a damage state (3000), no entry (3999), W_Damage8031 (8031) and a layer clip (43000) -> played; a nested machine's state judged on its own (W_Event700) [{string.Join(",", asked.Order())}]",
                asked.SetEquals([3016, 700]));
            var entries = new List<((int, int) Key, (int, int)? File, (int, int)? Borrows)>
            {
                ((0, 3016), (0, 3016), null), ((1, 3016), (1, 3016), null),   // asked, unnamed: out
                ((0, 3017), (0, 3017), null), ((0, 1700), null, (0, 3017)),   // 1700 is DS3's and plays 3017 whole: 3017 stays
                ((0, 3018), (0, 3018), null), ((0, 702), (0, 3018), null),    // 702 (DS3's) borrows 3018's file: stays
                ((0, 3019), (0, 3019), null),                                   // a script names it: stays
                ((0, 8031), (0, 8031), null),                                   // the behaviour plays it: stays
            };
            var askedSet = new HashSet<int> { 3016, 3017, 3018, 3019 };
            var ds3Has = new HashSet<int> { 1700, 702 };
            var (dropFiles, dropEntries) = ChrStandIns.Drops(entries.Where(e => e.File is not null).Select(e => e.File!.Value).Distinct(), entries,
                k => !ds3Has.Contains(k.Item2), askedSet, new HashSet<int> { 3019 });
            Check($"stand-ins: unasked unnamed moves are left out with their entries, unless a move that stays borrows them [{string.Join(",", dropEntries.Order())}]",
                dropFiles.SetEquals([(0, 3016), (1, 3016)]) && dropEntries.SetEquals([(0, 3016), (1, 3016)]));
            Check("stand-ins: with the templates' AI nothing is left out",
                ChrStandIns.Drops([(0, 3016)], entries, _ => true, askedSet, null).Files.Count == 0);

            // Moves the behaviour script looks for before it plays them: a stand-in would say yes where DS3 says no.
            List<((int, int) Key, (int, int)? File, (int, int)? Borrows)> hits =
                [((0, 8020), (0, 8020), null), ((0, 8030), (0, 8030), null), ((0, 8040), (0, 8020), null), ((0, 8700), (0, 8700), null), ((0, 8100), (0, 8100), null), ((0, 6000), null, (0, 8100))];
            bool refused((int Section, int Id) k) => ChrStandIns.NewFlinch(k.Id) || ChrStandIns.AsksFirst(k.Id) && k.Id != 8020;
            var (hitFiles, hitEntries) = ChrStandIns.Drops([(0, 8020), (0, 8030), (0, 8700), (0, 8100)], hits, _ => true, new HashSet<int>(), null, refused);
            Check("moves the script looks for: Elden Ring's flinches and a stance break DS3 hasn't got go, one that plays another's file too, that file and one a move borrows whole stay",
                hitFiles.SetEquals([(0, 8030), (0, 8700)]) && hitEntries.SetEquals([(0, 8030), (0, 8040), (0, 8700)]));
            Check("moves the script looks for: 8030-8057 are Elden Ring's flinches; it looks for walks, turns, DS3's flinches, blows, twitches and deaths of a special kind, not for the fighting stance, a guard's hit, the still pose or the plain death",
                ChrStandIns.NewFlinch(8030) && ChrStandIns.NewFlinch(8057) && !ChrStandIns.NewFlinch(8038) && !ChrStandIns.NewFlinch(8060) && !ChrStandIns.NewFlinch(8020)
                && new[] { 0, 1020, 2002, 2300, 5010, 8000, 8023, 8101, 8140, 8703, 9000, 9322, 10010, 10061, 10110, 12010 }.All(ChrStandIns.AsksFirst) && !new[] { 20, 700, 3000, 6001, 8200, 8410, 8600, 9500, 10000, 10001, 12000 }.Any(ChrStandIns.AsksFirst));
        }
        var moveTae = new TAE { Format = TAE.TAEFormat.DS3, Animations = [] };
        var idleEvents = new List<TAE.Event> { new(0, 1, 16, 0, new byte[16], false) };
        moveTae.Animations.Add(new TAE.Animation(0, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 20 }, "a000_000000.hkt") { Events = idleEvents });
        moveTae.Animations.Add(new TAE.Animation(20, new TAE.Animation.AnimMiniHeader.Standard(), "a000_000020.hkt") { Events = [] });
        moveTae.Animations.Add(new TAE.Animation(2300, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 0 }, "a000_002300.hkt") { Events = [] });
        moveTae.Animations.Add(new TAE.Animation(7401, new TAE.Animation.AnimMiniHeader.Standard(), "a000_007401.hkt") { Events = [] });
        var ds3Moves = ChrPort.Ds3Moves([(0, moveTae)], new HashSet<(int, int)> { (0, 20), (0, 3000) });
        Check("DS3 moves: an entry that borrows a file plays it (idle 0 -> file 20), one that plays another entry follows it, one without a file is left out, a file without an entry is a move",
            ds3Moves.Count == 4 && ds3Moves[(0, 0)].Hkx == (0, 20) && ReferenceEquals(ds3Moves[(0, 0)].Events, idleEvents)
            && ds3Moves[(0, 2300)].Hkx == (0, 20) && ReferenceEquals(ds3Moves[(0, 2300)].Events, idleEvents)
            && !ds3Moves.ContainsKey((0, 7401)) && ds3Moves[(0, 3000)].Hkx == (0, 3000));
        {
            // DS3's section fallback (Friede's phase-2 1003039 has no a001 file): the entry plays a000's file with its own events.
            var sectionTae = new TAE { Format = TAE.TAEFormat.DS3, Animations = [] };
            var iceEvents = new List<TAE.Event> { new(0.5f, 0.6f, 2, 0, new byte[8], false) };
            sectionTae.Animations.Add(new TAE.Animation(1003039, new TAE.Animation.AnimMiniHeader.Standard(), "a001_003039.hkt") { Events = iceEvents });
            sectionTae.Animations.Add(new TAE.Animation(1003040, new TAE.Animation.AnimMiniHeader.Standard(), "a001_003040.hkt") { Events = [] });
            var sectionMoves = ChrPort.Ds3Moves([(1, sectionTae)], new HashSet<(int, int)> { (0, 3039) });
            Check("DS3 moves: a section entry with no file of its section plays the base file with its own events; with no base file either it is left out",
                sectionMoves.TryGetValue((1, 3039), out var ice) && ice.Hkx == (0, 3039) && ReferenceEquals(ice.Events, iceEvents) && !sectionMoves.ContainsKey((1, 3040)));
        }
        Check("an Elden Ring entry's file: its own, the one it borrows, none when it plays another entry",
            ChrPort.ErHkx(moveTae.Animations[1], 0) == (0, 20) && ChrPort.ErHkx(moveTae.Animations[0], 0) == (0, 20) && ChrPort.ErHkx(moveTae.Animations[2], 0) is null);

        // Graph clips with no animation (the Giant Serpent-man's idle 0, 1.0.753): DS3's move of the same ID gets a file
        // and an entry; a section clip plays DS3's base move of its ID; a clip DS3 has no move of stays empty (no stand-in).
        var graphTae = new TAE { Format = TAE.TAEFormat.SDT, Animations = [] };
        graphTae.Animations.Add(new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkt") { Events = [] });
        var graphBnd = new BND4();
        var carrierFile = new BinderFile(Binder.FileFlags.Flag1, 3000, "N:\\GR\\data\\INTERROOT_win64\\chr\\c7000\\hkx\\a000_003000.hkx", [1, 2, 3]);
        graphBnd.Files.Add(carrierFile);
        var graphResult = ChrGraphClips.AddDs3Moves(graphTae, [(0, 0), (0, 3000), (2, 0), (0, 43000), (3, 3000)],
            new HashSet<(int, int)> { (0, 3000) }, new HashSet<(int, int)> { (0, 0), (0, 3000), (0, 20) }, [(graphBnd, carrierFile, 3000)]);
        var idleFile = graphBnd.Files.FirstOrDefault(f => f.Name.EndsWith("a000_000000.hkx"));
        var sectionIdle = graphTae.Animations.FirstOrDefault(a => a.ID == 2_000_000);
        var sectionAttack = graphTae.Animations.FirstOrDefault(a => a.ID == 3_003_000);
        Check("graph clips with no animation: DS3's idle 0 gets its own file and entry, a002_000000 and a003_003000 play DS3's base move of their ID, 43000 (no DS3 move) stays empty",
            graphResult.Files.SequenceEqual([(0, 0)]) && idleFile is { ID: 0 } && graphTae.Animations.Any(a => a.ID == 0 && a.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false })
            && sectionIdle?.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true, ImportHKXSourceAnimID: 0 }
            && sectionAttack?.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true, ImportHKXSourceAnimID: 3000 }
            && graphResult.Unmatched.SequenceEqual([(0, 43000)]) && !graphTae.Animations.Any(a => a.ID == 43000)
            && ChrPort.ErHkx(sectionIdle, 0) == (0, 0));

        // The body of a character whose model isn't ported: by kind, never wildlife (the Undead Settlement's
        // Overgrown Skeletons were deer on 1.0.271: the deer shared the most bone names with them).
        var deer = new EnemyPort.ErEnemy("c6010", 60100000, 60100000, "Deer", false, "test");
        var erSkeleton = new EnemyPort.ErEnemy("c3500", 35000000, 35000000, "Large Skeleton", false, "test");
        var erBoss = new EnemyPort.ErEnemy("c4640", 46400000, 46400000, "Ulcerated Tree Spirit", true, "test");
        var ds3SkeletonBones = new[] { "Master", "Pelvis", "Tail1", "RootPos", "Sword" };
        var bodyBones = new Dictionary<string, IReadOnlyList<string>>(shapes.ToDictionary(kv => kv.Key, kv => kv.Value.Names))
        {
            ["c6010"] = ["Master", "Pelvis", "Tail1", "Tail2"], ["c3500"] = ["Master", "Skull"], ["c4640"] = ["Master", "Root1"],
        };
        var ds3Skeleton = new ChrPort.Ds3Chr(1070, "Overgrown Skeleton - Scimitar - Undead Settlement", false, [107000]);
        Check("bone names alone would pick the deer",
            ChrPort.BoneMatch(ds3SkeletonBones, bodyBones["c6010"]) > ChrPort.BoneMatch(ds3SkeletonBones, bodyBones["c3500"]));
        Check("an unported DS3 skeleton stands as an Elden Ring skeleton",
            ChrPort.PickBody(ds3Skeleton, ds3SkeletonBones, [deer, erSkeleton, knight], e => bodyBones[e.Model])?.Template.Model == "c3500");
        var ds3Odd = new ChrPort.Ds3Chr(2150, "Crystal Lizard", false, [215000]);
        Check("with no Elden Ring enemy of its kind, the best-matching opponent stands in, not wildlife or a boss",
            ChrPort.PickBody(ds3Odd, dog.Names, [deer, erBoss, knight, hound], e => bodyBones[e.Model])?.Template.Model == "c4410");
        var ds3Boss = new ChrPort.Ds3Chr(5270, "Dancer of the Boreal Valley", true, [527000]);
        Check("an unported DS3 boss stands as an Elden Ring boss",
            ChrPort.PickBody(ds3Boss, human.Names, [deer, knight, erBoss], e => bodyBones[e.Model])?.Template.Model == "c4640");
        Check("only wildlife to choose from means no body", ChrPort.PickBody(ds3Skeleton, ds3SkeletonBones, [deer], e => bodyBones[e.Model]) is null);
        Check("wildlife and helper characters are bystanders, enemies are not",
            new[] { "Deer", "Eagle", "Talk Dummy", "Bullet Dummy", "Bonfire", "BuddyStone", "Ash of War Scarab", "Melina" }.All(DarkSign.Randomizer.Logic.EnemyKinds.IsBystander)
            && !new[] { "Warhawk", "Large Skeleton", "Giant Rat", "Wolf", "Howling Imp", "Goatman", "Exile Soldier" }.Where(DarkSign.Randomizer.Logic.EnemyKinds.IsBystander).Any());

        // New character IDs: DS3 order, skipping IDs the game has, identical on every PC.
        var ids = ChrPort.AssignIds([1300, 1100, 1100, 1200], n => n == 7001);
        Check("character IDs go in DS3 order and skip taken ones (c1100->7000, c1200->7002, c1300->7003)",
            ids.Count == 3 && ids[1100] == 7000 && ids[1200] == 7002 && ids[1300] == 7003);
        Check("character IDs stop at c7999", ChrPort.AssignIds([1, 2], n => n < 7999).Count == 1);

        // Renames.
        Check("archive paths are renamed to the new ID",
            ChrPort.Rename(@"/chr/c4300_h.texbnd.dcx", 4300, 7000) == "/chr/c7000_h.texbnd.dcx"
            && ChrPort.Rename(@"/action/script/c4300.hks", 4300, 7000) == "/action/script/c7000.hks"
            && ChrPort.Rename(@"N:\GR\data\INTERROOT_win64\chr\C4300\c4300.flver", 4300, 7000) == @"N:\GR\data\INTERROOT_win64\chr\c7000\c7000.flver");
        // Havok files name the character inside: the project data its Characters\c4300.hkx and Behaviors\c4300.hkx, the
        // character its animations. Renamed in place (same length), case kept, longer names and numbers left alone.
        var hkx = System.Text.Encoding.ASCII.GetBytes("Characters\\c4300.hkx\0..\\..\\chr\\C4300\\hkx\\a000_003000.hkx\0c43000\0xc4300\0c4300");
        int renamed = ChrPort.RenameInside(hkx, 4300, 7000);
        Check("Havok names inside a cloned file get the new ID (3 renamed, c43000 and xc4300 kept)",
            renamed == 3 && System.Text.Encoding.ASCII.GetString(hkx) == "Characters\\c7000.hkx\0..\\..\\chr\\C7000\\hkx\\a000_003000.hkx\0c43000\0xc4300\0c7000");
        Check("texture names move to the new ID", ChrModel.TextureName("C1100_body_a", "c1100", "c7000") == "c7000_body_a");
        // Every shipped texture carries its own model's name (texture-names, 2026-11-12: c1100's textures in six ported
        // hollows, c3060_* in c7049 like Elden Ring's own c3060, dummy_n in c7094 and a weapon).
        var shippedNames = new HashSet<string>(["c1105_body_a", "c1100_0203_a", "dummy_n", "SYSTEX_DummyNormal"], StringComparer.OrdinalIgnoreCase);
        var ownNames = ChrModel.OwnedNames(name => ChrModel.TextureName(name, "c1105", "c7007"), "c7007", shippedNames);
        Check("shipped textures carry the character's own ID (own, borrowed, generic, engine dummies DS3 ships; unshipped names kept)",
            ownNames("c1105_body_a") == "c7007_body_a" && ownNames("c1100_0203_a") == "c7007_c1100_0203_a" && ownNames("dummy_n") == "c7007_dummy_n"
            && ownNames("SYSTEX_DummyNormal") == "c7007_SYSTEX_DummyNormal" && ownNames("SYSTEX_DummyBlood") == "SYSTEX_DummyBlood" && ownNames("c1100_other_n") == "c1100_other_n"
            && ChrModel.Owned(ChrModel.Owned("x_a", "BD_M_5000_L"), "BD_M_5000_L") == "BD_M_5000_L_x_a");
        Check("texture-name check: own tags and model keys of ported files",
            TextureNames.OwnTag("/chr/c7007_h.texbnd.dcx") == "c7007" && TextureNames.OwnTag("/parts/bd_f_5003_l.partsbnd.dcx") == "BD_F_5003_L"
            && TextureNames.OwnTag("/parts/bd_m_1290.partsbnd.dcx") is null && TextureNames.OwnTag("/parts/wp_a_9174.partsbnd.dcx") is null
            && TextureNames.ModelKey("/parts/bd_f_5003_l.partsbnd.dcx") == TextureNames.ModelKey("/parts/bd_m_5003.partsbnd.dcx")
            && TextureNames.ModelKey("/chr/c7007_h.texbnd.dcx") != TextureNames.ModelKey("/chr/c7008_h.texbnd.dcx"));
        Check("model names give their character ID", ChrPort.ChrId("c4300") == 4300 && ChrPort.ChrId("m10_00") == -1);

        // Skin indices: DS3's per-mesh palettes become node indices.
        var flver = new FLVER2();
        var mesh = new FLVER2.Mesh { BoneIndices = [5, 9, 12] };
        var vertex = new FLVER.Vertex();
        vertex.BoneIndices[0] = 2;
        vertex.BoneIndices[1] = 0;
        vertex.BoneIndices[2] = 1;
        vertex.BoneIndices[3] = 40; // out of the palette
        mesh.Vertices.Add(vertex);
        flver.Meshes.Add(mesh);
        ChrPort.GlobalBoneIndices(flver);
        var v = flver.Meshes[0].Vertices[0];
        Check("palette skin indices become node indices (2,0,1 -> 12,5,9; out of range -> 0) and the palette is cleared",
            v.BoneIndices[0] == 12 && v.BoneIndices[1] == 5 && v.BoneIndices[2] == 9 && v.BoneIndices[3] == 0 && flver.Meshes[0].BoneIndices.Count == 0);

        // The chr map: what the map port reads back.
        var plan = new ChrPort.Plan(new ChrPort.Ds3Chr(1100, "Lothric Knight", false, [110000, 110010]), knight, 4300, 0.8, ChrPort.Method.Full, 7000);
        var rows = ChrPort.NpcRowIds(plan, [70000001]);
        Check("NpcParam rows are the new ID * 10000 and up, skipping used rows",
            rows.Count == 2 && rows[110000] == 70000000 && rows[110010] == 70000002);
        var map = EnemyPort.ChrMap.Parse(ChrPort.MapLines(plan, rows, 43000000).Prepend("# header"));
        var byNpc = map.Find(new EnemyPort.Ds3Enemy("c1100", 110010, "Lothric Knight", false, false));
        var byModel = map.Find(new EnemyPort.Ds3Enemy("c1100", 999, "Lothric Knight", true, false));
        Check("the chr map round-trips: a DS3 NpcParam row finds its ported row on the new model",
            byNpc is { Model: "c7000", NpcParam: 70000002, ThinkParam: 43000000 });
        Check("the chr map round-trips: an unlisted row of the same model falls back to the model line, boss kept",
            byModel is { Model: "c7000", NpcParam: 70000000, Boss: true } && map.Count == 3);
        // DS3 places an invisible HP dummy on the Demon Prince's model (502000) beside the demons (502001, 502002).
        var demon = plan with { Ds3 = new ChrPort.Ds3Chr(5020, "Demon in Pain", true, [502000, 502001, 502002], [], 502001) };
        var demonChr = ChrPort.MapLines(demon, new Dictionary<int, int> { [502000] = 71080000, [502001] = 71080001, [502002] = 71080002 }, 1)
            .Single(l => l.StartsWith("chr\t")).Split('\t');
        Check("the chr map's model line uses the character's default row (a demon), not the lowest (an HP dummy)", demonChr[3] == "71080001");
        var stats = ChrPort.MapLines(plan with { Method = ChrPort.Method.Stats }, rows, 43000000).First().Split('\t');
        Check("method C (stats) points the map at the template's model", stats[2] == "c4300");

        // The test set: one fully ported character built stage by stage, IDs from the top of the pool.
        var jailer = plan with { Ds3 = new ChrPort.Ds3Chr(ChrPort.TestChrs[0], "Jailer", false, [223000]), Method = ChrPort.Method.Full, NewChr = 7001 };
        var staged = ChrPort.TestPlans([plan with { NewChr = 7000 }, jailer], n => n == 7998);
        Check("test set: five stages before the full port, on free IDs from c7999 down, for the test character only",
            staged.Select(t => t.Stage).SequenceEqual([ChrPort.Stage.Clone, ChrPort.Stage.Model, ChrPort.Stage.Skeleton, ChrPort.Stage.Moves, ChrPort.Stage.Events])
            && staged.Select(t => t.NewChr).SequenceEqual([7999, 7997, 7996, 7995, 7994]) && staged.All(t => t.Ds3.Chr == ChrPort.TestChrs[0]));
        Check("test set: none for a test character left on an Elden Ring body",
            ChrPort.TestPlans([jailer with { Method = ChrPort.Method.Stats }], _ => false).Count == 0);
        var withTests = SpawnList.Lines([], [knight], new HashSet<string>(), new HashSet<string>(),
            [SpawnList.Line("DS3", "c7999", 79990000, 1, false, "TEST 1 Jailer: Elden Ring template files only", true)]);
        Check("spawn list: test lines come first, shown with the DS3 models", withTests.Count == 3 && withTests[1].StartsWith("DS3\tc7999\t79990000\t") && withTests[1].EndsWith("\tds3"));

        // The F1 menu's spawn list (TestMenu/src/spawn.c parses these lines).
        var spawn = SpawnList.Lines(ChrPort.MapLines(plan, rows, 43000000), [knight, knight, hound with { Boss = true }], new HashSet<string>(),
            new HashSet<string> { "c7000" });
        Check("spawn list: header, one DS3 line per ported character on the new model, Elden Ring deduplicated, bosses last",
            spawn.Count == 4 && spawn[0].StartsWith('#') && spawn[1] == "DS3\tc7000\t70000000\t43000000\t0\tLothric Knight\tds3"
            && spawn[2] == "ER\tc4300\t43000000\t43000000\t0\tBanished Knight\ter" && spawn[3] == "ER\tc4410\t44100000\t44100000\t1\tWolf\ter");
        // High Wall's Pus of Man grows out of a hollow: its line names the hollow's rows for the menu to spawn first.
        var pusMap = new[]
        {
            "npc\t110070\tc7006\t70060011\t70069000\tHollow Soldier", "think\t110054\tc7006\t70069054\tHollow Soldier",
            "chr\tc1100\tc7006\t70060000\t70069000\tHollow Soldier",
            "npc\t109000\tc7005\t70050000\t70059000\tPus of Man", "chr\tc1090\tc7005\t70050000\t70059000\tPus of Man",
        };
        var pusSpawn = SpawnList.Lines(pusMap, [], new HashSet<string>(), new HashSet<string> { "c7005", "c7006" });
        Check("spawn list: the Pus of Man names the hollow it bursts out of (DS3 NpcParam 110070, ThinkParam 110054), the hollow names none",
            pusSpawn.Contains("DS3\tc7005\t70050000\t70059000\t0\tPus of Man\tds3\tfrom c7006:70060011:70069054")
            && pusSpawn.Contains("DS3\tc7006\t70060000\t70069000\t0\tHollow Soldier\tds3"));
        var noHollow = SpawnList.Lines(pusMap.Skip(3), [], new HashSet<string>(), new HashSet<string> { "c7005" });
        Check("spawn list: without the hollow's rows the Pus of Man spawns as itself",
            noHollow.Contains("DS3\tc7005\t70050000\t70059000\t0\tPus of Man\tds3"));
        // Elden Ring ships c7000 itself (Fallen Hawks Soldier): a DS3 character left on that body is an Elden Ring
        // body, whatever its number (1.0.242: "Tree Woman" on c7000 was the one enemy listed as having its DS3 model).
        var hawk = new EnemyPort.ErEnemy("c7000", 70001065, 70001000, "Fallen Hawks Soldier", false, "test");
        var onHawk = new ChrPort.Plan(new ChrPort.Ds3Chr(6060, "Tree Woman", false, [606000]), hawk, 7000, 0.1, ChrPort.Method.Stats, 7093);
        var hawkSpawn = SpawnList.Lines(ChrPort.MapLines(onHawk, ChrPort.NpcRowIds(onHawk, []), 70001000), [], new HashSet<string>(), new HashSet<string>());
        Check("spawn list: a DS3 character left on Elden Ring's own c7000 is marked as an Elden Ring body",
            hawkSpawn.Count == 2 && hawkSpawn[1] == "DS3\tc7000\t70930000\t70001000\t0\tTree Woman\ter");

        // Two fights on one model (Iudex and Champion Gundyr): the list's one line per character gets the second
        // fight's leader from the boss table, among the DS3 bosses by name; people and known rows are left alone.
        var listed = new List<string> { SpawnList.Header, SpawnList.Line("DS3", "c7001", 70010000, 70019000, false, "Hollow", true),
            SpawnList.Line("DS3", "c7112", 71120000, 71129000, true, "Corrupted Gundyr", true),
            SpawnList.Line("DS3", "c7135", 71350000, 71359000, true, "Gravetender's Greatwolf", true),
            SpawnList.Line("ER", "c4180", 41800000, 41800000, true, "Margit", false) };
        string[] table = ["# boss model\tNpcParam\tname\tcharacters\tsteps",
            "c7112\t71120000\tCorrupted Gundyr\tc7112:71120000:71129000:0:0:0:0\tstart>b:0:0:1",
            "c7112\t71120001\tChampion Gundyr\tc7112:71120001:71129000:0:0:0:0\tstart>b:0:0:2",
            "c7135\t71350001\tGravetender's Greatwolf\tc7135:71350001:71359001:0:0:0:0\tstart>b:0:0:3",
            "c0000\t523000000\tA Knight\tc0000:523000000:523000000:0:0:0:0:5000\tstart>b:0:0:4",
            "c9999\t99990000\tUnknown Model\tc9999:99990000:99990000:0:0:0:0\tstart>b:0:0:5"];
        var leaders = SpawnList.WithFightLeaders(listed, table, out var addedLeaders);
        Check($"spawn list: fight leaders on a listed model are added among the DS3 bosses ({string.Join(" | ", leaders.Skip(1).Select(l => l.Split('\t')[5]))})",
            addedLeaders.SequenceEqual(["Champion Gundyr", "Gravetender's Greatwolf"])
            && leaders.Skip(1).Select(l => l.Split('\t')[5]).SequenceEqual(["Hollow", "Champion Gundyr", "Corrupted Gundyr", "Gravetender's Greatwolf", "Gravetender's Greatwolf", "Margit"])
            && leaders.Contains("DS3\tc7112\t71120001\t71129000\t1\tChampion Gundyr\tds3") && leaders.Contains("DS3\tc7135\t71350001\t71359001\t1\tGravetender's Greatwolf\tds3")
            && SpawnList.WithFightLeaders(leaders, table, out var leadersAgain).SequenceEqual(leaders) && leadersAgain.Count == 0);

        // Files the game stores uncompressed (behaviour scripts) are read as they are; compressed ones are unpacked.
        var plainScript = "\u001bLuaS plain behaviour script"u8.ToArray();
        var (plainBytes, plainCompression) = GameArchives.SplitCompression(plainScript);
        Check("an uncompressed game file (action\\script\\cXXXX.hks) is read as it is, with no compression to write back",
            plainBytes.SequenceEqual(plainScript) && plainCompression.Type == DCX.Type.None);
        var packed = DcxPack.Compress(plainScript, new DCX.DcxDfltCompressionInfo(DCX.DfltCompressionPreset.DCX_DFLT_10000_44_9));
        var (unpacked, packedCompression) = GameArchives.SplitCompression(packed);
        Check("a compressed game file is unpacked and keeps its compression for writing back",
            unpacked.SequenceEqual(plainScript) && packedCompression.Type == DCX.Type.DCX_DFLT);

        // A build whose DS3 models all failed says so (1.0.234-1.0.242: 93 of 93 failed, the report read 0 FAIL).
        var failNotes = Enumerable.Range(0, 3).Select(i => $"c110{i} Hollow{ChrPort.FilesFailed}FormatException: Unknown DCX format Unknown. at X); using the template's body")
            .Append($"c1200 Dog{ChrPort.FilesFailed}InvalidDataException: no model); using the template's body").ToList();
        var problemText = ChrPort.FailureSummary(4, 1, failNotes);
        Check($"failed models are summed up with the reason most share ({problemText})",
            problemText is not null && problemText.StartsWith("4 of 5 DS3 enemy models", StringComparison.Ordinal)
            && problemText.Contains("(3 with: FormatException: Unknown DCX format Unknown. at X)", StringComparison.Ordinal)
            && ChrPort.FailureSummary(0, 5, []) is null);
        var reportLines = new[] { "DS3 chr\tname\tboss\ttemplate\ttemplate name\tbone match\tnew chr\tmethod\tnotes",
            "c1300\tRat\t0\tc4410\tWolf\t0.50\tc7002\tfull\t", "c1100\tHollow\t0\tc4300\tKnight\t0.50\t\tstats\t" }
            .Concat(failNotes.Select(n => "# " + n)).Append("# some other note").ToList();
        Check("map-validate reads the same failure back from the enemy report, and none from a clean one",
            ChrPort.ReportProblem(reportLines)?.StartsWith("4 of 5 DS3 enemy models", StringComparison.Ordinal) == true
            && ChrPort.ReportProblem(reportLines.Take(3)) is null);

        // TAE keys.
        Check("TAE sections: a000.tae -> 0, a061.tae -> 61, c1100.tae -> 0",
            ChrPort.TaeSection("a000.tae") == 0 && ChrPort.TaeSection(@"N:\x\a061.tae") == 61 && ChrPort.TaeSection("c1100.tae") == 0);
        Check("TAE animation keys: 3000 in a000 -> (0,3000); 61003000 -> (61,3000)",
            ChrPort.AnimKey(3000, 0) == (0, 3000) && ChrPort.AnimKey(61003000, 0) == (61, 3000));

        // TAE merge: the template's engine flags kept and scaled to DS3's length, DS3's events added when they fit.
        static byte[] Jt(int id) { var b = new byte[16]; BitConverter.GetBytes(id).CopyTo(b, 0); return b; }
        var anim = new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkx");
        var jumpTable = new TAE.EventGroup(0);
        anim.EventGroups.Add(jumpTable);
        anim.Events.Add(new TAE.Event(1f, 2f, 0, 0, Jt(28), false) { Group = jumpTable });
        anim.Events.Add(new TAE.Event(0.5f, 0.6f, 1, 0, new byte[48], false)); // template attack: replaced by DS3's
        var ds3Events = new List<TAE.Event>
        {
            new(0.7f, 0.9f, 1, 0, new byte[48], false), // DS3 attack, same size: kept
            new(0.1f, 0.2f, 2, 0, new byte[8], false), // wrong size for Elden Ring: dropped
            new(0.3f, 0.4f, 0, 0, new byte[16], false), // DS3 jump table that does nothing: left out
        };
        var merged = ChrTae.Merge(ds3Events, anim, new Dictionary<int, int> { [0] = 16, [1] = 48, [2] = 12 },
            new Dictionary<int, TAE.EventGroup> { [1] = new TAE.EventGroup(1) }, 3f, 1.5f);
        Check("TAE merge: the template's foot IK flag kept and stretched to DS3's length (1-2s -> 2-4s)",
            merged.Count(e => e.Type == 0) == 1 && merged.First(e => e.Type == 0) is { StartTime: 2f, EndTime: 4f });
        Check("TAE merge: DS3's attack replaces the template's, wrong-size events dropped",
            merged.Count(e => e.Type == 1) == 1 && merged.First(e => e.Type == 1).StartTime == 0.7f && merged.All(e => e.Type != 2));
        Check("TAE merge: every event has a group", merged.All(e => e.Group is not null));
        FootEffectChecks(Check);
        // A template death move's kill/disappear flags never ride on a DS3 move that doesn't die (Gundyr's stand-up
        // 20002 on c3060's death move 20002: JumpTable 12 Kill Character, 46 Disappear Character).
        var deathAnim = new TAE.Animation(20002, new TAE.Animation.AnimMiniHeader.Standard(), "a000_020002.hkx");
        var deathJt = new TAE.EventGroup(0);
        deathAnim.EventGroups.Add(deathJt);
        foreach (var (id, t) in new[] { (12, 0.8f), (46, 4.9f), (28, 0f) })
            deathAnim.Events.Add(new TAE.Event(t, t + 0.1f, 0, 0, Jt(id), false) { Group = deathJt });
        var standUp = ChrTae.Merge([new(3.6f, 4.6f, 231, 0, new byte[16], false)], deathAnim, new Dictionary<int, int> { [0] = 16 },
            new Dictionary<int, TAE.EventGroup>(), 5f, 5f);
        Check("TAE merge: template JumpTables 12/46 (kill, disappear) left off a DS3 move that doesn't die; 28 kept",
            standUp.Where(e => e.Type == 0).Select(ChrTae.JumpTableId).SequenceEqual([28]));
        var dying = ChrTae.Merge([new(0.5f, 0.6f, 0, 0, Jt(12), false)], deathAnim, new Dictionary<int, int> { [0] = 16 },
            new Dictionary<int, TAE.EventGroup>(), 5f, 5f);
        Check("TAE merge: a DS3 death move dies at DS3's time, not the template's",
            dying.Where(e => e.Type == 0).Select(e => (ChrTae.JumpTableId(e), e.StartTime)).OrderBy(i => i).SequenceEqual([(12, 0.5f), (28, 0f)]));
        // A death move the graph trimming gave its own entry (no template events) kills too, but DS3's death move that only
        // stands in for a template attack (the nearest move DS3 has) doesn't.
        var ownDeath = new TAE.Animation(10030, new TAE.Animation.AnimMiniHeader.Standard(), "a000_010030.hkx");
        Dictionary<int, TAE.EventGroup> jtGroups = new() { [0] = new TAE.EventGroup(0) };
        Check("TAE merge: a DS3 death move with an entry of its own kills the character",
            ChrTae.Merge([new(0.8f, 0.9f, 0, 0, Jt(12), false)], ownDeath, new Dictionary<int, int> { [0] = 16 }, jtGroups, 2f, 2f).Count(e => ChrTae.JumpTableId(e) == 12) == 1);
        var lethalDropped = new Dictionary<int, int>();
        var borrowed = new TAE.Animation(3009, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003009.hkx");
        Check("TAE merge: a DS3 death move standing in for another move kills nobody, on a template death move it does",
            ChrTae.Merge([new(0.8f, 0.9f, 0, 0, Jt(12), false), new(0.1f, 0.2f, 0, 0, Jt(7), false)], borrowed, new Dictionary<int, int> { [0] = 16 }, jtGroups, 2f, 2f,
                lethalDropped: lethalDropped, standIn: true).Select(ChrTae.JumpTableId).SequenceEqual([7]) && lethalDropped.GetValueOrDefault(12) == 1
            && ChrTae.Merge([new(0.8f, 0.9f, 0, 0, Jt(12), false)], deathAnim, new Dictionary<int, int> { [0] = 16 }, jtGroups, 2f, 2f, standIn: true).Any(e => ChrTae.JumpTableId(e) == 12));
        Check("TAE merge: DS3's camera flag 124, which would turn the body in Elden Ring, stays out; the turning flag 7 beside it comes along",
            ChrTae.Merge([new(0f, 1f, 0, 0, Jt(124), false), new(0f, 1f, 0, 0, Jt(7), false)], borrowed, new Dictionary<int, int> { [0] = 16 }, jtGroups, 2f, 2f)
                .Select(ChrTae.JumpTableId).SequenceEqual([7]));
        // The bytes Elden Ring added to events both games have (ChrTae.AddErArguments).
        var twist = new byte[48];
        var fade = new byte[16];
        ChrTae.AddErArguments(700, twist);
        ChrTae.AddErArguments(193, fade);
        Check("TAE merge: DS3's twist (700) and fade (193) events get the byte all of Elden Ring's own have", twist[21] == 0xFF && fade[8] == 1);
        // How far a move goes on through a hit (PoisePort): DS3's row by its Elden Ring number, though no template has the event.
        var guarded = ChrTae.Merge([new(0.2f, 0.9f, 795, 0, [1, 0, 0, 0, 0, 0, 0x80, 0x3F], false), new(0.3f, 0.4f, 795, 0, [99, 0, 0, 0, 0, 0, 0x80, 0x3F], false)],
            borrowed, new Dictionary<int, int> { [0] = 16 }, jtGroups, 2f, 2f).Where(e => e.Type == 795).ToList();
        Check("TAE merge: a Lothric Knight's swing keeps the poise it goes on with, under the row's new number; one that names no DS3 row is left out",
            guarded.Count == 1 && guarded[0].StartTime == 0.2f && guarded[0].GetParameterBytes(false)[0] == PoisePort.Number(1, false));
        // A map script's signal (type 231, the Hollow Soldier's burst telling common event 20005415 to swap in the Pus
        // of Man) comes along though the template's TAE has no event of the type, in a group of its own.
        var signalAnim = new TAE.Animation(3010, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003010.hkx");
        var signalBytes = new byte[16];
        BitConverter.GetBytes(100).CopyTo(signalBytes, 0);
        var signalKept = new Dictionary<int, int>();
        var signalMerged = ChrTae.Merge([new TAE.Event(0.8f, 0.9f, 231, 0, signalBytes, false), new TAE.Event(0.1f, 0.2f, 9999, 0, new byte[16], false)],
            signalAnim, new Dictionary<int, int> { [0] = 16 }, new Dictionary<int, TAE.EventGroup>(), 2f, 2f, kept: signalKept);
        Check("TAE merge: DS3's map-script signal event is kept in a group of its type, unknown types still dropped",
            signalMerged.Count == 1 && signalMerged[0] is { Type: 231, Group.GroupType: 231 } sig && BitConverter.ToInt32(sig.GetParameterBytes(false), 0) == 100
            && signalAnim.EventGroups.Contains(sig.Group!) && signalKept.GetValueOrDefault(231) == 1);
        var mask = new byte[32];
        mask[1] = 1;
        var transform = new TAE.Animation(3010, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003010.hkx");
        var drawMask = ChrTae.Merge([new(0.4f, 0.5f, 233, 0, mask, false), new(0.4f, 0.5f, 233, 0, new byte[16], false), new(0.1f, 0.2f, 5, 0, new byte[4], false)],
            transform, new Dictionary<int, int> { [0] = 16 }, new Dictionary<int, TAE.EventGroup>(), 1f, 1f);
        Check("TAE merge: DS3's draw mask change (Iudex Gundyr's Pus of Man and red eyes) comes along though the template never uses it, with a group of its own; other unknown types don't",
            drawMask.Count == 1 && drawMask[0] is { Type: 233, Group.GroupType: 233 } && drawMask[0].GetParameterBytes(false)[1] == 1 && transform.EventGroups.Contains(drawMask[0].Group!));

        // Event layouts (2026-11-19, the Hollow Manservant lost 174 type-5 events): the usual length counts, not the
        // first event of a file, and DS3's odd-length events (the reader's guess off by 8) are written at the usual one.
        var layout = ChrTae.Layout([new(0, 1, 5, 0, new byte[24], false), new(0, 1, 5, 0, new byte[16], false), new(0, 1, 5, 0, new byte[16], false)]);
        Check("TAE layout: a type's usual parameter length is its most common one, not its first", layout[5] == 16);
        var behaviour = new byte[8];
        BitConverter.GetBytes(3002).CopyTo(behaviour, 4);
        var attack24 = new byte[24];
        attack24[8] = 0x6E;
        var padAnim = new TAE.Animation(7000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_007000.hkx");
        var padded = ChrTae.Merge([new(0.1f, 0.2f, 5, 0, behaviour, false), new(0.3f, 0.4f, 1, 0, attack24, false), new(0.5f, 0.6f, 1, 0, Enumerable.Repeat((byte)1, 24).ToArray(), false)],
            padAnim, new Dictionary<int, int> { [1] = 16, [5] = 16 }, new Dictionary<int, TAE.EventGroup> { [1] = new(1), [5] = new(5) }, 1f, 1f,
            ds3Lengths: new Dictionary<int, int> { [1] = 16, [5] = 16 });
        Check("TAE merge: DS3 events 8 bytes off their type's usual length come along at that length (zero padding only)",
            padded.Count == 2 && padded.All(e => e.GetParameterBytes(false).Length == 16)
            && BitConverter.ToInt32(padded.First(e => e.Type == 5).GetParameterBytes(false), 4) == 3002 && padded.First(e => e.Type == 1).GetParameterBytes(false)[8] == 0x6E);
        // A character no template fits is carried by one with a move set (1.0.501: the Ancient Wyvern on Rykard's
        // Corpse, one animation), else the first with any.
        Check("carrying: the first ranked template with a move set is taken over one with a single animation",
            ChrPort.CarryPick([1, 300, 900], c => c) == 1 && ChrPort.CarryPick([0, 1, 5], c => c) == 1 && ChrPort.CarryPick([0, 0], c => c) is null);

        // DS3's additive layers (601 SetAdditiveAnim, ChrTae.AdditiveType): with the last field, Elden Ring's SpEffect to
        // ask for, at -1 (always), and only where the character has the layer's clip.
        var additive = new byte[16];
        BitConverter.GetBytes(1f).CopyTo(additive, 4);
        BitConverter.GetBytes(0.5f).CopyTo(additive, 8);
        var second = (byte[])additive.Clone();
        second[0] = 1;
        var additiveDropped = new Dictionary<int, int>();
        var additiveAnim = new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkx");
        var additiveMerged = ChrTae.Merge([new(0.1f, 0.9f, 601, 0, additive, false), new(0.1f, 0.9f, 601, 0, second, false)], additiveAnim, new Dictionary<int, int>(),
            new Dictionary<int, TAE.EventGroup>(), 1f, 1f, dropped: additiveDropped, layers: new HashSet<int> { 0 });
        Check("TAE merge: DS3's additive layer (601) acts without a SpEffect, a layer with no clip is left alone",
            additiveMerged.Count == 1 && additiveMerged[0] is { Group.GroupType: 601 } && additiveMerged[0].GetParameterBytes(false) is { Length: 16 } swayBytes
            && BitConverter.ToInt32(swayBytes, 0) == 0 && BitConverter.ToSingle(swayBytes, 8) == 0.5f && BitConverter.ToInt32(swayBytes, 12) == -1 && additiveDropped.GetValueOrDefault(601) == 1
            && ChrTae.Merge([new(0.1f, 0.9f, 601, 0, additive, false)], additiveAnim, new Dictionary<int, int> { [601] = 16 }, new Dictionary<int, TAE.EventGroup> { [601] = new(601) }, 1f, 1f).Count == 0);
        // The types both engines read the same come along whatever the template has or the files' padding looks like.
        var reach = new byte[32];
        reach[0] = 1;
        BitConverter.GetBytes(7.5f).CopyTo(reach, 4);
        var knock = new byte[16];
        knock[0] = 40;
        var longHit = new byte[24];
        longHit[0] = 3;
        var alikeDropped = new Dictionary<int, int>();
        var alike = ChrTae.Merge([new(0.1f, 0.9f, 760, 0, reach, false), new(0.2f, 0.9f, 226, 0, knock, false), new(0.3f, 0.9f, 1, 0, longHit, false), new(0.4f, 0.9f, 706, 0, new byte[16], false),
                new(0.5f, 0.9f, 303, 0, new byte[16], false), new(0.5f, 0.9f, 603, 0, new byte[16], false)],
            additiveAnim, new Dictionary<int, int> { [226] = 8, [1] = 16, [303] = 16 }, new Dictionary<int, TAE.EventGroup> { [1] = new(1), [303] = new(303) }, 1f, 1f, dropped: alikeDropped,
            ds3Lengths: new Dictionary<int, int> { [1] = 24, [226] = 16 });
        Check("TAE merge: a lunge that reaches its target (760), a knockback share (226) and a hit (1) come along whatever the template has or the padding looks like",
            alike.Select(e => e.Type).SequenceEqual([760, 226, 1, 706]) && alike.All(e => e.Group is { } g && g.GroupType == e.Type) && alike[0].GetParameterBytes(false).SequenceEqual(reach)
            && alike[1].GetParameterBytes(false)[0] == 40 && alike[2].GetParameterBytes(false) is { Length: 16 } hit && hit[0] == 3 && alike[3].GetParameterBytes(false)[4] == 0xFF);
        Check("TAE merge: what means another thing in Elden Ring (303) or is a debug aid (603) stays out", alikeDropped.Keys.Order().SequenceEqual([303, 603]));
        // The Evangelist's ten flames hit once (2026-12-25): DS3's number on the shots becomes Elden Ring's one-hit window.
        TAE.Event Shot(float time, short number)
        {
            var bytes = new byte[32];
            BitConverter.GetBytes(number).CopyTo(bytes, 16);
            bytes[18] = 0xFF; // as BulletPort.ConvertEvent leaves it
            return new(time, time + 0.1f, 2, 0, bytes, false);
        }
        List<TAE.Event> Volley(params TAE.Event[] ds3) => ChrTae.Merge([.. ds3], additiveAnim, new Dictionary<int, int> { [2] = 32, [1] = 16 },
            new Dictionary<int, TAE.EventGroup> { [2] = new(2), [1] = new(1) }, 3f, 3f);
        var flames = Volley(Shot(1.2f, 1), Shot(1.5f, 1), Shot(1.8f, 1));
        Check("TAE merge: a DS3 volley hits once: its shots join one of Elden Ring's one-hit windows (341) as long as the volley",
            flames.Count(e => e.Type == 2 && e.GetParameterBytes(false)[18] == 0) == 3 && flames.Single(e => e.Type == 341) is { Group.GroupType: 341 } once
            && once.StartTime < 1.2f && once.EndTime > 1.8f && once.EndTime < 1.9f && once.GetParameterBytes(false).Length == 16);
        Check("TAE merge: shots DS3 counts one by one, a single one and a volley fired during a melee hit keep their own lists",
            new[] { Volley(Shot(1.2f, -1), Shot(1.5f, -1)), Volley(Shot(1.2f, 10)), Volley(Shot(1.2f, 5), Shot(1.5f, 5), new(1.3f, 1.4f, 1, 0, new byte[16], false)) }
                .All(v => v.All(e => e.Type != 341 && (e.Type != 2 || e.GetParameterBytes(false)[18] == 0xFF))));
        // A Greatwood's hand (0) and the ground it strikes (50) are one blow in DS3; a kick right after it (-1) stands alone.
        TAE.Event Part(float from, float to, sbyte priority) { var b = new byte[16]; b[12] = (byte)priority; return new(from, to, 1, 0, b, false); }
        var hand = Volley(Part(1.87f, 2.23f, 0), Part(2.23f, 2.3f, 50), Part(2.4f, 2.6f, -1));
        Check("TAE merge: the parts of a DS3 blow hurt once: they get one of Elden Ring's one-hit windows (341) from the first to the last",
            hand.Single(e => e.Type == 341) is { Group.GroupType: 341, StartTime: > 1.8f and < 1.87f, EndTime: > 2.3f and < 2.4f }
            && hand.Where(e => e.Type == 1).Select(ChrTae.Priority).SequenceEqual([0, 50, -1])
            && Volley(Part(1f, 1.2f, 0), Part(1.5f, 1.7f, -1)).All(e => e.Type != 341) && Volley(Part(0f, 0.2f, 1), Part(0.2f, 0.4f, 0)).Single(e => e.Type == 341).StartTime == 0f);
        Check("TAE merge: a volley during a hit that stands alone hits once too, one between the parts of a blow keeps its own lists",
            Volley(Shot(0.57f, 5), Shot(0.83f, 5), Part(0.57f, 1.2f, -1)).Count(e => e.Type == 2 && e.GetParameterBytes(false)[18] == 0) == 2
            && Volley(Part(1f, 1.1f, 0), Shot(1.2f, 5), Shot(1.3f, 5), Part(1.5f, 1.6f, 1)) is var mixed && mixed.Count(e => e.Type == 341) == 1 && mixed.Count(e => e.Type == 2 && e.GetParameterBytes(false)[18] == 0xFF) == 2);
        // A Hollow Soldier's wild swing (3009) leaves it open from 0.27 to 2.2 s: a hit does 40% more in DS3 (engine flag 41).
        static TAE.Event Numbered(float from, float to, int type, int number) => new(from, to, type, 0, [.. BitConverter.GetBytes(number), .. new byte[12]], false);
        var swung = new List<TAE.Event> { Numbered(0f, 3f, 67, 52), Numbered(0f, 1f, 67, 41), Numbered(0f, 1f, 66, 5820) };
        TAE.Event[] wild = [Numbered(0f, 1f, 0, 7), Numbered(0.27f, 2.2f, 0, Openings.Flag)];
        int marked = Openings.Mark(swung, wild, t => new TAE.EventGroup(t));
        Check("openings: where DS3 leaves an enemy open it gets the effect for the same time, in the place of Elden Ring's own for a parry; other effects stay",
            marked == 1 && swung.Count == 3 && swung.Single(Openings.Is) is { StartTime: 0.27f, EndTime: 2.2f, Group.GroupType: 67 } open && open.GetParameterBytes(false).Length == 16
            && swung.Take(2).Select(e => BitConverter.ToInt32(e.GetParameterBytes(false), 0)).SequenceEqual([41, 5820]));
        var calm = new List<TAE.Event> { Numbered(0f, 3f, 67, 52) };
        Check("openings: a move DS3 has no such moment in keeps what it has", Openings.Mark(calm, wild[..1], t => new TAE.EventGroup(t)) == 0 && calm.Count == 1);
        var openDef = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", Fields = [] };
        foreach (var field in ChrPort.DamageRateFields.Append("effectEndurance"))
            openDef.Fields.Add(new PARAMDEF.Field(openDef, PARAMDEF.DefType.f32, field));
        openDef.Fields.Add(new PARAMDEF.Field(openDef, PARAMDEF.DefType.u16, "stateInfo"));
        var openParam = new PARAM { Rows = [] };
        openParam.ApplyParamdef(openDef);
        var parried = new PARAM.Row(52, "parried", openDef);
        foreach (var field in ChrPort.DamageRateFields)
            parried[field]!.Value = 1.2f;
        parried["stateInfo"]!.Value = (ushort)434;
        openParam.Rows.Add(parried);
        Openings.AddRow(openParam);
        Openings.AddRow(openParam); // a second build
        Check("openings: the effect is Elden Ring's own for a parry with DS3's 1.4 for all kinds of damage, and a build puts it in once",
            openParam.Rows.Count == 2 && openParam[Openings.Effect] is { } wide && ChrPort.DamageRateFields.All(f => (float)wide[f]!.Value == 1.4f && (float)parried[f]!.Value == 1.2f)
            && Convert.ToInt32(wide["stateInfo"]!.Value) == 434);
        Check("TAE layouts: every type read alike is none that is read differently, converted or left out",
            !ChrTae.ReadAlike.Keys.Any(t => ChrTae.ReadDifferently.Contains(t) || ChrTae.NeverPorted.Contains(t) || ChrTae.TemplateTypes.Contains(t) || FootEffects.IsFloorEvent(t)));
        // 1.0.5xx: Pontiff's right-hand cape stuck to his left = the template's cloth (c3570_c.hkx, its own skirt and tail
        // bones) kept in the chrbnd under DS3's model.
        Check("cloth: the template's cloth files are recognised and left out by default",
            ChrPort.IsClothFile(@"N:\GR\data\INTERROOT_win64\chr\c7113\c7113_c.hkx") && ChrPort.IsClothFile("c7113_c.clm2")
            && !ChrPort.IsClothFile("c7113.hkx") && !ChrPort.IsClothFile("c7113_cloth.flver") && !ChrPort.IsClothFile("c7113.flver"));

        // Every NpcParam row the maps and spawn list name exists, even when its params step failed (a missing row
        // crashed the game when a ported character loaded: 2026-11-07 test).
        var def = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, "hp"));
        var npc = new PARAM { Rows = [] };
        npc.ApplyParamdef(def);
        var templateRow = new PARAM.Row(41500000, "template", def);
        templateRow["hp"]!.Value = 800;
        npc.Rows.Add(templateRow);
        npc.Rows.Add(new PARAM.Row(70640001, "already there", def));
        int fallback = ChrPort.EnsureNpcRows(npc, [(41500000, 70640000), (41500000, 70640001), (99, 70640002)]);
        Check("missing NpcParam rows are added as template copies (one added, existing and template-less ones left)",
            fallback == 1 && npc[70640000] is { } copy && Convert.ToInt32(copy["hp"]!.Value) == 800 && npc[70640002] is null
            && npc.Rows.Select(r => r.ID).SequenceEqual(npc.Rows.Select(r => r.ID).Order()));
        // Wave survival's Melina has a body of her own (c2180) and stands in no map the people come from: the vendor table
        // takes her from NpcParam, the friendly-team row with a think row of the same number (in game 2026-12-22 the
        // table had no Melina, so only the Fire Keeper came).
        var vdef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        vdef.Fields.Add(new PARAMDEF.Field(vdef, PARAMDEF.DefType.u8, "teamType"));
        var vnpc = new PARAM { Rows = [] };
        vnpc.ApplyParamdef(vdef);
        var vthink = new PARAM { Rows = [] };
        vthink.ApplyParamdef(vdef);
        void VRow(int id, string name, byte team, bool think)
        {
            var row = new PARAM.Row(id, name, vdef);
            row["teamType"]!.Value = team;
            vnpc.Rows.Add(row);
            if (think)
                vthink.Rows.Add(new PARAM.Row(id, name, vdef));
        }
        VRow(523010000, "Varre", 26, true);
        VRow(523020000, "Merchant", 26, true);
        VRow(21800000, "Melina", 26, true);
        VRow(21801000, "Melina", 2, true);    // her spirit-ash ally: not the people's team
        VRow(21700000, "Melina", 26, false);  // no think row
        var vendorLines = WaveVendors.Lines(new Maps.EnemyPort.People([], []), vnpc, vthink);
        Check($"wave vendors: Melina from NpcParam with her own body ({string.Join(" | ", vendorLines.Skip(1))})",
            vendorLines.Count == 2 && vendorLines[1] == "Melina\tc2180\t21800000\t21800000\t0"
            && WaveVendors.Lines(new Maps.EnemyPort.People([], [])).Count == 1);

        string described;
        try { _ = new List<int>()[3]; described = ""; }
        catch (Exception ex) { described = ChrPort.Describe(ex); }
        Check($"failures name the exception and where it came from ({described})",
            described.StartsWith("ArgumentOutOfRangeException", StringComparison.Ordinal) && described.Contains(" at ", StringComparison.Ordinal));

        // A binder write that fails partway names its own error, not the reservations it left (1.0.340 c6330 / c6331).
        MaskedErrors.Install();
        string writeError;
        try
        {
            var broken = new BND4();
            broken.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, "a.flver", null!));
            broken.Write();
            writeError = "";
        }
        catch (Exception ex) { writeError = ChrPort.Describe(ex); }
        Check($"a binder write that fails partway is described by what stopped it ({writeError[..Math.Min(writeError.Length, 160)]})",
            writeError.StartsWith("NullReferenceException", StringComparison.Ordinal) && writeError.Contains("(then: InvalidOperationException: Not all reservations filled", StringComparison.Ordinal));

        // A model with nothing to draw is neither a template nor ported (the 6 "files failed" of 2026-11-07).
        Check("an empty model has no body", !ChrPort.HasBody(new FLVER2()));

        // One that has attacks of its own is ported all the same, with DS3's bones and dummy points (UnseenHelpers).
        Check("an unseen character with attacks of its own is a helper, one with other moves only isn't",
            UnseenHelpers.HasAttacks([@"N:\FDP\chr\c5021\hkx\a000_003010.hkx"]) && !UnseenHelpers.HasAttacks([@"N:\FDP\chr\c0100\hkx\a000_000000.hkx", "skeleton.hkx"]));
        var undrawn = new FLVER2();
        undrawn.Header.Version = 0x20014;
        undrawn.Nodes.Add(new FLVER.Node { Name = "Master" });
        undrawn.Nodes.Add(new FLVER.Node { Name = "Orb", ParentIndex = 0 });
        undrawn.Dummies.Add(new FLVER.Dummy { ReferenceID = 100, ParentBoneIndex = 1, AttachBoneIndex = 1 });
        undrawn.Materials.Add(new FLVER2.Material());
        var erHeader = new FLVER2();
        erHeader.Header.Version = 0x2001A;
        UnseenHelpers.Convert(undrawn, erHeader);
        var undrawnBack = FLVER2.Read(undrawn.Write());
        Check("its model reads back as Elden Ring's with bones and dummy points and nothing to draw",
            undrawnBack is { Header.Version: 0x2001A, Meshes.Count: 0, Materials.Count: 0, GXLists.Count: 0, Nodes.Count: 2, Dummies.Count: 1 }
            && undrawnBack.Dummies[0].ReferenceID == 100 && undrawnBack.Skeletons.AllSkeletons.Count == 2 && !ChrPort.HasBody(undrawnBack));

        // Variants: Elden Ring's c3061 keeps its animations in c3060 (2026-11-07: 21 ports on c3061 had 0 DS3 animations).
        var anims = new Dictionary<int, int> { [3060] = 190, [4150] = 117 };
        Check("a template without animations is built from its base (c3061 -> c3060), one with its own stays (c4150)",
            ChrPort.FileChr(3061, c => anims.GetValueOrDefault(c)) == 3060 && ChrPort.FileChr(4150, c => anims.GetValueOrDefault(c)) == 4150
            && ChrPort.FileChr(5021, c => anims.GetValueOrDefault(c)) == -1);

        // The model: Elden Ring's node flags, culling boxes and a plain character material per set of DS3 textures.
        Check("DS3 cut-out materials are told by the words after the shader's name",
            ChrModel.IsAlphaTested(@"N:\FDP\data\Material\mtd\character\C[ARSN]_e_Decal.mtd") && ChrModel.IsAlphaTested("C[ARSN]_Edge.mtd")
            && !ChrModel.IsAlphaTested("C[ARSN]_em_Glow.mtd") && !ChrModel.IsAlphaTested("C[ARSN]_Decal.mtd") && !ChrModel.IsAlphaTested("C[ARSN].mtd"));
        Check("a character's own textures are told from shared detail maps",
            ChrMaterial.IsOwnTexture(@"N:\GR\data\Model\chr\c3060\tex\c3060_Skeleton_a.tif") && !ChrMaterial.IsOwnTexture(@"N:\GR\data\Model\parts\tex\AAT100_Bone_01_a.tif"));

        FLVER.Vertex Skinned(int bone, float x)
        {
            var sv = new FLVER.Vertex();
            sv.Positions.Add(new System.Numerics.Vector3(x, 1, 2));
            sv.BoneIndices[0] = bone;
            sv.BoneWeights[0] = 1;
            return sv;
        }
        FLVER2 Model(string mtd)
        {
            var model = new FLVER2();
            // 0 Master, 1 Pelvis (skinned, dummy), 2 Spine (skinned), 3 unused, 4 Dummy holder under 3... no: under 0, 5 mesh node.
            foreach (var (name, parent) in new[] { ("Master", -1), ("Pelvis", 0), ("Spine", 1), ("Unused", 0), ("Holder", 0), ("body", -1) })
                model.Nodes.Add(new FLVER.Node { Name = name, ParentIndex = (short)parent });
            model.Dummies.Add(new FLVER.Dummy { ReferenceID = 220, ParentBoneIndex = 4, AttachBoneIndex = 1 });
            model.GXLists.Add(new FLVER2.GXList());
            foreach (var matName in new[] { "body", "cloak" })
                model.Materials.Add(new FLVER2.Material { Name = matName, MTD = mtd, Textures =
                [
                    new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\chr\c1310\tex\c1310_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                    new FLVER2.Texture("g_SpecularTexture", @"N:\FDP\chr\c1310\tex\c1310_r.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                    new FLVER2.Texture("g_BumpmapTexture", @"N:\FDP\chr\c1310\tex\c1310_n.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                ] });
            for (int mi = 0; mi < 2; mi++)
            {
                var body = new FLVER2.Mesh { MaterialIndex = mi, NodeIndex = 5, UseBoneWeights = true, BoneIndices = [1, 2] };
                body.Vertices.AddRange([Skinned(0, -1), Skinned(1, 3), Skinned(1, 1)]);
                body.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
                model.Meshes.Add(body);
            }
            return model;
        }
        var erTemplate = Model(@"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml");
        erTemplate.Header.Version = 0x2001A;
        var ds3Model = Model(@"N:\FDP\data\Material\mtd\character\C[ARSN]_e_Decal.mtd");
        foreach (var coloured in ds3Model.Meshes.SelectMany(m => m.Vertices))
            coloured.Colors.Add(new FLVER.VertexColor(0.5f, 1f, 0f, 1f));
        var plainMaterials = ChrModel.Convert(ds3Model, erTemplate, 1310, 7031, plainMaterials: true, erNodes: true);
        Check("node flags as Elden Ring has them: carrier 8, skinned + dummy 10, skinned 8, unused 1, dummy holder 2, mesh node 4 ("
              + string.Join(",", ds3Model.Nodes.Select(n => (int)n.Flags)) + ")",
            ds3Model.Nodes.Select(n => (int)n.Flags).SequenceEqual([8, 10, 8, 1, 2, 4]));
        var box = ds3Model.Meshes[0].BoundingBox;
        Check("mesh boxes are half size, no rotation, centre",
            box.Min == new System.Numerics.Vector3(2, 0, 0) && box.Max == System.Numerics.Vector3.Zero && box.Unk == new System.Numerics.Vector3(1, 1, 2));
        Check("meshes with the same DS3 textures share one plain character material",
            plainMaterials.Count == 1 && plainMaterials[0] is { Plain: true, AlphaTest: true, NewMatbin: "C[c7031]_ds3_0", Albedo: "c7031_a", Normal: "c7031_n", Metallic: "c7031_m" }
            && ds3Model.Materials.All(m => m.MTD == @"N:\GR\data\Material\mtd\Chr\matxml\C[c7031]_ds3_0.matxml"
                && m.Textures.Select(t => t.ParamName).SequenceEqual([ChrModel.PlainAlbedo, ChrModel.PlainMetallic, ChrModel.PlainNormal])));

        Check("every vertex carries Elden Ring's vertex colour 1 0 0 1 (DS3: 1 0 1 1, layer weights in alpha, or none)",
            ds3Model.Meshes.SelectMany(m => m.Vertices).All(vx => vx.Colors.Count > 0 && vx.Colors.All(c => c.A == 1f && c.R == 1f && c.G == 0f && c.B == 0f)));
        var layered = Model(@"N:\FDP\data\Material\mtd\character\C[ARSN]_m.mtd");
        foreach (var m in layered.Materials)
            m.Textures.AddRange(
            [
                new FLVER2.Texture("g_DiffuseTexture2", @"N:\FDP\chr\c1310\tex\c1310_main part_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                new FLVER2.Texture("g_SpecularTexture2", @"N:\FDP\chr\c1310\tex\c1310_main part_r.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                new FLVER2.Texture("g_BumpmapTexture2", @"N:\FDP\chr\c1310\tex\c1310_main part_n.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            ]);
        var layeredMaterials = ChrModel.Convert(layered, erTemplate, 1310, 7031, plainMaterials: true, erNodes: true,
            textureArea: name => name.Contains("main part") ? 2048 * 2048 : 512 * 512);
        Check("a two-layer material shows the layer with the larger colour texture",
            layeredMaterials.Count == 1 && layeredMaterials[0] is { Albedo: "c7031_main part_a", Normal: "c7031_main part_n", Metallic: "c7031_main part_m" } && ChrModel.SecondLayers == 2);
        var firstLayer = ChrModel.Convert(Model(@"N:\FDP\data\Material\mtd\character\C[ARSN]_m.mtd"), erTemplate, 1310, 7031, plainMaterials: true, erNodes: true, textureArea: _ => 4);
        // DS3 fur (Ariandel's wolf, C[Fur]): the strand atlas on the first UV set, cut out, though the body texture is larger.
        var furModel = Model(@"N:\FDP\data\Material\mtd\character\C[Fur].mtd");
        foreach (var m in furModel.Materials)
            m.Textures =
            [
                new FLVER2.Texture("Fur_FDP_snp_Texture2D_2_AlbedoMap_1", @"N:\FDP\chr\c6040\tex\c6040_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                new FLVER2.Texture("Fur_FDP_snp_Texture2D_1_AlbedoMap_0", @"N:\FDP\chr\c6040\tex\c6040_Hair_01_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                new FLVER2.Texture("Fur_FDP_snp_Texture2D_3_NormalMap_0", @"N:\FDP\chr\c6040\tex\c6040_Hair_01_n.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            ];
        var furMaterials = ChrModel.Convert(furModel, erTemplate, 6040, 7128, plainMaterials: true, erNodes: true,
            textureArea: name => name.EndsWith("Hair_01_a") ? 1024 * 1024 : 2048 * 2048);
        Check("DS3 fur draws its strand layer, cut out, not the larger body texture over the strand UVs",
            furMaterials.Count == 1 && furMaterials[0] is { AlphaTest: true, Albedo: "c7128_Hair_01_a", Normal: "c7128_Hair_01_n" } && ChrModel.SecondLayers == 0
            && ChrModel.IsFur("C[Fur].mtd") && !ChrModel.IsFur("C[ARSN].mtd"));
        // 1.0.567: the Dancer's veil (c5270[Veil].mtd, DS3 g_BlendMode 2) drew as a solid white sheet: every plain
        // material was written solid. DS3's MTD now decides (ChrBlend), and a blended one goes on the see-through template.
        var veilModel = Model(@"N:\FDP\data\Material\mtd\character\c5270[Veil].mtd");
        // Elden Ring's two materials of that shader: c2100's blood stains, a decal, and c2180's brows.
        MATBIN AlphaBin(string name, bool decal)
        {
            var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\mtd\Chr\Shader\C[AMSN]_Alpha.spx", SourcePath = $@"N:\GR\data\Material\mtd\Chr\matxml\{name}.matxml" };
            bin.Params.Add(new MATBIN.Param { Name = "g_BlendMode", Type = MATBIN.ParamType.Int, Value = 2 });
            bin.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 40, 0 } });
            bin.Params.Add(new MATBIN.Param { Name = "g_GX_bMeshDecal", Type = MATBIN.ParamType.Bool, Value = decal });
            bin.Params.Add(new MATBIN.Param { Name = "g_GX_bDisableDepthWrite", Type = MATBIN.ParamType.Bool, Value = false });
            foreach (var slot in new[] { "2_AlbedoMap_0", "0_MetallicMap_0", "7_NormalMap_4" })
                bin.Samplers.Add(new MATBIN.Sampler { Type = "C_AMSN__Alpha_snp_Texture2D_" + slot, Path = "" });
            return bin;
        }
        var blendBin = AlphaBin("C[c2180]_Eyebrow_Transparence", false);
        var seeThrough = ChrBlend.TemplateOf([("C[c2100]_BD_MeshDecal", AlphaBin("C[c2100]_BD_MeshDecal", true)), ("C[c2180]_Eyebrow_Transparence", blendBin)])!;
        Check("the see-through template is a material that is drawn in front of what is behind it, not c2100's blood stain (a mesh decal: the only one before 2026-12-24), with the GX list of a plain material",
            seeThrough is { Matbin: "C[c2180]_Eyebrow_Transparence", Samplers.Count: 3 } && ChrBlend.Score(blendBin) == 3 && ChrBlend.TemplateOf([("C[c2100]_BD_MeshDecal", AlphaBin("C[c2100]_BD_MeshDecal", true))]) is null
            && seeThrough.GX.Single() is { ID: "GX00", Unk04: 102, Data.Length: 40 } gx00 && Enumerable.Range(0, 10).Select(k => BitConverter.ToInt32(gx00.Data, k * 4)).SequenceEqual([0, 0, 0, -1, 0, 0, 0, 0, 0, 0])
            && ModelPort.MatbinName(seeThrough.Material.MTD) == "C[c2180]_Eyebrow_Transparence");
        var mtds = new Dictionary<string, ChrBlend.Ds3Draw>
        {
            [ChrBlend.Key("c5270[Veil].mtd")] = new(2, 0, NoDepth: true), [ChrBlend.Key(@"x\c2170[Veil] .mtd")] = new(3, 0),
            [ChrBlend.Key("C[ARSN]_Add.mtd")] = new(4, 0), [ChrBlend.Key("C[ARSN]_e_Decal.mtd")] = new(0, 128), [ChrBlend.Key("Plain.mtd")] = new(0, 0),
        };
        var veilMade = ChrModel.Convert(veilModel, erTemplate, 5270, 7130, plainMaterials: true, erNodes: true, ds3Mtds: mtds, seeThrough: seeThrough);
        Check("a DS3 blended material (Dancer's veil) is a see-through copy: alpha blend, alpha cut 1, its own GX list and the template's samplers",
            veilMade.Count == 1 && veilMade[0] is { TemplateMatbin: "C[c2180]_Eyebrow_Transparence", BlendMode: 2, NoDepth: true, AlphaRef: 1, AlphaTest: false, Plain: true }
            && ChrModel.SeeThrough == 2 && veilModel.Materials.All(m => m.GXIndex == 1 && m.Textures[0].ParamName == seeThrough.Samplers[0])
            && veilModel.GXLists.Count == 2);
        var veilSolid = ChrModel.Convert(Model(@"N:\FDP\data\Material\mtd\character\c5270[Veil].mtd"), erTemplate, 5270, 7130, plainMaterials: true, erNodes: true, ds3Mtds: mtds);
        Check("without a see-through template it stays solid, and says so",
            veilSolid[0] is { BlendMode: 0, TemplateMatbin: ChrMaterial.PlainSource } && ChrModel.SeeThroughSolid == 2 && ChrModel.SeeThrough == 0);
        // 1.0.792: the Fire Keeper's and Father Ariandel's hair drew as ribbons: a hair MTD with g_BlendMode 0 and no
        // g_AlphaRef (DS3's hair shader cuts its cards out itself) was written solid. Hair now cuts out by alpha.
        var hairMade = ChrModel.Convert(Model(@"N:\FDP\data\Material\mtd\character\C[ARSN]_Hair.mtd"), erTemplate, 1310, 7031, plainMaterials: true, erNodes: true, ds3Mtds: mtds);
        int hairCount = ChrModel.HairCutOut;
        var hairByTexture = Model(@"N:\FDP\data\Material\mtd\character\C[ARSN].mtd");
        foreach (var m in hairByTexture.Materials)
            m.Textures[0] = new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\parts\HR_F_1000_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0);
        var hairTextureMade = ChrModel.Convert(hairByTexture, erTemplate, 1310, 7031, plainMaterials: true, erNodes: true);
        int hairTextureCount = ChrModel.HairCutOut;
        var plainMade = ChrModel.Convert(Model(@"N:\FDP\data\Material\mtd\character\C[ARSN].mtd"), erTemplate, 1310, 7031, plainMaterials: true, erNodes: true, ds3Mtds: mtds);
        var hairMtd = new SoulsFormats.MTD { ShaderPath = @"N:\FDP\data\Material\mtd\Special\C[Hair]_FDP.spx" };
        Check($"DS3 hair (MTD/shader/texture says hair, no g_AlphaRef) is cut out by alpha; a plain material stays solid ({hairCount} hair cut)",
            hairMade.Single() is { AlphaTest: true, BlendMode: 0 } && hairCount == 2 && hairTextureMade.Single().AlphaTest && hairTextureCount == 2
            && plainMade.Single() is { AlphaTest: false } && ChrModel.HairCutOut == 0
            && ChrBlend.Read(hairMtd, "x.mtd") is { AlphaTested: true, Blended: false } && !ChrBlend.Read(new SoulsFormats.MTD { ShaderPath = "C[ARSN].spx" }, "C[ARSN].mtd").AlphaTested
            && ChrBlend.CutsOut("P[ARSN]_e.mtd") && !ChrBlend.CutsOut("C[ARSN]_Cloth.mtd") && !ChrModel.IsHairTexture("c1310_a"));
        // DS3's own alpha cut on the cut-out copies: 128 on C[ARSN]_e_Decal (all were cut at 50 up to 1.0.1110), 255 with
        // a dither of 255 on C[ARSN]_di, 50 on hair, whose MTD names none.
        var ditherMtd = new SoulsFormats.MTD { ShaderPath = "C[ARSN].spx" };
        ditherMtd.Params.Add(new SoulsFormats.MTD.Param { Name = "g_AlphaRef", Type = SoulsFormats.MTD.ParamType.Int2, Value = new[] { 255, 255 } });
        var ditherDraw = ChrBlend.Read(ditherMtd, "C[ARSN]_di.mtd");
        string Cut(string mtd)
        {
            var mb = new MATBIN { ShaderPath = @"N:\x\C[AMSN].spx", SourcePath = @"N:\x\C[c3250]_Horse_Body.matxml", Params = [new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 1, 1 } }] };
            ChrModel.Convert(Model($@"N:\FDP\data\Material\mtd\character\{mtd}.mtd"), erTemplate, 1310, 7031, plainMaterials: true, erNodes: true,
                ds3Mtds: new Dictionary<string, ChrBlend.Ds3Draw>(mtds) { [ChrBlend.Key("C[ARSN]_di.mtd")] = ditherDraw }).Single().Apply(mb);
            return string.Join(",", (int[])mb.Params[0].Value);
        }
        var cuts = new[] { "C[ARSN]_e_Decal", "C[ARSN]_di", "C[ARSN]_Hair", "C[ARSN]" }.Select(Cut).ToList();
        Check($"a cut-out material is cut at DS3's own alpha: {string.Join(" / ", cuts)}", cuts.SequenceEqual(["128,0", "255,255", "50,0", "0,0"]));
        // DS3 keeps some meshes' vertices in two buffers (c1430's cape, chestpiece and tunic); Elden Ring's ray tracing
        // flickered over the whole scene with one such model on the map. Each mesh ends with one buffer.
        var split = Model(@"N:\FDP\data\Material\mtd\character\C[ARSN]_e_Decal.mtd");
        split.BufferLayouts.Add([new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights)]);
        split.BufferLayouts.Add([new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV)]);
        split.BufferLayouts.Add([new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV)]);
        foreach (var sv in split.Meshes.SelectMany(m => m.Vertices))
        {
            sv.Normals.Add(System.Numerics.Vector3.UnitY);
            sv.NormalWs.Add(127);
            sv.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 1f));
            sv.UVs.Add(new System.Numerics.Vector3(0.25f, 0.5f, 0));
        }
        split.Meshes[0].VertexBuffers = [new FLVER2.VertexBuffer(0), new FLVER2.VertexBuffer(1)];
        split.Meshes[1].VertexBuffers = [new FLVER2.VertexBuffer(2)];
        ChrModel.Convert(split, erTemplate, 1310, 7031, plainMaterials: true, erNodes: true);
        var splitBack = FLVER2.Read(split.Write());
        var joinedLayout = splitBack.BufferLayouts[splitBack.Meshes[0].VertexBuffers[0].LayoutIndex];
        Check("a mesh DS3 keeps in two vertex buffers ends with one, holding both buffers' members in order; a one-buffer mesh is left alone; the vertices survive a write and read ("
              + $"{ChrModel.BuffersJoined} joined, buffers {string.Join(",", splitBack.Meshes.Select(m => m.VertexBuffers.Count))}, layout {string.Join(" ", joinedLayout.Select(m => m.Semantic))})",
            ChrModel.BuffersJoined == 1 && splitBack.Meshes.All(m => m.VertexBuffers.Count == 1)
            && splitBack.Meshes[1].VertexBuffers[0].LayoutIndex == 2
            && joinedLayout.Select(m => m.Semantic).SequenceEqual([FLVER.LayoutSemantic.Position, FLVER.LayoutSemantic.Normal, FLVER.LayoutSemantic.BoneIndices,
                FLVER.LayoutSemantic.BoneWeights, FLVER.LayoutSemantic.VertexColor, FLVER.LayoutSemantic.UV])
            && joinedLayout.All(m => m.Stream == 0)
            && splitBack.Meshes[0].Vertices.Count == 3
            && splitBack.Meshes[0].Vertices.Select(vx => vx.Position.X).SequenceEqual([-1f, 3f, 1f])
            && splitBack.Meshes[0].Vertices.All(vx => vx.Colors.Count == 1 && vx.UVs.Count == 1 && MathF.Abs(vx.UVs[0].X - 0.25f) < 0.01f && vx.BoneWeights[0] > 0.99f)
            && splitBack.Meshes[0].Vertices.Select(vx => vx.BoneIndices[0]).SequenceEqual([1, 2, 2]));
        Check("DS3 blend modes: modulate becomes alpha, additive stays additive, an alpha cut with blend 0 cuts out, MTD keys ignore spaces and folders",
            mtds[ChrBlend.Key("c2170[Veil].mtd")] is { Blended: true, ErBlendMode: 2 } && mtds[ChrBlend.Key("C[ARSN]_Add.mtd")] is { ErBlendMode: 4 }
            && mtds[ChrBlend.Key("C[ARSN]_e_Decal.mtd")] is { Blended: false, AlphaTested: true } && mtds[ChrBlend.Key("plain.MTD")] is { Blended: false, AlphaTested: false });
        new ChrMaterial(seeThrough.Matbin, "C[c7130]_ds3_0", "c7130_veil_a", "c7130_veil_n", null) { Plain = true, BlendMode = 4, NoDepth = true, AlphaRef = 1, TextureFolder = @"N:\t\" }.Apply(blendBin);
        Check("the copy takes DS3's blend mode, its alpha cut and its word on the depth, and names DS3's textures",
            blendBin.Params.First(p => p.Name == "g_BlendMode").Value is 4 && blendBin.Params.First(p => p.Name == "g_GX_bDisableDepthWrite").Value is true && blendBin.Params.First(p => p.Name == "g_AlphaRef").Value is int[] { Length: 2 } r && r[0] == 1
            && blendBin.Samplers[0].Path == @"N:\t\c7130_veil_a.tif" && blendBin.Samplers[2].Path == @"N:\t\c7130_veil_n.tif");
        Check("a one-layer material keeps its textures", firstLayer.Count == 1 && firstLayer[0].Albedo == "c7031_a" && ChrModel.SecondLayers == 0);

        Check("display mask prefixes stay on material names", ChrModel.MaskPrefix("#01# spear") == "#01#" && ChrModel.MaskPrefix("c1280_body_mat") == ""
            && ChrModel.MaskPrefix("#00#  body") == "#00#");
        var ds3Masks = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        var erMasks = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        for (int k = 0; k < 3; k++)
        {
            ds3Masks.Fields.Add(new PARAMDEF.Field(ds3Masks, PARAMDEF.DefType.u8, $"ModelDispMask{k}"));
            erMasks.Fields.Add(new PARAMDEF.Field(erMasks, PARAMDEF.DefType.u8, $"modelDispMask{k}"));
        }
        var ds3MaskRow = new PARAM.Row(1, "ds3", ds3Masks);
        ds3MaskRow["ModelDispMask2"]!.Value = (byte)1;
        var erMaskRow = new PARAM.Row(2, "er", erMasks);
        erMaskRow["modelDispMask0"]!.Value = (byte)1;
        Check("DS3's display masks replace the template's (0,0,1)",
            ChrPort.CopyDisplayMasks(ds3MaskRow, erMaskRow) == 3
            && Enumerable.Range(0, 3).Select(k => System.Convert.ToInt32(erMaskRow[$"modelDispMask{k}"]!.Value)).SequenceEqual([0, 0, 1]));

        // DS3's two body capsules on the template's row: the Dragonslayer Armour lets you stand closer than its outline.
        var ds3Size = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        var erSize = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var (from, to) in ChrPort.BodySizes)
        {
            ds3Size.Fields.Add(new PARAMDEF.Field(ds3Size, PARAMDEF.DefType.f32, from));
            erSize.Fields.Add(new PARAMDEF.Field(erSize, PARAMDEF.DefType.f32, to));
        }
        float[] SizesAfter(params float[] ds3Sizes)
        {
            var from = new PARAM.Row(1, "ds3 row", ds3Size);
            var to = new PARAM.Row(2, "template's row", erSize);
            for (int k = 0; k < ds3Sizes.Length; k++)
                (from.Cells[k].Value, to.Cells[k].Value) = (ds3Sizes[k], new[] { 1.2f, 0.6f, 0.9f, 0.4f }[k]);
            ChrPort.CopyBodySize(from, to);
            return [.. to.Cells.Select(c => (float)c.Value)];
        }
        Check("DS3's two capsule sizes replace the template's, each its own (the Dragonslayer Armour's narrow one for bumping into you); 0 is somebody you walk through (Pontiff's ghost)",
            SizesAfter(3.1f, 1.5f, 3.1f, 0.5f).SequenceEqual([3.1f, 1.5f, 3.1f, 0.5f]) && SizesAfter(0f, 0f, 0f, 0f).SequenceEqual([ChrPort.SmallestBody.Height, ChrPort.SmallestBody.Radius, 0f, 0f]));
        ds3Size.Fields.Add(new PARAMDEF.Field(ds3Size, PARAMDEF.DefType.u8, "UseRagdoll"));
        erSize.Fields.Add(new PARAMDEF.Field(erSize, PARAMDEF.DefType.u8, "chrHitGroupAndNavimesh"));
        int GroupAfter(byte limbs, byte template)
        {
            var from = new PARAM.Row(1, "ds3 row", ds3Size);
            var to = new PARAM.Row(2, "template's row", erSize);
            from["UseRagdoll"]!.Value = limbs;
            to["chrHitGroupAndNavimesh"]!.Value = template;
            ChrPort.CopyBodySize(from, to);
            return ParamDefaults.Int(to, "chrHitGroupAndNavimesh");
        }
        Check("a character is bumped into limb by limb where DS3 says so (Vordt), as one capsule elsewhere (the Dancer), whatever its template does",
            GroupAfter(1, 0) == ChrPort.LimbGroup && GroupAfter(0, 5) == 0 && GroupAfter(0, 3) == 0);
        ds3Size.Fields.Add(new PARAMDEF.Field(ds3Size, PARAMDEF.DefType.u8, "HitStopType"));
        erSize.Fields.Add(new PARAMDEF.Field(erSize, PARAMDEF.DefType.u8, "hitStopType"));
        int HitStopAfter(byte ds3Kind)
        {
            var from = new PARAM.Row(1, "ds3 row", ds3Size);
            var to = new PARAM.Row(2, "ported row", erSize);
            from["HitStopType"]!.Value = to["hitStopType"]!.Value = ds3Kind;
            ChrPort.CopyHitStop(from, to);
            return ParamDefaults.Int(to, "hitStopType");
        }
        Check("a blow sticks on characters DS3 stops it on only at their weak point (the Greatwood), a number Elden Ring takes for never; the others keep theirs",
            HitStopAfter(3) == 2 && HitStopAfter(0) == 0 && HitStopAfter(1) == 1 && HitStopAfter(2) == 2);

        // DS3's values in every shared NpcParam field; the template's where another step owns the field or the games
        // number it differently; Elden Ring-only fields that describe the template back to their default.
        var ds3All = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        var erAll = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var (t, f) in new[] { (PARAMDEF.DefType.s16, "subMaterial"), (PARAMDEF.DefType.s16, "materialSfx_Weak"), (PARAMDEF.DefType.s16, "guardAngle"),
                     (PARAMDEF.DefType.s32, "weight"), (PARAMDEF.DefType.s16, "defPhys"), (PARAMDEF.DefType.s16, "SuperArmorDurability"),
                     (PARAMDEF.DefType.u8, "teamType"), (PARAMDEF.DefType.s32, "spEffectId0"), (PARAMDEF.DefType.s16, "DeactivateDistance"),
                     (PARAMDEF.DefType.s32, "basicToughnessValue"), (PARAMDEF.DefType.s16, "normalChangeModelId"), (PARAMDEF.DefType.s32, "Hp"),
                     (PARAMDEF.DefType.f32, "itemSearchRadius"), (PARAMDEF.DefType.u8, "parryDefense") })
            ds3All.Fields.Add(new PARAMDEF.Field(ds3All, t, f));
        foreach (var (t, f, d) in new (PARAMDEF.DefType, string, object?)[] { (PARAMDEF.DefType.u16, "materialSe1", null), (PARAMDEF.DefType.u16, "materialSfx_Weak2", null),
                     (PARAMDEF.DefType.s16, "guardAngle", null), (PARAMDEF.DefType.u32, "weight", null), (PARAMDEF.DefType.u16, "def_phys", null),
                     (PARAMDEF.DefType.f32, "superArmorDurability", null), (PARAMDEF.DefType.u8, "teamType", null), (PARAMDEF.DefType.s32, "spEffectID0", -1),
                     (PARAMDEF.DefType.s16, "deactivateDist", -1), (PARAMDEF.DefType.u32, "toughness", null), (PARAMDEF.DefType.s16, "normalChangeModelId", -1),
                     (PARAMDEF.DefType.u32, "hp", null), (PARAMDEF.DefType.u8, "itemSearchRadius", null), (PARAMDEF.DefType.u8, "parryDefence", null),
                     (PARAMDEF.DefType.u32, "chrActivateConditionParamId", null), (PARAMDEF.DefType.s32, "loadAssetId", -1),
                     (PARAMDEF.DefType.u8, "isWeakC", null), (PARAMDEF.DefType.s32, "autoFootEffectSfxId", -1) })
            erAll.Fields.Add(new PARAMDEF.Field(erAll, t, f) { Default = d ?? 0 });
        var ds3NpcRow = new PARAM.Row(1, "ds3 knight", ds3All);
        foreach (var (f, val) in new (string, object)[] { ("subMaterial", (short)7), ("materialSfx_Weak", (short)139), ("guardAngle", (short)60), ("weight", 120),
                     ("defPhys", (short)100), ("SuperArmorDurability", (short)35), ("teamType", (byte)6), ("spEffectId0", 30030), ("DeactivateDistance", (short)0),
                     ("basicToughnessValue", 40), ("normalChangeModelId", (short)1100), ("Hp", 900), ("itemSearchRadius", 1.5f), ("parryDefense", (byte)30) })
            ds3NpcRow[f]!.Value = val;
        var erTemplateRow = new PARAM.Row(2, "er template", erAll);
        foreach (var (f, val) in new (string, object)[] { ("materialSe1", (ushort)101), ("materialSfx_Weak2", (ushort)101), ("guardAngle", (short)0), ("weight", 400u),
                     ("def_phys", (ushort)120), ("superArmorDurability", 80f), ("teamType", (byte)26), ("spEffectID0", 5000), ("deactivateDist", (short)-1),
                     ("toughness", 10u), ("normalChangeModelId", (short)-1), ("hp", 2000u), ("itemSearchRadius", (byte)3), ("parryDefence", (byte)0),
                     ("chrActivateConditionParamId", 3u), ("loadAssetId", 1234), ("isWeakC", (byte)1), ("autoFootEffectSfxId", 910) })
            erTemplateRow[f]!.Value = val;
        int sharedCopied = ChrPort.CopyDs3Fields(ds3NpcRow, erTemplateRow);
        int templateCleared = ChrPort.ClearTemplateOnly(erTemplateRow);
        object Npc(string f) => erTemplateRow[f]!.Value;
        Check("NpcParam: DS3's value in every shared field (renamed hit materials, guard, weight, defence, poise as float, toughness, parry)",
            sharedCopied == 8 && Npc("materialSe1") is (ushort)7 && Npc("materialSfx_Weak2") is (ushort)139 && Npc("guardAngle") is (short)60 && Npc("weight") is 120u
            && Npc("def_phys") is (ushort)100 && Npc("superArmorDurability") is 35f && Npc("toughness") is 40u && Npc("parryDefence") is (byte)30);
        Check("NpcParam: team, resident effects, model swaps, health, DS3's 0 deactivate distance and a float into a byte field stay the template's",
            Npc("teamType") is (byte)26 && Npc("spEffectID0") is 5000 && Npc("normalChangeModelId") is (short)-1 && Npc("hp") is 2000u
            && Npc("deactivateDist") is (short)-1 && Npc("itemSearchRadius") is (byte)3);
        // DS3's team where it means the same in Elden Ring's table (the Abyss Watchers' red-eyed add, DS3 304002, is on 29
        // "Arena": it fights the main Watcher too; 1.0.973 built it on the template's 6), also when none of Elden Ring's
        // own rows is on it (15, the Undead Settlement's naked hollows); a number Elden Ring gave to others isn't taken.
        bool Takes(byte team)
        {
            ds3NpcRow["teamType"]!.Value = team;
            return ChrPort.CopyDs3Team(ds3NpcRow, erTemplateRow) && Npc("teamType") is byte now && now == team;
        }
        Check("NpcParam: DS3's team where it means the same (29 Arena, 15), the template's where the number is another's (9)",
            Takes(29) && Takes(15) && !Takes(9) && Npc("teamType") is (byte)15);
        PhantomColours(Check);
        // The template model's lock-on dummy polys don't stay on a row that wears DS3's model (Dragonslayer Armour 240/90).
        var lockDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var f in ChrPort.TemplateDummyFields)
            lockDef.Fields.Add(new PARAMDEF.Field(lockDef, f.StartsWith("lock") ? PARAMDEF.DefType.s16 : PARAMDEF.DefType.s32, f));
        var lockRow = new PARAM.Row(4, "c4910 row", lockDef);
        foreach (var cell in lockRow.Cells)
            cell.Value = Convert.ChangeType(-1, cell.Value!.GetType());
        lockRow["lockGazePoint0"]!.Value = (short)240;
        lockRow["lockGazePoint1"]!.Value = (short)90;
        int lockCleared = ChrPort.ClearTemplateDummies(lockRow);
        Check("NpcParam: the template's lock-on points (lockGazePoint0-7, overlap camera dummy) go back to -1",
            lockCleared == 2 && lockRow.Cells.All(c => Convert.ToInt64(c.Value) == -1) && ChrPort.ClearTemplateDummies(lockRow) == 0);
        // Elden Ring-only movement and stance fields act as DS3's engine does: stance comes back at once after the wait.
        var neutralDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var (f, _) in ChrPort.NeutralFields)
            neutralDef.Fields.Add(new PARAMDEF.Field(neutralDef, f.EndsWith("Rate") || f.EndsWith("Gain") || f == "ladderWarpOffset" ? PARAMDEF.DefType.f32
                : f.StartsWith("resistCorrectId") ? PARAMDEF.DefType.s32 : PARAMDEF.DefType.u8, f) { Default = f.StartsWith("resistCorrectId") ? -1 : null });
        var neutralRow = new PARAM.Row(5, "c4350 row", neutralDef);
        neutralRow["saRecoveryRate"]!.Value = 0.29f;
        neutralRow["retargetMoveRate"]!.Value = 1.3f;
        neutralRow["isSkipWeakDamageAnim"]!.Value = (byte)0;
        neutralRow["sideUndulationLimit"]!.Value = (byte)30;
        neutralRow["undulationCorrectGain"]!.Value = 0.1f;
        neutralRow["isUseFootIKNormalByUnduration"]!.Value = (byte)1;
        neutralRow["useUndulationAddAnimFB"]!.Value = (byte)0;
        neutralRow["resistCorrectId_blood"]!.Value = 3003;
        neutralRow["isStealthTarget"]!.Value = (byte)1;
        neutralRow["ladderWarpOffset"]!.Value = -0.15f;
        Check("NpcParam: the template's slow stance recovery, longer steps, sideways lean on slopes, growing resistance to bleeding, extra harm before it notices you and place on ladders give way to what DS3's engine does",
            ChrPort.SetNeutral(neutralRow) == 7 && neutralRow["ladderWarpOffset"]!.Value is 0f && neutralRow["isStealthTarget"]!.Value is (byte)0 && neutralRow["resistCorrectId_blood"]!.Value is -1 && neutralRow["saRecoveryRate"]!.Value is 99f && neutralRow["retargetMoveRate"]!.Value is 1f
            && neutralRow["sideUndulationLimit"]!.Value is (byte)0 && neutralRow["isUseFootIKNormalByUnduration"]!.Value is (byte)0
            && neutralRow["undulationCorrectGain"]!.Value is 0.1f && ChrPort.SetNeutral(neutralRow) == 0);
        // A template row that refers to another character's resources doesn't pass them on.
        var swapDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var f in ChrPort.ResourceSwapFields)
            swapDef.Fields.Add(new PARAMDEF.Field(swapDef, PARAMDEF.DefType.s16, f) { Default = -1 });
        var swapRow = new PARAM.Row(3, "c3061 row", swapDef);
        // Gundyr's rows 71120000/71120001 as built: retarget and texture swap to c3060.
        swapRow["RetargetReferenceChrId"]!.Value = (short)3060;
        swapRow["normalChangeTexChrId"]!.Value = (short)3060;
        foreach (var f in new[] { "normalChangeAnimChrId", "normalChangeModelId", "normalChangeResouceId" })
            swapRow[f]!.Value = (short)-1;
        var swaps = ChrPort.OwnResources(swapRow);
        Check($"NpcParam: a ported model plays its own anibnd: the template row's retarget/texture swaps to another character go to -1 ({string.Join(" ", swaps)})",
            swaps.SequenceEqual(["RetargetReferenceChrId=3060", "normalChangeTexChrId=3060"]) && ChrPort.ResourceSwapFields.All(f => swapRow[f]!.Value is (short)-1)
            && ChrPort.OwnResources(swapRow).Count == 0);
        // The Soldier of Godrick's sheathed-weapon effect (13065) comes off a ported row; the shared effects stay, in order.
        var fxDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        for (int k = 0; k < TemplateEffects.Slots; k++)
            fxDef.Fields.Add(new PARAMDEF.Field(fxDef, PARAMDEF.DefType.s32, $"spEffectID{k}"));
        var fxRow = new PARAM.Row(70860000, "Abyss Watcher", fxDef);
        int[] fxIds = [7000, 90400, 13065, 5815, 13064, 4301];
        for (int k = 0; k < TemplateEffects.Slots; k++)
            fxRow[$"spEffectID{k}"]!.Value = k < fxIds.Length ? fxIds[k] : 0;
        var sheathed = ChrPort.StripEffects(fxRow, new HashSet<int> { 13065, 13064 });
        Check("NpcParam: the template's weapon on/off effects come off a ported row, the others move up in order",
            sheathed.SequenceEqual([13065, 13064]) && TemplateEffects.Effects(fxRow).SequenceEqual([7000, 90400, 5815, 4301]));
        Check("NpcParam: the template's appear condition, carried asset, footprint effect and Elden Ring weakness go back to the defaults",
            templateCleared == 4 && Npc("chrActivateConditionParamId") is 0u && Npc("loadAssetId") is -1 && Npc("isWeakC") is (byte)0 && Npc("autoFootEffectSfxId") is -1);

        // Co-op scaling: DS3's kind of it (ordinary, strong, boss, nobody), whatever the template's row had.
        var mpDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        mpDef.Fields.Add(new PARAMDEF.Field(mpDef, PARAMDEF.DefType.s32, "multiPlayCorrectionParamId"));
        var mpDs3Def = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        mpDs3Def.Fields.Add(new PARAMDEF.Field(mpDs3Def, PARAMDEF.DefType.s32, "MultiPlayCorrectionId"));
        (int Is, bool Changed) Coop(int ds3, int template)
        {
            var from = new PARAM.Row(1, "", mpDs3Def);
            from["MultiPlayCorrectionId"]!.Value = ds3;
            var to = new PARAM.Row(1, "", mpDef);
            to["multiPlayCorrectionParamId"]!.Value = template;
            return (ChrPort.SetCoopScaling(from, to) is var changed ? (int)to["multiPlayCorrectionParamId"]!.Value : 0, changed);
        }
        Check("NpcParam: co-op partners make an enemy as much stronger as DS3's row says, not as its template's: a Mimic is no boss (200), Gael is one (338), a Deacon isn't (305), a merchant gains nothing",
            Coop(200, 300) == (200, true) && Coop(338, 200) == (300, true) && Coop(305, 200) == (100, true) && Coop(-1, 100) == (-1, true) && Coop(100, 100) == (100, false)
            && !ChrPort.SetCoopScaling(new PARAM.Row(1, "", mpDef), new PARAM.Row(2, "", mpDef)));

        // DS3's damage taken on the template's row: the template's weaknesses go, DS3's own come (the Pus of Man's to fire).
        var rateDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var f in ChrPort.DamageRateFields)
            rateDef.Fields.Add(new PARAMDEF.Field(rateDef, PARAMDEF.DefType.f32, f));
        PARAM.Row SkeletonRates(int id)
        {
            var r = new PARAM.Row(id, "giant beast skeleton", rateDef);
            r["blowDamageCutRate"]!.Value = 1.4f;
            r["thunderDamageCutRate"]!.Value = 0.6f;
            return r;
        }
        string[] regain = ["regainRate_PhysNeutral", "regainRate_PhysSlash", "regainRate_PhysBlow", "regainRate_PhysThrust",
            "regainRate_Magic", "regainRate_Fire", "regainRate_Thunder", "regainRate_Dark"];
        float[] pusOfMan = [1.15f, 1.16f, 1.13f, 1.17f, 1.17f, 1.88f, 1.04f, 0.6f];
        var regainDef = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        foreach (var f in regain)
            regainDef.Fields.Add(new PARAMDEF.Field(regainDef, PARAMDEF.DefType.f32, f));
        var ds3Pus = new PARAM.Row(109000, "Pus of Man", regainDef);
        for (int i = 0; i < regain.Length; i++)
            ds3Pus[regain[i]]!.Value = pusOfMan[i];
        var pusRates = SkeletonRates(3);
        ChrPort.ClearDamageRates(pusRates);
        bool cleanRates = ChrPort.DamageRateFields.All(f => (float)pusRates[f]!.Value == 1f);
        ChrPort.CopyDs3Fields(ds3Pus, pusRates);
        Check("damage rates: the template's weaknesses reset to 1, then DS3's own for all eight kinds (the Pus of Man takes 1.88x fire, 0.6x dark)",
            cleanRates && ChrPort.DamageRateFields.Select(f => (float)pusRates[f]!.Value).SequenceEqual(pusOfMan));
        // Fields Paramdex names wrongly in DS3 (Ds3NpcRenames).
        var ds3Misnamed = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        var erPlaced = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        (PARAMDEF.DefType T, string Ds3, string Er, object Value)[] misnamed =
        [
            (PARAMDEF.DefType.u8, "isSoulGetByBoss", "isHitRumble", (byte)1), (PARAMDEF.DefType.u8, "isMultModeBoss", "isSoulGetByBoss", (byte)0),
            (PARAMDEF.DefType.f32, "maxAnkleAngle", "darkGuardCutRate", 60f), (PARAMDEF.DefType.u8, "subNpcType", "freezeGuardResist", (byte)75),
            (PARAMDEF.DefType.s16, "staminaGuardDefVal", "paintRenderTargetSize", (short)64), (PARAMDEF.DefType.s8, "subClothUpdateOffset", "clothOffLodLevel", (sbyte)-1),
            (PARAMDEF.DefType.u8, "turnVelocityType", "specialTurnType", (byte)1), (PARAMDEF.DefType.f32, "subTurnVelocity", "specialTurnDistanceThreshold", 8f),
            (PARAMDEF.DefType.u8, "isEnableDropSoulCapture", "doesAlwaysUseSpecialTurn", (byte)1), (PARAMDEF.DefType.u8, "maxUndurationAng", "forwardUndulationLimit", (byte)30),
            (PARAMDEF.DefType.f32, "lockCorrection", "disableLockOnAng", 25f),
            (PARAMDEF.DefType.s16, "EstusFlaskParamId", "estusFlaskRecoveryParamId", (short)1001), (PARAMDEF.DefType.s16, "HP&MP_RestoreId0", "estusFlaskLotPoint", (short)0),
            (PARAMDEF.DefType.s16, "HP_RestoreId0", "hpEstusFlaskLotPoint", (short)300), (PARAMDEF.DefType.s16, "MP_RestoreId0", "mpEstusFlaskLotPoint", (short)1500),
            (PARAMDEF.DefType.s16, "HP&MP_RestoreId1", "estusFlaskRecovery_failedLotPointAdd", (short)1), (PARAMDEF.DefType.s16, "HP_RestoreId1", "hpEstusFlaskRecovery_failedLotPointAdd", (short)2),
            (PARAMDEF.DefType.s16, "MP_RestoreId1", "mpEstusFlaskRecovery_failedLotPointAdd", (short)3),
        ];
        foreach (var m in misnamed)
        {
            ds3Misnamed.Fields.Add(new PARAMDEF.Field(ds3Misnamed, m.T, m.Ds3));
            erPlaced.Fields.Add(new PARAMDEF.Field(erPlaced, m.T, m.Er));
        }
        var ds3Hollow = new PARAM.Row(110000, "Hollow", ds3Misnamed);
        var erHollow = new PARAM.Row(1, "template", erPlaced);
        foreach (var m in misnamed)
            ds3Hollow[m.Ds3]!.Value = m.Value;
        erHollow["isSoulGetByBoss"]!.Value = (byte)1;
        ChrPort.CopyDs3Fields(ds3Hollow, erHollow);
        Check("NpcParam: DS3's misnamed fields by their place (a hollow's rumble bit isn't Elden Ring's \"souls come with the boss reward\", so killing it gives souls; 3 in 100 give an Estus charge back)",
            misnamed.All(m => Equals(erHollow[m.Er]!.Value, m.Value)));
        var sp3Def = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", Fields = [] };
        foreach (var f in ChrPort.DamageRateFields)
            sp3Def.Fields.Add(new PARAMDEF.Field(sp3Def, PARAMDEF.DefType.f32, f) { Default = 1f });
        var gaelPhantom = new PARAM.Row(221000, "", sp3Def);
        foreach (var f in ChrPort.DamageRateFields)
            gaelPhantom[f]!.Value = 0.57f;
        var plainEffect = new PARAM.Row(30030, "NPC: Disable Curse", sp3Def);
        foreach (var f in ChrPort.DamageRateFields)
            plainEffect[f]!.Value = 1f;
        Check("DS3 effects a script puts on that change the damage a character takes start on its row, others without a visible use don't",
            ChrEffects.ShowsOrChains(gaelPhantom) && !ChrEffects.ShowsOrChains(plainEffect));

        MATBIN Matbin(string source, params (string Type, string Path)[] samplers)
        {
            var mb = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[AMSN].spx", SourcePath = source, Params = [], Samplers = [] };
            mb.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 128, 128 } });
            mb.Params.Add(new MATBIN.Param { Name = "C_AMSN__snp_0_color_0", Type = MATBIN.ParamType.Float5, Value = new[] { 0.2f, 0.2f, 0.2f, 1f, 3f } });
            foreach (var (type, path) in samplers)
                mb.Samplers.Add(new MATBIN.Sampler { Type = type, Path = path });
            return mb;
        }
        var horse = Matbin(@"N:\GR\data\Material\mtd\Chr\matxml\C[c3250]_Horse_Body.matxml",
            (ChrModel.PlainAlbedo, @"N:\GR\data\Model\chr\c3250\tex\c3250_Horse_a.tif"), (ChrModel.PlainMetallic, @"N:\GR\data\Model\chr\c3250\tex\c3250_Horse_m.tif"),
            (ChrModel.PlainNormal, @"N:\GR\data\Model\chr\c3250\tex\c3250_Horse_n.tif"));
        int named = (plainMaterials[0] with { Metallic = null }).Apply(horse);
        Check("a plain material names DS3's textures, clears what DS3 lacks, resets the colour and cuts out at 50",
            named == 2 && horse.Samplers[0].Path == @"N:\GR\data\Model\chr\c7031\tex\c7031_a.tif" && horse.Samplers[1].Path == ""
            && horse.Samplers[2].Path == @"N:\GR\data\Model\chr\c7031\tex\c7031_n.tif"
            && ((int[])horse.Params[0].Value).SequenceEqual([50, 0]) && ((float[])horse.Params[1].Value).SequenceEqual([1f, 1f, 1f, 1f, 1f])
            && horse.SourcePath == @"N:\GR\data\Material\mtd\Chr\matxml\C[c7031]_ds3_0.matxml");

        var ds3Model2 = Model(@"N:\FDP\data\Material\mtd\character\C[ARSN]_Decal.mtd");
        var templateMaterials = ChrModel.Convert(ds3Model2, erTemplate, 1310, 7031, plainMaterials: false, erNodes: false);
        var beast = Matbin(@"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml",
            ("C_DetailBlend__snp_Texture2D_7_AlbedoMap", @"N:\GR\data\Model\chr\c3060\tex\c3060_Skeleton_a.tif"),
            ("C_DetailBlend__snp_Texture2D_1_AlbedoMap", @"N:\GR\data\Model\parts\tex\AAT100_Bone_01_a.tif"));
        int swapped = templateMaterials[0].Apply(beast);
        Check("template materials: one per DS3 material, own textures swapped, detail maps and values kept, DS3 node flags kept",
            templateMaterials.Count == 2 && !templateMaterials[0].Plain && templateMaterials[0].NewMatbin == "C[c3060]_Body_c7031_0" && swapped == 1
            && beast.Samplers[0].Path == @"N:\GR\data\Model\chr\c3060\tex\c7031_a.tif" && beast.Samplers[1].Path.EndsWith("AAT100_Bone_01_a.tif", StringComparison.Ordinal)
            && ((int[])beast.Params[0].Value).SequenceEqual([128, 128]) && ds3Model2.Nodes.All(n => n.Flags == 0));

        // The skeleton: every DS3 bone gets a bone to follow.
        HKLib.hk2018.hkaSkeleton Template()
        {
            var sk = new HKLib.hk2018.hkaSkeleton();
            foreach (var (name, parent) in new[] { ("Master", -1), ("Pelvis", 0), ("Neck", 1), ("Head", 2), ("Jaw", 3), ("Chain", 1) })
            {
                sk.m_bones.Add(new HKLib.hk2018.hkaBone { m_name = name });
                sk.m_parentIndices.Add((short)parent);
                sk.m_referencePose.Add(new HKLib.hk2018.hkQsTransform { m_rotation = System.Numerics.Quaternion.Identity });
            }
            return sk;
        }
        var ds3Bones = new[] { ("Master", -1), ("Pelvis", 0), ("Neck", 1), ("Neck1", 2), ("Head", 3), ("Jaw", 4), ("R_weapon", 1) };
        var ds3Sk = new AnimPort.Ds3Skeleton
        {
            Names = ds3Bones.Select(b => b.Item1).ToList(),
            Parents = ds3Bones.Select(b => (short)b.Item2).ToList(),
            ReferencePose = ds3Bones.Select((_, i) => new SoulsAssetPipeline.Animation.NewBlendableTransform
                { Translation = new System.Numerics.Vector3(i, 0, 0), Rotation = System.Numerics.Quaternion.Identity, Scale = System.Numerics.Vector3.One }).ToList(),
        };
        var merged1 = Template();
        var mergeResult = ChrPort.MergeSkeleton(merged1, ds3Sk, addBones: true);
        var mergedNames = merged1.m_bones.Select(b => b.m_name).ToList();
        Check($"DS3 bones the template lacks are added under their DS3 parent; a bone under another parent is set aside ({string.Join(",", mergedNames)})",
            mergeResult == new ChrPort.SkeletonMerge(3, 4, 2)
            && mergedNames.SequenceEqual(["Master", "Pelvis", "Neck", "Head_er", "Jaw_er", "Chain", "Neck1", "Head", "Jaw", "R_weapon"])
            && merged1.m_parentIndices.SequenceEqual(new short[] { -1, 0, 1, 2, 3, 1, 2, 6, 7, 1 })
            && merged1.m_referencePose[9].m_translation.X == 6 && merged1.m_referencePose[2].m_translation.X == 2
            && Enumerable.Range(0, merged1.m_bones.Count).All(i => merged1.m_parentIndices[i] < i));
        var movedBones = new[] { ("Master", -1), ("Pelvis", 0), ("Neck", 1), ("Head", 2), ("Jaw", 3), ("Chain", 0) };
        var movedSk = new AnimPort.Ds3Skeleton
        {
            Names = movedBones.Select(b => b.Item1).ToList(),
            Parents = movedBones.Select(b => (short)b.Item2).ToList(),
            ReferencePose = movedBones.Select((_, i) => new SoulsAssetPipeline.Animation.NewBlendableTransform
                { Translation = new System.Numerics.Vector3(i, 0, 0), Rotation = System.Numerics.Quaternion.Identity, Scale = System.Numerics.Vector3.One }).ToList(),
        };
        var merged3 = Template();
        Check("a bone DS3 has under another, earlier bone moves there and keeps its number (nothing set aside)",
            ChrPort.MergeSkeleton(merged3, movedSk, addBones: true) == new ChrPort.SkeletonMerge(5, 0, 0, 1) && merged3.m_bones.Count == 6
            && merged3.m_parentIndices[5] == 0 && merged3.m_bones[5].m_name == "Chain"
            && ChrPort.KeptBones(new ChrPort.Shape(Template().m_bones.Select(b => b.m_name!).ToList(), Template().m_parentIndices), new ChrPort.Shape(movedSk.Names, movedSk.Parents)) == 6
            && ChrPort.KeptBones(new ChrPort.Shape(Template().m_bones.Select(b => b.m_name!).ToList(), Template().m_parentIndices), new ChrPort.Shape(ds3Sk.Names, ds3Sk.Parents)) == 3);
        var merged2 = Template();
        Check("fallback enemy-model D: only shared bones take DS3's rest position, none added",
            ChrPort.MergeSkeleton(merged2, ds3Sk, addBones: false) == new ChrPort.SkeletonMerge(5, 0, 0) && merged2.m_bones.Count == 6
            && merged2.m_referencePose[3].m_translation.X == 4);

        // Cloth bones (ClothBones): Gundyr's shoulder plate hangs off a helper under the root; it moves under the nearest
        // bone its cloth is skinned to and keeps its rest place; its child follows it; a bone later in the list is no parent.
        {
            var sk = new HKLib.hk2018.hkaSkeleton();
            foreach (var (name, parent, x, y) in new[] { ("Master", -1, 0f, 0f), ("Clav", 0, 0.2f, 2.5f), ("Arm", 1, 0.3f, 0f), ("XXX_cloth", 0, 0f, 1.7f),
                         ("XXX_pad", 3, 0.6f, 1.0f), ("XXX_pad2", 4, 0.1f, 0f), ("Late", 0, 0.7f, 2.7f) })
            {
                sk.m_bones.Add(new HKLib.hk2018.hkaBone { m_name = name });
                sk.m_parentIndices.Add((short)parent);
                sk.m_referencePose.Add(new HKLib.hk2018.hkQsTransform { m_translation = new System.Numerics.Vector4(x, y, 0, 0), m_rotation = System.Numerics.Quaternion.Identity, m_scale = System.Numerics.Vector4.One });
            }
            var before = ClothBones.World(sk);
            var moved = ClothBones.Reparent(sk, [("shoulder", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "XXX_pad", "XXX_pad2" }, ["Clav", "Arm", "Late"])]);
            var after = ClothBones.World(sk);
            Check($"cloth bones: a piece DS3's cloth moves rides on the nearest earlier bone its cloth is skinned to, rest place kept, its child follows it ({string.Join(", ", moved.Select(m => m.Bone + "->" + m.To))})",
                moved.Count == 1 && moved[0].Bone == "XXX_pad" && moved[0].To == "Arm" && sk.m_parentIndices[4] == 2 && sk.m_parentIndices[5] == 4
                && Enumerable.Range(0, before.Length).All(i => (before[i].Translation - after[i].Translation).Length() < 1e-5f));
            // Gael's cape: a bone DS3's animations track keeps its DS3 parent (its tracks are local to it).
            var sk2 = new HKLib.hk2018.hkaSkeleton();
            foreach (var (name, parent, x, y) in new[] { ("Master", -1, 0f, 0f), ("Clav", 0, 0.2f, 2.5f), ("Spine2", 0, 0f, 2.2f), ("L_mant", 2, -0.2f, 2.4f) })
            {
                sk2.m_bones.Add(new HKLib.hk2018.hkaBone { m_name = name });
                sk2.m_parentIndices.Add((short)parent);
                sk2.m_referencePose.Add(new HKLib.hk2018.hkQsTransform { m_translation = new System.Numerics.Vector4(x, y, 0, 0), m_rotation = System.Numerics.Quaternion.Identity, m_scale = System.Numerics.Vector4.One });
            }
            var drivenMant = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "L_mant" };
            var keptMoves = ClothBones.Reparent(sk2, [("cape", drivenMant, ["Clav"])], new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "L_mant" });
            var freeMoves = ClothBones.Reparent(sk2, [("cape", drivenMant, ["Clav"])]);
            Check("cloth bones: a bone DS3's animations track stays on its DS3 parent; untracked it would move",
                keptMoves.Count == 0 && freeMoves.Count == 1 && freeMoves[0].To == "Clav");
        }
        {
            var rag = new HKX2.hknpRagdollData { m_bodyCinfos = [new HKX2.hknpBodyCinfo { m_name = "Collidable_Bip001 Head001" }, new HKX2.hknpBodyCinfo { m_name = "Pelvis" }] };
            var ds3Pwv = new byte[32 + 2 * 4 + 3 * 8 + 2 * 16];
            BitConverter.GetBytes((ushort)2).CopyTo(ds3Pwv, 6);
            BitConverter.GetBytes((ushort)3).CopyTo(ds3Pwv, 8);
            new byte[] { 0xE8, 0x03, 0xFF, 0xFF, 0x1F, 0x09 }.CopyTo(ds3Pwv, 32 + 8 + 24);
            var pwv = ChrHitShapes.Pwv(rag, 5, ds3Pwv);
            int tail = 32 + 2 * 4 + 5 * 8;
            Check("hit shapes: the hkxpwv is Elden Ring's version 2 for DS3's body count and the ported bone count, each body's part, weak spot and material from DS3, not its group",
                pwv.Length == tail + 2 * 16 && BitConverter.ToUInt16(pwv, 0) == 2 && BitConverter.ToUInt16(pwv, 6) == 2 && BitConverter.ToUInt16(pwv, 8) == 5
                && BitConverter.ToUInt32(pwv, 32) == 0xFFFF && BitConverter.ToUInt16(pwv, tail) == 0xFFFF && BitConverter.ToUInt16(pwv, tail + 4) == 0x091F
                && BitConverter.ToUInt16(pwv, tail + 6) == 0 && pwv[tail + 8] == 0xFF && BitConverter.ToUInt16(pwv, tail + 16) == 0xFFFF
                && BitConverter.ToUInt16(pwv, tail + 16 + 6) == 0);
        }

        {
            // c3060's Ragdoll_Pelvis001 as Elden Ring ships it (radius 0.15787 in m_a.W, penetration 0.05225), rebuilt from
            // its segment, convex radius and box with DS3's fields (W 0, penetration 0.005, SDF edge flag on).
            var cap = new HKLib.hk2018.hknpCapsuleShape
            {
                m_a = new System.Numerics.Vector4(0, 0.066488f, 0, 0), m_b = new System.Numerics.Vector4(0, -0.066488f, 0, 0), m_convexRadius = 0.15629289f, m_maxAllowedPenetration = 0.005f,
                m_flags = HKLib.hk2018.hknpShape.FlagsEnum.IS_CONVEX_SHAPE | HKLib.hk2018.hknpShape.FlagsEnum.IS_SDF_EDGE_COLLISION_ENABLED,
            };
            foreach (var y in new[] { -0.068067f, 0.068067f })
                foreach (var x in new[] { -0.001575f, 0.001575f })
                    foreach (var z in new[] { -0.001575f, 0.001575f })
                        cap.m_vertices.Add(new System.Numerics.Vector4(x, y, z, 0.5f));
            float capR = ChrHitShapes.FitCapsule(cap);
            Check($"hit shapes: a ported capsule carries Elden Ring's radius in m_a.W and a third of it as penetration, SDF edge flag off (radius {capR:F5})",
                MathF.Abs(capR - 0.15787f) < 2e-5f && cap.m_a.W == capR && cap.m_b.W == 0 && MathF.Abs(cap.m_maxAllowedPenetration - 0.05225f) < 0.0005f
                && cap.m_flags == HKLib.hk2018.hknpShape.FlagsEnum.IS_CONVEX_SHAPE && cap.m_a.Y == 0.066488f);
        }

        {
            // A body of several hulls (the crabs' shells, Father Ariandel's chair), on DS3's own three-hull mesh.
            var pieces = ChrPieceShapes.Composite(Maps.MapPortChecks.Ds3HullMesh());
            var tree = ((HKLib.hk2018.hknpCompressedMeshShapeData)pieces.m_data!).m_meshTree;
            var post = pieces.m_externShapes[0].m_shape as HKLib.hk2018.hknpConvexPolytopeShape;
            Check("hit shapes: a DS3 body of three hulls becomes three shapes of one Elden Ring body, as c3060's weapons are written",
                pieces.m_externShapes.Count == 3 && tree.m_primitives.Select((p, i) => p.m_indices.SequenceEqual(new[] { (byte)(4 * i), (byte)(4 * i), (byte)4, (byte)(4 * i) })).All(ok => ok)
                && tree.m_sharedVerticesIndex.SequenceEqual(new ushort[] { 146, 0, 0, 0, 146, 0, 1, 0, 146, 0, 2, 0 }) && tree.m_sharedVertices.Count == 0
                && tree.m_sections[0].m_nodes.Count == 5 && pieces.m_numShapeKeyBits == 3 && pieces.m_triangleIsInterior.m_storage.m_numBits == 5
                && pieces.m_type == HKLib.hk2018.hknpShapeType.Enum.COMPRESSED_MESH && pieces.m_shapeTagCodecInfo == 0xFFFFFFFF
                && pieces.m_externShapes.All(e => (BitConverter.SingleToInt32Bits(e.m_transform.M14) & 0xE) == 2));
            Check("hit shapes: each piece is a whole hull: 8 corners, 6 four-sided faces, every corner behind every plane",
                post is { m_vertices.Count: 8, m_faces.Count: 6, m_planes.Count: 6, m_indices.Count: 24, m_convexRadius: > 0.01f and < 0.06f }
                && post.m_faces.All(f => f.m_numIndices == 4)
                && post.m_planes.All(p => post.m_vertices.All(v => p.X * v.X + p.Y * v.Y + p.Z * v.Z + p.W < 1e-3f)));

            var ball = ChrPieceShapes.Sphere(new HKX2.hknpSphereShape { m_vertices = [new System.Numerics.Vector4(12, 1, -3, 0)], m_convexRadius = 0.4f });
            Check($"hit shapes: a DS3 sphere is a capsule of its radius ({ball.m_a.W:F4}) whose ends all but meet",
                MathF.Abs(ball.m_a.W - 0.4f) < 1e-4f && ball.m_faces.Count == 6 && ball.m_vertices.Count == 8 && (ball.m_a - ball.m_b with { W = ball.m_a.W }).Length() < 0.01f
                && ball.m_planes.All(p => MathF.Abs(p.X * 12 + p.Y - 3 * p.Z + p.W + 0.004f) < 1e-4f) && (int)ball.m_flags == 0x1C3);
        }

        // Limb IK (ChrIk): Placidusax pins four limbs to target bones; Ariandel has the foot targets, not the hand ones.
        {
            HKLib.hk2018.hkbVariableBindingSet Bind(params (string Path, int Variable)[] to) => new()
            {
                m_bindings = to.Select(b => new HKLib.hk2018.hkbVariableBindingSet.Binding
                    { m_memberPath = b.Path, m_variableIndex = b.Variable, m_bindingType = HKLib.hk2018.hkbVariableBindingSet.Binding.BindingType.BINDING_TYPE_VARIABLE }).ToList(),
            };
            HKLib.hk2018.hkbHandIkControlsModifier.Hand Hand(bool on = true) => new()
                { m_enable = on, m_controlData = new HKLib.hk2018.hkbHandIkControlData { m_transformOnFraction = 1, m_normalOnFraction = 1 } };
            var controls = new HKLib.hk2018.hkbHandIkControlsModifier
            {
                m_name = "HandIKControlsModifier", m_hands = [Hand(), Hand(), Hand(), Hand(on: false), Hand()],
                m_variableBindingSet = Bind(("hands:0/controlData/targetHandle", 0), ("hands:1/controlData/targetHandle", 1), ("hands:2/controlData/targetHandle", 2),
                    ("hands:3/controlData/targetHandle", 2)),
            };
            var ikGraph = new HKLib.hk2018.hkbModifierList
            {
                m_modifiers =
                [
                    new HKLib.hk2018.hkbGetHandleOnBoneModifier { m_name = "L_Foot_Target", m_animationBoneIndex = 1, m_variableBindingSet = Bind(("handleOut", 0)) },
                    new HKLib.hk2018.hkbGetHandleOnBoneModifier { m_name = "L_Hand_Target", m_animationBoneIndex = 3, m_variableBindingSet = Bind(("handleOut", 1)) },
                    new HKLib.hk2018.hkbGetHandleOnBoneModifier { m_name = "Head", m_animationBoneIndex = 2, m_variableBindingSet = Bind(("handleOut", 2)) },
                    controls,
                ],
            };
            // The built skeleton: the template's Head was set aside (renamed), DS3's is a new bone at the end.
            string[] built = ["Master", "L_Foot_Target", "Head_er", "L_Hand_Target", "Head"];
            var ikResult = ChrIk.Fit(ikGraph, built, new HashSet<string>(["master", "l_foot_target", "head"], StringComparer.OrdinalIgnoreCase));
            Check($"limb IK: a limb pinned to a bone DS3 doesn't animate is let go, one on a DS3 bone stays ({ikResult.Limbs} limbs, off: {string.Join(",", ikResult.Off)})",
                ikResult.Limbs == 4 && ikResult.Off.SequenceEqual(["L_Hand_Target", "Head_er"])
                && controls.m_hands.Select(h => h.m_enable).SequenceEqual([true, false, false, false, true])
                && controls.m_hands[1].m_controlData.m_transformOnFraction == 0 && controls.m_hands[1].m_controlData.m_normalOnFraction == 0
                && controls.m_hands[0].m_controlData.m_transformOnFraction == 1 && controls.m_hands[4].m_controlData.m_transformOnFraction == 1);
            var again = ChrIk.Fit(ikGraph, built, new HashSet<string>(["master", "l_foot_target", "head"], StringComparer.OrdinalIgnoreCase));
            Check("limb IK: a second pass changes nothing", again.Limbs == 2 && again.Off.Count == 0);
        }

        // Textures under another character's ID.
        var dogModel = new FLVER2();
        dogModel.Materials.Add(new FLVER2.Material { Name = "body", MTD = "C[ARSN].mtd", Textures =
        [
            new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\data\Model\chr\c2029\tex\c2029_body_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("g_BumpmapTexture", @"N:\FDP\data\Model\chr\c2020\tex\c2020_n.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("g_DetailBumpmapTexture", @"N:\FDP\data\Other\SysTex\SYSTEX_DummyNormal.tga", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
        ] });
        Check("textures a model names under another character's ID are found (c2020 wears c2029's)",
            ChrModel.TextureOwners(dogModel, 2020).SequenceEqual([2029]) && ChrModel.TextureNames(dogModel).SetEquals(["c2029_body_a", "c2020_n", "SYSTEX_DummyNormal"]));

        // Textures: one file per binder, a low-quality copy two sizes down.
        var dds16 = WeaponTextures.Encode(new byte[16 * 16 * 4], 16, 16, BCnEncoder.Shared.CompressionFormat.Bc1, 72);
        var small = ChrModel.DropMips(dds16, 2);
        Check($"a low-quality texture drops the two largest sizes (16x16 with {BitConverter.ToInt32(dds16, 28)} sizes -> {BitConverter.ToInt32(small, 16)}x{BitConverter.ToInt32(small, 12)} with {BitConverter.ToInt32(small, 28)})",
            BitConverter.ToInt32(dds16, 28) == 5 && BitConverter.ToInt32(small, 16) == 4 && BitConverter.ToInt32(small, 12) == 4 && BitConverter.ToInt32(small, 28) == 3
            && small.Length == 148 + 8 + 8 + 8 && BitConverter.ToInt32(small, 20) == 8
            && small.AsSpan(148).SequenceEqual(dds16.AsSpan(dds16.Length - 24)));
        var tiny = ModelPort.BlackBc4Dds();
        Check("a texture too small to shrink, or not block-compressed, is kept as it is",
            ReferenceEquals(ChrModel.DropMips(tiny, 2), tiny) && ChrModel.DropMips(new byte[200], 2).Length == 200);
        var highTpf = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
        highTpf.Textures.Add(new TPF.Texture("c7000_body_a", 0, 0, dds16, TPF.TPFPlatform.PC));
        var lowTpf = ChrModel.LowTpf(highTpf);
        Check("the low-quality file names every texture name + _l", lowTpf.Textures.Count == 1 && lowTpf.Textures[0].Name == "c7000_body_a_l" && lowTpf.Textures[0].Bytes.Length < dds16.Length
            && lowTpf.Encoding == 1 && lowTpf.Flag2 == 3);
        var r1 = new TPF { Platform = TPF.TPFPlatform.PC };
        r1.Textures.Add(new TPF.Texture("c1100_body_r", 0, 0, dds16, TPF.TPFPlatform.PC));
        Check("converted textures are renamed and nothing else (ConvertSurfaces makes the metal maps, for the materials that draw with them)",
            ChrModel.ConvertTpf(r1, 1100, 7000).Textures.Select(t => t.Name).SequenceEqual(["c7000_body_r"]));

        // Textures outside the character binders: where a path points.
        IEnumerable<string> Points(string path) => ChrSharedTextures.Sources(path, p => !p.EndsWith("_0003.tpfbhd") && !Enumerable.Range(4, 6).Any(n => p.EndsWith($"_{n:D4}.tpfbhd")));
        Check("a texture no character has is looked for in the object, armour part or map its path or name points at, and in DS3's shared files",
            Points(@"N:\FDP\data\Model\obj\o30\o302595\tex\o302595_c3140_1_a.tif").SequenceEqual(["/obj/o302595.objbnd.dcx"])
            && Points(@"N:\FDP\data\Model\map\m30\tex\m30_ground_06_n.tif").SequenceEqual(["/map/m30/m30_0000.tpfbhd", "/map/m30/m30_0001.tpfbhd", "/map/m30/m30_0002.tpfbhd"])
            && Points(@"N:\FDP\data\Model\parts\FullBody\BD_M_7000\tex\Chainmail_7000_a.tif").SequenceEqual(["/parts/bd_m_7000.partsbnd.dcx"])
            && !Points(@"N:\FDP\data\Model\chr\c1240\tex\c1240_body_a.tif").Any() && !Points(@"N:\SPRJ\data\Other\SysTex\SYSTEX_DummyNormal.tga").Any()
            && ChrSharedTextures.Common(["/other/systex.tpf.dcx", "/parts/common_body.tpf.dcx", "/chr/c1240.texbnd.dcx", "/parts/bd_m_7000.partsbnd.dcx"]).Count() == 2);

        // The wyvern's skin is in an object placed on its maps (o009990 on m32_00), not one its name points at.
        var wyvernMap = new MSB3();
        wyvernMap.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c3140_0000", ModelName = "c3140" });
        foreach (var o in new[] { "o009990", "o320100", "o009990" })
            wyvernMap.Parts.Objects.Add(new MSB3.Part.Object { Name = $"{o}_{wyvernMap.Parts.Objects.Count:D4}", ModelName = o });
        var otherMap = new MSB3();
        otherMap.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0000", ModelName = "c1240" });
        otherMap.Parts.Objects.Add(new MSB3.Part.Object { Name = "o000100_0000", ModelName = "o000100" });
        var sharedObjects = ChrSharedTextures.SharedObjects([wyvernMap, otherMap]);
        Check("a texture found nowhere else is looked for in DS3's shared objects (o00...) on the maps the character stands on",
            sharedObjects.Count == 2 && sharedObjects[3140].SequenceEqual(["o009990"]) && sharedObjects[1240].SequenceEqual(["o000100"]));

        // A texture that isn't a DDS file (1.0.347: the locusts' "%)!") is left out and named, so the binder can be written.
        var odd = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
        odd.Textures.Add(new TPF.Texture("c6330_body_a", 0, 0, dds16, TPF.TPFPlatform.PC));
        odd.Textures.Add(new TPF.Texture { Name = "c6330_weapon_r", Format = 0, Bytes = [0x25, 0x29, 0x21, 0x00, .. new byte[200]] });
        var leftOut = new List<string>();
        var oddConverted = ChrModel.ConvertTpf(odd, 6330, 7000, leftOut);
        bool written;
        try { _ = oddConverted.Write(); written = true; }
        catch (Exception) { written = false; }
        Check($"a texture that isn't a DDS file is left out and named; the rest is written ({string.Join(" ", leftOut)})",
            oddConverted.Textures.Select(t => t.Name).SequenceEqual(["c7000_body_a"]) && leftOut.Count == 1 && leftOut[0].StartsWith("c6330_weapon_r", StringComparison.Ordinal)
            && leftOut[0].Contains("25292100", StringComparison.Ordinal) && written);

        DropPort.SelfTest(Check);
        RingPort.SelfTest(Check);
        AmmoPort.SelfTest(Check);
        ItemAudit.SelfTest(Check);
        ThrowRows.SelfTest(Check);
        ThrowVictims.SelfTest(Check);
        AiSelfTest.Run(Check);
        ChrVariantsSelfTest.Run(Check);
        FootfallsSelfTest.Run(Check);
        ChrFlowSelfTest.Run(Check);
        ChrLayersSelfTest.Run(Check);
        ChrFurSelfTest.Run(Check);
        ChrGhostSelfTest.Run(Check);
        ChrCrystalSelfTest.Run(Check);
        ChrMailSelfTest.Run(Check);
        ChrVeilSelfTest.Run(Check);
        ChrEmberSelfTest.Run(Check);
        ClothSelfTest.Run(Check);
        Maps.PeopleFacesSelfTest.Run(Check);
        ChrGraphTrimSelfTest.Run(Check);
        EnemyParitySelfTest.Run(Check);
        EnemyPosesSelfTest.Run(Check);
        ChrRigSelfTest.Run(Check);
        EventChains.SelfTest(Check);
        ScriptRulesSelfTest.Run(Check);

        Console.WriteLine(failures == 0 ? "enemy-selftest: all checks passed" : $"enemy-selftest: {failures} check(s) FAILED");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>DS3's steps, landings and blows on the floor (<see cref="FootEffects"/>).</summary>
    private static void FootEffectChecks(Action<string, bool> check)
    {
        static byte[] Floor(int number, int point, params byte[] flags) => [.. BitConverter.GetBytes(number), .. BitConverter.GetBytes(point), .. BitConverter.GetBytes(-1), .. flags];
        static byte[] Old(int number, short point) => [.. BitConverter.GetBytes(number), .. BitConverter.GetBytes(point), .. new byte[10]];
        var steps = new TAE.EventGroup(FootEffects.EventType);
        var anim = new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkx");
        anim.EventGroups.Add(steps);
        anim.Events.Add(new TAE.Event(0.2f, 0.3f, 792, 0, Floor(12, 420, 1, 0, 1, 0), false) { Group = steps });
        anim.Events.Add(new TAE.Event(0.2f, 0.3f, 112, 0, Old(0, 400), false) { Group = steps });
        anim.Events.Add(new TAE.Event(0.2f, 0.3f, 139, 0, new byte[16], false) { Group = steps });
        var dropped = new Dictionary<int, int>();
        var merged = ChrTae.Merge([new(0.7f, 0.8f, 792, 0, Floor(4, 401, 0, 1, 1, 0), false), new(1.1f, 1.2f, 112, 0, Old(21, 420), false),
                new(1.5f, 1.6f, 112, 0, Old(110000, 3), false)], anim, new Dictionary<int, int> { [792] = 16 }, new Dictionary<int, TAE.EventGroup>(), 2f, 2f, dropped: dropped);
        check("floor effects: the template's steps leave DS3's move, DS3's own come at their times and feet, its older event as Elden Ring's 792; a number DS3 shows nothing for is left out",
            merged.Count == 2 && merged.All(e => e.Type == 792 && e.Group == steps) && merged[0].StartTime == 0.7f && merged[1].StartTime == 1.1f && dropped.GetValueOrDefault(112) == 1
            && merged[0].GetParameterBytes(false).AsSpan().SequenceEqual(Floor(FootEffects.Column(4)!.Value, 401, 0, 1, 1, 0))
            && merged[1].GetParameterBytes(false).AsSpan().SequenceEqual(Floor(FootEffects.Column(21)!.Value, 420, 1, 0, 1, 0)));
        var columns = Enumerable.Range(1, 144).Select(n => FootEffects.Column(n)!.Value).ToList();
        check("floor effects: every DS3 number has a column of its own that Elden Ring's table leaves free, inside its 200",
            columns.Distinct().Count() == 144 && columns.All(c => c < 200) && columns.All(c => c is not (< 15 or >= 20 and < 25 or >= 30 and < 35 or >= 100 and < 105 or >= 110 and < 125 or >= 130 and < 135 or >= 140 and < 145))
            && FootEffects.Column(0) is null && FootEffects.Column(145) is null && FootEffects.Column(110000) is null);

        PARAM Table(string prefix, params (int Floor, (int Column, uint Effect)[] Cells)[] rows)
        {
            var def = new PARAMDEF { ParamType = "FOOT_SFX_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
            for (int i = 0; i < 200; i++)
                def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u32, prefix + i.ToString("00")));
            var param = new PARAM { ParamType = def.ParamType, Rows = [] };
            param.ApplyParamdef(def);
            foreach (var (floor, cells) in rows)
            {
                var row = new PARAM.Row(floor, "", def);
                foreach (var (column, effect) in cells)
                    row.Cells[column].Value = effect;
                param.Rows.Add(row);
            }
            return param;
        }
        // Stone (2) has the cobblestone's dust in Elden Ring, sand (3) no slide, 45 and 46 Elden Ring's own floors.
        var er = Table("sfxId_", (2, [(1, 101001), (21, 102021), (31, 102031)]), (3, [(1, 103001), (21, 103021)]), (4, [(1, 102001)]),
            (36, [(1, 123001)]), (46, [(1, 146001)]), (47, [(1, 147001)]));
        var ds3 = Table("FootSfxId", (2, [(1, 102001), (31, 102031)]), (3, [(1, 103001), (31, 103031)]), (46, [(1, 146001)]), (47, [(1, 103001)]), (48, [(1, 123001)]));
        string line = FootEffects.AddColumns(er, ds3);
        FootEffects.AddColumns(er, ds3); // a second build
        uint Cell(int floor, int column) => Convert.ToUInt32(er[floor]!.Cells[column].Value);
        uint Ported(int floor, int number) => Cell(floor, FootEffects.Column(number)!.Value);
        check("floor effects: each floor shows DS3's effect for DS3's number where Elden Ring has it, the nearest one there for one it lacks, and Elden Ring's own columns stay (" + line + ")",
            Ported(2, 1) == 102001 && Ported(2, 31) == 102031 && Ported(2, 21) == 0 && Ported(3, 1) == 103001 && Ported(3, 31) == 103021 && Ported(4, 1) == 102001
            && Cell(2, 1) == 101001 && Cell(2, 21) == 102021 && Cell(3, 31) == 0);
        check("floor effects: the floors of our own (no fall damage, the harmless swamp) have rows, for the player's steps too, with what Elden Ring's floor shows where DS3's effect is not in it; Elden Ring's scarlet swamp keeps its look, and DS3's 146 is not it",
            er.Rows.Count == 6 + Maps.HitMaterials.Floors.Length && Cell(80, 1) == 123001 && Ported(80, 1) == 123001 && Cell(70, 21) == 102021 && Cell(70, 1) == 103001 && Ported(70, 1) == 103001 && Cell(71, 1) == 123001 && Ported(46, 1) == 146001 && Ported(47, 1) == 147001 && Ported(36, 1) == 123001);
    }

    /// <summary>DS3's PhantomParam rows in Elden Ring's fields, and the rows characters are put on (<see cref="ChrPhantoms"/>).</summary>
    private static void PhantomColours(Action<string, bool> check)
    {
        var ds3Def = new PARAMDEF { ParamType = "PHANTOM_PARAM_ST", Fields = [] };
        var erDef = new PARAMDEF { ParamType = "PHANTOM_PARAM_ST", Fields = [] };
        var names = new[] { "edgeColor", "frontColor", "diffMulColor", "specMulColor", "lightColor" };
        for (int i = 1; i <= 5; i++)
        {
            ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.f32, $"Alpha{i}"));
            erDef.Fields.Add(new PARAMDEF.Field(erDef, PARAMDEF.DefType.f32, names[i - 1] + "A"));
            foreach (var c in "RGB")
            {
                ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.u8, $"{c}{i}"));
                erDef.Fields.Add(new PARAMDEF.Field(erDef, PARAMDEF.DefType.u8, names[i - 1] + c));
            }
        }
        foreach (var f in new[] { "GhostAlpha1", "GhostAlpha2" })
            ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.f32, f));
        ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.u8, "GhostType"));
        foreach (var f in new[] { "alpha", "blendRate", "edgePower", "glowScale" })
            erDef.Fields.Add(new PARAMDEF.Field(erDef, PARAMDEF.DefType.f32, f));
        erDef.Fields.Add(new PARAMDEF.Field(erDef, PARAMDEF.DefType.u8, "blendType"));
        var ds3 = new PARAM { ParamType = ds3Def.ParamType, Rows = [] };
        ds3.ApplyParamdef(ds3Def);
        // Pontiff's clone: DS3 row 33, "Purple/Grey (Ghost)".
        var clone = new PARAM.Row(33, "ghost", ds3Def);
        foreach (var (f, v) in new (string, object)[] { ("Alpha1", 1f), ("Alpha2", 0f), ("Alpha3", 0.1f), ("Alpha4", 0.2f), ("R1", (byte)190), ("G1", (byte)170),
                     ("B1", (byte)255), ("R3", (byte)255), ("GhostAlpha1", 0.7f), ("GhostAlpha2", 1f), ("GhostType", (byte)1) })
            clone[f]!.Value = v;
        ds3.Rows.Add(clone);
        var er = new PARAM { ParamType = erDef.ParamType, Rows = [] };
        er.ApplyParamdef(erDef);
        var own = new PARAM.Row(1, "", erDef);
        own["edgePower"]!.Value = 5f;
        own["glowScale"]!.Value = 3f;
        er.Rows.Add(own);
        bool added = ChrPhantoms.Write(er, ds3) == 1 && ChrPhantoms.Write(er, ds3) == 0;
        // Magic Weapon: kind 1, DS3 rows 19 for a weapon and 50 for a shield.
        ds3.Rows.Add(new PARAM.Row(19, "Magic Enhancement", ds3Def));
        ds3.Rows.Add(new PARAM.Row(50, "Shield Enchantment", ds3Def));
        ds3[19]!["B1"]!.Value = (byte)255;
        ds3[50]!["B1"]!.Value = (byte)200;
        int blue = ChrPhantoms.EnchantKind(ds3, 1), tints = ChrPhantoms.Write(er, ds3);
        check("weapon buffs: DS3's tint of a buffed weapon or shield is a row where Elden Ring looks for a kind it doesn't use itself; none without DS3's row",
            blue == 19 && tints == 4 && er[39]?["edgeColorB"]?.Value is (byte)255 && er[86]?["edgeColorB"]?.Value is (byte)200 && ChrPhantoms.EnchantKind(ds3, 0) == 0
            && ChrPhantoms.EnchantKind(ds3, 4) == 0 && ChrPhantoms.EnchantKind(null, 1) == 0);
        var row = er[ChrPhantoms.RowBase + 33];
        object? V(string f) => row?[f]?.Value;
        check("phantom colours: DS3's edge, tint and shine in Elden Ring's fields, the added light at the glow scale, its see-through share, a plain rim",
            added && V("edgeColorR") is (byte)190 && V("edgeColorG") is (byte)170 && V("edgeColorB") is (byte)255 && V("diffMulColorR") is (byte)255
            && V("edgeColorA") is float edge && Math.Abs(edge - Maps.MapUnlitLight.Scale(null)) < 1e-6f && V("diffMulColorA") is 0.1f && V("specMulColorA") is 0.2f
            && V("alpha") is 0.7f && V("blendRate") is 1f && V("blendType") is (byte)0 && V("edgePower") is 1f && V("glowScale") is 0f);
        var ds3Npc = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        ds3Npc.Fields.Add(new PARAMDEF.Field(ds3Npc, PARAMDEF.DefType.s32, "PhantomParamId"));
        var erNpc = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
        erNpc.Fields.Add(new PARAMDEF.Field(erNpc, PARAMDEF.DefType.s32, "phantomShaderId"));
        var results = new List<(bool Any, int Id)>();
        foreach (int id in new[] { 33, 60, -1 })
        {
            var from = new PARAM.Row(1, "", ds3Npc);
            from["PhantomParamId"]!.Value = id;
            var to = new PARAM.Row(1, "", erNpc);
            to["phantomShaderId"]!.Value = 202;
            results.Add((ChrPhantoms.Apply(ds3, from, to), (int)to["phantomShaderId"]!.Value));
        }
        check("phantom colours: a character on DS3's row 33 draws with it; one on a row DS3 doesn't have, or none, is no phantom",
            results.SequenceEqual([(true, ChrPhantoms.RowBase + 33), (false, -1), (false, -1)]));
    }
}
