using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The player's animation files over more than one binder. Elden Ring caps each binder at
/// <see cref="ClipBudget.AnimFileLimit"/> files (the file list of one binder is built in a growing array that fails past
/// 5,395 entries, eldenring.exe+0x229890), and up to 1.0.75x every ported animation went into c0000_a9x: 20 of DS3's
/// 111 movesets were left out for want of room (build of 2026-11-29: "the player's animation binder has no room").
/// <para>
/// The cap is per binder, and the game loads fifteen of them for the player, whatever sections they hold: a table of
/// fifteen names at eldenring.exe+0x3B1CE80 (c0000_a00_lo, _a00_md, _a00_hi, _a0x ... _a9x, _dlc01, _dlc02; the two
/// DLC names only with the DLC installed, +0x3E6B30) that the character loader walks index 0-14 (loops at +0x490283 and
/// +0x4CB930), and the vector at +0x229890 is local to one binder. Ported sections 256-399 and arts 6xx already play
/// from c0000_a9x although Elden Ring's own a9x holds sections 90-99 and its arts elsewhere, so the binder an animation
/// sits in is not tied to its section. So the files that don't fit in c0000_a9x go into the base game's other player
/// binders (a8x down to a0x): each is written to the mod as Elden Ring's own copy plus the added files, every one of
/// Elden Ring's files kept, under the same ID rule (1e9 + section * 1e6 + animation) the game finds them by.
/// </para>
/// </summary>
internal sealed class PlayerAnimBinders
{
    public const string Main = "/chr/c0000_a9x.anibnd.dcx";

    /// <summary>Base game player binders that take what c0000_a9x has no room for, in the order they are used. The
    /// a00_lo/md/hi binders and the DLC ones are left alone (the DLC ones only load with the DLC).</summary>
    public static readonly string[] Overflow = Enumerable.Range(0, 9).Reverse().Select(i => $"/chr/c0000_a{i}x.anibnd.dcx").ToArray();

    /// <summary>Files left free in c0000_a9x for the scripted DS3 player animations port-maps adds later (PlayerEventAnims).</summary>
    public const int EventReserve = 150;

    /// <summary>Files kept back in the overflow binders for the spell casts, which pick their own binder and are built last.</summary>
    public const int SpellReserve = 400;

    private sealed record Opened(string Path, BND4 Bnd, DCX.CompressionInfo Compression, int Vanilla);

    private readonly GameArchives _er;
    private readonly Opened _main;
    private readonly HashSet<int> _mainVanillaIds;
    private readonly List<Opened> _overflow = [];
    private readonly Dictionary<string, Opened> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private int _nextCandidate;

    public PlayerAnimBinders(GameArchives er, BND4 main, DCX.CompressionInfo compression)
    {
        _er = er;
        _main = new Opened(Main, main, compression, main.Files.Count);
        _mainVanillaIds = main.Files.Select(f => f.ID).ToHashSet();
        _byPath[Main] = _main;
    }

    public BND4 MainBinder => _main.Bnd;

    /// <summary>Files added so far (all held in c0000_a9x until <see cref="Distribute"/>).</summary>
    public int Added => _main.Bnd.Files.Count - _main.Vanilla;

    /// <summary>How many added files the opened binders take.</summary>
    public int Capacity => ClipBudget.AnimFileLimit - EventReserve - _main.Vanilla
                           + _overflow.Sum(o => ClipBudget.AnimFileLimit - o.Vanilla) - (_overflow.Count > 0 ? SpellReserve : 0);

    public string OverflowNames => _overflow.Count == 0 ? "none" : string.Join(", ", _overflow.Select(o => ItemText.Leaf(o.Path)));

    /// <summary>True when <paramref name="files"/> more files fit beside <paramref name="keepBack"/>, opening another
    /// base game binder when the opened ones are full.</summary>
    public bool Room(int files, int keepBack = 0)
    {
        while (Added + files + keepBack > Capacity && OpenNext())
        {
        }
        return Added + files + keepBack <= Capacity;
    }

    private bool OpenNext()
    {
        while (_nextCandidate < Overflow.Length)
        {
            var path = Overflow[_nextCandidate++];
            if (_byPath.ContainsKey(path) || !_er.Contains(path))
                continue;
            var opened = Open(path);
            _overflow.Add(opened);
            Console.WriteLine($"moveset: {ItemText.Leaf(path)} ({opened.Vanilla} Elden Ring files) takes animation files c0000_a9x has no room for");
            return true;
        }
        return false;
    }

    private Opened Open(string path)
    {
        if (_byPath.TryGetValue(path, out var known))
            return known;
        var (bytes, compression) = _er.ReadWithCompression(path);
        var bnd = BND4.Read(bytes);
        return _byPath[path] = new Opened(path, bnd, compression, bnd.Files.Count);
    }

    /// <summary>The overflow binder the spell casts go into when no binder besides c0000_a9x holds Elden Ring's own
    /// casts: the first opened one with <see cref="SpellReserve"/> files free, opening the next base game binder if
    /// none has. Null when every binder is full.</summary>
    public string? SpellBinder()
    {
        while (true)
        {
            var roomy = _overflow.FirstOrDefault(o => ClipBudget.AnimFileLimit - o.Bnd.Files.Count >= SpellReserve);
            if (roomy is not null)
                return roomy.Path;
            if (!OpenNext())
                return null;
        }
    }

    /// <summary>Another player binder (the spell casts' one), shared with the overflow so each is written once.</summary>
    public BND4 OpenOther(string path) => Open(path).Bnd;

