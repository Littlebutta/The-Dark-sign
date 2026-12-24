using System.Collections.Concurrent;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// effect-audit: a read-only report on every DS3 effect (FXR) of the game's effect binders: what in DS3 names it, and
/// whether the built mod has it. The port asks for effects by the ways it knows (<see cref="MapSfx"/>,
/// <see cref="ObjectSfx"/>, <see cref="ObjectAnims"/>, the scripts, the cutscenes, the enemies' moves and rows); an
/// effect DS3 plays in another way was simply never asked for, and no log line said so. Here DS3's files are searched
/// for the effect IDs themselves, so such an effect shows up as "not in the mod" next to what names it.
/// <list type="bullet">
/// <item>Maps: SFX regions, every ModelSfxParam row an object names (the first and the further three), the effect
/// events of the objects' animations, the scripts and the cutscenes.</item>
/// <item>Enemies: the effect events of every DS3 character's animations, with the maps the character stands in.</item>
/// <item>Params: every field of every DS3 param that holds effect IDs. Which fields do is read from the data (<see
/// cref="ParamFields"/>), so a param the port has never looked at is found too.</item>
/// <item>Effects: the ones that play it as a part of them.</item>
/// </list>
/// Writes Work\reports\diag\effect-audit.tsv, one line per DS3 effect. Usage: effect-audit
/// </summary>
public static class EffectAudit
{
    /// <summary>The ways DS3 names an effect, in the order the report prints them. The ones up to
    /// <see cref="EnemyAnimation"/> are on the maps the port brings over; <see cref="OtherAnimation"/> is a character
    /// no map places (the player, a base other characters share).</summary>
    public enum By { Region, Object, ObjectFurtherRow, ObjectAnimation, Script, Cutscene, EnemyAnimation, OtherAnimation, Param, Effect }

    /// <summary>What names each effect: one place per line ("m35 o352000" for an object).</summary>
    public sealed class Uses
    {
        private readonly ConcurrentDictionary<int, ConcurrentDictionary<(By By, string Where), int>> _uses = new();

        public void Add(int effect, By by, string where)
        {
            if (effect > 0)
                _uses.GetOrAdd(effect, _ => new()).AddOrUpdate((by, where), 1, (_, n) => n + 1);
        }

        public IEnumerable<int> Effects => _uses.Keys;

        public List<(By By, string Where, int Count)> Of(int effect) =>
            _uses.TryGetValue(effect, out var uses)
                ? [.. uses.Select(u => (u.Key.By, u.Key.Where, u.Value)).OrderBy(u => u.By).ThenByDescending(u => u.Value).ThenBy(u => u.Where, StringComparer.Ordinal)]
                : [];
    }

    /// <summary>
    /// The fields of a DS3 param that hold effect IDs: at least three in four of a field's values are effects DS3 has
    /// a file for, there are at least three different ones, and they are typically 200 or more (counts and slots
    /// match low effect IDs by chance; the rule of <see cref="EffectEvents"/>).
    /// </summary>
    public static List<string> ParamFields(PARAM param, Func<int, bool> has)
    {
        var fields = new List<string>();
        var values = new Dictionary<string, List<int>>();
        foreach (var cell in param.Rows.SelectMany(r => r.Cells))
            if (cell.Def.DisplayType is PARAMDEF.DefType.s32 or PARAMDEF.DefType.u32 && cell.Value is int or uint
                && System.Convert.ToInt64(cell.Value) is > 0 and <= int.MaxValue and var v)
                (values.TryGetValue(cell.Def.InternalName, out var list) ? list : values[cell.Def.InternalName] = []).Add((int)v);
        foreach (var (name, found) in values)
        {
            var distinct = found.Distinct().Order().ToList();
            if (distinct.Count >= 3 && distinct[distinct.Count / 2] >= 200 && distinct.Count(has) * 4 >= distinct.Count * 3)
                fields.Add(name);
        }
        return fields;
    }

