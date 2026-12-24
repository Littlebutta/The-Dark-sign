using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Elden Ring's fog volumes over a DS3 map (the Painted World's grey "cloud tower", reported 2026-11-19 and still
/// there on 1.0.857).
///
/// Elden Ring keeps a map's volumetric fog boxes in a file of their own beside its layout:
/// <c>map:/mAA/mAA_BB_CC_DD/mAA_BB_CC_DD_NNNN.fvb</c> (eldenring.exe loads it through CS::FvbFileCap). Nothing in
/// the map's layout names it, so a DS3 layout built from scratch still stands inside the fog boxes Elden Ring placed
/// for the map whose ID the slot uses. The Painted World takes m19_70, a map Elden Ring ships, and m19_70's file holds
/// five boxes "Fog_Box_遠景_19x" (distant-view fog, fog parameters 190-192) up to 500 m tall. Drawn in the half-
/// resolution fog pass, they stood about 600 m south-east of the Painted World start as one solid grey-blue slab with a
/// stepped top. Proven 2026-11-30: the block stayed with every part and region removed from the layout (8 variants),
/// a RenderDoc capture showed it as five unit-cube fog-volume draws (cbuffer FVDensityParam), and their world matrices
/// match the five entries of the vanilla m19_70_00_00_0000.fvb exactly (PC Work\reports\pw-tower\RENDERDOC.md, FVB.md).
///
/// DS3 has no fog volume files, so no ported map should have Elden Ring's. 81 of 132 vanilla dungeon maps have none,
/// so a map without fog boxes is normal; but a mod folder can't delete a base file, so every fog volume file Elden Ring
/// ships under a slot's ID is replaced with a copy that holds no boxes. Today only m19_70 has one among the slot IDs;
/// the rule covers every slot so a new slot on a shipped ID can't bring its boxes back.
///
/// File layout (read from the vanilla file, 848 bytes): u32 1, u32 1, u32 entry count (offset 8), u32 entry table
/// offset (relative to 0x3C), u32 0, u32 entry size 0x60 (offset 0x14), then names (UTF-16) and the entries. The
/// emptied copy keeps every byte and sets the entry count to 0.
/// </summary>
public static class MapFogVolumes
{
    /// <summary>The file indices looked for (_0000 is the only one Elden Ring uses for the maps seen so far).</summary>
    public const int MaxIndex = 9;

    private const int CountOffset = 8;
    private const int EntrySizeOffset = 0x14;
    private const int EntrySize = 0x60;

    /// <summary>map:/m19/m19_70_00_00/m19_70_00_00_0000.fvb.dcx for m19_70_00_00, index 0.</summary>
    public static string PathOf(MapId map, int index) => $"/map/{map.AreaFolder}/{map}/{map}_{index:D4}.fvb.dcx";

    /// <summary>The number of fog boxes in a decompressed fog volume file, or null when the header isn't one this reads.</summary>
    public static int? Count(byte[] fvb)
    {
        if (fvb.Length < EntrySizeOffset + 4 || BitConverter.ToInt32(fvb, EntrySizeOffset) != EntrySize)
            return null;
        int count = BitConverter.ToInt32(fvb, CountOffset);
        return count is >= 0 and < 100_000 ? count : null;
    }

    /// <summary>The same file with no fog boxes: the entry count set to 0, every other byte kept.</summary>
    public static byte[] Empty(byte[] fvb)
    {
        if (Count(fvb) is null)
            throw new InvalidDataException("not a fog volume file this port can read (entry size at 0x14 is not 0x60)");
        var copy = (byte[])fvb.Clone();
        BitConverter.GetBytes(0).CopyTo(copy, CountOffset);
        return copy;
    }

    /// <summary>A file Elden Ring ships that boxes can be put into (<see cref="With"/>): five of them.</summary>
    public static readonly string Template = PathOf(MapId.Parse("m19_70_00_00"), 0);

