using System.Numerics;
using SoulsFormats;
using static DarkSign.Porter.Maps.BonfireTravel;
using static DarkSign.Porter.Maps.TalkPort;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The way into Dark Souls III from Elden Ring's world (project goal 1): DS3's Fire Keeper stands in the Roundtable
/// Hold, and her menu has two more entries:
/// <list type="bullet">
/// <item>"Travel to Lothric": sets the run start request (<see cref="RunEvents.StartDs3Request"/>), the same request as
/// the F1 menu's "Start DS3 run", so common.emevd's start event warps to the Cemetery of Ash.</item>
/// <item>"Travel to a bonfire" (once any DS3 bonfire is lit): the bonfire menu's Travel lists (areas, then the area's
/// lit bonfires, then "Travel here"), the same lists and request flags as <see cref="BonfireTravel"/>, whose warp events
/// are already in common.emevd.</item>
/// </list>
/// The way back is the bonfire menu's "Return to the Lands Between", which warps to the Roundtable Hold (where she
/// stands) and moves the respawn point there (<see cref="RunEvents"/>).
/// <para>
/// <b>Her script.</b> She is the Fire Keeper the people port placed at Firelink Shrine: the same body, NpcParam,
/// NpcThinkParam and CharaInitParam rows, and a copy of her converted DS3 talk script (<see cref="TalkPort"/>), so she
/// talks, levels the player up and speaks with her own voice bank as she does at Firelink. The copy is t(her prefix)
/// 999(last three digits), so it keeps her script's first three digits (Elden Ring picks the voice bank from them) and
/// can't be another DS3 script's number (DS3's are 400000-799999 in the last six). It goes into the Roundtable Hold's
/// own talk binder: Elden Ring reads a person's talk script from the binder of the map they stand in.
/// </para>
/// <para>
/// <b>The menu edit.</b> DS3's talk scripts build their menus with the same commands as Elden Ring's (read off both
/// games' binders for <see cref="BonfireTravel"/> and <see cref="TalkPort"/>, 2026-11-19): 1:19 adds an entry (number,
/// text, -1), 5:19 the same under a condition, function 23 is the entry picked, "Leave" is entry 99. The edit finds the
/// state that adds entry 99, puts the two entries before it, and adds branches on function 23 to the state that reads
/// the pick (first, each calling function 23 itself, so they don't rely on the register the script's own first
/// branch stores). Picking "Travel to Lothric" goes where the script's own Leave goes (out of the menu) after setting
/// the request. The bonfire lists are new state groups built from Elden Ring's grace script's sub-menu pieces, exactly
/// as the bonfire menu's are.
/// </para>
/// <para>
/// <b>Where she stands.</b> At the point the return warp lands on (the first Roundtable Hold Warp Player target in
/// Elden Ring's scripts, <see cref="RunEvents.FindReturnPoint"/>), <see cref="Distance"/> metres ahead of its facing,
/// turned to face it: the player arrives looking at her. The part is a copy of the Roundtable Hold's nearest talking
/// person (template part: its display and draw groups, light settings, collision), with her body and rows put in, the
/// way the map port makes every new part from a template (after Smithbox's approach, CREDITS.md). No appearance
/// condition, patrol route or entity group is copied. Unproven in game (2026-11-30): that the spot ahead of the
/// landing point is open floor.
/// </para>
/// </summary>
public static class RoundtableKeeper
{
    public static readonly MapId Roundtable = MapId.Parse("m11_10_00_00");
    public static readonly MapId Firelink = MapId.Parse("m40_00_00_00");
    public const string Ds3KeeperModel = "c1400";
    public const float Distance = 2.5f;
    public const string LothricText = "Travel to Lothric", BonfiresText = "Travel to a bonfire", WavesText = "Wave survival";
    /// <summary>The entity IDs tried for her part in the Roundtable Hold, in order.</summary>
    public static IEnumerable<uint> EntityCandidates => Enumerable.Range(0, 100).Select(i => 11100990u - (uint)i);
    public const string PartName = "_9990";

