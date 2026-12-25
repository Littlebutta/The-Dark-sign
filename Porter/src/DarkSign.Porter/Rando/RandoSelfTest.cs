using System.Numerics;
using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using DarkSign.Randomizer.Generate;
using SoulsFormats;

namespace DarkSign.Porter.Rando;

/// <summary>rando-selftest: offline checks of run mode's enemy and boss swaps (no game files needed). The item
/// shuffle's rules are checked by the Randomizer tests (LotShuffleTests).</summary>
public static class RandoSelfTest
{
    public static int Run()
    {
        int failed = 0;
        void Check(bool ok, string what)
        {
            if (!ok) failed++;
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
        }

        // A plan: an enemy found by entity, an Elden Ring enemy found by the part in its spot ID, a boss found by part,
        // a human (skipped), and a placement with no character (skipped).
        var plan = new RandoPlan();
        plan.Enemies.Add(new EnemyPlacement("ds3:highwall c1100_0000 h0", "ds3:highwall", "c3000", "Banished Knight", "ER", 1,
            "m45_00_00_00", 45001000, 30000000, 30000000, "DS3", "Hollow Soldier"));
        plan.Enemies.Add(new EnemyPlacement("er:m10_00_00_00 c4000_9000", "er:stormveil", "c5110", "Lothric Knight", "DS3", 2,
            "m10_00_00_00", 0, 1039100, 1039100, "ER", "Godrick Soldier"));
        plan.Enemies.Add(new EnemyPlacement("ds3:highwall c0000_0001 h0", "ds3:highwall", "c0000", "Someone", "ER", 1,
            "m45_00_00_00", 45001001, 1, 1, "DS3", "Hollow"));
        plan.Enemies.Add(new EnemyPlacement("ds3:highwall c1100_0002 h0", "ds3:highwall", "c3000", "Banished Knight", "ER", 1,
            "m45_00_00_00", 45001002, 0, 0, "DS3", "Hollow"));
        plan.Bosses.Add(new BossPlacement("ds3:highwall_vordt", "DS3", "er:margit", "Margit", "ER", 1, 1,
            "m45_00_00_00", 0, "c2130", 21300000, 21300000, "c5180_0000"));
        var swaps = RandoApply.Swaps(plan, out var skipped);
        Check(swaps.Count == 3 && skipped == 2, $"plan -> swaps: 3 whole characters on known parts, humans and empty ones skipped (got {swaps.Count}, skipped {skipped})");
        Check(swaps.Any(s => s.Map == "m10_00_00_00" && s.Part == "c4000_9000"), "an Elden Ring spot without an entity is found by the part in its ID");

        var msb = new MSBE();
        msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c1100", SibPath = @"N:\GR\data\Model\chr\c1100\sib\c1100.sib" });
        msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c5180", SibPath = @"N:\GR\data\Model\chr\c5180\sib\c5180.sib" });
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c1100_0000", ModelName = "c1100", EntityID = 45001000, NPCParamID = 110000, ThinkParamID = 110000, BackupEventAnimID = 706 });
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c5180_0000", ModelName = "c5180", EntityID = 45000800, NPCParamID = 518000, ThinkParamID = 518000 });
        msb.Parts.DummyEnemies.Add(new MSBE.Part.DummyEnemy { Name = "c1100_9000", ModelName = "c1100", EntityID = 45001003, NPCParamID = 110000 });
        var mine = swaps.Where(s => s.Map == "m45_00_00_00")
            .Append(new RandoApply.Swap("m45_00_00_00", 45001003, null, "c3000", 30000000, 0, "dummy"))
            .Append(new RandoApply.Swap("m45_00_00_00", 45009999, null, "c3000", 30000000, 0, "gone")).ToList();
        var (changed, missing) = RandoApply.SwapParts(msb, mine);
        Check(changed == 2 && missing == 2, $"swaps: knight and boss changed, dummy and unknown part left alone (changed {changed}, missing {missing})");

        var back = MSBE.Read(msb.Write());
        var knight = back.Parts.Enemies.First(p => p.Name == "c1100_0000");
        var boss = back.Parts.Enemies.First(p => p.Name == "c5180_0000");
        var dummy = back.Parts.DummyEnemies.First(p => p.Name == "c1100_9000");
        Check(knight.ModelName == "c3000" && knight.NPCParamID == 30000000 && knight.ThinkParamID == 30000000,
            $"the knight's part is the new character after a write/read ({knight.ModelName}, {knight.NPCParamID}, {knight.ThinkParamID})");
        Check(knight.BackupEventAnimID == -1, "the new character doesn't wait in the old one's pose");
        Check(boss.ModelName == "c2130" && boss.NPCParamID == 21300000 && boss.EntityID == 45000800,
            "the boss part keeps its entity (so the arena's scripts and defeat flag still find it)");
        Check(dummy.ModelName == "c1100", "a dummy enemy keeps its look");
        var models = back.Models.Enemies.ToDictionary(m => m.Name);
        Check(models.ContainsKey("c3000") && models.ContainsKey("c2130") && models["c3000"].SibPath == @"N:\GR\data\Model\chr\c3000\sib\c3000.sib",
            "each new character's model is added once, with the map's sib path form");

        Ds3Fights(Check);
        Strength(Check);
        Names(Check);

        Console.WriteLine(failed == 0 ? "rando-selftest: all checks passed" : $"rando-selftest: {failed} FAILED");
        return failed == 0 ? 0 : 1;
    }

