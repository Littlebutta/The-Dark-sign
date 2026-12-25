using System.Text;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Which moves DS3 plays for a spell. A spell's Magic row holds a kind of cast (refType, 0-50) and DS3's player script asks its
/// behaviour graph for a state by that kind's name ("QuickSlash", "Flamethrower"); the state names the animation. The kinds and
/// the animations are both counted from 0, but they are not the same numbers: Fireball is kind 5 and plays "FlameRadiation",
/// a000_040004.
/// <para>
/// Up to PR #676 the kind was taken for the animation's number. That is right for 11 of the 46 kinds the player's spells use. The
/// others played another spell's cast: Heal the lash of Fire Whip, Fireball the one of Power Within, Farron Dart the prayer of
/// Sacred Oath, Farron Flashsword the dart's, Soul Greatsword the stream of Fire Surge. Force and Chameleon played DS3's dragon transformation, which casts
/// nothing at all, and Fire Surge and Magic Weapon were "not found" and played an Elden Ring cast.
/// </para>
/// <para>
/// How the pairs were found (2026-12-25, without DS3's script, which only the game's own archives hold): the names of the graph's
/// states against the spells of each kind; the projectile slots a cast fires (TAE event 64) against the ones the spells fill (White
/// Dragon Breath fills only the second, which only ENBullet2 fires as well; Flame Fan the third and fourth, only Fan); and the
/// catalysts: the animations a pyromancy weapon has of its own (a257) are the ones this table gives to pyromancies, all 15 of
/// them, and a chime's (a185) those of miracles. Elden Ring's kind 23, Surge, O Flame!, is still DS3's 23, with Flamethrower's
/// three moves.
/// </para>
/// </summary>
internal static class Ds3Casts
{
    /// <summary>One move of a cast: Elden Ring's number for it and the DS3 animation it plays.</summary>
    /// <param name="Hold">the player waits in this move for the button to be let go (<see cref="Firing"/>).</param>
    /// <param name="Next">the mark that lets the same spell go on with its next swing out of this one, or 0.</param>
    internal sealed record Move(int Er, int Ds3, bool Hold = false, int Next = 0);

    /// <summary>What becomes of a cast while its button is held.</summary>
    private enum Held
    {
        /// <summary>Nothing: it fires when the launch is over.</summary>
        No,
        /// <summary>The player waits and fires when the button is let go (heals, Sacred Oath, Lightning Arrow).</summary>
        Waits,
        /// <summary>The same, and after one loop it is charged and fires more (Old Moonlight).</summary>
        Charges,
        /// <summary>The spell goes on until the button is let go (Fire Surge).</summary>
        Streams,
    }

    /// <param name="State">the name of DS3's states for it.</param>
    /// <param name="Animation">the number of its animations: launch 040000, fire 040300, held 040100 + this.</param>
    /// <param name="Template">Elden Ring's kind of cast that is held the same way, for what DS3's moves don't say.</param>
    private sealed record Kind(string State, int Animation, Held Held = Held.No, int Template = 0);

