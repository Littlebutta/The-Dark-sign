using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's people in their DS3 armour. DS3's NPCs and hostile humans have no body of their own: they are the human
/// body c0000 dressed by a CharaInitParam row (Hawkwood: Chain Helm and the Undead Legion set).
///
/// For every DS3 person the ported maps place:
/// <list type="number">
/// <item>Each armour piece's model (parts/hd|bd|am|lg_m|f_NNNN, and the _l low-detail copy) is converted to Elden
/// Ring's FLVER on plain character materials (<see cref="Enemies.ChrModel"/>), with its textures, under a new model
/// number from <see cref="FirstModel"/>. Both the male and female file are written (the DS3 one that exists stands
/// in for the other), so the body the person gets doesn't decide whether the piece shows.</item>
/// <item>The piece gets an EquipParamProtector row, <see cref="ProtectorBase"/> + its DS3 ID: a copy of the Elden
/// Ring row of its slot that hides the body most like the DS3 piece does (<see cref="ProtectorTemplate"/>), naming the
/// new model.</item>
/// <item>The person gets a CharaInitParam row, <see cref="CharaInitBase"/> + the DS3 row: a copy of the Elden Ring
/// person who stands in for them (their AI and NpcParam) wearing the DS3 pieces, with DS3's sex and face (<see cref="PeopleFaces"/>), and holding
/// DS3's weapons (<see cref="WeaponSlots"/>): the ported weapon (port-weapons' plan) or the Elden Ring weapon of the
/// same name. A DS3 slot that is empty is emptied; a DS3 weapon with neither keeps the stand-in's weapon there and is
/// named in the port log. Up to 1.0.403 every person held their stand-in's weapons (the Champion's Gravetender
/// fought with Inquisitor Ghiza's).</item>
/// </list>
/// The rows are added after port-weapons, so a failure there puts the placed people back on their stand-in's own
/// look (<see cref="Revert"/>) instead of naming rows that don't exist. A piece whose model can't be converted is
/// left off (the row names no armour there). Unproven in game (2026-11-12): that a converted DS3 armour model
/// binds to Elden Ring's body.
/// </summary>
public sealed class PeopleArmour
{
    /// <summary>
    /// The parts a piece hides: DS3's Mask00-97 and Elden Ring's invisibleFlag_SexVer00-95, by the number a part's meshes
    /// have in their material names ("#NN#"). 0 to 16 are the body (<see cref="BodyParts"/>), 60 to 69 the hair, most
    /// others pieces of armour (collars, cuffs, tails) that make room for another piece (<see cref="HideNumbers"/>).
    /// </summary>
    public const int HideFlags = 96;

    /// <summary>
    /// Elden Ring's numbers for the parts of the body and the beard, each with DS3's number for the same place. Read off both
    /// games' bodies, heads and beards (fc_m/fc_f, fg_a_0100/3001/3002, 2026-12-24): Elden Ring has the jaw and the mouth
    /// (1, 2) for DS3's lower face (1), the upper and lower half of an elbow (7, 9) for DS3's 9, and a right and a left hand
    /// (11, 13) for DS3's 11. DS3's 7 and 13 are its people's shirt and trousers, its 2 a long beard.
    /// <para>Up to 1.0.1218 a ported piece took these flags from the Elden Ring row that agreed with the most of DS3's 96
    /// numbers. That left the face or scalp showing under 28 of the player's 95 DS3 helms (Lothric Knight, Havel's, Winged
    /// Knight ...), the bare hands under 66 of 86 gauntlets and the elbows under 24 of 94 chest pieces, and took the neck away
    /// from 5. Elden Ring's body lies within a few millimetres of DS3's (median 0 to 5 mm inside it, part by part), so what
    /// DS3 leaves in place under a piece fits there too.</para>
    /// </summary>
    public static readonly (int Er, int Ds3)[] BodyParts =
    [
        (0, 0), (1, 1), (2, 1), (3, 3), (4, 4), (78, 1), (80, 1), (79, 2),
        (5, 5), (6, 6), (7, 9), (8, 8), (9, 9), (10, 10), (11, 11), (13, 11), (12, 12), (14, 14), (15, 15), (16, 16),
    ];

    // Elden Ring's second torso, which nearly all of its chest pieces hide and DS3 doesn't have.
    private const int SecondTorso = 73;

    /// <summary>Elden Ring's CharaInitParam rows end at 2,999,999.</summary>
    public const int CharaInitBase = 3_000_000;
    /// <summary>Elden Ring's EquipParamProtector rows end at 9,999,999; DS3's are 8 digits.</summary>
    public const int ProtectorBase = 100_000_000;
    /// <summary>Elden Ring's armour models end at 3230 (and one 9000).</summary>
    public const int FirstModel = 5000;
    /// <summary>The Elden Ring armour set whose binders give the layout and FLVER header (DS3 has no 1000 set; 1010 is the first full one).</summary>
    public const int TemplateModel = 1010;

    /// <summary>DS3 / Elden Ring equipModelCategory -> file prefix and CharaInit field (DS3 name, Elden Ring name).</summary>
    public static readonly (int Category, string Prefix, string Ds3Field, string ErField)[] Slots =
    [
        (5, "hd", "equip_Helm", "equip_Helm"),
        (2, "bd", "equip_Armor", "equip_Armer"),
        (1, "am", "equip_Gaunt", "equip_Gaunt"),
        (6, "lg", "equip_Leg", "equip_Leg"),
    ];

    /// <summary>
    /// The weapon slots both games' CharaInitParam share (same field names), with Elden Ring's slot type (0: an
    /// EquipParamWeapon row; 1 would read EquipParamCustomWeapon) or null for ammunition. DS3 has no third slot, so
    /// Elden Ring's is emptied with the others.
    /// </summary>
    public static readonly (string Field, string? ErType, bool Ammo)[] WeaponSlots =
    [
        ("equip_Wep_Right", "wepParamType_Right1", false),
        ("equip_Subwep_Right", "wepParamType_Right2", false),
        ("equip_Wep_Left", "wepParamType_Left1", false),
        ("equip_Subwep_Left", "wepParamType_Left2", false),
        ("equip_Arrow", null, true),
        ("equip_Bolt", null, true),
        ("equip_SubArrow", null, true),
        ("equip_SubBolt", null, true),
    ];
    public static readonly (string Field, string ErType)[] ErOnlySlots = [("equip_Subwep_Right3", "wepParamType_Right3"), ("equip_Subwep_Left3", "wepParamType_Left3")];

