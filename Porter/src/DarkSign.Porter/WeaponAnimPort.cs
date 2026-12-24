using System.Collections.Concurrent;
using System.Numerics;
using System.Text.RegularExpressions;
using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The animations a DS3 weapon carries itself: a whip's lash, a bow's bend and string, the Lothric War Banner's flag, the
/// Black Blade's scabbard. Up to 1.0.124x the port left them out, so such a weapon was rigid in hand, in the pose its model
/// is stored in (the war banner stayed rolled up through its art).
/// <para>Both games do it alike (DarkSoulsIII.exe 0xc34500 and 0xc39300, eldenring.exe 0x661e30, 0x9ed240 and 0x9f6ee0, read
/// 2026-12-24): a weapon's parts binder can hold a binder for each of its models (ID 400 + model number, WP_A_0925.anibnd) with
/// the model's skeleton and animations. Each frame the weapon takes the number and time of the move the player plays, and plays its own
/// animation of that number at that time; when it has none, its idle one: a999_000000, or a998_000000 where the game asks for that.
/// So a file only needs its bones and the numbers the ported moves got (Elden Ring's WP_A_0882 has a917_040000 for its art 317).</para>
/// <para>Two steps, as the moves are ported after the models: <see cref="Skeletons"/> gives each converted model its skeleton and
/// idle animations, <see cref="AddMoves"/> adds the rest under the moves' new numbers (<see cref="Play"/>).</para>
/// </summary>
public static partial class WeaponAnimPort
{
    // An animation binder's place in the parts binder (plus its model's number), the skeleton's in it, and where animations start.
    private const int BinderId = 400, SkeletonId = 1_000_000, AnimationId = 1_000_000_000;

    /// <summary>The idle animations, which the game asks for by number: the same in both games.</summary>
    public static readonly int[] Idles = [998_000_000, 999_000_000];

    [GeneratedRegex(@"^a(\d{3})_(\d{6})\.hk[xt]$", RegexOptions.IgnoreCase)]
    private static partial Regex Leaf();

    /// <summary>An animation file's number (a260_038400.hkx is 260038400), or null for any other file.</summary>
    public static int? NumberOf(string name) =>
        Leaf().Match(ItemText.Leaf(name)) is { Success: true } m ? int.Parse(m.Groups[1].Value) * 1_000_000 + int.Parse(m.Groups[2].Value) : null;

    /// <summary>A model's animation binder in DS3's parts binder, or nothing.</summary>
    public static BND4? Ds3Binder(IBinder parts, int model) =>
        parts.Files.FirstOrDefault(f => f.ID == BinderId + model && f.Name.EndsWith(".anibnd", StringComparison.OrdinalIgnoreCase)) is { } file
            ? BND4.Read(DCX.Is(file.Bytes) ? DCX.Decompress(file.Bytes).ToArray() : file.Bytes) : null;

    /// <summary>
    /// DS3's skeleton or animation file as Elden Ring's. The bones stay DS3's, and the two games' spline data is the same format
    /// (<see cref="SplineTranscode"/>), so it is the file's objects written the new way.
    /// </summary>
    public static byte[] Convert(byte[] ds3Hkx)
    {
        var root = new HavokUp().Up<hkRootLevelContainer>(Maps.CollisionPort.ReadDs3(ds3Hkx));
        lock (AnimPort.HavokLock)
            return Maps.CollisionPort.Write(root, xml: false);
    }

    /// <summary>An animation binder as Elden Ring's weapons have it, with these files.</summary>
    public static BinderFile Binder(int model, string folder, string tag, SoulsFormats.Binder.FileFlags flags, byte[] skeleton, IEnumerable<(int Number, byte[] Hkx)> animations)
    {
        var bnd = new BND4
        {
            Version = "07D7R6", Unicode = true, Extended = 4,
            Format = SoulsFormats.Binder.Format.IDs | SoulsFormats.Binder.Format.Names1 | SoulsFormats.Binder.Format.Names2 | SoulsFormats.Binder.Format.Compression,
        };
        bnd.Files.Add(new BinderFile(flags, SkeletonId, $@"{folder}hkx\Skeleton.hkx", skeleton));
        foreach (var (number, hkx) in animations.OrderBy(a => a.Number))
            bnd.Files.Add(Animation(flags, folder, number, hkx));
        return new BinderFile(flags, BinderId + model, $"{folder}{tag}{(model > 0 ? $"_{model}" : "")}.anibnd", bnd.Write());
    }

