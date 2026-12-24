using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Small textures made from a character's own for Elden Ring shaders that read a mask where DS3's read an alpha.</summary>
internal static class ChrMaps
{
    private const byte OneChannel = 103; // a TPF's number for BC4
    private const int Bc4Unorm = 80;

    /// <summary>
    /// Adds the alpha of a DS3 colour map to <paramref name="textures"/> as a map of its own, read from its red, and returns
    /// its name (<paramref name="suffix"/> in place of "_a").
    /// </summary>
    public static string Alpha(TPF textures, string name, TPF.Texture colour, string suffix)
    {
        var own = (name.EndsWith("_a", StringComparison.OrdinalIgnoreCase) ? name[..^2] : name) + suffix;
        if (!Holds(textures, own))
        {
            var map = WeaponTextures.Decode(colour.Bytes);
            var grey = map.Pixels.SelectMany(p => new[] { p.a, p.a, p.a, byte.MaxValue }).ToArray();
            textures.Textures.Add(new TPF.Texture(own, OneChannel, 0, WeaponTextures.Encode(grey, map.Width, map.Height, CompressionFormat.Bc4, Bc4Unorm), TPF.TPFPlatform.PC));
        }
        return own;
    }

    /// <summary>Adds a white texture for a map the DS3 material has no counterpart of (an unset sampler reads whatever was last there), and returns its name.</summary>
    public static string White(TPF textures, string character)
    {
        var name = $"{character}_white_m";
        if (!Holds(textures, name))
            textures.Textures.Add(new TPF.Texture(name, 0, 0, ModelPort.SolidDxt1(0xFFFF), TPF.TPFPlatform.PC));
        return name;
    }

    /// <summary>Adds a normal map without slopes, and returns its name.</summary>
    public static string Flat(TPF textures, string character)
    {
        var name = $"{character}_flat_n";
        if (!Holds(textures, name))
            textures.Textures.Add(new TPF.Texture(name, 0, 0, ModelPort.FlatNormalDds(), TPF.TPFPlatform.PC));
        return name;
    }

    private static bool Holds(TPF textures, string name) => textures.Textures.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
