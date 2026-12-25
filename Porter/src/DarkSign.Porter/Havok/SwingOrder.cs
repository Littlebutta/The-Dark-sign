using System.Text;

namespace DarkSign.Porter;

/// <summary>
/// Which attack follows which with a DS3 weapon. The player's script (c0000.hks) asks for an attack by its state, and the state
/// names an animation number of the weapon's section. Elden Ring asks for some that DS3 doesn't have, and those played the
/// Elden Ring template's own move with the template's damage in the middle of DS3's:
/// <list type="bullet">
/// <item><b>Light attacks four to six.</b> DS3 has three (its behaviour graph ends at AttackRightLight3) and goes on with the
/// second: 1, 2, 3, 2, 3. Elden Ring's script still holds that order for the DS3 paired attacks it no longer uses
/// (AttackBothLeft3 and AttackBothLight3 go to AttackBothLeft2). Elden Ring itself goes up to six by weapon class, so the fourth swing of a
/// DS3 straight sword was an Elden Ring one, and a class with three (colossal weapons) started over at the first.</item>
/// <item><b>The heavy attack out of a sprint.</b> DS3's is its leaping attack (<see cref="MovePairs"/>); a DS3 class without one
/// does its ordinary heavy attack.</item>
/// <item><b>The attack after a backstep.</b> DS3 does the one it has after a roll ("Step"). Its own backstep attack is a leftover:
/// four classes have the clip (030920), its attack numbers 550 and 590 have no row for any weapon.</item>
/// <item><b>A bow's next arrow.</b> DS3 draws every arrow the same way. Elden Ring has a move of its own for the ones after the
/// first (036011), so a DS3 bow changed to an Elden Ring bow's draw while the button was held.</item>
/// </list>
/// So the finished script asks for DS3's state wherever a ported moveset has DS3's move for it and not one for Elden Ring's.
/// Attacks DS3 has no key for stay Elden Ring's: jumping, from a crouch, the guard counter, and two weapons of a kind at once.
/// </summary>
public static class SwingOrder
{
    /// <summary>A state Elden Ring asks for and its animation, and the state DS3 plays there and its (Elden Ring) animation.</summary>
    private sealed record Change(string State, int Move, string Ds3State, int Ds3Move);

    private static readonly Change[] Changes =
    [
        new("W_AttackRightLight4", 30030, "W_AttackRightLight2", 30010),
        new("W_AttackBothLight4", 32030, "W_AttackBothLight2", 32010),
        new("W_AttackLeftHeavy4", 35030, "W_AttackLeftHeavy2", 35010),
        new("W_AttackDualLight4", 34030, "W_AttackDualLight2", 34010),
        new("W_AttackRightHeavyDash", 30210, "W_AttackRightHeavy1Start", 30500),
        new("W_AttackBothHeavyDash", 32210, "W_AttackBothHeavy1Start", 32500),
        new("W_AttackRightBackstep", 30400, "W_AttackRightLightStep", 30300),
        new("W_AttackBothBackstep", 32400, "W_AttackBothLightStep", 32300),
        new("W_AttackDualBackStep", 34400, "W_AttackDualRolling", 34300),
        new("W_AttackArrowRightStartContinue", 36011, "W_AttackArrowRightStart", 36010),
        new("W_AttackArrowLeftStartContinue", 36011, "W_AttackArrowLeftStart", 36010),
    ];

    /// <summary>
    /// Moves the two games name differently, so their selectors' names don't pair them (Elden Ring's number, DS3's). DS3 calls its
    /// leaping attack "HeavyKick" (030600: one hit 0.9 s in, attack number 30, which 91 weapon kinds have a row for; forward
    /// and the heavy attack, and out of a sprint). The four attacks from behind a shield carry a suffix in Elden Ring's names.
    /// </summary>
    internal static readonly (int Er, int Ds3)[] MovePairs =
    [
        (30210, 30600), (32210, 34600),
        (34300, 33900),
        (30901, 30051), (30902, 30052), (30903, 30053),
    ];

    /// <summary>DS3's leftover attacks after a backstep, which no DS3 weapon has an attack row for.</summary>
    internal static readonly int[] Leftovers = [30920, 34920];

