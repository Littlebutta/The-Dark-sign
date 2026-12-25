using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Co-op wave survival: the waves as characters placed in the arena's own map, switched on by events, instead of the
/// test menu's debug spawns (which only the host's game sees: Elden Ring's debug character creator is local, so a
/// Seamless Co-op partner fought nothing). Map-placed enemies are the game's own, synced to every player like any
/// other enemy of the map.
/// <para>Per arena with a wave point (<see cref="BossArenas.Arena.WavePointEntity"/>) the porter places, in the slot's
/// MSB, <see cref="Regular"/> copies of the map's own ordinary DS3 enemies (weakest kinds in the first slots, the
/// strongest last) and <see cref="Bosses"/> copies of the map's bosses on a ring around the boss's spot, all in one
/// entity group, plus a ready circle (<see cref="ReadyRadius"/> m) at the arena's grace (a ported DS3 bonfire within the
/// arena) or a few metres in front of the arrival point.</para>
/// <para>One event per arena in common.emevd (<see cref="FlowEventId"/>) runs the waves from saved flags, so it picks
/// up again after every load:</para>
/// <list type="bullet">
/// <item>Break (<see cref="Fighting"/> off): every roster character is switched off. The next wave begins when every
/// player of the session stands in the ready circle at once (IF All Players In/Outside Area, 3[07]), or when the test
/// menu's Ready asks (<see cref="ReadyRequest"/>), or when another player's game began it (<see cref="StartWave"/>, set
/// with Set Network-Connected Event Flag, 2003[69], so it reaches every player).</item>
/// <item>Begin: the wave number (<see cref="WaveValue"/>, an event value) goes up by one, Bonfire-like Recovery
/// refills everyone, and Trigger Area Reload (2003[70]) brings back every character the last wave killed, as resting
/// at a grace does.</item>
/// <item>Fight (<see cref="Fighting"/> on): slot k of the ordinary ones is on from wave <see cref="Threshold"/>(k)
/// (3, 4, 5, 7, 9, ... 16 at once); boss slot j on every <see cref="BossEvery"/>-th wave from wave
/// <see cref="BossEvery"/>·(j+1), and on every wave past <see cref="BossWavesListed"/>. The slots off this wave stay
/// switched off. The wave ends when every slot switched on is dead (or after <see cref="FightLimitSeconds"/>, for
/// one stuck out of reach); the event turns <see cref="Fighting"/> off and starts over in the break.</item>
/// </list>
/// <para>A DS3 boss brings its fight's own scripts and partners (<see cref="BossKits"/>): the partners stand in the
/// roster too (<see cref="FirstPartnerLocal"/> and up) and stay off until the kit wants them, and the wave waits for the
/// end of the fight as DS3 has it instead of the boss's own death.</para>
/// The test menu (TestMenu waves.c) reads the same flags for its HUD, the runes each cleared wave gives, the
/// vendors and their shop (darksign_bosses.tsv columns 10-16).
/// </summary>
public static class WaveRosters
{
    public const int Regular = 16, Bosses = 3;
    /// <summary>Kinds of ordinary enemy at most per arena (spread over the HP range of the map's enemies).</summary>
    public const int MaxKinds = 8;
    public const int BossEvery = 5, BossWavesListed = 60;
    public const float FightLimitSeconds = 360f;
    /// <summary>The same with a boss out that runs its DS3 fight, which has stages (Friede has three).</summary>
    public const float KitFightLimitSeconds = 900f;
    public const float ReadyRadius = 3.5f, ReadyHeight = 5f;
    /// <summary>How far from the boss's spot a bonfire may stand to hold the ready circle.</summary>
    public const float GraceReach = 30f;

    /// <summary>DS3's bonfire swords: entity local 1950-1969 (<see cref="Bonfires.AssetNumber"/>).</summary>
    public static List<Vector3> BonfirePositions(MSB3 ds3Msb, MapId ds3) =>
        ds3Msb.Parts.Objects.Where(o => o.EntityID - ds3.Ds3EntityBase is >= Bonfires.AssetNumber and < Bonfires.AssetNumber + 20)
            .Select(o => o.Position).ToList();

    /// <summary>
    /// Slot entity numbers in each slot map (local): characters, then one group and one ready circle per arena. The
    /// group's is one Elden Ring takes for a group (<see cref="EntityGroups"/>); up to 2026-12-24 it was 9860 and up, and
    /// no line that named the roster's group did anything.
    /// </summary>
    public const int FirstLocal = 9800, LastLocal = 9859, FirstGroupLocal = EntityGroups.FirstWave, LastGroupLocal = EntityGroups.LastWave, FirstReadyLocal = 9880, MaxPerMap = 20;

    /// <summary>The partners the arenas' bosses bring (<see cref="BossKits"/>), all arenas of a map together.</summary>
    public const int FirstPartnerLocal = 9860, LastPartnerLocal = 9879;

    /// <summary>Every roster character's number, partners included.</summary>
    public static bool IsRosterLocal(long local) => local is >= FirstLocal and <= LastLocal or >= FirstPartnerLocal and <= LastPartnerLocal;

    /// <summary>Where the groups were numbered up to 2026-12-24, for lines of an earlier build.</summary>
    private const int OldGroupLocal = 9860;

    // ---- Flags: the saved range 4000-4999 of the run's block (JortPob's layout), so a load keeps the run's state.
    /// <summary>On while arena i runs co-op waves (the wave warp turns it on, any other arena warp all of them off).</summary>
    public static uint ActiveFlag(int index) => RunEvents.FlagBlock + 4000 + (uint)index;
    public static readonly uint FirstActiveFlag = ActiveFlag(0), LastActiveFlag = ActiveFlag(BossArenas.MaxFights - 1);
    /// <summary>The wave number, an 8-bit event value (flags 4100-4107).</summary>
    public const uint WaveValue = RunEvents.FlagBlock + 4100;
    public const int WaveBits = 8;
    public const uint Fighting = RunEvents.FlagBlock + 4110;
    /// <summary>Set by any player's game when it begins a wave, through Set Network-Connected Event Flag.</summary>
    public const uint StartWave = RunEvents.FlagBlock + 4111;
    /// <summary>The test menu's Ready (vendor window or F1): begins the wave without the ready circle.</summary>
    public const uint ReadyRequest = RunEvents.FlagBlock + 4112;
    /// <summary>On while a run moves to its next arena (Devin 2026-12-10: "every 5 waves have it take you to another
    /// arena"): the next arena's warp keeps the wave count instead of clearing it.</summary>
    public const uint ContinueRun = RunEvents.FlagBlock + 4113;
    /// <summary>Waves fought in the current arena, a 3-bit event value (flags 4130-4132), cleared by every wave warp.</summary>
    public const uint ArenaWaves = RunEvents.FlagBlock + 4130;
    public const int ArenaWaveBits = 3;
    /// <summary>A run moves on after this many waves in one arena.</summary>
    public const int MoveEvery = 5;

    public static uint FlowEventId(int index) => RunEvents.FlagBlock + 3200 + (uint)index;
    public static bool IsFlowEvent(long id) => id >= RunEvents.FlagBlock + 3200 && id < RunEvents.FlagBlock + 3200 + BossArenas.MaxFights;

    // ---- Difficulty (Devin 2026-12-09: "add different difficulty options to the wave survival mode that increase
    // difficulty accordingly"). The test menu turns one flag on for the run (none = Normal); the host's game passes its
    // flags to every player (Set Network-Connected Event Flag) at each break, so everyone fights the host's difficulty.
    public enum Difficulty { Easy = 0, Normal = 1, Hard = 2, Nightmare = 3 }
    public static readonly Difficulty[] Difficulties = [Difficulty.Easy, Difficulty.Normal, Difficulty.Hard, Difficulty.Nightmare];
    public const uint EasyFlag = RunEvents.FlagBlock + 4120, HardFlag = RunEvents.FlagBlock + 4121, NightmareFlag = RunEvents.FlagBlock + 4122;
    public static uint DifficultyFlag(Difficulty d) => d switch { Difficulty.Easy => EasyFlag, Difficulty.Hard => HardFlag, Difficulty.Nightmare => NightmareFlag, _ => 0 };

    /// <summary>
    /// The SpEffect every roster character of a difficulty wears (0: none, Normal): damage it takes from players
    /// (defPlayerDmgCorrectRate, so its health bar starts full: a max-HP rate set on a living character leaves it part
    /// empty) and damage it deals to players (atkPlayerDmgCorrectRate).
    /// </summary>
    public static int DifficultyEffect(Difficulty d) => d switch
    {
        Difficulty.Easy => FirstDifficultyEffect, Difficulty.Hard => FirstDifficultyEffect + 1, Difficulty.Nightmare => FirstDifficultyEffect + 2, _ => 0,
    };
    public const int FirstDifficultyEffect = 39_294_120;
    public static (float TakenFromPlayers, float DealtToPlayers) DifficultyRates(Difficulty d) => d switch
    {
        Difficulty.Easy => (1.4f, 0.7f),
        Difficulty.Hard => (0.7f, 1.3f),
        Difficulty.Nightmare => (0.5f, 1.6f),
        _ => (1f, 1f),
    };

    /// <summary>How many ordinary enemies wave w (1-based) holds at a difficulty, at most <see cref="Regular"/>. A gentle
    /// ramp (Devin 2026-12-10: "the first wave spawned is crazy hard, it needs to ramp gradually adding units"): Easy
    /// 1 + w/3 + w²/40, Normal 1 + w/2 + w²/24 (1, 2, 2, 3, 4, 5, 6, 7 ...), Hard 2 + w/2 + w²/16, Nightmare 2 + w + w²/10.</summary>
    public static int WaveSize(int wave, Difficulty d = Difficulty.Normal) => Math.Min(Regular, d switch
    {
        Difficulty.Easy => 1 + wave / 3 + wave * wave / 40,
        Difficulty.Hard => 2 + wave / 2 + wave * wave / 16,
        Difficulty.Nightmare => 2 + wave + wave * wave / 10,
        _ => 1 + wave / 2 + wave * wave / 24,
    });

