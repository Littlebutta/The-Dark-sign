using System.Numerics;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How both games turn a material's colour into the light the shader works with. A colour is written either as one picked
/// on a screen, which the game raises to the power 2.2, or as the light itself. Read from both programs and their shaders'
/// metaparams on 2026-12-24, and checked against the numbers in frames of DS3.
/// <list type="bullet">
/// <item><b>DS3</b>: a GXMD colour (type 11: red, green, blue, alpha, power) is picked on a screen, all 37 colours of its
/// layered shaders alike: <c>(floor(c * 255) / 255) ^ 2.2 * power</c>. The colour of its one-texture sky materials (GX14)
/// is the light itself.</item>
/// <item><b>Elden Ring</b>: a shader's own colour (..._snp_0_color_N) is picked on a screen when its metaparam says IsSrgb:
/// M[A]_NoLight's, M[Interior]'s and M[AMSN][magma]'s are, M[MuddyWater]'s is not. The colours every material has
/// (g_DiffuseMapColor, g_DiffuseColor and GX14) are the light itself.</item>
/// </list>
/// Up to 2026-12-24 the port copied the numbers as they stood. Elden Ring raised the plain skies' colours once too often (the High
/// Wall's golden 1, 0.73, 0.32 became 1, 0.5, 0.08), nothing raised those of DS3's layered skies and cloud cards, water
/// was painted two to four times too bright, and sand took a reflectance of 0.235 for what is 0.04.
/// </summary>
public static class MaterialColours
{
    private const float Power = 2.2f;

    /// <summary>The light a colour of a DS3 material's GXMD stands for (without its power).</summary>
    public static Vector3 OfGxmd(Vector3 written) => new(OfGxmd(written.X), OfGxmd(written.Y), OfGxmd(written.Z));

    /// <summary>The light one channel of a GXMD colour stands for.</summary>
    public static float OfGxmd(float written) => MathF.Pow(MathF.Max(0, MathF.Floor(written * 255) / 255), Power);

    /// <summary>What to write into an Elden Ring colour marked IsSrgb for a light.</summary>
    public static Vector3 Picked(Vector3 light) => new(Picked(light.X), Picked(light.Y), Picked(light.Z));

    /// <summary><see cref="Picked(Vector3)"/> for one channel.</summary>
    public static float Picked(float light) => MathF.Pow(MathF.Max(0, light), 1 / Power);
}
