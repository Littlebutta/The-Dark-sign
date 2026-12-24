using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for the distances at which map pieces swap to lower detail (<see cref="MapLodDistances"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> LodDistanceChecks()
    {
        yield return ("lower detail: a piece swaps where its DS3 LodParam row says, never nearer than Elden Ring's 30 and 60 m", LodDistancesPerPiece);
        yield return ("lower detail: every row a piece can name is in the regulation, with that row's distances", LodDistanceRows);
    }

    // Rows of DS3's LodParam (Data0.bdt, 2026-12-24): default, a castle's, a reflection's, a tower's, never, Irithyll's.
    private static MapLodDistances Ds3LodRows() => new([(0, new(15, 30)), (1, new(40, 1000)), (3, new(1000, 2000)), (12, new(30, 50)),
        (19, new(9998, 9999)), (26, new(20, 100)), (50, new(60, 120)), (54, new(50, 100)), (60, new(40, 1000))]);

    private static void LodDistancesPerPiece()
    {
        var distances = Ds3LodRows();
        Expect(distances.Steps[0] == MapDrawParams.Lod.Vanilla && distances.Steps.Count == 5, "one block per different pair, Elden Ring's first");
        Expect(distances.Steps.All(s => s.Near >= 30 && s.Far >= 60), "nothing swaps nearer than Elden Ring's");
        MapDrawParams.Lod? At(int id) => distances.OffsetOf(id) is > 0 and var offset ? distances.Steps[(offset - MapDrawParams.LodOffset) / MapDrawParams.LodBlockSize] : null;
        Expect(At(50) is { Near: 60, Far: 120 } && At(26) is { Near: 30, Far: 100 } && At(1) is { Near: 40, Far: 1000 }, "DS3's distances where they are longer");
        Expect(At(0) == MapDrawParams.Lod.Vanilla && At(-1) == At(0) && At(12) == At(0), "Elden Ring's where DS3's are shorter, and -1 is row 0");
        Expect(distances.OffsetOf(19) == 0 && distances.OffsetOf(3) == 0, "a piece DS3 never swaps keeps the row without detail levels");
        Expect(distances.OffsetOf(1) == distances.OffsetOf(60) && distances.OffsetOf(999) == MapDrawParams.LodOffset, "equal rows share a block; an unknown row takes the default");
        Expect(new MapLodDistances([]).OffsetOf(50) == MapDrawParams.LodOffset, "without DS3's table every piece takes Elden Ring's distances");

        var msb = new MSBE();
        foreach (var (name, model, row) in new[] { ("far", "m1", MapDrawParams.FirstRow), ("big", "m1", (short)(MapDrawParams.FirstRow + 5)), ("never", "m1", MapDrawParams.FirstRow), ("plain", "m2", MapDrawParams.FirstRow), ("other", "m1", MapDrawParams.FirstRow) })
            msb.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = name, ModelName = model, PartsDrawParamID = row });
        var ds3 = new Dictionary<string, int> { ["far"] = 50, ["big"] = 50, ["never"] = 19, ["plain"] = 50 };
        var line = distances.Point(msb, model => model == "m1", part => ds3.TryGetValue(part, out var id) ? id : null);
        int Row(string name) => msb.Parts.MapPieces.Single(p => p.Name == name).PartsDrawParamID - MapDrawParams.FirstRow;
        Expect(Row("far") == distances.OffsetOf(50) && Row("big") == distances.OffsetOf(50) + 5, "a piece keeps its size's row within the block");
        Expect(Row("never") == 0 && Row("plain") == 0 && Row("other") == MapDrawParams.LodOffset, "never swapped, no lower detail lists, not a DS3 part");
        Expect(line.Contains("3 of 5") && line.Contains("2 at 60/120 m") && line.Contains("1 never"), "the log counts them: " + line);
    }

    private static void LodDistanceRows()
    {
        var def = new PARAMDEF { ParamType = "PARTS_DRAW_PARAM_ST", DataVersion = 1 };
        foreach (var name in new[] { "lv01_BorderDist", "lv12_BorderDist", "lv23_BorderDist", "drawDist" })
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, name));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        param.Rows.Add(new PARAM.Row(MapDrawParams.TemplateRow, "", def));
        param.Rows.Add(new PARAM.Row(MapDrawParams.LastRow, "an earlier build's", def));
        param.Rows.Add(new PARAM.Row(ObjectPort.FirstDrawRow, "an object's", def));
        var distances = Ds3LodRows();
        MapDrawParams.AddRow(param, distances.Steps);
        float Cell(int id, string name) => (float)param[id]!.Cells.Single(c => c.Def.InternalName == name).Value;
        foreach (var id in new[] { -1, 1, 26, 50, 54 })
            for (int size = 0; size < MapDrawParams.TextureBySize.Length; size++)
            {
                int row = MapDrawParams.FirstRow + size + distances.OffsetOf(id);
                var step = distances.Steps[(distances.OffsetOf(id) - MapDrawParams.LodOffset) / MapDrawParams.LodBlockSize];
                Expect(param.Rows.Count(r => r.ID == row) == 1 && Cell(row, "lv01_BorderDist") == step.Near && Cell(row, "lv12_BorderDist") == step.Far
                       && Cell(row, "lv23_BorderDist") > 9000 && Cell(row, "drawDist") > 9000, $"row {row} for DS3's LodParam {id}");
            }
        Expect(param[MapDrawParams.LastRow] is null && param[ObjectPort.FirstDrawRow] is not null, "an earlier build's twins are gone, the objects' rows stay");
        Expect(MapDrawParams.LodRow + MapDrawParams.LodBlocks * MapDrawParams.LodBlockSize - 1 == MapDrawParams.LastRow && MapDrawParams.LastRow < 9945,
            "the blocks end below Elden Ring's own row 9945");
    }
}
