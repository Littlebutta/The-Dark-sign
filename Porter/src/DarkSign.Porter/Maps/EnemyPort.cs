using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Places the DS3 map's enemies and bosses in its Elden Ring slot: every DS3 enemy part becomes an Elden Ring enemy
/// part at the same spot, on the same collision, with its DS3 entity ID and entity groups moved to the slot, so the
/// converted event scripts (boss fights, ambushes, death flags, drops) find it.
///
/// Which character stands there: the ported DS3 character when the enemy porter has ported it
/// (darksign_chr_map.tsv), otherwise an Elden Ring stand-in.
///
/// Stand-ins are real Elden Ring placements (model, NpcParam, ThinkParam and the part itself, copied from a vanilla
/// legacy dungeon), picked by what the DS3 enemy is: its NpcParam name ("Lothric Knight") is matched by kind
/// (knight, soldier, dog, skeleton, dragon...) to an Elden Ring enemy of the same kind, earliest dungeon first so the
/// first DS3 areas get early-game enemies. DS3 bosses (enemies whose boss health bar the map's events show) get
/// Elden Ring bosses. DS3's people (the human body c0000, and anyone with a talk script) get Elden Ring people
/// to stand in for them (<see cref="People"/>): they stand where DS3 put them and say nothing, until DS3's
/// equipment and dialogue are ported.
/// </summary>
public static class EnemyPort
{
    /// <summary>An Elden Ring character that can stand somewhere: a vanilla placement, or a ported DS3 character.</summary>
    public sealed record ErEnemy(string Model, int NpcParam, int ThinkParam, string Name, bool Boss, string Source,
        MSBE.Part.EnemyBase? Part = null, MSBE.Model.Enemy? ModelEntry = null)
    {
        public string Kind { get; } = KindOf(Name);
    }

    /// <summary>
    /// Elden Ring's invisible character (its grace talkers and script dummies are this model): what DS3's characters
    /// with nothing to draw are ported on (Enemies.ChrPort.UnseenTemplate).
    /// </summary>
    public const string InvisibleModel = Bonfires.TalkerModel;

    /// <summary>An Elden Ring character nobody sees: the dummy (<see cref="InvisibleModel"/>) or a group's leader (<see cref="Enemies.GroupLeaders"/>).</summary>
    public static bool IsInvisible(string? model) =>
        model is not null && (model.Equals(InvisibleModel, StringComparison.OrdinalIgnoreCase) || Enemies.GroupLeaders.Is(model));

    /// <summary>
    /// Whether someone DS3 never draws has something to say: the talk dummy c1000 or the platoon leader's body c0100 with
    /// a talk script. These are the altars (entity ...790 and ...791 of five maps: Sunlight, Sacrificial, Farron's old
    /// wolf, McDonnell, Velka, the Spears of the Church's and the Purging Monument), the crow of Firelink Shrine's nests,
    /// and a few scenes. Not the bonfires' own (<see cref="Bonfires"/> places those). Up to 1.0.1278 all
    /// were left out with the bonfires', so no altar offered its menu and the crow never spoke.
    /// </summary>
    public static bool IsSpeaker(MSB3.Part.Enemy e, MapId ds3Id) =>
        e.TalkID > 0 && (People.IsDummy(e.ModelName) || e.ModelName.StartsWith("c0100", StringComparison.OrdinalIgnoreCase))
        && (long)e.EntityID - ds3Id.Ds3EntityBase is not (>= Bonfires.TalkerNumber and < Bonfires.TalkerNumber + 20);

    /// <summary>Elden Ring's invisible speaker, as its sites of grace have it.</summary>
    private static readonly ErEnemy Speaker = new(InvisibleModel, Bonfires.GraceNpc, Bonfires.GraceThink, "invisible speaker", false,
        "Elden Ring's sites of grace", Bonfires.NewTalker());

    /// <summary>One DS3 enemy as the port sees it.</summary>
    public sealed record Ds3Enemy(string Model, int NpcParam, string Name, bool Boss, bool Npc);

    /// <summary>The kind of an enemy by its name (shared with the randomizer, which mixes enemies by the same kinds).</summary>
    public static string KindOf(string name) => DarkSign.Randomizer.Logic.EnemyKinds.KindOf(name);

    /// <summary>
    /// Picks who stands in for a DS3 enemy: the ported character if there is one, else the first Elden
    /// Ring placement of the same kind and boss-ness, else the most common one of the same boss-ness.
    /// </summary>
    public sealed class Chooser
    {
        private readonly IReadOnlyList<ErEnemy> _catalog;
        private readonly ChrMap? _ported;
        private readonly ErEnemy? _commonEnemy, _commonBoss;
        private readonly Dictionary<string, int> _bossTurn = new();

        public Chooser(IReadOnlyList<ErEnemy> catalog, ChrMap? ported)
        {
            _catalog = catalog;
            _ported = ported;
            _commonEnemy = catalog.Where(e => !e.Boss).GroupBy(e => e.Model).OrderByDescending(g => g.Count()).Select(g => g.First()).FirstOrDefault();
            _commonBoss = catalog.FirstOrDefault(e => e.Boss);
        }

        /// <summary>DS3 never draws this enemy's model (<see cref="ChrMap.Unseen"/>).</summary>
        public bool Unseen(Ds3Enemy ds3) => Unseen(ds3.Model);

        /// <summary>DS3 never draws this model (<see cref="ChrMap.Unseen"/>).</summary>
        public bool Unseen(string ds3Model) => _ported?.Unseen(ds3Model) == true;

        public ErEnemy? Choose(Ds3Enemy ds3)
        {
            if (ds3.Npc)
                return null;
            if (_ported?.Find(ds3) is { } ported)
                return ported;
            var kind = KindOf(ds3.Name);
            var sameKind = _catalog.Where(e => e.Boss == ds3.Boss && kind.Length > 0 && e.Kind == kind).ToList();
            if (ds3.Boss)
            {
                // Spread bosses over the Elden Ring ones of their kind, so every DS3 boss isn't the same one.
                var pool = sameKind.Count > 0 ? sameKind : _catalog.Where(e => e.Boss).ToList();
                if (pool.Count == 0)
                    return _commonEnemy;
                var key = sameKind.Count > 0 ? kind : "";
                var turn = _bossTurn.GetValueOrDefault(key);
                _bossTurn[key] = turn + 1;
                return pool.DistinctBy(e => e.NpcParam).ElementAt(turn % pool.DistinctBy(e => e.NpcParam).Count());
            }
            return sameKind.FirstOrDefault() ?? _commonEnemy ?? _commonBoss;
        }

        /// <summary>
        /// The DS3 character ported unseen, if it was: on an unseen Elden Ring character (<see cref="IsInvisible"/>), or as a
        /// character of its own with nothing to draw (<see cref="Enemies.UnseenHelpers"/>).
        /// </summary>
        public ErEnemy? PortedUnseen(Ds3Enemy ds3) => _ported?.Find(ds3) is { } p && (IsInvisible(p.Model) || Unseen(ds3)) ? p : null;

        /// <summary>The ported DS3 character for this one, if the enemy porter made it.</summary>
        public ErEnemy? Ported(Ds3Enemy ds3) => _ported?.Find(ds3);

        /// <summary>
        /// The ported character for a person: only a row ported for this very NpcParam. A body ported because its boss
        /// placements fight (Friede) must not put that hostile boss row where DS3 has the same body as a person (Friede
        /// in her chapel, 4500710).
        /// </summary>
        public ErEnemy? PortedPerson(Ds3Enemy ds3) => _ported?.FindPerson(ds3);

