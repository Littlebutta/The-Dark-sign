using System.Text;
using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's armour as Elden Ring armour the player can find and wear: every DS3 EquipParamProtector row whose model DS3
/// ships. Up to 1.0.753 only the pieces DS3's people wear were ported (<see cref="PeopleArmour"/>), as copies of an
/// Elden Ring row with that row's stats, no name and no icon, so no DS3 armour could be picked up, bought or dropped.
/// <list type="number">
/// <item>Model: the DS3 parts binder converted as for the people (<see cref="PeopleArmour.ConvertBinder"/>, plain
/// character materials, DS3's own textures) under the model number <see cref="PeopleArmour.ModelNumbers"/> gives its
/// set. A piece DS3 models once for both sexes is written once (Elden Ring's equipModelGender 4, its _m file); one
/// with a model per sex is written twice (3).</item>
/// <item>Row: <see cref="PeopleArmour.ProtectorBase"/> + the DS3 ID, the same row the people's CharaInit rows name.
/// What the piece hides of the body is the Elden Ring row's whose hide flags are nearest DS3's
/// (<see cref="PeopleArmour.ProtectorTemplate"/>, as before). Every other field starts at the value most Elden Ring
/// pieces of the slot have, then takes DS3's: weight, the eight damage cut rates, resistances, poise, sell price,
/// hit sounds, face scaling (<see cref="Apply"/>).</item>
/// <item>Name, description and lore go into Elden Ring's DLC02 item text; DS3's icon gets a new icon number
/// (<see cref="IconPort"/>); the F1 menu lists the piece under DS3; Work\reports\ported-items-armour.tsv lists it for
/// DS3's enemy drops, treasure, script awards and shop wares (all through <see cref="ItemPortRun"/>).</item>
/// </list>
/// Rows without an in-game name (the looks of DS3's people and enemies) get the model and the row but no text, icon
/// or list entry. DS3's moving cloth comes with the model, as for the people (<see cref="Enemies.ClothPort"/>).
/// </summary>
public sealed class ArmourPort
{
    /// <summary>Work\reports file: every planned piece, what became of it and its Elden Ring numbers.</summary>
    public const string PlanFile = "armour-plan.tsv";

    /// <summary>New icon numbers of the armour, 53500-55999 (weapons from 50000, goods 51000, rings 53000, spells 56000; 16-bit field).</summary>
    public static int FirstIconId => ItemPorts.IconRanges["armour"].First;
    public static int LastIconId => ItemPorts.IconRanges["armour"].Last;

    /// <summary>
    /// Elden Ring's poise (toughnessCorrectRate, a thousandth per point) per unit of DS3's (1 - Poise, the share of
    /// poise damage a piece takes off). Least squares on the eleven pieces both games name alike and weigh alike:
    /// Knight Armor 0.126 -> 0.024, Black Knight Armor 0.158 -> 0.028, Knight Helm 0.046 -> 0.008, Chain Leggings
    /// 0.049 -> 0.010 ...
    /// </summary>
    public const double PoisePerDs3 = 0.19;

    public sealed class Piece
    {
        public required int Ds3Id { get; init; }
        public required int Category { get; init; }
        public required int Ds3Model { get; init; }
        public required int NewModel { get; init; }
        public required string Name { get; init; }
        /// <summary>DS3 names it in game: a piece the player can own (the rest are looks of DS3's people and enemies).</summary>
        public required bool Wearable { get; init; }
        public int NewId => PeopleArmour.ProtectorBase + Ds3Id;
        /// <summary>Elden Ring's equipModelGender once the model is written: 3 a file per sex, 4 one file (_m) for both.</summary>
        public int Gender { get; set; }
        public bool Written { get; set; }
        public bool HasRow { get; set; }
        public string? Failure { get; set; }
    }

    private readonly List<Piece> _pieces = [];
    private readonly Dictionary<int, int> _models;
    private readonly Dictionary<int, int> _icons = [];
    public IReadOnlyList<Piece> Pieces => _pieces;
    public List<string> Notes { get; } = [];

    private ArmourPort(Dictionary<int, int> models) => _models = models;

    private static double Num(PARAM.Row row, string field) =>
        ParamDefaults.Cell(row, field)?.Value is { } v and not byte[] ? Convert.ToDouble(v) : 0;

