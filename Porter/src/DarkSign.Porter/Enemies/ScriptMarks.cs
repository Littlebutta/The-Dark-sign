namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3 SpEffects the game itself asks for by number, and the Elden Ring row that means the same. Every other DS3 effect
/// gets a new ID (<see cref="ChrEffects.SpEffectBase"/> + its own), which only the ported files know. These are read by the
/// behaviour script all enemies share (action/script/c9997.hks), so under a new ID the enemy carries a mark nobody looks for:
/// up to PR #529 a corpse-grub or dog never recoiled from fire, a peasant hollow couldn't be rolled into, a strike never
/// broke a Carthus skeleton, and the skeletons of the Catacombs were held at 1 health by their mark's state without ever
/// falling down or rising. About 270 of DS3's NpcParam rows carry such a mark.
/// <para>Both games' c9997.hks were compared rule by rule (2026-12-24). Elden Ring's still has the rules below and its
/// SpEffectParam still has DS3's rows for them, field for field, though none of its own NpcParam rows uses 5700-5712, 5750,
/// 5830 or 6020. A number that means another thing in Elden Ring's script (5714-5731) must never be handed over as it is.
/// Marks whose rule Elden Ring's script lacks are <see cref="ScriptRules"/>'s.
/// The script holds its numbers as 32-bit floats, so it could not name a ported ID (700,005,712 reads as 700,005,696) even
/// if a rule were added to it.</para>
/// </summary>
public static class ScriptMarks
{
    /// <summary>A parried or guard-broken character can take a critical hit (Damage_Update keeps the throw on for 30, 36 and 38 only).</summary>
    public const int CriticalWindow = 30;

    /// <summary>Elden Ring's own mark for the critical hit after a stance break (throw condition 15; a parry's is 10).</summary>
    public const int StanceBreakWindow = 36;

    private static readonly Dictionary<int, int> Marks = new()
    {
        // The engine's own states, the same rows in both games: the critical window, the counter-hit window of an attack
        // (state 110), falling, "can't be thrown", and the soul drain's victim.
        [CriticalWindow] = CriticalWindow, [31] = 31, [32] = 32, [35] = 35, [37] = 37,
        // Fire makes it recoil (W_DamageSpecial, 8600-8602 at random). DS3 lists each enemy under its own number; in Elden
        // Ring one rule is left, 5700's (5702 has a category in Elden Ring and could be knocked off).
        [5700] = 5700, [5701] = 5700, [5702] = 5700, [5706] = 5700, [5709] = 5700, [5714] = 5700, [5715] = 5700, [5716] = 5700,
        [5717] = 5700, [5718] = 5700, [5720] = 5700,
        // Special reactions with a rule of their own in both scripts.
        [5703] = 5703, [5713] = 5703, [5704] = 5704, [5705] = 5705, [5707] = 5707, [5711] = 5711,
        // A strike breaks the skeleton apart (Event20010-20013).
        [5712] = 5712,
        // A move's window in which a hit is answered by a special reaction.
        [5750] = 5750, [5751] = 5751, [5752] = 5752,
        // The stance of a weapon art.
        [5821] = 5820,
        // Skeletons that rise again. 5830 and 5832 keep them at 1 health (state 143), where the script lets them die; the
        // death move then sets 5831 or 5833, which sends them into the rise (Event30000). Elden Ring's 5832 lacks the
        // category (110) by which DS3's 6003 takes the mark off before the final death, and its script reads 5833 only.
        [5830] = 5830, [5832] = 5830, [5831] = 5833, [5833] = 5833,
        // Pushed aside by a roll, and not (while standing up...).
        [6000] = 6000, [6020] = 6020,
        // Read off an enemy without a fight by the AI scripts all enemies share (non_battle_act.lua, common_platoon_func.lua),
        // which are Elden Ring's for the ported ones too: run and don't walk on patrol (the scripts of eight
        // DS3 maps put it on), stop at each point of a route, leave the formation. The same rows in both games.
        [5000] = 5000, [5001] = 5001, [5002] = 5002,
        // A hit counts for whoever counts hits in a row (state 314 with 2 to 20 points; Pontiff's rings, Elden Ring's Winged Sword
        // Insignia). Nearly every attack of a DS3 weapon gives its owner one, and so does Elden Ring's, by the same numbers.
        [6900] = 6900, [6901] = 6901, [6902] = 6902, [6903] = 6903, [6904] = 6904, [6905] = 6905, [6906] = 6906, [6907] = 6907, [6908] = 6908, [6909] = 6909,
        [Down] = Down, [Rolling] = 430, [InWater] = 4190, [Slowed] = Slowed, [SlowedMore] = SlowedMore,
    };

    /// <summary>
    /// What the player carries in both games by its own doing, and DS3's enemies ask about: lying on the ground (state 259,
    /// on both games' knockdowns), rolling (state 324, on 27100-27127 in both: DS3's 440, Elden Ring's 430), standing in water
    /// (DS3's floors give 4300, Elden Ring's and so <see cref="Maps.HitMaterials"/> 4190) and slowed by it.
    /// </summary>
    private const int Down = 90, Rolling = 440, InWater = 4300, Slowed = 4100, SlowedMore = 4101;

    /// <summary>Whether a DS3 effect is one the player's own moves and the floors give (<see cref="Down"/>...).</summary>
    public static bool OfPlayer(int ds3Id) => ds3Id is Down or Rolling or InWater or Slowed or SlowedMore or >= FirstHitCount and <= LastHitCount;

    internal const int FirstHitCount = 6900, LastHitCount = 6909;

    /// <summary>Elden Ring marks its shared script and engine read off a move and DS3 has none of (see <see cref="KeptOnStandIn"/>).</summary>
    private static readonly HashSet<int> ErMoveMarks = [30, 31, 32, 33, 34, 35, 36, 37, 38, 40, 41, 50, 51, 52, 53, 54, 55, 89, 98, 6992, 6993, 6995, 6996];

    /// <summary>Elden Ring's row for a DS3 mark, or null for an effect that is ported under its own new ID.</summary>
    public static int? ErId(int ds3Id) => Marks.TryGetValue(ds3Id, out var id) ? id : null;

    /// <summary>Whether a behaviour script reads the DS3 effect off a ported character: the shared one, or the rules in its own (<see cref="ScriptRules"/>).</summary>
    public static bool Read(int ds3Id) => Marks.ContainsKey(ds3Id) || ScriptRules.Names(ds3Id);

    /// <summary>Every DS3 mark (for the reports and self-tests).</summary>
    public static IEnumerable<int> All => Marks.Keys;

    /// <summary>
    /// The mark a ported critical window (DS3's 30) becomes on a move: a stance break's (87xx) is Elden Ring's 36, any
    /// other's (guard broken 84xx, parried 85xx) stays 30.
    /// </summary>
    public static int Window(int erId, long animId) =>
        erId == CriticalWindow && animId % ChrVariants.SectionStep is >= 8700 and < 8800 ? StanceBreakWindow : erId;

    /// <summary>
    /// Whether the template's own SpEffect on a move stays when that move plays a DS3 animation. On a move the DS3
    /// character has itself, none does: DS3's own come with it (super armour windows, counter-hit windows, buffs, marks for its
    /// AI). Up to PR #529 the template's stayed too, stretched to DS3's length, so an attack shrugged off hits, glowed or
    /// changed its owner's senses when the template's attack of that number does. A move DS3 has none of, filled with the
    /// nearest DS3 one, keeps what Elden Ring's rules want of it (the critical window of a broken guard).
    /// </summary>
    public static bool KeptOnStandIn(int erId) => ErMoveMarks.Contains(erId);
}