        /// <summary>
        /// The ThinkParam a placement gets: for a ported character whose AI was ported, the row ported from the DS3
        /// placement's own NpcThinkParam row (DS3 gives one enemy different goals by placement: a Jailer that patrols,
        /// one that waits); otherwise the character's.
        /// </summary>
        public int ThinkFor(ErEnemy who, int ds3Think)
        {
            // The invisible dummy keeps its own row: DS3's AI isn't ported for a character with no moves.
            if (who.Source != "ported DS3 character" || _ported is null || who.Model.Equals(InvisibleModel, StringComparison.OrdinalIgnoreCase))
                return who.ThinkParam;
            if (_ported.Think(ds3Think, who.Model) is { } own)
                return own;
            // DS3 places one model with another family's AI rows (the Cemetery of Ash's hollows, c1430, mostly run the
            // Hollow Soldiers' 110005 / 110010 / 110060). Rows are ported per character (row / 100 = character), so
            // those have no row on this model; up to 1.0.417 they took the character's first row (143010, a goal
            // DS3 never places there) and circled the player without attacking. An NpcThinkParam row names goals
            // and senses only, so the row ported with the other character serves this one as DS3 does.
            if (_ported.ThinkAny(ds3Think) is { } shared)
            {
                BorrowedThinks++;
                return shared;
            }
            return who.ThinkParam;
        }

        /// <summary>Placements given a DS3 think row ported with another character (see <see cref="ThinkFor"/>).</summary>
        public int BorrowedThinks { get; private set; }

    }

    /// <summary>
    /// The Elden Ring people who stand in for DS3's: vanilla placements of the human body (c0000) in the legacy
    /// dungeons, each with its own look (CharaInitParam), NpcParam and AI. Someone DS3 lets you talk to gets one
    /// Elden Ring lets you talk to (so they are on the player's side), with the talk script taken off; a DS3 human
    /// without a talk script (invaders, hostile humans, summons) gets an Elden Ring human who fights for the
    /// enemies' team. The same DS3 person is the same stand-in on every map.
    /// </summary>
    public sealed class People
    {
        public const string Human = "c0000";
        public IReadOnlyList<ErEnemy> Friendly { get; }
        public IReadOnlyList<ErEnemy> Hostile { get; }

        public People(IEnumerable<ErEnemy> friendly, IEnumerable<ErEnemy> hostile)
        {
            Friendly = friendly.ToList();
            Hostile = hostile.ToList();
        }

        public static bool IsHuman(string model) => model.StartsWith(Human, StringComparison.OrdinalIgnoreCase);

