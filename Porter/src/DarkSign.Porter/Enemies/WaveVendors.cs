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
/// </summary>
public static class WaveVendors
{
    public const string FileName = "darksign_wave_vendors.tsv";
    public const string Header = "# name\tmodel\tNpcParam\tThinkParam\tCharaInitParam (Elden Ring's friendly people, for wave survival's vendor; written by DarkSignPorter, enemy port)";

    public static List<string> Lines(EnemyPort.People people)
    {
        var lines = new List<string> { Header };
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
    public static void Write(PorterContext ctx, EnemyPort.People people)
    {
        try
        {
            var lines = Lines(people);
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
