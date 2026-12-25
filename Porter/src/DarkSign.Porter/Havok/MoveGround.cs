using System.Collections.Concurrent;
using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How a ported DS3 move of the player meets the floor: the sounds of its steps and clothes, the dust, splashes and
/// footprints of its feet.
///
/// <para>Up to PR #667 these stayed the Elden Ring move's it is built on, with that move's times: close for a swing of the
/// same weapon class, and another move's altogether for a weapon art, which is built on any art that has the clips it needs
/// (Quickstep on a leap with a slam: silent feet, then a landing's dust and sparks where nothing lands).</para>
///
/// <para>DS3 names the sounds in the move (TAE type 128: kind 9 the feet, kind 8 clothes and armour), and so does Elden
/// Ring, laid out another way (<see cref="Sound"/>). What the feet throw up DS3's engine finds by itself, on every character:
/// the player's feet are the body points 6 and 5. Elden Ring's moves say when a foot comes down, so the events are written
/// where DS3's rule puts them (<see cref="Footfalls"/>). On the walk, the run and the roll both games have, that is within
/// 0.07 s of where Elden Ring's own events are.</para>
///
/// Method (RULE 3): the player's points were read in DarkSoulsIII.exe 1.15.2 (+0x9ced90, the table +0x45b3ab8), the events'
/// layouts are DSAnimStudio's TAE templates.
/// </summary>
public sealed class MoveGround
{
    /// <summary>TAE sound kinds: clothes and armour (both games), the feet in DS3 and in Elden Ring.</summary>
    public const int Clothes = 8, Ds3Feet = 9, ErFeet = 15;

    private readonly Dictionary<(int Kind, int Id), byte[]> _sounds;
    private readonly Dictionary<int, byte[]> _prints;
    private readonly AnimPort.Ds3Skeleton? _skeleton;
    private readonly List<Footfalls.Foot> _feet;
    private readonly ConcurrentDictionary<string, List<(float Time, int Dummy)>?> _falls = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(int Kind, int Id), int> _unknown = new();

    /// <param name="er">The events of Elden Ring's player moves, to lay DS3's out like.</param>
    /// <param name="ds3Player">DS3's player model, or null: then the moves keep the template's dust.</param>
    public MoveGround(IReadOnlyCollection<TAE.Event> er, FLVER2? ds3Player, AnimPort.Ds3Skeleton? skeleton)
    {
        _sounds = PlayerEventAnims.SoundSamples(er).Where(s => s.Key.Kind is Clothes or ErFeet).ToDictionary(s => s.Key, s => s.Value);
        _prints = er.Where(e => e.Type == FootEffects.FootprintType).Select(e => e.GetParameterBytes(false)).Where(b => b.Length >= 4)
            .GroupBy(b => BitConverter.ToInt32(b, 0)).ToDictionary(g => g.Key, g => g.GroupBy(Convert.ToHexString).MaxBy(x => x.Count())!.First());
        _skeleton = skeleton;
        _feet = ds3Player is null || skeleton is null ? [] : Footfalls.Feet(ds3Player, Footfalls.IsPlayerFoot);
    }

    /// <summary>Reads DS3's player model; without it only the sounds are DS3's.</summary>
    internal static MoveGround Read(IReadOnlyCollection<TAE.Event> er, GameArchives ds3, AnimPort.Ds3Skeleton skeleton)
    {
        const string path = "/chr/c0000.chrbnd.dcx";
        FLVER2? player = null;
        try { player = FLVER2.Read(BND4.Read(ds3.Read(path)).Files.First(f => FLVER2.Is(f.Bytes)).Bytes); }
        catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"FAIL moveset: DS3's {path} can't be read ({e.GetType().Name}: {e.Message}); the player's DS3 moves keep the dust and footprints of the Elden Ring moves they are built on"); }
        var ground = new MoveGround(er, player, skeleton);
        if (player is not null && ground._feet.Count < 2)
            Console.WriteLine($"FAIL moveset: DS3's {path} has {ground._feet.Count} of the player's two feet (body points 5 and 6); steps of the others raise no dust");
        return ground;
    }

    /// <summary>A sound of the body's own steps or clothes, in either game.</summary>
    public static bool IsBodySound(TAE.Event e) => SoundPort.Sound(e) is { Kind: Clothes or Ds3Feet or ErFeet };

    /// <summary>Whether Elden Ring's sounds were found, so that DS3's can take the place of a template's.</summary>
    public bool HasSounds => _sounds.Count > 0;

    /// <summary>
    /// Elden Ring's numbers for a DS3 step in a move. 0 (a step) and 100 (a strong one) are the same; 400 (a foot that drags)
    /// is 200 and 6256 (a roll) is 6200: they are at the same moments of the rolls both games have, and of the player's
    /// weapon moves DS3's are 52% 0, 30% 100 and 19% 400, Elden Ring's 46% 0, 32% 100 and 22% 200. The few others (56, 110)
    /// are finer kinds of the hundred they are in.
    /// </summary>
    public static (int Kind, int Id) ErSound(int kind, int id) => kind != Ds3Feet ? (kind, id) : (ErFeet, id switch
    {
        >= 400 and < 500 => 200,
        _ => id / 100 * 100,
    });

    /// <summary>Elden Ring's event for a step or a move of the clothes in a DS3 move; null for any other sound, or one Elden Ring has none for.</summary>
    public TAE.Event? Sound(TAE.Event e)
    {
        if (e.Type != 128 || SoundPort.Sound(e) is not { Kind: Clothes or Ds3Feet } s)
            return null;
        if (!_sounds.TryGetValue(ErSound(s.Kind, s.Id), out var like))
        {
            _unknown.AddOrUpdate(s, 1, (_, n) => n + 1);
            return null;
        }
        return new TAE.Event(e.StartTime, e.EndTime, PlayerEventAnims.ErSoundType, e.Unk04, (byte[])like.Clone(), false);
    }

    /// <summary>When the player's feet come down in a DS3 animation; null when that can't be told, and the template's dust stays.</summary>
    public IReadOnlyList<(float Time, int Dummy)>? Falls(string name, byte[] ds3Hkx) => _falls.GetOrAdd(name, _ =>
    {
        if (_feet.Count == 0 || _skeleton is null)
            return null;
        try { return Footfalls.Of(ds3Hkx, _skeleton, _feet); }
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    });

    /// <summary>What Elden Ring's moves have where a foot comes down: the floor's dust or splash, and the footprint.</summary>
    public IEnumerable<TAE.Event> Step(float time, int dummy)
    {
        var dust = Footfalls.Event(time, dummy);
        yield return dust;
        if (_prints.TryGetValue(dummy, out var print))
            yield return new TAE.Event(dust.StartTime, dust.EndTime, FootEffects.FootprintType, 0, (byte[])print.Clone(), false);
    }

    /// <summary>For the build log.</summary>
    public string Summary
    {
        get
        {
            int unread = _falls.Count(f => f.Value is null), steps = _falls.Sum(f => f.Value?.Count ?? 0);
            return $"{steps} footfalls in {_falls.Count} DS3 animations" + (unread > 0 ? $" ({unread} not read: these moves keep the template's dust: {string.Join(" ", _falls.Where(f => f.Value is null).Select(f => f.Key).Order().Take(5))})" : "") +
                   (_unknown.IsEmpty ? "" : $"; step and clothes sounds Elden Ring has none for: {string.Join(" ", _unknown.OrderByDescending(u => u.Value).Take(8).Select(u => $"{u.Key.Kind}:{u.Key.Id}x{u.Value}"))}");
        }
    }
}
