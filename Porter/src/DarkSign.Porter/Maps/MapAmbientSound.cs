using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's ambient map sounds: the wind on the High Wall, the water under Irithyll, the creaking of the Cathedral, the
/// crows and fire crackle that DS3 places as Sound regions of type 0 (MSB3 "points" of type Sound, SoundType
/// Environment: a sound ID, a spot and a shape, plus child Sound regions with ID 0 that widen the shape). Up to this
/// port they were left out with the other emitters (<see cref="RegionPort"/>: "sound emitters stay out"), so the
/// ported maps were silent between fights; music (type 6, <see cref="MapMusic"/>) and the reverb of each place
/// (<see cref="MapReverb"/>) were ported, the ambience was not.
/// <para>What each game has (ambient-sound-survey; see <see cref="AmbientSoundSurvey"/>):</para>
/// <list type="bullet">
/// <item>DS3 plays a type 0 region's sound as the FMOD event a&lt;ID, nine digits&gt; from the map's event file
/// (fdp_m30.fev for the High Wall), samples in the map's banks (fdp_m30.fsb / fdp_sm30.fsb). The event carries its
/// level, loop mode and the distance it is heard to (<see cref="Fev"/>).</item>
/// <item>Elden Ring places its own ambience the same way: MSBE Sound regions (<see cref="ErSoundType"/>), whose
/// sound the game posts as the Wwise event Play_a&lt;ID&gt;, from the map's bank cs_mAA[_BBB] that the game's sound
/// index lists.</item>
/// </list>
/// So each ported slot gets:
/// <list type="number">
/// <item>a bank of its own (<see cref="BankName"/>), built like the object, enemy and cutscene banks: a copy of an
/// Elden Ring map bank's ambient sound chain (bus, attenuation, 3D settings) with DS3's samples decoded into it,
/// each DS3 sound once, looping where DS3's event loops; listed in the game's sound index beside the template bank
/// with its loop flags;</item>
/// <item>an Elden Ring Sound region for each DS3 type 0 region whose sound made it into the bank (and for each of
/// its child regions), with DS3's spot, shape and entity ID moved to the slot, and the new sound ID
/// (<see cref="SoundId"/>). A region of another state of the map (off DS3's layer bit 0, <see cref="MapSfx"/>'s rule)
/// is left out, as are regions whose sound DS3 has no event or sample for (counted in the report).</item>
/// <item>the bank's number in the map's MapDefaultInfoParam row (<see cref="NameBanks"/>): Elden Ring loads a
/// block's bank only when that row names it.</item>
/// <item>the sounds DS3's scripts play from the map's files (<see cref="ScriptSounds"/>), numbered after the regions'.</item>
/// </list>
/// Unproven in game as of 2026-12-24: that DS3's scripts never need to switch these regions (DS3's 2010[03]
/// lines on type 0 regions are not converted; the regions play from the start).
/// </summary>
public static class MapAmbientSound
{
    /// <summary>Name prefix of the regions this step adds, so a rerun finds and replaces them.</summary>
    public const string NamePrefix = "DS3 ambient ";
    public const string ManifestFile = "darksign_ambient_sounds.txt";
    public const string ReportFile = "ambient-sounds.tsv";

    /// <summary>The MSBE Sound region type of an environment sound (the paramdefs' SOUND_TYPE 0 = a).</summary>
    public const int ErSoundType = 0;
    public const char Letter = 'a';

    /// <summary>New ambient sound IDs: IdBase + the slot's number * MaxPerSlot + the sound's number. Elden Ring's own a
    /// sounds are numbered by map (a1000xxxxx-style IDs stay under 900,000,000); none is this high.</summary>
    public const int IdBase = 980_000_000;
    public const int MaxPerSlot = 10_000;

    public static int SoundId(int slotIndex, int n) => IdBase + slotIndex * MaxPerSlot + n;
    public static string Ds3Name(int ds3Id) => $"{Letter}{ds3Id:D9}";
    public static string ErName(int id) => $"{Letter}{id:D9}";

