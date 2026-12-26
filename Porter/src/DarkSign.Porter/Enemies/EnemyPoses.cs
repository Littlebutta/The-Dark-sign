using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsAssetPipeline.Animation;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Where a ported enemy's body is during its moves, against DS3's (part of <see cref="EnemyParity"/>). Both games hang
/// hits, shots, effects and lock points on points of the model ("dummy polygons"), each on a bone the animation moves. So the
/// same event at the same moment still hits elsewhere when a bone hangs, rests or turns differently in the port.
///
/// <para>The DS3 clip is played on DS3's skeleton and the ported clip on the ported one, both read back from the files the
/// games get, and every point of the model is compared in space at moments spread over the move, with the way the move
/// carries the character along (its "root motion") and the move's length.</para>
///
/// <para>A fault of this kind sits in the skeleton or in how tracks are laid onto it, so it shows in nearly every move of a
/// character: the build's own check takes <see cref="Sampled"/> moves of each, those with attacks first; "enemy-diag parity all"
/// takes every move.</para>
/// </summary>
public static class EnemyPoses
{
    /// <summary>Moves the build's check plays per character.</summary>
    public const int Sampled = 12;

    /// <summary>Moments compared within a move: its first and last frame and evenly between.</summary>
    private const int Moments = 6;

    /// <summary>Further apart than this (metres) is another place; the nine characters measured by hand differ by less than a tenth of a millimetre.</summary>
    private const float Apart = 0.02f;

    /// <summary>A bone's place under its parent, or in the character's space.</summary>
    internal readonly record struct Pose(Vector3 At, Quaternion Turn, Vector3 Size)
    {
        public Vector3 Place(Vector3 local) => At + Vector3.Transform(Size * local, Turn);
        public Pose Under(Pose parent) => new(parent.Place(At), Quaternion.Normalize(parent.Turn * Turn), parent.Size * Size);
        public static Pose Of(NewBlendableTransform t) => new(t.Translation, Quaternion.Normalize(t.Rotation), t.Scale);
        public static Pose Of(hkQsTransform t) => new(new(t.m_translation.X, t.m_translation.Y, t.m_translation.Z), Quaternion.Normalize(t.m_rotation),
            new(t.m_scale.X, t.m_scale.Y, t.m_scale.Z));
    }

    /// <summary>A skeleton: names, the pose at rest (each bone under its parent) and the parents.</summary>
    internal sealed record Skeleton(IReadOnlyList<string> Names, Pose[] Rest, IReadOnlyList<short> Parents)
    {
        /// <summary>Where every bone is in the character's space (parents stand before their children in both games' files).</summary>
        public Pose[] World(Pose[] local)
        {
            var world = new Pose[local.Length];
            for (int i = 0; i < local.Length; i++)
                world[i] = i < Parents.Count && Parents[i] >= 0 && Parents[i] < i ? local[i].Under(world[Parents[i]]) : local[i];
            return world;
        }
    }

    /// <summary>A point of the model: its number, the how-manieth with that number, the bone it follows and its place on that bone.</summary>
    internal sealed record Point(int Id, int Nth, int Bone, Vector3 Local);

    /// <summary>A move read for comparison: every frame's transform per track, the bone each track moves, and the way it carries the character.</summary>
    internal sealed record Clip(float Duration, int Frames, IReadOnlyList<int> Bones, IReadOnlyList<Pose> Tracks, bool Adds, IReadOnlyList<Vector4> Travel)
    {
        /// <summary>The skeleton's bones in frame <paramref name="frame"/>: those without a track rest.</summary>
        public Pose[] At(int frame, Skeleton skeleton)
        {
            var pose = (Pose[])skeleton.Rest.Clone();
            for (int t = 0; t < Bones.Count; t++)
                if (Bones[t] >= 0 && Bones[t] < pose.Length)
                    pose[Bones[t]] = Tracks[frame * Bones.Count + t];
            return pose;
        }
    }

