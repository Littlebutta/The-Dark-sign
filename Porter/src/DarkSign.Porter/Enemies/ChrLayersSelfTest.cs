using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrLayers"/>, part of enemy-selftest: how DS3's two-layer materials become one.</summary>
internal static class ChrLayersSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        // Pontiff's body as DS3 has it, in small: black over pale skin, the skin's share in the vertex alpha: none on the
        // left edge, all of it on the right.
        FLVER2 Body(float secondV = 0)
        {
            var model = new FLVER2();
            FLVER2.Texture Tex(string slot, string name) => new(slot, $@"N:\FDP\data\Model\chr\c5140\tex\{name}.tif", Vector2.One, 0, 0, 0, 0, 0);
            model.Materials.Add(new FLVER2.Material
            {
                Name = "08 - Default", MTD = @"N:\FDP\data\Material\mtd\character\C[ARSN]_m.mtd",
                Textures = [Tex("g_DiffuseTexture", "c5140_Corrosion_a"), Tex("g_DiffuseTexture2", "c5140_main part_a"),
                    Tex("g_BumpmapTexture", "c5140_Corrosion_n"), Tex("g_BumpmapTexture2", "c5140_main part_n")],
            });
            var mesh = new FLVER2.Mesh { MaterialIndex = 0 };
            foreach (var (u, v) in new[] { (0f, 0f), (1f, 0f), (0f, 0.5f), (1f, 0.5f) })
            {
                var vertex = new FLVER.Vertex();
                vertex.UVs.Add(new Vector3(u, v, 0));
                vertex.UVs.Add(new Vector3(u, v + secondV, 0));
                vertex.Colors.Add(new FLVER.VertexColor(u, 1f, 0f, 1f));
                mesh.Vertices.Add(vertex);
            }
            mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2, 1, 3, 2] });
            model.Meshes.Add(mesh);
            return model;
        }

        const int n = 64;
        static byte[] Flat(byte r, byte g, byte b) => WeaponTextures.Encode([.. Enumerable.Repeat(new[] { r, g, b, (byte)255 }, n * n).SelectMany(p => p)], n, n, CompressionFormat.Bc7, 98);
        var textures = new[] { ("c5140_Corrosion_a", Flat(0, 0, 0)), ("c5140_main part_a", Flat(255, 255, 255)), ("c5140_Corrosion_n", Flat(128, 128, 40)), ("c5140_main part_n", Flat(128, 128, 240)) }
            .ToDictionary(t => t.Item1, t => new TPF.Texture(t.Item1, 0, 0, t.Item2, TPF.TPFPlatform.PC), StringComparer.OrdinalIgnoreCase);
        var mtds = new Dictionary<string, ChrBlend.Ds3Draw> { [ChrBlend.Key("C[ARSN]_m.mtd")] = new(0, 0, Layers: ChrLayers.MixOf(@"N:\FDP\data\Material\spx\GXFlver_ColDifSpcBumpMulMaskIbl_Bloody.spx")) };

        var body = Body();
        var made = new List<TPF.Texture>();
        var report = ChrLayers.Bake(body, mtds, textures.GetValueOrDefault, made);
        var names = body.Materials[0].Textures.Select(t => $"{t.ParamName}={t.Path}").ToList();
        check($"a two-layer DS3 material gets one mixed map per kind ({string.Join(" ", names)}; {string.Join(" ", report)})",
            names.SequenceEqual(["g_DiffuseTexture=c5140_main part_mix_a.tif", "g_BumpmapTexture=c5140_main part_mix_n.tif"])
            && made.Select(t => t.Name).SequenceEqual(["c5140_main part_mix_a", "c5140_main part_mix_n"]));

        // At a quarter of the way the vertex alpha is 0.25: the masked shader's share is 0.156, in linear light sRGB 110.
        var (pixels, width, _) = WeaponTextures.Decode(made[0].Bytes);
        int[] at = [.. new[] { 0, n / 4, n / 2, 3 * n / 4, n - 1 }.Select(x => (int)pixels[10 * width + x].r)];
        var expected = new[] { 0.5f, n / 4 + 0.5f, n / 2 + 0.5f, 3 * n / 4 + 0.5f, n - 0.5f }.Select(x => 255 * Ds3Surface.ToSrgb(ChrLayers.Share(ChrLayers.Mix.Masked, x / n))).ToList();
        check($"the layers mix by DS3's formula across the body ({string.Join(" ", at)}, expected {string.Join(" ", expected.Select(e => (int)e))}), and past its edge as at the edge ({pixels[(n - 20) * width + n - 1].r})",
            at.Zip(expected).All(p => MathF.Abs(p.First - p.Second) <= 4) && pixels[(n - 20) * width + n - 1].r > 250 && MathF.Abs(expected[1] - 110) < 4);
        var gloss = WeaponTextures.Decode(made[1].Bytes).Pixels[10 * width + n / 2];
        check($"gloss mixes as it is, and a flat normal stays flat ({gloss.r} {gloss.g} {gloss.b})", Math.Abs(gloss.b - 142) <= 4 && Math.Abs(gloss.r - 128) <= 2 && Math.Abs(gloss.g - 128) <= 2);

        var apart = Body(0.25f);
        var none = new List<TPF.Texture>();
        check($"layers on different UVs are left as they are, and named ({string.Join(" ", ChrLayers.Bake(apart, mtds, textures.GetValueOrDefault, none))})",
            none.Count == 0 && apart.Materials[0].Textures.Count == 4);
        check("a plain or a double-faced DS3 material is no two-layer one",
            ChrLayers.MixOf("GXFlver_ColDifSpcBumpIbl_Bloody_Df_Cm.spx") == ChrLayers.Mix.None && ChrLayers.MixOf("GXFlver_ColDifSpcBumpEmiMulIblGhost.spx") == ChrLayers.Mix.None
            && ChrLayers.MixOf("GXFlver_ColDifSpcBumpMulIbl_Bloody.spx") == ChrLayers.Mix.Straight);
    }
}
