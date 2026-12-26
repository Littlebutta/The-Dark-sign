using System.Collections.Concurrent;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3 sounds for ported enemies, each character's in a sound bank of its own (sd\cs_cXXXX.bnk under the character's
/// new ID), the way Elden Ring keeps its own enemies' sounds: the game loads it with the character (NpcParam
/// SoundBankId) and the template's bank stays loaded beside it (SoundAddBankId). The weapons' sounds all go into
/// cs_main, which is always in memory; ninety enemies' sounds as PCM there would not fit.
/// <para>A sound is ported exactly as the weapon port does it (<see cref="SoundPort"/>): the samples DS3's event of
/// that name plays (<see cref="Fev"/>), decoded to PCM, one Play action per layer, under the event name
/// Play_c/s&lt;900000000 + DS3 ID&gt;. The bank itself is the weapon port's "bank of our own"
/// (<see cref="WwiseBank.WriteOwnBank"/>): the new sounds with unchanged copies of cs_main's actor-mixers above
/// them. Samples come from the bank DS3's event file belongs to (fdp_c2230.fev -> fdp_c2230.fsb), encrypted ones
/// included.</para>
/// The game's sound index and the loose copies of the media are written by <see cref="Finish"/>, after port-weapons
/// (which rewrites the index and empties sd\wem) is done.
/// </summary>
public sealed class ChrSounds
{
    private static readonly string[] Suffixes = ["", "b", "c", "d", "e", "f", "g", "h"];
    /// <summary>Banks several characters play from stay in memory up to this many bytes; the rest are read again.</summary>
    private const long CacheLimit = 512L << 20;

    private readonly PorterContext _ctx;
    private readonly GameArchives _er, _ds3;
    private readonly byte[] _main;
    private readonly uint _mainBankId;
    private readonly List<int> _templateIds;
    private readonly Dictionary<string, (Fev.Event Event, string Fsb)> _events;
    // Banks several characters play from, each read once however many characters ask for it at the same time.
    private readonly ConcurrentDictionary<string, Lazy<byte[]?>> _shared = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _missingBanks = new(StringComparer.OrdinalIgnoreCase);
    // Loose media already staged: two characters that play the same DS3 sound name the same file.
    private readonly ConcurrentDictionary<uint, byte> _staged = new();
    private long _cached;
    private int _encrypted;
    // The names Elden Ring gives DS3's floors; null when its table can't be read: every floor then sounds like stone.
    private readonly Dictionary<int, string>? _floors;
    private ILookup<int, (int Kind, int Id)> _scripted = Array.Empty<(int Chr, (int, int) Sound)>().ToLookup(s => s.Chr, s => s.Sound);

    /// <summary>The sounds of a DS3 character's own files that DS3's event scripts play (<see cref="ScriptSounds"/>):
    /// its bank gets them with those its moves play.</summary>
    public IEnumerable<(int Kind, int Id)> Scripted(int ds3Chr) => _scripted[ds3Chr];

    public sealed class Result
    {
        public string BankName = "";
        public uint BankId;
        /// <summary>The bank's file in the mod folder (written as soon as it is built: the PCM of ninety banks does not fit in memory), null when the character has none.</summary>
        public string? BankFile;
        public long BankBytes;
        public int Wanted;
        public HashSet<(int Kind, int Id)> Ported = [];
        /// <summary>DS3's variants for single floors behind the sounds that go by the floor.</summary>
        public int Floors;
        public List<uint> Events = [];
        public List<string> Media = [];

        /// <summary>One line per ported sound for <see cref="ReportFile"/>: what it plays under and the DS3 samples of each layer.</summary>
        public List<string> Lines = [];
        public Dictionary<string, int> Reasons = [];
        /// <summary>How far away the farthest of the ported sounds is heard in DS3, in metres (see <see cref="ChrEffects.SoundReach"/>).</summary>
        public float Reach;
        /// <summary>Samples the bank has under another name than DS3's event, found by their place (<see cref="SampleNames"/>).</summary>
        public int ByPlace;

