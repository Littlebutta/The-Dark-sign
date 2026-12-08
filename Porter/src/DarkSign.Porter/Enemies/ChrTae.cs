using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The TAE events of a template animation whose clip was replaced by a DS3 one (enemy port, method A). Events that
/// drive the template's behaviour and AI (combo/cancel windows, turning, invincibility...) and the template's sounds
/// and effects stay, stretched from the template clip's length to the DS3 clip's. DS3's events come along where both
/// games lay the event out the same (its attacks, which now find DS3's attack data in the character's own behaviour
/// variation, and the rest), joining the template's event group for that type. With a <see cref="ChrEffects.Session"/>
/// (the full port) the effect events and the character's own sounds are DS3's instead of the template's, and DS3's
/// SpEffect and projectile events come along converted.
/// <para>DS3 events whose type the template's TAE lacks but Elden Ring lays out the same (<see cref="SharedTypes"/>)
/// come along too, in a group of their own when no Elden Ring TAE has one: DS3's map scripts wait on them (type 231,
/// the event message the Hollow Soldier's burst move 3010 sends so common event 20005415 swaps it for the Pus of
/// Man). Type 233
/// ChangeChrDrawMask (32 bytes, one per display mask bit) shows or hides masked meshes mid-move: Iudex Gundyr's Pus of
/// Man body, horns and red eyes (mask 1, which neither his NpcParam row nor m40's script turns on) appear through it
/// when he transforms.</para>
/// Method (RULE 3): the type and its layout are DSAnimStudio's TAE templates (DS3 and Elden Ring both name type 231
/// RequestMsgMapList: s32 EzStateRequestID and three s32, 16 bytes); its condition in EMEVD is "IF Character Has Event
/// Message" (darkscript3's emedf).
/// </summary>
public static class ChrTae
{
    /// <summary>Kept from the template: behaviour windows (0 JumpTable, 67, 608, 800) and ID-based sounds/effects; the
    /// move's own windows (<see cref="MoveJumpTables"/>) and turn speeds (<see cref="TurnSpeedType"/>) come from DS3.</summary>
    public static readonly HashSet<int> TemplateTypes = [0, 67, 608, 800, 96, 112, 128, 129, 133, 139, 224, 792, 907];

    /// <summary>Whether a <see cref="SharedTypes"/> type comes along.</summary>
    public static bool Shared(int type) => SharedTypes.ContainsKey(type);

    public const int DrawMaskType = 233;

    /// <summary>
    /// JumpTable (type 0) flags that end or remove the character, named alike in both games' TAE templates
    /// (DSAnimStudio TAE.Template.ER.xml / TAE.Template.DS3.xml): 12 Kill Character / Death State, 40 Temporary Death
    /// State, 46 Disappear Character / Permanently Disable Character, 47 Kill Character (No Item Drop) / Death2,
    /// 69 Throw Death Transition, 92 Sky Death Warp / Warp Anim Root After Death.
    /// <para>A template entry keeps its own JumpTables on the DS3 animation its file now holds, and an entry ID can
    /// mean another move in each game. Corrupted Gundyr's 20002 is DS3's stand-up after the sword pull (its TAE sends
    /// the message 40 that starts the fight), but c3060's 20002 is a death move: Kill Character at 0.83 s and Disappear
    /// Character at 4.97 s. So the moment the stand-up ended his invincibility he died, his boss bar showed empty and he
    /// vanished (probe 16 run B, probe 18 B1/B2, 1.0.620). These flags now stay only when the DS3 move itself carries
    /// one of them (a DS3 death move on a template death move), for every enemy and every move.</para>
    /// </summary>
    public static readonly HashSet<int> LethalJumpTables = [12, 40, 46, 47, 69, 92];