    /// <summary>DS3's Magic.refType and what it plays. 4, 7, 14, 16 and 21 are on no spell a player can have.</summary>
    private static readonly Dictionary<int, Kind> Kinds = new()
    {
        [0] = new("ENBullet", 0),                 // Soul Arrow, Homing Soulmass, Crystal Hail
        [1] = new("WeaponEnchant", 1),            // Magic Weapon, Carthus Flame Arc
        [2] = new("SelfEnchant", 2),              // Hidden Body, Repair, Spook
        [3] = new("Pray", 3),                     // Homeward
        [5] = new("FlameRadiation", 4),           // Fireball, Dark Orb
        [6] = new("SelfEnchantFlame", 5),         // Power Within, Iron Flesh
        [8] = new("FireNear", 7),                 // Combustion, Black Flame
        [9] = new("Cloud", 8),                    // Poison Mist, Boulder Heave
        [10] = new("Spark", 9),                   // Firestorm, Chaos Storm
        [11] = new("Charm", 10),                  // Rapport
        [12] = new("Impact", 22),                 // Force: out of the middle of the back like Wrath of the Gods, not off the hand
        [13] = new("Chameleon", 11),              // Chameleon
        [15] = new("WeaponEnchant2", 14),         // Lightning Blade, Darkmoon Blade
        [17] = new("ShieldEnchant", 16),          // Magic Shield
        [18] = new("Force", 17),                  // Emit Force, Projected Heal
        [19] = new("Thunder", 18),                // Lightning Spear, Sunlight Spear
        [20] = new("Environment", 19),            // Cast Light
        [22] = new("ENBullet2", 24),              // Heavy Soul Arrow, White Dragon Breath
        [23] = new("Flamethrower", 25, Held.Streams, 23), // Fire Surge
        [24] = new("Whip", 26),                   // Fire Whip
        [25] = new("Slash", 27),                  // Soul Greatsword
        [26] = new("PrayHold", 3, Held.Waits, 34),        // Heal, Great Heal, Bountiful Sunlight
        [27] = new("PrayStand", 28),              // Heal Aid, Tears of Denial, Magic Barrier
        [28] = new("AOEPrayHold", 29, Held.Waits, 34),    // Sacred Oath
        [29] = new("QuickENBullet", 30),          // Farron Dart
        [30] = new("QuickSlash", 31),             // Farron Flashsword
        [31] = new("BeamCannon", 40),             // Soul Stream
        [32] = new("FlameBackHand", 32),          // Profaned Flame
        [33] = new("FlameGrab", 33),              // Sacred Flame
        [34] = new("Crush", 34),                  // Lightning Stake
        [35] = new("MiracleRadiation", 35),       // Gnaw, Dorhys' Gnawing
        [36] = new("LightningRod", 36),           // Lightning Storm
        [37] = new("Chop", 37),                   // Dark Edge
        [38] = new("Trap", 38),                   // Warmth
        [39] = new("Wrath", 39),                  // Wrath of the Gods
        [40] = new("MachineGun", 41),             // Farron Hail, Snap Freeze
        [41] = new("StrongENBullet", 42),         // Soul Spear, Affinity
        [42] = new("FastSpark", 43),              // Black Serpent
        [43] = new("FastFlameRadiation", 44),     // Chaos Bed Vestiges
        [44] = new("Scythe", 45),                 // Lifehunt Scythe
        [45] = new("HolySpark", 46),              // Divine Pillars of Light
        [46] = new("Spit", 47, Held.Charges, 5),  // Old Moonlight
        [47] = new("Bit", 48),                    // Floating Chaos
        [48] = new("Chakram", 49),                // Way of White Corona
        [49] = new("Bow", 50, Held.Waits, 34),    // Lightning Arrow
        [50] = new("Fan", 51),                    // Flame Fan
    };

    private const int QuickBullet = 29, QuickSlash = 30, Combo = 50;

    /// <summary>The casts that lay something on the weapon in the right hand; Elden Ring refuses them while that weapon is put away.</summary>
    private static readonly int[] WeaponEnchants = [1, 15];

    /// <summary>
    /// Elden Ring's mark for the part of a cast in which letting go of the button ends it ("Magic - Is Firing"): the script goes
    /// from the fire move (45010) to its end (45011), and at the end of the clip into the loop (45012) if the button is still down.
    /// </summary>
    internal const int Firing = 100610;

    /// <summary>Elden Ring's marks for casting the same spell again as its second or third swing, right hand and left.</summary>
    private const int RightSecond = 100600, RightThird = 100601, LeftSecond = 100605, LeftThird = 100606;

    /// <summary>
    /// DS3's marks for the same ("[HKS] Cast Magic": 100620 to 100640 right, 100650 to 100670 left), which mean how a weapon is held
    /// to Elden Ring's script. Their times are what counts: the first swing's lasts 1.30 s.
    /// </summary>
    internal static bool IsDs3ComboMark(TAE.Event e) => e.Type is 66 or 67 && Id(e) is >= 100620 and <= 100670;

