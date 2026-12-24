using System.Text.RegularExpressions;
using DarkSign.Porter.Maps;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's unseen group leader, c0100 "Patrol Leader - Collective Patrol". A band of enemies that walks together (the
/// Undead Settlement's hollows, Farron Keep's and the Cathedral's patrols, Irithyll's knights, the Millwood Knights,
/// the Ringed City's clerics) follows one: the leader walks the route, the members keep their places round it. Other
/// leaders stand still and only see: the group they lead wakes when they notice the player.
/// <para>
/// Up to the full build b1224c a leader with a route was left out of the maps, because the character DS3's unseen ones
/// were ported on (<see cref="EnemyPort.InvisibleModel"/>, Elden Ring's talk dummy) can't walk and would have held the
/// group in place; one without a route stood there with no senses. 39 of DS3's 70 groups have such a leader, and 99
/// enemies follow one: they stood where they were placed (offline audit, 2026-12-24).
/// </para>
/// <para>
/// Elden Ring has the same leader under the same number: c0100, led by NpcParam and NpcThinkParam row 1000000
/// (Stormveil Castle, the underground cities, Raya Lucaria). Its row is DS3's 10000 almost field for field (team 30,
/// move type 3, turn 120, body 1.9 by 0.4) and its logic, 20000, does what DS3's does. So DS3's leaders stand on Elden
/// Ring's c0100 with DS3's rows.
/// </para>
/// </summary>
public static class GroupLeaders
{
    /// <summary>DS3's leader's character number.</summary>
    public const int Ds3Chr = 100;

    /// <summary>The leader's model, the same in both games.</summary>
    public const string Model = "c0100";

    /// <summary>Elden Ring's own leader: what DS3's rows are laid over.</summary>
    public static readonly EnemyPort.ErEnemy Template = new(Model, 1000000, 1000000, "Elden Ring group leader", false, "unseen group leader");

    public static bool Is(string? model) => model?.StartsWith(Model, StringComparison.OrdinalIgnoreCase) == true;

    // ---- Marching orders ----

    /// <summary>The marching order (PlatoonIDScriptActivate) both games have under the same number and with the same places.</summary>
    public const int SharedOrder = 100;

    /// <summary>What is added to a DS3 marching order's number that means another one in Elden Ring (300 is its caravans').</summary>
    public const int OrderBase = 900000;

    /// <summary>The marching order a DS3 group gets: -1 (none), 0 and 100 are the same in both games, any other is DS3's own.</summary>
    public static int OrderFor(int ds3) => ds3 <= 0 || ds3 == SharedOrder ? ds3 : OrderBase + ds3;

    /// <summary>The marching order a script file holds ("000300_platoon.lua"), or null.</summary>
    public static int? OrderOf(string leaf) =>
        Regex.Match(leaf, @"^(\d{6})_platoon\.lua$", RegexOptions.IgnoreCase) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    /// <summary>
    /// A DS3 marching order as an Elden Ring script under its new number. Both games find a group's functions by name
    /// (PlatoonNNNNNN_Activate, _Deactivate, _Update; Elden Ring also _Initialize), and an order is all in _Activate: the
    /// shape and each member's place. So this is Elden Ring's script of order 100 with DS3's _Activate, renamed. Null
    /// when either script isn't built that way.
    /// </summary>
    public static HksChunk? Order(byte[] er100, HksChunk ds3, int ds3Order)
    {
        string from = $"Platoon{SharedOrder:D6}_", ds3Name = $"Platoon{ds3Order:D6}_", to = $"Platoon{OrderFor(ds3Order):D6}_";
        var chunk = HksChunk.Read(er100);
        if (!ds3.GlobalFunctions().TryGetValue(ds3Name + "Activate", out var activate) || HksChunk.ReadGlobals(activate).Any()
            || !chunk.GlobalFunctions().TryGetValue(from + "Activate", out var pattern) || chunk.Main.Functions.IndexOf(pattern) is not (>= 0 and var at)
            || HksChunk.Upvalues(activate) != 0)
            return null;
        // What DS3's group does as it walks must be what Elden Ring's shared function does (keep the group together).
        if (ds3.GlobalFunctions().TryGetValue(ds3Name + "Update", out var update) && HksChunk.ReadGlobals(update).Any(g => g != "Platoon_Common_Act"))
            return null;
        chunk.Main.Functions[at] = activate;
        for (int i = 0; i < chunk.Main.Constants.Count; i++)
            if (chunk.Main.Constants[i].AsString is { } name && name.StartsWith(from, StringComparison.Ordinal))
                chunk.Main.Constants[i] = HksChunk.Constant.Text(to + name[from.Length..]);
        return chunk;
    }
}
