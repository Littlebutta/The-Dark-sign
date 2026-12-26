using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>enemy-selftest's checks of <see cref="EnemyPoses"/>: a body in the same place is no difference, one elsewhere is.</summary>
public static class EnemyPosesSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        static EnemyPoses.Pose At(float x, float y, float z, float turn = 0) => new(new(x, y, z), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn), Vector3.One);
        // An arm: a shoulder at 1.5 m, a hand 0.5 m out. The port's skeleton has a bone more in between, resting in place.
        var ds3 = new EnemyPoses.Skeleton(["Root", "Arm", "Hand"], [At(0, 0, 0), At(0, 1.5f, 0), At(0.5f, 0, 0)], [-1, 0, 1]);
        var port = new EnemyPoses.Skeleton(["Root", "Twist", "Arm", "Hand"], [At(0, 0, 0), At(0, 0, 0), At(0, 1.5f, 0), At(0.5f, 0, 0)], [-1, 0, 1, 2]);
        FLVER2 Body(params short[] bones)
        {
            var flver = new FLVER2();
            flver.Nodes.Add(new FLVER.Node { Name = "Root", ParentIndex = -1, Scale = Vector3.One });
            flver.Nodes.Add(new FLVER.Node { Name = "Arm", ParentIndex = 0, Translation = new(0, 1.5f, 0), Scale = Vector3.One });
            flver.Nodes.Add(new FLVER.Node { Name = "Hand", ParentIndex = 1, Translation = new(0.5f, 0, 0), Scale = Vector3.One });
            flver.Nodes.Add(new FLVER.Node { Name = "Mesh", ParentIndex = -1, Scale = Vector3.One });
            foreach (var bone in bones)
                flver.Dummies.Add(new FLVER.Dummy { ReferenceID = 100, ParentBoneIndex = -1, AttachBoneIndex = bone, Position = new(1.5f, 1.5f, 0) });
            return flver;
        }
        var points = EnemyPoses.Points(Body(2, 2, 3), ds3);
        check("enemy bodies: a point is on the bone it follows, one metre out from the hand; the second with its number is told apart, one on no bone is left out",
            points.Count == 2 && points[0] is { Id: 100, Nth: 1, Bone: 2 } && points[1].Nth == 2 && Vector3.Distance(points[0].Local, new(1, 0, 0)) < 1e-5f
            && EnemyPoses.Points(Body(2), ds3, new HashSet<string> { "Arm" }).Count == 0 && EnemyPoses.Points(Body(2), port)[0].Bone == 3);

        // The arm swings up a quarter turn in two frames, half a second.
        EnemyPoses.Clip Swing(int arm, float turn = MathF.PI / 2, float seconds = 0.5f, bool adds = false, Vector4[]? travel = null, float y = 1.5f) =>
            new(seconds, 2, [arm], [At(0, 1.5f, 0), At(0, y, 0, turn)], adds, travel ?? [Vector4.Zero, new(0, 0, 2, 0)]);
        var pairs = points.Zip(EnemyPoses.Points(Body(2, 2, 3), port)).ToList();
        (string What, string How) Found(EnemyPoses.Clip made, EnemyPoses.Clip? own = null) => EnemyPoses.Differs(own ?? Swing(1), ds3, made, port, pairs);
        var tip = ds3.World(Swing(1).At(1, ds3))[2].Place(points[0].Local);
        check("enemy bodies: the swung hand's point stands where the arm took it, and the same swing on a skeleton with a bone more is no difference",
            Vector3.Distance(tip, new(0, 3, 0)) < 1e-4f && Found(Swing(2)) == ("", ""));
        check("enemy bodies: a track on the wrong bone, another turn, length, way or kind of clip is found",
            Found(Swing(3)).What == "bodies in another place during a move" && Found(Swing(2, 1.5f)) is { What.Length: > 0 } less && less.How.Contains("point 100 on Hand 0.1")
            && Found(Swing(2, seconds: 0.6f)).What == "moves of another length" && Found(Swing(2, adds: true)).What.StartsWith("moves that are laid over")
            && Found(Swing(2, travel: [Vector4.Zero, new(0, 0, 1, 0)])).How == "DS3 goes (0.00, 0.00, 2.00) m, port goes (0.00, 0.00, 1.00) m"
            && Found(Swing(2, travel: [])).How.EndsWith("port stays"));
        check("enemy bodies: a part DS3 itself has no number for may be anywhere, but in the port every part has one",
            Found(Swing(2), Swing(1, y: float.NaN)) == ("", "") && Found(Swing(2, y: float.NaN)).What == "bodies in another place during a move"
            && Found(Swing(2, y: float.NaN), Swing(1, y: float.NaN)).What == "bodies in another place during a move");
        // Two bounds of a curve without a number, one that never changes, and packed steps that only look like one.
        static byte[] File(params uint[] words) => words.SelectMany(BitConverter.GetBytes).ToArray();
        uint hidden = BitConverter.SingleToUInt32Bits(ClipNumbers.Hidden);
        byte[] whole = File(1, 0xFFC00000, 2, 0x7F800000, 0x7F800000), broken = [.. File(5, 0xFFC00000, 0xFFC00000, 6, 0xFFC00000, 7, 0x7FC00000, 0xFFC00000, 0xFFC00000), 9, 9];
        check("enemy bodies: DS3's invalid numbers for a hidden bone become a hundredth, a lone look-alike and a file without any stay",
            ReferenceEquals(ClipNumbers.Mend(whole, out int none), whole) && none == 0
            && ClipNumbers.Mend(broken, out int five).SequenceEqual((byte[])[.. File(5, hidden, hidden, 6, 0xFFC00000, 7, hidden, hidden, hidden), 9, 9]) && five == 5
            && BitConverter.ToUInt32(broken, 4) == 0xFFC00000);

        var moves = Enumerable.Range(0, 100).ToList();
        var picked = EnemyPoses.Pick(moves, m => m >= 60, 12);
        check("enemy bodies: a dozen moves, mostly attacks, spread over all; every move when asked for more than there are",
            picked.Count == 12 && picked.Count(m => m >= 60) == 9 && picked.Distinct().Count() == 12 && picked.Max() >= 90
            && EnemyPoses.Pick(moves, m => m >= 60, int.MaxValue).Count == 100 && EnemyPoses.Pick(moves, m => m >= 98, 12).Count == 12);
    }
}