    /// <summary>The effects a DS3 character's or object's animation events may spawn: whole numbers of the SpawnFFX
    /// family's first four parameters that DS3 has an effect file for.</summary>
    public static IEnumerable<int> EventEffects(TAE tae, Func<int, bool> has) =>
        tae.Animations.SelectMany(a => a.Events).Where(e => Enemies.ChrEffects.IsEffectType(e.Type))
            .SelectMany(e =>
            {
                var bytes = e.GetParameterBytes(tae.BigEndian);
                return Enumerable.Range(0, Math.Min(4, bytes.Length / 4)).Select(i => BitConverter.ToInt32(bytes, 4 * i));
            }).Where(id => id >= 1000 && has(id)).Distinct();

    /// <summary>One line of the report, and whether DS3 names the effect on a ported map while the mod lacks it.</summary>
    public static (string Line, bool Missing) Line(int effect, string binder, int lights, IReadOnlyCollection<string> inMod,
        IReadOnlyList<(By By, string Where, int Count)> uses)
    {
        var named = uses.GroupBy(u => u.By).Select(g =>
            $"{g.Key}: {string.Join(", ", g.Take(4).Select(u => u.Count > 1 ? $"{u.Where} x{u.Count}" : u.Where))}{(g.Count() > 4 ? $" and {g.Count() - 4} more" : "")}");
        bool missing = inMod.Count == 0 && uses.Any(u => u.By <= By.EnemyAnimation);
        var where = inMod.Count == 0 ? "no" : string.Join(" ", inMod.Take(4)) + (inMod.Count > 4 ? $" and {inMod.Count - 4} more" : "");
        return (string.Join('\t', effect, binder, lights, where, string.Join("; ", named)), missing);
    }

