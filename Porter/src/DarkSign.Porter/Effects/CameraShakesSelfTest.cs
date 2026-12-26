using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>Checks of DS3's camera shakes and vibrations (<see cref="CameraShakes"/>) on small binders made in memory.</summary>
internal static class CameraShakesSelfTest
{
    private static CameraShakes.Vibrations.Vibration Pad(byte strong, int weakSteps = 0) =>
        new([strong, 0, 1, 0, 2, 0, 0, 0], [.. Enumerable.Repeat(strong, 8 * weakSteps)]);

    private static BinderFile Pads(params (int Number, CameraShakes.Vibrations.Vibration Pad)[] pads) =>
        new(Binder.FileFlags.Flag1, CameraShakes.VibrationsId, @"N:\GR\rumble\padRumble.rmb",
            CameraShakes.Vibrations.Write(new(pads.ToDictionary(p => p.Number, p => p.Pad))));

    public static void Run(Action<bool, string> check)
    {
        check(new[] { 0, 43, 65, 102, 107, 246, 255, 300, 401 }.All(n => CameraShakes.Number(n) == n)
              && CameraShakes.Number(25) == 525 && CameraShakes.Number(50) == 550 && CameraShakes.Number(210) == 710 && CameraShakes.Number(245) == 745
              && Enumerable.Range(0, 500).Select(CameraShakes.Number).Distinct().Count() == 500 && Enumerable.Range(0, 1000).All(n => CameraShakes.Number(CameraShakes.Number(n)) == CameraShakes.Number(n)),
            "camera shakes: a number both games have for the same shake stays, one that is another shake in Elden Ring moves, and no two meet");

        byte[] sway = [1, 2, 3], short50 = [4], long50 = [5, 5];
        var ds3 = new BND4();
        foreach (var (id, bytes) in new[] { (43, sway), (50, long50), (102, short50), (246, short50) })
            ds3.Files.Add(new BinderFile(Binder.FileFlags.Flag1, id, $@"N:\FDP\camera_{id:000}.sibcam", bytes));
        ds3.Files.Add(Pads((0, Pad(9)), (1, Pad(8)), (210, Pad(7, 3)), (246, Pad(6))));
        var er = new BND4();
        er.Files.Add(Pads((0, Pad(9)), (1, Pad(5)), (210, Pad(3))));
        foreach (int number in new[] { 0, 50, 102, 210 })
            er.Files.Add(new BinderFile(Binder.FileFlags.Flag1, CameraShakes.HavokBase + number, $@"N:\GR\rumble\camera_{number:000}.hkx", short50));
        var added = CameraShakes.Add(er, ds3);
        er = BND4.Read(er.Write());
        BinderFile? File(int id) => er.Files.SingleOrDefault(f => f.ID == id);
        check(added is { Shakes: 3, Shared: 1 } && er.Files.Select(f => f.ID).SequenceEqual([43, 246, 550, 10000, 100000, 100050, 100102, 100210])
              && File(43)!.Bytes.SequenceEqual(sway) && File(43)!.Name == @"N:\GR\rumble\camera_043.sibcam" && File(550)!.Bytes.SequenceEqual(long50) && File(100050)!.Bytes.SequenceEqual(short50),
            "camera shakes: what Elden Ring lacks goes in under DS3's number, another shake under a new one, and Elden Ring's own files stay");
        var pads = CameraShakes.Vibrations.Read(File(CameraShakes.VibrationsId)!.Bytes);
        check(added.Vibrations == 2 && pads.Keys.SequenceEqual([0, 1, 210, 246, 710]) && pads[210].Equals(Pad(3)) && pads[710].Equals(Pad(7, 3)) && pads[246].Equals(Pad(6))
              && added.Clashes.SequenceEqual([1]) && pads[1].Equals(Pad(5)),
            "camera shakes: DS3's vibrations come along with their shakes; one that differs where the port expects none is reported and Elden Ring's stays");
        check(CameraShakes.Add(er, ds3) is { Shakes: 0, Vibrations: 0 }, "camera shakes: a binder that has them gets none twice");

        // Who names a number: a move, a cutscene (a map script's is in the map port's checks).
        byte[] move = [50, 0, 8, 0, 0, 0], other = [50, 0, 8, 0];
        ChrTae.AddErArguments(144, move);
        ChrTae.AddErArguments(67, other);
        check(BitConverter.ToInt16(move) == 550 && move[2] == 8 && BitConverter.ToInt16(other) == 50, "camera shakes: a DS3 move asks for the port's number, and only its shake events do");
        var mqb = new MQB { Resources = [], Cuts = [] };
        var cut = new MQB.Cut();
        var timeline = new MQB.Timeline();
        foreach (var (name, value) in new[] { (CameraShakes.CutsceneParam, 231), (CameraShakes.CutsceneParam, 250), (CameraShakes.CutsceneParam, -1), ("sfxId", 231) })
        {
            var ev = new MQB.Event();
            ev.Parameters.Add(new MQB.Parameter { Name = name, Type = MQB.Parameter.DataType.Int, Value = value });
            timeline.Events.Add(ev);
        }
        cut.Timelines.Add(timeline);
        mqb.Cuts.Add(cut);
        check(CameraShakes.MapCutscene(mqb) == 2 && timeline.Events.Select(e => (int)e.Parameters[0].Value).SequenceEqual([731, 250, -1, 231]),
            "camera shakes: a DS3 cutscene's vibrations are DS3's");
    }
}
