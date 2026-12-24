using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3 objects that a map script moves into another pose, drawn here as posed copies swapped in by script.
///
/// DS3's cut rope bridges (Ariandel's o459001, the Catacombs' o389041 down to Smouldering Lake) are skinned models
/// of 300-500 bones. The map file stands each in its intact pose (MSB animation 0), and the bridge's event, once the
/// anchor is cut, plays the fall ("Force Animation Playback" 1) and leaves it hanging ("Force Animation Playback" or
/// "Reproduce Object Animation" 2, the line a reload runs), then turns on the ladder that hangs with it. Ported
/// objects are drawn on map piece materials, which don't skin, so a skinned object only shows in poses baked into
/// copies of its model (<see cref="ObjectPoses"/>): the bridges stood intact for ever, and the scripts' animation
/// lines did nothing.
///
/// So each pose a script asks of a posed object part gets its own baked copy, placed beside the part with a new
/// entity and an entity group per part holding all of its copies; the map's constructor turns the copies off. Each
/// script line that asks for a pose becomes "Initialize Event" of a small generated event that turns the part and
/// its copies off and the copy of that pose on (or the part back on for its own pose). The fall itself is not
/// animated: the bridge goes from intact to hanging at once. Lines whose entity or animation come from their
/// event's parameters are left as they were.
///
/// New entities and events take map-local numbers from <see cref="FirstLocal"/> up that the DS3 map uses for nothing,
/// below the music zones (<see cref="MapMusic.ZoneLocal"/>); the groups take theirs from <see cref="EntityGroups.FirstPose"/>
/// up, because Elden Ring only takes a number for a group when its thousands digit is 5, 6 or 7. Up to 2026-12-24 they
/// were numbered with the entities, so no line hid a copy and the hanging bridges hung beside the intact ones.
/// </summary>
public static class ScriptPoses
{
    public const int FirstLocal = 9600, LastLocal = 9699;

    /// <summary>A posed copy of one object part: its DS3 part, model and entity, the pose, and its new entity and group (map-local).</summary>
    public sealed record Copy(string PartName, string Model, int Ds3Entity, int Anim, int Local, int GroupLocal);

    /// <summary>One part's change when a pose is asked: turn off its copies (group), then the copy on, or the part back on (copy null).</summary>
    public sealed record Step(int Ds3PartEntity, int GroupLocal, int? CopyLocal);

    /// <summary>The generated event (map-local number) that a line asking entity <c>Target</c> for pose <c>Anim</c> starts.</summary>
    public sealed record Site(int Target, int Anim, int EventLocal, IReadOnlyList<Step> Steps);

    public sealed record Plan(IReadOnlyList<Copy> Copies, IReadOnlyDictionary<(int Target, int Anim), Site> Sites, IReadOnlyList<string> Notes)
    {
        public static readonly Plan Empty = new([], new Dictionary<(int, int), Site>(), []);
        public IEnumerable<int> GroupLocals => Copies.Select(c => c.GroupLocal).Distinct();
    }

    /// <summary>"Force Animation Playback" (2003[18]) and "Reproduce Object Animation" (2005[07]): entity, then animation.</summary>
    public static bool IsPoseLine(EMEVD.Instruction ins) => ins.ArgData.Length >= 8 && (ins.Bank == 2003 && ins.ID == 18 || ins.Bank == 2005 && ins.ID == 7);