    /// <summary>
    /// JumpTable (type 0) flags that say when a move may be broken off, named alike and laid out alike
    /// (ChrActionFlag: s32 FlagType, f32 ArgA, s32 ArgB, u8 ArgC, u8 ArgD, s16 StateInfo) in both games' TAE templates
    /// (DSAnimStudio TAE.Template.ER.xml / TAE.Template.DS3.xml): 23 Cancel - AI Combo Attack, 24 Super Armor / Hyper
    /// Armor, 78 Cancel - AI Movement, 79 Cancel - AI Dodge/Step, 86 Cancel - AI Attack.
    /// <para>These come from the DS3 move, never the template entry: the template's windows, stretched to DS3's clip,
    /// say when the template's own move may be broken off, not DS3's. DS3's revival holds super armor 0-21 s and opens
    /// the AI cancels at 21.9 s; the template entry had no super armor and cancels at 13.7 s. The Demon Prince's revival (DS3 20002/20003,
    /// 22 s) heals the survivor (SpEffect 15037, changeHpRate -100), hardens it (15042) and gives it its second move set
    /// (5404, +1,000,000) at 17.867 s; the template's AI cancels sat at 13.7-16.1 s of it, so the AI broke the revival
    /// off first and the Demon Prince came back with 1 HP and died at the first hit (1.0.851, slot 6c). For every
    /// enemy and every move.</para>
    /// </summary>
    public static readonly HashSet<int> AiCancelJumpTables = [23, 24, 78, 79, 86];

    /// <summary>
    /// Every JumpTable (type 0) flag that times a window of the move itself and that both games' TAE templates
    /// (DSAnimStudio TAE.Template.DS3.xml / TAE.Template.ER.xml) name alike: the AI cancels and super armor above, 5 Parry
    /// Possible / Get-Parried Window, 7 Disable Turning, 8 Invincible / Flag As Dodging, 19 Disable Map Collision,
    /// 27 Ignore / Disable Gravity, 49 Disable Lock-On, 50 Disable push (capsule) collision, 51 Disable Falling / Fall
    /// Motion, 113 Height Correction. They come from the DS3 move, never the template entry, for the same reason as
    /// the cancels: a template window stretched to DS3's clip times the template's own move. Up to 1.0.973 only the
    /// cancels did: Sister Friede's attacks kept c7134's parry and lock-on windows at the template's times, lost
    /// DS3's height correction (113) and her steps their no-fall window (51) (Devin, 8 Dec: "movement and attacks
    /// don't look to be working very well"). For every enemy and every move.
    /// </summary>
    public static readonly HashSet<int> MoveJumpTables = [.. AiCancelJumpTables, 5, 7, 8, 19, 27, 49, 50, 51, 113];

    /// <summary>
    /// SetTurnSpeed (type 224): f32 TurnSpeed, bool IsLockOnCheck in both games; Elden Ring adds a u8 (DSAnimStudio:
    /// NewUnkArg) its own events set to 0xFF, where DS3 writes 0 (TAE templates as above). How fast the character may
    /// turn at each moment of a move is the move's own: an attack tracks the player in its wind-up and stops turning at
    /// the swing. The template's windows stretched to DS3's clip gave Sister Friede's attacks c7134's tracking (3000:
    /// 90 then 220 deg/s, then none from 0.55 s to the end, where DS3 turns 20-45 deg/s until 1.5 s) and her steps no
    /// turning at all, so her attacks missed and she slid past the player (Devin, 8 Dec). DS3's own turn speeds now
    /// come along, written at the template's length, for every enemy and every move.
    /// </summary>
    public const int TurnSpeedType = 224;

    /// <summary>A DS3 SetTurnSpeed event's parameters in Elden Ring's layout (see <see cref="TurnSpeedType"/>).</summary>
    public static byte[] TurnSpeed(byte[] ds3, int length, byte newUnkArg = 0xFF)
    {
        var bytes = new byte[Math.Max(length, 8)];
        Array.Copy(ds3, bytes, Math.Min(5, ds3.Length));
        bytes[5] = newUnkArg;
        return bytes.Length == length ? bytes : bytes[..length];
    }

    /// <summary>The JumpTable ID of a type-0 event (-1 for another type or a short one).</summary>
    public static int JumpTableId(TAE.Event e) =>
        e.Type == 0 && e.GetParameterBytes(false) is { Length: >= 4 } p ? BitConverter.ToInt32(p, 0) : -1;