    /// <summary>The model's points that follow a bone of the skeleton. <paramref name="loose"/>: bones a cloth moves in the game, whose points no file places.</summary>
    internal static List<Point> Points(FLVER2 model, Skeleton skeleton, IReadOnlySet<string>? loose = null)
    {
        var bones = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < skeleton.Names.Count; i++)
            bones.TryAdd(skeleton.Names[i], i);
        bool Loose(int bone)
        {
            for (; bone >= 0; bone = bone < skeleton.Parents.Count ? skeleton.Parents[bone] : -1)
                if (loose!.Contains(skeleton.Names[bone]))
                    return true;
            return false;
        }
        var points = new List<Point>();
        var seen = new Dictionary<int, int>();
        foreach (var dummy in model.Dummies)
        {
            int nth = seen[dummy.ReferenceID] = seen.GetValueOrDefault(dummy.ReferenceID) + 1;
            if (dummy.AttachBoneIndex < 0 || dummy.AttachBoneIndex >= model.Nodes.Count || !bones.TryGetValue(model.Nodes[dummy.AttachBoneIndex].Name, out int bone)
                || loose is { Count: > 0 } && Loose(bone))
                continue;
            var rest = dummy.ParentBoneIndex >= 0 ? Vector3.Transform(dummy.Position, WeaponNodes.World(model.Nodes, dummy.ParentBoneIndex)) : dummy.Position;
            Matrix4x4.Invert(WeaponNodes.World(model.Nodes, dummy.AttachBoneIndex), out var inverse);
            points.Add(new Point(dummy.ReferenceID, nth, bone, Vector3.Transform(rest, inverse)));
        }
        return points;
    }

    /// <summary>
    /// How two games' versions of a move differ: "" when they don't. <paramref name="pairs"/> are the same points of both models.
    /// </summary>
    internal static (string What, string How) Differs(Clip ds3, Skeleton ds3Bones, Clip port, Skeleton portBones, IReadOnlyList<(Point Ds3, Point Port)> pairs)
    {
        if (ds3.Adds != port.Adds)
            return ("moves that are laid over others in one game only", ds3.Adds ? "only in DS3" : "only in the port");
        if (MathF.Abs(ds3.Duration - port.Duration) > 0.01f || ds3.Frames != port.Frames)
            return ("moves of another length", $"DS3 {Number(ds3.Duration)} s, port {Number(port.Duration)} s");
        if (ds3.Travel.Count != port.Travel.Count || ds3.Travel.Zip(port.Travel).Any(t => Vector4.Distance(t.First, t.Second) > Apart))
            return ("moves that carry the character another way", $"DS3 {Way(ds3)}, port {Way(port)}");
        // A clip laid over another one holds differences to it: there is no body to place by itself.
        if (ds3.Adds || pairs.Count == 0)
            return ("", "");
        float most = 0;
        var how = "";
        for (int m = 0; m < Moments; m++)
        {
            int frame = (ds3.Frames - 1) * m / (Moments - 1);
            Pose[] a = ds3Bones.World(ds3.At(frame, ds3Bones)), b = portBones.World(port.At(frame, portBones));
            foreach (var (d, p) in pairs)
            {
                var (want, have) = (a[d.Bone].Place(d.Local), b[p.Bone].Place(p.Local));
                // DS3's own clips have no number for some hidden parts (the Pus of Man inside Gundyr while it doesn't show).
                if (float.IsNaN(want.Length()) && float.IsNaN(have.Length()))
                    continue;
                float apart = Vector3.Distance(want, have);
                if (apart > most || float.IsNaN(apart))
                    (most, how) = (float.IsNaN(apart) ? float.MaxValue : apart, $"point {d.Id} on {ds3Bones.Names[d.Bone]} {Number(apart)} m off at "
                        + $"{Number(ds3.Frames > 1 ? ds3.Duration * frame / (ds3.Frames - 1) : 0)} s");
            }
        }
        return most > Apart ? ("bodies in another place during a move", how) : ("", "");

        static string Way(Clip clip) => clip.Travel.Count == 0 ? "stays" : $"goes ({Number(clip.Travel[^1].X)}, {Number(clip.Travel[^1].Y)}, {Number(clip.Travel[^1].Z)}) m";
    }

    private static string Number(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>The moves to play: those with attacks first, spread evenly over the character's moves; all of them when there are no more than <paramref name="count"/>.</summary>
    internal static List<T> Pick<T>(IReadOnlyList<T> moves, Func<T, bool> attacks, int count)
    {
        var first = moves.Where(attacks).ToList();
        var rest = moves.Where(m => !attacks(m)).ToList();
        // A quarter of the moves at least are walks, turns and reactions.
        int hits = Math.Min(first.Count, Math.Max(count - rest.Count, (int)(count * 3L / 4)));
        return [.. Spread(first, hits), .. Spread(rest, count - hits)];

        static IEnumerable<T> Spread(List<T> all, int n) => n >= all.Count ? all : Enumerable.Range(0, n).Select(i => all[(int)((long)i * all.Count / n)]);
    }

    /// <summary>
    /// Compares a character's body in both games. <paramref name="port"/> are its binders as the build wrote them,
    /// <paramref name="ds3Moves"/> and <paramref name="portMoves"/> the moves and the files they play.
    /// </summary>
    /// <returns>The differences and how many moves were played.</returns>
    internal static (List<EnemyParity.Finding> Findings, int Played) Compare(IReadOnlyList<BinderFile> ds3Files, BND4 ds3Body, IReadOnlyList<BND4> port, BND4 portBody,
        IReadOnlyDictionary<(int Section, int Id), ChrPort.Ds3Move> ds3Moves, IReadOnlyDictionary<(int Section, int Id), ChrPort.Ds3Move> portMoves, int count)
    {
        static FLVER2 Model(BND4 body) => FLVER2.Read(body.Files.First(f => FLVER2.Is(f.Bytes)).Bytes);
        static bool Named(BinderFile file, string name) => ItemText.Leaf(file.Name).Equals(name, StringComparison.OrdinalIgnoreCase);
        static byte[]? Compendium(BND4 binder) => binder.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;

        var from = AnimPort.ReadDs3Skeleton(ds3Files.First(f => Named(f, "skeleton.hkx")).Bytes);
        var ds3Bones = new Skeleton(from.Names, from.ReferencePose.Select(Pose.Of).ToArray(), from.Parents);
        var holder = port.First(b => b.Files.Any(f => Named(f, "skeleton.hkx")));
        AnimPort.ErSkeleton to;
        lock (AnimPort.HavokLock)
            to = AnimPort.ReadErSkeleton(holder.Files.First(f => Named(f, "skeleton.hkx")).Bytes, Compendium(holder));
        var portBones = new Skeleton(to.Names, to.ReferencePose.Select(Pose.Of).ToArray(), to.Parents);

        // What a cloth moves in the game: DS3's hangs loose there, the port's hangs on the body (ClothBones).
        var loose = ds3Body.Files.Where(f => f.Name.EndsWith("_c.hkx", StringComparison.OrdinalIgnoreCase)).SelectMany(f => ClothBones.Read(f.Bytes))
            .SelectMany(c => c.Driven).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var have = Points(Model(portBody), portBones).ToDictionary(p => (p.Id, p.Nth));
        var pairs = new List<(Point, Point)>();
        var lost = new List<Point>();
        foreach (var point in Points(Model(ds3Body), ds3Bones, loose))
            if (have.TryGetValue((point.Id, point.Nth), out var same))
                pairs.Add((point, same));
            else
                lost.Add(point);

        var files = new Dictionary<(int, int), (byte[] Bytes, byte[]? Compendium)>();
        foreach (var binder in port)
            foreach (var file in binder.Files.Where(f => ChrPort.IsMoveFile(ItemText.Leaf(f.Name)) && f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)))
                files.TryAdd(ChrPort.MoveKey(ItemText.Leaf(file.Name)), (file.Bytes, Compendium(binder)));
        var ds3Clips = new Dictionary<(int, int), byte[]>();
        foreach (var file in ds3Files.Where(f => ChrPort.IsMoveFile(ItemText.Leaf(f.Name)) && f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)))
            ds3Clips.TryAdd(ChrPort.MoveKey(ItemText.Leaf(file.Name)), file.Bytes);

        // Two moves that play the same file are one body.
        var moves = ds3Moves.Where(m => portMoves.ContainsKey(m.Key) && ds3Clips.ContainsKey(m.Value.Hkx) && files.ContainsKey(portMoves[m.Key].Hkx))
            .OrderBy(m => m.Key).DistinctBy(m => (m.Value.Hkx, portMoves[m.Key].Hkx)).ToList();
        var found = new ConcurrentBag<(string What, string Move, string How)>();
        int played = 0;
        foreach (var (key, move) in Pick(moves, m => m.Value.Events.Any(e => EnemyParity.Attack(e) is >= 0), count))
        {
            var name = $"a{key.Section:D3}_{key.Id:D6}";
            // DS3's few uncompressed clips are written uncompressed: nothing here reads those.
            if (ReadDs3(ds3Clips[move.Hkx]) is not { } own || ReadPort(files[portMoves[key].Hkx]) is not { } made)
                continue;
            played++;
            if (Differs(own, ds3Bones, made, portBones, pairs) is { What.Length: > 0 } differs)
                found.Add((differs.What, name, differs.How));
        }
        var findings = found.GroupBy(f => f.What).Select(g => new EnemyParity.Finding(g.Key, g.Count(),
            string.Join("; ", g.OrderBy(f => f.Move, StringComparer.Ordinal).Take(6).Select(f => $"{f.Move} {f.How}")), true)).OrderByDescending(f => f.Count).ToList();
        if (lost.Count > 0)
            findings.Insert(0, new EnemyParity.Finding("points of the body lost", lost.Count, string.Join("; ", lost.Take(6).Select(p => $"{p.Id} on {ds3Bones.Names[p.Bone]}")), true));
        return (findings, played);
    }

    /// <summary>A DS3 clip, or null when it isn't spline-compressed.</summary>
    internal static Clip? ReadDs3(byte[] bytes)
    {
        var objects = HKX.Read(bytes, HKX.HKXVariation.HKXDS3, false).DataSection.Objects;
        if (objects.OfType<HKX.HKASplineCompressedAnimation>().FirstOrDefault() is not { FrameCount: > 0 } clip)
            return null;
        var binding = objects.OfType<HKX.HKAAnimationBinding>().FirstOrDefault();
        var travel = objects.OfType<HKX.HKADefaultAnimatedReferenceFrame>().FirstOrDefault();
        int tracks = clip.TransformTrackCount;
        return new Clip(clip.Duration, clip.FrameCount,
            Enumerable.Range(0, tracks).Select(t => binding is not null && binding.TransformTrackToBoneIndices.Size > 0 ? binding.TransformTrackToBoneIndices[t].data : t).ToList(),
            SplineCompressedAnimation.ReadSplCmpAnimBytesAndSampleToUncomp(clip.GetData(), tracks, clip.BlockCount, clip.FrameCount, clip.FramesPerBlock).Select(Pose.Of).ToList(),
            binding is not null && (int)binding.BlendHint != 0,
            travel is null ? [] : Enumerable.Range(0, (int)travel.ReferenceFrameSamples.Size).Select(i => travel.ReferenceFrameSamples[i].Vector).ToList());
    }

    /// <summary>A ported clip, or null when it isn't spline-compressed.</summary>
    private static Clip? ReadPort((byte[] Bytes, byte[]? Compendium) file)
    {
        hkaAnimationContainer container;
        lock (AnimPort.HavokLock)
            container = AnimPort.Container((hkRootLevelContainer)AnimPort.ReadEr(file.Bytes, file.Compendium));
        if (container.m_animations.First() is not hkaSplineCompressedAnimation { m_numFrames: > 0 } clip)
            return null;
        var binding = container.m_bindings.First()!;
        return new Clip(clip.m_duration, clip.m_numFrames, binding.m_transformTrackToBoneIndices.Select(b => (int)b).ToList(), SplineTranscode.Sample(clip).Select(Pose.Of).ToList(),
            binding.m_blendHint != hkaAnimationBinding.BlendHint.NORMAL, clip.m_extractedMotion is hkaDefaultAnimatedReferenceFrame travel ? travel.m_referenceFrameSamples : []);
    }
}