    public static int Run(PorterContext ctx)
    {
        var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var index = FxrPort.Ds3Index(ds3);
        TAE.ValidateEventBank = false;
        var uses = new Uses();
        var notes = new List<string>();
        void Try(string what, Action read)
        {
            try { read(); }
            catch (Exception e) when (e is not OutOfMemoryException) { lock (notes) notes.Add($"{what} not read ({e.GetType().Name}: {e.Message})"); }
        }

        var ds3Params = ctx.LoadParams(PorterGame.DarkSouls3);
        var modelSfx = ds3Params.Get(ObjectSfx.Ds3ParamName);
        var slots = MapSlots.All.Where(s => !s.Probe).ToList();
        var chrMaps = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        var objMaps = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        static void Place(Dictionary<string, SortedSet<string>> maps, string model, string map) =>
            (maps.TryGetValue(model, out var set) ? set : maps[model] = new(StringComparer.Ordinal)).Add(map);
        foreach (var id in slots.Select(s => s.Ds3).Distinct().Where(id => ds3.Contains(MapPorter.MsbPath(id))))
            Try($"{id}", () =>
            {
                var map = $"m{id.Area:D2}_{id.Block:D2}";
                var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(id)));
                foreach (var r in MapSfx.Sources(msb))
                    uses.Add(r.EffectID, By.Region, map);
                foreach (var o in msb.Parts.Objects)
                {
                    Place(objMaps, o.ModelName, map);
                    foreach (var (rel, k) in o.ModelSfxParamRelativeIDs.Select((rel, k) => (rel, k)).Where(r => r.rel >= 0))
                        if (ObjectSfx.ModelNumber(o.ModelName) is > 0 and var model && modelSfx?[model * 1000 + rel] is { } row)
                            foreach (var (effect, _) in ObjectSfx.Effects(row))
                                uses.Add(effect, k == 0 ? By.Object : By.ObjectFurtherRow, $"{map} {o.ModelName}");
                }
                foreach (var e in msb.Parts.Enemies)
                    Place(chrMaps, e.ModelName, map);
                foreach (var effect in CutscenePort.WantedEffects(ds3, slots.Where(s => s.Ds3.Equals(id))))
                    uses.Add(effect, By.Cutscene, map);
            });
        Try("the scripts", () =>
        {
            foreach (var effect in MapEvents.ScriptIds(ctx, ds3, slots, EventPort.Kind.Sfx))
                uses.Add(effect, By.Script, "event scripts");
        });
        Parallel.ForEach(ds3.Entries.Select(e => e.Path).OfType<string>()
                .Where(p => p.EndsWith(".objbnd.dcx", StringComparison.OrdinalIgnoreCase) || p.StartsWith("/chr/", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase)),
            Parallelism.Options, path =>
            {
                var model = ItemText.Leaf(path).Split('.')[0];
                bool chr = path.StartsWith("/chr/", StringComparison.OrdinalIgnoreCase);
                // A character's binder also serves its look-alikes, so every one is read; an object only when a map places it.
                var maps = (chr ? chrMaps : objMaps).GetValueOrDefault(model);
                if (!chr && maps is null)
                    return;
                Try(path, () =>
                {
                    var bnd = BND4.Read(ds3.Read(path));
                    var taes = chr
                        ? bnd.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)).Select(f => TAE.Read(f.Bytes))
                        : ObjectAnims.Ds3Tae(bnd) is { } own ? [own] : [];
                    foreach (var effect in taes.SelectMany(t => EventEffects(t, index.Has)).Distinct())
                        uses.Add(effect, !chr ? By.ObjectAnimation : maps is null ? By.OtherAnimation : By.EnemyAnimation, maps is null ? model : $"{model} in {string.Join(" ", maps)}");
                });
            });
        foreach (var name in ds3Params.ParamNames.Order(StringComparer.Ordinal))
            Try($"param {name}", () =>
            {
                if (ds3Params.Get(name) is not { } param || ParamFields(param, index.Has) is not { Count: > 0 } fields)
                    return;
                foreach (var row in param.Rows)
                    foreach (var field in fields)
                        uses.Add(ParamDefaults.Int(row, field), By.Param, name);
                notes.Add($"param {name}: effects in {string.Join(" ", fields)}");
            });
        var js = new FxrPort.FxrScript();
        var lights = new Dictionary<int, int>();
        foreach (var (id, file) in index.Fxr)
            Try($"f{id}", () =>
            {
                var info = js.Inspect(file.File.Bytes);
                lights[id] = info.Lights;
                foreach (var child in info.Sfx)
                    uses.Add(child, By.Effect, $"f{id}");
            });

        // What the built mod has, by binder: map and item effects under one ID base, enemies' under another.
        var inMod = new Dictionary<int, List<string>>();
        var sfx = ctx.ModPath("sfx");
        string[] binders = Directory.Exists(sfx) ? Directory.GetFiles(sfx, "*.ffxbnd.dcx") : [];
        foreach (var path in binders.Order(StringComparer.Ordinal))
            Try(path, () =>
            {
                foreach (var f in BND4.Read(DCX.Decompress(File.ReadAllBytes(path))).Files)
                    if (FxrPort.EffectFileId(f.Name) is { } id && (id >= FxrPort.IdBase ? id - FxrPort.IdBase : id - FxrPort.ChrIdBase) is > 0 and var ds3Id && index.Has(ds3Id))
                        (inMod.TryGetValue(ds3Id, out var list) ? list : inMod[ds3Id] = []).Add(ItemText.Leaf(path).Split('.')[0]);
            });

        var lines = new List<string> { "DS3 effect\tDS3 binder\tlights\tin the mod\tnamed by" };
        var missing = new List<(int Id, By By)>();
        foreach (var (id, file) in index.Fxr.OrderBy(f => f.Key))
        {
            var of = uses.Of(id);
            var (line, lacks) = Line(id, ItemText.Leaf(file.Binder).Split('.')[0], lights.GetValueOrDefault(id), inMod.GetValueOrDefault(id) ?? [], of);
            lines.Add(line);
            if (lacks)
                missing.Add((id, of[0].By));
        }
        var report = ctx.WorkPath("reports", "diag", "effect-audit.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllLines(report, lines.Concat(notes.Select(n => $"# {n}")));
        var asked = uses.Effects.Where(id => uses.Of(id).Any(u => u.By <= By.EnemyAnimation)).ToList();
        Console.WriteLine($"effect-audit: {index.Fxr.Count} DS3 effects, {inMod.Count} in the mod; {missing.Count} that DS3's maps, objects, scripts, cutscenes or enemies name are not" +
                          $" ({string.Join(", ", missing.GroupBy(m => m.By).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}); " +
                          $"{asked.Count(id => !index.Has(id))} named ones have no DS3 file; {missing.Count(m => lights.GetValueOrDefault(m.Id) > 0)} of the missing carry a light. {report}");
        return 0;
    }
}