    /// <summary>
    /// Plans every DS3 armour row of a body slot whose model DS3 ships (<paramref name="ds3Has"/>: an archive path
    /// exists). <paramref name="ds3Names"/>: DS3's in-game armour names (防具名), or null when the text can't be read:
    /// then a row with a weight and an ID of DS3's player range (1,000,000 up) counts as wearable under its Paramdex name.
    /// </summary>
    public static ArmourPort Plan(PARAM ds3Protector, IReadOnlyDictionary<int, string>? ds3Names, Func<string, bool> ds3Has, Func<int, bool> takenModel)
    {
        var plan = new ArmourPort(PeopleArmour.ModelNumbers(ds3Protector, takenModel));
        int noModel = 0;
        foreach (var row in ds3Protector.Rows.OrderBy(r => r.ID))
        {
            int category = PeopleArmour.Cell(row, "equipModelCategory"), model = PeopleArmour.Cell(row, "equipModelID");
            if (row.ID <= 0 || model <= 0 || PeopleArmour.Slots.All(s => s.Category != category))
                continue;
            var prefix = PeopleArmour.Prefix(category);
            if (!ds3Has(PeopleArmour.PartsPath(prefix, 'm', model, false)) && !ds3Has(PeopleArmour.PartsPath(prefix, 'f', model, false)))
            {
                noModel++;
                continue;
            }
            string? name = null;
            bool named = ds3Names is not null
                ? ds3Names.TryGetValue(row.ID, out name) && !string.IsNullOrWhiteSpace(name)
                : !string.IsNullOrWhiteSpace(row.Name);
            // A piece the player can own has an icon and a weight in DS3. DS3's text also names the looks of its people
            // and enemies (Kirk's Armor of Thorns 201000: model 1110, no icon, weight 0), and up to 1.0.792 those were
            // listed too, beside the real piece under the same name: the F1 menu's first "Armor of Thorns" was Kirk's,
            // with no icon, no stats and another model.
            bool wearable = named && Num(row, "weight") > 0
                && (PeopleArmour.Cell(row, "iconIdM") > 0 || PeopleArmour.Cell(row, "iconIdF") > 0);
            plan._pieces.Add(new Piece
            {
                Ds3Id = row.ID, Category = category, Ds3Model = model, NewModel = plan._models[model],
                Name = (wearable ? name ?? row.Name : row.Name)?.Trim() ?? "", Wearable = wearable,
                Gender = PeopleArmour.Cell(row, "equipModelGender"),
            });
        }
        // One new icon number per DS3 icon, in DS3's order.
        foreach (var icon in plan._pieces.Where(p => p.Wearable).Select(p => ds3Protector[p.Ds3Id]!)
                     .SelectMany(r => new[] { PeopleArmour.Cell(r, "iconIdM"), PeopleArmour.Cell(r, "iconIdF") }).Where(i => i > 0).Distinct().Order())
            if (plan._icons.Count < LastIconId - FirstIconId + 1)
                plan._icons[icon] = FirstIconId + plan._icons.Count;
        plan.Notes.Add($"{plan._pieces.Count} DS3 armour rows planned ({plan._pieces.Count(p => p.Wearable)} the player can wear, {plan._pieces.Select(p => (p.Category, p.Ds3Model)).Distinct().Count()} models, "
                       + $"{plan._icons.Count} icons); {noModel} rows whose model DS3 doesn't ship left out" + (ds3Names is null ? "; DS3's armour names unreadable, Paramdex row names used" : ""));
        return plan;
    }

    /// <summary>The DS3 icons of the wearable pieces and the Elden Ring icon numbers they get.</summary>
    public IEnumerable<IconPort.Entry> IconEntries() => _icons.OrderBy(i => i.Key).Select(i => new IconPort.Entry(i.Key, i.Value));

    // ---- Models ----

