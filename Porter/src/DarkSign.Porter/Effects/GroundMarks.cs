using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The marks DS3's attacks leave on the ground, on walls and on bodies: the lines the Dancer's burning sword draws over the
/// floor (they glow for seven seconds and stay as a scar for forty), the ash of the other one, the frost of Vordt and the
/// Outrider Knights, scorches of dark flame, oil, wax and corrosion. Until 24 Dec 2026 none was ported: a move or an
/// attack named a DecalParam row only DS3 has.
/// <para>Who leaves one: a move, by TAE type 137 (at the character's place) or 138 (at a body point), and an attack, by
/// AtkParam decalId1 where it hits. The row says how it looks. Both programs read all of it alike (DarkSoulsIII.exe 1.15.2
/// +0x9aee10, +0x9aee70, +0x5f3310; eldenring.exe 2.7.2 +0x42fb30, +0x42fbd0, +0x3e50a0), with three things to mind:</para>
/// <list type="bullet">
/// <item><b>The number.</b> Elden Ring takes a move's and an attack's number without its millions (301,430,700 is row
/// 430,700, +0x42fbd2 and +0x44db2a), so DS3's 8,010,530 would be row 10,530. The rows go to 900,000 and on, which Elden
/// Ring has free (<see cref="IdFor"/>).</item>
/// <item><b>The row.</b> DS3's 184 bytes are the first 184 of Elden Ring's, field for field: 0x58 is whether a mark is
/// drawn on along the way, 0x5C at which distance, 0x6C a float. Paramdex names DS3's fields otherwise and gives eight of
/// them one name, so they are copied by place (<see cref="CopyByPlace"/>).</item>
/// <item><b>The pictures.</b> Both games load every picture of a mark from /other/decaltex.tpf by number (dp%09d and _a, _m,
/// _r, _n or _e). Elden Ring still has ten of the numbers DS3's marks use. One whose pictures are DS3's keeps its number, any other goes to
/// 900,000,000 and on, so no mark of Elden Ring's own changes.</item>
/// </list>
/// <para>Blood stays Elden Ring's: DS3's blood rows (1,090,000 to 1,461,104) are picked by AtkParam's blood pattern, whose
/// counterpart Elden Ring has (<see cref="Havok.MovesetPort.SetBloodDecals"/>).</para>
/// </summary>
public static class GroundMarks
{
    public const string ParamName = "DecalParam", TextureFile = "/other/decaltex.tpf.dcx";

    /// <summary>TAE types that leave a mark: at the character's place, and at a body point (the second number).</summary>
    public const int AtCharacter = 137, AtBodyPoint = 138;

    /// <summary>The bytes the two games' rows have in common.</summary>
    internal const int SharedBytes = 0xB8;
    internal const int FirstPicture = 900_000_000;

    /// <summary>The fields that name a picture.</summary>
    private static readonly string[] Pictures = ["textureId", "beginIntpTextureId", "endIntpTextureId", "maskTextureId", "diffuseTextureId", "reflecTextureId",
        "normalTextureId", "heightTextureId", "emissiveTextureId"];

    /// <summary>The kinds of picture Elden Ring loads (DS3 also has _s and _h).</summary>
    private static readonly string[] Kinds = ["_a", "_m", "_r", "_n", "_e"];

    public static bool IsMark(int type) => type is AtCharacter or AtBodyPoint;

    /// <summary>
    /// The Elden Ring row of a DS3 mark, or null for a row that isn't ported: DS3's 8,000,000s (attacks) go to 900,000 and
    /// on, its 7,000,000s (footprints) to 930,000 and its 9,000,000s (a bleeding character's) to 960,000.
    /// </summary>
    public static int? IdFor(int ds3) => (ds3 / 1_000_000, ds3 % 1_000_000) switch
    {
        (8, < 30_000) => 900_000 + ds3 % 1_000_000,
        (7, < 30_000) => 930_000 + ds3 % 1_000_000,
        (9, < 30_000) => 960_000 + ds3 % 1_000_000,
        _ => null,
    };

    /// <summary>A DS3 move's mark event for Elden Ring, or null when its row isn't ported.</summary>
    public static byte[]? Event(int type, byte[] ds3)
    {
        int length = type == AtBodyPoint ? 8 : 4;
        if (ds3.Length < length || IdFor(BitConverter.ToInt32(ds3, 0)) is not { } id)
            return null;
        var bytes = new byte[16];
        Array.Copy(ds3, bytes, length);
        BitConverter.TryWriteBytes(bytes, id);
        return bytes;
    }

    /// <summary>The DS3 rows that are ported.</summary>
    internal static IEnumerable<PARAM.Row> Rows(PARAM ds3) => ds3.Rows.Where(r => IdFor(r.ID) is not null);

