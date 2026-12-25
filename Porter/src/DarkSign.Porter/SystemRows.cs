namespace DarkSign.Porter;

/// <summary>
/// Rows Elden Ring's program asks for by DS3's numbers. Its system table (GameSystemCommonParam) still names three that only
/// DS3 has, and the code behind them is all there (eldenring.exe 2.7.2), so two miracles work once the rows exist:
/// <list type="bullet">
/// <item><b>Tears of Denial.</b> When a blow takes the last health of someone who carries an effect that waits for 0 health and
/// gives some back, the program puts the system table's effect on them in place of killing them (+0x441620, +0x448bb5,
/// +0x44e8ed: +0x4f7c30, then +0x4f48b0). While an effect of state 283 is on, it takes the miracle off and leaves them 1 health
/// (+0x4003ae). The miracle itself was ported before, but not what ends it: whoever cast it was not killed, was not saved
/// either, and kept it.</item>
/// <item><b>Dead Again.</b> Its effect (state 318) looks for corpses within the table's 10 m and puts the table's second effect on
/// each (state 297); such a corpse fades and leaves one of nine bullets, by one of the caster's numbers in steps of ten (+0x4f3d30).</item>
/// </list>
/// </summary>
public static class SystemRows
{
    /// <summary>The effect state that says "just saved from death" (Tears of Denial).</summary>
    public const int SavedState = 283;

    /// <summary>The state of a corpse that is about to burst, and of the caster of Dead Again.</summary>
    public const int CorpseState = 297, CorpsesState = 318;

    public const string Table = "GameSystemCommonParam";

    // respawnSpecialEffectActiveCheckerSpEffectId, activityOfDeadSpEffect_BulletId, activityOfDeadTargetSearchSpEffect_OnHitSpEffect
    // (Paramdex; the table is longer than its def, but only at the end).
    private const int SavedEffect = 0x9C, CorpseBullet = 0x108, CorpseEffect = 0x12C;

    // The bullet of nine levels, ten numbers apart (+0x4f3ea4).
    private const int BulletLevels = 9, BulletStep = 10;

    /// <summary>Adds the rows the system table names. Returns the line for the build log.</summary>
    public static string Apply(ParamStore er, SpEffectPort? effects, BulletPort? bullets) =>
        Apply(er.FirstRow(Table), (id, at) => effects?.PortAt(id, at) ?? false, (id, at) => bullets?.PortAt(id, at) ?? false);

    internal static string Apply(byte[]? table, Func<int, int, bool> effect, Func<int, int, bool> bullet)
    {
        if (table is null || table.Length < CorpseEffect + 4)
            return $"spells: FAIL Tears of Denial and Dead Again: {Table} has no row to read; Tears of Denial never ends and Dead Again does nothing";
        int Number(int at) => BitConverter.ToInt32(table, at);
        var missing = new List<string>();
        int added = 0;
        void Add(string kind, int id, Func<int, int, bool> port)
        {
            if (id > 0 && port(id, id))
                added++;
            else
                missing.Add($"{kind} {id}");
        }
        Add("effect", Number(SavedEffect), effect);
        Add("effect", Number(CorpseEffect), effect);
        for (int level = 0; level < BulletLevels; level++)
            Add("bullet", Number(CorpseBullet) + level * BulletStep, bullet);
        return $"spells: {(missing.Count > 0 ? "FAIL " : "")}Tears of Denial and Dead Again: {added} of {BulletLevels + 2} rows Elden Ring's own system table names by DS3's numbers" +
               (missing.Count > 0 ? $"; not there: {string.Join(", ", missing)}" : "");
    }

    internal static void SelfTest(Action<bool, string> check)
    {
        var table = new byte[1024];
        void Put(int at, int id) => BitConverter.GetBytes(id).CopyTo(table, at);
        Put(SavedEffect, 103520100);
        Put(CorpseBullet, 13700100);
        Put(CorpseEffect, 103700100);
        var asked = new List<string>();
        bool Port(string kind, int id, int at, bool there)
        {
            asked.Add($"{kind}{id}");
            return id == at && there;
        }
        var all = Apply(table, (id, at) => Port("e", id, at, true), (id, at) => Port("b", id, at, true));
        check(asked.Count == 11 && asked[0] == "e103520100" && asked[1] == "e103700100" && asked[2] == "b13700100" && asked[^1] == "b13700180" && all.Contains("11 of 11") && !all.Contains("FAIL"),
            $"system rows: Tears of Denial's and Dead Again's rows are ported under the numbers the system table names ({all})");
        check(Apply(table, (id, at) => Port("e", id, at, true), (id, at) => Port("b", id, at, id != 13700180)) is var some && some.Contains("FAIL") && some.Contains("bullet 13700180")
              && Apply(null, (_, _) => true, (_, _) => true).Contains("FAIL"), "system rows: a row that can't be made is named, a table that can't be read too");
    }
}
