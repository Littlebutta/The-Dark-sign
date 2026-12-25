using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// What kind of hit an attack, a projectile or a weapon deals: slash, strike, thrust or plain, which element, and what it
/// is made of. DS3 and Elden Ring keep these in the same places under the same names, but number them differently. Read in
/// both programs (DS3 1.15.2, Elden Ring 2.7.2, 24 Dec 2026):
/// <list type="bullet">
/// <item><c>atkAttribute</c>, the enemy's damage rate a hit is multiplied with. DS3 +0x637b00 counts 1 slash, 2 strike,
/// 3 thrust, 4 plain; Elden Ring +0x68ae70 counts 0, 1, 2, 3, and takes 1.0 (no rate) for anything higher. Copied as it
/// was, a ported slash was a strike, a strike a thrust, a thrust plain, and DS3's plain hits kept the template's kind.</item>
/// <item><c>spAttribute</c>, the element. DS3: 1 none, 2 fire, 3 magic, 4 poison (and blood), 6 lightning, 7 curse, 9 dark, 255 the
/// weapon's. Elden Ring: 0 none, 10 magic, 11 fire, 12 lightning, 13 holy, 20 poison, 26 death blight, 255 the weapon's
/// (DS3 +0x633e13, Elden Ring +0x686d90).</item>
/// <item><c>atkMaterial</c>, the column of HitEffectSfxConceptParam that says what flies off the thing hit. 0 metal, 2 wood
/// and 3 flesh are alike. DS3 goes on with 1 fire, 4 the Abyss's ooze, 5 magic, 6 nothing, 12 burning wind, 13 Abyss gas,
/// 14 strong magic; Elden Ring with 1 leather, 4 stone, 6 nothing, and has no column past 6 (+0xd3e440).</item>
/// <item><c>atkPow_forSfx</c>, the size of that effect: DS3 0 small, 1 normal, 2 large; Elden Ring 0 normal, 1 small, 2 large
/// (HitEffectSfxParam: effects 201000, 201001, 201002 for metal in both games).</item>
/// <item><c>atkBehaviorId</c>, the name an attack gives itself to the script of whoever it hits (env 334). It is the byte
/// Paramdex calls pad1 in DS3's attacks. DS3: 1 a roll, 2 heavy blows of the largest weapons, 3 a parry by an item, 5 the Jailers' branding iron,
/// 6 the shove of a big deacon, 7 a kick, 9 burning ground (its c9997.hks names 1, 3, 6, 7 and 9). Elden Ring: 1 a roll, 2 no twitch on
/// top of the move (its own burning ground says so), and other things from 4 to 16.</item>
/// </list>
/// </summary>
internal static class HitKinds
{
    /// <summary>Elden Ring's "keep the attack's" in a bullet's atkAttribute and spAttribute (+0xd36c30). DS3's is 0.</summary>
    private const int AttacksOwn = 254;

    /// <summary>Elden Ring's "the weapon's" in an attack's fields; DS3's too.</summary>
    private const int Weapons = 255;

    /// <summary>Slash 0, strike 1, thrust 2, plain 3. DS3's 0 (guards, and two attacks without physical damage) counts as
    /// plain.</summary>
    public static int Blow(int ds3) => ds3 is >= 1 and <= 4 ? ds3 - 1 : 3;

    /// <summary>
    /// The element, and which of its looks (spAttributeVariationValue). Elden Ring has no dark: ported dark damage is its
    /// holy, whose look 1 is the black and red one of Destined Death (Maliketh, the Black Knives, the Sword of Darkness)
    /// where 0 is gold.
    /// </summary>
    public static (int Element, int Look) Element(int ds3) => ds3 switch
    {
        2 => (11, 0),
        3 => (10, 0),
        4 or 5 => (20, 0),
        6 or 10 => (12, 0),
        7 => (26, 0),
        9 => (13, 1),
        Weapons => (Weapons, 0),
        _ => (0, 0),
    };

    /// <summary>What the hit is made of. Fire, magic, wind and gas throw nothing off what they hit (Elden Ring's own
    /// projectiles of those kinds say 6 too); the ooze arms of a Pus of Man are flesh.</summary>
    public static int Material(int ds3) => ds3 switch
    {
        0 or 2 or 3 or Weapons => ds3,
        4 => 3,
        _ => 6,
    };

    /// <summary>The size of the hit effect. 4 is DS3's smallest (arrows and bolts: the metal effect 201000).</summary>
    public static int Size(int ds3) => ds3 switch { 0 or 4 => 1, 1 => 0, _ => ds3 };

    /// <summary>DS3's names for attacks that Elden Ring has no number for, above every one its scripts ask about.</summary>
    private const int OwnNames = 100;

    /// <summary>What the shove of a big deacon calls itself (<see cref="Enemies.ScriptRules.Always"/> answers it).</summary>
    public const int Shove = OwnNames + 6;

    /// <summary>The name an attack gives itself, 0 for one without (or whose meaning only DS3's player script knows).</summary>
    public static int Name(int ds3) => ds3 switch
    {
        1 => 1,
        3 or 6 or 7 => OwnNames + ds3,
        9 => 2,
        _ => 0,
    };

