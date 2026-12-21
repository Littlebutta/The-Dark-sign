using SoulsFormats;
using static DarkSign.Porter.Maps.BonfireTravel;
using static DarkSign.Porter.Maps.TalkPort;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The boss rush's way in during play (Devin, 2026-12-09: "players need to be able to access these modes outside of
/// the F1 menu ... ask the Fire Keeper, talk to Melina, or at the game start"). The game-start way is the launcher's
/// per-profile option; this adds the other two, as talk menu entries:
/// <list type="bullet">
/// <item>the Roundtable Hold's Fire Keeper (<see cref="RoundtableKeeper"/>): her menu;</item>
/// <item>every Site of Grace (Elden Ring's grace script t000001000, where Melina is spoken to): the grace menu.</item>
/// </list>
/// Each gets "Boss rush: Dark Souls III bosses", "...: Elden Ring bosses", "...: both games' bosses" and "End the boss
/// rush". A talk can't start a run, so each entry sets a saved flag (<see cref="RequestFlag"/>) and closes the menu;
/// the game DLL (TestMenu bossrush.c) sees it within half a second, turns it off and starts (or ends) the rush with a
/// fresh seed. The entries are added to the script's main menu the way the Fire Keeper's travel entries are
/// (<see cref="RoundtableKeeper.FindMenu"/>): numbers the menu doesn't use, from 61; their own text run (found again
/// by <see cref="Marker"/>, so reruns reuse it); every expression one the script already uses.
/// </summary>
public static class BossRushMenu
{
    /// <summary>
    /// The six requests: DS3, Elden Ring, both, end, next boss, trade. Saved range (0-999 of the run's block): the DLL clears
    /// them. "Next boss" is how a round ends (Devin, 2026-12-09: "a smooth way to transition between rounds ... sitting
    /// at a grace or bonfire"): after a win the DLL waits at the room until the player rests and picks it. "Trade" opens
    /// the DLL's shop (wave survival's, lent out) under the Fire Keeper's or Melina's name between bosses (Devin,
    /// 2026-12-09: "have the Fire Keeper and the Elden Ring alt act as the shopkeeper in these modes").
    /// </summary>
    public static uint RequestFlag(int choice) => RunEvents.FlagBlock + 170 + (uint)choice;
    /// <summary>
    /// "Trade" says who sells (Devin, 2026-12-09: "ds3 items/equipment are only from the Fire Keeper and vice versa"):
    /// at a Site of Grace it is Melina (Elden Ring wares, <see cref="RequestFlag"/>(5)); at a DS3 bonfire or the Fire
    /// Keeper it is the Fire Keeper (DS3 wares, this flag).
    /// </summary>
    public static uint FireKeeperTradeFlag => RequestFlag(Choices);
    /// <summary>
    /// Reserved for the DLL (TestMenu bossrush.c): ten saved flags holding the position + 1 a co-op group went on to,
    /// so one partner's "next boss" moves everyone whose game shares them (Devin, 2026-12-09: "make sure everyone is
    /// synced and able to fight together"). Nothing in the porter sets them.
    /// </summary>
    public const uint SharedPositionFlag = RunEvents.FlagBlock + 180, SharedPositionBits = 10;
    static uint FlagFor(int choice, bool fireKeeper) => choice == Choices - 1 && fireKeeper ? FireKeeperTradeFlag : RequestFlag(choice);
    public const int Choices = 6;

    public static readonly string[] Texts =
        ["Boss rush: Dark Souls III bosses", "Boss rush: Elden Ring bosses", "Boss rush: both games' bosses", "End the boss rush",
         "Boss rush: next boss", "Boss rush: trade (weapons, reforge, level up)"];
    public static string Marker => Texts[0];

    /// <summary>The grace script copy is written into the common talk binder (archive path).</summary>
    public static string GraceBinder => CommonTalk;

