using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

public static partial class MovesetPort
{
    /// <summary>
    /// What a ported player move takes from DS3's move and what it keeps of the Elden Ring move it is built on: DS3's
    /// Quickstep on the leap of a600, as both games' files have them (part of moveset-selftest's arts).
    /// </summary>
    internal static void MergeChecks(Action<bool, string> check)
    {
        byte[] Flag(int id) { var b = new byte[16]; BitConverter.GetBytes(id).CopyTo(b, 0); BitConverter.GetBytes(-1).CopyTo(b, 8); b[12] = 6; b[13] = 0xAA; return b; }
        byte[] Turn(float speed, byte last) { var b = new byte[16]; BitConverter.GetBytes(speed).CopyTo(b, 0); b[5] = last; return b; }
        TAE.Event Er(float start, float end, int type, byte[] bytes, TAE.EventGroup group) => new(start, end, type, 0, bytes, false) { Group = group };
        TAE.EventGroup flags = new(0), turns = new(ChrTae.TurnSpeedType);
        List<TAE.Event> Merge(List<TAE.Event> ds3, out TAE.Animation anim, bool art = false)
        {
            anim = new TAE.Animation(40000, new TAE.Animation.AnimMiniHeader.Standard(), "a600_040000.hkt") { EventGroups = [flags, turns] };
            anim.Events =
            [
                Er(0f, 1.93f, 0, Flag(24), flags), Er(0f, 0.1f, 0, Flag(7), flags), Er(0.97f, 1.17f, 0, Flag(27), flags), Er(1.67f, 4.33f, 0, Flag(7), flags),
                Er(0f, 0.43f, 0, Flag(134), flags), Er(3.13f, 4.33f, 0, Flag(4), flags), Er(3.2f, 4.33f, 0, Flag(22), flags),
                Er(0.47f, 0.93f, 224, Turn(90, 0xFF), turns), Er(1.47f, 1.67f, 224, Turn(300, 0xFF), turns),
            ];
            var lengths = EventLengths(anim.Events);
            return MergeEvents(ds3, anim, anim.Events.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!), lengths,
                EffectEvents.ForTest([], []), new FxrPort.Result(), new SoundEvents(new SoundPort.Result(), null, null), 2.17f, out _, otherMove: art);
        }
        int Id(TAE.Event e) => ChrTae.JumpTableId(e);
        byte[] shake = [0x41, 0, 8, 0, 0, 0, 0xC0, 0x40, 0, 0, 0x20, 0x41, 0, 0, 0, 0];
        var step = Merge([new(0f, 0.37f, 0, 0, Flag(8), false), new(0.6f, 2.17f, 0, 0, Flag(4), false), new(0.1f, 0.2f, 144, 0, shake, false),
            new(0.1f, 0.2f, 145, 0, [0x41, 0, 0, 0, 0, 0, 0, 0], false)], out var made);
        check(step.Where(e => e.Type == 0 && StateFlags.Contains(Id(e))).ToList() is [{ StartTime: 0f, EndTime: 0.37f } dodge] && Id(dodge) == 8 && dodge.Group == flags && dodge.GetParameterBytes(false)[13] == 0,
            "merge: DS3's Quickstep can't be hit in its first 0.37 s and is as easy to interrupt as in DS3");
        string Flags(IEnumerable<TAE.Event> events) => string.Join(" ", events.Where(e => e.Type == 0).Select(e => FormattableString.Invariant($"{Id(e)}@{e.StartTime:0.##}-{e.EndTime:0.##}")));
        // Elden Ring's sword swing: "no input while falling" (134) lasts until the roll (26) opens.
        var swing = new TAE.Animation(30000, new TAE.Animation.AnimMiniHeader.Standard(), "a023_030000.hkt") { EventGroups = [flags],
            Events = [Er(0.43f, 0.53f, 1, new byte[16], flags), Er(0f, 0.87f, 0, Flag(134), flags), Er(0.57f, 0.7f, 0, Flag(115), flags), Er(0.7f, 2.77f, 0, Flag(4), flags), Er(0.73f, 2.77f, 0, Flag(107), flags), Er(0.87f, 2.77f, 0, Flag(26), flags), Er(0f, 0.3f, 0, Flag(3), flags)] };
        string Next(List<TAE.Event> ds3, out MoveTiming.Stretch placed)
        {
            var anim = new TAE.Animation(30000, new TAE.Animation.AnimMiniHeader.Standard(), "a023_030000.hkt") { EventGroups = [flags], Events = [.. swing.Events] };
            return Flags(MergeEvents(ds3, anim, new() { [0] = flags, [1] = flags }, EventLengths(anim.Events), EffectEvents.ForTest([], []), new FxrPort.Result(),
                new SoundEvents(new SoundPort.Result(), null, null), 2.8f, out placed));
        }
        TAE.Event blow = new(0.47f, 0.6f, 1, 0, new byte[16], false);
        string next = Next([blow, new(0.57f, 2.7f, 0, 0, Flag(107), false), new(0.67f, 2.7f, 0, 0, Flag(4), false), new(0.83f, 2.7f, 0, 0, Flag(26), false), new(0.1f, 0.2f, 0, 0, Flag(26), false), new(0f, 2.7f, 0, 0, Flag(108), false)], out var timed);
        string silent = Next([blow], out _);
        check(Flags(step) == "8@0-0.37 134@0-0.08 4@0.6-2.17" && next == "108@0-2.8 134@0-0.83 26@0.1-0.2 107@0.57-2.8 4@0.67-2.8 26@0.83-2.8" && timed.FirstExit is 0.57f && silent.Contains("115@") && silent.Contains("26@") && !silent.StartsWith("3@", StringComparison.Ordinal),
            $"merge: the next attack, item and roll are taken at DS3's moments, not at the template's; a DS3 move that opens no input keeps the template's, and one that doesn't guard has no guard ({Flags(step)} | {next} | {silent})");
        static string Turns(IEnumerable<TAE.Event> events) => string.Join(" ", events.Where(e => e.Type == ChrTae.TurnSpeedType).Select(e => (e, b: e.GetParameterBytes(false)))
            .Select(x => FormattableString.Invariant($"{BitConverter.ToSingle(x.b, 0)}/{x.b[4]}/{x.b[5]}@{x.e.StartTime:0.##}-{x.e.EndTime:0.##}")));
        byte[] locked = Turn(0, 0);
        locked[4] = 1;
        var some = Merge([new(0f, 0.23f, 224, 0, locked, false), new(0.5f, 0.67f, 224, 0, Turn(180, 0), false), new(0.67f, 1f, 224, 0, Turn(90, 0), false)], out _);
        check(Turns(step) == "720/0/255@0-2.17" && Turns(some) == "720/0/255@0-0.5 0/1/255@0-0.23 180/0/255@0.5-0.67 90/0/255@0.67-1 720/0/255@1-2.17"
              && Turns(Merge([new(0f, 3f, 224, 0, Turn(180, 0), false)], out _, art: true)) == "180/0/255@0-3",
            $"merge: the player turns as fast as DS3's move says, at DS3's plain speed where it says nothing, and never at the template's ({Turns(some)})");
        check(step.Single(e => e.Type == 144) is { Group: { } shaken } far && made.EventGroups.Contains(shaken) && far.GetParameterBytes(false).SequenceEqual(shake)
              && step.Single(e => e.Type == 145).GetParameterBytes(false) is [0x41, 0, 0, 0, 0xFF, 0xFF, ..],
            "merge: camera shakes come along though the template has none, in a group of their own, with what Elden Ring added to them");
        // Most weapon swings: 30 degrees up, 35 down, the first 18 and 35 of height ignored.
        byte[] lean = [30, 35, 18, 35, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], places = new byte[24], arrow = [2, 0, 0, 0, 0, 0, 0, 0];
        Array.Fill(places, (byte)0xFF, 0, 16);
        (places[2], places[3], places[16]) = (2, 5, 1);
        var aimed = Merge([new(0f, 1f, ChrTae.LeanType, 0, lean, false), new(0f, 1f, OverrideWeaponModelLocations, 0, places, false), new(0.2f, 0.5f, 227, 0, arrow, false),
            new(0f, 1f, 330, 0, new byte[8], false), new(0f, 1f, 603, 0, new byte[16], false)], out var leaning);
        check(aimed.Single(e => e.Type == ChrTae.LeanType) is { Group: { } leanGroup } leans && leaning.EventGroups.Contains(leanGroup) && leans.GetParameterBytes(false).SequenceEqual(lean)
              && aimed.Single(e => e.Type == 227).GetParameterBytes(false) is [2, 0, 0, 0, ..] && aimed.Any(e => e.Type == 330) && aimed.All(e => e.Type != 603)
              && aimed.Single(e => e.Type == OverrideWeaponModelLocations) is { Group: not null } moved && moved.GetParameterBytes(false) is [0xFF, 0xFF, 2, 3, ..] m && m[16] == 1,
            "merge: a swing leans to a target above or below, a follow-up opens, an art's cost and the weapon's place come along though the template has none of them");
        // A great hammer's head (0) and the ground it shakes (1).
        byte[] head = [0, 0, 0, 0, 0, 0, 0, 0, 105, 0, 0, 0, 0, 0, 0, 0], ground = [0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0];
        var slam = Merge([new(2f, 2.2f, 1, 0, head, false), new(2.17f, 2.23f, 1, 0, ground, false)], out var slammed);
        check(slam.Single(e => e.Type == ChrTae.OneHitType) is { Group: { } blowGroup, StartTime: < 2f, EndTime: > 2.23f } && slammed.EventGroups.Contains(blowGroup)
              && slam.Where(e => e.Type == 1).Select(ChrTae.Priority).SequenceEqual([0, 1]) && Merge([new(2f, 2.2f, 1, 0, head, false)], out _).All(e => e.Type != ChrTae.OneHitType),
            "merge: a weapon and the shock of its blow hurt an enemy once, as in DS3");
        GroundChecks(check);
        PaceChecks(check);
    }

    /// <summary>Steps, clothes and dust: DS3's, at its moments, in the place of the Elden Ring move's.</summary>
    private static void GroundChecks(Action<bool, string> check)
    {
        static byte[] Ints(int length, params int[] values) { var b = new byte[length]; for (int i = 0; i < values.Length; i++) BitConverter.GetBytes(values[i]).CopyTo(b, 4 * i); return b; }
        // Elden Ring's move: a step's sound, clothes, its own whoosh, dust and a footprint of each foot, and a blow's sparks.
        TAE.EventGroup sounds = new(129), dust = new(112), prints = new(139), marks = new(792);
        TAE.Event Er(float start, int type, byte[] bytes, TAE.EventGroup group) => new(start, start + 0.03f, type, 0, bytes, false) { Group = group };
        List<TAE.Event> template =
        [
            Er(0.5f, 129, Ints(32, 15, 100, -1, -1), sounds), Er(0.5f, 129, Ints(32, 15, 200, -1, -1), sounds), Er(0.6f, 129, Ints(32, 8, 1001, -1, -1), sounds),
            Er(0.7f, 129, Ints(32, 0, 20, -1, -1), sounds),
            Er(0.93f, 112, Ints(16, 0, 5), dust), Er(0.93f, 139, Ints(16, 5, -65536), prints), Er(0.93f, 139, Ints(16, 6, -65536), prints), Er(0.95f, 792, Ints(16, 12, 10301, -1, 1), marks),
        ];
        List<TAE.Event> ds3 =
        [
            new(0f, 0.03f, 128, 0, Ints(16, 9, 400), false), new(0.1f, 0.13f, 128, 0, Ints(16, 8, 1001), false), new(0.2f, 0.23f, 128, 0, Ints(16, 8, 5201), false),
            new(0.07f, 0.1f, 792, 0, Ints(16, 31, 6, -1, 0x010100), false), new(0.3f, 0.33f, 112, 0, Ints(16, 11, 901), false), new(0.3f, 0.33f, 112, 0, Ints(16, 3100, 5), false),
        ];
        var ground = new MoveGround(template, null, null);
        List<TAE.Event> Merge(IReadOnlyList<(float, int)>? falls)
        {
            var anim = new TAE.Animation(40000, new TAE.Animation.AnimMiniHeader.Standard(), "a600_040000.hkt") { EventGroups = [sounds, dust, prints, marks], Events = [.. template] };
            return MergeEvents(ds3, anim, anim.Events.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!), EventLengths(anim.Events),
                EffectEvents.ForTest([], []), new FxrPort.Result(), new SoundEvents(new SoundPort.Result(), null, null) { Ground = ground }, 2.17f, out _, falls);
        }
        static string Told(IEnumerable<TAE.Event> events) => string.Join(" ", events.Where(e => e.Type != ChrTae.TurnSpeedType).Select(e => (e, b: e.GetParameterBytes(false)))
            .Select(x => FormattableString.Invariant($"{x.e.Type}:{(x.e.Type == 792 ? BitConverter.ToUInt16(x.b, 0) : BitConverter.ToInt32(x.b, 0))}/{BitConverter.ToInt32(x.b, 4)}@{x.e.StartTime:0.##}")).Order(StringComparer.Ordinal));
        var made = Merge([(0.4f, 6)]);
        check(Told(made) == $"112:0/6@0.4 129:0/20@0.7 129:15/200@0 129:8/1001@0.1 139:6/-65536@0.4 792:{FootEffects.Column(11)}/901@0.3 792:{FootEffects.Column(31)}/6@0.07"
              && made.Where(e => e.Type != ChrTae.TurnSpeedType).All(e => e.Group == e.Type switch { 112 => dust, 139 => prints, 792 => marks, _ => sounds }),
            $"merge: a move's steps, clothes, dust and footprints are DS3's, at its moments, and none of the Elden Ring move's are left ({Told(made)})");
        check(Told(Merge(null)) == "112:0/5@0.93 129:0/20@0.7 129:15/200@0 129:8/1001@0.1 139:5/-65536@0.93 139:6/-65536@0.93 792:12/10301@0.95",
            $"merge: where DS3's animation can't be read, the Elden Ring move's dust stays whole ({Told(Merge(null))})");
        check(ground.Summary.Contains("8:5201x") && MoveGround.ErSound(9, 400) == (15, 200) && MoveGround.ErSound(9, 6256) == (15, 6200) && MoveGround.ErSound(9, 110) == (15, 100)
              && MoveGround.ErSound(8, 2001) == (8, 2001), "merge: DS3's step sounds have Elden Ring's numbers, and those it has none for are named in the log");
    }

    /// <summary>DS3's moves run at their own pace, and a weapon art shows nothing of the Elden Ring art it is built on (Lion's Claw a600).</summary>
    private static void PaceChecks(Action<bool, string> check)
    {
        static byte[] Ints(int length, params int[] values) { var b = new byte[length]; for (int i = 0; i < values.Length; i++) BitConverter.GetBytes(values[i]).CopyTo(b, 4 * i); return b; }
        static byte[] Floats(params float[] values) => Ints(16, [.. values.Select(BitConverter.SingleToInt32Bits)]);
        TAE.EventGroup speeds = new(608), scales = new(800), effects = new(96), sounds = new(129), casts = new(67);
        TAE.Event Er(float start, float end, int type, byte[] bytes, TAE.EventGroup group) => new(start, end, type, 0, bytes, false) { Group = group };
        List<TAE.Event> template =
        [
            Er(0f, 0.83f, 608, Floats(1.24f, 1.24f), speeds), Er(1.77f, 3.1f, 608, Floats(1.6f, 1.6f), speeds), Er(0.4f, 0.6f, 800, Floats(1.2f, 1, 1), scales),
            Er(1f, 1.33f, 96, Ints(32, 440130, 220), effects), Er(0.83f, 0.9f, 129, Ints(32, 1, 100008600), sounds), Er(0.7f, 0.8f, 129, Ints(32, 0, 20), sounds),
            Er(0f, 1f, 67, Ints(16, 100150), casts), Er(0.8f, 0.9f, 67, Ints(16, 20382205), casts),
        ];
        var fx = new FxrPort.Result();
        fx.Effects[401] = 840401;
        var played = new SoundPort.Result();
        played.Add(1, 4444);
        string Merge(List<TAE.Event> ds3, bool art, bool ported = true)
        {
            var anim = new TAE.Animation(40000, new TAE.Animation.AnimMiniHeader.Standard(), "a600_040000.hkt") { EventGroups = [speeds, scales, effects, sounds, casts], Events = [.. template] };
            var made = MergeEvents(ds3, anim, anim.Events.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!), EventLengths(anim.Events),
                EffectEvents.ForTest(new() { [96] = [0] }, new() { [96] = Ints(32, 440130, 220) }), ported ? fx : new FxrPort.Result(),
                new SoundEvents(ported ? played : new SoundPort.Result(), null, null), 2.17f, out _, otherMove: art);
            return string.Join(" ", made.Where(e => e.Type != ChrTae.TurnSpeedType).Select(e => (e.Type, Bytes: e.GetParameterBytes(false)))
                .Select(e => e.Type == 800 ? FormattableString.Invariant($"800:{BitConverter.ToSingle(e.Bytes, 0)}") : $"{e.Type}:{BitConverter.ToInt32(e.Bytes, e.Type == 129 ? 4 : 0)}").Order(StringComparer.Ordinal));
        }
        TAE.Event lunge = new(0.53f, 0.67f, 800, 0, Floats(1.5f, 1, 1), false), wind = new(0.5f, 0.6f, 96, 0, Ints(16, 401, 100), false), lost = new(0.5f, 0.6f, 96, 0, Ints(16, 999, 100), false),
            swing = new(0.5f, 0.6f, 128, 0, Ints(16, 1, 4444), false), mute = new(0.5f, 0.6f, 128, 0, Ints(16, 1, 999), false);
        // The bell a chime rings: in DS3 the weapon adds to the sound's number, and so it does here. In a cast every catalyst
        // plays, the number is a sound with a chime's offset only.
        var ds3Rows = EffectSelfTest.Param(("spAtkCategory", PARAMDEF.DefType.s16), ("Unk65", PARAMDEF.DefType.u8));
        PARAM.Row Weapon(int id, int section, int offset) => EffectSelfTest.Add(ds3Rows, id, ("spAtkCategory", (short)section), ("Unk65", (byte)offset));
        TAE.Event ring = new(0.93f, 1.1f, WeaponSounds.Ds3Type, 0, Ints(16, 1, 150000), false);
        var chimeMoves = new TAE { Animations = [new(40003, new TAE.Animation.AnimMiniHeader.Standard(), "a185_040003.hkt") { Events = [ring, swing] }] };
        var bells = WeaponSounds.Find([Weapon(13140000, 185, 0), Weapon(13240000, 185, 10), Weapon(13230000, 185, 20), Weapon(12080000, 184, 0)], s => s == 185 ? chimeMoves : null);
        var wantedBells = bells.Wanted.ToList();
        var rung = new SoundPort.Result();
        foreach (var (kind, id) in wantedBells)
            rung.Add(kind, id);
        rung.Add(1, 4444);
        var bellLayout = Ints(32, 1, 100008600);
        bellLayout[28] = 2;
        List<(int Id, int Added)> Made(SoundPort.Result sounds, params TAE.Event[] events) =>
            [.. events.Select(e => new SoundEvents(sounds, null, bellLayout) { OfWeapons = bells }.Convert(e, null)).OfType<TAE.Event>()
                .Select(e => e.GetParameterBytes(false)).Select(b => (BitConverter.ToInt32(b, 4), (int)(sbyte)b[28]))];
        var erRows = EffectSelfTest.Param(("spAtkcategory", PARAMDEF.DefType.u16), ("behaviorVariationId", PARAMDEF.DefType.s32), ("wepSeIdOffset", PARAMDEF.DefType.s8));
        int Offset(int ds3Id)
        {
            var row = EffectSelfTest.Add(erRows, ds3Id, ("wepSeIdOffset", (sbyte)6));
            PointRow(row, 243, 9100);
            bells.PointRow(row, ds3Id);
            return (sbyte)row["wepSeIdOffset"].Value;
        }
        var offsets = new[] { 13140000, 13240000, 13230000, 12080000 }.Select(Offset).ToList();
        var bellEvents = Made(rung, ring, swing);
        check(wantedBells.SequenceEqual([(1, 150000), (1, 150010), (1, 150020)]) && offsets.SequenceEqual([50, 60, 70, 6]) && bells.OfCast(40003).SequenceEqual([ring]) && bells.OfCast(40014).Count == 0
              && bellEvents.SequenceEqual([(SoundPort.Number(150000) - 50, 0), (SoundPort.Number(4444), -1)]) && Made(played, ring).Count == 0,
            $"sounds: a chime rings its own bell in the casts all catalysts share, other weapons don't, and keep the sound of what they are made of ({string.Join(" ", offsets)} | {string.Join(" ", bellEvents)})");
        var inHand = bells.Handling([new(0, 1, 129, 0, [.. bellLayout], false), new(0, 1, 129, 0, Ints(32, 1, 5, 0, 0, 0, 0, 0, -1), false)], _ => 1).ToList();
        check(inHand.SequenceEqual([(100008600, 1, 50), (100008600, 1, 60), (100008600, 1, 70)]), $"sounds: a chime keeps its sound in the hand under its new offset ({string.Join(" ", inHand)})");
        var art = Merge([lunge], art: true);
        check(art == "67:100150 800:1.5",
            $"merge: a DS3 art has its own pace and lunge; the speed-ups, glow, voice and buff of the Elden Ring art are gone, the script's own mark stays ({art})");
        string own = Merge([wind, swing], art: false), none = Merge([lunge], art: false), unported = Merge([lost, mute], art: false), without = Merge([lunge], art: true, ported: false);
        check(own == $"129:20 129:{played.Map(1, 4444)} 67:100150 67:20382205 96:840401" && none == "129:20 67:100150 67:20382205 800:1.5"
              && unported == "129:100008600 129:20 67:100150 67:20382205 96:440130" && without.Contains("96:440130"),
            $"merge: a swing shows and plays what DS3's does, nothing where DS3's has nothing, and the template's only where DS3's can't be had ({own} | {none} | {unported} | {without})");
    }
}
