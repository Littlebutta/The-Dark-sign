using DarkSign.Porter.Maps;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The places and event flags DS3's enemy scripts name by number. An enemy asks whether you (or it) are inside a region of the
/// map file (<c>ai:IsInsideTargetRegion(TARGET_ENE_0, 3502310)</c>), sets one as the spot to go to
/// (<c>ai:SetEventMoveTarget(3204310)</c>), has itself told when somebody enters one, or asks whether a flag of the map is on.
/// The port gives every map's regions the numbers of its Elden Ring slot (<see cref="MapId.MoveEntity"/>) and its flags those of
/// the flag table, but until 2026-12-24 the scripts kept DS3's: 199 places in 47 scripts, all but six of them in DS3's map
/// files, and 15 flags in 10. Every such question was answered no and every such order did nothing: the wyvern of Archdragon
/// Peak didn't know its perches, the giants of the Cathedral their ground, nor the armour on the Archives' bridge its end of it.
/// <para>
/// A number is taken for a place by the call it goes to, not by its size: DS3's animation 3003000 is as large as a region of the
/// High Wall. Flags are numbered when the maps' event scripts are converted, after the enemies, so they get theirs then
/// (<see cref="AiPort.WithFlags"/>).
/// </para>
/// </summary>
public static class MapNumbers
{
    /// <summary>
    /// The AI object's methods that take a region's number. The stored one is where a summoned phantom waits at a boss's fog; Elden
    /// Ring stores 24 bits of it, so an eight-digit number can come back off by one or two. Only Hawkwood on Archdragon Peak reads
    /// his, and goes to the spot he was given before (3202931, beside it) if so.
    /// </summary>
    private static readonly HashSet<string> Places = new(StringComparer.Ordinal)
        { "IsInsideTargetRegion", "IsInsideMsbRegion", "SetEventMoveTarget", "AddObserveRegion", "SetStringIndexedNumber" };

    /// <summary>Functions the scripts themselves define to turn or go to a region: Hellkite_314000_ApproachToEntity, Thindarosu_ApproachToEntity2.</summary>
    private const string ToPlace = "ToEntity";

    private static readonly HashSet<string> Flags = new(StringComparer.Ordinal) { "IsEventFlag", "SetEventFlag" };

    private const int OpMove = 0, OpLoadK = 1, OpLoadNil = 3, OpGetGlobal = 5, OpSetGlobal = 7, OpSetTable = 9, OpSelf = 11, OpAdd = 12, OpSub = 13, OpCall = 25, OpTailCall = 26,
        OpSetList = 31, OpSetListTo = 32, FieldsPerSet = 32, FirstConstant = 250, Registers = 256;
    private static readonly HashSet<int> Writes = [2, 4, 6, 10, 14, 15, 16, 17, 18, 19, 34];

    private enum Goes { Unknown, Place, Flag, Elsewhere }

    /// <summary>The Elden Ring number of a region of a DS3 map the port builds; null for any other number.</summary>
    public static int? Place(int ds3)
    {
        foreach (var slot in MapSlots.All)
            if (!slot.Probe && ds3 > slot.Ds3.Ds3EntityBase && ds3 < slot.Ds3.Ds3EntityBase + 10_000)
                return slot.Ds3.MoveEntity(ds3, slot.Er);
        return null;
    }

    /// <summary>Gives the regions a script names their Elden Ring numbers. <paramref name="found"/> gets them; returns how many instructions changed.</summary>
    public static int Renumber(HksChunk chunk, IDictionary<int, int>? found = null)
    {
        var loads = Loads(chunk, id => Place(id) is not null);
        // A number that doesn't go straight to a call, in a script that names places: the Dragonslayer of the bridge asks about
        // region 3412870 + i, the wyvern counts its perches from 3204300.
        bool names = loads.Any(l => l.To == Goes.Place);
        return AiPort.Rewrite(loads.Where(l => l.To == Goes.Place || names && l.To == Goes.Unknown).Select(l => (l.F, l.At, l.In, l.Id)), id => Place(id)!.Value, found, out _);
    }

    /// <summary>The DS3 event flags a script asks about or sets.</summary>
    public static SortedSet<int> FlagsOf(HksChunk chunk) => [.. Loads(chunk, _ => true).Where(l => l.To == Goes.Flag).Select(l => l.Id)];

