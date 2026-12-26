using System.Text;

namespace DarkSign.Porter;

/// <summary>
/// A Wwise sound bank (.bnk) edited at the level the sound port needs: sections are kept as they are, except the
/// hierarchy (HIRC) whose objects are kept as raw blobs, and the embedded media index and data (DIDX/DATA). New sounds
/// are added by cloning an existing event's chain (Event -> Play action -> Sound) with new IDs and new embedded media,
/// so they inherit the original's bus, volume and 3D settings.
/// </summary>
public sealed class WwiseBank
{
    public const byte SoundType = 2, ActionType = 3, EventType = 4;

    public sealed class HircObject(byte type, uint id, byte[] data)
    {
        public byte Type { get; } = type;
        public uint Id { get; } = id;
        /// <summary>The object's bytes after its type and size, starting with its ID.</summary>
        public byte[] Data { get; set; } = data;
    }

    private readonly List<(string Tag, byte[] Body)> _sections = [];
    private readonly List<HircObject> _objects = [];
    private readonly Dictionary<uint, byte[]> _media = [];
    private readonly List<(uint Id, int Offset, int Size)> _index = [];
    private readonly List<(uint Id, byte[] Bytes)> _added = [];
    private byte[] _data = [];
    private readonly Dictionary<uint, HircObject> _byId = [];

    public int Version { get; private set; }

    /// <summary>The bank's own ID (BKHD), the FNV-1 hash of its name: what Play actions and the game's index name.</summary>
    public uint BankId { get; private set; }

    // The objects each AddSound created, in bank order (Sound, its container, Play action, event), for WriteOwnBank.
    private readonly List<HircObject> _new = [];

    public static WwiseBank Read(byte[] bytes)
    {
        var bank = new WwiseBank();
        byte[]? didx = null, data = null;
        for (int at = 0; at + 8 <= bytes.Length;)
        {
            var tag = Encoding.ASCII.GetString(bytes, at, 4);
            int size = BitConverter.ToInt32(bytes, at + 4);
            var body = bytes[(at + 8)..(at + 8 + size)];
            at += 8 + size;
            switch (tag)
            {
                case "BKHD":
                    bank.Version = BitConverter.ToInt32(body, 0);
                    bank.BankId = body.Length >= 8 ? BitConverter.ToUInt32(body, 4) : 0;
                    break;
                case "DIDX": didx = body; break;
                case "DATA": data = body; break;
                case "HIRC":
                    int count = BitConverter.ToInt32(body, 0), p = 4;
                    for (int i = 0; i < count; i++)
                    {
                        byte type = body[p];
                        int objSize = BitConverter.ToInt32(body, p + 1);
                        var obj = new HircObject(type, BitConverter.ToUInt32(body, p + 5), body[(p + 5)..(p + 5 + objSize)]);
                        bank._objects.Add(obj);
                        bank._byId.TryAdd(obj.Id, obj);
                        p += 5 + objSize;
                    }
                    break;
            }
            bank._sections.Add((tag, body));
        }
        bank._data = data ?? [];
        if (didx is not null && data is not null)
            for (int i = 0; i + 12 <= didx.Length; i += 12)
            {
                uint id = BitConverter.ToUInt32(didx, i);
                int offset = BitConverter.ToInt32(didx, i + 4), size = BitConverter.ToInt32(didx, i + 8);
                bank._index.Add((id, offset, size));
                bank._media.TryAdd(id, data[offset..(offset + size)]);
            }
        return bank;
    }

    public IReadOnlyList<HircObject> Objects => _objects;
    public int MediaCount => _media.Count;
    /// <summary>Whether the original media index is sorted by ID.</summary>
    public bool MediaSorted => _index.Zip(_index.Skip(1)).All(p => p.First.Id < p.Second.Id);
    public (uint Id, byte[] Bytes)? FirstMedia() => _index.Count > 0 ? (_index[0].Id, _media[_index[0].Id]) : null;

    /// <summary>Embedded media by ID, or null when it isn't in this bank.</summary>
    public byte[]? Media(uint id) => _media.GetValueOrDefault(id);

    /// <summary>Every embedded media ID with its bytes.</summary>
    public IEnumerable<KeyValuePair<uint, byte[]>> AllMedia => _media;

    public bool Has(uint id) => _byId.ContainsKey(id) || _media.ContainsKey(id);

    public HircObject? Get(uint id) => _byId.GetValueOrDefault(id);

    /// <summary>The Sound an event plays: through its first Play action, directly or as the first Sound whose
    /// parent is the container the action plays.</summary>
    public (HircObject Event, HircObject Action, HircObject Sound)? Chain(uint eventId) =>
        Plays(eventId) is [var (action, sound), ..] ? (Get(eventId)!, action, sound) : null;

    /// <summary>Adds an event that plays new PCM media, cloned from a template chain. Streamed media stays out of
    /// the bank (the game reads it from /wem/NN/&lt;media ID&gt;.wem), so the bank only grows by the new objects;
    /// otherwise the media is embedded.
    /// <para>The new objects are laid out the way the community's sound tools add a sound (Yonder's "simple sound",
    /// ndahn's er_soundbank_helper, Spellforge's copy into cs_main): Event -> Play action -> a random container of
    /// its own -> the Sound, with the container hung under the template's actor-mixer (so it keeps the weapon
    /// sounds' bus, attenuation and 3D settings) and listed by it, children before parents in the hierarchy.
    /// The template's pitch and low/high-pass filters are left out: Elden Ring's swing whoosh container is tuned
    /// for its own sample (about -2,200 cents with both filters), which buried a DS3 sample under it.
    /// When the template's nodes can't be read exactly, the older layout is used (the Sound under the template's
    /// own container, played directly).</para></summary>
    public void AddSound((HircObject Event, HircObject Action, HircObject Sound) template, uint eventId, uint soundId, uint actionId,
        uint containerId, uint mediaId, byte[] wem, bool streamed, IReadOnlyList<(uint SoundId, uint MediaId, byte[] Wem)>? variants = null) =>
        AddSound(template, eventId, [new Layer(actionId, containerId, [(soundId, mediaId, wem), .. variants ?? []])], streamed);

    /// <summary>One layer of a new event: its Play action, its container, and its Sounds (the first, then its random
    /// variants). Two Sounds may name the same media ID (the same sample under two events); it is embedded once.</summary>
    public sealed record Layer(uint ActionId, uint ContainerId, IReadOnlyList<(uint SoundId, uint MediaId, byte[] Wem)> Sounds)
    {
        /// <summary>How DS3 plays the layer (level, pitch, randomisation, looping), or null to leave it as cloned.</summary>
        public Tuning? Tuning { get; init; }
        /// <summary>The ID of the layer's Stop action; used when the event gets a Stop event.</summary>
        public uint StopActionId { get; init; }
    }

