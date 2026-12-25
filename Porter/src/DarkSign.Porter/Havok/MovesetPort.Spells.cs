using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's spell casts as Elden Ring cast types of their own. A spell's Magic row names its projectiles by slot (refId1,
/// refId2, ...) and its cast animations fire those slots (TAE event 64, byte 8 = slot index): DS3's Soul Arrow fires
/// slot 0 in its fire animation, Elden Ring's Glintstone Pebble fires slot 1 in its launch and slot 0 in its fire, so a
/// DS3 spell on an Elden Ring cast fires the wrong things at the wrong time. Each DS3 kind of cast (Magic.refType) that a
/// ported spell uses gets a free Elden Ring cast type M, and TAE section a(400+M) with DS3's own animations. Which ones those
/// are, and which of them wait for the button, chain or come straight out of a roll, is <see cref="Ds3Casts"/>'s.
///
/// Elden Ring's hks plays a cast type M from section 400 + M (c0000.hks IsMagicAnimExists: env(DoesAnimExist, M + 400,
/// id); ividyon/EldenRingHKS, the decompiled script the arts port already uses), and the behaviour picks the clip by
/// the magic category (CustomManualSelectorGenerator offset type MagicCategory), so a new type needs its clips under
/// the cast selectors and its TAE, like a new weapon art (MovesetPort.Arts.cs). An ordinary cast is a launch (45000) and a fire
/// move (45010) for each hand. The script takes a cast that has 45011 and 45012 for one that can be held, and one that has 45020 for a
/// chain. DS3's versions of a cast for one kind of catalyst (a185 and a267 the chimes', a239 and a257 two pyromancy weapons') differ in sounds
/// and small motions and are not built.
/// </summary>
public static partial class MovesetPort
{
    /// <summary>The moves every Elden Ring cast has: launch and fire, right hand and left.</summary>
    private static readonly int[] PlainCast = [45000, 45010, 45100, 45110];

    /// <summary>
    /// Cast types to give DS3's casts, in order: 163-199 (sections 563-599, above every vanilla type, 162, and below
    /// the weapon arts' 600+), then the lower numbers no vanilla spell uses. Each is checked against the build's own
    /// Magic rows, TAE files and behaviour clips before use.
    /// </summary>
    private static readonly int[] SpellCastTypes =
        [.. Enumerable.Range(163, 37), 3, 18, 21, 30, 39, 43, 46, 47, 53, 61, 62, 63, 64, 65, 68, 69, 72, 73, 77, 85, 96, 97, 101, 132, 155];

    /// <summary>The TAE events DS3's casts for these spells hold (for the effect and sound ports to convert first).</summary>
    private static List<TAE.Event> SpellCastEvents(BND4 ds3Main, Func<int, TAE?> ds3Tae, IEnumerable<SpellPlan> spells)
    {
        if (ds3Tae(0) is not { } a00)
            return [];
        var taes = new List<(int, TAE?)> { (0, a00) };
        return spells.Select(s => s.CastType).Distinct()
            .SelectMany(t => Ds3Casts.Moves(t).Select(m => FindDs3(taes, ds3Main, m.Move.Ds3)))
            .Where(m => m is not null).SelectMany(m => m!.Events).ToList();
    }

    private static Action? _writeSpellBinder;

    /// <summary>Builds the cast types; returns DS3 cast type -> Elden Ring cast type for the ones that built.</summary>
    private static Dictionary<int, int> PortSpellCasts(GameArchives erArchives, ParamStore er, IReadOnlyList<SpellPlan> spells, BND4 erMain,
        BND4 ds3Main, Func<int, TAE?> ds3Tae, Ds3AnimFiles ds3Hkx, AnimPort.Ds3Skeleton ds3Skeleton, AnimPort.ErSkeleton erSkeleton,
        List<CustomManualSelectorGenerator> selectors, ref int nextInternalId, EffectEvents effectEvents, FxrPort.Result effects,
        SoundEvents soundPort, List<string> timing, Func<string?, (BND4 Bnd, Action Write, string Path)?> openBinder)
    {
        var built = new Dictionary<int, int>();
        _writeSpellBinder = null;
        if (spells.Count == 0 || ds3Tae(0) is not { } a00)
            return built;
        var ds3Taes = new List<(int Section, TAE? Tae)> { (0, a00) };
        var castSelectors = selectors.Where(s => s.m_offsetType == CustomManualSelectorGenerator.OffsetType.MagicCategory).ToList();
        var clipsBySection = castSelectors.SelectMany(s => s.m_generators.OfType<hkbClipGenerator>().Select(c => (s.m_animId, Match: AnimName().Match(c.m_animationName ?? ""))))
            .Where(t => t.Match.Success).GroupBy(t => int.Parse(t.Match.Groups[1].Value))
            .ToDictionary(g => g.Key, g => g.Select(t => t.m_animId).ToHashSet());
        var taeSections = erMain.Files.Select(f => ItemText.Leaf(f.Name)).Where(n => n.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
            .Select(n => int.TryParse(n[1..^4], out var s) ? s : -1).ToHashSet();
        var magic = er.Get("Magic")!;
        var usedTypes = magic.Rows.Select(r => ParamDefaults.Int(r, "refType")).ToHashSet();
        bool HasAll(int section) => taeSections.Contains(section) && clipsBySection.TryGetValue(section, out var ids) && PlainCast.All(ids.Contains);
        // Template sections: the cast type of Glintstone Pebble (sorceries) and Heal (incantations), as for the rows.
        int Template(int magicId) => magic[magicId] is { } r && HasAll(400 + ParamDefaults.Int(r, "refType")) ? 400 + ParamDefaults.Int(r, "refType")
            : clipsBySection.Keys.Where(k => k is >= 400 and < 600).Order().FirstOrDefault(HasAll, -1);
        var templates = new Dictionary<bool, int> { [true] = Template(4000), [false] = Template(6421) };
        if (templates.Values.Any(t => t < 0))
        {
            Console.WriteLine("spells: Elden Ring has no cast section with all four cast moves (45000/45010/45100/45110); spells play Elden Ring casts");
            return built;
        }
        var free = new Queue<int>(SpellCastTypes.Where(t => !usedTypes.Contains(t) && !taeSections.Contains(400 + t) && !clipsBySection.ContainsKey(400 + t)));

        // The Elden Ring binder that holds the template casts' animation files takes the new ones (the player's main
        // animation binder c0000_a9x is full of movesets and arts).
        var templateFile = $"a{templates[true]:D3}_{PlainCast[0]:D6}";
        var binderPath = erArchives.Entries.Select(e => e.Path).FirstOrDefault(p => p is not null && p.StartsWith("/chr/c0000_", StringComparison.OrdinalIgnoreCase)
            && p.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase) && p != AnimBinder && ErBinderHas(erArchives, p, templateFile + ".hkx"));
        // Elden Ring keeps its own cast files in c0000_a9x, which the movesets fill. The binder a file sits in is not
        // tied to its section (PlayerAnimBinders), so the casts then go into one of the player's overflow binders.
        if (openBinder(binderPath) is not { } target)
        {
            Console.WriteLine($"spells: no player animation binder has room for the casts ({templateFile} is only in {ItemText.Leaf(AnimBinder)}); spells play Elden Ring casts");
            return built;
        }
        binderPath = target.Path;
        Console.WriteLine($"spells: DS3 cast animations go into {ItemText.Leaf(binderPath)}");
        var bnd = target.Bnd;
        var skipped = new List<string>();
        int internalIdNext = nextInternalId, files = 0, clipsAdded = 0, shared = 0;
        var bySignature = new Dictionary<string, int>();
        // What a move takes from Elden Ring (event groups, the script's marks, the clip) comes from the kind of cast that is held the same way,
        // else from the plain one, else from the first that has such a move.
        TAE.ValidateEventBank = false;
        var templateTaes = new Dictionary<int, TAE>();
        TAE TemplateTae(int section) => templateTaes.TryGetValue(section, out var t) ? t : templateTaes[section] = TAE.Read(BinderLeaf(erMain, $"a{section}.tae")!.Bytes);
        bool HasMove(int section, int erId) => taeSections.Contains(section) && clipsBySection.TryGetValue(section, out var ids) && ids.Contains(erId)
            && TemplateTae(section).Animations.Any(a => a.ID == erId) && ErAnimFile(erArchives, $"a{section:D3}_{erId:D6}") is not null;
        var castSections = clipsBySection.Keys.Where(k => k is >= 400 and < 600 && taeSections.Contains(k)).Order().ToList();
        var templateOf = new Dictionary<(int Main, int? Held, int Move), int?>();
        int? TemplateOf(int main, int? held, int erId) => templateOf.TryGetValue((main, held, erId), out var s) ? s : templateOf[(main, held, erId)] =
            held is { } h && HasMove(h, erId) ? h : HasMove(main, erId) ? main : castSections.Where(k => HasMove(k, erId)).Cast<int?>().FirstOrDefault();
        // The most used DS3 cast types first, so a shortage of free types or IDs costs the fewest spells.
        var kinds = spells.GroupBy(s => s.CastType).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
        // Too few free types: a cast that differs from another only in whether it can be held plays that one.
        var alike = Ds3Casts.Alike.Where(a => kinds.Any(k => k.Key == a.Spare) && kinds.Any(k => k.Key == a.Same))
            .Take(Math.Max(0, kinds.Count - free.Count)).ToList();
        foreach (var group in kinds.Where(k => !alike.Any(a => a.Spare == k.Key)))
        {
            int ds3Type = group.Key;
            bool sorcery = group.Count(s => s.Sorcery) * 2 >= group.Count();
            int templateSection = templates[sorcery];
            var label = $"DS3 cast {ds3Type} {Ds3Casts.Name(ds3Type)} ({string.Join(", ", group.Take(3).Select(s => s.Name))}{(group.Count() > 3 ? ", ..." : "")})";
            var sources = CastSources(Ds3Casts.Moves(ds3Type), id => FindDs3(ds3Taes, ds3Main, id));
            if (sources is null)
            {
                skipped.Add($"{label}: DS3 has no animations for it");
                continue;
            }
            // A chime has casts of its own in DS3. Here it plays the common ones, with the bell of its own (WeaponSounds).
            sources = [.. sources.Select(s => (s.Move, s.Source with { Events = [.. s.Source.Events, .. soundPort.OfWeapons?.OfCast(s.Move.Ds3) ?? []] }))];
            // DS3 cast types that play the same files with the same events share one Elden Ring type (there are
            // fewer free types than DS3 has casts).
            var signature = string.Join("|", sources.Select(x => x.Move.Er + ":" + x.Source.HkxName + ":" + string.Join(",", x.Source.Events
                .Select(e => $"{e.Type}@{e.StartTime:0.###}-{e.EndTime:0.###}:{Convert.ToHexString(e.GetParameterBytes(false))}"))));
            if (bySignature.TryGetValue(signature, out var same))
            {
                built[ds3Type] = same;
                shared++;
                continue;
            }
            if (internalIdNext + sources.Count > ClipBudget.Limit)
            {
                skipped.Add($"{label}: no behaviour animation IDs left");
                continue;
            }
            if (free.Count == 0)
            {
                skipped.Add($"{label}: no free cast type left");
                continue;
            }
            if (bnd.Files.Count + sources.Count > ClipBudget.AnimFileLimit)
            {
                skipped.Add($"{label}: {ItemText.Leaf(binderPath)} is full ({bnd.Files.Count} files of {ClipBudget.AnimFileLimit})");
                continue;
            }
            int type = free.Peek(), section = 400 + type;
            var held = Ds3Casts.TemplateSection(ds3Type);
            var from = sources.ToDictionary(s => s.Move.Er, s => TemplateOf(templateSection, held, s.Move.Er));
            var used = from.Values.OfType<int>().Prepend(templateSection).Distinct().ToList();
            var templateFileOf = BinderLeaf(erMain, $"a{templateSection}.tae")!;
            var tae = TAE.Read(templateFileOf.Bytes);
            tae.ID = 2000 + section;
            // The templates' entries are changed below, so each cast reads its own.
            var own = used.ToDictionary(s => s, s => TAE.Read(BinderLeaf(erMain, $"a{s}.tae")!.Bytes));
            var templateEventsAll = used.SelectMany(s => TemplateTae(s).Animations.SelectMany(a => a.Events)).ToList();
            var erEventLengths = EventLengths(templateEventsAll);
            var templateGroups = templateEventsAll.Where(e => e.Group is not null).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
            var kept = new List<TAE.Animation>();
            var stretches = new Dictionary<int, MoveTiming.Stretch>();
            var why = new List<string>();
            var newFiles = new List<(string Name, byte[] Bytes)>();
            foreach (var (move, source) in sources)
            {
                int erId = move.Er;
                var anim = from[erId] is { } moveSection ? own[moveSection].Animations.FirstOrDefault(a => a.ID == erId) : null;
                var ds3Bytes = ds3Hkx.Read(source.HkxName) ?? (source.FileName is { } alt ? ds3Hkx.Read(alt) : null);
                var template = from[erId] is { } fileSection ? ErAnimFile(erArchives, $"a{fileSection:D3}_{erId:D6}") : null;
                if (anim is null || ds3Bytes is null || template is null)
                {
                    why.Add(anim is null || template is null ? $"no Elden Ring cast has {erId}" : $"no DS3 file {source.HkxName}");
                    continue;
                }
                var (hkx, _, erDuration) = AnimPort.ConvertTimed(ds3Bytes, ds3Skeleton, erSkeleton, template.Bytes, template.Compendium, true);
                var newName = $"a{section:D3}_{erId:D6}";
                newFiles.Add((newName + ".hkx", hkx));
                _templateReferences += TaeReferences.TakeEvents(anim, from[erId]!.Value, erMain) ? 1 : 0;
                anim.MiniHeader = new TAE.Animation.AnimMiniHeader.Standard();
                anim.AnimFileName = newName + ".hkt";
                float ds3Duration = AnimPort.Duration(ds3Bytes);
                // The template is another spell's cast, whatever its school: nothing of its glow, sounds and buffs stays.
                var events = MergeEvents(source.Events.Where(e => !Ds3Casts.IsDs3ComboMark(e)).ToList(), anim, templateGroups, erEventLengths, effectEvents, effects, soundPort,
                    ds3Duration, out var stretch, soundPort.Ground?.Falls(source.HkxName, ds3Bytes), otherMove: true, cast: true);
                foreach (var (effect, start, end) in Ds3Casts.Marks(move, source.Events, Math.Max(ds3Duration, events.Where(e => e.Type == 0).Select(e => e.EndTime).DefaultIfEmpty(0).Max())))
                    events.Add(ScriptMark(anim, templateGroups, effect, start, end));
                anim.Events = ConvertCastEvents([.. events.OrderBy(e => e.StartTime)]);
                stretches[erId] = stretch;
                timing.Add(TimingLine(section, label, erId, source, ds3Duration, erDuration, stretch));
                kept.Add(anim);
            }
            if (kept.Count < sources.Count)
            {
                skipped.Add($"{label}: {string.Join(", ", why.Distinct().Take(3))}");
                continue;
            }
            free.Dequeue();
            foreach (var (name, bytes) in newFiles)
                AddFile(bnd, name, bytes);
            files += newFiles.Count;
            tae.Animations = [.. kept.OrderBy(a => a.ID)];
            AddFile(erMain, $"a{section}.tae", tae.Write(), templateFileOf);
            // Behaviour: the template cast's clip under each cast selector (right, left, upper body), for the new section.
            var internalIds = new Dictionary<string, short>();
            foreach (var selector in castSelectors.Where(s => from.ContainsKey(s.m_animId)))
                foreach (var clip in selector.m_generators.OfType<hkbClipGenerator>().ToList())
                {
                    var m = AnimName().Match(clip.m_animationName ?? "");
                    if (!m.Success || int.Parse(m.Groups[1].Value) != from[selector.m_animId])
                        continue;
                    var name = $"a{section:D3}_{m.Groups[2].Value}";
                    if (!internalIds.TryGetValue(name, out var internalId))
                        internalIds[name] = internalId = checked((short)internalIdNext++);
                    var copy = HavokGraph.ShallowCopy(clip);
                    copy.m_animationName = name;
                    copy.m_name = clip.m_name?.Replace(clip.m_animationName!, name, StringComparison.Ordinal);
                    copy.m_animationInternalId = internalId;
                    if (stretches.TryGetValue(int.Parse(m.Groups[2].Value), out var moveStretch))
                        FitClip(copy, moveStretch);
                    selector.m_generators.Add(copy);
                    clipsAdded++;
                }
            built[ds3Type] = type;
            bySignature[signature] = type;
        }
        foreach (var (spare, sameKind) in alike)
            if (built.TryGetValue(sameKind, out var stand))
            {
                built[spare] = stand;
                shared++;
            }
        nextInternalId = internalIdNext;
        foreach (var line in skipped)
            Console.WriteLine($"spells: cast not built: {line}");
        Console.WriteLine($"spells: {built.Count} DS3 cast types built as Elden Ring cast types ({string.Join(" ", built.OrderBy(b => b.Key).Select(b => $"{b.Key}->{b.Value}"))}); " +
                          $"{shared} share another DS3 type's identical cast; {files} animation files into {ItemText.Leaf(binderPath)} (now {bnd.Files.Count} of {ClipBudget.AnimFileLimit}), {clipsAdded} behaviour clips; {free.Count} free cast types left; " +
                          $"templates a{templates[true]} (sorceries) / a{templates[false]} (incantations)");
        if (files > 0)
            _writeSpellBinder = target.Write;
        return built;
    }

    /// <summary>
    /// The DS3 animation for each move of a cast, or null when DS3 hasn't got it. A hand DS3 made no cast for plays the other
    /// hand's: the left one has no moves, or (Magic Shield with the left hand, whose a000_042316 is a leftover) none that fires anything.
    /// </summary>
    private static List<(Ds3Casts.Move Move, Ds3Move Source)>? CastSources(IReadOnlyList<(bool Left, Ds3Casts.Move Move)> moves, Func<int, Ds3Move?> find)
    {
        var hands = moves.GroupBy(m => m.Left).Select(g => g.Select(m => (m.Move, Source: find(m.Move.Ds3))).ToList()).ToList();
        bool Casts(List<(Ds3Casts.Move Move, Ds3Move? Source)> hand) =>
            hand.All(m => m.Source is not null) && hand.Any(m => m.Source!.Events.Any(e => e.Type == CastSpellEvent));
        if (hands.Count != 2 || hands.Find(Casts) is not { } whole)
            return null;
        // Both lists name the moves in the same order, so a move of one hand is the other's of the same place.
        return [.. hands.SelectMany(hand => hand.Select((m, i) => (m.Move, (Casts(hand) ? m : whole[i]).Source!)))];
    }

    /// <summary>What the player's script needs to know of the casts (<see cref="Ds3Casts.Patch"/>), added to the one the weapon arts wrote, if any.</summary>
    private static void WriteCastScript(PorterContext ctx, Dictionary<int, int> castTypes)
    {
        if (castTypes.Count == 0)
            return;
        const string without = "spells can still be held and chained, but none comes straight out of a roll and Old Moonlight fires the same when it is charged";
        try
        {
            if ((File.Exists(HksPath(ctx)) ? File.ReadAllText(HksPath(ctx)) : LoadHks(ctx)) is not { } script)
            {
                Console.WriteLine($"spells: no player script to add DS3's casts to; {without}");
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(HksPath(ctx))!);
            File.WriteAllText(HksPath(ctx), Ds3Casts.Patch(script, castTypes), new System.Text.UTF8Encoding(false));
            Console.WriteLine("spells: DS3's quick, charged and weapon casts added to c0000.hks");
        }
        catch (InvalidDataException e)
        {
            Console.WriteLine($"spells: DS3's casts not added to c0000.hks ({e.Message}); {without}");
        }
    }

    /// <summary>A mark for the player's script on a move (type 66), in the group Elden Ring files that type under.</summary>
    private static TAE.Event ScriptMark(TAE.Animation anim, Dictionary<int, TAE.EventGroup> groups, int effect, float start, float end)
    {
        const int type = 66;
        anim.EventGroups ??= [];
        var group = anim.EventGroups.FirstOrDefault(g => g.GroupType == type);
        if (group is null)
            anim.EventGroups.Add(group = groups.TryGetValue(type, out var proto) ? proto.GetClone() : new TAE.EventGroup(type));
        var bytes = new byte[SpEffectEvents[type].Length];
        BitConverter.GetBytes(effect).CopyTo(bytes, 0);
        return new TAE.Event(start, end, type, 0, bytes, false) { Group = group };
    }

    private static bool ErBinderHas(GameArchives archives, string path, string leaf)
    {
        var bnd = ErBinders.TryGetValue(path, out var b) ? b : ErBinders[path] = BND4.Read(archives.Read(path));
        return BinderLeaf(bnd, leaf) is not null;
    }

    /// <summary>DS3's cast point: the catalyst's dummy poly 180 (10180 right hand, 20180 left); Elden Ring's casts use
    /// the catalyst's 100 (10100 / 20100), which Elden Ring's staffs and seals have.</summary>
    internal static int CastDummy(int ds3Dummy) => ds3Dummy switch
    {
        10180 => 10100,
        20180 => 20100,
        _ => ds3Dummy,
    };

    private const int CastSpellEvent = 64;
    /// <summary>The Magic row's cast effects, on the catalyst or the body: which of the three (byte 8), whose dummy poly (byte 4: 0 the
    /// character's, 1 and 2 the weapon's in the left and right hand) and its number (byte 6).</summary>
    private static readonly int[] CastSfxEvents = [114, 115];

    /// <summary>The dummy poly Elden Ring's casts put the cast effect on, of its staffs and seals; DS3's catalysts have it too (its prayers use it).</summary>
    private const short CatalystSfxDummy = 181;

    /// <summary>
    /// Body dummies DS3's casts use that Elden Ring's player has elsewhere: 188, by DS3's right hand, is in front of the body; 1 is by
    /// the hand. The others (8, 11, 71, 72, 80, 85, 88, 220, 801, 802, 900 to 905...) are the same points in both games' c0000.
    /// </summary>
    private static readonly Dictionary<int, int> BodyDummies = new() { [188] = 1 };

    /// <summary>
    /// Fits DS3's cast events to Elden Ring. 64 (cast the Magic row's slot n: dummy poly s32, flag, FFFF, slot u8,
    /// enable u8, s16, 4 bytes) is laid out alike, but Elden Ring writes FF in byte 12 where DS3 writes 00 (Elden Ring
    /// keeps 00 only where bytes 10-11 are set; every vanilla event surveyed), and DS3's catalyst dummy becomes Elden
    /// Ring's. 114 / 115 (the Magic row's cast effects) are laid out alike as well: DS3 names the catalyst by dummy 10180 or 10181 of
    /// the character (20180 left), Elden Ring as dummy 181 of the weapon model.
    /// <para>Up to PR #676 a 114 took all its bytes from the Elden Ring template's first one, so a cast had the glow on the catalyst and
    /// nothing else: a heal had no circle on the ground (dummy 900, the row's second effect), Power Within no flame in the chest.</para>
    /// </summary>
    internal static List<TAE.Event> ConvertCastEvents(List<TAE.Event> events)
    {
        var result = new List<TAE.Event>();
        foreach (var e in events)
        {
            var bytes = (byte[])e.GetParameterBytes(false).Clone();
            if (e.Type == CastSpellEvent && bytes.Length >= 16)
            {
                int dummy = BitConverter.ToInt32(bytes, 0);
                BitConverter.GetBytes(BodyDummies.GetValueOrDefault(dummy, CastDummy(dummy))).CopyTo(bytes, 0);
                if (bytes[10] == 0 && bytes[11] == 0 && bytes[12] == 0)
                    bytes[12] = 0xFF;
            }
            else if (CastSfxEvents.Contains(e.Type) && bytes.Length >= 16)
            {
                int dummy = BitConverter.ToInt16(bytes, 6);
                if (dummy >= 10000)
                {
                    bytes[4] = (byte)(dummy >= 20000 ? 1 : 2);
                    BitConverter.GetBytes(CatalystSfxDummy).CopyTo(bytes, 6);
                }
            }
            else
            {
                result.Add(e);
                continue;
            }
            result.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, bytes, false) { Group = e.Group });
        }
        return result;
    }

    /// <summary>Offline checks of the cast event conversion.</summary>
    public static int SpellSelfTest()
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
        static byte[] Cast(int dummy, byte slot) => [.. BitConverter.GetBytes(dummy), 0, 0, 0xFF, 0xFF, slot, 1, 0, 0, 0, 0, 0, 0];
        var ds3 = new List<TAE.Event>
        {
            new(0.5f, 0.6f, CastSpellEvent, 0, Cast(10180, 1), false),
            new(0.5f, 0.6f, CastSpellEvent, 0, Cast(85, 0), false),
            new(0.1f, 0.4f, 114, 0, [0, 0, 0, 0, 0, 0, 0xC4, 0x27, 0, 0, 0, 0, 0, 0, 0, 0], false),
        };
        ds3.Add(new(0.1f, 0.4f, 114, 0, [0, 0, 0, 0, 0, 0, 0x84, 0x03, 2, 0, 0, 0, 0, 0, 1, 1], false));
        ds3.Add(new(0.1f, 0.4f, 115, 0, [0, 0, 0, 0, 0, 0, 0xD4, 0x4E, 1, 0, 0, 0, 0, 0, 0, 1], false));
        ds3.Add(new(0.1f, 0.4f, CastSpellEvent, 0, Cast(188, 2), false));
        var converted = ConvertCastEvents(ds3);
        var catalyst = converted[0].GetParameterBytes(false);
        Check(BitConverter.ToInt32(catalyst, 0) == 10100 && catalyst[8] == 1 && catalyst[12] == 0xFF, "catalyst cast: dummy 10180 -> 10100, slot kept, byte 12 FF");
        Check(BitConverter.ToInt32(converted[1].GetParameterBytes(false), 0) == 85 && BitConverter.ToInt32(converted[5].GetParameterBytes(false), 0) == 1,
            "body cast: DS3's point of the body, or the one beside it where Elden Ring's number is another");
        var glow = converted[2].GetParameterBytes(false);
        Check(converted[2].StartTime == 0.1f && glow[4] == 2 && BitConverter.ToInt16(glow, 6) == 181 && converted[4].GetParameterBytes(false)[4] == 1,
            "cast effect: on the catalyst of the hand DS3 names");
        Check(converted[3].GetParameterBytes(false).SequenceEqual(ds3[3].GetParameterBytes(false)), "cast effect: a heal's circle on the ground stays on the ground, with its own effect");
        // DS3 a000 40022 (Heavy Soul Arrow's launch) has no file: it imports another entry outright.
        var a00 = new TAE { Animations =
        [
            new TAE.Animation(40002, new TAE.Animation.AnimMiniHeader.Standard(), "a000_040002.hkt")
                { Events = [new(0.5f, 0.6f, CastSpellEvent, 0, Cast(10180, 0), false), new(0f, 0.1f, 0, 0, new byte[16], false)] },
            new TAE.Animation(40022, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 40002 }, "")
                { Events = [new(0f, 0.1f, 0, 0, new byte[16], false), new(0.2f, 1.2f, 114, 0, new byte[32], false)] },
            new TAE.Animation(40023, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 40023 }, "") { Events = [] },
            new TAE.Animation(40024, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 40022 }, "a000_040001.hkt")
                { Events = [new(0f, 0.1f, 16, 0, [], false), new(0f, 0.1f, 96, 0, new byte[16], false), new(0f, 0.1f, 112, 0, new byte[16], false)] },
            new TAE.Animation(40025, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 2303400 }, "a000_040001.hkt") { Events = [new(0f, 0.1f, 16, 0, [], false)] },
            new TAE.Animation(40026, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 40002 }, "a000_040001.hkt") { Events = [new(0f, 0.1f, 16, 0, [], false)] },
        ] };
        var imported = FindDs3([(0, a00)], new BND4(), 40022);
        Check(imported is { HkxName: "a000_040002.hkx", Number: 40022 } && imported.Events.Count == 2 && imported.Events.Count(e => e.Type == CastSpellEvent) == 1,
            "reference: the other entry's motion and events, and none of the leftovers beside it");
        Check(FindDs3([(0, a00)], new BND4(), 40024) is { HkxName: "a000_040002.hkx", Events.Count: 2 }, "reference: also when a file is named beside it, and through a second one");
        Check(FindDs3([(0, a00)], new BND4(), 40025) is { HkxName: "a000_040025.hkx", FileName: "a000_040001.hkx", Events.Count: 1 }, "reference to an entry nobody has: plays its own");
        Check(FindDs3([(0, a00)], new BND4(), 40026) is { HkxName: "a000_040002.hkx", FileName: "a000_040001.hkx", Events.Count: 1 }, "borrowed motion: the number's file, with the entry's own events");
        a00.Animations.Add(new TAE.Animation(0, new TAE.Animation.AnimMiniHeader.Standard(), "a000_000000.hkt") { Events = [new(0f, 0.1f, 16, 0, [], false)] });
        a00.Animations.Add(new TAE.Animation(40027, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 0 }, "a000_040002.hkt"));
        Check(FindDs3([(0, a00)], new BND4(), 40027) is { HkxName: "a000_040002.hkx", Events.Count: 2 }, "reference to the standing pose: the file named beside it says which move was meant");
        Check(FindDs3([(0, a00)], new BND4(), 40023) is null, "reference: an entry that plays itself and names no file is none");
        Check(SpellCastTypes.Distinct().Count() == SpellCastTypes.Length && SpellCastTypes.All(t => t is > 0 and < 200),
            "cast types: distinct and below the weapon arts' sections");
        Ds3Casts.Checks(Check);
        SystemRows.SelfTest(Check);
        return failures;
    }
}