    /// <summary>
    /// Adds the four entries to the script's main menu: each sets its request flag and leaves the menu. Returns the
    /// entry numbers used. Throws when the script has no menu this can edit.
    /// </summary>
    public static List<int> AddTo(ESD esd, int textBase, bool fireKeeper = false)
    {
        var menu = RoundtableKeeper.FindMenu(esd) ?? throw new InvalidDataException("no menu with a Leave entry (99) and a pick on function 23");
        var free = Enumerable.Range(61, 37).Where(n => !menu.UsedEntries.Contains(n)).Take(Choices).ToList();
        if (free.Count < Choices)
            throw new InvalidDataException($"the menu has no {Choices} free entry numbers in 61-97");
        var group = esd.StateGroups[menu.Group];
        long state = group.Keys.Max() + 1;
        int at = menu.List.EntryCommands.FindIndex(c => c.CommandBank == 1 && c.CommandID == 19 && c.Arguments.Count >= 1
                                                        && Literal(c.Arguments[0]) == BackEntry);
        if (at < 0)
            at = menu.List.EntryCommands.Count;
        var entries = new List<ESD.CommandCall>();
        var branches = new List<ESD.Condition>();
        for (int i = 0; i < Choices; i++)
        {
            group[state + i] = Goto(menu.Leave, SetFlag(FlagFor(i, fireKeeper)));
            entries.Add(Add(free[i], textBase + i));
            // "function 23 == entry", calling the function itself (first, so the script's own stored pick is untouched).
            branches.Add(new ESD.Condition(state + i, End(new Op(0x95, [new Call(new Lit(23), []), new Lit(free[i])]))));
        }
        menu.List.EntryCommands.InsertRange(at, entries);
        menu.Pick.Conditions.InsertRange(0, branches);
        return free;
    }

    /// <summary>The menu text: our run's four lines (the run found by <see cref="Marker"/>, else a free one).</summary>
    public static int AddTexts(FMG eventText)
    {
        int textBase = TextBaseIn(eventText, Marker);
        eventText.Entries.RemoveAll(e => e.ID >= textBase && e.ID < textBase + 1000);
        for (int i = 0; i < Texts.Length; i++)
            eventText.Entries.Add(new FMG.Entry(textBase + i, Texts[i]));
        eventText.Entries.Sort((a, b) => a.ID.CompareTo(b.ID));
        return textBase;
    }

    /// <summary>The Roundtable Fire Keeper's script in a talk binder: ours (TalkPort range) with 999 in the middle digits.</summary>
    public static bool IsKeeperScript(int id) => IsOurs(id) && id / 1000 % 1000 == 999;