    /// <summary>
    /// Converts and writes every planned model on every core (high and low detail); the materials are added to
    /// <paramref name="materials"/>. A set DS3 flags as one model per sex (equipModelGender 3) gets both files when
    /// both of DS3's hold a model; anything else is one _m file (DS3's own _m, else its _f) and gender 4, and a stale
    /// _f file of an older build is deleted.
    /// </summary>
    public string WriteModels(PorterContext ctx, GameArchives ds3, GameArchives er, List<ChrMaterial> materials)
    {
        var helper = PeopleArmour.WithModels(_models.Select(m => (m.Key, m.Value)).ToArray());
        helper.UseDs3Materials(ds3, er);
        var templates = new Dictionary<(string, bool), (byte[] Bytes, DCX.CompressionInfo Compression)>();
        foreach (var slot in PeopleArmour.Slots)
            foreach (var lod in new[] { false, true })
                templates[(slot.Prefix, lod)] = er.ReadWithCompression(PeopleArmour.PartsPath(slot.Prefix, 'm', PeopleArmour.TemplateModel, lod));
        var groups = _pieces.GroupBy(p => (p.Category, p.Ds3Model)).ToList();
        int files = 0;
        long bytes = 0;
        Parallel.ForEach(groups, Parallelism.Options, group =>
        {
            var (category, ds3Model) = group.Key;
            var prefix = PeopleArmour.Prefix(category);
            int newModel = _models[ds3Model];
            var mine = new List<ChrMaterial>();
            try
            {
                bool perSex = group.Any(p => p.Gender == 3);
                foreach (var lod in new[] { false, true })
                {
                    var (templateBytes, compression) = templates[(prefix, lod)];
                    // DS3's low-detail file, else its full one under the low-detail name.
                    string? Source(char g) => new[] { lod, false }.Distinct().Select(l => PeopleArmour.PartsPath(prefix, g, ds3Model, l)).FirstOrDefault(ds3.Contains);
                    string? m = Source('m'), f = Source('f');
                    if (m is null && f is null)
                        throw new FileNotFoundException($"DS3 has no {PeopleArmour.PartsPath(prefix, 'm', ds3Model, lod)} (or _f_)");
                    BND4 Convert(string source, char target) =>
                        helper.ConvertBinder(BND4.Read(ds3.Read(source)), BND4.Read(templateBytes), prefix, target, ds3Model, newModel, lod, mine);
                    void Write(BND4 bnd, char target)
                    {
                        var data = DcxPack.Compress(bnd.Write(), compression);
                        File.WriteAllBytes(ctx.ModPath(MapPorter.ModParts(PeopleArmour.PartsPath(prefix, target, newModel, lod))), data);
                        Interlocked.Increment(ref files);
                        Interlocked.Add(ref bytes, data.Length);
                    }
                    // DS3 ships an empty shell for the sex that shares the other's model (PeopleArmour.WriteModels):
                    // a file that can't be converted hands over to the other sex's.
                    BND4 male;
                    try { male = Convert(m ?? f!, 'm'); }
                    catch (InvalidDataException) when (m is not null && f is not null) { male = Convert(f, 'm'); perSex = false; }
                    Write(male, 'm');
                    if (perSex && m is not null && f is not null)
                    {
                        BND4? female = null;
                        try { female = Convert(f, 'f'); }
                        catch (InvalidDataException) when (!lod) { perSex = false; }
                        catch (InvalidDataException) { female = Convert(m, 'f'); }
                        if (female is not null)
                            Write(female, 'f');
                    }
                    else
                        perSex = false;
                    if (!perSex)
                    {
                        var stale = ctx.ModPath(MapPorter.ModParts(PeopleArmour.PartsPath(prefix, 'f', newModel, lod)));
                        if (File.Exists(stale))
                            File.Delete(stale);
                    }
                }
                foreach (var p in group)
                {
                    p.Written = true;
                    p.Gender = perSex ? 3 : 4;
                }
                lock (materials)
                    materials.AddRange(mine);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                var root = e;
                while (root.InnerException is not null)
                    root = root.InnerException;
                foreach (var p in group)
                    p.Failure = $"{root.GetType().Name}: {root.Message}";
            }
        });
        foreach (var group in groups.Where(g => g.First().Failure is not null))
            Notes.Add($"{PeopleArmour.Prefix(group.Key.Category)}_{group.Key.Ds3Model:D4} ({string.Join(", ", group.Select(p => p.Name).Where(n => n.Length > 0).Distinct().Take(3))}): not converted ({group.First().Failure}); no row is written for it");
        return $"armour models: {files} binders ({bytes / (1 << 20)} MB) written for {groups.Count(g => g.First().Written)} of {groups.Count} DS3 armour models "
               + $"({groups.Count(g => g.First().Written && g.First().Gender == 3)} with a model per sex), {groups.Count(g => g.First().Failure is not null)} failed; "
               + $"{helper.MaterialCounts.HairCut} hair/edge materials cut out, {helper.MaterialCounts.SeeThrough} see-through as DS3's MTDs draw them, {helper.MaterialCounts.Shared} textures from DS3's shared files; {helper.ClothNote}";
    }