        /// <summary>DS3's invisible dummy character (c1000): talk and menu points, bullet sources.</summary>
        public static bool IsDummy(string model) => model.StartsWith("c1000", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// A DS3 character that is only logic, never seen: the talk dummy (c1000), the invisible platoon leader c0100
        /// ("Patrol Leader - Collective Patrol") and target dummies ("... target dummy character"). An Elden Ring
        /// stand-in there would put a visible enemy where DS3 shows nothing.
        /// </summary>
        public static bool IsLogic(string model, string name) =>
            IsDummy(model) || model.StartsWith("c0100", StringComparison.OrdinalIgnoreCase)
            || name.Contains("dummy", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// A DS3 summon or invader ("... - White Phantom", "... - Mad Phantom", "Dark Spirit ..."): DS3 places them
        /// out of sight, its scripts keep them switched off, and only an event or a summon sign brings them in. One no
        /// script switches would stand there and attack (1.0.340, before the scripts were ported: the player was knocked
        /// down again and again at map 2's start), so only those the scripts switch are placed.
        /// </summary>
        public static bool IsPhantom(string name) =>
            name.Contains("Phantom", StringComparison.OrdinalIgnoreCase) || name.Contains("Dark Spirit", StringComparison.OrdinalIgnoreCase);

        /// <summary>Empty hand, a weapon or shield, a sorcery staff, an incantation seal (DS3: talisman, chime, flame).</summary>
        public const int Empty = 0, Weapon = 1, Staff = 2, Seal = 3;

        /// <summary>Both games' "no weapon" row (fists).</summary>
        public const int Unarmed = 110000;

        /// <summary>
        /// What a human holds, by hand slot: right 1, right 2, left 1, left 2, right 3, left 3 (DS3 has no third),
        /// each <see cref="Empty"/>, <see cref="Weapon"/>, <see cref="Staff"/> or <see cref="Seal"/>.
        /// </summary>
        public sealed record Kit(IReadOnlyList<int> Hands)
        {
            public int Hand(int i) => i < Hands.Count ? Hands[i] : Empty;
            public bool Armed => Hands.Any(h => h != Empty);
        }

        /// <summary>CharaInitParam's hand slots in <see cref="Kit"/>'s order, with Elden Ring's slot type field.</summary>
        public static readonly (string Field, string Type)[] HandFields =
        [
            ("equip_Wep_Right", "wepParamType_Right1"), ("equip_Subwep_Right", "wepParamType_Right2"),
            ("equip_Wep_Left", "wepParamType_Left1"), ("equip_Subwep_Left", "wepParamType_Left2"),
            ("equip_Subwep_Right3", "wepParamType_Right3"), ("equip_Subwep_Left3", "wepParamType_Left3"),
        ];

        /// <summary>
        /// The kind of what a CharaInitParam hand slot names. Slot type 1 (Elden Ring) names an EquipParamCustomWeapon
        /// row, whose baseWepId is the weapon; a weapon ID may carry an upgrade level or an affinity on its row's ID.
        /// A weapon that casts sorceries is a staff (enableMagic), one that casts anything else a seal.
        /// </summary>
        public static int KindOf(PARAM? weapons, PARAM? custom, int value, int slotType = 0)
        {
            if (value <= 0)
                return Empty;
            if (slotType == 1)
            {
                if (custom?[value] is not { } made)
                    return Weapon;
                value = PeopleArmour.Cell(made, "baseWepId");
                if (value <= 0)
                    return Weapon;
            }
            if (value / 10000 * 10000 == Unarmed)
                return Empty;
            var row = weapons?[value] ?? weapons?[value - value % 100] ?? weapons?[value - value % 10000];
            if (row is null)
                return Weapon;
            if (PeopleArmour.Cell(row, "enableMagic") == 1)
                return Staff;
            return new[] { "enableMiracle", "enableVowMagic", "enableSorcery", "enablePyromancy" }.Any(f => PeopleArmour.Cell(row, f) == 1) ? Seal : Weapon;
        }

        /// <summary>What a CharaInitParam row of either game holds (DS3's rows have no third slots and no slot types).</summary>
        public static Kit KitOf(PARAM.Row charaInit, PARAM? weapons, PARAM? custom) =>
            new(HandFields.Select(h => KindOf(weapons, custom, PeopleArmour.Cell(charaInit, h.Field), PeopleArmour.Cell(charaInit, h.Type))).ToList());

        /// <summary>
        /// How badly an Elden Ring human's own fighting fits what DS3 puts in a person's hands (0: fits). The stand-in
        /// keeps its own AI and spells, but its hands hold DS3's weapons, and a hand DS3 leaves empty is emptied
        /// (<see cref="PeopleArmour.Arm"/>). So an AI that draws the weapon of a hand that is now empty, or casts
        /// with a staff or seal that is now a sword, does nothing useful: the Ringed City's Painting Guardians
        /// (curved sword, talisman) stood on Sir Gideon Ofnir, whose AI swaps to his second right-hand weapon and
        /// casts seven spells through a staff, and they put their sword away and drew it again without end (1.0.739,
        /// 2026-11-28; 7 of the 20 hostile humans in the pool were Gideon's placements).
        /// <list type="bullet">
        /// <item>4 for each staff or seal of the stand-in whose hand DS3 doesn't fill with the same kind.</item>
        /// <item>1 for each other hand the stand-in arms that DS3 leaves empty.</item>
        /// <item>2 for a stand-in with nothing in any hand when DS3's person is armed (its AI has no weapon moves).</item>
        /// </list>
        /// </summary>
        public static int Misfit(Kit standIn, Kit ds3)
        {
            int n = !standIn.Armed && ds3.Armed ? 2 : 0;
            for (int i = 0; i < HandFields.Length; i++)
            {
                int own = standIn.Hand(i), given = ds3.Hand(i);
                if (own is Staff or Seal && given != own)
                    n += 4;
                else if (own != Empty && given == Empty)
                    n += 1;
            }
            return n;
        }

        /// <summary>What each hostile stand-in holds on its own row, by its CharaInitParam ID; null: not read.</summary>
        public IReadOnlyDictionary<int, Kit>? Kits { get; set; }

        /// <summary>The <see cref="Misfit"/> of a stand-in for a DS3 person holding <paramref name="holds"/>; 0 when either isn't known.</summary>
        public int MisfitOf(ErEnemy who, Kit? holds) =>
            holds is not null && Kits is not null && who.Part is MSBE.Part.Enemy part && Kits.TryGetValue(part.CharaInitID, out var own) ? Misfit(own, holds) : 0;

        /// <param name="holds">What DS3 puts in a hostile person's hands: the stand-in is picked among those who
        /// fit it best (<see cref="Misfit"/>). Null, or for someone who talks: among them all.</param>
        public ErEnemy? Choose(Ds3Enemy ds3, bool talks, Kit? holds = null)
        {
            var pool = talks ? Friendly : Hostile;
            if (pool.Count == 0 || !IsHuman(ds3.Model))
                return null;
            if (!talks && holds is not null && Kits is not null)
            {
                int least = pool.Min(p => MisfitOf(p, holds));
                pool = pool.Where(p => MisfitOf(p, holds) == least).ToList();
            }
            // Not string.GetHashCode: the pick has to be the same on every run.
            var hash = (uint)ds3.NpcParam * 2654435761u;
            return pool[(int)((hash >> 8) % (uint)pool.Count)];
        }
    }

    /// <summary>
    /// darksign_chr_map.tsv, written by the enemy porter: which DS3 characters it ported and as what.
    /// Lines: "npc &lt;DS3 NpcParam&gt; &lt;ER model&gt; &lt;ER NpcParam&gt; &lt;ER ThinkParam&gt; [name]" for one DS3 NpcParam row, and
    /// "chr &lt;DS3 model&gt; &lt;ER model&gt; &lt;ER NpcParam&gt; &lt;ER ThinkParam&gt; [name]" for any row of a DS3 model, and
    /// "think &lt;DS3 ThinkParam&gt; &lt;ER model&gt; &lt;ER ThinkParam&gt; [name]" for each DS3 NpcThinkParam row ported with
    /// the character's AI (Enemies.AiPort), tab-separated.
    /// </summary>
    public sealed class ChrMap
    {
        public const string FileName = "darksign_chr_map.tsv";
        private readonly Dictionary<int, ErEnemy> _byNpc = new();
        private readonly Dictionary<string, ErEnemy> _byModel = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _npcModels = new(StringComparer.OrdinalIgnoreCase); // ER models with per-NpcParam rows
        private readonly Dictionary<(int, string), int> _think = new();

        /// <summary>The ported NpcThinkParam row for a DS3 placement's own row on this model, if its AI was ported.</summary>
        public int? Think(int ds3Think, string model) => _think.TryGetValue((ds3Think, model.ToLowerInvariant()), out var t) ? t : null;

        /// <summary>The ported NpcThinkParam row for a DS3 row on whichever model it was ported with (the first listed), if any.</summary>
        public int? ThinkAny(int ds3Think) => _thinkAny.TryGetValue(ds3Think, out var t) ? t : null;
        private readonly Dictionary<int, int> _thinkAny = new();
        // By DS3 model too: two DS3 characters use NpcParam 10030 (the group leader c0100 and the dummy c1000).
        private readonly Dictionary<(int Npc, string Ds3Model), ErEnemy> _byNpcModel = new();

        public int Count => _byNpc.Count + _byModel.Count;

        /// <summary>A ported DS3 model's name (c6020 -> Sister Friede), or null.</summary>
        public string? NameOf(string ds3Model) => _byModel.TryGetValue(ds3Model, out var e) ? e.Name : null;

        /// <summary>A ported DS3 model's Elden Ring model (c6020 -> c7xxx), or null.</summary>
        public string? ModelOf(string ds3Model) => _byModel.TryGetValue(ds3Model, out var e) ? e.Model : null;

        /// <summary>
        /// A DS3 model the enemy port found with nothing to draw (the Demon Cleric's orb c3071, the Twin Princes' helper
        /// c5251): DS3 never shows it. With no ported character an Elden Ring stand-in stood there, seen and hostile
        /// (1.0.729: 18 Juvenile Scholars for the orbs in the Catacombs slot).
        /// </summary>
        public bool Unseen(string ds3Model) => _unseen.Contains(ds3Model.Length >= 5 ? ds3Model[..5] : ds3Model);
        private readonly HashSet<string> _unseen = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>A chr map line's kind for one DS3 person's goal scripts (<see cref="Enemies.ChrPort.PortPeopleAi"/>).</summary>
        public const string PersonKind = "person";

        /// <summary>DS3 think row of a person -> DS3's battle goal and logic as ported (null: the stand-in's stays).</summary>
        public IReadOnlyDictionary<int, (int? Battle, int? Logic)> PersonGoals => _personGoals;
        private readonly Dictionary<int, (int? Battle, int? Logic)> _personGoals = new();

        public static ChrMap Parse(IEnumerable<string> lines)
        {
            var map = new ChrMap();
            foreach (var line in lines)
            {
                var p = line.Split('\t');
                if (!line.StartsWith('#') && p.Length >= 4 && p[0] == PersonKind && int.TryParse(p[1], out var personThink))
                {
                    map._personGoals[personThink] = (int.TryParse(p[2], out var b) ? b : null, int.TryParse(p[3], out var l) ? l : null);
                    continue;
                }
                if (!line.StartsWith('#') && p.Length >= 2 && p[0] == "unseen")
                {
                    map._unseen.Add(p[1]);
                    continue;
                }
                if (!line.StartsWith('#') && p.Length >= 4 && p[0] == "think" && int.TryParse(p[1], out var ds3Think) && int.TryParse(p[3], out var erThink))
                {
                    map._think[(ds3Think, p[2].ToLowerInvariant())] = erThink;
                    map._thinkAny.TryAdd(ds3Think, erThink);
                    continue;
                }
                if (line.StartsWith('#') || p.Length < 5 || !int.TryParse(p[3], out var npc) || !int.TryParse(p[4], out var think))
                    continue;
                var name = p.Length > 5 ? p[5] : p[1];
                var enemy = new ErEnemy(p[2], npc, think, name, false, "ported DS3 character");
                if (p[0] == "npc" && int.TryParse(p[1], out var ds3Npc))
                {
                    map._byNpc[ds3Npc] = enemy;
                    map._npcModels.Add(enemy.Model);
                    if (p.Length > 6 && p[6].Length > 0)
                        map._byNpcModel[(ds3Npc, p[6].ToLowerInvariant())] = enemy;
                }
                else if (p[0] == "chr")
                    map._byModel[p[1]] = enemy;
            }
            return map;
        }

        public ErEnemy? FindNpc(Ds3Enemy ds3) =>
            _byNpcModel.TryGetValue((ds3.NpcParam, ds3.Model.ToLowerInvariant()), out var own) ? own with { Boss = ds3.Boss }
            : _byNpc.TryGetValue(ds3.NpcParam, out var e) ? e with { Boss = ds3.Boss } : null;

        /// <summary>
        /// For a person: their own NpcParam's row, or the model's row when the model was ported without per-NpcParam
        /// rows. A model ported with rows for other NpcParams (Friede's two boss stages) doesn't lend them to this one.
        /// </summary>
        public ErEnemy? FindPerson(Ds3Enemy ds3) =>
            FindNpc(ds3) ?? (_byModel.TryGetValue(ds3.Model, out var m) && !_npcModels.Contains(m.Model) ? m with { Boss = ds3.Boss } : null);

        public ErEnemy? Find(Ds3Enemy ds3) =>
            FindNpc(ds3) ?? (_byModel.TryGetValue(ds3.Model, out var m) ? m with { Boss = ds3.Boss } : null);
    }

    /// <param name="Npcs">DS3 people left out.</param>
    /// <param name="People">DS3 people placed (counted in Placed too).</param>
    public sealed record Result(int Placed, int Ported, int StandIns, int Npcs, int Skipped, IReadOnlyList<string> Notes, int People = 0);

    /// <summary>
    /// Adds the DS3 map's enemies to the converted layout. <paramref name="describe"/> says what each DS3 enemy is
    /// (name from its NpcParam, boss or not, NPC or not).
    /// </summary>
    public static Result Place(MSB3 ds3, MSBE msb, MapId ds3Id, MapId erId, Chooser chooser,
        Func<MSB3.Part.Enemy, Ds3Enemy> describe, MSBE.Part.Enemy? fallbackTemplate = null, List<string>? table = null,
        Dictionary<string, string>? partNames = null, People? people = null, IReadOnlyDictionary<string, Seat>? seats = null,
        PeopleArmour? armour = null, TalkPort? talk = null, QuietStandIns? quiet = null, Func<int, int>? ds3Team = null,
        IReadOnlySet<int>? scriptToggled = null, Func<int, People.Kit?>? ds3Kit = null, ILookup<int, int>? styles = null)
    {
        int talking = 0, quieted = 0, onDs3Team = 0, fitted = 0, misfits = 0;
        int dressed = 0, borrowedBefore = chooser.BorrowedThinks;
        int placed = 0, ported = 0, standIns = 0, npcs = 0, skipped = 0, peoplePlaced = 0, seated = 0, sameSeat = 0;
        var takenSeats = new List<Vector3>();
        var peopleUse = new Dictionary<string, int>();
        var notes = new List<string>();
        var collisions = msb.Parts.Collisions.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = msb.Parts.GetEntries().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextInstance = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var standInUse = new Dictionary<string, int>();

        // The states of the map DS3's scripts switch it to (MapStates): their enemies are placed, and the ones that
        // switch carry an entity ID the map's state events turn them on and off by.
        var layers = MapStates.Layers(ds3, ds3Id);
        var states = MapStates.Plan(ds3, ds3Id, erId);
        var stateSwitched = states.Where(t => t.Kind == MapStates.Kind.Enemy).Select(t => t.Ds3Name).ToHashSet(StringComparer.Ordinal);
        int otherState = 0, phantoms = 0, summoned = 0, logic = 0;
        var otherStateNames = new Dictionary<string, int>();
        // A version DS3's scripts switch on and off stays: the scripts pick which version stands (quest state, or a dice
        // roll: Hawkwood sits in one of two spots), and leaving one out makes the person vanish when the script picks
        // it. Only versions no script touches, which would stand forever, are left out.
        // A version of a person each state of the map shows (MapStates) is picked the same way, by the state events.
        // So is one who stands in a world the player can step into (Visits), who is no version of anyone in this one.
        var visitors = Visits.Visitors(ds3, ds3Id);
        bool Scripted(MSB3.Part.Enemy e) => scriptToggled is not null && e.EntityID > 0 && scriptToggled.Contains(e.EntityID) || stateSwitched.Contains(e.Name) || visitors.Contains(e.Name);
        var laterVersions = LaterVersions(ds3.Parts.Enemies.Where(e => !MsbPort.OtherState(e, layers) && !visitors.Contains(e.Name)), describe);
        int scriptedVersions = laterVersions.Count(n => ds3.Parts.Enemies.FirstOrDefault(e => e.Name == n) is { } e && Scripted(e));
        laterVersions.RemoveWhere(n => ds3.Parts.Enemies.FirstOrDefault(e => e.Name == n) is { } e && Scripted(e));
        int scriptedSeats = 0;
        var laterNames = new Dictionary<string, int>();
        // Who walks: a route of its own, or at the head of a platoon (the others follow it).
        var walkers = ds3.Parts.Enemies.Where(e => !string.IsNullOrEmpty(e.WalkRouteName)).Select(e => e.Name)
            .Concat(ds3.Events.PlatoonInfo.Select(p => p.GroupPartsNames.FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? ""))
            .Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        int unseenPlaced = 0, leaders = 0, helpers = 0, speakers = 0;
        foreach (var src in ds3.Parts.Enemies)
        {
            var what = describe(src);
            bool invisible = false;
            if (MsbPort.OtherState(src, layers))
            {
                otherState++;
                otherStateNames[what.Name] = otherStateNames.GetValueOrDefault(what.Name) + 1;
                continue;
            }
            ErEnemy? who;
            bool phantom = what.Npc && People.IsPhantom(what.Name);
            if (phantom && !Scripted(src))
            {
                phantoms++;
                npcs++;
                continue;
            }
            if (laterVersions.Contains(src.Name))
            {
                laterNames[what.Name] = laterNames.GetValueOrDefault(what.Name) + 1;
                npcs++;
                continue;
            }
            if (what.Npc)
            {
                // A person: the ported DS3 character if it has a body of its own (Fire Keeper, Ludleth...). Devin wants
                // DS3's own people at Firelink or nobody (1.0.353), so no Elden Ring person stands in for one. A DS3 human (c0000) with a DS3 look
                // (PeopleArmour) is an Elden Ring person wearing DS3's armour.
                // A hostile one is someone whose own fighting fits the weapons DS3 puts in their hands (People.Misfit).
                var holds = src.TalkID > 0 ? null : ds3Kit?.Invoke(src.CharaInitID);
                who = People.IsHuman(what.Model) ? (armour?.LookFor(src.CharaInitID) is not null ? people?.Choose(what, src.TalkID > 0, holds) : null)
                    : chooser.PortedPerson(what);
                // DS3's talk dummies (bonfire and menu talkers) are not the invisible-dummy port's: bonfires place their own.
                if (who is not null && who.Model.Equals(InvisibleModel, StringComparison.OrdinalIgnoreCase))
                    who = null;
                // Anyone else who talks and is never drawn does so from Elden Ring's own invisible speaker.
                bool speaks = IsSpeaker(src, ds3Id) && talk is not null && talk.For(ds3Id, src.TalkID) > 0;
                if (speaks)
                {
                    who = Speaker;
                    speakers++;
                }
                if (who is not null && holds is not null && people?.Kits is not null)
                {
                    fitted++;
                    if (people.MisfitOf(who, holds) > 0)
                        misfits++;
                }
                if (who is null)
                {
                    npcs++;
                    continue;
                }
            }
            // A character DS3 never draws (a model with nothing to draw, the dummy c1000, the platoon leader c0100) stands
            // on Elden Ring's invisible dummy with DS3's rows, so the scripts that name it find it: the Twin Princes'
            // helper holds Lothric's health and the fight ends on it, dummies own the bullets traps fire. Up to 1.0.79x
            // they were left out (a boss's kept a visible Elden Ring stand-in). A platoon leader stands on Elden Ring's
            // own, which walks (Enemies.GroupLeaders). Anything else that walks a route or leads a platoon is left out:
            // the dummy has no animations to walk with, and would hold its platoon in place.
            else if (People.IsLogic(what.Model, what.Name) || chooser.Unseen(what))
            {
                if (chooser.PortedUnseen(what) is { } dummy && (!dummy.Model.Equals(InvisibleModel, StringComparison.OrdinalIgnoreCase) || !walkers.Contains(src.Name)))
                {
                    if (Enemies.GroupLeaders.Is(dummy.Model))
                        leaders++;
                    else if (!IsInvisible(dummy.Model))
                        helpers++;
                    who = dummy;
                    invisible = true;
                }
                else if (what.Boss && chooser.Unseen(what) && !People.IsLogic(what.Model, what.Name))
                    who = chooser.Choose(what); // the fight ends on it: a stand-in rather than no fight (not ported on the dummy)
                else
                {
                    logic++;
                    skipped++;
                    continue;
                }
            }
            else
                who = chooser.Choose(what);
            if (who is null)
            {
                skipped++;
                continue;
            }
            // A summon waits at DS3's own spot: the place a script warps it to is where it goes once it has been summoned.
            var seat = what.Npc && !phantom ? seats?.GetValueOrDefault(src.Name) : null;
            if (seat is not null)
            {
                // Two versions of one person (DS3 enables one by quest state) share a seat: only the first stands, unless
                // DS3's scripts switch this one on and off (then they decide which one stands).
                if (takenSeats.Any(t => Vector3.Distance(t, seat.Position) < 0.5f) && Scripted(src))
                    scriptedSeats++;
                else if (takenSeats.Any(t => Vector3.Distance(t, seat.Position) < 0.5f))
                {
                    sameSeat++;
                    continue;
                }
                takenSeats.Add(seat.Position);
            }
            var template = who.Part as MSBE.Part.Enemy ?? fallbackTemplate ?? new MSBE.Part.Enemy();
            var part = (MSBE.Part.Enemy)template.DeepCopy();
            MsbPort.CopyCommon(src, part, ds3Id, erId);
            EnemyDrawSwitches.Carry(src, part); // its shadows and fog as DS3 sets them, not the borrowed placement's
            part.EntityID = MapStates.EntityFor(states, MapStates.Kind.Enemy, src.Name, part.EntityID);
            MsbPort.ApplyGroups(part.Unk1);
            // Part names are model_instance, unique in the map.
            var instance = nextInstance.GetValueOrDefault(who.Model, 9000);
            while (names.Contains($"{who.Model}_{instance:D4}"))
                instance++;
            nextInstance[who.Model] = instance + 1;
            part.Name = $"{who.Model}_{instance:D4}";
            part.InstanceID = instance;
            names.Add(part.Name);
            partNames?.TryAdd(src.Name, part.Name);
            part.ModelName = who.Model;
            part.NPCParamID = who.NpcParam;
            part.ThinkParamID = chooser.ThinkFor(who, src.ThinkParamID);
            // A DS3 person on an Elden Ring person's rows: copies with DS3's team and DS3's senses (QuietStandIns.ForPerson),
            // so nobody DS3 has on the player's side fights for Elden Ring's (1.0.636: Firelink's people attacked).
            if (quiet is not null && what.Npc && who != Speaker && who.Source != "ported DS3 character" && ds3Team?.Invoke(src.NPCParamID) is int team and >= 0)
            {
                part.NPCParamID = quiet.ForPerson(who.NpcParam, src.NPCParamID, team, armour?.VigorOf(src.CharaInitID) ?? 0, src.TalkID > 0);
                int standIn = part.ThinkParamID;
                part.ThinkParamID = quiet.ForPersonThink(standIn, src.ThinkParamID);
                // ... and one for each row DS3's scripts switch them to (StyleChanges; the lines name it by Ds3Ids.Think).
                foreach (int style in src.EntityID > 0 && styles is not null ? styles[src.EntityID] : [])
                    quiet.ForPersonThink(standIn, style);
                onDs3Team++;
            }
            // An Elden Ring row with a louder threat level starts Elden Ring's battle music: a quiet copy (QuietStandIns).
            else if (quiet is not null && who != Speaker && who.Source != "ported DS3 character" && quiet.For(who.NpcParam) is var quietRow && quietRow != who.NpcParam)
            {
                part.NPCParamID = quietRow;
                quieted++;
            }
            // DS3's own talk script, converted (TalkPort); a person whose script can't be converted stays silent.
            part.TalkID = what.Npc && talk is not null ? talk.For(ds3Id, src.TalkID) : 0;
            if (part.TalkID > 0)
                talking++;
            part.PlatoonID = src.PlatoonID;
            // An Elden Ring person keeps the look of the placement it was copied from; anything else has none.
            if (!(what.Npc && who.Source != "ported DS3 character"))
                part.CharaInitID = -1;
            // DS3's look: the stand-in's row, dressed in the DS3 armour, is added after port-weapons (PeopleArmour).
            if (what.Npc && People.IsHuman(what.Model) && part.CharaInitID > 0 && armour?.LookFor(src.CharaInitID) is int look)
            {
                armour.StandIns.TryAdd(look, part.CharaInitID);
                part.CharaInitID = look;
                dressed++;
            }
            part.WalkRouteName = ""; // DS3's route is given by RegionPort, once the map's regions are in
            // A ported DS3 character is placed on a copy of some Elden Ring enemy's placement: the effects that
            // placement adds (an ambusher's waiting pose, a sleeper) are that enemy's, not this one's.
            if (who.Source == "ported DS3 character")
                Array.Clear(part.SpEffectSetParamID);
            // The pose DS3 has it wait in until it notices someone (700 and up: the Cathedral's thralls hang, Gundyr
            // kneels). It is the character's own animation and both games keep it here; the game itself plays it, so an
            // enemy that loads after the map's events ran waits as well. The stand-ins have no such DS3 animation.
            part.BackupEventAnimID = who.Source == "ported DS3 character" && !IsInvisible(who.Model) ? src.BackupEventAnimID : -1;
            part.CollisionPartName = collisions.Contains(src.CollisionName ?? "") ? src.CollisionName : "";
            if (seat is not null)
            {
                // DS3's scripts move this person from the holding spot to their seat when the map loads.
                part.Position = seat.Position;
                part.Rotation = seat.Rotation;
                part.CollisionPartName = collisions.Contains(seat.Collision) ? seat.Collision : "";
                seated++;
            }
            // Load and activation settings come from this map, not the dungeon the stand-in was copied from.
            if (msb.Parts.MapPieces.FirstOrDefault()?.TileLoad is { } tile)
                part.TileLoad = tile.DeepCopy();
            part.ChrActivateCondParamID = 0; // some vanilla enemies only appear at night or after an event
            msb.Parts.Enemies.Add(part);
            MsbPort.AddModel(msb.Models.Enemies, who.Model, who.ModelEntry, erId);
            placed++;
            // One row of darksign_enemies.tsv (Randomizer EnemyTables.PlacedFile), so the randomizer knows this spot.
            // People aren't listed: the randomizer must not put a monster where someone stands.
            // Nor the invisible ones: a monster put there would stand where DS3 shows nothing, and the scripts need them there.
            if (!what.Npc && !invisible)
                table?.Add(string.Join('\t', ds3Id, src.Name, src.EntityID, erId, part.Name, part.EntityID, src.ModelName, src.NPCParamID,
                    Clean(what.Name), what.Boss ? 1 : 0, who.Source == "ported DS3 character" ? "ported" : "stand-in", who.Model, who.NpcParam, who.ThinkParam));
            if (phantom)
                summoned++;
            if (what.Npc)
            {
                peoplePlaced++;
                var key = $"{what.Name} -> {who.Name}{(part.TalkID > 0 ? $" (talks, t{src.TalkID})" : src.TalkID > 0 ? " (silent)" : " (hostile)")}";
                peopleUse[key] = peopleUse.GetValueOrDefault(key) + 1;
            }
            else if (invisible)
                unseenPlaced++;
            else if (who.Source == "ported DS3 character")
                ported++;
            else
            {
                standIns++;
                var key = $"{what.Name} -> {who.Name}";
                standInUse[key] = standInUse.GetValueOrDefault(key) + 1;
            }
            if (what.Boss)
                notes.Add($"boss {what.Name} (entity {part.EntityID}) -> {who.Name} ({who.Model}, {who.Source})");
        }
        if (placed > 0)
            notes.Add(EnemyDrawSwitches.Line(msb.Parts.Enemies));
        if (onDs3Team > 0)
            notes.Add($"people: {onDs3Team} on copies of their Elden Ring rows with DS3's team and DS3's senses (QuietStandIns.ForPerson)");
        if (quieted > 0)
            notes.Add($"{quieted} stand-ins placed on quiet copies of their Elden Ring rows (their threat level starts Elden Ring's battle music, QuietStandIns)");
        if (standInUse.Count > 0)
            notes.Add("stand-ins: " + string.Join("; ", standInUse.OrderByDescending(s => s.Value).Take(15).Select(s => $"{s.Key} x{s.Value}")));
        if (otherState > 0)
            notes.Add($"{otherState} left out that belong to another state of the map (on no layer of a state DS3's scripts put the map in): "
                      + string.Join("; ", otherStateNames.OrderByDescending(n => n.Value).Take(12).Select(n => $"{n.Key} x{n.Value}")));
        if (unseenPlaced > 0)
            notes.Add($"{unseenPlaced} DS3 characters DS3 never draws placed unseen, {unseenPlaced - leaders - helpers} on Elden Ring's invisible dummy {InvisibleModel} with DS3's NpcParam rows (boss health holders, dummies the scripts use), {leaders} on its group leader {Enemies.GroupLeaders.Model} (patrols that walk together, groups woken by one watcher) and {helpers} as helpers that attack unseen (the Demon Prince's and the Demon Clerics' fire orbs, the Judicators' spirits)");
        if (logic > 0)
            notes.Add($"{logic} DS3 logic characters left out (not ported on the invisible dummy, or walking a route / leading a platoon, or a target dummy on a body): DS3 shows nothing there");
        if (summoned > 0)
            notes.Add($"people: {summoned} DS3 summons and invaders placed; DS3's scripts keep them switched off until their sign is used or they invade");
        if (phantoms > 0)
            notes.Add($"people: {phantoms} DS3 summons and invaders (White/Mad Phantom, Dark Spirit) left out: no DS3 script switches them, so they would stand there from the start");
        if (scriptedVersions > 0 || scriptedSeats > 0)
            notes.Add($"people: {scriptedVersions} later quest versions and {scriptedSeats} versions sharing a seat placed because DS3's scripts switch them on and off (they pick the version that stands)");
        if (laterNames.Count > 0)
            notes.Add($"people: {laterNames.Values.Sum()} later quest versions of a person left out (no DS3 script switches them, so they would stand forever; the first, lowest talk script, stands): "
                      + string.Join("; ", laterNames.OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => $"{n.Key} x{n.Value}")));
        if (seated > 0)
            notes.Add($"people: {seated} moved from DS3's holding spot to the seat DS3's scripts warp them to"
                      + (sameSeat > 0 ? $"; {sameSeat} other versions of a seated person left out (DS3 shows one by quest state)" : ""));
        if (peopleUse.Count > 0)
            notes.Add("people: " + string.Join("; ", peopleUse.OrderBy(s => s.Key, StringComparer.Ordinal).Take(30).Select(s => $"{s.Key} x{s.Value}")));
        if (fitted > 0)
            notes.Add($"people: {fitted} hostile DS3 humans stand on an Elden Ring human picked for the weapons DS3 puts in their hands (no staff or seal DS3 doesn't give them, no weapon in a hand DS3 leaves empty)"
                      + (misfits > 0 ? $"; {misfits} of them on the nearest fit, none fits fully" : ""));
        if (dressed > 0)
            notes.Add($"people: {dressed} DS3 people wear their DS3 armour (CharaInit {PeopleArmour.CharaInitBase}+, on an Elden Ring person's face and AI)");
        if (speakers > 0)
            notes.Add($"people: {speakers} of them never drawn (a covenant's altar, the crow's voice), on Elden Ring's invisible speaker with DS3's talk script");
        if (talking > 0)
            notes.Add($"people: {talking} DS3 people have their DS3 talk script (TalkID {TalkPort.TalkIdBase}+)");
        if (chooser.BorrowedThinks > borrowedBefore)
            notes.Add($"AI: {chooser.BorrowedThinks - borrowedBefore} placements run a DS3 think row ported with another character (DS3 places them with that family's AI)");
        return new Result(placed, ported, standIns, npcs, skipped, notes, peoplePlaced);
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');

    /// <summary>darksign_er_enemies.tsv rows (Randomizer EnemyTables.ErFile): the catalog's Elden Ring placements.</summary>
    public static IEnumerable<string> CatalogRows(IEnumerable<ErEnemy> catalog) =>
        catalog.Where(c => c.Part is not null && c.Source.StartsWith('m')).Select(c => string.Join('\t', c.Source, c.Part!.Name,
            c.Part.EntityID, c.Model, c.NpcParam, c.ThinkParam, Clean(c.Name), c.Boss ? 1 : 0));

    // ---- What the event scripts say about bosses ----

    /// <summary>
    /// The entity IDs a game's scripts show a boss health bar for: given directly, or passed to the event that shows
    /// it. <paramref name="ds3Layout"/>: DS3's InitializeCommonEvent has no slot argument.
    /// </summary>
    public static HashSet<long> BossEntities(IEnumerable<EMEVD> scripts, bool ds3Layout)
    {
        var list = scripts.ToList();
        var bosses = new HashSet<long>();
        var passed = new Dictionary<long, HashSet<long>>(); // event ID -> parameter source bytes holding a boss
        foreach (var e in list.SelectMany(s => s.Events))
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank != 2003 || ins.ID is not (11 or 80) || ins.ArgData.Length < 8)
                    continue;
                var param = e.Parameters.FirstOrDefault(p => p.InstructionIndex == i && p.TargetStartByte == 4);
                if (param is null)
                    bosses.Add(BitConverter.ToInt32(ins.ArgData, 4));
                else
                    (passed.TryGetValue(e.ID, out var set) ? set : passed[e.ID] = new()).Add(param.SourceStartByte);
            }
        foreach (var ins in list.SelectMany(s => s.Events).SelectMany(e => e.Instructions).Where(i => i.Bank == 2000 && i.ID is 0 or 6))
        {
            // InitializeEvent: slot, event, args. InitializeCommonEvent: [slot,] event, args.
            int eventAt = ins.ID == 6 && ds3Layout ? 0 : 4;
            if (ins.ArgData.Length < eventAt + 4)
                continue;
            var callee = BitConverter.ToUInt32(ins.ArgData, eventAt);
            if (!passed.TryGetValue(callee, out var sources))
                continue;
            foreach (var source in sources)
            {
                var at = eventAt + 4 + (int)source;
                if (at + 4 <= ins.ArgData.Length)
                    bosses.Add(BitConverter.ToInt32(ins.ArgData, at));
            }
        }
        bosses.Remove(0);
        return bosses;
    }