    /// <summary>Lays DS3's kind of hit over a ported attack row (AtkParam_Pc or AtkParam_Npc).</summary>
    public static void Attack(PARAM.Row ds3, PARAM.Row er)
    {
        // A weapon's attack without a name keeps the template's: Elden Ring counts a player's hits in a row by it (9).
        if (Name(ParamDefaults.Int(ds3, "pad1")) is > 0 and var name)
            ParamDefaults.Set(er, "atkBehaviorId", name);
        Convert(ds3, "atkAttribute", er, "atkAttribute", Blow);
        Convert(ds3, "spAttribute", er, "spAttribute", v => Element(v).Element);
        Convert(ds3, "spAttribute", er, "spAttributeVariationValue", v => Element(v).Look);
        Convert(ds3, "atkMaterial", er, "atkMaterial", Material);
        Convert(ds3, "atkPowForSfxSe", er, "atkPow_forSfx", Size);
    }

    /// <summary>Lays DS3's kind of hit over a ported bullet: it overrides its attack's where it has one.</summary>
    public static void Bullet(PARAM.Row ds3, PARAM.Row er)
    {
        Convert(ds3, "atkAttribute", er, "atkAttribute", v => v == 0 ? AttacksOwn : Blow(v));
        Convert(ds3, "spAttribute", er, "spAttribute", v => v is 0 or Weapons ? AttacksOwn : Element(v).Element);
        Convert(ds3, "Material_AttackMaterial", er, "Material_AttackMaterial", Material);
    }

    /// <summary>
    /// The element of a ported effect. Elden Ring gives each status its own (every one of its 1,000-odd build-up effects
    /// names it: poison 20, scarlet rot 21, blood 22, frost 23, death blight 26) where DS3 has 4 for poison, toxic and
    /// blood alike, 7 for curse and 1 for frost; what a weapon is coated with is numbered as for attacks. An effect without
    /// either keeps 254, "none of its own".
    /// </summary>
    public static void Effect(PARAM.Row ds3, PARAM.Row er)
    {
        bool Builds(string status) => ParamDefaults.Int(er, status + "AttackPower") > 0;
        int state = ParamDefaults.Int(er, "stateInfo"), ds3Element = ParamDefaults.Int(ds3, "spAttribute");
        var (element, look) =
            Builds("blood") || state == 6 ? (22, 0) :
            Builds("poizon") || state == 2 ? (20, 0) :
            Builds("disease") || state == 5 ? (21, 0) :
            Builds("freeze") || state == 260 ? (23, 0) :
            Builds("curse") || state is 116 or 117 ? (26, 0) :
            ds3Element is 2 or 3 or 6 or 9 ? Element(ds3Element) : (AttacksOwn, 0);
        ParamDefaults.Set(er, "spAttribute", element);
        ParamDefaults.Set(er, "spAttributeVariationValue", look);
    }

    /// <summary>
    /// Lays DS3's kind of hit over a ported weapon row, for the attacks that ask for the weapon's own. An affinity row keeps
    /// the element Elden Ring's affinity gives it (<paramref name="template"/>, the row it was copied from, differs from
    /// <paramref name="templateBase"/>, the template's standard row).
    /// </summary>
    public static void Weapon(PARAM.Row ds3, PARAM.Row er, PARAM.Row template, PARAM.Row templateBase)
    {
        Convert(ds3, "atkMaterial", er, "atkMaterial", Material);
        if (ParamDefaults.Int(template, "spAttribute") == ParamDefaults.Int(templateBase, "spAttribute"))
        {
            Convert(ds3, "spAttribute", er, "spAttribute", v => Element(v).Element);
            Convert(ds3, "spAttribute", er, "spAttributeVariationValue", v => Element(v).Look);
        }
        if (Blows(ds3) is (var first, var second))
        {
            ParamDefaults.Set(er, "atkAttribute", first);
            ParamDefaults.Set(er, "atkAttribute2", second);
        }
    }

    /// <summary>
    /// The two kinds of blow a weapon's own attacks and arts can ask for (253 and 252 in Elden Ring's attacks), from what
    /// both games' menus say it deals: the thrust comes second (Uchigatana slash and thrust, Longsword plain and thrust).
    /// Null when the row names none.
    /// </summary>
    public static (int First, int Second)? Blows(PARAM.Row weapon)
    {
        var kinds = new List<int>();
        foreach (var (field, kind) in new[] { ("isNormalAttackType", 3), ("isSlashAttackType", 0), ("isBlowAttackType", 1), ("isThrustAttackType", 2) })
            if (ParamDefaults.Cell(weapon, field) is { Value: not (null or byte[]) } cell && System.Convert.ToInt32(cell.Value) != 0)
                kinds.Add(kind);
        return kinds.Count == 0 ? null : (kinds[0], kinds[^1]);
    }

    private static void Convert(PARAM.Row ds3, string from, PARAM.Row er, string to, Func<int, int> map)
    {
        // DS3's fields are bytes that Paramdex types signed in places (the weapon's 255 reads -1), and its defs capitalise
        // some of the names.
        if (ds3.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(from, StringComparison.OrdinalIgnoreCase)) is { Value: not (null or byte[]) } cell)
            ParamDefaults.Set(er, to, map(System.Convert.ToInt32(cell.Value) & 0xFF));
    }
}