    /// <summary>
    /// Event types both games have whose Elden Ring layout reads a field DS3 always writes 0 or doesn't have
    /// (DSAnimStudio's TAE.Template.DS3.xml / TAE.Template.ER.xml, compared field by field 2026-11-20). They come along
    /// only where the template itself uses the type, never just because another Elden Ring character does.
    /// 601 SetAdditiveAnim never comes along: Elden Ring plays the animation its last field names, which DS3 leaves 0
    /// (the Winged Knight's 258 such events in 1.0.5xx, after #226 let ER-wide types in, played animation 0 on top of
    /// every move).
    /// </summary>
    public static readonly HashSet<int> ReadDifferently = [64, 65, 95, 119, 123, 132, 145, 193, 224, 522, 601, 604, 606, 706, 10096, 10130, 10137, 10138];

    /// <summary>DS3 event types that never come along (see <see cref="ReadDifferently"/>).</summary>
    public static readonly HashSet<int> NeverPorted = [601];

    /// <summary>DS3 event types Elden Ring reads the same, with their parameter length, kept even when the template's TAE has none.</summary>
    public static readonly IReadOnlyDictionary<int, int> SharedTypes = new Dictionary<int, int>
    {
        [231] = 16, // RequestMsgMapList: the event message a map script's "Character Has Event Message" waits on
        [DrawMaskType] = 32, // ChangeChrDrawMask: one u8 per display mask bit (both games' TAE templates)
    };