    // ---- Toughness by wave (Devin 2026-12-10: "increasing their difficulty"): stacked SpEffects on the roster group at
    // each fight. Early waves soften the enemies (they take more damage, deal less), wave 10-14 is the game's own, later
    // waves harden them. Each step is its own SpEffect, on while the wave is at most (or at least) its bound, so the
    // product of those on is the wave's total; they multiply with the difficulty's.
    /// <summary>(last wave, total rates) of the softening steps, highest bound first, and (first wave, total rates) of the hardening ones, lowest first.</summary>
    public static readonly (int Wave, float Taken, float Dealt)[] SoftSteps = [(9, 1.2f, 0.8f), (6, 1.45f, 0.6f), (3, 1.8f, 0.45f)];
    public static readonly (int Wave, float Taken, float Dealt)[] HardSteps = [(15, 0.85f, 1.15f), (20, 0.7f, 1.3f), (30, 0.55f, 1.5f)];
    public const int FirstToughnessEffect = 39_294_130;
    /// <summary>Step i's SpEffect: softening 0-2, hardening 3-5.</summary>
    public static int ToughnessEffect(int step) => FirstToughnessEffect + step;

    /// <summary>The rates of each step's own SpEffect (the ratio to the step before), so the ones on multiply to the totals.</summary>
    public static IEnumerable<(int Effect, float Taken, float Dealt, string Name)> ToughnessRows()
    {
        (float T, float D) before = (1, 1);
        for (int i = 0; i < SoftSteps.Length; i++)
        {
            var (w, t, d) = SoftSteps[i];
            yield return (ToughnessEffect(i), t / before.T, d / before.D, $"waves up to {w}");
            before = (t, d);
        }
        before = (1, 1);
        for (int i = 0; i < HardSteps.Length; i++)
        {
            var (w, t, d) = HardSteps[i];
            yield return (ToughnessEffect(SoftSteps.Length + i), t / before.T, d / before.D, $"waves from {w}");
            before = (t, d);
        }
    }

    /// <summary>The total (taken, dealt) rates at wave w (for the docs and checks).</summary>
    public static (float Taken, float Dealt) Toughness(int wave)
    {
        var soft = SoftSteps.LastOrDefault(s => wave <= s.Wave);
        if (soft.Wave > 0)
            return (soft.Taken, soft.Dealt);
        var hard = HardSteps.LastOrDefault(s => wave >= s.Wave);
        return hard.Wave > 0 ? (hard.Taken, hard.Dealt) : (1f, 1f);
    }

    /// <summary>A boss wave every N waves: Easy and Normal 5, Hard 4, Nightmare 3.</summary>
    public static int BossEveryAt(Difficulty d) => d switch { Difficulty.Hard => 4, Difficulty.Nightmare => 3, _ => BossEvery };

    /// <summary>The first wave ordinary slot k is on in (WaveSize(w) &gt; k).</summary>
    public static int Threshold(int slot, Difficulty d = Difficulty.Normal)
    {
        for (int w = 1; w < 256; w++)
            if (WaveSize(w, d) > slot)
                return w;
        return 255;
    }

    /// <summary>The waves up to <see cref="BossWavesListed"/> boss slot j is on in.</summary>
    public static IEnumerable<int> BossWaves(int slot, Difficulty d = Difficulty.Normal)
    {
        int every = BossEveryAt(d);
        for (int w = every * (slot + 1); w <= BossWavesListed; w += every)
            yield return w;
    }

    /// <summary>
    /// Adds the difficulty SpEffects to Elden Ring's SpEffectParam (ours from an earlier run replaced; a row of the
    /// game's own at one of the IDs is an error, not overwritten). Every other field has the value most of Elden Ring's
    /// rows have (rates 1; a new row is all zeros, also in the damage its wearer takes and deals); the effect lasts until
    /// the character is unloaded and applies to whoever an event gives it.
    /// </summary>
    public static string AddDifficultyEffects(PARAM spEffect)
    {
        var made = new List<string>();
        var rows = Difficulties.Where(d => DifficultyEffect(d) > 0).Select(d => (Id: DifficultyEffect(d), Name: d.ToString(), Rates: DifficultyRates(d)))
            .Concat(ToughnessRows().Select(t => (Id: t.Effect, Name: t.Name, Rates: (t.Taken, t.Dealt))))
            .Select(r => (r.Id, r.Name, r.Rates, More: (IReadOnlyList<(string Field, object Value)>)[]))
            .Concat(WaveStrength.Rows().Select(t => (Id: t.Effect, Name: t.Name, Rates: (t.Taken, t.Dealt), More: (IReadOnlyList<(string Field, object Value)>)[("haveSoulRate", t.Souls)])))
            .Append((WaveHunt.Effect, "comes for you", (1f, 1f), WaveHunt.Fields));
        var usual = ParamDefaults.Common(spEffect, r => r.ID < SpEffectPort.FirstNewId);
        foreach (var (id, label, (taken, dealt), more) in rows)
        {
            if (spEffect[id] is { } old && !(old.Name ?? "").StartsWith("[Wave survival]", StringComparison.Ordinal))
                throw new InvalidDataException($"SpEffectParam already has a row {id} ({old.Name})");
            spEffect.Rows.RemoveAll(r => r.ID == id);
            var row = new PARAM.Row(id, $"[Wave survival] {label}", spEffect.AppliedParamdef);
            void Set(string field, object value)
            {
                var cell = row.Cells.FirstOrDefault(c => c.Def.InternalName == field) ?? throw new InvalidDataException($"SpEffectParam has no field {field}");
                cell.Value = Convert.ChangeType(value, cell.Value!.GetType());
            }
            ParamDefaults.Fill(row, usual);
            Set("effectEndurance", -1f);
            foreach (var t in new[] { "effectTargetSelf", "effectTargetFriend", "effectTargetEnemy", "effectTargetPlayer", "effectTargetAI", "effectTargetLive", "effectTargetGhost" })
                Set(t, 1);
            foreach (var kind in new[] { "Physics", "Magic", "Fire", "Thunder", "Dark" })
            {
                Set($"defPlayerDmgCorrectRate_{kind}", taken);
                Set($"atkPlayerDmgCorrectRate_{kind}", dealt);
            }
            foreach (var (field, value) in more)
                Set(field, value);
            spEffect.Rows.Add(row);
            made.Add($"{label} {id} (takes x{taken:0.###}, deals x{dealt:0.###})");
        }
        spEffect.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return "wave survival difficulty SpEffects: " + string.Join(", ", made);
    }

    public sealed record Roster(IReadOnlyList<uint> Regular, IReadOnlyList<uint> Bosses, uint Group, uint ReadyArea, Vector3 ReadyAt,
        IReadOnlyList<string> Kinds)
    {
        /// <summary>The bosses that stand here with their fight's scripts and partners.</summary>
        public IReadOnlyList<BossKits.Copy> Kits { get; init; } = [];

        /// <summary>Those who keep the strength of their own area, in steps (<see cref="WaveStrength.StepsOf"/>).</summary>
        public IReadOnlyDictionary<uint, int> Own { get; init; } = new Dictionary<uint, int>();
    }

    /// <summary>A boss to copy: its part, and the fight it brings with the partners' parts in the order of <see cref="BossKits.Kit.Companions"/> (null: neither).</summary>
    public sealed record BossKind(MSBE.Part.Enemy Part, BossKits.Kit? Kit = null, IReadOnlyList<MSBE.Part.Enemy>? Partners = null)
    {
        public static implicit operator BossKind(MSBE.Part.Enemy part) => new(part);

        /// <summary>
        /// The boss of a fight as the slot's layout holds it: the kit's own boss and partners when the layout has all of
        /// them (<paramref name="find"/>: a DS3 entity's part), else <paramref name="plain"/> with why.
        /// </summary>
        public static BossKind Of(MSBE.Part.Enemy plain, BossKits.Kit? kit, Func<int, MSBE.Part.Enemy?> find, List<string> notes)
        {
            if (kit is null)
                return plain;
            var parts = kit.Characters.Select(c => find(c.Ds3Entity)).ToList();
            if (parts.IndexOf(null) is >= 0 and var at)
            {
                notes.Add($"wave rosters: {kit.Name} {kit.Defeated}: {kit.Characters.ElementAt(at).Ds3Entity} isn't in the layout; its copies come without the fight's scripts");
                return plain;
            }
            return new BossKind(parts[0]!, kit, parts.Skip(1).OfType<MSBE.Part.Enemy>().ToList());
        }

        public BossKind DeepCopy() => new((MSBE.Part.Enemy)Part.DeepCopy(), Kit, Partners?.Select(p => (MSBE.Part.Enemy)p.DeepCopy()).ToList());
    }

    /// <summary>What the roster needs from the DS3 side: part names (DS3 -&gt; slot), a DS3 NpcParam row's HP and team,
    /// the map's floor (<see cref="MapGround.Floor"/>: null when the map's collision couldn't be read), and whether DS3
    /// never draws a model (a helper that attacks unseen is nothing to fight), and DS3's boss fights with their own
    /// scripts (<see cref="BossKits"/>).</summary>
    public sealed record Sources(IReadOnlyDictionary<string, string> PartNames, Func<int, float> HpOf, Func<int, int> TeamOf,
        Func<Vector3, float?>? Floor = null, Func<string, bool>? Unseen = null, IReadOnlyList<BossKits.Kit>? Kits = null,
        Func<int, int?>? LevelOf = null);

