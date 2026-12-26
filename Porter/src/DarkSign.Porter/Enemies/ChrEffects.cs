using System.Collections.Concurrent;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a ported DS3 enemy shows, sounds like and can do beyond its attacks' damage, for every enemy the same way
/// (Devin, 1.0.299 playtest: the Jailer has no lantern glow or weapon effects, no laugh and no health drain, and
/// "this kind of deep work shouldn't need to be done for each enemy"). Until now a ported enemy kept its Elden Ring
/// template's effect and sound events on DS3's animations, none of DS3's SpEffects, and its behaviour rows that fire
/// a projectile or cast an effect were the template's or left out.
/// <list type="bullet">
/// <item>Abilities: the SpEffects DS3's NpcParam row gives the enemy (the Jailer's lantern glow is one, 11900), the
/// ones its moves cast and its hits apply, and the projectiles its moves fire (the Jailer's health drain is a mist
/// bullet, behaviours 222300200 / 210, whose hit applies "HP Reduction" 11880), with the effects those chain to.
/// The weapon port's SpEffect, visual row and bullet ports do the rows; an enemy effect's new ID is
/// 700,000,000 + its DS3 ID, so a move can name it before the row exists.</item>
/// <item>Visual effects: the effect events of DS3's moves, and every effect the rows above show, converted into
/// the character's own effect binder (<see cref="FxrPort.ChrConverter"/>).</item>
/// <item>Sounds: the character and effect sounds DS3's moves and effects play, in a sound bank of the character's
/// own (<see cref="ChrSounds"/>).</item>
/// </list>
/// In a move that plays a DS3 animation the effect events are DS3's alone (the template's, stretched onto another
/// animation, are dropped), and so are the character's own sounds once it has a bank. Report:
/// Work\reports\enemy-effects.tsv. Method (RULE 3): the event layouts are DSAnimStudio's TAE templates for both
/// games, the param relations sn0wsh00's FXR / bullet articles and Paramdex (see VfxPort, BulletPort), the bank
/// layout the community's custom sound banks (see WwiseBank.WriteOwnBank).
/// </summary>
public sealed class ChrEffects
{
    public const int SpEffectBase = 700_000_000;
    public const string ReportFile = "enemy-effects.tsv";
    private const int BulletEvent = 2;

    /// <summary>
    /// The Elden Ring ID of a DS3 SpEffect an enemy uses (DS3's go up to 160,000,000; Elden Ring's own stay below
    /// 100,000,000): Elden Ring's own row for a mark its shared behaviour script reads (<see cref="ScriptMarks"/>), a new one
    /// for every other. Moves, AI, map scripts, dialogue and NpcParam rows all ask here, so they agree.
    /// </summary>
    public static int SpEffectId(int ds3Id) => ScriptMarks.ErId(ds3Id) ?? ScriptRules.OwnId(ds3Id) ?? (ds3Id is > 0 and < 300_000_000 ? SpEffectBase + ds3Id : -1);

    /// <summary>TAE events that cast SpEffects: Elden Ring's parameter length and where the IDs are (see MovesetPort.SpEffectEvents).</summary>
    internal static readonly Dictionary<int, (int Length, int[] Ids)> SpEffectEvents = new()
    {
        [66] = (8, [0]), [67] = (8, [0]), [302] = (16, [0]), [331] = (16, [0, 4]), [401] = (8, [0]),
    };

    /// <summary>The SpawnFFX family (see <see cref="EffectEvents"/>): 112 spawns by floor material and 113 has no ID.</summary>
    public static bool IsEffectType(int type) => type is >= 95 and <= 121 and not 112 and not 113;

    public static bool IsSoundType(int type) => type is >= 128 and <= 131;

    /// <summary>Sound kinds that belong to a creature: its own sounds (1 c), effect sounds (5 s), voice (7 v) and
    /// floor-material sounds (8, see <see cref="FloorSoundKind"/>).</summary>
    public static bool IsOwnSoundKind(int kind) => kind is 1 or 5 or 7 or FloorSoundKind;

    /// <summary>
    /// DS3's floor-material sound kind (TAE sound type 8): a step, landing or body slam that DS3 plays as the
    /// character's own c-sound of that ID, or a variant of it chosen by the floor under it (Corrupted Gundyr's
    /// 511001001 has c511001001 with c511001020/021 beside it in fdp_c5110.fev; 344 of his 1,013 sound events are
    /// this kind). Elden Ring's characters never use kind 8 in their moves (their steps are c-sounds whose floor
    /// variants Wwise picks), so these events were left with their DS3 IDs and played nothing. They are ported as
    /// c-sounds that go by the floor the same way (<see cref="FloorSounds"/>).
    /// </summary>
    public const int FloorSoundKind = 8;

    /// <summary>The sound a DS3 sound event plays, as the port builds it (floor-material sounds: <see cref="ChrSounds.FloorSound"/>).</summary>
    internal (int Kind, int Id)? PortedSound(TAE.Event e) =>
        SoundPort.Sound(e) is not { } s ? null
        : s.Kind == FloorSoundKind ? _sounds?.FloorSound(s.Id) ?? (1, s.Id)
        : s;

    private readonly PorterContext _ctx;
    private readonly GameArchives? _er;
    private readonly PARAM? _ds3Npc, _erNpc, _ds3SpEffects;
    private readonly Ds3EffectRefs? _refs;
    private readonly EffectEvents _events;
    private readonly FxrPort.ChrConverter _converter;
    private readonly FxrPort.ChrBinderLayout _layout;
    private readonly SpEffectPort? _planned;
    private readonly ChrSounds? _sounds;
    private readonly ScriptEffects? _scripts;
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<int, Built> _built = new();
    private readonly ConcurrentDictionary<int, int> _ported = new();

    /// <summary>An event group of each type and the parameter lengths Elden Ring uses for it, from the player's and the templates' TAEs.</summary>
    internal Dictionary<int, TAE.EventGroup> Groups { get; } = [];
    internal Dictionary<int, HashSet<int>> Lengths { get; } = [];
    private readonly byte[]? _swingSample, _soundSample;

