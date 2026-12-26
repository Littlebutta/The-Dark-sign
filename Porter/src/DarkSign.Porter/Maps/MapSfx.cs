using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's map effects: the candle flames in Firelink Shrine, the fog banks, light shafts, crows, flies and fires that
/// DS3 places as SFX regions (MSB3 "points" of type SFX: an effect ID, a spot and a shape). Up to 1.0.366 they were
/// left out with the other emitters (<see cref="RegionPort"/>), so Firelink had its torches (objects) but no
/// candle light, and the maps had none of DS3's fog.
///
/// Two processes take part, because the effects are converted with the weapons' effects (port-weapons owns Elden
/// Ring's common effect binder, <see cref="FxrPort"/>) while port-maps writes the map files:
/// <list type="number">
/// <item>port-weapons asks for every effect the ported maps' SFX regions name (<see cref="Wanted"/>), converts them
/// with the rest under 900,000,000 + the DS3 ID, and writes which ones made it to Work\map-sfx.tsv
/// (<see cref="WriteTable"/>).</item>
/// <item>port-maps, after waiting for port-weapons, adds an Elden Ring SFX region for each DS3 one whose effect made
/// it (<see cref="Apply"/>), with DS3's spot, shape, start state and entity ID moved to the slot. An effect that
/// didn't convert leaves its regions out, counted in the report.</item>
/// </list>
/// The common binder is resident, so a map SFX region naming one of its effects should play it; this is unproven
/// in game (2026-11-12).
/// </summary>
public static class MapSfx
{
    public const string TableFile = "map-sfx.tsv";

    /// <summary>Name prefix of the regions this step adds, so a rerun can find and replace them.</summary>
    public const string NamePrefix = "DS3 SFX ";

    /// <summary>The effect IDs the DS3 maps of every slot in use name in their SFX regions.</summary>
    public static SortedSet<int> Wanted(GameArchives ds3, IEnumerable<MapSlots.Slot> slots, List<string>? notes = null)
    {
        var ids = new SortedSet<int>();
        foreach (var ds3Id in slots.Select(s => s.Ds3).Distinct())
        {
            var path = MapPorter.MsbPath(ds3Id);
            if (!ds3.Contains(path))
            {
                notes?.Add($"map effects: {ds3Id} has no map file");
                continue;
            }
            var msb = MSB3.Read(ds3.Read(path));
            var mine = Sources(msb).Select(r => r.EffectID).Where(id => id > 0).ToList();
            ids.UnionWith(mine);
            notes?.Add($"map effects: {ds3Id} has {mine.Count} SFX regions naming {mine.Distinct().Count()} effects");
        }
        return ids;
    }

