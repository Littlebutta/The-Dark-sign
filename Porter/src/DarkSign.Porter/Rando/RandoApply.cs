using System.Text;
using System.Text.Json;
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
/// shuffle) and the map files whose enemies or bosses changed. The launcher loads that folder as a second me3 package
/// after the content mod (load_after "darksign"), so its files replace the content mod's for that profile only.
/// It reads the built content mod (and, for Elden Ring's own maps the mod doesn't change, the Elden Ring archives),
/// takes seconds to a minute, and is all a new run needs: a new seed means a new plan and a new overlay, never a
/// rebuild. Each world has its own folder, so switching profiles switches worlds.
///
/// What it applies today (docs/randomizer/randomizer-plan.md stages 3 and 5): items (one-time pickups of both games
/// swap contents, key items stay put), enemies and bosses (each placement's part takes the new character's model,
/// NpcParam and ThinkParam). Fog walls are planned vanilla until their warps can be applied (stage 4), so a plan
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
        regulation.Save(Path.Combine(overlay, "regulation.bin"));

        GameArchives? erArchives = null;
        try
        {
            applied.Add(ApplyCharacters(ctx, plan, overlay, () => erArchives ??= ctx.OpenArchives(PorterGame.EldenRing)));
        }
        finally
        {
            erArchives?.Dispose();
        }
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

    /// <summary>One part to give a new character.</summary>
    public sealed record Swap(string Map, long Entity, string? Part, string Model, int NpcParam, int ThinkParam, string Label);

    /// <summary>Every enemy and boss placement of the plan that names a part in this build and a whole character.</summary>
    public static List<Swap> Swaps(RandoPlan plan, out int skipped)
    {
        var list = new List<Swap>();
        int left = 0;
        foreach (var e in plan.Enemies)
            Add(e.Map, e.Entity, PartOf(e.Spot, e.Part), e.Model, e.NpcParam, e.ThinkParam, $"{e.WasName} -> {e.Name}");
        foreach (var b in plan.Bosses)
            Add(b.Map, b.Entity, b.Part, b.Model, b.NpcParam, b.ThinkParam, $"boss {b.Arena} -> {b.BossName}");
        skipped = left;
        return list;

        void Add(string? map, long entity, string? part, string? model, int npc, int think, string label)
        {
            // Humans (c0000) need their face, gear and talk rows; they stay as they are.
            if (map is null || model is null || npc <= 0 || model == "c0000" || (entity <= 0 && string.IsNullOrEmpty(part)))
            {
                left++;
                return;
            }
            list.Add(new Swap(map, entity, string.IsNullOrEmpty(part) ? null : part, model, npc, think, label));
        }
    }

    /// <summary>The part an Elden Ring spot names in its ID ("er:m10_00_00_00 c1234_9000"), when the plan has none.</summary>
    private static string? PartOf(string spot, string? part) =>
        !string.IsNullOrEmpty(part) ? part : spot.StartsWith("er:", StringComparison.Ordinal) && spot.Split(' ') is [_, var p] ? p : null;

    /// <summary>Gives the map's parts their new characters; returns how many changed and how many weren't found.</summary>
    public static (int Changed, int Missing) SwapParts(MSBE msb, IEnumerable<Swap> swaps)
    {
        int changed = 0, missing = 0;
        var parts = msb.Parts.Enemies.Cast<MSBE.Part.EnemyBase>().Concat(msb.Parts.DummyEnemies).ToList();
        foreach (var s in swaps)
        {
            var part = (s.Entity > 0 ? parts.FirstOrDefault(p => p.EntityID == s.Entity) : null)
                       ?? (s.Part is null ? null : parts.FirstOrDefault(p => p.Name == s.Part));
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
            if (!msb.Models.Enemies.Any(m => m.Name == s.Model))
            {
                // The map's other enemy models show the path form; the model name is swapped in.
                var like = msb.Models.Enemies.FirstOrDefault(m => !string.IsNullOrEmpty(m.SibPath) && m.SibPath.Contains(m.Name, StringComparison.Ordinal));
                var sib = like is null ? $@"N:\GR\data\Model\chr\{s.Model}\sib\{s.Model}.sib" : like.SibPath.Replace(like.Name, s.Model, StringComparison.Ordinal);
                msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = s.Model, SibPath = sib });
            }
            changed++;
        }
        return (changed, missing);
    }

    private static string ApplyCharacters(PorterContext ctx, RandoPlan plan, string overlay, Func<GameArchives> erArchives)
    {
        var swaps = Swaps(plan, out var skipped);
        int changed = 0, missing = 0, maps = 0, noMap = 0;
        foreach (var group in swaps.GroupBy(s => s.Map, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var archivePath = $"/map/mapstudio/{group.Key}.msb.dcx";
            var modFile = Path.Combine([ctx.Root, "TheDarkSign", "Mods", "ER", .. MapPorter.ModParts(archivePath)]);
            byte[] bytes;
            DCX.CompressionInfo compression;
            if (File.Exists(modFile))
                bytes = DCX.Decompress(File.ReadAllBytes(modFile), out compression);
            else if (erArchives().Contains(archivePath))
                (bytes, compression) = erArchives().ReadWithCompression(archivePath);
            else
            {
                noMap += group.Count();
                continue;
            }
            var msb = MSBE.Read(bytes);
            var (c, m) = SwapParts(msb, group);
            changed += c;
            missing += m;
            if (c == 0)
                continue;
            var outPath = Path.Combine([overlay, .. MapPorter.ModParts(archivePath)]);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            File.WriteAllBytes(outPath, DcxPack.Compress(msb.Write(), compression));
            maps++;
        }
        return $"enemies and bosses: {changed} parts given new characters in {maps} maps" +
               (missing > 0 ? $"; {missing} parts not found or not living enemies" : "") +
               (noMap > 0 ? $"; {noMap} in maps this build doesn't have" : "") +
               (skipped > 0 ? $"; {skipped} placements without a whole character or part (left as they are)" : "");
    }
}