    /// <summary>Adds the pairs the selectors' names don't give and takes out the leftovers.</summary>
    internal static void Pair(Dictionary<int, int> erToDs3, IReadOnlySet<int> erIds)
    {
        foreach (var (er, ds3) in MovePairs)
            if (erIds.Contains(er))
                erToDs3[er] = ds3;
        foreach (var er in erToDs3.Where(p => Leftovers.Contains(p.Value)).Select(p => p.Key).ToList())
            erToDs3.Remove(er);
    }

    /// <summary>The states to ask for instead, each with the movesets it goes for.</summary>
    /// <param name="ds3Moves">for each ported section, the (Elden Ring) numbers of the moves that are DS3's.</param>
    internal static List<(string State, string Ds3State, List<int> Sections)> Plan(IReadOnlyDictionary<int, IReadOnlySet<int>> ds3Moves) =>
        [.. Changes.Select(c => (c.State, c.Ds3State, ds3Moves.Where(m => m.Value.Contains(c.Ds3Move) && !m.Value.Contains(c.Move)).Select(m => m.Key).Order().ToList()))
            .Where(c => c.Item3.Count > 0)];

    /// <summary>
    /// The player's script with DS3's order for the ported movesets, added at its end: every attack goes out through
    /// ExecEventAllBody(state) or, where the legs can move on their own as with a bow, ExecEventHalfBlend(event, body), and
    /// GetAttackMaxNumber(hand) and GetDualAttackMaxNumber(hand) say how many swings a chain has; the script finds all four by name
    /// each time, so wrapping them there reaches every place that asks. 345 is the number the script itself asks a weapon's moveset
    /// (spAtkcategory) with.
    /// </summary>
    internal static string Patch(string hks, IReadOnlyDictionary<int, IReadOnlySet<int>> ds3Moves)
    {
        var plan = Plan(ds3Moves);
        if (plan.Count == 0)
            return hks;
        foreach (var name in new[] { "ExecEventAllBody", "ExecEventHalfBlend", "GetAttackMaxNumber", "GetDualAttackMaxNumber" })
            if (!hks.Contains($"function {name}(", StringComparison.Ordinal))
                throw new InvalidDataException($"c0000.hks has no {name}");
        var text = new StringBuilder(hks.TrimEnd()).Append("\n\n-- The Dark Sign: the order of DS3 weapons' attacks\nDarkSignSwings = {\n");
        foreach (var (state, ds3State, sections) in plan)
            text.Append($"    {state} = {{next = \"{ds3State}\", {string.Join(", ", sections.Select(s => $"[{s}] = true"))}}},\n");
        return text.Append(
            """
            }

            -- The attack DS3 has for this state with the weapon in this hand, or nil
            function DarkSignSwing(state, hand)
                local swing = DarkSignSwings[state]
                if swing ~= nil and swing[env(345, hand)] then
                    return swing.next
                end
                return nil
            end

            DarkSignAttackMaxNumber = GetAttackMaxNumber
            function GetAttackMaxNumber(hand)
                local number = DarkSignAttackMaxNumber(hand)
                if number > 1 and number < 4 and (DarkSignSwing("W_AttackRightLight4", hand) ~= nil
                    or DarkSignSwing("W_AttackBothLight4", hand) ~= nil or DarkSignSwing("W_AttackLeftHeavy4", hand) ~= nil) then
                    return 4
                end
                return number
            end

            DarkSignDualAttackMaxNumber = GetDualAttackMaxNumber
            function GetDualAttackMaxNumber(hand)
                local number = DarkSignDualAttackMaxNumber(hand)
                if number < 4 and DarkSignSwing("W_AttackDualLight4", hand) ~= nil then
                    return 4
                end
                return number
            end

            DarkSignExecEventAllBody = ExecEventAllBody
            function ExecEventAllBody(state)
                if DarkSignSwings[state] ~= nil then
                    local hand = HAND_RIGHT
                    if c_Style == HAND_LEFT_BOTH or state == "W_AttackLeftHeavy4" then
                        hand = HAND_LEFT
                    end
                    state = DarkSignSwing(state, hand) or state
                end
                DarkSignExecEventAllBody(state)
            end

            DarkSignExecEventHalfBlend = ExecEventHalfBlend
            function ExecEventHalfBlend(event, body)
                if event == Event_AttackArrowRightStartContinue and DarkSignSwing("W_AttackArrowRightStartContinue", HAND_RIGHT) ~= nil then
                    event = Event_AttackArrowRightStart
                elseif event == Event_AttackArrowLeftStartContinue and DarkSignSwing("W_AttackArrowLeftStartContinue", HAND_LEFT) ~= nil then
                    event = Event_AttackArrowLeftStart
                end
                DarkSignExecEventHalfBlend(event, body)
            end

            """.Replace("\r", "")).ToString();
    }