    // DS3's fight scripts and a randomized world's arenas (ArenaKits): Pontiff's kit (a clone his scripts bring in) and Gael's
    // (two stages, the second one's death ends it), each with one event of its own arena.
    private static void Ds3Fights(Action<bool, string> check)
    {
        const uint Pontiff = 38110850, Clone = 38110851, Gael = 11730801, LastGael = 11730800, Margit = 10000850;
        const uint Template = BossKits.FirstEvent + 64, OtherTemplate = BossKits.FirstEvent + 123, OldEvent = 38115865, AnyEvent = 38115800;
        var kits = ArenaKits.Parse([
            "# a comment",
            $"Pontiff\tm38_11_00_00\t2\t{Template}:0,1,2,6,7;{Template + 1}:1,7\tc7140:700514000:700514000:0:0:0:0:{Pontiff}|c7140:700514010:700514010:0:0:-2:1:{Clone}\t0\t{OldEvent}",
            $"Gael\tm11_73_00_00\t1\t{OtherTemplate}:0,1,2,5,6\tc7201:700620100:700620100:0:0:0:0:{Gael}|c7200:700620000:700620000:1.8:0:-11.9:1:{LastGael}\t1\t11735811",
            "an older line\tm10",
            $"No such value\t\t0\t{Template}:{5 + ArenaSpots.Count}\tc7140:1:1:0:0:0:0:0\t0\t"]);
        check(kits.Count == 2 && kits[0].Travels && kits[0].Events[1].Takes.SequenceEqual([1, 7]) && kits[0].People[1] is { Late: true, Entity: Clone, At.Z: -2 }
              && kits[1].Ends.SequenceEqual([1]) && kits[1].Own.SequenceEqual([11735811L]), $"DS3 fights: the build's table reads back ({kits.Count})");

        static MSBE Layout(params (string Name, uint Entity)[] parts)
        {
            var msb = new MSBE();
            foreach (var model in parts.Select(p => p.Name[..5]).Distinct())
                RandoApply.AddModel(msb, model);
            foreach (var (name, entity) in parts)
                msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, Position = new Vector3(10, 2, 5), EntityGroupIDs = [entity + 5000, 0, 0, 0, 0, 0, 0, 0] });
            return msb;
        }
        static RandoApply.Swap Boss(string map, uint entity, string model, int npc) => new(map, entity, null, model, npc, npc, "", true);
        static EMEVD Script(params uint[] starts)
        {
            var script = new EMEVD(EMEVD.Game.Sekiro) { StringData = System.Text.Encoding.Unicode.GetBytes("N:\\GR\\data\\common_func.emevd\0"), LinkedFileOffsets = [0] };
            script.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
            script.Events[0].Instructions.AddRange(starts.Select(e => RunEvents.Make(2000, 0, 0, e, 0u)));
            return script;
        }
        // Each line with the first number it takes, or whose character it is.
        static string Lines(EMEVD.Event e) => string.Join(' ', e.Instructions.Select(i =>
            $"{i.Bank}[{i.ID}]{BitConverter.ToUInt32(i.ArgData, i.Bank == 2004 || i is { Bank: 2003, ID: 22 } ? 0 : 4)}"));

        // Margit's arena gets Gael, drawn by his last stage.
        var msb = Layout(("c2130_9000", Margit));
        var (made, arenas, kept) = RandoApply.Fights([Boss("m10_00_00_00", Margit, "c7200", 700620000)], msb, kits);
        RandoApply.SwapParts(msb, made);
        ArenaKits.PlacePartners(msb, arenas.Single());
        var script = Script(10000000);
        var problem = ArenaKits.Script(script, arenas, 8);
        var back = MSBE.Read(msb.Write());
        var last = back.Parts.Enemies.Single(p => p.ModelName == "c7200");
        check(kept == 0 && back.Parts.Enemies.Single(p => p.EntityID == Margit) is { ModelName: "c7201", NPCParamID: 700620100 }
              && last.NPCParamID == 700620000 && last.EntityID / 10_000 == Margit / 10_000 && !EntityGroups.IsGroup(last.EntityID) && last.EntityGroupIDs.All(g => g == 0)
              && last.Position == new Vector3(10, 2, 5) && back.Models.Enemies.Count(m => m.Name is "c7200" or "c7201") == 2,
            $"DS3 fights: Gael begins with his first stage and his last waits on the same spot, with a number of its own ({last.EntityID})");
        var fight = script.Events.Single(e => e.ID != 0);
        int slot = 8 % ArenaKits.Slots;
        uint flag = BossKits.Out(slot);
        var start = script.Events[0].Instructions[1];
        check(problem == "" && start is { Bank: 2000, ID: 6 }
              && Enumerable.Range(0, start.ArgData.Length / 4).Select(n => BitConverter.ToUInt32(start.ArgData, n * 4))
                  .SequenceEqual(new uint[] { 0, OtherTemplate, flag, flag, BossKits.Done(slot), Margit, last.EntityID })
              && Lines(fight) == $"2003[22]{flag} 2004[5]{last.EntityID} 2004[1]{last.EntityID} 4[9]{Margit} 2003[66]{flag} 3[0]{BossKits.Done(slot)} 2004[4]{Margit}"
              && fight.RestBehavior == EMEVD.Event.RestBehaviorType.Restart,
            $"DS3 fights: his scripts start with the arena's number once he fights, and when they say it is over the arena's boss dies ({problem} {Lines(fight)})");

        // Pontiff's own arena: he stays when he is drawn for it, the enemy shuffle leaves his clone, and an outsider gets neither.
        var home = Layout(("c7140_0000", Pontiff), ("c7140_0001", Clone));
        var stays = RandoApply.Fights([Boss("m38_11_00_00", Pontiff, "c7140", 700514010), new("m38_11_00_00", Clone, null, "c3000", 1, 1, "")], home, kits);
        check(stays is { Swaps.Count: 0, Arenas.Count: 0, Kept: 2 }, "DS3 fights: a boss drawn for his own arena and the people of a fight stay as they are");
        var moved = RandoApply.Fights([Boss("m38_11_00_00", Clone, "c4750", 47500000)], home, kits);
        var old = Script(AnyEvent, OldEvent, OldEvent);
        problem = ArenaKits.Script(old, moved.Arenas, 0);
        check(problem == "" && moved.Swaps.Single().Entity == Pontiff && string.Join(' ', old.Events[0].Instructions.Skip(1).Select(i => $"{i.Bank}[{i.ID}]")) == "2000[0] 1000[3] 1000[3]"
              && Lines(old.Events.Single(e => e.ID != 0)) == $"2004[5]{Clone} 2004[1]{Clone}",
            "DS3 fights: an outsider in Pontiff's arena stands on his spot, without his events and his clone");
        var gaels = RandoApply.Fights([Boss("m11_73_00_00", LastGael, "c4750", 47500000)], Layout(("c7200_0000", LastGael), ("c7201_0000", Gael)), kits);
        var ring = Script(11735811);
        ArenaKits.Script(ring, gaels.Arenas, 0);
        check(gaels.Swaps.Single().Entity == Gael && Lines(ring.Events.Single(e => e.ID != 0)) == $"2004[5]{LastGael} 2004[1]{LastGael} 4[2]{Gael} 2004[4]{LastGael}",
            "DS3 fights: in Gael's arena, which waits for his last stage's death, that one goes when the new boss is dead");

        // The Crystal Sage, who jumps between places: to those of Margit's arena when the build gave it some (ArenaSpots, values
        // after his own flags and people), else only what needs none runs.
        var sage = ArenaKits.Parse([$"Sage\t\t1\t{Template}:0,5;{Template + 1}:5,6,17:1\tc7150:700515000:700515000:0:0:0:0:0\t0\t"]);
        foreach (var places in new[] { true, false })
        {
            var hall = Layout(("c2130_9000", Margit));
            var at = hall.Parts.Enemies[0].Position;
            var spots = places ? ArenaSpots.Add(hall, 10000000, 3, at, 12, (angle, r, _) => at + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * r, new HashSet<uint>()) : [];
            var held = RandoApply.Fights([Boss("m10_00_00_00", Margit, "c7150", 700515000)], hall, sage);
            RandoApply.SwapParts(hall, held.Swaps);
            hall = MSBE.Read(hall.Write());
            ArenaKits.PlacePartners(hall, held.Arenas.Single());
            var lines = Script(10000000);
            ArenaKits.Script(lines, held.Arenas, 0);
            var calls = lines.Events[0].Instructions.Where(i => i is { Bank: 2000, ID: 6 }).Select(i => Enumerable.Range(1, i.ArgData.Length / 4 - 1).Select(n => BitConverter.ToUInt32(i.ArgData, n * 4)).ToArray()).ToList();
            check(calls.Count == (places ? 2 : 1) && calls[0].SequenceEqual([Template, BossKits.Out(0), Margit]) && (!places || calls[1].SequenceEqual([Template + 1, Margit, spots[0], spots[11]])),
                $"DS3 fights: the Sage jumps between {spots.Count} places and sides of his new arena, {calls.Count} of his 2 events run");
        }

        // The whole step on a small build: both files land in the overlay, read from the content mod.
        var root = Directory.CreateTempSubdirectory("rando-selftest").FullName;
        try
        {
            var ctx = new PorterContext(root);
            void Mod(string archivePath, byte[] bytes)
            {
                var file = ctx.ModPath(MapPorter.ModParts(archivePath));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, DcxPack.Compress(bytes, new DCX.DcxDfltCompressionInfo(DCX.DfltCompressionPreset.DCX_DFLT_11000_44_9)));
            }
            Mod("/map/mapstudio/m10_00_00_00.msb.dcx", Layout(("c2130_9000", Margit)).Write());
            var margits = Script(10000000);
            margits.Events.Add(new EMEVD.Event(10000000, EMEVD.Event.RestBehaviorType.Default));
            margits.Events[1].Instructions.Add(RunEvents.Make(2003, 11, (byte)1, Margit, (short)0, 902130000));
            Mod("/event/m10_00_00_00.emevd.dcx", margits.Write());
            Mod("/event/common_func.emevd.dcx", new EMEVD(EMEVD.Game.Sekiro).Write());
            File.WriteAllLines(ctx.ModPath(BossNames.FileName), ["# names", "c7140\t700514000\t1000905140\t0"]);
            File.WriteAllLines(ctx.ModPath(ArenaKits.FileName), [$"Pontiff\t\t0\t{Template}:4,5\tc7140:700514000:700514000:0:0:0:0:0|c7140:700514010:700514010:0:0:-2:1:0\t0\t"]);
            var plan = new RandoPlan();
            plan.Bosses.Add(new BossPlacement("er:margit", "ER", "ds3:pontiff", "Pontiff Sulyvahn", "DS3", 1, 1, "m10_00_00_00", Margit, "c7140", 700514000, 700514000));
            var overlay = Path.Combine(root, "overlay");
            var note = RandoApply.ApplyCharacters(ctx, plan, overlay, () => throw new InvalidOperationException("asked for the archives"));
            var layout = MSBE.Read(DCX.Decompress(File.ReadAllBytes(Path.Combine([overlay, .. MapPorter.ModParts("/map/mapstudio/m10_00_00_00.msb.dcx")]))));
            var events = EMEVD.Read(DCX.Decompress(File.ReadAllBytes(Path.Combine([overlay, .. MapPorter.ModParts("/event/m10_00_00_00.emevd.dcx")]))));
            check(layout.Parts.Enemies.Count(p => p.ModelName == "c7140") == 2 && events.Events.Count == 3 && BitConverter.ToInt32(events.Events[1].Instructions[0].ArgData, 12) == 1000905140 && events.Events[0].Instructions.Count == 3
                  && note.Contains("1 DS3 bosses run their own fight's scripts") && note.Contains("1 of 1 moved bosses have their own name") && !note.Contains("FAIL"), $"DS3 fights: the overlay gets the layout and the script ({note})");
        }
        finally { Directory.Delete(root, recursive: true); }

        var unlinked = Script(OldEvent);
        unlinked.LinkedFileOffsets.Clear();
        check(ArenaKits.Script(unlinked, arenas, 0).Contains("common_func") && !unlinked.Events[0].Instructions.Any(i => i.ID == 6),
            "DS3 fights: a script that doesn't load common_func.emevd starts none of it and says so");
    }

    // Two areas of each game: Elden Ring's first and Altus, DS3's first and Irithyll (as the port numbers them).
    private static void Strength(Action<bool, string> check)
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U32 = PARAMDEF.DefType.u32, F32 = PARAMDEF.DefType.f32;
        const int First = 7000, Altus = 7080, Ds3First = 700007000, Irithyll = 700007080, Poise = 5333;
        string[] kinds = ["physics", "magic", "fire", "thunder", "dark"];
        (int, (string, object)[]) Effect(int id, double health, double attack, double defence) =>
            (id, [("maxHpRate", health), .. kinds.SelectMany(k => new (string, object)[] { (k + "AttackPowerRate", attack), (k + "DiffenceRate", defence) })]);
        var effects = MapPortChecks.PeopleParam("SP_EFFECT_PARAM_ST",
            [("effectEndurance", F32, -1f), ("maxHpRate", F32, 1f), ("haveSoulRate", F32, 1f), .. kinds.SelectMany(k => new (string, PARAMDEF.DefType, object)[] { (k + "AttackPowerRate", F32, 1f), (k + "DiffenceRate", F32, 1f) })],
            Effect(First, 1, 1, 1), Effect(Altus, 2.688, 2, 1.1), Effect(Ds3First, 1, 1, 1), Effect(Irithyll, 2.616, 1.822, 1.1),
            // Not levels: poise only, and an attack boost for one element.
            (Poise, []), (90, [("maxHpRate", 1.5), ("fireAttackPowerRate", 1.2)]));
        (int, (string, object)[]) Npc(int id, int level, int souls, int newGame, int other = Poise) =>
            (id, [("hp", 1000), ("spEffectID0", other), ("spEffectID2", level), ("getSoul", souls), ("GameClearSpEffectID", newGame)]);
        PARAM Rows() => MapPortChecks.PeopleParam("NPC_PARAM_ST",
            [("hp", U32, 0u), ("getSoul", U32, 0u), ("GameClearSpEffectID", S32, 0), .. Enumerable.Range(0, 32).Select(k => ($"spEffectID{k}", S32, (object)0))],
            [.. Enumerable.Range(0, 9).Select(n => Npc(30000000 + n, First, 50, 7400)), .. Enumerable.Range(0, 9).Select(n => Npc(40000000 + n, Altus, 500, 7480)),
             .. Enumerable.Range(0, 9).Select(n => Npc(71100000 + n, Ds3First, 40, 700007400)), .. Enumerable.Range(0, 2).Select(n => Npc(71400000 + n, Irithyll, 400, 700007480)),
             Npc(72000000, 0, 9000, 0, 90)]);
        int Get(PARAM rows, int id, string field) => Convert.ToInt32(rows.Rows.First(r => r.ID == id)[field].Value);

        var npc = Rows();
        var strength = new AreaStrength(npc, effects);
        check(strength.Of(30000000) == First && strength.Of(71400000) == Irithyll && strength.Of(72000000) is null && strength.OfMost([30000000, 71400000, 71400001, 72000000, 5]) == Irithyll,
            "strength: an area's level is told by its values, and nothing else is taken for one");
        int made = strength.Fit(71100000, Altus);
        strength.Sort();
        check(made == 71109999 && Get(npc, made, "spEffectID2") == Altus && Get(npc, made, "spEffectID0") == Poise && Get(npc, made, "hp") == 1000 && Get(npc, made, "GameClearSpEffectID") == 7480
              && Get(npc, made, "getSoul") == 500 && Get(npc, 71100000, "spEffectID2") == Ds3First && npc.Rows.Zip(npc.Rows.Skip(1)).All(p => p.First.ID < p.Second.ID),
            $"strength: a DS3 boss of the first area in Altus is as strong as Altus, in a row of his own ({made}: {Get(npc, made, "getSoul")} souls)");
        check(strength.Fit(71100000, Altus) == made && strength.Fit(71100001, Altus) == 71109998 && strength.Fit(30000000, First) == 30000000
              && strength.Fit(72000000, Altus) == 72000000 && strength.Fit(30000000, null) == 30000000 && strength.Fit(30000000, 7123) == 30000000 && strength.Rows == 2,
            "strength: one row for each character and level; who has the level, has none of his own or goes nowhere known keeps his row");

        // Pontiff in Margit's arena: he and the clone his scripts bring in get the arena's level, a plain enemy beside him his spot's, and one on a person's spot the map's.
        const uint Margit = 10000850, Soldier = 10000200, Someone = 10000201;
        npc = Rows();
        strength = new AreaStrength(npc, effects);
        var msb = new MSBE();
        foreach (var (name, entity, row) in new[] { ("c2130_9000", Margit, 40000000), ("c4000_9000", Soldier, 30000000), ("c6001_9000", Someone, 72000000), ("c4000_9001", 10000202u, 40000001), ("c4000_9002", 10000203u, 40000002) })
            msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = row });
        var kit = new ArenaKits.Entry("Pontiff", "", 0, [], [new("c7140", 71400000, 1, default, false, 0), new("c7140", 71400001, 1, default, true, 0)], [0], [], new HashSet<uint>());
        List<ArenaKits.Arena> arenas = [new(Margit, kit, null)];
        var swaps = RandoApply.Strengthen([new("m10_00_00_00", Margit, null, "c7140", 71400000, 1, "", true), new("m10_00_00_00", Soldier, null, "c7110", 71100000, 1, ""),
            new("m10_00_00_00", Someone, null, "c7110", 71100001, 1, "")], arenas, msb, strength);
        check(swaps.Select(s => strength.Of(s.NpcParam)).SequenceEqual([Altus, First, Altus]) && arenas[0].Kit!.People.All(p => strength.Of(p.NpcParam) == Altus)
              && arenas[0].Kit!.People[1].NpcParam != swaps[0].NpcParam, "strength: a boss, his partners and an enemy are as strong as whoever stood there, on a person's spot as most of the map");
    }

    // Names on the bars: a line of the arena's own, one its event gets from its start, one of common_func.emevd's, and one two bosses share.
    private static void Names(Action<bool, string> check)
    {
        const uint Boss = 10000850, Other = 10000800, Field = 10000300, Twin = 10000301;
        EMEVD.Instruction Bar(uint entity, int name, byte on = 1, short slot = 0) => RunEvents.Make(2003, 11, on, entity, slot, name);
        static EMEVD.Event Event(long id, EMEVD.Instruction line, params (int Target, int Source)[] takes)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.AddRange([RunEvents.Make(1001, 0, 1f), line]);
            e.Parameters.AddRange(takes.Select(t => new EMEVD.Parameter(1, t.Target, t.Source, 4)));
            return e;
        }
        var script = new EMEVD(EMEVD.Game.Sekiro);
        script.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        script.Events[0].Instructions.AddRange([RunEvents.Make(2000, 0, 0, 10002850u, 0u), RunEvents.Make(2000, 0, 0, 10002800u, Other, 904750000), RunEvents.Make(2000, 6, 0, 90005870u, Field, 904040000),
            RunEvents.Make(2000, 0, 0, 10002300u, Twin), RunEvents.Make(2000, 0, 1, 10002300u, 10000302u)]);
        script.Events.AddRange([Event(10002850, Bar(Boss, 902130000)), Event(10002851, Bar(Boss, 902130000, 0)), Event(10002800, Bar(0, 0, 1, 1), (4, 0), (12, 4)), Event(10002300, Bar(0, 900000001), (4, 0))]);
        var common = new EMEVD(EMEVD.Game.Sekiro);
        common.Events.Add(Event(90005870, Bar(0, 0), (4, 0), (12, 4)));
        var msb = new MSBE();
        foreach (var (name, entity, row) in new[] { ("c2130_9000", Boss, 21300014), ("c4750_9000", Other, 47500014), ("c4040_9000", Field, 40400000), ("c4040_9001", Twin, 40400001) })
            msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = row });

        var found = BossNames.Parse(BossNames.Lines(BossNames.Of(script, common, msb)).Append("c9999\tbroken"));
        check(found.Count == 4 && found[("c2130", 21300014)] == new BossNames.Bar(902130000, 0) && found[("c4750", 47500014)] == new BossNames.Bar(904750000, 1) && found[("c4040", 40400001)].Name == 900000001
              && BossNames.Find(found, "c2130", 1)?.Name == 902130000 && BossNames.Find(found, "c4040", 1) is null,
            $"names: every way a script names its boss is read ({found.Count})");
        check(BossNames.Rename(script, common, Boss, 7) == 2 && BossNames.Rename(script, common, Other, 8) == 1 && BossNames.Rename(script, common, Field, 9) == 1 && BossNames.Rename(script, common, Twin, 10) == 0,
            "names: the arena's lines, on and off, or the values its event starts with get the new name; a line two bosses share stays");
        var now = BossNames.Of(EMEVD.Read(script.Write()), common, msb);
        check(now[("c2130", 21300014)].Name == 7 && now[("c4750", 47500014)].Name == 8 && now[("c4040", 40400001)].Name == 900000001 && BitConverter.ToInt32(common.Events[0].Instructions[1].ArgData, 12) == 0,
            "names: the script says so after a write and a read, common_func.emevd is untouched");

        // The Nameless King's bar when the Storm King falls: his first stage's place, a demon's beside the other's.
        var arena = new ArenaKits.Arena(Boss, new ArenaKits.Entry("Storm King", "", 0, [(BossKits.FirstEvent + 64, [0])],
            [new("c7001", 1, 1, default, false, 0), new("c7002", 2, 2, default, true, 0), new("c7003", 3, 3, default, false, 0), new("c7004", 4, 4, default, false, 0)], [1], [], new HashSet<uint>()), null)
        {
            Partners = [10008999, 10008998, 10008997],
            Bars = new Dictionary<int, BossNames.Bar> { [0] = new(100, 0), [1] = new(101, 0), [2] = new(102, 1) },
        };
        var ring = new EMEVD(EMEVD.Game.Sekiro) { StringData = System.Text.Encoding.Unicode.GetBytes("N:\\GR\\data\\common_func.emevd\0"), LinkedFileOffsets = [0] };
        ring.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        var problem = ArenaKits.Script(ring, [arena], 0);
        var bars = ring.Events.Where(e => e.Instructions.Any(i => i is { Bank: 2003, ID: 11 }))
            .Select(e => string.Join(' ', e.Instructions.Where(i => i is { Bank: 2003, ID: 11 }).Select(i => $"{i.ArgData[0]}:{BitConverter.ToUInt32(i.ArgData, 4)}:{BitConverter.ToInt16(i.ArgData, 8)}:{BitConverter.ToInt32(i.ArgData, 12)}"))).ToList();
        check(problem == "" && bars.SequenceEqual([$"0:{Boss}:0:100 1:10008999:0:101 0:10008999:0:101", "1:10008998:1:102 0:10008998:1:102"])
              && ring.Events.Select(e => e.ID).Distinct().Count() == ring.Events.Count && ring.Events[0].Instructions.Count(i => i is { Bank: 2000, ID: 0 }) == 3,
            $"names: a later stage's bar takes the first one's place, a partner's stands beside it ({problem} {string.Join(" | ", bars)})");

        // Gael: DS3's one bar is his last stage's, which takes the first one's damage.
        arena.Bars = new Dictionary<int, BossNames.Bar> { [1] = new(101, 0) };
        BossNames.Rename(script, common, Boss, 101, arena.Shown);
        var again = new EMEVD(EMEVD.Game.Sekiro) { StringData = ring.StringData, LinkedFileOffsets = [0] };
        again.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        ArenaKits.Script(again, [arena], 0);
        check(arena.Shown == 10008999 && script.Events.Where(e => e.ID is 10002850 or 10002851).All(e => BitConverter.ToUInt32(e.Instructions[1].ArgData, 4) == 10008999)
              && !again.Events.Any(e => e.Instructions.Any(i => i is { Bank: 2003, ID: 11 })), "names: the arena's bar shows the partner DS3's shows, who then needs no other");
    }
}