        /// <summary>The number each ported sound plays under (Play_c&lt;number&gt;), see <see cref="Numbers"/>.</summary>
        public Dictionary<(int Kind, int Id), int> Numbers = [];

        public int? Map(int kind, int id) => Ported.Contains((kind, id)) && Numbers.TryGetValue((kind, id), out var n) ? n : null;

        /// <summary>The ported sounds that loop until their Stop event is posted (see SoundPort.Result.Loops).</summary>
        public HashSet<(int Kind, int Id)> Looping = [];
        public bool Loops(int kind, int id) => Looping.Contains((kind, id));
    }

    private ChrSounds(PorterContext ctx, GameArchives er, GameArchives ds3, byte[] main, uint mainBankId, List<int> templateIds,
        Dictionary<string, (Fev.Event Event, string Fsb)> events, Dictionary<int, string>? floors)
    {
        (_ctx, _er, _ds3, _main, _mainBankId, _templateIds, _events, _floors) = (ctx, er, ds3, main, mainBankId, templateIds, events, floors);
    }

    /// <summary>
    /// What a DS3 sound event that goes by the floor (TAE kind 8) is ported as (<see cref="FloorSounds"/>): a sound of kind 8,
    /// which plays DS3's variant for each floor, or the plain c-sound when DS3 has only the one for stone.
    /// </summary>
    public (int Kind, int Id) FloorSound(int id)
    {
        var (byFloor, number) = FloorSounds.Ported(id, HasEvent);
        return (byFloor && _floors is not null ? ChrEffects.FloorSoundKind : 1, number);
    }

    private bool HasEvent(int id) => _events.ContainsKey($"c{id:D9}");

    // DS3's variants of a floor sound: the floor and the event's name.
    private IEnumerable<(int Floor, string Name)> FloorVariants(int id) =>
        FloorSounds.Variants(id, HasEvent).Select(f => (f, $"c{FloorSounds.On(id, f):D9}"));

    /// <summary>The letter of a ported sound's name: a sound that goes by the floor is a c-sound in both games.</summary>
    private static char? Letter(int kind) => kind == ChrEffects.FloorSoundKind ? 'c' : SoundPort.Letter(kind);

    /// <summary>Whether a sound of this kind can be ported.</summary>
    public static bool Has(int kind) => Letter(kind) is not null;

    /// <summary>Elden Ring's sound numbers have at most nine digits (c431001000, s000525503).</summary>
    public const int MaxNumber = 999_999_999;

    /// <summary>
    /// The numbers one character's ported sounds play under. A DS3 sound whose port number (SoundPort.IdBase + ID,
    /// as the weapon and effect ports use) still has nine digits keeps it, so an effect that plays it (FxrPort, which
    /// only ports sounds below 100,000,000) and the character's moves agree. Every other one, which is every DS3
    /// creature sound (c514001001 -> c1414001001), gets a number in the character's own range the way Elden Ring
    /// numbers its characters' sounds: new character ID * 100,000 + the DS3 sound's last five digits (Pontiff c7113:
    /// c514001001 -> c711301001), the next free one below c&lt;chr&gt;99999 when two DS3 sounds share those digits.
    /// <para>Why: Devin's 1.0.567 and 1.0.640 playtests. Every ported sound he heard had nine digits (weapons,
    /// enemies' effect sounds: fire, ground smashes); every one he didn't had ten (every enemy's own c-sounds: voices,
    /// steps, body sounds), although bank, sound index, NpcParam and TAE checked out on his files
    /// (Work\reports\boss-sounds\REPORT.md, 2026-11-21).</para>
    /// <para>A sound that goes by the floor (kind 8) and the plain c-sound of the same number are two sounds, and get two
    /// numbers.</para>
    /// </summary>
    public static Dictionary<(int Kind, int Id), int> Numbering(int newChr, IEnumerable<(int Kind, int Id)> sounds)
    {
        var numbers = new Dictionary<(int Kind, int Id), int>();
        var taken = new HashSet<(char, int)>();
        var todo = sounds.Distinct().OrderBy(s => s.Kind).ThenBy(s => s.Id).ToList();
        foreach (var s in todo)
            if ((long)SoundPort.IdBase + s.Id <= MaxNumber && Letter(s.Kind) is { } l && taken.Add((l, SoundPort.IdBase + s.Id)))
                numbers[s] = SoundPort.IdBase + s.Id;
        int first = newChr * 100_000, last = first + 99_999;
        int spare = last;
        foreach (var s in todo.Where(s => !numbers.ContainsKey(s)))
        {
            if (Letter(s.Kind) is not { } letter)
                continue;
            int n = first + s.Id % 100_000;
            if (taken.Contains((letter, n)))
            {
                while (spare >= first && taken.Contains((letter, spare)))
                    spare--;
                if (spare < first)
                    continue; // over 100,000 sounds: left out
                n = spare;
            }
            taken.Add((letter, n));
            numbers[s] = n;
        }
        return numbers;
    }

