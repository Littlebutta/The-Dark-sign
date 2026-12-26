using System.Text.Json;
using SoulsFormats;

namespace DarkSign.Porter;

public static class Commands
{
    /// <summary>Opens every archive of both games and writes a file index per game.</summary>
    public static int Scan(PorterContext ctx)
    {
        foreach (var game in PorterGame.All)
        {
            using var archives = ctx.OpenArchives(game);
            var indexPath = ctx.WorkPath("index", $"{game.ShortName}.tsv");
            using (var w = new StreamWriter(indexPath))
            {
                w.WriteLine("archive\thash\tsize\tpath");
                foreach (var e in archives.Entries.OrderBy(e => e.Path ?? "~").ThenBy(e => e.Hash))
                    w.WriteLine($"{e.Archive}\t{e.Hash:x}\t{e.Header.PaddedFileSize}\t{e.Path}");
            }

            Console.WriteLine($"{game.ShortName}: {archives.Entries.Count} files");
            foreach (var group in archives.Entries.GroupBy(e => e.Archive).OrderBy(g => g.Key))
                Console.WriteLine($"  {group.Key,-14} {group.Count(),7} files, {group.Count(e => e.Path is not null),7} named");
            Console.WriteLine($"  index: {indexPath}");
        }
        return 0;
    }

    /// <summary>Copies files out of a game's archives into Work\extract\&lt;game&gt;, decompressed.</summary>
    public static int Extract(PorterContext ctx, PorterGame game, IReadOnlyList<string> patterns)
    {
        using var archives = ctx.OpenArchives(game);
        var matches = archives.Entries
            .Where(e => e.Path is not null && patterns.Any(p => Matches(e.Path, p)))
            .OrderBy(e => e.Path)
            .ToList();
        foreach (var entry in matches)
        {
            var raw = archives.ReadRaw(entry);
            var bytes = DCX.Is(raw) ? DCX.Decompress(raw) : raw;
            var relative = entry.Path!.TrimStart('/');
            if (relative.EndsWith(".dcx", StringComparison.OrdinalIgnoreCase))
                relative = relative[..^4];
            var outPath = ctx.WorkPath(["extract", game.ShortName, .. relative.Split('/')]);
            File.WriteAllBytes(outPath, bytes);
            Console.WriteLine(outPath);
        }
        foreach (var p in patterns.Where(p => !matches.Any(e => Matches(e.Path!, p))))
            Console.Error.WriteLine($"not found in the {game.ShortName} archives: {p}");
        Console.WriteLine($"{matches.Count} files extracted.");
        return matches.Count > 0 ? 0 : 1;
    }

    /// <summary>
    /// `unpack-mod &lt;patterns...&gt;`: writes the built mod's files (paths under Mods\ER, "*" allowed in the file name,
    /// e.g. cutscene/s19_70_*.cutscenebnd.dcx) without their DCX compression to Work\extract\MOD, so they can be read
    /// where Oodle isn't available (a cloud thread). Read-only for the mod.
    /// </summary>
    public static int UnpackMod(PorterContext ctx, IReadOnlyList<string> patterns)
    {
        int count = 0;
        // Opening Elden Ring's archives puts the game's oo2core on the search path (KRAK files need it).
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        foreach (var pattern in patterns)
        {
            var relative = pattern.Replace('\\', '/').TrimStart('/');
            var dir = ctx.ModPath(relative.Contains('/') ? relative[..relative.LastIndexOf('/')].Split('/') : []);
            var leaf = relative[(relative.LastIndexOf('/') + 1)..];
            if (!Directory.Exists(dir))
            {
                Console.Error.WriteLine($"no such mod folder: {dir}");
                continue;
            }
            foreach (var file in Directory.EnumerateFiles(dir, leaf).Order(StringComparer.OrdinalIgnoreCase))
            {
                var raw = File.ReadAllBytes(file);
                var bytes = DCX.Is(raw) ? DCX.Decompress(raw) : raw;
                var rel = Path.GetRelativePath(ctx.ModPath(), file).Replace('\\', '/');
                if (rel.EndsWith(".dcx", StringComparison.OrdinalIgnoreCase))
                    rel = rel[..^4];
                var outPath = ctx.WorkPath(["extract", "MOD", .. rel.Split('/')]);
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                File.WriteAllBytes(outPath, bytes);
                Console.WriteLine(outPath);
                count++;
            }
        }
        Console.WriteLine($"{count} mod files unpacked.");
        return count > 0 ? 0 : 1;
    }