    /// <summary>The bank Elden Ring loads with a map: cs_mAA_BBB (Elden Ring's per-block map banks are named so:
    /// cs_m11_010 for m11_10, cs_m12_003 for m12_03, cs_m34_011 for m34_11), next to the area's cs_mAA.</summary>
    public static string BankName(MapId er) => $"cs_m{er.Area:D2}_{er.Block:D3}";

    /// <summary>A DS3 Sound region this step ports: an environment sound (type 0).</summary>
    public static bool IsAmbient(MSB3.Region.Sound r) => r.SoundType == MSB3.Region.Sound.SndType.Environment;

    /// <summary>
    /// The DS3 environment sounds of a map that the port places (base state only when DS3's layer bit 0 means it),
    /// by sound ID in first-use order, with their regions; children are the regions the parents name.
    /// </summary>
    public sealed record Plan(List<int> Sounds, List<MSB3.Region.Sound> Regions, int OtherState, int Children);

    public static Plan PlanOf(MSB3 ds3)
    {
        bool layerOk = MsbPort.BaseLayerMeans(ds3);
        var sounds = new List<int>();
        var regions = new List<MSB3.Region.Sound>();
        int otherState = 0;
        var byName = ds3.Regions.Sounds.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
        var children = new HashSet<string>();
        foreach (var r in ds3.Regions.Sounds.Where(IsAmbient))
        {
            if (r.SoundID <= 0)
                continue; // a child: placed with its parent
            if (layerOk && (r.MapStudioLayer & 1) == 0)
            {
                otherState++;
                continue;
            }
            regions.Add(r);
            if (!sounds.Contains(r.SoundID))
                sounds.Add(r.SoundID);
            foreach (var c in r.ChildRegionNames.Where(c => !string.IsNullOrEmpty(c) && byName.ContainsKey(c)))
                children.Add(c);
        }
        return new Plan(sounds, regions, otherState, children.Count);
    }

    public sealed record Result(int Added, int Children, int Missing, IReadOnlyDictionary<int, int> MissingBySound, int OtherState);

    /// <summary>
    /// Adds an Elden Ring Sound region for each planned DS3 region whose sound is in <paramref name="ids"/> (DS3 ID ->
    /// new ID), and one for each child region it names (sound ID 0, as DS3's children have), replacing the regions
    /// an earlier run added.
    /// </summary>
    public static Result Convert(MSB3 ds3, MSBE msb, MapId ds3Id, MapId erId, IReadOnlyDictionary<int, int> ids)
    {
        var plan = PlanOf(ds3);
        msb.Regions.Sounds.RemoveAll(r => r.Name.StartsWith(NamePrefix, StringComparison.Ordinal));
        var taken = msb.Regions.GetEntries().Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        int nextRegionId = msb.Regions.GetEntries().Select(r => r.RegionID).DefaultIfEmpty(-1).Max() + 1;
        var byName = ds3.Regions.Sounds.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
        var placedChildren = new Dictionary<string, string>(StringComparer.Ordinal);
        var missing = new Dictionary<int, int>();
        int added = 0, children = 0;

        string Unique(string ds3Name)
        {
            var name = NamePrefix + ds3Name;
            for (int n = 2; !taken.Add(name); n++)
                name = $"{NamePrefix}{ds3Name} ({n})";
            return name;
        }

        MSBE.Region.Sound Region(MSB3.Region.Sound src, string name, int soundId) => new()
        {
            Name = name,
            Shape = src.Shape.DeepCopy(),
            Position = src.Position,
            Rotation = src.Rotation,
            RegionID = nextRegionId++,
            // The settings RegionPort gives every region it adds (JortPob's MakePart.Region).
            MapStudioLayer = 0xFFFFFFFF,
            MapID = -1,
            UnkE08 = 255,
            UnkS04 = 0,
            UnkS0C = -1,
            EntityID = src.EntityID > 0 ? (uint)ds3Id.MoveEntity(src.EntityID, erId) : 0,
            SoundType = ErSoundType,
            SoundID = soundId,
        };

        foreach (var src in plan.Regions)
        {
            if (!ids.TryGetValue(src.SoundID, out var id))
            {
                missing[src.SoundID] = missing.GetValueOrDefault(src.SoundID) + 1;
                continue;
            }
            var region = Region(src, Unique(src.Name), id);
            var childNames = new string[16];
            int c = 0;
            foreach (var childName in src.ChildRegionNames.Where(n => !string.IsNullOrEmpty(n)))
            {
                if (!byName.TryGetValue(childName, out var child) || c >= childNames.Length)
                    continue;
                if (!placedChildren.TryGetValue(childName, out var placed))
                {
                    placed = Unique(childName);
                    msb.Regions.Sounds.Add(Region(child, placed, 0));
                    placedChildren[childName] = placed;
                    children++;
                }
                childNames[c++] = placed;
            }
            region.ChildRegionNames = childNames;
            msb.Regions.Sounds.Add(region);
            added++;
        }
        return new Result(added, children, missing.Values.Sum(), missing, plan.OtherState);
    }

