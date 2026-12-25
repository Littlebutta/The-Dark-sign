using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's phantom colours: the white of a summoned phantom, the red of an invader, the mad phantoms' purple, the grey of
/// Gael's illusion, the orange rim of the Ringed City's Black Knights and the purple of Pontiff Sulyvahn's clone.
/// <para>Both games keep them in PhantomParam rows that an NpcParam row names (DS3 PhantomParamId, Elden Ring
/// phantomShaderId) or a SpEffect's visuals put on for a while (PhantomType / PhantomParamId, Elden Ring
/// phantomParamOverwriteType / phantomParamOverwriteId). The numbers differ: DS3's 80 is "Phantom - White" and Elden Ring
/// has no such row. Up to 1.0.111x nothing carried them over, so 82 of DS3's NpcParam rows drew as ordinary people and
/// enemies; the clone looked like a second Pontiff.</para>
/// <para><b>The formula is the same in both games</b> (DS3 GXFlver_ColDifSpcBumpIbl_Phantom, Elden Ring
/// C[AMSN]_PhantomLite and P[ChrCustomize][AMSN]_SSS_PhantomLite, compiled shaders read 2026-12-24):
/// <code>
/// rim    = (clamp(|N.V| ^ edgePower, 0.1, 0.7) - 0.1) / 0.6
/// albedo = albedo * diffMul, reflectance = reflectance * specMul
/// glow   = lerp(edge, front, rim) + light term
/// </code>
/// so a row converts field by field (DS3's defs only number the colours: 1 edge, 2 front, 3 diffMul, 4 specMul, 5 light;
/// DS3's rim has no power, so edgePower is 1). The added light is multiplied by the scene's exposure, which differs
/// between the games: its strength is scaled like every other glow (<see cref="MapUnlitLight.Scale(float?, float)"/>). It
/// doesn't bloom (glowScale 0): DS3 has no phantom shader with "Glow" in its name.</para>
/// <para>blendType is 0. DS3 has see-through rows of types 0, 1 and 3; what its 1 and 3 change is not read, no Elden Ring
/// row uses them, and all of Elden Ring's own see-through phantoms (900-930, alpha 0.3 to 0.5) are type 0.</para>
/// Test spots: Pontiff's clone (NpcParam 514010, purple, alpha 0.7), the Ringed City's Black Knights, Gael's illusion
/// (21001), Firelink's red invaders. None seen in game yet (attempt 1).
/// </summary>
public static class ChrPhantoms
{
    public const string ParamName = "PhantomParam";

    /// <summary>The ported rows' IDs: this + DS3's row ID (Elden Ring's own stop at 999).</summary>
    public const int RowBase = 7_300_000;

    // The five colours, DS3's number -> Elden Ring's name; the lit ones are light the shader adds.
    private static readonly (int Ds3, string Er, bool Light)[] Colours =
        [(1, "edgeColor", true), (2, "frontColor", true), (3, "diffMulColor", false), (4, "specMulColor", false), (5, "lightColor", true)];

    // A weapon buff draws its weapon the same way: Magic Weapon's blue, the dark buffs' violet, frost, the blessed white. The
    // buff's visual row holds a kind (byte 0x2B in both games, soulParamIdForWepEnchant), and a table in the program names the
    // PhantomParam row for each, another for shields (DS3 0x5b31b0, 11 kinds; Elden Ring 0x4b3320, 29). The first eleven are
    // alike, but Elden Ring's rows for them are its own colours or missing, and its own buffs use them. So DS3's rows go
    // under kinds no Elden Ring row has, whose PhantomParam rows (20 + kind, for shields 67 + kind) don't exist there either
    // and which nothing else names (one Elden Ring visual names row 40, two characters 80). Up to 1.0.1218 no kind was
    // carried over, and a DS3 blade under Magic Weapon was bare metal behind its wisps.
    private static readonly (int Ds3Kind, int Weapon, int Shield, int ErKind)[] Enchants =
        [(1, 19, 50, 19), (2, 21, 53, 21), (3, 20, 52, 22), (4, 22, 54, 23), (5, 23, 55, 25), (6, 28, 59, 26), (7, 18, 50, 28), (8, 30, 30, 16), (10, 29, 29, 15)];

    private const int EnchantWeapon = 20, EnchantShield = 67;

