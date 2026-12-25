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
                EffectEvents.ForTest([], []), new FxrPort.Result(), new SoundEvents(new SoundPort.Result(), null, null), 2.17f, out _, art);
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
    }
}
