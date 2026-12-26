using System.Text;
using System.Text.RegularExpressions;
using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// validate-mod: offline checks of the BUILT mod (Mods\ER) that catch broken output before anyone launches the game.
/// Every reference a ported weapon makes is followed into the mod's own files: its row's params, its moveset section's
/// TAE, animations and behaviour clips, the sounds and effects its events play, and its model. Runs at the end of
/// port-weapons too. Writes Work\reports\validate-mod.txt; exit code 1 when any ERROR was found.
/// </summary>
public static partial class ModValidate
{
    public sealed class Report
    {
        private readonly StringBuilder _text = new();
        public int Errors { get; private set; }
        public int Warnings { get; private set; }
        public List<string> ErrorLines { get; } = [];

        public void Error(string line) { Errors++; ErrorLines.Add(line); _text.AppendLine("ERROR " + line); }
        public void Warn(string line) { Warnings++; _text.AppendLine("WARN  " + line); }
        public void Info(string line) => _text.AppendLine("      " + line);
        public override string ToString() => _text.ToString();
    }

    [GeneratedRegex(@"^a(\d{2,3})_(\d{6})")]
    private static partial Regex AnimName();

    public static int Run(PorterContext ctx)
    {
        var report = Check(ctx);
        var path = ctx.WorkPath("reports", "validate-mod.txt");
        File.WriteAllText(path, report.ToString());
        Console.WriteLine($"validate: {report.Errors} errors, {report.Warnings} warnings (full report: {path})");
        foreach (var line in report.ErrorLines.Take(15))
            Console.WriteLine("  ERROR " + line);
        if (report.ErrorLines.Count > 15)
            Console.WriteLine($"  ... {report.ErrorLines.Count - 15} more in the report");
        return report.Errors > 0 ? 1 : 0;
    }