    // ---- Rows ----

    /// <summary>DS3 field -> Elden Ring field, the same meaning and scale in both games (measured on the pieces both name alike).</summary>
    private static readonly (string Ds3, string Er)[] Shared =
    [
        ("weight", "weight"), ("sellValue", "sellValue"), ("protectorCategory", "protectorCategory"), ("equipModelCategory", "equipModelCategory"),
        ("headEquip", "headEquip"), ("bodyEquip", "bodyEquip"), ("armEquip", "armEquip"), ("legEquip", "legEquip"), ("partsDamageRate", "partsDamageRate"),
        ("useFaceScale", "useFaceScale"), ("faceScaleM_ScaleX", "faceScaleM_ScaleX"), ("faceScaleM_ScaleZ", "faceScaleM_ScaleZ"),
        ("faceScaleM_MaxX", "faceScaleM_MaxX"), ("faceScaleM_MaxZ", "faceScaleM_MaxZ"), ("faceScaleF_ScaleX", "faceScaleF_ScaleX"),
        ("faceScaleF_ScaleZ", "faceScaleF_ScaleZ"),
        ("PhysDamageCutRate", "neutralDamageCutRate"), ("SlashDamageCutRate", "slashDamageCutRate"), ("StrikeDamageCutRate", "blowDamageCutRate"),
        ("ThrustDamageCutRate", "thrustDamageCutRate"), ("MagicDamageCutRate", "magicDamageCutRate"), ("FireDamageCutRate", "fireDamageCutRate"),
        ("ThunderDamageCutRate", "thunderDamageCutRate"), ("DarkDamageCutRate", "darkDamageCutRate"),
        // Elden Ring keeps one number per pair: immunity (poison, scarlet rot) and, below, robustness, focus, vitality.
        ("resistPoison", "resistPoison"), ("resistPoison", "resistDisease"),
        // DS3's curse is its one resistance of the mind and of instant death: Elden Ring's vitality and focus both.
        ("resistCurse", "resistCurse"), ("resistCurse", "resistSleep"), ("resistCurse", "resistMadness"),
    ];

    /// <summary>
    /// DS3's hit materials (Paramdex "MaterialId2" and "MaterialId4") are Elden Ring's defenseMaterial1 and
    /// defenseMaterialSfx2: the same numbers on every piece both games name alike (Knight 106, Chain 144, Leather
    /// 108). A DS3 number Elden Ring's armour never uses (112, the Exile set: 108 there) takes the nearest-weight
    /// Elden Ring piece's.
    /// </summary>
    private static readonly (string Ds3, string Er)[] HitMaterials = [("MaterialId2", "defenseMaterial1"), ("MaterialId4", "defenseMaterialSfx2")];

    /// <summary>
    /// DS3's weak-spot material ("MaterialId1": 147 on helms, 0 elsewhere) as Elden Ring's (defenseMaterial_Weak1
    /// and its sound: 110 on the Knight and Black Knight Helms, 50 on the other pieces both games name alike).
    /// </summary>
    private static readonly Dictionary<int, int> WeakMaterials = new() { [147] = 110, [0] = 50 };

    /// <summary>Elden Ring's poise for a DS3 piece (<see cref="PoisePerDs3"/>), to its three decimals.</summary>
    public static double Poise(double ds3Poise) => ds3Poise is > 0 and < 1 ? Math.Round((1 - ds3Poise) * PoisePerDs3, 3) : 0;

