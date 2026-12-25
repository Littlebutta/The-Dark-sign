using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The places a DS3 boss jumps between while it fights, in any arena.
/// <para>The Crystal Sage vanishes and comes back at one of twelve places of his room (m33's events 13305863 to 13305885),
/// in the second half with three copies of himself at three others; Aldrich dives and comes up at the corner across from
/// the player (m37's 13705819, which asks in which of four parts of the chapel the player stands). A copy of them in another
/// arena (<see cref="BossKits"/>) has no such places: up to 2026-12-25 those events were left out, so the Sage stayed where he
/// was, his copies never came and Aldrich came up where he went down.</para>
/// <para>So every arena that holds wave survival's roster gets <see cref="Places"/> places on its own floor, spread round the
/// boss's spot, and four <see cref="Sides"/>, and a fight's own places go to those in the same direction
/// (<see cref="Match"/>). A randomized world finds them by their name (<see cref="In"/>).</para>
/// </summary>
public static class ArenaSpots
{
    /// <summary>Places to jump to, every 30 degrees, near and far by turns; sides a player may be on, every 90 degrees.</summary>
    public const int Places = 12, Sides = 4, Count = Places + Sides;

    /// <summary>A fight has places of its own when one of its characters goes to at least this many; one is where a stage begins.</summary>
    public const int Several = 3;

    // Entity numbers of the regions in their map: below the ones a randomized world gives a moved boss's partners.
    private const int FirstLocal = 8000, LastLocal = 8699;
    private const string Name = "boss_spot_";
    private const float Far = 0.95f, Near = 0.55f, SideAt = 0.75f, SideRadius = 0.8f, SideHeight = 20f;

