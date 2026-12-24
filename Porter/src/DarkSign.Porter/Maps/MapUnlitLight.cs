using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How bright and in what colour DS3 draws its unlit map surfaces (skies, clouds, haze, glows, painted window views), and
/// the strength that shows the same in the port. One rule for every map and every unlit kind (<see cref="Applies"/>).
/// <para>
/// <b>DS3</b> (its shaders GXFlver_Col, MultiBlend2_et1_nolight_MuitiBlendMask and Fujir_Nolight_OpacityBlend, read
/// 2026-12-24) draws every one of them as
/// <code>out = texture * colour * power          (then fog, exposure and the tone curve)</code>
/// The colour and power are the model's own, in its FLVER's GX lists: item GX14 of the one-texture materials (red, green,
/// blue, power, three zeros), parameter <see cref="ColourId"/> of item GXMD in the layered ones, where the colour is one
/// picked on a screen (<see cref="MaterialColours"/>). Up to 1.0.111x the port
/// read neither: every sky was its bare texture. The High Wall's golden sky (1, 0.73, 0.32 times 4, its cloud rings times
/// 2 and 7) came out grey, Farron's (0.86, 0.75, 0.35) bright blue, the Dreg Heap's 0.8 times too bright.
/// </para>
/// <para>
/// <b>The strength.</b> Both games multiply a view by a fixed exposure before their tone curve: DS3 by its draw params'
/// Yebis-ToneMapExposure (1.5 to 2.4 by map), Elden Ring by 2 to the power of its ToneMap-Exposure (stops: a capture shows
/// 1.4 as 2.639, with no other pre-exposure). DS3's film curve in Elden Ring takes a gain with it (<see cref="ToneCurves.FitOf"/>).
/// So an unlit surface is as bright as in DS3 at DS3's light times <c>DS3's exposure * gain / 2^exposure</c>
/// (<see cref="Scale(float?, float)"/>). It follows <see cref="MapAtmosphere.FixedExposure"/> by itself: 0.129 on the High Wall at
/// 4.44, which is also what the port has of DS3's lights, and 0.27 at 3.4. Checked on the High Wall without fog (fog2-F0,
/// exposure 1.4): its sky drew at 0.7 to 1.5 times what the bare texture times 2.64 gives, so Elden Ring adds no factor of its own.
/// </para>
/// </summary>
public static class MapUnlitLight
{
    /// <summary>The strength of an unlit surface in the port over its DS3 light.</summary>
    /// <param name="ds3Exposure">The DS3 map's exposure (<see cref="MapLightScale.ExposureOf"/>); null takes the High Wall's.</param>
    /// <param name="exposure">The port's exposure on the High Wall, in stops. Another slot's differs by its curve's gain, and its light
    /// needs that gain too, so the two cancel out and the High Wall's gain is right for all.</param>
    public static float Scale(float? ds3Exposure, float exposure = MapAtmosphere.FixedExposure) =>
        (ds3Exposure is > 0 and var e ? e : MapLightScale.Ds3ReferenceExposure) * (float)ToneCurves.ReferenceGain / MathF.Pow(2, exposure);

    /// <summary>The template kinds that are drawn unlit, and so take DS3's colour and power. A cut-out card
    /// ("nolight-edge") is drawn by a lit template (<see cref="MapModelPort.Create"/>).</summary>
    public static bool Applies(string kind) =>
        kind is "nolight" or "nolight-blend" or "nolight-add" or "nolight-opacity" or MapSkyDomes.Kind;

    /// <summary>GXMD parameters of DS3's unlit layered materials: colour and power, and how a dome's masks weigh.</summary>
    public const int ColourId = 80, MaskShareId = 27, FadeShareId = 28;