    /// <summary>
    /// How a layer plays, relative to the node as it is cloned from the template (that level is the reference: 0 dB
    /// here changes nothing). VolumeDb and PitchCents are added to the node's Volume and Pitch. VolumeRandomDb (0 or
    /// below) widens the Volume's random range downwards and PitchRandomCents (0 or above) the Pitch's both ways, as
    /// Elden Ring's own ranges go (see <see cref="WwiseNode.Ranges"/>). They go on the layer's container, or on its
    /// Sounds when it has none. Loop sets the Loop property (0: until stopped) on the layer's Sounds, where Elden
    /// Ring's looping sounds have it.
    /// </summary>
    /// MaxInstances (above 0) limits how many of the layer may play at once over the whole game, as DS3's event's
    /// "max playbacks" does (<see cref="WwiseNode.WithLimit"/>), on the same node as the level.
    public sealed record Tuning(float VolumeDb = 0, float PitchCents = 0, float VolumeRandomDb = 0, float PitchRandomCents = 0, bool Loop = false, int MaxInstances = 0)
    {
        /// <summary>How the layer fades with distance, or null to fade as the template does.</summary>
        public Fade? Fade { get; init; }
    }

    /// <summary>A sound's linear volume at distances in metres, nearest first; silent past the last one.</summary>
    public sealed record Fade(IReadOnlyList<(float Meters, float Gain)> Points)
    {
        /// <summary>Heard in the middle, whatever side it is on (a DS3 event in 2D).</summary>
        public bool Centered { get; init; }

        /// <summary>Two fades with the same key are the same.</summary>
        public string Key => string.Join("_", Points.Select(p => FormattableString.Invariant($"{p.Meters:0.##}:{p.Gain:0.###}")));
    }

    /// <summary>
    /// A Stop event for a new sound, as every Play_s/Play_c event of Elden Ring has one of the same number (14,097
    /// pairs in its 602 banks; none of the effect or long move sounds looked at lacks one): one Stop action (type
    /// 0x0103: stop the target on the game object the event is posted on) per layer, aimed at what the layer's Play
    /// action plays (the same node in 13,936 of the game's pairs), fading out over FadeOutMs (the action's
    /// TransitionTime property 0x10, an i32 in ms; no property when 0). Template: a Stop action of the game's to copy
    /// the rest from (its fade curve and flags; the game's commonest tail is 04 06 00), or null for that tail.
    /// </summary>
    public sealed record StopEvent(uint EventId, int FadeOutMs, HircObject? Template);

    private const ushort StopActionType = 0x0103;
    private const byte PropDelayTime = 0x0F, PropTransitionTime = 0x10;

    /// <summary>Adds an event that does exactly what one of this bank does (the same actions), under another ID; false when
    /// there is no such event or the ID is taken.</summary>
    public bool AddAlias(uint eventId, uint of)
    {
        if (Get(of) is not { Type: EventType } ev || Has(eventId))
            return false;
        var data = (byte[])ev.Data.Clone();
        BitConverter.GetBytes(eventId).CopyTo(data, 0);
        var alias = new HircObject(EventType, eventId, data);
        _objects.Add(alias);
        _byId[eventId] = alias;
        _new.Add(alias);
        return true;
    }

    /// <summary>The first Stop action (0x0103) of an event of this bank, to clone new Stop actions from; else null.</summary>
    public HircObject? StopTemplate(uint stopEventId) =>
        Get(stopEventId) is { Type: EventType } ev
            ? EventActions(ev).Select(Get).FirstOrDefault(a => a is { Type: ActionType } && BitConverter.ToUInt16(a.Data, 4) == StopActionType)
            : null;

    /// <summary>Adds an event whose layers all start together, as the layers of a DS3 (FMOD) event do: one Play
    /// action per layer, each playing that layer's own Sound or random container, built like a single new sound
    /// (see the overload above). Elden Ring layers sounds the same way: 161 of cs_main's own events have two to four
    /// Play actions. With stop, a Stop event for the same layers is added after it.</summary>
    public void AddSound((HircObject Event, HircObject Action, HircObject Sound) template, uint eventId, IReadOnlyList<Layer> layers, bool streamed,
        StopEvent? stop = null)
    {
        if (layers.Count == 0 || layers.Count > 127 || layers.Any(l => l.Sounds.Count == 0))
            throw new ArgumentException("an event needs 1 to 127 layers with a sound each", nameof(layers));
        var actions = new List<HircObject>();
        foreach (var layer in layers)
            actions.Add(AddLayer(template, layer, streamed));
        LayersAdded += layers.Count - 1;
        AddEvents(template, eventId, actions, [.. layers.Select(l => l.StopActionId)], stop);
    }

    // The event and its Play actions, and with stop the Stop event: one Stop action per Play action, each stopping what that one plays.
    private void AddEvents((HircObject Event, HircObject Action, HircObject Sound) template, uint eventId, List<HircObject> actions, IReadOnlyList<uint> stopActionIds, StopEvent? stop)
    {
        // Event: ID and its action list, in the template's count format (u8 in newer banks, u32 before).
        bool byteCount = template.Event.Data.Length == 5 + 4 * template.Event.Data[4];
        void AddEvent(uint id, List<HircObject> itsActions)
        {
            var ev = new MemoryStream();
            ev.Write(BitConverter.GetBytes(id));
            if (byteCount) ev.WriteByte((byte)itsActions.Count);
            else ev.Write(BitConverter.GetBytes(itsActions.Count));
            foreach (var action in itsActions) ev.Write(BitConverter.GetBytes(action.Id));
            foreach (var obj in itsActions.Append(new HircObject(EventType, id, ev.ToArray())))
            {
                _objects.Add(obj);
                _byId[obj.Id] = obj;
                _new.Add(obj);
            }
        }
        AddEvent(eventId, actions);
        if (stop is null)
            return;
        AddEvent(stop.EventId, [.. stopActionIds.Zip(actions, (id, play) => StopAction(stop, id, BitConverter.ToUInt32(play.Data, 6)))]);
        StopEventsAdded++;
    }

    /// <summary>
    /// One layer of an event that goes by a switch: its Play action, its switch container, and what each value plays (null:
    /// nothing). Values with the same <see cref="Layer"/> play the same container. A value not named here plays
    /// <paramref name="Default"/>'s.
    /// </summary>
    public sealed record SwitchLayer(uint ActionId, uint SwitchId, uint Default, IReadOnlyList<(uint Value, Layer? Layer)> Branches)
    {
        /// <summary>The ID of the layer's Stop action; used when the event gets a Stop event.</summary>
        public uint StopActionId { get; init; }
    }

    /// <summary>
    /// Adds an event that plays new Sounds by a switch the game sets on the object it is posted on (<paramref name="group"/>:
    /// the switch group's hash): a Play action per layer, each playing a switch container of its own under the template's
    /// actor-mixer, with a random container per sound under it, laid out as the 501 switch containers of cs_main are (a
    /// switch, chosen when the sound starts; the same node in several branches; one node per branch, which is why several
    /// layers get a container each). False, with nothing added, when the template's nodes can't be read exactly.
    /// </summary>
    public bool AddSwitchSound((HircObject Event, HircObject Action, HircObject Sound) template, uint eventId, uint group, IReadOnlyList<SwitchLayer> layers,
        StopEvent? stop = null)
    {
        if (layers.Count is 0 or > 127 || layers.Any(l => l.Branches.All(b => b.Layer is null)))
            throw new ArgumentException("an event needs 1 to 127 layers with a sound each", nameof(layers));
        if (SwitchBase(template.Sound, out _) is null)
            return false;
        var actions = layers.Select(l =>
        {
            AddSwitch(template.Sound, l, group);
            return PlayAction(template, l.ActionId, l.SwitchId);
        }).ToList();
        AddEvents(template, eventId, actions, [.. layers.Select(l => l.StopActionId)], stop);
        SwitchSoundsAdded++;
        return true;
    }

