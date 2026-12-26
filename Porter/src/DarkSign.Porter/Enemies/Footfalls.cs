using System.Numerics;
using SoulsAssetPipeline.Animation;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The dust, splashes and grit a DS3 character's feet raise as it walks.
///
/// <para>DS3's engine raises them by itself: it follows the body points on every foot (400 to 409 on the right, 420 to
/// 429 on the left) and shows the floor's effect when one is set down, with the size its NpcParam row names (footStepId).
/// Elden Ring's engine doesn't: its moves say when each foot comes down, with a floor event of number 0 (TAE type 112) at the
/// same body points, and the row's autoFootEffectSfxId is the size. DS3's moves have no such events, and the port cleared
/// the row's size with the template's other footprints, so every ported enemy walked through dust, water and swamp without
/// stirring them.</para>
///
/// <para><see cref="Plants"/> is DS3's own rule on the animation: a foot comes down when it stops swinging forward along the
/// way the body travels, is slower than 4.5 m/s, within 4.5 cm of the floor and has moved since it last stood; it counts
/// again once it has swung forward and left the floor; a quarter of a second passes between two events of a foot.</para>
///
/// Method (RULE 3): read in both programs, 2026-12-24. DarkSoulsIII.exe 1.15.2: the feet's update +0x9ce1c0, its rule
/// +0x9cf010 and +0x9cef60, the body points +0x45b3ad0, footStepId's only reader +0xe35270. eldenring.exe 2.7.2: type
/// 112's handler +0x429aa0, autoFootEffectSfxId's only reader +0xd43df0. Body points 400 and 420 are on both games' models.
/// </summary>
public static class Footfalls
{
    /// <summary>Elden Ring's event: s32 0, s32 body point, 8 bytes 0.</summary>
    public const int EventType = FootEffects.OldEventType;

    private const int EventLength = 16;
    private const float Frame = 1 / 30f, Still = 0.001f, LiftSpeed = 0.01f, PlantSpeed = 0.15f, Near = 0.045f, Left = 0.025f, Moved = 0.025f, Pause = 0.25f;

    /// <summary>A body point DS3's engine follows as a foot: the bone it moves with and its place on it.</summary>
    public sealed record Foot(int Dummy, string Bone, Vector3 Offset);

    public static bool IsFoot(int dummy) => dummy is >= 400 and <= 409 or >= 420 and <= 429;

    /// <summary>The feet of DS3's player (its own table, beside the characters': +0x45b3ab8, points 6 and 5).</summary>
    public static bool IsPlayerFoot(int dummy) => dummy is 5 or 6;

    /// <summary>The feet of a DS3 model.</summary>
    public static List<Foot> Feet(FLVER2 ds3Model, Func<int, bool>? isFoot = null)
    {
        isFoot ??= IsFoot;
        var bind = new Matrix4x4?[ds3Model.Nodes.Count];
        Matrix4x4 World(int i) => bind[i] ??= ds3Model.Nodes[i].ParentIndex is >= 0 and var parent && parent != i
            ? ds3Model.Nodes[i].ComputeLocalTransform() * World(parent) : ds3Model.Nodes[i].ComputeLocalTransform();
        var feet = new List<Foot>();
        foreach (var dummy in ds3Model.Dummies.Where(d => isFoot(d.ReferenceID) && d.AttachBoneIndex >= 0 && d.AttachBoneIndex < ds3Model.Nodes.Count).DistinctBy(d => d.ReferenceID))
        {
            var place = dummy.ParentBoneIndex >= 0 && dummy.ParentBoneIndex < ds3Model.Nodes.Count ? Vector3.Transform(dummy.Position, World(dummy.ParentBoneIndex)) : dummy.Position;
            if (Matrix4x4.Invert(World(dummy.AttachBoneIndex), out var inverse))
                feet.Add(new Foot(dummy.ReferenceID, ds3Model.Nodes[dummy.AttachBoneIndex].Name, Vector3.Transform(place, inverse)));
        }
        return feet;
    }

    /// <summary>A DS3 animation read out frame by frame: every track's local transform, and how it moves the body.</summary>
    public sealed record Clip(int Tracks, int Frames, float Duration, bool Additive, int[] TrackBone, IReadOnlyList<NewBlendableTransform> Samples, IReadOnlyList<Vector4> Motion)
    {
        /// <summary>Where the body has got to at a frame, and how far it has turned about the vertical (radians).</summary>
        public (Vector3 Move, float Turn) MotionAt(int frame)
        {
            float at = Frames > 1 ? (float)frame / (Frames - 1) * (Motion.Count - 1) : 0;
            int from = Math.Clamp((int)at, 0, Motion.Count - 1), to = Math.Min(from + 1, Motion.Count - 1);
            var v = Vector4.Lerp(Motion[from], Motion[to], at - from);
            return (new Vector3(v.X, v.Y, v.Z), v.W);
        }
    }