    /// <summary>
    /// The icon menu files must be a whole set in both qualities (a half set made the DS3 icons vanish on 2026-11-07),
    /// and every ported weapon's icon must be on one of the DS3 sheet layouts in each.
    /// </summary>
    private static void CheckIcons(Report r, string modDir, HashSet<int> icons, IReadOnlyCollection<int> buffs)
    {
        if (IconPort.SetProblem(modDir) is { } problem)
        {
            r.Error($"icons: {problem}; the game mixes its own menus with the mod's and DS3 icons go missing (rebuild with Elden Ring closed)");
            return;
        }
        foreach (var quality in new[] { "hi", "low" })
        {
            var file = Path.Combine(modDir, "menu", quality, "01_common.sblytbnd.dcx");
            if (!File.Exists(file))
            {
                if (icons.Count > 0)
                    r.Warn($"icons: no menu\\{quality} icon files; ported weapons show no icons");
                continue;
            }
            BND4 bnd;
            try { bnd = BND4.Read(DCX.Decompress(File.ReadAllBytes(file))); }
            catch (Exception e) { r.Error($"icons: menu\\{quality}\\01_common.sblytbnd.dcx does not open: {e.GetType().Name}: {e.Message}"); continue; }
            var listed = new HashSet<int>();
            foreach (var layout in bnd.Files.Where(f => ItemText.Leaf(f.Name).StartsWith("SB_Icon_DS3_", StringComparison.Ordinal)))
                foreach (Match m in IconName().Matches(Encoding.UTF8.GetString(layout.Bytes)))
                    listed.Add(int.Parse(m.Groups[1].Value));
            var missing = icons.Where(i => !listed.Contains(i)).Order().ToList();
            if (missing.Count > 0)
                r.Error($"icons: {missing.Count} ported weapon icon(s) are not on a DS3 sheet in menu\\{quality} ({string.Join(", ", missing.Take(10))}); those weapons show no icon");
            else
                r.Info($"icons: menu\\{quality} lists all {icons.Count} ported weapon icons");
            var status = bnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name) == BuffIcons.SheetName + ".layout");
            var unlisted = buffs.Where(b => status is null || !Encoding.UTF8.GetString(status.Bytes).Contains($"MENU_StatusIcon_{b}.png", StringComparison.Ordinal)).ToList();
            if (unlisted.Count > 0)
                r.Warn($"icons: {unlisted.Count} of DS3's buff icons that ported effects name are not in menu\\{quality} ({string.Join(", ", unlisted.Take(10))}); those effects show none under the health bar");
            else
                r.Info($"icons: menu\\{quality} has all {buffs.Count} of DS3's buff icons that ported effects name");
        }
    }

    [GeneratedRegex(@"MENU_ItemIcon_(\d{5})\.png")]
    private static partial Regex IconName();

    public static Report Check(PorterContext ctx)
    {
        var r = new Report();
        string modDir = Path.GetDirectoryName(ctx.ModPath("regulation.bin"))!;
        if (!File.Exists(Path.Combine(modDir, "regulation.bin")))
        {
            r.Error("Mods\\ER\\regulation.bin is missing: nothing was built");
            return r;
        }
        var mod = ParamStore.Load(PorterGame.EldenRing, modDir, ctx.Data);
        var weapons = mod.Get("EquipParamWeapon")!;
        var ported = weapons.Rows.Where(row => row.ID >= WeaponPort.FirstNewId && row.ID < 90_000_000).ToList();
        var bases = ported.Where(row => row.ID % 10000 == 0).ToList();
        // Look-only copies (WeaponPort.Look: an Elden Ring weapon's row with DS3's model, for DS3's people) keep the
        // Elden Ring weapon's icon, moves and hits; only their model is the mod's.
        var lookIds = DarkSign.Porter.Enemies.DropPort.LookWeapons(ctx).Values.ToHashSet();
        r.Info($"{bases.Count - bases.Count(b => lookIds.Contains(b.ID))} ported weapons ({ported.Count} rows with affinities and upgrades), {bases.Count(b => lookIds.Contains(b.ID))} look-only copies for DS3's people");
        if (bases.Count == 0)
            r.Warn("no ported weapon rows (IDs 80000000+) in the mod's regulation");

        // 1. Every file the mod ships must at least open.
        var binders = new Dictionary<string, BND4>(StringComparer.OrdinalIgnoreCase);
        BND4? Binder(params string[] parts)
        {
            var file = Path.Combine([modDir, .. parts]);
            var key = Path.GetRelativePath(modDir, file);
            if (binders.TryGetValue(key, out var known))
                return known;
            if (!File.Exists(file))
                return null;
            try { return binders[key] = BND4.Read(DCX.Decompress(File.ReadAllBytes(file))); }
            catch (Exception e) { r.Error($"{key} does not open: {e.GetType().Name}: {e.Message}"); return null; }
        }

        CheckGrabs(r, mod.Get("ThrowParam"), Binder("chr", "c0000.anibnd.dcx"));

        // 2. Params each ported row points at.
        var sections = new Dictionary<int, List<int>>(); // moveset section -> base rows using it
        var soundOffsets = new Dictionary<int, int>();
        var hitVariations = new HashSet<int>();
        foreach (var row in ported)
        {
            int section = Field(row, "spAtkcategory");
            bool isBase = row.ID % 10000 == 0;
            if (isBase && section >= 90)
            {
                if (!sections.TryGetValue(section, out var list))
                    sections[section] = list = [];
                list.Add(row.ID);
                soundOffsets[section] = Math.Max(soundOffsets.GetValueOrDefault(section), Field(row, "wepSeIdOffset"));
            }
            if (!isBase)
                continue;
            int icon = Field(row, "iconId");
            if (!lookIds.Contains(row.ID) && (icon < WeaponPort.FirstNewIconId || icon > ushort.MaxValue))
                r.Error($"weapon {row.ID}: iconId {icon} outside {WeaponPort.FirstNewIconId}-65535 (Elden Ring's 16-bit icon IDs; lower ones clash with chrmake)");
            int model = Field(row, "equipModelId");
            if (model >= WeaponPort.FirstNewModelId && !File.Exists(Path.Combine(modDir, "parts", $"wp_a_{model:D4}.partsbnd.dcx")))
                r.Error($"weapon {row.ID}: model wp_a_{model:D4}.partsbnd.dcx is not in the mod (the weapon would be invisible)");
            Points(r, mod, row, "swordArtsParamId", "SwordArtsParam");
            Points(r, mod, row, "absorpParamId", "WepAbsorpPosParam");
            Points(r, mod, row, "originEquipWep", "EquipParamWeapon");
            int variation = Field(row, "behaviorVariationId");
            // The game finds a hit's row by ID: 100,000,000 + variation * 1000 + judge (AttackParamPort.RowId).
            int firstHit = AttackParamPort.RowId(1, variation, 0);
            if (variation > 0 && mod.Get("BehaviorParam_PC") is { } behaviour
                && !behaviour.Rows.Any(b => b.ID >= firstHit && b.ID < firstHit + 1000))
                r.Error($"weapon {row.ID}: behaviorVariationId {variation} has no BehaviorParam_PC rows ({firstHit}-{firstHit + 999}); its hits would do nothing");
            else if (variation > 0)
                hitVariations.Add(variation);
        }
        CheckIcons(r, modDir, bases.Where(row => !lookIds.Contains(row.ID)).Select(row => Field(row, "iconId")).ToHashSet(),
            mod.Get("SpEffectParam")!.Rows.Select(row => Field(row, "iconId")).Where(BuffIcons.IsOurs).Distinct().Order().ToList());
        // Behaviour rows the game can never reach: a row of a real variation numbered without the prefix the game adds
        // when it looks a hit up (1 player, 2 enemy). 1.0.183-1.0.271 wrote every ported row that way: ported weapons
        // dealt no damage and ported enemies' attacks did nothing.
        foreach (var name in new[] { "BehaviorParam_PC", "BehaviorParam" })
        {
            if (mod.Get(name) is not { } table)
                continue;
            var lost = table.Rows.Where(b => Field(b, "variationId") > 0 && AttackParamPort.Prefix(b) == 0).ToList();
            if (lost.Count > 0)
                r.Error($"{name}: {lost.Count} rows of {lost.Select(b => Field(b, "variationId")).Distinct().Count()} variations are numbered variation * 1000 + judge " +
                        $"with no prefix (e.g. {lost[0].ID}); the game looks hits up as prefix * 100000000 + variation * 1000 + judge and never finds them");
            // A variation of six digits or more (builds up to 1.0.368 gave each ported enemy its character ID * 100,
            // e.g. 710500) runs into the prefix digit: neither game uses one, and no ported enemy could hurt the player.
            var wide = table.Rows.Where(b => Field(b, "variationId") > AttackParamPort.MaxVariation).ToList();
            if (wide.Count > 0)
                r.Error($"{name}: {wide.Count} rows of {wide.Select(b => Field(b, "variationId")).Distinct().Count()} variations above {AttackParamPort.MaxVariation} " +
                        $"(e.g. row {wide[0].ID}, variation {Field(wide[0], "variationId")}); variation * 1000 reaches the prefix digit and the game never finds them");
            Console.WriteLine($"validate: {name}: {table.Rows.Count(b => Field(b, "variationId") > 0 && AttackParamPort.Prefix(b) > 0)} rows numbered the way the game looks them up, {lost.Count} not, {wide.Count} with a variation above {AttackParamPort.MaxVariation}");
        }
        // Ported hits need a hitbox: an attack row with a sphere/capsule (radius > 0 on a dummy poly). 1.0.183 copied
        // DS3 attack rows with radius 0 and DS3 weapons hit nothing (enemies or walls).
        if (mod.Get("BehaviorParam_PC") is { } behaviours && mod.Get("AtkParam_Pc") is { } attacks)
        {
            int checkedHits = 0, empty = 0, throws = 0, markers = 0;
            foreach (var b in behaviours.Rows.Where(b => hitVariations.Contains(Field(b, "variationId")) && Field(b, "refType") == 0))
            {
                if (attacks[Field(b, "refId")] is not { } atk)
                    continue;
                // DS3's throw and critical rows (backstabs, ripostes, "Hammer - Large Throw": ThrowTypeID / ThrowFlag set,
                // copied by name into Elden Ring's throwTypeId / throwFlag) hit through the throw, not a sphere: DS3 gives
                // them no hitbox either, and 1.0.225-1.0.238 listed 460 of them as swings that hit nothing.
                if (Field(atk, "throwTypeId") > 0 || Field(atk, "throwFlag") > 0)
                {
                    throws++;
                    continue;
                }
                // Rows that deal nothing (every attack value and motion value 0) aren't swings: guard 430/440, guard
                // break and partial parry 460/470/480, parry 600/601, the claw's bleed marker 215/815. Both games give
                // them no hitbox; on 1.0.640's regulation they were all 520 ported "swings without a hitbox", and
                // vanilla Elden Ring weapons have 260 such rows.
                if (!Damages(atk))
                {
                    markers++;
                    continue;
                }
                checkedHits++;
                bool hitbox = Enumerable.Range(0, 16).Any(i => atk[$"hit{i}_Radius"] is { } rad && Convert.ToSingle(rad.Value) > 0
                    && atk[$"hit{i}_DmyPoly1"] is { } dmy && Convert.ToInt32(dmy.Value) >= 0);
                if (!hitbox && ++empty <= 20)
                    r.Error($"behaviour {b.ID}: attack {atk.ID} has no hitbox (every hit radius 0 or no dummy poly); this swing hits nothing");
            }
            if (empty > 20)
                r.Error($"... {empty - 20} more ported swings without a hitbox");
            Console.WriteLine($"validate: {checkedHits - empty}/{checkedHits} ported weapon hits have a hitbox ({throws} throw/critical rows and {markers} rows that deal no damage not counted)");

            // Node flags: Elden Ring marks the nodes dummy polys hang on (DummyOwner) and the mesh's node (Mesh, Bone);
            // DS3 models carry none, and a converted model that kept 0 gives the game no owner for its hit spheres.
            int flaggedModels = 0, unflagged = 0;
            foreach (int model in bases.Select(row => Field(row, "equipModelId")).Where(m => m >= WeaponPort.FirstNewModelId).Distinct().Order())
            {
                var parts = Binder("parts", $"wp_a_{model:D4}.partsbnd.dcx");
                if (parts is null)
                    continue;
                foreach (var f in parts.Files.Where(f => FLVER2.Is(f.Bytes)))
                {
                    FLVER2 flver;
                    try { flver = FLVER2.Read(f.Bytes); }
                    catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { continue; }
                    var owners = flver.Dummies.SelectMany(d => new[] { (int)d.ParentBoneIndex, (int)d.AttachBoneIndex }).Where(i => i >= 0 && i < flver.Nodes.Count).Distinct()
                        .Where(i => !flver.Nodes[i].Flags.HasFlag(FLVER.Node.NodeFlags.DummyOwner)).ToList();
                    var meshes = flver.Meshes.Select(m => m.NodeIndex).Where(i => i >= 0 && i < flver.Nodes.Count).Distinct()
                        .Where(i => !flver.Nodes[i].Flags.HasFlag(FLVER.Node.NodeFlags.Mesh)).ToList();
                    if (owners.Count + meshes.Count == 0)
                    {
                        flaggedModels++;
                        continue;
                    }
                    if (++unflagged <= 10)
                        r.Error($"{ItemText.Leaf(f.Name)}: nodes without their Elden Ring role flag: " +
                                string.Join(", ", owners.Select(i => $"{flver.Nodes[i].Name} (dummy owner)").Concat(meshes.Select(i => $"{flver.Nodes[i].Name} (mesh)"))) +
                                "; the game places this model's hit spheres and effects nowhere");
                }
            }
            if (unflagged > 10)
                r.Error($"... {unflagged - 10} more ported weapon models without node flags");
            Console.WriteLine($"validate: {flaggedModels} ported weapon models carry Elden Ring node flags, {unflagged} don't");

            // Where the hit spheres sit: the dummy polys the attack rows name against the dummy polys the weapon's own
            // model (ported from DS3) carries. The games place weapon hit dummies as 10000 + dummy (right hand) /
            // 11000 + dummy (left); a weapon whose attack rows name dummies its model doesn't have swings without
            // hitting anything (1.0.221: DS3 weapons did no damage while their rows passed the radius check above).
            int reported = 0, missing = 0;
            foreach (var row in bases)
            {
                int variation = Field(row, "behaviorVariationId"), model = Field(row, "equipModelId");
                if (variation <= 0 || model < WeaponPort.FirstNewModelId)
                    continue;
                var parts = Binder("parts", $"wp_a_{model:D4}.partsbnd.dcx");
                if (parts is null)
                    continue;
                var modelDummies = new SortedSet<int>();
                foreach (var f in parts.Files.Where(f => FLVER2.Is(f.Bytes)))
                    try { modelDummies.UnionWith(FLVER2.Read(f.Bytes).Dummies.Select(d => (int)d.ReferenceID)); }
                    catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { }
                var hitDummies = new SortedSet<int>();
                foreach (var b in behaviours.Rows.Where(b => b.ID / 1000 == variation && Field(b, "refType") == 0))
                    if (attacks[Field(b, "refId")] is { } atk)
                        for (int i = 0; i < 16; i++)
                            if (atk[$"hit{i}_Radius"] is { } rad && Convert.ToSingle(rad.Value) > 0)
                                foreach (var field in new[] { $"hit{i}_DmyPoly1", $"hit{i}_DmyPoly2" })
                                    if (atk[field] is { } dmy && Convert.ToInt32(dmy.Value) is >= 0 and var v)
                                        hitDummies.Add(v);
                if (hitDummies.Count == 0)
                    continue;
                bool OnModel(int v) => modelDummies.Contains(v) || modelDummies.Contains(v % 1000) || (v >= 10000 && modelDummies.Contains(v - 10000)) || (v >= 11000 && modelDummies.Contains(v - 11000));
                var found = hitDummies.Where(OnModel).ToList();
                var line = $"weapon {row.ID} (wp_a_{model:D4}): attack dummy polys {string.Join(" ", hitDummies)}; model dummy polys {string.Join(" ", modelDummies.Take(24))}{(modelDummies.Count > 24 ? " ..." : "")}; {found.Count}/{hitDummies.Count} on the model";
                if (found.Count == 0)
                {
                    missing++;
                    if (missing <= 10)
                        r.Warn(line + " (its hit spheres have nowhere to sit)");
                }
                else if (reported++ < 8)
                    r.Info(line);
            }
            if (missing > 10)
                r.Warn($"... {missing - 10} more ported weapons whose attack dummy polys are not on their model");
            Console.WriteLine($"validate: {missing} ported weapons name hit dummy polys their model doesn't carry");
        }
        foreach (var row in bases.Where(row => Field(row, "spAtkcategory") is > 0 and < 50 or > 999))
            r.Error($"weapon {row.ID}: spAtkcategory {Field(row, "spAtkcategory")} outside 50-999");

        // 3. Movesets: TAE, animations, imports, event groups, behaviour clips.
        var main = Binder("chr", "c0000.anibnd.dcx");
        var anims = Binder("chr", "c0000_a9x.anibnd.dcx");
        if (sections.Count > 0 && (main is null || anims is null))
            r.Error("weapons point at ported movesets but chr\\c0000.anibnd.dcx or c0000_a9x.anibnd.dcx is missing");
        foreach (var (name, binder) in binders)
            if (binder.Files.Zip(binder.Files.Skip(1)).FirstOrDefault(p => p.First.ID >= p.Second.ID) is { First: not null } bad)
                r.Error($"{name}: binder IDs out of order at {bad.First.ID} >= {bad.Second.ID} (a binder entry out of ID order hung the game at load)");

        // The ported animations spread over c0000_a9x and the base game's other player binders (PlayerAnimBinders):
        // each is held to the limit, and an animation counts as present in any of them.
        var overflow = PlayerAnimBinders.Overflow.Select(ItemText.Leaf).Select(leaf => (Leaf: leaf, Bnd: Binder("chr", leaf)))
            .Where(o => o.Bnd is not null).ToList();
        foreach (var (leaf, bnd) in (anims is null ? [] : new[] { (Leaf: "c0000_a9x.anibnd.dcx", Bnd: anims) }).Concat(overflow))
        {
            if (bnd!.Files.Count > ClipBudget.AnimFileLimit)
                r.Error($"chr\\{leaf} holds {bnd.Files.Count} files; Elden Ring closes at startup above {ClipBudget.AnimFileLimit} per binder (see ClipBudget.AnimFileLimit)");
            else
                r.Info($"{leaf}: {bnd.Files.Count} files of {ClipBudget.AnimFileLimit} the game takes");
            if (bnd != anims && bnd.Files.Zip(bnd.Files.Skip(1)).FirstOrDefault(p => p.First.ID >= p.Second.ID) is { First: not null } unordered)
                r.Error($"{leaf}: binder IDs out of order at {unordered.First.ID} >= {unordered.Second.ID}");
        }

        var portedSounds = new List<(int Section, int Animation, int Kind, int Id)>();
        var portedEffects = new List<(int Section, int Animation, int Id)>();
        if (main is not null && anims is not null)
        {
            TAE.ValidateEventBank = false;
            var taes = main.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
                .Select(f => (Leaf: ItemText.Leaf(f.Name), File: f))
                .Where(x => int.TryParse(x.Leaf[1..^4], out _))
                .GroupBy(x => int.Parse(x.Leaf[1..^4])).ToDictionary(g => g.Key, g => g.First().File);
            var animIds = anims.Files.Concat(overflow.SelectMany(o => o.Bnd!.Files)).Select(f => f.ID).ToHashSet();
            // Elden Ring's own player binders the mod doesn't replace (c0000_a2x, a3x, dlc02...) still load, and template
            // moves the ported sections keep play files from them.
            var vanillaAnimIds = new Lazy<HashSet<long>>(() => VanillaPlayerAnimIds(ctx, modDir));
            bool Present(int fileId) => animIds.Contains(fileId) || vanillaAnimIds.Value.Contains(fileId);
            // Elden Ring's own player moves have a few events that start before frame 0 (a44 and a231 36011, type 16 at
            // -1 frame); template moves keep them as they are.
            var vanillaOddTimes = new Lazy<HashSet<(long, int, float, float)>>(() => VanillaOddEventTimes(ctx));
            int vanillaOdd = 0;
            var taeCache = new Dictionary<int, TAE?>();
            TAE? Tae(int section) => taeCache.TryGetValue(section, out var t) ? t
                : taeCache[section] = taes.TryGetValue(section, out var f) ? TAE.Read(f.Bytes) : null;

            foreach (var (section, users) in sections.OrderBy(s => s.Key))
            {
                var tae = Tae(section);
                if (tae is null)
                {
                    r.Error($"section a{section}: no a{section}.tae in the mod's c0000.anibnd, used by weapon(s) {string.Join(", ", users.Take(5))}");
                    continue;
                }
                int own = 0, imports = 0, ungrouped = 0;
                foreach (var anim in tae.Animations)
                {
                    switch (anim.MiniHeader)
                    {
                        case TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true } shared:
                            imports++;
                            if (!Present(checked(1_000_000_000 + shared.ImportHKXSourceAnimID)))
                                r.Error($"a{section:D3}_{anim.ID:D6}: plays the file of {shared.ImportHKXSourceAnimID}, which no player animation binder in the mod or Elden Ring has");
                            break;
                        case TAE.Animation.AnimMiniHeader.Standard:
                            own++;
                            int id = checked(1_000_000_000 + section * 1_000_000 + (int)anim.ID);
                            if (!Present(id))
                                r.Error($"a{section:D3}_{anim.ID:D6}: TAE plays its own animation but no player animation binder in the mod or Elden Ring has a file with ID {id}");
                            break;
                        case TAE.Animation.AnimMiniHeader.ImportOtherAnim imp:
                            imports++;
                            int fromSection = imp.ImportFromAnimID / 1_000_000, fromAnim = imp.ImportFromAnimID % 1_000_000;
                            if (fromSection != section && Tae(fromSection) is { } from && !from.Animations.Any(a => a.ID == fromAnim))
                                r.Error($"a{section:D3}_{anim.ID:D6}: imports {imp.ImportFromAnimID}, which a{fromSection}.tae doesn't have");
                            else if (Tae(fromSection) is null)
                                r.Warn($"a{section:D3}_{anim.ID:D6}: imports {imp.ImportFromAnimID} from section {fromSection}, which isn't in the mod's c0000.anibnd");
                            break;
                    }
                    foreach (var e in anim.Events)
                    {
                        if (e.Group is null)
                            ungrouped++;
                        if ((e.StartTime < 0 || e.EndTime < e.StartTime) && vanillaOddTimes.Value.Contains((anim.ID, e.Type, e.StartTime, e.EndTime)))
                            vanillaOdd++;
                        else if (e.StartTime < 0 || e.EndTime < e.StartTime)
                            r.Error($"a{section:D3}_{anim.ID:D6}: event type {e.Type} has times {e.StartTime}-{e.EndTime}");
                        // A sound the weapon in use adds to: a cast, which every catalyst plays, is checked with the first bell.
                        if (SoundPort.Sound(e) is { } s && s.Id >= SoundPort.IdBase)
                            portedSounds.Add((section, (int)anim.ID, s.Kind,
                                s.Id + (WeaponSounds.IsPorted(e) ? soundOffsets.GetValueOrDefault(section, WeaponSounds.FirstOffset) : 0)));
                        else if (e.Type is >= 95 and <= 123) // SpawnFFX family (DSAnimStudio's Elden Ring TAE template)
                        {
                            var b = e.GetParameterBytes(false);
                            for (int p = 0; p + 4 <= b.Length; p += 4)
                                if (BitConverter.ToInt32(b, p) is >= FxrPort.IdBase and < 1_000_000_000 and var fx)
                                    portedEffects.Add((section, (int)anim.ID, fx));
                        }
                    }
                }
                if (ungrouped > 0)
                    r.Warn($"a{section}: {ungrouped} events outside an event group (Elden Ring skips them)");
                r.Info($"a{section}: {own} own animations, {imports} imported, weapons {string.Join(", ", users.Take(4))}{(users.Count > 4 ? " ..." : "")}");
            }
            if (vanillaOdd > 0)
                r.Info($"{vanillaOdd} events start before 0 as in Elden Ring's own moves (kept from the template)");
            CheckBehaviour(r, Binder("chr", "c0000.behbnd.dcx"), sections.Keys.ToHashSet(), sections.Keys.ToDictionary(s => s, s => Tae(s)));
        }

        // 4. Sounds: every ported sound event (plus the weapon's sound offset) must reach media in the mod's bank.
        CheckSounds(r, modDir, portedSounds, () => VanillaMainEvents(ctx));
        CheckMediaClashes(r, modDir);
        // 5. Effects: every ported effect ID an event spawns must be a .fxr in the mod's common effect binder.
        CheckEffects(r, modDir, portedEffects);
        return r;
    }

    /// <summary>
    /// One media ID must be one sound in every bank of the mod: Wwise keeps the first loaded copy of an ID, so a bank
    /// that embeds other bytes under it plays the first bank's sound instead (SoundPort.MediaName).
    /// </summary>
    internal static void CheckMediaClashes(Report r, string modDir)
    {
        var sd = Path.Combine(modDir, "sd");
        if (!Directory.Exists(sd))
            return;
        var seen = new Dictionary<uint, (string Bank, int Length, ulong Hash)>();
        var clashing = new HashSet<uint>();
        int banks = 0, media = 0, clashes = 0;
        foreach (var file in Directory.EnumerateFiles(sd, "*.bnk", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            WwiseBank bank;
            try { bank = WwiseBank.Read(File.ReadAllBytes(file)); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or EndOfStreamException) { continue; }
            banks++;
            var name = Path.GetRelativePath(modDir, file);
            foreach (var (id, bytes) in bank.AllMedia)
            {
                media++;
                ulong hash = BitConverter.ToUInt64(System.Security.Cryptography.SHA256.HashData(bytes), 0);
                if (!seen.TryGetValue(id, out var first))
                    seen[id] = (name, bytes.Length, hash);
                else if (first.Hash != hash)
                {
                    clashing.Add(id);
                    if (++clashes <= 10)
                        r.Error($"media {id}: {first.Bank} and {name} embed different sounds under it ({first.Length} and {bytes.Length} bytes); " +
                                "whichever bank loads first plays its sound for both");
                }
            }
        }
        r.Info($"sounds: {media} embedded media in {banks} banks; {clashing.Count} media IDs stand for different sounds in different banks ({clashes} banks disagree with the first)");
    }

    /// <summary>Every ported enemy's grab has its held, death and death pose for the player in a00.tae (ThrowVictims).</summary>
    internal static void CheckGrabs(Report r, PARAM? throws, BND4? anibnd)
    {
        var numbers = throws?.Rows.Where(t => t.ID >= Enemies.ThrowRows.Base && Field(t, "AtkChrId") > 0 && Field(t, "DefChrId") == 0)
            .GroupBy(t => Field(t, "defAnimId")).ToDictionary(g => g.Key, g => g.Select(t => Field(t, "AtkChrId")).Distinct().ToList()) ?? [];
        if (numbers.Count == 0)
            return;
        if (anibnd is null || MovesetPort.BinderLeaf(anibnd, "a00.tae") is not { } file)
        {
            r.Error($"grabs: {numbers.Count} grabs of ported enemies need moves of the player's and the mod has no c0000.anibnd with an a00.tae");
            return;
        }
        TAE.ValidateEventBank = false;
        var have = TAE.Read(file.Bytes).Animations.Select(a => a.ID).ToHashSet();
        var lost = numbers.Where(n => Enumerable.Range(0, 3).Any(part => !have.Contains(n.Key + part))).ToList();
        foreach (var (number, characters) in lost.Take(10))
            r.Error($"grabs: the player has no move {number} (held, dying or dead) in a00.tae; {string.Join(", ", characters.Take(5).Select(c => $"c{c}"))} would hold a standing player");
        r.Info($"grabs: the player has moves of DS3's for {numbers.Count - lost.Count} of the {numbers.Count} grabs of ported enemies");
    }

    private static void CheckBehaviour(Report r, BND4? behbnd, HashSet<int> sections, Dictionary<int, TAE?> taes)
    {
        if (sections.Count == 0)
            return;
        if (behbnd is null)
        {
            r.Error("weapons point at ported movesets but chr\\c0000.behbnd.dcx is missing (no clips: the moves can't play)");
            return;
        }
        var file = behbnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)).MaxBy(f => f.Bytes.Length)!;
        hkRootLevelContainer root;
        try { root = (hkRootLevelContainer)new HavokBinarySerializer().Read(new MemoryStream(file.Bytes)); }
        catch (Exception e) { r.Error($"c0000.behbnd: behaviour does not read back: {e.GetType().Name}: {e.Message}"); return; }
        var clips = HavokGraph.All(root).OfType<hkbClipGenerator>().ToList();
        int maxId = clips.Max(c => c.m_animationInternalId);
        r.Info($"behaviour: {clips.Count} clips, highest internal animation ID {maxId} of 32767");
        if (maxId > 32000)
            r.Warn($"behaviour: internal animation IDs reach {maxId}, close to the 32767 limit");
        // One animation name, one internal ID: the game indexes clips by it.
        foreach (var g in clips.Where(c => c.m_animationName is not null).GroupBy(c => c.m_animationName!)
                     .Where(g => g.Select(c => c.m_animationInternalId).Distinct().Count() > 1).Take(10))
            r.Error($"behaviour: {g.Key} has {g.Select(c => c.m_animationInternalId).Distinct().Count()} different internal IDs");
        foreach (var g in clips.Where(c => c.m_animationName is not null).GroupBy(c => c.m_animationInternalId)
                     .Where(g => g.Select(c => c.m_animationName).Distinct().Count() > 1).Take(10))
            r.Error($"behaviour: internal ID {g.Key} is shared by {string.Join(", ", g.Select(c => c.m_animationName).Distinct().Take(3))}");
        var bySection = clips.Select(c => AnimName().Match(c.m_animationName ?? "")).Where(m => m.Success)
            .GroupBy(m => int.Parse(m.Groups[1].Value)).ToDictionary(g => g.Key, g => g.Select(m => int.Parse(m.Groups[2].Value)).ToHashSet());
        foreach (var section in sections.OrderBy(s => s))
        {
            if (!bySection.TryGetValue(section, out var have))
            {
                r.Error($"a{section}: no behaviour clips at all (the weapon would T-pose or keep its template's moves)");
                continue;
            }
            // Core attacks: R1 chain, R2 and 2H R1. A move in the TAE without a clip can't be reached.
            foreach (var core in new[] { 30000, 30010, 30500, 32000 })
                if (taes[section]?.Animations.Any(a => a.ID == core) == true && !have.Contains(core))
                    r.Error($"a{section:D3}_{core:D6}: in the TAE but no behaviour clip plays it");
        }
    }

    private static readonly string[] AttackValues = ["atkPhys", "atkMag", "atkFire", "atkThun", "atkDark", "atkStam", "atkSuperArmor"];

    /// <summary>Whether an attack row deals anything: a flat value (enemies, bullets) or a motion value (player swings
    /// scale the weapon's damage by the *Correction fields).</summary>
    private static bool Damages(PARAM.Row atk) =>
        AttackValues.Any(n => atk[n] is { } flat && Convert.ToSingle(flat.Value) > 0 || atk[n + "Correction"] is { } motion && Convert.ToSingle(motion.Value) > 0);

    private static void CheckSounds(Report r, string modDir, List<(int Section, int Animation, int Kind, int Id)> sounds,
        Func<WwiseBank?>? vanillaMain = null)
    {
        if (sounds.Count == 0)
            return;
        if (Directory.Exists(Path.Combine(modDir, SoundPort.DllSoundFolder)) && !File.Exists(Path.Combine(modDir, "sd", "enus", "cs_main.bnk")))
        {
            // Sounds method D: the DLL plays WAV files instead of the bank.
            var missing = sounds.Select(s => (s.Kind, s.Id)).Distinct()
                .Where(s => !File.Exists(Path.Combine(modDir, SoundPort.DllSoundFolder, $"{SoundPort.Letter(s.Kind)}{s.Id:D9}.wav"))).ToList();
            foreach (var (kind, id) in missing.Take(10))
                r.Error($"{SoundPort.Letter(kind)}{id:D9}: a TAE event plays it but {SoundPort.DllSoundFolder} has no WAV for it");
            return;
        }
        // Method E puts them in a bank of their own (sd\cs_c9990.bnk) and leaves cs_main alone.
        var bankName = File.Exists(Path.Combine(modDir, "sd", "enus", "cs_main.bnk")) ? Path.Combine("sd", "enus", "cs_main.bnk")
            : Path.Combine("sd", SoundPort.OwnBankName + ".bnk");
        var bankPath = Path.Combine(modDir, bankName);
        if (!File.Exists(bankPath))
        {
            r.Error($"{sounds.Count} events play ported sounds but neither sd\\enus\\cs_main.bnk nor sd\\{SoundPort.OwnBankName}.bnk is in the mod");
            return;
        }
        WwiseBank bank;
        try { bank = WwiseBank.Read(File.ReadAllBytes(bankPath)); }
        catch (Exception e) { r.Error($"{bankName} does not read back: {e.GetType().Name}: {e.Message}"); return; }
        // The game's own event index: every posted event should be listed under the bank that holds it.
        SoundIndex? soundIndex = null;
        var indexPath = Path.Combine(modDir, "sound", "soundbanksinfo.mobnkinfo");
        if (File.Exists(indexPath))
        {
            try { soundIndex = SoundIndex.Read(File.ReadAllBytes(indexPath)); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException)
            {
                r.Error($"sound\\soundbanksinfo.mobnkinfo does not read back: {e.Message}");
            }
        }
        else
            r.Info("sounds: the game's sound index isn't edited (the build couldn't read it)");
        int listed = 0;
        foreach (var dup in bank.Objects.GroupBy(o => o.Id).Where(g => g.Count() > 1).Take(5))
            r.Error($"{bankName}: HIRC ID {dup.Key} is used by {dup.Count()} objects (Wwise rejects the bank)");
        var index = new Dictionary<uint, int>();
        for (int i = 0; i < bank.Objects.Count; i++)
            index.TryAdd(bank.Objects[i].Id, i);
        int ok = 0;
        var elsewhere = new SortedSet<string>(StringComparer.Ordinal);
        var vanilla = new Lazy<WwiseBank?>(() => vanillaMain?.Invoke());
        foreach (var s in sounds.Distinct())
        {
            var letter = SoundPort.Letter(s.Kind);
            if (letter is null)
                continue;
            var name = $"Play_{letter}{s.Id:D9}";
            if (bank.Chain(FxSoundExplore.Fnv1(name)) is not { } chain)
            {
                // An Elden Ring event the template moves kept, which plays through Elden Ring's own containers rather
                // than one Sound (Chain follows only Event > Play > Sound, the shape the ports write). Elden Ring's own
                // player moves post Play_c999999992 (85 events in vanilla c0000.anibnd: a00 70040, a20 31700-31750...);
                // vanilla cs_main has the event, and the ported weapon sections copy it with the template's moves. Every
                // build reported those as 272 errors (2026-12-21).
                if (bank.Has(FxSoundExplore.Fnv1(name)) && vanilla.Value?.Has(FxSoundExplore.Fnv1(name)) == true)
                {
                    elsewhere.Add(name);
                    continue;
                }
                r.Error($"a{s.Section:D3}_{s.Animation:D6}: plays {name}, which the mod's {bankName} doesn't have");
                continue;
            }
            if (soundIndex is not null)
            {
                if (soundIndex.Lists(bank.BankId, FxSoundExplore.Fnv1(name)))
                    listed++;
                else
                    r.Error($"{name}: not listed under bank {bank.BankId} in sound\\soundbanksinfo.mobnkinfo (the game's own index of which sounds exist)");
            }
            var data = chain.Sound.Data;
            if (data.Length < 17) { r.Error($"{name}: Sound {chain.Sound.Id} is too short"); continue; }
            byte stream = data[8];
            uint media = BitConverter.ToUInt32(data, 9);
            var wem = Path.Combine(modDir, "sd", "wem", media.ToString()[..2], media + ".wem");
            if (stream == 0 && bank.Media(media) is null)
                r.Error($"{name}: Sound {chain.Sound.Id} embeds media {media}, which the bank doesn't hold");
            else if (stream != 0 && !File.Exists(wem) && bank.Media(media) is null)
                r.Error($"{name}: Sound {chain.Sound.Id} streams media {media}, but sd\\wem\\{media.ToString()[..2]}\\{media}.wem is missing");
            else if (HierarchyProblem(bank, index, chain.Sound) is { } problem)
                r.Error($"{name}: {problem} (Wwise drops a bank whose children don't come before their parents or aren't listed by them)");
            else
                ok++;
        }
        r.Info($"sounds: {ok} ported sound events reach their audio in {bankName}" + (soundIndex is null ? "" : $"; {listed} listed in the game's sound index"));
        if (elsewhere.Count > 0)
            r.Info($"sounds: Elden Ring sound events the moves kept from their templates play through Elden Ring's own containers in {bankName}: {elsewhere.Count} ({string.Join(", ", elsewhere.Take(5))})");
    }

    /// <summary>
    /// (animation, event type, start, end) of the events in Elden Ring's own player TAEs (chr/c0000.anibnd.dcx) that
    /// start before 0 or end before they start. The game ships them, so a template move that keeps one is not an
    /// error. Why: validate-mod reported a186/a298/a301 36011 "event type 16 has times -0.033333335-0", which are
    /// Elden Ring's own a44/a231 36011 events (2026-12-21). Empty when the game can't be read.
    /// </summary>
    private static HashSet<(long, int, float, float)> VanillaOddEventTimes(PorterContext ctx)
    {
        var odd = new HashSet<(long, int, float, float)>();
        try
        {
            var bytes = ctx.OpenArchives(PorterGame.EldenRing).Read("/chr/c0000.anibnd.dcx");
            foreach (var file in BND4.Read(DCX.Is(bytes) ? DCX.Decompress(bytes) : bytes).Files
                         .Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
            {
                TAE tae;
                try { tae = TAE.Read(file.Bytes); }
                catch (Exception e) when (e is not OutOfMemoryException) { continue; }
                foreach (var anim in tae.Animations)
                    foreach (var e in anim.Events.Where(e => e.StartTime < 0 || e.EndTime < e.StartTime))
                        odd.Add((anim.ID, e.Type, e.StartTime, e.EndTime));
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        return odd;
    }
    /// <summary>
    /// The file IDs of Elden Ring's own player animation binders (chr/c0000_*.anibnd.dcx) that the mod doesn't ship a
    /// copy of: the game loads those as they are. Why: validate-mod reported 23 template moves as missing their files
    /// (a935_037030 in c0000_dlc02, a025_030501 in c0000_a2x, a031_032210 in c0000_a3x...) because it looked only in the
    /// mod's binders (2026-12-21). Empty when the game can't be read.
    /// </summary>
    private static HashSet<long> VanillaPlayerAnimIds(PorterContext ctx, string modDir)
    {
        var ids = new HashSet<long>();
        try
        {
            var er = ctx.OpenArchives(PorterGame.EldenRing);
            foreach (var path in er.Entries.Select(e => e.Path).OfType<string>()
                         .Where(p => p.StartsWith("/chr/c0000_", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase)))
            {
                if (File.Exists(Path.Combine(modDir, "chr", ItemText.Leaf(path))))
                    continue;
                var bytes = er.Read(path);
                foreach (var file in BND4.Read(DCX.Is(bytes) ? DCX.Decompress(bytes) : bytes).Files)
                    ids.Add(file.ID);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        return ids;
    }
    /// <summary>Elden Ring's own main bank (sd/enus/cs_main.bnk in its archives), or null when the game can't be read.</summary>
    private static WwiseBank? VanillaMainEvents(PorterContext ctx)
    {
        try
        {
            var er = ctx.OpenArchives(PorterGame.EldenRing);
            return er.Contains(SoundPort.Bank) ? WwiseBank.Read(er.Read(SoundPort.Bank)) : null;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }

    // Up a ported Sound's parents to the first actor-mixer: each parent must come after its child in the bank and
    // list it among its children (the community's rule for adding sounds; see WwiseBank.AddSound).
    private static string? HierarchyProblem(WwiseBank bank, Dictionary<uint, int> index, WwiseBank.HircObject sound)
    {
        var obj = sound;
        for (int depth = 0; depth < 8; depth++)
        {
            if (WwiseNode.Read(obj) is not { } node)
                return null; // not readable exactly: nothing to say
            uint parentId = node.Parent(obj.Data);
            if (parentId == 0 || bank.Get(parentId) is not { } parent || WwiseNode.Read(parent) is not { } parentNode)
                return null;
            if (index[parentId] < index[obj.Id])
                return $"node {obj.Id} comes after its parent {parentId}";
            if (parentNode.ChildrenAt >= 0 && !parentNode.Children.Contains(obj.Id))
                return $"node {obj.Id}'s parent {parentId} doesn't list it";
            if (parent.Type == WwiseBank.ActorMixerType)
                return null;
            obj = parent;
        }
        return null;
    }

    private static void CheckEffects(Report r, string modDir, List<(int Section, int Animation, int Id)> effects)
    {
        if (effects.Count == 0)
            return;
        var sfx = Path.Combine(modDir, "sfx");
        var have = new HashSet<int>();
        if (Directory.Exists(sfx))
            foreach (var file in Directory.EnumerateFiles(sfx, "*commoneffects*.ffxbnd.dcx"))
            {
                try
                {
                    foreach (var f in BND4.Read(DCX.Decompress(File.ReadAllBytes(file))).Files)
                        if (ItemText.Leaf(f.Name) is var leaf && leaf.EndsWith(".fxr", StringComparison.OrdinalIgnoreCase)
                            && int.TryParse(leaf[1..^4], out var id))
                            have.Add(id);
                }
                catch (Exception e) { r.Error($"{Path.GetFileName(file)} does not open: {e.GetType().Name}: {e.Message}"); }
            }
        int ok = 0;
        foreach (var e in effects.Distinct())
        {
            if (have.Contains(e.Id))
                ok++;
            else
                r.Error($"a{e.Section:D3}_{e.Animation:D6}: spawns effect {e.Id}, which isn't in the mod's common effect binder");
        }
        r.Info($"effects: {ok} ported effect references found");
    }

    private static void Points(Report r, ParamStore mod, PARAM.Row row, string field, string param)
    {
        int id = Field(row, field);
        if (id <= 0 || mod.Get(param) is not { } target)
            return;
        if (target[id] is null)
            r.Error($"weapon {row.ID}: {field} {id} has no {param} row");
    }

    private static int Field(PARAM.Row row, string field) =>
        row[field] is { } cell ? Convert.ToInt32(cell.Value) : -1;
}