    /// <summary>Elden Ring's kind for the tint a DS3 buff puts on its weapon (soulParamIdForWepEnchant); 0: none.</summary>
    public static int EnchantKind(PARAM? ds3Phantoms, int ds3Kind) =>
        Enchants.FirstOrDefault(e => e.Ds3Kind == ds3Kind && ds3Phantoms?[e.Weapon] is not null).ErKind;

    /// <summary>The Elden Ring PhantomParam ID of a DS3 one; -1 (no phantom) when DS3 has no such row.</summary>
    public static int For(PARAM? ds3Phantoms, int ds3Id) => ds3Id > 0 && ds3Phantoms?[ds3Id] is not null ? RowBase + ds3Id : -1;

    /// <summary>The Elden Ring PhantomParam ID for a DS3 character's NpcParam row; -1 when it is no phantom.</summary>
    public static int ForNpc(PARAM? ds3Phantoms, PARAM.Row? ds3Npc) =>
        ds3Npc is null ? -1 : For(ds3Phantoms, PeopleArmour.Cell(ds3Npc, "PhantomParamId"));

    /// <summary>Puts DS3's phantom colours on a character's Elden Ring row (none when DS3 has none there); whether it has any.</summary>
    public static bool Apply(PARAM? ds3Phantoms, PARAM.Row? ds3Npc, PARAM.Row er)
    {
        int id = ForNpc(ds3Phantoms, ds3Npc);
        ParamDefaults.Set(er, "phantomShaderId", id);
        return id > 0;
    }

    /// <summary>Adds DS3's rows to Elden Ring's (<see cref="Write"/>) and returns DS3's param; null when either game's can't be read.</summary>
    public static PARAM? Share(ParamStore er, ParamStore ds3)
    {
        if (ds3.Get(ParamName) is not { } from || er.Get(ParamName) is not { } to)
            return null;
        Write(to, from);
        return from;
    }

    /// <summary>Adds every DS3 PhantomParam row to Elden Ring's, those of weapon buffs also where its program looks for them; rows already there are kept. Returns how many were added.</summary>
    public static int Write(PARAM er, PARAM ds3)
    {
        int added = 0;
        var usual = ParamDefaults.Common(er);
        var rows = ds3.Rows.Where(r => r.ID > 0).Select(r => (Id: RowBase + r.ID, Source: r))
            .Concat(Enchants.Where(e => EnchantKind(ds3, e.Ds3Kind) > 0).SelectMany(e => new[] { (Id: EnchantWeapon + e.ErKind, Source: ds3[e.Weapon]), (Id: EnchantShield + e.ErKind, Source: ds3[e.Shield]) })
                .Where(r => r.Source is not null).Select(r => (r.Id, r.Source!)));
        foreach (var (id, source) in rows.Where(r => er[r.Id] is null).ToList())
        {
            var row = new PARAM.Row(id, $"[DS3] {source.Name}", er.AppliedParamdef);
            ParamDefaults.Fill(row, usual);
            Convert(source, row, MapUnlitLight.Scale(null));
            er.Rows.Add(row);
            added++;
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return added;
    }

    /// <summary>One DS3 row's colours in Elden Ring's fields, its added light times <paramref name="light"/>.</summary>
    internal static void Convert(PARAM.Row ds3, PARAM.Row er, float light)
    {
        foreach (var (number, name, lit) in Colours)
        {
            foreach (var channel in "RGB")
                ParamDefaults.Copy(ds3, $"{channel}{number}", er, name + channel);
            ParamDefaults.Set(er, name + "A", Float(ds3, $"Alpha{number}") * (lit ? light : 1));
        }
        ParamDefaults.Copy(ds3, "GhostAlpha1", er, "alpha");
        ParamDefaults.Copy(ds3, "GhostAlpha2", er, "blendRate");
        foreach (var (field, value) in new[] { ("blendType", 0), ("isEdgeSubtract", 0), ("isFrontSubtract", 0), ("isNo2Pass", 0), ("edgePower", 1), ("glowScale", 0) })
            ParamDefaults.Set(er, field, value);
    }

    private static float Float(PARAM.Row row, string field) =>
        ParamDefaults.Cell(row, field)?.Value is { } v and not byte[] ? System.Convert.ToSingle(v) : 0;
}
