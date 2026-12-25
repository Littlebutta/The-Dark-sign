using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Ports DS3 SpEffectVfxParam rows into Elden Ring's under new IDs: what a SpEffect looks like while it lasts (the
/// glow on the Moonlight Greatsword's blade, the frost on the Pontiff Knight Curved Sword, the flame on the Onyx
/// Blade). Both games keep the visuals of an effect out of SpEffectParam, in rows the effect names (DS3 EffectVfx0-7,
/// Elden Ring vfxId-vfxId7), and the two structs are the same engine struct a game apart: the effect played when the
/// SpEffect starts, while it lasts and when it ends (three FXR IDs with a dummy poly each), the blade span a weapon
/// enchant is drawn along (eight start / end dummy poly pairs, which Paramdex's DS3 def calls SpSfxId0-15) and the
/// same flags. Without these rows a ported DS3 effect was invisible, and an effect that is only visual was skipped.
/// <para>The FXR IDs are DS3's and are renumbered by the effect port (FxrPort), which runs later in the build, so a
/// new row is written with its effect fields empty and <see cref="Bind"/> fills them in once the effects are
/// converted. An effect that couldn't be converted stays empty (-1), never a DS3 number, which would name an
/// unrelated Elden Ring effect.</para>
/// Elden Ring-only fields take the value most Elden Ring rows have. Method (RULE 3): the row layout and the way a
/// SpEffect, a bullet and a weapon name their effects follow sn0wsh00's Elden Ring FXR / bullet articles (Nexus Mods
/// article 396) and Paramdex's field names; the conversion itself is this project's.
/// </summary>
public sealed class VfxPort
{
    /// <summary>First ID of the ported rows; Elden Ring's own stop far below.</summary>
    public const int FirstNewId = 69_000_000;

    internal static readonly string[] Ds3EffectFields = ["midstSfxId", "InitSfxId", "finishSfxId"];

    // DS3 field -> Elden Ring field, same meaning. The three effect IDs wait for Bind.
    private static readonly (string Ds3, string Er)[] Fields =
    [
        ("camouflageBeginDist", "camouflageBeginDist"), ("camouflageEndDist", "camouflageEndDist"),
        ("midstDmyId", "midstDmyId"), ("initDmyId", "initDmyId"), ("finishDmyId", "finishDmyId"),
        ("effectType", "effectType"),
        ("playCategory", "playCategory"), ("playPriority", "playPriority"),
        ("existEffectForSoul", "existEffectForSoul"),
        ("existInvisibleAtCamouflage", "effectInvisibleAtCamouflage"), ("useCamouflage", "useCamouflage"),
        ("invisibleAtFriendCamouflage", "invisibleAtFriendCamouflage"), ("halfCamouflage", "halfCamouflage"),
        ("isInvisibleWeapon", "isInvisibleWeapon"), ("isSilence", "isSilence"),
        // The next bits after isSilence, in the same order in both games; Paramdex's DS3 names for them are guesses. The
        // first three draw the effect over a player's whole body instead of at one dummy poly (read alike by both programs:
        // DS3 0x9e15eb, Elden Ring 0x47b0c1). DS3's 28 rows with the first are its poison, toxic, frostbite, maggots, Power
        // Within, Magic Barrier and the like, most without a dummy poly. Up to 1.0.1218 they were left at 0, and those
        // effects stood at the feet.
        ("isGauntletProtectorId", "isMidstFullbody"), ("Unk1", "isInitFullbody"), ("Unk2", "isFinishFullbody"), ("Unk3", "isVisibleDeadChr"),
        // The colour a buff gives the swing trail (SwingTrails.Offset): the same kinds in both games. Up to 1.0.1218 a burning or
        // crackling weapon drew the plain streak.
        (SwingTrails.Ds3KindField, SwingTrails.ErKindField),
    ];

    /// <summary>
    /// What picks one of several sizes of an effect. Both games add a number to the effect's ID: the size of the weapon it
    /// burns on, or of the character it is on (NpcParam's sfxSize, 0 to 2, DS3's in a ported row).
    /// </summary>
    public enum SizedBy
    {
        /// <summary>The weapon: DS3's bit Paramdex calls Unk4, Elden Ring's isUseOffsetEnchantSfxSize, on the same rows of both
        /// games (62 303001, 151 303011, 152 303061).</summary>
        Weapon,