    /// <summary>
    /// The item slots both games' CharaInitParam share (DS3 Item_01-10, Elden Ring item_01-10, each with itemNum_NN):
    /// the goods a person uses, by slot. A DS3 person's AI picks them by position (ChangeEquipItem(slot), then the use
    /// input), so they keep DS3's order. Halflight (CharaInit 21800) fights with his items 3 and 4, the Ritual Spear
    /// Fragment (the wall of light spears, bullet 42000) and the Divine Spear Fragment (the homing blades, 42100); the
    /// Painting Guardians (21700) throw the Church Guardian Shiv from item 3. Until 2026-12-04 the people kept their
    /// stand-in's items (none on Inquisitor Ghiza's row, Halflight's stand-in), so he never cast either (Devin's
    /// 2026-12-04 playtest: "doesn't look like the correct summon", no glowing spears).
    /// </summary>
    public const int ItemSlots = 10;
    /// <summary>The spell slots both games' CharaInitParam share (equip_Spell_01-07).</summary>
    public const int SpellSlots = 7;

    public static string ItemField(int i) => $"item_{i + 1:D2}";
    public static string ItemNumField(int i) => $"itemNum_{i + 1:D2}";
    public static string SpellField(int i) => $"equip_Spell_{i + 1:D2}";

    /// <summary>
    /// The levels in a CharaInitParam row: DS3's field and Elden Ring's (attunement is Elden Ring's mind, luck its arcane;
    /// vitality is nobody's in Elden Ring, but its program counts the field all the same, <see cref="PeopleLevels"/>).
    /// A person's health, attack and defence are worked out from these, not from its NpcParam row: Vargram, vigor 28 (910
    /// health) on area scaling 3.367, has the 3,063 the game shows for him, with 1,551 in his row as in every person's.
    /// </summary>
    public static readonly (string Ds3, string Er)[] LevelFields =
    [
        ("soulLvl", "soulLv"), ("baseVit", "baseVit"), ("baseWil", "baseWil"), ("baseEnd", "baseEnd"), ("baseStr", "baseStr"),
        ("baseDex", "baseDex"), ("baseMag", "baseMag"), ("baseFai", "baseFai"), ("baseLuc", "baseLuc"),
        ("baseDurability", "baseDurability"),
    ];

    /// <summary>Ring slots both games have (DS3's fifth holds the covenant).</summary>
    public const int RingSlots = 4;
    private static string Ds3RingField(int i) => $"equip_Accessory{i + 1}";
    public static string RingField(int i) => $"equip_Accessory{i + 1:D2}";

    /// <summary>
    /// DS3's Estus only its people carry, as the flask Elden Ring's people carry: the same heal (30% and 50% of their
    /// health) and the same empty row after the last one. Without a row their slot was empty and nobody ever healed.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int> Flasks = new Dictionary<int, int> { [100010] = 50200, [100011] = 50201, [100020] = 50202, [100021] = 50203 };

    /// <param name="Hides">DS3's hide flags (<see cref="Ds3Hides"/>), or null when the DS3 row has none.</param>
    public sealed record Piece(int Ds3Protector, int Category, int Ds3Model, string Name, byte[]? Hides = null);
    /// <param name="Weapons">DS3's value of each of <see cref="WeaponSlots"/> (-1 empty); null: not read, the stand-in's are kept.</param>
    /// <param name="Items">DS3's goods and count in each of the <see cref="ItemSlots"/> item slots; null: not read, the stand-in's are kept.</param>
    /// <param name="Spells">DS3's spell in each of the <see cref="SpellSlots"/> spell slots; null: not read, the stand-in's are kept.</param>
    /// <param name="Levels">DS3's value of each of <see cref="LevelFields"/>; null: not read, the stand-in's are kept.</param>
    /// <param name="Rings">DS3's ring in each of the <see cref="RingSlots"/> slots (-1 empty); null: not read, the stand-in's are kept.</param>
    public sealed record Look(int Ds3CharaInit, string Name, int Sex, IReadOnlyList<Piece?> Pieces, IReadOnlyList<int>? Weapons = null,
        IReadOnlyList<(int Id, int Count)>? Items = null, IReadOnlyList<int>? Spells = null, IReadOnlyList<int>? Levels = null, IReadOnlyList<int>? Rings = null);

    private readonly Dictionary<int, Look> _looks = [];
    /// <summary>DS3 armour model -> its new number (one number for every slot of a DS3 set, so shared textures keep matching).</summary>
    private readonly Dictionary<int, int> _models = [];
    /// <summary>DS3 protector -> converted (its model was written).</summary>
    private readonly HashSet<int> _converted = [];
    /// <summary>Our CharaInit row -> the stand-in's own row it copies, filled as people are placed.</summary>
    public Dictionary<int, int> StandIns { get; } = [];
    public List<string> Notes { get; } = [];
    /// <summary>The DS3 faces of these people; null: they keep their stand-in's.</summary>
    public PeopleFaces? Faces { get; set; }

    public IReadOnlyDictionary<int, Look> Looks => _looks;
    public IReadOnlyDictionary<int, int> Models => _models;

    /// <summary>The CharaInit row a DS3 person placed with this DS3 row wears, or null when it has no look.</summary>
    public int? LookFor(int ds3CharaInit) => _looks.ContainsKey(ds3CharaInit) ? CharaInitBase + ds3CharaInit : null;

    /// <summary>The attributes DS3 gives the person of this row; null when they aren't known.</summary>
    public PeopleLevels? LevelsOf(int ds3CharaInit)
    {
        if (_looks.GetValueOrDefault(ds3CharaInit)?.Levels is not { } levels)
            return null;
        int At(string field) => Array.FindIndex(LevelFields, f => f.Ds3 == field) is var i && i < levels.Count ? Math.Max(0, levels[i]) : 0;
        var all = new PeopleLevels(At("baseVit"), At("baseWil"), At("baseEnd"), At("baseDurability"), At("baseStr"), At("baseDex"), At("baseMag"), At("baseFai"), At("baseLuc"));
        return all.Vigor > 0 ? all : null;
    }

