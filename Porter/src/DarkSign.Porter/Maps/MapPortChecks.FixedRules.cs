using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    /// <summary>DS3's rules outside its param tables (<see cref="FixedRules"/>).</summary>
    private static IEnumerable<(string Name, Action Test)> FixedRuleChecks()
    {
        yield return ("fixed rules: DS3's draining, poise and heavy weapons stand beside Elden Ring's, once; a file that isn't one is refused", FixedRulesOfDs3);
    }

    private static void FixedRulesOfDs3()
    {
        // A param of one row, each byte its own place, and the rules' numbers in it.
        static PARAM Plain(string type, byte[] row)
        {
            var def = new PARAMDEF { ParamType = type, Fields = [] };
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.dummy8, "row") { ArrayLength = row.Length });
            var param = new PARAM { ParamType = type, Rows = [] };
            param.ApplyParamdef(def);
            param.Rows.Add(new PARAM.Row(0, "", def));
            param.Rows[0].Cells[0].Value = row;
            return param;
        }
        static byte[] Row(int size, string param, float number, short whole)
        {
            var row = Enumerable.Range(0, size).Select(i => (byte)i).ToArray();
            foreach (var rule in FixedRules.All.Where(r => r.Param == param))
                (rule.Short ? BitConverter.GetBytes(whole) : BitConverter.GetBytes(number)).CopyTo(row, rule.At);
            return row;
        }
        var er = new Dictionary<string, PARAM>
        {
            ["PlayerCommonParam"] = Plain("PLAYER_COMMON_PARAM_ST", Row(256, "PlayerCommonParam", 1f, 5)),
            ["GameSystemCommonParam"] = Plain("GAME_SYSTEM_COMMON_PARAM_ST", Row(1024, "GameSystemCommonParam", 1f, 5)),
        };
        byte[] player = Row(200, "PlayerCommonParam", 0.5f, 7), game = Row(456, "GameSystemCommonParam", 1f, 0);
        BitConverter.GetBytes(6f).CopyTo(player, 0x8c);
        player[0] = 99; // no rule: stays Elden Ring's
        BND4 Binder(params (string Name, byte[] Bytes)[] files)
        {
            var bnd = new BND4();
            foreach (var (name, bytes) in files)
                bnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, bnd.Files.Count, $@"N:\FDP\data\INTERROOT_win64\param\StayParam\{name}.stayparam", bytes));
            return bnd;
        }
        var ds3 = FixedRules.Files([Binder(("TentativePlayerParam", new byte[200]), ("GameSystemParam", game)), Binder(("TentativePlayerParam", player))]);
        List<string> told = [], notes = [], lines = [];
        for (int build = 0; build < 2; build++)
        {
            told.Clear();
            lines = FixedRules.AddRows(er.GetValueOrDefault, ds3, told, notes);
        }
        Expect(notes.Count == 0 && lines is ["PLAYER_COMMON_PARAM_ST\t0\t900000000\trules of draining and heavy weapons", "GAME_SYSTEM_COMMON_PARAM_ST\t0\t900000000\trules of poise"]
               && lines.All(l => l.Split('\t')[3].Length < 40), "a line for each param, short enough for the DLL: " + string.Join(" | ", lines.Concat(notes)));
        byte[] Bytes(string param, int id) => (byte[])er[param][id]!.Cells[0].Value;
        var run = Bytes("PlayerCommonParam", RunRows.Base);
        Expect(er.Values.All(p => p.Rows.Count == 2) && BitConverter.ToSingle(run, 0x8c) == 6 && BitConverter.ToSingle(run, 0x70) == 0.5f && BitConverter.ToInt16(run, 0x34) == 7
               && run[0] == 0 && run[0x98] == 0x98 && run.Length == 256 && BitConverter.ToSingle(Bytes("PlayerCommonParam", 0), 0x8c) == 1,
            "only the rules' numbers are DS3's, only in the version for a DS3 run, and a game update's file goes before the first one");
        Expect(Bytes("GameSystemCommonParam", RunRows.Base).AsSpan().SequenceEqual(Bytes("GameSystemCommonParam", 0)) && told.Count == 14
               && told.Contains("bleeding drains from enemies 6 (Elden Ring 1)"), "what differs is said: " + string.Join(", ", told));
        Expect(FixedRules.All.GroupBy(r => (r.Param, r.At)).All(g => g.Count() == 1) && FixedRules.All.All(r => !r.What.Contains('\t')), "each number once");

        ds3["GameSystemParam"] = [.. "GAMESYS"u8, .. new byte[449]];
        ds3.Remove("TentativePlayerParam");
        lines = FixedRules.AddRows(er.GetValueOrDefault, ds3, told, notes);
        Expect(lines.Count == 0 && notes.Count == 2 && notes[0].Contains("TentativePlayerParam") && notes[1].Contains("isn't laid out"),
            "a missing file and one of another shape leave Elden Ring's rules and are said: " + string.Join(" | ", notes));
    }
}
