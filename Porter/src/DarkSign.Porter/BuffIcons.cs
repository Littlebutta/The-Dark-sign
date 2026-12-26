using System.Text;
using System.Text.RegularExpressions;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The small pictures under the health bar that say which effects are on the player: a sword with an arrow for more attack,
/// three green arrows for quicker stamina, a ring's own picture.
/// <para>
/// SpEffectParam iconId names one in both games, by another list. DS3: 10004 (Dried Finger) to 10045, the 42 pictures of
/// 36x36 that stand side by side in MENU_HUD_Status (/menu/01_common.tpf.dcx), in that order: the first is the finger,
/// 10016 and 10017 the two flasks of the Estus rings, 10024 the cat, 10030 and 10031 the gold and the silver serpent.
/// Elden Ring 2.7.2 (+0x73e1b0, asked by the HUD at +0x776158 for up to 42 of them): 20000 to 20999, the picture
/// MENU_StatusIcon_NNNNN; any other number shows nothing. So a DS3 effect ported as it is showed no picture, and one that
/// started from an Elden Ring effect showed that one's.
/// </para>
/// DS3's pictures get numbers Elden Ring leaves free (<see cref="FirstId"/>), on a sheet of their own beside the item
/// icons' (<see cref="IconPort"/>), in the size Elden Ring's have; every ported effect names the picture DS3 shows for it,
/// or none where DS3 shows none (<see cref="Set"/>).
/// </summary>
public static partial class BuffIcons
{
    public const int Ds3First = 10004, Count = 42;

    /// <summary>The first of the ported pictures' numbers. Elden Ring's own end at 20524.</summary>
    public const int FirstId = 20900;

    public const string SheetName = IconPort.SheetPrefix + "Status";
    private const string Ds3File = "/menu/01_common.tpf.dcx", Ds3Texture = "MENU_HUD_Status";
    private const int Frame = 36, UsualSize = 64, Gap = 2, PerRow = 7;

    /// <summary>The number a DS3 effect's picture has in Elden Ring; -1 when DS3 shows none for it.</summary>
    public static int NewId(int ds3Icon) => ds3Icon is >= Ds3First and < Ds3First + Count ? FirstId + ds3Icon - Ds3First : -1;

    /// <summary>Whether DS3 shows a picture for an effect: then it is ported even when it does nothing else.</summary>
    public static bool Shows(PARAM.Row ds3) => NewId(ParamDefaults.Int(ds3, "iconId")) > 0;

    public static bool IsOurs(int icon) => icon is >= FirstId and < FirstId + Count;

    /// <summary>
    /// Gives a ported effect DS3's picture, or none. A row that started from an Elden Ring effect came with that one's, so a
    /// war cry showed Elden Ring's attack-up picture beside DS3's own effect (Devin, 8 Dec: "an icon from both elden ring
    /// and ds3 at the same time").
    /// </summary>
    public static void Set(PARAM.Row ds3, PARAM.Row row) => ParamDefaults.Set(row, "iconId", NewId(ParamDefaults.Int(ds3, "iconId")));

    /// <summary>A sheet with DS3's pictures at the size Elden Ring's own have, or nothing (and why) when DS3's file is not as expected.</summary>
    internal static IconPort.Sheet? Sheet(GameArchives er, GameArchives ds3)
    {
        if (!ds3.Contains(Ds3File))
            return Missing($"{Ds3File} is not in DS3's archives");
        var texture = TPF.Read(ds3.Read(Ds3File)).Textures.FirstOrDefault(t => t.Name.Equals(Ds3Texture, StringComparison.OrdinalIgnoreCase));
        if (texture is null)
            return Missing($"{Ds3File} has no {Ds3Texture}");
        if (Strip(texture.Bytes) is not { } strip)
            return Missing($"{Ds3Texture} is not a strip of {Count} pictures of {Frame}x{Frame}");
        var layouts = BND4.Read(er.Read("/menu/hi/01_common.sblytbnd.dcx")).Files.Where(f => f.Name.EndsWith(".layout", StringComparison.OrdinalIgnoreCase));
        int? size = layouts.Select(f => Size(Encoding.UTF8.GetString(f.Bytes))).FirstOrDefault(s => s is not null);
        Console.WriteLine($"icons: DS3's {Count} buff icons, {size ?? UsualSize} px" + (size is null ? " (none of Elden Ring's own found to take the size from)" : " as Elden Ring's own"));
        return Build(strip.Pixels, strip.Width, size ?? UsualSize);
    }

    private static IconPort.Sheet? Missing(string why)
    {
        Console.WriteLine($"icons: DS3's buff icons are left out, ported effects show none under the health bar: {why}");
        return null;
    }

    /// <summary>The width of Elden Ring's own buff icons, from a layout that lists one.</summary>
    internal static int? Size(string layout) =>
        StatusIcon().Match(layout) is { Success: true } m && int.TryParse(m.Groups[1].Value, out int width) && width is >= 16 and <= 256 ? width : null;

    [GeneratedRegex(@"<SubTexture[^>]*name=""MENU_StatusIcon_20\d{3}\.png""[^>]*\swidth=""(\d+)""")]
    private static partial Regex StatusIcon();

    private static (ColorRgba32[] Pixels, int Width)? Strip(byte[] dds)
    {
        var (width, height, format) = IconPort.DdsInfo(dds);
        if (width < Count * Frame || height < Frame || format != IconPort.Bc7)
            return null;
        return (new BcDecoder().DecodeRaw(dds[IconPort.DdsDataOffset..], width, height, CompressionFormat.Bc7), width);
    }

