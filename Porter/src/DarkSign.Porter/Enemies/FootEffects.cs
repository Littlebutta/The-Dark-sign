using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a DS3 character's moves throw up from the floor: the dust, splashes and sparks of its steps, landings, slides
/// and blows. A move names them by number at a body point (TAE types 792 FootSfxParam_Entity and 112
/// SpawnFFX_FloorDetermined), and both games turn the number into an effect with the same table, FootSfxParam: the row is
/// the floor's hit material, the column the number (1 to 4 a step by the character's size, 11 to 14 a run, 21 to 24 a
/// landing, 31 to 34 a slide, 111 to 114 the body, 121 to 144 blows on the floor).
///
/// <para>Up to PR #538 these events stayed the Elden Ring template's: its times and body points on DS3's animation, so a
/// boss's stomp raised dust at the wrong moment or foot, and DS3's own events were dropped.
/// <see cref="Convert"/> carries DS3's over.</para>
///
/// <para>Which effect a number gives on a floor differs: Elden Ring gave stone the cobblestone's dust, left slides off
/// most floors and has other floors behind the numbers 44 to 49. Elden Ring's table has 200 columns and uses 55, so
/// DS3's table goes beside it: a DS3 number Elden Ring uses is moved to a free column, any other keeps its place, which
/// is free there (<see cref="Column"/>). <see cref="AddColumns"/> fills them.</para>
///
/// Method (RULE 3): the event layouts are DSAnimStudio's TAE templates; the lookup was read in both programs
/// (DarkSoulsIII.exe 1.15.2 +0xe2dc80 and eldenring.exe 2.7.2 +0xd3c420 are the same code: a number past 199 or an
/// empty cell is no effect), as was type 792's use of it (+0x8767a0 and +0x4a8bc0).
/// </summary>
public static class FootEffects
{
    /// <summary>The event both games have (FootSfxParam_Entity): u16 number, u16 0, s32 body point, s32 slot, three
    /// bytes (ignore the point's angle, follow it, stay on it) and a spawn condition.</summary>
    public const int EventType = 792;

    /// <summary>DS3's older event for the same (SpawnFFX_FloorDetermined): s32 number, s16 body point. In Elden
    /// Ring it is every footfall, with number 0: it takes NpcParam autoFootEffectSfxId (<see cref="Footfalls"/>).</summary>
    public const int OldEventType = 112;

    /// <summary>Elden Ring's footprint decals at the template's steps; DS3 has no such event.</summary>
    public const int FootprintType = 139;

    public static bool IsFloorEvent(int type) => type is EventType or OldEventType or FootprintType;

    private const int Length = 16, FirstFree = 145, TableColumns = 200;

    /// <summary>The columns both games' tables fill (measured on both games' FootSfxParam, 2026-12-24): 55, as many as
    /// are free behind DS3's last (144).</summary>
    private static readonly (int From, int Count)[] SharedColumns = [(0, 15), (20, 5), (30, 5), (100, 5), (110, 15), (130, 5), (140, 5)];

    /// <summary>The column of Elden Ring's table that holds a DS3 number's effects, or null for a number DS3's table has
    /// nothing under (the Hollow Soldiers' moves name 110000, which shows nothing in DS3 either).</summary>
    public static int? Column(int ds3)
    {
        if (ds3 is <= 0 or >= FirstFree)
            return null;
        int place = FirstFree;
        foreach (var (from, count) in SharedColumns)
        {
            if (ds3 >= from && ds3 < from + count)
                return place + ds3 - from;
            place += count;
        }
        return ds3;
    }

    /// <summary>A DS3 floor event as Elden Ring's type 792 (null: it shows nothing in DS3).</summary>
    public static byte[]? Convert(int type, byte[] ds3)
    {
        if (ds3.Length < (type == EventType ? Length : 6))
            return null;
        int number = type == EventType ? BitConverter.ToUInt16(ds3, 0) : BitConverter.ToInt32(ds3, 0);
        if (type is not (EventType or OldEventType) || Column(number) is not { } column)
            return null;
        var er = new byte[Length];
        if (type == EventType)
            Array.Copy(ds3, er, Length);
        else
        {
            BitConverter.GetBytes((int)BitConverter.ToInt16(ds3, 4)).CopyTo(er, 4);
            BitConverter.GetBytes(-1).CopyTo(er, 8);
            er[12] = 1; // upright, at the point, as Elden Ring's own steps are (1,173 of its characters' 1,317 events)
            er[14] = 1;
        }
        BitConverter.GetBytes((ushort)column).CopyTo(er, 0);
        return er;
    }

    // ---- The table ----