    /// <summary>
    /// `cutscene-warp-points`: gives the cutscene warps of an already built mod Elden Ring style warp regions
    /// (<see cref="Maps.CutsceneWarpPoints"/>), for testing without a rebuild. Port runs do this as a step.
    /// </summary>
    /// <summary>
    /// `map-states`: DS3's map states (Maps.MapStates) as the port reads them: each map's ceremonies and layer bits,
    /// and per ported slot the parts that switch, by kind, with the new entity IDs given out. Reads only; writes
    /// Work\reports\map-states.txt.
    /// </summary>
    public static int MapStatesReport(PorterContext ctx)
    {
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var lines = new List<string> { Maps.MapStates.Load(ctx, ds3) };
        foreach (var info in Maps.MapStates.All())
            lines.Add($"{info.Ds3}: CeremonyParam {string.Join(" ", info.Layers.OrderBy(l => l.Key).Select(l => $"c{l.Key}=bit{l.Value}"))}; scripts use {string.Join(" ", info.Reachable)}");
        foreach (var slot in Maps.MapSlots.All.Where(s => !s.Probe))
        {
            var path = Maps.MapPorter.MsbPath(slot.Ds3);
            if (Maps.MapStates.For(slot.Ds3) is not { Switches: true } info || !ds3.Contains(path))
                continue;
            var msb = MSB3.Read(ds3.Read(path));
            var plan = Maps.MapStates.Plan(msb, slot.Ds3, slot.Er);
            lines.Add($"{slot.Ds3} -> {slot.Er}: {plan.Count} parts switch ({string.Join(", ", plan.GroupBy(t => t.Kind).Select(g => $"{g.Key} {g.Count()}"))}); "
                      + $"layers kept {Maps.MapStates.Layers(msb, slot.Ds3):X}; new entity IDs {plan.Count(t => t.Entity % 10_000 >= Maps.MapStates.FirstNewLocal)}");
            foreach (var c in info.Reachable)
                lines.Add($"  ceremony {c} (bit {info.LayerOf(c)}): hides {plan.Count(t => (t.Layer & 1u << info.LayerOf(c)) == 0)}: "
                          + string.Join(" ", plan.Where(t => (t.Layer & 1u << info.LayerOf(c)) == 0).Take(40).Select(t => $"{t.Ds3Name}={t.Entity}")));
        }
        var report = ctx.WorkPath("reports", "map-states.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllLines(report, lines);
        foreach (var l in lines)
            Console.WriteLine(l);
        return 0;
    }

    public static int CutsceneWarpPoints(PorterContext ctx)
    {
        // Opening Elden Ring's archives puts the game's oo2core on the search path (KRAK files need it).
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        var events = ctx.ModPath("event");
        var maps = Directory.Exists(events)
            ? Directory.EnumerateFiles(events, "m*.emevd.dcx").Select(f => Maps.MapId.Parse(Path.GetFileName(f)[..12])).ToList()
            : [];
        Console.WriteLine(Maps.CutsceneWarpPoints.Apply(ctx, maps));
        return 0;
    }

    /// <summary>
    /// Lists what DS3 has to port (weapons, armor, rings, spells, enemies) and what Elden Ring already uses,
    /// and writes it to Work\reports\inventory.json.
    /// </summary>
    public static int Inventory(PorterContext ctx)
    {
        var report = new Dictionary<string, object>();
        foreach (var game in PorterGame.All)
        {
            var store = ctx.LoadParams(game);
            var section = new Dictionary<string, object>();
            foreach (var (label, param, filter) in InventoryParams(game))
            {
                var p = store.Get(param);
                if (p is null)
                    continue;
                var rows = p.Rows.Where(filter).ToList();
                section[label] = new
                {
                    param,
                    count = rows.Count,
                    rows = rows.Select(r => new { id = r.ID, name = r.Name ?? "" }),
                };
                Console.WriteLine($"{game.ShortName} {label,-10} {rows.Count,5}  ({param})");
            }
            report[game.ShortName] = section;
        }

        var path = ctx.WorkPath("reports", "inventory.json");
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"report: {path}");
        return 0;
    }

