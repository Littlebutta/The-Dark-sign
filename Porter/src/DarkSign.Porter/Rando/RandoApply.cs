using System.Text;
using System.Text.Json;
using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using DarkSign.Randomizer.Apply;
using DarkSign.Randomizer.Generate;
using DarkSign.Randomizer.Logic;
using DarkSign.Core;
using SoulsFormats;

namespace DarkSign.Porter.Rando;

/// <summary>
/// Run mode: puts a profile's randomized world into the game without a content rebuild.
///
/// rando-apply reads the plan randomize made (TheDarkSign\Randomizer\&lt;world&gt;\plan.json) and writes only the files
/// that world changes into TheDarkSign\Mods\ER-Rando\&lt;world&gt;: a regulation.bin (the content mod's, with the item
/// shuffle and the moved enemies' rows) and the map files whose enemies or bosses changed. The launcher loads that folder as a second me3 package
/// after the content mod (load_after "darksign"), so its files replace the content mod's for that profile only.
/// It reads the built content mod (and, for Elden Ring's own maps the mod doesn't change, the Elden Ring archives),
/// takes seconds to a minute, and is all a new run needs: a new seed means a new plan and a new overlay, never a
/// rebuild. Each world has its own folder, so switching profiles switches worlds.
///
/// What it applies today (docs/randomizer/randomizer-plan.md stages 3 and 5): items (one-time pickups of both games
/// swap contents, key items stay put), enemies and bosses (each placement's part takes the new character's model,
/// NpcParam and ThinkParam; a DS3 boss also brings his fight's scripts and partners, <see cref="ArenaKits"/>,
/// every boss his name, <see cref="BossNames"/>, and everyone is as strong as his new place, <see cref="AreaStrength"/>). Fog walls are planned vanilla until their warps can be applied (stage 4), so a plan
/// never relies on a change that isn't in the game.
/// </summary>
public static class RandoApply
{
    /// <summary>TheDarkSign\Mods\ER-Rando: one overlay folder per randomized world.</summary>
    public const string OverlayRoot = "ER-Rando";

    /// <summary>Written last into the overlay: which plan and which content build it was made from. The launcher
    /// remakes the overlay when either changed (a stale regulation.bin would hide a rebuilt content mod's).</summary>
    public const string StampFile = "darksign_rando.json";

    public sealed record Stamp(string? WorldId, long Seed, string ContentRegulation, List<string> Applied);

    /// <summary>The content regulation's identity: size and last write time (UTC ticks).</summary>
    public static string ContentStamp(string regulationPath)
    {
        var info = new FileInfo(regulationPath);
        return info.Exists ? $"{info.Length}:{info.LastWriteTimeUtc.Ticks}" : "missing";
    }

    public static string OverlayDir(PorterContext ctx, string world)
    {
        var name = Path.GetFileName(RandomizeCommand.ProfileDir(ctx, world));
        var dir = Path.Combine(ctx.Root, "TheDarkSign", "Mods", OverlayRoot, name);
        PathGuard.EnsureInsideRoot(dir, ctx.Root);
        return dir;
    }