    /// <summary>
    /// Moves the added files c0000_a9x has no room for into the overflow binders (the highest IDs move), each binder
    /// filled to the limit. Returns one line per binder for the log.
    /// </summary>
    public List<string> Distribute()
    {
        var lines = new List<string>();
        int keep = ClipBudget.AnimFileLimit - EventReserve;
        var added = _main.Bnd.Files.Where(f => !_mainVanillaIds.Contains(f.ID)).OrderBy(f => f.ID).ToList();
        int excess = _main.Bnd.Files.Count - keep;
        var moving = excess > 0 ? new Queue<BinderFile>(added.Skip(Math.Max(0, added.Count - excess))) : new Queue<BinderFile>();
        foreach (var f in moving)
            _main.Bnd.Files.Remove(f);
        int index = 0;
        while (moving.Count > 0)
        {
            if (index >= _overflow.Count && !OpenNext())
                throw new InvalidOperationException($"{moving.Count} animation files fit in no player binder (c0000_a9x and {OverflowNames} are full)");
            var target = _overflow[index++].Bnd;
            var like = target.Files.LastOrDefault(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)) ?? target.Files.Last();
            var folder = like.Name[..^ItemText.Leaf(like.Name).Length];
            int moved = 0;
            while (moving.Count > 0 && target.Files.Count < ClipBudget.AnimFileLimit)
            {
                var file = moving.Dequeue();
                var copy = new BinderFile(like.Flags, file.ID, folder + ItemText.Leaf(file.Name), file.Bytes);
                int at = target.Files.FindIndex(f => f.ID > file.ID);
                target.Files.Insert(at < 0 ? target.Files.Count : at, copy);
                moved++;
            }
            if (moved > 0)
                lines.Add($"{ItemText.Leaf(_overflow[index - 1].Path)}: {moved} animation files added ({target.Files.Count} of {ClipBudget.AnimFileLimit})");
        }
        lines.Insert(0, $"c0000_a9x.anibnd.dcx: {_main.Bnd.Files.Count} of {ClipBudget.AnimFileLimit} files ({Added} added, {EventReserve} kept free for scripted animations)");
        return lines;
    }

    /// <summary>Writes every binder that changed and removes an overflow binder an earlier build wrote and this one didn't.</summary>
    public void Write(PorterContext ctx, Action<Action> run)
    {
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in _byPath.Values.Where(o => o == _main || o.Bnd.Files.Count != o.Vanilla))
        {
            written.Add(ItemText.Leaf(o.Path));
            run(() => File.WriteAllBytes(ctx.ModPath("chr", ItemText.Leaf(o.Path)), DcxPack.Compress(o.Bnd.Write(), o.Compression)));
        }
        foreach (var leaf in Overflow.Select(ItemText.Leaf).Where(l => !written.Contains(l)))
            if (File.Exists(ctx.ModPath("chr", leaf)))
                File.Delete(ctx.ModPath("chr", leaf));
    }

    public static int SelfTest()
    {
        // Distribution only (no archives): a9x with 5,000 Elden Ring files and 1,000 added keeps 245 and moves 755.
        int failures = 0;
        void Check(string name, bool ok)
        {
            Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {name}");
            if (!ok)
                failures++;
        }
        var main = new BND4();
        for (int i = 0; i < 5000; i++)
            main.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 1_090_000_000 + i, $@"N:\a9x\a090_{i:D6}.hkx", []));
        var pool = new PlayerAnimBinders(null!, main, default!);
        var other = new BND4();
        for (int i = 0; i < 3000; i++)
            other.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 1_080_000_000 + i, $@"N:\a8x\a080_{i:D6}.hkx", []));
        var opened = new Opened(Overflow[0], other, default!, other.Files.Count);
        pool._overflow.Add(opened);
        pool._byPath[opened.Path] = opened;
        pool._nextCandidate = Overflow.Length;
        for (int i = 0; i < 1000; i++)
            main.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 1_300_000_000 + i, $@"N:\a9x\a300_{i:D6}.hkx", []));
        Check("capacity counts a9x and the overflow binder", pool.Capacity == 5395 - 150 - 5000 + 5395 - 3000 - SpellReserve);
        Check("room for 1,000 added", pool.Room(0));
        var lines = pool.Distribute();
        Check("a9x keeps its limit less the reserve", main.Files.Count == 5395 - 150);
        Check("the rest moved to a8x", other.Files.Count == 3000 + 1000 - (5395 - 150 - 5000));
        Check("Elden Ring's own files all stay in a9x", main.Files.Count(f => f.ID < 1_100_000_000) == 5000);
        Check("moved files keep their IDs and land under a8x's folder", other.Files.Where(f => f.ID >= 1_300_000_000).All(f => f.Name.StartsWith(@"N:\a8x\")));
        Check("both binders stay in ID order", new[] { main, other }.All(b => b.Files.Zip(b.Files.Skip(1)).All(p => p.First.ID < p.Second.ID)));
        Check("no room past every binder", !pool.Room(10_000));
        Check("spell casts take the overflow binder while it has their reserve free", pool.SpellBinder() == (ClipBudget.AnimFileLimit - other.Files.Count >= SpellReserve ? Overflow[0] : null));
        foreach (var l in lines)
            Console.WriteLine("    " + l);
        Console.WriteLine(failures == 0 ? "player animation binders self-test passed" : $"player animation binders self-test: {failures} FAILED");
        return failures == 0 ? 0 : 1;
    }
}