    public static Plan Make(MSB3 msb, EMEVD script, MapId ds3Id)
    {
        var notes = new List<string>();
        // Every (entity, animation) a line writes out.
        var asked = new List<(int Target, int Anim)>();
        foreach (var e in script.Events)
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (!IsPoseLine(ins) || e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte < 8))
                    continue;
                int target = BitConverter.ToInt32(ins.ArgData, 0), anim = BitConverter.ToInt32(ins.ArgData, 4);
                if (target > 0 && anim >= 0 && !asked.Contains((target, anim)))
                    asked.Add((target, anim));
            }
        List<MSB3.Part.Object> Members(int target) => msb.Parts.Objects
            .Where(o => o.EntityID > 0 && ObjectPoses.PoseOf(o) >= 0 && !string.IsNullOrWhiteSpace(o.ModelName)
                        && (o.EntityID == target || o.EntityGroups.Contains(target)))
            .ToList();

        var used = UsedLocals(msb, script, ds3Id);
        int next = FirstLocal, nextGroup = EntityGroups.FirstPose;
        int? Take()
        {
            while (next <= LastLocal && used.Contains(next))
                next++;
            return next <= LastLocal ? next++ : null;
        }
        int? TakeGroup()
        {
            while (nextGroup <= EntityGroups.LastPose && used.Contains(nextGroup))
                nextGroup++;
            return nextGroup <= EntityGroups.LastPose ? nextGroup++ : null;
        }

        var copies = new List<Copy>();
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        bool full = false;
        foreach (var (target, anim) in asked)
            foreach (var part in Members(target))
            {
                if (anim == ObjectPoses.PoseOf(part) || copies.Any(c => c.PartName == part.Name && c.Anim == anim))
                    continue;
                if (!groups.TryGetValue(part.Name, out var group))
                {
                    if (TakeGroup() is not { } g)
                    {
                        full = true;
                        continue;
                    }
                    groups[part.Name] = group = g;
                }
                if (Take() is not { } local)
                {
                    full = true;
                    continue;
                }
                copies.Add(new Copy(part.Name, part.ModelName.ToLowerInvariant(), part.EntityID, anim, local, group));
            }

        var sites = new Dictionary<(int, int), Site>();
        foreach (var (target, anim) in asked)
        {
            var steps = new List<Step>();
            foreach (var part in Members(target))
            {
                if (!groups.TryGetValue(part.Name, out var group))
                    continue;
                var copy = copies.FirstOrDefault(c => c.PartName == part.Name && c.Anim == anim);
                if (copy is null && anim != ObjectPoses.PoseOf(part))
                    continue; // a pose with no copy (the numbers ran out): leave this part as it is
                steps.Add(new Step(part.EntityID, group, copy?.Local));
            }
            if (steps.Count == 0)
                continue;
            if (Take() is not { } eventLocal)
            {
                full = true;
                continue;
            }
            sites[(target, anim)] = new Site(target, anim, eventLocal, steps);
        }
        if (full)
            notes.Add($"script poses: map-local numbers {FirstLocal}-{LastLocal} (groups {EntityGroups.FirstPose}-{EntityGroups.LastPose}) ran out; some poses are left as they were");
        return new Plan(copies, sites, notes);
    }

    /// <summary>The map-local numbers the DS3 map already uses: entities and groups of parts, regions and events, and event IDs.</summary>
    private static HashSet<int> UsedLocals(MSB3 msb, EMEVD script, MapId ds3Id)
    {
        var used = new HashSet<int>();
        void Add(long id)
        {
            foreach (var b in new long[] { ds3Id.Ds3EntityBase, ds3Id.Ds3FlagBase })
                if (id >= b && id < b + 10_000)
                    used.Add((int)(id - b));
        }
        foreach (var p in msb.Parts.GetEntries())
        {
            Add(p.EntityID);
            if (p.GetType().GetProperty("EntityGroups")?.GetValue(p) is int[] g)
                foreach (var x in g)
                    Add(x);
        }
        foreach (var r in msb.Regions.GetEntries())
            Add(r.EntityID);
        foreach (var e in msb.Events.GetEntries())
            Add(e.EntityID);
        foreach (var e in script.Events)
            Add(e.ID);
        return used;
    }

    /// <summary>
    /// The Elden Ring event of each site, and the constructor lines that turn every copy off: "Change Asset Enable
    /// State" (2005[03]: entity, state) on the moved entities.
    /// </summary>
    public static (List<EMEVD.Event> Events, List<EMEVD.Instruction> ConstructorLines) Build(Plan plan, MapId ds3Id, MapId erId)
    {
        int Er(int local) => erId.EntityBase + local;
        int Part(int ds3Entity) => ds3Id.MoveEntity(ds3Entity, erId);
        var events = new List<EMEVD.Event>();
        foreach (var site in plan.Sites.Values.OrderBy(s => s.EventLocal))
        {
            var e = new EMEVD.Event(Er(site.EventLocal), EMEVD.Event.RestBehaviorType.Default);
            foreach (var step in site.Steps)
            {
                e.Instructions.Add(Enable(Er(step.GroupLocal), false));
                if (step.CopyLocal is { } copy)
                {
                    e.Instructions.Add(Enable(Part(step.Ds3PartEntity), false));
                    e.Instructions.Add(Enable(Er(copy), true));
                }
                else
                    e.Instructions.Add(Enable(Part(step.Ds3PartEntity), true));
            }
            events.Add(e);
        }
        return (events, plan.GroupLocals.Select(g => Enable(Er(g), false)).ToList());
    }

    public static EMEVD.Instruction Enable(int entity, bool on) =>
        new(2005, 3, [.. BitConverter.GetBytes(entity), (byte)(on ? 1 : 0), 0, 0, 0]);

    /// <summary>Elden Ring's "Initialize Event" (2000[00]: slot, event, one parameter) of a site's event.</summary>
    public static EMEVD.Instruction Start(int erEvent) =>
        new(2000, 0, [.. BitConverter.GetBytes(0), .. BitConverter.GetBytes(erEvent), .. BitConverter.GetBytes(0)]);
}