    /// <summary>Writes DS3 effect ID -> converted ID for the map effects that converted; the rest are listed with why not.</summary>
    public static string WriteTable(PorterContext ctx, IEnumerable<int> wanted, FxrPort.Result effects)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var lines = new List<string> { "ds3_effect\ter_effect\tnote\tlights\tglow\tglow_colour" };
        int ok = 0, missing = 0;
        foreach (var id in wanted.Distinct().Order())
        {
            if (effects.Map(id) is { } er)
            {
                // What the effect does to the light around it, for the lamps at DS3's flames (FlameLights).
                var look = effects.Looks.GetValueOrDefault(id);
                lines.Add($"{id}\t{er}\t\t{look?.Lights}\t{look?.Glow}\t" +
                          (look?.GlowColour is { Length: >= 3 } c ? string.Create(inv, $"{c[0]:0.###},{c[1]:0.###},{c[2]:0.###}") : ""));
                ok++;
            }
            else
            {
                lines.Add($"{id}\t\t{effects.Reasons.GetValueOrDefault(id, "not converted")}");
                missing++;
            }
        }
        File.WriteAllLines(ctx.WorkPath(TableFile), lines);
        return $"map effects: {ok} of {ok + missing} DS3 map effects converted" + (missing == 0 ? "" : $", {missing} not (Work\\{TableFile})");
    }

    /// <summary>Removes the table, so a weapons run that stops before converting effects leaves no stale one behind.</summary>
    public static void ClearTable(PorterContext ctx)
    {
        var path = ctx.WorkPath(TableFile);
        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>DS3 effect ID -> converted ID, from the table port-weapons wrote (empty when there is none).</summary>
    public static Dictionary<int, int> ReadTable(PorterContext ctx)
    {
        var map = new Dictionary<int, int>();
        var path = ctx.WorkPath(TableFile);
        if (!File.Exists(path))
            return map;
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            var cols = line.Split('\t');
            if (cols.Length >= 2 && int.TryParse(cols[0], out var ds3) && int.TryParse(cols[1], out var er))
                map[ds3] = er;
        }
        return map;
    }

    /// <summary>DS3 effect ID -> what it does to the light around it, from the table (empty when the table is from
    /// a build that didn't write it: run port-weapons again).</summary>
    public static Dictionary<int, FxrPort.Look> ReadLooks(PorterContext ctx)
    {
        var looks = new Dictionary<int, FxrPort.Look>();
        var path = ctx.WorkPath(TableFile);
        if (!File.Exists(path))
            return looks;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            var cols = line.Split('\t');
            if (cols.Length < 6 || !int.TryParse(cols[0], out var ds3) || !int.TryParse(cols[3], out var lights) || !int.TryParse(cols[4], out var glow))
                continue;
            var parts = cols[5].Split(',');
            float[]? colour = parts.Length == 3 && parts.All(p => float.TryParse(p, System.Globalization.NumberStyles.Float, inv, out _))
                ? [.. parts.Select(p => float.Parse(p, inv))] : null;
            looks[ds3] = new FxrPort.Look(lights, glow, colour);
        }
        return looks;
    }

    /// <summary>One DS3 region that places an effect: an SFX region, or a WindSFX region (a wind, blowing the way the region
    /// faces). <paramref name="WindArea"/> is null for the first; for the second the name of the region that holds the wind:
    /// a wind area's, or its own.</summary>
    public sealed record Source(string Name, MSB.Shape Shape, System.Numerics.Vector3 Position, System.Numerics.Vector3 Rotation,
        int EntityID, int EffectID, bool StartDisabled, uint MapStudioLayer, string? WindArea = null);

    /// <summary>
    /// The DS3 regions whose effects the port places: every SFX region, and every WindSFX region. DS3 places part of
    /// its weather as WindSFX (an effect plus the wind area that blows it): the Painted World's snow blowing across
    /// its snowfield (845010 "wind_snowfield", 8 boxes 80 to 190 m) is one, read 2026-11-21. Up to 1.0.55x only the
    /// SFX regions were read, so every map's WindSFX effects were left out ("WindSFX x8 left out" in the port log) and
    /// the Painted World looked clear where DS3 has snow drifting. Then, up to 12-24, a WindSFX was placed as a plain Elden
    /// Ring SFX region at DS3's spot and the wind areas were left out: the wind blew only in the box the effect itself has
    /// (50 m for most), whatever box DS3 gives it. Now both are Elden Ring's own regions of the same types, which it uses in
    /// the same way (Stormveil has 12 winds, Leyndell 42 and 9 areas).
    /// </summary>
    public static IEnumerable<Source> Sources(MSB3 ds3)
    {
        foreach (var r in ds3.Regions.SFX)
            yield return new Source(r.Name, r.Shape, r.Position, r.Rotation, r.EntityID, r.EffectID, r.StartDisabled, r.MapStudioLayer);
        foreach (var r in ds3.Regions.WindSFX)
            yield return new Source(r.Name, r.Shape, r.Position, r.Rotation, r.EntityID, r.EffectID, false, r.MapStudioLayer, r.WindAreaName ?? "");
    }

    public sealed record Result(int Added, int Missing, IReadOnlyDictionary<int, int> MissingByEffect, int OtherState = 0, int Winds = 0, int WindAreas = 0);

    /// <summary>
    /// Adds an SFX region to <paramref name="msb"/> for each of the DS3 map's SFX regions whose effect is in
    /// <paramref name="converted"/>, replacing the ones an earlier run added.
    /// <para>
    /// A region of another state of the map is left out, by the rule the parts follow (<see cref="MsbPort.OtherState"/>:
    /// off DS3's layer bit 0). The High Wall keeps a second set of its fog for the eclipse sky ("蝕用": 95 of its 238
    /// SFX regions, on layer bit 10 only, each at the same spot as one of the 103 on every layer but that one), and
    /// DS3 shows one set at a time. Up to 1.0.491 both were placed, so the High Wall's fog banks stood twice in each
    /// other, twice as thick and twice as bright under a lamp (the fog at Vordt's gate, 2026-11-19 playtest).
    /// </para>
    /// </summary>
    public static Result Convert(MSB3 ds3, MSBE msb, MapId ds3Id, MapId erId, IReadOnlyDictionary<int, int> converted)
    {
        uint layers = MapStates.Layers(ds3, ds3Id);
        var states = MapStates.Plan(ds3, ds3Id, erId);
        int otherState = 0;
        msb.Regions.SFX.RemoveAll(r => r.Name.StartsWith(NamePrefix, StringComparison.Ordinal));
        msb.Regions.WindSFX.RemoveAll(r => r.Name.StartsWith(NamePrefix, StringComparison.Ordinal));
        msb.Regions.WindAreas.RemoveAll(r => r.Name.StartsWith(NamePrefix, StringComparison.Ordinal));
        var taken = msb.Regions.GetEntries().Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        int nextRegionId = msb.Regions.GetEntries().Select(r => r.RegionID).DefaultIfEmpty(-1).Max() + 1;
        var missing = new Dictionary<int, int>();
        int added = 0, winds = 0;
        var areas = new Dictionary<string, string>(StringComparer.Ordinal);

        string NameOf(string ds3Name)
        {
            var name = NamePrefix + ds3Name;
            for (int n = 2; !taken.Add(name); n++)
                name = $"{NamePrefix}{ds3Name} ({n})";
            return name;
        }

        // The settings RegionPort gives every region it adds (JortPob's MakePart.Region).
        T Place<T>(T region, string name, MSB.Shape shape, System.Numerics.Vector3 position, System.Numerics.Vector3 rotation, uint entity) where T : MSBE.Region
        {
            (region.Name, region.Shape, region.Position, region.Rotation) = (name, shape.DeepCopy(), position, rotation);
            region.RegionID = nextRegionId++;
            region.MapStudioLayer = 0xFFFFFFFF;
            region.MapID = -1;
            region.UnkE08 = 255;
            region.UnkS04 = 0;
            region.UnkS0C = -1;
            region.EntityID = entity;
            return region;
        }

        foreach (var src in Sources(ds3))
        {
            if (MapStates.LeftOut(src.MapStudioLayer, layers))
            {
                otherState++;
                continue;
            }
            if (!converted.TryGetValue(src.EffectID, out var effect))
            {
                missing[src.EffectID] = missing.GetValueOrDefault(src.EffectID) + 1;
                continue;
            }
            var name = NameOf(src.Name);
            uint entity = MapStates.EntityFor(states, MapStates.Kind.Sfx, src.Name, src.EntityID > 0 ? (uint)ds3Id.MoveEntity(src.EntityID, erId) : 0);
            if (src.WindArea is null)
                msb.Regions.SFX.Add(Place(new MSBE.Region.SFX { EffectID = effect, StartDisabled = src.StartDisabled ? 1 : 0 },
                    name, src.Shape, src.Position, src.Rotation, entity));
            else
            {
                // The box the wind blows in: a wind area's (each written once, though several winds may name it), else its own.
                var area = name;
                if (src.WindArea != src.Name && ds3.Regions.WindAreas.FirstOrDefault(a => a.Name == src.WindArea) is { } box
                    && !areas.TryGetValue(box.Name, out area!))
                {
                    areas[box.Name] = area = NameOf(box.Name);
                    msb.Regions.WindAreas.Add(Place(new MSBE.Region.WindArea(), area, box.Shape, box.Position, box.Rotation, 0));
                }
                msb.Regions.WindSFX.Add(Place(new MSBE.Region.WindSFX { EffectID = effect, WindAreaName = area, UnkT08 = -1 },
                    name, src.Shape, src.Position, src.Rotation, entity));
                winds++;
            }
            added++;
        }
        return new Result(added, missing.Values.Sum(), missing, otherState, winds, areas.Count);
    }

    /// <summary>The port-maps step: rewrites each ported slot's map file with its DS3 map effects.</summary>
    public static string Apply(PorterContext ctx, GameArchives ds3, IEnumerable<MapSlots.Slot> slots)
    {
        var converted = ReadTable(ctx);
        if (converted.Count == 0)
            return $"map effects: none added (port-weapons wrote no converted map effects to Work\\{TableFile})";
        var lines = new List<string>();
        foreach (var slot in slots)
        {
            var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(slot.Er)));
            if (!File.Exists(path))
                continue;
            var ds3Msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(slot.Ds3)));
            var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
            var result = Convert(ds3Msb, msb, slot.Ds3, slot.Er, converted);
            File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
            lines.Add($"map effects: {slot.Ds3} -> {slot.Er}: {result.Added} SFX regions added" +
                      (result.Winds == 0 ? "" : $" ({result.Winds} of them winds, {result.WindAreas} with a box of their own beside them)") +
                      (result.OtherState == 0 ? "" : $", {result.OtherState} on no layer of a state DS3's scripts put the map in left out") +
                      (result.Missing == 0 ? "" : $", {result.Missing} left out (effects not converted: " +
                          string.Join(", ", result.MissingByEffect.OrderByDescending(k => k.Value).Take(12).Select(k => $"{k.Key} x{k.Value}")) + ")"));
        }
        return string.Join(Environment.NewLine, lines);
    }
}