    /// <summary>What one character got, for the params step and the report.</summary>
    public sealed class Built
    {
        public required ChrPort.Plan Plan { get; init; }
        public bool HasBinder, BinderCreated;
        public int EffectsWanted, EffectsPorted;
        public Dictionary<string, int> EffectReasons = [];
        public HashSet<int> Cast = [];
        public int CastPorted;
        public ChrSounds.Result? Sounds;
        public int EventsAdded, EventsDropped, TemplateDropped;
        /// <summary>The template's own SpEffects left off moves that play a DS3 animation (<see cref="Enemies.ScriptMarks.KeptOnStandIn"/>).</summary>
        public int TemplateSpEffects;
        public Dictionary<string, int> Events = [];
        public int NpcEffects, NpcEffectsSkipped;
        /// <summary>DS3 effects its row names that DS3's scripts only take off (left out), and ones they only put on (added).</summary>
        public List<int> ScriptDropped = [], ScriptAdded = [];
        /// <summary>Effects DS3's scripts put on in the place of one the enemy starts with (<see cref="TakeAnothersPlace"/>), left to the script.</summary>
        public List<int> ScriptLater = [];
        /// <summary>AI state markers DS3's scripts put on, left out of the row.</summary>
        public List<int> ScriptMarkers = [];
        /// <summary>Effects DS3's scripts put on that don't last (<see cref="Lasts"/>): what a script does at a moment, left out of the row.</summary>
        public List<int> ScriptMoments = [];
        /// <summary>DS3 marks of its rows that the behaviour scripts read (<see cref="Enemies.ScriptMarks"/>, <see cref="ScriptRules"/>).</summary>
        public List<int> Marks = [];
        /// <summary>DS3's rules for the marks of its rows and moves that go into its own behaviour script.</summary>
        public IReadOnlyList<ScriptRules.Rule> Rules = [];
        public string Note = "";
    }

    public IReadOnlyDictionary<int, Built> Characters => _built;

    /// <summary>The sounds DS3's event scripts play from the characters' banks: DS3 character, DS3 sound, its new number.</summary>
    public IEnumerable<(int Ds3Chr, int Ds3, int Er)> ScriptedSounds() =>
        from built in _built.Values
        from sound in _sounds?.Scripted(built.Plan.Ds3.Chr) ?? []
        let number = built.Sounds?.Map(sound.Kind, sound.Id)
        where number is not null
        select (built.Plan.Ds3.Chr, sound.Id, number.Value);

    /// <summary>Files written straight into the mod folder (the sound banks), for the enemy port's manifest.</summary>
    public ConcurrentBag<string> Written { get; } = [];

    private ChrEffects(PorterContext ctx, GameArchives? er, PARAM? erNpc, PARAM? ds3Npc, PARAM? ds3SpEffects, Ds3EffectRefs? refs, EffectEvents events,
        FxrPort.ChrConverter converter, FxrPort.ChrBinderLayout layout, SpEffectPort? planned, ChrSounds? sounds, byte[]? swingSample, byte[]? soundSample,
        ScriptEffects? scripts = null)
    {
        _scripts = scripts;
        _ctx = ctx;
        _er = er;
        _erNpc = erNpc;
        _ds3Npc = ds3Npc;
        _ds3SpEffects = ds3SpEffects;
        _refs = refs;
        _events = events;
        _converter = converter;
        _layout = layout;
        _planned = planned;
        _sounds = sounds;
        _swingSample = swingSample;
        _soundSample = soundSample;
    }

    /// <summary>
    /// Reads what every character's port shares: which event parameters hold effect IDs (from the player's and every
    /// planned enemy's TAE of both games), Elden Ring's event groups and lengths, DS3's effect files, the layout of
    /// Elden Ring's character effect binders, and the sound bank reader. Null (with a note) when it is switched off
    /// or something it needs is missing: the enemies then keep their template's effects and sounds.
    /// </summary>
    public static ChrEffects? Create(PorterContext ctx, GameArchives er, GameArchives ds3, IReadOnlyList<ChrPort.Plan> plans, List<string> notes)
    {
        try
        {
            TAE.ValidateEventBank = false;
            // DS3's behaviour-script deaths, read before any SpEffect row is built (SpEffectPort leaves revival off the
            // effects the map events hold: Ds3DeathRules.HeldByEvents).
            Maps.Ds3DeathRules.Load(ds3);
            var full = plans.Where(p => p.Method == ChrPort.Method.Full).ToList();
            BND4 Taes(GameArchives archives, IEnumerable<string> paths)
            {
                var all = new ConcurrentBag<BinderFile>();
                Parallel.ForEach(paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(archives.Contains), Parallelism.Options, path =>
                {
                    try
                    {
                        foreach (var f in BND4.Read(archives.Read(path)).Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
                            all.Add(new BinderFile(f.Flags, 0, $"{path}|{f.Name}", f.Bytes));
                    }
                    catch (Exception e) when (e is not OutOfMemoryException) { }
                });
                var bnd = new BND4();
                bnd.Files.AddRange(all.OrderBy(f => f.Name, StringComparer.Ordinal));
                return bnd;
            }
            var ds3Paths = full.SelectMany(p => MoveOwners.Sources(ds3, p.Ds3.Chr)).Select(c => $"/chr/c{c:D4}.anibnd.dcx").Prepend("/chr/c0000.anibnd.dcx");
            var erPaths = full.Select(p => $"/chr/c{p.TemplateChr:D4}.anibnd.dcx").Prepend("/chr/c0000.anibnd.dcx");
            var ds3Taes = Taes(ds3, ds3Paths);
            var erTaes = Taes(er, erPaths);
            var ds3Fx = FxrPort.Ds3Index(ds3);
            var events = EffectEvents.Find(ds3Taes, erTaes, ds3Fx);
            var layout = new FxrPort.ChrBinderLayout(FxrPort.ErChrBinders(er));
            if (!layout.CanCreate)
                throw new InvalidDataException("Elden Ring has no character effect binder to take the layout from");
            var erEvents = new List<TAE.Event>();
            foreach (var f in erTaes.Files)
                try { erEvents.AddRange(TAE.Read(f.Bytes).Animations.SelectMany(a => a.Events)); }
                catch (Exception e) when (e is not OutOfMemoryException) { }
            var erParams = ctx.LoadParams(PorterGame.EldenRing);
            var ds3Params = ctx.LoadParams(PorterGame.DarkSouls3);
            SpEffectPort? planned = null;
            planned = new SpEffectPort(erParams, ds3Params, SpEffectId, full: true);
            // The layouts a ported sound event takes: Elden Ring's most common one-shot character sound (see
            // MovesetPort.SoundEvents) and its most common 128.
            var swing = erEvents.Where(e => e.Type == 129 && SoundPort.Sound(e) is { Kind: 1 }).Select(e => e.GetParameterBytes(false))
                .Where(b => b.Length >= 32).GroupBy(Convert.ToHexString).MaxBy(g => g.Count())?.First();
            var sound = erEvents.Where(e => e.Type == 128).Select(e => e.GetParameterBytes(false)).GroupBy(Convert.ToHexString).MaxBy(g => g.Count())?.First();
            ChrSounds? sounds = null;
            if ((swing ?? sound) is not null)
                try
                {
                    var templateIds = erEvents.Select(SoundPort.Sound).Where(s => s is { Kind: 1 }).GroupBy(s => s!.Value.Id)
                        .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).Take(50).ToList();
                    sounds = ChrSounds.Create(ctx, er, ds3, templateIds, erParams.GetPlain(FloorSounds.Table), notes);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    notes.Add($"enemy sounds: off, the templates' sounds stay ({ChrPort.Describe(e)})");
                }
            var scripts = ScriptEffects.Read(ds3, notes);
            var fx = new ChrEffects(ctx, er, erParams.Get("NpcParam"), ds3Params.Get("NpcParam"), ds3Params.Get("SpEffectParam"),
                new Ds3EffectRefs(ds3Params, "BehaviorParam", "AtkParam_Npc"), events, new FxrPort.ChrConverter(ds3Fx, er), layout, planned, sounds, swing, sound, scripts);
            foreach (var g in erEvents.Where(e => e.Group is not null).GroupBy(e => e.Type))
                fx.Groups[g.Key] = g.First().Group!;
            foreach (var g in erEvents.GroupBy(e => e.Type))
                fx.Lengths[g.Key] = g.Select(e => e.GetParameterBytes(false).Length).ToHashSet();
            Console.WriteLine($"enemies: effects: {ds3Taes.Files.Count} DS3 and {erTaes.Files.Count} Elden Ring TAE files read for event layouts; " +
                              $"SpEffects {(planned is null ? "off" : "on")}, sounds {(sounds is null ? "off" : "on")}");
            return fx;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            notes.Add($"enemy effects: off, the templates' effects and sounds stay ({ChrPort.Describe(e)})");
            return null;
        }
    }

