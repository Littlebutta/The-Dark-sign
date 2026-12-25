using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The name on a boss's health bar goes with him in a randomized world. The bar's line is the arena's (2003[11] Display Boss Health Bar: on, entity,
/// slot, name) and names whoever stood there first, so Pontiff Sulyvahn in Margit's arena was "Margit, the Fell Omen".
/// The build writes every boss's name to <see cref="FileName"/>, read from the scripts and layouts of the arenas of both games.
/// </summary>
public static class BossNames
{
    public const string FileName = "darksign_boss_names.tsv";

    /// <summary>A boss's bar: its NpcName number and which of the bars it is (0 the lowest).</summary>
    public sealed record Bar(int Name, int Slot);

    private static uint U(byte[] data, int at) => at >= 0 && data.Length >= at + 4 ? BitConverter.ToUInt32(data, at) : 0;

    /// <summary>A bar line as one start of its event has it.</summary>
    /// <param name="Who">Where its entity stands: in the line itself or in the start's values. Null when other starts share it.</param>
    /// <param name="Name">Where its name stands, likewise.</param>
    private sealed record Shown(uint Entity, int NameId, int Slot, bool On, (byte[] Data, int At)? Who, (byte[] Data, int At)? Name);

    /// <summary>
    /// The script's bar lines: its own events', once for each start (2000[0]), and those of the events it starts in common_func.emevd
    /// (2000[6], the field bosses' way), whose own lines every map shares.
    /// </summary>
    private static List<Shown> Bars(EMEVD script, EMEVD? common)
    {
        var made = new List<Shown>();
        var starts = script.Events.SelectMany(e => e.Instructions).Where(i => i is { Bank: 2000, ID: 0 or 6 } && i.ArgData.Length >= 8)
            .ToLookup(i => (i.ID == 6, U(i.ArgData, 4)));
        foreach (var (e, shared) in script.Events.Select(e => (e, false)).Concat((common?.Events ?? []).Select(e => (e, true))))
            for (int n = 0; n < e.Instructions.Count; n++)
            {
                var line = e.Instructions[n].ArgData;
                if (e.Instructions[n] is not { Bank: 2003, ID: 11 } || line.Length < 16)
                    continue;
                var taken = e.Parameters.Where(p => p.InstructionIndex == n).ToList();
                var mine = starts[(shared, (uint)e.ID)].ToList();
                if (taken.Count == 0 && !shared)
                {
                    made.Add(new Shown(U(line, 4), BitConverter.ToInt32(line, 12), BitConverter.ToInt16(line, 8), line[0] == 1, (line, 4), (line, 12)));
                    continue;
                }
                foreach (var start in mine)
                {
                    var filled = (byte[])line.Clone();
                    var alone = !shared && mine.Count == 1;
                    (byte[], int)? who = alone ? (line, 4) : null, name = alone ? (line, 12) : null;
                    foreach (var p in taken)
                    {
                        int from = 8 + (int)p.SourceStartByte, to = (int)p.TargetStartByte, count = p.ByteCount;
                        if (from + count > start.ArgData.Length || to + count > filled.Length)
                            continue;
                        Array.Copy(start.ArgData, from, filled, to, count);
                        if (to == 4 && count == 4)
                            who = (start.ArgData, from);
                        if (to == 12 && count == 4)
                            name = (start.ArgData, from);
                    }
                    made.Add(new Shown(U(filled, 4), BitConverter.ToInt32(filled, 12), BitConverter.ToInt16(filled, 8), filled[0] == 1, who, name));
                }
            }
        return made;
    }

    /// <summary>The bars a map's script shows, for the characters its layout has them on.</summary>
    public static Dictionary<(string Model, int NpcParam), Bar> Of(EMEVD script, EMEVD? common, MSBE msb)
    {
        var made = new Dictionary<(string, int), Bar>();
        foreach (var bar in Bars(script, common).Where(b => b.On && b.Entity > 0 && b.NameId > 0))
            foreach (var part in msb.Parts.Enemies.Where(p => p.EntityID == bar.Entity || p.EntityGroupIDs?.Contains(bar.Entity) == true))
                made.TryAdd((part.ModelName, part.NPCParamID), new Bar(bar.NameId, bar.Slot));
        return made;
    }