    /// <summary>Gives the event flags a script names the numbers <paramref name="move"/> gives.</summary>
    public static int RenumberFlags(HksChunk chunk, Func<int, int> move, IDictionary<int, int>? found = null) =>
        AiPort.Rewrite(Loads(chunk, _ => true).Where(l => l.To == Goes.Flag && move(l.Id) != l.Id).Select(l => (l.F, l.At, l.In, l.Id)), move, found, out _);

    /// <summary>Every instruction with a number for which <paramref name="wanted"/> holds, and what becomes of it first.</summary>
    private static List<(HksChunk.Function F, int At, AiPort.Field In, int Id, Goes To)> Loads(HksChunk chunk, Func<int, bool> wanted)
    {
        var result = new List<(HksChunk.Function, int, AiPort.Field, int, Goes)>();
        foreach (var f in chunk.Main.All())
            if (f.Constants.Any(c => Whole(c) is { } id && wanted(id)))
                foreach (var (at, part, id, to) in Loads(f))
                    if (wanted(id))
                        result.Add((f, at, part, id, to));
        return result;
    }

    private static int? Whole(HksChunk.Constant c) => c.AsNumber is { } d && d == Math.Floor(d) && d is > 1_000_000 and < int.MaxValue ? (int)d : null;

    private static IEnumerable<(int At, AiPort.Field In, int Id, Goes To)> Loads(HksChunk.Function f)
    {
        var sums = new List<(int, AiPort.Field, int, Goes)>();
        var to = new SortedDictionary<int, (int Id, Goes To)>();
        var load = new int[Registers];      // the LOADK whose number the register holds, or -1
        var name = new string?[Registers];  // the method or global the register holds
        Array.Fill(load, -1);
        void Set(int r, int at = -1, string? called = null)
        {
            if (r < Registers)
                (load[r], name[r]) = (at, called);
        }
        void Send(int r, Goes where)
        {
            if (r < Registers && load[r] >= 0 && to[load[r]].To == Goes.Unknown)
                to[load[r]] = (to[load[r]].Id, where);
        }
        int? Number(int k) => k >= 0 && k < f.Constants.Count ? Whole(f.Constants[k]) : null;
        string? Text(int k) => k >= 0 && k < f.Constants.Count ? f.Constants[k].AsString : null;
        for (int i = 0; i < f.Instructions.Count; i++)
        {
            uint code = f.Instructions[i];
            int op = HksChunk.Op(code), a = HksChunk.A(code), b = HksChunk.B(code), c = HksChunk.C(code), k = HksChunk.Bx(code);
            switch (op)
            {
                case OpMove when b < Registers:
                    Set(a, load[b], name[b]);
                    break;
                case OpLoadK:
                    Set(a);
                    if (Number(k) is { } id)
                    {
                        to[i] = (id, Goes.Unknown);
                        load[a] = i;
                    }
                    break;
                case OpGetGlobal:
                    Set(a, called: Text(k));
                    break;
                case OpSelf:
                    Set(a + 1);
                    Set(a, called: Text(c - FirstConstant));
                    break;
                case OpCall or OpTailCall:
                {
                    var where = name[a] is not { } called ? Goes.Elsewhere : Places.Contains(called) || called.Contains(ToPlace, StringComparison.Ordinal) ? Goes.Place
                        : Flags.Contains(called) ? Goes.Flag : Goes.Elsewhere;
                    for (int r = a + 1; r < (b == 0 ? Registers : a + b); r++)
                        Send(r, where);
                    for (int r = a; r < Registers; r++)
                        Set(r);
                    break;
                }
                // The wyvern's script lists its perches: { 3204300, 3204310, ... }.
                case OpSetList or OpSetListTo:
                    for (int r = a + 1; r <= a + k % FieldsPerSet + 1; r++)
                        Send(r, Goes.Place);
                    break;
                case OpAdd or OpSub:
                    if (Number(b - FirstConstant) is { } left)
                        sums.Add((i, AiPort.Field.B, left, Goes.Unknown));
                    if (Number(c - FirstConstant) is { } right)
                        sums.Add((i, AiPort.Field.C, right, Goes.Unknown));
                    Set(a);
                    break;
                case OpSetGlobal:
                    Send(a, Goes.Elsewhere);
                    break;
                case OpSetTable:
                    Send(b, Goes.Elsewhere);
                    Send(c, Goes.Elsewhere);
                    break;
                case OpLoadNil:
                    for (int r = a; r <= b; r++)
                        Set(r);
                    break;
                default:
                    if (Writes.Contains(op))
                        Set(a);
                    break;
            }
        }
        return to.Select(t => (t.Key, AiPort.Field.Bx, t.Value.Id, t.Value.To)).Concat(sums);
    }
}