    /// <summary>
    /// Writes DS3's marks into <paramref name="er"/>. <paramref name="pictures"/> gives the number of the pictures that
    /// were written under another one (<see cref="AddPictures"/>); null when the pictures are missing, and then no row is
    /// written: a mark without its picture is a plain square.
    /// </summary>
    /// <returns>A line for the build's log.</returns>
    public static string AddRows(PARAM? er, PARAM? ds3, IReadOnlyDictionary<int, int>? pictures)
    {
        if (er is null || ds3 is null || pictures is null)
            return $"marks on the ground: NOT PORTED (no {(pictures is null ? TextureFile : ParamName)})";
        var usual = ParamDefaults.Common(er, r => r.ID is < 900_000 or >= 1_000_000);
        int glowing = 0, rows = 0;
        foreach (var source in Rows(ds3))
        {
            int id = IdFor(source.ID)!.Value;
            var row = new PARAM.Row(id, $"[DS3] {source.ID} {source.Name}".TrimEnd(), er.AppliedParamdef);
            ParamDefaults.Fill(row, usual);
            CopyByPlace(source, row, SharedBytes);
            foreach (var field in Pictures)
                if (pictures.TryGetValue(ParamDefaults.Int(row, field), out var moved))
                    ParamDefaults.Set(row, field, moved);
            // Elden Ring's light is multiplied by another exposure than DS3's (the rule every glow of the port follows).
            foreach (var field in new[] { "emissiveValueBegin", "emissiveValueEnd" })
                ParamDefaults.Set(row, field, Convert.ToSingle(ParamDefaults.Cell(row, field)?.Value ?? 0f) * MapUnlitLight.Scale(null));
            glowing += ParamDefaults.Int(row, "useEmissive");
            er.Rows.RemoveAll(r => r.ID == id);
            er.Rows.Add(row);
            rows++;
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"marks on the ground: {rows} of DS3's {ds3.Rows.Count} {ParamName} rows, {glowing} of them glowing, {pictures.Count} sets of pictures under new numbers";
    }

    /// <summary>
    /// Adds the pictures DS3's marks use to Elden Ring's, and returns the new number of each set that needed one. A set
    /// Elden Ring has with DS3's very pictures stays as it is.
    /// </summary>
    internal static Dictionary<int, int> AddPictures(TPF er, TPF ds3, IEnumerable<int> wanted)
    {
        var moved = new Dictionary<int, int>();
        var has = er.Textures.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var own = ds3.Textures.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (int number in wanted.Distinct().Order())
        {
            var set = Kinds.Select(k => (Kind: k, Texture: own.GetValueOrDefault(Name(number, k)))).Where(k => k.Texture is not null).ToList();
            if (set.Count == 0 || set.All(k => has.GetValueOrDefault(Name(number, k.Kind)) is { } same && same.Bytes.AsSpan().SequenceEqual(k.Texture!.Bytes)))
                continue;
            moved[number] = FirstPicture + number;
            foreach (var (kind, texture) in set)
            {
                er.Textures.RemoveAll(t => t.Name.Equals(Name(FirstPicture + number, kind), StringComparison.OrdinalIgnoreCase));
                er.Textures.Add(new TPF.Texture(Name(FirstPicture + number, kind), texture!.Format, texture.Flags1, texture.Bytes, er.Platform));
            }
        }
        return moved;
    }

    /// <summary>The numbers of the pictures the ported rows name.</summary>
    internal static SortedSet<int> PicturesOf(PARAM ds3, PARAMDEF er)
    {
        var numbers = new SortedSet<int>();
        foreach (var source in Rows(ds3))
        {
            var row = new PARAM.Row(0, "", er);
            CopyByPlace(source, row, SharedBytes);
            numbers.UnionWith(Pictures.Select(f => ParamDefaults.Int(row, f)).Where(n => n > 0));
        }
        return numbers;
    }

    private static string Name(int number, string kind) => $"dp{number:D9}{kind}";

    /// <summary>
    /// Writes Elden Ring's pictures of marks with DS3's added to the mod folder. Returns the file written, the new numbers
    /// (null when either game's file couldn't be read) and a line for the log.
    /// </summary>
    public static (string? Path, IReadOnlyDictionary<int, int>? Moved, string Line) WritePictures(PorterContext ctx, GameArchives er, GameArchives ds3)
    {
        if (!er.Contains(TextureFile) || !ds3.Contains(TextureFile))
            return (null, null, $"marks on the ground: no {TextureFile} in {(er.Contains(TextureFile) ? "DS3" : "Elden Ring")}");
        if (ctx.LoadParams(PorterGame.DarkSouls3).Get(ParamName) is not { } rows || ctx.LoadParams(PorterGame.EldenRing).Get(ParamName) is not { } erRows)
            return (null, null, $"marks on the ground: no {ParamName}");
        var (bytes, compression) = er.ReadWithCompression(TextureFile);
        var tpf = TPF.Read(bytes);
        int before = tpf.Textures.Count;
        var wanted = PicturesOf(rows, erRows.AppliedParamdef);
        var moved = AddPictures(tpf, TPF.Read(ds3.Read(TextureFile)), wanted);
        var path = ctx.ModPath(TextureFile.TrimStart('/').Split('/'));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, DcxPack.Compress(tpf.Write(), compression));
        var added = tpf.Textures.Skip(before).ToList();
        return (path, moved, $"marks on the ground: {added.Count} DS3 pictures added to Elden Ring's {before} ({added.Sum(t => (long)t.Bytes.Length) / 1048576.0:0.0} MB), "
            + $"{wanted.Count - moved.Count} of {wanted.Count} sets are the same in both games or in neither");
    }