    /// <summary>Effects of the floors Elden Ring numbers 44 to 49 its own way (rain, scarlet swamps): a DS3 effect
    /// numbered like them is another one.</summary>
    private static bool Renumbered(uint effect) => effect / 1000 is >= 144 and <= 149;

    /// <summary>
    /// Writes DS3's table into the free columns of Elden Ring's, and rows for the floors of our own
    /// (<see cref="HitMaterials"/>), which had none: nobody raised dust on them, the player included. Each cell is the effect
    /// DS3 shows there when Elden Ring has it under the same number, else Elden Ring's own for that floor and number, else
    /// the nearest kind it has there (a landing for a slide). A floor DS3 doesn't have, or shows nothing on, takes Elden Ring's.
    /// </summary>
    public static string AddColumns(PARAM er, PARAM ds3)
    {
        // Both params are 200 effect numbers and nothing else, so a column is a cell's place.
        if (er.Rows.Count == 0 || er.Rows[0].Cells.Count < TableColumns || ds3.Rows.Count == 0 || ds3.Rows[0].Cells.Count < TableColumns)
            return $"FAIL floor effects: FootSfxParam is no longer {TableColumns} effects a row; DS3's characters raise no dust";
        static uint Read(PARAM.Row? row, int column) => row is null ? 0 : System.Convert.ToUInt32(row.Cells[column].Value);
        static bool Empty(PARAM.Row row) => Enumerable.Range(1, FirstFree - 1).All(c => Read(row, c) == 0);
        var known = er.Rows.Where(r => !HitMaterials.IsOwn(r.ID)).SelectMany(r => SharedColumns.SelectMany(s => Enumerable.Range(s.From, s.Count)).Select(c => Read(r, c)))
            .Where(e => e != 0 && !Renumbered(e)).ToHashSet();
        // The DS3 floor behind each number of ours: the one of that number, else the first that becomes it.
        var floors = ds3.Rows.Where(r => r.ID is > 0 and < 100 && !Empty(r)).GroupBy(r => (int)HitMaterials.Map((uint)r.ID))
            .ToDictionary(g => g.Key, g => g.OrderBy(r => r.ID == g.Key ? 0 : 1).ThenBy(r => r.ID).First());
        er.Rows.RemoveAll(r => HitMaterials.IsOwn(r.ID));
        foreach (var ours in HitMaterials.Floors)
        {
            var row = new PARAM.Row(ours.Row, "[DS3] " + ours.Name, er.AppliedParamdef);
            floors.TryGetValue(ours.Row, out var from);
            var like = er[ours.Like];
            // The player's steps ask Elden Ring's own columns: DS3's effects under DS3's numbers, or those of the Elden Ring
            // floor this one starts from.
            foreach (int column in SharedColumns.SelectMany(s => Enumerable.Range(s.From, s.Count)))
                row.Cells[column].Value = Read(from, column) is var effect && known.Contains(effect) ? effect : Read(like, column);
            er.Rows.Add(row);
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        int same = 0, own = 0, near = 0, none = 0;
        foreach (var row in er.Rows)
        {
            floors.TryGetValue(row.ID, out var floor);
            for (int number = 1; number < FirstFree; number++)
            {
                uint wanted = Read(floor, number), effect = 0;
                if (floor is null || wanted != 0)
                {
                    if (known.Contains(wanted)) (effect, same) = (wanted, same + 1);
                    else
                    {
                        var (found, step) = Near(number).Select((c, i) => (Read(row, c), i)).FirstOrDefault(x => x.Item1 != 0);
                        effect = found;
                        if (floor is not null)
                        {
                            if (found == 0) none++;
                            else if (step == 0) own++;
                            else near++;
                        }
                    }
                }
                row.Cells[Column(number)!.Value].Value = effect;
            }
        }
        return $"floor effects: DS3's {FirstFree - 1} kinds of step, landing and blow on {er.Rows.Count} floors in the free columns of FootSfxParam " +
               $"({same} DS3's own effect, {own} Elden Ring's for that floor, {near} the nearest kind there, {none} none), rows for our floors {string.Join(", ", HitMaterials.OwnRows)}";
    }

    /// <summary>Elden Ring's columns to look at for a DS3 number, nearest first: its own, the same size without DS3's
    /// second set of five, and for slides, landings and falls the next lighter kind.</summary>
    private static IEnumerable<int> Near(int number)
    {
        int size = number % 10 % 5, kind = number / 10;
        int[] kinds = kind switch { 3 => [3, 2, 1], 2 => [2, 1], 10 => [10, 11], 13 => [13, 11], _ => [kind] };
        // Only Elden Ring's own columns: the others are being written.
        return kinds.Select(k => k * 10 + size).Where(c => c != 0 && SharedColumns.Any(s => c >= s.From && c < s.From + s.Count));
    }
}