    private static float Angle(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);
    private static float PlaceAngle(int n) => n * 2 * MathF.PI / Places;
    private static float SideAngle(int n) => (n + 0.5f) * 2 * MathF.PI / Sides;
    private static Vector3 Middle(IReadOnlyCollection<Vector3> of) => of.Aggregate(Vector3.Zero, (a, b) => a + b) / of.Count;
    private static float Apart(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 2 * MathF.PI));

    /// <summary>
    /// A line that sends a character to a place (Warp Character, 2004[40], [41] and [42]: who, kind of target, target) or a skip or jump that asks
    /// whether the player is in one (1003[200] and [202]), and the region it names; 0 for any other line.
    /// </summary>
    public static int Place(EMEVD.Instruction ins) =>
        ins.Bank == 2004 && ins.ID is 40 or 41 or 42 && ins.ArgData.Length >= 12 && ins.ArgData[4] == 1 ? BitConverter.ToInt32(ins.ArgData, 8) : 0;

    /// <inheritdoc cref="Place"/>
    public static int Side(EMEVD.Instruction ins) =>
        ins.Bank == 1003 && ins.ID is 200 or 202 && ins.ArgData.Length >= 12 ? BitConverter.ToInt32(ins.ArgData, 8) : 0;

    /// <summary>
    /// The regions of a fight that has places of its own, each with the arena's that stands for it (places first, then sides);
    /// empty for a fight without.
    /// </summary>
    /// <param name="events">The fight's events, with the values they are started with filled in.</param>
    /// <param name="chars">Whether a number is one of the map's characters.</param>
    public static IReadOnlyDictionary<int, int> Match(IEnumerable<EMEVD.Event> events, Func<int, bool> chars, IReadOnlyDictionary<int, Vector3> regions)
    {
        var lines = events.SelectMany(e => e.Instructions).ToList();
        var goes = lines.Select(i => (Who: Place(i) > 0 ? BitConverter.ToInt32(i.ArgData, 0) : 0, To: Place(i)))
            .Where(x => x.To > 0 && chars(x.Who) && regions.ContainsKey(x.To)).Distinct().ToList();
        if (goes.GroupBy(x => x.Who).All(g => g.Count() < Several))
            return new Dictionary<int, int>();
        var places = goes.Select(x => x.To).Distinct().Order().ToList();
        var sides = lines.Select(Side).Where(r => r > 0 && regions.ContainsKey(r)).Distinct().Order().ToList();
        if (places.Count > Places || sides.Count > Sides)
            return new Dictionary<int, int>();
        var middle = Middle([.. places.Select(p => regions[p])]);
        var match = Pair(places, r => Angle(middle, regions[r]), Places, PlaceAngle);
        if (sides.Count > 0)
        {
            var between = Middle([.. sides.Select(s => regions[s])]);
            foreach (var (side, at) in Pair(sides, r => Angle(between, regions[r]), Sides, SideAngle))
                match[side] = Places + at;
        }
        return match;
    }

    // Each region with a number of its own, in the order they lie round the middle, turned so that they fit best.
    private static Dictionary<int, int> Pair(IReadOnlyList<int> regions, Func<int, float> angle, int count, Func<int, float> at)
    {
        var round = regions.Select(r => (Region: r, Angle: MathF.IEEERemainder(angle(r), 2 * MathF.PI))).Select(x => x.Angle < 0 ? x with { Angle = x.Angle + 2 * MathF.PI } : x)
            .OrderBy(x => x.Angle).ToList();
        int Of(int i, int turn) => (i * count / round.Count + turn) % count;
        var best = Enumerable.Range(0, count).MinBy(turn => round.Select((x, i) => Apart(x.Angle, at(Of(i, turn)))).Sum());
        return round.Select((x, i) => (x.Region, At: Of(i, best))).ToDictionary(x => x.Region, x => x.At);
    }

    /// <summary>
    /// Puts an arena's places and sides into its layout; returns their entity numbers (<see cref="Count"/> of them), or none when the map
    /// has no numbers left.
    /// </summary>
    /// <param name="stand">A place with floor under it at an angle and a distance from the boss's spot (<see cref="WaveRosters.Stand"/>), given those taken.</param>
    public static IReadOnlyList<uint> Add(MSBE msb, uint entityBase, int arena, Vector3 spot, float ring, Func<float, float, IReadOnlyList<Vector3>, Vector3?> stand, ISet<uint> taken)
    {
        var used = msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => r.EntityID))
            .Concat(msb.Events.GetEntries().Select(e => e.EntityID)).ToHashSet();
        var numbers = Enumerable.Range(FirstLocal, LastLocal - FirstLocal + 1).Select(n => entityBase + (uint)n).Where(n => !used.Contains(n) && !taken.Contains(n)).Take(Count).ToList();
        if (numbers.Count < Count)
            return [];
        int region = msb.Regions.GetEntries().Select(r => r.RegionID).DefaultIfEmpty(-1).Max() + 1;
        var placed = new List<Vector3>();
        for (var n = 0; n < Count; n++)
        {
            Vector3 at;
            if (n < Places)
                placed.Add(at = stand(PlaceAngle(n), ring * (n % 2 == 0 ? Far : Near), placed) ?? spot + new Vector3(0, 0.5f, 0));
            else
                at = spot + new Vector3(MathF.Sin(SideAngle(n - Places)), 0, MathF.Cos(SideAngle(n - Places))) * ring * 2 * SideAt - new Vector3(0, SideHeight / 2, 0);
            msb.Regions.Others.Add(new MSBE.Region.Other
            {
                Name = $"{Name}{arena:D2}_{n:D2}",
                Shape = n < Places ? new MSB.Shape.Sphere(1f) : new MSB.Shape.Cylinder(ring * 2 * SideRadius, SideHeight),
                Position = at,
                Rotation = n < Places && BossArenas.FacingYaw(at, spot) is { } yaw ? new Vector3(0, yaw, 0) : Vector3.Zero,
                RegionID = region++,
                MapStudioLayer = 0xFFFFFFFF,
                MapID = -1,
                UnkE08 = 255,
                UnkS04 = 0,
                UnkS0C = -1,
                EntityID = numbers[n],
            });
            taken.Add(numbers[n]);
        }
        return numbers;
    }

    /// <summary>The entity numbers of the places and sides of the arena a boss stands in, none when it has none.</summary>
    public static IReadOnlyList<uint> In(MSBE msb, Vector3 boss) =>
        msb.Regions.Others.Where(r => r.Name.StartsWith(Name, StringComparison.Ordinal) && r.Name.Length == Name.Length + 5)
            .GroupBy(r => r.Name[..^3]).Where(g => g.Count() == Count)
            .Select(g => (At: Middle([.. g.OrderBy(r => r.Name, StringComparer.Ordinal).Skip(Places).Select(r => r.Position)]) + new Vector3(0, SideHeight / 2, 0), Regions: g))
            .Where(g => Vector3.Distance(g.At, boss) < 5f)
            .OrderBy(g => Vector3.Distance(g.At, boss)).Select(g => g.Regions.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => r.EntityID).ToList()).FirstOrDefault() ?? [];
}