    /// <summary>
    /// Every placement that is part of a boss fight: the boss entities (<see cref="BossEntities"/>) and, for a boss's
    /// own body, its other placements that share one of the boss's entity groups. DS3 gives bosses who speak a talk
    /// script (Sister Friede 4500801/4500800 and Father Ariandel 4500803/4500802 in the Painted World: TalkIDs
    /// 450551, 450552, 450560, 450561), and the port took every placement with a talk script for a person, so neither
    /// was ported or placed and the Friede fight had nobody in it. Ariandel's first-phase placement (4500803) never
    /// shows a health bar; it shares the fight's group 4505800. Friede's chapel placement (4500710, no group) stays a
    /// person. Humans (c0000) are never counted: their look is equipment, not a body the enemy porter can build.
    /// </summary>
    public static HashSet<long> BossEncounter(MSB3 msb, IReadOnlySet<long> bosses)
    {
        var encounter = new HashSet<long>(bosses);
        var bossParts = msb.Parts.Enemies.Where(e => e.EntityID > 0 && bosses.Contains(e.EntityID) && !People.IsHuman(e.ModelName)).ToList();
        var models = bossParts.Select(e => e.ModelName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = bossParts.SelectMany(e => e.EntityGroups).Where(g => g > 0).ToHashSet();
        foreach (var e in msb.Parts.Enemies)
            if (e.EntityID > 0 && models.Contains(e.ModelName) && e.EntityGroups.Any(groups.Contains))
                encounter.Add(e.EntityID);
        return encounter;
    }

    /// <summary>A DS3 placement the port treats as a person: a human, or a talker that is not part of a boss fight.</summary>
    public static bool IsPerson(MSB3.Part.Enemy e, IReadOnlySet<long> encounter) =>
        People.IsHuman(e.ModelName) || e.TalkID > 0 && !encounter.Contains(e.EntityID);

    // ---- Where DS3's scripts move characters ----

    // Character Warp Request, Warp Character and Set Floor, Issue Short Warp Request, Warp Character and Copy Floor:
    // each starts Entity ID, Warp Type, Warp Destination Entity ID.
    private static readonly HashSet<int> CharacterWarps = [3, 40, 41, 42];

    /// <summary>
    /// DS3 character entity -> the entity its scripts first warp it to (Warp Character and Copy Floor and its kin),
    /// with the arguments of parameterised events read from the lines that start them. DS3 keeps most of Firelink
    /// Shrine's people at one spot under the floor and its scripts move each to their seat when the map loads.
    /// </summary>
    public static Dictionary<int, int> EventWarps(IEnumerable<EMEVD> scripts, bool ds3Layout = true)
    {
        var warps = new Dictionary<int, int>();
        foreach (var a in InstructionArgs(scripts, i => i.Bank == 2004 && CharacterWarps.Contains(i.ID), [0, 8], ds3Layout))
            if (a[0] > 0 && a[1] > 0)
                warps.TryAdd(a[0], a[1]);
        return warps;
    }

    /// <summary>
    /// The DS3 character entities whose scripts switch them on or off (Change Character Enable State, 2004[5], directly
    /// or through a parameterised event's arguments). DS3 places every quest version of a person and these lines pick
    /// the one that stands by quest state, and sometimes by a dice roll (Hawkwood sits in one of two spots at Firelink).
    /// </summary>
    public static HashSet<int> ScriptToggled(IEnumerable<EMEVD> scripts, bool ds3Layout = true)
    {
        var toggled = new HashSet<int>();
        foreach (var a in InstructionArgs(scripts, i => i.Bank == 2004 && i.ID == 5, [0], ds3Layout))
            if (a[0] > 0)
                toggled.Add(a[0]);
        return toggled;
    }

    /// <summary>
    /// The think rows DS3's scripts switch a character to (Set Character AI ID, 2004[19]), by its entity: Alva (5100172) gets row
    /// 22240, which smells the player anywhere, once a visitor's fight has begun. A person's rows are copies the maps make
    /// (<see cref="QuietStandIns.ForPersonThink"/>), so a row nobody is placed on had none, and the line named a row Elden Ring lacks.
    /// </summary>
    public static ILookup<int, int> StyleChanges(IEnumerable<EMEVD> scripts, bool ds3Layout = true) =>
        InstructionArgs(scripts, i => i.Bank == 2004 && i.ID == 19, [0, 4], ds3Layout)
            .Where(a => a[0] > 0 && a[1] > 0).Select(a => (Entity: a[0], Think: a[1])).Distinct().ToLookup(a => a.Entity, a => a.Think);

    /// <summary>
    /// The 4-byte arguments at <paramref name="offsets"/> of every instruction that matches, once per line that starts
    /// its event when the event is parameterised (the arguments it receives replace the instruction's own).
    /// </summary>
    private static IEnumerable<int[]> InstructionArgs(IEnumerable<EMEVD> scripts, Func<EMEVD.Instruction, bool> match, int[] offsets, bool ds3Layout)
    {
        var list = scripts.ToList();
        var calls = new Dictionary<long, List<byte[]>>();
        foreach (var ins in list.SelectMany(s => s.Events).SelectMany(e => e.Instructions).Where(i => i.Bank == 2000 && i.ID is 0 or 6))
        {
            int at = ins.ID == 6 && ds3Layout ? 0 : 4;
            if (ins.ArgData.Length < at + 4)
                continue;
            var id = BitConverter.ToUInt32(ins.ArgData, at);
            (calls.TryGetValue(id, out var l) ? l : calls[id] = []).Add(ins.ArgData[(at + 4)..]);
        }
        int need = offsets.Max() + 4;
        foreach (var e in list.SelectMany(s => s.Events))
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                if (!match(ins) || ins.ArgData.Length < need)
                    continue;
                var own = offsets.Select(o => BitConverter.ToInt32(ins.ArgData, o)).ToArray();
                var ps = e.Parameters.Where(p => p.InstructionIndex == k).ToList();
                if (ps.Count == 0)
                {
                    yield return own;
                    continue;
                }
                foreach (var call in calls.GetValueOrDefault(e.ID) ?? [])
                {
                    var values = (int[])own.Clone();
                    foreach (var p in ps)
                        if (p.SourceStartByte + 4 <= call.Length)
                        {
                            int slot = Array.IndexOf(offsets, (int)p.TargetStartByte);
                            if (slot >= 0)
                                values[slot] = BitConverter.ToInt32(call, (int)p.SourceStartByte);
                        }
                    yield return values;
                }
            }
    }

