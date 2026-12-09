using System.Text;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// What every item port (goods, rings, armour, spells) adds besides its param rows, collected so it is written once.
/// Several ports each writing these files would undo each other: <see cref="IconPort.Write"/> rebuilds every menu file
/// from Elden Ring's own, and the item text binder is one file. So port-weapons runs the item ports as steps
/// (<see cref="ItemPorts.Steps"/>) after its weapon effects and before the one icon, text, regulation and item-list
/// write at the end.
/// </summary>
public sealed class ItemPortRun
{
    public required PorterContext Ctx { get; init; }
    public required ParamStore Er { get; init; }
    public required ParamStore Ds3 { get; init; }
    public required GameArchives ErArchives { get; init; }
    public required GameArchives Ds3Archives { get; init; }

    /// <summary>The weapons' effect port (DS3 SpEffect -> new Elden Ring row), or null when it failed.</summary>
    public SpEffectPort? SpEffects { get; set; }

    /// <summary>DS3 icon -> Elden Ring icon ID; each kind keeps to its own range (<see cref="ItemPorts.IconRanges"/>).</summary>
    public List<IconPort.Entry> Icons { get; } = [];

    /// <summary>Text to add, by FMG file name without extension (e.g. "GoodsName_dlc02") then ID.</summary>
    public Dictionary<string, Dictionary<int, string>> Text { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Names of the new rows by kind, for the F1 menu's item list (weapons come from their plan).</summary>
    public Dictionary<DropPort.Kind, Dictionary<int, string>> Names { get; } = [];

    /// <summary>Every DS3 item a step gave an Elden Ring item, for the ported-items files lots, shops and scripts read.</summary>
    public List<(DropPort.Kind Kind, int Ds3, int Er, string Name)> PortedItems { get; } = [];

    /// <summary>
    /// DS3 effects (FXR IDs) the ported items show: their SpEffects' visuals, their bullets. The moveset port converts
    /// every effect in one pass, so it adds these to what it converts and then calls <see cref="EffectsConverted"/>.
    /// </summary>
    public HashSet<int> WantedEffects { get; } = [];

    /// <summary>Called with the converted effects once the moveset port has made them (bullets bind their visuals).</summary>
    public List<Action<FxrPort.Result>> EffectsConverted { get; } = [];

    public void AddText(string fmg, int id, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        if (!Text.TryGetValue(fmg, out var file))
            Text[fmg] = file = [];
        file[id] = text;
    }

    /// <summary>Records a ported item: its name goes to the item list, the pair to Work\reports\ported-items-&lt;kind&gt;.tsv.</summary>
    public void Ported(DropPort.Kind kind, int ds3, int er, string name)
    {
        PortedItems.Add((kind, ds3, er, name));
        if (!Names.TryGetValue(kind, out var names))
            Names[kind] = names = [];
        names[er] = name;
    }
}

public static class ItemPorts
{
    /// <summary>The item ports port-weapons runs, in order. A step that throws costs only its own items.</summary>
    public static readonly List<(string Name, Action<ItemPortRun> Run)> Steps =
    [
        ("goods", run => GoodsPort.Run(run)),
        ("rings", RingPort.Step),
        ("armour", ArmourPort.Run),
        ("spells", SpellPort.Step),
        ("ammunition", AmmoPort.Step),
    ];

    /// <summary>
    /// Icon IDs each kind of ported item uses. Icon IDs are 16-bit; Elden Ring's own sheets stop at 40824 and character
    /// creation uses 41000-41603. Weapons take 50000 + their model number - 9000 (<see cref="WeaponPort.NewIconId"/>).
    /// </summary>
    public static readonly Dictionary<string, (int First, int Last)> IconRanges = new()
    {
        ["weapon"] = (50000, 50999),
        ["goods"] = (51000, 52999),
        ["ring"] = (53000, 53499),
        ["armour"] = (53500, 55999),
        ["spells"] = (56000, 56999),
        ["ammo"] = (57000, 57099),
    };

    /// <summary>
    /// Talismans and goods have no item-instance slot: their inventory handle is the item ID under a type byte
    /// (talisman 0x20000816 is held as 0xA0000816, goods 0x4XXXXXXX as 0xBXXXXXXX), so the ID must leave the handle's
    /// top byte and its instance bit (0x800000, set on every weapon/armour handle: 0x80800000+) alone. Every vanilla
    /// talisman and goods ID is below it (regulation: talismans stop at 204000, goods at 2,220,010; the 999,999,999
    /// placeholders are never held). Rings ported at 100,000,000+ showed the pickup message and never reached the
    /// inventory (1.0.851). Weapons and armour get instance handles from a counter, so their IDs may be large.
    /// </summary>
    public const int InlineHandleIdLimit = 0x800000;

    /// <summary>True when a talisman or goods row with this ID can be held (see <see cref="InlineHandleIdLimit"/>).</summary>
    public static bool Holdable(int id) => id > 0 && id < InlineHandleIdLimit;

    public const string PortedFilePrefix = "ported-items-";

    public static void Run(ItemPortRun run)
    {
        foreach (var (name, step) in Steps)
        {
            using var _ = Timing.Stage($"items: {name}");
            try
            {
                step(run);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"items: {name} failed, those items are not ported ({e.GetType().Name}: {e.Message})");
                Console.WriteLine(e.StackTrace);
            }
        }
        WritePorted(run);
        // What every DS3 lot and shop gives now that the items are ported (a report; never stops the build).
        try
        {
            using var _ = Timing.Stage("items: audit");
            ItemAudit.Run(run);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"item audit: not run ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary>
    /// Work\reports\ported-items-&lt;kind&gt;.tsv for each kind a step ported: a header, then "kind, DS3 ID, ER ID, name"
    /// tab-separated (kind = <see cref="DropPort.Label"/>). Files of kinds no step ported this run are removed, so a
    /// lot never names an item the regulation no longer has.
    /// </summary>
    public static void WritePorted(ItemPortRun run)
    {
        var dir = Path.GetDirectoryName(run.Ctx.WorkPath("reports", "x"))!;
        // Weapons themselves come from their plan (weapons-plan.json); the weapon file holds the ammunition (AmmoPort).
        foreach (var kind in Enum.GetValues<DropPort.Kind>())
        {
            var path = Path.Combine(dir, $"{PortedFilePrefix}{DropPort.Label(kind)}.tsv");
            var rows = run.PortedItems.Where(p => p.Kind == kind).ToList();
            if (rows.Count == 0)
            {
                if (File.Exists(path))
                    File.Delete(path);
                continue;
            }
            var lines = new List<string> { "# kind\tDS3 ID\tElden Ring ID\tname (written by DarkSignPorter port-weapons)" };
            lines.AddRange(rows.Select(r => string.Join('\t', DropPort.Label(r.Kind), r.Ds3, r.Er, Clean(r.Name))));
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            Console.WriteLine($"items: {rows.Count} {DropPort.Label(kind)} -> {path}");
        }
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
}