    /// <summary>Reads a DS3 animation (null: a kind of animation the port doesn't read).</summary>
    public static Clip? Read(byte[] ds3Hkx)
    {
        var objects = HKX.Read(ds3Hkx, HKX.HKXVariation.HKXDS3, false).DataSection.Objects;
        var spline = objects.OfType<HKX.HKASplineCompressedAnimation>().FirstOrDefault();
        var plain = spline is null ? objects.OfType<HKX.HKAInterleavedUncompressedAnimation>().FirstOrDefault() : null;
        if ((spline?.TransformTrackCount ?? plain?.TransformTrackCount ?? 0) is not (> 0 and var tracks))
            return null;
        var samples = spline is not null
            ? SplineCompressedAnimation.ReadSplCmpAnimBytesAndSampleToUncomp(spline.GetData(), tracks, spline.BlockCount, spline.FrameCount, spline.FramesPerBlock)
            : AnimPort.Samples(plain!);
        var binding = objects.OfType<HKX.HKAAnimationBinding>().FirstOrDefault();
        var motion = objects.OfType<HKX.HKADefaultAnimatedReferenceFrame>().FirstOrDefault();
        return new Clip(tracks, samples.Count / tracks, spline?.Duration ?? plain!.Duration, binding is not null && binding.BlendHint.ToString() != "NORMAL",
            binding is not null && binding.TransformTrackToBoneIndices.Size > 0
                ? [.. Enumerable.Range(0, tracks).Select(t => (int)binding.TransformTrackToBoneIndices[t].data)] : [.. Enumerable.Range(0, tracks)],
            samples, motion is null ? [] : [.. Enumerable.Range(0, (int)motion.ReferenceFrameSamples.Size).Select(i => motion.ReferenceFrameSamples[i].Vector)]);
    }

    /// <summary>One foot through an animation, a place a frame: on the body, and in the world the body moves through.</summary>
    public readonly record struct Step(Vector3 Body, Vector3 World, Vector3 Travel);

    /// <summary>When each foot comes down in a DS3 animation (seconds).</summary>
    public static List<(float Time, int Dummy)> Of(byte[] ds3Hkx, AnimPort.Ds3Skeleton skeleton, IReadOnlyList<Foot> feet)
    {
        var falls = new List<(float, int)>();
        if (feet.Count == 0 || Read(ds3Hkx) is not { Frames: > 2 } clip || clip.Additive || clip.Motion.Count == 0)
            return falls;
        float step = clip.Duration / (clip.Frames - 1);
        if (step <= 0)
            return falls;
        foreach (var foot in feet)
        {
            int bone = skeleton.Names.FindIndex(n => n.Equals(foot.Bone, StringComparison.OrdinalIgnoreCase));
            if (bone < 0)
                continue;
            var track = Track(clip, skeleton, bone, foot.Offset);
            falls.AddRange(Plants(track, step).Select(t => (t, foot.Dummy)));
        }
        return [.. falls.OrderBy(f => f.Item1).ThenBy(f => f.Item2)];
    }

    /// <summary>
    /// When each foot comes down in each of a character's DS3 animations, by file name; an animation without a step is
    /// left out, one that can't be read is in <paramref name="unread"/>. Kept in the build cache, one entry a character.
    /// </summary>
    internal static Dictionary<string, List<(float Time, int Dummy)>> OfAll(BuildCache.Bundle cache, IReadOnlyDictionary<string, byte[]> ds3Hkx,
        byte[] skeletonHkx, IReadOnlyList<Foot> feet, out List<string> unread)
    {
        var names = ds3Hkx.Keys.Order(StringComparer.Ordinal).ToList();
        var packed = cache.GetOrAdd("footfalls", key =>
        {
            key.Add(BuildCache.CodeFingerprint("Footfalls"));
            key.Add(BuildCache.CodeFingerprint("AnimLibraries"));
            key.Add(string.Join(";", feet.Select(f => FormattableString.Invariant($"{f.Dummy} {f.Bone} {f.Offset.X:R} {f.Offset.Y:R} {f.Offset.Z:R}"))));
            key.Add(skeletonHkx);
            foreach (var name in names)
            {
                key.Add(name);
                key.Add(ds3Hkx[name]);
            }
        }, () =>
        {
            var skeleton = AnimPort.ReadDs3Skeleton(skeletonHkx);
            using var stream = new MemoryStream();
            using var bw = new BinaryWriter(stream);
            foreach (var name in names)
            {
                List<(float Time, int Dummy)>? falls = null;
                try { falls = Of(ds3Hkx[name], skeleton, feet); }
                catch (Exception e) when (e is not OutOfMemoryException) { }
                bw.Write(falls?.Count ?? -1);
                foreach (var (time, dummy) in falls ?? [])
                {
                    bw.Write(time);
                    bw.Write(dummy);
                }
            }
            bw.Flush();
            return stream.ToArray();
        });
        var all = new Dictionary<string, List<(float, int)>>(StringComparer.OrdinalIgnoreCase);
        unread = [];
        using var br = new BinaryReader(new MemoryStream(packed));
        foreach (var name in names)
            switch (br.ReadInt32())
            {
                case < 0:
                    unread.Add(name);
                    break;
                case > 0 and var count:
                    all[name] = [.. Enumerable.Range(0, count).Select(_ => (br.ReadSingle(), br.ReadInt32()))];
                    break;
            }
        return all;
    }

