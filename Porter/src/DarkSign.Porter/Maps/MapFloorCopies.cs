using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's floor copies (hit filter <see cref="MsbPort.Ds3FloorCopyFilter"/>) act, in the ported layout, as the floor they
/// lie on: same display groups and the same connect collisions.
/// <para>
/// Why (Devin's playtest of the 2026-12-03 17:58 build, c57d1da: "the tunnel that leads to the catacombs after the abyss watcher fight does not
/// load and is just a hole through the map"): DS3 lays a filter-24 copy over many of its floors, and over almost every
/// doorway of the Road of Sacrifices / Farron Keep. The doorway out of the Abyss Watchers' arena toward the Catacombs is
/// h006800, a connect collision into m38; h006809 (filter 24) covers 89% of it, a few cm off (both read from Devin's DS3
/// m33 layout and collisions, map-diag world-floor.tsv). In DS3 the copy has no display groups and no connect, so DS3 never
/// takes it for the collision the player stands on. The port writes the copies as ordinary floor
/// (<see cref="MsbPort.HitFilter"/>, so enemies stop falling through), and then Elden Ring can take the copy as the
/// player's floor: with no connect on it, the Catacombs unload, and the tunnel ahead is a hole. Devin's me3 log of that
/// session (2026-12-03_17-58-34.log) shows m38_10 loaded 20 times while he was in m45_04, i.e. loaded and dropped again
/// as his floor flipped between the doorway and its copy.
/// </para>
/// <para>
/// Measured on every DS3 map (2026-12-04, <see cref="Find"/> over Devin's DS3 layouts and map-diag floor cells): 291
/// filter-24 copies, 260 of them with one floor under at least <see cref="MinShare"/> of their cells; 19 of those floors
/// are doorways (m30 2, m30_01 1, m33 13: every doorway into the Cathedral, the Catacombs and the Undead Settlement;
/// m50 2, m51 1). So it is done for every copy on every map: a copy with a partner floor takes that floor's display groups
/// and gets a copy of each of its connects. A copy that lies on no one floor keeps what it has.
/// </para>
/// </summary>
public static class MapFloorCopies
{
    /// <summary>Share of a copy's floor cells that must lie on one collision for that collision to be its partner.</summary>
    public const double MinShare = 0.5;

    /// <summary>Two floor cells are "the same floor" when their heights are within this many grid cells.</summary>
    public const int HeightCells = 1;

    /// <summary>Instance numbers (name suffix) of the connects a floor copy gets: 9600 + n.</summary>
    public const int ConnectInstance = 9600;

    public sealed record Copy(string Name, string Partner, int Cells, int Shared)
    {
        public string Line => $"{Name}->{Partner} ({Shared}/{Cells} cells)";
    }

    /// <summary>Each DS3 floor copy and the one collision most of its floor lies on (at least <see cref="MinShare"/>).</summary>
    public static List<Copy> Find(MSB3 ds3, IReadOnlyList<MapWorldFloor.Cell> floor)
    {
        var copies = ds3.Parts.Collisions.Where(c => c.HitFilterID == MsbPort.Ds3FloorCopyFilter).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var result = new List<Copy>();
        if (copies.Count == 0 || floor.Count == 0)
            return result;
        static (int X, int Y, int Z) Key(MapWorldFloor.Cell c) =>
            ((int)MathF.Floor(c.At.X / MapWorldFloor.Grid), (int)MathF.Floor(c.At.Y / MapWorldFloor.Grid), (int)MathF.Floor(c.At.Z / MapWorldFloor.Grid));
        // Other collisions' cells by column.
        var columns = new Dictionary<(int X, int Z), List<(int Y, string Collision)>>();
        foreach (var c in floor.Where(c => !copies.Contains(c.Collision)))
        {
            var k = Key(c);
            if (!columns.TryGetValue((k.X, k.Z), out var list))
                columns[(k.X, k.Z)] = list = [];
            list.Add((k.Y, c.Collision));
        }
        foreach (var group in floor.Where(c => copies.Contains(c.Collision)).GroupBy(c => c.Collision, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var cells = group.Select(Key).Distinct().ToList();
            var on = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var k in cells)
            {
                if (!columns.TryGetValue((k.X, k.Z), out var list))
                    continue;
                foreach (var name in list.Where(e => Math.Abs(e.Y - k.Y) <= HeightCells).Select(e => e.Collision).Distinct())
                    on[name] = on.GetValueOrDefault(name) + 1;
            }
            if (on.Count == 0)
                continue;
            var best = on.OrderByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal).First();
            if (best.Value >= MinShare * cells.Count)
                result.Add(new Copy(group.Key, best.Key, cells.Count, best.Value));
        }
        return result;
    }

    /// <summary>
    /// Gives each copy in the ported layout its partner's display groups (Unk1 display and Unk2) and a copy of each of the
    /// partner's connects. Run after <see cref="MapConnectDisplay.Apply"/>, which writes the partner's groups. Returns the
    /// copies changed and the connects added.
    /// </summary>
    public static (int Copies, int Connects) Apply(MSBE msb, IReadOnlyList<Copy> copies)
    {
        msb.Parts.ConnectCollisions.RemoveAll(IsOurs);
        int changed = 0, connects = 0;
        var names = msb.Parts.ConnectCollisions.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var copy in copies)
        {
            var mine = msb.Parts.Collisions.FirstOrDefault(c => c.Name == copy.Name);
            var partner = msb.Parts.Collisions.FirstOrDefault(c => c.Name == copy.Partner);
            if (mine is null || partner is null)
                continue;
            if (partner.Unk1 is { } p1)
                MapDrawGroups.Set(mine.Unk1, MapDrawGroups.Display(p1), MapDrawGroups.Draw(p1));
            if (mine.Unk2 is { } u2 && partner.Unk2 is { } p2)
            {
                u2.Condition = p2.Condition;
                Array.Copy(p2.DispGroups, u2.DispGroups, Math.Min(p2.DispGroups.Length, u2.DispGroups.Length));
            }
            changed++;
            int n = 0;
            foreach (var src in msb.Parts.ConnectCollisions.Where(c => c.CollisionName == partner.Name && !IsOurs(c)).ToList())
            {
                var part = (MSBE.Part.ConnectCollision)src.DeepCopy();
                string name;
                do { name = $"{mine.ModelName}_{ConnectInstance + n:D4}"; n++; } while (!names.Add(name));
                part.Name = name;
                part.InstanceID = ConnectInstance + n - 1;
                part.ModelName = mine.ModelName;
                part.CollisionName = mine.Name;
                part.EntityID = 0;
                Array.Fill(part.EntityGroupIDs, 0u);
                msb.Parts.ConnectCollisions.Add(part);
                connects++;
            }
        }
        return (changed, connects);
    }

    private static bool IsOurs(MSBE.Part.ConnectCollision c) =>
        c.Name.Length > 5 && c.Name[^5] == '_' && int.TryParse(c.Name[^4..], out var n)
        && n >= ConnectInstance && n < MapConnectDisplay.NothingConnectInstance && c.InstanceID == n;
}