    /// <summary>For the self-tests: the port over params and effect files built in memory, with no game behind it.</summary>
    internal static ChrEffects ForTest(PorterContext ctx, PARAM? ds3Npc, PARAM? ds3SpEffects, EffectEvents events, FxrPort.ChrConverter converter,
        FxrPort.ChrBinderLayout layout, SpEffectPort? planned, byte[]? swingSample, IEnumerable<TAE.Event> erEvents, ScriptEffects? scripts = null)
    {
        var fx = new ChrEffects(ctx, null, null, ds3Npc, ds3SpEffects, null, events, converter, layout, planned, null, swingSample, null, scripts);
        foreach (var g in erEvents.GroupBy(e => e.Type))
            fx.Lengths[g.Key] = g.Select(e => e.GetParameterBytes(false).Length).ToHashSet();
        return fx;
    }

    /// <summary>For the self-tests: the params step with a given SpEffect port.</summary>
    internal void UseForTest(SpEffectPort sp) => _sp = sp;

    // ---- Files (port-maps step 1, beside port-weapons) ----

    /// <summary>One character's effects: converts and files them, then converts its moves' events.</summary>
    public sealed class Session
    {
        private readonly ChrEffects _fx;
        public Built Built { get; }
        public FxrPort.Result Effects { get; }
        private readonly Dictionary<int, int> _cast;
        private readonly ChrSounds.Result? _sounds;
        internal Session(ChrEffects fx, Built built, FxrPort.Result effects, Dictionary<int, int> cast, ChrSounds.Result? sounds)
        {
            _fx = fx;
            Built = built;
            Effects = effects;
            _cast = cast;
            _sounds = sounds;
        }

        /// <summary>Whether the character has a bank of DS3 sounds (then its own sounds are DS3's alone).</summary>
        public bool HasSounds => _sounds is { Ported.Count: > 0 };

        public enum Fate { Other, Drop, Add }

        /// <summary>
        /// Whether a template event is dropped from a move that now plays a DS3 animation. standIn: the nearest DS3 move, for want
        /// of one of the same ID; window: DS3's events bring a critical window of their own.
        /// </summary>
        public bool DropsTemplate(TAE.Event e, bool standIn = false, bool window = false)
        {
            if (SpEffectEvents.ContainsKey(e.Type))
            {
                int id = e.GetParameterBytes(false) is { Length: >= 4 } p ? BitConverter.ToInt32(p, 0) : -1;
                if (standIn && ScriptMarks.KeptOnStandIn(id) && !(window && id is ScriptMarks.CriticalWindow or ScriptMarks.StanceBreakWindow))
                    return false;
                Built.TemplateSpEffects++;
                return true;
            }
            bool drop = IsEffectType(e.Type) || (HasSounds && IsSoundType(e.Type) && SoundPort.Sound(e) is { } s && IsOwnSoundKind(s.Kind));
            if (drop)
                Built.TemplateDropped++;
            return drop;
        }

        /// <summary>
        /// A DS3 event for Elden Ring: an effect event with its converted effects, a SpEffect event with the ported
        /// effects' IDs, a projectile event in Elden Ring's layout, a sound event playing the ported sound. Drop: it
        /// is one of those and can't be carried (a DS3 ID left in would name something unrelated). Other: not this
        /// port's business.
        /// </summary>
        public (Fate Fate, int Type, byte[]? Bytes) Convert(TAE.Event e, long animId = 0)
        {
            var result = ConvertEvent(e, animId);
            if (result.Fate != Fate.Other)
            {
                var what = e.Type == BulletEvent ? "projectile" : IsEffectType(e.Type) ? "effect" : IsSoundType(e.Type) ? "sound" : "SpEffect";
                var key = $"{what} {(result.Fate == Fate.Add ? "added" : "dropped")}";
                Built.Events[key] = Built.Events.GetValueOrDefault(key) + 1;
                if (result.Fate == Fate.Add) Built.EventsAdded++;
                else Built.EventsDropped++;
            }
            return result;
        }

        private (Fate Fate, int Type, byte[]? Bytes) ConvertEvent(TAE.Event e, long animId)
        {
            var bytes = e.GetParameterBytes(false);
            if (IsEffectType(e.Type))
                return _fx._events.Convert(e, Effects) is { } fxBytes ? (Fate.Add, e.Type, fxBytes) : (Fate.Drop, e.Type, null);
            if (SpEffectEvents.TryGetValue(e.Type, out var layout))
            {
                var er = Resize(bytes, layout.Length);
                if (er is null)
                    return (Fate.Drop, e.Type, null);
                bool any = false;
                foreach (var offset in layout.Ids)
                {
                    if (offset + 4 > bytes.Length || BitConverter.ToInt32(bytes, offset) is not (> 0 and var id))
                        continue;
                    if (!_cast.TryGetValue(id, out var newId) || newId <= 0)
                        return (Fate.Drop, e.Type, null);
                    BitConverter.GetBytes(ScriptMarks.Window(newId, animId)).CopyTo(er, offset);
                    any = true;
                }
                return any ? (Fate.Add, e.Type, er) : (Fate.Drop, e.Type, null);
            }
            if (e.Type == BulletEvent)
            {
                // The behaviour judge it names is kept; the row it finds is ported with the character's variation.
                if (!_fx.Lengths.TryGetValue(BulletEvent, out var lengths) || !lengths.Contains(bytes.Length))
                    return (Fate.Drop, e.Type, null);
                return (Fate.Add, e.Type, BulletPort.ConvertEvent(bytes));
            }
            if (IsSoundType(e.Type) && _fx.PortedSound(e) is { } s && IsOwnSoundKind(SoundPort.Sound(e)!.Value.Kind))
            {
                if (!HasSounds)
                    return (Fate.Other, e.Type, null); // the template's sound events stay as they are
                if (_sounds!.Map(s.Kind, s.Id) is not { } id)
                    return (Fate.Drop, e.Type, null);
                // A sound that goes by the floor is a c-sound like the rest: its bank picks the variant.
                return _fx.SoundEvent(s.Kind == FloorSoundKind ? 1 : s.Kind, id, _sounds.Loops(s.Kind, s.Id), SoundPlace.Of(e)) is { } sound ? (Fate.Add, sound.Type, sound.Bytes) : (Fate.Drop, e.Type, null);
            }
            return (Fate.Other, e.Type, null);
        }