    /// <summary>A body point's way through the animation.</summary>
    public static List<Step> Track(Clip clip, AnimPort.Ds3Skeleton skeleton, int bone, Vector3 offset)
    {
        // The bone and what it hangs from, up to the root.
        var chain = new List<int>();
        for (int b = bone; b >= 0 && b < skeleton.Parents.Count && chain.Count <= skeleton.Parents.Count; b = skeleton.Parents[b])
            chain.Add(b);
        var tracks = chain.Select(b => Array.IndexOf(clip.TrackBone, b)).ToArray();
        var steps = new List<Step>(clip.Frames);
        for (int f = 0; f < clip.Frames; f++)
        {
            var at = offset;
            for (int i = 0; i < chain.Count; i++)
            {
                var t = tracks[i] >= 0 ? clip.Samples[f * clip.Tracks + tracks[i]] : skeleton.ReferencePose[chain[i]];
                at = Vector3.Transform(at * t.Scale, t.Rotation) + t.Translation;
            }
            var (move, turn) = clip.MotionAt(f);
            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn);
            // Which way the body travels, seen from the body.
            var ahead = clip.MotionAt(Math.Min(f + 1, clip.Frames - 1)).Move - clip.MotionAt(Math.Max(f - 1, 0)).Move;
            steps.Add(new Step(at, Vector3.Transform(at, turned) + move, Vector3.Transform(Flat(ahead), Quaternion.Inverse(turned))));
        }
        return steps;
    }

    /// <summary>
    /// The moments a foot comes down. A walk that ends as it began is followed through a second time and only that
    /// pass counts, as it runs in the game. Any other move starts from a stance: a foot on the floor then is no step.
    /// </summary>
    internal static List<float> Plants(IReadOnlyList<Step> track, float step)
    {
        var plants = new List<float>();
        bool loops = Vector3.Distance(track[0].Body, track[^1].Body) < 0.02f;
        int last = track.Count - 1;
        bool down = !loops && Height(track[0]) < Near && Flat(track[1].World - track[0].World).Length() * (Frame / step) < PlantSpeed;
        float pause = 0;
        Vector3? stood = down ? track[0].World : null;
        for (int pass = loops ? 0 : 1; pass < 2; pass++)
        {
            if (stood is { } s && pass == 1)
                stood = s - (track[last].World - track[0].World);
            for (int f = 1; f <= last; f++)
            {
                pause = MathF.Max(0, pause - step);
                var body = Flat(track[f].Body - track[f - 1].Body) * (Frame / step);
                float speed = Flat(track[f].World - track[f - 1].World).Length() * (Frame / step);
                if (pause > 0 || body.Length() <= Still)
                    continue;
                var travel = track[f].Travel;
                float along = travel.Length() > 1e-5f ? Vector3.Dot(Vector3.Normalize(body), Vector3.Normalize(travel)) : 0;
                float height = Height(track[f]);
                if (down)
                {
                    if (along > 0 && speed >= LiftSpeed && height > Left)
                        (down, pause) = (false, Pause);
                }
                else if (along < 0 && speed < PlantSpeed && height < Near && (stood is not { } was || Vector3.Distance(was, track[f].World) >= Moved))
                {
                    (down, pause, stood) = (true, Pause, track[f].World);
                    if (pass == 1)
                        plants.Add(f * step);
                }
            }
        }
        return plants;
    }

    /// <summary>Over the floor the body stands on; a body that rises (a leap) leaves it.</summary>
    private static float Height(Step s) => MathF.Max(s.Body.Y, s.World.Y);

    private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

    /// <summary>
    /// The effect of the row's steps: DS3's size (footStepId, 1 to 4), under the number its effects have in Elden Ring's
    /// table (<see cref="FootEffects.Column"/>). -1 is none.
    /// </summary>
    public static bool SetSize(PARAM.Row ds3Npc, PARAM.Row erNpc)
    {
        int size = FootEffects.Column(ParamDefaults.Int(ds3Npc, "footStepId")) ?? -1;
        ParamDefaults.Set(erNpc, "autoFootEffectSfxId", size);
        return size > 0;
    }

    /// <summary>Elden Ring's event for a foot that comes down.</summary>
    public static TAE.Event Event(float time, int dummy)
    {
        var bytes = new byte[EventLength];
        BitConverter.GetBytes(dummy).CopyTo(bytes, 4);
        return new TAE.Event(time, time + Frame, EventType, 0, bytes, false);
    }
}