    /// <summary>
    /// Copies the first <paramref name="length"/> bytes of a row into another one's fields, whatever either def calls them
    /// or takes them for.
    /// </summary>
    internal static void CopyByPlace(PARAM.Row from, PARAM.Row to, int length)
    {
        length = Math.Min(length, Places(from).Max(p => p.At + (p.Bits > 0 ? (p.Bit + p.Bits + 7) / 8 : p.Cell.Value is null ? 0 : Raw(p.Cell.Value).Length)));
        var bytes = new byte[length];
        foreach (var (cell, at, bit, bits) in Places(from))
        {
            if (cell.Value is null || at >= length)
                continue;
            if (bits > 0)
            {
                ulong value = unchecked((ulong)Convert.ToInt64(cell.Value)) & (1UL << bits) - 1;
                for (int i = 0; i < bits; i++)
                    if ((value >> i & 1) != 0)
                        bytes[at + (bit + i) / 8] |= (byte)(1 << (bit + i) % 8);
                continue;
            }
            var own = Raw(cell.Value);
            Array.Copy(own, 0, bytes, at, Math.Min(own.Length, length - at));
        }
        foreach (var (cell, at, bit, bits) in Places(to))
        {
            if (cell.Value is null)
                continue;
            if (bits > 0)
            {
                if (at + (bit + bits + 7) / 8 > length)
                    continue;
                long value = 0;
                for (int i = 0; i < bits; i++)
                    if ((bytes[at + (bit + i) / 8] >> (bit + i) % 8 & 1) != 0)
                        value |= 1L << i;
                cell.Value = cell.Value is byte[] ? cell.Value : Convert.ChangeType(value, cell.Value.GetType());
            }
            else if (at + Raw(cell.Value).Length <= length)
                cell.Value = cell.Value switch
                {
                    byte[] own => bytes[at..(at + own.Length)],
                    sbyte => unchecked((sbyte)bytes[at]),
                    byte => bytes[at],
                    short => BitConverter.ToInt16(bytes, at),
                    ushort => BitConverter.ToUInt16(bytes, at),
                    int => BitConverter.ToInt32(bytes, at),
                    uint => BitConverter.ToUInt32(bytes, at),
                    float => BitConverter.ToSingle(bytes, at),
                    var other => other,
                };
        }
    }

    private static byte[] Raw(object value) => value switch
    {
        byte[] b => b,
        sbyte v => [unchecked((byte)v)],
        byte v => [v],
        short v => BitConverter.GetBytes(v),
        ushort v => BitConverter.GetBytes(v),
        int v => BitConverter.GetBytes(v),
        uint v => BitConverter.GetBytes(v),
        float v => BitConverter.GetBytes(v),
        _ => throw new InvalidDataException($"a param field of type {value.GetType().Name}"),
    };

    /// <summary>Where each field of a row lies: its byte, and for a bit field its first bit in it and how many it has.</summary>
    private static IEnumerable<(PARAM.Cell Cell, int At, int Bit, int Bits)> Places(PARAM.Row row)
    {
        int at = 0, used = 0, limit = 0;
        foreach (var cell in row.Cells)
        {
            var type = cell.Def.DisplayType;
            if (cell.Def.BitSize > 0 && ParamUtil.IsBitType(type))
            {
                int own = ParamUtil.GetBitLimit(type);
                if (limit != own || used + cell.Def.BitSize > limit)
                {
                    at += limit / 8;
                    (used, limit) = (0, own);
                }
                yield return (cell, at, used, cell.Def.BitSize);
                used += cell.Def.BitSize;
                continue;
            }
            at += limit / 8;
            (used, limit) = (0, 0);
            yield return (cell, at, 0, 0);
            at += type == PARAMDEF.DefType.dummy8 ? cell.Def.ArrayLength : ParamUtil.GetValueSize(type) * Math.Max(1, cell.Def.ArrayLength);
        }
    }
}
