using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's character materials with two layers (C[ARSN]_m, P[ARSN]_m and their like: Pontiff Sulyvahn's body is a
/// near-black "Corrosion" layer and a pale "main part"), made into the one layer Elden Ring's plain character shader draws.
/// <para>What DS3 draws (GXFlver_ColDifSpcBumpMulMaskIbl_Bloody and ...BumpMulIbl_Bloody, read from the compiled
/// shaders 2026-12-24): colour, reflectance and gloss mixed in linear light, and the normals, by one share,
/// <c>first + (second - first) * share</c>. The share is the vertex alpha a: a itself without a blend mask, and
/// <c>s * s * (3 - 2s)</c> with one, where s = a (1 + m) for m above 0, else a + m (1 - a), and
/// m = mask * GX34.x + GX34.z. Pontiff's GX34 is all 0, so his mask does nothing.</para>
/// <para>Both layers lie on the same UVs, so the mix is a texture of its own: the share is drawn over the UVs from the
/// mesh's triangles and the maps are mixed texel by texel. Up to 1.0.111x the port drew the layer with the larger
/// colour texture alone: Pontiff was pale flesh all over, where half of his skin is black and shines in DS3.</para>
/// </summary>
public static class ChrLayers
{
    /// <summary>How a DS3 shader mixes its two layers.</summary>
    public enum Mix { None, Straight, Masked }