        /// <summary>The character: existEffectForLarge, on poison, frostbite, corrosion and the like. DS3 adds 20,000 for size 1 and
        /// 10,000 for 2 (table at 0x2991fc8), Elden Ring 2 and 1 (0x2bc5880).</summary>
        Body,

        /// <summary>The effects a <see cref="Body"/> row starts and ends with: Elden Ring adds the size to these too, DS3 doesn't.</summary>
        BodyEnds,
    }

    private static SizedBy? SizeOf(PARAM.Row ds3Row, string ds3Field) =>
        ParamDefaults.Int(ds3Row, "existEffectForLarge") != 0 ? ds3Field == "midstSfxId" ? SizedBy.Body : SizedBy.BodyEnds
        : ParamDefaults.Int(ds3Row, "Unk4") != 0 && ds3Field == "midstSfxId" ? SizedBy.Weapon : null;

    /// <summary>The DS3 effects that come in sizes, by the ID of size 0.</summary>
    public static HashSet<(int Fxr, SizedBy By)> Sized(PARAM? ds3Vfx) =>
        [.. (ds3Vfx?.Rows ?? []).SelectMany(r => Ds3EffectFields.Select(f => (Fxr: ParamDefaults.Int(r, f), By: SizeOf(r, f))))
            .Where(s => s is { Fxr: > 0, By: not null }).Select(s => (s.Fxr, s.By!.Value))];

    private const int Ds3Fist = 5, ErSmall = 6, ErFist = 7;

    /// <summary>
    /// The DS3 effects for each number Elden Ring can add, from 0 up, as what to add to the DS3 ID, best first. A weapon's 0 to 4
    /// are the same in both games: most weapons, greatswords and great axes, ultra greatswords, clubs, great clubs. DS3's 5 is
    /// the Caestus, 7 in Elden Ring, whose own 5 is empty; its 6 (daggers, hand axes) and 8 (the staffs of its colossal foes) are new.
    /// </summary>
    public static int[][] Sizes(SizedBy by) => by switch
    {
        SizedBy.Weapon => [[0], [1, 0], [2, 1, 0], [3, 0], [4, 3, 0], [Ds3Fist, 0], [0], [Ds3Fist, 0], [4, 3, 2, 0]],
        SizedBy.Body => [[0], [10_000, 0], [20_000, 0]],
        _ => [[0], [0], [0]],
    };

    /// <summary>
    /// A DS3 weapon's size, the high byte of the field Paramdex calls Unk34: it stands before the weapon type, where Elden Ring
    /// has DerivationLevelType and enchantSfxSize. 1 on greatswords and great axes, 2 on Lorian's and the Fume sword, 3 on
    /// clubs, 4 on great clubs, 5 on the Caestus.
    /// </summary>
    public static int Ds3EnchantSize(PARAM.Row ds3Weapon) => ParamDefaults.Int(ds3Weapon, "Unk34") >> 8 & 0xFF;

    /// <summary>The Elden Ring size of a ported weapon. DS3's daggers and hand axes (0) keep Elden Ring's small size for its own greases.</summary>
    public static int ErEnchantSize(int ds3Size, int templateSize) =>
        ds3Size switch { 0 => templateSize == ErSmall ? ErSmall : 0, >= Ds3Fist => ErFist, _ => ds3Size };

    private static readonly (string Ds3, string Er)[] EffectFields =
        [("midstSfxId", "midstSfxId"), ("InitSfxId", "initSfxId"), ("finishSfxId", "finishSfxId")];

    /// <summary>
    /// The sounds a row plays while its effect lasts, when it starts and when it ends: the hum of a resin or of Magic Weapon,
    /// the crackle of a burning body, the poison's bubbling (97 of DS3's rows, nearly all a loop the game holds until the
    /// effect is over). Both games play them as effect sounds (Play_s...): Elden Ring's bank has the numbers in its own rows
    /// as that kind only. Up to 1.0.1218 they were cleared, and every DS3 buff and ailment was silent.
    /// </summary>
    private static readonly (string Ds3, string Er)[] SoundFields =
        [("midstSeId", "midstSeId"), ("InitSeId", "initSeId"), ("finishSeId", "finishSeId")];

    // DS3 references that mean something else (or nothing) in Elden Ring: armour swaps (Armour), decals, material params.
    private static readonly string[] Cleared = ["transformProtectorId", "decalId1", "decalId2", "materialParamId"];

