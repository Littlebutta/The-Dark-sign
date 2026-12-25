using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's spell casts as Elden Ring cast types of their own. A spell's Magic row names its projectiles by slot (refId1,
/// refId2, ...) and its cast animations fire those slots (TAE event 64, byte 8 = slot index): DS3's Soul Arrow fires
/// slot 0 in its fire animation, Elden Ring's Glintstone Pebble fires slot 1 in its launch and slot 0 in its fire, so a
/// DS3 spell on an Elden Ring cast fires the wrong things at the wrong time. Each DS3 cast type T (Magic.refType) that a
/// ported spell uses gets a free Elden Ring cast type M, and TAE section a(400+M) with DS3's own animations:
///
///   Elden Ring 45000 MagicLaunchRight  &lt;- DS3 a000_0400TT     45100 MagicLaunchLeft  &lt;- DS3 a000_0420TT
///   Elden Ring 45010 MagicFireRight    &lt;- DS3 a000_0403TT     45110 MagicFireLeft    &lt;- DS3 a000_0423TT
///
/// Elden Ring's hks plays a cast type M from section 400 + M (c0000.hks IsMagicAnimExists: env(DoesAnimExist, M + 400,
/// id); ividyon/EldenRingHKS, the decompiled script the arts port already uses), and the behaviour picks the clip by
/// the magic category (CustomManualSelectorGenerator offset type MagicCategory), so a new type needs its clips under
/// the cast selectors and its TAE, like a new weapon art (MovesetPort.Arts.cs). The generic hks path (launch, then fire
/// when the launch ends) needs only these four moves; DS3's extras (Lvl2 / combo / loop casts, 401TT / 410TT, the
/// catalyst-specific sections a149 / a185 / a239 / a257 / a267) are not built yet.
/// </summary>
public static partial class MovesetPort
{
    private static readonly (int Er, int Ds3Base)[] SpellMoves = [(45000, 40000), (45010, 40300), (45100, 42000), (45110, 42300)];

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
            .SelectMany(t => SpellMoves.Select(m => FindDs3(taes, ds3Main, m.Ds3Base + t)))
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
        bool HasAll(int section) => taeSections.Contains(section) && clipsBySection.TryGetValue(section, out var ids) && SpellMoves.All(m => ids.Contains(m.Er));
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
        var templateFile = $"a{templates[true]:D3}_{SpellMoves[0].Er:D6}";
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
        // The most used DS3 cast types first, so a shortage of free types or IDs costs the fewest spells.
        foreach (var group in spells.GroupBy(s => s.CastType).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            int ds3Type = group.Key;
            bool sorcery = group.Count(s => s.Sorcery) * 2 >= group.Count();
            int templateSection = templates[sorcery];
            var label = $"DS3 cast {ds3Type} ({string.Join(", ", group.Take(3).Select(s => s.Name))}{(group.Count() > 3 ? ", ..." : "")})";
            var sources = SpellMoves.Select(m => (m.Er, Ds3Id: m.Ds3Base + ds3Type, Move: FindDs3(ds3Taes, ds3Main, m.Ds3Base + ds3Type))).ToList();
            if (sources[0].Move is null || sources[1].Move is null)
            {
                skipped.Add($"{label}: DS3 has no {ds3Type + 40000:D6}/{ds3Type + 40300:D6}");
                continue;
            }
            // A cast held in the left hand without DS3 left-hand moves plays the right-hand ones.
            for (int i = 2; i < 4; i++)
                if (sources[i].Move is null)
                    sources[i] = sources[i] with { Move = sources[i - 2].Move, Ds3Id = sources[i - 2].Ds3Id };
            // DS3 cast types that play the same files with the same events share one Elden Ring type (there are
            // fewer free types than DS3 has casts).
            var signature = string.Join("|", sources.Select(x => x.Move!.HkxName + ":" + string.Join(",", x.Move.Events
                .Select(e => $"{e.Type}@{e.StartTime:0.###}-{e.EndTime:0.###}:{Convert.ToHexString(e.GetParameterBytes(false))}"))));
            if (bySignature.TryGetValue(signature, out var same))
            {
                built[ds3Type] = same;
                shared++;
                continue;
            }
            int clipCost = castSelectors.Where(s => SpellMoves.Any(m => m.Er == s.m_animId))
                .Sum(s => s.m_generators.OfType<hkbClipGenerator>().Count(c => AnimName().Match(c.m_animationName ?? "") is { Success: true } m && int.Parse(m.Groups[1].Value) == templateSection));
            if (internalIdNext + clipCost > ClipBudget.Limit)
            {
                skipped.Add($"{label}: no behaviour animation IDs left");
                continue;
            }
            if (free.Count == 0)
            {
                skipped.Add($"{label}: no free cast type left");
                continue;
            }
            if (bnd.Files.Count + SpellMoves.Length > ClipBudget.AnimFileLimit)
            {
                skipped.Add($"{label}: {ItemText.Leaf(binderPath)} is full ({bnd.Files.Count} files of {ClipBudget.AnimFileLimit})");
                continue;
            }
            int type = free.Peek(), section = 400 + type;
            TAE.ValidateEventBank = false;
            var templateTaeFile = BinderLeaf(erMain, $"a{templateSection}.tae")!;
            var templateTae = TAE.Read(templateTaeFile.Bytes);
            var tae = TAE.Read(templateTaeFile.Bytes);
            tae.ID = 2000 + section;
            var erEventLengths = EventLengths(templateTae.Animations.SelectMany(a => a.Events));
            var templateGroups = templateTae.Animations.SelectMany(a => a.Events).Where(e => e.Group is not null)
                .GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
            var kept = new List<TAE.Animation>();
            var stretches = new Dictionary<int, MoveTiming.Stretch>();
            var why = new List<string>();
            var newFiles = new List<(string Name, byte[] Bytes)>();
            foreach (var (erId, ds3Id, move) in sources)
            {
                var anim = tae.Animations.FirstOrDefault(a => a.ID == erId);
                var source = move!;
                var ds3Bytes = ds3Hkx.Read(source.HkxName) ?? (source.FileName is { } alt ? ds3Hkx.Read(alt) : null);
                var template = ErAnimFile(erArchives, $"a{templateSection:D3}_{erId:D6}");
                if (anim is null || ds3Bytes is null || template is null)
                {
                    why.Add(anim is null ? $"a{templateSection} has no {erId}" : ds3Bytes is null ? $"no DS3 file {source.HkxName}" : $"no Elden Ring a{templateSection:D3}_{erId:D6}");
                    continue;
                }
                var templateEvents = anim.Events.ToList();
                var (hkx, _, erDuration) = AnimPort.ConvertTimed(ds3Bytes, ds3Skeleton, erSkeleton, template.Bytes, template.Compendium, true);
                var newName = $"a{section:D3}_{erId:D6}";
                newFiles.Add((newName + ".hkx", hkx));
                anim.MiniHeader = new TAE.Animation.AnimMiniHeader.Standard();
                anim.AnimFileName = newName + ".hkt";
                float ds3Duration = AnimPort.Duration(ds3Bytes);
                anim.Events = ConvertCastEvents(MergeEvents(source.Events, anim, templateGroups, erEventLengths, effectEvents, effects, soundPort, ds3Duration, out var stretch,
                    soundPort.Ground?.Falls(source.HkxName, ds3Bytes)),
                    templateEvents);
                stretches[erId] = stretch;
                timing.Add(TimingLine(section, label, erId, source, ds3Duration, erDuration, stretch));
                kept.Add(anim);
            }
            if (kept.Count < SpellMoves.Length)
            {
                skipped.Add($"{label}: {string.Join(", ", why.Distinct().Take(3))}");
                continue;
            }
            free.Dequeue();
            foreach (var (name, bytes) in newFiles)
                AddFile(bnd, name, bytes);
            files += newFiles.Count;
            tae.Animations = kept;
            AddFile(erMain, $"a{section}.tae", tae.Write(), templateTaeFile);
            // Behaviour: the template cast's clip under each cast selector (right, left, upper body), for the new section.
            var internalIds = new Dictionary<string, short>();
            foreach (var selector in castSelectors.Where(s => kept.Any(a => a.ID == s.m_animId)))
                foreach (var clip in selector.m_generators.OfType<hkbClipGenerator>().ToList())
                {
                    var m = AnimName().Match(clip.m_animationName ?? "");
                    if (!m.Success || int.Parse(m.Groups[1].Value) != templateSection)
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
        nextInternalId = internalIdNext;
        foreach (var line in skipped)
            Console.WriteLine($"spells: cast not built: {line}");
        Console.WriteLine($"spells: {built.Count} DS3 cast types built as Elden Ring cast types ({string.Join(" ", built.OrderBy(b => b.Key).Select(b => $"{b.Key}->{b.Value}"))}); " +
                          $"{shared} share another DS3 type's identical cast; {files} animation files into {ItemText.Leaf(binderPath)} (now {bnd.Files.Count} of {ClipBudget.AnimFileLimit}), {clipsAdded} behaviour clips; " +
                          $"templates a{templates[true]} (sorceries) / a{templates[false]} (incantations)");
        if (files > 0)
            _writeSpellBinder = target.Write;
        return built;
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
    private static readonly int[] CastSfxEvents = [114, 115];

    /// <summary>
    /// Fits DS3's cast events to Elden Ring. 64 (cast the Magic row's slot n: dummy poly s32, flag, FFFF, slot u8,
    /// enable u8, s16, 4 bytes) is laid out alike, but Elden Ring writes FF in byte 12 where DS3 writes 00 (Elden Ring
    /// keeps 00 only where bytes 10-11 are set; every vanilla event surveyed), and DS3's catalyst dummy becomes Elden
    /// Ring's; a body dummy (DS3 and Elden Ring number the body's differently) becomes the one Elden Ring's own cast of
    /// that move uses. 114 / 115 (the Magic row's cast effects on the catalyst) keep DS3's timing with Elden Ring's
    /// own bytes: DS3 names dummy 10180 of the character, Elden Ring dummy 181 of the weapon model (source 2).
    /// </summary>
    internal static List<TAE.Event> ConvertCastEvents(List<TAE.Event> events, IReadOnlyList<TAE.Event> templateEvents)
    {
        int? templateBodyDummy = templateEvents.Where(e => e.Type == CastSpellEvent).Select(e => e.GetParameterBytes(false))
            .Where(b => b.Length >= 4).Select(b => BitConverter.ToInt32(b, 0)).Where(d => d is > 0 and < 10000).Cast<int?>().FirstOrDefault();
        var result = new List<TAE.Event>();
        foreach (var e in events)
        {
            if (e.Type == CastSpellEvent && e.GetParameterBytes(false) is { Length: >= 16 } b)
            {
                var bytes = (byte[])b.Clone();
                int dummy = BitConverter.ToInt32(bytes, 0);
                int mapped = dummy >= 10000 ? CastDummy(dummy) : templateBodyDummy ?? dummy;
                BitConverter.GetBytes(mapped).CopyTo(bytes, 0);
                if (bytes[10] == 0 && bytes[11] == 0 && bytes[12] == 0)
                    bytes[12] = 0xFF;
                result.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, bytes, false) { Group = e.Group });
                continue;
            }
            if (CastSfxEvents.Contains(e.Type) && templateEvents.FirstOrDefault(t => t.Type == e.Type) is { } proto
                && proto.GetParameterBytes(false).Length == e.GetParameterBytes(false).Length)
            {
                result.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, (byte[])proto.GetParameterBytes(false).Clone(), false) { Group = e.Group });
                continue;
            }
            result.Add(e);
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
        var er = new List<TAE.Event>
        {
            new(0.3f, 0.4f, CastSpellEvent, 0, Cast(3, 0), false),
            new(0.0f, 0.2f, 114, 0, [0, 0, 0, 0, 2, 0, 0xB5, 0, 0, 0, 0, 0, 0, 0, 0, 0], false),
        };
        var converted = ConvertCastEvents(ds3, er);
        var catalyst = converted[0].GetParameterBytes(false);
        Check(BitConverter.ToInt32(catalyst, 0) == 10100 && catalyst[8] == 1 && catalyst[12] == 0xFF, "catalyst cast: dummy 10180 -> 10100, slot kept, byte 12 FF");
        Check(BitConverter.ToInt32(converted[1].GetParameterBytes(false), 0) == 3, "body cast: takes Elden Ring's body dummy");
        Check(converted[2].StartTime == 0.1f && converted[2].GetParameterBytes(false)[6] == 0xB5, "cast effect: DS3 timing, Elden Ring bytes");
        // DS3 a000 40022 (Heavy Soul Arrow's launch) has no file: it imports another entry outright.
        var a00 = new TAE { Animations =
        [
            new TAE.Animation(40002, new TAE.Animation.AnimMiniHeader.Standard(), "a000_040002.hkt")
                { Events = [new(0.5f, 0.6f, CastSpellEvent, 0, Cast(10180, 0), false), new(0f, 0.1f, 0, 0, new byte[16], false)] },
            new TAE.Animation(40022, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 40002 }, "")
                { Events = [new(0f, 0.1f, 0, 0, new byte[16], false), new(0.2f, 1.2f, 114, 0, new byte[32], false)] },
            new TAE.Animation(40023, new TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID = 40023 }, "") { Events = [] },
        ] };
        var imported = FindDs3([(0, a00)], new BND4(), 40022);
        Check(imported is { HkxName: "a000_040002.hkx" } && imported.Events.Count(e => e.Type == CastSpellEvent) == 1
              && imported.Events.Count(e => e.Type == 0) == 1 && imported.Events.Any(e => e.Type == 114),
            "cast import: an entry with no file plays the entry it imports, with its bullet and its own extra events");
        Check(FindDs3([(0, a00)], new BND4(), 40023) is null, "cast import: an entry importing itself is not found");
        Check(SpellCastTypes.Distinct().Count() == SpellCastTypes.Length && SpellCastTypes.All(t => t is > 0 and < 200),
            "cast types: distinct and below the weapon arts' sections");
        return failures;
    }
}
