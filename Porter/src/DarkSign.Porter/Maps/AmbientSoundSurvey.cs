using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// ambient-sound-survey [er maps...]: how each game plays its maps' ambient sounds (wind, water, creaks), read from the
/// game files, so the ambient sound port  rests on what the files hold.
/// <list type="bullet">
/// <item>Elden Ring: every Sound region (MSBE point type Sound) of the given maps by sound type, and for its sound the
/// event Play_&lt;letter&gt;&lt;ID&gt; under every sound type letter, with the banks the game's sound index lists it in
/// (bank names by FNV-1 of every .bnk name in the archive list). This tells which letter a Sound region's type plays
/// and which bank a map's ambient sounds come from (cs_mAA, cs_mAA_BBB or another).</item>
/// <item>DS3: every ported map's Sound regions by type, shape and size, and whether DS3's event files have the
/// event a&lt;ID&gt; (its loop mode and maximum distance).</item>
/// </list>
/// Writes Work\logs\ambient-sound-survey-*.txt. Reads only.
/// </summary>
public static class AmbientSoundSurvey
{
    private const string Letters = "acfopsmvxbgiyzed";

    public static int Run(PorterContext ctx, IReadOnlyList<string> args)
    {
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        var erMaps = args.Count > 0 ? args.ToList()
            : ["m10_00_00_00", "m11_00_00_00", "m11_05_00_00", "m11_10_00_00", "m12_03_00_00", "m14_00_00_00", "m16_00_00_00",
               "m34_10_00_00", "m35_00_00_00", "m45_00_00_00", "m45_01_00_00", "m19_00_00_00", "m11_70_00_00", "m19_70_00_00", "m38_10_00_00"];
        var r = new StringBuilder();
        void Section(string title, Func<IEnumerable<string>> lines)
        {
            r.AppendLine($"--- {title}");
            try
            {
                foreach (var line in lines())
                    r.AppendLine("  " + line);
            }
            catch (Exception ex)
            {
                r.AppendLine($"  error: {ex.GetType().Name}: {ex.Message}");
            }
        }

        SoundIndex? index = er.Contains(SoundIndex.ArchivePath) ? SoundIndex.Read(er.Read(SoundIndex.ArchivePath)) : null;
        var bankNames = er.Entries.Where(e => e.Path is not null && e.Path.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Path!).GroupBy(p => FxSoundExplore.Fnv1(Path.GetFileNameWithoutExtension(p)))
            .ToDictionary(g => g.Key, g => string.Join("|", g));
        string Bank(uint id) => bankNames.TryGetValue(id, out var n) ? n : id.ToString();

        Section("ER map-named banks", () => bankNames.Values.Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, @"/(cs_)?s?m\d\d")).Order()
            .Select(n => n + (index is null ? "" : $" listed {index.HasBank(FxSoundExplore.Fnv1(Path.GetFileNameWithoutExtension(n.Split('|')[0])))}")));
        foreach (var map in erMaps)
            Section($"ER {map}", () => ErMap(er, map, index, Bank));

        var events = SoundPort.Ds3Events(ctx, ds3);
        foreach (var slot in MapSlots.All.DistinctBy(s => s.Ds3))
            Section($"DS3 {slot.Ds3} ({slot.Name}) -> {slot.Er}", () => Ds3Map(ds3, slot.Ds3, events));

        var log = ctx.WorkPath("logs", $"ambient-sound-survey-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        File.WriteAllText(log, r.ToString());
        Console.WriteLine(r.ToString());
        Console.WriteLine($"report written to {log}");
        return 0;
    }

    private static IEnumerable<string> ErMap(GameArchives er, string map, SoundIndex? index, Func<uint, string> bank)
    {
        var path = $"/map/mapstudio/{map}.msb.dcx";
        if (!er.Contains(path))
        {
            yield return "no " + path;
            yield break;
        }
        var msb = MSBE.Read(er.Read(path));
        var sounds = msb.Regions.Sounds;
        yield return $"{sounds.Count} Sound regions; by type: " + string.Join(", ", sounds.GroupBy(s => s.SoundType).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}: {g.Count()} ({g.Select(s => s.SoundID).Distinct().Count()} ids, shapes {string.Join("/", g.GroupBy(s => s.Shape.GetType().Name).Select(x => $"{x.Key} {x.Count()}"))}, children {g.Count(s => s.ChildRegionNames.Any(c => !string.IsNullOrEmpty(c)))}, T49 {g.Count(s => s.UnkT49)})"));
        yield return $"other sound-ish regions: SoundRegion {msb.Regions.SoundRegions.Count}, " +
                     $"EnvironmentMapEffectBox {msb.Regions.EnvironmentMapEffectBoxes.Count}, WindArea {msb.Regions.WindAreas.Count}";
        foreach (var g in sounds.GroupBy(s => s.SoundType).OrderBy(g => g.Key))
            foreach (var s in g.DistinctBy(s => s.SoundID).Take(6))
            {
                var hits = new List<string>();
                if (index is not null)
                    foreach (var letter in Letters)
                        foreach (var (b, loops) in index.BanksListing(FxSoundExplore.Fnv1($"Play_{letter}{s.SoundID:D9}")))
                            hits.Add($"{letter}:{bank(b)}{(loops ? " loop" : "")}");
                yield return $"type {s.SoundType} id {s.SoundID} '{s.Name}' {s.Shape.GetType().Name} {Size(s.Shape)} entity {s.EntityID} -> {(hits.Count == 0 ? "no listed Play_ event" : string.Join(", ", hits))}";
            }
        foreach (var s in msb.Regions.SoundRegions.Take(3))
            yield return $"SoundRegion '{s.Name}' {s.Shape.GetType().Name} {Size(s.Shape)}";
    }

    private static IEnumerable<string> Ds3Map(GameArchives ds3, MapId id, Dictionary<string, (Fev.Event Event, string Fsb)> events)
    {
        var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(id)));
        var sounds = msb.Regions.Sounds;
        yield return $"{sounds.Count} Sound regions; by type: " + string.Join(", ", sounds.GroupBy(s => s.SoundType).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}: {g.Count()} ({g.Select(s => s.SoundID).Distinct().Count()} ids, shapes {string.Join("/", g.GroupBy(s => s.Shape.GetType().Name).Select(x => $"{x.Key} {x.Count()}"))})"));
        foreach (var s in sounds.Where(s => s.SoundType == MSB3.Region.Sound.SndType.Environment).DistinctBy(s => s.SoundID).Take(40))
        {
            var name = $"a{s.SoundID:D9}";
            var ev = events.TryGetValue(name, out var e) ? $"{e.Fsb}: {e.Event.Layers.Count} layers, loops {e.Event.Layers.Any(l => l.Loops)}, max {e.Event.MaxDistance:0} m, waves {string.Join(" ", e.Event.Layers.SelectMany(l => l.Waves).Select(Fev.SampleName).Take(3))}" : "no event";
            int uses = sounds.Count(x => x.SoundID == s.SoundID);
            yield return $"{name} x{uses} '{s.Name}' {s.Shape.GetType().Name} {Size(s.Shape)} children {s.ChildRegionNames.Count(c => !string.IsNullOrEmpty(c))} -> {ev}";
        }
    }

    private static string Size(MSB.Shape shape) => shape switch
    {
        MSB.Shape.Sphere s => $"r{s.Radius:0.#}",
        MSB.Shape.Cylinder c => $"r{c.Radius:0.#} h{c.Height:0.#}",
        MSB.Shape.Box b => $"{b.Width:0.#}x{b.Height:0.#}x{b.Depth:0.#}",
        _ => "",
    };
}
