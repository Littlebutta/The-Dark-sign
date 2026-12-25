using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The souls a boss gives. In both games a boss's own row (NpcParam) gives none: the event line that ends the fight, "Handle
/// Boss Defeat" 2003[12] / 2003[74], names the boss's entity, and the program pays GameAreaParam's row of that number
/// (Elden Ring 2.7.2 +0x595a50: bonusSoul_single for the player whose world it is, bonusSoul_multi for a helper, times the
/// souls factor of the character and of what the player wears). Without such a row it pays nothing.
/// <para>Up to 2026-12-25 no build had DS3's rows, so all of DS3's 26 fights ended with 0 souls: Vordt 3,000, the Dancer
/// 60,000, Slave Knight Gael 120,000. Now each DS3 row of a ported map comes along under the entity number its boss has
/// in the ported map.</para>
/// </summary>
public static class BossSouls
{
    public const string ParamName = "GameAreaParam";
    public const string Single = "bonusSoul_single", Multi = "bonusSoul_multi";

    /// <summary>The rest of Elden Ring's row says what a summon sign tells about a boss nearby; these texts are "none"
    /// at -1, the flags and the place at 0 (Elden Ring's own rows 0 and 1).</summary>
    private static readonly string[] NoText = ["foundBossTextId", "notFindBossTextId"];

    /// <summary>One boss's reward: the number its ported fight names it by, and the souls.</summary>
    public sealed record Reward(int Ds3, int Entity, string Name, uint Host, uint Helper);

    /// <summary>DS3's rows of the ported maps. Its other rows are left from Demon's Souls and Dark Souls.</summary>
    public static List<Reward> Rewards(PARAM ds3, IEnumerable<(MapId Ds3, MapId Er)> maps) =>
        maps.SelectMany(m => ds3.Rows.Where(r => r.ID >= m.Ds3.Ds3EntityBase && r.ID < m.Ds3.Ds3EntityBase + 10_000)
                .Select(r => new Reward(r.ID, m.Ds3.MoveEntity(r.ID, m.Er), r.Name ?? "", Souls(r, Single), Souls(r, Multi))))
            .Where(r => r.Host > 0 || r.Helper > 0).DistinctBy(r => r.Entity).OrderBy(r => r.Entity).ToList();

    /// <summary>Writes the rows (an earlier build's replaced).</summary>
    public static void AddRows(PARAM er, IReadOnlyCollection<Reward> rewards)
    {
        var ours = rewards.Select(r => r.Entity).ToHashSet();
        er.Rows.RemoveAll(r => ours.Contains(r.ID));
        foreach (var reward in rewards)
        {
            var row = new PARAM.Row(reward.Entity, $"[DS3] {reward.Name}", er.AppliedParamdef);
            ParamDefaults.Set(row, Single, reward.Host);
            ParamDefaults.Set(row, Multi, reward.Helper);
            foreach (var text in NoText)
                ParamDefaults.Set(row, text, -1);
            er.Rows.Add(row);
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
    }

    /// <summary>The bosses a script's boss lines name whose defeat pays nothing.</summary>
    public static List<int> Unpaid(EMEVD script, PARAM er) =>
        script.Events.SelectMany(e => e.Instructions).Where(i => i is { Bank: 2003, ID: 12 } && i.ArgData.Length >= 4)
            .Select(i => BitConverter.ToInt32(i.ArgData, 0)).Where(id => id > 0 && er[id] is null).Distinct().Order().ToList();

    /// <summary>The port-maps step, after the events step.</summary>
    public static string Apply(PorterContext ctx, IReadOnlyList<MapSlots.Slot> slots)
    {
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3).Get(ParamName) ?? throw new InvalidDataException($"DS3 has no {ParamName}");
        var regulation = ActionButtons.LoadRegulation(ctx);
        var er = regulation.Get(ParamName) ?? throw new InvalidDataException($"Elden Ring has no {ParamName}");
        var maps = slots.Where(s => !s.Probe).Select(s => (s.Ds3, s.Er)).ToList();
        var rewards = Rewards(ds3, maps);
        AddRows(er, rewards);
        regulation.Save(ctx.ModPath("regulation.bin"));

        var unpaid = maps.Select(m => ctx.ModPath(MapPorter.ModParts(MapEvents.ScriptPath(m.Er)))).Where(File.Exists)
            .SelectMany(p => Unpaid(EMEVD.Read(DCX.Decompress(File.ReadAllBytes(p))), er)).Distinct().ToList();
        return $"boss souls: {rewards.Count} of DS3's bosses pay their souls ({string.Join(", ", rewards.Select(r => $"{r.Entity} {r.Name} {r.Host:N0}"))})"
            + (unpaid.Count > 0 ? $"{Environment.NewLine}  FAIL boss souls: no {ParamName} row for the boss lines of {string.Join(", ", unpaid)}; these fights end with 0 souls" : "");
    }

    /// <summary>Paramdex spells the field BonusSoul_single for DS3 and bonusSoul_single for Elden Ring.</summary>
    private static uint Souls(PARAM.Row row, string field) =>
        row.Cells.FirstOrDefault(c => string.Equals(c.Def.InternalName, field, StringComparison.OrdinalIgnoreCase))?.Value is { } v and not byte[]
            ? (uint)Math.Max(0, Convert.ToInt64(v)) : 0;
}