    public static Mix MixOf(string? shaderPath)
    {
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf((shaderPath ?? "").Replace('/', '\\')));
        return shader.StartsWith("GXFlver_ColDifSpcBumpMulMaskIbl", StringComparison.OrdinalIgnoreCase) ? Mix.Masked
            : shader.StartsWith("GXFlver_ColDifSpcBumpMulIbl", StringComparison.OrdinalIgnoreCase) ? Mix.Straight : Mix.None;
    }

    /// <summary>The second layer's share for a vertex alpha. A masked mix is taken at m = 0 (see the summary).</summary>
    public static float Share(Mix mix, float alpha)
    {
        float a = Math.Clamp(alpha, 0, 1);
        return mix == Mix.Masked ? a * a * (3 - 2 * a) : a;
    }

    /// <summary>
    /// Mixes the layers of every two-layer material of <paramref name="flver"/> into new textures, added to
    /// <paramref name="made"/> under DS3-like names, and leaves the material with that one layer. A material this can't be
    /// done for keeps both, for <see cref="ChrModel.Convert"/> to choose from. Returns a line per material for the report.
    /// </summary>
    /// <param name="texture">A DS3 texture by its DS3 name, or null.</param>
    public static List<string> Bake(FLVER2 flver, IReadOnlyDictionary<string, ChrBlend.Ds3Draw> mtds, Func<string, TPF.Texture?> texture, List<TPF.Texture> made)
    {
        var report = new List<string>();
        for (int i = 0; i < flver.Materials.Count; i++)
        {
            var m = flver.Materials[i];
            if (mtds.GetValueOrDefault(ChrBlend.Key(m.MTD)).Layers is var mix && mix == Mix.None)
                continue;
            FLVER2.Texture? Slot(string name) => m.Textures.FirstOrDefault(t => t.ParamName.Equals(name, StringComparison.Ordinal) && t.Path.Length > 0);
            if (Slot("g_DiffuseTexture") is not { } first || Slot("g_DiffuseTexture2") is not { } second)
                continue;
            string label = $"{ChrSharedTextures.NameOf(first.Path)} + {ChrSharedTextures.NameOf(second.Path)}";
            var meshes = flver.Meshes.Where(mesh => mesh.MaterialIndex == i).ToList();
            if (Why(m, meshes, texture) is { } why)
            {
                report.Add($"{label} not mixed: {why}");
                continue;
            }
            var stem = Stem(ChrSharedTextures.NameOf(second.Path)) + "_mix";
            for (int number = 2; made.Any(t => t.Name.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase)); number++)
                stem = $"{Stem(ChrSharedTextures.NameOf(second.Path))}_mix{number}";
            var triangles = meshes.SelectMany(mesh => Triangles(mesh, mix, v => v.Colors[0].A)).ToList();
            float mean = 0;
            foreach (var (slot, letter) in new[] { ("g_DiffuseTexture", 'a'), ("g_SpecularTexture", 'r'), ("g_BumpmapTexture", 'n') })
            {
                TPF.Texture? Held(string name) => Slot(name) is { } t ? texture(ChrSharedTextures.NameOf(t.Path)) : null;
                var (one, two) = (Held(slot), Held(slot + "2"));
                if ((one ?? two) is not { } any)
                    continue;
                var (a, b) = (Ds3Surface.Decode((one ?? any).Bytes), Ds3Surface.Decode((two ?? any).Bytes));
                int width = Math.Max(a.Width, b.Width), height = Math.Max(a.Height, b.Height);
                var shares = Shares(triangles, width, height, out var covered);
                if (letter == 'a')
                    mean = covered;
                var format = WeaponTextures.AlbedoFormat((two ?? any).Bytes) ?? (CompressionFormat.Bc7, 98);
                made.Add(new TPF.Texture($"{stem}_{letter}", (two ?? any).Format, (two ?? any).Flags1,
                    WeaponTextures.Encode(MixMaps(a, b, shares, width, height, normals: letter == 'n'), width, height, format.Format, format.Dxgi), TPF.TPFPlatform.PC));
                (Slot(slot) ?? Slot(slot + "2"))!.Path = $"{stem}_{letter}.tif";
            }
            m.Textures.RemoveAll(t => t.ParamName is "g_DiffuseTexture2" or "g_SpecularTexture2" or "g_BumpmapTexture2");
            report.Add(FormattableString.Invariant($"{label} mixed as DS3 mixes them ({mean:P0} the second)"));
        }
        return report;
    }

    // Why a material's layers can't be mixed into one texture, or null.
    private static string? Why(FLVER2.Material m, List<FLVER2.Mesh> meshes, Func<string, TPF.Texture?> texture)
    {
        if (meshes.Count == 0)
            return "nothing is drawn with it";
        if (m.Textures.Any(t => t.Path.Length > 0 && t.ParamName is "g_DiffuseTexture" or "g_DiffuseTexture2" && texture(ChrSharedTextures.NameOf(t.Path)) is null))
            return "a colour texture is in no DS3 file";
        if (m.Textures.Any(t => t.ParamName.StartsWith("g_", StringComparison.Ordinal) && t.TilingScale is { X: > 0, Y: > 0 } tiling && tiling != Vector2.One))
            return "a layer is tiled";
        if (meshes.Any(mesh => mesh.Vertices.Any(v => v.UVs.Count == 0 || v.Colors.Count == 0)))
            return "no UVs or no vertex colours";
        if (meshes.Any(mesh => mesh.Vertices.Any(v => v.UVs.Count > 1 && Vector3.Distance(v.UVs[0], v.UVs[1]) > 1 / 1024f)))
            return "the layers lie on different UVs";
        return null;
    }

    private static string Stem(string name) => name.EndsWith("_a", StringComparison.OrdinalIgnoreCase) ? name[..^2] : name;

    /// <summary>A triangle on the UVs, with the second layer's vertex alpha at its corners.</summary>
    public readonly record struct Triangle(Vector2 A, Vector2 B, Vector2 C, Vector3 Alpha, Mix Mix);

    internal static IEnumerable<Triangle> Triangles(FLVER2.Mesh mesh, Mix mix, Func<FLVER.Vertex, float> alpha)
    {
        if (mesh.FaceSets.Count == 0)
            yield break;
        var indices = mesh.FaceSets[0].Triangulate(mesh.Vertices.Count < ushort.MaxValue);
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            var (a, b, c) = (mesh.Vertices[indices[i]], mesh.Vertices[indices[i + 1]], mesh.Vertices[indices[i + 2]]);
            static Vector2 Uv(FLVER.Vertex v) => new(v.UVs[0].X, v.UVs[0].Y);
            yield return new Triangle(Uv(a), Uv(b), Uv(c), new(alpha(a), alpha(b), alpha(c)), mix);
        }
    }

    /// <summary>
    /// The second layer's share of every texel of a <paramref name="width"/> by <paramref name="height"/> map, and its mean
    /// over the texels a triangle covers. Texels outside every triangle take the nearest one's, so no seam shows where the
    /// smaller sizes of the texture average over an edge. UVs wrap.
    /// </summary>
    public static float[] Shares(IReadOnlyList<Triangle> triangles, int width, int height, out float mean)
    {
        var shares = new float[width * height];
        Array.Fill(shares, -1);
        foreach (var t in triangles)
        {
            var (a, b, c) = (Texel(t.A), Texel(t.B), Texel(t.C));
            float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (area == 0 || !float.IsFinite(area))
                continue;
            int right = (int)MathF.Floor(Math.Max(a.X, Math.Max(b.X, c.X))), bottom = (int)MathF.Floor(Math.Max(a.Y, Math.Max(b.Y, c.Y)));
            for (int y = (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))); y <= bottom; y++)
                for (int x = (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))); x <= right; x++)
                {
                    float px = x + 0.5f - a.X, py = y + 0.5f - a.Y;
                    float toB = (px * (c.Y - a.Y) - py * (c.X - a.X)) / area, toC = ((b.X - a.X) * py - (b.Y - a.Y) * px) / area;
                    if (toB < 0 || toC < 0 || toB + toC > 1)
                        continue;
                    shares[Wrap(y, height) * width + Wrap(x, width)] = Share(t.Mix, t.Alpha.X * (1 - toB - toC) + t.Alpha.Y * toB + t.Alpha.Z * toC);
                }
        }
        // Outwards from the covered texels, one ring at a time.
        var queue = new int[shares.Length];
        int filled = 0;
        double sum = 0;
        for (int i = 0; i < shares.Length; i++)
            if (shares[i] >= 0)
                (queue[filled++], sum) = (i, sum + shares[i]);
        mean = filled > 0 ? (float)(sum / filled) : 0;
        if (filled == 0)
            Array.Clear(shares);
        for (int next = 0; next < filled; next++)
        {
            int at = queue[next], x = at % width, y = at / width;
            foreach (int near in (ReadOnlySpan<int>)[y * width + Wrap(x + 1, width), y * width + Wrap(x - 1, width), Wrap(y + 1, height) * width + x, Wrap(y - 1, height) * width + x])
                if (shares[near] < 0)
                    (shares[near], queue[filled++]) = (shares[at], near);
        }
        return shares;

        Vector2 Texel(Vector2 uv) => new(uv.X * width, uv.Y * height);
        static int Wrap(int at, int size) => (at % size + size) % size;
    }

    // Colours and reflectances in linear light; normals as directions, and their blue channel (gloss) as it is.
    private static byte[] MixMaps((ColorRgba32[] Pixels, int Width, int Height) first, (ColorRgba32[] Pixels, int Width, int Height) second, float[] shares, int width, int height, bool normals)
    {
        var mixed = new byte[width * height * 4];
        Parallel.For(0, height, Parallelism.Options, y =>
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float share = shares[i];
                var (a, b) = (At(first, x, y, width, height), At(second, x, y, width, height));
                Vector3 to;
                if (normals)
                {
                    var n = Vector3.Normalize(Vector3.Lerp(Direction(a), Direction(b), share));
                    to = new(n.X * 0.5f + 0.5f, n.Y * 0.5f + 0.5f, (a.Z + (b.Z - a.Z) * share) / 255);
                }
                else
                {
                    var c = Vector3.Lerp(Light(a), Light(b), share);
                    to = new(Ds3Surface.ToSrgb(c.X), Ds3Surface.ToSrgb(c.Y), Ds3Surface.ToSrgb(c.Z));
                }
                mixed[i * 4] = Ds3Surface.ToByte(to.X);
                mixed[i * 4 + 1] = Ds3Surface.ToByte(to.Y);
                mixed[i * 4 + 2] = Ds3Surface.ToByte(to.Z);
                mixed[i * 4 + 3] = Ds3Surface.ToByte((a.W + (b.W - a.W) * share) / 255);
            }
        });
        return mixed;

        static Vector3 Direction(Vector4 n)
        {
            float x = n.X / 127.5f - 1, y = n.Y / 127.5f - 1;
            return new(x, y, MathF.Sqrt(1 - Math.Min(1, x * x + y * y)));
        }

        static Vector3 Light(Vector4 c) => new(Ds3Surface.ToLinear(c.X / 255), Ds3Surface.ToLinear(c.Y / 255), Ds3Surface.ToLinear(c.Z / 255));
    }

    // A map's bytes at the place texel (x, y) has in a map of another size, between its four nearest texels.
    private static Vector4 At((ColorRgba32[] Pixels, int Width, int Height) map, int x, int y, int width, int height)
    {
        if (map.Width == width && map.Height == height)
            return Of(map.Pixels[y * width + x]);
        float u = (x + 0.5f) * map.Width / width - 0.5f, v = (y + 0.5f) * map.Height / height - 0.5f;
        int left = (int)MathF.Floor(u), top = (int)MathF.Floor(v);
        Vector4 Texel(int tx, int ty) => Of(map.Pixels[(ty + map.Height) % map.Height * map.Width + (tx + map.Width) % map.Width]);
        return Vector4.Lerp(Vector4.Lerp(Texel(left, top), Texel(left + 1, top), u - left), Vector4.Lerp(Texel(left, top + 1), Texel(left + 1, top + 1), u - left), v - top);

        static Vector4 Of(ColorRgba32 c) => new(c.r, c.g, c.b, c.a);
    }
}
