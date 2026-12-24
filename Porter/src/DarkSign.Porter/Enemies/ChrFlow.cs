using System.Numerics;
using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's flowing black goo (C[FlowVertexOffset].mtd: Iudex Gundyr's second phase, the Pus of Man) on Elden Ring's
/// flowing character material.
/// <para>What DS3 draws (FlowmapVertexOffset.spx, read from its compiled shaders 2026-12-24): the pixel shader moves
/// the colour, normal and reflectance maps along a flow map (_v) in two copies half a cycle apart, and fades from one
/// to the other, <c>uv + flow * strength * frac(2 * time * speed)</c>; the vertex shader pushes the surface out along
/// its normal by a height map (_h) times the mesh's own mask (its second UV set) times a height in metres.
/// The numbers are per material, in the model's GX list (<see cref="Values"/>).</para>
/// <para>Until 1.0.1110 the port drew it on the plain character material: one copy of the ripple normals, standing
/// still. On Gundyr that showed as hard black and white zebra stripes all over the goo.</para>
/// <para>Elden Ring still ships DS3's pixel shader under a new name: C[AMSN]_Flow.spx has the same formula, sign for
/// sign, on its own metal and shine maps, and its vertex shaders are those of the plain C[AMSN]. No vanilla material
/// uses it, so the port writes its MATBIN from the plain one (<see cref="Apply"/>). Its vertex shader has no height
/// map, so the bulge is put into the model as DS3 draws it at time 0 (<see cref="Bulge"/>); the bulges don't travel.</para>
/// </summary>
public static class ChrFlow
{
    /// <summary>A flowing material: its flow map (by its new name), how far it moves the textures and how fast.</summary>
    public sealed record Look(string Vector, float Strength, float Speed);

    public const string Shader = "C[AMSN]_Flow";
    public const string Vector = "C_AMSN__Flow_snp_Texture2D_1_VectorMap_4";
    public const string Albedo = "C_AMSN__Flow_snp_Texture2D_2_AlbedoMap_0";
    public const string Metallic = "C_AMSN__Flow_snp_Texture2D_0_MetallicMap_0";
    public const string Normal = "C_AMSN__Flow_snp_Texture2D_7_NormalMap_4";
    private const string Strength = "C_AMSN__Flow_snp_0_float_1", Speed = "C_AMSN__Flow_snp_0_float_2";

    // The IDs of the shader's own numbers in a model's GXMD item, and the shader's defaults for them.
    private const int HeightId = 104, SpeedId = 45, StrengthId = 38;
    private const float DefaultHeight = 1.3f, DefaultSpeed = 0.5f, DefaultStrength = 0.35f;

    public static bool IsFlow(string mtd) => ChrBlend.Key(mtd).Contains("flowvertexoffset", StringComparison.OrdinalIgnoreCase);

