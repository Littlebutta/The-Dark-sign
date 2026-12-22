using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

// The map check's map piece model checks: what it reads from each piece binder, kept in the build cache.
public static partial class MapValidate
{
    /// <summary>What the map check takes from one FLVER of a map piece binder.</summary>
    public sealed record PieceFlver(string Name, IReadOnlyList<string> Issues, IReadOnlyList<string> DrawIssues, IReadOnlyList<string> Mtds);

    /// <summary>
    /// The FLVERs of a map piece binder (the file as written, DCX or not) with what <see cref="CheckFlver"/> and
    /// <see cref="CheckFlverDraw"/> find in each and the MATBIN path of each material. Reading the FLVERs is most of the
    /// map check's time (11,439 binders, 5 GB), and a port writes the same binder bytes when nothing about a piece
    /// changed, so the result is kept in the build cache under the file's bytes, the accepted layouts and the code that
    /// reads it (this file, MapModelPort.cs for the layouts, and the SoulsFormats source).
    /// </summary>
    public static IReadOnlyList<PieceFlver> CheckPieceBinder(byte[] file, IReadOnlyCollection<string>? accepted)
    {
        if (file.Length < BuildCache.MinInputBytes)
            return ReadPieceBinder(file, accepted);
        return UnpackPieceBinder(BuildCache.GetOrAdd("map-check-piece", key =>
        {
            key.Add(BuildCache.CodeFingerprint("MapCheck"));
            key.Add(BuildCache.CodeFingerprint("AnimLibraries"));
            // A set: its order is no part of the key.
            key.Add(accepted is null ? "\0none" : string.Join("\n", accepted.Order(StringComparer.Ordinal)));
            key.Add(file);
        }, () => PackPieceBinder(ReadPieceBinder(file, accepted))));
    }

    /// <summary><see cref="CheckPieceBinder"/> without the cache.</summary>
    public static List<PieceFlver> ReadPieceBinder(byte[] file, IReadOnlyCollection<string>? accepted)
    {
        var bnd = BND4.Read(DCX.Is(file) ? DCX.Decompress(file) : file);
        var flvers = new List<PieceFlver>();
        foreach (var f in bnd.Files.Where(f => f.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)))
        {
            var flver = FLVER2.Read(f.Bytes);
            flvers.Add(new PieceFlver(f.Name, CheckFlver(flver).ToList(), CheckFlverDraw(flver, accepted).ToList(),
                flver.Materials.Select(m => m.MTD ?? "").ToList()));
        }
        return flvers;
    }

    private const byte PieceRecordVersion = 1;

    public static byte[] PackPieceBinder(IReadOnlyList<PieceFlver> flvers)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(PieceRecordVersion);
            w.Write(flvers.Count);
            foreach (var f in flvers)
            {
                w.Write(f.Name);
                foreach (var list in new[] { f.Issues, f.DrawIssues, f.Mtds })
                {
                    w.Write(list.Count);
                    foreach (var s in list)
                        w.Write(s);
                }
            }
        }
        return ms.ToArray();
    }

    public static List<PieceFlver> UnpackPieceBinder(byte[] packed)
    {
        using var r = new BinaryReader(new MemoryStream(packed), Encoding.UTF8);
        if (r.ReadByte() != PieceRecordVersion)
            throw new InvalidDataException("map check cache entry in an unknown format");
        var flvers = new List<PieceFlver>();
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            var name = r.ReadString();
            var lists = new List<string>[3];
            for (int l = 0; l < 3; l++)
            {
                lists[l] = [];
                for (int c = r.ReadInt32(); c > 0; c--)
                    lists[l].Add(r.ReadString());
            }
            flvers.Add(new PieceFlver(name, lists[0], lists[1], lists[2]));
        }
        if (r.BaseStream.Position != packed.Length)
            throw new InvalidDataException("map check cache entry longer than its records");
        return flvers;
    }

    /// <summary>
    /// What stops Elden Ring drawing a map piece mesh: a vertex layout its material doesn't take (one of
    /// <paramref name="accepted"/>, the layouts port-maps wrote the pieces in; without them only the shape is
    /// checked) or a culling box that isn't half size, rotation, centre around the mesh's vertices.
    /// </summary>
    public static IEnumerable<string> CheckFlverDraw(FLVER2 flver, IReadOnlyCollection<string>? accepted = null)
    {
        for (int i = 0; i < flver.Meshes.Count; i++)
        {
            var mesh = flver.Meshes[i];
            if (mesh.VertexBuffers.Count != 1 || mesh.VertexBuffers[0].LayoutIndex < 0 || mesh.VertexBuffers[0].LayoutIndex >= flver.BufferLayouts.Count)
            {
                yield return $"mesh {i} has {mesh.VertexBuffers.Count} vertex buffers (layout)";
                continue;
            }
            var layout = flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex];
            var text = MapModelPort.LayoutText(layout);
            if (accepted is not null ? !accepted.Contains(text) : MapModelPort.StaticLayout(flver, mesh) is null)
                yield return $"mesh {i} is in vertex layout '{text}', which its material doesn't accept";
            if (mesh.Vertices.Count == 0 || flver.Header.Version < 0x2001A)
                continue;
            var min = new System.Numerics.Vector3(float.MaxValue);
            var max = new System.Numerics.Vector3(float.MinValue);
            foreach (var v in mesh.Vertices)
            {
                min = System.Numerics.Vector3.Min(min, v.Position);
                max = System.Numerics.Vector3.Max(max, v.Position);
            }
            var box = mesh.BoundingBox;
            float slack = 0.05f + (max - min).Length() * 0.01f;
            if (box is null || (box.Min - (max - min) / 2).Length() > slack || (box.Unk - (max + min) / 2).Length() > slack || box.Max.Length() > 0.1f)
                yield return $"mesh {i} has a culling box in DS3's form (minimum, maximum) instead of half size, rotation, centre";
        }
    }

    public static IEnumerable<string> CheckFlver(FLVER2 flver)
    {
        for (int i = 0; i < flver.Meshes.Count; i++)
        {
            var mesh = flver.Meshes[i];
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count)
                yield return $"mesh {i} uses material {mesh.MaterialIndex} of {flver.Materials.Count}";
            if (mesh.NodeIndex >= flver.Nodes.Count)
                yield return $"mesh {i} uses node {mesh.NodeIndex} of {flver.Nodes.Count}";
            foreach (var b in mesh.VertexBuffers)
                if (b.LayoutIndex < 0 || b.LayoutIndex >= flver.BufferLayouts.Count)
                    yield return $"mesh {i} uses buffer layout {b.LayoutIndex} of {flver.BufferLayouts.Count}";
            foreach (var fs in mesh.FaceSets)
                if (fs.Indices.Any(x => x >= mesh.Vertices.Count && x != 0xFFFF && x != -1))
                {
                    yield return $"mesh {i} has a face index past its {mesh.Vertices.Count} vertices";
                    break;
                }
        }
        for (int i = 0; i < flver.Materials.Count; i++)
        {
            var m = flver.Materials[i];
            if (m.GXIndex >= flver.GXLists.Count)
                yield return $"material {i} uses GX list {m.GXIndex} of {flver.GXLists.Count}";
            if (string.IsNullOrEmpty(m.MTD))
                yield return $"material {i} has no MATBIN path";
        }
    }
}