    public static IEnumerable<string> Lines(IEnumerable<KeyValuePair<(string Model, int NpcParam), Bar>> bars) =>
        new[] { "# model\tNpcParam\tname\tbar (written by DarkSignPorter port-maps; read by rando-apply)" }
            .Concat(bars.OrderBy(b => b.Key.Model, StringComparer.Ordinal).ThenBy(b => b.Key.NpcParam).Select(b => $"{b.Key.Model}\t{b.Key.NpcParam}\t{b.Value.Name}\t{b.Value.Slot}"));

    public static Dictionary<(string Model, int NpcParam), Bar> Parse(IEnumerable<string> lines)
    {
        var made = new Dictionary<(string, int), Bar>();
        static int N(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1;
        foreach (var c in lines.Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')))
            if (c.Length == 4 && N(c[1]) is > 0 and var npc && N(c[2]) is > 0 and var name && N(c[3]) is >= 0 and var slot)
                made.TryAdd((c[0], npc), new Bar(name, slot));
        return made;
    }

    /// <summary>
    /// The build's step: Elden Ring's bars (<see cref="ErBossArenas"/> reads those scripts anyway) and those of the ported DS3 maps, whose scripts
    /// and layouts are in the mod by now.
    /// </summary>
    public static string Write(PorterContext ctx, IReadOnlyDictionary<(string Model, int NpcParam), Bar> er, IEnumerable<MapId> ported)
    {
        EMEVD? Script(string archivePath) => ctx.ModPath(MapPorter.ModParts(archivePath)) is var file && File.Exists(file) ? EMEVD.Read(DCX.Decompress(File.ReadAllBytes(file))) : null;
        var all = new Dictionary<(string, int), Bar>();
        var common = Script(MapEvents.CommonFunc);
        int maps = 0;
        foreach (var map in ported)
        {
            var layout = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(map)));
            if (!File.Exists(layout) || Script(MapEvents.ScriptPath(map)) is not { } script)
                continue;
            maps++;
            foreach (var (who, bar) in Of(script, common, MSBE.Read(DCX.Decompress(File.ReadAllBytes(layout)))))
                all.TryAdd(who, bar);
        }
        int ds3 = all.Count;
        foreach (var (who, bar) in er)
            all.TryAdd(who, bar);
        File.WriteAllLines(ctx.ModPath(FileName), Lines(all));
        return $"boss names: {ds3} of DS3's bosses in {maps} maps and {all.Count - ds3} of Elden Ring's ({FileName}, for randomized worlds)";
    }

    /// <summary>A character's bar: his row's, or his model's when all its bosses go by one name (a boss of the other game's list with another row).</summary>
    public static Bar? Find(Dictionary<(string Model, int NpcParam), Bar> names, string model, int npcParam) =>
        names.TryGetValue((model, npcParam), out var own) ? own
        : names.Where(n => n.Key.Model.Equals(model, StringComparison.OrdinalIgnoreCase)).Select(n => n.Value).ToList() is { Count: > 0 } all && all.All(b => b.Name == all[0].Name) ? all[0] : null;

    /// <summary>
    /// Writes the name into the script's bar lines for this entity: in the line, or in the values its event is started with. Returns how many
    /// say it now; a line other bosses share stays.
    /// </summary>
    /// <param name="shown">Whose health the bar shows, when not the boss's own: DS3 shows Gael's last stage from the first on, which takes his damage.</param>
    public static int Rename(EMEVD script, EMEVD? common, uint boss, int name, uint shown = 0)
    {
        var lines = Bars(script, common).Where(b => b.Entity == boss && b.Name is not null).ToList();
        foreach (var line in lines)
        {
            BitConverter.GetBytes(name).CopyTo(line.Name!.Value.Data, line.Name.Value.At);
            if (shown > 0 && line.Who is { } who)
                BitConverter.GetBytes(shown).CopyTo(who.Data, who.At);
        }
        return lines.Select(l => l.Name).Distinct().Count();
    }
}