    /// <summary>How many events that go by a switch were added.</summary>
    public int SwitchSoundsAdded { get; private set; }

    // What a switch container for sounds cloned from this one starts with (all up to what only a switch container has): its
    // random container's own node settings up to the advanced ones. What counts on top of a parent's stays on the
    // containers below it alone, or it would count twice: the properties (level, pitch), and the states and curves (how a
    // sound changes with the angle or the distance), which follow the advanced settings. Also the actor-mixer to hang it
    // under. Null when the template isn't laid out that way.
    private byte[]? SwitchBase(HircObject templateSound, out HircObject? mixer)
    {
        mixer = null;
        if (WwiseNode.Read(templateSound) is not { } sound || Get(sound.Parent(templateSound.Data)) is not { Type: RanSeqCntrType } container
            || WwiseNode.Read(container) is not { PlaylistAt: >= 0 } node || (mixer = MixerAbove(container)) is null)
            return null;
        var bare = node.WithoutProps(container.Data, [.. node.Props.Keys, .. node.Ranges.Keys]);
        // u8 state properties, u8 state groups, u16 curves: none.
        return WwiseNode.Read(new HircObject(RanSeqCntrType, container.Id, bare)) is { AdvancedAt: >= 0 } read ? [.. bare[..(read.AdvancedAt + 6)], 0, 0, 0, 0] : null;
    }

    private void AddSwitch(HircObject templateSound, SwitchLayer layer, uint group)
    {
        var start = SwitchBase(templateSound, out var mixer)!;
        BitConverter.GetBytes(layer.SwitchId).CopyTo(start, 0);
        // The group's type (0: a switch), the group, the default, not followed while it plays; no child, branch or setting yet.
        var container = new HircObject(SwitchCntrType, layer.SwitchId, [.. start, 0, .. BitConverter.GetBytes(group), .. BitConverter.GetBytes(layer.Default), 0, .. new byte[12]]);
        BitConverter.GetBytes(mixer!.Id).CopyTo(container.Data, WwiseNode.Read(container)!.ParentAt);
        AddToChildren(mixer, container.Id);
        _objects.Insert(_objects.IndexOf(mixer), container);
        _byId[container.Id] = container;
        var nodes = new Dictionary<Layer, uint>(ReferenceEqualityComparer.Instance);
        foreach (var sounds in layer.Branches.Select(b => b.Layer).OfType<Layer>())
            if (!nodes.ContainsKey(sounds))
                nodes[sounds] = AddNodes(templateSound, sounds, streamed: false, container)!.Value;
        _new.Add(container); // after what it plays
        var d = container.Data;
        using var data = new MemoryStream();
        data.Write(d, 0, BranchesOf(container)!.BranchesAt);
        data.Write(BitConverter.GetBytes(layer.Branches.Count));
        foreach (var (value, sounds) in layer.Branches)
        {
            data.Write(BitConverter.GetBytes(value));
            data.Write(BitConverter.GetBytes(sounds is null ? 0 : 1));
            if (sounds is not null)
                data.Write(BitConverter.GetBytes(nodes[sounds]));
        }
        data.Write(BitConverter.GetBytes(nodes.Count));
        foreach (uint node in nodes.Values.Order())
        {
            data.Write(BitConverter.GetBytes(node));
            data.Write(BranchSettings);
        }
        container.Data = data.ToArray();
    }