    /// <summary>What DS3 multiplies an unlit texture by: the light of its colour, whichever way the model writes it, and its power.</summary>
    public readonly record struct Look(Vector3 Colour, float Power)
    {
        public static readonly Look Plain = new(Vector3.One, 1);
        public Vector3 Light => Colour * Power;
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Colour.X:R},{Colour.Y:R},{Colour.Z:R}x{Power:R}");
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Colour.X:0.##} {Colour.Y:0.##} {Colour.Z:0.##} x{Power:0.##}");
    }

    /// <summary>One GXMD parameter: its number, its type (1 a number, 2 a pair, 11 a colour with a power) and its values.</summary>
    public readonly record struct Param(int Id, int Type, float[] Values);

    /// <summary>
    /// A GXMD item's parameters: a count, then for each its number, type and values. Null when a type's size isn't
    /// known (the rest can't be read then).
    /// </summary>
    public static List<Param>? ReadGxmd(byte[] data)
    {
        if (data.Length < 4)
            return null;
        int count = BitConverter.ToInt32(data, 0), at = 4;
        var list = new List<Param>();
        for (int i = 0; i < count; i++)
        {
            if (at + 8 > data.Length)
                return null;
            int id = BitConverter.ToInt32(data, at), type = BitConverter.ToInt32(data, at + 4);
            int size = type switch { 0 or 1 => 1, 2 => 2, 3 => 3, 4 => 4, 11 => 5, _ => 0 };
            at += 8;
            if (size == 0 || at + size * 4 > data.Length)
                return null;
            var values = new float[size];
            for (int k = 0; k < size; k++, at += 4)
                values[k] = BitConverter.ToSingle(data, at);
            list.Add(new Param(id, type, values));
        }
        return list;
    }

    /// <summary><see cref="ReadGxmd"/> the other way.</summary>
    public static byte[] WriteGxmd(IReadOnlyList<Param> list)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(list.Count);
        foreach (var p in list)
        {
            w.Write(p.Id);
            w.Write(p.Type);
            foreach (var v in p.Values)
                w.Write(v);
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>The GXMD parameters of a DS3 material, or none.</summary>
    public static IReadOnlyList<Param> ParamsOf(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material m) =>
        ItemOf(gxLists, m, "GXMD") is { } item && ReadGxmd(item.Data) is { } list ? list : [];

    private static FLVER2.GXItem? ItemOf(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material m, string id) =>
        m.GXIndex >= 0 && m.GXIndex < gxLists.Count ? gxLists[m.GXIndex].FirstOrDefault(x => x.ID == id) : null;

    /// <summary>The colour and power DS3 draws a material's texture with, or null when its GX list holds none.</summary>
    public static Look? Read(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material m)
    {
        if (ParamsOf(gxLists, m).FirstOrDefault(p => p.Id == ColourId && p.Type == 11) is { Values: { } c })
            return Usable(new Look(MaterialColours.OfGxmd(new Vector3(c[0], c[1], c[2])), c[4]));
        if (ItemOf(gxLists, m, "GX14") is { Data.Length: >= 16 } item)
            return Usable(new Look(new Vector3(BitConverter.ToSingle(item.Data, 0), BitConverter.ToSingle(item.Data, 4), BitConverter.ToSingle(item.Data, 8)),
                BitConverter.ToSingle(item.Data, 12)));
        return null;
    }

    // A colour or power that isn't a number, or is below zero, is a misread and not a look.
    private static Look? Usable(Look look) =>
        look.Colour.X >= 0 && look.Colour.Y >= 0 && look.Colour.Z >= 0 && look.Power >= 0
        && float.IsFinite(look.Colour.X + look.Colour.Y + look.Colour.Z + look.Power) ? look : null;

    private static readonly Regex UnlitColourParam = new(@"_snp_0_color_0$", RegexOptions.IgnoreCase);

    /// <summary>
    /// Writes a look into the copy of a template's MATBIN. Elden Ring's three unlit map shaders each take it from a
    /// place of their own (their shaders, read 2026-12-24): M[A]_NoLight from its "..._snp_0_color_0" (red, green, blue,
    /// alpha, power; a colour picked on a screen, <see cref="MaterialColours"/>), the legacy GXFlver_Col from g_DiffuseColor and g_DiffuseColorPower once their "UseCAParam" switches
    /// are off, and the cloud dome's from g_DiffuseMapColor. False when the MATBIN has no such place.
    /// </summary>
    public static bool Write(MATBIN matbin, Look look, float scale)
    {
        MATBIN.Param? P(string name) => matbin.Params.FirstOrDefault(p => p.Name == name);
        if (matbin.Params.FirstOrDefault(p => UnlitColourParam.IsMatch(p.Name) && p.Value is float[] { Length: 5 }) is { } own)
        {
            var picked = MaterialColours.Picked(look.Colour);
            own.Value = new[] { picked.X, picked.Y, picked.Z, 1f, look.Power * scale };
            return true;
        }
        if (P("g_DiffuseColor") is { Value: float[] { Length: 3 } } colour && P("g_DiffuseColorPower") is { Value: float } power)
        {
            colour.Value = new[] { look.Colour.X, look.Colour.Y, look.Colour.Z };
            power.Value = look.Power * scale;
            foreach (var name in new[] { "g_DiffuseColor_UseCAParam", "g_DiffuseColorPower_UseCAParam" })
                if (P(name) is { Value: bool } from)
                    from.Value = false;
            return true;
        }
        if (P("g_DiffuseMapColor") is { Value: float[] { Length: 3 } } map)
        {
            var light = look.Light * scale;
            map.Value = new[] { light.X, light.Y, light.Z };
            return true;
        }
        return false;
    }

    /// <summary>
    /// A template's GX list with a look in it, for the material the mesh points at: the same values as
    /// <see cref="Write"/>'s, so the MATBIN and the model agree whichever the game reads. The template's own list when
    /// it holds no colour.
    /// </summary>
    public static FLVER2.GXList GxList(FLVER2.GXList template, Look look, float scale)
    {
        var list = new FLVER2.GXList { TerminatorID = template.TerminatorID, TerminatorLength = template.TerminatorLength };
        foreach (var item in template)
        {
            var data = item.Data;
            if (item.ID == "GX14" && data.Length >= 16)
            {
                data = (byte[])data.Clone();
                foreach (var (v, i) in new[] { look.Colour.X, look.Colour.Y, look.Colour.Z, look.Power * scale }.Select((v, i) => (v, i)))
                    BitConverter.GetBytes(v).CopyTo(data, i * 4);
            }
            else if (item.ID == "GXMD" && ReadGxmd(data) is { } list0 && list0.FindIndex(p => p.Type == 11) is >= 0 and var at)
            {
                var picked = MaterialColours.Picked(look.Colour);
                list0[at] = list0[at] with { Values = [picked.X, picked.Y, picked.Z, 1, look.Power * scale] };
                data = WriteGxmd(list0);
            }
            list.Add(new FLVER2.GXItem(item.ID, item.Unk04, data));
        }
        return list;
    }

    /// <summary>What was read, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>How many materials had each look, by texture, and how many had none.</summary>
        public readonly SortedDictionary<string, Look> Looks = new(StringComparer.OrdinalIgnoreCase);
        public readonly SortedSet<string> Without = new(StringComparer.OrdinalIgnoreCase);

        public string Summary(float scale) => string.Create(CultureInfo.InvariantCulture,
            $"unlit surfaces: strength x{scale:0.###} of DS3's light (its exposure over the port's); {Looks.Count} materials in DS3's own colour and power")
            + (Looks.Count > 0 ? " (" + string.Join(", ", Looks.Take(24).Select(l => $"{l.Key} {l.Value}")) + (Looks.Count > 24 ? ", ..." : "") + ")" : "")
            + (Without.Count > 0 ? $"; {Without.Count} whose model names none, drawn in their texture's ({string.Join(", ", Without.Take(8))})" : "");
    }
}
