using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3 weapon arts kept in an animation section no weapon row names (the Storm Ruler's Storm King, 2026-12-01).
/// <para>
/// A DS3 weapon names its moveset section (wepmotionCategory) and, when its art has moves of its own, an art section
/// (spAtkCategory). The Storm Ruler names neither for its art (spAtkCategory 0, class a25), yet DS3 plays its own
/// moves: its SwordArtsParam ActionId (25) sends c0000.hks into its own states (StormStanceStart / Loop / End /
/// Light / Heavy and a charged "Full" tier), whose selectors ask for animations 388xx. No class section has those, so
/// the selector plays its only clip, a219_0388xx: a section nothing points at. Up to 1.0.863 the port looked only at
/// the two sections a weapon names, so the Storm Ruler did its class's plain Stance.
/// </para>
/// <para>
/// Such a section is found from the files alone: no weapon names it, it holds skill moves (36000-38999), and the
/// moves it doesn't own import one class section's moves (a219: 38800 plays a25's 36200, 38810 its 36210, 38820 its
/// 36215, 38830 its 36220, 38840 its 36230, 38850 its 36240). The imports tell what each move is (its role), and a
/// weapon of that class whose art nothing else explains takes the section as its own.
/// </para>
/// </summary>
public static partial class MovesetPort
{
    /// <param name="Roles">Class move ID -> the section's move that plays it (36200 -> 38800): the lowest ID first.</param>
    /// <param name="Skill">Every skill move of the section.</param>
    internal sealed record ArtVariant(int Section, int Class, IReadOnlyDictionary<int, int> Roles, List<int> Skill)
    {
        public bool Stance => Roles.ContainsKey(36200);
        public int Role(int id) => Roles.GetValueOrDefault(id, id);
    }

    /// <summary>A section's skill moves for <see cref="ArtVariants"/>: ID and the move it imports (section * 1,000,000 + ID, 0 for none).</summary>
    internal sealed record VariantMove(int Id, int Import);

    internal static bool IsSkillMove(int id) => id is >= 36000 and < 39000;

    /// <summary>
    /// The sections no weapon names whose skill moves import one class section's skill moves, by that class section.
    /// A class with two such sections gets none (nothing tells them apart); each case is a line in
    /// <paramref name="notes"/>.
    /// </summary>
    internal static Dictionary<int, ArtVariant> ArtVariants(IEnumerable<(int Section, IReadOnlyList<VariantMove> Moves)> sections, IReadOnlySet<int> named, List<string>? notes = null)
    {
        var found = new List<ArtVariant>();
        foreach (var (section, moves) in sections)
        {
            if (section <= 0 || named.Contains(section))
                continue;
            var skill = moves.Where(m => IsSkillMove(m.Id)).ToList();
            var imports = skill.Where(m => m.Import > 0 && m.Import / 1_000_000 != section && IsSkillMove(m.Import % 1_000_000)).ToList();
            var classes = imports.Select(m => m.Import / 1_000_000).Distinct().ToList();
            if (classes.Count != 1)
                continue;
            var roles = imports.GroupBy(m => m.Import % 1_000_000).ToDictionary(g => g.Key, g => g.Min(m => m.Id));
            found.Add(new ArtVariant(section, classes[0], roles, skill.Select(m => m.Id).Distinct().Order().ToList()));
        }
        var result = new Dictionary<int, ArtVariant>();
        foreach (var g in found.GroupBy(v => v.Class))
        {
            if (g.Count() == 1)
                result[g.Key] = g.First();
            else
                notes?.Add($"arts: DS3 sections {string.Join(", ", g.Select(v => $"a{v.Section}"))} no weapon names all play class a{g.Key}'s skill moves; none is taken (nothing tells them apart)");
        }
        return result;
    }

    /// <summary><see cref="ArtVariants"/> on DS3's player TAEs and weapon rows (every row: upgrades and infusions name sections too).</summary>
    internal static Dictionary<int, ArtVariant> ArtVariants(BND4 ds3Main, Func<int, TAE?> ds3Tae, PARAM ds3Weapons, List<string>? notes = null)
    {
        var named = ds3Weapons.Rows.SelectMany(r => new[] { Convert.ToInt32(r["spAtkCategory"].Value), Convert.ToInt32(r["wepmotionCategory"].Value) }).ToHashSet();
        var sections = ds3Main.Files.Select(f => ItemText.Leaf(f.Name)).Where(n => n.EndsWith(".tae", StringComparison.OrdinalIgnoreCase) && n.Length > 5)
            .Select(n => int.TryParse(n[1..^4], out var s) ? s : -1).Where(s => s > 0 && !named.Contains(s)).Distinct().Order().ToList();
        IEnumerable<(int, IReadOnlyList<VariantMove>)> Read()
        {
            foreach (int s in sections)
            {
                TAE? tae;
                try { tae = ds3Tae(s); }
                catch (Exception e) when (e is not OutOfMemoryException) { continue; } // DS3 ships a few empty .tae files
                if (tae is null)
                    continue;
                yield return (s, tae.Animations.Select(a => new VariantMove((int)a.ID,
                    a.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim i ? i.ImportFromAnimID : 0)).ToList());
            }
        }
        return ArtVariants(Read(), named, notes);
    }

    /// <summary>
    /// A DS3 stance that charges while held: what c0000.hks does for a SwordArtsParam ActionId beyond the plain
    /// stance. DS3's hks is compiled, so these come from the constants of its functions (read 2026-12-01):
    /// StormStanceStart / StormStanceLoop_Upper_onUpdate count g_StormStanceHoldTime and at 2500 go to
    /// StormStanceFullLoop; StormStanceFullStart / FullLoop_Upper_onUpdate send R1 and R2 to
    /// W_StormStanceFullLight/Heavy_NonBoss (38870 / 38880) unless the player has SpEffect 4510, then to
    /// W_StormStanceFullLight / Heavy (38845 / 38855). 4510 is put on the player by Yhorm's fight (m39_00 event
    /// 13905840), so the storm that fells him only comes out there. The effects (from the same constants, the
    /// rows read 2026-12-05): the start and the loop put on 100900 every frame (wind gathering on the blade, effect
    /// 440380 with its charging sound; 1 s, so it ends soon after the stance or the charge does); at 2500 ms the loop
    /// puts on 100910 (the charged blade's hum, effect 440382 with a looping sound, kept until the attack's 100930
    /// replaces it: same SpEffect category 162) and 100920 once (the burst when the charge completes, 440381, 3 s).
    /// Attempt 1 (PR #400) wore 100910 from the start of the stance: the charged hum played all through it.
    /// Light and heavy are the same move with the same bullets in both tiers (their events differ only in cancel
    /// flags), so one move each is ported.
    /// </summary>
    /// <param name="MarkedOffset">The charged attack with the marker, from the stance's light attack (38840 + 5).</param>
    /// <param name="PlainOffset">The charged attack without it (38840 + 30); its no-FP copy is the next ID.</param>
    /// <param name="ChargingSpEffect">Worn while charging (put on every frame until the hold is reached).</param>
    /// <param name="HeldSpEffect">Worn once charged, for as long as the stance is held (here put on every frame).</param>
    /// <param name="BurstSpEffect">Put on once, the moment the charge completes.</param>
    internal sealed record StanceCharge(int HoldMs, int MarkerSpEffect, int ChargingSpEffect, int HeldSpEffect, int BurstSpEffect, int MarkedOffset, int PlainOffset)
    {
        public IEnumerable<int> SpEffects => new[] { ChargingSpEffect, HeldSpEffect, BurstSpEffect }.Where(id => id > 0);
    }

    /// <summary>By DS3 SwordArtsParam ActionId: 25 is the Storm Ruler's Storm King, the only stance DS3's hks charges.</summary>
    internal static readonly Dictionary<int, StanceCharge> HksCharges = new()
    {
        [25] = new StanceCharge(2500, 4510, 100900, 100910, 100920, 5, 30),
    };

    /// <summary>A charged stance as built: the art, and the Elden Ring SpEffects the hks checks and puts on (0 for none).</summary>
    internal sealed record ChargedArt(int ArtId, int HoldMs, int Marker, int Charging, int Held, int Burst);

    /// <summary>How long an effect the hks puts on every frame lasts: Elden Ring's own such effects (19881-19887, the
    /// blade glow c0000.hks refreshes each frame) last 0.1 s, so they end a few frames after the hks stops.</summary>
    internal const float RefreshedEndurance = 0.1f;

    /// <summary>The charged attacks' Elden Ring states: with the marker Rellana's first chain move (animation 40010), without it the second (40020).</summary>
    internal const string ChargeMarkedState = "W_SwordArtsOneShotComboEnd_MesmerSowrdArts", ChargePlainState = "W_SwordArtsOneShotComboEnd_2";

    /// <summary>
    /// Adds the charged stances to the hks: a frame counter in Update (so a stance left and entered again starts
    /// counting anew), the hold counted in the stance's start and loop, and in the loop, once held long enough, R1 and
    /// R2 go to the charged attack's state instead of the stance attacks'. Throws when the hks lacks a place.
    /// </summary>
    internal static string PatchStanceCharges(string hks, IReadOnlyCollection<ChargedArt> charges)
    {
        if (charges.Count == 0)
            return hks;
        const string update = "function Update()", start = "function DrawStanceRightStart_Upper_onUpdate()", loop = "function DrawStanceRightLoop_Upper_onUpdate()",
            attack = "    if ArtsStanceCommonFunction(r1, r2,", stanceList = "function IsStanceArts(arts_id)";
        int Find(string what, int from = 0)
        {
            int at = hks.IndexOf(what, from, StringComparison.Ordinal);
            return at >= 0 ? at : throw new InvalidDataException($"c0000.hks has no '{what.Trim()}' for the charged stances");
        }
        void Insert(int at, string text) => hks = hks[..at] + text + hks[at..];
        int LineAfter(int at) => hks.IndexOf('\n', at) + 1;
        // The loop first (the latest in the file of the three function edits is found from its own start each time).
        int loopAt = Find(loop);
        Insert(Find(attack, loopAt),
            "    -- The Dark Sign: a DS3 stance that charges while held (Storm King)\n" +
            "    local ds_hold, ds_marker, ds_charging, ds_held, ds_burst = DarkSignStanceCharge(c_SwordArtsID)\n" +
            "    if ds_hold > 0 then\n" +
            "        if DarkSignStanceHeld() >= ds_hold then\n" +
            $"            local ds_attack = \"{ChargePlainState}\"\n" +
            "            if ds_marker > 0 and env(GetSpEffectID, ds_marker) == TRUE then\n" +
            $"                ds_attack = \"{ChargeMarkedState}\"\n" +
            "            end\n" +
            "            r1 = ds_attack\n            r2 = ds_attack\n            b1 = ds_attack\n            b2 = ds_attack\n" +
            // The combo states pick their animation by this (0: 40010 / 40020). A one-shot art sets it when it starts;
            // a stance doesn't, so it kept whatever the last one-shot art left (1 on a large weapon: 40220, which the
            // art has none of). Elden Ring sets it the same way for arts 313 / 273, whose R2 goes to ComboEnd_2.
            "            SetVariable(\"SwordArtsOneShotComboCategory\", 0)\n" +
            "            if ds_held > 0 then\n                act(AddSpEffect, ds_held)\n            end\n" +
            "            if ds_burst > 0 and darkSignStanceBurst == 0 then\n" +
            "                darkSignStanceBurst = 1\n                act(AddSpEffect, ds_burst)\n            end\n" +
            "        elseif ds_charging > 0 then\n            act(AddSpEffect, ds_charging)\n        end\n" +
            "    end\n");
        Insert(LineAfter(Find(start)),
            "    local ds_hold, ds_marker, ds_charging = DarkSignStanceCharge(c_SwordArtsID) -- The Dark Sign: the hold counts from the stance's start\n" +
            "    if ds_hold > 0 then\n        DarkSignStanceHeld()\n" +
            "        if ds_charging > 0 then\n            act(AddSpEffect, ds_charging)\n        end\n    end\n");
        Insert(LineAfter(Find(update)), "    darkSignFrame = darkSignFrame + 1 -- The Dark Sign: charged stances\n");
        var rows = string.Concat(charges.OrderBy(c => c.ArtId).Select(c =>
            $"    if arts_id == {c.ArtId} then\n        return {c.HoldMs}, {c.Marker}, {c.Charging}, {c.Held}, {c.Burst}\n    end\n"));
        Insert(Find(stanceList),
            "-- The Dark Sign: DS3 stances that charge while held (the Storm Ruler's Storm King): milliseconds to hold, the\n" +
            "-- SpEffect that picks the marked attack, the SpEffects worn while charging, while charged, and once when the\n" +
            "-- charge completes (0 = none)\n" +
            "darkSignFrame = 0\ndarkSignStanceFrame = -10\ndarkSignStanceHold = 0\ndarkSignStanceBurst = 0\n" +
            "function DarkSignStanceCharge(arts_id)\n" + rows + "    return 0, 0, 0, 0, 0\nend\n\n" +
            "function DarkSignStanceHeld()\n" +
            "    if darkSignFrame - darkSignStanceFrame > 3 then\n        darkSignStanceHold = 0\n        darkSignStanceBurst = 0\n    end\n" +
            "    darkSignStanceFrame = darkSignFrame\n" +
            "    darkSignStanceHold = darkSignStanceHold + env(ObtainedDT)\n" +
            "    return darkSignStanceHold\nend\n\n");
        return hks;
    }
}