    /// <summary>The parts that are a later quest version of a DS3 person: among the DS3
    /// humans (c0000) whose NpcParam IDs share the hundreds, when one of them talks, every one but the talker with
    /// the lowest talk script (DS3's first state). Groups where nobody talks (enemies in one family) are kept whole.</summary>
    public static HashSet<string> LaterVersions(IEnumerable<MSB3.Part.Enemy> parts, Func<MSB3.Part.Enemy, Ds3Enemy> describe)
    {
        var later = new HashSet<string>(StringComparer.Ordinal);
        var people = parts.Where(p => p.NPCParamID > 0 && People.IsHuman(p.ModelName) && describe(p).Npc && !People.IsPhantom(describe(p).Name));
        foreach (var group in people.GroupBy(p => p.NPCParamID / 100))
        {
            var first = group.Where(p => p.TalkID > 0).OrderBy(p => p.TalkID).ThenBy(p => p.Name, StringComparer.Ordinal).FirstOrDefault();
            if (first is null)
                continue;
            foreach (var p in group)
                if (!ReferenceEquals(p, first))
                    later.Add(p.Name);
        }
        return later;
    }

    /// <summary>Where a seated person stands: the DS3 region or part it is warped to, and a collision near it.</summary>
    public sealed record Seat(Vector3 Position, Vector3 Rotation, string Collision);