    private static string Staging(PorterContext ctx) => ctx.WorkPath("enemy-sounds", "wem");

    public static ChrSounds Create(PorterContext ctx, GameArchives er, GameArchives ds3, List<int> templateIds, PARAM? floorNames, List<string> notes)
    {
        var main = er.Read(SoundPort.Bank);
        var bank = WwiseBank.Read(main);
        if (Template(bank, templateIds) is null)
            throw new InvalidDataException($"no template sound found in {SoundPort.Bank}");
        if (Directory.Exists(Staging(ctx)))
            Directory.Delete(Staging(ctx), true);
        var events = SoundPort.Ds3Events(ctx, ds3);
        var floors = floorNames is null ? null : FloorSounds.Names(floorNames);
        if (floors?.ContainsKey(FloorSounds.Stone) != true)
        {
            notes.Add($"FAIL enemy sounds: Elden Ring's {FloorSounds.Table} {(floorNames is null ? "is missing" : "has no name for stone")}, so steps and landings sound like stone on every floor");
            floors = null;
        }
        return new ChrSounds(ctx, er, ds3, main, bank.BankId, templateIds, events, floors)
        {
            _scripted = ScriptSounds.OfGame(ds3, events).Where(s => s.Home == ScriptSounds.Home.Character && SoundPort.Letter(s.Kind) is not null)
                .ToLookup(s => s.Chr, s => (s.Kind, s.Id)),
        };
    }

    private static (WwiseBank.HircObject Event, WwiseBank.HircObject Action, WwiseBank.HircObject Sound)? Template(WwiseBank bank, List<int> ids) =>
        ids.Select(id => bank.Chain(FxSoundExplore.Fnv1($"Play_c{id:D9}"))).FirstOrDefault(c => c is not null);

    // A DS3 sound bank's plain bytes. A bank several characters play from is kept (up to CacheLimit), and read once
    // when several characters ask for it at the same time.
    private byte[]? BankBytes(string fsb, bool keep)
    {
        if (_missingBanks.ContainsKey(fsb))
            return null;
        if (!keep)
            return ReadBank(fsb);
        var bytes = _shared.GetOrAdd(fsb, f => new Lazy<byte[]?>(() => ReadBank(f))).Value;
        // Over the limit, it is let go again: the next character reads it again.
        if (bytes is not null && Interlocked.Read(ref _cached) > CacheLimit)
            _shared.TryRemove(fsb, out _);
        return bytes;
    }