    private const int TableOffset = 0xC, TableBase = 0x3C, ParamOffset = 0x20, PlaceOffset = 0x30, TurnOffset = 0x40, HalfOffset = 0x48;

    /// <summary>
    /// A fog volume file with these boxes, made from one of Elden Ring's: its names and entries stay, the first entries get the
    /// boxes' row (the draw params' FogVolume number), place and half size, unturned, and the count follows. In an entry: the row
    /// at 0x20, the centre at 0x30 in the layout's space, the turn at 0x40, the half extents at 0x48 (all read from m19_70's five, which a
    /// frame capture matched).
    /// </summary>
    public static byte[] With(byte[] template, IReadOnlyList<Ds3FogBoxes.Box> boxes)
    {
        int room = Count(template) ?? throw new InvalidDataException("not a fog volume file this port can read (entry size at 0x14 is not 0x60)");
        int table = TableBase + BitConverter.ToInt32(template, TableOffset);
        if (boxes.Count > room || table < TableBase || table + room * EntrySize > template.Length)
            throw new InvalidDataException($"{boxes.Count} fog boxes for a file with {room}");
        var file = (byte[])template.Clone();
        void Put(int at, params float[] values)
        {
            for (int i = 0; i < values.Length; i++)
                BitConverter.GetBytes(values[i]).CopyTo(file, at + i * 4);
        }
        for (int i = 0; i < boxes.Count; i++)
        {
            int at = table + i * EntrySize;
            var (row, centre, half) = boxes[i];
            BitConverter.GetBytes(row).CopyTo(file, at + ParamOffset);
            Put(at + PlaceOffset, centre.X, centre.Y, centre.Z);
            Put(at + TurnOffset, 0);
            Put(at + HalfOffset, half.X, half.Y, half.Z);
        }
        BitConverter.GetBytes(boxes.Count).CopyTo(file, CountOffset);
        return file;
    }

    /// <summary>The row, centre and half size of each box in a file.</summary>
    public static List<Ds3FogBoxes.Box> Read(byte[] fvb)
    {
        int count = Count(fvb) ?? 0, table = TableBase + BitConverter.ToInt32(fvb, TableOffset);
        Vector3 At(int at) => new(BitConverter.ToSingle(fvb, at), BitConverter.ToSingle(fvb, at + 4), BitConverter.ToSingle(fvb, at + 8));
        return Enumerable.Range(0, count).Select(i => table + i * EntrySize)
            .Select(at => new Ds3FogBoxes.Box(BitConverter.ToInt32(fvb, at + ParamOffset), At(at + PlaceOffset), At(at + HalfOffset))).ToList();
    }

    /// <summary>The mod paths this step may write for a slot (for cleaning).</summary>
    public static IEnumerable<string> OutputPaths(MapId map) => Enumerable.Range(0, MaxIndex + 1).Select(i => PathOf(map, i));

    /// <summary>Replaces every fog volume file Elden Ring ships for the slot's ID with one that holds no boxes. Returns the report line.</summary>
    public static string Write(PorterContext ctx, GameArchives er, MapId erId)
    {
        var done = new List<string>();
        foreach (var path in OutputPaths(erId).Where(er.Contains))
        {
            var (bytes, compression) = er.ReadWithCompression(path);
            int boxes = Count(bytes) ?? throw new InvalidDataException($"{path}: not a fog volume file this port can read");
            var modPath = ctx.ModPath(MapPorter.ModParts(path));
            Directory.CreateDirectory(Path.GetDirectoryName(modPath)!);
            File.WriteAllBytes(modPath, DcxPack.Compress(Empty(bytes), compression));
            done.Add($"{Path.GetFileName(path)} ({boxes} boxes)");
        }
        return done.Count == 0
            ? $"fog volumes: Elden Ring ships none for {erId}, so none stand over the DS3 map"
            : $"fog volumes: Elden Ring's fog boxes for {erId} removed (DS3 has none): {string.Join(", ", done)}";
    }
}