    internal static IconPort.Sheet Build(ColorRgba32[] strip, int stripWidth, int size)
    {
        int cell = size + Gap, width = PowerOfTwo(PerRow * cell), height = PowerOfTwo((Count + PerRow - 1) / PerRow * cell);
        var rgba = new byte[width * height * 4];
        var positions = new Dictionary<int, (int X, int Y)>();
        for (int i = 0; i < Count; i++)
        {
            var (x, y) = (i % PerRow * cell, i / PerRow * cell);
            positions[FirstId + i] = (x, y);
            var picture = Scale(strip, stripWidth, i * Frame, size);
            for (int row = 0; row < size; row++)
                picture.AsSpan(row * size * 4, size * 4).CopyTo(rgba.AsSpan(((y + row) * width + x) * 4));
        }
        var encoder = new BcEncoder(CompressionFormat.Bc7);
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.OutputOptions.Quality = CompressionQuality.Balanced;
        var data = encoder.EncodeToRawBytes(rgba, width, height, PixelFormat.Rgba32, 0, out _, out _);
        return new IconPort.Sheet(SheetName, IconPort.Dds(width, height, IconPort.Bc7, data), positions, "MENU_StatusIcon_", size);
    }

    private static int PowerOfTwo(int atLeast)
    {
        int n = 64;
        while (n < atLeast)
            n *= 2;
        return n;
    }

    /// <summary>One picture of the strip, smoothly scaled; colours weigh by alpha so edges stay clean.</summary>
    private static byte[] Scale(ColorRgba32[] strip, int stripWidth, int left, int size)
    {
        var result = new byte[size * size * 4];
        // Averaged over as many source pixels as one new pixel covers when it shrinks, between neighbours when it grows.
        double step = (double)Frame / size, reach = Math.Max(1, step);
        for (int dy = 0; dy < size; dy++)
        for (int dx = 0; dx < size; dx++)
        {
            double cx = (dx + 0.5) * step - 0.5, cy = (dy + 0.5) * step - 0.5, r = 0, g = 0, b = 0, a = 0, all = 0;
            for (int sy = (int)Math.Ceiling(cy - reach); sy <= cy + reach; sy++)
            for (int sx = (int)Math.Ceiling(cx - reach); sx <= cx + reach; sx++)
            {
                double weight = (1 - Math.Abs(sx - cx) / reach) * (1 - Math.Abs(sy - cy) / reach);
                if (weight <= 0)
                    continue;
                all += weight;
                if (sx is < 0 or >= Frame || sy is < 0 or >= Frame)
                    continue;
                var p = strip[sy * stripWidth + left + sx];
                double alpha = p.a / 255.0 * weight;
                r += p.r * alpha; g += p.g * alpha; b += p.b * alpha; a += alpha;
            }
            int o = (dy * size + dx) * 4;
            if (a > 0)
            {
                result[o] = (byte)Math.Round(Math.Clamp(r / a, 0, 255));
                result[o + 1] = (byte)Math.Round(Math.Clamp(g / a, 0, 255));
                result[o + 2] = (byte)Math.Round(Math.Clamp(b / a, 0, 255));
            }
            result[o + 3] = (byte)Math.Round(Math.Clamp(a / all * 255, 0, 255));
        }
        return result;
    }

    public static void SelfTest(Action<bool, string> check)
    {
        check(NewId(10004) == 20900 && NewId(10045) == 20941 && NewId(10003) == -1 && NewId(10046) == -1 && NewId(-1) == -1 && NewId(0) == -1 && NewId(5002) == -1,
            "buff icons: DS3's 42 numbers get the 42 from 20900, any other shows none");
        check(Size("<TextureAtlas imagePath=\"a.png\">\n\t<SubTexture name=\"MENU_ItemIcon_00001.png\" x=\"0\" y=\"0\" width=\"160\" height=\"160\"/>\n"
                + "\t<SubTexture name=\"MENU_StatusIcon_20207.png\" x=\"8\" y=\"0\" width=\"80\" height=\"80\" half=\"0\"/>") == 80
            && Size("<SubTexture name=\"MENU_ItemIcon_20207.png\" x=\"0\" y=\"0\" width=\"160\" height=\"160\"/>") is null,
            "buff icons: the size comes from one of Elden Ring's own");
        // A strip whose pictures are each one colour: every one lands in its own place and keeps it, whole and unmixed.
        const int width = 1520, height = 48;
        var strip = new ColorRgba32[width * height];
        for (int i = 0; i < Count; i++)
            for (int y = 0; y < Frame; y++)
                for (int x = 0; x < Frame; x++)
                    strip[y * width + i * Frame + x] = new ColorRgba32((byte)(i * 6), 128, 0, 255);
        var sheet = Build(strip, width, 80);
        var (w, h, _) = IconPort.DdsInfo(sheet.Dds);
        var pixels = new BcDecoder().DecodeRaw(sheet.Dds[IconPort.DdsDataOffset..], w, h, CompressionFormat.Bc7);
        check(w == 1024 && h == 512 && sheet.Positions.Count == Count && sheet.Positions.Values.Distinct().Count() == Count
            && sheet.Positions.All(p => p.Value.X + 80 <= w && p.Value.Y + 80 <= h
                && pixels[(p.Value.Y + 40) * w + p.Value.X + 40] is var c && Math.Abs(c.r - (p.Key - FirstId) * 6) <= 6 && c.a > 250),
            "buff icons: each of DS3's pictures stands on the sheet once, in its own place");
        check(IconPort.Layout(sheet, "\n").Contains("<SubTexture name=\"MENU_StatusIcon_20905.png\" x=\"410\" y=\"0\" width=\"80\" height=\"80\" half=\"0\"/>", StringComparison.Ordinal),
            "buff icons: the layout names them the way Elden Ring's HUD asks for them");
    }
}
