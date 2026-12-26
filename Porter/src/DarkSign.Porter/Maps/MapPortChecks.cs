using System.Numerics;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of the map layout, model and event steps (run by `map-selftest`).</summary>
public static partial class MapPortChecks
{
    private static readonly MapId Ds3Id = MapId.Parse("m40_00_00_00");
    private static readonly MapId ErId = MapId.Parse("m45_00_00_00");

    public static IEnumerable<(string Name, Action Test)> All()
    {
        yield return ("map ids: parse, names and entity moves", MapIds);
        yield return ("skies: an unlit surface's strength is DS3's exposure over the port's", UnlitStrength);
        yield return ("skies: DS3's colour and power are read from its GX lists and reach every unlit Elden Ring material", UnlitLooks);
        yield return ("skies: a cloud layer drifts at DS3's speed, and so does its fog take-off", CloudsDrift);
        yield return ("skies: a two-layer dome keeps both cloud layers, its masks and blend values on DS3's dome shader", SkyDome);
        yield return ("skies: a dome is drawn in Elden Ring's sky phase, wide scenery sorts behind the effects before it", SkyDrawn);
        yield return ("skies: a two-layer dome's clouds and fog are drawn after it, in a model of their own", SkyLayersApart);
        yield return ("skies: the same for a sky that is an object, switched together with its layers", ObjectSkyLayersApart);
        yield return ("skies: a cloud card's opacity masks keep their own texture coordinates", CloudCardMasks);
        yield return ("skies: a soft cloud card drifts on a texture that repeats, its fade in its vertices", CloudCardsDrift);
        yield return ("layout: DS3 map pieces, collisions and players become Elden Ring parts that write and read back", Layout);
        yield return ("layout: the run start is the DS3 arrival point (entity x990-x999) with entity 45000990", LayoutStart);
        yield return ("layout: the run start is never beside an enemy (m30's Dancer point), people and dummies don't count", LayoutStartClear);
        yield return ("layout: DS3 draw groups land in Elden Ring's real group fields (culling)", LayoutGroups);
        yield return ("layout: DS3's filter-24 floor copies become normal floor", LayoutHitFilters);
        yield return ("events: run events have DarkScript3's Elden Ring layouts and survive a write", RunEventLayout);
        yield return ("events: adding the run events twice leaves one copy", RunEventsIdempotent);
        yield return ("events: one warp event per ported map, started from the constructor, replaced on a rerun", PerMapWarps);
        yield return ("slots: the colosseums plus the Painted World in m19_70", DefaultSlots);
        yield return ("events: the return point prefers a Roundtable Hold warp", ReturnPoint);
        yield return ("run events: an older build's auto-start event is removed with its constructor init", AutoStartRun);
        yield return ("slots: the new-map-ID slots give each DS3 map a registered, never-visited ID, built from a colosseum", NewIdSlots);
        yield return ("names: collision and texture binder entries", Names);
        foreach (var check in NavmeshChecks())
            yield return check;
        yield return ("models: a DS3 map piece converts into a valid Elden Ring FLVER with its own material", ModelEndToEnd);
        foreach (var check in VisualChecks())
            yield return check;
        foreach (var check in LightingChecks())
            yield return check;
        foreach (var check in SurfaceLightChecks())
            yield return check;
        foreach (var check in BakedLightChecks())
            yield return check;
        foreach (var check in FogChecks())
            yield return check;
        foreach (var check in FarFogChecks())
            yield return check;
        foreach (var check in HeightFogChecks())
            yield return check;
        foreach (var check in FogBoxChecks())
            yield return check;
        foreach (var check in ObjectViewChecks())
            yield return check;
        foreach (var check in AtmosphereChecks())
            yield return check;
        yield return ("sky: the host's distant view (Elden Ring's sky and Erdtree) is replaced with an empty layout", DistantView);
        foreach (var check in LoadChecks())
            yield return check;
        foreach (var check in ObjectChecks())
            yield return check;
        foreach (var check in DoorChecks())
            yield return check;
        foreach (var check in CoverageChecks())
            yield return check;
        foreach (var check in ViewListChecks())
            yield return check;
        foreach (var check in DoorwayChecks())
            yield return check;
        foreach (var check in MusicChecks())
            yield return check;
        foreach (var check in AmbientChecks())
            yield return check;
        foreach (var check in SetupChecks().Concat(SummonChecks()).Concat(CrowTradeChecks()))
            yield return check;
        foreach (var check in ReverbChecks())
            yield return check;
        foreach (var check in TalkChecks())
            yield return check;
        foreach (var check in BonfireChecks())
            yield return check;
        foreach (var check in BonfireTravelChecks())
            yield return check;
        foreach (var check in RoundtableChecks())
            yield return check;
        foreach (var check in TextChecks())
            yield return check;
        foreach (var check in SceneWeaponChecks())
            yield return check;
        foreach (var check in PlayerEventChecks())
            yield return check;
        foreach (var check in ShopChecks())
            yield return check;
        foreach (var check in GestureChecks())
            yield return check;
        foreach (var check in StateChecks())
            yield return check;
        foreach (var check in VisitChecks())
            yield return check;
        foreach (var check in TriggerChecks())
            yield return check;
        yield return ("validate: layout checks catch a missing start point and parts without models", ValidateLayout);
        yield return ("validate: run event checks pass on ported events and catch a missing one", ValidateEvents);
        yield return ("rebuild: a full run deletes port-maps' own old outputs (both slot methods) and keeps the other steps' files", CleanStale);
        yield return ("flags: the allocation lists parse, blocks map to their maps, and a new map ID gets a line", FlagAllocProbe);
        yield return ("map registry: worldmsblist parses; new blocks of dungeon areas are added within the game's arrays, open-world area IDs skipped", MapRegistryList);
        yield return ("map links: a pair of WorldMapLegacyConvParam rows for every two ported maps DS3 joins", MapLinkRows);
        yield return ("connect collisions: DS3's area-only map numbers ([31, 255, 255, 255]) name that area's map", ConnectTargets);
        yield return ("new map IDs: the template's per-map files are found, renamed and the port's own outputs skipped", NewIdFileSet);
        yield return ("fog volumes: Elden Ring's fog boxes for a slot's ID are emptied, every other byte kept", FogVolumesEmptied);
        yield return ("flags: in-game probe flags are each block's last number, and map-flags B uses JortPob's saved ranges", FlagProbesAndLocalFlags);
    }