    /// <summary>
    /// The seats of DS3 characters that stand at a holding spot (three or more characters at one point, as Firelink
    /// Shrine's people do under its floor) and that the scripts warp somewhere: DS3 moves them there when the map
    /// loads, so they are placed there. The collision is that of the nearest character or start point that isn't
    /// held, within 60 m.
    /// </summary>
    public static Dictionary<string, Seat> Seats(MSB3 ds3, IReadOnlyDictionary<int, int> warps)
    {
        var seats = new Dictionary<string, Seat>(StringComparer.Ordinal);
        bool Held(MSB3.Part p) => ds3.Parts.Enemies.Count(o => Vector3.Distance(o.Position, p.Position) < 0.5f) >= 3;
        var anchors = ds3.Parts.Enemies.Where(e => !Held(e) && !string.IsNullOrEmpty(e.CollisionName)).Select(e => (e.Position, Collision: e.CollisionName))
            .Concat(ds3.Parts.Players.Select(p => (p.Position, Collision: ""))).ToList();
        foreach (var e in ds3.Parts.Enemies)
        {
            if (e.EntityID <= 0 || !warps.TryGetValue(e.EntityID, out var to) || !Held(e))
                continue;
            (Vector3 Pos, Vector3 Rot)? spot =
                ds3.Regions.GetEntries().FirstOrDefault(r => r.EntityID == to) is { } r ? (r.Position, r.Rotation)
                : ds3.Parts.GetEntries().FirstOrDefault(p => p.EntityID == to) is { } p ? (p.Position, p.Rotation) : null;
            if (spot is null)
                continue;
            var near = anchors.Where(a => a.Collision.Length > 0 && Vector3.Distance(a.Position, spot.Value.Pos) < 60)
                .OrderBy(a => Vector3.Distance(a.Position, spot.Value.Pos)).Select(a => a.Collision).FirstOrDefault() ?? "";
            seats[e.Name] = new Seat(spot.Value.Pos, spot.Value.Rot, near);
        }
        return seats;
    }

