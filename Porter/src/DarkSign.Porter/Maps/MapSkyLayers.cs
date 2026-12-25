using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The see-through layers of a DS3 sky, in a model of their own that Elden Ring draws just after the sky.
/// <para>
/// <b>What was wrong (seen 2026-12-24 on the c2-N shots):</b> Firelink's sky ended in a hard straight edge with a flat pale
/// square under it. DS3 lays a ring of see-through cloud over that edge: its frame draws the opaque band, then the dome, and
/// the ring last. In Elden Ring the ring was not to be seen, and an offline drawing of the sky without it is the shot, edge
/// for edge.
/// </para>
/// <para>
/// <b>Why.</b> Inside one model Elden Ring draws DS3's two-layer dome shader (<see cref="MapSkyDomes"/>) over the
/// see-through surfaces, wherever they stand in the file: Firelink's ring comes before its dome, the Undead Settlement's
/// fog copy (<see cref="MapFarFog"/>) after it, and neither shows. The copy would give that sky three times the blue the
/// shot has. Between models the row decides (<see cref="MapSkyDraw"/>): the Ringed City's cloud cards (m900011) lie over
/// the two-layer dome of m900001, whose row is one kilometre farther out.
/// </para>
/// <para>
/// <b>Now:</b> the see-through layers of such a dome (<see cref="Needed"/>), its fog copies included, go into a model of
/// their own (<see cref="TakeOut"/>), placed wherever the dome is placed, on the row half a kilometre nearer
/// (<see cref="MapSkyDraw.LayerRowFor"/>). What turns the dome on and off, turns the layers on and off with it
/// (<see cref="With(MapId, IReadOnlyList{MapStates.Toggle})"/>). Skies with one opaque layer, drawn first, stay whole: the
/// High Wall's and Lothric Castle's clouds show as they are.
/// </para>
/// <para>
/// <b>Skies that are objects</b> (the eclipse's o008960, the Profaned Capital's o008961, Archdragon Peak's o328000 and
/// o328120, those of Gael's fight) get an asset of their own for the layers (<see cref="ObjectPort.ConvertSkyLayers"/>),
/// with the object's nodes and animation, so the layers of a sky that turns turn with it. A copy keeps its sky's
/// entity groups, by which Gael's script switches his skies. Archdragon Peak's switches o328000 by its own number: sky
/// and layers get a group for it, and the script's lines name that (<see cref="SwitchTogether"/>).
/// </para>
/// </summary>
public static class MapSkyLayers
{
    /// <summary>The first model number of the layers' models. DS3 has none from 997000 to 997999.</summary>
    public const int FirstModel = 997000;

    /// <summary>Where the layers' own entity numbers start, counted down: below the script pose copies', above any <see cref="MapStates.Plan"/> gives.</summary>
    private const int LastLocal = MapStates.LastNewLocal - 1;

    private static readonly object Lock = new();
    private static readonly Dictionary<MapId, SortedDictionary<string, string>> Models = [];
    private static readonly Dictionary<MapId, Dictionary<uint, List<uint>>> Twins = [];
    private static readonly Dictionary<MapId, Dictionary<uint, uint>> Groups = [];

    public static void Clear()
    {
        lock (Lock)
        {
            Models.Clear();
            Twins.Clear();
            Groups.Clear();
        }
    }

    /// <summary>The template kinds of the surfaces a sky shows through.</summary>
    public static bool SeeThrough(string kind) => kind is "nolight-blend" or "nolight-add" or "nolight-opacity" or MapFarFog.TakeOffKind;

    /// <summary>
    /// Whether a sky's see-through layers would be lost under its opaque ones, by the kinds of its meshes in file order: it
    /// has a two-layer dome, or an opaque layer after a see-through one (the Kiln's m902000).
    /// </summary>
    public static bool Needed(IReadOnlyList<string> kinds)
    {
        int first = kinds.ToList().FindIndex(SeeThrough);
        return first >= 0 && (kinds.Contains(MapSkyDomes.Kind) || kinds.Skip(first).Any(k => !SeeThrough(k)));
    }