    /// <summary>
    /// An NpcParam row's HP, or 0 when the row or field isn't there; 1 when the param wasn't read. DS3's field is "Hp", Elden Ring's "hp":
    /// asked for by Elden Ring's spelling alone, every DS3 enemy had 1 up to PR 633, so a DS3 arena's "weakest first" was the order of the models' numbers.
    /// </summary>
    public static float HpOf(PARAM? npcParam, int id) => Number(npcParam, id, "hp");

    private static float Number(PARAM? npcParam, int id, string field) =>
        npcParam is null ? 1 : npcParam[id]?.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(field, StringComparison.OrdinalIgnoreCase))?.Value is { } value ? System.Convert.ToSingle(value) : 0;

    /// <summary>
    /// The most health (before the area's rate) and the widest body an ordinary enemy of a wave has. DS3's first boss has 1,037; above that both games' maps have the like of
    /// the High Wall's wyvern (2,440, 5.6 m high), the Cathedral's giant slaves (22 m), sandworms, trolls and flying dragons, on the same team as a hollow.
    /// </summary>
    public const float MostHealth = 1_000, WidestBody = 3;

    /// <summary>An ordinary enemy's HP, 0 for one with a boss's health or size: no kind for a wave (<see cref="MostHealth"/>).</summary>
    public static float KindHealth(PARAM? npcParam, int id) =>
        HpOf(npcParam, id) is <= MostHealth and var hp && Number(npcParam, id, "hitRadius") <= WidestBody ? hp : 0;

    /// <summary>
    /// Whether a character is drawn at all (neither the talk dummy nor a group's unseen leader is). A roster slot on Elden Ring's invisible dummy (c1000, <see cref="EnemyPort.InvisibleModel"/>:
    /// DS3's and Elden Ring's logic characters, such as the Judicator's and the wolf pack's "Patrol Leader" and Elden
    /// Ring's talk dummy) is nothing to fight, and it never dies: 6 of the Grave Warden Duelist room's 19 slots stood on
    /// it, and with every visible enemy dead wave 1 never ended (in game on 1.0.1095's content, 2026-12-23).
    /// </summary>
    public static bool Drawn(string? model) =>
        !string.IsNullOrEmpty(model) && !EnemyPort.IsInvisible(model);

    /// <summary>The wave roster slots on a model that is never drawn (<see cref="Drawn"/>): a build that has any fails map-validate.</summary>
    /// <remarks>Not the partners: a wave never waits for one that DS3 hides (Lothric on his brother's back).</remarks>
    public static List<string> Undrawn(IEnumerable<MSBE.Part.Enemy> enemies, long entityBase) =>
        enemies.Where(e => e.EntityID > 0 && ((long)e.EntityID - entityBase) is >= FirstLocal and <= LastLocal && !Drawn(e.ModelName))
            .Select(e => $"{e.Name} ({e.ModelName}, {e.NPCParamID})").ToList();

    /// <summary>DS3 teams of ordinary enemies (6 enemy, 7 strong enemy); -1 (row unread) also counts.</summary>
    public static bool HostileTeam(int team) => team is -1 or 6 or 7;

    /// <summary>
    /// The map's ordinary enemy kinds for the roster: DS3 enemies with a slot copy (by part name), no talk script, on
    /// an enemy team, not one of a boss fight's characters; one per model + NpcParam + think + CharaInit, at most
    /// <see cref="MaxKinds"/> spread evenly over their HP, weakest first.
    /// </summary>
    public static List<MSBE.Part.Enemy> Kinds(MSBE msb, MSB3 ds3Msb, Sources src, IReadOnlySet<int> ds3BossMembers)
    {
        var slotByName = msb.Parts.Enemies.GroupBy(e => e.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var found = new List<(MSBE.Part.Enemy Part, float Hp)>();
        var seen = new HashSet<(string, int, int, int)>();
        foreach (var e in ds3Msb.Parts.Enemies)
        {
            if (e.NPCParamID <= 0 || e.TalkID != 0 || (e.EntityID > 0 && ds3BossMembers.Contains(e.EntityID)))
                continue;
            if (e.ModelName is null || e.ModelName.StartsWith("c0000", StringComparison.OrdinalIgnoreCase))
                continue;
            if (src.Unseen?.Invoke(e.ModelName) == true || !HostileTeam(src.TeamOf(e.NPCParamID)))
                continue;
            if (!src.PartNames.TryGetValue(e.Name, out var erName) || !slotByName.TryGetValue(erName, out var part) || part.TalkID != 0 || !Drawn(part.ModelName))
                continue;
            var hp = src.HpOf(e.NPCParamID);
            if (hp <= 0)
                continue;
            if (seen.Add((part.ModelName, part.NPCParamID, part.ThinkParamID, part.CharaInitID)))
                found.Add((part, hp));
        }
        var sorted = found.OrderBy(f => f.Hp).ThenBy(f => f.Part.ModelName, StringComparer.Ordinal).ThenBy(f => f.Part.NPCParamID).ToList();
        if (sorted.Count <= MaxKinds)
            return sorted.Select(f => f.Part).ToList();
        // Evenly over the HP range: the weakest, the strongest and those between.
        return Enumerable.Range(0, MaxKinds).Select(i => sorted[(int)Math.Round(i * (sorted.Count - 1) / (double)(MaxKinds - 1))].Part).ToList();
    }

    /// <summary>Which kind ordinary slot k holds: the first slots (the first waves) the weakest.</summary>
    public static int KindOf(int slot, int kinds) => kinds <= 0 ? -1 : Math.Min(kinds - 1, slot * kinds / Regular);

    /// <summary>The ring the roster stands on: 45% of the arena's radius, 4-14 m.</summary>
    public static float Ring(float arenaRadius) => Math.Clamp(arenaRadius * 0.45f, 4f, 14f);

    /// <summary>
    /// Places the roster of one arena in the slot's MSB; null (and a note) when the map has no ordinary enemy to copy
    /// or no entity numbers are left. <paramref name="boss"/> is the arena's boss part: every copy starts from it, so
    /// it stands in the same room (draw, display and collision groups, gparam, tile load) and takes only the
    /// character (model, NpcParam, think, CharaInit, SpEffects) from the kind it copies.
    /// </summary>
    public static Roster? Place(MSBE msb, MapId er, MSBE.Part.Enemy boss, Vector3 spot, Vector3 arrival, float arenaRadius,
        IReadOnlyList<MSBE.Part.Enemy> kinds, IReadOnlyList<BossKind> bossKinds, IReadOnlyList<Vector3> bonfires, ISet<uint> taken,
        ref int arenaNumber, List<string> notes, Func<Vector3, float?>? floor = null, Func<int, int?>? levelOf = null) =>
        Place(msb, (uint)er.EntityBase, boss, spot, arrival, arenaRadius, kinds, bossKinds, bonfires, taken, ref arenaNumber, notes, floor, levelOf);

    /// <summary>
    /// Where a roster copy stands: on the ring at <paramref name="angle"/>, or, where the map has no floor there (the
    /// arena isn't round: a ring of Vordt's left 6 of 19 copies over a drop, and they fell to their death at every wave),
    /// the nearest point toward the spot or a little to either side that has floor within a step of the spot's height.
    /// Without a floor (<paramref name="floor"/> null) the ring as it is, half a metre up. Null: nowhere near it.
    /// A point within <see cref="MinApart"/> of one in <paramref name="placed"/> is passed over (copies moved in from
    /// neighbouring ring points stood on the same spot).
    /// </summary>
    public static Vector3? Stand(Vector3 spot, float angle, float ring, Func<Vector3, float?>? floor, IReadOnlyList<Vector3>? placed = null)
    {
        Vector3 At(float a, float r) => spot + new Vector3(MathF.Sin(a) * r, 0.5f, MathF.Cos(a) * r);
        if (floor is null)
            return At(angle, ring);
        // Near the ring point first (toward the spot, turning a little), then anywhere around the spot.
        var turns = StandTurns.Concat(Enumerable.Range(1, AroundSteps - 1).Select(i => 2 * MathF.PI * i / AroundSteps)).ToArray();
        foreach (var wide in new[] { false, true })
        for (float r = ring; r >= MinStand - 0.01f; r -= StandStep)
            foreach (var turn in wide ? turns[StandTurns.Length..] : StandTurns)
            {
                var p = At(angle + turn, r);
                if (placed?.Any(q => Vector2.Distance(new(q.X, q.Z), new(p.X, p.Z)) < MinApart) == true)
                    continue;
                if (floor(p) is { } y && MathF.Abs(y - spot.Y) <= StandRise)
                    return new Vector3(p.X, y + 0.5f, p.Z);
            }
        return null;
    }

    /// <summary>How close to the spot a copy may be moved in (m), in what steps, how far it may turn either way (rad), and
    /// how far above or below the spot its floor may be (m): a step up or down, not a ledge or a lower floor.</summary>
    public const float MinStand = 2f, StandStep = 1f, StandRise = 2f, MinApart = 1.5f;
    private static readonly float[] StandTurns = [0f, 0.2f, -0.2f, 0.4f, -0.4f];

    /// <summary>How many directions the wider search around the spot tries (every 15 degrees).</summary>
    public const int AroundSteps = 24;

    /// <summary>As above, for a map whose entity base isn't <see cref="MapId.EntityBase"/> (Elden Ring's open world: <see cref="ErBossArenas.EntityBase"/>).</summary>
    public static Roster? Place(MSBE msb, uint entityBase, MSBE.Part.Enemy boss, Vector3 spot, Vector3 arrival, float arenaRadius,
        IReadOnlyList<MSBE.Part.Enemy> kinds, IReadOnlyList<BossKind> bossKinds, IReadOnlyList<Vector3> bonfires, ISet<uint> taken,
        ref int arenaNumber, List<string> notes, Func<Vector3, float?>? floor = null, Func<int, int?>? levelOf = null)
    {
        string name = boss.Name;
        // Everyone gets the first area's level (WaveStrength); the arena's own, its boss's or the one most of the kinds have, is what a boss without one (High Lord Wolnir) has in his values.
        int? LevelOf(int npcParam) => levelOf?.Invoke(npcParam);
        int? level = LevelOf(boss.NPCParamID) ?? Enemies.AreaStrength.Most(kinds.Select(k => LevelOf(k.NPCParamID)).OfType<int>());
        int fitted = 0;
        var own = new Dictionary<uint, int>();
        if (kinds.Count == 0)
        {
            notes.Add($"wave rosters: {name}: no ordinary DS3 enemy of the map to copy; co-op waves left out (the test menu's spawns still run solo)");
            return null;
        }
        if (arenaNumber >= MaxPerMap)
        {
            notes.Add($"wave rosters: {name}: more than {MaxPerMap} arenas in the map; left out");
            return null;
        }
        int number = arenaNumber;
        uint ready = entityBase + (uint)(FirstReadyLocal + number);
        // The next group number no part of the map is in (Elden Ring's own maps may use some of these).
        var groups = msb.Parts.GetEntries().SelectMany(p => p.EntityGroupIDs ?? []).ToHashSet();
        uint group = entityBase + FirstGroupLocal;
        while (group < entityBase + LastGroupLocal && (taken.Contains(group) || groups.Contains(group)))
            group++;
        if (taken.Contains(group) || groups.Contains(group) || taken.Contains(ready))
        {
            notes.Add($"wave rosters: {name}: entity {group} or {ready} already used in the map; left out");
            return null;
        }
        List<uint> Free(int from, int to, int count)
        {
            var found = new List<uint>();
            for (int local = from; local <= to && found.Count < count; local++)
            {
                uint id = entityBase + (uint)local;
                if (!taken.Contains(id) && !msb.Parts.GetEntries().Any(p => p.Name.EndsWith($"_{local:D4}", StringComparison.Ordinal)))
                    found.Add(id);
            }
            return found;
        }
        var free = Free(FirstLocal, LastLocal, Regular + Bosses);
        int wanted = Regular + (bossKinds.Count > 0 ? Bosses : 0);
        if (free.Count < wanted)
        {
            notes.Add($"wave rosters: {name}: only {free.Count} of {wanted} entity numbers {FirstLocal}-{LastLocal} free in the map; left out");
            return null;
        }
        arenaNumber++;
        taken.Add(group);
        taken.Add(ready);

        var forward = arrival - spot;
        forward.Y = 0;
        forward = forward.LengthSquared() > 0.01f ? Vector3.Normalize(forward) : Vector3.UnitZ;
        float ring = Ring(arenaRadius);
        var regular = new List<uint>();
        var bosses = new List<uint>();
        var kits = new List<BossKits.Copy>();
        int at = 0;
        MSBE.Part.Enemy Copy(MSBE.Part.Enemy kind, uint entity, Vector3 position)
        {
            taken.Add(entity);
            var c = (MSBE.Part.Enemy)boss.DeepCopy();
            int local = (int)(entity % 10_000);
            // A kind from another map (the other game's): the layout lists its model so the map loads it.
            if (!msb.Models.Enemies.Any(m => string.Equals(m.Name, kind.ModelName, StringComparison.OrdinalIgnoreCase)))
                msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = kind.ModelName, SibPath = "" });
            c.ModelName = kind.ModelName;
            c.Name = $"{kind.ModelName}_{local:D4}";
            c.InstanceID = local;
            c.EntityID = entity;
            c.EntityGroupIDs = new uint[boss.EntityGroupIDs?.Length is > 0 and var n ? n : 8];
            c.EntityGroupIDs[0] = group;
            // A copy of the kind's row that the next wave's reload brings back alive, with the first area's level when the kind's is another.
            int? had = LevelOf(kind.NPCParamID);
            c.NPCParamID = had is not null and not WaveStrength.Base ? Revive.For(kind.NPCParamID, WaveStrength.Base, entityBase) : Revive.For(kind.NPCParamID);
            if (Revive.Copies.TryGetValue(c.NPCParamID, out var copy) && copy.Level == WaveStrength.Base)
                fitted++;
            else if (WaveStrength.StepsOf(had ?? level ?? 0) is > 0 and var steps)
                own[entity] = steps;
            c.ThinkParamID = kind.ThinkParamID;
            c.CharaInitID = kind.CharaInitID;
            c.SpEffectSetParamID = (int[])kind.SpEffectSetParamID.Clone();
            c.BackupEventAnimID = -1; // a wave comes to fight: no kneeling or lying in wait, as the kind's own spot may have it
            c.ChrActivateCondParamID = kind.ChrActivateCondParamID;
            c.TalkID = boss.TalkID < 0 ? -1 : 0; // no talk script (Elden Ring's own layouts write -1, the ported ones 0)
            c.PlatoonID = 0;
            c.WalkRouteName = null;
            c.Position = position;
            if (BossArenas.FacingYaw(position, spot) is { } yaw)
                c.Rotation = new Vector3(0, yaw, 0);
            msb.Parts.Enemies.Add(c);
            return c;
        }
        var kindNames = new List<string>();
        int moved = 0, onSpot = 0;
        var placed = new List<Vector3>();
        // The boss stands on its spot, so a floor read that has none there can't see this room's floor (Elden Ring rooms
        // on asset floors read before the assets were: every copy went on the boss's spot): place as if unread.
        string? unseen = null;
        if (floor is not null && floor(spot + new Vector3(0, 0.5f, 0)) is null)
        {
            floor = null;
            unseen = ", floor not checked (the collision read has none under the boss)";
        }
        // On the ring, or moved in to the floor nearest it (Stand); with no floor anywhere near, on the boss's own spot,
        // a metre or so apart (the boss stands there, so the floor does).
        Vector3 Spot(float angle, float r)
        {
            var ringAt = spot + new Vector3(MathF.Sin(angle) * r, 0.5f, MathF.Cos(angle) * r);
            if (Stand(spot, angle, r, floor, floor is null ? null : placed) is { } p)
            {
                if (Vector3.Distance(p with { Y = 0 }, ringAt with { Y = 0 }) > 0.01f || MathF.Abs(p.Y - ringAt.Y) > 0.3f)
                    moved++;
                placed.Add(p);
                return p;
            }
            // Next to the boss, spread out (a sunflower spiral MinApart apart), never all on one point.
            var n = ++onSpot;
            float a = n * 2.39996f, d = MinApart * MathF.Sqrt(n);
            var near = spot + new Vector3(MathF.Sin(a) * d, 0.5f, MathF.Cos(a) * d);
            placed.Add(near);
            return near;
        }
        for (int k = 0; k < Regular; k++)
        {
            var kind = kinds[KindOf(k, kinds.Count)];
            float angle = MathF.PI * 2 * k / Regular + MathF.PI / Regular;
            regular.Add(Copy(kind, free[at++], Spot(angle, ring)).EntityID);
            kindNames.Add($"{kind.ModelName}/{kind.NPCParamID}");
        }
        for (int j = 0; j < Bosses && bossKinds.Count > 0; j++)
        {
            var kind = bossKinds[j % bossKinds.Count];
            // Behind the boss's spot, away from the arrival side.
            float angle = MathF.Atan2(-forward.X, -forward.Z) + (j - 1) * 0.6f;
            bosses.Add(Copy(kind.Part, free[at++], Spot(angle, ring * 0.7f)).EntityID);
            if (kind is not { Kit: { } kit, Partners: { } partners })
                continue;
            // The fight's partners beside their boss, off until its scripts want them.
            var room = Free(FirstPartnerLocal, LastPartnerLocal, partners.Count);
            if (room.Count < partners.Count)
            {
                notes.Add($"wave rosters: {name}: no entity numbers {FirstPartnerLocal}-{LastPartnerLocal} left for the {partners.Count} partners of {kit.Name} {kit.Defeated}; "
                          + $"slot {j + 1}'s copy comes without the fight's scripts");
                continue;
            }
            kits.Add(new BossKits.Copy(j, kit, bosses[^1],
                partners.Select((p, i) => Copy(p, room[i], Spot(angle + (i % 2 == 0 ? 0.3f : -0.3f) * (i / 2 + 1), ring * 0.7f)).EntityID).ToList()));
        }

        // Places to jump to, for the bosses that do and for whoever a randomized world puts here (ArenaSpots).
        var spots = ArenaSpots.Add(msb, entityBase, number, spot, ring, (angle, r, apart) => Stand(spot, angle, r, floor, floor is null ? null : apart), taken);
        kits = kits.Select(k => k with { Spots = spots }).ToList();

        // The ready circle: at a grace near the boss's spot (a DS3 bonfire of the map, which becomes a grace and is lit
        // once the boss is beaten; DS3 and the slot share coordinates), else in front of the arrival point, between it
        // and the way the player came in.
        Vector3? grace = bonfires.Where(b => Vector3.Distance(b, spot) <= Math.Max(GraceReach, arenaRadius))
            .OrderBy(b => Vector3.Distance(b, spot)).Select(b => (Vector3?)b).FirstOrDefault();
        var readyAt = grace ?? spot + forward * Math.Clamp(arenaRadius * 0.4f, 5f, 8f);
        int nextRegionId = msb.Regions.GetEntries().Select(r => r.RegionID).DefaultIfEmpty(-1).Max() + 1;
        msb.Regions.Others.Add(new MSBE.Region.Other
        {
            Name = $"wave_ready_{FirstReadyLocal + number:D4}",
            Shape = new MSB.Shape.Cylinder(ReadyRadius, ReadyHeight),
            Position = readyAt - new Vector3(0, 1f, 0),
            RegionID = nextRegionId,
            MapStudioLayer = 0xFFFFFFFF,
            MapID = -1,
            UnkE08 = 255,
            UnkS04 = 0,
            UnkS0C = -1,
            EntityID = ready,
        });
        var distinct = kindNames.Distinct().ToList();
        notes.Add($"wave rosters: {name}: {regular.Count} ordinary slots ({distinct.Count} kinds: {string.Join(", ", distinct)}), "
                  + $"{bosses.Count} boss slots ({string.Join(", ", bossKinds.Take(Bosses).Select(b => $"{b.Part.ModelName}/{b.Part.NPCParamID}"))}), "
                  + (kits.Count > 0 ? $"{kits.Count} with their fight's scripts ({string.Join(", ", kits.Select(k => $"slot {k.Slot + 1} {k.Kit.Defeated}" + (k.Companions.Count > 0 ? $" and {k.Companions.Count} partner(s)" : "")))}), " : "")
                  + $"{fitted} given the first area's strength" + (own.Count > 0 ? $", {own.Count} keep their own ({string.Join(", ", own.Values.Distinct().Order())} steps)" : "") + ", "
                  + $"{(spots.Count > 0 ? ArenaSpots.Places : 0)} places to jump to, group {group}, ring {ring:0.#} m, ready circle {ready} at {(grace is null ? "the arrival side" : "the bonfire")}"
                  + (unseen ?? (floor is null ? ", floor not checked" : $", {moved} moved in to the map's floor" + (onSpot > 0 ? $", {onSpot} next to the boss's spot (no floor near the ring)" : ""))));
        return new Roster(regular, bosses, group, ready, readyAt, distinct) { Kits = kits, Own = own };
    }

    // ---- events ----

    private const byte On = 1, Off = 0, FlagType = 0;
    private static EMEVD.Instruction Make(int bank, int id, params object[] args) => RunEvents.Make(bank, id, args);
    private static EMEVD.Instruction SetFlag(uint flag, byte state) => Make(2003, 66, FlagType, flag, state);
    private static EMEVD.Instruction SetNetworkFlag(uint flag, byte state) => Make(2003, 69, FlagType, flag, state);
    private static EMEVD.Instruction Enable(uint entity, byte state) => Make(2004, 5, entity, state);
    private const byte Equal = 0, Greater = 2, GreaterOrEqual = 4, LessOrEqual = 5;

    /// <summary>The flow event of one arena (see the class summary). <paramref name="index"/> is the arena's index.</summary>
    public static EMEVD.Event FlowEvent(int index, MapId m, Roster r, uint nextRequest = 0) => FlowEvent(FlowEventId(index), ActiveFlag(index), m, r, nextRequest);

    /// <summary>The flow event under any event ID and run flag (DS3 arenas' or Elden Ring's).</summary>
    /// <remarks><paramref name="nextRequest"/>: the next arena's wave warp request flag (0: the run stays here). After
    /// every <see cref="MoveEvery"/>-th wave in this arena every player's game turns it on (network-connected), so the
    /// whole session warps on together, the wave count kept.</remarks>
    public static EMEVD.Event FlowEvent(uint eventId, uint activeFlag, MapId m, Roster r, uint nextRequest = 0)
    {
        var e = new EMEVD.Event(eventId, EMEVD.Event.RestBehaviorType.Default);
        var ins = e.Instructions;
        // The bosses whose fight's scripts a map script starts (BossKits): their flags off at every load and wave, so the
        // scripts wait until the boss is out below.
        var kits = r.Kits.Where(BossKits.Runs).ToDictionary(k => k.Slot);
        if (kits.Count > 0)
            ins.AddRange(BossKits.ClearLines());
        // WAIT for this arena's run (never END: an ended event doesn't run again, and a later run, or a run moving back
        // here, needs it; every exit below restarts to this wait).
        ins.Add(Make(1003, 0, On, FlagType, activeFlag));
        ins.Add(Make(3, 30, (sbyte)0, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index));              // IF the map is loaded
        ins.Add(Make(3, 8, (sbyte)0, On, (sbyte)m.Area, (sbyte)m.Block, (sbyte)m.Region, (sbyte)m.Index));        // and the player is in it
        ins.Add(Make(1001, 0, 1f));

        // The host passes its difficulty and the run's strength to every player at each break (clients take it; "Multiplayer State" 1 = client).
        var share = new List<EMEVD.Instruction>();
        foreach (var flag in new[] { EasyFlag, HardFlag, NightmareFlag }.Concat(Enumerable.Range(0, WaveStrength.Bits).Select(WaveStrength.Flag)))
        {
            share.Add(Make(1003, 1, (byte)1, Off, FlagType, flag));
            share.Add(SetNetworkFlag(flag, On));
            share.Add(Make(1003, 1, (byte)1, On, FlagType, flag));
            share.Add(SetNetworkFlag(flag, Off));
        }
        var brk = new List<EMEVD.Instruction>
        {
            Enable(r.Group, Off),
            Make(1003, 5, (byte)share.Count, (byte)1),
            Make(3, 7, (sbyte)-1, On, r.ReadyArea),                                    // IF every player stands in the ready circle
            Make(3, 0, (sbyte)-1, On, FlagType, ReadyRequest),                         // or the test menu's Ready
            Make(3, 0, (sbyte)-1, On, FlagType, StartWave),                            // or another player's game began the wave
            Make(3, 0, (sbyte)-1, Off, FlagType, activeFlag),                   // or the run was ended (the test menu, a death)
            Make(0, 0, (sbyte)0, On, (sbyte)-1),
            Make(1003, 2, (byte)1, Off, FlagType, activeFlag),                  // RESTART IF ended (back to the wait)
            SetNetworkFlag(StartWave, On),
            SetFlag(ReadyRequest, Off),
            Make(2003, 31, WaveValue, (uint)WaveBits, 255u),                           // Increment Event Value
            Make(2003, 31, ArenaWaves, (uint)ArenaWaveBits, 7u),                       // and the waves fought here
            SetFlag(Fighting, On),
            Make(2004, 47),                                                            // Bonfire-like Recovery
            Make(1001, 0, 1f),
            Make(2003, 70, (byte)0),                                                   // Trigger Area Reload: the last wave's dead come back
            Make(1001, 0, 3f),
            Make(1000, 4, (byte)1),                                                    // start over (in the fight)
        };
        brk.InsertRange(2, share);
        ins.Add(Make(1003, 1, (byte)brk.Count, On, FlagType, Fighting));                                         // SKIP the break while fighting
        ins.AddRange(brk);
        // The fight's settling second comes BEFORE the slots' death checks: a wait between them and the check below
        // dropped those conditions, and the empty "all dead" group ended every wave as it began (in game 2026-12-22).
        ins.Add(Make(1001, 0, 1f));

        // The area reload brought every partner back too: off until its boss is out and the fight wants it.
        foreach (var partner in r.Kits.SelectMany(k => k.Companions))
            ins.Add(Enable(partner, Off));

        const sbyte AllDead = 5, Over = -7, NoneSet = 6, NoKitOut = 7;
        // One block of slot lines per difficulty; only the run's runs (Normal: none of the three flags on).
        foreach (var d in Difficulties)
        {
            var block = new List<EMEVD.Instruction>();
            int effect = DifficultyEffect(d);
            for (int k = 0; k < r.Regular.Count; k++)
            {
                // Group 1 gathers "wave >= threshold" for every slot so far; the thresholds only grow, so it holds
                // exactly when this slot's does.
                block.Add(Make(3, 12, (sbyte)1, WaveValue, (byte)WaveBits, GreaterOrEqual, (uint)Threshold(k, d)));
                AddSlot(block, 1, r.Regular[k], AllDead, effect);
            }
            for (int j = 0; j < r.Bosses.Count; j++)
            {
                sbyte g = (sbyte)(-2 - j);
                foreach (var w in BossWaves(j, d))
                    block.Add(Make(3, 12, g, WaveValue, (byte)WaveBits, Equal, (uint)w));
                block.Add(Make(3, 12, g, WaveValue, (byte)WaveBits, Greater, (uint)BossWavesListed));
                AddSlot(block, g, r.Bosses[j], AllDead, effect, kits.GetValueOrDefault(j));
            }
            if (block.Count > byte.MaxValue)
                throw new InvalidOperationException($"wave rosters: {d}'s block has {block.Count} lines, more than one skip covers");
            if (d == Difficulty.Normal)
            {
                ins.Add(RunEvents.IfAllFlagsOff(NoneSet, EasyFlag, NightmareFlag));            // IF the three flags all off
                ins.Add(Make(1000, 1, (byte)block.Count, Off, NoneSet));
            }
            else
                ins.Add(Make(1003, 1, (byte)block.Count, Off, FlagType, DifficultyFlag(d))); // SKIP unless this difficulty
            ins.AddRange(block);
        }
        // Toughness by wave: the softening steps whose bound the wave is at most (group 2 gathers "wave <= bound" from
        // the highest bound down, so it holds exactly when this step's does), the hardening ones it is at least (group 3).
        for (int i = 0; i < SoftSteps.Length; i++)
        {
            ins.Add(Make(3, 12, (sbyte)2, WaveValue, (byte)WaveBits, LessOrEqual, (uint)SoftSteps[i].Wave));
            ins.Add(Make(1000, 1, (byte)1, Off, (sbyte)2));
            ins.Add(Make(2004, 8, r.Group, ToughnessEffect(i)));
        }
        for (int i = 0; i < HardSteps.Length; i++)
        {
            ins.Add(Make(3, 12, (sbyte)3, WaveValue, (byte)WaveBits, GreaterOrEqual, (uint)HardSteps[i].Wave));
            ins.Add(Make(1000, 1, (byte)1, Off, (sbyte)3));
            ins.Add(Make(2004, 8, r.Group, ToughnessEffect(SoftSteps.Length + i)));
        }
        ins.AddRange(WaveStrength.Lines(r.Group, r.Own));
        ins.Add(WaveHunt.Line(r.Group));
        ins.Add(Make(0, 0, Over, On, AllDead));                                        // every slot switched on is dead
        if (kits.Count > 0)
        {
            // or the fight ran out of time (one stuck), later while a boss with stages is out
            foreach (var j in kits.Keys)
                ins.Add(Make(3, 0, NoKitOut, Off, FlagType, BossKits.Out(j)));
            ins.Add(Make(1, 0, NoKitOut, FightLimitSeconds));
            ins.Add(Make(0, 0, Over, On, NoKitOut));
        }
        ins.Add(Make(1, 0, Over, kits.Count > 0 ? KitFightLimitSeconds : FightLimitSeconds)); // or the fight ran out of time (one stuck)
        ins.Add(Make(3, 0, Over, Off, FlagType, activeFlag));                   // or the run was ended
        ins.Add(Make(0, 0, (sbyte)0, On, Over));
        ins.Add(Make(1003, 1, (byte)3, On, FlagType, activeFlag));             // ended: the roster off, no fight, end
        ins.Add(Enable(r.Group, Off));
        ins.Add(SetFlag(Fighting, Off));
        ins.Add(Make(1000, 4, (byte)1));
        ins.Add(SetFlag(Fighting, Off));
        ins.Add(SetNetworkFlag(StartWave, Off));
        ins.Add(Make(1001, 0, 2f));
        if (nextRequest > 0)
        {
            // Every MoveEvery-th wave here: on to the next arena (its warp keeps the count), for every player at once.
            ins.Add(Make(3, 12, (sbyte)4, ArenaWaves, (byte)ArenaWaveBits, GreaterOrEqual, (uint)MoveEvery));
            ins.Add(Make(1000, 1, (byte)3, Off, (sbyte)4));
            ins.Add(SetFlag(ContinueRun, On));
            ins.Add(SetNetworkFlag(nextRequest, On));
            ins.Add(Make(1000, 4, (byte)1));                                           // the next arena's warp takes over; this one waits
        }
        ins.Add(Make(1000, 4, (byte)1));
        return e;
    }

    // Slot on (with Elden Ring's own co-op scaling and the difficulty's SpEffect) and its death into the wave's end
    // when the group holds; off when not. A boss that brought its fight's scripts (kit): the scripts told it is out, and
    // the end of the fight as they have it (BossKits.Done) in place of its death.
    private static void AddSlot(List<EMEVD.Instruction> ins, sbyte group, uint entity, sbyte allDead, int effect, BossKits.Copy? kit = null)
    {
        int on = (effect > 0 ? 5 : 4) + (kit is null ? 0 : 1);
        ins.Add(Make(1000, 1, (byte)on, Off, group));                                  // SKIP the "on" lines IF the group fails (uncompiled)
        ins.Add(Enable(entity, On));
        // Activate Multiplayer-dependant Buffs: what Elden Ring's boss fights call on their boss, so its health and
        // damage follow the number of players in the session, as the game's own fights do.
        ins.Add(Make(2009, 4, entity));
        if (effect > 0)
            ins.Add(Make(2004, 8, entity, effect));                                    // Set SpEffect: the difficulty
        if (kit is not null)
        {
            ins.Add(SetFlag(BossKits.Out(kit.Slot), On));
            ins.Add(Make(3, 0, allDead, On, FlagType, BossKits.Done(kit.Slot)));       // IF Event Flag (into the wave's end)
        }
        else
            ins.Add(Make(4, 0, allDead, entity, On, Equal, 1f));                       // IF Character Dead (into the wave's end)
        ins.Add(Make(1000, 3, (byte)1));
        ins.Add(Enable(entity, Off));
    }

    /// <summary>
    /// The co-op lines of the wave warp (before its map load): this arena's run on, every other off, the wave count
    /// back to 0, no fight on, no begin pending.
    /// </summary>
    public static IEnumerable<EMEVD.Instruction> WarpLines(int index) => WarpLinesFor(ActiveFlag(index));

    /// <summary><see cref="WarpLines"/> for any arena's run flag (DS3 or Elden Ring).</summary>
    public static IEnumerable<EMEVD.Instruction> WarpLinesFor(uint activeFlag) =>
    [
        .. AllOff(),
        SetFlag(activeFlag, On),
        Make(1003, 1, (byte)1, On, FlagType, ContinueRun),                             // SKIP the clear when the run moves on
        Make(2003, 32, WaveValue, (uint)WaveBits),                                     // Clear Event Value
        SetFlag(ContinueRun, Off),
        Make(2003, 32, ArenaWaves, (uint)ArenaWaveBits),
        SetFlag(Fighting, Off),
        SetFlag(ReadyRequest, Off),
        SetNetworkFlag(StartWave, Off),
    ];

    /// <summary>Every co-op run off (any other arena warp, the boss rush's warps): the roster stays switched off there.</summary>
    public static IEnumerable<EMEVD.Instruction> AllOff() =>
    [
        Make(2003, 22, FirstActiveFlag, LastActiveFlag, Off),
        Make(2003, 22, ErActiveFlag(0), ErActiveFlag(MaxErWaves - 1), Off),
    ];

    // ---- Elden Ring arenas (ErBossArenas: Devin 2026-12-09, "have the wave based arena fights start in one of the
    // elden ring larger boss arena's the original boss should not be there during this time"). Up to MaxErWaves of
    // the larger rooms. Saved flags: run on 4200+k, warp request 4500+k, pending 4600+k, "the boss was already
    // beaten before the run" 4700+k (the test menu puts the defeated flag back when the run ends). Events: warp
    // 3250+k, arrive 3300+k, flow 3350+k.
    public const int MaxErWaves = 50;
    public static uint ErActiveFlag(int k) => RunEvents.FlagBlock + 4200 + (uint)k;
    public static uint ErRequestFlag(int k) => RunEvents.FlagBlock + 4500 + (uint)k;
    public static uint ErPendingFlag(int k) => RunEvents.FlagBlock + 4600 + (uint)k;
    public static uint ErWasBeatenFlag(int k) => RunEvents.FlagBlock + 4700 + (uint)k;
    public static uint ErWarpEventId(int k) => RunEvents.FlagBlock + 3250 + (uint)k;
    public static uint ErArriveEventId(int k) => RunEvents.FlagBlock + 3300 + (uint)k;
    public static uint ErFlowEventId(int k) => RunEvents.FlagBlock + 3350 + (uint)k;
    public static bool IsErWaveEvent(long id) => id >= RunEvents.FlagBlock + 3250 && id < RunEvents.FlagBlock + 3350 + MaxErWaves;
    /// <summary>Only rooms at least this wide (boss to the landing outside its fog, metres) hold waves.</summary>
    public const float MinErRadius = 18f;

    /// <summary>
    /// An Elden Ring map's ordinary enemy kinds: no talk script, not one of a boss fight's characters, a model, an
    /// NpcParam row with HP; enemy teams (6, 7, 24, 27) first, any team if none is on one. Weakest first, at most
    /// <see cref="MaxKinds"/> spread over their HP.
    /// </summary>
    public static List<MSBE.Part.Enemy> ErKinds(MSBE msb, IReadOnlySet<uint> bossParts, Func<int, float> hpOf, Func<int, int> teamOf)
    {
        var all = msb.Parts.Enemies
            .Where(e => e.NPCParamID > 0 && e.TalkID <= 0 && !bossParts.Contains(e.EntityID) && !(e.EntityGroupIDs?.Any(bossParts.Contains) ?? false)
                        && Drawn(e.ModelName))
            .Where(e => e.EntityID == 0 || e.EntityID % 10_000 is < FirstLocal or > FirstReadyLocal + MaxPerMap)
            .ToList();
        var hostile = all.Where(e => teamOf(e.NPCParamID) is 6 or 7 or 24 or 27 or -1).ToList();
        var pick = (hostile.Count > 0 ? hostile : all).Where(e => hpOf(e.NPCParamID) > 0)
            .DistinctBy(e => (e.ModelName, e.NPCParamID, e.ThinkParamID, e.CharaInitID))
            .OrderBy(e => hpOf(e.NPCParamID)).ThenBy(e => e.ModelName, StringComparer.Ordinal).ThenBy(e => e.NPCParamID).ToList();
        if (pick.Count <= MaxKinds)
            return pick;
        return Enumerable.Range(0, MaxKinds).Select(i => pick[(int)Math.Round(i * (pick.Count - 1) / (double)(MaxKinds - 1))]).ToList();
    }

    /// <summary>
    /// Switches the map's roster groups off in the map script's constructor (event 0), which runs as the map loads,
    /// before its characters wake. Without it every roster character, bosses included, stood awake from the load (and
    /// again after each wave's area reload) until the flow event's first check a second later, or for good if the
    /// flow event had stopped (a likely cause of Devin's "the first wave spawned is crazy hard", 2026-12-10). The flow
    /// event switches each wave's slots on. Lines of an earlier build are replaced. Returns the lines written.
    /// </summary>
    public static int KeepOffAtLoad(EMEVD script, uint entityBase, IEnumerable<uint> groups)
    {
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            script.Events.Insert(0, constructor);
        }
        bool Ours(EMEVD.Instruction i) => i.Bank == 2004 && i.ID == 5 && i.ArgData.Length >= 5 && i.ArgData[4] == 0
            && BitConverter.ToUInt32(i.ArgData, 0) is var id
            && (id >= entityBase + FirstGroupLocal && id <= entityBase + LastGroupLocal || id >= entityBase + OldGroupLocal && id < entityBase + OldGroupLocal + MaxPerMap);
        // Only lines past the constructor's parameters' targets are touched (a constructor has no parameters in practice).
        if (constructor.Parameters.Count > 0)
            return 0;
        constructor.Instructions.RemoveAll(Ours);
        int n = 0;
        foreach (var g in groups.Distinct())
        {
            constructor.Instructions.Add(Enable(g, Off));
            n++;
        }
        return n;
    }

    /// <summary>
    /// The NpcParam rows the roster copies stand on: a copy of each kind's row with disableInitializeDead on. Each wave
    /// begins with Trigger Area Reload (2003[70]) to bring back what the last wave killed, but in Elden Ring that reload
    /// keeps a character dead when its row leaves disableInitializeDead off ("killed and saved, the corpse is
    /// reproduced", Paramdex ER NpcParam.xml): Vordt's co-op run on build wf1 (2026-12-23, wavetest 1223-coopwf,
    /// positions.tsv) had 22 of 23 roster copies back at 0 HP 11 s into wave 2, which so ended by itself with no one
    /// fighting; the one that came back alive was the Dancer copy, whose row (71300000) has the bit on. Elden Ring sets
    /// it on 844 of its own rows (bosses, Blaidd, Rennala). The kind's own row is left as it is (the map's own enemies
    /// still stay dead until a grace, as in DS3).
    /// <para>The copies' IDs come from the kind's row alone (the same on every PC and in every port run, a one-map
    /// rerun included), above the stand-ins' copies (<see cref="QuietStandIns"/>, 1.0e9-1.8e9): rows below 2e8 at
    /// <see cref="LowBase"/> + row, Elden Ring's human rows (5e8-6e8, c0000 invaders) at <see cref="HighBase"/> + row - 5e8,
    /// and DS3's hostile people on their copies (<see cref="QuietStandIns.PersonRowBase"/> + DS3's row, below 4.7e7; one
    /// was a kind on build wf1, 1500021800) at <see cref="PeopleBase"/> + DS3's row. A kind on any other row keeps it,
    /// and map-validate fails its map.</para>
    /// <para>A kind from any but the first area stands on a copy with that one's level (<see cref="WaveStrength"/>, <see cref="Enemies.AreaStrength"/>): Gundyr's waves
    /// had Untended Graves enemies in them with 5.5 times the first area's health, and Elden Ring's rooms draw from all areas of both games.
    /// Those copies are numbered by map, 1,000 for each, from <see cref="LevelBase"/>.</para>
    /// </summary>
    public static class Revive
    {
        public const int LowBase = 1_800_000_000, HighBase = 2_000_000_000, PeopleBase = 2_100_000_000, PeopleRows = 47_000_000;
        public const string Field = "disableInitializeDead", NamePrefix = "[wave] ";
        /// <summary>Copies with another area's level: this + the map's entity base / 10,000 x 1,000 + a number of the map's own, up to 8.1e8 (between Elden Ring's rows and the stand-ins' copies).</summary>
        public const int LevelBase = 600_000_000, LevelsPerMap = 1_000;
        /// <summary>Copy -> the row it copies and the level it gets (0: the row's own).</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (int Row, int Level)> Rows = new();
        private static readonly Dictionary<(uint Map, int Row, int Level), int> Levels = [];
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> Kept = new();

        /// <summary>Forgets an earlier port's copies (port-maps start).</summary>
        public static void Clear()
        {
            Rows.Clear();
            Kept.Clear();
            lock (Levels)
                Levels.Clear();
        }

        /// <summary>Copy -> the kind's row and the level it gets, for every roster placed in this run.</summary>
        public static IReadOnlyDictionary<int, (int Row, int Level)> Copies => Rows;

        private static bool IsCopy(int row) => row is >= LowBase or >= LevelBase and < QuietStandIns.RowBase;

        /// <summary>The copy's ID for a kind's row, or null for a row outside the three ranges.</summary>
        public static int? IdFor(int row) => row switch
        {
            > 0 and < 200_000_000 => LowBase + row,
            >= 500_000_000 and < 600_000_000 => HighBase + (row - 500_000_000),
            >= QuietStandIns.PersonRowBase and < QuietStandIns.PersonRowBase + PeopleRows => PeopleBase + (row - QuietStandIns.PersonRowBase),
            _ => null,
        };

        /// <summary>The row a copy of this kind stands on (its copy, registered for <see cref="Write"/>; its own when it has none).</summary>
        public static int For(int row)
        {
            if (IdFor(row) is { } id)
            {
                Rows.TryAdd(id, (row, 0));
                return id;
            }
            if (IsCopy(row))
                return row; // a copy already
            Kept.TryAdd(row, 0);
            return row;
        }

        /// <summary>The copy a kind stands on in a map where he has another area's level (registered for <see cref="Write"/>).</summary>
        public static int For(int row, int level, uint entityBase)
        {
            if (IdFor(row) is null)
                return For(row);
            lock (Levels)
            {
                var key = (entityBase / 10_000, row, level);
                if (Levels.TryGetValue(key, out int have))
                    return have;
                int n = Levels.Keys.Count(k => k.Map == key.Item1);
                if (n >= LevelsPerMap)
                    return For(row);
                int id = LevelBase + (int)key.Item1 * LevelsPerMap + n;
                Rows[id] = (row, level);
                return Levels[key] = id;
            }
        }

        /// <summary>Kinds' rows with no copy (outside the three ranges): their copies stay dead after a wave's reload.</summary>
        public static IReadOnlyCollection<int> KeptRows => Kept.Keys.Order().ToList();

        /// <summary>
        /// Adds the copies to the mod's NpcParam (a copy an earlier run wrote is written again, from the row as it is now);
        /// throws, writing nothing it can't stand behind, when a kind's row is missing or a copy's ID holds a row of
        /// someone else's.
        /// </summary>
        /// <param name="effects">The mod's SpEffectParam, for the copies with another area's level; without it they keep their own.</param>
        public static string Write(PARAM npc, PARAM? effects = null)
        {
            int added = 0, again = 0, leveled = 0;
            var strength = effects is not null && Rows.Values.Any(r => r.Level > 0) ? new Enemies.AreaStrength(npc, effects) : null;
            var missing = new List<int>();
            var taken = new List<int>();
            var rows = new List<PARAM.Row>();
            foreach (var (to, (from, level)) in Rows.OrderBy(r => r.Key))
            {
                if (npc[from] is not { } source)
                {
                    missing.Add(from);
                    continue;
                }
                if (npc[to] is { } have && !(have.Name ?? "").StartsWith(NamePrefix, StringComparison.Ordinal))
                {
                    taken.Add(to);
                    continue;
                }
                var row = new PARAM.Row(to, NamePrefix + source.Name, npc.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                    row.Cells[i].Value = source.Cells[i].Value is byte[] b ? b.Clone() : source.Cells[i].Value;
                var cell = row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(Field, StringComparison.OrdinalIgnoreCase))
                           ?? throw new InvalidDataException($"NpcParam has no {Field} field");
                cell.Value = Convert.ChangeType(1, cell.Value!.GetType());
                if (level > 0 && strength?.Change(row, level) == true)
                    leveled++;
                rows.Add(row);
            }
            if (missing.Count > 0 || taken.Count > 0)
                throw new InvalidDataException((missing.Count > 0 ? $"kinds' rows missing from the mod's NpcParam: {string.Join(", ", missing)}" : "")
                                               + (missing.Count > 0 && taken.Count > 0 ? "; " : "")
                                               + (taken.Count > 0 ? $"copy IDs held by other rows: {string.Join(", ", taken)}" : ""));
            foreach (var row in rows)
            {
                if (npc[row.ID] is { } old)
                {
                    npc.Rows.Remove(old);
                    again++;
                }
                else
                    added++;
                npc.Rows.Add(row);
            }
            npc.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            return $"wave roster rows: {added} NpcParam copies with {Field} on (a wave's area reload brings the roster back alive)"
                   + (again > 0 ? $", {again} written again" : "")
                   + (Rows.Values.Count(r => r.Level > 0) is > 0 and var other ? $", {leveled} of {other} given the first area's strength" : "")
                   + (Kept.IsEmpty ? "" : $"; {Kept.Count} kinds keep their own rows, outside the copy ranges (they stay dead after a wave's reload): {string.Join(", ", KeptRows.Take(12))}")
                   + (Rows.Count > 0 ? "; " + string.Join(", ", Rows.OrderBy(r => r.Key).Take(12).Select(r => $"{r.Value.Row}->{r.Key}")) + (Rows.Count > 12 ? ", ..." : "") : "");
        }

        /// <summary>Puts the copies in <paramref name="msb"/> back on their kinds' rows (the copies couldn't be written). Returns how many.</summary>
        public static int Revert(MSBE msb)
        {
            int n = 0;
            foreach (var e in msb.Parts.Enemies.Where(e => Rows.ContainsKey(e.NPCParamID)))
            {
                e.NPCParamID = Rows[e.NPCParamID].Row;
                n++;
            }
            return n;
        }

        /// <summary>Puts every copy in the mod's map layouts back on its kind's row. Returns how many.</summary>
        public static int Revert(PorterContext ctx)
        {
            var dir = ctx.ModPath("map", "mapstudio");
            if (!Directory.Exists(dir) || Rows.IsEmpty)
                return 0;
            int n = 0;
            foreach (var path in Directory.EnumerateFiles(dir, "*.msb.dcx"))
            {
                var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
                int here = Revert(msb);
                if (here > 0)
                    File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
                n += here;
            }
            return n;
        }

        /// <summary>
        /// A map's roster enemies (<see cref="IsRosterLocal"/>) whose row is missing,
        /// and those whose row keeps them dead after a wave's reload (<paramref name="keepsDeath"/>: null for a missing row).
        /// </summary>
        public static (List<string> Missing, List<string> StayDead) Check(IEnumerable<MSBE.Part.Enemy> enemies, long entityBase, Func<int, bool?> keepsDeath)
        {
            var missing = new List<string>();
            var stayDead = new List<string>();
            foreach (var e in enemies.Where(e => e.EntityID > 0 && IsRosterLocal((long)e.EntityID - entityBase)))
                switch (keepsDeath(e.NPCParamID))
                {
                    case null: missing.Add($"{e.Name} ({e.NPCParamID})"); break;
                    case true: stayDead.Add($"{e.Name} ({e.NPCParamID})"); break;
                }
            return (missing, stayDead);
        }
    }

    // ---- Mixing games (Devin 2026-12-10: "mixing ds3 and elden ring units"; "bosses that can spawn are size dependant
    // on the arena"). The DS3 map port registers each map's ordinary kinds and arena bosses (with their arena's radius)
    // as it places them; Elden Ring's rooms take from it, and from each other's bosses.
    public sealed record PoolBoss(BossKind Boss, float HomeRadius, string Name, bool Ds3)
    {
        public MSBE.Part.Enemy Part => Boss.Part;
    }

    public sealed record MixPool(IReadOnlyList<MSBE.Part.Enemy> Kinds, IReadOnlyList<PoolBoss> Bosses)
    {
        private static readonly object Lock = new();
        private static readonly List<MSBE.Part.Enemy> Ds3Kinds = [];
        private static readonly List<PoolBoss> Ds3Bosses = [];

        /// <summary>Forgets what an earlier port registered (port-maps start).</summary>
        public static void Clear()
        {
            lock (Lock)
            {
                Ds3Kinds.Clear();
                Ds3Bosses.Clear();
            }
        }

        /// <summary>A DS3 map's ordinary kinds and arena bosses (parts copied: the layout goes on changing).</summary>
        public static void Register(IEnumerable<MSBE.Part.Enemy> kinds, IEnumerable<(BossKind Boss, float Radius, string Name)> bosses)
        {
            lock (Lock)
            {
                foreach (var k in kinds)
                    if (!Ds3Kinds.Any(x => SameKind(x, k)))
                        Ds3Kinds.Add((MSBE.Part.Enemy)k.DeepCopy());
                foreach (var (boss, radius, name) in bosses)
                    if (!Ds3Bosses.Any(b => SameKind(b.Part, boss.Part)))
                        Ds3Bosses.Add(new PoolBoss(boss.DeepCopy(), radius, name, true));
            }
        }

        /// <summary>The registered DS3 kinds and bosses, with <paramref name="more"/> bosses (Elden Ring's rooms).</summary>
        public static MixPool Snapshot(IEnumerable<PoolBoss> more)
        {
            lock (Lock)
                return new MixPool([.. Ds3Kinds], [.. Ds3Bosses, .. more.Where(b => !Ds3Bosses.Any(d => SameKind(d.Part, b.Part)))]);
        }
    }

    private static bool SameKind(MSBE.Part.Enemy a, MSBE.Part.Enemy b) =>
        string.Equals(a.ModelName, b.ModelName, StringComparison.OrdinalIgnoreCase) && a.NPCParamID == b.NPCParamID && a.ThinkParamID == b.ThinkParamID;

    /// <summary>Up to <paramref name="count"/> parts of a list sorted weakest first: one from each of as many equal stretches of it, which one by the map's <paramref name="seed"/>.</summary>
    /// <remarks>Always the first, the last and the same ones between gave every Elden Ring room the same four DS3 enemies, up to PR 633.</remarks>
    private static List<MSBE.Part.Enemy> Spread(IReadOnlyList<MSBE.Part.Enemy> sorted, int count, uint seed)
    {
        if (sorted.Count <= count)
            return [.. sorted];
        return Enumerable.Range(0, Math.Max(0, count)).Select(i =>
        {
            int from = i * sorted.Count / count, to = (i + 1) * sorted.Count / count;
            return sorted[from + (int)((seed * 2_654_435_761u + (uint)i * 40_503u >> 8) % (uint)(to - from))];
        }).ToList();
    }

    private static uint Seed(string name) => name.Aggregate(17u, (h, c) => h * 31 + c);

    /// <summary>
    /// The roster's kinds from two games: half (<see cref="MaxKinds"/>/2) spread over each one's HP, the rest from
    /// whichever has more, then weakest first, so the first waves meet the weakest of both and the strong come later.
    /// A kind without an HP (row unread) sorts by its place in its own list.
    /// </summary>
    public static List<MSBE.Part.Enemy> Mix(IReadOnlyList<MSBE.Part.Enemy> own, IReadOnlyList<MSBE.Part.Enemy> other, Func<int, float> hpOf, string map)
    {
        var a = own.OrderBy(k => hpOf(k.NPCParamID)).ToList();
        var b = other.Where(k => !own.Any(o => SameKind(o, k)) && hpOf(k.NPCParamID) > 0).OrderBy(k => hpOf(k.NPCParamID))
            .ThenBy(k => k.ModelName, StringComparer.Ordinal).ToList();
        int fromA = Math.Min(a.Count, Math.Max(MaxKinds / 2, MaxKinds - b.Count));
        int fromB = Math.Min(b.Count, MaxKinds - fromA);
        return Spread(a, fromA, Seed(map)).Concat(Spread(b, fromB, Seed(map))).OrderBy(k => hpOf(k.NPCParamID)).ToList();
    }

    /// <summary>
    /// Bosses for a room of <paramref name="radius"/>: only those whose own arena is no larger (with 1 m to spare),
    /// not the room's own model, one of each game first when both fit; picked by the room's name so rooms differ.
    /// </summary>
    public static List<BossKind> FittingBosses(IReadOnlyList<PoolBoss> pool, float radius, string ownModel, string roomName, int count)
    {
        var fit = pool.Where(b => b.HomeRadius <= radius + 1f && Drawn(b.Part.ModelName) && !string.Equals(b.Part.ModelName, ownModel, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(b => (b.Part.ModelName, b.Part.NPCParamID)).OrderBy(b => b.Name, StringComparer.Ordinal).ThenBy(b => b.Part.NPCParamID).ToList();
        int seed = (int)(Seed(roomName) % 9973);
        var picks = new List<BossKind>();
        foreach (var side in new[] { true, false })
        {
            var of = fit.Where(b => b.Ds3 == side).ToList();
            if (of.Count > 0 && picks.Count < count)
                picks.Add(of[seed % of.Count].Boss);
        }
        for (int i = 0; picks.Count < count && i < fit.Count; i++)
            if (!picks.Any(p => p.Part == fit[(seed + i) % fit.Count].Part))
                picks.Add(fit[(seed + i) % fit.Count].Boss);
        return picks;
    }

    /// <summary>Removes an earlier build's roster, ready circles and wave points from a layout (Elden Ring maps are re-read from the mod's copy).</summary>
    public static int Strip(MSBE msb, uint entityBase)
    {
        bool Ours(uint id, int from, int to) => id >= entityBase + from && id <= entityBase + to;
        int n = msb.Parts.Enemies.RemoveAll(e => (Ours(e.EntityID, FirstLocal, LastLocal) || Ours(e.EntityID, FirstPartnerLocal, LastPartnerLocal)) && e.Name.EndsWith($"_{e.EntityID - entityBase:D4}", StringComparison.Ordinal));
        n += msb.Regions.Others.RemoveAll(r => Ours((uint)r.EntityID, FirstReadyLocal, FirstReadyLocal + MaxPerMap - 1) && (r.Name ?? "").StartsWith("wave_ready_", StringComparison.Ordinal));
        n += msb.Parts.Players.RemoveAll(p => Ours(p.EntityID, BossArenas.FirstWavePointNumber, BossArenas.FirstWavePointNumber + 29) && p.Name == $"c0000_{p.EntityID - entityBase:D4}");
        return n;
    }

    /// <summary>The darksign_bosses.tsv columns 10-16 for an arena: active flag, wave value flag, bits, fighting flag, ready request flag, ready circle x y z (or zeros).</summary>
    public static string ListColumns(int index, Roster? r) => ListColumnsFor(ActiveFlag(index), r);

    /// <summary><see cref="ListColumns"/> for any arena's run flag.</summary>
    public static string ListColumnsFor(uint activeFlag, Roster? r) => r is null
        ? "\t0\t0\t0\t0\t0\t0 0 0"
        : FormattableString.Invariant($"\t{activeFlag}\t{WaveValue}\t{WaveBits}\t{Fighting}\t{ReadyRequest}\t{r.ReadyAt.X:0.##} {r.ReadyAt.Y:0.##} {r.ReadyAt.Z:0.##}");
}