    // Base items only: in both games a weapon's upgrade levels and infusions are extra rows above the base ID.
    private static IEnumerable<(string Label, string Param, Func<PARAM.Row, bool> Filter)> InventoryParams(PorterGame game)
    {
        yield return ("weapons", "EquipParamWeapon", r => r.ID > 0 && r.ID % 10000 == 0);
        yield return ("armor", "EquipParamProtector", r => r.ID > 0);
        yield return ("rings", "EquipParamAccessory", r => r.ID > 0);
        yield return ("spells", "Magic", r => r.ID > 0);
        yield return ("npcs", "NpcParam", r => r.ID > 0);
    }

    /// <summary>Decides which DS3 weapons to port and how; writes Work\reports\weapons-plan.json.</summary>
    public static List<WeaponPlan> WeaponsPlan(PorterContext ctx)
    {
        using var ds3Archives = ctx.OpenArchives(PorterGame.DarkSouls3);
        using var erArchives = ctx.OpenArchives(PorterGame.EldenRing);
        return WeaponsPlan(ctx, ctx.LoadParams(PorterGame.DarkSouls3), ctx.LoadParams(PorterGame.EldenRing), ds3Archives, erArchives);
    }

    /// <summary>The plan from params and archives already open: port-weapons decrypts and indexes them once, not twice.</summary>
    public static List<WeaponPlan> WeaponsPlan(PorterContext ctx, ParamStore ds3Store, ParamStore erStore, GameArchives ds3Archives, GameArchives erArchives)
    {
        var ds3Params = ds3Store.Get("EquipParamWeapon")!;
        var erParams = erStore.Get("EquipParamWeapon")!;
        var ds3Names = ItemText.LoadNamesOrRowNames(ds3Archives, ds3Params);
        var erNames = ItemText.LoadNamesOrRowNames(erArchives, erParams);

        PARAM? ds3People = null;
        try { ds3People = ds3Store.Get("CharaInitParam"); } catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"plan: DS3's CharaInitParam not read ({e.Message}); no look-only weapons for DS3's people"); }
        var plans = WeaponPort.Plan(ds3Params, erParams, ds3Names, erNames, WeaponPort.HeldByPeople(ds3People));
        var path = ctx.WorkPath("reports", "weapons-plan.json");
        File.WriteAllText(path, JsonSerializer.Serialize(plans, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var g in plans.GroupBy(p => p.Status.Split(':')[0] == "port" ? "port" : p.Status))
            Console.WriteLine($"{g.Count(),4}  {g.Key}");
        foreach (var g in plans.Where(p => p.Status == "port").GroupBy(p => p.TemplateName))
            Console.WriteLine($"      as {g.Key}: {string.Join(", ", g.Select(p => p.Name))}");
        Console.WriteLine($"plan: {path}");
        return plans;
    }

    /// <summary>
    /// Builds the weapon part of the Elden Ring mod: new EquipParamWeapon rows in Mods\ER\regulation.bin.
    /// Every run starts again from the game's own regulation, so it can be re-run safely.
    /// </summary>
    public static int PortWeapons(PorterContext ctx)
    {
        using var total = Timing.Stage("port-weapons total");
        // The regulations (decrypted and parsed) and the archive indexes (RSA-decrypted headers) are loaded once,
        // side by side, and shared by the plan and every stage below; earlier builds loaded each of them twice.
        var openTime = Timing.Stage("game files");
        ParamStore ds3Store = null!, erStore = null!;
        GameArchives erArchives = null!, ds3Archives = null!;
        Parallel.Invoke(
            () => ds3Store = ctx.LoadParams(PorterGame.DarkSouls3),
            () => erStore = ctx.LoadParams(PorterGame.EldenRing),
            () => erArchives = ctx.OpenArchives(PorterGame.EldenRing),
            () => ds3Archives = ctx.OpenArchives(PorterGame.DarkSouls3));
        using var _erArchives = erArchives;
        using var _ds3Archives = ds3Archives;
        openTime.Dispose();
        var plans = WeaponsPlan(ctx, ds3Store, erStore, ds3Archives, erArchives);
        var paramsTime = Timing.Stage("params");
        var ds3 = ds3Store.Get("EquipParamWeapon")!;
        var erWeapons = erStore.Get("EquipParamWeapon")!;
        var added = WeaponPort.Apply(plans, ds3, erWeapons, new ScalingStats(ds3Store.Get("AttackElementCorrectParam"), erStore.Get("AttackElementCorrectParam")),
            new WeaponCurves(ds3Store.Get("CalcCorrectGraph"), erStore.Get("CalcCorrectGraph")));
        paramsTime.Dispose();
        Console.WriteLine($"added {added} weapon rows ({plans.Count(p => p.Status == "port")} weapons with their affinities)");

        // What the weapons and the other item ports (ItemPorts.Steps) add besides params, written once further down.
        var items = new ItemPortRun { Ctx = ctx, Er = erStore, Ds3 = ds3Store, ErArchives = erArchives, Ds3Archives = ds3Archives };
        Dictionary<int, string> newNames;
        using (Timing.Stage("text and shop"))
        {
            // Neither may sink the whole build: without them the weapons are still in the regulation and the F1 menu.
            try
            {
                newNames = WeaponText.Write(items, plans, erWeapons);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"text: failed, ported weapons have no in-game names ({e.GetType().Name}: {e.Message})");
                newNames = plans.Where(p => p.Status == "port").ToDictionary(p => p.NewId!.Value, p => p.Name);
            }
        }
        var iconEntries = plans.Where(p => p.Status == "port")
            .Select(p => new IconPort.Entry(Convert.ToInt32(ds3[p.Ds3Id]!["iconId"].Value), WeaponPort.NewIconId(p))).ToList();
        var holds = WeaponHold.Plan(erArchives, ds3Archives, erStore, ds3Store, plans);
        using (Timing.Stage("models"))
            PortWeaponModels(ctx, erArchives, ds3Archives, plans, ds3, erWeapons, holds);
        try
        {
            using var _ = Timing.Stage("model positions");
            AbsorpPort.Apply(erArchives, ds3Archives, erStore, ds3Store, plans, holds);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"absorp: failed, weapons keep their template's model positions ({e.GetType().Name}: {e.Message})");
        }
        // DS3's weapon effects (status on hit, equipped effects): the moveset port below uses the same instance for
        // the effects DS3's weapon arts cast.
        SpEffectPort? spEffects = null;
        // The effects the ported maps' scripts check: a weapon effect that is only such a marker names their row.
        var markers = new SortedSet<int>();
        try { markers.UnionWith(Maps.MapEvents.ScriptSpEffects(ctx, ds3Archives, Maps.MapSlots.All.Where(s => !s.Probe).ToList())); }
        catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"weapon effects: the scripts' effects not read ({e.GetType().Name}: {e.Message})"); }
        try { markers.UnionWith(SpEffectPort.AskedByAi = Enemies.AiPort.AskedEffects(ds3Archives)); }
        catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"FAIL weapon effects: DS3's AI scripts not read, so DS3's people don't follow up out of a weapon art's stance ({e.GetType().Name}: {e.Message})"); }
        SpEffectPort.ScriptMarkers = markers;
        try
        {
            using var _ = Timing.Stage("weapon effects");
            spEffects = new SpEffectPort(erStore, ds3Store);
            spEffects.ApplyWeapons(plans, ds3, erWeapons);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"weapon effects: failed, ported weapons have no DS3 status or equipped effects ({e.GetType().Name}: {e.Message})");
            spEffects = null;
        }
        try { Console.WriteLine(PoisePort.AddRows(erStore, ds3Store, spEffects is { } hits ? id => hits.Port(id) : null)); }
        catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"FAIL poise: DS3's rows not added, so its moves are interrupted by any hit ({e.GetType().Name}: {e.Message})"); }
        // The other DS3 items (goods, rings, armour, spells): after the weapon effects, whose port they share.
        items.SpEffects = spEffects;
        ItemPorts.Run(items);
        // DS3's titanite paths on the ported weapons, once the goods port has made the titanite rows.
        try
        {
            using var _ = Timing.Stage("weapon upgrades");
            var goods = new Dictionary<int, int>();
            foreach (var g in items.PortedItems.Where(g => g.Kind == Enemies.DropPort.Kind.Goods))
                goods.TryAdd(g.Ds3, g.Er);
            Console.WriteLine(WeaponUpgrades.Apply(plans, ds3, erWeapons, ds3Store, erStore, goods));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"weapon upgrades: failed, ported weapons keep their template's smithing stones ({e.GetType().Name}: {e.Message})");
        }
        // The shop after the item ports: Kalé's new lineup carries the ported weapons and spells.
        try
        {
            ShopPort.Write(ctx, erArchives, erStore.Get("ShopLineupParam")!, ds3, plans, SpellPort.ShopEntries(ds3Store));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"shop: failed, ported weapons and spells are not sold ({e.GetType().Name}: {e.Message})");
        }
        try
        {
            using var _ = Timing.Stage("item text");
            WeaponText.WriteMod(items);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"text: failed, ported items have no in-game names ({e.GetType().Name}: {e.Message})");
        }
        // The icons only read the archives and write the menu files, which nothing else touches, so they are built on
        // other cores while the movesets are ported here. One write for every kind: IconPort.Write starts from Elden
        // Ring's own menus each time.
        iconEntries.AddRange(items.Icons);
        var icons = Task.Run(() =>
        {
            using var _ = Timing.Stage("icons (side by side)");
            IconPort.Write(ctx, erArchives, ds3Archives, iconEntries);
        });
        try
        {
            using var _ = Timing.Stage("movesets, effects and sounds");
            MovesetPort.Apply(ctx, erArchives, ds3Archives, erStore, ds3Store, plans, spEffects, items);
        }
        catch (Exception e)
        {
            // Weapons keep their template movesets; the rest of the content still builds.
            Console.WriteLine($"moveset: failed, weapons keep Elden Ring movesets ({e.GetType().Name}: {e.Message})");
            Console.WriteLine(e.StackTrace);
            FxrPort.FinishWrites();
            foreach (var file in MovesetPort.OutputFiles(ctx).Where(File.Exists))
                File.Delete(file);
        }
        // The animations the weapons carry themselves (a whip's lash, a bow's bend), under the ported moves' numbers.
        using (Timing.Stage("weapon animations"))
            WeaponAnimPort.AddMoves(ctx, ds3Archives, plans, ds3, erWeapons, erStore.Get("SwordArtsParam"));
        // The spells' rows come with their cast animations in the moveset port; when that didn't run they are added
        // here with Elden Ring's casts and without converted effects, so the items the text, icons and lots name exist.
        if (!SpellPort.Applied && SpellPort.Planned.Count > 0)
        {
            try
            {
                var attackPort = new AttackParamPort(erStore, ds3Store) { Effects = spEffects };
                var bullets = attackPort.Bullets = new BulletPort(erStore, ds3Store, spEffects, attackPort.PortBulletAttack);
                SpellPort.Apply(erStore, ds3Store, SpellPort.Planned, _ => null, attackPort.PortBehaviorTarget, bullets.Port,
                    id => spEffects?.Port(id) ?? -1, new Dictionary<int, int>()).Write(ctx);
                Console.WriteLine(SystemRows.Apply(erStore, spEffects, bullets));
                SpellPort.Applied = true;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"spells: rows not added ({e.GetType().Name}: {e.Message})");
            }
        }
        // A build whose effect port never ran (the moveset port failed first) leaves the ported visual rows without
        // effects rather than waiting for IDs that never come.
        if (spEffects is { VisualsBound: false })
            spEffects.BindVisuals(new FxrPort.Result());
        using (Timing.Stage("waiting for effects"))
            FxrPort.FinishWrites();

        using (Timing.Stage("waiting for icons"))
        {
            try
            {
                icons.GetAwaiter().GetResult();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Without icons the weapons still work. Nothing of this build reached the mod (the icon files are
                // moved in only once all are written), but an older build's icons may name other weapons, so every
                // icon menu file is removed and the game loads its own menus.
                Console.WriteLine($"icons: failed, ported weapons have no icons ({e.GetType().Name}: {e.Message})");
                foreach (var left in IconPort.RemoveFromMod(ctx))
                    Console.WriteLine($"icons: could not remove {left} (open in another program?); delete it by hand or rebuild with the game closed");
            }
        }

        spEffects?.WriteReport(ctx);
        try
        {
            MovesetPort.WriteArtNames(ctx, erArchives, MovesetPort.ArtNames);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"arts: names not written, ported arts show their template's name ({e.GetType().Name}: {e.Message})");
        }
        var path = ctx.ModPath("regulation.bin");
        using (Timing.Stage("regulation and item list"))
        {
            erStore.Save(path);
            var listNames = items.Names.ToDictionary(n => ItemList.ListKind(n.Key), n => n.Value);
            // The ported weapons, and the ammunition the item steps added (AmmoPort).
            var weaponNames = new Dictionary<int, string>(newNames);
            if (items.Names.TryGetValue(DarkSign.Porter.Enemies.DropPort.Kind.Weapon, out var ammoNames))
                foreach (var (id, name) in ammoNames)
                    weaponNames.TryAdd(id, name);
            listNames[ItemList.ListKind(DarkSign.Porter.Enemies.DropPort.Kind.Weapon)] = weaponNames;
            ItemList.Write(ctx, erStore, erArchives, listNames);
        }
        File.WriteAllText(ctx.ModPath("README.txt"), ModReadme);
        Console.WriteLine($"mod: {Path.GetDirectoryName(path)}");
        // Offline checks of what was just built; problems are reported, the build still counts.
        try
        {
            using var _ = Timing.Stage("validate");
            ModValidate.Run(ctx);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"validate: could not run ({e.GetType().Name}: {e.Message})");
        }
        return 0;
    }

    private const string ModReadme = """
        The Dark Sign: Elden Ring content mod (generated, do not hand-edit)

        Built by `DarkSignPorter port-weapons` from the Dark Souls III and Elden Ring game files on this PC.
        Re-running it rebuilds everything here from scratch; nothing in the game folders is changed.
        me3 loads this folder over the game (TheDarkSign\Tools\me3, darksign-er.me3).

          regulation.bin                     Elden Ring params plus the ported DS3 weapons (IDs 80000000+)
                                             and a new shop lineup (130000+) for Merchant Kalé
          msg\engus\item_dlc02.msgbnd.dcx    names and descriptions of the ported weapons
                                             and DS3's spells (Magic + goods 3000000 + DS3 ID/1000, also sold by Kalé)
          script\talk\*.talkesdbnd.dcx       Kalé's talk scripts, opening the new shop lineup
          parts\wp_a_9NNN(_l).partsbnd.dcx    ported weapon models (and low-detail versions)
          material\allmaterial_dlc02...       materials for the ported models
          menu\hi|low\01_common.*, 00_solo.*  the ported items' DS3 icons (sheets SB_Icon_DS3_NN) and DS3's buff icons (SB_Icon_DS3_Status, 20900+)
          sfx\sfxbnd_commoneffects...       Elden Ring's common effects plus the ported DS3 ones (IDs 900000000+)
          sd\enus\cs_main.bnk, sd\wem\     Elden Ring's main sound bank plus events for the DS3 sounds, and their audio
          darksign_items.tsv                 every item the F1 test menu can give (not a game file)
          darksign_run_rows.tsv              the camera, the bonfires' words and other rows a DS3 run has from DS3 (for the DLL)
          darksign_engine_effects.tsv        DS3's effects for the ones the game plays by itself (for the DLL, not a game file)
        """;

    /// <summary>Writes the test menu's item list from Elden Ring alone, for when no content has been ported.</summary>
    public static int ItemListOnly(PorterContext ctx)
    {
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        ItemList.Write(ctx, ctx.LoadParams(PorterGame.EldenRing), er, new Dictionary<string, Dictionary<int, string>>());
        return 0;
    }

    private static void PortWeaponModels(PorterContext ctx, GameArchives er, GameArchives ds3, List<WeaponPlan> plans,
        PARAM ds3Weapons, PARAM erWeapons, Dictionary<WeaponPlan, WeaponHold.Hold>? holdTurns = null)
    {
        // Each weapon's model is independent (its own binder in, its own file out), so they convert on every core.
        // Results are kept per weapon and merged in plan order, so the materials list is the same on every run.
        var ported = plans.Where(p => p.Status is "port" or WeaponPort.Look).ToList();
        var models = ported.Select(plan => (
            Ds3Model: Convert.ToInt32(ds3Weapons[plan.Ds3Id]!["equipModelId"].Value),
            TemplateModel: Convert.ToInt32(erWeapons[plan.TemplateId!.Value]!["equipModelId"].Value))).ToList();
        var results = new (List<Enemies.ChrMaterial> Materials, bool Converted, string? Failure)[ported.Count];
        Parallel.For(0, ported.Count, Parallelism.Options, i =>
        {
            var plan = ported[i];
            var (ds3Model, templateModel) = models[i];
            var mine = new List<Enemies.ChrMaterial>();
            bool done = false;
            try
            {
                System.Numerics.Matrix4x4? shapeTurn = null; // a shield's shape turn, decided on the main model, reused for its LOD
                foreach (var lod in new[] { false, true })
                {
                    var model = ModelPort.Convert(ds3, er, ds3Model, templateModel, plan.NewModelId!.Value, lod,
                        holdTurns is not null && holdTurns.TryGetValue(plan, out var turn) ? turn : null, shapeTurn,
                        lod ? mine.Select(m => m.NewMatbin).ToList() : null);
                    if (model is null)
                        continue;
                    shapeTurn ??= model.ShapeTurn;
                    var path = ctx.ModPath(["parts", ModelPort.PartsPath(plan.NewModelId.Value, lod)[7..]]);
                    File.WriteAllBytes(path, DcxPack.Compress(model.Binder.Write(), model.Compression));
                    mine.AddRange(model.Materials);
                    if (!lod)
                        done = true;
                }
                results[i] = (mine, done, null);
            }
            catch (Exception ex)
            {
                // SoulsFormats' writer can mask the real error with "Not all reservations filled"; report the root.
                var root = ex;
                while (root.InnerException is not null)
                    root = root.InnerException;
                results[i] = ([], false, $"{plan.Name} (wp_a_{ds3Model:D4}): {root.GetType().Name}: {root.Message}");
            }
        });
        var materials = results.SelectMany(r => r.Materials).ToList();
        int converted = results.Count(r => r.Converted);
        var failed = results.Where(r => r.Failure is not null).Select(r => r.Failure!).ToList();
        ModelPort.WriteMaterials(ctx, er, materials);
        Console.WriteLine($"models: {converted} converted, {failed.Count} failed");
        Console.WriteLine("models: " + WeaponMaterials.Summary(materials));
        foreach (var f in failed)
            Console.WriteLine($"  failed: {f}");
    }

    /// <summary>Prints chosen fields of a param as TSV (all rows, or rows whose ID is in [min, max]).</summary>
    public static int DumpParam(PorterContext ctx, PorterGame game, string paramName, IReadOnlyList<string> fields)
    {
        var param = ctx.LoadParams(game).Get(paramName)
            ?? throw new ArgumentException($"{game.ShortName} has no param {paramName}.");
        var columns = fields.Count > 0 ? fields : param.AppliedParamdef.Fields.Select(f => f.InternalName).ToList();
        Console.WriteLine("id\tname\t" + string.Join('\t', columns));
        foreach (var row in param.Rows)
            Console.WriteLine($"{row.ID}\t{row.Name}\t" + string.Join('\t', columns.Select(c => row[c]?.Value?.ToString() ?? "")));
        return 0;
    }

    private static bool Matches(string path, string pattern)
    {
        var p = pattern.Replace('\\', '/');
        if (!p.StartsWith('/'))
            p = "/" + p;
        if (p.EndsWith('*'))
            return path.StartsWith(p[..^1], StringComparison.OrdinalIgnoreCase);
        return string.Equals(path, p, StringComparison.OrdinalIgnoreCase);
    }
}