    /// <summary>The look of a DS3 material, or null when it does not flow. Read before its GX list and textures are replaced.</summary>
    public static Look? Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, string> rename)
    {
        if (!IsFlow(material.MTD) || Slot(material, "_FlowMap_0") is not { } flow)
            return null;
        var values = Values(gxLists, material.GXIndex);
        return new Look(rename(NameOf(flow)), values.GetValueOrDefault(StrengthId, DefaultStrength), values.GetValueOrDefault(SpeedId, DefaultSpeed));
    }

    /// <summary>
    /// The numbers a DS3 material gives its shader, by ID: its GX list's GXMD item is a count, then an ID, a type and a
    /// value each (Gundyr's goo: 17 = -0.15, 104 = 1.3, 45 = 0.5, 38 = 0.35, all of type 1, one float; type 11 is a
    /// colour of five, the last its brightness).
    /// </summary>
    public static Dictionary<int, float[]> Numbers(IReadOnlyList<FLVER2.GXList> gxLists, int index)
    {
        var numbers = new Dictionary<int, float[]>();
        if (index < 0 || index >= gxLists.Count || gxLists[index].FirstOrDefault(g => g.ID == "GXMD")?.Data is not { Length: >= 4 } data)
            return numbers;
        int count = BitConverter.ToInt32(data, 0);
        for (int i = 0, at = 4; i < count && at + 8 <= data.Length; i++)
        {
            int length = BitConverter.ToInt32(data, at + 4) switch { 1 => 1, 11 => 5, _ => 0 };
            if (length == 0 || at + 8 + length * 4 > data.Length)
                break;
            var value = Enumerable.Range(0, length).Select(k => BitConverter.ToSingle(data, at + 8 + k * 4)).ToArray();
            if (value.All(float.IsFinite))
                numbers[BitConverter.ToInt32(data, at)] = value;
            at += 8 + length * 4;
        }
        return numbers;
    }

    /// <summary>The single ones of a DS3 material's <see cref="Numbers"/>.</summary>
    public static Dictionary<int, float> Values(IReadOnlyList<FLVER2.GXList> gxLists, int index) =>
        Numbers(gxLists, index).Where(n => n.Value.Length == 1).ToDictionary(n => n.Key, n => n.Value[0]);

    /// <summary>
    /// Pushes the vertices of a DS3 model's flowing meshes out as DS3's vertex shader does at time 0, and returns how
    /// many meshes it changed. <paramref name="texture"/> gives a DS3 texture's DDS file by its DS3 name.
    /// </summary>
    public static int Bulge(FLVER2 flver, Func<string, byte[]?> texture)
    {
        int bulged = 0;
        foreach (var mesh in flver.Meshes)
        {
            var material = flver.Materials[mesh.MaterialIndex];
            if (!IsFlow(material.MTD) || Slot(material, "_DisplacementMap_0") is not { } slot || texture(NameOf(slot)) is not { } dds)
                continue;
            float height = Values(flver.GXLists, material.GXIndex).GetValueOrDefault(HeightId, DefaultHeight);
            var map = WeaponTextures.Decode(dds);
            var tiling = slot.TilingScale is { X: > 0, Y: > 0 } scale ? scale : Vector2.One;
            foreach (var vertex in mesh.Vertices.Where(v => v.UVs.Count > 1 && v.UVs[1].X > 0 && v.Normals.Count > 0 && v.Normal.LengthSquared() > 0))
                vertex.Position += Vector3.Normalize(vertex.Normal)
                                   * (height * vertex.UVs[1].X * Sample(map.Pixels, map.Width, map.Height, vertex.UVs[0].X * tiling.X, vertex.UVs[0].Y * tiling.Y));
            bulged++;
        }
        return bulged;
    }

    // The red of a repeating texture between its four nearest pixels, 0 to 1, as a sampler reads it.
    private static float Sample(BCnEncoder.Shared.ColorRgba32[] pixels, int width, int height, float u, float v)
    {
        float x = u * width - 0.5f, y = v * height - 0.5f;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float At(int px, int py) => pixels[(py % height + height) % height * width + (px % width + width) % width].r / 255f;
        return float.Lerp(float.Lerp(At(x0, y0), At(x0 + 1, y0), x - x0), float.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), x - x0), y - y0);
    }

    /// <summary>The FLVER textures of a flowing material: the plain one's three on the plain tiling, and the flow map, which DS3 does not tile.</summary>
    public static List<FLVER2.Texture> Textures(Vector2 uvScale) =>
    [
        new(Vector, "", Vector2.One, 0, 0, 0, 0, 0), new(Albedo, "", uvScale, 0, 0, 0, 0, 0),
        new(Metallic, "", uvScale, 0, 0, 0, 0, 0), new(Normal, "", uvScale, 0, 0, 0, 0, 0),
    ];

    /// <summary>
    /// Turns a filled plain character MATBIN (C[AMSN].spx) into the flowing one: the shader, its samplers and numbers
    /// under the names its metaparam lists, plus the flow map. The material's one UV scale tiles every sampler of
    /// its group that has no scale of its own (0 0), so the flow map names its own. (That a sampler's own scale replaces
    /// the group's, not multiplies it: C[c4000]_Blue has 50 x 50 on both, C[c2010]_BD_Metal 20 and 30. The first
    /// version of this undid the group's scale here, which would have stretched the flow map 35 times.)
    /// </summary>
    public static void Apply(MATBIN matbin, Look look, string textureFolder)
    {
        matbin.ShaderPath = matbin.ShaderPath.Replace("C[AMSN].spx", Shader + ".spx", StringComparison.OrdinalIgnoreCase);
        foreach (var sampler in matbin.Samplers)
        {
            sampler.Type = ModelPort.SlotKind(sampler.Type) switch { "albedo" => Albedo, "metallic" => Metallic, "normal" => Normal, _ => sampler.Type };
            sampler.Key = Key(sampler.Type);
        }
        matbin.Samplers.Insert(0, new MATBIN.Sampler { Type = Vector, Key = Key(Vector), Path = $"{textureFolder}{look.Vector}.tif", Unk14 = Vector2.One });
        foreach (var param in matbin.Params.Where(p => p.Name.StartsWith("C_AMSN__snp_0_", StringComparison.Ordinal)).ToList())
        {
            param.Name = param.Name.Replace("C_AMSN__snp_", "C_AMSN__Flow_snp_", StringComparison.Ordinal);
            param.Key = Key(param.Name);
        }
        Set(Strength, look.Strength);
        Set(Speed, look.Speed);

        void Set(string name, float value)
        {
            if (matbin.Params.FirstOrDefault(p => p.Name == name) is { } param)
                param.Value = value;
            else
                matbin.Params.Add(new MATBIN.Param { Name = name, Key = Key(name), Type = MATBIN.ParamType.Float, Value = value });
        }
    }

    /// <summary>A MATBIN's key for a parameter or sampler name: Adler-32 of its UTF-16 text (checked on C[c2100]_BD_Chain's).</summary>
    public static uint Key(string name)
    {
        uint a = 1, b = 0;
        foreach (byte value in Encoding.Unicode.GetBytes(name))
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }
        return b << 16 | a;
    }

    private static FLVER2.Texture? Slot(FLVER2.Material material, string ending) =>
        material.Textures.FirstOrDefault(t => t.Path.Length > 0 && t.ParamName.EndsWith(ending, StringComparison.Ordinal));

    private static string NameOf(FLVER2.Texture texture) => Path.GetFileNameWithoutExtension(ItemText.Leaf(texture.Path));
}
