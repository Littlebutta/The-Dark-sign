using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// How strong an enemy of a randomized world or a wave is: as strong as the place he stands in, whoever he is.
/// <para>Both games keep an enemy's health and attack at one base value and put one endless effect on him for the area: DS3's
/// 7000 to 7170 ("Level Scaling - High Wall of Lothric": health x 1.116, attack x 1.113), Elden Ring's 7000 to 7200 (Stormveil: health x 1.656, attack x 1.495)
/// and 20007000 up in the Shadow of the Erdtree. The numbers of the two are nearly the same step for step (DS3's Irithyll, 7080: 2.616 and
/// 1.822; Elden Ring's Altus, 7080: 2.688 and 2). So whoever takes a spot gets the level of the one who stood there, whichever game each is from:
/// a copy of his NpcParam row with that effect in place of his own, New Game Plus's with it, and souls in proportion.</para>
/// Method (RULE 3): read from both games' NpcParam and SpEffectParam (names: Paramdex), 2026-12-25. A level is told by its
/// values, not its number, since the port gives DS3's effects numbers of its own: endless, one rate for all kinds of attack and one for all kinds of defence.
/// </summary>
public sealed class AreaStrength
{
    private const int Slots = 32;
    /// <summary>The first area's level has every rate at 1, like any effect that does nothing: it goes by number, DS3's by the port's (<see cref="ChrEffects.SpEffectBase"/>).</summary>
    private static readonly int[] FirstAreas = [7000, ChrEffects.SpEffectBase + 7000];
    /// <summary>Rows of a level needed before the souls on them say anything about it.</summary>
    private const int Enough = 8;

    private readonly PARAM _npc;
    private readonly Dictionary<int, PARAM.Row> _rows;
    private readonly Dictionary<int, double> _health = [];
    private readonly Dictionary<int, int> _newGame = [];
    /// <summary>The middle of what the level's enemies give.</summary>
    private readonly Dictionary<int, double> _souls = [];
    private readonly Dictionary<(int, int), int> _made = [];
    private readonly int[] _slots;
    private readonly int _clear, _soul;

    /// <summary>Rows written for enemies who took another area's level.</summary>
    public int Rows => _made.Count;

    public AreaStrength(PARAM npc, PARAM effects)
    {
        _npc = npc;
        _rows = npc.Rows.GroupBy(r => r.ID).ToDictionary(g => g.Key, g => g.First());
        var fields = npc.Rows[0].Cells.Select((c, i) => (c.Def.InternalName, i)).GroupBy(c => c.InternalName).ToDictionary(g => g.Key, g => g.First().i);
        _slots = Enumerable.Range(0, Slots).Select(s => fields[$"spEffectID{s}"]).ToArray();
        (_clear, _soul) = (fields["GameClearSpEffectID"], fields["getSoul"]);
        foreach (var row in effects.Rows)
            if (HealthOf(row) is { } rate)
                _health.TryAdd(row.ID, rate);
        foreach (var level in npc.Rows.Select(r => (Row: r, Level: Of(r.ID))).Where(r => r.Level is not null).GroupBy(r => r.Level!.Value))
        {
            if (Most(level.Select(r => Value(r.Row, _clear)).Where(e => e > 0)) is { } newGame)
                _newGame[level.Key] = newGame;
            var souls = level.Select(r => Value(r.Row, _soul)).Where(s => s > 0).Order().ToList();
            if (souls.Count >= Enough)
                _souls[level.Key] = souls[souls.Count / 2];
        }
    }

    private static int Value(PARAM.Row row, int cell) => row.Cells[cell].Value is { } v and not byte[] ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : 0;

    /// <summary>The health rate of an area's level, null for any other effect.</summary>
    private static double? HealthOf(PARAM.Row row)
    {
        double Rate(string field) => ParamDefaults.Cell(row, field)?.Value is { } v and not byte[] ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : double.NaN;
        bool Alike(params string[] fields) => fields.All(f => Rate(f) == Rate(fields[0]));
        if (FirstAreas.Contains(row.ID))
            return Rate("maxHpRate");
        return Rate("maxHpRate") != 1 && Rate("physicsAttackPowerRate") != 1 && Rate("physicsDiffenceRate") != 1 && Rate("effectEndurance") == -1 && Rate("haveSoulRate") == 1
               && Alike("physicsAttackPowerRate", "magicAttackPowerRate", "fireAttackPowerRate", "thunderAttackPowerRate", "darkAttackPowerRate")
               && Alike("physicsDiffenceRate", "magicDiffenceRate", "fireDiffenceRate", "thunderDiffenceRate", "darkDiffenceRate")
            ? Rate("maxHpRate") : null;
    }

