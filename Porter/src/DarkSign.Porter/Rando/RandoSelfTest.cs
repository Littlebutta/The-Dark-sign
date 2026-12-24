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

        Console.WriteLine(failed == 0 ? "rando-selftest: all checks passed" : $"rando-selftest: {failed} FAILED");
        return failed == 0 ? 0 : 1;
    }
}