    /// <summary>
    /// Elden Ring map banks to copy an ambient sound's chain from: for each of <paramref name="maps"/>, its type
    /// <see cref="ErSoundType"/> Sound regions' Play_a events, in the map's banks (cs_mAA_BBB, then cs_mAA, plain or
    /// enus). Looping sounds first (an ambient bed loops), then the rest.
    /// </summary>
    public static IEnumerable<(string Path, string Play, string Stop)> Templates(GameArchives er, IEnumerable<string> maps)
    {
        var loops = new List<(string, string, string)>();
        var rest = new List<(string, string, string)>();
        SoundIndex? index = null;
        try { if (er.Contains(SoundIndex.ArchivePath)) index = SoundIndex.Read(er.Read(SoundIndex.ArchivePath)); }
        catch (InvalidDataException) { }
        foreach (var map in maps)
        {
            var path = $"/map/mapstudio/{map}.msb.dcx";
            if (!er.Contains(path))
                continue;
            List<int> ids;
            try { ids = MSBE.Read(er.Read(path)).Regions.Sounds.Where(s => s.SoundType == ErSoundType && s.SoundID > 0).Select(s => s.SoundID).Distinct().Take(40).ToList(); }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException) { continue; }
            var id = MapId.Parse(map);
            var banks = new[] { BankName(id), $"cs_m{id.Area:D2}" }.SelectMany(b => new[] { $"/{b}.bnk", $"/enus/{b}.bnk" }).Where(er.Contains).ToList();
            foreach (var bank in banks)
                foreach (var sound in ids)
                {
                    var play = $"Play_{ErName(sound)}";
                    var entry = (bank, play, $"Stop_{ErName(sound)}");
                    bool looping = index?.BanksListing(FxSoundExplore.Fnv1(play)).Any(b => b.Loops) == true;
                    (looping ? loops : rest).Add(entry);
                }
        }
        return loops.Concat(rest);
    }

    /// <summary>Elden Ring maps whose ambience the template is looked for in: the colosseum the slots are built from first.</summary>
    public static readonly string[] TemplateMaps = ["m45_00_00_00", "m10_00_00_00", "m11_00_00_00", "m35_00_00_00", "m16_00_00_00", "m14_00_00_00", "m12_03_00_00"];

    /// <summary>The field of a map's MapDefaultInfoParam row that names its block's sound bank, and the param.</summary>
    public const string BankField = "MapAdditionalSoundBankId", BankParam = MapSoundPlace.ParamName;

    /// <summary>The number that field holds for a map: 45001 is cs_m45_001 (area * 1000 + block).</summary>
    public static int BankNumber(MapId er) => er.Area * 1000 + er.Block;

    /// <summary>
    /// Names each map's bank in its MapDefaultInfoParam row (a map with no row gets a copy of row 0), and takes the
    /// name out again where no bank was written. Elden Ring 2.7.2 loads "cs_m%02d_%03d" for a map only with the number
    /// this field holds (its map load reads it at +0x14 of the row and stops at a negative one; 287 of the game's rows
    /// have one: 11100000 holds 11010), so without it none of the ports' banks was ever loaded: Devin's sound log of
    /// 1.0.824 names no cs_m bank. PR #376 (2026-11-30) described this fix but was merged without a changed file.
    /// </summary>
    public static string NameBanks(PARAM param, IEnumerable<(MapId Er, bool HasBank)> maps)
    {
        int named = 0, added = 0, cleared = 0;
        foreach (var (er, hasBank) in maps.DistinctBy(m => m.Er))
        {
            int id = MapSoundPlace.RowId(er);
            var row = param[id];
            if (row is null)
            {
                if (!hasBank || param[0] is not { } basis)
                    continue;
                row = MapSoundPlace.Copy(param, basis, id, $"[DS3] {er}");
                param.Rows.Add(row);
                added++;
            }
            var cell = row[BankField];
            if (hasBank)
            {
                cell.Value = BankNumber(er);
                named++;
            }
            else if (System.Convert.ToInt32(cell.Value) == BankNumber(er))
            {
                cell.Value = -1;
                cleared++;
            }
        }
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"ambient sounds: {named} maps' banks named in {BankParam} ({added} rows added{(cleared > 0 ? $", {cleared} old names taken out" : "")})";
    }

    /// <summary>
    /// The sounds this map's scripts play that its bank has to hold: those of DS3's map files, and those of a character
    /// that isn't placed on the map (the dragon's roar at Archdragon Peak's altar), whose bank isn't loaded.
    /// </summary>
    internal static List<(int Kind, int Id)> Scripted(IEnumerable<(int Kind, int Id, ScriptSounds.Home Home, int Chr)> played, MSB3 ds3)
    {
        var placed = ds3.Parts.Enemies.Select(e => e.ModelName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. played.Where(s => s.Home == ScriptSounds.Home.Map || (s.Home == ScriptSounds.Home.Character && !placed.Contains($"c{s.Chr:D4}"))).Select(s => (s.Kind, s.Id))];
    }

    /// <summary>
    /// What a map's bank holds: its regions' sounds and then those its scripts play, each under the slot's next number.
    /// A sound keeps the letter of its type, which the script's line names too. One ID is one sound (a script's with
    /// the number of a region's is that region's).
    /// </summary>
    internal static List<(int Key, string Ds3Name, string ErName)> Wanted(int slotIndex, IEnumerable<int> regions, IEnumerable<(int Kind, int Id)> scripted) =>
        [.. regions.Select(id => (Kind: 0, Id: id)).Concat(scripted).DistinctBy(s => s.Id).Take(MaxPerSlot)
            .Select((s, n) => (s.Id, ScriptSounds.Name(s.Kind, s.Id)!, ScriptSounds.Name(s.Kind, SoundId(slotIndex, n))!))];

    /// <summary>The port-maps step: each ported slot's bank and Sound regions, then the sound index, the banks' names
    /// in the params and the numbers of the sounds the scripts play.</summary>
    /// <param name="characterSounds">The script-played sounds the enemy port put into the characters' banks.</param>
    public static string Apply(PorterContext ctx, GameArchives ds3, GameArchives er, IReadOnlyList<MapSlots.Slot> slots,
        IEnumerable<(int Ds3Chr, int Ds3, int Er)>? characterSounds = null)
    {
        ObjectSoundBanks.Clean(ctx, ManifestFile);
        var notes = new List<string>();
        var events = SoundPort.Ds3Events(ctx, ds3);
        var numbers = ScriptSounds.OfGame(ds3, events).Where(s => s.Home == ScriptSounds.Home.Main && SoundPort.Letter(s.Kind) is not null)
            .Select(s => (Slot: ScriptSounds.Anywhere, Ds3: s.Id, Er: SoundPort.Number(s.Id)))
            .Concat((characterSounds ?? []).Select(s => (Slot: ScriptSounds.Anywhere, s.Ds3, s.Er))).DistinctBy(n => n.Ds3).ToList();
        var banks = ObjectSoundBanks.CreateOn(ctx, ds3, er, Templates(er, TemplateMaps), ManifestFile, notes, events);
        if (banks is null)
        {
            ScriptSounds.Write(ctx, numbers);
            return "ambient sounds: none added: " + string.Join("; ", notes);
        }
        var written = new List<(MapId Er, bool HasBank)>();
        var commonFunc = ds3.Contains(MapEvents.CommonFunc) ? EMEVD.Read(ds3.Read(MapEvents.CommonFunc)) : null;
        var lines = new List<string> { $"ambient sounds: template {banks.TemplateName}" };
        var report = new StringBuilder("slot\tds3_map\tds3_sound\ter_sound\tregions\tstatus\n");
        var all = MapSlots.All.Select(s => s.Er).Distinct().ToList();
        foreach (var slot in slots)
        {
            var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(slot.Er)));
            if (!File.Exists(path))
                continue;
            try
            {
                var ds3Msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(slot.Ds3)));
                var plan = PlanOf(ds3Msb);
                int slotIndex = Math.Max(0, all.IndexOf(slot.Er));
                var scripts = new[] { ds3.Contains(MapEvents.ScriptPath(slot.Ds3)) ? EMEVD.Read(ds3.Read(MapEvents.ScriptPath(slot.Ds3))) : null, commonFunc }.OfType<EMEVD>();
                var scripted = Scripted(ScriptSounds.Homes(ScriptSounds.Of(scripts), events), ds3Msb);
                var wanted = Wanted(slotIndex, plan.Sounds, scripted);
                var result = banks.Build(BankName(slot.Er), wanted);
                written.Add((slot.Er, result.File is not null));
                var ids = wanted.Where(w => result.Ported.Contains(w.Key)).ToDictionary(w => w.Key, w => int.Parse(w.ErName[1..]));
                var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
                var placed = Convert(ds3Msb, msb, slot.Ds3, slot.Er, ids);
                File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
                numbers.AddRange(scripted.Where(s => ids.ContainsKey(s.Id)).Select(s => (slot.Er.ToString(), s.Id, ids[s.Id])));
                foreach (var w in wanted)
                    report.Append($"{slot.Er}\t{slot.Ds3}\t{w.Ds3Name}\t{(ids.ContainsKey(w.Key) ? w.ErName : "-")}\t{plan.Regions.Count(r => r.SoundID == w.Key)}\t" +
                                  $"{(ids.ContainsKey(w.Key) ? (result.Looping.Contains(w.Key) ? "loops" : "once") : banks.KnownName(w.Ds3Name) ? "no sample decoded" : "no DS3 event")}\n");
                lines.Add($"ambient sounds: {slot.Ds3} -> {slot.Er}: {placed.Added} Sound regions (+{placed.Children} child regions), {ids.Count} of {wanted.Count} sounds in {result.Log}" +
                          (scripted.Count == 0 ? "" : $", {scripted.Count(s => ids.ContainsKey(s.Id))} of {scripted.Count} the scripts play") +
                          (placed.OtherState == 0 ? "" : $", {placed.OtherState} of another state of the map left out") +
                          (placed.Missing == 0 ? "" : $", {placed.Missing} regions left out (no sound: {string.Join(" ", placed.MissingBySound.OrderByDescending(k => k.Value).Take(8).Select(k => $"{Ds3Name(k.Key)} x{k.Value}"))})"));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                lines.Add($"ambient sounds: {slot.Ds3} -> {slot.Er}: FAILED: {e.Message}");
            }
        }
        try { lines.Add("ambient sounds: " + banks.Finish(er)); }
        catch (Exception e) when (e is not OutOfMemoryException) { lines.Add($"ambient sounds: index FAILED: {e.Message}"); }
        try
        {
            var regulation = ActionButtons.LoadRegulation(ctx);
            lines.Add(NameBanks(regulation.Get(BankParam) ?? throw new InvalidDataException($"Elden Ring has no {BankParam}"), written));
            regulation.Save(ctx.ModPath("regulation.bin"));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { lines.Add($"ambient sounds: banks not named, the maps stay silent: FAILED: {e.Message}"); }
        ScriptSounds.Write(ctx, numbers);
        lines.Add($"script sounds: {numbers.Count} numbers for the sounds DS3's scripts play ({numbers.Count(n => n.Slot == ScriptSounds.Anywhere)} in banks loaded anywhere): " +
                  string.Join(" ", numbers.Take(24).Select(n => $"{n.Slot}:{n.Ds3}->{n.Er}")));
        var reportPath = ctx.WorkPath("reports", ReportFile);
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        File.WriteAllText(reportPath, report.ToString());
        lines.Add($"ambient sounds: report Work\\reports\\{ReportFile}");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// ambient-sound-test: builds every slot's ambient bank into Work\scratch\ambient-sounds (not the mod) as port-maps
    /// would, reads each back and checks every ported sound's Play event chains to a sound and has a Stop. Prints the
    /// template, per slot the regions placed and sounds left out. Exit code 1 on a problem.
    /// </summary>
    public static int Test(PorterContext ctx)
    {
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        var notes = new List<string>();
        var banks = ObjectSoundBanks.CreateOn(ctx, ds3, er, Templates(er, TemplateMaps), ManifestFile, notes);
        notes.ForEach(Console.WriteLine);
        if (banks is null)
            return 1;
        Console.WriteLine($"template: {banks.TemplateName}");
        var folder = ctx.WorkPath("scratch", "ambient-sounds");
        Directory.CreateDirectory(folder);
        int problems = 0, regions = 0, sounds = 0;
        var all = MapSlots.All.Select(s => s.Er).Distinct().ToList();
        foreach (var slot in MapSlots.All.DistinctBy(s => s.Er))
        {
            var ds3Msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(slot.Ds3)));
            var plan = PlanOf(ds3Msb);
            int slotIndex = all.IndexOf(slot.Er);
            var wanted = plan.Sounds.Select((d, n) => (Key: d, Ds3Name: Ds3Name(d), ErName: ErName(SoundId(slotIndex, n)))).ToList();
            var result = banks.Build(BankName(slot.Er), wanted, folder);
            var ids = wanted.Where(w => result.Ported.Contains(w.Key)).ToDictionary(w => w.Key, w => int.Parse(w.ErName[1..]));
            var placed = Convert(ds3Msb, new MSBE(), slot.Ds3, slot.Er, ids);
            regions += placed.Added;
            sounds += ids.Count;
            Console.WriteLine($"{slot.Ds3} -> {slot.Er} {BankName(slot.Er)}: {placed.Added} regions (+{placed.Children} children), {placed.Missing} left out, other state {placed.OtherState}; bank: {result.Log}");
            foreach (var w in wanted.Where(w => !ids.ContainsKey(w.Key)))
                Console.WriteLine($"  left out {w.Ds3Name}: {(banks.Event(w.Ds3Name) is { } e ? $"event in {e.Fsb}, waves {string.Join(" ", e.Event.Layers.SelectMany(l => l.Waves).Select(Fev.SampleName).Distinct().Take(4))}" : "no DS3 event")}");
            if (result.File is null)
                continue;
            var back = WwiseBank.Read(File.ReadAllBytes(result.File));
            foreach (var (key, id) in ids)
                if (back.Chain(FxSoundExplore.Fnv1("Play_" + ErName(id))) is null || !back.Has(FxSoundExplore.Fnv1("Stop_" + ErName(id))))
                {
                    Console.WriteLine($"  PROBLEM Play_/Stop_{ErName(id)} ({Ds3Name(key)}) missing from the bank read back");
                    problems++;
                }
        }
        Console.WriteLine($"ambient-sound-test: {regions} regions, {sounds} sounds, {problems} problem(s); banks in {folder}");
        return problems == 0 && sounds > 0 ? 0 : 1;
    }
}