    private static int Id(TAE.Event e) => e.GetParameterBytes(false) is { Length: >= 4 } b ? BitConverter.ToInt32(b, 0) : 0;

    /// <summary>The name DS3 has for a kind of cast, for the log.</summary>
    internal static string Name(int castType) => Kinds.TryGetValue(castType, out var kind) ? kind.State : "unknown";

    /// <summary>The section of Elden Ring's own cast that is held like this one, or null for an ordinary cast.</summary>
    internal static int? TemplateSection(int castType) => Kinds.TryGetValue(castType, out var kind) && kind.Template > 0 ? 400 + kind.Template : null;

    /// <summary>The kinds of cast whose moves are alike but for the holding: the first can do the second's when there is no number left for it.</summary>
    internal static readonly (int Spare, int Same)[] Alike = [(3, 26)];

    /// <summary>
    /// The moves a kind of cast needs, with the hand they are for: first the launch, then the rest. Empty for a kind DS3 gives no
    /// spell of the player.
    /// </summary>
    internal static IReadOnlyList<(bool Left, Move Move)> Moves(int castType)
    {
        if (!Kinds.TryGetValue(castType, out var kind))
            return [];
        var moves = new List<(bool, Move)>();
        foreach (var left in new[] { false, true })
        {
            // DS3's left-hand casts are 2,000 above the right-hand ones, Elden Ring's 100.
            void Add(int er, int ds3, bool hold = false, int next = 0) =>
                moves.Add((left, new Move(er + (left ? 100 : 0), ds3 + (left ? 2000 : 0), hold, next)));
            // Laid on the weapon from the right hand: DS3's own graph plays Soul Arrow's cast for "WeaponEnchantRight". Its
            // WeaponEnchant2Right names a leftover (a000_040314: it casts nothing and takes no input), so that does the same.
            int n = !left && WeaponEnchants.Contains(castType) ? 0 : kind.Animation;
            Add(45000, 40000 + n);
            switch (kind.Held)
            {
                case Held.No:
                    Add(45010, 40300 + n, next: castType == Combo ? left ? LeftSecond : RightSecond : 0);
                    break;
                case Held.Waits:
                    Add(45010, 40100 + n, hold: true);
                    Add(45011, 40300 + n);
                    Add(45012, 40100 + n);
                    break;
                case Held.Charges:
                    // One loop (2.67 s) charges it; the script fires 45021 out of the loop after that for a spell that has one.
                    Add(45010, 40100 + n, hold: true);
                    Add(45011, 40300 + n);
                    Add(45012, 40200 + n);
                    Add(45021, 40400 + n);
                    break;
                case Held.Streams:
                    // No mark: a tap still gives one breath of fire, as Elden Ring's own does.
                    Add(45010, 40300 + n);
                    Add(45011, 40600 + n);
                    Add(45012, 40300 + n);
                    break;
            }
            if (castType is QuickBullet or QuickSlash)
            {
                // Straight out of a sprint, a roll, a backstep (DS3 has none of its own) and a swing that ended on either foot.
                int quick = castType == QuickBullet ? 45000 : 45100;
                Add(45040, quick + 50);
                Add(45045, quick + 40);
                Add(45050, quick + 40);
                Add(45013, quick);
                Add(45014, quick + 20);
            }
            if (castType == Combo)
            {
                // The second and third swing (a000_048100 and 048200, 049100 and 049200 with the left hand), and the second again.
                int ds3 = left ? 47100 : 48100;
                Add(45020, ds3, next: left ? LeftThird : RightThird);
                Add(45030, ds3 + 100, next: left ? LeftSecond : RightSecond);
            }
        }
        return moves;
    }

    /// <summary>
    /// The marks a finished move gets for Elden Ring's script (type 66): the whole of a held move can be let go of, and a swing goes on
    /// to the next one for as long as DS3's own mark lasts.
    /// </summary>
    internal static IEnumerable<(int Effect, float Start, float End)> Marks(Move move, IEnumerable<TAE.Event> ds3Events, float duration)
    {
        if (move.Hold)
            yield return (Firing, 0, Math.Max(duration, 0.1f));
        if (move.Next > 0 && ds3Events.FirstOrDefault(IsDs3ComboMark) is { } mark)
            yield return (move.Next, mark.StartTime, mark.EndTime);
    }

