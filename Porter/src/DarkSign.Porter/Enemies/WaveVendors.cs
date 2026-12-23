using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// darksign_wave_vendors.tsv: Elden Ring's friendly people (vanilla placements of the human body c0000 with a talk
/// script), for the test menu's wave survival mode (TestMenu/src/waves.c), which spawns one of them as the vendor
/// between waves when the launcher's vendor is Melina. Humans wear their look through CharaInitParam, which the F1
/// spawn list has no column for, so they get their own list:
/// "name&lt;TAB&gt;model&lt;TAB&gt;NpcParam&lt;TAB&gt;ThinkParam&lt;TAB&gt;CharaInitParam". The Fire Keeper (the default vendor) is a
/// ported DS3 character with a body of her own and comes from the spawn list instead.
/// <para>Melina has a body of her own too (c2180) and is placed by events, not in the maps the people come from, so the
/// table never held her and every run fell back to the Fire Keeper alone ("no Melina", in game 2026-12-22). Such
/// vendors (<see cref="OwnBodies"/>) come from NpcParam: the first row of that name on the people's friendly team, with
/// the think row of the same number, and no look row (CharaInitParam 0).</para>
/// </summary>
public static class WaveVendors
{
    public const string FileName = "darksign_wave_vendors.tsv";
    public const string Header = "# name\tmodel\tNpcParam\tThinkParam\tCharaInitParam (Elden Ring's friendly people, for wave survival's vendor; written by DarkSignPorter, enemy port)";

    /// <summary>Vendors the test menu asks for by name who have a body of their own (TestMenu/src/waves.c find_vendors).</summary>
    public static readonly string[] OwnBodies = ["Melina"];

    public static List<string> Lines(EnemyPort.People people, PARAM? npcParam = null, PARAM? thinkParam = null)
    {
        var lines = new List<string> { Header };
        if (npcParam is not null)
        {
            int team = ChrPort.FriendlyTeam(npcParam);
            foreach (var name in OwnBodies)
                if (npcParam.Rows.Where(r => string.Equals(r.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase))
                        .Where(r => Maps.PeopleArmour.Cell(r, "teamType") == team && thinkParam?[r.ID] is not null && r.ID >= 10_000)
                        .OrderBy(r => r.ID).FirstOrDefault() is { } row)
                    lines.Add(string.Join('\t', name, $"c{row.ID / 10_000:D4}", row.ID, row.ID, 0));
        }
        var seen = new HashSet<int>();
        foreach (var p in people.Friendly)
        {
            if (p.Part is not MSBE.Part.Enemy part || part.CharaInitID <= 0 || !seen.Add(p.NpcParam))
                continue;
            lines.Add(string.Join('\t', p.Name.Replace('\t', ' ').Trim(), p.Model, p.NpcParam, p.ThinkParam, part.CharaInitID));
        }
        return lines;
    }

    /// <summary>A failure only costs wave survival its Melina (the Fire Keeper stands in).</summary>
    public static void Write(PorterContext ctx, EnemyPort.People people, PARAM? npcParam = null, PARAM? thinkParam = null)
    {
        try
        {
            var lines = Lines(people, npcParam, thinkParam);
            File.WriteAllLines(ctx.ModPath(FileName), lines);
            Console.WriteLine($"enemies: wave survival vendors: {lines.Count - 1} friendly Elden Ring people"
                              + (lines.Any(l => l.StartsWith("Melina", StringComparison.OrdinalIgnoreCase)) ? " (Melina among them)" : " (no Melina: the Fire Keeper stands in)"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"enemies: wave survival vendors not written ({ex.Message})");
        }
    }
}