    /// <summary>
    /// Adds the row of every piece whose model was written; returns the report line. A row already there (an older
    /// regulation) is replaced.
    /// </summary>
    public string Apply(PARAM ds3Protector, PARAM erProtector)
    {
        var own = erProtector.Rows.Where(r => r.ID < PeopleArmour.ProtectorBase && PeopleArmour.Cell(r, "equipModelId") > 0 && Num(r, "weight") > 0).ToList();
        var fields = erProtector.AppliedParamdef.Fields;
        int added = 0, noTemplate = 0;
        var rows = new List<PARAM.Row>();
        foreach (var slot in PeopleArmour.Slots)
        {
            var ofSlot = own.Where(r => PeopleArmour.Cell(r, "equipModelCategory") == slot.Category).ToList();
            var pieces = _pieces.Where(p => p.Written && p.Category == slot.Category).ToList();
            if (pieces.Count == 0)
                continue;
            if (ofSlot.Count == 0)
            {
                noTemplate += pieces.Count;
                continue;
            }
            // What most Elden Ring pieces of the slot have, field by field.
            var common = new object?[fields.Count];
            for (int i = 0; i < fields.Count; i++)
                if (ofSlot[0].Cells[i].Value is not (null or byte[]))
                    common[i] = ofSlot.GroupBy(r => r.Cells[i].Value!).OrderByDescending(g => g.Count()).First().Key;
            var used = HitMaterials.ToDictionary(h => h.Er, h => own.Select(r => PeopleArmour.Cell(r, h.Er)).ToHashSet());
            // Sorted after Elden Ring's own pieces of the slot, in DS3's order (Elden Ring's sortId: slot * 100000 + place).
            int sortBase = ofSlot.Select(r => PeopleArmour.Cell(r, "sortId") / 100_000).GroupBy(b => b).OrderByDescending(g => g.Count()).First().Key * 100_000 + 90_000;
            var order = pieces.Where(p => p.Wearable).OrderBy(p => PeopleArmour.Cell(ds3Protector[p.Ds3Id]!, "sortId")).ThenBy(p => p.Ds3Id)
                .Select((p, i) => (p.Ds3Id, i)).ToDictionary(x => x.Ds3Id, x => x.i);
            foreach (var piece in pieces)
            {
                var source = ds3Protector[piece.Ds3Id]!;
                if (PeopleArmour.ProtectorTemplate(erProtector, slot.Category, PeopleArmour.Ds3Hides(source)) is not { } hides)
                {
                    noTemplate++;
                    continue;
                }
                var row = new PARAM.Row(piece.NewId, piece.Name, erProtector.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                {
                    var value = hides.Cells[i].Value;
                    bool hideFlag = fields[i].InternalName.StartsWith("invisibleFlag", StringComparison.Ordinal);
                    row.Cells[i].Value = value is byte[] b ? b.Clone() : hideFlag ? value : common[i] ?? value;
                }
                PeopleArmour.HideParts(row, PeopleArmour.Ds3Hides(source));
                foreach (var (from, to) in Shared)
                    ParamDefaults.Copy(source, from, row, to);
                // DS3 keeps bleed and frost apart; Elden Ring's robustness is one number for both.
                double robustness = Math.Round((Num(source, "resistBlood") + Num(source, "resistFrost")) / 2);
                ParamDefaults.Set(row, "resistBlood", robustness);
                ParamDefaults.Set(row, "resistFreeze", robustness);
                ParamDefaults.Set(row, "toughnessCorrectRate", Poise(Num(source, "Poise")));
                var nearest = ofSlot.OrderBy(r => Math.Abs(Num(r, "weight") - Num(source, "weight"))).ThenBy(r => r.ID).First();
                foreach (var (from, to) in HitMaterials)
                {
                    int material = PeopleArmour.Cell(source, from);
                    PeopleArmour.SetCell(row, to, material > 0 && used[to].Contains(material) ? material : PeopleArmour.Cell(nearest, to));
                }
                if (WeakMaterials.TryGetValue(PeopleArmour.Cell(source, "MaterialId1"), out var weak))
                {
                    PeopleArmour.SetCell(row, "defenseMaterial_Weak1", weak);
                    PeopleArmour.SetCell(row, "defenseMaterialSfx_Weak1", weak);
                }
                PeopleArmour.SetCell(row, "equipModelId", piece.NewModel);
                PeopleArmour.SetCell(row, "equipModelGender", piece.Gender);
                foreach (var effect in new[] { "residentSpEffectId", "residentSpEffectId2", "residentSpEffectId3" })
                    PeopleArmour.SetCell(row, effect, -1);
                foreach (var (ds3Icon, erIcon) in new[] { ("iconIdM", "iconIdM"), ("iconIdF", "iconIdF") })
                    PeopleArmour.SetCell(row, erIcon, piece.Wearable && _icons.TryGetValue(PeopleArmour.Cell(source, ds3Icon), out var icon) ? icon : 0);
                if (piece.Wearable)
                    PeopleArmour.SetCell(row, "sortId", sortBase + Math.Min(order[piece.Ds3Id], 9_998));
                rows.Add(row);
                piece.HasRow = true;
                added++;
            }
        }
        var ids = rows.Select(r => r.ID).ToHashSet();
        erProtector.Rows.RemoveAll(r => ids.Contains(r.ID));
        erProtector.Rows.AddRange(rows);
        erProtector.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        HideNumbers.MarkElden(erProtector);
        return $"armour: {added} EquipParamProtector rows ({_pieces.Count(p => p.HasRow && p.Wearable)} the player can wear, with DS3's weight, defence, resistances and poise)"
               + (noTemplate > 0 ? $"; {noTemplate} without an Elden Ring row of their slot to start from left out" : "");
    }

    /// <summary>
    /// DS3's equipped effects (residentSpEffectId1-3: the Symbol of Avarice, the Crown of Dusk ...) ported as
    /// the rings' are (<see cref="SpEffectPort.PortEquipped"/>) and named by the rows; returns the report line.
    /// </summary>
    public string ApplyEffects(SpEffectPort effects, PARAM ds3Protector, PARAM erProtector, PARAM? erEffects = null)
    {
        int set = 0, lost = 0;
        // A DS3 effect in a special state Elden Ring armour also uses starts from Elden Ring's armour row with that
        // state, DS3's values on top (as the rings start from talismans). The Thorns set (DS3 6310-6313: stateInfo
        // 123-126, physAtkPower 18/25/18/18) is Elden Ring's Briar set (6021000-6021030: the same states and
        // physicsAttackPower), whose state makes the game deal that attack power on a roll or landing through the
        // "Thorns" behaviours 400-442 both regulations keep (BehaviorParam_PC 404 -> AtkParam_Pc 204). Same for any
        // other DS3 armour state Elden Ring armour shares.
        var talismans = effects.TalismanStates;
        if (erEffects is not null)
        {
            var states = new Dictionary<int, int>(talismans);
            foreach (var (state, er) in SpEffectPort.EquipStatesOf(erProtector, erEffects, PeopleArmour.ProtectorBase, "residentSpEffectId", "residentSpEffectId2", "residentSpEffectId3"))
                states[state] = er;
            effects.TalismanStates = states;
        }
        try
        {
            foreach (var piece in _pieces.Where(p => p.Wearable && p.HasRow))
            {
                var source = ds3Protector[piece.Ds3Id]!;
                var row = erProtector[piece.NewId]!;
                var ported = new List<int>();
                foreach (var field in new[] { "residentSpEffectId1", "residentSpEffectId2", "residentSpEffectId3" })
                {
                    int ds3 = PeopleArmour.Cell(source, field);
                    if (ds3 <= 0)
                        continue;
                    int er = effects.PortEquipped(ds3);
                    if (er > 0)
                        ported.Add(er);
                    else
                    {
                        lost++;
                        Notes.Add($"{piece.Name}: DS3 effect {ds3} ({effects.Ds3Name(ds3)}) could not be ported; the piece goes without it");
                    }
                }
                var targets = new[] { "residentSpEffectId", "residentSpEffectId2", "residentSpEffectId3" };
                for (int i = 0; i < ported.Count && i < targets.Length; i++)
                    if (PeopleArmour.SetCell(row, targets[i], ported[i]))
                        set++;
            }
        }
        finally
        {
            effects.TalismanStates = talismans;
        }
        return $"armour effects: {set} equipped effects ported" + (lost > 0 ? $", {lost} not" : "");
    }

    // ---- The step ----

    /// <summary>Elden Ring text file (in item_dlc02.msgbnd) and the DS3 text kind (<see cref="ItemText.Load"/>) that fills it.</summary>
    private static readonly (string File, string Kind)[] Texts =
        [("ProtectorName_dlc02", "ProtectorName"), ("ProtectorInfo_dlc02", "ProtectorInfo"), ("ProtectorCaption_dlc02", "ProtectorCaption")];

    /// <summary>
    /// The armour's step in port-weapons (<see cref="ItemPorts.Steps"/>): plan, models (after the weapons', both add to
    /// the mod's DLC02 material binder), rows, equipped effects; the text, icons, item-list names and the list the
    /// drops read go to the shared write (<see cref="ItemPortRun"/>).
    /// </summary>
    public static void Run(ItemPortRun run)
    {
        var ds3Protector = run.Ds3.Get("EquipParamProtector") ?? throw new InvalidDataException("DS3 has no EquipParamProtector");
        var erProtector = run.Er.Get("EquipParamProtector") ?? throw new InvalidDataException("Elden Ring has no EquipParamProtector");
        var texts = new Dictionary<string, Dictionary<int, string>>();
        foreach (var (_, kind) in Texts)
            try { texts[kind] = ItemText.Load(run.Ds3Archives, kind); }
            catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"armour: DS3's {kind} not read ({e.GetType().Name}: {e.Message})"); }
        var plan = Plan(ds3Protector, texts.GetValueOrDefault("ProtectorName") is { Count: > 0 } n ? n : null, run.Ds3Archives.Contains,
            PeopleArmour.TakenModel(run.ErArchives.Contains));
        var materials = new List<ChrMaterial>();
        Console.WriteLine(plan.WriteModels(run.Ctx, run.Ds3Archives, run.ErArchives, materials));
        if (materials.Count > 0)
            ChrMaterial.Write(run.Ctx, run.ErArchives, materials);
        Console.WriteLine(plan.Apply(ds3Protector, erProtector));
        if (run.SpEffects is { } effects)
            try { Console.WriteLine(plan.ApplyEffects(effects, ds3Protector, erProtector, run.Er.Get("SpEffectParam"))); }
            catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"armour effects: failed, ported armour has no equipped effects ({e.GetType().Name}: {e.Message})"); }
        else
            Console.WriteLine("armour effects: the weapon effects failed, ported armour has no equipped effects");
        run.Icons.AddRange(plan.IconEntries());
        foreach (var piece in plan._pieces.Where(p => p.Wearable && p.HasRow))
        {
            foreach (var (file, kind) in Texts)
                run.AddText(file, piece.NewId, kind == "ProtectorName" ? piece.Name : texts.GetValueOrDefault(kind)?.GetValueOrDefault(piece.Ds3Id));
            run.Ported(DropPort.Kind.Armor, piece.Ds3Id, piece.NewId, piece.Name);
        }
        foreach (var note in plan.Notes)
            Console.WriteLine("armour: " + note);
        Console.WriteLine($"armour plan: {plan.WritePlan(run.Ctx)}");
    }

    // ---- The plan file ----

    /// <summary>Writes Work\reports\armour-plan.tsv: every planned piece and what became of it.</summary>
    public string WritePlan(PorterContext ctx)
    {
        var lines = new List<string> { "DS3 protector\tElden Ring protector\tslot\tDS3 model\tnew model\tmodel per sex\twearable\tstatus\tname" };
        foreach (var p in _pieces)
            lines.Add(string.Join('\t', p.Ds3Id, p.NewId, PeopleArmour.Prefix(p.Category), p.Ds3Model, p.NewModel, p.Written && p.Gender == 3 ? 1 : 0, p.Wearable ? 1 : 0,
                p.HasRow ? "port" : p.Failure is not null ? "failed: " + p.Failure.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ') : "no row", p.Name.Replace('\t', ' ')));
        var path = ctx.WorkPath("reports", PlanFile);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
        return path;
    }

    // ---- Dry run ----

    /// <summary>
    /// armour-plan: a dry run on the two regulations (nothing is written to the mod). The DS3 files and names come
    /// from the archives, or where they can't be opened (a machine without the games' archives) from the file index
    /// (Work\index\DS3.tsv) and Paramdex's row names. Writes Work\reports\armour-plan.tsv and armour-rows.tsv (the
    /// stats every wearable piece would get).
    /// </summary>
    public static int PlanCommand(PorterContext ctx)
    {
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3).Get("EquipParamProtector") ?? throw new InvalidDataException("DS3 has no EquipParamProtector");
        var er = ctx.LoadParams(PorterGame.EldenRing).Get("EquipParamProtector") ?? throw new InvalidDataException("Elden Ring has no EquipParamProtector");
        Func<string, bool> ds3Has, erHas;
        IReadOnlyDictionary<int, string>? names = null;
        GameArchives? ds3Archives = null;
        try
        {
            ds3Archives = ctx.OpenArchives(PorterGame.DarkSouls3);
            var erArchives = ctx.OpenArchives(PorterGame.EldenRing);
            if (ds3Archives.Entries.Count == 0 || erArchives.Entries.Count == 0)
                throw new IOException("a game folder holds no archives");
            ds3Has = ds3Archives.Contains;
            erHas = erArchives.Contains;
            names = ItemText.Load(ds3Archives, "ProtectorName");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.WriteLine($"armour-plan: the archives can't be opened ({e.GetType().Name}: {e.Message}); using Work\\index and Paramdex row names");
            HashSet<string> Index(string game) => File.ReadLines(ctx.WorkPath("index", $"{game}.tsv")).Select(l => l.Split('\t')[^1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var (ds3Index, erIndex) = (Index("DS3"), Index("ER"));
            ds3Has = ds3Index.Contains;
            erHas = erIndex.Contains;
        }
        var plan = Plan(ds3, names, ds3Has, PeopleArmour.TakenModel(erHas));
        // As the model step would leave them: a file per sex where DS3 flags it and ships both.
        foreach (var p in plan._pieces)
        {
            var prefix = PeopleArmour.Prefix(p.Category);
            p.Gender = p.Gender == 3 && "mf".All(g => ds3Has(PeopleArmour.PartsPath(prefix, g, p.Ds3Model, false))) ? 3 : 4;
            p.Written = true;
        }
        Console.WriteLine(plan.Apply(ds3, er));
        PARAM? erEffects = null;
        try
        {
            var stores = (Er: ctx.LoadParams(PorterGame.EldenRing), Ds3: ctx.LoadParams(PorterGame.DarkSouls3));
            erEffects = stores.Er.Get("SpEffectParam");
            Console.WriteLine(plan.ApplyEffects(new SpEffectPort(stores.Er, stores.Ds3), ds3, er, erEffects));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"armour effects: not tried ({e.GetType().Name}: {e.Message})");
        }
        foreach (var note in plan.Notes)
            Console.WriteLine("armour: " + note);
        Console.WriteLine($"plan: {plan.WritePlan(ctx)}");
        string[] shown = ["weight", "neutralDamageCutRate", "slashDamageCutRate", "blowDamageCutRate", "thrustDamageCutRate", "magicDamageCutRate", "fireDamageCutRate",
            "thunderDamageCutRate", "darkDamageCutRate", "toughnessCorrectRate", "resistPoison", "resistBlood", "resistCurse", "resistSleep", "sellValue", "defenseMaterial1",
            "defenseMaterialSfx2", "defenseMaterial_Weak1", "equipModelId", "equipModelGender", "iconIdM", "iconIdF", "sortId", "sortGroupId", "useFaceScale", "headEquip", "rarity"];
        var lines = new List<string> { "id\tname\thides as\tflags off\t" + string.Join('\t', shown) + "\teffects" };
        // An equipped effect as "id name (state N, physical attack N)".
        string Effects(PARAM.Row row) => string.Join("; ", new[] { "residentSpEffectId", "residentSpEffectId2", "residentSpEffectId3" }
            .Select(f => PeopleArmour.Cell(row, f)).Where(id => id > 0)
            .Select(id => erEffects?[id] is { } e ? $"{id} {e.Name} (state {ParamDefaults.Int(e, "stateInfo")}, icon {ParamDefaults.Int(e, "iconId")}, physical attack {ParamDefaults.Cell(e, "physicsAttackPower")?.Value})" : $"{id}"));
        foreach (var p in plan._pieces.Where(p => p.Wearable && p.HasRow))
        {
            var row = er[p.NewId]!;
            var hides = PeopleArmour.ProtectorTemplate(er, p.Category, PeopleArmour.Ds3Hides(ds3[p.Ds3Id]!), out var distance);
            lines.Add($"{p.NewId}\t{p.Name}\t{hides?.Name}\t{distance}\t" + string.Join('\t', shown.Select(f => ParamDefaults.Cell(row, f)?.Value)) + "\t" + Effects(row));
        }
        var rowsPath = ctx.WorkPath("reports", "armour-rows.tsv");
        File.WriteAllLines(rowsPath, lines, new UTF8Encoding(false));
        Console.WriteLine($"rows: {rowsPath}");
        ds3Archives?.Dispose();
        return plan._pieces.Any(p => p.Wearable && p.HasRow) ? 0 : 1;
    }
}