    public static int Run(PorterContext ctx, IReadOnlyList<string> args)
    {
        string profile = "Default";
        for (int i = 0; i < args.Count; i++)
            if (args[i] == "--profile" && i + 1 < args.Count) profile = args[++i];
        var dir = RandomizeCommand.ProfileDir(ctx, profile);
        var planPath = Path.Combine(dir, "plan.json");
        if (!File.Exists(planPath))
            throw new FileNotFoundException($"No randomized world \"{profile}\" yet: run randomize --profile \"{profile}\" first.", planPath);
        var plan = RandoPlan.FromJson(File.ReadAllText(planPath));
        var optionsPath = Path.Combine(dir, "options.json");
        var chosen = File.Exists(optionsPath) ? RandomizerOptions.FromJson(File.ReadAllText(optionsPath)) : new RandomizerOptions();
        var regulationPath = ctx.ModPath("regulation.bin");
        if (!File.Exists(regulationPath))
            throw new FileNotFoundException("The content mod isn't built yet (Mods\\ER\\regulation.bin is missing): build it once, then every run is made without rebuilding.", regulationPath);

        var overlay = OverlayDir(ctx, profile);
        if (Directory.Exists(overlay))
            Directory.Delete(overlay, recursive: true);
        Directory.CreateDirectory(overlay);
        Console.WriteLine($"rando-apply: world \"{profile}\" (seed {plan.Seed}, world ID {plan.WorldId}) -> {overlay}");

        var applied = new List<string>();
        var spoiler = new List<string>();
        var regulation = ParamStore.Load(PorterGame.EldenRing, Path.GetDirectoryName(regulationPath)!, ctx.Data);
        if (chosen.Items)
            applied.Add(ApplyItems(ctx, regulation, chosen.CrossGameItems, new Rng(plan.Seed, 7000 + plan.Attempt), spoiler));
        else
            applied.Add("items: off for this world");
        var strength = regulation.Get("NpcParam") is { } npcs && regulation.Get("SpEffectParam") is { } effects ? new AreaStrength(npcs, effects) : null;

        GameArchives? erArchives = null;
        try
        {
            applied.Add(ApplyCharacters(ctx, plan, overlay, () => erArchives ??= ctx.OpenArchives(PorterGame.EldenRing), strength));
        }
        finally
        {
            erArchives?.Dispose();
        }
        strength?.Sort();
        regulation.Save(Path.Combine(overlay, "regulation.bin"));
        applied.Add(plan.Entrances.Count == 0
            ? "fog walls: vanilla (their warps are the next apply stage)"
            : $"fog walls: {plan.Entrances.Count / 2} links planned but not applied yet");

        foreach (var line in applied)
            Console.WriteLine("rando-apply: " + line);
        var stamp = new Stamp(plan.WorldId, plan.Seed, ContentStamp(regulationPath), applied);
        File.WriteAllText(Path.Combine(dir, "applied.txt"),
            string.Join("\n", applied.Concat(["", "== Items moved (location row <- vanilla row: item) =="]).Concat(spoiler)) + "\n",
            new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(overlay, StampFile), JsonSerializer.Serialize(stamp, new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false));
        Console.WriteLine($"rando-apply: done; what moved is listed in {Path.Combine(dir, "applied.txt")}");
        return 0;
    }

    // ---- Items ----

    /// <summary>Reads ItemLotParam_map into the shuffle's rows. DS3 rows are the ones port-maps wrote for DS3 lots
    /// (darksign_script_lots.tsv); a goods row whose goodsType is 1 ("key item") is a key and stays.</summary>
    public static List<LotRow> ReadLots(PARAM lots, PARAM? goods, ISet<long> ds3Rows)
    {
        var keyGoods = goods?.Rows.Where(r => ParamDefaults.Int(r, "goodsType") == 1).Select(r => r.ID).ToHashSet() ?? [];
        var rows = new List<LotRow>(lots.Rows.Count);
        foreach (var r in lots.Rows)
        {
            var slots = new LotSlot[LotShuffle.SlotCount];
            bool key = false;
            for (int s = 0; s < LotShuffle.SlotCount; s++)
            {
                string n = (s + 1).ToString("D2");
                slots[s] = new LotSlot(ParamDefaults.Int(r, $"lotItemId{n}"), ParamDefaults.Int(r, $"lotItemCategory{n}"),
                    ParamDefaults.Int(r, $"lotItemNum{n}"), ParamDefaults.Int(r, $"lotItemBasePoint{n}"),
                    ParamDefaults.Int(r, $"enableLuck{n}"), Flag(r, $"getItemFlagId{n}"));
                // Elden Ring item lot category 1 = goods.
                key |= slots[s].Category == 1 && keyGoods.Contains(slots[s].Item);
            }
            rows.Add(new LotRow(r.ID, ds3Rows.Contains(r.ID) ? SourceGame.DS3 : SourceGame.ER, Flag(r, "getItemFlagId"), slots, key, r.Name ?? ""));
        }
        return rows;
    }

    private static long Flag(PARAM.Row row, string field) =>
        ParamDefaults.Cell(row, field)?.Value is { } v and not byte[] ? Convert.ToInt64(v) : 0;

