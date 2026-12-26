using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's sounds whose number the weapon in use adds to: TAE event 132 (sound type, sound ID; DS3 1.15.2 at 0x9B0AA0, the only one
/// that reads the weapon row's +0x233). Only chimes have it: their bell is c000150000, and Yorshka's Chime adds 0,
/// Caitha's and the Crystal Chime 10, and the Priest's, Cleric's Sacred Chime and Saint-tree Bellvine 20. It rings in the
/// miracles they cast and in their own art (a185, 41 moves). The port knew events 128 to 131 only, so chimes were mute.
/// <para>Elden Ring's row has the same field in the same place (wepSeIdOffset), and its event 129 adds it when byte 28 says
/// so: -1 not at all, 0 the weapon in use, 1 the left hand's, 2 the right hand's (2.7.2 at 0x42B0F6). Its own moves use it
/// for the sound of a weapon in the hand (100050100 to 100050300: blade, wood, bone, stone, metal...), by offsets of 0 to 31.</para>
/// <para>In DS3 a chime plays casts of its own; here all catalysts share a cast (section 400 + its kind). So the bell in it
/// has a number that is a sound only with a chime's offset: <see cref="FirstOffset"/> below the first bell, which the
/// chimes' offsets start at. Any other weapon's offset names no event, and Elden Ring plays nothing. The chimes'
/// sounds in the hand are put under their new offsets as well (<see cref="Handling"/>).</para>
/// </summary>
internal sealed class WeaponSounds
{
    /// <summary>DS3's event: s32 sound type, s32 sound ID.</summary>
    public const int Ds3Type = 132;

    /// <summary>What a ringing weapon's offset starts at: above Elden Ring's own (0 to 31), below the field's end (99).</summary>
    public const int FirstOffset = 50;
    private const int LastOffset = 99, OffsetAt = 28;
    private const string ErOffset = "wepSeIdOffset";
    // The same field of DS3's row, which Paramdex has no name for: 0 on every weapon but five chimes.
    private const string Ds3Offset = "Unk65";

    private readonly Dictionary<int, int> _offsets = [];
    private readonly Dictionary<int, List<TAE.Event>> _casts = [];
    private readonly HashSet<(int Kind, int Id)> _sounds = [];

    /// <param name="weapons">The ported weapons' DS3 rows.</param>
    /// <param name="ds3Tae">DS3's player sections.</param>
    public static WeaponSounds Find(IEnumerable<PARAM.Row> weapons, Func<int, TAE?> ds3Tae)
    {
        var found = new WeaponSounds();
        foreach (var section in weapons.GroupBy(w => Convert.ToInt32(w["spAtkCategory"].Value)).OrderBy(g => g.Key))
        {
            var moves = ds3Tae(section.Key)?.Animations.Where(a => a.Events.Any(e => Of(e) is not null)).ToList();
            if (moves is not { Count: > 0 })
                continue;
            foreach (var move in moves)
            {
                var events = move.Events.Where(e => Of(e) is not null).ToList();
                found._casts.TryAdd((int)move.ID, events);
                found._sounds.UnionWith(events.Select(e => Of(e)!.Value));
            }
            foreach (var weapon in section)
                if (weapon[Ds3Offset]?.Value is { } offset && FirstOffset + Convert.ToInt32(offset) is >= FirstOffset and <= LastOffset and var er)
                    found._offsets[weapon.ID] = er;
        }
        return found;
    }

    /// <summary>The (sound type, ID) such an event names before the weapon adds to it; null for any other event.</summary>
    public static (int Kind, int Id)? Of(TAE.Event e) =>
        e.Type == Ds3Type && e.GetParameterBytes(false) is { Length: >= 8 } b ? (BitConverter.ToInt32(b, 0), BitConverter.ToInt32(b, 4)) : null;

    /// <summary>Every sound the weapons make of these events, in DS3's numbers.</summary>
    public IEnumerable<(int Kind, int Id)> Wanted =>
        _sounds.SelectMany(s => _offsets.Values.Distinct().Order().Select(o => (s.Kind, s.Id + o - FirstOffset)));

    /// <summary>What these weapons' own version of a cast (DS3 animation) sounds like and the common one doesn't.</summary>
    public IReadOnlyList<TAE.Event> OfCast(int ds3Move) => _casts.GetValueOrDefault(ds3Move) ?? [];

    /// <summary>The number to write in the event, which a weapon's offset makes into a ported sound; null when none of them was ported.</summary>
    public int? Number((int Kind, int Id) sound, SoundPort.Result sounds) =>
        _offsets.Values.Any(o => sounds.Map(sound.Kind, sound.Id + o - FirstOffset) is not null) ? SoundPort.Number(sound.Id) - FirstOffset : null;

    /// <summary>Marks an Elden Ring sound event (129) as one the weapon in use adds to, or as one no weapon does.</summary>
    public static void Mark(byte[] bytes, bool added) => bytes[OffsetAt] = added ? (byte)0 : unchecked((byte)-1);

    /// <summary>Whether an event of the finished mod is one of these: a ported number the weapon in use adds to.</summary>
    public static bool IsPorted(TAE.Event e) =>
        e.Type == 129 && e.GetParameterBytes(false) is { Length: > OffsetAt } b && b[OffsetAt] == 0 && BitConverter.ToInt32(b, 4) >= SoundPort.IdBase;

    /// <summary>Gives a ringing weapon's row its offset. Every other weapon keeps that of the Elden Ring weapon it is
    /// built on, for it to sound like one of its kind in the hand.</summary>
    public void PointRow(PARAM.Row row, int ds3Id)
    {
        if (_offsets.TryGetValue(ds3Id, out int offset) && row[ErOffset] is { } cell)
            cell.Value = Convert.ChangeType(offset, cell.Value!.GetType());
    }

    /// <summary>
    /// Elden Ring's sounds the weapon adds to, for the weapons whose offset changes: (the sound's number, the offset
    /// of the Elden Ring weapon it is built on, its new one).
    /// </summary>
    /// <param name="erEvents">Elden Ring's player events.</param>
    /// <param name="templateOffset">DS3 weapon row -> its template's offset.</param>
    public IEnumerable<(int Id, int From, int To)> Handling(IEnumerable<TAE.Event> erEvents, Func<int, int> templateOffset)
    {
        if (_offsets.Count == 0)
            return [];
        var ids = erEvents.Where(e => e.Type == 129).Select(e => e.GetParameterBytes(false))
            .Where(b => b.Length > OffsetAt && b[OffsetAt] != unchecked((byte)-1) && BitConverter.ToInt32(b, 0) == 1).Select(b => BitConverter.ToInt32(b, 4)).Distinct().Order().ToList();
        return _offsets.GroupBy(o => o.Value).OrderBy(g => g.Key).SelectMany(g => ids.Select(id => (id, templateOffset(g.First().Key), g.Key))).ToList();
    }

    public override string ToString() =>
        _offsets.Count == 0 ? "sounds: no ported weapon adds to a sound's number"
            : $"sounds: {_offsets.Count} weapons ring a bell of their own ({string.Join(" ", _offsets.GroupBy(o => o.Value).OrderBy(g => g.Key).Select(g => $"offset {g.Key}: {string.Join(",", g.Select(o => o.Key).Order())}"))}), " +
              $"in {_casts.Count} DS3 moves";
}