    /// <summary>
    /// The player's script with what it asks by the number of a cast: which spells can be cast straight out of a roll or a swing, which
    /// one fires more after its first loop, and which are laid on the weapon in the right hand. Elden Ring knows its own kinds of
    /// cast by number; the ported ones have numbers of their own. The rest (loops, second swings) it finds by the animations.
    /// </summary>
    /// <param name="built">DS3's kinds of cast and Elden Ring's number for each.</param>
    internal static string Patch(string hks, IReadOnlyDictionary<int, int> built)
    {
        string Set(IEnumerable<int> kinds) => "{" + string.Join(", ", kinds.Where(built.ContainsKey).Select(k => $"[{built[k]}] = true")) + "}";
        foreach (var name in new[] { "IsQuickMagic", "IsWeaponEnchantMagic", "MagicLoopRight_Upper_onUpdate", "MagicLoopLeft_Upper_onUpdate" })
            if (!hks.Contains($"function {name}(", StringComparison.Ordinal))
                throw new InvalidDataException($"c0000.hks has no {name}");
        var text = new StringBuilder(hks.TrimEnd()).Append("\n\n-- The Dark Sign: DS3's kinds of cast\n");
        text.Append($"DarkSignQuickMagic = {Set([QuickBullet, QuickSlash])}\n");
        text.Append($"DarkSignChargedMagic = {Set(Kinds.Where(k => k.Value.Held == Held.Charges).Select(k => k.Key))}\n");
        text.Append($"DarkSignEnchantMagic = {Set(WeaponEnchants)}\n");
        // 227 is the number the script itself asks for the kind of the spell being cast with.
        return text.Append(
            """

            DarkSignIsQuickMagic = IsQuickMagic
            function IsQuickMagic()
                if DarkSignQuickMagic[env(227)] then
                    return TRUE
                end
                return DarkSignIsQuickMagic()
            end

            DarkSignIsWeaponEnchantMagic = IsWeaponEnchantMagic
            function IsWeaponEnchantMagic()
                if DarkSignEnchantMagic[env(227)] then
                    return TRUE
                end
                return DarkSignIsWeaponEnchantMagic()
            end

            -- Elden Ring has one kind of cast that ends its loop with the charged shot
            function DarkSignMagicLoop(update)
                local kind = MAGIC_REQUEST_EX_LARGE_ARROW
                if DarkSignChargedMagic[env(227)] then
                    MAGIC_REQUEST_EX_LARGE_ARROW = env(227)
                end
                update()
                MAGIC_REQUEST_EX_LARGE_ARROW = kind
            end

            DarkSignMagicLoopRight = MagicLoopRight_Upper_onUpdate
            function MagicLoopRight_Upper_onUpdate()
                DarkSignMagicLoop(DarkSignMagicLoopRight)
            end

            DarkSignMagicLoopLeft = MagicLoopLeft_Upper_onUpdate
            function MagicLoopLeft_Upper_onUpdate()
                DarkSignMagicLoop(DarkSignMagicLoopLeft)
            end

            """.Replace("\r", "")).ToString();
    }

