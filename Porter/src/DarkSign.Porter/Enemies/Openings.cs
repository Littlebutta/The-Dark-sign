using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The moments in which a hit does 40% more ("instability damage"): a guard just broken, an attack parried, a weapon
/// thrown back, a stance broken, the end of a wild swing (Hollow Soldier 3009, 0.27-2.20 s).
/// <para>DS3 marks them in the moves with engine flag 41, which sets a bit of the character (DS3 1.15.2, handler 0x9AD630), and its damage
/// formula multiplies all kinds of damage by 1.4 for it (0x632DD0; the factor is at data 0x456CE64). Elden Ring 2.7.2 does nothing
/// for flag 41 (handler 0x427BC0) and its formula (0x685CD0) has no such factor: its own enemies carry an effect in those moments
/// instead (50 to 55, 20% more). A ported move kept the flag and got neither, so breaking a DS3 enemy's guard or parrying it
/// was worth no more than any other hit. 55 moves of 14 of the 23 DS3 characters read offline have the flag.</para>
/// <para>States and factor agree with players' tests: https://darksouls3.wiki.fextralife.com/Instability</para>
/// </summary>
public static class Openings
{
    /// <summary>DS3's engine flag (type 0).</summary>
    public const int Flag = 41;

    /// <summary>What DS3 multiplies the damage by.</summary>
    public const float Factor = 1.4f;

    /// <summary>The effect the port puts in the flag's place; next to <see cref="ScriptRules.SeenMark"/>, where no other row is.</summary>
    public const int Effect = ScriptRules.SeenMark + 1;

    /// <summary>An effect that lasts as long as the event (Elden Ring's own moves give theirs so).</summary>
    public const int EventType = 67;

    /// <summary>Elden Ring's own effects for such a moment (50 on a broken stance, 51 on a broken guard, 52 on a parry). DS3's takes their place.</summary>
    private const int FirstOwn = 50, LastOwn = 55, OwnParried = 52;

    /// <summary>Puts the row of <see cref="Effect"/> into Elden Ring's SpEffectParam: its own for a parried enemy, with DS3's factor.</summary>
    public static void AddRow(PARAM effects)
    {
        effects.Rows.RemoveAll(r => r.ID == Effect);
        var row = effects[OwnParried] is { } own ? new PARAM.Row(own) { ID = Effect } : new PARAM.Row(Effect, "", effects.AppliedParamdef);
        row.Name = "[Dark Sign] DS3: open, takes 40% more damage";
        if (effects[OwnParried] is null)
            ParamDefaults.Fill(row, ParamDefaults.Common(effects, r => r.ID < SpEffectPort.FirstNewId));
        ParamDefaults.Set(row, "effectEndurance", 0f);
        foreach (var field in ChrPort.DamageRateFields)
            ParamDefaults.Set(row, field, Factor);
        effects.Rows.Add(row);
        effects.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
    }

    /// <summary>Whether an event is the port's mark of such a moment.</summary>
    public static bool Is(TAE.Event e) => e.Type == EventType && Id(e) == Effect;

    /// <summary>
    /// Gives a ported move the effect for as long as DS3's flag is on, and takes away what is left of Elden Ring's own for such
    /// a moment (on a move DS3 has none of, played by its nearest).
    /// </summary>
    /// <param name="merged">The ported move's events.</param>
    /// <param name="group">The move's event group of a type.</param>
    /// <param name="length">How long an event of <see cref="EventType"/> is in the template's file.</param>
    /// <returns>How many moments were marked.</returns>
    public static int Mark(List<TAE.Event> merged, IReadOnlyList<TAE.Event> ds3Events, Func<int, TAE.EventGroup?> group, int length = 16)
    {
        var open = ds3Events.Where(e => e.Type == 0 && ChrTae.JumpTableId(e) == Flag).ToList();
        if (open.Count == 0 || group(EventType) is not { } own)
            return 0;
        merged.RemoveAll(e => e.Type is 66 or EventType && Id(e) is >= FirstOwn and <= LastOwn);
        foreach (var e in open)
        {
            var bytes = new byte[Math.Max(length, 4)];
            BitConverter.GetBytes(Effect).CopyTo(bytes, 0);
            merged.Add(new TAE.Event(e.StartTime, e.EndTime, EventType, 0, bytes, false) { Group = own });
        }
        return open.Count;
    }

    private static int Id(TAE.Event e) => e.GetParameterBytes(false) is { Length: >= 4 } b ? BitConverter.ToInt32(b, 0) : -1;
}
