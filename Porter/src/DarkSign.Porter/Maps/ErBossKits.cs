using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The fights' own scripts of Elden Ring's bosses, for wave survival and randomized worlds, as DS3's bosses bring theirs (<see cref="BossKits"/>).
/// <para>Elden Ring's map scripts run half of many fights too. Godrick reaches for the dragon's head by himself, but 10002811 gives him the
/// arm, its fire and his new moves; Malenia can't die before 15002811 has begun her second half. A copy of them in a wave's roster, or in
/// another arena, had none of that: Godrick stopped at half health with his one arm, and Malenia was half a boss (up to 2026-12-25).</para>
/// <para>Elden Ring numbers a fight's events by its defeated flag: 10000800 has 10002800 to 10002849. The common start (9005800) gives the
/// flags. The rest works as for DS3 (<see cref="BossKits.Build"/>), without a conversion.</para>
/// </summary>
public static class ErBossKits
{
    /// <summary>The start of a boss fight in Elden Ring's common_func: defeated flag, fog wall, area, "fight begun" flag, boss, prompt, first encounter's flag.</summary>
    private const uint BossFight = 9005800;

    // Local numbers of a fight's events: from 2,000 above its defeated flag's, fifty of them.
    private const int EventsAt = 2000, EventsPerFight = 50;

    private static uint U(byte[] d, int at) => at + 4 <= d.Length ? BitConverter.ToUInt32(d, at) : 0;

    /// <summary>The kits of one map's boss rooms, those that have scripts of their own to bring.</summary>
    /// <param name="rooms">Its boss rooms with their names (<see cref="ErBossArenas.Find"/>).</param>
    public static List<BossKits.Kit> Find(MSBE msb, EMEVD script, MapId map, IReadOnlyList<(ErBossArenas.Fight Room, string Name)> rooms, Emedf defs)
    {
        var calls = script.Events.SelectMany(e => e.Instructions).Where(i => i is { Bank: 2000, ID: 6 } && U(i.ArgData, 4) == BossFight)
            .GroupBy(i => U(i.ArgData, 8)).ToDictionary(g => g.Key, g => g.First().ArgData);
        long first = ErBossArenas.EntityBase(map);
        var fights = rooms.Select(r =>
        {
            var call = calls.GetValueOrDefault(r.Room.Defeated) ?? [];
            var next = rooms.Select(o => (long)o.Room.Defeated).Where(d => d > r.Room.Defeated).DefaultIfEmpty(long.MaxValue).Min();
            var to = Math.Min(next, r.Room.Defeated + EventsPerFight) + EventsAt;
            var own = script.Events.Select(e => e.ID).Where(id => id / 10_000 == first / 10_000 && id >= r.Room.Defeated + EventsAt && id < to).Select(id => (uint)id).ToList();
            return new BossArenas.Fight(r.Name, r.Room.Defeated, U(call, 20), U(call, 32), (int)U(call, 16), (int)r.Room.Boss, own, default, "");
        });
        var kits = BossKits.Build(View(msb), script, map, fights, defs, er: true);
        // A stage before the boss's own that the map's other scripts run too can't be fought without its room: Rennala's first, up in the air behind
        // her students' shield (14003801 to 14003894). Her second has always been the one that travels, alone.
        kits.RemoveAll(k => !k.Ends.Contains(k.Boss.Ds3Entity) && ElsewhereToo(script, k));
        return kits;
    }

    /// <summary>
    /// Puts the kits into common_func.emevd beside DS3's (<see cref="BossKits.AddEr"/>) and into the table a randomized world reads (<see cref="ArenaKits"/>).
    /// </summary>
    /// <param name="kits">Each with the layout of its own arena.</param>
    /// <param name="ds3Slots">The maps that hold a DS3 one: their lines in the table stay.</param>
    public static string Write(PorterContext ctx, GameArchives er, IReadOnlyList<(BossKits.Kit Kit, MSBE Layout)> kits, Emedf defs, IReadOnlySet<MapId> ds3Slots)
    {
        var path = ctx.ModPath(MapPorter.ModParts(MapEvents.CommonFunc));
        var (vanilla, compression) = er.ReadWithCompression(MapEvents.CommonFunc);
        var commonFunc = EMEVD.Read(File.Exists(path) ? DCX.Decompress(File.ReadAllBytes(path)) : vanilla);
        var note = BossKits.AddEr(commonFunc, kits.Select(k => k.Kit).ToList(), defs);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, DcxPack.Compress(commonFunc.Write(), compression));

        var table = ctx.ModPath(ArenaKits.FileName);
        var homes = ds3Slots.Select(m => m.ToString()).Append("").ToHashSet();
        var lines = (File.Exists(table) ? File.ReadAllLines(table) : []).Where(l => l.StartsWith('#') || l.Split('\t') is { Length: > 1 } c && homes.Contains(c[1])).ToList();
        lines.AddRange(kits.Select(k => ArenaKits.ErLine(k.Kit, k.Layout)).OfType<string>());
        File.WriteAllLines(table, lines);
        return note;
    }

    private static bool ElsewhereToo(EMEVD script, BossKits.Kit kit)
    {
        var (who, first) = ((uint)kit.Boss.Ds3Entity, kit.Defeated + EventsAt);
        bool OfFight(long id) => id >= first && id < first + EventsPerFight;
        return script.Events.SelectMany(e => e.Instructions.Select(i => (Event: e.ID, Line: i)))
            .Any(x => x.Line is { Bank: 2000, ID: 0 } ? !OfFight(U(x.Line.ArgData, 4)) && Names(x.Line, 8) : x.Line.Bank != 2000 && x.Event != 0 && !OfFight(x.Event) && Names(x.Line, 0));
        bool Names(EMEVD.Instruction i, int from) => Enumerable.Range(0, Math.Max(0, (i.ArgData.Length - from) / 4)).Any(n => U(i.ArgData, from + n * 4) == who);
    }

    /// <summary>An Elden Ring layout's characters with numbers and its regions, in the form DS3's scripts are read with.</summary>
    internal static MSB3 View(MSBE msb)
    {
        var view = new MSB3();
        foreach (var e in msb.Parts.Enemies.Where(e => e.EntityID > 0))
        {
            var part = new MSB3.Part.Enemy { Name = e.Name, ModelName = e.ModelName, EntityID = (int)e.EntityID, NPCParamID = e.NPCParamID, ThinkParamID = e.ThinkParamID, Position = e.Position, Rotation = e.Rotation };
            for (var i = 0; i < Math.Min(part.EntityGroups.Length, e.EntityGroupIDs.Length); i++)
                part.EntityGroups[i] = (int)e.EntityGroupIDs[i];
            view.Parts.Enemies.Add(part);
        }
        // A room's area is often put together from several others (Godrick's, 10002156): each of them under its number.
        var byName = msb.Regions.GetEntries().GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.First());
        IEnumerable<MSBE.Region> Parts(MSBE.Region r) => r.Shape is MSB.Shape.Composite whole
            ? whole.Children.Select(c => byName.GetValueOrDefault(c.RegionName ?? "")).OfType<MSBE.Region>().Where(c => c.Shape is not MSB.Shape.Composite) : [r];
        foreach (var r in msb.Regions.GetEntries().Where(r => r.EntityID > 0))
            foreach (var part in Parts(r).Where(p => p.Shape is MSB.Shape.Box or MSB.Shape.Cylinder or MSB.Shape.Sphere))
                view.Regions.Events.Add(new MSB3.Region.Event { Name = r.Name, EntityID = (int)r.EntityID, Position = part.Position, Rotation = part.Rotation, Shape = part.Shape });
        return view;
    }
}