        // DS3's parameters at Elden Ring's length: zero padded, or cut when only zeros go.
        private static byte[]? Resize(byte[] bytes, int length)
        {
            if (bytes.Length == length)
                return (byte[])bytes.Clone();
            if (bytes.Length < length)
                return [.. bytes, .. new byte[length - bytes.Length]];
            return bytes.AsSpan(length).IndexOfAnyExcept((byte)0) < 0 ? bytes[..length] : null;
        }
    }

    /// <summary>
    /// A ported sound as an Elden Ring sound event: the game's own one-shot Wwise_PlaySound_BySlot (129) layout the
    /// weapon port found to play new sounds (see MovesetPort.SoundEvents), else the most common 128. loops: the
    /// sound loops until it is stopped, so it ends with the event as Elden Ring's own long sound events do.
    /// <para>One sound event of DS3 plays one sound (1.15.2, 0x9b05f0). Elden Ring's plays two (2.7.2, 0x42b010): its own, and
    /// right after it the second one it names (+20 kind, +24 number). Where that is 0 the program picks one by itself
    /// from the last four digits of the first (0x4553c0): 1xxx to 4xxx, steps and landings in both games, get Elden Ring's
    /// own footfall over them (c999 01 000 to 03 000; c998 in water for its giants). A number below 0 is neither, the only way to
    /// have no second sound. Up to PR 703 the second sound was the ported one itself, so every cry, step and swing of a
    /// ported enemy played twice at the same moment: twice as strong, and hollow wherever a sound has several takes.
    /// (The weapons' sounds had the same until 1.0.410. Theirs stay at 0: for the player the program picks none.)</para>
    /// </summary>
    internal (int Type, byte[] Bytes)? SoundEvent(int kind, int id, bool loops = false, SoundPlace? place = null)
    {
        int type = _swingSample is not null ? 129 : 128;
        var layout = type == 129 ? _swingSample : _soundSample;
        if (layout is null || layout.Length < 8)
            return null;
        var at = place ?? SoundPlace.Centre;
        var bytes = (byte[])layout.Clone();
        BitConverter.GetBytes(kind).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        if (type == 129 && bytes.Length >= 32)
        {
            // Where the sound plays: DS3's own dummy poly when its event names one (the model is DS3's, so it has it), else
            // the body's centre. Up to 1.0.973 every ported sound took the template's dummy poly, which DS3's model may not
            // have: Darkeater Midir plays all of his 1,055 DS3 sound events at named dummy polys (800, 420, 400, 70, ...) on
            // a Dragonkin Soldier template, and was silent.
            BitConverter.GetBytes(at.Dummy).CopyTo(bytes, 8);
            BitConverter.GetBytes(at.Slot).CopyTo(bytes, 12);
            BitConverter.GetBytes((short)at.State).CopyTo(bytes, 16);
            // PlaybackBehaviorType: until the sound ends. A loop goes with the event, and so does a sound held in a slot, which
            // is what DS3's slots are for; every slot event of Elden Ring's own enemies says 1 as well.
            bytes[18] = loops || at.Slot >= 0 ? (byte)1 : (byte)0;
            BitConverter.GetBytes(kind).CopyTo(bytes, 20);
            BitConverter.GetBytes(NoSecondSound).CopyTo(bytes, 24);
            bytes[28] = unchecked((byte)-1); // no weapon offset
        }
        return (type, bytes);
    }

    /// <summary>The second sound of a sound event that has none, not even the footfall Elden Ring would add.</summary>
    internal const int NoSecondSound = -1;