    private static BinderFile Animation(SoulsFormats.Binder.FileFlags flags, string folder, int number, byte[] hkx) =>
        new(flags, AnimationId + number, $@"{folder}hkx\a{number / 1_000_000:D3}_{number % 1_000_000:D6}.hkx", hkx);

    /// <summary>The binders of a weapon's models that have animations in DS3, with the skeletons and the idle animations.</summary>
    /// <param name="models">The models that move by them.</param>
    /// <param name="folder">The models' folder in the binder's names, with its last backslash.</param>
    /// <param name="tag">The ported weapon, "WP_A_9107".</param>
    public static List<BinderFile> Skeletons(IBinder ds3Parts, IEnumerable<int> models, SoulsFormats.Binder.FileFlags flags, string folder, string tag)
    {
        var made = new List<BinderFile>();
        foreach (int model in models.Order())
            if (Ds3Binder(ds3Parts, model) is { } ds3 && SkeletonOf(ds3) is { } skeleton)
                made.Add(Binder(model, folder, tag, flags, Convert(skeleton),
                    ds3.Files.Select(f => (Number: NumberOf(f.Name), f.Bytes)).Where(f => f.Number is { } n && Idles.Contains(n)).Select(f => (f.Number!.Value, Convert(f.Bytes)))));
        return made;
    }