    // A node's settings in a switch container as all 1,601 in cs_main are: two flags, no fade out or in.
    private static readonly byte[] BranchSettings = [0x00, 0x01, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>How many layers beyond their event's first were added (each with a Play action of its own).</summary>
    public int LayersAdded { get; private set; }

    /// <summary>How many Stop events were added.</summary>
    public int StopEventsAdded { get; private set; }

    /// <summary>How many layers could not take their tuning or loop because their node didn't read (left as cloned).</summary>
    public int TuningsLost { get; private set; }

    // A Stop action: ID, type 0x0103, target, one byte (0: the target is not a bus), a property bundle (u8 count, IDs,
    // values) holding the fade-out when there is one, an empty ranged bundle, then the Stop action's own bytes. The
    // template gives the first byte and the tail and its other properties; its fade and delay are not kept.
    private static HircObject StopAction(StopEvent stop, uint actionId, uint target)
    {
        byte isBus = 0;
        byte[] tail = [0x04, 0x06, 0x00];
        var props = new SortedDictionary<byte, uint>();
        if (stop.Template is { Data: { Length: >= 13 } t } && BitConverter.ToUInt16(t, 4) == StopActionType)
        {
            int count = t[11], p = 12 + count;
            if (p + 4 * count < t.Length && p + 4 * count + 1 + t[p + 4 * count] * 9 <= t.Length)
            {
                isBus = t[10];
                for (int i = 0; i < count; i++)
                    props[t[12 + i]] = BitConverter.ToUInt32(t, p + 4 * i);
                tail = t[(p + 4 * count + 1 + t[p + 4 * count] * 9)..];
            }
        }
        props.Remove(PropDelayTime);
        props.Remove(PropTransitionTime);
        if (stop.FadeOutMs > 0)
            props[PropTransitionTime] = (uint)stop.FadeOutMs;
        var data = new MemoryStream();
        data.Write(BitConverter.GetBytes(actionId));
        data.Write(BitConverter.GetBytes(StopActionType));
        data.Write(BitConverter.GetBytes(target));
        data.WriteByte(isBus);
        data.WriteByte((byte)props.Count);
        foreach (var id in props.Keys) data.WriteByte(id);
        foreach (var value in props.Values) data.Write(BitConverter.GetBytes(value));
        data.WriteByte(0);
        data.Write(tail);
        return new HircObject(ActionType, actionId, data.ToArray());
    }

    // The node's data with a layer's level, pitch and their random ranges added to what the node has (Wwise's
    // limits: Volume -96..12 dB, Pitch -2400..2400 cents). null when the node doesn't read.
    private static byte[]? Tuned(byte type, byte[] data, Tuning tuning)
    {
        if (WwiseNode.Read(new HircObject(type, BitConverter.ToUInt32(data, 0), data)) is not { } node)
            return null;
        float Value(byte id) => node.Props.TryGetValue(id, out var bits) ? WwiseNode.AsFloat(bits) : 0;
        var props = new List<(byte, uint)>();
        var ranges = new List<(byte, float, float)>();
        if (tuning.VolumeDb != 0)
            props.Add((WwiseNode.PropVolume, WwiseNode.Bits(Math.Clamp(Value(WwiseNode.PropVolume) + tuning.VolumeDb, -96f, 12f))));
        if (tuning.PitchCents != 0)
            props.Add((WwiseNode.PropPitch, WwiseNode.Bits(Math.Clamp(Value(WwiseNode.PropPitch) + tuning.PitchCents, -2400f, 2400f))));
        if (tuning.VolumeRandomDb < 0)
        {
            var (min, max) = node.Ranges.GetValueOrDefault(WwiseNode.PropVolume);
            ranges.Add((WwiseNode.PropVolume, Math.Max(-96f, min + tuning.VolumeRandomDb), max));
        }
        if (tuning.PitchRandomCents > 0)
        {
            var (min, max) = node.Ranges.GetValueOrDefault(WwiseNode.PropPitch);
            ranges.Add((WwiseNode.PropPitch, Math.Max(-2400f, min - tuning.PitchRandomCents), Math.Min(2400f, max + tuning.PitchRandomCents)));
        }
        var tuned = props.Count + ranges.Count == 0 ? data : node.WithProps(data, props, ranges);
        if (tuning.MaxInstances > 0)
        {
            // The property bundle sits before the advanced settings: read the node again where its edit moved them.
            if (WwiseNode.Read(new HircObject(type, BitConverter.ToUInt32(tuned, 0), tuned)) is not { AdvancedAt: >= 0 } limited)
                return null;
            tuned = limited.WithLimit(tuned, tuning.MaxInstances);
        }
        return tuned;
    }

    // One layer's Sounds and container go into the hierarchy; returns its Play action (the caller adds it with the event).
    private HircObject AddLayer((HircObject Event, HircObject Action, HircObject Sound) template, Layer layer, bool streamed)
    {
        return PlayAction(template, layer.ActionId, AddNodes(template.Sound, layer, streamed)!.Value);
    }

    private static HircObject PlayAction((HircObject Event, HircObject Action, HircObject Sound) template, uint actionId, uint target)
    {
        var action = (byte[])template.Action.Data.Clone();
        BitConverter.GetBytes(actionId).CopyTo(action, 0);
        BitConverter.GetBytes(target).CopyTo(action, 6);
        return new HircObject(ActionType, actionId, action);
    }

    // One layer's Sounds and container, cloned from a Sound; returns the node to play. The container hangs under the
    // nearest actor-mixer above the template, or under the node given: null when that can't be done (nothing is added).
    private uint? AddNodes(HircObject templateSound, Layer layer, bool streamed, HircObject? under = null)
    {
        var (soundId, mediaId, wem) = layer.Sounds[0];
        uint containerId = layer.ContainerId;
        // DS3 sounds come in variants (c000001043, c000001043b, c...c, ...d), played at random by FMOD: they become
        // extra Sounds in the new random container (only with a container of their own; the older layout keeps one).
        var variants = layer.Sounds.Skip(1).ToList();
        // Sound: ID, then AkBankSourceData: plugin (PCM), stream type (0 in the bank, 2 streamed), media ID and size.
        // A source-plugin template (e.g. Wwise Silence, plugin type 2) carries a u32 parameter size and its parameters
        // after that; a codec Sound has neither, and leaving them in makes Wwise reject the whole bank.
        var sound = templateSound.Data;
        if ((BitConverter.ToUInt32(sound, 4) & 0xF) == 2)
            sound = [.. sound.AsSpan(0, 18), .. sound.AsSpan(22 + BitConverter.ToInt32(sound, 18))];
        else
            sound = (byte[])sound.Clone();
        BitConverter.GetBytes(soundId).CopyTo(sound, 0);
        BitConverter.GetBytes(0x00010001u).CopyTo(sound, 4);
        sound[8] = streamed ? (byte)2 : (byte)0;
        BitConverter.GetBytes(mediaId).CopyTo(sound, 9);
        BitConverter.GetBytes(wem.Length).CopyTo(sound, 13);
        sound[17] &= unchecked((byte)~0x02); // not prefetched
        if (WwiseNode.Read(new HircObject(SoundType, soundId, sound)) is { } soundNode)
            sound = soundNode.WithoutProps(sound, Retuned);

        uint target = soundId;
        HircObject? insertBefore = null, newContainer = null;
        var allIds = new[] { soundId }.Concat(variants.Select(v => v.SoundId)).ToList();
        if (ContainerFor(templateSound, sound, allIds, containerId, under) is { } own)
        {
            (newContainer, insertBefore, sound) = own;
            target = containerId;
            OwnContainerCount++;
        }
        else if (under is not null)
            return null;
        if (layer.Tuning is { } tuning)
        {
            // Level and pitch go on the layer's container, which every variant plays through; without one, on the
            // Sound. The loop goes on the Sounds (the variants below are copies of this one).
            bool lost = false;
            if (newContainer is not null)
            {
                if (Tuned(RanSeqCntrType, newContainer.Data, tuning) is { } tuned) newContainer.Data = tuned;
                else lost = true;
            }
            else if (Tuned(SoundType, sound, tuning) is { } tuned) sound = tuned;
            else lost = true;
            if (tuning.Loop)
            {
                if (WwiseNode.Read(new HircObject(SoundType, soundId, sound)) is { } node) sound = node.WithProps(sound, [(WwiseNode.PropLoop, 0u)]);
                else lost = true;
            }
            // How far it is heard, on the node the level is on. A template that plays in 2D (music) stays so.
            if (tuning.Fade is { Points.Count: > 0 } fade && AttenuationOf(templateSound) is var (fading, bits3d))
            {
                uint attenuation = FadeObject(fade, fading);
                var (type, data) = newContainer is not null ? (RanSeqCntrType, newContainer.Data) : (SoundType, sound);
                if (WwiseNode.Read(new HircObject(type, BitConverter.ToUInt32(data, 0), data))?.WithAttenuation(data, attenuation, fade.Centered ? (byte)(bits3d & ~SpatializationMode) : bits3d) is not { } faded) lost = true;
                else if (newContainer is not null) newContainer.Data = faded;
                else sound = faded;
            }
            if (lost) TuningsLost++;
        }

        var newSound = new HircObject(SoundType, soundId, sound);
        if (newContainer is not null)
        {
            // Wwise loads the hierarchy children first: Sound, then its container, then the actor-mixer listing it.
            int at = _objects.IndexOf(insertBefore!);
            _objects.Insert(at, newContainer);
            _objects.Insert(at, newSound);
            _byId[newContainer.Id] = newContainer;
            _new.Add(newSound);
            foreach (var (vId, vMedia, vWem) in variants)
            {
                var v = (byte[])sound.Clone();
                BitConverter.GetBytes(vId).CopyTo(v, 0);
                BitConverter.GetBytes(vMedia).CopyTo(v, 9);
                BitConverter.GetBytes(vWem.Length).CopyTo(v, 13);
                var vSound = new HircObject(SoundType, vId, v);
                _objects.Insert(_objects.IndexOf(newContainer), vSound);
                _byId[vId] = vSound;
                _new.Add(vSound);
                if (!streamed && _media.TryAdd(vMedia, vWem))
                    _added.Add((vMedia, vWem));
                VariantsAdded++;
            }
            _new.Add(newContainer);
        }
        else
        {
            // A Sound added to its parent's list goes right before the parent; the rest go at the end.
            var parent = AddChild(templateSound, soundId);
            if (parent is not null)
                _objects.Insert(_objects.IndexOf(parent), newSound);
            else
                _objects.Add(newSound);
            _new.Add(newSound);
        }
        _byId[soundId] = newSound;
        if (!streamed && _media.TryAdd(mediaId, wem))
            _added.Add((mediaId, wem));
        return target;
    }

    /// <summary>
    /// What a switch container chooses by (<paramref name="Group"/>, a switch group's hash) and what it plays for each value
    /// (a value's hash; no nodes: nothing). A value it doesn't list plays the default's. The offsets are those of the
    /// branches' count and of the per-node settings' count after them.
    /// </summary>
    public sealed record SwitchBranches(uint Group, uint Default, IReadOnlyList<(uint Value, IReadOnlyList<uint> Nodes)> Branches, int BranchesAt, int SettingsAt);

    /// <summary>A switch container's branches, null for another object or one that doesn't read.</summary>
    public static SwitchBranches? BranchesOf(HircObject o)
    {
        if (o.Type != SwitchCntrType || WwiseNode.Read(o) is not { ChildrenAt: >= 0 } node)
            return null;
        var d = o.Data;
        int at = node.ChildrenAt + 4 + 4 * node.Children.Count, p = at + 4;
        var branches = new List<(uint, IReadOnlyList<uint>)>();
        for (int i = 0, count = BitConverter.ToInt32(d, at); i < count; i++)
        {
            int nodes = BitConverter.ToInt32(d, p + 4);
            branches.Add((BitConverter.ToUInt32(d, p), [.. Enumerable.Range(0, nodes).Select(n => BitConverter.ToUInt32(d, p + 8 + 4 * n))]));
            p += 8 + 4 * nodes;
        }
        // Before the children: the group's type (0: a switch), the group, the default value, one flag.
        return new SwitchBranches(BitConverter.ToUInt32(d, node.ChildrenAt - 9), BitConverter.ToUInt32(d, node.ChildrenAt - 5), branches, at, p);
    }

    /// <summary>
    /// Gives a switch container a branch for a value it doesn't have: a random container of new Sounds, cloned from one it
    /// already plays, or with no layer nothing at all (25,451 of the 40,455 branches in cs_main are empty like that).
    /// False when the container has the value already or has no Sound to clone.
    /// </summary>
    public bool AddBranch(HircObject container, uint value, Layer? layer)
    {
        if (BranchesOf(container) is not { } before || before.Branches.Any(b => b.Value == value))
            return false;
        uint? node = null;
        if (layer is not null)
        {
            var template = Below(container).FirstOrDefault(o => o.Type == SoundType && WwiseNode.Read(o) is { } n && Get(n.Parent(o.Data)) is { Type: RanSeqCntrType });
            if (template is null || (node = AddNodes(template, layer, streamed: false, container)) is null)
                return false;
        }
        var d = container.Data;
        var after = BranchesOf(container)!; // the container's list of children has grown
        int settings = BitConverter.ToInt32(d, after.SettingsAt);
        using var data = new MemoryStream();
        data.Write(d, 0, after.BranchesAt);
        data.Write(BitConverter.GetBytes(after.Branches.Count + 1));
        data.Write(d, after.BranchesAt + 4, after.SettingsAt - after.BranchesAt - 4);
        data.Write(BitConverter.GetBytes(value));
        data.Write(BitConverter.GetBytes(node is null ? 0 : 1));
        if (node is { } played)
            data.Write(BitConverter.GetBytes(played));
        data.Write(BitConverter.GetBytes(settings + (node is null ? 0 : 1)));
        data.Write(d, after.SettingsAt + 4, d.Length - after.SettingsAt - 4);
        if (node is { } set)
        {
            data.Write(BitConverter.GetBytes(set));
            data.Write(BranchSettings);
        }
        container.Data = data.ToArray();
        BranchesAdded++;
        return true;
    }

    /// <summary>How many branches were added to switch containers.</summary>
    public int BranchesAdded { get; private set; }

    /// <summary>What a node plays, itself included: its children, theirs and so on, those of its default branch first.</summary>
    public IEnumerable<HircObject> Below(HircObject node)
    {
        var seen = new HashSet<uint>();
        var next = new Stack<uint>([node.Id]);
        while (next.TryPop(out uint id))
        {
            if (!seen.Add(id) || Get(id) is not { } o)
                continue;
            yield return o;
            if (WwiseNode.Read(o) is not { } read)
                continue;
            var first = BranchesOf(o) is { } b ? b.Branches.Where(x => x.Value == b.Default).SelectMany(x => x.Nodes).ToHashSet() : [];
            foreach (uint child in read.Children.OrderBy(first.Contains))
                next.Push(child);
        }
    }

    /// <summary>The nodes an event's Play actions play.</summary>
    public IEnumerable<HircObject> Targets(uint eventId) =>
        Get(eventId) is { Type: EventType } ev
            ? EventActions(ev).Select(Get).Where(a => a is { Type: ActionType } && BitConverter.ToUInt16(a.Data, 4) == 0x0403)
                .Select(a => Get(BitConverter.ToUInt32(a!.Data, 6))).OfType<HircObject>()
            : [];

    /// <summary>The Sound each of an event's Play actions plays (see <see cref="Chain"/>), one per action.</summary>
    public IReadOnlyList<(HircObject Action, HircObject Sound)> Plays(uint eventId)
    {
        var plays = new List<(HircObject, HircObject)>();
        if (Get(eventId) is not { Type: EventType } ev)
            return plays;
        foreach (var actionId in EventActions(ev))
        {
            if (Get(actionId) is not { Type: ActionType } action || BitConverter.ToUInt16(action.Data, 4) != 0x0403)
                continue;
            uint target = BitConverter.ToUInt32(action.Data, 6);
            if (Get(target) is { Type: SoundType } sound)
                plays.Add((action, sound));
            else if (_objects.FirstOrDefault(o => o.Type == SoundType && ParentIs(o, target)) is { } child)
                plays.Add((action, child));
            else if (Get(target) is { Type: SwitchCntrType } chosen && Below(chosen).FirstOrDefault(o => o.Type == SoundType) is { } one)
                plays.Add((action, one));
        }
        return plays;
    }

    private static readonly byte[] Retuned = [WwiseNode.PropPitch, WwiseNode.PropLowPass, WwiseNode.PropHighPass];

    /// <summary>How many extra DS3 variants went into the new containers.</summary>
    public int VariantsAdded { get; private set; }

    /// <summary>How many new sounds got a container of their own.</summary>
    public int OwnContainerCount { get; private set; }

    // A random container of its own for a new Sound: a copy of the template Sound's container (its volume and
    // playback settings, without pitch and filters) holding just the new Sound, under the nearest actor-mixer above
    // it, which lists it. Returns the container, the actor-mixer (the container goes right before it) and the Sound
    // data with its parent set to the container; null when the template isn't laid out that way. With under, the
    // container goes there instead of the actor-mixer.
    private (HircObject Container, HircObject Mixer, byte[] Sound)? ContainerFor(HircObject templateSound, byte[] sound, IReadOnlyList<uint> soundIds, uint containerId,
        HircObject? under = null)
    {
        uint soundId = soundIds[0];
        if (WwiseNode.Read(new HircObject(SoundType, soundId, sound)) is not { } soundNode
            || Get(soundNode.Parent(sound)) is not { Type: RanSeqCntrType } container
            || WwiseNode.Read(container) is not { PlaylistAt: >= 0 } containerNode)
            return null;
        if ((under ?? MixerAbove(container)) is not { } mixer || WwiseNode.Read(mixer) is not { ChildrenAt: >= 0 })
            return null;

        var data = containerNode.WithoutProps(container.Data, Retuned);
        if (WwiseNode.Read(new HircObject(RanSeqCntrType, containerId, data)) is not { PlaylistAt: >= 0 } copy)
            return null;
        int weight = containerNode.Playlist.Count > 0 ? containerNode.Playlist[0].Weight : 50000;
        BitConverter.GetBytes(containerId).CopyTo(data, 0);
        BitConverter.GetBytes(mixer.Id).CopyTo(data, copy.ParentAt);
        // Avoid repeating the variant just played, as the game's own random containers do (one child: nothing to avoid).
        int avoid = Math.Min(BitConverter.ToUInt16(container.Data, containerNode.AvoidRepeatAt), soundIds.Count - 1);
        BitConverter.GetBytes((ushort)Math.Max(0, avoid)).CopyTo(data, copy.AvoidRepeatAt);
        var sorted = soundIds.Order().ToList();
        var lists = new MemoryStream();
        lists.Write(BitConverter.GetBytes(sorted.Count));
        foreach (var id in sorted) lists.Write(BitConverter.GetBytes(id));
        lists.Write(BitConverter.GetBytes((ushort)soundIds.Count));
        foreach (var id in soundIds) { lists.Write(BitConverter.GetBytes(id)); lists.Write(BitConverter.GetBytes(weight)); }
        data = [.. data.AsSpan(0, copy.ChildrenAt), .. lists.ToArray()];

        AddToChildren(mixer, containerId);

        var newSound = (byte[])sound.Clone();
        BitConverter.GetBytes(containerId).CopyTo(newSound, soundNode.ParentAt);
        return (new HircObject(RanSeqCntrType, containerId, data), mixer, newSound);
    }

    // The nearest actor-mixer above a container, which can sit under a switch or layer container first.
    private HircObject? MixerAbove(HircObject container)
    {
        var obj = container;
        for (int depth = 0; depth < 8; depth++)
        {
            if (WwiseNode.Read(obj) is not { } node || Get(node.Parent(obj.Data)) is not { } up)
                return null;
            if (up.Type == ActorMixerType && WwiseNode.Read(up) is { ChildrenAt: >= 0 })
                return up;
            obj = up;
        }
        return null;
    }

    // Every container of the game's banks lists its children sorted by ID.
    private void AddToChildren(HircObject parent, uint child)
    {
        var node = WwiseNode.Read(parent)!;
        var kids = node.Children.Append(child).Distinct().Order().ToList();
        var list = new MemoryStream();
        list.Write(BitConverter.GetBytes(kids.Count));
        foreach (var k in kids) list.Write(BitConverter.GetBytes(k));
        parent.Data = [.. parent.Data.AsSpan(0, node.ChildrenAt), .. list.ToArray(), .. parent.Data.AsSpan(node.ChildrenAt + 4 + 4 * node.Children.Count)];
        ChildrenAdded++;
    }

    /// <summary>How many new Sounds were added to their parent container's child list.</summary>
    public int ChildrenAdded { get; private set; }

    // Containers list their children as a count and IDs sorted ascending; the new ID goes into the list holding the
    // sibling, in order. Returns the parent when the child was added to it.
    private HircObject? AddChild(HircObject sibling, uint child)
    {
        var parent = ParentOf(sibling);
        if (parent is null)
            return null;
        var d = parent.Data;
        for (int p = 4; p + 8 <= d.Length; p++)
        {
            int count = BitConverter.ToInt32(d, p);
            if (count < 1 || count > 4096 || p + 4 + 4 * count > d.Length)
                continue;
            var ids = Enumerable.Range(0, count).Select(i => BitConverter.ToUInt32(d, p + 4 + 4 * i)).ToList();
            if (!ids.Contains(sibling.Id) || !ids.Zip(ids.Skip(1)).All(x => x.First < x.Second) || !ids.All(_byId.ContainsKey))
                continue;
            int at = ids.Count(id => id < child);
            parent.Data = [.. d.AsSpan(0, p), .. BitConverter.GetBytes(count + 1), .. d.AsSpan(p + 4, 4 * at), .. BitConverter.GetBytes(child),
                .. d.AsSpan(p + 4 + 4 * at)];
            ChildrenAdded++;
            return parent;
        }
        return null;
    }

    public const byte RanSeqCntrType = 5, SwitchCntrType = 6, ActorMixerType = 7, LayerCntrType = 9;

    private HircObject? ParentOf(HircObject sound)
    {
        var d = sound.Data;
        for (int p = 18; p + 4 <= Math.Min(d.Length, 64); p++)
            if (Get(BitConverter.ToUInt32(d, p)) is { Type: RanSeqCntrType or SwitchCntrType or ActorMixerType or LayerCntrType } parent)
                return parent;
        return null;
    }

    public byte[] Write()
    {
        var output = new MemoryStream();
        bool wroteMedia = false;
        void Section(string tag, byte[] body)
        {
            output.Write(Encoding.ASCII.GetBytes(tag));
            output.Write(BitConverter.GetBytes(body.Length));
            output.Write(body);
        }
        void Media()
        {
            if (wroteMedia || _media.Count == 0)
                return;
            wroteMedia = true;
            // The original DATA stays byte for byte; new media is appended, each aligned to 16 bytes. The index keeps
            // the original's order, with new entries sorted in by ID when the original's is sorted.
            var data = new MemoryStream();
            data.Write(_data);
            var entries = new List<(uint Id, int Offset, int Size)>(_index);
            foreach (var (id, bytes) in _added)
            {
                while (data.Length % 16 != 0)
                    data.WriteByte(0);
                entries.Add((id, (int)data.Length, bytes.Length));
                data.Write(bytes);
            }
            if (MediaSorted)
                entries = [.. entries.OrderBy(e => e.Id)];
            var index = new MemoryStream();
            foreach (var (id, offset, size) in entries)
            {
                index.Write(BitConverter.GetBytes(id));
                index.Write(BitConverter.GetBytes(offset));
                index.Write(BitConverter.GetBytes(size));
            }
            Section("DIDX", index.ToArray());
            Section("DATA", data.ToArray());
        }
        foreach (var (tag, body) in _sections)
        {
            switch (tag)
            {
                case "DIDX":
                case "DATA":
                    Media();
                    break;
                case "HIRC":
                    Media(); // media comes before the hierarchy
                    var hirc = new MemoryStream();
                    hirc.Write(BitConverter.GetBytes(_objects.Count));
                    foreach (var obj in _objects)
                    {
                        hirc.WriteByte(obj.Type);
                        hirc.Write(BitConverter.GetBytes(obj.Data.Length));
                        hirc.Write(obj.Data);
                    }
                    Section("HIRC", hirc.ToArray());
                    break;
                default:
                    Section(tag, body);
                    break;
            }
        }
        return output.ToArray();
    }

    public const byte AttenuationType = 14;
    private const byte PropAttenuation = WwiseNode.PropAttenuation;
    // The 3D bits that say how a sound is placed between the speakers: 1 by its spot, 2 by spot and direction, 0 not at
    // all (cs_main's menu sounds, on their actor-mixer 230258876).
    private const byte SpatializationMode = 3;

    /// <summary>
    /// How a sound fades with distance: the attenuation and 3D bits of the nearest node, itself included, that has its
    /// own positioning. Null when that is 2D or has no attenuation, or the nodes don't read. The object is null when
    /// another bank holds it.
    /// </summary>
    public (HircObject? Attenuation, byte Bits3d)? AttenuationOf(HircObject sound)
    {
        var current = sound;
        for (int depth = 0; depth < 16; depth++)
        {
            if (WwiseNode.Read(current) is not { } node)
                return null;
            if (node.Positioning(current.Data) is { } bits)
                return (bits & 8) != 0 && node.Props.GetValueOrDefault(PropAttenuation) is var id and not 0
                    ? (Get(id) is { Type: AttenuationType } found ? found : null, bits) : null;
            if (Get(node.Parent(current.Data)) is not { } parent)
                return null;
            current = parent;
        }
        return null;
    }

    /// <summary>
    /// What an attenuation object (bank version 135; wwiser) holds: which of its curves drives the dry volume, the two
    /// aux sends, the low and high pass, the spread and the focus (-1: none), and the curves: a scaling byte and the
    /// points (distance, value, and how it runs on to the next: 4 is a straight line). Volumes are stored as linear
    /// volume minus 1 (scaling 2: -0.292 is -3 dB, -1 silence). Null when it doesn't read to its end.
    /// </summary>
    public static (sbyte[] Use, List<(byte Scaling, List<(float X, float Y, uint Shape)> Points)> Curves)? ReadAttenuation(byte[] data)
    {
        try
        {
            int at = 4;
            if (data[at++] != 0)
                at += 20; // the cone
            var use = new sbyte[7];
            for (int i = 0; i < use.Length; i++)
                use[i] = (sbyte)data[at++];
            var curves = new List<(byte, List<(float, float, uint)>)>();
            int count = data[at++];
            for (int c = 0; c < count; c++)
            {
                byte scaling = data[at];
                int points = BitConverter.ToUInt16(data, at + 1);
                at += 3;
                var list = new List<(float, float, uint)>();
                for (int p = 0; p < points; p++, at += 12)
                    list.Add((BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToUInt32(data, at + 8)));
                curves.Add((scaling, list));
            }
            return at + 2 == data.Length && use.All(u => u < count) ? (use, curves) : null; // no RTPCs
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { return null; }
    }

    private const uint StraightLine = 4;

    /// <summary>How many fades were written as attenuations of their own.</summary>
    public int FadesAdded { get; private set; }

    // The attenuation that fades like this, made from the one the template uses: its level right at the sound and its
    // aux sends (the reverb) stay, stretched to the new reach. Its low and high pass don't: they dull a swing 35 m away,
    // where DS3's own low pass by distance is still near its top (0.82 of its range at the far end). The ID says what is in it, so the
    // banks of two characters that both hold it hold the same object.
    private uint FadeObject(Fade fade, HircObject? template)
    {
        string name = $"darksign_fade_{template?.Id ?? 0}_{fade.Key}";
        uint id = FxSoundExplore.Fnv1(name);
        while (Get(id) is { } taken)
        {
            if (taken.Type == AttenuationType)
                return id;
            id = FxSoundExplore.Fnv1(name += "_");
        }
        var basis = template is null ? null : ReadAttenuation(template.Data);
        var near = basis is { } b && b.Use[0] >= 0 && b.Curves[b.Use[0]] is { Scaling: 2, Points: [var first, ..] } ? Math.Clamp(1 + first.Y, 0.05f, 1f) : 0.7079f;
        float reach = fade.Points[^1].Meters;
        var volume = fade.Points.Select(p => (X: p.Meters, Y: near * p.Gain - 1, Shape: StraightLine)).ToList();
        if (volume[0].X > 0)
            volume.Insert(0, (0, volume[0].Y, StraightLine));
        if (fade.Points[^1].Gain > 0)
            volume.Add((reach + Math.Max(0.5f, reach / 100), -1, StraightLine));
        var use = new sbyte[] { 0, -1, 0, -1, -1, -1, -1 };
        var curves = new List<(byte Scaling, List<(float X, float Y, uint Shape)> Points)> { (2, volume) };
        if (basis is { } old && old.Use[0] >= 0)
        {
            float stretch = old.Curves[old.Use[0]].Points is [.., var last] && last.X > 0 ? reach / last.X : 1;
            var moved = new Dictionary<sbyte, sbyte> { [old.Use[0]] = 0, [-1] = -1 };
            foreach (int i in new[] { 1, 2, 5, 6 }) // the aux sends, the spread and the focus
            {
                if (!moved.TryGetValue(old.Use[i], out var to))
                {
                    to = moved[old.Use[i]] = (sbyte)curves.Count;
                    var (scaling, points) = old.Curves[old.Use[i]];
                    curves.Add((scaling, [.. points.Select(p => (p.X * stretch, p.Y, p.Shape))]));
                }
                use[i] = to;
            }
        }
        var data = new MemoryStream();
        data.Write(BitConverter.GetBytes(id));
        data.WriteByte(0); // no cone
        foreach (var u in use) data.WriteByte((byte)u);
        data.WriteByte((byte)curves.Count);
        foreach (var (scaling, points) in curves)
        {
            data.WriteByte(scaling);
            data.Write(BitConverter.GetBytes((ushort)points.Count));
            foreach (var (x, y, shape) in points)
            {
                data.Write(BitConverter.GetBytes(x));
                data.Write(BitConverter.GetBytes(y));
                data.Write(BitConverter.GetBytes(shape));
            }
        }
        data.Write(new byte[2]); // no RTPCs
        var made = new HircObject(AttenuationType, id, data.ToArray());
        _objects.Insert(0, made); // before what names it, as in the game's banks
        _byId[id] = made;
        FadesAdded++;
        return id;
    }
    private const uint LanguageSfx = 393239870; // FNV-1 of "SFX": banks that aren't localized

    /// <summary>
    /// The sounds added so far as a bank of their own, the way the community's custom
    /// banks are made (ndahn's empty soundbank template, Yonder's "Custom Soundbanks" guide): this bank's header with
    /// a new ID, not localized; the new media; attenuations first, then the new Sounds and containers, then unchanged
    /// copies of every actor-mixer above them (Wwise keeps the first loaded copy of an ID, so these are the same
    /// objects as cs_main's), each listing only the children this bank has; then the Play actions, now naming this
    /// bank, and the events. Null when the new sounds don't hang under actor-mixers this reader can rewrite.
    /// </summary>
    public byte[]? WriteOwnBank(uint bankId)
    {
        var bkhd = _sections.FirstOrDefault(s => s.Tag == "BKHD").Body;
        if (bkhd is null || bkhd.Length < 12 || _new.Count == 0)
            return null;
        var header = (byte[])bkhd.Clone();
        BitConverter.GetBytes(bankId).CopyTo(header, 4);
        BitConverter.GetBytes(LanguageSfx).CopyTo(header, 8);

        var tree = _new.Where(o => o.Type is SoundType or RanSeqCntrType or SwitchCntrType).ToList();
        var mixers = new List<HircObject>(); // nearest first
        var childrenOf = new Dictionary<uint, SortedSet<uint>>();
        var treeIds = tree.Select(o => o.Id).ToHashSet();
        foreach (var obj in tree)
        {
            var current = obj;
            for (int depth = 0; depth < 16; depth++)
            {
                if (WwiseNode.Read(current) is not { } node)
                    return null;
                uint parent = node.Parent(current.Data);
                if (parent == 0 || treeIds.Contains(parent))
                    break; // the root, or the Sound's own new container
                if (Get(parent) is not { Type: ActorMixerType } up || WwiseNode.Read(up) is not { ChildrenAt: >= 0 })
                    return null;
                bool seen = childrenOf.ContainsKey(parent);
                if (!seen)
                    childrenOf[parent] = [];
                childrenOf[parent].Add(current.Id);
                if (seen)
                    break; // the rest of this branch is already collected
                mixers.Add(up);
                current = up;
            }
        }
        // Each copied actor-mixer lists only the children this bank has.
        var copies = new List<HircObject>();
        foreach (var mixer in mixers)
        {
            var node = WwiseNode.Read(mixer)!;
            var kids = childrenOf[mixer.Id];
            var list = new MemoryStream();
            list.Write(BitConverter.GetBytes(kids.Count));
            foreach (var k in kids) list.Write(BitConverter.GetBytes(k));
            var data = (byte[])mixer.Data.Clone();
            data = [.. data.AsSpan(0, node.ChildrenAt), .. list.ToArray(), .. data.AsSpan(node.ChildrenAt + 4 + 4 * node.Children.Count)];
            copies.Add(new HircObject(ActorMixerType, mixer.Id, data));
        }
        // Children before parents: a mixer goes after every mixer below it.
        copies = [.. copies.OrderBy(c => Depth(c.Id, copies))];
        var attenuations = tree.Concat(mixers).Select(o => WwiseNode.Read(o)?.Props.GetValueOrDefault(PropAttenuation) ?? 0)
            .Where(id => id != 0).Distinct().Select(Get).OfType<HircObject>().Where(o => o.Type == AttenuationType).ToList();
        var actions = _new.Where(o => o.Type == ActionType).Select(a =>
        {
            var d = (byte[])a.Data.Clone();
            if (d.Length >= 4 && BitConverter.ToUInt32(d, d.Length - 4) == BankId)
                BitConverter.GetBytes(bankId).CopyTo(d, d.Length - 4); // a Play action names the bank holding its target
            return new HircObject(ActionType, a.Id, d);
        }).ToList();
        var objects = attenuations.Concat(tree).Concat(copies).Concat(actions).Concat(_new.Where(o => o.Type == EventType)).ToList();

        var output = new MemoryStream();
        void Section(string tag, byte[] body)
        {
            output.Write(Encoding.ASCII.GetBytes(tag));
            output.Write(BitConverter.GetBytes(body.Length));
            output.Write(body);
        }
        Section("BKHD", header);
        if (_added.Count > 0)
        {
            var data = new MemoryStream();
            var index = new MemoryStream();
            foreach (var (id, bytes) in _added.OrderBy(m => m.Id))
            {
                while (data.Length % 16 != 0)
                    data.WriteByte(0);
                index.Write(BitConverter.GetBytes(id));
                index.Write(BitConverter.GetBytes((int)data.Length));
                index.Write(BitConverter.GetBytes(bytes.Length));
                data.Write(bytes);
            }
            Section("DIDX", index.ToArray());
            Section("DATA", data.ToArray());
        }
        var hirc = new MemoryStream();
        hirc.Write(BitConverter.GetBytes(objects.Count));
        foreach (var obj in objects)
        {
            hirc.WriteByte(obj.Type);
            hirc.Write(BitConverter.GetBytes(obj.Data.Length));
            hirc.Write(obj.Data);
        }
        Section("HIRC", hirc.ToArray());
        return output.ToArray();
    }

    // How many of the copied mixers sit below this one (0 for the nearest to the sounds).
    private int Depth(uint mixerId, List<HircObject> copies)
    {
        int depth = 0;
        foreach (var c in copies)
        {
            var obj = c;
            for (int i = 0; i < 16 && WwiseNode.Read(obj) is { } n; i++)
            {
                uint up = n.Parent(obj.Data);
                if (up == mixerId) { depth++; break; }
                if (copies.FirstOrDefault(x => x.Id == up) is not { } next) break;
                obj = next;
            }
        }
        return depth;
    }

    private static IEnumerable<uint> EventActions(HircObject ev)
    {
        var d = ev.Data;
        if (d.Length >= 5 && d.Length == 5 + 4 * d[4])
            return Enumerable.Range(0, d[4]).Select(i => BitConverter.ToUInt32(d, 5 + 4 * i));
        int count = d.Length >= 8 ? BitConverter.ToInt32(d, 4) : 0;
        return d.Length == 8 + 4 * count ? Enumerable.Range(0, count).Select(i => BitConverter.ToUInt32(d, 8 + 4 * i)) : [];
    }

    // A Sound's parent ID sits in its node parameters, a few bytes after the 18-byte source data.
    private static bool ParentIs(HircObject sound, uint parent)
    {
        var d = sound.Data;
        for (int p = 18; p + 4 <= Math.Min(d.Length, 64); p++)
            if (BitConverter.ToUInt32(d, p) == parent)
                return true;
        return false;
    }

    // Standard speaker masks: mono FC, stereo FL FR, 5.1 and 7.1 (FL FR FC LFE + back/side pairs).
    private static int SpeakerMask(int channels) => channels switch { 1 => 0x4, 2 => 0x3, 4 => 0x33, 6 => 0x3F, 8 => 0x63F, _ => 0x3 };

    /// <summary>A 16-bit PCM .wem (RIFF WAVE, WAVEFORMATEXTENSIBLE), which Wwise plays with its PCM codec.
    /// loop: the first and last frame of the part a looping Sound repeats, written as a "smpl" chunk with one loop
    /// before the data, where the wems of Elden Ring's looping sounds carry theirs (in 2,437 of its looping
    /// Play_s/Play_c events; in 445 the wem has none and repeats whole). Points outside the audio are left out.
    /// Elden Ring's wems are Vorbis: that Wwise's PCM codec honours the chunk the same way is assumed (the chunk
    /// belongs to the wem container, not to a codec) and not tested in game.</summary>
    public static byte[] PcmWem(short[] pcm, int channels, int rate, (int Start, int End)? loop = null)
    {
        var data = new byte[pcm.Length * 2];
        Buffer.BlockCopy(pcm, 0, data, 0, data.Length);
        int frames = pcm.Length / Math.Max(1, channels);
        if (loop is { } points && (points.Start < 0 || points.End <= points.Start || points.Start >= frames))
            loop = null;
        var w = new MemoryStream();
        void U16(int v) => w.Write(BitConverter.GetBytes((ushort)v));
        void U32(int v) => w.Write(BitConverter.GetBytes(v));
        w.Write("RIFF"u8);
        U32(4 + 8 + 24 + (loop is null ? 0 : 8 + 60) + 8 + data.Length);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        U32(24);
        U16(0xFFFE);
        U16(channels);
        U32(rate);
        U32(rate * channels * 2);
        U16(channels * 2);
        U16(16);
        U16(6);
        U16(16);
        // Wwise keeps an AkChannelConfig here: channel count, config type 1 (standard), speaker mask.
        U32(channels | (1 << 8) | (SpeakerMask(channels) << 12));
        if (loop is { } l)
        {
            // The RIFF sampler chunk: nine u32 (manufacturer, product, sample period in ns, MIDI unity note 60, pitch
            // fraction, SMPTE format and offset, loop count, extra data size), then per loop: cue ID, type 0 (forward),
            // first frame, last frame, fraction, play count 0 (endless).
            w.Write("smpl"u8);
            U32(60);
            U32(0); U32(0); U32(rate > 0 ? (int)(1_000_000_000L / rate) : 0); U32(60); U32(0); U32(0); U32(0); U32(1); U32(0);
            U32(0); U32(0); U32(l.Start); U32(Math.Min(l.End, frames - 1)); U32(0); U32(0);
        }
        w.Write("data"u8);
        U32(data.Length);
        w.Write(data);
        return w.ToArray();
    }
}
