using System.Numerics;
using DarkSign.Porter.Maps;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The colours of DS3's character shaders as light, and light as Elden Ring's character shaders take it
/// (<see cref="MaterialColours"/> has the rule and where it was read). All of them are picked on a screen: the seven of DS3's
/// crystal, fur and veil shaders and every ..._snp_0_color_N of Elden Ring's (their shaders' metaparams, 2026-12-24), so both
/// games raise their red, green and blue to the power 2.2 and multiply the fifth value, the brightness, in as it stands.
/// <para>So light goes into Elden Ring's as a colour of full strength and a brightness. Up to 1.0.124x the port wrote it into
/// the colour, where it was raised too: the glow of Friede's ice (0.3) and the Dancer's veil (as bright as the skies' share of
/// DS3's light, which is far below 1) all but went out, and the outline of the Irithyll ghosts (3 3 4) was 4 to 5 times too bright.</para>
/// </summary>
public static class ChrColour
{
    /// <summary>The light a colour in a DS3 model's GXMD item stands for, or null when the model has none of that ID.</summary>
    /// <param name="numbers">The item's numbers (<see cref="ChrFlow.Numbers"/>).</param>
    public static Vector3? Of(IReadOnlyDictionary<int, float[]> numbers, int id) =>
        numbers.GetValueOrDefault(id) is { Length: 5 } c ? MaterialColours.OfGxmd(new Vector3(c[0], c[1], c[2])) * c[4] : null;

    /// <summary>The five values of an Elden Ring shader's colour that draw this light.</summary>
    public static float[] Write(Vector3 light)
    {
        float brightness = MathF.Max(light.X, MathF.Max(light.Y, light.Z));
        if (brightness <= 0)
            return [0, 0, 0, 1, 0];
        var colour = MaterialColours.Picked(light / brightness);
        return [colour.X, colour.Y, colour.Z, 1, brightness];
    }

    /// <summary>The light Elden Ring draws for the five values.</summary>
    public static Vector3 Drawn(float[] colour) =>
        new Vector3(MathF.Pow(colour[0], 2.2f), MathF.Pow(colour[1], 2.2f), MathF.Pow(colour[2], 2.2f)) * colour[4];
}
