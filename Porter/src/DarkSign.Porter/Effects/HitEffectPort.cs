using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// What flies off a DS3 enemy that is hit: its blood, the sparks of its armour, its splinters of bone, stone, wood or
/// crystal. Both games find it the same way (Elden Ring 2.7.2 +0x686f70): NpcParam's SFX material names a row of
/// HitEffectSfxConceptParam, which has a pair of numbers for each thing a weapon can be made of (<see cref="HitKinds"/>),
/// each a row of HitEffectSfxParam: the effects of slashes, strikes and thrusts of three sizes. Elden Ring adds the
/// player's blood setting (0 to 4) to that row and takes the row itself where there is none.
///
/// <para>The materials are numbered alike (109 flesh, 106 iron, 124 bone ...), but the effects behind them are each
/// game's own, and Elden Ring has no 132, 133, 137, 138 or 149 to 151 (ghosts, Ariandel's tree women, the murkmen). So
/// DS3's rows go beside Elden Ring's, with DS3's effects converted (<see cref="FxrPort"/>), and DS3's enemies name those.
/// Elden Ring's own enemies, and the hit sounds, stay as they are.</para>
///
/// <para>The material number has no other use for a hit on a character: the decal it leaves asks a function that answers
/// the same for every number (+0x6875f0). A row past Elden Ring's last (176) is found like any other.</para>
/// </summary>
public static class HitEffectPort
{
    /// <summary>DS3's material numbers in Elden Ring's HitEffectSfxConceptParam (its own end at 176).</summary>
    public const int MaterialBase = 1_000;

    /// <summary>DS3's HitEffectSfxParam rows in Elden Ring's (its own end at 600; the number is an s16).</summary>
    public const int EffectBase = 10_000;

    /// <summary>"Without": nothing flies off, in both games.</summary>
    private const int Nothing = 139;

    /// <summary>The game's blood settings: rows after an effect row's own.</summary>
    private const int Settings = 5;

    /// <summary>Elden Ring's columns and the DS3 weapon material each takes: metal, wood and flesh are alike; DS3 has no leather
    /// (whips and fists, flesh there) or stone.</summary>
    private static readonly (string Er, int Ds3)[] Columns = [("atkIron", 0), ("atkLeather", 3), ("atkWood", 2), ("atkBody", 3), ("atkStone", 0)];

    /// <summary>Elden Ring's sizes in DS3's order: DS3 counts small, normal, large, then two special ones.</summary>
    private static readonly string[] Sizes = ["S", "Normal", "L", "Specific1", "Specific2"];

    private static readonly string[] Blows = ["Slash", "Blow", "Thrust"];

    private static readonly string[] NpcFields = ["materialSfx1", "materialSfx2", "materialSfx_Weak1", "materialSfx_Weak2"];

    private static IEnumerable<int> Materials(PARAM ds3Npc, PARAM ds3Concepts) =>
        ds3Npc.Rows.SelectMany(r => new[] { "materialSfx", "subMaterialSfx", "materialSfx_Weak", "subMaterialSfx_weak" }.Select(f => ParamDefaults.Int(r, f)))
            .Where(m => m > 0 && m != Nothing && ds3Concepts[m] is not null).Distinct().Order();

    private static IEnumerable<int> EffectRows(PARAM.Row concept) =>
        Columns.SelectMany(c => new[] { 0, 1 }.Select(k => ParamDefaults.Int(concept, $"SfxConceptId{c.Ds3 * 2 + k}"))).Where(id => id > 0);

    private static IEnumerable<PARAM.Row> Effects(PARAM ds3Npc, PARAM ds3Concepts, PARAM ds3Effects) =>
        Materials(ds3Npc, ds3Concepts).SelectMany(m => EffectRows(ds3Concepts[m]!)).Distinct().Order()
            .SelectMany(id => Enumerable.Range(id, Settings)).Distinct().Select(id => ds3Effects[id]).OfType<PARAM.Row>();

    private static int Effect(PARAM.Row row, int blow, int size) => ParamDefaults.Int(row, $"HitSfxId{blow * Sizes.Length + size}");

    /// <summary>The DS3 effects to convert.</summary>
    public static HashSet<int> Wanted(PARAM? ds3Npc, PARAM? ds3Concepts, PARAM? ds3Effects) =>
        ds3Npc is null || ds3Concepts is null || ds3Effects is null ? []
        : [.. Effects(ds3Npc, ds3Concepts, ds3Effects).SelectMany(r => Enumerable.Range(0, Blows.Length * Sizes.Length).Select(i => Effect(r, i / Sizes.Length, i % Sizes.Length))).Where(id => id > 0)];