    private readonly PARAM _er, _ds3;
    private readonly object?[] _defaults;
    private readonly Dictionary<int, int> _ported = [];
    private readonly List<(PARAM.Row Row, string Field, int Ds3Fxr, SizedBy? By)> _pending = [];
    private int _next = FirstNewId;
    private int _bound, _unbound, _sized;

    public VfxPort(ParamStore er, ParamStore ds3)
        : this(er.Get("SpEffectVfxParam") ?? throw new InvalidDataException("Elden Ring has no SpEffectVfxParam"),
            ds3.Get("SpEffectVfxParam") ?? throw new InvalidDataException("DS3 has no SpEffectVfxParam"))
    {
    }

    internal VfxPort(PARAM er, PARAM ds3)
    {
        _er = er;
        _ds3 = ds3;
        _defaults = ParamDefaults.Common(_er);
        // The blade span Elden Ring's own enchant rows use, per enchant type (1 right-hand weapon, 2 left hand / held
        // flame): the most common set of its eight start / end dummy poly pairs.
        _enchantSpans = _er.Rows.Where(r => ParamDefaults.Int(r, "effectType") is 1 or 2).GroupBy(r => ParamDefaults.Int(r, "effectType"))
            .ToDictionary(g => g.Key, g => g.GroupBy(r => string.Join(",", SpanFields.Select(f => ParamDefaults.Int(r, f))))
                .OrderByDescending(x => x.Count()).First().Key.Split(',').Select(int.Parse).ToArray());
    }

    private readonly Dictionary<int, int[]> _enchantSpans;

    private static readonly string[] SpanFields =
        [.. Enumerable.Range(0, 8).SelectMany(k => new[] { $"enchantStartDmyId_{k}", $"enchantEndDmyId_{k}" })];

    /// <summary>Whether a DS3 row draws a weapon enchant (effectType 1 or 2 in both games).</summary>
    public bool IsEnchant(int ds3Id) => _ds3[ds3Id] is { } row && ParamDefaults.Int(row, "effectType") is 1 or 2;

    public int Count => _ported.Count(p => p.Value > 0);

    /// <summary>DS3 row -> Elden Ring row, for the rows ported so far (-1: nothing to show).</summary>
    public IReadOnlyDictionary<int, int> Ported => _ported;

    /// <summary>The DS3 FXR IDs a DS3 row plays (start, while it lasts, end).</summary>
    public IEnumerable<int> FxrIds(int ds3Id) =>
        _ds3[ds3Id] is { } row ? Ds3EffectFields.Select(f => ParamDefaults.Int(row, f)).Where(id => id > 0) : [];

    /// <summary>The DS3 effect sounds DS3's rows play. The sound port puts them all in the main bank, whichever rows are ported.</summary>
    public IEnumerable<int> SoundIds =>
        _ds3.Rows.SelectMany(r => SoundFields.Select(f => ParamDefaults.Int(r, f.Ds3))).Where(id => id > 0).Distinct();

    /// <summary>DS3's PhantomParam once its rows are in Elden Ring's (<see cref="Enemies.ChrPhantoms"/>); null: no phantom colours.</summary>
    public PARAM? Ds3Phantoms { get; set; }

    /// <summary>
    /// Elden Ring's EquipParamProtector, with DS3's armour in it (<see cref="ArmourPort"/>); null: no effect changes what its
    /// character wears. Both games' rows name a piece to wear while the effect lasts (transformProtectorId, and a bit for a
    /// whole suit): DS3's have the head of wax the Grand Archives' pools give (100000: 48500000) and the dragon's head and
    /// body of the Twinkling Dragon Stones (96 and 167: 1000000). Elden Ring kept the last two, with pieces of its own.
    /// </summary>
    public PARAM? Armour { get; set; }

    /// <summary>The Elden Ring PhantomParam row a DS3 row draws its character with while it lasts (the Untrue White Ring's 80), or -1.</summary>
    private int Phantom(PARAM.Row source) =>
        ParamDefaults.Int(source, "PhantomType") > 0 ? Enemies.ChrPhantoms.For(Ds3Phantoms, ParamDefaults.Int(source, "PhantomParamId")) : -1;