    /// <summary>The value most of these have, null of none.</summary>
    public static int? Most(IEnumerable<int> values) => values.GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (int?)g.Key).FirstOrDefault();

    /// <summary>The level a character's row carries, null when it has none (people, and a few with values of their own such as High Lord Wolnir).</summary>
    public int? Of(int npcParam) =>
        _rows.TryGetValue(npcParam, out var row) ? _slots.Select(s => Value(row, s)).Where(_health.ContainsKey).Select(e => (int?)e).FirstOrDefault() : null;

    /// <summary>The level of a DS3 character's own row, in the port's numbers: DS3's 7000 to 7199 are nothing else.</summary>
    public static int? OfDs3(PARAM? ds3Npc, int npcParam)
    {
        var row = ds3Npc?.Rows.FirstOrDefault(r => r.ID == npcParam);
        return row is null ? null : Enumerable.Range(0, Slots).Select(s => ParamDefaults.Int(row, $"spEffectId{s}")).Where(e => e is >= 7000 and < 7200)
            .Select(e => (int?)(ChrEffects.SpEffectBase + e)).FirstOrDefault();
    }

    /// <summary>The level most of these have: a map's, for a spot whose own enemy has none.</summary>
    public int? OfMost(IEnumerable<int> npcParams) => Most(npcParams.Select(Of).OfType<int>());

    /// <summary>
    /// The row that gives this character the level: his own when he has it already, else a copy. A character without a level of his own keeps
    /// his row, since its values are the final ones.
    /// </summary>
    public int Fit(int npcParam, int? level)
    {
        if (level is not { } to || !_health.ContainsKey(to) || Of(npcParam) is not { } from || from == to)
            return npcParam;
        if (_made.TryGetValue((npcParam, to), out int made))
            return made;
        // In the character's own block of 10,000, from its end down.
        int id = npcParam / 10_000 * 10_000 + 9_999;
        while (_rows.ContainsKey(id))
            id--;
        if (id / 10_000 != npcParam / 10_000)
            return npcParam;
        var own = _rows[npcParam];
        var row = new PARAM.Row(id, own.Name ?? "", _npc.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = own.Cells[i].Value is byte[] b ? b.Clone() : own.Cells[i].Value;
        Change(row, to);
        _npc.Rows.Add(row);
        _rows[id] = row;
        return _made[(npcParam, to)] = id;
    }

    /// <summary>Gives a row the level in place of its own: the area's effect, New Game Plus's, and souls in proportion. False when it has none, or this build lacks the level.</summary>
    public bool Change(PARAM.Row row, int level)
    {
        var at = _slots.Where(s => _health.ContainsKey(Value(row, s))).ToList();
        if (at.Count == 0 || !_health.ContainsKey(level))
            return false;
        int from = Value(row, at[0]);
        void Set(int cell, long value) => row.Cells[cell].Value = Convert.ChangeType(value, row.Cells[cell].Value.GetType(), CultureInfo.InvariantCulture);
        foreach (int slot in at)
            Set(slot, slot == at[0] ? level : 0);
        if (Value(row, _clear) > 0 && Nearest(_newGame, level) is { } newGame)
            Set(_clear, newGame);
        if (Value(row, _soul) is > 0 and var souls && Nearest(_souls, level) is { } there && Nearest(_souls, from) is { } here)
            Set(_soul, Math.Max(1, (long)Math.Round(souls * there / here)));
        return true;
    }

    /// <summary>What the level has here, or the level of the same game nearest in health.</summary>
    private T? Nearest<T>(Dictionary<int, T> values, int level) where T : struct
    {
        if (values.TryGetValue(level, out var own))
            return own;
        bool ds3 = level >= ChrEffects.SpEffectBase;
        return values.Where(v => v.Key >= ChrEffects.SpEffectBase == ds3).OrderBy(v => Math.Abs(_health[v.Key] - _health[level])).ThenBy(v => v.Key)
            .Select(v => (T?)v.Value).FirstOrDefault();
    }

    /// <summary>The rows in order again, as the game looks them up.</summary>
    public void Sort()
    {
        if (_made.Count > 0)
            _npc.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
    }
}