    /// <summary>Adds DS3's rows; <paramref name="converted"/> maps a DS3 effect to its new number. Returns the report line.</summary>
    public static string AddRows(PARAM? erConcepts, PARAM? erEffects, PARAM? ds3Npc, PARAM? ds3Concepts, PARAM? ds3Effects, IReadOnlyDictionary<int, int> converted)
    {
        if (erConcepts is null || erEffects is null || ds3Npc is null || ds3Concepts is null || ds3Effects is null)
            return "FAIL hit effects: a game has no HitEffectSfxConceptParam or HitEffectSfxParam; DS3's enemies bleed as Elden Ring's do";
        erConcepts.Rows.RemoveAll(r => r.ID >= MaterialBase);
        erEffects.Rows.RemoveAll(r => r.ID >= EffectBase);
        int without = 0;
        foreach (var source in Effects(ds3Npc, ds3Concepts, ds3Effects))
        {
            var row = New(erEffects, EffectBase + source.ID, source.Name);
            for (int blow = 0; blow < Blows.Length; blow++)
            {
                // An effect DS3 names but doesn't have (221104, 223104: flesh's last size) takes the next smaller one.
                int er = 0;
                for (int size = 0; size < Sizes.Length; size++)
                {
                    int ds3 = Effect(source, blow, size);
                    er = ds3 > 0 ? converted.GetValueOrDefault(ds3, er) : 0;
                    if (ds3 > 0 && er == 0)
                        without++;
                    ParamDefaults.Set(row, $"{Blows[blow]}_{Sizes[size]}", er);
                }
            }
        }
        var materials = Materials(ds3Npc, ds3Concepts).ToList();
        foreach (int material in materials)
        {
            var source = ds3Concepts[material]!;
            var row = New(erConcepts, MaterialBase + material, source.Name);
            foreach (var (er, ds3) in Columns)
                for (int k = 0; k < 2; k++)
                    ParamDefaults.Set(row, $"{er}_{k + 1}", ParamDefaults.Int(source, $"SfxConceptId{ds3 * 2 + k}") is > 0 and var id && ds3Effects[id] is not null ? EffectBase + id : 0);
        }
        return $"{(without > 0 ? "FAIL " : "")}hit effects: DS3's own for {materials.Count} materials of its enemies ({string.Join(" ", materials)}), {without} sizes without an effect";
    }

    private static PARAM.Row New(PARAM param, int id, string? name)
    {
        var row = new PARAM.Row(id, $"[DS3] {name}", param.AppliedParamdef);
        int at = param.Rows.FindLastIndex(r => r.ID < id);
        param.Rows.Insert(at + 1, row);
        return row;
    }

    /// <summary>
    /// Gives a ported character's row, whose hit materials are DS3's, what flies off it in DS3 (<see cref="AddRows"/>), and
    /// a hit sound where Elden Ring doesn't have the material.
    /// </summary>
    public static void Point(PARAM? erConcepts, PARAM.Row npc)
    {
        if (erConcepts is null)
            return;
        foreach (var field in NpcFields)
        {
            int material = ParamDefaults.Int(npc, field);
            if (material is > 0 and < MaterialBase)
                ParamDefaults.Set(npc, field, erConcepts[MaterialBase + material] is not null ? MaterialBase + material : Shared(erConcepts, material));
            var sound = field.Replace("Sfx", "Se");
            ParamDefaults.Set(npc, sound, Shared(erConcepts, ParamDefaults.Int(npc, sound)));
        }
    }

    /// <summary>
    /// The material under its own number, or the nearest where Elden Ring has none: DS3's ghosts of the living (white 132, black
    /// 133, and guarding 137, 138) are its ghosts (130, 131, 135, 136), the tree women (149) wood, by the effect they share with
    /// it in DS3, the murkmen (150, their weak spot 151) a fluid, by their looks.
    /// </summary>
    private static int Shared(PARAM erConcepts, int material) => material <= 0 || erConcepts[material] is not null ? material : material switch
    {
        132 or 133 or 137 or 138 => material - 2,
        149 => 128,
        150 or 151 => 145,
        _ => Nothing,
    };
}
