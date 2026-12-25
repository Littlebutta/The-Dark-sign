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
        check(step.Where(e => e.Type == 0 && StateFlags.Contains(Id(e))).ToList() is [{ StartTime: 0f, EndTime: 0.37f } dodge] && Id(dodge) == 8 && dodge.Group == flags && dodge.GetParameterBytes(false)[13] == 0
              && step.Count(e => Id(e) is 4 or 22 or 134) == 3,
            "merge: DS3's Quickstep can't be hit in its first 0.37 s and is as easy to interrupt as in DS3; the Elden Ring move keeps only when the next input is taken");
        check(step.Count(e => e.Type == 224) == 2 && Merge([new(0f, 0.5f, 224, 0, Turn(180, 0), false)], out _).Where(e => e.Type == 224).ToList() is [{ EndTime: 0.5f } own]
              && BitConverter.ToSingle(own.GetParameterBytes(false)) == 180 && own.GetParameterBytes(false)[5] == 0xFF
              && Merge([new(0f, 0.5f, 0, 0, Flag(4), false)], out _, art: true).All(e => e.Type != 224),
            "merge: DS3's turn speeds replace the template's; a DS3 swing without any keeps them, a weapon art doesn't");
        check(step.Single(e => e.Type == 144) is { Group: { } shaken } far && made.EventGroups.Contains(shaken) && far.GetParameterBytes(false).SequenceEqual(shake)
              && step.Single(e => e.Type == 145).GetParameterBytes(false) is [0x41, 0, 0, 0, 0xFF, 0xFF, ..],
            "merge: camera shakes come along though the template has none, in a group of their own, with what Elden Ring added to them");
        GroundChecks(check);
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
        static string Told(IEnumerable<TAE.Event> events) => string.Join(" ", events.Select(e => (e, b: e.GetParameterBytes(false)))
            .Select(x => FormattableString.Invariant($"{x.e.Type}:{(x.e.Type == 792 ? BitConverter.ToUInt16(x.b, 0) : BitConverter.ToInt32(x.b, 0))}/{BitConverter.ToInt32(x.b, 4)}@{x.e.StartTime:0.##}")).Order(StringComparer.Ordinal));
        var made = Merge([(0.4f, 6)]);
        check(Told(made) == $"112:0/6@0.4 129:0/20@0.7 129:15/200@0 129:8/1001@0.1 139:6/-65536@0.4 792:{FootEffects.Column(11)}/901@0.3 792:{FootEffects.Column(31)}/6@0.07"
              && made.All(e => e.Group == e.Type switch { 112 => dust, 139 => prints, 792 => marks, _ => sounds }),
            $"merge: a move's steps, clothes, dust and footprints are DS3's, at its moments, and none of the Elden Ring move's are left ({Told(made)})");
        check(Told(Merge(null)) == "112:0/5@0.93 129:0/20@0.7 129:15/200@0 129:8/1001@0.1 139:5/-65536@0.93 139:6/-65536@0.93 792:12/10301@0.95",
            $"merge: where DS3's animation can't be read, the Elden Ring move's dust stays whole ({Told(Merge(null))})");
        check(ground.Summary.Contains("8:5201x") && MoveGround.ErSound(9, 400) == (15, 200) && MoveGround.ErSound(9, 6256) == (15, 6200) && MoveGround.ErSound(9, 110) == (15, 100)
              && MoveGround.ErSound(8, 2001) == (8, 2001), "merge: DS3's step sounds have Elden Ring's numbers, and those it has none for are named in the log");
    }
}