    /// <summary>
    /// Whether a DS3 row shows anything: an effect, hides the weapon, turns its character see-through (camouflage) or
    /// into a phantom, or changes how strongly it glows (<see cref="Ds3Glow"/>).
    /// Up to 1.0.973 a camouflage-only row counted as showing nothing and was left out with the SpEffect that named it:
    /// Sister Friede's vanishing (SpEffect 13210 from her attacks 3013/3020, vfx 60210: useCamouflage, seen from 5.5 m
    /// fading to gone at 4 m) never happened in Elden Ring (Devin, 8 Dec).
    /// </summary>
    public bool Visible(int ds3Id) => _ds3[ds3Id] is { } row && (FxrIds(ds3Id).Any() || ParamDefaults.Int(row, "isInvisibleWeapon") != 0
        || ParamDefaults.Int(row, SwingTrails.Ds3KindField) > 0 || ParamDefaults.Int(row, "useCamouflage") != 0 || ParamDefaults.Int(row, "halfCamouflage") != 0
        || Phantom(row) > 0 || Ds3Glow.Lit(row) is not null);

    /// <summary>Whether a DS3 row lights its character's crawling embers.</summary>
    public bool Burns(int ds3Id) => ds3Id > 0 && _ds3[ds3Id] is { } row && Ds3Glow.Burning(row) is not null;

    /// <summary>
    /// The Elden Ring row that lights a character's crawling embers (<see cref="Enemies.ChrEmber"/>) while a DS3 row lasts, or
    /// -1 when it doesn't: a row of its own, because an Elden Ring row sets one number of a material and most of these DS3
    /// rows already set the glow (<see cref="Ds3Glow.Lit"/>).
    /// </summary>
    public int Embers(int ds3Id)
    {
        if (ds3Id <= 0 || _ds3[ds3Id] is not { } source || Ds3Glow.Burning(source) is not { } amount)
            return -1;
        if (_embers.TryGetValue(amount, out var done))
            return done;
        var row = NewRow("DS3 embers");
        SetMaterial(row, Enemies.ChrEmber.LiveParam, amount);
        Add(row);
        return _embers[amount] = row.ID;
    }

    private readonly Dictionary<float, int> _embers = [];

    /// <summary>The Elden Ring row that paints a character wet, frosted or iron while an effect lasts (<see cref="WetLook"/>).</summary>
    public int Wet(byte type)
    {
        if (_wet.TryGetValue(type, out var done))
            return done;
        var row = NewRow("DS3 wet look");
        ParamDefaults.Set(row, "wetAspectType", type);
        Add(row);
        return _wet[type] = row.ID;
    }

    private readonly Dictionary<byte, int> _wet = [];

    private PARAM.Row NewRow(string name)
    {
        while (_er[_next] is not null)
            _next++;
        var row = new PARAM.Row(_next++, name, _er.AppliedParamdef);
        ParamDefaults.Fill(row, _defaults);
        foreach (var field in Cleared.Concat(EffectFields.Concat(SoundFields).Select(f => f.Er)))
            ParamDefaults.Set(row, field, -1);
        // The tint of a buffed weapon; Port sets DS3's.
        ParamDefaults.Set(row, "soulParamIdForWepEnchant", 0);
        // "Add the weapon's / the character's size to the ID" only where every size was converted (BindPending).
        ParamDefaults.Set(row, "isUseOffsetEnchantSfxSize", 0);
        ParamDefaults.Set(row, "existEffectForLarge", 0);
        return row;
    }

    private void Add(PARAM.Row row)
    {
        _er.Rows.Add(row);
        _er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
    }

    private static void SetMaterial(PARAM.Row row, int param, float value)
    {
        ParamDefaults.Set(row, "materialParamId", param);
        ParamDefaults.Set(row, "materialParamInitValue", value);
        ParamDefaults.Set(row, "materialParamTargetValue", value);
        ParamDefaults.Set(row, "materialParamFadeTime", 0);
    }