    /// <summary>
    /// Each event type's parameter length: the most common one among the events (the longer on a tie). A TAE file
    /// doesn't store the length; the reader takes the distance to whatever is written next, so an event at the end of
    /// a block reads 8 bytes long or short (measured 2026-11-19 on c3060, c3000, c4340, c1100, c1310, c6040: type 5 is
    /// 16 bytes 401 times and 24 bytes 30 times in Elden Ring, 16 x131 and 8 x5 in DS3; type 1 16 x317 and 24 x14).
    /// Comparing one sample of each game dropped every DS3 event of a type whenever either sample was such an odd one
    /// (the Hollow Manservant lost 174 type-5 behaviour events, the Wolf of Ariandel its type 5 and 16).
    /// </summary>
    public static Dictionary<int, int> Layout(IEnumerable<TAE.Event> events) =>
        events.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.GroupBy(e => e.GetParameterBytes(false).Length)
            .OrderByDescending(l => l.Count()).ThenByDescending(l => l.Key).First().Key);

    /// <param name="erLengths">Each type's parameter length in the template (see <see cref="Layout"/>).</param>
    /// <param name="ds3Lengths">Each type's usual length in the DS3 character. With it, a DS3 event comes along when
    /// its type's usual length is the template's, written at that length (padding cut or added); without it, only an
    /// event whose own length is the template's.</param>
    public static List<TAE.Event> Merge(List<TAE.Event> ds3Events, TAE.Animation anim, IReadOnlyDictionary<int, int> erLengths,
        IReadOnlyDictionary<int, TAE.EventGroup> templateGroups, float ds3Duration, float erDuration, ChrEffects.Session? fx = null,
        IReadOnlyDictionary<int, TAE.EventGroup>? otherGroups = null, Dictionary<int, int>? kept = null, Dictionary<int, int>? dropped = null,
        IReadOnlyDictionary<int, int>? ds3Lengths = null, Dictionary<int, int>? lethalDropped = null)
    {
        float scale = ds3Duration > 0 && erDuration > 0 ? ds3Duration / erDuration : 1;
        var merged = new List<TAE.Event>();
        var groupOf = anim.Events.Where(e => e.Group is not null).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
        anim.EventGroups ??= [];
        TAE.EventGroup? Group(int type)
        {
            if (groupOf.TryGetValue(type, out var g))
                return g;
            // A type the template's TAE has no group of takes one from any other Elden Ring TAE (the art port's
            // lesson: DS3 effect events were dropped silently wherever the template section had none).
            if (templateGroups.TryGetValue(type, out var proto) || otherGroups?.TryGetValue(type, out proto) == true)
                g = proto!.GetClone();
            else if (Shared(type))
                g = new TAE.EventGroup(type); // Elden Ring's own groups are the event type with GroupData0
            else
                return null;
            anim.EventGroups.Add(g);
            return groupOf[type] = g;
        }
        bool ds3Dies = ds3Events.Any(e => LethalJumpTables.Contains(JumpTableId(e)));
        // Elden Ring's extra SetTurnSpeed byte, as the template's own events set it (0xFF in every Elden Ring TAE read).
        byte turnArg = anim.Events.Where(e => e.Type == TurnSpeedType && e.GetParameterBytes(false).Length >= 6)
            .GroupBy(e => e.GetParameterBytes(false)[5]).OrderByDescending(g => g.Count()).Select(g => (byte?)g.Key).FirstOrDefault() ?? 0xFF;
        foreach (var e in anim.Events.Where(e => TemplateTypes.Contains(e.Type) && fx?.DropsTemplate(e) != true))
        {
            if (!ds3Dies && LethalJumpTables.Contains(JumpTableId(e)))
            {
                if (lethalDropped is not null)
                    lethalDropped[JumpTableId(e)] = lethalDropped.GetValueOrDefault(JumpTableId(e)) + 1;
                continue;
            }
            if (MoveJumpTables.Contains(JumpTableId(e)) || e.Type == TurnSpeedType)
                continue;
            merged.Add(new TAE.Event(e.StartTime * scale, e.EndTime * scale, e.Type, e.Unk04, (byte[])e.GetParameterBytes(false).Clone(), false)
                { Group = e.Group });
        }
        foreach (var e in ds3Events)
        {
            // DS3's own turn speeds (see TurnSpeedType), at the template's length.
            if (e.Type == TurnSpeedType)
            {
                int turnLength = erLengths.TryGetValue(TurnSpeedType, out var tl) && tl >= 6 ? tl : 8;
                if (Group(TurnSpeedType) is { } turnGroup)
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, TurnSpeedType, e.Unk04, TurnSpeed(e.GetParameterBytes(false), turnLength, turnArg), false)
                        { Group = turnGroup });
                continue;
            }
            // DS3's own move windows: cancels, super armor and the rest of MoveJumpTables, at the template's ChrActionFlag length.
            if (MoveJumpTables.Contains(JumpTableId(e)))
            {
                if (erLengths.TryGetValue(0, out int jtLength) && jtLength >= 4 && Group(0) is { } jtGroup)
                {
                    var jt = (byte[])e.GetParameterBytes(false).Clone();
                    if (jt.Length != jtLength)
                        Array.Resize(ref jt, jtLength);
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, 0, e.Unk04, jt, false) { Group = jtGroup });
                }
                continue;
            }
            // DS3's effects, SpEffects, projectiles and own sounds, converted (ChrEffects); one that can't be is dropped.
            if (fx is not null && fx.Convert(e) is var (fate, type, converted) && fate != ChrEffects.Session.Fate.Other)
            {
                if (fate == ChrEffects.Session.Fate.Add && Group(type) is { } own)
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, type, e.Unk04, converted!, false) { Group = own });
                continue;
            }
            if (TemplateTypes.Contains(e.Type))
                continue;
            if (NeverPorted.Contains(e.Type))
            {
                if (dropped is not null)
                    dropped[e.Type] = dropped.GetValueOrDefault(e.Type) + 1;
                continue;
            }
            var bytes = e.GetParameterBytes(false);
            bool known = erLengths.TryGetValue(e.Type, out var length);
            if (!known && Shared(e.Type) && SharedTypes.TryGetValue(e.Type, out length))
            {
                known = true;
                if (length == bytes.Length && kept is not null)
                    kept[e.Type] = kept.GetValueOrDefault(e.Type) + 1;
            }
            // The odd-length events are the same layout with the reader's padding guess off by 8 (see Layout).
            if (known && ds3Lengths is not null && ds3Lengths.TryGetValue(e.Type, out var usual) && usual == length && bytes.Length != length
                && Math.Abs(bytes.Length - length) <= 8 && bytes.Skip(length).All(b => b == 0))
            {
                bytes = (byte[])bytes.Clone();
                Array.Resize(ref bytes, length);
            }
            if (!known || length != bytes.Length || Group(e.Type) is not { } group)
            {
                if (dropped is not null)
                    dropped[e.Type] = dropped.GetValueOrDefault(e.Type) + 1;
                continue;
            }
            merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, (byte[])bytes.Clone(), false) { Group = group });
        }
        return merged.OrderBy(e => e.StartTime).ToList();
    }
}