    /// <summary>Adds the entries to the grace menu and the Roundtable Fire Keeper's menu (when she was placed). Returns the report line.</summary>
    public static string Write(PorterContext ctx, GameArchives er)
    {
        // Text.
        var modMenuPath = ctx.ModPath(MapPorter.ModParts(ActionButtons.ModMenu));
        var (vanillaMenu, menuCompression) = er.ReadWithCompression(ActionButtons.ModMenu);
        var menuBnd = BND4.Read(File.Exists(modMenuPath) ? DCX.Decompress(File.ReadAllBytes(modMenuPath)) : vanillaMenu);
        var eventFile = menuBnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).StartsWith("EventTextForTalk", StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException($"{ItemText.Leaf(ActionButtons.ModMenu)} has no EventTextForTalk file");
        var eventText = FMG.Read(eventFile.Bytes);
        int textBase = AddTexts(eventText);
        eventFile.Bytes = eventText.Write();

        var notes = new List<string>();
        var writes = new List<(string Path, byte[] Bytes)>();

        // Every Site of Grace: Elden Ring's grace script in the common talk binder.
        var modGrace = ctx.ModPath(MapPorter.ModParts(CommonTalk));
        var (vanillaGrace, graceCompression) = er.ReadWithCompression(CommonTalk);
        var graceBnd = BND4.Read(File.Exists(modGrace) ? DCX.Decompress(File.ReadAllBytes(modGrace)) : vanillaGrace);
        var graceFile = graceBnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).StartsWith(GraceScript, StringComparison.OrdinalIgnoreCase));
        if (graceFile is null)
            notes.Add($"grace menu: {ItemText.Leaf(CommonTalk)} has no {GraceScript}");
        else
        {
            // From Elden Ring's own script each time (the mod copy may hold an earlier build's entries).
            var vanillaScript = BND4.Read(vanillaGrace).Files.First(f => ItemText.Leaf(f.Name).StartsWith(GraceScript, StringComparison.OrdinalIgnoreCase));
            var esd = ESD.Read(vanillaScript.Bytes);
            var used = AddTo(esd, textBase);
            graceFile.Bytes = esd.Write();
            writes.Add((modGrace, DcxPack.Compress(graceBnd.Write(), graceCompression)));
            notes.Add($"grace menu ({GraceScript}): entries {string.Join(", ", used)}");
        }

        // The Roundtable Hold's Fire Keeper, in her script copy (RoundtableKeeper wrote it this run).
        var modRoundtable = ctx.ModPath(MapPorter.ModParts(TalkPath(RoundtableKeeper.Roundtable)));
        if (!File.Exists(modRoundtable))
            notes.Add("Fire Keeper: not placed in the Roundtable Hold this build (no menu)");
        else if (PatchBinder(er, modRoundtable, TalkPath(RoundtableKeeper.Roundtable), IsKeeperScript, textBase, writes) is { } line)
            notes.Add($"Fire Keeper: {line}");
        else
            notes.Add("Fire Keeper: her script isn't in the Roundtable Hold's talk binder");

        // Every DS3 bonfire: the bonfire menu copy (BonfireTravel wrote it this run into each slot's talk binder).
        int bonfires = 0;
        var talkDir = ctx.ModPath(MapPorter.ModParts("/script/talk/x"));
        talkDir = Path.GetDirectoryName(talkDir)!;
        if (Directory.Exists(talkDir))
            foreach (var path in Directory.GetFiles(talkDir, "*.talkesdbnd.dcx").Order(StringComparer.Ordinal))
            {
                var archive = "/script/talk/" + Path.GetFileName(path);
                if (archive == CommonTalk || path == modRoundtable)
                    continue;
                if (PatchBinder(er, path, archive, id => id == TalkId, textBase, writes) is not null)
                    bonfires++;
            }
        notes.Add($"DS3 bonfires (t{TalkId}): {bonfires} talk binders");

        writes.Add((modMenuPath, DcxPack.Compress(menuBnd.Write(), menuCompression)));
        foreach (var (path, bytes) in writes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
        return $"boss rush menus: \"{Texts[0]}\" ... \"{Texts[^1]}\" (text {textBase}+, request flags {RequestFlag(0)}-{RequestFlag(Choices - 1)}); {string.Join("; ", notes)}";
    }

    /// <summary>
    /// Adds the entries to the scripts in a mod talk binder that <paramref name="pick"/> chooses (unless they hold them
    /// already) and queues the binder's write. Returns a note, or null when no script matched.
    /// </summary>
    static string? PatchBinder(GameArchives er, string modPath, string archive, Func<int, bool> pick, int textBase, List<(string Path, byte[] Bytes)> writes)
    {
        var compression = er.Contains(archive) ? er.ReadWithCompression(archive).Item2 : er.ReadWithCompression(CommonTalk).Item2;
        var bnd = BND4.Read(DCX.Decompress(File.ReadAllBytes(modPath)));
        var notes = new List<string>();
        bool changed = false;
        foreach (var file in bnd.Files.Where(f => ScriptId(f.Name) is int id && pick(id)))
        {
            var esd = ESD.Read(file.Bytes);
            if (RoundtableKeeper.FindMenu(esd) is { } m && m.List.EntryCommands.Any(c => c.CommandBank == 1 && c.CommandID == 19 && c.Arguments.Count >= 2
                    && Literal(c.Arguments[1]) is long t && t >= textBase && t < textBase + Choices))
            {
                notes.Add($"{ItemText.Leaf(file.Name)} already has the entries");
                continue;
            }
            var used = AddTo(esd, textBase, fireKeeper: true);
            file.Bytes = esd.Write();
            changed = true;
            notes.Add($"{ItemText.Leaf(file.Name)} entries {string.Join(", ", used)}");
        }
        if (notes.Count == 0)
            return null;
        if (changed)
            writes.Add((modPath, DcxPack.Compress(bnd.Write(), compression)));
        return string.Join(", ", notes);
    }
}