    private static void CleanStale()
    {
        var root = Path.Combine(Path.GetTempPath(), "dks-clean-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var ctx = new PorterContext(root);
            string[] ours = [ctx.ModPath("map", "mapstudio", "m50_00_00_00.msb.dcx"), ctx.ModPath("map", "mapstudio", "m45_02_00_99.msb.dcx"), ctx.ModPath("map", "m45", "m45_01_00_00", "h45_01_00_00.hkxbhd"),
                ctx.ModPath("map", "mapstudio", "m11_70_00_00.msb.dcx"), ctx.ModPath("map", "m11", "m11_70_00_00", "f11_70_00_00.hkxbhd"),
                ctx.ModPath("map", "worldmsblist.worldloadlistlist.dcx"), ctx.ModPath("map", "breakgeom", "lod0", "m50_00_00_00_lod0.breakgeom.dcx"),
                ctx.ModPath("map", "m45", "m45_0000.tpfbhd"), ctx.ModPath("map", "m45", "common", "m45_0000.tpfbdt"), ctx.ModPath("map", "m38", "common", "m38_0003.tpfbhd"), ctx.ModPath("event", "common.emevd.dcx"), ctx.ModPath("event", "common_func.emevd.dcx"),
                ctx.ModPath("event", "m51_00_00_00.emevd.dcx"), ctx.ModPath("material", "allmaterial_dlc01.matbinbnd.dcx"), ctx.ModPath("material", "allmaterial.matbinbnd.dcx"),
                ctx.ModPath("msg", "engus", "menu_dlc02.msgbnd.dcx"), ctx.ModPath("darksign_flags.tsv"), ctx.ModPath("darksign_maps.tsv"), ctx.ModPath(ArenaKits.FileName)];
            string[] theirs = [ctx.ModPath("regulation.bin"), ctx.ModPath("darksign_chr_map.tsv"), ctx.ModPath("material", "allmaterial_dlc02.matbinbnd.dcx"),
                ctx.ModPath("msg", "engus", "item_dlc02.msgbnd.dcx"), ctx.ModPath("event", "m10_00_00_00.emevd.dcx")];
            foreach (var f in ours.Concat(theirs))
                File.WriteAllText(f, "x");
            MapPorter.CleanOutputs(ctx);
            Expect(ours.All(f => !File.Exists(f)), "stale port-maps output left: " + string.Join(", ", ours.Where(File.Exists)));
            Expect(theirs.All(File.Exists), "deleted another step's file: " + string.Join(", ", theirs.Where(f => !File.Exists(f))));
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    private static void FlagAllocProbe()
    {
        // The shipped lists' shape: blank lines, then "index,map,type" lines (CRLF), indices numbered across the files.
        var legacy = System.Text.Encoding.UTF8.GetBytes("\r\n\r\n0,m10_00_00_00,0\r\n1,m10_01_00_00,0\r\n72,m45_00_00_00,0\r\n73,m45_01_00_00,0");
        var open = System.Text.Encoding.UTF8.GetBytes("\r\n200,m60_41_38_00,0\r\n201,m60_39_29_00,0\r\n");
        var entries = FlagAlloc.Parse(legacy);
        Expect(entries.Count == 4 && entries[2].Index == 72 && entries[2].Map == ErId && entries[2].Rest == ",0", "parse: " + string.Join(" ", entries));
        Expect(FlagAlloc.BlockMap(45000) == ErId && FlagAlloc.BlockMap(45019) == MapId.Parse("m45_01_00_00"), "legacy block -> map");
        Expect(FlagAlloc.BlockMap(1039290) == MapId.Parse("m60_39_29_00") && FlagAlloc.BlockMap(2053460) == MapId.Parse("m61_53_46_00"),
            "tile block -> map");
        Expect(FlagAlloc.BlockMap(999) is null && FlagAlloc.BlockMap(50000) == MapId.Parse("m50_00_00_00"), "odd blocks");
        var lists = new List<(string, List<FlagAlloc.Entry>)> { ("legacy", entries), ("open", FlagAlloc.Parse(open)) };
        Expect(FlagAlloc.Find(lists, 45000)?.Entry.Index == 72 && FlagAlloc.Find(lists, 1039290)?.Entry.Index == 201
               && FlagAlloc.Find(lists, 50000) is null, "find by block");
        var probe = MapId.Parse("m50_00_00_00");
        var unlisted = System.Text.Encoding.UTF8.GetBytes("\r\n0,m10_00_00_00,0\r\n");
        Expect(FlagAlloc.WithMaps(unlisted, [open], [(probe, ErId)]).Added.Count == 0, "template not listed: no line (mirrors the colosseums)");
        var (data, added) = FlagAlloc.WithMaps(legacy, [open], [(probe, ErId), (probe, ErId), (ErId, ErId)]);
        Expect(added.Count == 1 && added[0].Index == 74 && added[0].Map == probe && added[0].Rest == ",0", "added: " + string.Join(" ", added));
        var text = System.Text.Encoding.UTF8.GetString(data);
        Expect(text.StartsWith(System.Text.Encoding.UTF8.GetString(legacy)) && text.EndsWith("73,m45_01_00_00,0\r\n74,m50_00_00_00,0\r\n"),
            "original text kept, line appended: " + text[^40..].Replace("\r\n", "|"));
        var again = FlagAlloc.Parse(data);
        Expect(again.Count == 5 && FlagAlloc.Find([("legacy", again)], 50000)?.Entry.Index == 74, "reads back");
        Expect(FlagAlloc.WithMaps(data, [open], [(probe, ErId)]).Added.Count == 0, "nothing added twice");
        var blocks = FlagAlloc.UsedBlocks([ErId, ErId], [1030290005, 1030290006, 1038291000]);
        Expect(blocks.Keys.SequenceEqual(new long[] { 45000, 1030290, 1038291, 1039290, 1039291, 1039292, 1039295 }),
            "blocks: " + string.Join(",", blocks.Keys));
    }

    private static void MapRegistryList()
    {
        // The shipped list's shape (read 2026-11-08): blank lines, "map:/MapStudio/mXX.msb " lines with a trailing
        // space, ",testmap=1" on test maps, groups separated by blank lines, many blank lines at the end.
        var text = "\r\n\r\nmap:/MapStudio/m60_42_34_00.msb \r\n\r\nmap:/MapStudio/m70_51_54_00.msb,testmap=1 \r\n\r\n"
                   + "map:/MapStudio/m10_00_00_00.msb \r\nmap:/MapStudio/m45_00_00_00.msb \r\nmap:/MapStudio/m45_01_00_00.msb \r\n\r\n\r\n";
        var list = System.Text.Encoding.UTF8.GetBytes(text);
        var entries = MapRegistry.Parse(list);
        Expect(entries.Count == 5 && entries[1].Options == ",testmap=1" && entries[3].Map == ErId && entries[3].Options == "",
            "parse: " + string.Join(" ", entries));
        var lists = new List<List<MapRegistry.Entry>> { entries };
        var probe = new MapSlots.Slot(Ds3Id, MapId.Parse("m50_00_00_00"), "probe", Template: ErId, Probe: true);
        var real = MapSlots.Colosseums[0];
        var skipped = MapRegistry.Unregistered(lists, [real, probe, MapSlots.Colosseums[1]]);
        Expect(skipped.SequenceEqual([probe]), "only the open-world area ID is skipped: " + string.Join(" ", skipped.Select(s => s.Er)));
        Expect(MapRegistry.SkipReason(lists, probe).Contains("m50_00_00_00") && MapRegistry.SkipReason(lists, probe).Contains("open-world"), "skip reason names the ID and why");

        // New blocks of dungeon areas fit; open-world areas (50-88) never do (the 1.0.238 boot crash).
        var newBlock = new MapSlots.Slot(Ds3Id, MapId.Parse("m45_03_00_00"), "new", Template: ErId);
        var (added, refused) = MapRegistry.Additions(lists, [real, newBlock, probe]);
        Expect(added.SequenceEqual([newBlock]) && refused.Single().Slot == probe, "a new block of area 45 is added, m50 refused");
        var full = Enumerable.Range(0, 96).Select(i => new MapRegistry.Entry(new MapId(10 + i / 90, i % 90, 0, 0), "")).ToList();
        Expect(MapRegistry.Additions([full], [newBlock]).Refused.Count == 1, "the base list's 96 dungeon lines are the limit when there is no dlc02 list");
        // A full base list sends the line to the Shadow of the Erdtree list, which the 96-entry base array doesn't count.
        var dlc = new List<MapRegistry.Entry> { new(MapId.Parse("m20_00_00_00"), ""), new(MapId.Parse("m61_44_45_00"), "") };
        var withDlc = new List<List<MapRegistry.Entry>> { full, new(), dlc };
        var placed = MapRegistry.Placements(withDlc, [newBlock, newBlock with { Er = MapId.Parse("m45_04_00_00") }]);
        Expect(placed.Refused.Count == 0 && placed.Added.All(a => a.List == MapRegistry.DlcListIndex), "a full base list puts new lines in the dlc02 list");
        var almost = full.Take(95).ToList();
        var split = MapRegistry.Placements(new List<List<MapRegistry.Entry>> { almost, new(), dlc }, [newBlock, newBlock with { Er = MapId.Parse("m45_04_00_00") }]).Added;
        Expect(split.Select(a => a.List).SequenceEqual([0, MapRegistry.DlcListIndex]), "the base list is filled first: " + string.Join(" ", split.Select(a => a.List)));
        Expect(MapRegistry.Placements(withDlc, [probe]).Refused.Count == 1, "an open-world area number is refused in the dlc02 list too");
        var manyAreas = Enumerable.Range(10, MapRegistry.MaxDungeonAreas).Select(a => new MapRegistry.Entry(new MapId(a, 0, 0, 0), "")).ToList();
        var newArea = newBlock with { Er = MapId.Parse("m47_00_00_00") };
        Expect(MapRegistry.Additions([manyAreas], [newArea]).Refused.Count == 1, "28 dungeon areas are the limit");
        Expect(MapRegistry.Additions([manyAreas], [newBlock with { Er = MapId.Parse("m10_05_00_00") }]).Added.Count == 1, "a new block of a used area needs no new area");

        var written = MapRegistry.WithLines(text, [MapId.Parse("m45_03_00_00"), MapId.Parse("m38_13_00_00")]);
        var reparsed = MapRegistry.Parse(System.Text.Encoding.UTF8.GetBytes(written));
        Expect(reparsed.Count == 7 && reparsed[5].Map.ToString() == "m45_03_00_00", "the new line follows its area's last line: " + string.Join(" ", reparsed.Select(e => e.Map)));
        Expect(written.Contains("map:/MapStudio/m45_03_00_00.msb \r\n"), "same line shape and line ends as the game's");
        Expect(entries.All(e => reparsed.Any(r => r.Map == e.Map && r.Options == e.Options)), "every line the game had is kept");
    }

    private static void FogVolumesEmptied()
    {
        // The vanilla m19_70_00_00_0000.fvb header: 1, 1, 5 boxes, table offset 0x134, 0, entry size 0x60.
        var fvb = new byte[848];
        int[] header = [1, 1, 5, 0x134, 0, 0x60];
        for (int i = 0; i < header.Length; i++)
            BitConverter.GetBytes(header[i]).CopyTo(fvb, i * 4);
        fvb[0x200] = 0x42;
        Expect(MapFogVolumes.Count(fvb) == 5, "reads the box count");
        var empty = MapFogVolumes.Empty(fvb);
        Expect(MapFogVolumes.Count(empty) == 0 && empty.Length == fvb.Length && empty[0x200] == 0x42 && MapFogVolumes.Count(fvb) == 5,
            "the copy holds no boxes, keeps every other byte and leaves the original alone");
        var other = (byte[])fvb.Clone();
        BitConverter.GetBytes(0x40).CopyTo(other, 0x14);
        Expect(MapFogVolumes.Count(other) is null, "a header with another entry size is not read");
        Expect(MapFogVolumes.PathOf(MapId.Parse("m19_70_00_00"), 0) == "/map/m19/m19_70_00_00/m19_70_00_00_0000.fvb.dcx", "path: " + MapFogVolumes.PathOf(MapId.Parse("m19_70_00_00"), 0));
    }

    private static void NewIdFileSet()
    {
        var template = ErId;
        var paths = new[]
        {
            "/map/m45/m45_00_00_00/f45_00_00_00.hkxbhd", "/map/m45/m45_00_00_00/f45_00_00_00.hkxbdt",
            "/map/m45/m45_00_00_00/h45_00_00_00.hkxbhd", "/map/m45/m45_00_00_00/h45_00_00_00.hkxbdt",
            "/map/m45/m45_00_00_00/l45_00_00_00.hkxbhd", "/map/m45/m45_00_00_00/m45_00_00_00.mfr.dcx",
            "/map/m45/m45_00_00_00/m45_00_00_00.nva.dcx", "/map/m45/m45_00_00_00/m45_00_00_00.nvmhktbnd.dcx",
            "/map/m45/m45_00_00_00/m45_00_00_00_0000.btl.dcx", "/map/m45/m45_00_00_00/m45_00_00_00_high.ivinfobnd.dcx",
            "/map/m45/m45_00_00_00/m45_00_00_00_000001.mapbnd.dcx", "/map/m45/common/m45_0000.tpfbhd",
            "/map/breakgeom/lod0/m45_00_00_00_lod0.breakgeom.dcx", "/map/onav/m45_00_00_00.onav.dcx",
            "/param/drawparam/m45_00_0000.gparam.dcx", "/map/mapstudio/m45_00_00_00.msb.dcx", "/map/mapstudio/m45_00_00_99.msb.dcx",
            "/event/m45_00_00_00.emevd.dcx", "/map/m45/m45_01_00_00/m45_01_00_00.nva.dcx", "/map/m10/m10_00_00_00/m10_00_00_00.nva.dcx",
        };
        var files = NewIdFiles.TemplateFiles(paths, template);
        var expected = new[]
        {
            "/map/breakgeom/lod0/m45_00_00_00_lod0.breakgeom.dcx", "/map/m45/m45_00_00_00/f45_00_00_00.hkxbhd",
            "/map/m45/m45_00_00_00/m45_00_00_00.mfr.dcx", "/map/m45/m45_00_00_00/m45_00_00_00.nva.dcx",
            "/map/m45/m45_00_00_00/m45_00_00_00_0000.btl.dcx", "/map/m45/m45_00_00_00/m45_00_00_00_high.ivinfobnd.dcx",
            "/map/onav/m45_00_00_00.onav.dcx", "/param/drawparam/m45_00_0000.gparam.dcx",
        };
        Expect(files.OrderBy(f => f, StringComparer.Ordinal).SequenceEqual(expected.OrderBy(f => f, StringComparer.Ordinal)), "template files: " + string.Join(" ", files));
        var probe = MapId.Parse("m50_00_00_00");
        Expect(NewIdFiles.Renamed("/map/m45/m45_00_00_00/f45_00_00_00.hkxbhd", template, probe) == "/map/m50/m50_00_00_00/f50_00_00_00.hkxbhd"
               && NewIdFiles.Renamed("/param/drawparam/m45_00_0000.gparam.dcx", template, probe) == "/param/drawparam/m50_00_0000.gparam.dcx"
               && NewIdFiles.Renamed("m45_00_00_00_high.ivinfo", template, probe) == "m50_00_00_00_high.ivinfo"
               && NewIdFiles.Renamed("/map/m45/m45_00_00_00/f45_00_00_00.hkxbhd", template, MapId.Parse("m11_70_00_00")) == "/map/m11/m11_70_00_00/f11_70_00_00.hkxbhd"
               && NewIdFiles.Renamed("/param/drawparam/m45_00_0000.gparam.dcx", template, MapId.Parse("m19_70_00_00")) == "/param/drawparam/m19_70_0000.gparam.dcx", "renamed paths");
        var outputs = NewIdFiles.OutputPaths(files, template, probe).ToList();
        Expect(outputs.Count == expected.Length + 1 && outputs.Contains("/map/m50/m50_00_00_00/f50_00_00_00.hkxbdt"), "outputs include the bdt");
    }

    private static void FlagProbesAndLocalFlags()
    {
        var lines = FlagAlloc.ProbeLines([ErId], [1030290005, 1031290002, 7990]).Where(l => !l.StartsWith('#')).ToList();
        var probes = lines.Select(l => long.Parse(l.Split('\t')[0])).ToList();
        Expect(probes.All(p => p % 1000 == 999), "probe flags are a block's last number");
        Expect(probes.Contains(1039290999) && probes.Contains(1039292999) && probes.Contains(45000999) && probes.Contains(45009999)
               && probes.Contains(1030290999) && probes.Contains(1031290999) && probes.Contains(MapMusic.FirstFlag / 1000 * 1000 + 999), "probes: " + string.Join(",", probes));
        Expect(!probes.Contains(1039291999), "event IDs need no flag block");
        Expect(!probes.Contains(7999) && !FlagAlloc.UsedBlocks([ErId], [7990]).ContainsKey(7), "a flag the game keeps itself is neither probed nor looked up in a map's block");
        Expect(!probes.Contains(45006999), "a slot block the port puts no flags in isn't probed");
        var worldProbes = FlagAlloc.ProbeLines(new[] { "m11_70_00_00", "m11_72_00_00", "m19_70_00_00" }.Concat(Enumerable.Range(10, 6).Select(b => $"m38_{b}_00_00"))
            .Select(MapId.Parse).Append(ErId), []).Where(l => !l.StartsWith('#')).ToList();
        Expect(worldProbes.All(l => !l.StartsWith("11") && !l.StartsWith("19") && !l.StartsWith("38")) && worldProbes.Count < 64,
            "world slots whose blocks the game doesn't keep add no probes: " + worldProbes.Count);
        Expect(!FlagAlloc.ProbeLines([ErId], [], slotFlags: false).Any(l => l.StartsWith("4500")), "map-flags B drops the slot blocks");

        var map = new FlagMap();
        var global = map.Flag(50000);
        var local = map.LocalFlag(14000800);
        Expect(global == FlagMap.FlagSlot(0) && local == FlagMap.LocalSlot(0) && local == 1030294000, $"first local flag {local}");
        Expect(DarkSign.Core.Preflight.JortPobLayout(local) == "saved", "local flags are in a saved range");
        Expect(Enumerable.Range(0, map.LocalCapacity).Select(FlagMap.LocalSlot).All(f => DarkSign.Core.Preflight.JortPobLayout(f) == "saved"),
            "every local slot is saved");
        Expect(Enumerable.Range(0, map.LocalCapacity).Select(FlagMap.LocalSlot).Distinct().Count() == map.LocalCapacity, "local slots unique");
        Expect(!Enumerable.Range(0, map.Capacity).Select(FlagMap.FlagSlot).Intersect(Enumerable.Range(0, map.LocalCapacity).Select(FlagMap.LocalSlot)).Any(),
            "local and global slots never overlap");
        var start = map.LocalRange(14000900, 14000909);
        Expect(start > 0 && Enumerable.Range(0, 10).All(i => map.Flags[14000900 + i] == start + i), "local ranges stay consecutive");
        Expect(map.LocalFlag(14000800) == local, "the same DS3 flag keeps its number");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static void MapIds()
    {
        var id = MapId.Parse("m40_00_00_00");
        Expect(id.ToString() == "m40_00_00_00" && id.Digits == "40_00_00_00" && id.AreaFolder == "m40", $"names: {id}");
        Expect(id.EntityBase == 40_000_000 && id.Ds3EntityBase == 4_000_000 && id.Ds3FlagBase == 14_000_000, $"entity base {id.EntityBase}");
        Expect(id.MoveEntity(4000800, ErId) == 45000800, "DS3 entity move (7 digits)");
        Expect(id.MoveEntity(14000800, ErId) == 45000800, "DS3 flag/event move (1AABLLLL)");
        Expect(id.MoveEntity(40001234, ErId) == 45001234, "8-digit move");
        Expect(id.MoveEntity(3000800, ErId) == 3000800 && id.MoveEntity(13000800, ErId) == 13000800, "another map's IDs must stay");
        Expect(MapId.Parse("m30_01_00_00").Ds3EntityBase == 3_010_000, "block digit");
        Expect(id.MoveEntity(0, ErId) == 0 && id.MoveEntity(-1, ErId) == -1, "unset entity must stay");
        Expect(MapSlots.ForDs3(id)?.Er == ErId, "m40 slot");
        Expect(MapPorter.ErMapBndPath(ErId, "000100") == "/map/m45/m45_00_00_00/m45_00_00_00_000100.mapbnd.dcx", "ER mapbnd path");
        Expect(MapPorter.Ds3MapBndPath(id, "000100") == "/map/m40_00_00_00/m40_00_00_00_000100.mapbnd.dcx", "DS3 mapbnd path");
        Expect(MapCollisions.ErBinderPath(ErId, "h") == "/map/m45/m45_00_00_00/h45_00_00_00.hkxbhd", "ER collision path");
        Expect(MapCollisions.Ds3BinderPath(id, "l") == "/map/m40_00_00_00/l40_00_00_00.hkxbhd", "DS3 collision path");
    }

    private static MSB3 SyntheticDs3()
    {
        var msb = new MSB3();
        msb.Models.MapPieces.Add(new MSB3.Model.MapPiece { Name = "m000100" });
        msb.Models.Collisions.Add(new MSB3.Model.Collision { Name = "h000100" });
        msb.Models.Players.Add(new MSB3.Model.Player { Name = "c0000" });
        var piece = new MSB3.Part.MapPiece { Name = "m000100_0000", ModelName = "m000100", Position = new Vector3(1, 2, 3), EntityID = 4000100 };
        piece.DrawGroups[0] = 0x11;
        piece.DispGroups[0] = 0x22;
        piece.BackreadGroups[0] = 0x33;
        msb.Parts.MapPieces.Add(piece);
        msb.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h000100_0000", ModelName = "h000100", HitFilterID = 8, Rotation = new Vector3(0, 90, 0) });
        msb.Parts.Players.Add(new MSB3.Part.Player { Name = "c0000_0000", ModelName = "c0000", EntityID = 4000500 });
        msb.Parts.Players.Add(new MSB3.Part.Player { Name = "c0000_0001", ModelName = "c0000", EntityID = 4000990, Position = new Vector3(7, 8, 9) });
        return msb;
    }

    private static MSBE SyntheticHost()
    {
        var host = new MSBE();
        host.Models.MapPieces.Add(new MSBE.Model.MapPiece { Name = "m001000", SibPath = @"N:\GR\data\Model\map\m45_00_00_00\sib\m001000.sib" });
        host.Models.Collisions.Add(new MSBE.Model.Collision { Name = "h001000", SibPath = "" });
        host.Models.Players.Add(new MSBE.Model.Player { Name = "c0000", SibPath = "" });
        host.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = "m001000_0000", ModelName = "m001000" });
        host.Parts.Collisions.Add(new MSBE.Part.Collision { Name = "h001000_0000", ModelName = "h001000" });
        host.Parts.Players.Add(new MSBE.Part.Player { Name = "c0000_0000", ModelName = "c0000" });
        return host;
    }

    private static void Layout()
    {
        var result = MsbPort.Convert(SyntheticDs3(), SyntheticHost(), Ds3Id, ErId);
        Expect(result.MapPieces == 1 && result.Collisions == 1 && result.Players == 2, $"counts {result.MapPieces}/{result.Collisions}/{result.Players}");
        var msb = MSBE.Read(result.Msb.Write());
        var piece = msb.Parts.MapPieces.Single();
        Expect(piece.Name == "m000100_0000" && piece.ModelName == "m000100" && piece.Position == new Vector3(1, 2, 3), "map piece fields");
        Expect(piece.EntityID == 45000100, $"map piece entity {piece.EntityID}");
        Expect(MapDrawGroups.Display(piece.Unk1).SequenceEqual(SyntheticDs3().Parts.MapPieces[0].DrawGroups), "a map piece is shown by DS3's draw groups (MapViewLists)");
        Expect(piece.isUsePartsDrawParamID == 1 && piece.PartsDrawParamID == MapDrawParams.FirstRow, "map pieces name a PartsDrawParam row");
        var collision = msb.Parts.Collisions.Single();
        Expect((int)collision.HitFilterID == 8 && collision.Rotation == new Vector3(0, 90, 0), "collision fields");
        Expect(msb.Models.MapPieces.Single().SibPath.Contains("m000100") && !msb.Models.MapPieces.Single().SibPath.Contains("m001000"),
            $"sib path {msb.Models.MapPieces.Single().SibPath}");
    }

    private static void LayoutHitFilters()
    {
        var ds3 = SyntheticDs3();
        ds3.Models.Collisions.Add(new MSB3.Model.Collision { Name = "h000105" });
        ds3.Models.Collisions.Add(new MSB3.Model.Collision { Name = "h009000" });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h000105_0000", ModelName = "h000105", HitFilterID = 24 });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h009000_0000", ModelName = "h009000", HitFilterID = 15 });
        // DS3's filter 14 (one h900001 in Irithyll and three other newer maps) is not in Elden Ring's list: left out,
        // so the layout reads back (1.0.521: it didn't, and the bonfire step failed for every map).
        ds3.Models.Collisions.Add(new MSB3.Model.Collision { Name = "h900001" });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h900001_0000", ModelName = "h900001", HitFilterID = 14 });
        var result = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        Expect(result.Msb.Parts.Collisions.All(c => c.Name != "h900001_0000"), "a filter Elden Ring never uses is left out");
        Expect(result.Notes.Any(n => n.StartsWith("hit filters: 1 DS3 collisions left out") && n.Contains("h900001_0000 (filter 14)")), "the port log names it");
        Expect(MsbPort.ErKnowsFilter(8) && MsbPort.ErKnowsFilter(24) && !MsbPort.ErKnowsFilter(14), "filters Elden Ring names");
        var filters = MSBE.Read(result.Msb.Write()).Parts.Collisions.ToDictionary(c => c.Name, c => (int)c.HitFilterID);
        Expect(filters["h000100_0000"] == 8 && filters["h000105_0000"] == 8 && filters["h009000_0000"] == 15, $"filters {string.Join(" ", filters)}");
        Expect(result.Notes.Any(n => n.StartsWith("hit filters: 1 DS3 filter-24")), "the port log counts the floor copies");
    }

    private static void LayoutStart()
    {
        var result = MsbPort.Convert(SyntheticDs3(), SyntheticHost(), Ds3Id, ErId);
        Expect(result.StartEntityId == 45000990, $"start entity {result.StartEntityId}");
        var start = result.Msb.Parts.Players.Single(p => p.EntityID == 45000990);
        Expect(start.Position == new Vector3(7, 8, 9) && start.Name == "c0000_9990", $"start {start.Name} {start.Position}");
        Expect(result.Msb.Parts.Players.Any(p => p.EntityID == 45000500), "other player point keeps its moved entity");
    }

    private static void LayoutStartClear()
    {
        var ds3 = new MSB3();
        var dancerSpot = new MSB3.Part.Player { Name = "c0000_0001", ModelName = "c0000", EntityID = 3000974, Position = new Vector3(27.65f, -9.84f, 158.02f) };
        var bonfire = new MSB3.Part.Player { Name = "c0000_0002", ModelName = "c0000", EntityID = 3000970, Position = new Vector3(-16.68f, 41.23f, -13.09f) };
        ds3.Parts.Players.Add(new MSB3.Part.Player { Name = "c0000_0000", ModelName = "c0000", EntityID = -1 });
        ds3.Parts.Players.Add(dancerSpot);
        ds3.Parts.Players.Add(bonfire);
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5270_0001", ModelName = "c5270", MapStudioLayer = 0xFFFFFFFF, Position = dancerSpot.Position + new Vector3(0.5f, 0, 0) });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1100_0000", ModelName = "c1100", MapStudioLayer = 0xFFFFFFFF, Position = bonfire.Position + new Vector3(18, 0, 0) });
        // People and DS3's talk dummy beside a point don't make it a fight.
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1000_0004", ModelName = "c1000", MapStudioLayer = 0xFFFFFFFF, TalkID = 300003, Position = bonfire.Position });
        var m30 = MapId.Parse("m30_00_00_00");
        Expect(MsbPort.ChooseStart(ds3, m30) == bonfire, $"start {MsbPort.ChooseStart(ds3, m30)?.Name}, expected the bonfire point, not the Dancer's");
        Expect(MsbPort.Guarded(ds3, dancerSpot) && !MsbPort.Guarded(ds3, bonfire), "guarded points");
        // A point numbered outside the map's own range (Filianore's Rest: entity 1 at the floorless map origin) is
        // passed over for one the map's scripts use.
        var rest = new MSB3();
        var origin = new MSB3.Part.Player { Name = "c0000_0000", ModelName = "c0000", EntityID = 1, Position = new Vector3(0, 500, 0) };
        var arena = new MSB3.Part.Player { Name = "c0000_0002", ModelName = "c0000", EntityID = 5110970, Position = new Vector3(263.5f, 476.2f, -37.9f) };
        rest.Parts.Players.Add(origin);
        rest.Parts.Players.Add(arena);
        var m51 = MapId.Parse("m51_01_00_00");
        Expect(MsbPort.ChooseStart(rest, m51) == arena, $"start {MsbPort.ChooseStart(rest, m51)?.Name}, expected the map's own point, not entity 1");
        rest.Parts.Players.Remove(arena);
        Expect(MsbPort.ChooseStart(rest, m51) == origin, "a map with no point of its own keeps the first numbered one");
        // Every point guarded: the old choice stands.
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1100_0001", ModelName = "c1100", MapStudioLayer = 0xFFFFFFFF, Position = bonfire.Position });
        Expect(MsbPort.ChooseStart(ds3, m30) == dancerSpot, "with every point guarded the first with an entity is used");

        // The Dreg Heap (1.0.851): the first point with an entity stands inside the Demon Prince fight's start box.
        var dreg = new MSB3();
        var bossFloor = new MSB3.Part.Player { Name = "c0000_0001", ModelName = "c0000", EntityID = 5000970, Position = new Vector3(176.75f, -325.02f, 65.52f) };
        var top = new MSB3.Part.Player { Name = "c0000_0002", ModelName = "c0000", EntityID = 5000971, Position = new Vector3(64f, 214.6f, 257f) };
        dreg.Parts.Players.Add(bossFloor);
        dreg.Parts.Players.Add(top);
        dreg.Regions.Add(new MSB3.Region.Other { Name = "fight start", EntityID = 5002800, Position = new Vector3(146.61f, -326.22f, 51.8f), Shape = new MSB.Shape.Box(180, 180, 5) });
        var script = new EMEVD();
        var start = new EMEVD.Event(15005810);
        start.Instructions.Add(new EMEVD.Instruction(3, 3, [(sbyte)1, (byte)1, (short)0, 10000, 5002800, 1]));
        start.Instructions.Add(new EMEVD.Instruction(2003, 11, [(byte)1, (byte)0, (short)0, 5000801, 0, 905020]));
        script.Events.Add(start);
        var calls = new EMEVD.Event(0);
        calls.Instructions.Add(new EMEVD.Instruction(2000, 6, [BossArenas.Ds3BossFight, 13000800, 3001800, 3002800, 13005800, 3000800, 0, 3002801, 0]));
        script.Events.Add(calls);
        var m50 = MapId.Parse("m50_00_00_00");
        var areas = MsbPort.FightAreas(script);
        Expect(areas.SetEquals([5002800, 3002800, 3002801]), $"fight areas: a boss-bar event's player area and 20005800's arena/first-encounter areas ({string.Join(",", areas)})");
        Expect(MsbPort.ChooseStart(dreg, m50) == bossFloor && MsbPort.ChooseStart(dreg, m50, areas) == top,
            "a start point inside a boss fight's start area is passed over");
        Expect(!MsbPort.Inside(dreg.Regions.GetEntries()[0], top.Position) && MsbPort.Inside(dreg.Regions.GetEntries()[0], bossFloor.Position), "box holds points above its base only within its height");
    }

    private static void LayoutGroups()
    {
        // A piece's DS3 DrawGroups land in the list Elden Ring shows it by and the one it stays loaded by (Smithbox's MSBE
        // decoding, MapDrawGroups); the alternate lists are copies and their masks keep every bit, so a swap or a merge
        // changes nothing. A piece without groups has no masks. Until the view list step has run, every floor shows all.
        var ds3 = SyntheticDs3();
        ds3.Parts.MapPieces[0].DrawGroups[3] = 0x40;
        for (int w = 0; w < 8; w++)
            if (w != 3)
                ds3.Parts.MapPieces[0].DrawGroups[w] = 0;
        var all = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId).Msb;
        var a = all.Parts.MapPieces.Single().Unk1;
        uint[] groups = [0, 0, 0, 0x40, 0, 0, 0, 0];
        Expect(a.DisplayGroups.SequenceEqual(groups) && a.DrawGroups.SequenceEqual(groups) && a.Condition2 == 1
               && a.CollisionMask.SequenceEqual([.. Enumerable.Repeat(0xFFFFFFFF, 8), .. groups, .. groups, .. Enumerable.Repeat(0xFFFFFFFF, 8)]), "a piece's groups, in all six lists");
        Array.Clear(ds3.Parts.MapPieces[0].DrawGroups);
        a = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId).Msb.Parts.MapPieces.Single().Unk1;
        Expect(a.DisplayGroups.Concat(a.DrawGroups).Concat(a.CollisionMask).All(g => g == 0) && a.Condition2 == 0, "a piece without groups carries no masks");
        Expect(all.Parts.Collisions.Single().Unk1.CollisionMask.All(g => g == 0xFFFFFFFF), "collisions show everything");
        Expect(all.Parts.Players.All(pl => pl.Unk1.CollisionMask.All(g => g == 0xFFFFFFFF)), "player points drawn from everywhere");
    }

    private static EMEVD SyntheticCommon()
    {
        var common = new EMEVD(EMEVD.Game.Sekiro);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, 1234u, 0u));
        common.Events.Add(constructor);
        return common;
    }

    private static readonly RunEvents.ReturnPoint Back = new(MapId.Parse("m11_10_00_00"), 11102020);

    private static void RunEventLayout()
    {
        var common = SyntheticCommon();
        RunEvents.AddTo(common, ErId, 45000990, Back);
        common = EMEVD.Read(common.Write());
        var start = common.Events.Single(e => e.ID == RunEvents.StartEventId);
        Expect(start.Instructions.Count == 6, $"start has {start.Instructions.Count} instructions");
        var wait = start.Instructions[0];
        Expect(wait.Bank == 1003 && wait.ID == 0 && wait.ArgData.Length == 8 && wait.ArgData[0] == 1
               && BitConverter.ToUInt32(wait.ArgData, 4) == RunEvents.StartDs3Request, "WaitForEventFlag layout (u8 state, u8 type, u32 flag)");
        var clear = start.Instructions[1];
        Expect(clear.Bank == 2003 && clear.ID == 66 && BitConverter.ToUInt32(clear.ArgData, 4) == RunEvents.StartDs3Request
               && clear.ArgData[8] == 0, "SetEventFlag layout (u8 type, u32 flag, u8 state)");
        var warp = start.Instructions[3];
        Expect(warp.Bank == 2003 && warp.ID == 14 && warp.ArgData[0] == 45 && warp.ArgData[1] == 0
               && BitConverter.ToUInt32(warp.ArgData, 4) == 45000990 && BitConverter.ToInt32(warp.ArgData, 8) == 0,
            "WarpPlayer layout (4 x u8 map, u32 entity, s32 popup)");
        var end = start.Instructions[5];
        Expect(end.Bank == 1000 && end.ID == 4 && end.ArgData[0] == 1, "EndUnconditionally(Restart)");
        Expect(start.Instructions.All(i => i.Layer is null), "no instruction may carry a layer mask");
        var leave = common.Events.Single(e => e.ID == RunEvents.LeaveEventId);
        Expect(leave.Instructions[3] is { Bank: 2003, ID: 66 } && BitConverter.ToUInt32(leave.Instructions[3].ArgData, 4) == RunEvents.ReturnRespawnPending
               && leave.Instructions[3].ArgData[8] == 1, "leave marks the respawn point to move before its warp");
        Expect(leave.Instructions[4].ArgData[0] == 11 && leave.Instructions[4].ArgData[1] == 10
               && BitConverter.ToUInt32(leave.Instructions[4].ArgData, 4) == 11102020, "leave warps to the return point");
        // Return to the Lands Between: after the load into the return map, the respawn point moves to the return point,
        // so a death in Elden Ring no longer sends the player back to the last DS3 bonfire.
        var returned = common.Events.Single(e => e.ID == RunEvents.ReturnRespawnEventId);
        Expect(returned.Instructions[0] is { Bank: 1003, ID: 0 } && BitConverter.ToUInt32(returned.Instructions[0].ArgData, 4) == RunEvents.ReturnRespawnPending,
            "return respawn waits for the pending flag");
        Expect(returned.Instructions[1] is { Bank: 3, ID: 30 } && returned.Instructions[1].ArgData[1] == 11 && returned.Instructions[1].ArgData[2] == 10
               && returned.Instructions[2] is { Bank: 3, ID: 8 } && returned.Instructions[2].ArgData[2] == 11, "return respawn waits for the return map");
        var setRespawn = returned.Instructions.FindIndex(i => i is { Bank: 2003, ID: 23 });
        Expect(setRespawn > 2 && BitConverter.ToUInt32(returned.Instructions[setRespawn].ArgData, 0) == 11102020
               && returned.Instructions.Skip(setRespawn + 1).Any(i => i is { Bank: 2003, ID: 66 } && BitConverter.ToUInt32(i.ArgData, 4) == RunEvents.ReturnRespawnPending && i.ArgData[8] == 0),
            "return respawn sets the respawn point to the return point, then clears the flag");
        Expect(!returned.Instructions.Any(i => i is { Bank: 2003, ID: 14 }), "return respawn doesn't warp");
        var inits = common.Events.Single(e => e.ID == 0).Instructions.Where(i => i.Bank == 2000 && i.ID == 0).ToList();
        Expect(inits.Count == 4 && inits.Any(i => BitConverter.ToUInt32(i.ArgData, 4) == 1234), "constructor keeps its own events and starts ours");
    }

    private static void RunEventsIdempotent()
    {
        var common = SyntheticCommon();
        RunEvents.AddTo(common, ErId, 45000990, Back);
        RunEvents.AddTo(common, ErId, 45000990, Back);
        Expect(common.Events.Count(e => e.ID == RunEvents.StartEventId) == 1, "start event duplicated");
        Expect(common.Events.Single(e => e.ID == 0).Instructions.Count == 4, "constructor inits duplicated");
        Expect(common.Events.Count(e => e.ID == RunEvents.ReturnRespawnEventId) == 1, "return respawn event duplicated");
    }

    private static void ReturnPoint()
    {
        EMEVD Script(params (byte Area, byte Block, uint Entity)[] warps)
        {
            var s = new EMEVD(EMEVD.Game.Sekiro);
            var e = new EMEVD.Event(100, EMEVD.Event.RestBehaviorType.Default);
            foreach (var (area, block, entity) in warps)
                e.Instructions.Add(RunEvents.Make(2003, 14, area, block, (byte)0, (byte)0, entity, -1));
            s.Events.Add(e);
            return s;
        }
        var point = RunEvents.FindReturnPoint([Script((0, 0, 0), (60, 42, 1042360000)), Script((11, 10, 11102020))]);
        Expect(point?.Map.Area == 11 && point.EntityId == 11102020, $"return point {point}");
        var fallback = RunEvents.FindReturnPoint([Script((60, 42, 1042360000))]);
        Expect(fallback?.EntityId == 1042360000, "fallback to any warp");
    }

    private static void Names()
    {
        Expect(MapCollisions.ModelNumberOf("h40_00_00_00_000100.hkx.dcx") == "000100", "collision model number");
        // A bundle of build cache entries (one enemy's animations) reads back what was packed, and a file that is cut
        // short or of another version reads as no bundle, so its entries are looked up one by one instead.
        var bundleEntries = new Dictionary<string, byte[]>
        {
            [new string('A', 64)] = [1, 2, 3],
            [new string('0', 63) + "1"] = [],
            ["FF" + new string('7', 62)] = Enumerable.Range(0, 70_000).Select(i => (byte)i).ToArray(),
        };
        // Whole output files from the build cache (GetOrMakeFiles, the area texture binders): made once, then linked with
        // the step's report; a file changed through the mod folder's copy (one file with the entry's) is never read back,
        // and a group keeps only its newest entry.
        var filesDir = Path.Combine(Path.GetTempPath(), $"darksign-cache-files-{Environment.ProcessId}");
        try
        {
            var cacheDir = Path.Combine(filesDir, "cache");
            var outA = Path.Combine(filesDir, "mod", "a.bin");
            var outB = Path.Combine(filesDir, "mod", "b.bin");
            var bigB = Enumerable.Range(0, 100_000).Select(i => (byte)i).ToArray();
            int makes = 0;
            string Make(IReadOnlyList<string> files)
            {
                makes++;
                File.WriteAllBytes(files[0], [1, 2, 3]);
                File.WriteAllBytes(files[1], bigB);
                return "made\n  second line";
            }
            string Run(string hex)
            {
                foreach (var f in new[] { outA, outB })
                    if (File.Exists(f))
                        File.Delete(f);
                return BuildCache.GetOrMakeFilesAt(cacheDir, "files-check", "m45", hex, [outA, outB], Make);
            }
            bool Outputs() => File.ReadAllBytes(outA).SequenceEqual(new byte[] { 1, 2, 3 }) && File.ReadAllBytes(outB).SequenceEqual(bigB);
            var first = Run("AA");
            var second = Run("AA");
            Expect(makes == 1 && first == "made\n  second line" && second == first && Outputs(),
                "build cache files: made once, then read back with the step's report");
            File.WriteAllBytes(outA, [9, 9, 9]);
            var third = Run("AA");
            Expect(third == first && Outputs() && File.ReadAllBytes(Path.Combine(cacheDir, "files-check", "m45-AA", "a.bin")).SequenceEqual(new byte[] { 1, 2, 3 }),
                "build cache files: a file written through the mod folder's link is made again, never read back");
            Run("BB");
            Expect(Directory.GetDirectories(Path.Combine(cacheDir, "files-check"), "m45-*").Select(Path.GetFileName).SequenceEqual(["m45-BB"]) && Outputs(),
                "build cache files: a group keeps only its newest entry");
            // A step that leaves one of its files out: the mod folder has none either, not an earlier build's.
            string First(string hex) => BuildCache.GetOrMakeFilesAt(cacheDir, "files-check", "m45", hex, [outA, outB], files =>
            {
                makes++;
                File.WriteAllBytes(files[0], [4, 5]);
                return "one file";
            });
            makes = 0;
            Expect(First("CC") == "one file" && File.ReadAllBytes(outA).SequenceEqual(new byte[] { 4, 5 }) && !File.Exists(outB), "build cache files: a file the step left out isn't there");
            File.WriteAllBytes(outB, bigB);
            Expect(First("CC") == "one file" && makes == 1 && File.ReadAllBytes(outA).SequenceEqual(new byte[] { 4, 5 }) && !File.Exists(outB),
                "build cache files: read back, the file left out is taken away");
        }
        finally
        {
            try { Directory.Delete(filesDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        var bundleFile = BuildCache.Bundle.Pack(bundleEntries);
        var bundleBack = BuildCache.Bundle.Unpack(bundleFile);
        Expect(bundleBack is not null && bundleBack.Count == 3 && bundleEntries.All(e => bundleBack.TryGetValue(e.Key, out var v) && v.SequenceEqual(e.Value)),
            "build cache bundle round trip");
        Expect(BuildCache.Bundle.Unpack(bundleFile[..^1]) is null && BuildCache.Bundle.Unpack([2, .. bundleFile[1..]]) is null
               && BuildCache.Bundle.Unpack([.. bundleFile, 0]) is null, "a cut short, longer or other-version bundle is not read");
        // A converted collision file kept in the build cache comes back as it was put in; the compression it was
        // packed with is part of its key.
        var packedFile = new byte[] { 0x44, 0x43, 0x58, 0, 1, 2, 3 };
        var back = MapCollisions.UnpackResult(MapCollisions.PackResult(packedFile, 123456, 9_876_543_210));
        Expect(back.Packed.SequenceEqual(packedFile) && back.Triangles == 123456 && back.Written == 9_876_543_210, "collision cache entry round trip");
        ArchiveReads();
        Expect(DcxPack.KeyText(new DCX.DcxKrakCompressionInfo(6)) != DcxPack.KeyText(new DCX.DcxKrakCompressionInfo(9))
               && DcxPack.KeyText(new DCX.DcxKrakCompressionInfo(6)) != DcxPack.KeyText(new DCX.DcxZstdCompressionInfo(6)), "compression key text tells levels and types apart");
        Expect(MapPorter.ModelNumber("h000100") == "000100" && MapPorter.ModelNumber("m000100") == "000100", "msb model number");
        Expect(MapTextures.TextureNameOf(@"N:\x\m40_00_wall_a.tpf.dcx") == "m40_00_wall_a", "texture name");
        // Textures borrowed from a character or an object: looked up in that character's or object's binders.
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "/chr/c1399.chrbnd.dcx", "/chr/c1399.texbnd.dcx", "/chr/c1399_l.texbnd.dcx", "/obj/o459050.objbnd.dcx", "/obj/o002410.objbnd.dcx", "/obj/o309100.objbnd.dcx" };
        string Sources(string name) => string.Join(" ", MapTextures.BorrowSources(name, files.Contains, files));
        Expect(Sources("c1399_a") == "/chr/c1399.texbnd.dcx /chr/c1399.chrbnd.dcx", $"a character's texture: {Sources("c1399_a")}");
        Expect(Sources("c1390_knife_a") == "", "a character with no binders gives nothing");
        Expect(Sources("o459050_bowl_a") == "/obj/o459050.objbnd.dcx" && Sources("o2410_a") == "/obj/o002410.objbnd.dcx", "an object's texture, short numbers padded");
        Expect(Sources("m30_00_o309100_roof_section_01_a") == "/obj/o309100.objbnd.dcx", "an area-prefixed object texture");
        Expect(Sources("m45_00_wall_a") == "" && Sources("SYSTEX_DummyNormal") == "", "map and system textures borrow nothing");
        Expect(MapPorter.ModParts("/map/m45/x.tpfbhd").SequenceEqual(["map", "m45", "x.tpfbhd"]), "mod parts");
    }

    /// <summary>
    /// The archive reader's lock-free read of one file (GameArchives.ReadEntry) gives what SoulsFormats' own
    /// BHD5.FileHeader.ReadFile gives: the same bytes at the same offset, the same encrypted ranges decrypted, a file
    /// that runs past the end of the .bdt zero-filled; and reads from many threads at once all come back right.
    /// </summary>
    private static void ArchiveReads()
    {
        var random = new Random(1074);
        var plain = new byte[300_000];
        random.NextBytes(plain);
        var key = new BHD5.AESKey { Key = new byte[16] };
        random.NextBytes(key.Key);
        key.Ranges = [new(0x100, 0x500), new(-1, -1), new(0x2000, 0x2000), new(0x8000, 0x10000)];
        // The .bdt: the file at offset 0x3000, its encrypted ranges encrypted as the game's are (AES-128 ECB, no padding).
        var stored = (byte[])plain.Clone();
        using (var aes = System.Security.Cryptography.Aes.Create())
        {
            aes.Key = key.Key;
            foreach (var r in key.Ranges.Where(r => r.StartOffset >= 0 && r.EndOffset > r.StartOffset))
                aes.EncryptEcb(plain.AsSpan((int)r.StartOffset, (int)(r.EndOffset - r.StartOffset)), System.Security.Cryptography.PaddingMode.None)
                    .CopyTo(stored, (int)r.StartOffset);
        }
        var path = Path.Combine(Path.GetTempPath(), $"darksign-archive-check-{Environment.ProcessId}.bdt");
        try
        {
            File.WriteAllBytes(path, [.. new byte[0x3000], .. stored]);
            var headers = new[]
            {
                new BHD5.FileHeader { FileOffset = 0x3000, PaddedFileSize = stored.Length, AESKey = key },
                new BHD5.FileHeader { FileOffset = 0x3000 + 0x100, PaddedFileSize = 0x900 },
                new BHD5.FileHeader { FileOffset = 0x3000 + stored.Length - 100, PaddedFileSize = 400 },
            };
            using var stream = File.OpenRead(path);
            var expected = headers.Select(h => h.ReadFile(stream)).ToArray();
            Expect(expected[0].SequenceEqual(plain), "archive check: SoulsFormats decrypts the test file back to its plain bytes");
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
            for (int i = 0; i < headers.Length; i++)
                Expect(GameArchives.ReadEntry(handle, headers[i]).SequenceEqual(expected[i]), $"archive read {i}: the same bytes as BHD5.FileHeader.ReadFile");
            var wrong = 0;
            Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
            {
                if (!GameArchives.ReadEntry(handle, headers[i % headers.Length]).SequenceEqual(expected[i % headers.Length]))
                    Interlocked.Increment(ref wrong);
            });
            Expect(wrong == 0, $"archive reads from 16 threads at once: {wrong} of 64 wrong");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static FLVER2 SyntheticFlver(int version, string mtd, params (string Param, string Path)[] textures)
    {
        var flver = new FLVER2();
        flver.Header.Version = version;
        flver.Header.Unicode = true;
        flver.Header.BoundingBoxMin = new Vector3(0, 0, 0);
        flver.Header.BoundingBoxMax = new Vector3(10, 1, 10);
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        var material = new FLVER2.Material("mat", mtd, 0) { GXIndex = 0 };
        foreach (var (param, path) in textures)
            material.Textures.Add(new FLVER2.Texture(param, path, Vector2.One, 0, 0, 0, 0, 0));
        flver.Materials.Add(material);
        var gx = new FLVER2.GXList();
        gx.Add(new FLVER2.GXItem { ID = "GXMD", Unk04 = 162, Data = new byte[4] });
        flver.GXLists.Add(gx);
        // Elden Ring: the layout of the colosseum's map piece (m45_00_00_00_009999). DS3: two tangents, float UVs.
        bool er = version >= 0x2001A;
        var layout = er
            ? new FLVER2.BufferLayout
            {
                new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
                new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV),
            }
            : new FLVER2.BufferLayout
            {
                new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Tangent),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Tangent, 1),
                new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV),
            };
        flver.BufferLayouts.Add(layout);
        var mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0 };
        foreach (var p in new[] { new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(0, 0, 10) })
        {
            var v = new FLVER.Vertex();
            v.Positions.Add(p);
            v.Normals.Add(Vector3.UnitY);
            v.NormalWs.Add(127);
            v.Tangents.Add(new Vector4(1, 0, 0, 1));
            if (er)
                v.Colors.Add(new FLVER.VertexColor(1f, 1f, 1f, 1f));
            else
                v.Tangents.Add(new Vector4(1, 0, 0, 1));
            v.UVs.Add(new Vector3(p.X / 10, p.Z / 10, 0));
            mesh.Vertices.Add(v);
        }
        mesh.VertexBuffers.Add(new FLVER2.VertexBuffer(0));
        mesh.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, true, 0, [0, 1, 2]));
        flver.Meshes.Add(mesh);
        if (version >= 0x20017)
            flver.Skeletons = new FLVER2.SkeletonSet
            {
                BaseSkeleton = [new FLVER2.SkeletonSet.Bone(0) { ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 }],
                AllSkeletons = [new FLVER2.SkeletonSet.Bone(0) { ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 }],
            };
        return FLVER2.Read(flver.Write());
    }

    private static MATBIN SyntheticMatbin(string name)
    {
        var matbin = new MATBIN { ShaderPath = @"N:\GR\data\Material\mtd\M[ARSN].spx", SourcePath = $@"N:\GR\data\Material\matxml\{name}.matxml" };
        matbin.Samplers.Add(new MATBIN.Sampler { Type = "C_DetailBlend__snp_Texture2D_0_AlbedoMap_0", Path = @"N:\GR\data\Model\map\m45\tex\m45_00_wall_a.tif" });
        matbin.Samplers.Add(new MATBIN.Sampler { Type = "C_DetailBlend__snp_Texture2D_1_NormalMap_0", Path = @"N:\GR\data\Model\map\m45\tex\m45_00_wall_n.tif" });
        matbin.Samplers.Add(new MATBIN.Sampler { Type = "C_DetailBlend__snp_Texture2D_2_MetallicMap_0", Path = @"N:\GR\data\Model\map\m45\tex\m45_00_wall_m.tif" });
        return MATBIN.Read(matbin.Write());
    }

    private static void ModelEndToEnd()
    {
        const string Template = "M_test_opaque";
        var host = SyntheticFlver(0x2001A, $@"N:\GR\data\Material\matxml\{Template}.matxml");
        var matbins = new Dictionary<string, BinderFile>
        {
            [Template] = new(Binder.FileFlags.Flag1, 0, $@"N:\GR\data\INTERROOT_win64\material\matbin\Map_m45\{Template}.matbin", SyntheticMatbin(Template).Write()),
        };
        // A terrain blend material first (most of Elden Ring's legacy dungeon pieces): skipped for the plain one.
        var blend = SyntheticFlver(0x2001A, @"N:\GR\data\Material\mtd\Map_m10_00\matxml\m10_00_027.matxml");
        var blendMatbin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\M[AMSN_V][Mb2][Ov_N].spx", SourcePath = @"N:\GR\data\Material\mtd\Map_m10_00\matxml\m10_00_027.matxml" };
        blendMatbin.Samplers.Add(new MATBIN.Sampler { Type = "M_AMSN_V_Mb2_Ov_N__snp_Texture2D_2_GSBlendMap_AlbedoMap_1", Path = @"N:\GR\data\Asset\Environment\texture\AET210\AET210_030_a.tif" });
        blendMatbin.Samplers.Add(new MATBIN.Sampler { Type = "M_AMSN_V_Mb2_Ov_N__snp_Texture2D_5_GSBlendMap_NormalMap_0", Path = @"N:\GR\data\Asset\Environment\texture\AET210\AET210_896_n.tif" });
        matbins["m10_00_027"] = new(Binder.FileFlags.Flag1, 1, @"N:\GR\data\INTERROOT_win64\material\matbin\Map_m10_00\matxml\m10_00_027.matbin", MATBIN.Read(blendMatbin.Write()).Write());
        Expect(MapModelPort.Classify(MATBIN.Read(matbins["m10_00_027"].Bytes)) is null, "a terrain blend material is not a template");
        var port = MapModelPort.Create([blend, host], matbins, blend);
        Expect(port.TemplateSummary.Contains(Template) && !port.TemplateSummary.Contains("m10_00_027"), $"templates {port.TemplateSummary}");
        var ds3Flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd",
            ("g_DiffuseTexture", @"N:\FDP\data\Model\map\m40\tex\m40_00_stone_a.tga"),
            ("g_BumpmapTexture", @"N:\FDP\data\Model\map\m40\tex\m40_00_stone_n.tga"));
        // DS3 map pieces point meshes at nodes the file doesn't hold (a Maya node index) and carry NormalW 127;
        // Elden Ring map pieces sit on node 0 with NormalW 0 (JortPob).
        ds3Flver.Meshes[0].NodeIndex = 3;
        ds3Flver.Meshes[0].BoneIndices = [3];
        ds3Flver = FLVER2.Read(ds3Flver.Write());
        Expect(ds3Flver.Meshes[0].NodeIndex == 3 && ds3Flver.Meshes[0].Vertices.All(v => v.NormalW == 127), "DS3 test model keeps its bad node index");
        var ds3Bnd = new BND4();
        ds3Bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\FDP\data\Model\map\m40_00_00_00\sib\m40_00_00_00_000100.flver", ds3Flver.Write()));
        var hostBnd = new BND4();
        hostBnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\GR\data\Model\map\m45_00_00_00\m45_00_00_00_001000\sib\m45_00_00_00_001000.flver", host.Write()));

        var binder = BND4.Read(port.ConvertBinder(ds3Bnd, hostBnd, Ds3Id, ErId, "000100").Write());
        var file = binder.Files.Single();
        Expect(ItemText.Leaf(file.Name) == "m45_00_00_00_000100.flver" && file.Name.Contains(@"m45_00_00_00_000100\sib"), $"binder entry {file.Name}");
        var flver = FLVER2.Read(file.Bytes);
        var issues = MapValidate.CheckFlver(flver).ToList();
        Expect(issues.Count == 0, string.Join("; ", issues));
        // The map check reads the binder into records it keeps in the build cache: the same findings as reading the
        // FLVER itself, and a record comes back from its bytes as it was written.
        var pieces = MapValidate.ReadPieceBinder(binder.Write(), null);
        Expect(pieces.Count == 1 && pieces[0].Name == file.Name && pieces[0].Issues.Count == 0
               && pieces[0].DrawIssues.SequenceEqual(MapValidate.CheckFlverDraw(flver))
               && pieces[0].Mtds.SequenceEqual(flver.Materials.Select(m => m.MTD)), "map check piece record of the converted binder");
        var records = new List<MapValidate.PieceFlver> { pieces[0], new("m45_00_00_00_000101\u00e9.flver", ["mesh 0 uses node 3 of 1"], ["", "mesh 1 x"], []) };
        var back = MapValidate.UnpackPieceBinder(MapValidate.PackPieceBinder(records));
        Expect(back.Count == 2 && back.Zip(records).All(p => p.First.Name == p.Second.Name && p.First.Issues.SequenceEqual(p.Second.Issues)
               && p.First.DrawIssues.SequenceEqual(p.Second.DrawIssues) && p.First.Mtds.SequenceEqual(p.Second.Mtds)), "map check cache record round trip");
        Expect(flver.Header.Version == 0x2001A, $"FLVER version {flver.Header.Version:X}");
        Expect(flver.Header.BoundingBoxMax == new Vector3(10, 1, 10), "bounding box from DS3");
        Expect(host.Header.BoundingBoxMax == new Vector3(10, 1, 10) && !ReferenceEquals(host.Header, flver.Header), "template header must not be shared");
        var material = flver.Materials.Single();
        Expect(material.Name.StartsWith("DKS_40_00_00_00_") && ModelPort.MatbinName(material.MTD) == material.Name, $"material {material.Name} / {material.MTD}");
        Expect(flver.Meshes[0].Vertices.All(v => v.Tangents.Count == 1 && v.Colors.Count == 1), "one tangent and a vertex color per vertex");
        Expect(flver.Meshes[0].NodeIndex == 0 && flver.Meshes[0].BoneIndices.Count == 0 && flver.Nodes.Count == 1, "every mesh on the root node, no per-mesh bone list");
        Expect(flver.Meshes[0].Vertices.All(v => v.NormalWs.All(w => w == 0)), "NormalW 0 on a static mesh, as JortPob writes it");
        var noNodes = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd");
        noNodes.Nodes.Clear();
        MapModelPort.MakeStatic(noNodes);
        Expect(noNodes.Nodes.Count == 1 && noNodes.Meshes[0].NodeIndex == 0, "a model without nodes gets a root");
        Expect(port.Textures.SetEquals(["m40_00_stone_a", "m40_00_stone_n"]), $"textures {string.Join(",", port.Textures)}");

        var newMatbin = port.MatbinFiles(100).Single();
        Expect(Path.GetFileNameWithoutExtension(ItemText.Leaf(newMatbin.Name)) == material.Name, $"matbin file {newMatbin.Name}");
        var samplers = MATBIN.Read(newMatbin.Bytes).Samplers.Select(s => s.Path).ToList();
        Expect(samplers.SequenceEqual(["m40_00_stone_a", "m40_00_stone_n", MapModelPort.BlackMetallic]), $"samplers {string.Join(",", samplers)} (bare texture names)");
        Expect(port.Fresh().Textures.Count == 0 && port.Fresh().TemplateSummary == port.TemplateSummary, "a fresh port keeps the templates, not the materials");

        // map-diag colours reads a texture's channels (a flat 128 grey DXT1 block reads about 128 in each colour channel; 565 rounding gives 132 130 132).
        var flat = MapDiag.Measure(ModelPort.FlatNormalDds());
        Expect(flat is not null && Math.Abs(flat.Mean[0] - 128) < 6 && Math.Abs(flat.Mean[2] - 128) < 6 && flat.Spread[0] < 1, $"map-diag channel figures of a flat texture ({(flat is null ? "unread" : string.Join(" ", flat.Mean))})");

        // Environment light: one-colour BC7 and BC6H blocks decode to the colour asked for (MapEnvironment).
        var (bc7, _, _) = WeaponTextures.Decode(MapEnvironment.TestDds(MapEnvironment.DxgiBc7, MapEnvironment.Bc7Block(201, 201, 201, 140)));
        Expect(bc7.Length == 16 && bc7.All(c => c.r == 201 && c.g == 201 && c.b == 201 && c.a == 141), $"BC7 one-colour block ({bc7[0].r} {bc7[0].g} {bc7[0].b} {bc7[0].a})");
        foreach (var grey in new[] { 0.028f, 0.137f, 1.5f })
        {
            var decoded = MapEnvironment.DecodeGrey(MapEnvironment.TestDds(MapEnvironment.DxgiBc6hUf16, MapEnvironment.Bc6hBlock(grey)));
            Expect(Math.Abs(decoded - grey) <= grey * 0.02f, $"BC6H one-colour block {grey} decodes to {decoded}");
        }
        var volume = new SoulsFormats.TPF.Texture("m45_01_00_00_GIIV0000_00_W", 102, 128,
            MapEnvironment.TestDds(MapEnvironment.DxgiBc7, MapEnvironment.Bc7Block(252, 136, 132, 200)), SoulsFormats.TPF.TPFPlatform.PC);
        var volumeLine = MapEnvironment.NeutraliseVolume(volume);
        var (neutral, _, _) = WeaponTextures.Decode(volume.Bytes);
        Expect(neutral.All(c => c.r == 252 && c.g == 252 && c.b == 252), $"a red light volume becomes grey at its brightest channel ({volumeLine})");
        var cube = new SoulsFormats.TPF.Texture("m45_01_00_00_GILM0000_00_rem", 115, 128,
            MapEnvironment.TestDds(MapEnvironment.DxgiBc6hUf16, MapEnvironment.Bc6hBlock(0.05f)), SoulsFormats.TPF.TPFPlatform.PC);
        Expect(!MapEnvironment.NeutraliseCube(cube).StartsWith('!') && Math.Abs(MapEnvironment.DecodeGrey(cube.Bytes) - 0.05f) < 0.002f, "a reflection cube stays at its brightness");
        Expect(MapEnvironment.NeutraliseVolume(cube).StartsWith('!'), "a BC6H texture is not taken for a light volume");

        // Elden Ring's sampler names, from real MATBINs.
        Expect(MapModelPort.Role("M_A__snp_Texture2D_0_AlbedoMap_0") == ("albedo", 0), "plain albedo");
        Expect(MapModelPort.Role("M_AMSN_V__Grass_snp_Texture2D_1_NormalMap_0") == ("normal", 0), "plain normal");
        Expect(MapModelPort.Role("M_AMSN_V_Mb3_Ov_N__snp_Texture2D_3_GSBlendMap_AlbedoMap_2") == ("blend", 2), "blend layer");
        Expect(MapModelPort.Role("M_Water_ocean4__snp_Texture2D_3_Mask1Map") is null, "mask");
        var assetOnly = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\M[A].spx", SourcePath = @"N:\GR\data\Material\mtd\Map_m60_00\matxml\AEG006_030_ID001.matxml" };
        assetOnly.Samplers.Add(new MATBIN.Sampler { Type = "M_A__snp_Texture2D_0_AlbedoMap_0", Path = @"N:\GR\data\Other\SysTex\SYSTEX_Dummy.tif" });
        Expect(MapModelPort.Classify(assetOnly) == "opaque", "JortPob's albedo-only asset material is an opaque template");

        // The texture binder, laid out like JortPob's.
        // (Deflate here: Kraken needs the game's own Oodle library, which the self test doesn't have.)
        var bxf = MapTextures.BuildBinder([new TPF.Texture("m40_00_stone_a", 103, 0, ModelPort.BlackBc4Dds(), TPF.TPFPlatform.PC)],
            new DCX.DcxDfltCompressionInfo(DCX.DfltCompressionPreset.DCX_DFLT_11000_44_9));
        Expect(bxf.Version == "07D7R6" && bxf.Files.Select(f => f.Name).SequenceEqual(["m40_00_stone_a.tpf.dcx", "m40_00_stone_a_l.tpf.dcx"]), "texture binder entries");
        Expect(bxf.Files.All(f => DCX.Is(f.Bytes)), "texture binder entries are DCX compressed, as their names say");
        var inner = bxf.Files.Select(f => TPF.Read(f.Bytes).Textures.Single()).ToList();
        Expect(inner[0].Name == "m40_00_stone_a" && inner[1].Name == "m40_00_stone_a_l", "the low detail entry's texture is named with _l");
        Expect(inner.All(t => t.Format == 103 && t.Bytes.AsSpan().SequenceEqual(ModelPort.BlackBc4Dds())), "texture binder TPF keeps the format and pixels");
        Expect(MapTextures.EntryCompression.Type == DCX.Type.DCX_KRAK, "the game's builds compress the entries with Kraken");
        Expect(MapTextures.CommonBinder("m45") == "/map/m45/common/m45_0000.tpfbhd", "texture binder path");
        TextureFiles();
        // A normal map with a DS3 layer height in alpha is written solid; one that is solid already is left alone.
        {
            var px = new byte[16 * 16 * 4];
            for (int i = 0; i < 16 * 16; i++) { px[i * 4] = 128; px[i * 4 + 1] = 128; px[i * 4 + 2] = 30; px[i * 4 + 3] = (byte)(i % 2 == 0 ? 90 : 200); }
            var high = WeaponTextures.Encode(px, 16, 16, BCnEncoder.Shared.CompressionFormat.Bc7, 98);
            var solid = MapTextures.OpaqueNormal(high);
            Expect(solid is not null && WeaponTextures.Decode(solid).Item1.All(c => c.a == 255), "a normal map with a height in alpha is written solid");
            Expect(solid is not null && BitConverter.ToInt32(solid, 128) == 98 && DdsMips.Read(solid)?.Mips == DdsMips.Read(high)?.Mips, "and keeps its format and mip count");
            Expect(solid is not null && MapTextures.OpaqueNormal(solid) is null, "a solid normal map is left as it is");
            Expect(MapTextures.OpaqueNormal(ModelPort.BlackBc4Dds()) is null, "a texture with no alpha is left as it is");
        }
    }

    private static void ValidateLayout()
    {
        var good = MsbPort.Convert(SyntheticDs3(), SyntheticHost(), Ds3Id, ErId).Msb;
        var report = new MapValidate.Report();
        MapValidate.CheckLayout(report, MSBE.Read(good.Write()), ErId);
        Expect(report.Fails == 0, report.ToString());

        var noStart = SyntheticDs3();
        noStart.Parts.Players.Clear();
        var bad = MsbPort.Convert(noStart, SyntheticHost(), Ds3Id, ErId).Msb;
        bad.Parts.MapPieces[0].ModelName = "m999999";
        report = new MapValidate.Report();
        MapValidate.CheckLayout(report, bad, ErId);
        Expect(report.Fails == 2, report.ToString());
    }

    private static void ValidateEvents()
    {
        var common = SyntheticCommon();
        RunEvents.AddTo(common, ErId, 45000990, Back);
        var issues = MapValidate.CheckRunEvents(EMEVD.Read(common.Write()), ErId).ToList();
        Expect(issues.Count == 0, string.Join("; ", issues));
        common.Events.RemoveAll(e => e.ID == RunEvents.LeaveEventId);
        Expect(MapValidate.CheckRunEvents(common, ErId).Any(i => i.Contains("missing")), "missing event not reported");
        var wrongHost = SyntheticCommon();
        RunEvents.AddTo(wrongHost, MapId.Parse("m45_01_00_00"), 45010990, Back);
        Expect(MapValidate.CheckRunEvents(wrongHost, ErId).Any(i => i.Contains("warps to")), "wrong warp target not reported");
    }

    private static void PerMapWarps()
    {
        var common = SyntheticCommon();
        RunEvents.Warp[] warps = [new(ErId, 45000990, 0), new(MapId.Parse("m50_00_00_00"), 50000990, 1)];
        RunEvents.AddWarps(common, warps);
        RunEvents.AddWarps(common, warps);
        common = EMEVD.Read(common.Write());
        var events = common.Events.Where(e => e.ID == RunEvents.WarpEventId(0) || e.ID == RunEvents.WarpEventId(1)).ToList();
        Expect(events.Count == 2, $"{events.Count} warp events");
        var warp = events[1].Instructions.Single(i => i.Bank == 2003 && i.ID == 14);
        Expect(warp.ArgData[0] == 50 && BitConverter.ToUInt32(warp.ArgData, 4) == 50000990 && warp.Layer is null, "second warp target");
        var wait = events[1].Instructions[0];
        Expect(BitConverter.ToUInt32(wait.ArgData, 4) == RunEvents.WarpRequestFlag(1), "waits on its own request flag");
        var inits = common.Events.Single(e => e.ID == 0).Instructions.Count(i => i.Bank == 2000 && BitConverter.ToUInt32(i.ArgData, 4) >= RunEvents.WarpEventId(0));
        Expect(inits == 2, $"{inits} constructor inits");
        Expect(RunEvents.WarpRequestFlag(0) / 10000 == RunEvents.FlagBlock / 10000 && RunEvents.WarpRequestFlag(0) % 10000 is >= 2000 and < 3000,
            "request flags must be in the block's temporary range");
    }

    private static void AutoStartRun()
    {
        var common = SyntheticCommon();
        common.Events.Add(new EMEVD.Event(RunEvents.AutoStartEventId, EMEVD.Event.RestBehaviorType.Default));
        var init = new EMEVD.Instruction(2000, 0, new byte[12]);
        BitConverter.GetBytes(RunEvents.AutoStartEventId).CopyTo(init.ArgData, 4);
        var ctor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (ctor is null)
        {
            ctor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            common.Events.Insert(0, ctor);
        }
        ctor.Instructions.Add(init);
        int Inits(EMEVD c) => c.Events.Single(e => e.ID == 0).Instructions.Count(i => i.Bank == 2000 && BitConverter.ToUInt32(i.ArgData, 4) == RunEvents.AutoStartEventId);
        Expect(Inits(common) == 1, "the older build's init is in place");
        RunEvents.AddTo(common, ErId, 45000990, Back);
        Expect(common.Events.All(e => e.ID != RunEvents.AutoStartEventId) && Inits(common) == 0, "a build without it removes it");
        Expect(MapValidate.CheckRunEvents(common, ErId).Count() == 0, "run events still valid");
    }

    // Map IDs Elden Ring 2.7.2's registry names (worldmsblist + _dlc02, read 2026-11-08) that single-player never
    // visits: the only IDs a slot may use besides the colosseums. m11_70, m11_72 and m19_70 ship a layout, map pieces,
    // collision and navmesh (archive index, 2026-11-12); the last three ship nothing.
    private static readonly HashSet<string> RegisteredUnvisited =
        ["m11_70_00_00", "m11_72_00_00", "m19_70_00_00", "m70_51_54_00", "m80_50_50_00", "m88_50_52_00"];

    private static void NewIdSlots()
    {
        var slots = MapSlots.NewIdSlots();
        Expect(slots.Select(s => s.Ds3).SequenceEqual(MapSlots.Colosseums.Select(s => s.Ds3)), "same DS3 maps");
        Expect(slots.All(s => s.Template is { Area: 45 } && s.Host != s.Er && !s.Probe), "colosseum templates, own IDs");
        Expect(slots.All(s => RegisteredUnvisited.Contains(s.Er.ToString())), "every new ID is one the game's registry names: " + string.Join(" ", slots.Select(s => s.Er)));
        Expect(slots.Select(s => s.Er).Distinct().Count() == slots.Count, "one ID each");
        Expect(MapSlots.LegacyNewIdSlots().All(s => s.Er.Area >= 50), "the legacy m50-m52 IDs stay known for cleaning");
    }

    private static void DefaultSlots()
    {
        var all = MapSlots.PaintedWorldSlots();
        var colosseums = all.Where(s => s.Ds3 != MapSlots.PaintedWorld).ToList();
        Expect(colosseums.SequenceEqual(MapSlots.Colosseums), "the colosseum slots come first and unchanged: " + string.Join(" ", all.Select(s => s.Er)));
        var painted = all.Single(s => s.Ds3 == MapSlots.PaintedWorld);
        Expect(painted.Er.ToString() == "m19_70_00_00" && painted.Template?.ToString() == "m45_00_00_00" && !painted.Probe,
            $"the Painted World takes m19_70 with the first colosseum as template: {painted.Er} {painted.Template}");
        Expect(RegisteredUnvisited.Contains(painted.Er.ToString()), "the Painted World's ID is one the registry names");
        Expect(all.All(s => !s.Probe), "no probe slots by default");
        Expect(all.Select(s => s.Er).Distinct().Count() == all.Count, "slots must not share an Elden Ring map");
        Expect(MapSlots.ForDs3(Ds3Id)?.Er == ErId, "ForDs3 must return the real slot");
        Expect(MapSlots.All.Select(s => s.Er).Distinct().Count() == MapSlots.All.Count, "slots in use must not share an Elden Ring map");

        // The rest of DS3's world: every ID a dungeon area, inside the game's arrays, no ID shared.
        var world = MapSlots.All;
        Expect(world.Count == 16, "Firelink, High Wall, Undead Settlement, the Painted World and 12 more: " + world.Count);
        Expect(world.Select(s => s.Er).Distinct().Count() == world.Count && world.Select(s => s.Ds3).Distinct().Count() == world.Count, "one slot per map");
        Expect(world.All(s => !MapRegistry.IsGridArea(s.Er)), "no open-world area numbers");
        Expect(MapSlots.WorldSlots().All(s => s.Template?.ToString() == "m45_00_00_00"), "built from the first colosseum");
        var registeredNow = RegisteredUnvisited.Concat(["m38_10_00_00", "m38_11_00_00", "m38_12_00_00"]).ToHashSet();
        var newLines = world.Where(s => s.Er.Area != 45 || s.Er.Block > 2).Count(s => !registeredNow.Contains(s.Er.ToString()));
        Expect(newLines == MapRegistry.MaxBaseDungeonLines - 90 + 1, $"six new lines fill the base list of 2.7.2 and one goes to the dlc02 list: {newLines}");
        Expect(world.Where(s => !registeredNow.Contains(s.Er.ToString())).Select(s => s.Er.Area).All(a => a is 11 or 38 or 45), "new blocks only of areas the game has");
        Expect(MapSlots.Ds3Maps.All(m => world.Any(s => s.Ds3.ToString() == m.Id)), "every DS3 map has a slot");
        // With a base list of 90 dungeon lines (as the game's) and a dlc02 list, Filianore's Rest (last) takes the dlc02 list.
        var shipped = registeredNow.Concat(MapSlots.Colosseums.Select(c => c.Er.ToString())).ToList();
        var registeredDungeon = shipped.Select(MapId.Parse).Where(m => !MapRegistry.IsGridArea(m)).ToList();
        var vanillaBaseLines = Enumerable.Range(0, 90 - registeredDungeon.Count).Select(i => new MapRegistry.Entry(new MapId(10, i, 0, 0), ""))
            .Concat(shipped.Select(id => new MapRegistry.Entry(MapId.Parse(id), ""))).ToList();
        var plan = MapRegistry.Placements(new List<List<MapRegistry.Entry>> { vanillaBaseLines, new(), new() { new(MapId.Parse("m20_00_00_00"), "") } }, world);
        Expect(plan.Refused.Count == 0, "every slot fits: " + string.Join("; ", plan.Refused.Select(r => r.Reason)));
        Expect(plan.Added.Single(a => a.List == MapRegistry.DlcListIndex).Slot.Ds3.ToString() == "m51_01_00_00", "Filianore's Rest goes to the dlc02 list");
    }

    private static void ConnectTargets()
    {
        var maps = new[] { MapId.Parse("m30_00_00_00"), MapId.Parse("m30_01_00_00"), MapId.Parse("m31_00_00_00"), MapId.Parse("m34_01_00_00") };
        Expect(MsbPort.ConnectTarget([31, 255, 255, 255], maps) == maps[2], "area only: the area's one map");
        Expect(MsbPort.ConnectTarget([30, 255, 255, 255], maps) == maps[0], "area only, several maps: block 0");
        Expect(MsbPort.ConnectTarget([34, 255, 255, 255], maps) == maps[3], "area only, one map that isn't block 0");
        Expect(MsbPort.ConnectTarget([30, 1, 0, 0], maps) == maps[1], "full number");
        Expect(MsbPort.ConnectTarget([255, 255, 255, 255], maps) is null && MsbPort.ConnectTarget([33, 255, 255, 255], maps) is null
               && MsbPort.ConnectTarget([30, 2, 0, 0], maps) is null, "no map / map not ported");

        // A layout: the connect is ported and points at the neighbour's Elden Ring slot.
        var ds3 = SyntheticDs3();
        ds3.Models.Collisions.Add(new MSB3.Model.Collision { Name = "h007100" });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h007100", ModelName = "h007100", HitFilterID = 8 });
        var connect = new MSB3.Part.ConnectCollision { Name = "h007100_0000", ModelName = "h007100", CollisionName = "h007100" };
        connect.MapID[0] = 31; connect.MapID[1] = 255; connect.MapID[2] = 255; connect.MapID[3] = 255;
        ds3.Parts.ConnectCollisions.Add(connect);
        var template = new MSBE.Part.ConnectCollision { Name = "h000000_0000", ModelName = "h000000", CollisionName = "h000000_0000" };
        var result = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId,
            [(MapId.Parse("m31_00_00_00"), MapId.Parse("m45_02_00_00")), (Ds3Id, ErId)], template);
        var ported = result.Msb.Parts.ConnectCollisions.SingleOrDefault();
        Expect(ported is not null && ported.MapID.SequenceEqual(new byte[] { 45, 2, 0, 0 }),
            $"the connect points at m45_02 ({(ported is null ? "none" : string.Join(",", ported.MapID))}; {string.Join(" | ", result.Notes.Where(n => n.StartsWith("connect")))})");
    }

    private static void MapLinkRows()
    {
        var slots = MapSlots.All;
        var connects = new Dictionary<string, MapId[]>
        {
            ["m30_00_00_00"] = [MapId.Parse("m30_01_00_00"), MapId.Parse("m31_00_00_00"), MapId.Parse("m34_01_00_00"), MapId.Parse("m40_00_00_00")],
            ["m31_00_00_00"] = [MapId.Parse("m30_00_00_00"), MapId.Parse("m33_00_00_00")],
            ["m40_00_00_00"] = [MapId.Parse("m30_00_00_00"), MapId.Parse("m41_00_00_00"), MapId.Parse("m99_00_00_00")],
        };
        var pairs = MapLinks.Pairs(slots, m => connects.GetValueOrDefault(m.ToString()) ?? []);
        Expect(pairs.Count == 6, "High Wall's four neighbours, the Settlement's Road, Firelink's Kiln; each pair once: " + pairs.Count);
        Expect(pairs.All(p => p.A.Er != p.B.Er), "no map linked to itself");
        var def = new PARAMDEF { ParamType = "WORLD_MAP_LEGACY_CONV_PARAM_ST", DataVersion = 1 };
        foreach (var (name, type) in new[] { ("srcAreaNo", PARAMDEF.DefType.u8), ("srcGridXNo", PARAMDEF.DefType.u8), ("srcGridZNo", PARAMDEF.DefType.u8),
                     ("srcPosX", PARAMDEF.DefType.f32), ("srcPosY", PARAMDEF.DefType.f32), ("srcPosZ", PARAMDEF.DefType.f32),
                     ("dstAreaNo", PARAMDEF.DefType.u8), ("dstGridXNo", PARAMDEF.DefType.u8), ("dstGridZNo", PARAMDEF.DefType.u8),
                     ("dstPosX", PARAMDEF.DefType.f32), ("dstPosY", PARAMDEF.DefType.f32), ("dstPosZ", PARAMDEF.DefType.f32), ("isBasePoint", PARAMDEF.DefType.u8) })
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        var template = new PARAM.Row(MapLinks.TemplateRow, "Subterranean Shunning-Grounds -> Leyndell", def);
        param.Rows.Add(template);
        param.Rows.Add(new PARAM.Row(MapLinks.FirstRow + 50, "stale", def));
        // Vanilla's test-map row 234 (m38_10 -> m38_11, 672 m apart) names two IDs the port fills: it goes.
        var testMaps = new PARAM.Row(234, "test maps", def);
        testMaps["srcAreaNo"].Value = (byte)38; testMaps["srcGridXNo"].Value = (byte)10; testMaps["dstAreaNo"].Value = (byte)38; testMaps["dstGridXNo"].Value = (byte)11;
        testMaps["srcPosZ"].Value = -416f; testMaps["dstPosZ"].Value = 256f;
        param.Rows.Add(testMaps);
        // A vanilla row between two maps the port doesn't use stays.
        var other = new PARAM.Row(100, "Stormveil -> Limgrave", def);
        other["srcAreaNo"].Value = (byte)10; other["dstAreaNo"].Value = (byte)60; other["dstGridXNo"].Value = (byte)39; other["dstGridZNo"].Value = (byte)39;
        param.Rows.Add(other);
        int rows = MapLinks.WriteRows(param, pairs, slots.Where(s => !s.Probe).Select(s => s.Er));
        Expect(rows == 12 && param.Rows.Count == 14, "two rows per pair, the old ones replaced: " + param.Rows.Count);
        Expect(param[234] is null && MapLinks.VanillaRowsLeftOut == 1, "vanilla's test-map row for m38_10/m38_11 is taken out");
        Expect(param[100] is not null, "a vanilla row for maps the port leaves alone stays");
        var first = param[MapLinks.FirstRow]!;
        Expect((byte)first["srcAreaNo"].Value == 45 && (byte)first["srcGridXNo"].Value == 0 && (byte)first["dstGridXNo"].Value == 1 && (byte)first["isBasePoint"].Value == 1,
            "first row: Firelink (m45_00) -> High Wall (m45_01), a base point");
        var back = param[MapLinks.FirstRow + 1]!;
        Expect((byte)back["srcGridXNo"].Value == 1 && (byte)back["dstGridXNo"].Value == 0, "and the way back");
    }
}