    private static byte[]? SkeletonOf(BND4 ds3) =>
        ds3.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase))?.Bytes;

    /// <summary>
    /// Hangs a model on its skeleton: every mesh that hangs on one node as a whole is weighted to that node instead, its vertices
    /// in the model's space, as the meshes of all of Elden Ring's weapons with bones are. Returns how many were changed.
    /// </summary>
    public static int Weigh(FLVER2 flver)
    {
        var layouts = new Dictionary<int, int>();
        int changed = 0;
        foreach (var mesh in flver.Meshes.Where(m => !m.UseBoneWeights))
        {
            foreach (var v in mesh.Vertices)
            {
                int node = WeaponNodes.NodeOf(mesh, v);
                if (node < 0 || node > byte.MaxValue || node >= flver.Nodes.Count)
                    throw new InvalidDataException($"a vertex hangs on node {node} of {flver.Nodes.Count}");
                WeaponNodes.Move(v, WeaponNodes.World(flver.Nodes, node));
                v.BoneIndices = new FLVER.VertexBoneIndices { [0] = node };
                v.BoneWeights = new FLVER.VertexBoneWeights { [0] = 1 };
            }
            mesh.UseBoneWeights = true;
            mesh.BoneIndices.Clear();
            // The two members sit after the tangents (the layout of Elden Ring's WP_A_0800), once for a layout several meshes share.
            var buffer = mesh.VertexBuffers[0];
            if (!layouts.TryGetValue(buffer.LayoutIndex, out int layout))
            {
                var with = new FLVER2.BufferLayout();
                with.AddRange(flver.BufferLayouts[buffer.LayoutIndex].Where(m => m.Semantic is not (FLVER.LayoutSemantic.BoneIndices or FLVER.LayoutSemantic.BoneWeights)));
                int after = with.FindLastIndex(m => m.Semantic is FLVER.LayoutSemantic.Position or FLVER.LayoutSemantic.Normal or FLVER.LayoutSemantic.Tangent or FLVER.LayoutSemantic.Bitangent) + 1;
                with.Insert(after, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0));
                with.Insert(after, new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0));
                layouts[buffer.LayoutIndex] = layout = flver.BufferLayouts.Count;
                flver.BufferLayouts.Add(with);
            }
            mesh.VertexBuffers[0] = new FLVER2.VertexBuffer(layout);
            changed++;
        }
        return changed;
    }

    // The ported moves: the DS3 numbers each new number stands for, the entry's own first, then the file's it plays.
    private static readonly ConcurrentDictionary<int, int[]> Moves = new();
    // Elden Ring's moves and the DS3 ones they pair with, by number in their section.
    private static IReadOnlyDictionary<int, int> _pairs = new Dictionary<int, int>();

    /// <summary>Forgets the last port's moves. <paramref name="pairs"/>: the DS3 move each of Elden Ring's pairs with.</summary>
    public static void Start(IReadOnlyDictionary<int, int> pairs)
    {
        Moves.Clear();
        _pairs = pairs;
    }

    /// <summary>A ported move plays under a new number: DS3's weapons play their animation for it under that one too.</summary>
    /// <param name="ds3Number">The DS3 entry's own number.</param>
    /// <param name="ds3File">The animation file it plays, "a043_030000.hkx".</param>
    public static void Play(int section, int id, int ds3Number, string ds3File) =>
        Moves[section * 1_000_000 + id] = NumberOf(ds3File) is { } file && file != ds3Number ? [ds3Number, file] : [ds3Number];

    /// <summary>
    /// The new numbers a weapon's own animations are played under. <paramref name="own"/>: DS3's numbers; <paramref name="sections"/>:
    /// the sections the ported weapon plays its moves from. Moves every weapon shares (section 0) go by the pairs, and so do all of a
    /// weapon's that keeps Elden Ring's moves (<paramref name="keeps"/>: Elden Ring's section and the DS3 one that stands for it).
    /// </summary>
    public static Dictionary<int, List<int>> Numbers(IReadOnlyCollection<int> own, IReadOnlySet<int> sections, (int Er, int Ds3)? keeps)
    {
        var has = own.ToHashSet();
        var under = own.ToDictionary(n => n, _ => new List<int>());
        foreach (var (number, ds3) in Moves.Where(m => sections.Contains(m.Key / 1_000_000)))
            if (ds3.FirstOrDefault(has.Contains, -1) is >= 0 and var plays)
                under[plays].Add(number);
        foreach (var (er, ds3) in keeps is { } k ? new[] { (0, 0), k } : [(0, 0)])
            foreach (var (erMove, ds3Move) in _pairs)
                if (has.Contains(ds3 * 1_000_000 + ds3Move) && !Moves.ContainsKey(er * 1_000_000 + erMove))
                    under[ds3 * 1_000_000 + ds3Move].Add(er * 1_000_000 + erMove);
        foreach (var number in Idles.Where(has.Contains))
            under[number].Add(number);
        return under;
    }

    /// <summary>Adds DS3's own animations to every converted weapon that has them, under the numbers its ported moves play. Runs once the moves are ported.</summary>
    public static void AddMoves(PorterContext ctx, GameArchives ds3, IReadOnlyList<WeaponPlan> plans, PARAM ds3Weapons, PARAM erWeapons, PARAM? erArts)
    {
        var lines = new ConcurrentDictionary<int, string>();
        int weapons = 0, files = 0, failed = 0;
        Parallel.ForEach(plans.Where(p => p.Status is "port" or WeaponPort.Look), Parallelism.Options, plan =>
        {
            var ds3Path = ModelPort.PartsPath(System.Convert.ToInt32(ds3Weapons[plan.Ds3Id]!["equipModelId"].Value));
            var path = ctx.ModPath(["parts", ModelPort.PartsPath(plan.NewModelId!.Value)[7..]]);
            try
            {
                if (!ds3.Contains(ds3Path) || !File.Exists(path))
                    return;
                var source = BND4.Read(ds3.Read(ds3Path));
                if (Ds3Binder(source, 0) is null && Ds3Binder(source, 1) is null)
                    return;
                var row = erWeapons[plan.NewId!.Value]!;
                int category = Field(row, "wepmotionCategory"), own = Field(row, "spAtkcategory");
                var sections = new HashSet<int> { category, own };
                if (erArts?[Field(row, "swordArtsParamId")] is { } art)
                    sections.Add(MovesetPort.ArtSection(art));
                // A weapon without a moveset of its own (DS3's people hold some as looks, some had no room) plays Elden Ring's moves.
                (int, int)? keeps = Moves.Keys.Any(m => m / 1_000_000 == own) ? null : (category, Field(ds3Weapons[plan.Ds3Id]!, "wepmotionCategory"));

                var packed = File.ReadAllBytes(path);
                var bnd = BND4.Read(DCX.Decompress(packed, out DCX.CompressionInfo compression));
                var (notes, added) = Add(bnd, source, sections, keeps);
                Interlocked.Add(ref files, added);
                if (notes.Count == 0)
                    return;
                if (added > 0)
                {
                    File.WriteAllBytes(path, DcxPack.Compress(bnd.Write(), compression));
                    Interlocked.Increment(ref weapons);
                }
                lines[plan.Ds3Id] = $"weapon animations: {plan.Name} (wp_a_{plan.NewModelId:D4}): {string.Join("; ", notes)}";
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Interlocked.Increment(ref failed);
                lines[plan.Ds3Id] = $"weapon animations: FAIL {plan.Name} (wp_a_{plan.NewModelId:D4}): {ex.GetType().Name}: {ex.Message}; it keeps its idle pose";
            }
        });
        foreach (var (_, line) in lines.OrderBy(l => l.Key))
            Console.WriteLine(line);
        Console.WriteLine($"weapon animations: {weapons} weapons move by DS3's own animations ({files} files), {failed} failed");
    }

    /// <summary>Offline checks (moveset-selftest).</summary>
    public static int SelfTest()
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
        Check(NumberOf(@"N:\FDP\data\parts\Weapon\WP_A_0925\hkx\a260_038400.hkx") == 260_038_400 && NumberOf("a043_030000.HKT") == 43_030_000
              && NumberOf("skeleton.HKX") is null && NumberOf("a260_038400.tae") is null,
            "weapon animations: a file's number is its section and animation, a skeleton has none");

        // Section 43 is a DS3 whip's, 300 the ported one's, 617 its art's; 38 and 20 are the whips' own in each game.
        var kept = (_pairs, Moves: Moves.ToArray());
        try
        {
            Start(new Dictionary<int, int> { [30_000] = 30_000, [40_000] = 38_000, [27_000] = 27_000 });
            Play(300, 30_000, 43_030_000, "a043_030000.hkx");
            Play(300, 30_010, 43_030_010, "a043_030000.hkx"); // an entry of its own that plays another one's file
            Play(300, 30_020, 43_030_020, "a020_030020.hkx"); // the template category's move
            Play(617, 40_000, 260_038_400, "a260_038400.hkx");
            Play(301, 30_000, 44_030_000, "a044_030000.hkx"); // another weapon's
            int[] own = [43_030_000, 20_030_020, 260_038_400, 44_030_000, 27_000, 999_000_000];
            var under = Numbers(own, new HashSet<int> { 300, 617 }, null);
            bool Is(int number, params int[] to) => under[number].Order().SequenceEqual(to);
            Check(Is(43_030_000, 300_030_000, 300_030_010) && Is(20_030_020, 300_030_020), "weapon animations: a ported move plays the animation of its own number, else the one of the file it plays");
            Check(Is(260_038_400, 617_040_000) && Is(44_030_000), "weapon animations: an art's goes to its new section, another weapon's moves are left out");
            Check(Is(27_000, 27_000) && Is(999_000_000, 999_000_000), "weapon animations: the moves every weapon shares go by the pairs, the idle animation keeps its number");

            under = Numbers([20_030_000, 20_038_000, 43_030_000], new HashSet<int> { 38 }, (38, 20));
            Check(Is(20_030_000, 38_030_000) && Is(20_038_000, 38_040_000) && Is(43_030_000), "weapon animations: a weapon that keeps Elden Ring's moves plays its DS3 class's under the paired numbers");
        }
        finally
        {
            Start(kept._pairs);
            foreach (var (number, ds3) in kept.Moves)
                Moves[number] = ds3;
        }

        // A bow: its limb hangs on a turned bone, both meshes share a layout, and the string is weighted already.
        var flver = new FLVER2 { Header = { Version = 0x20014 } };
        flver.Nodes.Add(new FLVER.Node { Name = "Root", ParentIndex = -1, Translation = new Vector3(0, 1, 0) });
        flver.Nodes.Add(new FLVER.Node { Name = "Limb", ParentIndex = 0, Rotation = new Vector3(0, 0, MathF.PI / 2) });
        flver.Nodes.Add(new FLVER.Node { Name = "Unused", ParentIndex = -1 });
        flver.Nodes.Add(new FLVER.Node { Name = "String", ParentIndex = -1 });
        flver.BufferLayouts.Add([
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices),
            new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV),
        ]);
        FLVER2.Mesh Mesh(int node, bool weighted, params int[] list)
        {
            var mesh = new FLVER2.Mesh { NodeIndex = node, UseBoneWeights = weighted, BoneIndices = [.. list] };
            mesh.VertexBuffers.Add(new FLVER2.VertexBuffer(0));
            mesh.Vertices.Add(new FLVER.Vertex
            {
                Positions = [new Vector3(1, 0, 0)], Normals = [new Vector3(1, 0, 0)],
                BoneIndices = new FLVER.VertexBoneIndices { [0] = weighted ? 1 : 0 }, BoneWeights = new FLVER.VertexBoneWeights { [0] = weighted ? 1 : 0 },
            });
            flver.Meshes.Add(mesh);
            return mesh;
        }
        var limb = Mesh(1, false);
        var grip = Mesh(2, false, 0);
        var cord = Mesh(3, true);
        Check(Weigh(flver) == 2 && Vector3.Distance(limb.Vertices[0].Position, new Vector3(0, 2, 0)) < 1e-4f && Vector3.Distance(limb.Vertices[0].Normal, new Vector3(0, 1, 0)) < 1e-4f
              && Vector3.Distance(grip.Vertices[0].Position, new Vector3(1, 1, 0)) < 1e-4f && cord.Vertices[0].Position == new Vector3(1, 0, 0),
            "weapon animations: a rigid mesh goes into the model's space through its node, a weighted one stays");
        Check(limb.UseBoneWeights && limb.Vertices[0].BoneIndices[0] == 1 && limb.Vertices[0].BoneWeights[0] == 1 && grip.Vertices[0].BoneIndices[0] == 0 && grip.BoneIndices.Count == 0,
            "weapon animations: and is weighted to that node alone");
        var layout = flver.BufferLayouts[limb.VertexBuffers[0].LayoutIndex];
        Check(flver.BufferLayouts.Count == 2 && limb.VertexBuffers[0].LayoutIndex == grip.VertexBuffers[0].LayoutIndex && cord.VertexBuffers[0].LayoutIndex == 0
              && layout.Select(m => m.Semantic).SequenceEqual([FLVER.LayoutSemantic.Position, FLVER.LayoutSemantic.Normal, FLVER.LayoutSemantic.BoneIndices, FLVER.LayoutSemantic.BoneWeights, FLVER.LayoutSemantic.UV]),
            "weapon animations: one new vertex layout with bones and weights for both");
        ModelPort.SetNodeFlags(flver);
        Check(flver.Nodes[0].Flags == FLVER.Node.NodeFlags.Bone && flver.Nodes[1].Flags == (FLVER.Node.NodeFlags.Bone | FLVER.Node.NodeFlags.Mesh)
              && flver.Nodes[3].Flags == FLVER.Node.NodeFlags.Mesh,
            "weapon animations: the bones vertices hang on and the ones above are bones, a weighted mesh's own node is a mesh");
        Console.WriteLine(failures == 0 ? "weapon-animations selftest: all checks passed" : $"weapon-animations selftest: {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>Adds DS3's own animations to a converted weapon's binder (see <see cref="Numbers"/>); a note per model, and how many files.</summary>
    public static (List<string> Notes, int Files) Add(IBinder converted, IBinder ds3Parts, IReadOnlySet<int> sections, (int Er, int Ds3)? keeps)
    {
        var notes = new List<string>();
        int files = 0;
        for (int model = 0; model < 10; model++)
        {
            if (Ds3Binder(ds3Parts, model) is not { } anims || converted.Files.FirstOrDefault(f => f.ID == BinderId + model) is not { } target)
                continue;
            var byNumber = anims.Files.Select(f => (Number: NumberOf(f.Name), f.Bytes)).Where(f => f.Number is { } n && !Idles.Contains(n))
                .GroupBy(f => f.Number!.Value).ToDictionary(g => g.Key, g => g.First().Bytes);
            var under = Numbers(byNumber.Keys, sections, keeps);
            var played = under.Where(u => u.Value.Count > 0).ToList();
            var bnd = BND4.Read(target.Bytes);
            var folder = target.Name[..(target.Name.LastIndexOf('\\') + 1)];
            bnd.Files.RemoveAll(f => f.ID >= AnimationId && !Idles.Contains(f.ID - AnimationId)); // an earlier port's, when the models were kept
            int before = bnd.Files.Count;
            foreach (var (number, plays) in played)
            {
                var hkx = Convert(byNumber[number]);
                foreach (int to in plays.Distinct())
                    bnd.Files.Add(Animation(target.Flags, folder, to, hkx));
            }
            bnd.Files.Sort((a, b) => a.ID.CompareTo(b.ID));
            target.Bytes = bnd.Write();
            files += bnd.Files.Count - before;
            notes.Add($"model {model}: {played.Count} of {byNumber.Count} animations under {bnd.Files.Count - before} numbers" +
                      (played.Count < byNumber.Count ? $" (no ported move plays {Listed(under.Where(u => u.Value.Count == 0).Select(u => u.Key))})" : ""));
        }
        return (notes, files);
    }

    private static int Field(PARAM.Row row, string name) => System.Convert.ToInt32(row[name]?.Value ?? 0);

    private static string Listed(IEnumerable<int> numbers)
    {
        var all = numbers.Order().Select(n => $"a{n / 1_000_000:D3}_{n % 1_000_000:D6}").ToList();
        return string.Join(" ", all.Take(6)) + (all.Count > 6 ? $" and {all.Count - 6} more" : "");
    }
}