    /// <summary>
    /// Where and when a DS3 sound event plays: the dummy poly (-1: the body's centre), the slot that holds the sound for as long
    /// as the event lasts (-1: none, it plays out), and the state (stateInfo) the character must be in (0: any).
    /// </summary>
    internal readonly record struct SoundPlace(int Dummy, int Slot, int State)
    {
        public static readonly SoundPlace Centre = new(-1, -1, 0);

        /// <summary>
        /// PlaySound_DummyPoly (131) names a dummy poly at +8, PlaySound_ByStateInfo (129) all three (+8, +12, +16). Up to PR 703
        /// only 131 was read: 1,800 sounds of the Curse-rotted Greatwood and Pontiff Sulyvahn came from the middle of their
        /// bodies, the ones Friede, the Demon in Pain and Ariandel's wolves hold ran on after a move was broken off, and all
        /// Winged Knights had the sound of those in the Grand Archives (<see cref="SpEffectPort.WingedState"/>).
        /// </summary>
        public static SoundPlace Of(TAE.Event e) => (e.Type, e.GetParameterBytes(false)) switch
        {
            (131, { Length: >= 12 } b) => Centre with { Dummy = BitConverter.ToInt32(b, 8) },
            (129, { Length: >= 18 } b) => new(BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12), SpEffectPort.ErState(BitConverter.ToUInt16(b, 16))),
            _ => Centre,
        };
    }

    private static string SfxBinder(int chr) => $"/sfx/sfxbnd_c{chr:D4}.ffxbnd.dcx";

    /// <summary>
    /// Everything one fully ported character shows and sounds like, before its moves are merged: follows DS3's
    /// params from its NpcParam rows and its moves' events to the effects it needs, files them in its effect binder
    /// (the template's, cloned; a new one when the template has none), decides which SpEffects its moves cast are
    /// ported, and builds its sound bank.
    /// </summary>
    public Session Open(ChrPort.Plan plan, Dictionary<string, (BND4 Bnd, DCX.CompressionInfo Compression)> binders, IReadOnlyList<TAE.Event> ds3Events,
        List<string> notes)
    {
        var built = new Built { Plan = plan };
        var effects = new FxrPort.Result();
        var cast = new Dictionary<int, int>();
        var refs = _refs?.Fresh();
        var carried = new HashSet<int>();
        foreach (var npcId in plan.Ds3.NpcParams)
            if (refs is not null && _ds3Npc?[npcId] is { } row)
            {
                // Its own effects, and those DS3's map scripts put on it (Pontiff's sword auras): their effects go in its binder too.
                var on = Enumerable.Range(0, 32).Select(k => ParamDefaults.Int(row, $"spEffectId{k}")).Concat(_scripts?.Set(npcId) ?? new HashSet<int>()).ToList();
                carried.UnionWith(on);
                on.ForEach(refs.AddSpEffect);
                refs.AddVariation(ParamDefaults.Int(row, "behaviorVariationId"));
            }
        built.Cast = MovesetPort.TaeSpEffects(ds3Events).ToHashSet();
        foreach (var id in built.Cast)
            refs?.AddSpEffect(id);
        carried.UnionWith(built.Cast);
        built.Rules = ScriptRules.For(carried);
        var wanted = _events.Ids(ds3Events).Concat(refs?.Fxr ?? []).Where(id => id > 0).ToHashSet();
        built.EffectsWanted = wanted.Count;
        var lockWatch = System.Diagnostics.Stopwatch.StartNew();
        lock (_lock)
        {
            Timing.Add("enemy effects, one at a time (waiting)", lockWatch.Elapsed);
            lockWatch.Restart();
            if (wanted.Count > 0)
            {
                var key = SfxBinder(plan.NewChr);
                bool had = binders.TryGetValue(key, out var binder);
                if (!had)
                    binder = OwnBinder(plan);
                effects = _converter.AddTo(binder.Bnd, wanted, _layout);
                built.EffectsPorted = wanted.Count(effects.Effects.ContainsKey); // not counting the effects those play
                foreach (var g in effects.Reasons.Values.GroupBy(r => r.StartsWith("plays f", StringComparison.Ordinal) ? "plays an effect that was left out" : r))
                    built.EffectReasons[g.Key] = g.Count();
                if (effects.Effects.Count > 0)
                {
                    binders[key] = binder;
                    built.HasBinder = true;
                    built.BinderCreated = !had;
                    foreach (var (ds3Id, newId) in effects.Effects)
                        _ported[ds3Id] = newId;
                }
            }
            // The SpEffects its moves cast: a script marker ("[HKS] ...") Elden Ring has no counterpart of (ScriptMarks)
            // means nothing to its scripts.
            foreach (var id in built.Cast)
            {
                var name = (_ds3SpEffects?[id]?.Name ?? "").TrimStart();
                cast[id] = name.StartsWith("[HKS]", StringComparison.OrdinalIgnoreCase) && !ScriptMarks.Read(id) ? -1 : _planned?.Port(id) ?? -1;
            }
            built.CastPorted = cast.Count(c => c.Value > 0);
            Timing.Add("enemy effects, one at a time (held)", lockWatch.Elapsed);
        }
        ChrSounds.Result? sounds = null;
        if (_sounds is not null)
        {
            var wantedSounds = ds3Events.Where(e => IsSoundType(e.Type)).Select(PortedSound).OfType<(int Kind, int Id)>()
                .Concat(effects.Sounds.Select(id => (5, id))).Concat(_sounds.Scripted(plan.Ds3.Chr))
                .Where(s => ChrSounds.Has(s.Item1)).Distinct().ToList();
            try
            {
                sounds = _sounds.Build(plan, wantedSounds, effects.UnheldSounds);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"sounds: not ported, the template's stay ({ChrPort.Describe(e)})");
            }
        }
        built.Sounds = sounds;
        var session = new Session(this, built, effects, cast, sounds);
        if (sounds?.BankFile is { } bankFile)
            Written.Add(bankFile);
        notes.Add($"effects: {built.EffectsPorted} of {built.EffectsWanted} DS3 effects in {(built.HasBinder ? built.BinderCreated ? "a new effect binder" : "the template's effect binder" : "no binder")}"
                  + $", {built.CastPorted} of {built.Cast.Count} SpEffects its moves cast"
                  + (sounds is null ? "" : $", {sounds.Ported.Count} of {sounds.Wanted} DS3 sounds in {(sounds.BankFile is null ? "no bank" : sounds.BankName)}"));
        _built[plan.NewChr] = built;
        return session;
    }

    // An effect binder for a character whose template has none under its own ID: the one its NpcParam row names
    // (SfxResBankId, another character's), else an empty one in Elden Ring's layout.
    private (BND4 Bnd, DCX.CompressionInfo Compression) OwnBinder(ChrPort.Plan plan)
    {
        int named = _erNpc?[plan.Template.NpcParam] is { } row ? ParamDefaults.Int(row, "SfxResBankId") : -1;
        if (named > 0 && _er is not null && _er.Contains(SfxBinder(named)))
            try
            {
                var (bytes, compression) = _er.ReadWithCompression(SfxBinder(named));
                return (BND4.Read(bytes), compression);
            }
            catch (Exception e) when (e is not OutOfMemoryException) { }
        return _layout.Create();
    }

    // ---- Params (port-maps step 2, on port-weapons' regulation.bin) ----

    private SpEffectPort? _sp;
    private BulletPort? _bullets;

    /// <summary>
    /// DS3 SpEffects the ported maps' event scripts set, clear or check on characters (<see cref="Maps.MapEvents.ScriptSpEffects"/>):
    /// ported too, so a scripted effect change (Pontiff's sword auras, the Jailer's eye glow swap) finds its row at
    /// 700,000,000 + the DS3 ID even when no move casts it. The events step points the scripts there.
    /// </summary>
    public IReadOnlyCollection<int> ScriptSpEffectIds { get; set; } = [];

    /// <summary>
    /// DS3 SpEffects the ported AI scripts check: ported too, and kept on an
    /// NpcParam row that names them even when they show nothing (a state marker such as the wolf's 5020, which the
    /// script reads to choose its attacks).
    /// </summary>
    public IReadOnlySet<int> AiSpEffectIds { get; set; } = new HashSet<int>();

    /// <summary>The DS3 behaviour rows the maps' scripts and burning objects fire by themselves (<see cref="Maps.MapEvents.ScriptIds"/>).</summary>
    public IReadOnlyCollection<int> ScriptBehaviorIds { get; set; } = [];

    private AttackParamPort? _attacks;

    /// <summary>
    /// The attack port for the enemies' behaviour variations, with DS3's SpEffects (cast by a behaviour, applied by a
    /// hit, in full) and projectiles ported along, and every row that shows an effect pointed at the converted ones.
    /// </summary>
    public AttackParamPort Attacks(ParamStore regulation, ParamStore ds3, List<string> notes)
    {
        var effects = new FxrPort.Result();
        foreach (var (ds3Id, newId) in _ported)
            effects.Effects[ds3Id] = newId;
        notes.Add(ScriptedPictures(effects.Effects, Ds3EffectRefs.Scripted(ds3, ScriptSpEffectIds, ScriptBehaviorIds), Maps.MapSfx.ReadTable(_ctx)));
        try
        {
            _sp = new SpEffectPort(regulation, ds3, SpEffectId, full: true);
            _sp.BindVisuals(effects);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            notes.Add($"enemy effects: SpEffects not ported ({ChrPort.Describe(e)})");
            _sp = null;
        }
        if (regulation.Get("SpEffectParam") is { } erEffects)
        {
            ScriptRules.AddMarks(erEffects);
            Openings.AddRow(erEffects);
        }
        Console.WriteLine(PoisePort.AddRows(regulation, ds3, _sp is { } hits ? id => hits.Port(id) : null));
        _attacks = new AttackParamPort(regulation, ds3, "BehaviorParam", "AtkParam_Npc") { Effects = _sp, Trails = effects };
        try
        {
            _bullets = _attacks.Bullets = new BulletPort(regulation, ds3, _sp, _attacks.PortBulletAttack);
            _bullets.Bind(effects);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            notes.Add($"enemy effects: projectiles not ported ({ChrPort.Describe(e)})");
        }
        // The effects the moves cast were given their IDs when the files were built; their rows are added here.
        if (_sp is not null)
            foreach (var built in _built.Values.OrderBy(b => b.Plan.NewChr))
                foreach (var id in built.Cast.Where(id => ScriptMarks.Read(id)
                             || !(_ds3SpEffects?[id]?.Name ?? "").TrimStart().StartsWith("[HKS]", StringComparison.OrdinalIgnoreCase))
                             .Concat(built.Rules.SelectMany(r => r.Named)).Distinct().Order()) // what a rule asks for or puts on: 11420 comes from the player's weapon
                    _sp.Port(id);
        if (_sp is not null && ScriptSpEffectIds.Count > 0)
        {
            int ported = 0, missing = 0;
            foreach (var id in ScriptSpEffectIds.Order())
            {
                if (_ds3SpEffects?[id] is not { } row)
                {
                    missing++;
                    continue;
                }
                if (IsScriptMarker(row) && !ScriptMarks.Read(id))
                    continue;
                if (_sp.Port(id) > 0)
                    ported++;
            }
            notes.Add($"enemy effects: {ported} of {ScriptSpEffectIds.Count} SpEffects the map scripts use ported ({missing} not in DS3's SpEffectParam)");
        }
        if (_sp is not null && AiSpEffectIds.Count > 0)
        {
            int ported = AiSpEffectIds.Order().Count(id => _sp.Port(id) > 0);
            notes.Add($"enemy effects: {ported} of {AiSpEffectIds.Count} SpEffects the AI scripts check ported");
        }
        return _attacks;
    }

    /// <summary>
    /// What the maps' scripts put on somebody or fire themselves takes its pictures from the common effect file (port-weapons
    /// converts them there, <see cref="Maps.MapEvents.ScriptPictures"/>), which is always loaded. A character's own file is
    /// loaded only where that character is, and pictures no character has were in none: up to PR 694 the great arrows of the
    /// Undead Settlement's giant (5310, 5430, 5530) and the Profaned Capital's fireballs (5900) flew unseen. <paramref name="effects"/>: DS3 effect ID -> the ported one.
    /// </summary>
    internal static string ScriptedPictures(Dictionary<int, int> effects, IReadOnlySet<int> scripted, IReadOnlyDictionary<int, int> common)
    {
        var shared = scripted.Where(common.ContainsKey).ToList();
        foreach (var id in shared)
            effects[id] = common[id];
        var missing = scripted.Where(id => !effects.ContainsKey(id)).Order().ToList();
        return $"enemy effects: {shared.Count} of the {scripted.Count} pictures of what scripts and traps do are in the common effect file" +
               (missing.Count > 0 ? $"; not converted, so not seen: {string.Join(" ", missing)} (port-weapons converts them)" : "");
    }

    /// <summary>
    /// Whether a DS3 effect stays on for good once applied (effectEndurance below 0). Only such an effect a script puts
    /// on an enemy is part of how the enemy looks or is (Pontiff's sword auras 10640 / 10641: -1), and goes into its
    /// ported row. One that is over at once or after a time is something the script does at that moment:
    /// Yhorm's event 13905860 answers each Storm Ruler hit with one of 11430-11449 (effectEndurance 0, changeHpRate
    /// 5-25: that share of his health, once). Put into his row as effects he starts with, thirteen of them took his
    /// whole health as he loaded: dead in his throne room on every visit, defeat flag on 11 s after the warp
    /// (1.0.863-1.0.894). The converted scripts still apply such effects when DS3's do.
    /// </summary>
    public static bool Lasts(PARAM.Row ds3Effect) =>
        ParamDefaults.Cell(ds3Effect, "effectEndurance")?.Value is not { } time || time is byte[] || Convert.ToDouble(time) < 0;

    /// <summary>
    /// Whether an effect a map script puts on the enemy is part of how it starts and goes onto its row: one that shows,
    /// chains or changes health. A script's stat, stagger or sense change (an enemy that ignores hits until its fight
    /// starts) is left to the converted script, which puts it on and takes it off when DS3's does. The row's own effects
    /// all come along (<see cref="ApplyNpc"/>).
    /// </summary>
    public static bool ShowsOrChains(PARAM.Row ds3Effect) =>
        Enumerable.Range(0, 8).Any(k => ParamDefaults.Int(ds3Effect, $"EffectVfx{k}") > 0)
        || new[] { "replaceSpEffectId", "cycleOccurenceSpEffectId", "atkOccurenceSpEffectId" }.Any(f => ParamDefaults.Int(ds3Effect, f) > 0)
        || ParamDefaults.Int(ds3Effect, "changeHpPoint") != 0
        || (ParamDefaults.Cell(ds3Effect, "changeHpRate")?.Value is { } rate and not byte[] && Convert.ToDouble(rate) != 0)
        // The damage it takes: DS3 gives phantoms and a few bosses their toughness this way (Gael's phantom 0.57).
        || ChrPort.DamageRateFields.Any(f => ParamDefaults.Cell(ds3Effect, f)?.Value is float r && r > 0 && r != 1)
        // The moves it plays: a variant's TAE section (5404 = +1,000,000, the spear Lothric Knight; ChrVariants).
        || (ParamDefaults.Int(ds3Effect, "animIdOffset") > 0);

    /// <summary>
    /// Whether two different effects of a character clash, so the newer one takes the older one's place. Read in both
    /// programs (2026-12-24, Elden Ring 2.7.2 and DS3 1.15.2, the same in both for every category DS3 uses): in spCategory
    /// 100 only at equal categoryPriority; in 110, 130 to 133, 140 and 150 to 174 always; in any other never.
    /// <para>So a character shows several effects of one category at once. DS3's Jailer has three in category 100, his
    /// cyan lantern 11900 (priority 1), blue eyes 11902 (2) and orange iron 11899 (4), and 11895 shows the same three as
    /// one effect. From 1.0.341 to 1.0.1110 the port kept only the highest priority of each category on a row, because the
    /// live list of 1.0.340 held all three where one was expected: that list was right, and the Jailer lost his lantern
    /// and his eyes. No DS3 row names two effects that clash, so every one it names goes on the ported row.</para>
    /// </summary>
    public static bool Clash(PARAM.Row a, PARAM.Row b)
    {
        if (a.ID == b.ID)
            return false;
        int category = ParamDefaults.Int(a, "spCategory");
        if (category != ParamDefaults.Int(b, "spCategory"))
            return false;
        return category is 110 or (>= 130 and <= 133) or 140 or (>= 150 and <= 174)
               || (category == 100 && ParamDefaults.Int(a, "categoryPriority") == ParamDefaults.Int(b, "categoryPriority"));
    }

    /// <summary>
    /// The effects DS3's scripts put on an enemy (<paramref name="added"/>) that would clash with one it already starts
    /// with (<see cref="Clash"/>): they come later in DS3 and take that one's place then. The row keeps the first, and the
    /// converted script puts the later one on when DS3's does (the Old Demon King: his row's 10572, and 10575 only once
    /// the player comes back to the fight).
    /// </summary>
    public static List<int> TakeAnothersPlace(IReadOnlyList<int> own, IEnumerable<int> added, Func<int, PARAM.Row?> row)
    {
        var starts = own.Select(row).OfType<PARAM.Row>().ToList();
        var later = new List<int>();
        foreach (var id in added)
        {
            if (row(id) is not { } effect)
                continue;
            if (starts.Any(s => Clash(s, effect)))
                later.Add(id);
            else
                starts.Add(effect);
        }
        return later;
    }

    /// <summary>
    /// Whether a DS3 effect is one only DS3's behaviour scripts read ("[HKS] ..." in Paramdex's names): it says nothing to
    /// Elden Ring's.
    /// </summary>
    internal static bool IsScriptMarker(PARAM.Row ds3Effect) => (ds3Effect.Name ?? "").TrimStart().StartsWith("[HKS]", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Puts DS3's own effects on a ported row, every one its DS3 row names (they do what DS3's do, or are the markers its
    /// AI and the map scripts ask for), plus the ones DS3's scripts start it with; and the character's effect binder and
    /// sound bank. Up to 1.0.1110 the ones that "only scale the enemy's stats" were left out and the template's kept, so
    /// every ported enemy had the health and attack of the Elden Ring area its template comes from: a High Wall hollow
    /// soldier, built on a Farum Azula skeleton, had 6.56 times its base health and hit 3.53 times as hard, where DS3's
    /// High Wall gives 1.12 and 1.11; a peasant hollow 7.33 and 3.8 for 1.27 and 1.26; the Ringed City's vagabonds 1.66
    /// and 1.49 for 5.42 and 2.54 (all 585 ported rows compared, 2026-12-24). So with the stagger rules: 378 rows flinched
    /// or stood still like their template. The template's effects of the same kind come off (<see cref="TemplateEffects"/>).
    /// </summary>
    public void ApplyNpc(PARAM.Row row, PARAM.Row? ds3Row, ChrPort.Plan plan)
    {
        if (!_built.TryGetValue(plan.NewChr, out var built))
            return;
        if (_sp is not null && ds3Row is not null)
        {
            var have = Enumerable.Range(0, 32).Select(k => ParamDefaults.Int(row, $"spEffectID{k}")).ToHashSet();
            var own = Enumerable.Range(0, 32).Select(k => ParamDefaults.Int(ds3Row, $"spEffectId{k}")).Where(id => id > 0).ToList();
            var ds3Effects = own;
            var scriptAdded = new HashSet<int>();
            if (_scripts is not null)
            {
                (ds3Effects, var dropped, var added) = _scripts.Apply(ds3Row.ID, own);
                built.ScriptDropped = [.. built.ScriptDropped.Union(dropped)];
                built.ScriptAdded = [.. built.ScriptAdded.Union(added)];
                scriptAdded.UnionWith(added);
            }
            if (_ds3SpEffects is { } ds3Sp)
            {
                var later = TakeAnothersPlace([.. ds3Effects.Where(id => !scriptAdded.Contains(id))], ds3Effects.Where(scriptAdded.Contains), id => ds3Sp[id]);
                ds3Effects = [.. ds3Effects.Except(later)];
                built.ScriptLater = [.. built.ScriptLater.Union(later)];
            }
            foreach (var id in ds3Effects)
            {
                if (_ds3SpEffects?[id] is not { } effect)
                    continue;
                bool ownEffect = own.Contains(id);
                bool mark = ScriptMarks.Read(id);
                bool shows = ownEffect ? mark || !IsScriptMarker(effect) : ShowsOrChains(effect);
                if (!shows && scriptAdded.Contains(id) && AiSpEffectIds.Contains(id))
                {
                    // A state the map scripts switch on later, not part of how the enemy starts.
                    if (!built.ScriptMarkers.Contains(id))
                        built.ScriptMarkers.Add(id);
                    continue;
                }
                // What a script does to the enemy at one moment is not how the enemy starts (Lasts).
                if (scriptAdded.Contains(id) && !Lasts(effect))
                {
                    if (!built.ScriptMoments.Contains(id))
                        built.ScriptMoments.Add(id);
                    continue;
                }
                if (!(shows || AiSpEffectIds.Contains(id)) || _sp.Port(id) is not (> 0 and var newId))
                {
                    built.NpcEffectsSkipped++;
                    continue;
                }
                if (mark && !built.Marks.Contains(id))
                    built.Marks.Add(id);
                // A mark that also shows something (the glowing eyes of a skeleton that will rise) has a row for that beside
                // Elden Ring's; the mark goes first, because the other shows only while the mark's state is on.
                if (!Give(newId, id) || (_sp.ShownBeside(id) is > 0 and var beside && !Give(beside, id)))
                    break;
            }

            // False when the row has no free slot left.
            bool Give(int effect, int ds3Id)
            {
                if (!have.Add(effect))
                    return true;
                int free = Enumerable.Range(0, 32).FirstOrDefault(j => ParamDefaults.Cell(row, $"spEffectID{j}") is not null && ParamDefaults.Int(row, $"spEffectID{j}") <= 0, -1);
                if (free < 0)
                {
                    built.Note = $"NpcParam {row.ID}: its 32 effect slots are full, DS3's {ds3Id} and later ones are left out";
                    return false;
                }
                ParamDefaults.Set(row, $"spEffectID{free}", effect);
                built.NpcEffects++;
                return true;
            }
        }
        // New game plus: DS3's own scaling (74xx, 75xx), not the template's area's.
        if (_sp is not null && ds3Row is not null && ParamDefaults.Cell(ds3Row, "GameClearSpEffectID") is not null)
            ParamDefaults.Set(row, "GameClearSpEffectID", _sp.Port(ParamDefaults.Int(ds3Row, "GameClearSpEffectID")));
        if (built.HasBinder)
            ParamDefaults.Set(row, "SfxResBankId", plan.NewChr);
        if (built.Sounds is { BankFile: not null })
        {
            // The row's bank becomes the character's own; the bank it had (the template's) stays as the second.
            int bank = ParamDefaults.Int(row, "SoundBankId"), add = ParamDefaults.Int(row, "SoundAddBankId");
            if (bank <= 0 || add <= 0 || bank == add)
                ParamDefaults.Set(row, "SoundAddBankId", bank > 0 ? bank : add > 0 ? add : plan.TemplateChr);
            else
                // A template with two banks of its own (Pontiff's Godskin Noble: 3560 and 3570) keeps its second one;
                // up to 1.0.326 the DS3 bank was left out here and Pontiff played no DS3 sound.
                built.Note = $"NpcParam {row.ID}: the DS3 bank replaces the template's first sound bank {bank} (its second, {add}, stays)";
            ParamDefaults.Set(row, "SoundBankId", plan.NewChr);
            if (ParamDefaults.Cell(row, "enableSoundObjDist")?.Value is float off)
                ParamDefaults.Set(row, "enableSoundObjDist", SoundReach(off, built.Sounds.Reach));
        }
    }

    /// <summary>
    /// The distance past which Elden Ring switches all of a character's sounds off (NpcParam enableSoundObjDist and 10 m
    /// more, +0x3f8f44; 0 and less: never). DS3 has no such thing: each sound is heard as far as its event says. Up to
    /// PR #719 a ported row kept its template's, at most 50 m on 100 of 171 characters (the Ancient Wyvern, Corrupted
    /// Gundyr, the Demon in Pain), while many of DS3's attacks and cries carry 79 m and those of its largest (c5260,
    /// c6280) 160 to 300. The template's stays where it is farther.
    /// </summary>
    internal static float SoundReach(float template, float ds3) =>
        template <= 0 ? template : ds3 >= SoundPort.Everywhere ? -1 : Math.Max(template, ds3);

    /// <summary>Once every row is in: lists the characters' sound banks in the game's index and puts their loose media in place.</summary>
    public string Finish(List<string> notes)
    {
        string sounds = "";
        if (_sounds is not null)
            try
            {
                sounds = "; " + _sounds.Finish(_built.Values.Select(b => b.Sounds).OfType<ChrSounds.Result>().ToList());
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"enemy sounds: index or loose media not written ({ChrPort.Describe(e)})");
            }
        WriteReport();
        return $"effects: {_ported.Count} DS3 effects in {_built.Values.Count(b => b.HasBinder)} character effect binders ({_built.Values.Count(b => b.BinderCreated)} new), " +
               $"{_built.Values.Sum(b => b.NpcEffects)} NpcParam effects" +
               (_sp is null ? "" : $", {_sp.Summary}") + (_bullets is null ? "" : $", {_bullets.Summary}") + sounds +
               $" (Work\\reports\\{ReportFile})";
    }

    public void WriteReport()
    {
        var lines = new List<string>
        {
            "new chr\tDS3 chr\tname\teffects ported\teffects wanted\teffect binder\tleft out (reason: count)\tSpEffects cast by moves ported\tcast\tNpcParam effects\tNpcParam effects skipped\t" +
            "sounds ported\tsounds wanted\tsound bank\tsounds left out\tevents added\tevents dropped\ttemplate events dropped\tevents by kind\tnote\t" +
            "NpcParam effects DS3 scripts only take off (left out)\teffects DS3 scripts put on (added)\teffects DS3 scripts put on in the place of another (left to the script)\tAI state markers DS3 scripts put on (left out of the row)\tone-off effects DS3 scripts put on (left out of the row)\t" +
            "marks the behaviour scripts read (DS3>Elden Ring)\ttemplate SpEffects left off DS3 moves\tDS3 rules in its own behaviour script",
        };
        foreach (var b in _built.Values.OrderBy(b => b.Plan.NewChr))
            lines.Add(string.Join('\t', $"c{b.Plan.NewChr:D4}", $"c{b.Plan.Ds3.Chr:D4}", b.Plan.Ds3.Name.Replace('\t', ' '), b.EffectsPorted, b.EffectsWanted,
                b.HasBinder ? b.BinderCreated ? "new" : "template's" : "none",
                string.Join("; ", b.EffectReasons.OrderByDescending(r => r.Value).Select(r => $"{r.Key}: {r.Value}")),
                b.CastPorted, b.Cast.Count, b.NpcEffects, b.NpcEffectsSkipped,
                b.Sounds?.Ported.Count ?? 0, b.Sounds?.Wanted ?? 0, b.Sounds?.BankFile is null ? "none" : b.Sounds.BankName,
                b.Sounds is null ? "" : string.Join("; ", b.Sounds.Reasons.OrderByDescending(r => r.Value).Select(r => $"{r.Key}: {r.Value}")),
                b.EventsAdded, b.EventsDropped, b.TemplateDropped,
                string.Join("; ", b.Events.OrderBy(e => e.Key).Select(e => $"{e.Key}: {e.Value}")), b.Note,
                string.Join(" ", b.ScriptDropped.Order()), string.Join(" ", b.ScriptAdded.Order()),
                string.Join(" ", b.ScriptLater.Order()), string.Join(" ", b.ScriptMarkers.Order()), string.Join(" ", b.ScriptMoments.Order()),
                string.Join(" ", b.Marks.Order().Select(m => SpEffectId(m) == m ? $"{m}" : $"{m}>{SpEffectId(m)}")), b.TemplateSpEffects,
                string.Join("; ", b.Rules.Select(r => $"{string.Join("+", r.Marks)} {r.Function}"))));
        foreach (var (id, reason) in _converter.Reasons.OrderBy(r => r.Key).Take(400))
            lines.Add($"# f{id}: {reason}");
        foreach (var (id, (newId, note)) in _converter.Animated)
            lines.Add($"# moving effect model s{id:D5} -> s{newId:D5}: {note}");
        if (_converter.StrayedModels > 0)
            lines.Add($"# {_converter.StrayedModels} effect models had pieces on a node DS3 doesn't give them; they sit on their mesh's own");
        _sp?.WriteReport(_ctx, "enemy-speffects.tsv");
        var path = _ctx.WorkPath("reports", ReportFile);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines);
    }
}