    // A loose file in the game's sound folder first, then the archives; decrypted when it has to be.
    private byte[]? ReadBank(string fsb)
    {
        byte[]? bytes = null;
        var loose = Path.Combine(_ctx.GameDir(PorterGame.DarkSouls3), "sound", fsb + ".fsb");
        try
        {
            if (File.Exists(loose))
                bytes = File.ReadAllBytes(loose);
            else if (_ds3.Contains($"/sound/{fsb}.fsb"))
                bytes = _ds3.Read($"/sound/{fsb}.fsb");
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { }
        if (bytes is not null && !Fsb5.Is(bytes))
        {
            bytes = Fsb5.Decrypt(bytes);
            if (bytes is not null)
                Interlocked.Increment(ref _encrypted);
        }
        if (bytes is null)
        {
            _missingBanks.TryAdd(fsb, 0);
            return null;
        }
        Interlocked.Add(ref _cached, bytes.Length);
        return bytes;
    }

    /// <summary>
    /// Builds one character's bank from the DS3 sounds its moves and effects play. A character with no sound that
    /// ports gets no bank.
    /// <para>Characters build their banks side by side. Each parses its own copy of cs_main and numbers its own
    /// sounds, the decoder is safe on many threads (Fsb5.DecodePcm) and caches what it decodes (SoundPort.Pcm), and a
    /// shared DS3 bank is read once. Built one at a time under a lock, the banks held it 179 s while the other
    /// characters waited 890 s in the 12-21 warm9 build, with every sample already decoded in the build cache; the
    /// enemy port runs before any map starts.</para>
    /// </summary>
    /// <param name="unheld">Effect sounds the character's effects play without holding them: they never loop
    /// (see SoundPort.Apply).</param>
    public Result Build(ChrPort.Plan plan, IReadOnlyList<(int Kind, int Id)> wanted, IReadOnlySet<int>? unheld = null) =>
        Timing.Measure("enemy sound banks, side by side (all threads)", () => BuildBank(plan, wanted, unheld));

    private Result BuildBank(ChrPort.Plan plan, IReadOnlyList<(int Kind, int Id)> wanted, IReadOnlySet<int>? unheld)
    {
        var result = new Result { BankName = $"cs_c{plan.NewChr:D4}", Wanted = wanted.Count };
        result.BankId = FxSoundExplore.Fnv1(result.BankName);
        if (wanted.Count == 0)
            return result;
        void Left(string why) => result.Reasons[why] = result.Reasons.GetValueOrDefault(why) + 1;
        result.Numbers = Numbering(plan.NewChr, wanted);

        // Which bank holds which sample names: the bank of the sound's DS3 event file, else (no event, the name
        // rule) the character's own banks.
        var own = new[] { plan.Ds3.Chr, plan.Ds3.Chr / 10 * 10 }.Concat(MoveOwners.Sources(_ds3, plan.Ds3.Chr)).Distinct().Select(c => $"fdp_c{c:D4}").ToList();
        var names = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        void Want(string fsb, string name)
        {
            if (!names.TryGetValue(fsb, out var set))
                names[fsb] = set = [];
            set.Add(name);
        }
        // The waves of DS3's events, with their place in the bank, for one the bank has under another name (SampleNames).
        var waves = new Dictionary<string, Dictionary<string, Fev.Place>>(StringComparer.OrdinalIgnoreCase);
        void WantWaves(Fev.Event ds3Event, string fsb)
        {
            if (!waves.TryGetValue(fsb, out var places))
                waves[fsb] = places = [];
            foreach (var layer in ds3Event.Layers)
                for (int i = 0; i < layer.Waves.Count; i++)
                {
                    Want(fsb, Fev.SampleName(layer.Waves[i]));
                    if (i < layer.Places.Count)
                        places.TryAdd(Fev.SampleName(layer.Waves[i]), layer.Places[i]);
                }
        }
        foreach (var (kind, id) in wanted)
        {
            if (kind == ChrEffects.FloorSoundKind)
            {
                foreach (var variant in FloorVariants(id).Select(f => _events[f.Name]))
                    WantWaves(variant.Event, variant.Fsb);
                continue;
            }
            var name = $"{Letter(kind)}{id:D9}";
            if (_events.TryGetValue(name, out var known))
                WantWaves(known.Event, known.Fsb);
            foreach (var fsb in own.Append(known.Fsb).Where(f => f is not null).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (var suffix in Suffixes)
                    Want(fsb!, name + suffix);
        }
        var samples = new Dictionary<(string Fsb, string Name), Fsb5.Sample>();
        foreach (var (fsb, set) in names)
        {
            // A character's own bank is read for it alone; a shared one (the main banks) is kept for the next.
            if (BankBytes(fsb, keep: !own.Contains(fsb, StringComparer.OrdinalIgnoreCase)) is not { } bytes)
                continue;
            try
            {
                var bankNames = new SampleNames(bytes);
                var renamed = waves.GetValueOrDefault(fsb, []).Select(w => (Wave: w.Key, Place: w.Value, Name: bankNames.Of(w.Key, w.Value)))
                    .Where(w => w.Name is not null && w.Name != w.Wave).ToList();
                set.UnionWith(renamed.Select(w => w.Name!));
                foreach (var s in Fsb5.Read(bytes, set.Contains).Samples)
                    samples.TryAdd((fsb.ToLowerInvariant(), s.Name), s);
                foreach (var (wave, place, name) in renamed)
                    if (samples.TryGetValue((fsb.ToLowerInvariant(), name!), out var s) && place.Fits(s) && samples.TryAdd((fsb.ToLowerInvariant(), wave), s))
                        result.ByPlace++;
            }
            catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
        }
        Fsb5.Sample? Pick(string name, IEnumerable<string?> banks) =>
            banks.Where(b => b is not null).Select(b => samples.GetValueOrDefault((b!.ToLowerInvariant(), name))).FirstOrDefault(s => s is not null);

        var bank = WwiseBank.Read(_main);
        var template = Template(bank, _templateIds)!.Value;
        int templateId = _templateIds.FirstOrDefault(t => bank.Chain(FxSoundExplore.Fnv1($"Play_c{t:D9}")) is not null, -1);
        var stopTemplate = bank.StopTemplate(FxSoundExplore.Fnv1($"Stop_c{templateId:D9}"));
        // As the weapon port: DS3's level, pitch and loops per layer, a looping layer's sample embedded apart with
        // its loop points, and a Stop event for every sound (SoundPort.TuningOf, LoopPoints, StopOf).
        var media = new Dictionary<Fsb5.Sample, (uint Id, byte[] Bytes)>(ReferenceEqualityComparer.Instance);
        var loopMedia = new Dictionary<Fsb5.Sample, (uint Id, byte[] Bytes)>(ReferenceEqualityComparer.Instance);
        var failed = new HashSet<Fsb5.Sample>(ReferenceEqualityComparer.Instance);
        HashSet<uint> taken = [], written = [];
        var wems = new List<(uint Id, byte[] Bytes)>();
        // The samples of each layer of a DS3 event, as far as its bank has them.
        List<(List<Fsb5.Sample> Samples, WwiseBank.Tuning? Tuning)> LayersOf((Fev.Event Event, string Fsb) ds3Event) => ds3Event.Event.Layers
            .Select(l => (Samples: l.Waves.Select(Fev.SampleName).Distinct().Select(w => Pick(w, [ds3Event.Fsb])).OfType<Fsb5.Sample>().ToList(),
                Tuning: (WwiseBank.Tuning?)SoundPort.TuningOf(ds3Event.Event, l)))
            .Where(l => l.Samples.Count > 0).ToList();
        // Their media, without the samples that can't be decoded and the layers left empty by that.
        List<(List<(uint Id, byte[] Bytes)> Media, WwiseBank.Tuning? Tuning)> MediaOf(List<(List<Fsb5.Sample> Samples, WwiseBank.Tuning? Tuning)> layers)
        {
            var built = new List<(List<(uint Id, byte[] Bytes)> Media, WwiseBank.Tuning? Tuning)>();
            foreach (var (layer, tuning) in layers)
            {
                var sounds = new List<(uint Id, byte[] Bytes)>();
                foreach (var s in layer)
                {
                    bool looped = tuning?.Loop == true && SoundPort.LoopPoints(s) is not null;
                    var store = looped ? loopMedia : media;
                    if (!store.ContainsKey(s) && !failed.Contains(s))
                        try
                        {
                            store[s] = looped
                                ? SoundPort.Media(bank, s.Name, WwiseBank.PcmWem(SoundPort.Pcm(s), s.Channels, s.Rate, SoundPort.LoopPoints(s)), loop: true, taken)
                                : SoundPort.Media(bank, s.Name, WwiseBank.PcmWem(SoundPort.Pcm(s), s.Channels, s.Rate), loop: false, taken);
                        }
                        catch (Exception e) when (e is not OutOfMemoryException)
                        {
                            failed.Add(s); // one undecodable sample must not cost the others
                        }
                    if (store.TryGetValue(s, out var m))
                        sounds.Add(m);
                }
                if (sounds.Count > 0)
                    built.Add((sounds, tuning));
            }
            return built;
        }
        // A layer's objects. The same object names the weapon port gives a sound, so one DS3 sound is the same Wwise objects
        // in every bank that holds it (Wwise keeps the first loaded copy of an ID).
        uint Unused(string what, string tag) => SoundPort.UnusedId(bank, $"darksign_{what}_{tag}", taken);
        static string LayerTag(string tag, int layer) => layer == 0 ? tag : $"{tag}_layer{layer}";
        WwiseBank.Layer NewLayer(string tag, List<(uint Id, byte[] Bytes)> sounds, WwiseBank.Tuning? tuning, uint actionId) =>
            new(actionId, Unused("container", tag), sounds.Select((m, v) => (Unused("sound", v == 0 ? tag : $"{tag}_{v}"), m.Id, m.Bytes)).ToList()) { Tuning = tuning };
        static List<(List<Fsb5.Sample> Samples, WwiseBank.Tuning? Tuning)> Unlooped(List<(List<Fsb5.Sample> Samples, WwiseBank.Tuning? Tuning)> layers) =>
            [.. layers.Select(l => (l.Samples, l.Tuning is { Loop: true } t ? t with { Loop = false } : l.Tuning))];
        foreach (var (kind, id) in wanted)
        {
            char letter = Letter(kind)!.Value;
            var name = $"{letter}{id:D9}";
            bool byFloor = kind == ChrEffects.FloorSoundKind;
            // What it plays: for a sound that goes by the floor DS3's variant for each, else the one event of its name.
            var variants = (byFloor ? FloorVariants(id) : _events.ContainsKey(name) ? [(FloorSounds.Stone, name)] : [])
                .Select(v => (v.Floor, _events[v.Name].Event, _events[v.Name].Fsb, Layers: LayersOf(_events[v.Name]))).ToList();
            string? eventBank = variants.Count > 0 ? variants[0].Fsb : null;
            variants.RemoveAll(v => v.Layers.Count == 0);
            if (variants.Count == 0 && !byFloor && Suffixes.Select(v => Pick(name + v, own.Prepend(eventBank))).OfType<Fsb5.Sample>().ToList() is { Count: > 0 } named)
                variants.Add((FloorSounds.Stone, _events.GetValueOrDefault(name).Event, eventBank!, [(named, null)]));
            if (variants.Count == 0)
            {
                // An event without a wave plays nothing in DS3 either; one whose waves the bank lacks is listed with them.
                var lost = (byFloor ? FloorVariants(id).Select(v => _events[v.Name].Event) : _events.TryGetValue(name, out var its) ? [its.Event] : [])
                    .SelectMany(e => e.Layers).SelectMany(l => l.Waves).Distinct().ToList();
                Left(eventBank is null ? "no DS3 event or sample" : lost.Count == 0 ? "silent in DS3 too" : "no DS3 sample");
                if (lost.Count > 0)
                    result.Lines.Add(string.Join('\t', result.BankName, name, "left out", eventBank ?? "", $"no DS3 sample for {string.Join(", ", lost.Take(8))}", ""));
                continue;
            }
            if (!result.Numbers.TryGetValue((kind, id), out int number)) { Left("no free sound number"); continue; }
            uint eventId = FxSoundExplore.Fnv1($"Play_{letter}{number:D9}");
            if (bank.Has(eventId)) { Left("event ID taken"); continue; }
            // A sound that can't get a Stop event must not loop: nothing could end it.
            var stop = SoundPort.StopOfNumber(letter, number, variants[0].Event, stopTemplate);
            if (stop is not null && bank.Has(stop.EventId))
                stop = null;
            // Nor must a sound an effect plays without holding it.
            if (stop is null || (kind == SoundPort.EffectSoundKind && unheld?.Contains(id) == true))
                variants = [.. variants.Select(v => v with { Layers = Unlooped(v.Layers) })];
            var built = variants.Select(v => (v.Floor, Layers: MediaOf(v.Layers))).Where(v => v.Layers.Count > 0).ToList();
            if (built.Count == 0) { Left("not decodable"); continue; }
            string tag = $"{(byFloor ? "floor" : letter)}{id}";
            uint StopAction(int layer) => stop is not null ? Unused("stop", LayerTag(tag, layer)) : 0;
            string floors = "";
            if (byFloor)
            {
                var branches = FloorSounds.Branches(_floors!, built.Select(v => v.Floor).ToHashSet());
                if (!bank.AddSwitchSound(template, eventId, FxSoundExplore.Fnv1(FloorSounds.Group), SwitchLayers(), stop)) { Left("no switch container like the template's"); continue; }
                floors = $"floors {string.Join(' ', built.Select(v => $"{v.Floor:D2}"))}: ";
                result.Floors += built.Count;

                // One switch container per layer. Floors whose variants play the same samples alike share them (a Hollow
                // Soldier's steps on dirt and wood are the stone ones).
                List<WwiseBank.SwitchLayer> SwitchLayers() => [.. Enumerable.Range(0, built.Max(v => v.Layers.Count)).Select(l =>
                {
                    var made = new Dictionary<(string Media, WwiseBank.Tuning? Tuning, string? Fade, bool Centered), WwiseBank.Layer>();
                    var ofFloor = new Dictionary<int, WwiseBank.Layer>();
                    foreach (var (floor, layers) in built.Where(v => v.Layers.Count > l))
                    {
                        var (sounds, tuning) = layers[l];
                        var key = (string.Join(' ', sounds.Select(m => m.Id)), tuning is null ? null : tuning with { Fade = null }, tuning?.Fade?.Key, tuning?.Fade?.Centered == true);
                        if (!made.TryGetValue(key, out var layer))
                            made[key] = layer = NewLayer(LayerTag($"{tag}_on{floor}", l), sounds, tuning, 0);
                        ofFloor[floor] = layer;
                    }
                    return new WwiseBank.SwitchLayer(Unused("action", LayerTag(tag, l)), Unused("switch", LayerTag(tag, l)), FxSoundExplore.Fnv1(_floors![FloorSounds.Stone]),
                        [.. branches.Select(b => (FxSoundExplore.Fnv1(b.Name), ofFloor.GetValueOrDefault(b.Floor)))]) { StopActionId = StopAction(l) };
                })];
            }
            else
                bank.AddSound(template, eventId, [.. built[0].Layers.Select((layer, l) =>
                    NewLayer(LayerTag(tag, l), layer.Media, layer.Tuning, Unused("action", LayerTag(tag, l))) with { StopActionId = StopAction(l) })], streamed: false, stop);
            wems.AddRange(built.SelectMany(v => v.Layers).SelectMany(l => l.Media).Where(m => written.Add(m.Id)));
            result.Events.Add(eventId);
            if (stop is not null)
                result.Events.Add(stop.EventId);
            result.Ported.Add((kind, id));
            result.Reach = variants.Select(v => v.Event?.MaxDistance ?? 0).Append(result.Reach).Max();
            result.Lines.Add(string.Join('\t', result.BankName, name, $"{letter}{number:D9}", eventBank ?? "(name rule)",
                floors + string.Join(" | ", built.SelectMany(v => v.Layers).Select(b => string.Join(", ", b.Media.Select(m => $"{m.Id}:{m.Bytes.Length}")))),
                string.Join(" | ", variants.SelectMany(v => v.Layers).Select(l => string.Join(", ", l.Samples.Select(s => s.Name))))));
            if (built.Any(v => v.Layers.Any(b => b.Tuning?.Loop == true)))
                result.Looping.Add((kind, id));
        }
        if (result.Ported.Count == 0)
            return result;
        var bankBytes = bank.WriteOwnBank(result.BankId);
        if (bankBytes is null)
        {
            // The new sounds don't hang under actor-mixers that can be copied: no bank, the template's sounds stay.
            result.Reasons["bank not writable"] = result.Ported.Count;
            result.Ported.Clear();
            result.Events.Clear();
            return result;
        }
        // Not localized (SFX), so it sits in sd\ like the game's own character banks.
        result.BankFile = _ctx.ModPath("sd", result.BankName + ".bnk");
        result.BankBytes = bankBytes.Length;
        Directory.CreateDirectory(Path.GetDirectoryName(result.BankFile)!);
        File.WriteAllBytes(result.BankFile, bankBytes);
        // Loose copies of the media, as the weapon port writes them; they wait in the work folder
        // until port-weapons, which empties sd\wem, is done. A media ID another character staged holds the same
        // bytes (SoundPort.MediaName hashes the wem into the ID, and validate-mod reports any ID two banks embed with
        // different bytes), so it is written once: two characters writing one file at once would fail.
        foreach (var (id, wem) in wems)
        {
            var file = id.ToString();
            var path = Path.Combine(Staging(_ctx), file[..2], file + ".wem");
            if (_staged.TryAdd(id, 0))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, wem);
            }
            result.Media.Add(Path.Combine(file[..2], file + ".wem"));
        }
        return result;
    }