    /// <summary>The Elden Ring ID for a DS3 row, porting it on first use; -1 when DS3 has no such row or it shows nothing.</summary>
    public int Port(int ds3Id)
    {
        if (ds3Id <= 0)
            return -1;
        if (_ported.TryGetValue(ds3Id, out var done))
            return done;
        if (!Visible(ds3Id))
            return _ported[ds3Id] = -1;
        var source = _ds3[ds3Id]!;
        var row = NewRow(source.Name ?? "");
        foreach (var (ds3Field, erField) in Fields)
            ParamDefaults.Copy(source, ds3Field, row, erField);
        // The span a weapon enchant is drawn along: sixteen dummy poly IDs (start / end pairs), in the same order in
        // both games (DS3's Dark Blade row has 10300 11300 10310 ... in every other one, exactly as Elden Ring's own
        // enchant rows do). Most DS3 enchant rows leave them all empty and DS3 falls back to the weapon's enchant
        // dummy polys; Elden Ring's rows always spell them out, so an empty DS3 span takes Elden Ring's usual one.
        bool anySpan = Enumerable.Range(0, 16).Any(k => ParamDefaults.Int(source, $"SpSfxId{k}") > 0);
        if (anySpan)
            for (int k = 0; k < 16; k++)
                ParamDefaults.Set(row, SpanFields[k], ParamDefaults.Int(source, $"SpSfxId{k}") is > 0 and var dummy ? dummy : -1);
        else if (_enchantSpans.TryGetValue(ParamDefaults.Int(source, "effectType"), out var span))
            for (int k = 0; k < 16; k++)
                ParamDefaults.Set(row, SpanFields[k], span[k]);
        if (Phantom(source) is > 0 and var phantom)
        {
            ParamDefaults.Copy(source, "PhantomType", row, "phantomParamOverwriteType");
            ParamDefaults.Set(row, "phantomParamOverwriteId", phantom);
        }
        if (ParamDefaults.Int(source, "transformProtectorId") is > 0 and var worn && Armour?[Maps.PeopleArmour.ProtectorBase + worn] is { } piece)
        {
            ParamDefaults.Set(row, "transformProtectorId", piece.ID);
            ParamDefaults.Copy(source, "isFullBodyProtectorId", row, "isFullBodyTransformProtectorId");
        }
        ParamDefaults.Set(row, "soulParamIdForWepEnchant", Enemies.ChrPhantoms.EnchantKind(Ds3Phantoms, ParamDefaults.Int(source, "soulParamIdForWepEnchant1")));
        // How strongly the character's ember maps glow while the effect lasts: the Watchers' swords catch fire (3), Friede's
        // robe as Blackflame (16), Wolnir at the start (0.08). DS3 fades there from the strength before, in the row's own time
        // (mostly 0.3 s); Elden Ring's row needs that strength as a number, which differs by character, so it changes at once
        // (start = end, no time: Elden Ring's own form for a steady value, its rows 51850 and 51451).
        if (Ds3Glow.Lit(source) is { } glow)
            SetMaterial(row, Ds3Glow.LiveParam, glow);
        foreach (var (ds3Field, erField) in EffectFields)
            if (ParamDefaults.Int(source, ds3Field) is > 0 and var fxr)
                _pending.Add((row, erField, fxr, SizeOf(source, ds3Field)));
        // A number DS3 has no sound of is in no bank of ours either: it stays silent in both games.
        foreach (var (ds3Field, erField) in SoundFields)
            if (ParamDefaults.Int(source, ds3Field) is > 0 and var sound)
                ParamDefaults.Set(row, erField, SoundPort.Number(sound));
        Add(row);
        if (_effects is not null)
            BindPending();
        return _ported[ds3Id] = row.ID;
    }

    private FxrPort.Result? _effects;

    /// <summary>Gives every ported row (and the ones ported after this) the Elden Ring IDs of its converted effects.</summary>
    public void Bind(FxrPort.Result effects)
    {
        _effects = effects;
        BindPending();
    }

    public bool IsBound => _effects is not null;

    private void BindPending()
    {
        foreach (var (row, field, fxr, sized) in _pending)
        {
            if (sized is { } by && _effects!.Sizes.TryGetValue((fxr, by), out var first))
            {
                ParamDefaults.Set(row, field, first);
                ParamDefaults.Set(row, by == SizedBy.Weapon ? "isUseOffsetEnchantSfxSize" : "existEffectForLarge", 1);
                _bound++;
                _sized++;
            }
            else if (_effects!.Map(fxr) is { } id)
            {
                ParamDefaults.Set(row, field, id);
                _bound++;
            }
            else
                _unbound++;
        }
        _pending.Clear();
    }

    public string Summary => $"{Count} visual rows, {_bound} effects shown ({_sized} by the weapon's or the character's size), {_unbound} left empty (effect not converted)";
}