    /// <summary>
    /// Takes the see-through meshes out of a converted sky and returns them as a model of their own, or null when the sky
    /// needs none (<see cref="Needed"/>). Both keep the whole sky's box.
    /// </summary>
    /// <param name="kindOf">The template kind a converted mesh was written with.</param>
    public static FLVER2? TakeOut(FLVER2 sky, Func<FLVER2.Mesh, string> kindOf)
    {
        if (!Needed(sky.Meshes.Select(kindOf).ToList()))
            return null;
        var layers = FLVER2.Read(sky.Write());
        Part(layers, kindOf, layers: true);
        Part(sky, kindOf, layers: false);
        return layers;
    }

    /// <summary>
    /// Leaves only the see-through meshes of a converted sky (<paramref name="layers"/>), or only the others. Returns
    /// false, with nothing changed, when the sky can stay whole (<see cref="Needed"/>).
    /// </summary>
    public static bool Part(FLVER2 sky, Func<FLVER2.Mesh, string> kindOf, bool layers)
    {
        if (!Needed(sky.Meshes.Select(kindOf).ToList()))
            return false;
        Keep(sky, m => SeeThrough(kindOf(m)) == layers);
        return true;
    }

    private static void Keep(FLVER2 flver, Func<FLVER2.Mesh, bool> keep)
    {
        flver.Meshes.RemoveAll(m => !keep(m));
        var used = flver.Meshes.Select(m => m.MaterialIndex).Distinct().Order().ToList();
        flver.Materials = used.Select(i => flver.Materials[i]).ToList();
        foreach (var mesh in flver.Meshes)
            mesh.MaterialIndex = used.IndexOf(mesh.MaterialIndex);
        FlverMaterialNumbers.Apply(flver);
    }