    /// <summary>Offline checks: the pairs that show the shift between the two numbers, held casts, chains and the script's additions.</summary>
    internal static void Checks(Action<bool, string> check)
    {
        int[] Plays(int kind, bool left = false) => [.. Moves(kind).Where(m => m.Left == left).Select(m => m.Move.Ds3)];
        check(Plays(0).SequenceEqual([40000, 40300]) && Plays(5).SequenceEqual([40004, 40304]) && Plays(25, left: true).SequenceEqual([42027, 42327])
              && Plays(12).SequenceEqual([40022, 40322]) && Plays(40).SequenceEqual([40041, 40341]),
            "casts: Soul Arrow, Fireball, Soul Greatsword (left hand), Force and Farron Hail play their own DS3 animations");
        check(Plays(1).SequenceEqual([40000, 40300]) && Plays(1, left: true).SequenceEqual([42001, 42301]) && Plays(15).SequenceEqual([40000, 40300]) && Plays(15, left: true).SequenceEqual([42014, 42314]),
            "casts: a weapon spell from the right hand plays Soul Arrow's cast, as in DS3, from the left its own");
        var heal = Moves(26).Where(m => !m.Left).ToDictionary(m => m.Move.Er, m => m.Move);
        check(heal[45010] is { Ds3: 40103, Hold: true } && heal[45011].Ds3 == 40303 && heal[45012].Ds3 == 40103 && !heal.ContainsKey(45021) && Moves(3).Count == 4,
            "casts: a heal waits for the button (Homeward, the same prayer, doesn't)");
        var moonlight = Moves(46).Where(m => m.Left).ToDictionary(m => m.Move.Er, m => m.Move);
        check(moonlight[45110] is { Ds3: 42147, Hold: true } && moonlight[45111].Ds3 == 42347 && moonlight[45112].Ds3 == 42247 && moonlight[45121].Ds3 == 42447,
            "casts: Old Moonlight charges and has a stronger swing for it");
        check(Moves(23).Where(m => !m.Left).Select(m => (m.Move.Er, m.Move.Ds3, m.Move.Hold)).SequenceEqual([(45000, 40025, false), (45010, 40325, false), (45011, 40625, false), (45012, 40325, false)]),
            "casts: Fire Surge burns until the button is let go");
        check(Moves(29).Any(m => m.Move is { Er: 45040, Ds3: 45050 }) && Moves(30).Any(m => m.Move is { Er: 45145, Ds3: 47140 }) && Moves(41).All(m => m.Move.Er is 45000 or 45010 or 45100 or 45110),
            "casts: Farron Dart and Farron Flashsword have their quick moves, Soul Spear none");
        check(Moves(50).Where(m => m.Move.Ds3 is 48100 or 48200 or 49100 or 49200).Select(m => (m.Move.Er, m.Move.Next)).SequenceEqual([(45020, RightThird), (45030, RightSecond), (45120, LeftThird), (45130, LeftSecond)]),
            "casts: Flame Fan's second and third swing");
        static TAE.Event Mark(int id) => new(0f, 1.3f, 67, 0, [.. BitConverter.GetBytes(id), 0, 0, 0, 0], false);
        check(Marks(new(45010, 40351, Next: RightSecond), [Mark(100620)], 2.3f).SequenceEqual([(RightSecond, 0f, 1.3f)]) && Marks(new(45010, 40103, Hold: true), [], 2f).SequenceEqual([(Firing, 0f, 2f)])
              && IsDs3ComboMark(Mark(100660)) && !IsDs3ComboMark(Mark(100600)),
            "casts: a chain's mark lasts as long as DS3's, a wait's the whole move");
        check(Kinds.Values.Select(k => k.State).Distinct().Count() == Kinds.Count && Kinds.Where(k => k.Value.Animation != 3).Select(k => k.Value.Animation).Distinct().Count() == Kinds.Count - 2,
            "casts: no two kinds play the same animations but the two prayers");
        const string script = "function IsQuickMagic()\nend\nfunction IsWeaponEnchantMagic()\nend\nfunction MagicLoopRight_Upper_onUpdate()\nend\nfunction MagicLoopLeft_Upper_onUpdate()\nend\n";
        var patched = Patch(script, new Dictionary<int, int> { [29] = 170, [30] = 171, [46] = 180, [1] = 165, [0] = 163 });
        check(patched.StartsWith(script.TrimEnd(), StringComparison.Ordinal) && patched.Contains("DarkSignQuickMagic = {[170] = true, [171] = true}") && patched.Contains("DarkSignChargedMagic = {[180] = true}")
              && patched.Contains("DarkSignEnchantMagic = {[165] = true}"), "casts: the script's additions name the numbers this build gave");
    }
}