    // ---- The Elden Ring catalog ----

    // Legacy dungeons in rough order of progression: stand-ins come from the earliest one that has the kind.
    public static readonly string[] CatalogMaps =
    [
        "m18_00_00_00", "m10_00_00_00", "m10_01_00_00", "m14_00_00_00", "m16_00_00_00", "m11_00_00_00",
        "m11_05_00_00", "m35_00_00_00", "m13_00_00_00", "m15_00_00_00", "m12_01_00_00", "m12_02_00_00",
    ];

    /// <summary>Every distinct enemy (model, NpcParam, ThinkParam) placed in Elden Ring's legacy dungeons, with its name.</summary>
    public static List<ErEnemy> BuildCatalog(GameArchives er, PARAM? npcParam, List<string> notes) =>
        BuildCatalog(er, npcParam, notes, out _);

    /// <summary>The team a row of NpcParam fights for, or -1.</summary>
    public static int TeamOf(PARAM? npcParam, int id)
    {
        try { return npcParam?[id] is { } row ? System.Convert.ToInt32(row["teamType"].Value) : -1; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return -1; }
    }

    /// <summary>
    /// Sorts the vanilla human placements into the two pools of <see cref="People"/>. Friendly: has a talk script.
    /// Hostile: no talk script, and on a team the ordinary enemies of the catalog are on (so the game already
    /// treats it as an enemy; summons, corpses and quest phantoms are on other teams and are left out).
    /// </summary>
    public static People SortPeople(IEnumerable<(ErEnemy Who, bool Talks)> humans, IEnumerable<ErEnemy> catalog, Func<int, int> teamOf, List<string> notes,
        Func<ErEnemy, string?>? looksWrong = null)
    {
        var enemyTeams = catalog.Select(c => teamOf(c.NpcParam)).Where(t => t >= 0).ToHashSet();
        var all = humans.ToList();
        // A person must look dressed (1.0.340: a naked man at Firelink).
        var rejected = new Dictionary<string, List<string>>();
        var list = all.Where(h =>
        {
            if (looksWrong?.Invoke(h.Who) is not { } why)
                return true;
            (rejected.TryGetValue(why, out var l) ? l : rejected[why] = []).Add($"{h.Who.Name} ({h.Who.NpcParam}/{h.Who.Part?.CharaInitID})");
            return false;
        }).ToList();
        if (rejected.Count > 0)
            notes.Add("people: left out of the pools: " + string.Join("; ", rejected.Select(r =>
                $"{r.Key} x{r.Value.Count} ({string.Join(", ", r.Value.Distinct().Take(8))})")));
        var friendly = list.Where(h => h.Talks).Select(h => h.Who).DistinctBy(h => (h.NpcParam, h.Part?.CharaInitID)).ToList();
        var hostile = list.Where(h => !h.Talks && enemyTeams.Contains(teamOf(h.Who.NpcParam))).Select(h => h.Who)
            .DistinctBy(h => (h.NpcParam, h.Part?.CharaInitID)).ToList();
        notes.Add($"people: {friendly.Count} Elden Ring people with a talk script and {hostile.Count} hostile humans found to stand in for DS3's "
                  + $"(of {list.Count} human placements; enemy teams {string.Join(",", enemyTeams.OrderBy(t => t))})");
        if (hostile.Count > 0)
            notes.Add("people: hostile humans: " + string.Join("; ", hostile.Take(20).Select(h => $"{h.Name} ({h.NpcParam}, {h.Source})")));
        return new People(friendly, hostile);
    }

