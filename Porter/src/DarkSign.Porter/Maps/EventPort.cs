using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Converts Dark Souls III event scripts (EMEVD) into Elden Ring ones: the doors, levers, elevators, warps, boss
/// fights and triggers of a map. Both games run the same event system, and DarkScript3 documents every instruction
/// of each by name, so the conversion is table-driven: each DS3 instruction is matched to the Elden Ring instruction
/// of the same name (or a known rename: "Object" became "Asset"), and its arguments are carried over by name, with
/// Elden Ring-only arguments at their defaults.
///
/// IDs move with the map: the map's entities, events and flags become the slot's (<see cref="MapId.MoveEntity"/>),
/// DS3's global flags get new Elden Ring flags (<see cref="FlagMap"/>), and warps to a ported DS3 map go to its slot.
///
/// What can't convert is handled so the script still runs: a command with no Elden Ring equivalent becomes a no-op
/// on the same line (so SKIP counts and labels stay right); an event whose conditions or flow can't convert is
/// left out, along with the lines that start it. A cutscene the cutscene port converted (<see cref="Cutscenes"/>)
/// plays under its Elden Ring ID; one it didn't is left out: when it warps it becomes the warp alone. The report
/// counts all of it.
/// </summary>
public sealed class EventPort
{
    /// <summary>
    /// What an instruction argument (or an event parameter) holds. WarpPoint: an entity the player is warped to or
    /// respawns at (moved like any entity; the map port makes each one a spawn point, <see cref="WarpPoints"/>).
    /// ActionButton: an ActionButtonParam row ID (DS3's rows get Elden Ring copies, <see cref="ActionButtons.RowForDs3"/>).
    /// </summary>
    /// <remarks>MusicRegion: a value an event uses only as the region of DS3's music lines (the shared boss events'
    /// track regions). The lines that start the event pass the region's switch flag there instead
    /// (<see cref="MapMusic.Plan.SwitchFor"/>), and the event's music lines set that flag.</remarks>
    public enum Kind { Other, Entity, Flag, FlagRangeStart, FlagRangeEnd, Event, Area, Block, PackedMap, Cutscene, SpEffect, WarpPoint, ActionButton, SignType, ObjAct, MusicRegion, Message, PlaceName, NpcName, ItemLot, Think, Behavior, Sfx, Camera, Sound, Banner, MapContact, Gesture, Shake, Animation }

    private readonly Emedf _ds3, _er;
    private readonly IReadOnlyList<(MapId Ds3, MapId Er)> _maps;
    private readonly FlagMap _flags;

    private readonly Dictionary<(int, int), Mapping?> _mappings = new();
    private readonly Dictionary<long, Dictionary<long, Kind>> _paramKinds = new();
    private readonly HashSet<long> _commonEvents = new();

    public Report Stats { get; } = new();

    /// <summary>
    /// The Elden Ring ID of a DS3 SpEffect, or null to keep the DS3 ID. A ported enemy's DS3 SpEffects live at
    /// 700,000,000 + the DS3 ID (<see cref="Enemies.ChrEffects.SpEffectId"/>), so "Set SpEffect", "Clear SpEffect" and
    /// "IF Character Has SpEffect" must name those rows (Pontiff's sword auras, the Jailer's eye glow swap); an ID
    /// with no ported row stays as it was. Null: every SpEffect ID stays (no regulation to look in).
    /// </summary>
    public Func<long, long?>? SpEffects { get; init; }

    /// <summary>
    /// A move that comes before the usual ones, or null to move the usual way: the boss kits
    /// (<see cref="BossKits"/>) send a boss's characters, flags and events to their own IDs.
    /// </summary>
    public Func<long, Kind, long?>? Override { get; init; }

    /// <summary>
    /// The Elden Ring ID of a DS3 cutscene the cutscene port converted (<see cref="CutscenePort"/>), or null when it
    /// wasn't. Null delegate: no cutscenes were converted, and every cutscene line is left out (a warping one keeps
    /// its warp), as before the cutscene port.
    /// </summary>
    public Func<long, long?>? Cutscenes { get; init; }

    /// <summary>
    /// DS3's music lines (<see cref="MapMusic"/>): a line that switches a music region sets its flag. Null: they stay
    /// no-ops (Elden Ring has none of DS3's music instructions).
    /// </summary>
    public MapMusic.Plan? Music { get; init; }

    /// <summary>The DS3 map whose script is being converted (null: common_func), for the music lines that name a track by ID.</summary>
    public MapId? MusicMap { get; set; }

    /// <summary>The DS3 map whose own script is being converted (null for common events): "Set Current Map Ceremony" names it.</summary>
    public MapId? ScriptMap { get; set; }

    /// <summary>The Elden Ring map the script being converted goes to, whose bank its sounds are in; null for the common events.</summary>
    public MapId? ScriptSlot { get; set; }

    /// <summary>
    /// The posed objects scripts move (<see cref="ScriptPoses"/>): DS3 entity and animation of a "Force Animation
    /// Playback" or "Reproduce Object Animation" line -> the Elden Ring event that swaps in that pose's copy, or null
    /// to convert the line as it is. Null delegate: every such line converts as it is.
    /// </summary>
    public Func<int, int, long?>? PoseSwap { get; set; }

    /// <summary>Lines that start a pose swap (<see cref="PoseSwap"/>).</summary>
    public int PoseSwaps { get; private set; }

    /// <summary>Where DS3 action button prompts get their ActionButtonParam rows; without it they don't convert.</summary>
    public ActionButtons? Buttons { get; init; }

    /// <summary>
    /// Collects the DS3 text numbers the scripts name (<see cref="MapText"/>). The numbers move with or without it:
    /// a text's Elden Ring number follows from its DS3 number alone.
    /// </summary>
    public MapText.Used? Texts { get; init; }

    /// <summary>Where item lots, AI rows and items move (<see cref="Ds3Ids"/>); null: the run's (<see cref="Ds3Ids.Current"/>).</summary>
    public Ds3Ids? Ids { get; init; }

    // DS3's "IF Action Button" family (all start Result Condition Group, Target Entity Type, Target Entity ID, ...).
    private static readonly HashSet<int> ActionButtonIds = [5, 13, 18, 19];

    public sealed class Report
    {
        public int Events, EventsDropped, Instructions, Converted, NoOps;
        /// <summary>SpEffect IDs pointed at a ported row, and ones left at their DS3 ID (no ported row).</summary>
        public int SpEffectsMoved, SpEffectsKept;
        /// <summary>DS3 ActionButtonParam IDs pointed at their Elden Ring copies.</summary>
        public int ActionButtonsMoved;
        /// <summary>DS3 map ceremony lines converted to the map state flags (MapStates).</summary>
        public int CeremonyLines;
        /// <summary>Lines that teach the player a gesture (<see cref="Gestures"/>).</summary>
        public int GesturesTaught;
        /// <summary>DS3 2004[59] lines near a fog wall over a long drop turned into the no-fall-damage effect (ScriptedDrop).</summary>
        public int ScriptedDrops;
        /// <summary>DS3 lines that wait for an enemy to have seen its target without fighting yet (SeenNotFighting).</summary>
        public int SeenChecks;
        /// <summary>Map events started in several slots whose run-once flags were placed together in the saved ranges.</summary>
        public int EventSlotRanges;
        /// <summary>
        /// Range lines whose Elden Ring flags aren't the DS3 range's flags one after another (<see cref="PlaceRanges"/>
        /// couldn't place them together). One wider than a flag block is cut to the DS3 range's length, so a line never
        /// sets or checks flags across blocks (1.0.630's million-flag line closed the game).
        /// </summary>
        public int BrokenRanges;
        /// <summary>Event message and area name numbers pointed at DS3's own text (<see cref="MapText"/>).</summary>
        public int TextsMoved;
        /// <summary>Item lots, AI rows and items pointed at their Elden Ring rows (<see cref="Ds3Ids"/>), and ones left as DS3's.</summary>
        public int IdsMoved, IdsKept;
        /// <summary>Cutscene lines that play a converted cutscene, and ones left out (or kept as their warp).</summary>
        public int CutscenesPlayed, CutscenesLeftOut;
        public SortedSet<long> CutscenesLeftOutIds { get; } = [];
        public SortedSet<long> SpEffectsKeptIds { get; } = [];
        /// <summary>DS3 events left out, each with the first line Elden Ring has no form of ("14005740: 4[26] ...").</summary>
        public SortedDictionary<long, string> DroppedEvents { get; } = new();
        public Dictionary<string, int> Unconverted { get; } = new();
        public List<string> Notes { get; } = [];

        public void Miss(string what) => Unconverted[what] = Unconverted.GetValueOrDefault(what) + 1;

        public override string ToString() =>
            $"{Events - EventsDropped}/{Events} events, {Converted}/{Instructions} instructions converted, {NoOps} no-ops"
            + (ActionButtonsMoved == 0 ? "" : $", {ActionButtonsMoved} DS3 action button rows pointed at their copies")
            + (TextsMoved == 0 ? "" : $", {TextsMoved} messages and area names pointed at DS3's text")
            + (IdsMoved + IdsKept == 0 ? "" : $", item lots, AI rows, items, behaviours, effects and cameras: {IdsMoved} to ported rows, {IdsKept} kept")
            + (SpEffectsMoved + SpEffectsKept == 0 ? "" : $", SpEffects: {SpEffectsMoved} to ported rows, {SpEffectsKept} kept"
                + (SpEffectsKeptIds.Count == 0 ? "" : $" ({string.Join(" ", SpEffectsKeptIds.Take(12))})"))
            + (CutscenesPlayed + CutscenesLeftOut == 0 ? "" : $", cutscenes: {CutscenesPlayed} lines play a ported cutscene, {CutscenesLeftOut} left out"
                + (CutscenesLeftOutIds.Count == 0 ? "" : $" ({string.Join(" ", CutscenesLeftOutIds.Take(12))})"))
            + (CeremonyLines == 0 ? "" : $", {CeremonyLines} map state (ceremony) lines")
            + (ScriptedDrops == 0 ? "" : $", {ScriptedDrops} fog-wall drops made safe (DS3 2004[59] -> no fall damage)")
            + (GesturesTaught == 0 ? "" : $", {GesturesTaught} lines teach a gesture")
            + (SeenChecks == 0 ? "" : $", {SeenChecks} lines ask whether an enemy has seen its target (its behaviour script's mark)")
            + (DroppedEvents.Count == 0 ? "" : $", events left out (mostly a condition with no Elden Ring form): "
                + string.Join("; ", DroppedEvents.Take(12).Select(d => $"{d.Key} ({d.Value})")) + (DroppedEvents.Count > 12 ? $" and {DroppedEvents.Count - 12} more" : ""))
            + (BrokenRanges == 0 ? "" : $", {BrokenRanges} flag range lines NOT consecutive")
            + (Unconverted.Count == 0 ? "" : "; not converted: " + string.Join(", ",
                Unconverted.OrderByDescending(u => u.Value).Take(12).Select(u => $"{u.Key} x{u.Value}")));
    }

    /// <param name="maps">Each ported DS3 map and the Elden Ring map it was ported to (first slot wins).</param>
    public EventPort(Emedf ds3, Emedf er, IReadOnlyList<(MapId Ds3, MapId Er)> maps, FlagMap flags)
    {
        _ds3 = ds3;
        _er = er;
        _maps = maps;
        _flags = flags;
    }

    private sealed record Mapping(Emedf.Instr From, Emedf.Instr To, int[] Source, Kind[] Kinds, bool WarpOnly);