/// <summary>Helpers for writing rows of an Elden Ring param from a DS3 row of a differently named def.</summary>
internal static class ParamDefaults
{
    /// <summary>
    /// For each field, the value most rows of the param have (null for empty params). A byte array too: Paramdex types what
    /// it doesn't know as padding, and the game reads some of it. SpEffectParam's "pad3" starts with the share of its stamina a
    /// guarded hit costs (Smithbox names it guardStaminaMult): 1 on 11,338 of 11,353 rows, lower on the Greatshield Talisman
    /// (0.8), Shield Grease (0.6), Barricade Shield (0.5) and Deflecting Hardtear (0.35). Up to PR #529 it stayed 0 on nearly
    /// every ported effect, so an enemy that carries one, or a player wearing a DS3 ring, guarded without losing stamina.
    /// SpEffectVfxParam's "pad" holds two fade rates (fadeOut/InRateCamouflage, 150).
    /// </summary>
    public static object?[] Common(PARAM param, Func<PARAM.Row, bool>? own = null)
    {
        int cells = param.AppliedParamdef.Fields.Count;
        var result = new object?[cells];
        var rows = own is null ? param.Rows : param.Rows.Where(own).ToList();
        if (rows.Count == 0)
            return result;
        for (int i = 0; i < cells; i++)
        {
            if (rows[0].Cells[i].Value is null)
                continue;
            result[i] = rows[0].Cells[i].Value is byte[]
                ? rows.GroupBy(r => Convert.ToHexString((byte[])r.Cells[i].Value!)).OrderByDescending(g => g.Count()).First().First().Cells[i].Value
                : rows.GroupBy(r => r.Cells[i].Value!).OrderByDescending(g => g.Count()).First().Key;
        }
        return result;
    }

    /// <summary>
    /// The SpEffects left with a new row's zeros: whoever wears one takes no damage, deals none and has no health. None of Elden Ring's
    /// 11,619 rows is so; the nine effects of the wave survival's enemies were until PR #635. The definitions' own defaults
    /// (<see cref="ParamStore.RestoreDefaults"/>) have some of an effect's rates at 0 too, so an effect starts from <see cref="Common"/>.
    /// </summary>
    public static List<int> Blank(PARAM spEffects) => spEffects.Rows
        .Where(r => new[] { "maxHpRate", "slashDamageCutRate", "physicsAttackRate" }.All(f => Cell(r, f)?.Value is { } v and not byte[] && Convert.ToDouble(v) == 0))
        .Select(r => r.ID).ToList();

    /// <summary>Starts a new row from the usual values (<see cref="Common"/>).</summary>
    public static void Fill(PARAM.Row row, object?[] common)
    {
        for (int i = 0; i < row.Cells.Count; i++)
            if (common[i] is { } usual)
                row.Cells[i].Value = usual is byte[] bytes ? bytes.Clone() : usual;
    }

    /// <summary>Copies a field when both rows have it, converted to the target's type; out of range keeps the target's value.</summary>
    public static void Copy(PARAM.Row from, string fromField, PARAM.Row to, string toField)
    {
        if (Cell(from, fromField)?.Value is not { } value || value is byte[] || Cell(to, toField) is not { } cell || cell.Value is null or byte[])
            return;
        try
        {
            cell.Value = cell.Value switch
            {
                float => Convert.ToSingle(value),
                double => Convert.ToDouble(value),
                // The same byte, which Paramdex's DS3 defs often type unsigned where Elden Ring's is signed (a bullet's
                // shootAngleXZ 226 is -30).
                sbyte when value is byte b => unchecked((sbyte)b),
                short when value is ushort u => unchecked((short)u),
                // And the other way round (an effect's categoryPriority -56 is 200).
                byte when value is sbyte b => unchecked((byte)b),
                _ => Convert.ChangeType(Math.Round(Convert.ToDouble(value)), cell.Value.GetType()),
            };
        }
        catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException)
        {
        }
    }

    public static void Set(PARAM.Row row, string field, double value)
    {
        if (Cell(row, field) is not { } cell || cell.Value is null or byte[])
            return;
        try { cell.Value = Convert.ChangeType(value, cell.Value.GetType()); }
        catch (OverflowException) { }
    }

    /// <summary>The row's field of this name, or null when the def has none (PARAM.Row's indexer throws).</summary>
    public static PARAM.Cell? Cell(PARAM.Row row, string field) => row.Cells.FirstOrDefault(c => c.Def.InternalName == field);

    public static int Int(PARAM.Row row, string field) => Cell(row, field)?.Value is { } v and not byte[] ? Convert.ToInt32(v) : 0;
}
