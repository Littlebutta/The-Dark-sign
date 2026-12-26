using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The TAE events of a template animation whose clip was replaced by a DS3 one (enemy port, method A). The move's own
/// windows (cancels, guard, parry, super armor, invincibility, turning...) are DS3's at DS3's times; the engine flags
/// Elden Ring sets for the slot (<see cref="TemplateJumpTables"/>) and, where nothing converts DS3's, the template's
/// sounds and effects stay, stretched from the template clip's length to the DS3 clip's. DS3's other events come along where both
/// games lay the event out the same (its attacks, which now find DS3's attack data in the character's own behaviour
/// variation, and the rest), joining the template's event group for that type. With a <see cref="ChrEffects.Session"/>
/// (the full port) the effect events and the character's own sounds are DS3's instead of the template's, and DS3's
/// SpEffect and projectile events come along converted.
/// <para>DS3 events whose type the template's TAE lacks but Elden Ring reads the same (<see cref="ReadAlike"/>)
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
    /// <summary>
    /// Types the template's own events are looked at for: the engine flags of <see cref="TemplateJumpTables"/> (0), and
    /// ID-based SpEffects, sounds and effects, which stay when nothing converts DS3's (a move DS3 has none of also keeps
    /// Elden Ring's own marks, <see cref="ScriptMarks.KeptOnStandIn"/>). DS3's events of these types come
    /// along by their own rules (<see cref="JumpTable"/>, <see cref="TurnSpeedType"/>, <see cref="ChrEffects.Session"/>).
    /// 608 AnimSpeedGradient was in this list up to PR #521: it speeds the template's own clip up and down, and
    /// stretched onto DS3's clip it changed the pace of DS3's move. The floor effects 112, 139 and 792 were too up to
    /// PR #538: <see cref="FootEffects"/> brings DS3's; and 800, which multiplies the movement of the template's own clip.
    /// </summary>
    public static readonly HashSet<int> TemplateTypes = [0, 66, 67, 302, 331, 401, 96, 128, 129, 133, 224, 907];

    /// <summary>
    /// JumpTable (type 0) flags kept from the template's entry on DS3's clip: what Elden Ring's engine wants of the slot
    /// and DS3 has no flag for or uses elsewhere. 28 Disable Foot IK (Elden Ring's own moves set it 5 times as often as
    /// DS3's), 71 Poise Break Unrecoverable (on every template's stance-broken reaction 8700; 1 of 16 DS3 characters
    /// sets it), and 98, 135 and 140, which neither game's TAE template names (30001, the critical hits 4100/11000/11010,
    /// and 1840). Every other flag comes from the DS3 move (<see cref="JumpTable"/>).
    /// </summary>
    public static readonly HashSet<int> TemplateJumpTables = [28, 71, 98, 135, 140];

    public const int DrawMaskType = 233;

    /// <summary>
    /// How far the upper body leans up or down to a target that stands higher or lower: up and down at most, then how much
    /// height difference it ignores each way, in degrees (four bytes; DS3 1.15.2 +0x9b1720, Elden Ring 2.7.2 +0x42ceb0).
    /// 852 moves of DS3's player have it. Elden Ring still obeys it, though its own moves use the wider type 238 for the
    /// same thing. A move with neither swings level, so it goes over the head of a dog or under a target up a stair.
    /// </summary>
    public const int LeanType = 232;

    /// <summary>
    /// JumpTable (type 0) flags that end or remove the character, named alike in both games' TAE templates
    /// (DSAnimStudio TAE.Template.ER.xml / TAE.Template.DS3.xml): 12 Kill Character / Death State, 40 Temporary Death
    /// State, 46 Disappear Character / Permanently Disable Character, 47 Kill Character (No Item Drop) / Death2,
    /// 69 Throw Death Transition, 92 Sky Death Warp / Warp Anim Root After Death.
    /// <para>An entry ID can mean another move in each game. Corrupted Gundyr's 20002 is DS3's stand-up after the sword
    /// pull (its TAE sends the message 40 that starts the fight), but c3060's 20002 is a death move: Kill Character at
    /// 0.83 s and Disappear Character at 4.97 s. So the moment the stand-up ended his invincibility he died, his boss bar
    /// showed empty and he vanished (probe 16 run B, probe 18 B1/B2, 1.0.620). The template's are never kept: DS3's own
    /// come with DS3's move, at DS3's times. A DS3 death move that only stands in for a template move of another ID brings
    /// them only to a template death move, so nothing dies of a borrowed clip.</para>
    /// </summary>
    public static readonly HashSet<int> LethalJumpTables = [12, 40, 46, 47, 69, 92];

    /// <summary>
    /// The one JumpTable flag whose number means another thing in each game (every case of both programs' handlers compared,
    /// DS3 1.15.2 0x9AE3CC, Elden Ring 2.7.2 0x428C30, 2026-12-25). In DS3 124 lets the camera of the character that plays the
    /// move look further up and down; in Elden Ring it turns the character's body over the length of the event. Yhorm, c6030
    /// and c6200 have it in 70 events, idles and deaths among them.
    /// <para>DS3 flags Elden Ring's handler passes over do no harm and come along: 41 ("an opening", which no character's script
    /// asks for), 95 (set while a corpse fades) and 99.</para>
    /// </summary>
    public const int CameraLimitsJumpTable = 124;

    /// <summary>
    /// A DS3 JumpTable event's parameters in Elden Ring's layout, or null when the flag does nothing (0) or something else in
    /// Elden Ring (<see cref="CameraLimitsJumpTable"/>). Both games lay
    /// it out alike (ChrActionFlag: s32 FlagType, f32 ArgA, s32 ArgB, u8 ArgC, u8 ArgD, s16 StateInfo), and every flag
    /// DS3's characters use has the same name in both games' TAE templates (DSAnimStudio TAE.Template.DS3.xml /
    /// TAE.Template.ER.xml; 38 flags over 16 DS3 characters, 2026-12-24). ArgD holds leftovers in DS3's files (0x55, 0xAA,
    /// 0xFF...) and 0 in all of Elden Ring's, so it is written 0.
    /// <para>Every flag times a window of the move itself, so all of them come from the DS3 move, never the template
    /// entry: a template window stretched to DS3's clip times the template's own move. What went wrong each time some
    /// did not:</para>
    /// <list type="bullet">
    /// <item>AI cancels and super armor (23, 24, 78, 79, 86): the Demon Prince's revival (DS3 20002/20003, 22 s) heals the
    /// survivor (SpEffect 15037), hardens it (15042) and gives it its second move set (5404) at 17.867 s; the template's
    /// cancels sat at 13.7-16.1 s, so the AI broke it off first and he came back with 1 HP (1.0.851, slot 6c).</item>
    /// <item>Parry (5), turning (7), invincible (8), collision, gravity, lock-on and fall windows (19, 27, 49, 50, 51), height
    /// correction (113): Sister Friede's attacks kept c7134's parry and lock-on windows and her steps lost their no-fall
    /// window (Devin, 8 Dec, 1.0.973).</item>
    /// <item>Guarding (3, whose ArgB is the BehaviorParam judge of the guard row, which the ported rows keep): dropped for
    /// every character up to PR #521, so no shield, sword or spear guard of 34 kinds of DS3 enemy blocked anything; and
    /// the templates' lower-body invincibility for jumps (132), hurtbox-off (39) and invincibility (67, 94) windows sat on
    /// DS3 moves that have none.</item>
    /// </list>
    /// For every enemy and every move.
    /// </summary>
    public static byte[]? JumpTable(byte[] ds3, int length)
    {
        if (ds3.Length < 4 || BitConverter.ToInt32(ds3, 0) is 0 or CameraLimitsJumpTable)
            return null;
        var bytes = (byte[])ds3.Clone();
        Array.Resize(ref bytes, Math.Max(length, 16));
        bytes[13] = 0;
        return bytes.Length == length ? bytes : bytes[..length];
    }

    /// <summary>
    /// Bytes Elden Ring added to an event both games have, which its own events all set alike and DS3's leave 0 (compared
    /// over 16 DS3 and 12 Elden Ring characters, 2026-12-24): 193 SetOpacityKeyframe's byte 8 is 1 in all 508, and 700
    /// EnableTwistModifier's byte 21 (after TargetType) is 0xFF in all 3262 with TargetType 0. DS3's events get them; 224's
    /// is set with its turn speed (<see cref="TurnSpeed"/>). Elden Ring's own code gives an event from a file older than
    /// the field these same values (it compares the file's version, word 0x1A of what an event handler is given, in the
    /// handlers of 193, 224 and 706, game 2.7.2): 706 ChrTurnSpeed_ForLock's byte 4 is 0xFF then. A camera shake of the
    /// player's (145) has a 16-bit number after its own that is -1 in all of Elden Ring's. And a shake's own number is
    /// DS3's in a DS3 event: the port's comes in its place (<see cref="CameraShakes.Number"/>).
    /// </summary>
    public static void AddErArguments(int type, byte[] bytes)
    {
        if (type == 193 && bytes.Length > 8 && bytes[8] == 0)
            bytes[8] = 1;
        else if (type == 700 && bytes.Length > 21 && bytes[20] == 0 && bytes[21] == 0)
            bytes[21] = 0xFF;
        else if (type == 706 && bytes.Length > 4 && bytes[4] == 0)
            bytes[4] = 0xFF;
        else if (type == 145 && bytes.Length > 5 && bytes[4] == 0 && bytes[5] == 0)
            bytes[4] = bytes[5] = 0xFF;
        CameraShakes.Rewrite(type, bytes);
    }

    /// <summary>
    /// SetAdditiveAnim (type 601): s32 layer, f32 weight at its start, f32 weight at its end. Both games' shared enemy graph
    /// has five additive layers under Master_Blend (AddBlend1-5) that loop the clips 40000-40004 on top of whatever the
    /// body plays, each with the weight variable AddBlend00-04 this event sets: the sway of Iudex Gundyr's body, the
    /// Winged Knight's wings and 11 more characters' (their a000_040000, 5-14 s long). Elden Ring's event has a fourth
    /// field, a SpEffect the character must have for it to act, or a negative number for always (handler 0x425ED0, game
    /// 2.7.2; its own c4310 asks for 13061). DS3 leaves it 0, which no character ever has, so up to PR #538 the events
    /// were left out as another feature's; written -1 they act as in DS3. A layer comes along only with its clip: a weight
    /// on a layer with nothing to play would add an empty pose to the body.
    /// </summary>
    public const int AdditiveType = 601;

    /// <summary>InvokeBulletBehavior: a shot.</summary>
    public const int ShotType = 2;

    /// <summary>
    /// Elden Ring's own event for hits that count as one: what hits inside it shares one list of who was hit. s8 0 the list
    /// (0 in all 244 of its own), read by its handler 0x429EB0; a melee attack joins when its number (<see cref="Priority"/>)
    /// isn't below 0, a shot when its byte 0x12 isn't 0xFF (0x427440, 0x3C2D70, 0x49B370; game 2.7.2).
    /// </summary>
    public const int OneHitType = 341;

    /// <summary>The clips of the additive layers <see cref="AdditiveType"/> sets the weights of.</summary>
    public static bool IsAdditiveLayer(int animation) => animation is >= FirstLayerClip and < FirstLayerClip + LayerCount;

    public const int FirstLayerClip = 40000, LayerCount = 5;

    /// <summary>A DS3 SetAdditiveAnim event's parameters in Elden Ring's layout, null for a layer not among <paramref name="layers"/>.</summary>
    public static byte[]? Additive(byte[] ds3, IReadOnlySet<int>? layers)
    {
        if (ds3.Length < 12 || layers?.Contains(BitConverter.ToInt32(ds3, 0)) != true)
            return null;
        var bytes = new byte[16];
        Array.Copy(ds3, bytes, 12);
        BitConverter.GetBytes(-1).CopyTo(bytes, 12);
        return bytes;
    }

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
    /// only where the template itself uses the type, never just because another Elden Ring character does. The ones the
    /// game's own code settles are in <see cref="ReadAlike"/> (522, 706) or converted (224, 601).
    /// </summary>
    public static readonly HashSet<int> ReadDifferently = [64, 65, 95, 119, 123, 132, 224, 601, 604, 606, 10096, 10130, 10137, 10138];

    /// <summary>
    /// DS3 event types that never come along: 303 plays an animation by number in DS3 and sets the standing pose's kind in
    /// Elden Ring; 237 is a sound for the AI DS3's engine doesn't obey and Elden Ring's does; 603, 604 and 800 are debug
    /// aids left in the files (DSAnimStudio: DebugAnimSpeed, TestParam, DebugMovementMultiplier; obeyed, 603 would hold the
    /// Lothric Knight's a002 swings in the air for four seconds each). DS3's 770-772 and 786 name parts of its own graphs or
    /// have no counterpart, and are left to the rule for unknown types.
    /// </summary>
    public static readonly HashSet<int> NeverPorted = [237, 303, 603, 604, 800];

    /// <summary>
    /// Event types both engines obey and read the same, with the number of parameter bytes they read. Which types an
    /// engine obeys is in the jump tables of its event dispatchers (DS3 1.15.2 0x9B2D23.., Elden Ring 2.7.2 0x42E79D..),
    /// the fields are DSAnimStudio's TAE templates of both games, compared up to the last field that isn't fixed to 0, and
    /// 522 and 706 were read in Elden Ring's own handlers. A DS3 event of these types always comes along: in a group of its
    /// own when no Elden Ring TAE has one, and whatever length the files' padding gives it (<see cref="Layout"/>). Up to PR
    /// #538 a type came along only when the template used it at the same length, so 38 characters lost some: the Lesser
    /// Crab's 22 hits and the Skittish Wolf's 9 (type 1, their few events read 8 bytes long), Gael's behaviours (5), the
    /// lunges that stretch to reach the target (760), the fades (193) and knockback shares (226) of others.
    /// <para>The types only the player's moves have were read in both programs' own handlers (2026-12-25).</para>
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int> ReadAlike = new Dictionary<int, int>
    {
        [1] = 16, [5] = 8, [16] = 0, [17] = 0, [113] = 0, [144] = 12, [145] = 4, [193] = 8, [225] = 1, [226] = 1, [228] = 8, [231] = 4, [DrawMaskType] = 32,
        [236] = 9, [300] = 16, [304] = 8, [307] = 12, [310] = 2, [311] = 3, [312] = 32, [332] = 0, [500] = 2, [522] = 4, [600] = 4, [602] = 12,
        [700] = 40, [703] = 1, [705] = 4, [706] = 4, [707] = 0, [711] = 32, [713] = 32, [730] = 8, [760] = 24, [781] = 1, [790] = 0, [791] = 0, [795] = 8,
        // The player's: a bolt nocked and loaded, a flag for the script, the lean, the art's switches, its FP, the weapons shown.
        [34] = 1, [35] = 1, [227] = 4, [LeanType] = 4, [320] = 7, [330] = 0, [710] = 4, [712] = 19, [714] = 1, [715] = 5,
    };

    /// <summary>A <see cref="ReadAlike"/> event's parameters at <paramref name="length"/> bytes (at least what both games
    /// read), or null when the DS3 event is too short or holds something in its padding.</summary>
    public static byte[]? Alike(int type, byte[] ds3, int length)
    {
        if (!ReadAlike.TryGetValue(type, out int read) || ds3.Length < read || ds3.Skip(read).Any(b => b != 0))
            return null;
        var bytes = new byte[Math.Max(length, (read + 15) / 16 * 16)];
        Array.Copy(ds3, bytes, read);
        return bytes;
    }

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
    /// <param name="layers">The additive layers whose clip the character has from DS3 (see <see cref="AdditiveType"/>);
    /// none without it.</param>
    /// <param name="standIn">The entry's file holds the nearest DS3 move, of another ID, for want of DS3's own
    /// (see <see cref="LethalJumpTables"/>).</param>
    /// <param name="steps">When a foot of the character comes down in the move, and which (<see cref="Footfalls"/>).</param>
    public static List<TAE.Event> Merge(List<TAE.Event> ds3Events, TAE.Animation anim, IReadOnlyDictionary<int, int> erLengths,
        IReadOnlyDictionary<int, TAE.EventGroup> templateGroups, float ds3Duration, float erDuration, ChrEffects.Session? fx = null,
        IReadOnlyDictionary<int, TAE.EventGroup>? otherGroups = null, Dictionary<int, int>? kept = null, Dictionary<int, int>? dropped = null,
        IReadOnlyDictionary<int, int>? ds3Lengths = null, Dictionary<int, int>? lethalDropped = null, bool standIn = false, IReadOnlySet<int>? layers = null,
        IReadOnlyList<(float Time, int Dummy)>? steps = null)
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
            else if (type is AdditiveType or Footfalls.EventType or OneHitType || GroundMarks.IsMark(type) || ReadAlike.ContainsKey(type))
                g = new TAE.EventGroup(type); // Elden Ring's own groups are the event type with GroupData0
            else
                return null;
            anim.EventGroups.Add(g);
            return groupOf[type] = g;
        }
        bool templateDies = anim.Events.Any(e => LethalJumpTables.Contains(JumpTableId(e)));
        // Elden Ring's extra SetTurnSpeed byte, as the template's own events set it (0xFF in every Elden Ring TAE read).
        byte turnArg = anim.Events.Where(e => e.Type == TurnSpeedType && e.GetParameterBytes(false).Length >= 6)
            .GroupBy(e => e.GetParameterBytes(false)[5]).OrderByDescending(g => g.Count()).Select(g => (byte?)g.Key).FirstOrDefault() ?? 0xFF;
        bool window = ds3Events.Any(e => e.Type is 66 or 67 && e.GetParameterBytes(false) is { Length: >= 4 } p && BitConverter.ToInt32(p, 0) == ScriptMarks.CriticalWindow);
        foreach (var e in anim.Events.Where(e => TemplateTypes.Contains(e.Type) && fx?.DropsTemplate(e, standIn, window) != true))
        {
            if (e.Type == TurnSpeedType || (e.Type == 0 && !TemplateJumpTables.Contains(JumpTableId(e))))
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
            // DS3's own move windows (see JumpTable), at the template's ChrActionFlag length.
            if (e.Type == 0)
            {
                int flag = JumpTableId(e);
                if (standIn && !templateDies && LethalJumpTables.Contains(flag))
                {
                    if (lethalDropped is not null)
                        lethalDropped[flag] = lethalDropped.GetValueOrDefault(flag) + 1;
                }
                else if (JumpTable(e.GetParameterBytes(false), erLengths.TryGetValue(0, out int jtLength) && jtLength >= 16 ? jtLength : 16) is { } jt && Group(0) is { } jtGroup)
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, 0, e.Unk04, jt, false) { Group = jtGroup });
                continue;
            }
            // DS3's effects, SpEffects, projectiles and own sounds, converted (ChrEffects); one that can't be is dropped.
            if (fx is not null && fx.Convert(e, anim.ID) is var (fate, type, converted) && fate != ChrEffects.Session.Fate.Other)
            {
                if (fate == ChrEffects.Session.Fate.Add && Group(type) is { } own)
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, type, e.Unk04, converted!, false) { Group = own });
                continue;
            }
            // DS3's dust and splashes, at its own times and feet (FootEffects).
            if (FootEffects.IsFloorEvent(e.Type))
            {
                if (FootEffects.Convert(e.Type, e.GetParameterBytes(false)) is { } floor && Group(FootEffects.EventType) is { } floorGroup)
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, FootEffects.EventType, e.Unk04, floor, false) { Group = floorGroup });
                else if (dropped is not null)
                    dropped[e.Type] = dropped.GetValueOrDefault(e.Type) + 1;
                continue;
            }
            // The marks DS3's attacks leave on the ground, on DS3's own rows (GroundMarks).
            if (GroundMarks.IsMark(e.Type))
            {
                if (GroundMarks.Event(e.Type, e.GetParameterBytes(false)) is { } mark && Group(e.Type) is { } markGroup)
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, mark, false) { Group = markGroup });
                else if (dropped is not null)
                    dropped[e.Type] = dropped.GetValueOrDefault(e.Type) + 1;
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
            if (e.Type == PoisePort.EventType)
            {
                if (PoisePort.Convert(bytes) is not { } poise)
                {
                    if (dropped is not null)
                        dropped[e.Type] = dropped.GetValueOrDefault(e.Type) + 1;
                    continue;
                }
                bytes = poise;
            }
            bool known = erLengths.TryGetValue(e.Type, out var length);
            // DS3's additive layers, and the types both engines read the same whatever length the padding gives them.
            if ((e.Type == AdditiveType ? Additive(bytes, layers) : Alike(e.Type, bytes, length)) is { } alike && Group(e.Type) is { } alikeGroup)
            {
                if (!known && kept is not null)
                    kept[e.Type] = kept.GetValueOrDefault(e.Type) + 1;
                AddErArguments(e.Type, alike);
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, alike, false) { Group = alikeGroup });
                continue;
            }
            // The odd-length events are the same layout with the reader's padding guess off by 8 (see Layout).
            if (known && ds3Lengths is not null && ds3Lengths.TryGetValue(e.Type, out var usual) && usual == length && bytes.Length != length
                && Math.Abs(bytes.Length - length) <= 8 && bytes.Skip(length).All(b => b == 0))
            {
                bytes = (byte[])bytes.Clone();
                Array.Resize(ref bytes, length);
            }
            if (e.Type == AdditiveType || !known || length != bytes.Length || Group(e.Type) is not { } group)
            {
                if (dropped is not null)
                    dropped[e.Type] = dropped.GetValueOrDefault(e.Type) + 1;
                continue;
            }
            bytes = (byte[])bytes.Clone();
            AddErArguments(e.Type, bytes);
            merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, bytes, false) { Group = group });
        }
        if (steps is { Count: > 0 } && Group(Footfalls.EventType) is { } stepGroup)
            foreach (var (time, dummy) in steps)
            {
                var step = Footfalls.Event(time, dummy);
                step.Group = stepGroup;
                merged.Add(step);
            }
        CountOnce(merged, ds3Events, Group);
        if (fx is not null) // the effect's row comes with the effects (ChrEffects.Attacks)
            Openings.Mark(merged, ds3Events, Group, erLengths.TryGetValue(Openings.EventType, out int markLength) ? markLength : 16);
        return merged.OrderBy(e => e.StartTime).ToList();
    }

    /// <summary>How much a melee attack (type 1) counts against the others of its blow: s8 0xC, 0 the most, below 0 it stands alone.</summary>
    public static int Priority(TAE.Event e) => e.Type == 1 && e.GetParameterBytes(false) is { Length: >= 13 } b ? (sbyte)b[12] : -1;

    /// <summary>
    /// DS3's blows: a swing is often several attacks at nearly the same moment (the weapon, the arm, the body behind it, the
    /// shock on the ground), numbered by how much each counts (<see cref="Priority"/>). DS3 keeps, for each character and until
    /// its next animation, whom it hit and with which number (CSDamagePriorityCtrl, 0x9B9E10 and 0x9B9FE0, emptied at 0x9A2670,
    /// DS3 1.15.2): somebody already hit is only hit again by a lower one. Elden Ring reads the same number the same way (its
    /// "damage priority", 0x51C2B0 and 0x51C910, game 2.7.2), but only inside one of its one-hit windows
    /// (<see cref="OneHitType"/>, from the first attack to the last in its own moves); outside every attack hits by itself. Up
    /// to PR #704 no ported melee move had such a window, so the Greatwood's hand and the ground it struck hurt one after
    /// the other (c5180 3000: 1.87-2.23 s number 0, 2.23-2.30 s number 50).
    /// </summary>
    /// <returns>From a frame before the first numbered attack of the move to a frame after the last; null when there aren't two.</returns>
    public static (float Start, float End)? Blow(IReadOnlyList<TAE.Event> ds3Events)
    {
        var parts = ds3Events.Where(e => Priority(e) >= 0).ToList();
        return parts.Count < 2 ? null : (Math.Max(0, parts.Min(e => e.StartTime) - Frame), parts.Max(e => e.EndTime) + Frame);
    }

    private const float Frame = 1 / 30f;

    /// <summary>
    /// Puts the attacks and shots DS3 counts as one (<see cref="Blow"/>, <see cref="Volleys"/>) into one-hit windows of Elden
    /// Ring's, for an enemy's move and for a player's.
    /// </summary>
    /// <param name="merged">The ported move's events; the windows are added to them.</param>
    /// <param name="group">The move's event group of a type.</param>
    /// <returns>How many windows were added.</returns>
    public static int CountOnce(List<TAE.Event> merged, IReadOnlyList<TAE.Event> ds3Events, Func<int, TAE.EventGroup?> group)
    {
        int added = 0;
        void Window(float start, float end)
        {
            merged.Add(new TAE.Event(start, end, OneHitType, 0, new byte[16], false) { Group = group(OneHitType)! });
            added++;
        }
        if (Blow(ds3Events) is { } blow && merged.Count(e => Priority(e) >= 0) > 1 && group(OneHitType) is not null)
            Window(blow.Start, blow.End);
        foreach (var (start, end) in Volleys(ds3Events))
        {
            var shots = merged.Where(e => e.Type == ShotType && e.StartTime >= start && e.StartTime <= end && e.GetParameterBytes(false).Length > 18).ToList();
            if (shots.Count < 2 || group(OneHitType) is null)
                continue;
            foreach (var shot in shots)
            {
                var bytes = (byte[])shot.GetParameterBytes(false).Clone();
                bytes[18] = 0;
                merged[merged.IndexOf(shot)] = new TAE.Event(shot.StartTime, shot.EndTime, ShotType, shot.Unk04, bytes, false) { Group = shot.Group };
            }
            Window(start, end);
        }
        return added;
    }

    /// <summary>
    /// DS3's volleys: the shots of a move that carry the same number above 0 at 0x10 share one list of who was hit, so a
    /// volley hits somebody once (the Evangelist's ten flames; handler 0x9ACFC0, 0x5B98D0, 0x881970, DS3 1.15.2). Each as
    /// the time from a frame before its first shot to a frame after its last. Not where the parts of a blow or another shot
    /// fall into that time: Elden Ring would count those as part of the volley, DS3 doesn't. A melee attack that stands alone
    /// (<see cref="Priority"/> below 0) joins no window.
    /// </summary>
    public static List<(float Start, float End)> Volleys(IReadOnlyList<TAE.Event> ds3Events)
    {
        static int Number(TAE.Event e) => e.GetParameterBytes(false) is { Length: >= 18 } b ? BitConverter.ToInt16(b, 16) : 0;
        var volleys = new List<(float, float)>();
        var blow = Blow(ds3Events);
        foreach (var volley in ds3Events.Where(e => e.Type == ShotType && Number(e) > 0).GroupBy(Number).Where(g => g.Count() > 1))
        {
            float start = Math.Max(0, volley.Min(e => e.StartTime) - Frame), end = volley.Max(e => e.StartTime) + Frame;
            if (!(blow is { } b && b.Start < end && b.End > start) && !ds3Events.Any(e => (Priority(e) >= 0 && e.StartTime < end && e.EndTime > start)
                                    || (e.Type == ShotType && Number(e) != volley.Key && e.StartTime >= start && e.StartTime <= end)))
                volleys.Add((start, end));
        }
        return volleys;
    }
}