    /// <summary>Numbers the layers' models of a map, by the sky they belong to, for <see cref="Place"/>.</summary>
    public static IReadOnlyDictionary<string, string> Number(MapId er, IEnumerable<string> skies)
    {
        var numbers = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sky in skies.Order(StringComparer.OrdinalIgnoreCase))
            numbers[sky] = $"{FirstModel + numbers.Count:000000}";
        lock (Lock)
            Models[er] = numbers;
        return numbers;
    }

    /// <summary>The layers' models of a map by their sky's number; empty for a map with none.</summary>
    public static IReadOnlyDictionary<string, string> Of(MapId er)
    {
        lock (Lock)
            return Models.TryGetValue(er, out var numbers) ? numbers : new SortedDictionary<string, string>();
    }

    /// <summary>
    /// Places the layers beside every part of their sky, as copies of it: same place, same display groups, the row half a
    /// kilometre nearer, and an entity number of their own when the sky has one. Run once the layout is final, so a copy has
    /// all its sky has. Returns the parts placed, for the log.
    /// </summary>
    /// <param name="assets">The layers' assets by their sky's (<see cref="ObjectPort.ConvertSkyLayers"/>).</param>
    public static List<string> Place(MSBE msb, MapId er, IReadOnlyDictionary<string, string>? assets = null)
    {
        var numbers = Of(er);
        var placed = new List<string>();
        var twins = new Dictionary<uint, List<uint>>();
        var used = msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => r.EntityID)).ToHashSet();
        int next = LastLocal;
        // An entity number of its own for a copy whose sky has one.
        string Entity(MSBE.Part sky, MSBE.Part layers)
        {
            if (sky.EntityID is 0 or uint.MaxValue)
                return "";
            while (used.Contains((uint)(er.EntityBase + next)))
                next--;
            layers.EntityID = (uint)(er.EntityBase + next);
            used.Add(layers.EntityID);
            if (!twins.TryGetValue(sky.EntityID, out var ids))
                twins[sky.EntityID] = ids = [];
            ids.Add(layers.EntityID);
            return $", entity {layers.EntityID} with {sky.EntityID}";
        }
        foreach (var sky in msb.Parts.MapPieces.ToList())
        {
            if (!numbers.TryGetValue(MapPorter.ModelNumber(sky.ModelName), out var number))
                continue;
            var layers = (MSBE.Part.MapPiece)sky.DeepCopy();
            layers.ModelName = "m" + number;
            layers.Name = layers.ModelName + sky.Name[sky.ModelName.Length..];
            layers.PartsDrawParamID = MapSkyDraw.LayerRowFor(sky.PartsDrawParamID);
            var entity = Entity(sky, layers);
            msb.Parts.MapPieces.Add(layers);
            MsbPort.AddModel(msb.Models.MapPieces, layers.ModelName, msb.Models.MapPieces.FirstOrDefault(m => m.Name == sky.ModelName), er);
            placed.Add($"{layers.Name} over {sky.Name} (row {layers.PartsDrawParamID}{entity})");
        }
        var groups = new Dictionary<uint, uint>();
        var usedGroups = msb.Parts.GetEntries().SelectMany(p => p.EntityGroupIDs ?? []).ToHashSet();
        uint group = (uint)(er.EntityBase + EntityGroups.FirstSky), lastGroup = (uint)(er.EntityBase + EntityGroups.LastSky);
        foreach (var sky in msb.Parts.Assets.ToList())
        {
            if (assets?.TryGetValue(sky.ModelName, out var model) != true || model is null)
                continue;
            // A group both are in, for the script lines that switch the sky by its own number (SwitchTogether).
            int slot = sky.EntityID is 0 or uint.MaxValue ? -1 : Array.IndexOf(sky.EntityGroupIDs, 0u);
            while (group <= lastGroup && (used.Contains(group) || usedGroups.Contains(group)))
                group++;
            var grouped = "";
            if (slot >= 0 && group <= lastGroup)
            {
                sky.EntityGroupIDs[slot] = groups[sky.EntityID] = group;
                grouped = $", both in group {group++}";
            }
            var layers = (MSBE.Part.Asset)sky.DeepCopy();
            layers.ModelName = model;
            int instance = sky.InstanceID;
            while (msb.Parts.Assets.Any(a => a.Name == $"{model}_{instance:D4}"))
                instance++;
            layers.InstanceID = instance;
            layers.Name = $"{model}_{instance:D4}";
            layers.UnkT54PartName = layers.Name;
            for (int i = 0; i < layers.UnkPartNames.Length; i++)
                if (layers.UnkPartNames[i] == sky.Name)
                    layers.UnkPartNames[i] = layers.Name;
            var entity = Entity(sky, layers);
            msb.Parts.Assets.Add(layers);
            if (msb.Models.Assets.All(m => m.Name != model))
                msb.Models.Assets.Add(new MSBE.Model.Asset { Name = model, SibPath = $@"N:\GR\data\Asset\Environment\geometry\{model[..6]}\{model}\sib\{model}.sib" });
            placed.Add($"{layers.Name} over {sky.Name}" + (entity.Length > 0 ? $" ({entity[2..]}{grouped})" : ""));
        }
        lock (Lock)
        {
            Twins[er] = twins;
            Groups[er] = groups;
        }
        return placed;
    }

    /// <summary>
    /// Makes a map script's lines that switch a sky by its own entity number ("Change Asset Enable State", 2005[03]) name
    /// the group it shares with its layers (<see cref="Place"/>). Lines whose entity comes from their event's
    /// parameters are left as they are: DS3 has none for a sky. Returns how many lines changed.
    /// </summary>
    public static int SwitchTogether(EMEVD script, MapId er)
    {
        Dictionary<uint, uint>? groups;
        lock (Lock)
            if (!Groups.TryGetValue(er, out groups) || groups.Count == 0)
                return 0;
        int changed = 0;
        foreach (var e in script.Events)
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins is not { Bank: 2005, ID: 3 } || ins.ArgData.Length < 5 || e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte < 4)
                    || !groups.TryGetValue(BitConverter.ToUInt32(ins.ArgData, 0), out var group))
                    continue;
                BitConverter.GetBytes(group).CopyTo(ins.ArgData, 0);
                changed++;
            }
        return changed;
    }

    /// <summary>These entity numbers and those of the layers that go with them.</summary>
    public static List<uint> With(MapId er, IReadOnlyList<uint> parts)
    {
        lock (Lock)
            return Twins.TryGetValue(er, out var twins) ? [.. parts, .. parts.SelectMany(p => twins.GetValueOrDefault(p, []))] : [.. parts];
    }

    /// <summary>A map's switching parts and the layers that switch with them.</summary>
    public static IReadOnlyList<MapStates.Toggle> With(MapId er, IReadOnlyList<MapStates.Toggle> plan)
    {
        lock (Lock)
            return Twins.TryGetValue(er, out var twins) && twins.Count > 0
                ? [.. plan, .. plan.Where(t => t.Kind is MapStates.Kind.MapPiece or MapStates.Kind.Asset).SelectMany(t => twins.GetValueOrDefault(t.Entity, []).Select(id => t with { Entity = id }))]
                : plan;
    }
}
