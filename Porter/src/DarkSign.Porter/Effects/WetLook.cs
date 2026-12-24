using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// What water, a poison swamp, frost and Iron Flesh do to the look of a body. Both games paint a character's skin and armour
/// with a row of WetAspectParam while it is wet: a colour, how much it shines and what it reflects, mixed over its own by the
/// row's shares. The numbers go to the shader as they stand in both (DS3 1.15.2 +0xe44040..+0xe44150, Elden Ring 2.7.2
/// +0xd59bb0..+0xd59ca0), and both mix them the same way. The rows differ: DS3's poison swamp leaves near-black brown mud on
/// 85% of the colour, Elden Ring's a green slime; DS3's water darkens to 60%, Elden Ring's to 20%.
/// <para><b>Which row.</b> DS3 names it in SpEffectParam 0x260 (Paramdex "Unk23") of effects in the state 281, "wet" (its
/// floors give 130000 and 130010 for 30 s), by a list in the program (+0x9f32e0), and paints the state 325 (Iron Flesh) with
/// row 10. Elden Ring names the row itself, in SpEffectVfxParam wetAspectType.</para>
/// <para><b>How DS3's rows get in.</b> Elden Ring wets up to the water's height only for the types a 20-byte table in the
/// program names (+0x2a41280: 0-3, 5, 6 and 19; any other covers the whole body), so DS3's floors keep Elden Ring's types and
/// effects. DS3's colours are rows <see cref="Shift"/> higher, and the test menu's DLL has the program look up those while a DS3
/// run is on (TestMenu/src/engineeffects.c); Elden Ring's own worlds keep their own. Iron Flesh covers the whole body: it takes
/// type 9, a row Elden Ring leaves empty and none of its effects names.</para>
/// </summary>
public static class WetLook
{
    /// <summary>DS3's row for an Elden Ring type (1-4) is this much higher; the DLL reads it from the list.</summary>
    internal const int Shift = 30;

    private const int IronFleshType = 9, WetState = 281, IronFleshState = 325;

    /// <summary>Elden Ring's types with what they stand for, and DS3's row of the same: water, poison swamp, mud, frost.</summary>
    private static readonly (int Er, int Ds3, string Name)[] Rows =
        [(1 + Shift, 1, "water"), (2 + Shift, 2, "poison swamp"), (3 + Shift, 4, "mud"), (4 + Shift, 6, "frost"), (IronFleshType, 10, "Iron Flesh")];

    /// <summary>The line of the DLL's list (<see cref="ProgramEffects.FileName"/>).</summary>
    public static string ListLine => $"wet\t{Shift}";

    /// <summary>The Elden Ring wetAspectType a DS3 SpEffect paints its character with, or 0.</summary>
    public static byte Type(PARAM.Row ds3SpEffect) => ParamDefaults.Int(ds3SpEffect, "stateInfo") switch
    {
        WetState => ParamDefaults.Int(ds3SpEffect, "Unk23") switch { 0 => 1, 1 => 2, 2 => 3, 3 => 4, _ => 0 },
        IronFleshState => IronFleshType,
        _ => 0,
    };

    /// <summary>Adds DS3's rows (an earlier build's replaced). True when they are all in; the log line either way.</summary>
    public static (bool Added, string Log) AddRows(PARAM? er, PARAM? ds3)
    {
        if (er is null || ds3 is null)
            return (false, $"wet look: {(er is null ? "Elden Ring" : "DS3")} has no WetAspectParam; wet bodies look as in Elden Ring");
        if (er[IronFleshType] is { } taken && ParamDefaults.Int(taken, "baseColorA") != 0 && taken.Name?.StartsWith("[DS3]", StringComparison.Ordinal) != true)
            return (false, $"FAIL wet look: Elden Ring uses its WetAspectParam row {IronFleshType} now; wet bodies look as in Elden Ring");
        if (Rows.Where(r => ds3[r.Ds3] is null).Select(r => r.Ds3).ToList() is { Count: > 0 } missing)
            return (false, $"FAIL wet look: DS3's WetAspectParam has no row {string.Join(", ", missing)}; wet bodies look as in Elden Ring");
        foreach (var (id, from, name) in Rows)
        {
            er.Rows.RemoveAll(r => r.ID == id);
            var row = new PARAM.Row(id, $"[DS3] {name}", er.AppliedParamdef);
            Fill(row, ds3[from]!);
            er.Rows.Add(row);
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return (true, $"wet look: in a DS3 run {string.Join(", ", Rows.Where(r => r.Er > Shift).Select(r => r.Name))} paint bodies in DS3's colours (WetAspectParam {string.Join(", ", Rows.Select(r => r.Er))}), and Iron Flesh turns them to iron");
    }

    /// <summary>
    /// DS3 mixes a diffuse and a reflectance colour in, Elden Ring one colour and how metallic it is: the pair that scatters and
    /// reflects the same, as for textures (<see cref="Ds3Surface.Solve"/>), and its gloss on Elden Ring's scale.
    /// </summary>
    private static void Fill(PARAM.Row row, PARAM.Row ds3)
    {
        Vector3 Colour(int k) => new(ParamDefaults.Int(ds3, $"R{k}") / 255f, ParamDefaults.Int(ds3, $"G{k}") / 255f, ParamDefaults.Int(ds3, $"B{k}") / 255f);
        void Set(string field, float value) => ParamDefaults.Set(row, field, value);
        static float Byte(float share) => MathF.Round(Math.Clamp(share, 0f, 1f) * 255f);
        var reflectance = Colour(2);
        var (metal, colour) = Ds3Surface.Solve(Colour(1), reflectance);
        Set("baseColorR", Byte(colour.X));
        Set("baseColorG", Byte(colour.Y));
        Set("baseColorB", Byte(colour.Z));
        Set("baseColorA", Float(ds3, "Alpha1"));
        Set("metallic", Byte(metal));
        Set("metallicRate", Float(ds3, "Alpha2"));
        Set("shininess", Byte(Ds3Surface.Gloss(ParamDefaults.Int(ds3, "WetCorrection") / 255f, MathF.Max(reflectance.X, MathF.Max(reflectance.Y, reflectance.Z)))));
        Set("shininessRate", Float(ds3, "WetRate"));
    }

    private static float Float(PARAM.Row row, string field) => Convert.ToSingle(ParamDefaults.Cell(row, field)?.Value ?? 0f);
}
