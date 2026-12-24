using System.Numerics;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> CoverageChecks()
    {
        yield return ("maps side by side: the steps that share state run in port order, so the numbers given are those of one map at a time", MapsSideBySide);
        yield return ("coverage: a map that loses a share of its pieces, or fails where the others don't, is warned about by name", Coverage);
        yield return ("coverage: a DS3 material the port has no rule for is reported, with what was never read of it", MaterialCoverage);
        yield return ("collision: an empty DS3 collision file (no root object) is reported as empty, not as a failed conversion", EmptyCollision);
        yield return ("collision: a part whose DS3 h file is empty keeps its l collision (Painted World enemies died on load), --drop-empty-collisions leaves it out", EmptySideParts);
    }

    /// <summary>
    /// A stand-in for port-maps' map loop: every map numbers things from two shared counters, one in each turn, the
    /// way real maps number people's armour and object models. Returns what each map was given and the most maps
    /// that were in flight at once.
    /// </summary>
    private static (string Given, int MostAtOnce) TurnsRun(int maps, int atOnce, int failing, (int Map, int After) copy)
    {
        var turns = new MapTurns(maps);
        var given = new string[maps];
        int people = 0, objects = 0, inFlight = 0, most = 0;
        var finished = new bool[maps];
        var random = new Random(7);
        var pauses = Enumerable.Range(0, maps * 3).Select(_ => random.Next(1, 25)).ToArray();
        var run = Task.Run(() => turns.Run(atOnce, map => map == copy.Map ? [copy.After] : [], map =>
        {
            int now = Interlocked.Increment(ref inFlight);
            lock (finished)
                most = Math.Max(most, now);
            try
            {
                if (map == copy.Map && !Volatile.Read(ref finished[copy.After]))
                    throw new InvalidOperationException("a copying map started before the map it copies was finished");
                // Later maps get the shorter pauses, so without the turns they would overtake the earlier ones.
                turns.Take(MapTurns.Prepare, map);
                int firstPerson = people;
                Thread.Sleep(pauses[map * 3] / (map + 1));
                people = firstPerson + map + 1;
                turns.Give(MapTurns.Prepare, map);
                Thread.Sleep(pauses[map * 3 + 1] * (maps - map));
                if (map == failing)
                {
                    given[map] = $"{firstPerson}/failed";
                    return;   // a failed map never takes its second turn; MapTurns.Run gives it back
                }
                turns.Take(MapTurns.Shared, map);
                int firstObject = objects;
                Thread.Sleep(pauses[map * 3 + 2] / (map + 1));
                objects = firstObject + 2 * map + 1;
                turns.Give(MapTurns.Shared, map);
                Thread.Sleep(pauses[map * 3 + 2]);
                given[map] = $"{firstPerson}/{firstObject}";
            }
            finally
            {
                Volatile.Write(ref finished[map], true);
                Interlocked.Decrement(ref inFlight);
            }
        }));
        if (!run.Wait(TimeSpan.FromSeconds(60)))
            throw new InvalidOperationException($"{maps} maps, {atOnce} at once: the maps are waiting on each other");
        return (string.Join(" ", given), most);
    }

    private static void MapsSideBySide()
    {
        var serial = TurnsRun(7, 1, failing: 2, copy: (5, 1));
        Expect(serial.MostAtOnce == 1, $"one at a time: {serial.MostAtOnce} in flight");
        Expect(serial.Given == "0/0 1/1 3/failed 6/4 10/11 15/20 21/31", $"one at a time gives the numbers in port order: {serial.Given}");
        foreach (var atOnce in new[] { 2, 3, 4, 7, 12 })
            for (int round = 0; round < 3; round++)
            {
                var side = TurnsRun(7, atOnce, failing: 2, copy: (5, 1));
                Expect(side.Given == serial.Given, $"{atOnce} at once gives the same numbers as one at a time: {side.Given} vs {serial.Given}");
                Expect(side.MostAtOnce <= atOnce, $"{atOnce} at once: {side.MostAtOnce} in flight");
                Expect(side.MostAtOnce > 1, $"{atOnce} at once: maps really run side by side ({side.MostAtOnce} in flight)");
            }
        // A port step that throws past its own handling still gives the turns back, and the run reports it.
        var turns = new MapTurns(3);
        var seen = new List<int>();
        try
        {
            turns.Run(3, _ => [], map =>
            {
                turns.Take(MapTurns.Prepare, map);
                if (map == 0)
                    throw new InvalidDataException("test");
                lock (seen)
                    seen.Add(map);
                turns.Give(MapTurns.Prepare, map);
            });
            Expect(false, "a map that throws is reported");
        }
        catch (AggregateException ex)
        {
            Expect(ex.InnerExceptions.Count == 1 && ex.InnerExceptions[0] is InvalidDataException, "the map's own exception is carried");
        }
        Expect(seen.SequenceEqual([1, 2]), $"the maps after a failed one still port, in order: {string.Join(", ", seen)}");

        Expect(Parallelism.DefaultMapsAtOnce(16, 64L << 30) == 4, "16 threads, 64 GB: 4 maps at once");
        Expect(Parallelism.DefaultMapsAtOnce(32, 128L << 30) == 4, "never more than 4");
        Expect(Parallelism.DefaultMapsAtOnce(8, 32L << 30) == 2, "8 threads, 32 GB: 2");
        Expect(Parallelism.DefaultMapsAtOnce(16, 16L << 30) == 1, "16 GB: one map at a time");
        Expect(Parallelism.DefaultMapsAtOnce(2, 64L << 30) == 1, "2 threads: one map at a time");
    }

    private static void Coverage()
    {
        // The 1.0.383 numbers: Undead Settlement lost 714 of 3782 pieces, the Painted World 103 of 5889, map 1 none.
        var map1 = new MapCoverage.Row(MapId.Parse("m40_00_00_00"), MapId.Parse("m45_00_00_00"), "Firelink Shrine / Cemetery of Ash")
            { PiecesDs3 = 4055, PiecesWritten = 4043, PiecesNoModel = 12, CollisionsDs3 = 45, CollisionsWritten = 45 };
        var map3 = new MapCoverage.Row(MapId.Parse("m31_00_00_00"), MapId.Parse("m45_02_00_00"), "Undead Settlement")
            { PiecesDs3 = 3782, PiecesWritten = 3063, PiecesNoModel = 714, CollisionsDs3 = 93, CollisionsWritten = 93 };
        var painted = new MapCoverage.Row(MapSlots.PaintedWorld, MapId.Parse("m19_70_00_00"), MapSlots.PaintedWorldName)
            { PiecesDs3 = 5889, PiecesWritten = 5786, PiecesNoModel = 103, CollisionsDs3 = 187, CollisionsWritten = 159, CollisionFilesEmpty = 29,
              Failed = ["objects: FAILED (test); the map has no objects"] };
        var warnings = MapCoverage.Warnings([map1, map3, painted]);
        Expect(warnings.Any(w => w.StartsWith("m45_02_00_00 (Undead Settlement): 714 of 3782") && w.Contains("19%")),
            "a map losing 19% of its pieces is named: " + string.Join(" / ", warnings));
        Expect(!warnings.Any(w => w.StartsWith("m45_00_00_00")), "map 1's 12 of 4055 (0.3%) is not warned about");
        Expect(!warnings.Any(w => w.StartsWith("m19_70_00_00 (Painted World of Ariandel): 103")), "the Painted World's 103 of 5889 (1.7%) is under the 5% line");
        Expect(!warnings.Any(w => w.Contains("collision files")), "empty DS3 collision files are not a warning");
        Expect(warnings.Any(w => w.StartsWith("steps that FAILED: m19_70_00_00") && w.Contains("0 on m45_00_00_00, m45_02_00_00")),
            "a step that failed on one map only is named with the maps it didn't fail on");
        Expect(warnings.Any(w => w.Contains("objects: FAILED (test)")), "the failed line itself is carried");

        var tsv = MapCoverage.Tsv([map1, map3, painted]).TrimEnd('\n').Split('\n');
        Expect(tsv.Length == 4 && tsv.All(l => l.Split('\t').Length == tsv[0].Split('\t').Length), "one TSV row per map, every row as wide as the header");
        Expect(tsv[2].Split('\t')[6] == "19%", $"share column: {tsv[2]}");
        var summary = MapCoverage.Summary([map1, map3, painted]).ToList();
        Expect(summary.Count(l => l.StartsWith("  m")) == 3 && summary.Any(l => l.StartsWith("  WARN ")), "summary: a line per map, then the warnings");
        Expect(MapCoverage.FailedLines("m31 -> m45_02\n  regions: FAILED (x); no regions\n  objects: 5 placed\n").SequenceEqual(["regions: FAILED (x); no regions"]), "FAILED lines are picked out");
        Expect(MapCoverage.Warnings([map3]).Count == 1, "one map alone: only the share warning (nothing to compare with)");
    }

    /// <summary>
    /// The report of 2026-12-24: the Ringed City's RockBlend stone had lost its second layer for months without a word.
    /// </summary>
    private static void MaterialCoverage()
    {
        Expect(MapMaterialCoverage.Family(@"N:\FDP\data\Material\spx\GXFlver_ColDifSpcBumpEmiDOLGlow.spx") == "GXFlver_ColDifSpcBumpEmiGlow"
               && MapMaterialCoverage.Family("GXFlver_SSSIbl_Bloody_Cloth") == "GXFlver_SSS" && MapMaterialCoverage.Family("RockBlend_lightmap") == "RockBlend",
            "a shader's lighting, blood and cloth versions are one family");
        Expect(MapMaterialCoverage.Judge("GXFlver_ColDifSpcBumpMulMaskDOL") is (MapMaterialCoverage.Verdict.Full, "")
               && MapMaterialCoverage.Judge("GXFlver_WaterBumpTri").Verdict == MapMaterialCoverage.Verdict.Part
               && MapMaterialCoverage.Judge("GXFlver_ShadowA").Verdict == MapMaterialCoverage.Verdict.LeftOut
               && MapMaterialCoverage.Judge("SomeNewBlend_lightmap").Verdict == MapMaterialCoverage.Verdict.Unknown
               && MapMaterialCoverage.Judge(null).Verdict == MapMaterialCoverage.Verdict.Unknown, "known, partly drawn, unseen and unknown shaders are told apart");

        // Ground, rock, a two-layer wall and grass; the rock takes a material the port has never heard of, with two layers.
        var (port, hostBnd) = VisualPort(layered: true);
        var ds3 = OverlayFlver();
        var rock = ds3.Materials[2];
        rock.MTD = @"N:\FDP\data\Material\mtd\map\M[SomeNewBlend]_l.mtd";
        rock.Textures =
        [
            new FLVER2.Texture("SomeNewBlend_snp_Texture2D_1_GSBlendMap_AlbedoMap_0", @"N:\x\m40_00_stone_a.tif", Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("SomeNewBlend_snp_Texture2D_2_GSBlendMap_AlbedoMap_1", @"N:\x\m40_00_ash_a.tif", Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("SomeNewBlend_snp_Texture2D_14_GSBlendMap_NormalMap_1", @"N:\x\SYSTEX_DummyNormal.tif", Vector2.One, 0, 0, 0, 0, 0),
        ];
        int rockVertices = ds3.Meshes.Where(m => m.MaterialIndex == 2).Sum(m => m.Vertices.Count);
        ConvertOne(port, hostBnd, FLVER2.Read(ds3.Write()));
        var model = port.Seen.Models.Keys.Single();
        var rows = MapMaterialCoverage.Rows("m40", port.Seen, m => m == model ? 3 : 0,
            mtd => mtd.StartsWith("M[Some", StringComparison.Ordinal) ? "SomeNewBlend_lightmap" : mtd.Contains("_m") ? "GXFlver_ColDifSpcBumpMulMaskDOL" : "GXFlver_ColDifSpcBumpDOL");
        var unknown = rows.Where(r => r.Verdict == MapMaterialCoverage.Verdict.Unknown).ToList();
        Expect(unknown is [{ Shader: "SomeNewBlend", Drawn: "plain", Pieces: 3, Unread: "AlbedoMap_1 100%" } row] && row.Vertices == 3L * rockVertices && rows[0] == row,
            "the unknown material comes first, with its placements, its vertices and the layer nothing read: " + string.Join(" / ", rows));
        Expect(rows.Where(r => r.Verdict == MapMaterialCoverage.Verdict.Full).All(r => r.Unread.Length == 0), "a material drawn fully has nothing unread: " + string.Join(" / ", rows));
        Expect(MapMaterialCoverage.Rows("m40", port.Seen, _ => 0, _ => null).Count == 0, "a model placed nowhere counts for nothing");

        Expect(MapMaterialCoverage.Summary(rows).Any(l => l.StartsWith("UNKNOWN DS3 material", StringComparison.Ordinal) && l.Contains("SomeNewBlend (M[SomeNewBlend]_l): 3 placed") && l.Contains("AlbedoMap_1")),
            "the port log names it: " + string.Join(" / ", MapMaterialCoverage.Summary(rows)));
        var map = new MapCoverage.Row(MapId.Parse("m40_00_00_00"), MapId.Parse("m45_00_00_00"), "Firelink Shrine") { PiecesDs3 = 3, PiecesWritten = 3, Materials = rows };
        Expect(MapCoverage.Warnings([map]) is [var w] && w.Contains("SomeNewBlend"), "and the build's summary warns about it");
        var tsv = MapMaterialCoverage.Tsv(rows).TrimEnd('\n').Split('\n');
        Expect(tsv.Length == rows.Count + 1 && tsv.All(l => l.Split('\t').Length == 10) && unknown[0].Models == $"{model} x3", $"one table row per material, every row as wide as the header, with the models that wear it ({unknown[0].Models})");
    }

    private static void EmptySideParts()
    {
        // The Painted World's shape: h502300's h file is an empty placeholder, its l file holds the collision; h510300 is
        // empty in both; h000100 is ordinary.
        var ported = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "000100", "502300" };
        var copy = new Dictionary<string, MapCollisions.Result>
        {
            ["h"] = new("h", ported, Empty: new(StringComparer.OrdinalIgnoreCase) { "510300" }, Borrowed: new(StringComparer.OrdinalIgnoreCase) { "502300" }),
            ["l"] = new("l", new(ported, StringComparer.OrdinalIgnoreCase), Empty: new(StringComparer.OrdinalIgnoreCase) { "510300" }),
        };
        var models = new[] { "h000100", "h502300", "h510300" };
        var left = MapPorter.CollisionModelsLeftOut(models, copy).ToList();
        Expect(left.Count == 1 && left[0] == ("h510300", true), $"only the model empty on both sides is left out: {string.Join(", ", left)}");

        // The port log names the enemies that stand on such a part.
        var msb = new SoulsFormats.MSB3();
        msb.Parts.Collisions.Add(new SoulsFormats.MSB3.Part.Collision { Name = "h502300_0000", ModelName = "h502300" });
        msb.Parts.Collisions.Add(new SoulsFormats.MSB3.Part.Collision { Name = "h000100_0000", ModelName = "h000100" });
        msb.Parts.Enemies.Add(new SoulsFormats.MSB3.Part.Enemy { Name = "c6040_0000", ModelName = "c6040", EntityID = 4500300, CollisionName = "h502300_0000" });
        msb.Parts.Enemies.Add(new SoulsFormats.MSB3.Part.Enemy { Name = "c1280_0000", ModelName = "c1280", EntityID = 4500301, CollisionName = "h000100_0000" });
        var notes = MapPorter.EmptySideNotes(msb, copy).ToList();
        Expect(notes.Count == 1 && notes[0].Contains("1 models, 1 collision parts") && notes[0].Contains("1 DS3 enemies") && notes[0].Contains("c6040_0000 4500300 on h502300_0000"),
            $"note: {string.Join(" / ", notes)}");
        Expect(!MapPorter.EmptySideNotes(msb, new Dictionary<string, MapCollisions.Result>
        {
            ["h"] = new("h", new(StringComparer.OrdinalIgnoreCase) { "000100" }),
            ["l"] = new("l", new(StringComparer.OrdinalIgnoreCase) { "000100" }),
        }).Any(), "no note on a map without one-sided collision");
    }

    private static void EmptyCollision()
    {
        var empty = new Ds3.hkRootLevelContainer { m_namedVariants = [] };
        try
        {
            CollisionPort.Convert(empty, ErCollisionTemplate.Default, keepSimdTree: false, []);
            Expect(false, "an empty DS3 collision file converted");
        }
        catch (EmptyCollisionException)
        {
        }
        // A file with a root object of another kind still fails as before (it holds something the port can't read).
        var other = new Ds3.hkRootLevelContainer { m_namedVariants = [new Ds3.hkRootLevelContainerNamedVariant { m_name = "x", m_className = "hkxScene", m_variant = null }] };
        try
        {
            CollisionPort.Convert(other, ErCollisionTemplate.Default, keepSimdTree: false, []);
            Expect(false, "a file without physics scene data converted");
        }
        catch (EmptyCollisionException)
        {
            Expect(false, "a file with a root object was called empty");
        }
        catch (InvalidDataException)
        {
        }
    }
}
