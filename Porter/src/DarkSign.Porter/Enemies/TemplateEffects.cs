using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The template's own SpEffects on a ported enemy's NpcParam row (Devin, 2026-11-12: "all the enemies seem to be based
/// on skeletons, as when I killed them they respawned if I didn't hit them again"). A ported row is a copy of its Elden
/// Ring template's, so it kept the template's character effects: the Giant Beast Skeleton (c3061), template of 17 DS3
/// enemies including the hollow soldiers, carries 5832, whose state 143 brings a dead skeleton back unless it is hit
/// again. DS3's own effects are added next to them (<see cref="ChrEffects.ApplyNpc"/>).
///
/// For every fully ported enemy, the template effects that belong to the template are taken off the row first, the
/// same way for all of them: a revival (state 143) always, and any effect fewer than <see cref="MinCharacters"/> of Elden
/// Ring's characters carry (a Godskin's stance, a skeleton's revival, a pumpkin head's helmet).
///
/// Of the shared ones, every effect that sets something DS3's own effects also set comes off too (<see
/// cref="SpEffectPort.SetsDs3Value"/>): the area scaling (7000-7190: health, stamina, attack and defence of the Elden
/// Ring area the template lives in), the stagger rules (5300-5362: which hits make it flinch), status immunities and
/// weaknesses, fake targets, fall damage, sight. DS3's row names its own of each, which the port now carries
/// (<see cref="ChrEffects.ApplyNpc"/>), and an enemy with none in DS3 has none here. Up to 1.0.1110 they stayed,
/// and 541 of 585 rows had their template's scaling instead of DS3's. What stays is what DS3 has no word for:
/// the bare markers Elden Ring's behaviour scripts and events read (5400, 5800, 4301...), and its immunities to sleep and
/// madness until <see cref="Resistances"/> settles them. Work\reports\enemy-template-effects.tsv lists what each template lost.
/// </summary>
public sealed class TemplateEffects
{
    public const int MinCharacters = 8;
    public const int ReviveState = 143;
    public const int Slots = 32;
    public const string ReportFile = "enemy-template-effects.tsv";

    private readonly Dictionary<int, int> _characters = [];
    private readonly PARAM? _spEffects;
    private readonly Dictionary<int, (string Name, List<int> Dropped)> _byTemplate = [];

    /// <param name="npc">Elden Ring's NpcParam before any ported row is added (the character counts are vanilla's).</param>
    public TemplateEffects(PARAM npc, PARAM? spEffects)
    {
        _spEffects = spEffects;
        var seen = new Dictionary<int, HashSet<int>>();
        foreach (var row in npc.Rows)
            foreach (var id in Effects(row))
            {
                if (!seen.TryGetValue(id, out var chrs))
                    seen[id] = chrs = [];
                chrs.Add(row.ID / 10000);
            }
        foreach (var (id, chrs) in seen)
            _characters[id] = chrs.Count;
    }

    public static IEnumerable<int> Effects(PARAM.Row row) =>
        Enumerable.Range(0, Slots).Select(k => ParamDefaults.Int(row, $"spEffectID{k}")).Where(id => id > 0);

    /// <summary>How many of Elden Ring's characters (NpcParam ID / 10000) carry an effect.</summary>
    public int Characters(int effect) => _characters.GetValueOrDefault(effect);

    public bool Revives(int effect) =>
        _spEffects?[effect] is { } row && row.Cells.FirstOrDefault(c => c.Def.InternalName == "stateInfo") is { Value: { } v } && Convert.ToInt32(v) == ReviveState;

    /// <summary>
    /// Elden Ring's golden eyes ("Enemy: Golden Eyes Chance (0.5%)" and "(1%)", Paramdex): now and then an enemy with one of
    /// these loads with glowing eyes, more health and five times the runes. DS3 has nothing like it.
    /// </summary>
    public static readonly IReadOnlySet<int> GoldenEyes = new HashSet<int> { 5261, 5262 };

    /// <summary>Whether a template effect changes something DS3's own effects also change (health, stagger, immunities).</summary>
    public bool Ds3Has(int effect) => _spEffects?[effect] is { } row && SpEffectPort.SetsDs3Value(row);

    /// <summary>Whether a template effect is the template's own (taken off a ported row).</summary>
    public bool TemplateOnly(int effect) => Revives(effect) || Characters(effect) < MinCharacters || GoldenEyes.Contains(effect) || Ds3Has(effect);

    /// <summary>Takes the template's own effects off a ported row; returns them.</summary>
    public List<int> Strip(PARAM.Row row, int templateNpc, string templateName)
    {
        var dropped = new List<int>();
        for (int k = 0; k < Slots; k++)
        {
            int id = ParamDefaults.Int(row, $"spEffectID{k}");
            if (id <= 0 || !TemplateOnly(id))
                continue;
            ParamDefaults.Set(row, $"spEffectID{k}", 0);
            dropped.Add(id);
        }
        // Close the gaps, so the effects that stay come first as in Elden Ring's rows.
        var kept = Effects(row).ToList();
        for (int k = 0; k < Slots; k++)
            ParamDefaults.Set(row, $"spEffectID{k}", k < kept.Count ? kept[k] : 0);
        if (!_byTemplate.ContainsKey(templateNpc))
            _byTemplate[templateNpc] = (templateName, dropped);
        return dropped;
    }

    public IEnumerable<string> ReportLines()
    {
        yield return $"# template NpcParam\tname\ttemplate effects taken off its ported rows (effect: Elden Ring characters with it, revival, DS3 has its own)\t(kept: effects {MinCharacters}+ characters carry that DS3 has no counterpart of)";
        foreach (var (npc, (name, dropped)) in _byTemplate.OrderBy(t => t.Key))
            yield return string.Join('\t', npc, name.Replace('\t', ' '),
                string.Join(" ", dropped.Select(id => $"{id}:{Characters(id)}{(Revives(id) ? " revival" : "")}{(Ds3Has(id) ? " ds3" : "")}")));
    }
}