    /// <summary>Every ported enemy sound and the samples it plays, one per line (for comparing two builds).</summary>
    public const string ReportFile = "enemy-sounds.tsv";

    /// <summary>
    /// After port-weapons: lists every character bank and its events in the game's sound index (the one port-weapons
    /// wrote, else the game's own), moves the loose media into sd\wem, and adds what it wrote to the enemy port's
    /// manifest so the next build removes it.
    /// </summary>
    public string Finish(IReadOnlyList<Result> results)
    {
        var banks = results.Where(r => r.BankFile is not null).ToList();
        if (banks.Count == 0)
            return "sounds: no character has a DS3 sound bank";
        string index = "index not edited";
        var path = SoundPort.IndexPath(_ctx);
        byte[]? bytes = File.Exists(path) ? File.ReadAllBytes(path) : _er.Contains(SoundIndex.ArchivePath) ? _er.Read(SoundIndex.ArchivePath) : null;
        if (bytes is not null)
        {
            var soundIndex = SoundIndex.Read(bytes);
            int added = banks.Sum(r => soundIndex.Register(r.BankId, r.Events, sectionOf: _mainBankId));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, soundIndex.Write());
            index = $"{added} events of {banks.Count} banks listed in the game's sound index";
        }
        else
            index = "the game has no sound index to list them in";
        var moved = new List<string>();
        foreach (var rel in banks.SelectMany(r => r.Media).Distinct())
        {
            var from = Path.Combine(Staging(_ctx), rel);
            var to = _ctx.ModPath(["sd", "wem", .. rel.Split(Path.DirectorySeparatorChar)]);
            if (!File.Exists(from))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to, overwrite: true);
            moved.Add(to);
        }
        if (moved.Count > 0)
            File.AppendAllLines(_ctx.ModPath(ChrPort.ManifestFile), moved.Select(m => Path.GetRelativePath(_ctx.ModPath(), m)));
        int encrypted = _encrypted;
        try
        {
            // Every ported sound, sorted, so two builds can be compared line by line (Work\reports\enemy-sounds.tsv).
            var report = _ctx.WorkPath("reports", ReportFile);
            Directory.CreateDirectory(Path.GetDirectoryName(report)!);
            File.WriteAllLines(report, results.SelectMany(r => r.Lines).Order(StringComparer.Ordinal)
                .Prepend("bank\tDS3 sound\tplays as\tDS3 event file\tmedia (id:bytes) per layer\tDS3 samples per layer"));
        }
        catch (IOException) { }
        return $"sounds: {banks.Sum(r => r.Ported.Count)} DS3 sounds in {banks.Count} character banks ({banks.Sum(r => r.BankBytes) >> 20} MB), " +
               $"{banks.Sum(r => r.Ported.Count(s => s.Kind == ChrEffects.FloorSoundKind))} of them go by the floor as in DS3 ({banks.Sum(r => r.Floors)} variants), {index}, " +
               $"{moved.Count} loose media files" + (encrypted > 0 ? $", {encrypted} encrypted DS3 banks read" : "") +
               (results.Sum(r => r.ByPlace) is > 0 and var byPlace ? $", {byPlace} samples their bank has under another name found by their place" : "");
    }
}
