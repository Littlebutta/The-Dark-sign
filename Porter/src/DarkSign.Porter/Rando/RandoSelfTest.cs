using System.Numerics;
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
            $"No such value\t\t0\t{Template}:5\tc7140:1:1:0:0:0:0:0\t0\t"]);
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
            Mod("/event/m10_00_00_00.emevd.dcx", Script(10000000).Write());
            File.WriteAllLines(ctx.ModPath(ArenaKits.FileName), [$"Pontiff\t\t0\t{Template}:4,5\tc7140:700514000:700514000:0:0:0:0:0|c7140:700514010:700514010:0:0:-2:1:0\t0\t"]);
            var plan = new RandoPlan();
            plan.Bosses.Add(new BossPlacement("er:margit", "ER", "ds3:pontiff", "Pontiff Sulyvahn", "DS3", 1, 1, "m10_00_00_00", Margit, "c7140", 700514000, 700514000));
            var overlay = Path.Combine(root, "overlay");
            var note = RandoApply.ApplyCharacters(ctx, plan, overlay, () => throw new InvalidOperationException("asked for the archives"));
            var layout = MSBE.Read(DCX.Decompress(File.ReadAllBytes(Path.Combine([overlay, .. MapPorter.ModParts("/map/mapstudio/m10_00_00_00.msb.dcx")]))));
            var events = EMEVD.Read(DCX.Decompress(File.ReadAllBytes(Path.Combine([overlay, .. MapPorter.ModParts("/event/m10_00_00_00.emevd.dcx")]))));
            check(layout.Parts.Enemies.Count(p => p.ModelName == "c7140") == 2 && events.Events.Count == 2 && events.Events[0].Instructions.Count == 3
                  && note.Contains("1 DS3 bosses run their own fight's scripts") && !note.Contains("FAIL"), $"DS3 fights: the overlay gets the layout and the script ({note})");
        }
        finally { Directory.Delete(root, recursive: true); }

        var unlinked = Script(OldEvent);
        unlinked.LinkedFileOffsets.Clear();
        check(ArenaKits.Script(unlinked, arenas, 0).Contains("common_func") && !unlinked.Events[0].Instructions.Any(i => i.ID == 6),
            "DS3 fights: a script that doesn't load common_func.emevd starts none of it and says so");
    }
}