    /// <summary>Writes a moved row: the source's item behind the target's own flag.</summary>
    public static void WriteLot(PARAM.Row row, long rowFlag, IReadOnlyList<LotSlot> slots)
    {
        ParamDefaults.Set(row, "getItemFlagId", rowFlag);
        for (int s = 0; s < LotShuffle.SlotCount; s++)
        {
            string n = (s + 1).ToString("D2");
            var slot = slots[s];
            ParamDefaults.Set(row, $"lotItemId{n}", slot.Item);
            ParamDefaults.Set(row, $"lotItemCategory{n}", slot.Category);
            ParamDefaults.Set(row, $"lotItemNum{n}", slot.Count);
            ParamDefaults.Set(row, $"lotItemBasePoint{n}", slot.Points);
            ParamDefaults.Set(row, $"enableLuck{n}", slot.Luck);
            ParamDefaults.Set(row, $"getItemFlagId{n}", slot.Flag);
            ParamDefaults.Set(row, $"cumulateLotPoint{n}", 0);
        }
    }

    private static string ApplyItems(PorterContext ctx, ParamStore regulation, bool crossGame, Rng rng, List<string> spoiler)
    {
        var lots = regulation.Get("ItemLotParam_map") ?? throw new InvalidDataException("the content regulation has no ItemLotParam_map");
        var ds3Rows = Enemies.DropPort.ReadScriptLots(ctx).Values.ToHashSet();
        var rows = ReadLots(lots, regulation.Get("EquipParamGoods"), ds3Rows);
        var byId = rows.ToDictionary(r => r.Id);
        var moves = LotShuffle.Shuffle(rows, crossGame, rng);
        var paramRows = lots.Rows.ToDictionary(r => r.ID);
        foreach (var (target, source) in moves.OrderBy(m => m.Key))
        {
            var (flag, slots) = LotShuffle.Move(byId[target], byId[source]);
            WriteLot(paramRows[target], flag, slots);
            spoiler.Add($"{target} {byId[target].Game} {byId[target].Text} <- {source} {byId[source].Game}: {byId[source].Text} (item {slots[0].Item} x{slots[0].Count})");
        }
        var why = rows.Select(LotShuffle.Excluded).Where(w => w is not null).GroupBy(w => w!).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Count()} {g.Key}");
        int eligible = rows.Count(r => LotShuffle.Excluded(r) is null);
        return $"items: {moves.Count} of {eligible} one-time pickups moved ({rows.Count(r => r.Game == SourceGame.DS3 && LotShuffle.Excluded(r) is null)} from DS3)" +
               $"{(crossGame ? ", across both games" : ", each game within itself")}; kept in place: {string.Join(", ", why)}";
    }

    // ---- Enemies and bosses ----

    /// <summary>One part to give a new character. <paramref name="Boss"/>: the part is an arena's boss.</summary>
    public sealed record Swap(string Map, long Entity, string? Part, string Model, int NpcParam, int ThinkParam, string Label, bool Boss = false);

    /// <summary>Every enemy and boss placement of the plan that names a part in this build and a whole character.</summary>
    public static List<Swap> Swaps(RandoPlan plan, out int skipped)
    {
        var list = new List<Swap>();
        int left = 0;
        foreach (var e in plan.Enemies)
            Add(e.Map, e.Entity, PartOf(e.Spot, e.Part), e.Model, e.NpcParam, e.ThinkParam, $"{e.WasName} -> {e.Name}");
        foreach (var b in plan.Bosses)
            Add(b.Map, b.Entity, b.Part, b.Model, b.NpcParam, b.ThinkParam, $"boss {b.Arena} -> {b.BossName}", true);
        skipped = left;
        return list;

        void Add(string? map, long entity, string? part, string? model, int npc, int think, string label, bool boss = false)
        {
            // Humans (c0000) need their face, gear and talk rows; they stay as they are.
            if (map is null || model is null || npc <= 0 || model == "c0000" || (entity <= 0 && string.IsNullOrEmpty(part)))
            {
                left++;
                return;
            }
            list.Add(new Swap(map, entity, string.IsNullOrEmpty(part) ? null : part, model, npc, think, label, boss));
        }
    }

    /// <summary>The part an Elden Ring spot names in its ID ("er:m10_00_00_00 c1234_9000"), when the plan has none.</summary>
    private static string? PartOf(string spot, string? part) =>
        !string.IsNullOrEmpty(part) ? part : spot.StartsWith("er:", StringComparison.Ordinal) && spot.Split(' ') is [_, var p] ? p : null;

    /// <summary>The part a swap names.</summary>
    private static MSBE.Part.EnemyBase? Find(MSBE msb, Swap s)
    {
        var parts = msb.Parts.Enemies.Cast<MSBE.Part.EnemyBase>().Concat(msb.Parts.DummyEnemies);
        return (s.Entity > 0 ? parts.FirstOrDefault(p => p.EntityID == s.Entity) : null) ?? (s.Part is null ? null : parts.FirstOrDefault(p => p.Name == s.Part));
    }

    /// <summary>
    /// The swaps with everyone as strong as the place he goes to (<see cref="AreaStrength"/>): the level of whoever stands there now, or for
    /// one without (a person, High Lord Wolnir) the one most of the map's enemies have. A fight's partners get the level of their boss.
    /// </summary>
    public static List<Swap> Strengthen(IEnumerable<Swap> swaps, List<ArenaKits.Arena> arenas, MSBE msb, AreaStrength strength)
    {
        int? most = strength.OfMost(msb.Parts.Enemies.Select(p => p.NPCParamID));
        var made = new List<Swap>();
        foreach (var s in swaps)
        {
            var level = (Find(msb, s) is { } old ? strength.Of(old.NPCParamID) : null) ?? most;
            made.Add(s with { NpcParam = strength.Fit(s.NpcParam, level) });
            for (int i = 0; i < arenas.Count; i++)
                if (arenas[i] is { Kit: { } kit } arena && arena.Boss == s.Entity)
                    arenas[i] = arena with { Kit = kit with { People = kit.People.Select(p => p with { NpcParam = strength.Fit(p.NpcParam, level) }).ToList() } };
        }
        return made;
    }

    /// <summary>Gives the map's parts their new characters; returns how many changed and how many weren't found.</summary>
    public static (int Changed, int Missing) SwapParts(MSBE msb, IEnumerable<Swap> swaps)
    {
        int changed = 0, missing = 0;
        foreach (var s in swaps)
        {
            var part = Find(msb, s);
            // Only a living enemy changes; a dummy (a corpse or cutscene stand-in) keeps its look.
            if (part is not MSBE.Part.Enemy enemy || enemy.ModelName == "c0000")
            {
                missing++;
                continue;
            }
            // The pose the old character waited in is one of its own animations; the new one may not have it.
            if (!string.Equals(enemy.ModelName, s.Model, StringComparison.OrdinalIgnoreCase))
                enemy.BackupEventAnimID = -1;
            enemy.ModelName = s.Model;
            enemy.NPCParamID = s.NpcParam;
            if (s.ThinkParam > 0)
                enemy.ThinkParamID = s.ThinkParam;
            AddModel(msb, s.Model);
            changed++;
        }
        return (changed, missing);
    }

    /// <summary>Lists an enemy model in the layout, so the map loads it.</summary>
    internal static void AddModel(MSBE msb, string model)
    {
        if (msb.Models.Enemies.Any(m => m.Name == model))
            return;
        // The map's other enemy models show the path form; the model name is swapped in.
        var like = msb.Models.Enemies.FirstOrDefault(m => !string.IsNullOrEmpty(m.SibPath) && m.SibPath.Contains(m.Name, StringComparison.Ordinal));
        var sib = like is null ? $@"N:\GR\data\Model\chr\{model}\sib\{model}.sib" : like.SibPath.Replace(like.Name, model, StringComparison.Ordinal);
        msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = model, SibPath = sib });
    }

    /// <summary>
    /// A map's swaps with the boss fights in mind (<see cref="ArenaKits"/>): whoever takes the arena of a fight with several
    /// stages gets its first, which the arena's scripts wake; a fight with several stages begins with its own first; a boss drawn
    /// for his own arena stays as he is, and so does everyone a fight's scripts name (Pontiff's clone, the Watchers), which the
    /// enemy shuffle may have picked. Returns the swaps to make and, for each arena with scripts to change, who has it.
    /// </summary>
    public static (List<Swap> Swaps, List<ArenaKits.Arena> Arenas, int Kept) Fights(IEnumerable<Swap> swaps, MSBE msb, IReadOnlyList<ArenaKits.Entry> kits)
    {
        var made = new List<Swap>();
        var arenas = new List<ArenaKits.Arena>();
        var kept = 0;
        foreach (var s in swaps)
        {
            var entity = s.Entity > 0 ? s.Entity : msb.Parts.Enemies.FirstOrDefault(p => p.Name == s.Part)?.EntityID ?? 0;
            var home = kits.FirstOrDefault(k => k.IsHome(s.Map, entity));
            var kit = s.Boss ? kits.FirstOrDefault(k => k.Travels && k.Has(s.Model, s.NpcParam)) : null;
            if (home is not null && (!s.Boss || home == kit))
            {
                kept++;
                continue;
            }
            if (home is not null)
                entity = home.People[0].Entity;
            var who = kit?.People[0];
            made.Add(who is null ? s with { Entity = entity } : s with { Entity = entity, Model = who.Model, NpcParam = who.NpcParam, ThinkParam = who.ThinkParam });
            if ((kit ?? home) is not null && entity > 0)
                arenas.Add(new ArenaKits.Arena((uint)entity, kit, home));
        }
        return (made, arenas, kept);
    }

    /// <summary>
    /// Puts the plan's enemies and bosses into the maps it changes, in the overlay. <paramref name="erArchives"/> is asked for only when the content mod lacks a map.
    /// <paramref name="strength"/> writes the rows that make them as strong as their new places; null leaves everyone's own strength.
    /// </summary>
    internal static string ApplyCharacters(PorterContext ctx, RandoPlan plan, string overlay, Func<GameArchives> erArchives, AreaStrength? strength = null)
    {
        var swaps = Swaps(plan, out var skipped);
        int changed = 0, missing = 0, maps = 0, noMap = 0, kept = 0, nextSlot = 0, withScripts = 0, fitted = 0, named = 0, bosses = 0;
        var kitsFile = ctx.ModPath(ArenaKits.FileName);
        var kits = File.Exists(kitsFile) ? ArenaKits.Parse(File.ReadLines(kitsFile)) : [];
        var namesFile = ctx.ModPath(BossNames.FileName);
        var names = File.Exists(namesFile) ? BossNames.Parse(File.ReadLines(namesFile)) : [];
        EMEVD? commonFunc = null;
        var notes = new List<string>();
        // A file of the content mod, else Elden Ring's own; null when neither has it.
        (byte[] Bytes, DCX.CompressionInfo Compression)? Read(string archivePath)
        {
            var modFile = Path.Combine([ctx.Root, "TheDarkSign", "Mods", "ER", .. MapPorter.ModParts(archivePath)]);
            if (File.Exists(modFile))
                return (DCX.Decompress(File.ReadAllBytes(modFile), out var compression), compression);
            return erArchives().Contains(archivePath) ? erArchives().ReadWithCompression(archivePath) : null;
        }
        void Write(string archivePath, byte[] bytes, DCX.CompressionInfo compression)
        {
            var outPath = Path.Combine([overlay, .. MapPorter.ModParts(archivePath)]);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            File.WriteAllBytes(outPath, DcxPack.Compress(bytes, compression));
        }
        foreach (var group in swaps.GroupBy(s => s.Map, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var archivePath = $"/map/mapstudio/{group.Key}.msb.dcx";
            if (Read(archivePath) is not { } layout)
            {
                noMap += group.Count();
                continue;
            }
            var msb = MSBE.Read(layout.Bytes);
            var (mine, arenas, stay) = Fights(group, msb, kits);
            kept += stay;
            var own = mine;
            foreach (var arena in arenas.Where(a => a.Kit is not null))
                arena.Bars = arena.Kit!.People.Select((p, at) => (at, Bar: names.GetValueOrDefault((p.Model, p.NpcParam)))) // his own only: Pontiff's clone has none
                    .Where(b => b.Bar is not null).ToDictionary(b => b.at, b => b.Bar!);
            if (strength is not null)
            {
                mine = Strengthen(own, arenas, msb, strength);
                fitted += mine.Zip(own).Count(p => p.First.NpcParam != p.Second.NpcParam);
            }
            var (c, m) = SwapParts(msb, mine);
            changed += c;
            missing += m;
            if (c == 0)
                continue;
            // The fights: a moved boss's scripts and partners come along, an arena's old boss's go (ArenaKits). His name goes on the arena's bar (BossNames).
            bosses += own.Count(s => s.Boss && s.Entity > 0);
            var called = own.Where(s => s.Boss && s.Entity > 0).Select(s => (Entity: (uint)s.Entity, Name: NameOf(s))).Where(s => s.Name is not null).ToList();
            if (arenas.Count > 0 || called.Count > 0)
            {
                var scriptPath = $"/event/{group.Key}.emevd.dcx";
                if (Read(scriptPath) is { } file)
                {
                    foreach (var arena in arenas)
                        ArenaKits.PlacePartners(msb, arena);
                    var script = EMEVD.Read(file.Bytes);
                    if (called.Count > 0)
                        commonFunc ??= Read(MapEvents.CommonFunc) is { } shared ? EMEVD.Read(shared.Bytes) : new EMEVD();
                    // Before the scripts below add lines of their own.
                    named += called.Count(s => BossNames.Rename(script, commonFunc, s.Entity, s.Name!.Value, arenas.FirstOrDefault(a => a.Boss == s.Entity)?.Shown ?? 0) > 0);
                    if (arenas.Count > 0)
                    {
                        var problem = ArenaKits.Script(script, arenas, nextSlot);
                        nextSlot += arenas.Count;
                        if (problem.Length > 0)
                            notes.Add($"FAIL {group.Key}: {problem}");
                        withScripts += arenas.Count(a => a.Kit is not null);
                    }
                    if (group.Key.Length == 12)
                        SharedEventNumbers.Settle(script, MapId.Parse(group.Key)); // the lines above moved its shared events' numbers
                    Write(scriptPath, script.Write(), file.Compression);
                }
                else if (arenas.Count > 0)
                    notes.Add($"FAIL {group.Key}: no map script, its {arenas.Count} boss(es) go without their fight's scripts");
            }
            Write(archivePath, msb.Write(), layout.Compression);
            maps++;
        }
        return $"enemies and bosses: {changed} parts given new characters in {maps} maps" +
               (missing > 0 ? $"; {missing} parts not found or not living enemies" : "") +
               (noMap > 0 ? $"; {noMap} in maps this build doesn't have" : "") +
               (skipped > 0 ? $"; {skipped} placements without a whole character or part (left as they are)" : "") +
               (kept > 0 ? $"; {kept} parts of boss fights left as they are" : "") +
               (kits.Count > 0 ? $"; {withScripts} bosses run their own fight's scripts in another arena"
                   : $"; no {ArenaKits.FileName} in this build, so moved bosses go without their fight's scripts") +
               (strength is null ? "" : $"; {fitted} take the strength of their new place ({strength.Rows} rows written)") +
               (names.Count > 0 ? $"; {named} of {bosses} moved bosses have their own name on the bar"
                   : bosses > 0 ? $"; no {BossNames.FileName} in this build, so the bars keep the old bosses' names" : "") +
               (notes.Count > 0 ? "\n    " + string.Join("\n    ", notes) : "");

        // A fight's first stage may have no bar of its own in DS3: then the name is its next one's.
        int? NameOf(Swap s) => (BossNames.Find(names, s.Model, s.NpcParam)
            ?? kits.FirstOrDefault(k => k.Has(s.Model, s.NpcParam))?.People.Select(p => BossNames.Find(names, p.Model, p.NpcParam)).FirstOrDefault(b => b is not null))?.Name;
    }
}