    /// <summary>
    /// The Elden Ring instruction each DS3 cutscene instruction plays a converted cutscene with. Elden Ring has one
    /// "and Warp" form (Area Entity ID = DS3's Point Entity ID, Map ID = the slot), so DS3's time-period, ceremony and
    /// second-point variants become it; the ones that don't warp become "Play Cutscene to Player". What DS3 does on
    /// top (change the time period or ceremony, turn the player) has no Elden Ring form here and is left out.
    /// </summary>
    private static readonly Dictionary<string, string> CutsceneForms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Play Cutscene to All"] = "Play Cutscene To All",
        ["Play Cutscene to Player"] = "Play Cutscene to Player",
        ["Play Cutscene and Rotate Player Around Vertical Axis"] = "Play Cutscene to Player",
        ["Play Cutscene and Change Time Period"] = "Play Cutscene to Player",
        ["Play Cutscene to Player and Change Current Map Ceremony"] = "Play Cutscene to Player",
        ["Play Cutscene and Warp All Players"] = "Play Cutscene to Player and Warp",
        ["Play Cutscene and Warp Player"] = "Play Cutscene to Player and Warp",
        ["Play Cutscene, Change Time Period and Warp Player"] = "Play Cutscene to Player and Warp",
        ["Play Cutscene, Change Map Ceremony and Warp Player"] = "Play Cutscene to Player and Warp",
        ["Play Ongoing Cutscene and Warp Player"] = "Play Cutscene to Player and Warp",
        ["Play Cutscene and Warp Player + UNKNOWN 2002[12]"] = "Play Cutscene to Player and Warp",
    };

    private readonly Dictionary<(int, int), Mapping?> _cutsceneMappings = new();

    /// <summary>The mapping that plays the cutscene (<see cref="CutsceneForms"/>), or null for any other instruction.</summary>
    private Mapping? CutsceneMappingFor(int bank, int id)
    {
        if (_cutsceneMappings.TryGetValue((bank, id), out var cached))
            return cached;
        Mapping? m = null;
        if (_ds3.Get(bank, id) is { } from && CutsceneForms.TryGetValue(from.Name, out var toName) && _er.Get(toName) is { } to)
            m = Build(from, to, warpOnly: false, cutscene: true);
        return _cutsceneMappings[(bank, id)] = m;
    }

    /// <summary>
    /// DS3's Playback Method flags in Elden Ring's: bit 1 (unskippable) is the same; DS3's fade-out (8) is left out.
    /// DarkScript3: DS3 0/2/8/10, Elden Ring 0/2/16/18. Up to 1.0.47x DS3's 8 became Elden Ring's 16, and the Dancer's
    /// intro (the one boss intro DS3 plays with 8 for the host) left the screen black when it ended: DS3 fades back
    /// in by itself after the cutscene's warp, Elden Ring stays faded out until the script does something about it.
    /// Elden Ring's own scripts (14 read on 2026-11-19) use 16 only where the script then moves the player far away
    /// or loads another map, never with a boss intro, which they all play with 0.
    /// </summary>
    public static long PlaybackMethod(long ds3) => ds3 & 2;

    // DS3 instructions whose Elden Ring counterpart has another name (checked by hand against both definitions).
    private static readonly Dictionary<string, string> Renamed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["(De)activate Object"] = "Change Asset Enable State",
        ["(De)activate Map Hit"] = "Change Map Hit Enable State",
        ["(De)activate Generator"] = "Set Generator State",
        ["Start Enemy Generator"] = "Invoke Enemy Generator",
        ["Set Temporary Player Respawn Point"] = "Set Player Respawn Point",
        ["(De)activate ObjAct (Assign IDx)"] = "Set ObjAct State (Assign IDx)",
        ["Display Decorated Boss Health Bar"] = "Display Boss Health Bar",
        ["Handle Boss Defeat"] = "Handle Boss Defeat and Display Banner",
        ["Change Character HitMask"] = "Change Character Hitmask",
        ["Request Animation Playback"] = "Force Animation Playback",
        ["Character Warp Request"] = "Issue Short Warp Request",
        ["Display Message"] = "Display Blinking Message",
        // DS3's online-world check is Elden Ring's world-type check: DS3's "Is Not In" (0 = in your own world, 1 =
        // in someone else's) holds the same values as Elden Ring's World Type (0 Own World, 1 Other World), and the
        // one remaining byte argument pairs with the other. Nearly every DS3 boss fight, door and NPC event asks it.
        ["IF Player Is Not In Own World (Excludes Arena)"] = "IF Player Is In World Type",
        ["GOTO IF Player Is Not In Own World (Excludes Arena)"] = "GOTO IF Player Is In World Type",
        ["END IF Player Is Not In Own World (Excludes Arena)"] = "END IF Player Is In World Type",
        // DS3 keeps both forms; Elden Ring only "IF Damage Type", whose Damage Type 0 (Unspecified, its default) is
        // any hit: what "Damaged By" asks. NPCs that turn hostile when hit and bosses woken by a hit wait on it.
        ["IF Character Damaged By"] = "IF Damage Type",
        // The same instruction under the name each game's DarkScript3 definitions give it: same bank and number,
        // same argument layout (compared 2026-11-29). Until then both were "not converted": 12 generator lines over
        // Smouldering Lake, Archdragon Peak, the Dreg Heap and the Ringed City were no-ops (the enemies they bring in
        // never came), and the 2 events that wait on the condition were left out whole.
        ["Make Enemy Appear Event"] = "Invoke Enemy Generator",                    // 2003[54] in both
        ["IF Object Backread -- UNKNOWN 5[11]"] = "IF Asset Ratio Backread",       // 5[11] in both
        // DS3 has two forms that turn a collision on or off; this one also rebuilds the navmesh over it. Elden Ring
        // kept only the plain form (2011[01], same two arguments). 24 lines in the Painted World and the Dreg Heap
        // (floors and walls that give way) were no-ops, so those collisions stayed as the map file has them.
        ["Activate Hit and Create Navimesh"] = "Activate Hit",
        // DS3 2005[19] breaks an object outright (one argument, the object). Elden Ring has no 2005[19]; its scripts
        // break an asset with 2005[01] Request Asset Destruction (asset, slot 1: see FixedArguments). Until 1.0.863
        // the 9 lines over 3 maps were no-ops: the Dreg Heap's rubble ledge and stained glass never gave way under
        // the player (15005510, 15005520), so there was no fall into the church below.
        ["Destroy Object"] = "Request Asset Destruction",
        // DS3's sign and invasion for a player who isn't embered; Elden Ring asks for no such state (SignType).
        ["Place NPC Summon Sign (Works For Non-Embered Players)"] = PlaceSign,
    };

    private const string PlaceSign = "Place NPC Summon Sign";

    /// <summary>
    /// The kinds of sign "Place NPC Summon Sign" (2003[25] in both games) can place, from the programs' own tables (DS3
    /// 1.15.2 +0x464c0f0, 22 kinds; Elden Ring 2.7.2 +0x3b18230, 31 kinds, with Japanese names). DS3 lends a character of
    /// the map the kinds players use, 0 "white summon" and 1 "red invasion"; Elden Ring has kinds of their own for that, 20
    /// "white summon_NPC" and 21 "red invasion A_NPC". Its 0 and 1 are for players online, so a sign ported as one of
    /// those would never come up. The rest (a red duel sign, 2) mean the same.
    /// </summary>
    public static long SignType(long ds3) => ds3 switch { 0 => 20, 1 => 21, _ => ds3 };

    /// <summary>
    /// 2004[31], a character's contact with the map (floors and walls). Both games' DarkScript3 definitions call its value
    /// "Disabled", but the programs read it the opposite way round: DS3 1.15.2 (+0x7ab7c8) takes 1 as "contact off", Elden
    /// Ring 2.7.2 (+0x569efe, setter +0x3c8180) takes 0 as "contact off". The games' own scripts agree: DS3 gives 1 with
    /// gravity off and 0 with gravity on (86 and 77 of 163 lines), Elden Ring 0 with gravity off and 1 with gravity on (14
    /// and 28 of 42). Copied as it was, every enemy that climbs, drops or hangs before it attacks (common_func 20005202,
    /// 20005205 and the like, some 250 of them) had its gravity back but no floor, and fell out of the map.
    /// </summary>
    private static bool IsMapContact(Emedf.Instr line, Emedf.Arg arg) =>
        (line.Bank, line.Id) == (2004, 31) && arg.Name.Equals("Disabled", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Lines both programs do the same thing for under the same number with the same arguments, though DarkScript3 names
    /// them differently or doesn't know them. Read on 2026-12-24 in the two programs' own line tables (DS3 1.15.2 bank
    /// 2004 at +0x7aa74c, bank 4 at +0x7ac5ec; Elden Ring 2.7.2 at +0x56976f and +0x56bba6), where DS3's still carries
    /// its commands' names. The arguments pair by place.
    /// <list type="bullet">
    /// <item>2004[39] (character, off/on): DS3's own name is ChrCmd_SetColiEnable, Elden Ring's "Change Character
    /// Collision State". DarkScript3 calls DS3's "Set Character Animation State", so all 242 lines were no-ops: bosses,
    /// riders and enemies that wait hidden or on top of each other (the Storm King's rider, Lothric on his brother's
    /// back, Friede's other forms) kept a solid body.</item>
    /// <item>4[15] (group, character, dead/alive, comparison, share): the share form of 4[00] "IF Character Dead/Alive"
    /// in both programs. DarkScript3 calls DS3's "IF Character DrawGroup State", and it counted as met: Wolnir called
    /// his next skeletons without waiting for the last ones to die (13805824).</item>
    /// <item>2004[54] (character, off/on): ChrCmd_SetAlwaysDraw, the same flag line in Elden Ring; unnamed there.</item>
    /// <item>2004[57] (character): gives the character's breakable parts (2004[22]) their health back, the same code in
    /// both; Wolnir's bracelets.</item>
    /// </list>
    /// </summary>
    private static readonly HashSet<(int Bank, int Id)> SameLine = [(2004, 39), (4, 15), (2004, 54), (2004, 57)];

    /// <summary>
    /// Events of DS3's that must not run here, and why. 14000100 is a new game's opening: the first time Cemetery of Ash
    /// loads it plays the player rising from the coffin and puts them there. A DS3 run starts in Firelink Shrine, and
    /// the menus' warps to Gundyr, the shrine and the boss rush load the same map: each would end in the coffin.
    /// </summary>
    private static readonly Dictionary<long, string> NotHere = new() { [14000100] = "the opening in the coffin; a DS3 run starts in Firelink Shrine" };

    /// <summary>
    /// "IF Ongoing Cutscene Finished" (3): DS3 waits with it for a cutscene its script goes on beside. Elden Ring's scripts
    /// stand still until a cutscene is over, so in the main group there is nothing left to wait for. Up to 1.0.13xx its
    /// one use besides the opening, the Fire Keeper putting out the First Flame (m41 14100100), took that ending and the
    /// one where she is struck down out of the game.
    /// </summary>
    private const int CutsceneFinished = 31;

    /// <summary>"Award Achievement" (2003), the same line in both games.</summary>
    private const int AwardAchievement = 28;

    /// <summary>
    /// DS3's "Award Gesture" (2003[77]: which gesture as a short, 3, its goods row) and Elden Ring's (2003[71]: a
    /// <see cref="Gestures.Param"/> row).
    /// </summary>
    private const int AwardGestureDs3 = 77, AwardGestureEr = 71;

    /// <summary>
    /// DS3 2003[73] and its form shared online, 2003[75] (which flag, off/on): turns the running event's own flag on or
    /// off (0x457bf0 answers the event's number for 1 and up). An ambush or a boss's phase notes with it that it has
    /// happened while its event still runs. Elden Ring says it as Set Event Flag, 2003[66] and online 2003[69], with
    /// flag type 2 (the event's own, with its slot) and number 0.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, int> OwnFlagLines = new Dictionary<int, int> { [73] = 66, [75] = 69 };

    /// <summary>
    /// DS3 4[28]: a character disguised (Chameleon, the Young White Branch) as the thing of one effect number. Elden Ring
    /// has no such line, but asks for any character state with 4[34], and being disguised is state 95 in both games (DS3's
    /// two items, Elden Ring's Mimic's Veil; <see cref="SpEffectPort"/> keeps it on DS3's). Which thing it is can't be
    /// asked. The Ringed City's "Show Your Humanity" is DS3's one use of the line (m51_00 event 15105520, a ladder comes
    /// down), and there every disguise is the humanity it asks for (MapMimicryEstablishmentParam 510000004: 1000 in 1000).
    /// </summary>
    private const string DisguisedCheck = "IF Character Chameleon";
    public const int DisguisedState = 95;

    /// <summary>
    /// Elden Ring arguments a DS3 instruction has nothing to fill, where Elden Ring's default (0) isn't what DS3's
    /// instruction does: (DS3 instruction) -> (Elden Ring argument, value). Request Asset Destruction's slot is 1 in
    /// Elden Ring's own scripts, and in DS3's calls of its 2005[01] that break a whole object.
    /// </summary>
    private static readonly Dictionary<string, (string Arg, long Value)> FixedArguments = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Destroy Object"] = ("Slot Number", 1),
        // DS3's line without a banner shows the plain boss banner (Ds3Banners).
        ["Handle Boss Defeat"] = ("Banner Type", Ds3Banners.Type(Ds3Banners.BossDefeated)),
        [DisguisedCheck] = ("State Info", DisguisedState),
        // Elden Ring's extra argument: 1 asks for the effect its own open-air and dungeon areas put on the player where
        // signs are allowed (state 418, read at +0x50acd0). DS3's maps have none; their scripts decide where signs appear.
        [PlaceSign] = (SignRestricted, 0),
        ["Place NPC Summon Sign (Works For Non-Embered Players)"] = (SignRestricted, 0),
    };

    private const string SignRestricted = "Should Multiplayer Restrictions Apply";

    // DS3 "Number of Clients of Type" (SKIP 1003[14], GOTO 1003[15], END 1003[16]): Elden Ring only counts co-op
    // clients (1003[09], [109], [10]). Client type 0 (Co-op) becomes that. Type 1 is the host (see HostCount), always
    // one in a world the player owns; type 2 is never in a ported world. Type 1 compared equal to 0 (DS3's only form) becomes
    // Elden Ring's host check (HostChecks); anything else is decided here: an unconditional skip, goto or end, or a no-op.
    private static readonly Dictionary<int, (int CoopId, int AlwaysId)> ClientChecks = new()
    {
        [14] = (9, 3), [15] = (109, 103), [16] = (10, 4),
    };

    // DS3 SKIP/GOTO/END IF Number of Clients of Type (14/15/16) -> Elden Ring SKIP/GOTO/END IF Map Has Permission
    // To Update (203/204/205), for DS3's host-only lines (see ClientCheck).
    private static readonly Dictionary<int, int> HostChecks = new() { [14] = 203, [15] = 204, [16] = 205 };

    // DS3 cutscene instructions that also warp the player: ported as the warp alone until cutscenes are.
    private static readonly HashSet<string> CutsceneWarps = new(StringComparer.OrdinalIgnoreCase)
    {
        "Play Cutscene and Warp Player", "Play Cutscene and Warp All Players", "Play Cutscene, Change Time Period and Warp Player",
        "Play Cutscene, Change Map Ceremony and Warp Player", "Play Ongoing Cutscene and Warp Player",
        "Play Cutscene and Warp Player + UNKNOWN 2002[12]", "[Dummy] Play Cutscene and Warp Player",
    };

    public static string Normalize(string name)
    {
        var n = name.ToLowerInvariant().Replace("objects", "assets").Replace("object", "asset").Replace("entity", " ");
        return string.Join(' ', n.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string RenameRules(string name) =>
        name.Replace("Objects", "Assets").Replace("Object", "Asset").Replace("Hollow Arena", "Arena")
            .Replace("Player In/Outside Area", "In/Outside Area");

    /// <summary>What an argument holds, from its name in the instruction definitions.</summary>
    public static Kind KindOf(string argName)
    {
        var n = argName.ToLowerInvariant();
        if (n.Contains("cutscene id"))
            return Kind.Cutscene;
        if (n.Contains("action button param"))
            return Kind.ActionButton;
        // Text by number (MapText): the "Message ID" of the dialog, status and message lines is event text; DS3's
        // "Area Name Message ID" (Display Area Welcome Message) is a place name. Not "Help Message ID" (an action
        // button's prompt: ActionButtons) or "Event Message ID" (a message a character carries, not text).
        if (n == "message id")
            return Kind.Message;
        if (n == "area name message id")
            return Kind.PlaceName;
        // A boss health bar's name (Display Boss Health Bar): an NpcName number (MapText.Name).
        if (n == "name id")
            return Kind.NpcName;
        // Lots the scripts award (Award Item Lot, Spawn Snuggly Item, Initialize Crow Trade) and the NpcThinkParam row
        // "Set Character AI ID" switches a character to: ported rows (Ds3Ids). Item IDs move with their type (MoveItem).
        if (n == "item lot id")
            return Kind.ItemLot;
        if (n == "ai id")
            return Kind.Think;
        // The behaviour row "Shoot Bullet" and "Create Damaging Object/Asset" fire, by row ID (AttackParamPort.PortScriptRow).
        if (n == "behavior id")
            return Kind.Behavior;
        // An effect the script spawns by ID ("Spawn Oneshot SFX", "Create Object-following SFX"): converted by
        // port-weapons into the common binder with the map effects (MapSfx table, Ds3Ids.Sfx).
        if (n == "sfx id")
            return Kind.Sfx;
        // "Play SE": sounds the port numbers itself (ScriptSounds).
        if (n == "sound id")
            return Kind.Sound;
        // "Force Animation Playback", "Rotate Character": three numbers of the human body move (PeoplePoses.OwnNumbers).
        if (n is "animation id" or "play animation id")
            return Kind.Animation;
        // "Set Camera Vibration": the shake's number (CameraShakes).
        if (n == "vibration id")
            return Kind.Shake;
        // "Award Gesture Item": which gesture, by DS3's number (Gestures).
        if (n == "gesture index")
            return Kind.Gesture;
        // "Display Banner", "Handle Boss Defeat and Display Banner": the games number them differently (Ds3Banners).
        if (n == "banner type")
            return Kind.Banner;
        // "Place NPC Summon Sign": so are the kinds of sign (SignType).
        if (n == "sign type")
            return Kind.SignType;
        // "Change Camera": LockCamParam rows (Enemies.LockCams).
        if (n is "normal camera id" or "locked camera id")
            return Kind.Camera;
        // Where the player lands: Warp Player's "Initial Area (Entity) ID", the respawn point, and the point a
        // cutscene warps the player to (DS3's "Play Cutscene and Warp Player").
        // "IF ObjAct Event Flag" (5[02], both games) names the ObjAct map event by its entity ID (DS3's lever
        // events wait on 3004202, the ObjAct's own entity; its flag field is 0 or another flag), not by a flag.
        // Moved as a flag it only matched the moved ObjAct while the slot kept the map's flag block: in the
        // Painted World slot (m19_70 keeps none) every lever and lever door waited on a flag nothing set, so
        // the Ariandel village lift and the doors and gates its levers open never moved (2026-11-20).
        if (n == "objact event flag")
            return Kind.Entity;
        if (n.Contains("initial area") || n.Contains("respawn point") || n.Contains("respawn area") || n == "point entity id")
            return Kind.WarpPoint;
        if (n.Contains("flag") && !n.Contains("state") && !n.Contains("type") && !n.Contains("bit") && !n.Contains("comparison")
            && !n.Contains("number") && !n.Contains("operation"))
            return n.Contains("start") || n.Contains("first") || n.EndsWith(" min") ? Kind.FlagRangeStart // "Min", "Max": one of them at random (2003[17])
                : n.Contains("end") || n.Contains("last") || n.EndsWith(" max") ? Kind.FlagRangeEnd
                : Kind.Flag;
        if (n == "event id" || n.EndsWith(" event id"))
            return Kind.Event;
        if (n == "area id")
            return Kind.Area;
        if (n == "block id")
            return Kind.Block;
        if (n == "speffect id")
            return Kind.SpEffect;
        // DS3 "Object Parameter ID" / Elden Ring "ObjAct Param ID" (Initialize ObjAct, Set ObjAct State): an
        // ObjActParam row, which the object port moves (ObjectPort.ObjActRow).
        if (n.Contains("objact param") || n == "object parameter id")
            return Kind.ObjAct;
        if (n == "map id")
            return Kind.PackedMap;
        if (n.Contains("entity"))
            return Kind.Entity;
        return Kind.Other;
    }

    private Mapping? MappingFor(int bank, int id)
    {
        if (_mappings.TryGetValue((bank, id), out var cached))
            return cached;
        Mapping? m = null;
        var from = _ds3.Get(bank, id);
        if (from is not null && SameLine.Contains((bank, id)))
        {
            // Elden Ring's name for it, or DS3's where DarkScript3 has none.
            var same = _er.Get(bank, id) ?? from;
            if (same.Args.Count == from.Args.Count && same.Args.Zip(from.Args).All(p => p.First.Offset == p.Second.Offset && p.First.Size == p.Second.Size))
                m = new Mapping(from, same, [.. Enumerable.Range(0, same.Args.Count)], [.. same.Args.Select(a => KindOf(a.Name))], false);
        }
        else if (from?.Name.Equals(DisguisedCheck, StringComparison.OrdinalIgnoreCase) == true)
        {
            // Group, character, effect number, is disguised -> group, character, state, should have, comparison, how many (1).
            if (_er.Get(4, 34) is { Args.Count: 6 } state && from.Args.Count == 4)
                m = new Mapping(from, state, [0, 1, -1, 3, -1, -1], [.. state.Args.Select(a => KindOf(a.Name))], false);
        }
        else if (from is not null)
        {
            var warpOnly = CutsceneWarps.Contains(from.Name);
            var to = warpOnly ? _er.Get(2003, 14)
                : _er.Get(Renamed.GetValueOrDefault(from.Name) ?? from.Name) ?? _er.Get(RenameRules(from.Name));
            if (to is not null)
                m = Build(from, to, warpOnly);
        }
        return _mappings[(bank, id)] = m;
    }

    private static readonly HashSet<string> Trivial = ["id", "the", "of", "to", "type", "number", "target", "(s)", "(m)", "(deg)"];

    private static bool IsTypeArg(string normalized) => normalized.Split(' ').Contains("type");
    private static bool IsStateArg(string normalized) => normalized.Split(' ').Contains("state");

    private static HashSet<string> Tokens(string normalized) =>
        normalized.Replace("parameter", "param").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !Trivial.Contains(t)).ToHashSet();

    /// <summary>
    /// Pairs each Elden Ring argument with the DS3 argument that fills it: same name first; then, for arguments that
    /// hold an ID of the same kind (entity, flag...), the only one of that kind left; then the best shared words
    /// ("Desired Flag State" / "State"). Arguments with no partner keep Elden Ring's default.
    /// </summary>
    private static Mapping Build(Emedf.Instr from, Emedf.Instr to, bool warpOnly, bool cutscene = false)
    {
        var used = new bool[from.Args.Count];
        var source = Enumerable.Repeat(-1, to.Args.Count).ToArray();
        var kinds = new Kind[to.Args.Count];
        string Want(int i)
        {
            var w = Normalize(to.Args[i].Name);
            // A warp's arrival point: DS3 says Point Entity ID; Elden Ring's warp and cutscene warp say Area (Entity) ID,
            // which without "entity" would read as DS3's Area ID (the map's area number).
            return warpOnly && w == "initial area id" || cutscene && to.Args[i].Name.Equals("Area Entity ID", StringComparison.OrdinalIgnoreCase) ? "point id" : w;
        }
        // 1. Same name.
        for (int i = 0; i < to.Args.Count; i++)
            for (int j = 0; j < from.Args.Count; j++)
                if (!used[j] && Normalize(from.Args[j].Name) == Want(i))
                {
                    source[i] = j;
                    used[j] = true;
                    break;
                }
        // 2. The only remaining argument of the same ID kind.
        for (int i = 0; i < to.Args.Count; i++)
        {
            if (source[i] >= 0)
                continue;
            var kind = KindOf(to.Args[i].Name);
            if (kind is Kind.Other or Kind.Area or Kind.Block or Kind.PackedMap)
                continue;
            var free = Enumerable.Range(0, from.Args.Count).Where(j => !used[j] && KindOf(from.Args[j].Name) == kind).ToList();
            var wanting = Enumerable.Range(0, to.Args.Count).Count(k => source[k] < 0 && KindOf(to.Args[k].Name) == kind);
            if (free.Count == 1 && wanting == 1)
            {
                source[i] = free[0];
                used[free[0]] = true;
            }
        }
        // 3. Most shared words, best pair first across all the arguments left (so "Desired Flag State" takes "Flag
        // State" before "Target Event Flag Type" can). A "type" argument never takes a "state" one, or the reverse.
        while (true)
        {
            int bi = -1, bj = -1, bestScore = 0;
            for (int i = 0; i < to.Args.Count; i++)
            {
                if (source[i] >= 0)
                    continue;
                var wantName = Want(i);
                var want = Tokens(wantName);
                for (int j = 0; j < from.Args.Count; j++)
                {
                    if (used[j] || Emedf.SizeOf(from.Args[j].Type) != Emedf.SizeOf(to.Args[i].Type) && from.Args[j].Type != 6 && to.Args[i].Type != 6)
                        continue;
                    var name = Normalize(from.Args[j].Name);
                    if (IsTypeArg(wantName) != IsTypeArg(name) && (IsStateArg(wantName) || IsStateArg(name)))
                        continue;
                    var score = Tokens(name).Intersect(want).Count();
                    if (score > bestScore)
                        (bi, bj, bestScore) = (i, j, score);
                }
            }
            if (bi < 0)
                break;
            source[bi] = bj;
            used[bj] = true;
        }
        // 4. One argument left on each side, of the same size ("CharInitParam ID" / "Character Param ID").
        var openTo = Enumerable.Range(0, to.Args.Count).Where(i => source[i] < 0).ToList();
        var openFrom = Enumerable.Range(0, from.Args.Count).Where(j => !used[j]).ToList();
        if (openTo.Count == 1 && openFrom.Count == 1 && from.Args[openFrom[0]].Type == to.Args[openTo[0]].Type)
        {
            source[openTo[0]] = openFrom[0];
            used[openFrom[0]] = true;
        }
        for (int i = 0; i < to.Args.Count; i++)
        {
            kinds[i] = KindOf(to.Args[i].Name);
            // Elden Ring calls an area name a "Message ID" too: what DS3 says the value is decides.
            if (source[i] >= 0 && (kinds[i] == Kind.Other || KindOf(from.Args[source[i]].Name) == Kind.PlaceName))
                kinds[i] = KindOf(from.Args[source[i]].Name);
            if (source[i] >= 0 && IsMapContact(from, from.Args[source[i]]))
                kinds[i] = Kind.MapContact;
        }
        return new Mapping(from, to, source, kinds, warpOnly);
    }

    /// <summary>
    /// Learns what each event parameter holds (an entity, a flag...) from the instruction arguments it fills, so the
    /// values passed where the event is started can be moved the same way. Call for every script first.
    /// </summary>
    public void Learn(EMEVD script, bool common = false)
    {
        foreach (var e in script.Events)
        {
            if (common)
                _commonEvents.Add(e.ID);
            var kinds = _paramKinds.TryGetValue(e.ID, out var k) ? k : _paramKinds[e.ID] = new();
            foreach (var p in e.Parameters)
            {
                if (p.InstructionIndex < 0 || p.InstructionIndex >= e.Instructions.Count)
                    continue;
                var ins = e.Instructions[(int)p.InstructionIndex];
                var def = _ds3.Get(ins.Bank, ins.ID);
                var arg = def?.ArgAt(p.TargetStartByte) ?? -1;
                if (arg < 0)
                    continue;
                var kind = KindOf(def!.Args[arg].Name);
                if (def.Args[arg].Name.Equals("Item ID", StringComparison.OrdinalIgnoreCase))
                    LearnItem(e, ins, def, p);
                // A region passed to DS3's music lines (the 2010[07] that readies the next phase's track included).
                if (Music is not null && ins.Bank == 2010 && ins.ID is MapMusic.SetMapSoundState or MapMusic.EnableBossMapSound or MapMusic.EnableMapSoundWithFade or 7
                    && def.Args[arg].Name.Equals("Entity ID", StringComparison.OrdinalIgnoreCase))
                    kind = Kind.MusicRegion;
                // A use that says nothing about what the value is (a comparison's side, a count) gives way to one that
                // does, in whichever order they come: DS3's 20005800 first asks "X24 == 0?" (1000[105]) and only then
                // reads X24 as the first-encounter flag, so up to 1.0.640 every boss's first-encounter flag (and
                // 20005800's arena area X28) was passed on in DS3's numbering, which nothing in the slot sets, and the
                // entry flag the fight's music waits for never turned on (Darkeater Midir, Vordt, Friede...).
                if (kind != Kind.Other && kinds.TryGetValue(p.SourceStartByte, out var had) && had == Kind.Other)
                    kinds[p.SourceStartByte] = kind;
                else if (!kinds.TryAdd(p.SourceStartByte, kind) && kinds[p.SourceStartByte] != kind
                    && (kind == Kind.MusicRegion || kinds[p.SourceStartByte] == Kind.MusicRegion))
                {
                    // Used as a music region and as something else: it moves as the something else, and the music
                    // lines it reaches stay no-ops.
                    kinds[p.SourceStartByte] = kind == Kind.MusicRegion ? kinds[p.SourceStartByte] : kind;
                    Stats.Notes.Add($"event {e.ID}: value {p.SourceStartByte} is a music region and a {kinds[p.SourceStartByte]}; its music lines are left out");
                }
            }
            CollectRanges(e);
        }
        _learned.Add((script, !common));
        _rangesPlaced = false; // a script learned after a move: its ranges are placed on the next one
    }

    /// <summary>
    /// Learns only the flag ranges of a script that is converted without being learned (DS3's common.emevd, whose
    /// new-game events <see cref="Ds3Setup"/> ports), so they are placed with every other range.
    /// </summary>
    public void LearnRanges(EMEVD script)
    {
        foreach (var e in script.Events)
            CollectRanges(e);
        _learned.Add((script, false));
        _rangesPlaced = false;
    }

    // Flag ranges (batch set/check of start..end) are only collected as scripts are learned, written in the line or
    // passed in; PlaceRanges gives them their numbers once every script is learned (see there for why).
    private void CollectRanges(EMEVD.Event e)
    {
        for (int i = 0; i < e.Instructions.Count; i++)
        {
            var ins = e.Instructions[i];
            if (RangeArgs(_ds3.Get(ins.Bank, ins.ID)) is not { } range)
                continue;
            var (_, start, end) = range;
            long? Passed(Emedf.Arg a) => e.Parameters.FirstOrDefault(p => p.InstructionIndex == i && p.TargetStartByte == a.Offset)?.SourceStartByte;
            var (ps, pe) = (Passed(start), Passed(end));
            if (ps is null && pe is null)
                _literalRanges.Add((Emedf.Read(ins.ArgData, start), Emedf.Read(ins.ArgData, end)));
            else if (ps is { } sb && pe is { } eb)
            {
                var list = _paramRanges.TryGetValue(e.ID, out var l) ? l : _paramRanges[e.ID] = [];
                if (!list.Contains((sb, eb)))
                    list.Add((sb, eb));
            }
        }
    }

    /// <summary>
    /// An item number an event is handed (<see cref="Learn"/>): where the number stands among the values passed in, and
    /// its item type, which the line writes itself (TypeAt null) or is handed too.
    /// </summary>
    private readonly record struct PassedItem(long IdAt, long? TypeAt, int TypeBytes, long Type);
    private readonly Dictionary<long, List<PassedItem>> _paramItems = new();

    private void LearnItem(EMEVD.Event e, EMEVD.Instruction ins, Emedf.Instr def, EMEVD.Parameter id)
    {
        if (def.Args.FirstOrDefault(a => a.Name.Equals("Item Type", StringComparison.OrdinalIgnoreCase)) is not { } typeArg)
            return;
        var type = e.Parameters.FirstOrDefault(p => p.InstructionIndex == id.InstructionIndex && p.TargetStartByte == typeArg.Offset);
        var item = type is null ? new PassedItem(id.SourceStartByte, null, 0, Emedf.Read(ins.ArgData, typeArg))
            : new PassedItem(id.SourceStartByte, type.SourceStartByte, type.ByteCount, 0);
        var list = _paramItems.TryGetValue(e.ID, out var l) ? l : _paramItems[e.ID] = [];
        if (!list.Contains(item))
            list.Add(item);
    }

    /// <summary>
    /// The items an event is handed as it starts, as <see cref="MoveItem"/> does those written in a line. DS3's four
    /// thrones in Firelink Shrine are one event (14000121) handed the four Cinders of a Lord (2123-2126): left in DS3's
    /// numbers, the shrine asked for items Elden Ring hasn't got, no cinders could be laid down, and the way to the
    /// Kiln never opened. DS3's common event 9080 (which covenants the player has joined) is handed the type as well.
    /// </summary>
    /// <param name="data">The starting line in Elden Ring's form: the values from byte 8.</param>
    private void MovePassedItems(long callee, byte[] data)
    {
        if ((Ids ?? Ds3Ids.Current) is not { } ids || !_paramItems.TryGetValue(callee, out var items))
            return;
        foreach (var at in items)
        {
            int id = 8 + (int)at.IdAt, type = 8 + (int)(at.TypeAt ?? 0);
            if (id + 4 > data.Length || type + at.TypeBytes > data.Length)
                continue;
            long ds3 = BitConverter.ToInt32(data, id);
            if (ds3 <= 0)
                continue;
            if (ids.Item(at.TypeAt is null ? at.Type : at.TypeBytes >= 4 ? BitConverter.ToInt32(data, type) : data[type], ds3) is { } item)
            {
                BitConverter.TryWriteBytes(data.AsSpan(id), (int)item);
                Stats.IdsMoved++;
            }
            else
                Stats.IdsKept++;
        }
    }

    // Collected by Learn, placed by PlaceRanges.
    private readonly List<(long Start, long End)> _literalRanges = [];
    private readonly Dictionary<long, List<(long Start, long End)>> _paramRanges = new();
    private readonly List<(EMEVD Script, bool EventSlots)> _learned = [];
    private bool _rangesPlaced;

    /// <summary>The range start and end arguments of an instruction that has both, or null.</summary>
    private static (Emedf.Instr Def, Emedf.Arg Start, Emedf.Arg End)? RangeArgs(Emedf.Instr? def)
    {
        if (def is null)
            return null;
        var start = def.Args.FirstOrDefault(a => KindOf(a.Name) == Kind.FlagRangeStart);
        var end = def.Args.FirstOrDefault(a => KindOf(a.Name) == Kind.FlagRangeEnd);
        return start is not null && end is not null ? (def, start, end) : null;
    }

    /// <summary>
    /// Every DS3 flag range the learned scripts use (written in a line, or passed to an event that uses two of its
    /// values as a range's start and end), as the ranges <see cref="FlagMap.Range"/> must place.
    /// </summary>
    public IReadOnlyList<(long Start, long End)> LearnedRanges()
    {
        var all = new List<(long, long)>(_literalRanges);
        foreach (var (script, _) in _learned)
            foreach (var ins in script.Events.SelectMany(e => e.Instructions))
            {
                if (ins.Bank != 2000 || ins.ID is not (0 or 6))
                    continue;
                int head = ins.ID == 0 ? 8 : 4;
                if (ins.ArgData.Length < head || !_paramRanges.TryGetValue(BitConverter.ToUInt32(ins.ArgData, head - 4), out var pairs))
                    continue;
                foreach (var (sb, eb) in pairs)
                    if (head + Math.Max(sb, eb) + 4 <= ins.ArgData.Length)
                        all.Add((BitConverter.ToUInt32(ins.ArgData, head + (int)sb), BitConverter.ToUInt32(ins.ArgData, head + (int)eb)));
            }
        return all;
    }

    /// <summary>
    /// Gives every flag range of the learned scripts consecutive Elden Ring flags, before any single flag is moved.
    /// A range only means "these flags" while its flags are numbered one after another; it was placed per script as it
    /// was learned, so a smaller range seen first (DS3's NPC events check 1475-1477, then set 1475-1479) or a value
    /// moved on its own took some of a bigger range's flags, the bigger range couldn't be placed, and its other flags
    /// went wherever came next: a block away. 1.0.630's Cathedral of the Deep script then set 1475..1479 as
    /// 1030290135..1031290275, a million flags in one line, and the game panicked ("Transaction failed") flushing
    /// its flag-change queue the moment the map's NPC events ran. Here ranges that overlap are joined, each join is
    /// placed as one range, and ranges passed in (Deacons' 13504810-13504842 crowd) are placed as well. Runs once,
    /// by itself on the first move. Then the map events started in several slots get their slot flags (as before).
    /// </summary>
    public void PlaceRanges()
    {
        if (_rangesPlaced)
            return;
        _rangesPlaced = true;
        var global = new List<(long, long)>();
        var local = new Dictionary<(MapId, MapId), List<(long, long)>>();
        foreach (var (s, en) in LearnedRanges())
        {
            if (s <= 0 || en < s || en - s >= FlagMap.PerTile)
                continue;
            if (!OwnedByPortedMap(s))
                global.Add((s, en));
            else if (_maps.First(m => m.Ds3.OwnsDs3Id(s)) is var owner)
                (local.TryGetValue(owner, out var l) ? l : local[owner] = []).Add((s, en));
        }
        foreach (var (s, en) in Join(global))
            if (_flags.Range(s, en) < 0)
                Stats.Notes.Add($"flag range {s}-{en}: couldn't be placed together (some of its flags already have numbers)");
        foreach (var ((ds3, er), ranges) in local.OrderBy(l => l.Key.Item1.ToString(), StringComparer.Ordinal))
            foreach (var (s, en) in Join(ranges))
                if (!MapFlags.RangeKept(ds3, er, s, en) && MapFlags.PlaceRange(_flags, s, en) < 0)
                    Stats.Notes.Add($"flag range {s}-{en}: couldn't be placed together (some of its flags already have numbers)");
        foreach (var (script, eventSlots) in _learned)
            if (eventSlots)
                PlaceEventSlots(script);
    }

    /// <summary>Ranges joined where they overlap, in order (1475-1477 and 1475-1479 become 1475-1479).</summary>
    public static List<(long Start, long End)> Join(IEnumerable<(long Start, long End)> ranges)
    {
        var joined = new List<(long Start, long End)>();
        foreach (var (s, e) in ranges.Distinct().OrderBy(r => r.Start).ThenBy(r => r.End))
            if (joined.Count > 0 && s <= joined[^1].End)
                joined[^1] = (joined[^1].Start, Math.Max(joined[^1].End, e));
            else
                joined.Add((s, e));
        return joined;
    }

    /// <summary>
    /// A map event started in several slots (InitializeEvent slot N) keeps one run-once flag per slot, ID + N. Where the
    /// map's block isn't kept and the event moves to a saved number (<see cref="MapFlags.MoveEvent"/>), its slots' flags
    /// get the numbers right after it, as one range, before anything else takes them.
    /// </summary>
    private void PlaceEventSlots(EMEVD script)
    {
        var lastSlot = new Dictionary<long, int>();
        foreach (var ins in script.Events.SelectMany(e => e.Instructions))
            if (ins.Bank == 2000 && ins.ID == 0 && ins.ArgData.Length >= 8)
            {
                int slot = BitConverter.ToInt32(ins.ArgData, 0);
                long callee = BitConverter.ToUInt32(ins.ArgData, 4);
                if (slot > 0 && slot < FlagMap.PerTile)
                    lastSlot[callee] = Math.Max(slot, lastSlot.GetValueOrDefault(callee));
            }
        foreach (var (callee, last) in lastSlot.OrderBy(k => k.Key))
        {
            var owners = _maps.Where(m => m.Ds3.OwnsDs3Id(callee)).Take(1).ToList();
            if (owners.Count == 0)
                continue;
            var (ds3, er) = owners[0];
            if (callee < ds3.Ds3FlagBase || callee + last >= ds3.Ds3FlagBase + 10_000 || MapFlags.RangeKept(ds3, er, callee, callee + last))
                continue;
            if (MapFlags.PlaceRange(_flags, callee, callee + last) < 0)
                Stats.Notes.Add($"event {callee}: its {last + 1} slot flags couldn't be placed together (some already have numbers)");
            else
                Stats.EventSlotRanges++;
        }
    }

    private bool OwnedByPortedMap(long id) => _maps.Any(m => m.Ds3.OwnsDs3Id(id));

    /// <summary>A DS3 ID moved into Elden Ring by what it is.</summary>
    public long Move(long value, Kind kind)
    {
        PlaceRanges();
        if (kind == Kind.MusicRegion)
            return Music?.SwitchFor(value) ?? value;
        if (kind == Kind.SignType)
            return SignType(value); // 0 is a kind too: the white sign
        if (kind == Kind.MapContact)
            return value == 0 ? 1 : 0;
        if (kind == Kind.Gesture)
            return Gestures.Row(value) ?? value; // 0 is a gesture too: Beckon
        if (value <= 0)
            return value;
        if (Override?.Invoke(value, kind) is { } over)
            return over;
        switch (kind)
        {
            case Kind.Entity:
            case Kind.WarpPoint:
            case Kind.Event:
                foreach (var (ds3, er) in _maps)
                    if (ds3.OwnsDs3Id(value))
                        // A map event's ID is also its run-once flag: it moves like the flag of the same number.
                        return kind == Kind.Event ? MapFlags.MoveEvent(_flags, ds3, er, value) : ds3.MoveEntity((int)value, er);
                if (kind == Kind.Event && _commonEvents.Contains(value))
                    return _flags.Event(value);
                return value;
            case Kind.Flag:
            case Kind.FlagRangeStart:
            case Kind.FlagRangeEnd:
                foreach (var (ds3, er) in _maps)
                    if (ds3.OwnsDs3Id(value))
                        return MapFlags.Move(_flags, ds3, er, value);
                return _flags.Flag(value);
            case Kind.ActionButton:
                // DS3's ActionButtonParam rows mean other prompts (or nothing) in Elden Ring: each gets a copy.
                if (Buttons?.RowForDs3((int)Math.Min(value, int.MaxValue)) is { } row)
                {
                    Stats.ActionButtonsMoved++;
                    return row;
                }
                return value;
            case Kind.Cutscene:
                return Cutscenes?.Invoke(value) ?? value;
            case Kind.SpEffect:
                if (SpEffects?.Invoke(value) is { } moved)
                {
                    Stats.SpEffectsMoved++;
                    return moved;
                }
                Stats.SpEffectsKept++;
                Stats.SpEffectsKeptIds.Add(value);
                return value;
            case Kind.ObjAct:
                return ObjectPort.ObjActRow(value);
            case Kind.ItemLot:
                if ((Ids ?? Ds3Ids.Current)?.ItemLot(value) is { } lot)
                {
                    Stats.IdsMoved++;
                    return lot;
                }
                Stats.IdsKept++;
                return value;
            case Kind.Think:
                if ((Ids ?? Ds3Ids.Current)?.Think(value) is { } think)
                {
                    Stats.IdsMoved++;
                    return think;
                }
                Stats.IdsKept++;
                return value;
            case Kind.Behavior:
                if ((Ids ?? Ds3Ids.Current)?.Behavior(value) is { } behavior)
                {
                    Stats.IdsMoved++;
                    return behavior;
                }
                Stats.IdsKept++;
                return value;
            case Kind.Sfx:
                if ((Ids ?? Ds3Ids.Current)?.Sfx(value) is { } sfx)
                {
                    Stats.IdsMoved++;
                    return sfx;
                }
                Stats.IdsKept++;
                return value;
            case Kind.Camera:
                if ((Ids ?? Ds3Ids.Current)?.Camera(value) is { } camera)
                {
                    Stats.IdsMoved++;
                    return camera;
                }
                Stats.IdsKept++;
                return value;
            case Kind.Banner:
                return Ds3Banners.Type(value);
            case Kind.Shake:
                return CameraShakes.Number((int)value);
            case Kind.Animation:
                return value <= int.MaxValue ? PeoplePoses.Number((int)value) : value;
            case Kind.Sound:
                if ((Ids ?? Ds3Ids.Current)?.Sound(value, ScriptSlot) is { } sound)
                {
                    Stats.IdsMoved++;
                    return sound;
                }
                Stats.IdsKept++;
                return value;
            case Kind.NpcName:
                var name = MapText.Name(value);
                if (name != value)
                {
                    Stats.TextsMoved++;
                    if (value < int.MaxValue)
                        Texts?.Names.Add((int)value);
                }
                return name;
            case Kind.Message:
            case Kind.PlaceName:
                // DS3's text numbers name nothing (or other words) in Elden Ring: each names a copy of DS3's text.
                var text = kind == Kind.Message ? MapText.Message(value) : MapText.Place(value);
                if (text != value)
                {
                    Stats.TextsMoved++;
                    if (value < int.MaxValue)
                        (kind == Kind.Message ? Texts?.Messages : Texts?.Places)?.Add((int)value);
                }
                return text;
            default:
                return value;
        }
    }

    /// <summary>
    /// Every DS3 SpEffect ID these scripts set, clear or check: written in an instruction, or passed to an event
    /// that uses it as one (call <see cref="Learn"/> for every script first). The enemy port ports these rows too,
    /// so a script's effect exists at its new ID even when no enemy move casts it.
    /// </summary>
    public SortedSet<int> ScriptSpEffects(IEnumerable<EMEVD> scripts) => ScriptIds(scripts, Kind.SpEffect);

    /// <summary>
    /// Every DS3 entity these scripts warp the player to or make a respawn point (DS3 IDs; call <see cref="Learn"/>
    /// first). In DS3 most of them are map regions (Vordt's arena point 3002810, Friede's 4502810); Elden Ring warps
    /// land only on player parts, so the map port adds one at each (<see cref="RegionPort.AddWarpPoints"/>). A warp
    /// to a region drops the player at the map's default start instead (Devin's 1.0.383 test: Vordt's door).
    /// </summary>
    public SortedSet<int> WarpPoints(IEnumerable<EMEVD> scripts) => ScriptIds(scripts, Kind.WarpPoint);

    /// <summary>The DS3 values of one kind these scripts use: written in an instruction or passed to an event.</summary>
    public SortedSet<int> ScriptIds(IEnumerable<EMEVD> scripts, Kind wanted)
    {
        var ids = new SortedSet<int>();
        void Add(long v)
        {
            if (v is > 0 and < int.MaxValue)
                ids.Add((int)v);
        }
        foreach (var e in scripts.SelectMany(s => s.Events))
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank == 2000 && ins.ID is 0 or 6)
                {
                    int head = ins.ID == 0 ? 8 : 4;
                    if (ins.ArgData.Length < head)
                        continue;
                    var callee = BitConverter.ToUInt32(ins.ArgData, head - 4);
                    if (_paramKinds.TryGetValue(callee, out var kinds))
                        foreach (var (source, kind) in kinds)
                            if (kind == wanted && head + source + 4 <= ins.ArgData.Length)
                                Add(BitConverter.ToInt32(ins.ArgData, head + (int)source));
                    continue;
                }
                if (_ds3.Get(ins.Bank, ins.ID) is not { } def)
                    continue;
                foreach (var arg in def.Args)
                    if (KindOf(arg.Name) == wanted
                        && !e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte == arg.Offset))
                        Add(Emedf.Read(ins.ArgData, arg));
            }
        return ids;
    }

    private MapId? SlotFor(long area, long block) =>
        _maps.FirstOrDefault(m => m.Ds3.Area == area && m.Ds3.Block == block) is var (ds3, er) && ds3.Area == area && ds3.Block == block
            ? er : null;

    /// <summary>
    /// The ID a map script's own event gets: the one every line that starts it uses (InitializeEvent moves its callee
    /// with <see cref="Move"/>, <see cref="Kind.Event"/>), and its run-once flag's number. 0 (the constructor) and 50
    /// (the preloader) keep theirs. One rule for both ends, because an event DS3 keeps in one map can be numbered in
    /// another map's range: Kiln of the First Flame's 14005829, the Soul of Cinder fight's fog wall and entry, is in
    /// Cemetery of Ash's. Named by an own-map-only rule, it stayed 14005829 while its start became 45005829, so it never
    /// ran (12-21 map check).
    /// </summary>
    public long MapEventId(long id) => id is 0 or 50 ? id : Move(id, Kind.Event);

    /// <summary>Converts one script. <paramref name="eventId"/> moves the IDs of the script's own events.</summary>
    public EMEVD Convert(EMEVD ds3, EMEVD.Game format, Func<long, long> eventId)
    {
        var er = new EMEVD(format);
        var dropped = new HashSet<long>();
        foreach (var e in ds3.Events)
        {
            Stats.Events++;
            var converted = ConvertEvent(e, eventId);
            if (converted is null)
            {
                dropped.Add(e.ID);
                Stats.EventsDropped++;
                continue;
            }
            er.Events.Add(converted);
        }
        // Lines that start a dropped event would start nothing; make them no-ops.
        DisableCalls(er, dropped.Select(eventId).ToHashSet());
        return er;
    }

    /// <summary>An Elden Ring instruction that does nothing (SKIP Unconditionally 0 lines), to keep a line in place.</summary>
    /// <remarks>Not WAIT 0 seconds, which this was until 2026-12-22: a wait evaluates the main condition group, which drops
    /// the conditions an event has gathered in its other groups so far. A DS3 condition with no Elden Ring form sitting
    /// between a group's conditions and its use (4[15] in Wolnir's 13805824, before it had one) emptied the group, and
    /// an empty group passes at once. Elden Ring's own scripts never wait there (<see cref="EventLint"/>).</remarks>
    public static EMEVD.Instruction NoOp() => RunEvents.Make(1000, 3, (byte)0);

    /// <summary>A line <see cref="NoOp"/> wrote.</summary>
    public static bool IsNoOp(EMEVD.Instruction i) => i.Bank == 1000 && i.ID == 3 && i.ArgData.Length >= 1 && i.ArgData[0] == 0;

    /// <summary>
    /// Turns lines that start any of these (Elden Ring) events into no-ops: InitializeEvent and
    /// InitializeCommonEvent both hold the event ID after the slot. Returns how many lines changed.
    /// </summary>
    public static int DisableCalls(EMEVD script, IReadOnlySet<long> eventIds)
    {
        int count = 0;
        foreach (var e in script.Events)
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank == 2000 && ins.ID is 0 or 6 && ins.ArgData.Length >= 8 && eventIds.Contains(BitConverter.ToUInt32(ins.ArgData, 4)))
                {
                    e.Instructions[i] = NoOp();
                    e.Parameters.RemoveAll(p => p.InstructionIndex == i);
                    count++;
                }
            }
        return count;
    }

    private EMEVD.Event? ConvertEvent(EMEVD.Event e, Func<long, long> eventId)
    {
        if (NotHere.TryGetValue(e.ID, out var why))
        {
            Stats.DroppedEvents.TryAdd(e.ID, why);
            return null;
        }
        var result = new EMEVD.Event(eventId(e.ID), e.RestBehavior);
        var paramMap = new Dictionary<int, (Emedf.Instr? From, Mapping? Map)>();
        _extraLines.Clear();
        for (int i = 0; i < e.Instructions.Count; i++)
        {
            var ins = e.Instructions[i];
            Stats.Instructions++;
            _event = e;
            _line = i;
            // A placeholder line (BossKits' stripped arena lines) stays one: SKIP 0 lines does nothing in either game.
            var (converted, map) = IsNoOp(ins) ? (NoOp(), (Mapping?)null)
                : ConvertInstruction(ins, e.Parameters.Where(p => p.InstructionIndex == i).Select(p => p.TargetStartByte).ToHashSet());
            if (converted is null)
            {
                var name = _ds3.Get(ins.Bank, ins.ID)?.Name ?? $"{ins.Bank}[{ins.ID}]";
                if (!CrowTrades.IsTradeLine(ins) && !CrowTrades.IsNestLine(ins)) // a list: CrowTrades makes events of it
                    Stats.Miss(name);
                // Conditions and flow decide what the event does; without them it would do something else.
                if (ins.Bank < 2000)
                {
                    Stats.DroppedEvents.TryAdd(e.ID, $"line {i} {ins.Bank}[{ins.ID}] {name}");
                    return null;
                }
                converted = NoOp();
                Stats.NoOps++;
            }
            else
                Stats.Converted++;
            result.Instructions.Add(converted);
            paramMap[i] = (_ds3.Get(ins.Bank, ins.ID), map);
        }

        foreach (var p in e.Parameters)
        {
            if (!paramMap.TryGetValue((int)p.InstructionIndex, out var pm))
                continue;
            var target = result.Instructions[(int)p.InstructionIndex];
            if (IsNoOp(target) && (pm.From?.Bank != 1000 || pm.From?.Id != 3))
                continue; // a no-op now
            if (target.Bank == 3 && target.ID == 17 && (pm.From?.Bank != 3 || pm.From?.Id != 17))
                continue; // a fixed answer now (Constant): a value passed in has nothing left to fill
            long targetByte = p.TargetStartByte;
            int byteCount = p.ByteCount;
            if (target.Bank == 2000 && target.ID == 6 && pm.From?.Bank == 2000)
                targetByte += 4; // Elden Ring's InitializeCommonEvent has a slot argument first
            if (pm.Map is { } m)
            {
                var fromArg = m.From.ArgAt(p.TargetStartByte);
                var toArg = fromArg < 0 ? -1 : Array.IndexOf(m.Source, fromArg);
                if (toArg < 0)
                {
                    Stats.Notes.Add($"event {e.ID}: a parameter of {m.From.Name} has no place in {m.To.Name}");
                    continue;
                }
                targetByte = m.To.Args[toArg].Offset;
                byteCount = Math.Min(byteCount, m.To.Args[toArg].Size);
            }
            result.Parameters.Add(new EMEVD.Parameter(p.InstructionIndex, targetByte, p.SourceStartByte, byteCount));
        }
        for (int k = _extraLines.Count - 1; k >= 0; k--)
            HitPartSwitches.InsertAfter(result, _extraLines[k].After, _extraLines[k].Lines, _er);
        return result;
    }

    /// <summary>One instruction in Elden Ring's form, or null when it has none.</summary>
    private (EMEVD.Instruction? Instruction, Mapping? Map) ConvertInstruction(EMEVD.Instruction ins, IReadOnlySet<long> paramBytes)
    {
        bool parameterized = paramBytes.Count > 0;
        if (NoHeldWait(ins, paramBytes) is { } noWait)
            ins = noWait;
        // Starting events: the event ID moves, and so does each value passed in, by what the event uses it for.
        // DS3's InitializeCommonEvent has no slot argument; Elden Ring's does, so its arguments shift by 4 bytes.
        if (ins.Bank == 2000 && (ins.ID == 0 && ins.ArgData.Length >= 8 || ins.ID == 6 && ins.ArgData.Length >= 4))
        {
            var data = ins.ID == 6 ? [0, 0, 0, 0, .. ins.ArgData] : (byte[])ins.ArgData.Clone();
            var callee = BitConverter.ToUInt32(data, 4);
            BitConverter.TryWriteBytes(data.AsSpan(4), (uint)Move(callee, Kind.Event));
            MovePassedItems(callee, data);
            if (_paramKinds.TryGetValue(callee, out var kinds))
            {
                foreach (var (source, kind) in kinds)
                {
                    var offset = 8 + (int)source;
                    if (kind is Kind.Area or Kind.Block || offset + 4 > data.Length)
                        continue;
                    BitConverter.TryWriteBytes(data.AsSpan(offset), (int)Move(BitConverter.ToInt32(data, offset), kind));
                }
                if (_paramRanges.TryGetValue(callee, out var pairs))
                    foreach (var (sb, eb) in pairs)
                        if (8 + Math.Max(sb, eb) + 4 <= data.Length)
                            CheckPassedRange(data, 8 + (int)sb, 8 + (int)eb, BitConverter.ToUInt32(ins.ArgData, (ins.ID == 6 ? 4 : 8) + (int)sb),
                                BitConverter.ToUInt32(ins.ArgData, (ins.ID == 6 ? 4 : 8) + (int)eb));
                // A map passed in as area and block bytes moves as a pair.
                var areaAt = kinds.FirstOrDefault(k => k.Value == Kind.Area).Key;
                var blockAt = kinds.FirstOrDefault(k => k.Value == Kind.Block).Key;
                if (kinds.ContainsValue(Kind.Area) && kinds.ContainsValue(Kind.Block) && 8 + Math.Max(areaAt, blockAt) < data.Length
                    && SlotFor(data[8 + areaAt], data[8 + blockAt]) is { } passedSlot)
                {
                    data[8 + areaAt] = (byte)passedSlot.Area;
                    data[8 + blockAt] = (byte)passedSlot.Block;
                }
            }
            return (new EMEVD.Instruction(2000, ins.ID, data), null);
        }
        if (PoseSwap is not null && ScriptPoses.IsPoseLine(ins) && !paramBytes.Any(b => b < 8)
            && PoseSwap(BitConverter.ToInt32(ins.ArgData, 0), BitConverter.ToInt32(ins.ArgData, 4)) is { } swapEvent)
        {
            PoseSwaps++;
            return (ScriptPoses.Start((int)swapEvent), null);
        }
        if (ins.Bank == 2010 && Music is not null && MusicLine(ins, paramBytes) is var (music, musicMap))
            return (music, musicMap);
        if (ins.Bank == 3 && ActionButtonIds.Contains(ins.ID))
            return ActionButton(ins);
        if (ins.Bank == 1003 && ClientChecks.ContainsKey(ins.ID))
            return ClientCheck(ins, parameterized);
        if (ins.Bank == 3 && SoloConditions.Contains(ins.ID))
            return SoloCondition(ins, parameterized);
        if (ins.Bank == 4 && ins.ID == YoelLevelsCondition)
            return YoelLevels(ins, parameterized);
        if (ins.Bank == 2004 && ins.ID == YoelLevelsSet)
            return SetYoelLevels(ins, parameterized);
        if (SoloFlagCheck(ins, parameterized) is { } soloFlag)
            return (soloFlag, null);
        if (ins.Bank == 4 && ins.ID == 5 && PlayerPose(ins, paramBytes) is { } held)
            return (held, null);
        if (ins.Bank == 3 && ins.ID == 2 && AbsentInArea is not null && AbsentAreaCheck(ins, paramBytes) is { } absent)
            return (absent, null);
        if (ins.Bank == 2003 && ins.ID == PlayerSceneWeapons.PairedAnimId && PairedPlayerAnimation(ins, parameterized) is { } paired)
            return (paired, null);
        if (ins.Bank == ScriptedDropBank && ins.ID == ScriptedDropId)
            return (ScriptedDrop(ins, parameterized), null);
        if (ins.Bank == 4 && ins.ID == AiStateCondition && SeenNotFighting(ins, paramBytes) is var (seen, seenMap))
            return (seen, seenMap);
        if (ins.Bank == 2003 && OwnFlagLines.TryGetValue(ins.ID, out var ownFlag) && ins.ArgData.Length >= 2 && !parameterized && ins.ArgData[0] >= 1)
            return (RunEvents.Make(2003, ownFlag, (byte)2, 0u, ins.ArgData[1]), null);
        // "WAIT For Network Approval": nothing to wait for outside an online session.
        if (ins.Bank == 1000 && ins.ID == 9)
            return (NoOp(), null);
        if (ins.Bank == 3 && ins.ID == CutsceneFinished && ins.ArgData.Length >= 1 && ins.ArgData[0] == 0 && !paramBytes.Contains(0))
            return (NoOp(), null);
        // "Award Achievement": both games number their own, so DS3's would unlock another one of Elden Ring's on the
        // player's account, for good: DS3's common event 250 awards 27 for Iudex Gundyr, 28 for Vordt and so on.
        if (ins.Bank == 2003 && ins.ID == AwardAchievement)
            return (NoOp(), null);
        // A gesture handed to the event is Elden Ring's row already (Move, where the event is started).
        if (ins.Bank == 2003 && ins.ID == AwardGestureDs3 && ins.ArgData.Length >= 2 && Gestures.Current is not null && _ds3.Get(2003, AwardGestureDs3) is { } award
            && _er.Get(2003, AwardGestureEr) is { } teach && (paramBytes.Contains(0) ? 0 : Gestures.Row(BitConverter.ToInt16(ins.ArgData, 0))) is { } gesture)
        {
            Stats.GesturesTaught++;
            return (RunEvents.Make(2003, AwardGestureEr, gesture), new Mapping(award, teach, [0], [Kind.Gesture], false));
        }
        // DS3's map states (MapStates): Set (Current) Map Ceremony sets the map's request flag, IF Map Ceremony State
        // reads its state flags. A Set line for a map or ceremony that doesn't switch here does nothing.
        if (MapStates.IsCeremonyLine(ins.Bank, ins.ID) && ins.Bank != 2002 && _ds3.Get(ins.Bank, ins.ID) is { } ceremonyDef)
        {
            if (MapStates.Convert(ceremonyDef, ins, paramBytes, ScriptMap, m => SlotFor(m.Area, m.Block) is not null) is { } ceremonyLine)
            {
                Stats.CeremonyLines++;
                return (ceremonyLine, null);
            }
            if (ins.Bank == 2003)
                return (NoOp(), null);
        }
        // Same layout in both games and nothing to move (waits, labels, condition groups, plain flow).
        Mapping? map;
        if (ins.Bank == 2002 && _ds3.Get(ins.Bank, ins.ID) is { } cutsceneDef && CutsceneForms.ContainsKey(cutsceneDef.Name))
        {
            var (cutsceneMap, keep) = CutsceneLine(ins, cutsceneDef, paramBytes);
            if (!keep)
                return (NoOp(), null);
            map = cutsceneMap;
        }
        // DS3 shows "duty fulfilled" at the end of a visit (Visits) with its boss line. There is no boss: Elden Ring's visits show the banner alone.
        else if (ins.Bank == 2003 && ins.ID == Ds3Banners.BossLine && ins.ArgData.Length >= 5 && !paramBytes.Contains(4) && Ds3Banners.Duty(ins.ArgData[4])
                 && _ds3.Get(2003, Ds3Banners.BossLine) is { } bossLine && _er.Get(2007, 2) is { } banner)
            map = new Mapping(bossLine, banner, [1], [Kind.Banner], false);
        else
            map = MappingFor(ins.Bank, ins.ID);
        if (map is null)
            return (null, null);

        var from = map.From;
        var to = map.To;
        var output = Emedf.Defaults(to);
        long area = -1, block = -1;
        for (int i = 0; i < from.Args.Count; i++)
        {
            if (KindOf(from.Args[i].Name) == Kind.Area) area = Emedf.Read(ins.ArgData, from.Args[i]);
            if (KindOf(from.Args[i].Name) == Kind.Block) block = Emedf.Read(ins.ArgData, from.Args[i]);
        }
        MapId? slot = null;
        if (area >= 0 && block >= 0)
        {
            slot = SlotFor(area, block);
            if (slot is null && !parameterized)
                return (null, map); // a warp or check on a DS3 map that has no slot
        }

        for (int i = 0; i < to.Args.Count; i++)
        {
            var arg = to.Args[i];
            long value;
            switch (map.Kinds[i])
            {
                case Kind.Area when slot is { } s: value = s.Area; break;
                case Kind.Block when slot is { } s: value = s.Block; break;
                case Kind.PackedMap when slot is { } s: value = s.Area * 1_000_000L + s.Block * 10_000L + s.Region * 100L + s.Index; break;
                default:
                    if (arg.Name.Equals("Region ID", StringComparison.OrdinalIgnoreCase) && slot is { } r) { value = r.Region; break; }
                    if (arg.Name.Equals("Index ID", StringComparison.OrdinalIgnoreCase) && slot is { } x) { value = x.Index; break; }
                    if (map.Source[i] < 0)
                    {
                        if (FixedArguments.TryGetValue(from.Name, out var fix) && arg.Name.Equals(fix.Arg, StringComparison.OrdinalIgnoreCase))
                        {
                            value = fix.Value;
                            break;
                        }
                        continue; // Elden Ring-only: stays at its default
                    }
                    var src = from.Args[map.Source[i]];
                    value = Emedf.Read(ins.ArgData, src);
                    if (src.Type == 6 && arg.Type != 6)
                        value = (long)BitConverter.Int32BitsToSingle((int)value);
                    else if (src.Type != 6 && arg.Type == 6)
                        value = BitConverter.SingleToInt32Bits(value);
                    if (map.Kinds[i] == Kind.MapContact && paramBytes.Contains(src.Offset))
                        Stats.Notes.Add($"FAIL event {_event?.ID}: 2004[31] takes its value from outside (DS3's own scripts never do), so it still means the opposite of DS3's");
                    value = Move(value, map.Kinds[i]);
                    break;
            }
            if (to.Bank == 2002 && arg.Name.Equals("Playback Method", StringComparison.OrdinalIgnoreCase) && map.Source[i] >= 0
                && !paramBytes.Contains(from.Args[map.Source[i]].Offset))
                value = PlaybackMethod(value);
            Emedf.Write(output, arg, value);
        }
        if (RangeArgs(from) is (_, var fs, var fe) && RangeArgs(to) is (_, var ts, var te)
            && !paramBytes.Contains(fs.Offset) && !paramBytes.Contains(fe.Offset))
            CheckRange(output, ts, te, Emedf.Read(ins.ArgData, fs), Emedf.Read(ins.ArgData, fe));
        MoveItem(ins, from, to, output, paramBytes);
        return (new EMEVD.Instruction(to.Bank, to.Id, output), map);
    }

    /// <summary>
    /// The guard behind <see cref="PlaceRanges"/>: a converted range line whose Elden Ring flags aren't the DS3 range's
    /// one after another is counted, and one that would reach past a flag block is cut to the DS3 range's length.
    /// </summary>
    private void CheckRange(byte[] output, Emedf.Arg start, Emedf.Arg end, long ds3Start, long ds3End)
    {
        long s = Emedf.Read(output, start), e = Emedf.Read(output, end);
        if (FixRange(ds3Start, ds3End, s, e) is { } fixedEnd)
            Emedf.Write(output, end, fixedEnd);
    }

    private void CheckPassedRange(byte[] data, int startAt, int endAt, long ds3Start, long ds3End)
    {
        long s = BitConverter.ToUInt32(data, startAt), e = BitConverter.ToUInt32(data, endAt);
        if (FixRange(ds3Start, ds3End, s, e) is { } fixedEnd)
            BitConverter.TryWriteBytes(data.AsSpan(endAt), (uint)fixedEnd);
    }

    /// <summary>The end to write instead (null: keep it) for a DS3 range ds3Start..ds3End moved to start..end.</summary>
    private long? FixRange(long ds3Start, long ds3End, long start, long end)
    {
        if (ds3Start <= 0 || ds3End < ds3Start || end - start == ds3End - ds3Start)
            return null;
        Stats.BrokenRanges++;
        bool tooWide = end < start || end - start >= FlagMap.PerTile;
        Stats.Notes.Add($"flag range {ds3Start}-{ds3End} became {start}-{end}" + (tooWide ? $"; cut to {start}-{start + (ds3End - ds3Start)}" : ""));
        return tooWide ? start + Math.Min(ds3End - ds3Start, FlagMap.PerTile - 1) : null;
    }

    /// <summary>
    /// The item of a line that names one by type and ID ("IF Player Has/Doesn't Have Item", "Remove Item From Player",
    /// "Award Gesture Item"...): DS3's item numbers are other items in Elden Ring (the Coiled Sword 2137 is none, the
    /// Homeward Bone 350 is the Holy Water Pot), so the ID becomes the Elden Ring item <see cref="Ds3Ids.Item"/> gives;
    /// one it has none for stays. Only when both values are written in the line; those passed in move where the event is
    /// started (<see cref="MovePassedItems"/>).
    /// </summary>
    private void MoveItem(EMEVD.Instruction ins, Emedf.Instr from, Emedf.Instr to, byte[] output, IReadOnlySet<long> paramBytes)
    {
        var ids = Ids ?? Ds3Ids.Current;
        if (ids is null)
            return;
        var fromType = from.Args.FirstOrDefault(a => a.Name.Equals("Item Type", StringComparison.OrdinalIgnoreCase));
        var fromId = from.Args.FirstOrDefault(a => a.Name.Equals("Item ID", StringComparison.OrdinalIgnoreCase));
        var toId = to.Args.FirstOrDefault(a => a.Name.Equals("Item ID", StringComparison.OrdinalIgnoreCase));
        if (fromType is null || fromId is null || toId is null || paramBytes.Contains(fromType.Offset) || paramBytes.Contains(fromId.Offset))
            return;
        if (ids.Item(Emedf.Read(ins.ArgData, fromType), Emedf.Read(ins.ArgData, fromId)) is { } item)
        {
            Emedf.Write(output, toId, item);
            Stats.IdsMoved++;
        }
        else
            Stats.IdsKept++;
    }

    // The event and line being converted (for what the line's passed-in values hold).
    private EMEVD.Event? _event;
    private int _line;

    /// <summary>
    /// A DS3 music line as the flag line the music port makes of it (<see cref="MapMusic.Plan.Convert"/>), or null
    /// when it stays a no-op. A line with passed-in values comes with the mapping that puts them in the new line's
    /// bytes: the region's value fills the flag (the lines that start the event pass the switch flag there), the
    /// state fills the state, and a value with no place in the new line (a fade time) is dropped.
    /// </summary>
    private (EMEVD.Instruction Instruction, Mapping? Map)? MusicLine(EMEVD.Instruction ins, IReadOnlySet<long> paramBytes)
    {
        if (_ds3.Get(ins.Bank, ins.ID) is not { } def)
            return null;
        int entityArg = def.Args.ToList().FindIndex(a => a.Name.Equals("Entity ID", StringComparison.OrdinalIgnoreCase));
        int stateArg = def.Args.ToList().FindIndex(a => a.Name.Equals("Enable/Disable", StringComparison.OrdinalIgnoreCase));
        // The region is passed in, and that value of the event holds nothing but music regions.
        bool passedMusic = entityArg >= 0 && _event is { } e && _paramKinds.TryGetValue(e.ID, out var kinds)
            && e.Parameters.Any(p => p.InstructionIndex == _line && p.TargetStartByte == def.Args[entityArg].Offset
                                     && kinds.GetValueOrDefault(p.SourceStartByte) == Kind.MusicRegion);
        if (Music!.Convert(ins, _ds3, paramBytes, MusicMap, passedMusic) is not { } line)
            return null;
        if (paramBytes.Count == 0)
            return (line, null);
        if (_er.Get((int)line.Bank, (int)line.ID) is not { } to)
            return null; // no layout to place the passed-in values by
        var source = new int[to.Args.Count];
        Array.Fill(source, -1);
        // Set Event Flag (flag type, flag, state): the region's value is the flag, the state the state.
        if (line.Bank == 2003 && line.ID == 66 && to.Args.Count >= 3)
        {
            source[1] = entityArg;
            source[2] = stateArg;
        }
        return (line, new Mapping(def, to, source, new Kind[to.Args.Count], false));
    }

    /// <summary>
    /// How a DS3 cutscene line converts: the cutscene form (<see cref="CutsceneForms"/>) when its cutscene was converted
    /// (or is passed in, so the caller's value moves), else the warp alone for a warping line (Keep, with the warp
    /// mapping) or nothing (Keep false: a no-op).
    /// </summary>
    private (Mapping? Map, bool Keep) CutsceneLine(EMEVD.Instruction ins, Emedf.Instr def, IReadOnlySet<long> paramBytes)
    {
        var idArg = def.Args.FirstOrDefault(a => KindOf(a.Name) == Kind.Cutscene);
        bool passedIn = idArg is not null && paramBytes.Contains(idArg.Offset);
        long id = idArg is null ? 0 : Emedf.Read(ins.ArgData, idArg);
        if (Cutscenes is not null && (passedIn || Cutscenes(id) is not null) && CutsceneMappingFor(ins.Bank, ins.ID) is { } play)
        {
            Stats.CutscenesPlayed++;
            return (play, true);
        }
        Stats.CutscenesLeftOut++;
        if (!passedIn && id > 0)
            Stats.CutscenesLeftOutIds.Add(id);
        return CutsceneWarps.Contains(def.Name) ? (MappingFor(ins.Bank, ins.ID), true) : (null, false);
    }

    /// <summary>
    /// DS3 "IF Action Button ..." -> Elden Ring "IF Action Button in Area" with an ActionButtonParam row that holds
    /// the prompt's shape and text. The condition group and target entity carry over (and so do parameters for them).
    /// </summary>
    private (EMEVD.Instruction?, Mapping?) ActionButton(EMEVD.Instruction ins)
    {
        var from = _ds3.Get(ins.Bank, ins.ID);
        var to = _er.Get(3, 24);
        if (Buttons is null || from is null || to is null || to.Args.Count < 3)
            return (null, null);
        Emedf.Arg? Find(string name) => from.Args.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        long Value(string name, long fallback) => Find(name) is { } a ? Emedf.Read(ins.ArgData, a) : fallback;
        float Float(string name, float fallback) => Find(name) is { } a ? BitConverter.Int32BitsToSingle((int)Emedf.Read(ins.ArgData, a)) : fallback;

        var button = new ActionButtons.Button(
            (int)Value("Dummypoly ID", -1), Float("Reaction Distance", 1.5f), (int)MathF.Round(Float("Reaction Angle (deg)", 180f)),
            (int)Value("Help Message ID", -1), from.Name.Contains("Boss", StringComparison.OrdinalIgnoreCase));
        var row = Buttons.RowFor(button);
        var group = from.Args.ToList().FindIndex(a => a.Name == "Result Condition Group");
        var entity = from.Args.ToList().FindIndex(a => a.Name == "Target Entity ID");
        if (group < 0 || entity < 0)
            return (null, null);
        var output = Emedf.Defaults(to);
        Emedf.Write(output, to.Args[0], Emedf.Read(ins.ArgData, from.Args[group]));
        Emedf.Write(output, to.Args[1], row);
        Emedf.Write(output, to.Args[2], Move(Emedf.Read(ins.ArgData, from.Args[entity]), Kind.Entity));
        return (new EMEVD.Instruction(to.Bank, to.Id, output),
            new Mapping(from, to, [group, -1, entity], [Kind.Other, Kind.Other, Kind.Entity], false));
    }

    /// <summary>
    /// How many clients of DS3's client type 1 a ported world has: 1, the player who owns it (the host).
    /// <para>
    /// darkscript3's DS3 definitions call type 1 "Invader", and up to 1.0.567 it was read that way (never present, so
    /// "SKIP IF type 1 == 0" always skipped). DS3's own scripts show it is the host: every one of DS3's 219 checks is
    /// "SKIP IF type 1 == 0" in front of what only the world's owner should do (Set Network-Connected Event Flag, Set
    /// Network Update Authority, Send Invading Phantoms Home, the warping form of a boss cutscene), and Iudex Gundyr's
    /// sword-pull flag 14000802, which 14005810 waits on before the fight starts, is set in exactly one place in all of
    /// DS3: m40 14005811 line 20, right behind such a check. DS3's solo Gundyr works, so the check can't skip for a solo
    /// player. Read as invaders, 157 of the 219 skipped lines and 99 network flag sets never ran: the sword pull never
    /// started Gundyr's fight, and boss, door and lever flags across every ported map were never set.
    /// </para>
    /// </summary>
    public const int HostCount = 1;

    /// <summary>
    /// DS3 "SKIP/GOTO/END IF Number of Clients of Type" (first argument: lines, label or end type; then Client Type,
    /// Comparison Type, Target Number of Clients). See <see cref="ClientChecks"/>.
    /// </summary>
    /// <summary>
    /// DS3 2003[72] (object, animation, on): the player plays that animation with the object. DS3 uses it once, in
    /// Firelink Shrine's coiled sword event (m40 14005101), right after it plays 60430 on the bonfire object (the
    /// sword sliding into the ash): 60430 is also the player's thrust (DS3 c0000 a000_060430, which hides both
    /// weapons). Elden Ring has no such instruction (its 2003[72] is another one), so the line was a no-op and the
    /// sword floated into the bonfire with the player standing by (1.0.667 playtest, 2026-11-26). It becomes "Force
    /// Animation Playback" on the player; Elden Ring has an entry of that number in its player's a000. A line that
    /// takes a value from its event's parameters, or turns the state off, stays a no-op.
    /// </summary>
    private EMEVD.Instruction? PairedPlayerAnimation(EMEVD.Instruction ins, bool parameterized)
    {
        if (parameterized || ins.ArgData.Length < 9 || ins.ArgData[8] == 0 || _er.Get("Force Animation Playback") is not { } play)
            return null;
        int anim = BitConverter.ToInt32(ins.ArgData, 4);
        if (anim <= 0)
            return null;
        PairedPlayerAnimations++;
        var output = new byte[play.Length];
        foreach (var arg in play.Args)
            Emedf.Write(output, arg, arg.Name.Contains("Entity", StringComparison.OrdinalIgnoreCase) ? PlayerSceneWeapons.Player
                : arg.Name.Contains("Animation", StringComparison.OrdinalIgnoreCase) ? PeoplePoses.Number(anim)
                : arg.Type == 6 ? BitConverter.SingleToInt32Bits(1f) : 0);
        return new EMEVD.Instruction(play.Bank, play.Id, output);
    }

    /// <summary>DS3 2003[72] lines turned into the player's animation (<see cref="PairedPlayerAnimation"/>).</summary>
    public int PairedPlayerAnimations { get; private set; }

    /// <summary>DS3 2004[59] (Entity ID, Disabled/Enabled): darkscript3 lists it as unknown.</summary>
    public const int ScriptedDropBank = 2004, ScriptedDropId = 59;

    /// <summary>
    /// DS3 2004[59] (entity, 0/1), used only by common_func 20005840/20005841, which m51 (Midir's fog room, object
    /// 5101850) and m34_01 (3411830) start next to the fog wall over a long drop: within 5 m of the wall it is set to 0
    /// on the player, 5-8 m away back to 1, every second. Midir's fog room stands about 190 m over his arena floor
    /// (h012101, no safe-landing material), and DS3 players land unhurt. darkscript3 calls it unknown and the port
    /// left it out, so the drop killed the player (1.0.9xx playtest, 2026-12-05). The 0 line becomes two "Set SpEffect"
    /// lines, <see cref="HitMaterials.ScriptedDropEffects"/>, on the same entity: Elden Ring's "no death by height" and its "a fall takes
    /// no health", <see cref="HitMaterials.ScriptedDropSeconds"/> s each. The 1 line stays a no-op: it fires
    /// 5-8 m down the fall, and the effect has to last until the landing. A line that takes its entity or state
    /// from the event's parameters stays a no-op too.
    /// </summary>
    private EMEVD.Instruction ScriptedDrop(EMEVD.Instruction ins, bool parameterized)
    {
        if (parameterized || ins.ArgData.Length < 5 || ins.ArgData[4] != 0 || _er.Get("Set SpEffect") is not { } set)
            return NoOp();
        Stats.ScriptedDrops++;
        var lines = HitMaterials.ScriptedDropEffects.Select(effect =>
        {
            var output = Emedf.Defaults(set);
            Emedf.Write(output, set.Args[0], Move(BitConverter.ToInt32(ins.ArgData, 0), Kind.Entity));
            Emedf.Write(output, set.Args[1], effect);
            return new EMEVD.Instruction(set.Bank, set.Id, output);
        }).ToList();
        _extraLines.Add((_line, lines[1..]));
        return lines[0];
    }

    /// <summary>Lines the event being converted needs besides one for each of DS3's: which line they belong after, and the lines.</summary>
    private readonly List<(int After, IReadOnlyList<EMEVD.Instruction> Lines)> _extraLines = [];

    private const int AiStateCondition = 9;

    /// <summary>
    /// 4[09] "IF Character AI State", state 1: the enemy sees its target from farther than it fights (DS3's AI: 1 heard something, 2 sees,
    /// 3 fights; the condition's own numbers: 1 sees, 2 heard, 3 fights). Read in both programs on 2026-12-24 (DS3 1.15.2 at +0x7ac5ec, Elden Ring
    /// 2.7.2's table at +0x5f1b6c): states 0, 2 and 3 mean the same in Elden Ring, 1 answers no whatever the enemy does, and no other number
    /// stands for it. The 22 lines (common_func 20005220-20005229, 20005270 and 20005361, seven map events) wake hollows and other enemies that lie
    /// in wait as soon as they see someone; they waited until the enemy was close enough to fight. Its behaviour script knows
    /// the state and marks the enemy with it (<see cref="Enemies.ScriptRules.SeenMark"/>), so the line asks for the mark.
    /// Null for every other state, and for one passed in (DS3 has none).
    /// </summary>
    private (EMEVD.Instruction Instruction, Mapping? Map)? SeenNotFighting(EMEVD.Instruction ins, IReadOnlySet<long> paramBytes)
    {
        if (_ds3.Get(ins.Bank, ins.ID) is not { Args.Count: 5 } from || _er.Get("IF Character Has SpEffect") is not { Args.Count: 6 } to
            || paramBytes.Contains(from.Args[2].Offset) || Emedf.Read(ins.ArgData, from.Args[2]) != 1)
            return null;
        // Both: condition group, character, what to ask, comparison, how many; Elden Ring's asks for the effect and whether it is there.
        int[] source = [0, 1, -1, -1, 3, 4];
        var output = Emedf.Defaults(to);
        for (int i = 0; i < source.Length; i++)
            if (source[i] >= 0)
                Emedf.Write(output, to.Args[i], Move(Emedf.Read(ins.ArgData, from.Args[source[i]]), i == 1 ? Kind.Entity : Kind.Other));
        Emedf.Write(output, to.Args[2], Enemies.ScriptRules.SeenMark);
        Emedf.Write(output, to.Args[3], 1);
        Stats.SeenChecks++;
        var kinds = new Kind[source.Length];
        kinds[1] = Kind.Entity;
        return (new EMEVD.Instruction(to.Bank, to.Id, output), new Mapping(from, to, source, kinds, false));
    }

    private (EMEVD.Instruction?, Mapping?) ClientCheck(EMEVD.Instruction ins, bool parameterized)
    {
        var (coopId, alwaysId) = ClientChecks[ins.ID];
        if (ins.ArgData.Length < 4)
            return (null, null);
        byte first = ins.ArgData[0], clientType = ins.ArgData[1], comparison = ins.ArgData[2], count = ins.ArgData[3];
        if (parameterized)
            return (null, null); // a value passed in decides it: can't be settled here
        if (clientType == 0)
            return (RunEvents.Make(1003, coopId, first, comparison, count), null);
        // DS3's host-only lines: "SKIP IF Number of Clients of Type(n, Invader, Equal, 0)" guards every line that
        // sets a network-connected flag, an ObjAct state or update authority (219 uses in all 31 DS3 scripts, the
        // only form of type 1 or 2 DS3 has; GOTO/END forms are unused; type 1 is the host, see HostCount). Read as
        // "no invaders" it skipped always,
        // and DS3's lever lifts never armed their levers or set "the lift is up", so High Wall's lift went back down
        // as soon as the player stepped off and its levers did nothing (2026-11-21). Elden Ring's own lever lift
        // (common_func 90005500, made from DS3's 20005621) puts "SKIP IF Map Has Permission To Update(0)" at the
        // same lines: skip unless this world is the host's. That form is used here, so single player and the host
        // of a co-op session run them and joined players don't (Seamless Co-op keeps the host in charge of the map).
        if (clientType == 1 && comparison == 0 && count == 0 && HostChecks.TryGetValue(ins.ID, out var hostId) && _er.Get(1003, hostId) is { } hostCheck)
        {
            var data = new byte[hostCheck.Length]; // Elden Ring's own: Has Permission 0, Unknown 0, map bytes 0
            Emedf.Write(data, hostCheck.Args[0], first);
            return (new EMEVD.Instruction(1003, hostId, data), null);
        }
        int present = clientType == 1 ? HostCount : 0;
        bool holds = comparison switch
        {
            0 => present == count, 1 => present != count, 2 => present > count, 3 => present < count,
            4 => present >= count, 5 => present <= count, _ => false,
        };
        return (holds ? RunEvents.Make(1000, alwaysId, first) : NoOp(), null);
    }

    /// <summary>
    /// DS3 conditions on the online session that Elden Ring has no form of, but that a ported world answers the same
    /// way every time (bank 3): 39 "IF Friendly Phantom Count Comparison" (no summoned phantoms: 0), 21 "IF Owns DLC"
    /// (the DLC maps are ported: owned) and 29 "IF Multiplayer Network Penalized" (never).
    /// <para>
    /// Up to 1.0.640 they had no Elden Ring form, and a condition without one drops its whole event. Demon Prince
    /// (m50 15005812) asks for 2+ phantoms before giving the survivor its co-op damage cut, so the event that ends the
    /// first phase was dropped: nothing turned the demons' immortality off, they never died at zero health and the
    /// second phase never began (Devin's 1.0.640 playtest). Halflight's start (m51 15105812, 15105814, 15105920) counts
    /// phantoms the same way to pick its SpEffect. Each becomes <see cref="Constant"/> with the single-player answer.
    /// </para>
    /// </summary>
    private static readonly HashSet<int> SoloConditions = [21, 29, 39];

    /// <summary>
    /// DS3 event flags its engine keeps from the online session, with the state a single-player world has. No DS3
    /// script or talk script turns one on, so a ported world never had it on.
    /// <para>
    /// 2100: "no player answers as the Spear of the Church". DS3's scripts only ever turn it off (m51 15105848, when
    /// online and matched) and read it in six places, all in the Ringed City's Halflight fight: 15105812 brings
    /// Halflight in only while it is on, 15105800 ends the fight on his death only while it is on, 15105813/15105814
    /// pick the summoned player's side while it is off. With the flag never on, Judicator Argo spoke, the first
    /// Painting Guardian came, Argo died as DS3 has him do, and Halflight never arrived (1.0.739 playtest,
    /// 2026-11-28).
    /// </para>
    /// </summary>
    public static readonly IReadOnlyDictionary<long, bool> SoloFlags = new Dictionary<long, bool> { [2100] = true };

    /// <summary>How many flag checks of <see cref="SoloFlags"/> got their single-player answer.</summary>
    public int SoloFlagChecks { get; private set; }

    /// <summary>
    /// A check of one of <see cref="SoloFlags"/> with its answer fixed: "IF Event Flag" (3[00]: group, state, flag
    /// type, flag) as <see cref="Constant"/>, and SKIP / END / GOTO IF Event Flag (1003[01], [02], [101]: lines, end
    /// type or label first) as the unconditional form or a no-op. Null for any other line, and for one whose flag or
    /// state is passed into the event.
    /// </summary>
    private EMEVD.Instruction? SoloFlagCheck(EMEVD.Instruction ins, bool parameterized)
    {
        bool condition = ins.Bank == 3 && ins.ID == 0;
        if (!condition && !(ins.Bank == 1003 && ins.ID is 1 or 2 or 101))
            return null;
        // Flag type 0: a plain event flag (1 and 2 name an event's own slot flag).
        if (parameterized || ins.ArgData.Length < 8 || ins.ArgData[2] != 0 || ins.ArgData[1] > 1
            || !SoloFlags.TryGetValue(BitConverter.ToUInt32(ins.ArgData, 4), out bool on))
            return null;
        bool holds = (ins.ArgData[1] != 0) == on;
        var line = condition ? Constant((sbyte)ins.ArgData[0], holds)
            : !holds ? NoOp()
            : RunEvents.Make(1000, ins.ID switch { 1 => 3, 2 => 4, _ => 103 }, ins.ArgData[0]);
        if (line is not null)
            SoloFlagChecks++;
        return line;
    }

    /// <summary>DS3's 4[26] "IF Player Remaining Yoel Level Count" (Result Condition Group, Comparison Type, Target Level Count).</summary>
    public const int YoelLevelsCondition = 26;

    /// <summary>DS3's 2004[60] "Set Character Remaining Yoel Levels" (Level Count).</summary>
    public const int YoelLevelsSet = 60;

    /// <summary>The levels Yoel of Londor gives in all (DS3's new-game event 700 sets the count to 5).</summary>
    public const int YoelLevels5 = 5;

    /// <summary>
    /// The levels Yoel of Londor has drawn out, kept in the mod's own saved flags as a 3-bit event value (0 to 5;
    /// a save from before this reads 0, a full count). DS3 keeps "remaining levels" in the player's own data:
    /// 2004[60] sets it, Yoel's "Draw out true strength" menu (1:107) spends one, events ask it with 4[26] and his
    /// talk script with f45(34, ...). Elden Ring has none of that.
    /// <para>
    /// Up to #432 the setter did nothing and every check answered for a full count, so his Firelink event
    /// (m40 14005740) survived and he stood ready to talk, but "count &lt;= 0", when he dies and Yuria (14005520) takes
    /// his place, could never come. Now: 2004[60] n assigns 5 - n drawn, 4[26] "remaining cmp t" asks the value as
    /// "drawn cmp' 5 - t" (3[12], the comparison turned round), the talk script asks the same value
    /// (<see cref="TalkPort"/>, f101) and counts each draw by turning <see cref="YoelDrawPulse"/> on, which
    /// <see cref="Ds3Setup"/>'s event adds to the value.
    /// </para>
    /// </summary>
    public const uint YoelDrawnFlag = RunEvents.FlagBlock + 160, YoelDrawnBits = 3;

    /// <summary>Turned on by Yoel's talk script as he draws out a level; the counting event adds one and turns it off.</summary>
    public const uint YoelDrawPulse = RunEvents.FlagBlock + 163;

    /// <summary>A comparison seen from the other side: left cmp right == right cmp' left (0 ==, 1 !=, 2 &gt;, 3 &lt;, 4 &gt;=, 5 &lt;=).</summary>
    public static int Mirror(int comparison) => comparison switch { 2 => 3, 3 => 2, 4 => 5, 5 => 4, _ => comparison };

    /// <summary>How many "Remaining Yoel Level Count" checks became checks of the drawn count.</summary>
    public int YoelLevelChecks { get; private set; }

    private (EMEVD.Instruction?, Mapping?) YoelLevels(EMEVD.Instruction ins, bool parameterized)
    {
        if (parameterized || _ds3.Get(ins.Bank, ins.ID) is not { } from || from.Args.Count < 3)
            return (null, null);
        long Value(int i) => Emedf.Read(ins.ArgData, from.Args[i]);
        var (group, comparison, target) = ((sbyte)Value(0), (int)Value(1), Value(2));
        // remaining cmp target  <=>  5 - drawn cmp target  <=>  drawn cmp' 5 - target
        long threshold = YoelLevels5 - target;
        EMEVD.Instruction? line;
        if (threshold is >= 0 and <= YoelLevels5 && _er.Get(3, 12) is { Args.Count: >= 5 } value)
        {
            var data = Emedf.Defaults(value);
            Emedf.Write(data, value.Args[0], group);
            Emedf.Write(data, value.Args[1], YoelDrawnFlag);
            Emedf.Write(data, value.Args[2], YoelDrawnBits);
            Emedf.Write(data, value.Args[3], Mirror(comparison));
            Emedf.Write(data, value.Args[4], threshold);
            line = new EMEVD.Instruction(3, 12, data);
        }
        else
        {
            // A target outside 0-5 answers the same for every count: settle it on the full one.
            line = Constant(group, Compare(YoelLevels5, comparison, target));
        }
        if (line is not null)
            YoelLevelChecks++;
        return (line, null);
    }

    private (EMEVD.Instruction?, Mapping?) SetYoelLevels(EMEVD.Instruction ins, bool parameterized)
    {
        if (parameterized || _ds3.Get(ins.Bank, ins.ID) is not { Args.Count: >= 1 } from || _er.Get(2003, 41) is not { Args.Count: >= 6 } op)
            return (NoOp(), null);
        long drawn = Math.Clamp(YoelLevels5 - Emedf.Read(ins.ArgData, from.Args[0]), 0, YoelLevels5);
        var data = Emedf.Defaults(op);
        Emedf.Write(data, op.Args[0], YoelDrawnFlag);
        Emedf.Write(data, op.Args[1], YoelDrawnBits);
        Emedf.Write(data, op.Args[2], drawn);
        Emedf.Write(data, op.Args[3], 0);
        Emedf.Write(data, op.Args[4], 0);
        Emedf.Write(data, op.Args[5], 5); // assign
        return (new EMEVD.Instruction(2003, 41, data), null);
    }

    /// <summary>How many friendly phantoms a ported world has: none (Elden Ring's co-op is not DS3's summon signs).</summary>
    public const int SoloPhantoms = 0;

    /// <summary>A condition in <see cref="SoloConditions"/> as one with the same fixed answer.</summary>
    private (EMEVD.Instruction?, Mapping?) SoloCondition(EMEVD.Instruction ins, bool parameterized)
    {
        if (parameterized || _ds3.Get(ins.Bank, ins.ID) is not { } from || from.Args.Count == 0)
            return (null, null); // a value passed in decides it: can't be settled here
        long Value(int i) => i < from.Args.Count ? Emedf.Read(ins.ArgData, from.Args[i]) : 0;
        var group = (sbyte)Value(0);
        bool holds = ins.ID switch
        {
            // Result group, Desired Comparison State, Comparison Type, Target Count.
            39 => Compare(SoloPhantoms, (int)Value(2), Value(3)) == (Value(1) != 0),
            // Result group, Owns DLC (1: owned).
            21 => Value(1) != 0,
            _ => false,
        };
        return (Constant(group, holds), null);
    }

    /// <summary>
    /// The SpEffects only DS3's people event animations cast (<see cref="TalkPort.PoseEffects"/>: 150 and its like, on
    /// for as long as a kneel, a seat or a walk into place plays). Null: none known.
    /// <para>
    /// DS3's events ask whether the player still has one to tell that a scripted pose wasn't broken off: the level-up
    /// kneel (common_func 20006005, started by the Fire Keeper's talk flag 74000135) cancels the request the moment
    /// "player lacks 150" holds. Elden Ring's player has none of DS3's event animations, so never has the effect, and
    /// the ported event turned the request flag off again the frame after the talk script turned it on (1.0.667,
    /// "leveling up from the firekeeper did not work, a window did not appear"). A ported world's player counts as
    /// holding the pose: "has" always holds and "lacks" never does (<see cref="Constant"/>).
    /// </para>
    /// <para>
    /// The same goes for the characters with a body of their own who strike the poses. Their ported bodies play their own
    /// clips, which don't cast DS3's pose effects either. The Fire Keeper's level-up gesture (common_func 20006006, her animation 20000) waits
    /// for the talk to end and plays her closing animation 20001 only if she still "has 150"; when she lacks it, the
    /// event counts the gesture as broken, turns the flag off and plays nothing, so she stayed in the gesture after
    /// the player left (1.0.913 playtest). Any such character's check of a pose effect gets the fixed answer.
    /// </para>
    /// <para>
    /// People with the player's body (<see cref="IsPerson"/>) are asked for real: they play DS3's poses, which cast the
    /// effects.
    /// </para>
    /// </summary>
    public IReadOnlySet<long>? PlayerPoses { get; init; }

    /// <summary>
    /// Whether a DS3 entity is a person with the player's body (<see cref="PeoplePoses.Cast"/>), who holds DS3's poses and
    /// their effects since 26 Dec 2026. Up to then everybody "had" every pose effect, so what waits for a person to leave
    /// a pose never came: m31's flag 73100374 stayed on for as long as Siegward was there. Null: nobody is.
    /// </summary>
    public Func<long, bool>? IsPerson { get; init; }

    /// <summary>How many "IF Character Has SpEffect" lines about a pose are asked of the people themselves.</summary>
    public int PersonPoseChecks { get; private set; }

    /// <summary>
    /// Whether a line about pose effects asks people alone (the literal character, or every one the event is started with)
    /// and all the effects it names have a row here.
    /// </summary>
    private bool AsksPeople(EMEVD.Instruction ins, Emedf.Instr from, IReadOnlySet<long> paramBytes)
    {
        if (IsPerson is null)
            return false;
        List<long> who = [Emedf.Read(ins.ArgData, from.Args[1])];
        if (paramBytes.Contains(from.Args[1].Offset))
            who = SourceOf(from.Args[1]) is { } source ? [.. PassedValues(_event!.ID, source).Where(v => v > 0)] : [];
        return who.Count > 0 && who.All(IsPerson) && EffectsAsked(ins, from, paramBytes) is { Count: > 0 } asked && asked.All(e => SpEffects?.Invoke(e) is not null);
    }

    /// <summary>
    /// DS3 player animations that end in a held pose (<see cref="PlayerEventAnims.Held"/>): they never end by
    /// themselves, so a line that plays one and waits for it to end waits for good.
    /// <para>
    /// DS3's level-up kneel (common_func 20006005 line 27) plays 90250 on the player with "wait for completion", then
    /// turns "kneeling" (74000137) on and waits for the menu to close before the stand-up 90260. DS3 counts the
    /// kneel as done when its own clip ends; the ported state hands over to the kneeling loop 90270 and the wait
    /// never ended: the flag never came on and the stand-up never played (1.0.839, kneeling 60 s after the menu
    /// closed). Such a line plays the animation without waiting.
    /// </para>
    /// </summary>
    public IReadOnlySet<long>? HeldPlayerAnims { get; init; }

    /// <summary>How many lines stopped waiting for a <see cref="HeldPlayerAnims"/> animation.</summary>
    public int HeldWaits { get; private set; }

    /// <summary>
    /// "Rotate Character" (2004[14]: entity, relative entity, animation, wait) and "Force Animation Playback"
    /// (2003[18]: entity, animation, loop, wait...) on the player with a <see cref="HeldPlayerAnims"/> animation and
    /// "wait" on: the same line with "wait" off. The animation may be passed in when every start line passes a held
    /// one (or none, 0 or -1). Null for any other line.
    /// </summary>
    private EMEVD.Instruction? NoHeldWait(EMEVD.Instruction ins, IReadOnlySet<long> paramBytes)
    {
        if (!(ins.Bank == 2004 && ins.ID == 14 || ins.Bank == 2003 && ins.ID == 18) || _ds3.Get(ins.Bank, ins.ID) is not { } def)
            return null;
        var entity = def.Args.FirstOrDefault(a => a.Name.StartsWith("Entity ID", StringComparison.Ordinal));
        var anim = def.Args.FirstOrDefault(a => a.Name.Contains("Animation ID", StringComparison.Ordinal));
        var wait = def.Args.FirstOrDefault(a => a.Name.StartsWith("Should Wait For Completion", StringComparison.Ordinal));
        if (entity is null || anim is null || wait is null || paramBytes.Contains(wait.Offset) || Emedf.Read(ins.ArgData, wait) == 0)
            return null;
        bool player = !paramBytes.Contains(entity.Offset) && Emedf.Read(ins.ArgData, entity) == Player;
        if (player ? !PlayerHeld(ins, anim, paramBytes) : !PersonHeld(ins, entity, anim, paramBytes))
            return null;
        var data = (byte[])ins.ArgData.Clone();
        Emedf.Write(data, wait, 0);
        if (player)
            HeldWaits++;
        else
            HeldPersonWaits++;
        return new EMEVD.Instruction(ins.Bank, ins.ID, data);
    }

    /// <summary>Whether a line on the player plays a <see cref="HeldPlayerAnims"/> animation (passed in: every start line passes one, or none).</summary>
    private bool PlayerHeld(EMEVD.Instruction ins, Emedf.Arg anim, IReadOnlySet<long> paramBytes)
    {
        if (HeldPlayerAnims is not { Count: > 0 })
            return false;
        if (!paramBytes.Contains(anim.Offset))
            return HeldPlayerAnims.Contains(Emedf.Read(ins.ArgData, anim));
        var source = SourceOf(anim);
        return source is not null && PassedValues(_event!.ID, source.Value) is { Count: > 0 } passed
            && passed.Any(HeldPlayerAnims.Contains) && passed.All(v => v <= 0 || HeldPlayerAnims.Contains(v));
    }

    /// <summary>
    /// The DS3 characters' held animations by DS3 entity (<see cref="PeopleHeldAnims.Lookup"/>): a script line that
    /// waits for a person's animation to end can't wait for one of these (the Fire Keeper's level-up gesture 20000).
    /// </summary>
    public Func<long, IReadOnlySet<long>?>? HeldPersonAnims { get; init; }

    /// <summary>How many lines stopped waiting for a person's held animation (<see cref="HeldPersonAnims"/>).</summary>
    public int HeldPersonWaits { get; private set; }

    /// <summary>The (DS3 entity, animation) pairs whose wait was dropped, for the port log.</summary>
    public SortedSet<(long Entity, long Anim)> HeldPersonPairs { get; } = [];

    /// <summary>
    /// Whether a line on a character other than the player plays an animation that character holds. With the entity or
    /// the animation passed in, every start line of the event is read as one (entity, animation) pair, and each pair
    /// with an animation must be held: a common event shared with people whose animation ends keeps its wait.
    /// </summary>
    private bool PersonHeld(EMEVD.Instruction ins, Emedf.Arg entity, Emedf.Arg anim, IReadOnlySet<long> paramBytes)
    {
        if (HeldPersonAnims is null)
            return false;
        var pairs = new List<(long Entity, long Anim)>();
        long? entitySource = paramBytes.Contains(entity.Offset) ? SourceOf(entity) : null;
        long? animSource = paramBytes.Contains(anim.Offset) ? SourceOf(anim) : null;
        if (paramBytes.Contains(entity.Offset) && entitySource is null || paramBytes.Contains(anim.Offset) && animSource is null)
            return false;
        if (entitySource is null && animSource is null)
            pairs.Add((Emedf.Read(ins.ArgData, entity), Emedf.Read(ins.ArgData, anim)));
        else
            foreach (var args in PassedArgs(_event!.ID))
            {
                long Value(long source) => args.Length >= source + 4 ? BitConverter.ToInt32(args, (int)source) : 0;
                pairs.Add((entitySource is { } es ? Value(es) : Emedf.Read(ins.ArgData, entity), animSource is { } an ? Value(an) : Emedf.Read(ins.ArgData, anim)));
            }
        var played = pairs.Where(p => p.Anim > 0).ToList();
        if (played.Count == 0 || played.Any(p => p.Entity == Player || p.Entity <= 0 || HeldPersonAnims(p.Entity) is not { } held || !held.Contains(p.Anim)))
            return false;
        foreach (var p in played)
            HeldPersonPairs.Add(p);
        return true;
    }

    /// <summary>The parameter byte the current line's argument <paramref name="arg"/> takes its value from, or null.</summary>
    private long? SourceOf(Emedf.Arg arg) =>
        _event?.Parameters.FirstOrDefault(p => p.InstructionIndex == _line && p.TargetStartByte == arg.Offset)?.SourceStartByte;

    /// <summary>The arguments (after the event ID) of every learned start line of event <paramref name="callee"/>.</summary>
    public List<byte[]> PassedArgs(long callee)
    {
        var rows = new List<byte[]>();
        foreach (var (script, _) in _learned)
            foreach (var ins in script.Events.SelectMany(e => e.Instructions))
            {
                if (ins.Bank != 2000 || ins.ID is not (0 or 6))
                    continue;
                int head = ins.ID == 0 ? 8 : 4;
                if (ins.ArgData.Length >= head && BitConverter.ToUInt32(ins.ArgData, head - 4) == callee)
                    rows.Add(ins.ArgData[head..]);
            }
        return rows;
    }

    /// <summary>
    /// Characters DS3 placed on a map state the port leaves out (<see cref="MapStates.LeftOut"/>): DS3 entity and DS3
    /// region -> whether DS3's map has that character standing in that region, or null for any other pair (or a
    /// character the port placed).
    /// <para>
    /// DS3's scripts can wait for a helper character to stand in a region: Aldrich's start (m37 13705810) waits for
    /// the player AND Anri's summon helper 3700707 in the fog-wall region 3702800, where the map file puts her. That
    /// helper is on the map states 1200/1201 (layer bits 14/15), which no DS3 script sets, so the port leaves her out,
    /// and Elden Ring never counts a character that isn't there as standing anywhere: Aldrich's AI stayed off, he
    /// never moved and his bar never came (1.0.913 playtest). The check gets the answer DS3's map gives.
    /// </para>
    /// </summary>
    public Func<long, long, bool?>? AbsentInArea { get; set; }

    /// <summary>How many area checks about a left-out character got DS3's answer.</summary>
    public int AbsentAreaChecks { get; private set; }

    /// <summary>
    /// "IF In/Outside Area" (3[02]: group, inside, entity, region, count) about a character of
    /// <see cref="AbsentInArea"/> as a condition with the fixed answer; null for any other line (one whose character,
    /// region or state is passed in stays as written).
    /// </summary>
    private EMEVD.Instruction? AbsentAreaCheck(EMEVD.Instruction ins, IReadOnlySet<long> paramBytes)
    {
        if (_ds3.Get(3, 2) is not { } from || from.Args.Count < 4 || new[] { 0, 1, 2, 3 }.Any(i => paramBytes.Contains(from.Args[i].Offset)))
            return null;
        long entity = Emedf.Read(ins.ArgData, from.Args[2]), region = Emedf.Read(ins.ArgData, from.Args[3]);
        if (entity == Player || AbsentInArea!(entity, region) is not { } inside)
            return null;
        var line = Constant((sbyte)Emedf.Read(ins.ArgData, from.Args[0]), inside == (Emedf.Read(ins.ArgData, from.Args[1]) != 0));
        if (line is not null)
            AbsentAreaChecks++;
        return line;
    }

    /// <summary>The player's entity ID in both games' scripts.</summary>
    public const long Player = 10000;

    /// <summary>How many "IF Character Has SpEffect" lines about a DS3 pose got a fixed answer.</summary>
    public int PlayerPoseChecks { get; private set; }

    /// <summary>
    /// "IF Character Has SpEffect" (4[05]: group, entity, SpEffect, should have) asked of the player, or of a character with
    /// a body of its own posing with them (<see cref="AsksPeople"/> for the rest), about one of <see cref="PlayerPoses"/>, as a condition with the fixed answer; null
    /// for any other line (an effect or answer passed into the event isn't known here and stays as written; a
    /// passed-in character is fine, as nobody here casts the pose effects).
    /// </summary>
    private EMEVD.Instruction? PlayerPose(EMEVD.Instruction ins, IReadOnlySet<long> paramBytes)
    {
        if (PlayerPoses is null || _ds3.Get(4, 5) is not { } from || from.Args.Count < 4
            || new[] { 0, 3 }.Any(i => paramBytes.Contains(from.Args[i].Offset)))
            return null;
        if (paramBytes.Contains(from.Args[2].Offset))
        {
            // The effect is passed in: a pose only when every start line passes a pose (or "none", -1 or 0, which
            // the event skips). The level-up kneel's stand-up waits for "player has X28" (155, cast by DS3's kneeling
            // loop 90270): left as written, Elden Ring's player never got it and stayed kneeling after the menu
            // closed (1.0.792).
            var source = _event?.Parameters.FirstOrDefault(p => p.InstructionIndex == _line && p.TargetStartByte == from.Args[2].Offset)?.SourceStartByte;
            if (source is null || PassedValues(_event!.ID, source.Value) is not { Count: > 0 } passed
                || !passed.Any(PlayerPoses.Contains) || !passed.All(v => v <= 0 || PlayerPoses.Contains(v)))
                return null;
        }
        else if (!PlayerPoses.Contains(Emedf.Read(ins.ArgData, from.Args[2])))
            return null;
        if (AsksPeople(ins, from, paramBytes))
        {
            PersonPoseChecks++;
            return null;
        }
        bool shouldHave = Emedf.Read(ins.ArgData, from.Args[3]) != 0;
        // A person this event has just put into a pose of its own (a gesture) has left the pose they talk in: the talk
        // pose's effects are gone and the gesture's are held. DS3's 20006006 waits for "talk over and she has 155"
        // (the gesture loop) to play her closing animation 20001, or for "she has 150" (back in her talk pose) to stop
        // without it. Answering "has" to both stopped the event before 20001 every time, so the Fire Keeper stayed in
        // her level-up gesture after the menu closed (1.0.913 and 1.0.931).
        if (PosedByThisEvent(ins, from, paramBytes) && EffectsAsked(ins, from, paramBytes) is { } asked)
        {
            int talk = asked.Count(TalkPoseEffects.Contains);
            if (talk > 0 && talk < asked.Count)
                return null;
            if (talk > 0)
                shouldHave = !shouldHave;
        }
        var line = Constant((sbyte)Emedf.Read(ins.ArgData, from.Args[0]), shouldHave);
        if (line is not null)
            PlayerPoseChecks++;
        return line;
    }

    /// <summary>
    /// The pose effects a person holds for as long as they stand or sit in the pose they talk in (DS3's talk scripts
    /// ask the speaker about exactly these with f60 before greeting: 150, 151, 152, 159, read off DS3's 47 talk
    /// scripts on 2026-11-25, see <see cref="TalkPort.PoseEffects"/>). Every other pose effect (155 the kneel and
    /// gesture loops cast, 153, 158 ...) belongs to a pose the person is put into.
    /// </summary>
    public static readonly IReadOnlySet<long> TalkPoseEffects = new HashSet<long> { 150, 151, 152, 159 };

    /// <summary>
    /// Whether the "Has SpEffect" line <paramref name="ins"/> asks about a person (not the player) whom an earlier line
    /// of the same event forced into an animation (2003[18] Force Animation Playback or 2004[14] Rotate Character with
    /// an animation): the same literal entity, or the same passed-in parameter.
    /// </summary>
    private bool PosedByThisEvent(EMEVD.Instruction ins, Emedf.Instr from, IReadOnlySet<long> paramBytes)
    {
        if (_event is not { } e)
            return false;
        var entityArg = from.Args[1];
        long? source = paramBytes.Contains(entityArg.Offset)
            ? e.Parameters.FirstOrDefault(p => p.InstructionIndex == _line && p.TargetStartByte == entityArg.Offset)?.SourceStartByte
            : null;
        long entity = source is null ? Emedf.Read(ins.ArgData, entityArg) : 0;
        if (source is null && (entity == Player || entity <= 0))
            return false;
        for (int j = 0; j < _line && j < e.Instructions.Count; j++)
        {
            var prior = e.Instructions[j];
            (int entityAt, int animAt) = (prior.Bank, prior.ID) switch { (2003, 18) => (0, 1), (2004, 14) => (0, 2), _ => (-1, -1) };
            if (entityAt < 0 || _ds3.Get(prior.Bank, prior.ID) is not { } doc || doc.Args.Count <= animAt)
                continue;
            long? Source(int at) => e.Parameters.FirstOrDefault(p => p.InstructionIndex == j && p.TargetStartByte == doc.Args[at].Offset)?.SourceStartByte;
            var priorSource = Source(entityAt);
            bool same = source is not null ? priorSource == source : priorSource is null && Emedf.Read(prior.ArgData, doc.Args[entityAt]) == entity;
            if (!same)
                continue;
            if (Source(animAt) is not null || Emedf.Read(prior.ArgData, doc.Args[animAt]) > 0)
                return true;
        }
        return false;
    }

    /// <summary>The pose effects a "Has SpEffect" line can ask about: its literal effect, or every value passed in.</summary>
    private List<long>? EffectsAsked(EMEVD.Instruction ins, Emedf.Instr from, IReadOnlySet<long> paramBytes)
    {
        if (!paramBytes.Contains(from.Args[2].Offset))
            return [Emedf.Read(ins.ArgData, from.Args[2])];
        var source = _event?.Parameters.FirstOrDefault(p => p.InstructionIndex == _line && p.TargetStartByte == from.Args[2].Offset)?.SourceStartByte;
        return source is null ? null : PassedValues(_event!.ID, source.Value).Where(v => v > 0).ToList();
    }

    /// <summary>
    /// The values every start line of the learned scripts passes to event <paramref name="callee"/> at parameter byte
    /// <paramref name="source"/> (as 32-bit numbers).
    /// </summary>
    public HashSet<long> PassedValues(long callee, long source)
    {
        var values = new HashSet<long>();
        foreach (var (script, _) in _learned)
            foreach (var ins in script.Events.SelectMany(e => e.Instructions))
            {
                if (ins.Bank != 2000 || ins.ID is not (0 or 6))
                    continue;
                int head = ins.ID == 0 ? 8 : 4;
                if (ins.ArgData.Length >= head + source + 4 && BitConverter.ToUInt32(ins.ArgData, head - 4) == callee)
                    values.Add(BitConverter.ToInt32(ins.ArgData, head + (int)source));
            }
        return values;
    }

    /// <summary>DS3/Elden Ring comparison types: 0 ==, 1 !=, 2 &gt;, 3 &lt;, 4 &gt;=, 5 &lt;=.</summary>
    public static bool Compare(long left, int comparison, long right) => comparison switch
    {
        0 => left == right, 1 => left != right, 2 => left > right, 3 => left < right, 4 => left >= right, 5 => left <= right, _ => false,
    };

    /// <summary>
    /// A condition that always holds, or never does, in group <paramref name="group"/>: Elden Ring's "IF Game Cycle"
    /// (3[17]) asking for at least 0 cycles (always) or fewer than 0 (never). Null when Elden Ring's definitions lack it.
    /// </summary>
    public EMEVD.Instruction? Constant(sbyte group, bool holds)
    {
        if (_er.Get(3, 17) is not { } cycle || cycle.Args.Count < 3)
            return null;
        var data = Emedf.Defaults(cycle);
        Emedf.Write(data, cycle.Args[0], group);
        Emedf.Write(data, cycle.Args[1], holds ? 4 : 3);
        Emedf.Write(data, cycle.Args[2], 0);
        return new EMEVD.Instruction(3, 17, data);
    }

    /// <summary>`event-coverage [ds3.emedf.json er.emedf.json]`: which DS3 instructions convert, and to what.</summary>
    public static int CoverageReport(string ds3Json, string erJson)
    {
        var port = new EventPort(Emedf.Parse(File.ReadAllText(ds3Json)), Emedf.Parse(File.ReadAllText(erJson)), [], new FlagMap());
        var missing = new List<string>();
        foreach (var i in port._ds3.All.OrderBy(i => i.Bank).ThenBy(i => i.Id))
        {
            var m = port.MappingFor(i.Bank, i.Id);
            if (m is null)
                missing.Add(i.ToString());
            else if (m.From.Name != m.To.Name || m.Source.Any(x => x < 0) || m.Source.Length != m.From.Args.Count)
                Console.WriteLine($"{i} -> {m.To}: {string.Join(", ", m.To.Args.Select((a, k) => m.Source[k] < 0 ? $"{a.Name}=default" : $"{a.Name}<-{m.From.Args[m.Source[k]].Name}"))}");
        }
        var (mapped, total) = port.Coverage();
        Console.WriteLine($"no Elden Ring form ({missing.Count}): {string.Join("; ", missing)}");
        Console.WriteLine($"event-coverage: {mapped} of {total} DS3 instructions convert");
        return 0;
    }

    /// <summary>How many DS3 instructions have an Elden Ring form, for the report.</summary>
    public (int Mapped, int Total) Coverage()
    {
        int mapped = 0, total = 0;
        foreach (var i in _ds3.All)
        {
            total++;
            if (MappingFor(i.Bank, i.Id) is not null)
                mapped++;
        }
        return (mapped, total);
    }
}