    /// <summary>One line for the build log.</summary>
    internal static string Summary(IReadOnlyDictionary<int, IReadOnlySet<int>> ds3Moves) =>
        $"moveset: order of attacks as in DS3 for {ds3Moves.Count} movesets: " + string.Join(", ", Plan(ds3Moves).Select(c => $"{c.State[2..]} is {c.Ds3State[2..]} in {c.Sections.Count}"))
        + $"; {ds3Moves.Values.Count(m => m.Contains(30210))} have DS3's leaping attack";

    /// <summary>arts-selftest: the pairs, the plan and the script text, without the game.</summary>
    internal static void Checks(Action<bool, string> check)
    {
        var pairs = new Dictionary<int, int> { [30400] = 30920, [32400] = 34920, [30300] = 30900 };
        Pair(pairs, new HashSet<int> { 30210, 32210, 30300, 30400, 32400 });
        check(pairs.Count == 3 && pairs[30210] == 30600 && pairs[32210] == 34600 && pairs[30300] == 30900,
            "order: the attack out of a sprint is DS3's leap, and DS3's leftover attack after a backstep isn't used");
        // One moveset with everything but a leap, one paired moveset with a leap, one with nothing of DS3's in its chains.
        var moves = new SortedDictionary<int, IReadOnlySet<int>>
        {
            [300] = new HashSet<int> { 30000, 30010, 30020, 30300, 30500, 32010, 35010 },
            [301] = new HashSet<int> { 30010, 30210, 30500, 34010, 34300 },
            [302] = new HashSet<int> { 30000 },
            [303] = new HashSet<int> { 36000, 36010, 36020 },
        };
        var plan = Plan(moves).ToDictionary(c => c.State, c => string.Join(" ", c.Sections));
        check(plan["W_AttackRightLight4"] == "300 301" && plan["W_AttackDualLight4"] == "301" && plan["W_AttackRightBackstep"] == "300",
            "order: a fourth swing is DS3's second wherever the moveset has that one");
        check(plan["W_AttackRightHeavyDash"] == "300", "order: out of a sprint a moveset without DS3's leap does its heavy attack, one with it leaps");
        check(plan["W_AttackArrowRightStartContinue"] == "303" && plan["W_AttackArrowLeftStartContinue"] == "303", "order: a DS3 bow draws its next arrow as it drew the first");
        const string hks = "function ExecEventAllBody(state)\nend\nfunction ExecEventHalfBlend(event, body)\nend\nfunction GetAttackMaxNumber(hand)\nend\nfunction GetDualAttackMaxNumber(hand)\nend\n";
        var text = Patch(hks, moves);
        // TRUE is no value yet while the script loads (it comes from another file), so the table must not use it.
        check(text.StartsWith(hks.TrimEnd(), StringComparison.Ordinal) && text.Contains("W_AttackRightHeavyDash = {next = \"W_AttackRightHeavy1Start\", [300] = true},")
              && !text.Contains("= TRUE") && text.Split("\nfunction ExecEventAllBody(").Length == 2 && text.IndexOf("DarkSignExecEventAllBody = ExecEventAllBody", StringComparison.Ordinal) > text.IndexOf("DarkSignSwings", StringComparison.Ordinal),
            "order: the script's own functions stay and are called from the added ones");
        check(Patch(hks, new Dictionary<int, IReadOnlySet<int>> { [302] = moves[302] }) == hks, "order: nothing to change, no change to the script");
        bool refused = false;
        try { Patch("function ExecEventAllBody(state)\nend\n", moves); } catch (InvalidDataException) { refused = true; }
        check(refused, "order: a script without these functions is refused and the build says so");
    }
}