    /// <summary>Her Roundtable script's number: her converted script's first three digits, 999, her last three.</summary>
    public static int TalkIdFor(int keeperTalk) => keeperTalk / 1_000_000 * 1_000_000 + 999_000 + keeperTalk % 1000;

    /// <summary>
    /// The menu entries' numbers and texts. Waves (0 = none): "Wave survival", which sets
    /// <see cref="BossArenas.WaveModeRequest"/>; the test menu (waves.c) sees it and begins a run, so the mode is reached
    /// from the game itself, no F1 menu or launcher option needed.
    /// </summary>
    public sealed record Entries(int Lothric, int Bonfires, int LothricText, int BonfiresText, int Waves = 0, int WavesText = 0);

    // ---- The menu ----

    /// <summary>A 1:19 / 5:19 "add entry" command's entry number, or null.</summary>
    private static long? EntryOf(ESD.CommandCall c) =>
        IsCommand(c, 1, 19) && c.Arguments.Count >= 1 ? Literal(c.Arguments[0])
        : IsCommand(c, 5, 19) && c.Arguments.Count >= 2 ? Literal(c.Arguments[1]) : null;

    /// <summary>Whether an expression compares something with <paramref name="value"/> (== written as 0x95).</summary>
    private static bool ComparesWith(byte[] expression, long value)
    {
        try { return Parse(expression).SelectMany(Flatten).Any(n => n is Op { Code: 0x95, Kids: [_, Lit l] } && l.Value == value); }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException) { return false; }
    }
    private static IEnumerable<Node> Flatten(Node n) =>
        (n switch { Call c => c.Args.Prepend(c.Func), Op p => p.Kids, _ => Enumerable.Empty<Node>() }).SelectMany(Flatten).Prepend(n);

    private static long? Target(ESD.Condition c) => c.TargetState ?? c.Subconditions.Select(Target).FirstOrDefault(t => t is not null);

    /// <summary>The menu's pieces: its group, the state adding Leave (99), the state reading the pick, and where Leave goes.</summary>
    public sealed record Menu(long Group, ESD.State List, ESD.State Pick, long Leave, HashSet<long> UsedEntries);

    /// <summary>
    /// Finds the script's main menu: a state adding entry 99 and, in the same group, the state with the most branches
    /// reading the picked entry (function 23). Leave's target is the branch comparing with 99, else the last branch when
    /// it always passes. Null when the script has no such menu.
    /// </summary>
    public static Menu? FindMenu(ESD esd)
    {
        Menu? best = null;
        foreach (var (id, group) in esd.StateGroups)
        {
            var list = group.Values.FirstOrDefault(s => s.EntryCommands.Any(c => EntryOf(c) == BackEntry));
            if (list is null)
                continue;
            var pick = group.Values.Where(s => s.Conditions.Any(c => Reads(c.Evaluator, 23)))
                .OrderByDescending(s => s.Conditions.Count).FirstOrDefault();
            if (pick is null)
                continue;
            long? leave = pick.Conditions.Where(c => ComparesWith(c.Evaluator, BackEntry)).Select(Target).FirstOrDefault(t => t is not null)
                          ?? (Literal(pick.Conditions[^1].Evaluator) == 1 ? Target(pick.Conditions[^1]) : null);
            if (leave is null)
                continue;
            var used = group.Values.SelectMany(s => s.EntryCommands).Select(EntryOf).OfType<long>().ToHashSet();
            var menu = new Menu(id, list, pick, leave.Value, used);
            if (best is null || list.EntryCommands.Count(c => EntryOf(c) is not null) > best.List.EntryCommands.Count(c => EntryOf(c) is not null))
                best = menu;
        }
        return best;
    }

    /// <summary>A third free entry number after the two of <see cref="FreeEntries"/> (wave survival's), or 0 when none is left.</summary>
    public static int ThirdFreeEntry(IReadOnlySet<long> used) => Enumerable.Range(61, 37).Where(n => !used.Contains(n)).Skip(2).FirstOrDefault();

    /// <summary>Two entry numbers the menu doesn't use, from 61 up.</summary>
    public static (int, int) FreeEntries(IReadOnlySet<long> used)
    {
        var free = Enumerable.Range(61, 37).Where(n => !used.Contains(n)).Take(2).ToArray();
        if (free.Length < 2)
            throw new InvalidDataException("the Fire Keeper's menu has no two free entry numbers in 61-97");
        return (free[0], free[1]);
    }

    /// <summary>
    /// Adds "Travel to Lothric" and (with destinations) "Travel to a bonfire" to the script's main menu. Returns the
    /// state groups added. Throws when the script has no menu this can edit.
    /// </summary>
    public static int AddTo(ESD esd, SubMenu like, Entries entries, IReadOnlyList<Destination> sorted, BonfireTravel.Texts? travelTexts)
    {
        var menu = FindMenu(esd) ?? throw new InvalidDataException("no menu with a Leave entry (99) and a pick on function 23 in her script");
        var group = esd.StateGroups[menu.Group];
        int added = 0;
        long lothricState = group.Keys.Max() + 1;
        group[lothricState] = Goto(menu.Leave, SetFlag(RunEvents.StartDs3Request));
        int at = menu.List.EntryCommands.FindIndex(c => EntryOf(c) == BackEntry);
        var newEntries = new List<ESD.CommandCall> { Add(entries.Lothric, entries.LothricText) };
        var branches = new List<ESD.Condition> { new(lothricState, FreshPick(entries.Lothric)) };
        long nextState = lothricState + 2;
        if (entries.Waves > 0)
        {
            long wavesState = nextState++;
            group[wavesState] = Goto(menu.Leave, SetFlag(BossArenas.WaveModeRequest));
            newEntries.Add(Add(entries.Waves, entries.WavesText));
            branches.Add(new ESD.Condition(wavesState, FreshPick(entries.Waves)));
        }
        if (sorted.Count > 0 && travelTexts is not null)
        {
            var (travelGroup, n) = AddTravelLists(esd, like, sorted, travelTexts);
            added += n;
            long travelState = lothricState + 1;
            var travel = new ESD.State();
            travel.EntryCommands.Add(Call(travelGroup));
            travel.Conditions.Add(After(Returned(1), menu.Leave));
            travel.Conditions.Add(After(Returned(0), menu.Leave));
            group[travelState] = travel;
            newEntries.Add(AddIf(AnyOn(sorted.Select(d => d.LitFlag).Distinct()), entries.Bonfires, entries.BonfiresText));
            branches.Add(new ESD.Condition(travelState, FreshPick(entries.Bonfires)));
        }
        menu.List.EntryCommands.InsertRange(at, newEntries);
        menu.Pick.Conditions.InsertRange(0, branches);
        return added;
    }

    /// <summary>"function 23 == entry", calling the function itself.</summary>
    private static byte[] FreshPick(int entry) => End(new Op(0x95, [new Call(new Lit(23), []), new Lit(entry)]));

    // ---- Placement ----

    /// <summary>Where she stands and faces: <see cref="Distance"/> ahead of the landing point, turned back to it.</summary>
    public static (Vector3 Position, Vector3 Rotation) Spot(Vector3 landing, Vector3 landingRotation)
    {
        float yaw = landingRotation.Y * MathF.PI / 180f;
        var ahead = landing + new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)) * Distance;
        float back = landingRotation.Y + 180f;
        if (back > 180f)
            back -= 360f;
        return (ahead, new Vector3(0, back, 0));
    }

    /// <summary>
    /// Adds her part to the Roundtable Hold's layout: a copy of <paramref name="template"/> (a Roundtable person) with
    /// her body and rows from <paramref name="keeper"/> (her Firelink part). Returns the part.
    /// </summary>
    public static MSBE.Part.Enemy Place(MSBE roundtable, MSBE.Part.Enemy template, MSBE.Part.Enemy keeper, MSBE.Model.Enemy? keeperModel,
        int talkId, Vector3 position, Vector3 rotation)
    {
        var name = keeper.ModelName + PartName;
        roundtable.Parts.Enemies.RemoveAll(e => e.Name == name);
        var used = roundtable.Parts.GetEntries().Select(p => p.EntityID).Concat(roundtable.Regions.GetEntries().Select(r => r.EntityID))
            .Concat(roundtable.Events.GetEntries().Select(e => e.EntityID)).ToHashSet();
        var entity = EntityCandidates.FirstOrDefault(c => !used.Contains(c));
        if (entity == 0)
            throw new InvalidDataException("no free entity ID for her in the Roundtable Hold");
        var part = (MSBE.Part.Enemy)template.DeepCopy();
        part.Name = name;
        part.ModelName = keeper.ModelName;
        part.EntityID = entity;
        part.EntityGroupIDs = new uint[part.EntityGroupIDs.Length];
        part.NPCParamID = keeper.NPCParamID;
        part.ThinkParamID = keeper.ThinkParamID;
        part.CharaInitID = keeper.CharaInitID;
        part.TalkID = talkId;
        part.BackupEventAnimID = keeper.BackupEventAnimID;
        part.SpEffectSetParamID = (int[])keeper.SpEffectSetParamID.Clone();
        part.ChrActivateCondParamID = 0;
        part.WalkRouteName = null;
        part.PlatoonID = -1;
        part.Position = position;
        part.Rotation = rotation;
        part.Scale = keeper.Scale;
        roundtable.Parts.Enemies.Add(part);
        if (!roundtable.Models.Enemies.Any(m => m.Name.Equals(keeper.ModelName, StringComparison.OrdinalIgnoreCase)))
            roundtable.Models.Enemies.Add(keeperModel is not null ? (MSBE.Model.Enemy)keeperModel.DeepCopy() : new MSBE.Model.Enemy { Name = keeper.ModelName });
        return part;
    }

    /// <summary>The Roundtable person nearest the spot that talks and stands on a collision: her template part.</summary>
    public static MSBE.Part.Enemy? Template(MSBE roundtable, Vector3 near) =>
        roundtable.Parts.Enemies.Where(e => e.TalkID > 0 && !string.IsNullOrEmpty(e.CollisionPartName))
            .OrderBy(e => Vector3.DistanceSquared(e.Position, near)).FirstOrDefault()
        ?? roundtable.Parts.Enemies.Where(e => !string.IsNullOrEmpty(e.CollisionPartName))
            .OrderBy(e => Vector3.DistanceSquared(e.Position, near)).FirstOrDefault();

    /// <summary>A region's or part's spot and facing in a layout, by entity ID.</summary>
    public static (Vector3 Position, Vector3 Rotation)? Find(MSBE msb, uint entity)
    {
        if (msb.Regions.GetEntries().FirstOrDefault(r => r.EntityID == entity) is { } region)
            return (region.Position, region.Rotation);
        if (msb.Parts.GetEntries().FirstOrDefault(p => p.EntityID == entity) is { } part)
            return (part.Position, part.Rotation);
        return null;
    }

    // ---- The step ----

    /// <summary>
    /// Places her in the Roundtable Hold with her menu. Runs after the people talk (her converted script) and the
    /// bonfires (the travel lists). Returns the report line.
    /// </summary>
    public static string Write(PorterContext ctx, GameArchives ds3, GameArchives er, TalkPort talk, MapSlots.Slot firelink)
    {
        // Her DS3 talk script: the first version the people port keeps (lowest TalkID on her body).
        var ds3Msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(Firelink)));
        var ds3Keeper = ds3Msb.Parts.Enemies.Where(e => e.ModelName.Equals(Ds3KeeperModel, StringComparison.OrdinalIgnoreCase) && e.TalkID > 0)
            .OrderBy(e => e.TalkID).FirstOrDefault() ?? throw new InvalidDataException($"DS3's {Firelink} has no {Ds3KeeperModel} with a talk script");
        int keeperTalk = talk.IdFor(ds3Keeper.TalkID);

        // Her ported part and script in the Firelink slot.
        var slotMsbPath = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(firelink.Er)));
        if (!File.Exists(slotMsbPath))
            throw new FileNotFoundException($"the {firelink.Er} layout wasn't written");
        var slotMsb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(slotMsbPath)));
        var keeper = slotMsb.Parts.Enemies.FirstOrDefault(e => e.TalkID == keeperTalk)
                     ?? throw new InvalidDataException($"no part in {firelink.Er} names her script t{keeperTalk} (DS3 t{ds3Keeper.TalkID}); she wasn't placed or her script didn't convert");
        var keeperModel = slotMsb.Models.Enemies.FirstOrDefault(m => m.Name.Equals(keeper.ModelName, StringComparison.OrdinalIgnoreCase));
        var slotTalkPath = ctx.ModPath(MapPorter.ModParts(TalkPath(firelink.Er)));
        var script = BND4.Read(DCX.Decompress(File.ReadAllBytes(slotTalkPath))).Files.FirstOrDefault(f => ScriptId(f.Name) == keeperTalk)
                     ?? throw new InvalidDataException($"{firelink.Er}'s talk binder has no t{keeperTalk}");
        var esd = ESD.Read(script.Bytes);

        // Text.
        var modMenuPath = ctx.ModPath(MapPorter.ModParts(ActionButtons.ModMenu));
        var (vanillaMenu, menuCompression) = er.ReadWithCompression(ActionButtons.ModMenu);
        var menuBnd = BND4.Read(File.Exists(modMenuPath) ? DCX.Decompress(File.ReadAllBytes(modMenuPath)) : vanillaMenu);
        var eventFile = menuBnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).StartsWith("EventTextForTalk", StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException($"{ItemText.Leaf(ActionButtons.ModMenu)} has no EventTextForTalk file");
        var eventText = FMG.Read(eventFile.Bytes);
        int textBase = TextBaseIn(eventText, LothricText);
        eventText.Entries.RemoveAll(e => e.ID >= textBase && e.ID < textBase + 1000);
        eventText.Entries.Add(new FMG.Entry(textBase, LothricText));
        eventText.Entries.Add(new FMG.Entry(textBase + 1, BonfiresText));
        eventText.Entries.Add(new FMG.Entry(textBase + 2, WavesText));
        eventText.Entries.Sort((a, b) => a.ID.CompareTo(b.ID));
        eventFile.Bytes = eventText.Write();

        // The menu.
        var menu = FindMenu(esd) ?? throw new InvalidDataException($"t{keeperTalk} has no menu with a Leave entry (99) and a pick on function 23");
        var (lothric, bonfires) = FreeEntries(menu.UsedEntries);
        var last = BonfireTravel.Last;
        var sorted = last?.Sorted ?? [];
        int waves = ThirdFreeEntry(menu.UsedEntries);
        int groups = AddTo(esd, GraceMenu(er), new Entries(lothric, bonfires, textBase, textBase + 1, waves, textBase + 2), sorted, last?.Texts);
        int roundtableTalk = TalkIdFor(keeperTalk);
        esd.Name = $"t{roundtableTalk}";
        var written = esd.Write();
        ESD.Read(written);

        // The Roundtable Hold's talk binder.
        var talkPath = TalkPath(Roundtable);
        var modTalk = ctx.ModPath(MapPorter.ModParts(talkPath));
        var (vanillaTalk, talkCompression) = er.ReadWithCompression(talkPath);
        var bnd = BND4.Read(File.Exists(modTalk) ? DCX.Decompress(File.ReadAllBytes(modTalk)) : vanillaTalk);
        var fileFlags = bnd.Files.FirstOrDefault()?.Flags ?? Binder.FileFlags.Flag1;
        bnd.Files.RemoveAll(f => ScriptId(f.Name) is int id && IsOurs(id));
        bnd.Files.Add(new BinderFile(fileFlags, 0, $@"N:\GR\data\INTERROOT_win64\script\talk\{Roundtable}\t{roundtableTalk}.esd", written));
        bnd.Files = bnd.Files.OrderBy(f => ScriptId(f.Name) ?? int.MaxValue).ToList();
        for (int i = 0; i < bnd.Files.Count; i++)
            bnd.Files[i].ID = i;

        // The Roundtable Hold's layout.
        var scripts = new[] { MapEvents.ScriptPath(Roundtable), "/event/common.emevd.dcx" }.Where(er.Contains).Select(p => EMEVD.Read(er.Read(p)));
        var back = RunEvents.FindReturnPoint(scripts) ?? throw new InvalidDataException("no Roundtable Hold warp target in Elden Ring's scripts");
        if (back.Map != Roundtable)
            throw new InvalidDataException($"the return point is in {back.Map}, not the Roundtable Hold");
        var msbPath = MapPorter.MsbPath(Roundtable);
        var modMsb = ctx.ModPath(MapPorter.ModParts(msbPath));
        var (vanillaMsb, msbCompression) = er.ReadWithCompression(msbPath);
        var roundtable = MSBE.Read(File.Exists(modMsb) ? DCX.Decompress(File.ReadAllBytes(modMsb)) : vanillaMsb);
        var landing = Find(roundtable, back.EntityId) ?? throw new InvalidDataException($"the Roundtable Hold has no entity {back.EntityId} (the return point)");
        var (position, rotation) = Spot(landing.Position, landing.Rotation);
        var template = Template(roundtable, position) ?? throw new InvalidDataException("the Roundtable Hold has no person standing on a collision to copy");
        var part = Place(roundtable, template, keeper, keeperModel, roundtableTalk, position, rotation);

        // Write all four once everything worked.
        Directory.CreateDirectory(Path.GetDirectoryName(modTalk)!);
        File.WriteAllBytes(modTalk, DcxPack.Compress(bnd.Write(), talkCompression));
        Directory.CreateDirectory(Path.GetDirectoryName(modMsb)!);
        File.WriteAllBytes(modMsb, DcxPack.Compress(roundtable.Write(), msbCompression));
        Directory.CreateDirectory(Path.GetDirectoryName(modMenuPath)!);
        File.WriteAllBytes(modMenuPath, DcxPack.Compress(menuBnd.Write(), menuCompression));

        return $"roundtable fire keeper: {part.Name} (entity {part.EntityID}, {keeper.ModelName}, NpcParam {keeper.NPCParamID}) in {Roundtable} at "
               + $"({position.X:0.00}, {position.Y:0.00}, {position.Z:0.00}) facing {rotation.Y:0}, {Distance} m ahead of the return point {back.EntityId} "
               + $"({landing.Position.X:0.00}, {landing.Position.Y:0.00}, {landing.Position.Z:0.00}) facing {landing.Rotation.Y:0}; template part {template.Name} "
               + $"(collision {template.CollisionPartName}); script t{roundtableTalk} (copy of t{keeperTalk}, DS3 t{ds3Keeper.TalkID}) with entry {lothric} "
               + $"\"{LothricText}\" (start request {RunEvents.StartDs3Request})"
               + (sorted.Count > 0 ? $" and entry {bonfires} \"{BonfiresText}\" ({sorted.Count} bonfires, {groups} lists)" : "; no bonfire list (the bonfires step didn't write one)")
               + (waves > 0 ? $"; entry {waves} \"{WavesText}\" (request {BossArenas.WaveModeRequest})" : "; no free entry for \"Wave survival\"")
               + $"; text {textBase}+";
    }
}