    /// <summary>
    /// Why an Elden Ring human placement can't stand in for a DS3 person, or null when it can: its CharaInitParam
    /// row has no body armour, so it stands there bare-chested or naked (1.0.340: the Fire Keeper's spot got Boc the
    /// Seamster, CharaInit 23420, a hood and nothing else). 220 of Elden Ring's 3,273 rows have no body armour.
    /// </summary>
    public static string? PersonLooksWrong(PARAM? charaInit, int chara)
    {
        if (charaInit is null)
            return null;
        if (charaInit[chara] is not { } c)
            return "no CharaInitParam row";
        var body = c.Cells.FirstOrDefault(x => x.Def.InternalName == "equip_Armer")?.Value;
        return body is null or byte[] || System.Convert.ToInt32(body) <= 0 ? "no body armour" : null;
    }

    /// <param name="kitOf">What an Elden Ring CharaInitParam row holds (<see cref="People.KitOf"/>); null: not read,
    /// hostile stand-ins are picked without regard to weapons.</param>
    /// <param name="thinkParam">Elden Ring's NpcThinkParam; when given, a placement whose ThinkParam row isn't in it is left out.
    /// Vanilla Leyndell places a Stray (c4161, NpcParam 41610034) on ThinkParam 41610034, which Elden Ring has no row for:
    /// spawned from the F1 list or chosen as a stand-in, it stood still (no AI). 2026-12-21, gidump spawncheck.</param>
    public static List<ErEnemy> BuildCatalog(GameArchives er, PARAM? npcParam, List<string> notes, out People people, PARAM? charaInit = null,
        Func<PARAM.Row, People.Kit>? kitOf = null, PARAM? thinkParam = null)
    {
        var catalog = new List<ErEnemy>();
        var noThink = new SortedSet<string>(StringComparer.Ordinal);
        var humans = new List<(ErEnemy, bool)>();
        var seen = new HashSet<(string, int, int)>();
        int bystanders = 0;
        var names = npcParam?.Rows.ToDictionary(r => r.ID, r => r.Name ?? "") ?? new();
        foreach (var name in CatalogMaps)
        {
            var id = MapId.Parse(name);
            var msbPath = MapPorter.MsbPath(id);
            if (!er.Contains(msbPath))
                continue;
            MSBE msb;
            try
            {
                msb = MSBE.Read(er.Read(msbPath));
            }
            catch (Exception ex)
            {
                notes.Add($"catalog: {name} doesn't read ({ex.Message})");
                continue;
            }
            var scripts = new List<EMEVD>();
            var eventPath = MapEvents.ScriptPath(id);
            if (er.Contains(eventPath))
                scripts.Add(EMEVD.Read(er.Read(eventPath)));
            if (er.Contains(MapEvents.CommonFunc))
                scripts.Add(EMEVD.Read(er.Read(MapEvents.CommonFunc)));
            var bosses = BossEntities(scripts, ds3Layout: false);
            foreach (var part in msb.Parts.Enemies)
            {
                // Humans (c0000) are NPCs or invaders built from equipment: they stand in for DS3's people, not its enemies.
                if (People.IsHuman(part.ModelName) && part.NPCParamID > 0 && part.CharaInitID > 0)
                    humans.Add((new ErEnemy(part.ModelName, part.NPCParamID, part.ThinkParamID, names.GetValueOrDefault(part.NPCParamID, part.ModelName),
                        false, name, part, msb.Models.Enemies.FirstOrDefault(m => m.Name.Equals(part.ModelName, StringComparison.OrdinalIgnoreCase))), part.TalkID > 0));
                if (People.IsHuman(part.ModelName) || part.TalkID > 0 || part.NPCParamID <= 0)
                    continue;
                if (!seen.Add((part.ModelName, part.NPCParamID, part.ThinkParamID)))
                    continue;
                // Wildlife and helper characters (deer, eagles, talk dummies, bonfires) are nobody's stand-in.
                if (DarkSign.Randomizer.Logic.EnemyKinds.IsBystander(names.GetValueOrDefault(part.NPCParamID, "")))
                {
                    bystanders++;
                    continue;
                }
                if (thinkParam is not null && thinkParam[part.ThinkParamID] is null)
                {
                    noThink.Add($"{names.GetValueOrDefault(part.NPCParamID, part.ModelName)} ({part.ModelName}, {name}, ThinkParam {part.ThinkParamID})");
                    continue;
                }
                var model = msb.Models.Enemies.FirstOrDefault(m => m.Name.Equals(part.ModelName, StringComparison.OrdinalIgnoreCase));
                catalog.Add(new ErEnemy(part.ModelName, part.NPCParamID, part.ThinkParamID,
                    names.GetValueOrDefault(part.NPCParamID, part.ModelName), bosses.Contains(part.EntityID), name, part, model));
            }
        }
        if (bystanders > 0)
            notes.Add($"catalog: {bystanders} wildlife and helper placements left out (deer, eagles, dummies, bonfires)");
        if (noThink.Count > 0)
            notes.Add($"catalog: {noThink.Count} placements left out, their ThinkParam row isn't in Elden Ring (no AI): {string.Join(", ", noThink.Take(6))}");
        people = SortPeople(humans, catalog.Where(c => !c.Boss), id => TeamOf(npcParam, id), notes,
            who => PersonLooksWrong(charaInit, who.Part?.CharaInitID ?? -1));
        if (kitOf is not null && charaInit is not null)
        {
            var kits = new Dictionary<int, People.Kit>();
            foreach (var h in people.Hostile)
                if (h.Part is MSBE.Part.Enemy part && charaInit[part.CharaInitID] is { } row)
                    kits.TryAdd(part.CharaInitID, kitOf(row));
            people.Kits = kits;
            notes.Add($"people: hostile humans' own hands read ({kits.Count} rows: {kits.Values.Count(k => k.Hands.Any(x => x is People.Staff or People.Seal))} cast through a staff or seal, "
                      + $"{kits.Values.Count(k => !k.Armed)} hold nothing)");
        }
        return catalog;
    }

    /// <summary>The Elden Ring map enemies are read from first, for a part to copy when no stand-in has one.</summary>
    public static MSBE.Part.Enemy? AnyEnemyPart(IReadOnlyList<ErEnemy> catalog) => catalog.Select(c => c.Part).OfType<MSBE.Part.Enemy>().FirstOrDefault();
}