    public static int Cell(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value is { } v and not byte[]
            ? System.Convert.ToInt32(v) : -1;

    public static bool SetCell(PARAM.Row row, string name, int value)
    {
        var cell = row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (cell?.Value is null or byte[])
            return false;
        cell.Value = System.Convert.ChangeType(value, cell.Value.GetType());
        return true;
    }

    /// <summary>
    /// Plans the looks of the DS3 CharaInit rows <paramref name="charaInits"/> (the c0000 people of the ported maps).
    /// <paramref name="takenModel"/> says whether Elden Ring already ships an armour model number.
    /// </summary>
    public static PeopleArmour Plan(PARAM ds3CharaInit, PARAM ds3Protector, IEnumerable<int> charaInits, Func<int, bool> takenModel)
    {
        var plan = new PeopleArmour();
        var numbers = ModelNumbers(ds3Protector, takenModel);
        foreach (var id in charaInits.Where(i => i > 0).Distinct().Order())
        {
            if (ds3CharaInit[id] is not { } row)
            {
                plan.Notes.Add($"DS3 CharaInit {id}: no row");
                continue;
            }
            var pieces = new List<Piece?>();
            foreach (var slot in Slots)
            {
                var protector = Cell(row, slot.Ds3Field);
                if (protector <= 0 || ds3Protector[protector] is not { } p)
                {
                    pieces.Add(null);
                    continue;
                }
                int model = Cell(p, "equipModelID"), category = Cell(p, "equipModelCategory");
                if (model <= 0 || Slots.All(s => s.Category != category))
                {
                    pieces.Add(null);
                    continue;
                }
                plan._models[model] = numbers[model];
                pieces.Add(new Piece(protector, category, model, p.Name ?? "", Ds3Hides(p)));
            }
            plan._looks[id] = new Look(id, row.Name ?? "", Cell(row, "NpcPlayerSex"), pieces, WeaponSlots.Select(w => Cell(row, w.Field)).ToList(),
                Enumerable.Range(0, ItemSlots).Select(i => (Cell(row, ItemField(i)), Cell(row, ItemNumField(i)))).ToList(),
                Enumerable.Range(0, SpellSlots).Select(i => Cell(row, SpellField(i))).ToList(),
                LevelFields.Select(f => Cell(row, f.Ds3)).ToList(),
                Enumerable.Range(0, RingSlots).Select(i => Cell(row, Ds3RingField(i))).ToList());
        }
        return plan;
    }

    /// <summary>
    /// The new model number of every DS3 armour model a body-slot row names: DS3's numbers in rising order from
    /// <see cref="FirstModel"/>, stepping over the numbers Elden Ring ships (<paramref name="takenModel"/>). The same
    /// for the people's looks (port-maps) and the armour the player wears (<see cref="ArmourPort"/>, port-weapons),
    /// which run side by side and so can't hand each other a list. Up to 1.0.753 a set's number was its place among
    /// the sets the placed people wear.
    /// </summary>
    public static Dictionary<int, int> ModelNumbers(PARAM ds3Protector, Func<int, bool> takenModel)
    {
        var numbers = new Dictionary<int, int>();
        int next = FirstModel;
        foreach (var model in ds3Protector.Rows.Where(r => Slots.Any(s => s.Category == Cell(r, "equipModelCategory")))
                     .Select(r => Cell(r, "equipModelID")).Where(m => m > 0).Distinct().Order())
        {
            while (takenModel(next))
                next++;
            numbers[model] = next++;
        }
        return numbers;
    }

    /// <summary>Whether Elden Ring ships an armour model number in any slot (<paramref name="erHas"/>: an archive path exists).</summary>
    public static Func<int, bool> TakenModel(Func<string, bool> erHas) => n => Slots.Any(slot => erHas(PartsPath(slot.Prefix, 'm', n, false)));

    /// <summary>A plan with only model numbers (checks and diagnostics).</summary>
    public static PeopleArmour WithModels(params (int Ds3, int Mine)[] models)
    {
        var plan = new PeopleArmour();
        foreach (var (ds3, mine) in models)
            plan._models[ds3] = mine;
        return plan;
    }

    /// <summary>Adds a planned look (checks).</summary>
    public void AddLook(Look look) => _looks[look.Ds3CharaInit] = look;

    public static string Prefix(int category) => Slots.First(s => s.Category == category).Prefix;

    public static string PartsPath(string prefix, char gender, int model, bool lod) =>
        $"/parts/{prefix}_{gender}_{model:D4}{(lod ? "_l" : "")}.partsbnd.dcx";

    /// <summary>"BD_M_5800_a" -> "BD_M_5000_a" for every slot and gender of a DS3 set that has a new number.</summary>
    public string Rename(string name) =>
        // One pass, so a new number that is also some DS3 set's number isn't renamed a second time.
        SetName.Replace(name, m => int.TryParse(m.Groups[3].Value, out var ds3) && _models.TryGetValue(ds3, out var mine)
            ? $"{m.Groups[1].Value.ToUpperInvariant()}_{m.Groups[2].Value.ToUpperInvariant()}_{mine:D4}" : m.Value);

    private static readonly System.Text.RegularExpressions.Regex SetName =
        new(@"(hd|bd|am|lg)_([mfa])_(\d{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// One converted parts binder: the DS3 model and textures in the Elden Ring template binder's layout (TPF 100,
    /// FLVER 200), with DS3's moving cloth, capes and skirts (<see cref="Enemies.ClothPort"/>).
    /// </summary>
    /// <summary>
    /// Lets <see cref="ConvertBinder"/> draw each material as DS3's own MTD draws it (<see cref="Enemies.ChrBlend"/>:
    /// see-through, cut out, or solid), as ported characters do. Up to 1.0.792 armour and the people's looks went by
    /// the MTD's name alone: a hair or blended MTD without "_e" / "_al" in its name drew solid (the Fire Keeper's hair
    /// as ribbons). Glow maps are drawn too (<see cref="Ds3Glow"/>); up to 1.0.111x all armour was drawn without them.
    /// </summary>
    public void UseDs3Materials(GameArchives ds3, GameArchives er)
    {
        _ds3Mtds = Enemies.ChrBlend.Ds3Mtds(ds3);
        _er = er;
        _ds3 = ds3;
    }

    private IReadOnlyDictionary<string, Enemies.ChrBlend.Ds3Draw>? _ds3Mtds;
    private GameArchives? _er, _ds3;
    private int _hairCut, _seeThrough, _glowing, _sharedTextures, _mixed, _moving;
    private readonly List<string> _stiff = [];

    /// <summary>For the build's report: the files written with DS3's moving cloth, and those whose cloth couldn't be carried over, over every <see cref="ConvertBinder"/> so far.</summary>
    public string ClothNote => $"{_moving} files with DS3's moving cloth" + (_stiff.Count > 0 ? $", FAIL {_stiff.Count} without it ({string.Join("; ", _stiff.Order(StringComparer.Ordinal).Take(4))}{(_stiff.Count > 4 ? "; ..." : "")})" : "");

    /// <summary>Materials cut out by their hair/edge shader alone, see-through ones, and textures taken from DS3's shared files, over every <see cref="ConvertBinder"/> so far.</summary>
    public (int HairCut, int SeeThrough, int Shared) MaterialCounts => (_hairCut, _seeThrough, _sharedTextures);

    public BND4 ConvertBinder(BND4 source, BND4 template, string prefix, char gender, int ds3Model, int newModel, bool lod, List<Enemies.ChrMaterial> materials)
    {
        var templateFlverFile = template.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) ?? throw new InvalidDataException("the template binder has no model");
        var templateFlver = FLVER2.Read(templateFlverFile.Bytes);
        var templateTag = $"{prefix}_M_{TemplateModel:D4}".ToUpperInvariant();
        var newTag = $"{prefix.ToUpperInvariant()}_{char.ToUpperInvariant(gender)}_{newModel:D4}";
        var leafStart = templateFlverFile.Name.Replace('/', '\\').LastIndexOf('\\') + 1;
        var folder = templateFlverFile.Name[..leafStart].Replace(templateTag, newTag, StringComparison.OrdinalIgnoreCase);
        var tpfFlags = template.Files.FirstOrDefault(f => TPF.Is(f.Bytes))?.Flags ?? templateFlverFile.Flags;
        var files = new List<BinderFile>();
        var models = source.Files.Where(f => FLVER2.Is(f.Bytes)).ToDictionary(f => f, f => FLVER2.Read(f.Bytes));
        var held = source.Files.Where(f => TPF.Is(f.Bytes)).SelectMany(f => TPF.Read(f.Bytes).Textures).DistinctBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        // Textures the models draw with that DS3 keeps outside the piece's own file, as ported characters get them
        // (ChrSharedTextures): DS3's chain mail is in /other/systex.tpf.dcx, its ghosts' in /parts/common_body.tpf.dcx. Up to
        // 1.0.111x a ported piece's model named them and no file the port wrote had them. Then the mix of the piece's
        // two-layer materials (ChrLayers).
        var added = _ds3 is null ? [] : Shared(_ds3, models.Values.SelectMany(Enemies.ChrModel.DrawnTextures).Where(path => !held.ContainsKey(Enemies.ChrSharedTextures.NameOf(path))));
        foreach (var t in added)
            held.TryAdd(t.Name, t);
        Interlocked.Add(ref _sharedTextures, added.Count);
        if (_ds3Mtds is { } layered)
            foreach (var model in models.Values)
            {
                Interlocked.Add(ref _mixed, Enemies.ChrLayers.Bake(model, layered, held.GetValueOrDefault, added).Count);
                Interlocked.Add(ref _mixed, Enemies.ChrMail.Bake(model, held.GetValueOrDefault, added).Count);
            }
        // Every texture the binder ships carries this file's own tag (ChrModel.Owned): the low-detail copy its own
        // ("BD_M_5000_L_..."), so no two files the game may hold at once share a texture name.
        var shipped = held.Keys.Concat(added.Select(t => t.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var textureName = Enemies.ChrModel.OwnedNames(Rename, newTag + (lod ? "_L" : ""), shipped);
        // The pixels of each by that name: a layer DS3 adds from a map of its own (a glow, a veil, crawling embers) is only
        // made when the binder has the map. Up to 1.0.13xx nothing asked, and every piece got a second copy of its meshes for
        // the embers of DS3's Lords of Cinder (all of DS3's armour names their maps, at strength 0), without a texture.
        var areas = held.Values.DistinctBy(t => textureName(t.Name), StringComparer.OrdinalIgnoreCase).Where(t => t.Bytes.Length >= 20)
            .ToDictionary(t => textureName(t.Name), t => (long)BitConverter.ToInt32(t.Bytes, 16) * BitConverter.ToInt32(t.Bytes, 12), StringComparer.OrdinalIgnoreCase);
        foreach (var t in added.Where(t => t.Bytes.Length >= 20))
            areas.TryAdd(textureName(t.Name), (long)BitConverter.ToInt32(t.Bytes, 16) * BitConverter.ToInt32(t.Bytes, 12));
        var own = new List<Enemies.ChrMaterial>();
        TPF? textures = null;
        string textureLeaf = $"{newTag}{(lod ? "_L" : "")}.tpf";
        foreach (var file in source.Files)
        {
            var leaf = Rename(ItemText.Leaf(file.Name));
            if (models.TryGetValue(file, out var flver))
            {
                // Material names and texture folders: the low-detail copy names its own materials (its textures are the _l ones).
                // A glow map no file here holds would draw white.
                foreach (var m in flver.Materials)
                    if (Ds3Glow.Slot(m) is { } glowSlot && !shipped.Contains(Path.GetFileNameWithoutExtension(ItemText.Leaf(glowSlot.Path))))
                        glowSlot.Path = "";
                var mtds = _ds3Mtds;
                var (hkx, lists) = Enemies.ClothPort.FilesOf(source);
                foreach (var m in flver.Materials)
                    m.Name = Enemies.ChrHair.MaskName(m.Name, HideNumbers.Of);
                var (cloth, moving, clothNote) = Enemies.ClothPort.Prepare(hkx, lists, flver, HideNumbers.Of);
                if (cloth is not null)
                    Interlocked.Increment(ref _moving);
                else if (clothNote is not null)
                    lock (_stiff)
                        _stiff.Add($"{newTag}{(lod ? "_L" : "")}: {clothNote}");
                var seeThrough = mtds is not null && _er is not null
                    && flver.Materials.Any(m => mtds.TryGetValue(Enemies.ChrBlend.Key(m.MTD), out var draw) && draw.Blended)
                    ? Enemies.ChrBlend.Find(_er) : null;
                own.AddRange(Enemies.ChrModel.Convert(flver, templateFlver, newTag + (lod ? "_L" : ""), textureName,
                    $@"N:\GR\data\Model\parts\FullBody\{newTag}\tex\", plainMaterials: true, erNodes: true, textureArea: name => areas.GetValueOrDefault(name), ds3Mtds: mtds, seeThrough: seeThrough,
                    glow: _er is not null && flver.Materials.Any(m => Ds3Glow.Slot(m) is not null) ? Enemies.ChrGlow.Find(_er) : null, cloth: moving));
                Interlocked.Add(ref _glowing, Enemies.ChrModel.Glowing);
                Interlocked.Add(ref _hairCut, Enemies.ChrModel.HairCutOut);
                Interlocked.Add(ref _seeThrough, Enemies.ChrModel.SeeThrough);
                FlverMaterialNumbers.Apply(flver);
                files.Add(new BinderFile(templateFlverFile.Flags, 200, folder + leaf, flver.Write()));
                if (cloth is not null)
                    files.AddRange(Enemies.ClothPort.PartFiles(cloth, lists!, flver, templateFlverFile.Flags, folder, newTag));
            }
            else if (TPF.Is(file.Bytes))
            {
                var tpf = Enemies.ChrModel.ConvertTpf(TPF.Read(file.Bytes), textureName);
                if (textures is null)
                    (textures, textureLeaf) = (tpf, leaf);
                else
                    textures.Textures.AddRange(tpf.Textures);
            }
        }
        if (!files.Any(f => f.ID == 200))
            throw new InvalidDataException("the DS3 binder has no model");
        if (added.Count > 0)
            (textures ??= new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 }).Textures
                .AddRange(Enemies.ChrModel.ConvertTpf(new TPF { Platform = TPF.TPFPlatform.PC, Textures = added }, textureName).Textures);
        // DS3's metal and shine (Ds3Surface). Up to PR #519 all DS3 armour, the player's and the people's, had a flat "not
        // metal" map over DS3's colours, which are near black wherever the surface is metal: plate, mail and buckles were
        // drawn dark grey and without a glint.
        if (textures is not null)
        {
            own = Enemies.ChrModel.ConvertSurfaces(textures, own);
            files.Add(new BinderFile(tpfFlags, 100, folder + textureLeaf, textures.Write()));
        }
        materials.AddRange(own);
        template.Files = files.OrderBy(f => f.ID).ToList();
        return template;
    }

    // The low-detail models name low-detail copies ("..._a_l"); where DS3 has none in a shared file, the full one takes that name.
    private static List<TPF.Texture> Shared(GameArchives ds3, IEnumerable<string> paths)
    {
        var wanted = paths.DistinctBy(Enemies.ChrSharedTextures.NameOf, StringComparer.OrdinalIgnoreCase).ToList();
        var found = Enemies.ChrSharedTextures.Find(ds3, wanted).Select(t => t.Texture).ToList();
        var low = wanted.Select(Enemies.ChrSharedTextures.NameOf).Where(name => name.EndsWith("_l", StringComparison.OrdinalIgnoreCase) && !found.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        found.AddRange(Enemies.ChrSharedTextures.Find(ds3, low.Select(name => name[..^2])).Select(t => new TPF.Texture(t.Texture.Name + "_l", t.Texture.Format, t.Texture.Flags1, t.Texture.Bytes, t.Texture.Platform)).ToList());
        return found;
    }

    /// <summary>Converts and writes every planned model (male and female, high and low detail); returns the report line.</summary>
    /// <param name="built">A piece port-weapons already gave its model and row (<see cref="ArmourPort"/>): nothing is written for it.</param>
    public string WriteModels(PorterContext ctx, GameArchives ds3, GameArchives er, List<Enemies.ChrMaterial> materials, Func<Piece, bool>? built = null)
    {
        var pieces = _looks.Values.SelectMany(l => l.Pieces).OfType<Piece>().DistinctBy(p => p.Ds3Protector).ToList();
        int written = 0, failed = 0, shared = 0, already = 0;
        UseDs3Materials(ds3, er);
        foreach (var group in pieces.GroupBy(p => (p.Category, p.Ds3Model)))
        {
            var (category, ds3Model) = group.Key;
            if (built is not null && group.All(built))
            {
                foreach (var p in group)
                    _converted.Add(p.Ds3Protector);
                already += group.Count();
                continue;
            }
            var prefix = Prefix(category);
            var newModel = _models[ds3Model];
            try
            {
                foreach (var lod in new[] { false, true })
                {
                    var templatePath = PartsPath(prefix, 'm', TemplateModel, lod);
                    var (templateBytes, compression) = er.ReadWithCompression(templatePath);
                    // DS3's own male and female files; the one that exists stands in for the other.
                    var sources = "mf".ToDictionary(g => g, g => ds3.Contains(PartsPath(prefix, g, ds3Model, lod)) ? PartsPath(prefix, g, ds3Model, lod) : null);
                    if (sources.Values.All(s => s is null))
                        throw new FileNotFoundException($"DS3 has no {PartsPath(prefix, 'm', ds3Model, lod)} (or _f_)");
                    foreach (var g in "mf")
                    {
                        // DS3 ships an empty shell for the sex that shares the other's model (the Sunless Veil's and
                        // Gauntlets' female files are 3.8 KB with nothing to draw, the Maiden Hood's and Gloves' hold
                        // no model: Irina stood bare-handed and bare-headed on the stand-in's skin, 1.0.737). So a
                        // file that can't be converted hands over to the other sex's, as a missing one does.
                        var own = sources[g];
                        var other = sources[g == 'm' ? 'f' : 'm'];
                        BND4 bnd;
                        try
                        {
                            bnd = ConvertBinder(BND4.Read(ds3.Read(own ?? other!)), BND4.Read(templateBytes), prefix, g, ds3Model, newModel, lod, materials);
                        }
                        catch (InvalidDataException) when (own is not null && other is not null)
                        {
                            bnd = ConvertBinder(BND4.Read(ds3.Read(other)), BND4.Read(templateBytes), prefix, g, ds3Model, newModel, lod, materials);
                            shared++;
                        }
                        File.WriteAllBytes(ctx.ModPath(MapPorter.ModParts(PartsPath(prefix, g, newModel, lod))), DcxPack.Compress(bnd.Write(), compression));
                        written++;
                    }
                }
                foreach (var p in group)
                    _converted.Add(p.Ds3Protector);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                failed++;
                Notes.Add($"armour {prefix}_{ds3Model:D4} ({string.Join(", ", group.Select(p => p.Name).Distinct())}): not converted ({e.GetType().Name}: {e.Message}); people wearing it go without that piece");
            }
        }
        return $"people armour: {written} armour binders written for {pieces.Count} DS3 armour pieces ({_converted.Count} converted, {failed} DS3 models failed; {shared} taken from the other sex's file because DS3's own holds no model; {already} pieces already ported with the player's armour; "
               + $"{_hairCut} hair/edge materials cut out, {_seeThrough} see-through as DS3's MTDs draw them, {_glowing} glowing at DS3's strength, {_sharedTextures} textures from DS3's shared files, {_mixed} two-layer materials, {ClothNote})";
    }

    /// <summary>DS3's hide flags of a protector row (Mask00-95), or null when the row has none.</summary>
    public static byte[]? Ds3Hides(PARAM.Row row) => Hides(row, "Mask");

    /// <summary>Elden Ring's hide flags of a protector row (invisibleFlag_SexVer00-95), or null when the row has none.</summary>
    public static byte[]? ErHides(PARAM.Row row) => Hides(row, "invisibleFlag_SexVer");

    /// <summary>Elden Ring's hide flag of a part number.</summary>
    public static string HideField(int number) => $"invisibleFlag_SexVer{number:D2}";

    private static byte[]? Hides(PARAM.Row row, string prefix)
    {
        var flags = new byte[HideFlags];
        bool any = false;
        foreach (var cell in row.Cells)
        {
            var name = cell.Def.InternalName;
            if (name.Length != prefix.Length + 2 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(name.AsSpan(prefix.Length), out var i) || i < 0 || i >= HideFlags || cell.Value is null or byte[])
                continue;
            any = true;
            flags[i] = System.Convert.ToInt32(cell.Value) != 0 ? (byte)1 : (byte)0;
        }
        return any ? flags : null;
    }

    /// <summary>
    /// How many flags of an Elden Ring row differ from a DS3 piece's: those of the armour parts its slot hides
    /// (<see cref="HideNumbers.Flags"/>) and, for a helm, of the hair (60 to 69), which both games cut alike.
    /// </summary>
    public static int HideDistance(byte[] er, byte[] ds3, int category) =>
        HideNumbers.Flags(category, ds3).Count(f => f.Key < HideNumbers.FirstOwn && er[f.Key] != f.Value) + (category == 5 ? Enumerable.Range(60, 10).Count(i => er[i] != ds3[i]) : 0);

    /// <summary>
    /// Makes a ported piece hide the parts DS3's piece hides, and show the ones it shows: of the body (<see cref="BodyParts"/>)
    /// and of the other pieces (<see cref="HideNumbers"/>). The rest of its flags, for parts only Elden Ring has and its hair,
    /// are its template's (<see cref="ProtectorTemplate(PARAM, int, byte[])"/>).
    /// </summary>
    public static void HideParts(PARAM.Row row, byte[]? ds3Hides)
    {
        if (ds3Hides is null)
            return;
        int category = Cell(row, "equipModelCategory");
        foreach (var (er, ds3) in BodyParts)
            SetCell(row, HideField(er), ds3Hides[ds3]);
        if (category == 2)
            SetCell(row, HideField(SecondTorso), 1);
        foreach (var (er, hidden) in HideNumbers.Flags(category, ds3Hides))
            SetCell(row, HideField(er), hidden);
    }

    /// <summary>
    /// The row a new piece copies, among Elden Ring's own rows of its slot. With <paramref name="ds3Hides"/>: the row
    /// whose flags for hair and armour parts are nearest DS3's (fewest different), so a DS3 crown leaves the hair
    /// shown; most come from DS3 itself (<see cref="HideParts"/>). Up to 1.0.42x every piece copied its slot's most
    /// common pattern, a closed helm's (14 flags off the Chain Helm), which hid the head under open helms, hoods and
    /// crowns. Ties go to the more common pattern, then the lowest ID; without DS3 flags, the most common pattern.
    /// </summary>
    public static PARAM.Row? ProtectorTemplate(PARAM erProtector, int category, byte[]? ds3Hides = null) =>
        ProtectorTemplate(erProtector, category, ds3Hides, out _);

    public static PARAM.Row? ProtectorTemplate(PARAM erProtector, int category, byte[]? ds3Hides, out int distance)
    {
        distance = -1;
        var patterns = erProtector.Rows
            .Where(r => r.ID < ProtectorBase && Cell(r, "equipModelCategory") == category && Cell(r, "equipModelId") > 0)
            .GroupBy(r => string.Concat(r.Cells.Where(c => c.Def.InternalName.StartsWith("invisibleFlag", StringComparison.Ordinal)).Select(c => System.Convert.ToString(c.Value))))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Min(r => r.ID))
            .ToList();
        if (patterns.Count == 0)
            return null;
        if (ds3Hides is null)
            return patterns[0].OrderBy(r => r.ID).First();
        var best = patterns
            .Select((g, rank) => (Group: g, Rank: rank, Distance: ErHides(g.First()) is { } er ? HideDistance(er, ds3Hides, category) : int.MaxValue))
            .OrderBy(x => x.Distance).ThenBy(x => x.Rank).First();
        distance = best.Distance;
        return best.Group.OrderBy(r => r.ID).First();
    }

    /// <summary>
    /// Adds the protector and CharaInit rows to <paramref name="regulation"/>; returns the report line.
    /// <paramref name="weapon"/> maps a DS3 weapon or ammunition ID to the Elden Ring row the person holds (null: none);
    /// without it the people keep their stand-in's weapons. <paramref name="goods"/> and <paramref name="spell"/> map
    /// DS3's goods and spells the same way (<see cref="Supply"/>); without them the stand-in's items and spells stay.
    /// <paramref name="ring"/> maps DS3's rings. The levels are always DS3's (<see cref="Level"/>). <paramref name="inRun"/> maps DS3's
    /// weapons for a DS3 run, where an upgrade gives what it does in DS3: a row it says something else for gets a version of its own
    /// (<see cref="RunRows"/>).
    /// <paramref name="voices"/> are the voiceTypes of DS3's men and women (<see cref="PeopleVoices"/>).
    /// </summary>
    public string WriteParams(ParamStore regulation, Func<int, int?>? weapon = null, Func<int, int?>? goods = null, Func<int, int?>? spell = null,
        Func<int, int?>? ring = null, (byte Man, byte Woman)? voices = null, Func<int, int?>? inRun = null)
    {
        var protector = regulation.Get("EquipParamProtector") ?? throw new InvalidDataException("no EquipParamProtector");
        var charaInit = regulation.Get("CharaInitParam") ?? throw new InvalidDataException("no CharaInitParam");
        int protectors = 0, looks = 0, faces = 0, noStandIn = 0, levelled = 0, runs = 0;
        HideNumbers.MarkElden(protector);
        foreach (var piece in _looks.Values.SelectMany(l => l.Pieces).OfType<Piece>().DistinctBy(p => p.Ds3Protector).Where(p => _converted.Contains(p.Ds3Protector)))
        {
            var id = ProtectorBase + piece.Ds3Protector;
            if (protector[id] is not null || ProtectorTemplate(protector, piece.Category, piece.Hides, out var distance) is not { } template)
                continue;
            if (distance >= 0)
                Notes.Add($"armour {piece.Name} ({piece.Ds3Protector}): hides hair as Elden Ring's {template.Name} ({template.ID}) does, {distance} flags off DS3's");
            var row = CopyRow(protector, template, id, piece.Name);
            HideParts(row, piece.Hides);
            SetCell(row, "equipModelId", _models[piece.Ds3Model]);
            protector.Rows.Add(row);
            protectors++;
        }
        foreach (var (ours, standIn) in StandIns)
        {
            var look = _looks[ours - CharaInitBase];
            if (charaInit[ours] is not null)
                continue;
            if (charaInit[standIn] is not { } template)
            {
                noStandIn++;
                continue;
            }
            var row = CopyRow(charaInit, template, ours, look.Name);
            for (int i = 0; i < Slots.Length; i++)
                SetCell(row, Slots[i].ErField, look.Pieces[i] is { } p && _converted.Contains(p.Ds3Protector) ? ProtectorBase + p.Ds3Protector : -1);
            if (look.Sex >= 0)
                SetCell(row, "npcPlayerSex", look.Sex);
            if (voices is { } voice)
                SetCell(row, "voiceType", Cell(row, "npcPlayerSex") == 0 ? voice.Woman : voice.Man);
            if (Faces?.FaceOf(look.Ds3CharaInit) is { } face)
            {
                SetCell(row, "npcPlayerFaceGenId", face);
                if (Faces.HeadRow(protector, look.Pieces[0] is { } helm && _converted.Contains(helm.Ds3Protector) ? helm.Ds3Protector : 0) is { } head)
                    SetCell(row, Slots[0].ErField, head);
                faces++;
            }
            if (weapon is not null)
                Arm(row, look, weapon);
            if (goods is not null && spell is not null)
                Supply(row, look, goods, spell);
            if (ring is not null)
                Wear(row, look, ring);
            if (Level(row, look))
                levelled++;
            charaInit.Rows.Add(row);
            if (weapon is not null && inRun is not null && ForRun(charaInit, row, look, weapon, inRun) is { } run)
            {
                charaInit.Rows.RemoveAll(r => r.ID == run.ID); // an earlier build's
                charaInit.Rows.Add(run);
                runs++;
            }
            looks++;
        }
        protector.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        charaInit.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"people armour: {protectors} EquipParamProtector rows, {looks} CharaInitParam rows (DS3 people in their armour, {faces} with their DS3 face)"
               + (noStandIn > 0 ? $"; {noStandIn} stand-in rows missing" : "")
               + (weapon is null ? "; weapons: the stand-ins' own" : $"; weapons: {_armed} DS3 weapons held, {_emptied} slots emptied as in DS3, {_unmapped} DS3 weapons not ported (stand-in's kept), {runs} people with their weapons at DS3's own level in a DS3 run")
               + (goods is null || spell is null ? "; items and spells: the stand-ins' own"
                   : $"; items: {_items} DS3 goods carried, {_itemsMissing} not ported (slot left empty); spells: {_spells} DS3 spells, {_spellsMissing} not ported (slot left empty)")
               + $"; {levelled} at DS3's levels" + (ring is null ? "" : $", {_rings} DS3 rings worn");
    }

    /// <summary>Puts DS3's levels in a person's row; false when they weren't read or the row has none of the fields.</summary>
    public static bool Level(PARAM.Row row, Look look)
    {
        if (look.Levels is not { } levels)
            return false;
        bool any = false;
        for (int i = 0; i < LevelFields.Length && i < levels.Count; i++)
            if (levels[i] > 0)
                any |= SetCell(row, LevelFields[i].Er, levels[i]);
        return any;
    }

    private int _rings;

    /// <summary>Puts DS3's rings in a person's row, slot for slot, and empties the others (Hodrick's two Tearstone rings).</summary>
    public void Wear(PARAM.Row row, Look look, Func<int, int?> ring)
    {
        if (look.Rings is not { } rings)
            return;
        for (int i = 0; i < RingSlots && i < rings.Count; i++)
        {
            int? er = rings[i] > 0 ? ring(rings[i]) : null;
            if (SetCell(row, RingField(i), er ?? -1) && er is not null)
                _rings++;
        }
    }

    private int _items, _itemsMissing, _spells, _spellsMissing;
    public (int Items, int ItemsMissing, int Spells, int SpellsMissing) SupplyCounts => (_items, _itemsMissing, _spells, _spellsMissing);

    /// <summary>
    /// Puts DS3's items and spells in a person's row, slot for slot (<see cref="ItemSlots"/>): a mapped goods row with
    /// DS3's count, and every other slot emptied, so the slot numbers DS3's AI picks name what DS3 put there and no
    /// stand-in's Elden Ring item or spell is left behind. A DS3 item or spell with no Elden Ring row empties its slot.
    /// A count of 0 stays 0, as in 18 of Elden Ring's own rows: Halflight and the Painting Guardians have a flask slot
    /// with nothing in it, so they never heal.
    /// </summary>
    public void Supply(PARAM.Row row, Look look, Func<int, int?> goods, Func<int, int?> spell)
    {
        if (look.Items is { } items)
            for (int i = 0; i < ItemSlots && i < items.Count; i++)
            {
                var (ds3, count) = items[i];
                int? er = ds3 > 0 ? goods(ds3) : null;
                SetCell(row, ItemField(i), er ?? -1);
                SetCell(row, ItemNumField(i), er is null ? 0 : Math.Clamp(count, 0, 255));
                if (er is not null)
                    _items++;
                else if (ds3 > 0)
                {
                    _itemsMissing++;
                    if (Notes.Count(n => n.StartsWith("item ", StringComparison.Ordinal)) < 20)
                        Notes.Add($"item {ds3} ({look.Name}, {ItemField(i)}): no ported or same-name Elden Ring goods; the slot is left empty");
                }
            }
        if (look.Spells is { } spells)
            for (int i = 0; i < SpellSlots && i < spells.Count; i++)
            {
                int ds3 = spells[i];
                int? er = ds3 > 0 ? spell(ds3) : null;
                SetCell(row, SpellField(i), er ?? -1);
                if (er is not null)
                    _spells++;
                else if (ds3 > 0)
                {
                    _spellsMissing++;
                    if (Notes.Count(n => n.StartsWith("spell ", StringComparison.Ordinal)) < 20)
                        Notes.Add($"spell {ds3} ({look.Name}, {SpellField(i)}): no ported DS3 spell; the slot is left empty");
                }
            }
    }

    /// <summary>
    /// The Elden Ring level at which a person's weapon hits as hard as DS3's does at its own (the last two digits of a
    /// weapon number: Sirris's estoc is +8, 1.8 times its attack). Both games keep the rates in ReinforceParamWeapon, one
    /// row per level from the weapon's type on, but Elden Ring's rise faster (DS3's +4 is 1.4 times the attack, a ported
    /// weapon's <see cref="WeaponUpgrades"/> 1.58 and its +3 1.46), so the level nearest in attack is taken. 0 when a row is missing. Up to the first full build every
    /// person held theirs at +0. <paramref name="inRun"/>: by what a level gives in a DS3 run (<see cref="WeaponUpgrades"/>).
    /// </summary>
    public static int WeaponLevel(PARAM ds3Weapons, PARAM? ds3Levels, int ds3, PARAM erWeapons, PARAM? erLevels, int er, bool inRun = false)
    {
        const int Most = 25;
        int level = ds3 >= 1_000_000 ? ds3 % 100 : 0;
        if (level == 0 || er % 100 != 0 || ds3Weapons[ds3 - level] is not { } from || erWeapons[er] is not { } to)
            return 0;
        static double Rate(PARAM? levels, int row) =>
            levels?[row]?.Cells.FirstOrDefault(c => c.Def.InternalName == "physicsAtkRate")?.Value is { } v and not byte[] ? System.Convert.ToDouble(v) : double.NaN;
        double wanted = Rate(ds3Levels, Cell(from, "reinforceTypeId") + level);
        if (double.IsNaN(wanted))
            return 0;
        int type = Cell(to, "reinforceTypeId"), best = 0;
        double off = double.PositiveInfinity;
        int first = inRun && erLevels?[RunRows.Base + type] is not null ? RunRows.Base + type : type;
        for (int k = 0; k <= Most && Rate(erLevels, first + k) is var rate && !double.IsNaN(rate); k++)
            if (Math.Abs(rate - wanted) < off - 1e-4)
                (best, off) = (k, Math.Abs(rate - wanted));
        return best;
    }

    /// <summary>An armed row's version for a DS3 run, its weapons at the levels <paramref name="inRun"/> gives them; null when those are
    /// the ones it has.</summary>
    internal static PARAM.Row? ForRun(PARAM charaInit, PARAM.Row row, Look look, Func<int, int?> weapon, Func<int, int?> inRun)
    {
        PARAM.Row? run = null;
        for (int i = 0; i < WeaponSlots.Length && i < (look.Weapons?.Count ?? 0); i++)
            if (look.Weapons![i] is > 0 and var ds3 && inRun(ds3) is { } er && er != weapon(ds3))
                SetCell(run ??= CopyRow(charaInit, row, RunRows.Base + row.ID, row.Name ?? ""), WeaponSlots[i].Field, er);
        return run;
    }

    private int _armed, _emptied, _unmapped;
    public (int Armed, int Emptied, int Unmapped) WeaponCounts => (_armed, _emptied, _unmapped);

    /// <summary>
    /// Puts DS3's weapons in a person's row: a mapped weapon (slot type 0, a plain weapon row), an empty DS3 slot
    /// emptied, and Elden Ring's third slots emptied once any DS3 weapon is held. Ammunition is set only when mapped.
    /// </summary>
    public void Arm(PARAM.Row row, Look look, Func<int, int?> weapon)
    {
        if (look.Weapons is not { } ds3Weapons)
            return;
        bool any = false;
        for (int i = 0; i < WeaponSlots.Length && i < ds3Weapons.Count; i++)
        {
            var (field, erType, ammo) = WeaponSlots[i];
            int ds3 = ds3Weapons[i];
            if (ds3 <= 0)
            {
                if (!ammo && SetCell(row, field, -1))
                    _emptied++;
                continue;
            }
            if (weapon(ds3) is { } er)
            {
                SetCell(row, field, er);
                if (erType is not null)
                    SetCell(row, erType, 0);
                if (!ammo)
                {
                    any = true;
                    _armed++;
                }
            }
            else if (!ammo)
            {
                _unmapped++;
                if (Notes.Count(n => n.StartsWith("weapon ", StringComparison.Ordinal)) < 20)
                    Notes.Add($"weapon {ds3} ({look.Name}, {field}): no ported or same-name Elden Ring weapon; the stand-in's is kept");
            }
        }
        if (any)
            foreach (var (field, erType) in ErOnlySlots)
            {
                SetCell(row, field, -1);
                SetCell(row, erType, 0);
            }
    }

    internal static PARAM.Row CopyRow(PARAM param, PARAM.Row from, int id, string name)
    {
        var row = new PARAM.Row(id, name, param.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
        return row;
    }

    /// <summary>Puts every placed person back on their stand-in's own look (the rows couldn't be written).</summary>
    public int Revert(PorterContext ctx, IEnumerable<MapSlots.Slot> slots)
    {
        int reverted = 0;
        foreach (var slot in slots)
        {
            var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(slot.Er)));
            if (!File.Exists(path))
                continue;
            var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
            int here = 0;
            foreach (var e in msb.Parts.Enemies.Where(e => StandIns.ContainsKey(e.CharaInitID)))
            {
                e.CharaInitID = StandIns[e.CharaInitID];
                here++;
            }
            if (here > 0)
                File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
            reverted += here;
        }
        return reverted;
    }

    /// <summary>The c0000 people's DS3 CharaInit rows in these DS3 maps (phantoms are filtered when placing).</summary>
    public static IEnumerable<int> PeopleIn(IEnumerable<MSB3> maps) =>
        maps.SelectMany(m => m.Parts.Enemies).Where(e => EnemyPort.People.IsHuman(e.ModelName) && e.CharaInitID > 0).Select(e => e.CharaInitID);
}
