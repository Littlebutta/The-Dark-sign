using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Offline checks for what the map file carries besides geometry and enemies: DS3's regions and map-file events
/// (<see cref="RegionPort"/>) and DS3's objects as Elden Ring assets (<see cref="ObjectPort"/>).
/// </summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> ObjectChecks()
    {
        yield return ("regions: DS3 script regions, spawn points and patrol points are carried with their entity IDs; emitters are left out", Regions);
        yield return ("regions: patrol routes, platoons and generators name the ported enemies and points", MapFileEvents);
        yield return ("regions: DS3 ground messages become Elden Ring Message regions at text 20000 + N, invasion spots InvasionPoints on their DS3 ground", MessagesAndInvasions);
        yield return ("ground messages: DS3's blood message text goes to 20000 + N in BloodMsg; Elden Ring's own numbers are kept, a rerun replaces ours", MessageText);
        yield return ("map effects: DS3 SFX regions (Firelink's candles) become Elden Ring SFX regions naming the converted effect", MapEffects);
        yield return ("object effects: a lit DS3 candle (ModelSfxParam row model*1000+rel) becomes an AssetModelSfxParam row and a part naming it; unlit and unconverted stay -1", ObjectEffects);
        yield return ("objects: models are numbered in name order into free asset groups", ObjectNumbers);
        yield return ("objects: of two object parts at one place that DS3 never draws together, no floor shows both", ObjectTwins);
        yield return ("objects: vertices keep their node through Half4 normals, layer copies and cut-in vertices", ObjectNodeCarry);
        yield return ("objects: a DS3 object model becomes an asset binder with its vertices in model space and its textures", ObjectModel);
        yield return ("objects: one with nothing to draw is still placed, for the prompts, items and effects that hang on it", InvisibleObject);
        yield return ("objects: every DS3 object part becomes an asset part with its entity ID, and can be taken out again", ObjectParts);
        yield return ("objects: asset rows are copies of the template row with a draw distance by size", ObjectRows);
        yield return ("fog walls: DS3's mesh-less fog objects become Elden Ring's own fog assets of the same proportions, scaled to DS3's wall, with no rows or effects of ours", FogWallObjects);
        yield return ("objects: a corpse's DS3 pose (its part's first animation) is baked into a posed copy of its skinned model", ObjectPoseBake);
        yield return ("objects: a model DS3's scripts register as a ladder (Register Ladder on its part or its entity group) is a ladder; parameterized lines are not followed", ScriptLadderModels);
        yield return ("objects: a model a DS3 script animates, in a map line or through a common event it is passed to (kick-down ladders, common_func 20005640), is known", ScriptAnimatedModels);
        yield return ("illusory walls: a model a DS3 script waits to be struck is known, moves (its script fades it out), is solid and has Elden Ring's walls' hit points", IllusoryWalls);
        yield return ("objects: an animation's fades, switches and slot effects are carried over, what the programs read differently is left out", ObjectAnimEvents);
        yield return ("script poses: a pose a script asks of a posed part (a cut bridge's fall) gets a copy, a group, an event that swaps it in, and constructor lines that hide it", ScriptPoseSwaps);
        yield return ("object behaviour: a burning chair, a standing wall, a candlestick and a far copy get DS3's fire, dust, noise, floor, camera and path settings, and what wasn't ported is named", ObjectBehaviour);
        yield return ("breakables: an object that breaks in pieces gets DS3's hit points and defence and can break; its pieces are found by binder ID (201/301) and fall freely", ObjectBreakRows);
        yield return ("objects: a param def that differs from the game's only in its data version number still applies (1.0.326 lost every object to it)", DefVersionFit);
    }

    private static MSB3 Ds3WithRegions()
    {
        var ds3 = SyntheticDs3();
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c1240" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0000", ModelName = "c1240", EntityID = 4000100, NPCParamID = 124000, WalkRouteName = "route A", CollisionName = "h000100_0000" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0001", ModelName = "c1240", EntityID = 4000101, NPCParamID = 124000, CollisionName = "h000100_0000", PointMoveType = RegionPort.WalkAround });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "boss room", EntityID = 4002800, Position = new Vector3(5, 6, 7), Rotation = new Vector3(0, 45, 0), Shape = new MSB.Shape.Box { Width = 10, Depth = 20, Height = 5 } });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "boss room", EntityID = 4002801, Shape = new MSB.Shape.Sphere { Radius = 3 } });
        ds3.Regions.WarpPoints.Add(new MSB3.Region.WarpPoint { Name = "arrival", EntityID = 4002990 });
        ds3.Regions.SpawnPoints.Add(new MSB3.Region.SpawnPoint { Name = "spawn 1" });
        ds3.Regions.PatrolRoutes.Add(new MSB3.Region.PatrolRoute { Name = "p1", Position = new Vector3(1, 0, 0) });
        ds3.Regions.PatrolRoutes.Add(new MSB3.Region.PatrolRoute { Name = "p2", Position = new Vector3(2, 0, 0) });
        ds3.Regions.SFX.Add(new MSB3.Region.SFX { Name = "flame", EffectID = 30010 });
        ds3.Regions.Sounds.Add(new MSB3.Region.Sound { Name = "wind", SoundID = 5 });
        var patrol = new MSB3.Event.PatrolInfo { Name = "route A", UnkT00 = 1 };
        patrol.WalkPointNames[0] = "p1";
        patrol.WalkPointNames[1] = "p2";
        ds3.Events.PatrolInfo.Add(patrol);
        var empty = new MSB3.Event.PatrolInfo { Name = "route B" };
        empty.WalkPointNames[0] = "nowhere";
        ds3.Events.PatrolInfo.Add(empty);
        var platoon = new MSB3.Event.PlatoonInfo { Name = "guards", PlatoonIDScriptActivate = 7, State = 1 };
        platoon.GroupPartsNames[0] = "c1240_0000";
        platoon.GroupPartsNames[1] = "c1240_0001";
        ds3.Events.PlatoonInfo.Add(platoon);
        var generator = new MSB3.Event.Generator { Name = "rats", EntityID = 4003100, MaxNum = 3, LimitNum = -1, MinInterval = 2, MaxInterval = 4 };
        generator.SpawnPartNames[0] = "c1240_0001";
        generator.SpawnPointNames[0] = "spawn 1";
        ds3.Events.Generators.Add(generator);
        var nobody = new MSB3.Event.Generator { Name = "ghosts" };
        nobody.SpawnPartNames[0] = "c9999_0000";
        ds3.Events.Generators.Add(nobody);
        return ds3;
    }

    private static (MSBE Msb, RegionPort.Result Result) ConvertWithRegions()
    {
        var ds3 = Ds3WithRegions();
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var partNames = new Dictionary<string, string>();
        var chooser = new EnemyPort.Chooser(SyntheticCatalog(), null);
        EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, chooser,
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, "Lothric Knight", false, false), null, null, partNames);
        Expect(partNames.Count == 2, $"both enemies placed and named ({partNames.Count})");
        var result = RegionPort.Convert(ds3, layout.Msb, Ds3Id, ErId, partNames);
        return (MSBE.Read(layout.Msb.Write()), result);
    }

    private static void Regions()
    {
        var (msb, result) = ConvertWithRegions();
        Expect(result.Regions == 6 && result.WithEntity == 3 && result.RoutePoints == 2, result.Summary);
        Expect(result.LeftOut.GetValueOrDefault("SFX") == 1 && result.LeftOut.GetValueOrDefault("Sound") == 1, "effect and sound emitters are counted as left out");
        var room = msb.Regions.Others.Single(r => r.EntityID == 45002800);
        Expect(room.Position == new Vector3(5, 6, 7) && room.Rotation == new Vector3(0, 45, 0), "spot and rotation kept");
        Expect(room.Shape is MSB.Shape.Box { Width: 10, Depth: 20, Height: 5 }, "shape kept");
        Expect(room.MapID == -1 && room.UnkE08 == 255 && room.UnkS0C == -1 && room.MapStudioLayer == 0xFFFFFFFF, "JortPob's script region settings");
        // Two DS3 regions with one name: references are by name, so the second gets its own.
        Expect(msb.Regions.Others.Single(r => r.EntityID == 45002801).Name != room.Name, "duplicate names are made unique");
        Expect(msb.Regions.Others.Any(r => r.EntityID == 45002990), "the warp point is a script region with its entity ID");
        Expect(msb.Regions.SpawnPoints.Count == 1 && msb.Regions.PatrolRoutes.Count == 2, "spawn and patrol points keep their kinds");
        var ids = msb.Regions.GetEntries().Select(r => r.RegionID).ToList();
        Expect(ids.Distinct().Count() == ids.Count, "every region has its own RegionID");
        Expect(msb.Regions.SFX.Count == 0 && msb.Regions.Sounds.Count == 0, "no emitter naming a DS3 effect or sound ID");

        RegionPort.Strip(msb);
        Expect(msb.Regions.GetEntries().Count == 0 && msb.Events.GetEntries().Count == 0 && msb.Parts.Enemies.All(e => string.IsNullOrEmpty(e.WalkRouteName)),
            "Strip takes the regions, events and routes out again");
        MSBE.Read(msb.Write());
    }

    private static void MessagesAndInvasions()
    {
        var ds3 = SyntheticDs3();
        ds3.Regions.Messages.Add(new MSB3.Region.Message { Name = "ヒント血文字_正門出口", MessageID = 3000, Position = new Vector3(26.77f, -25.23f, -24.04f), Shape = new MSB.Shape.Point() });
        ds3.Regions.Messages.Add(new MSB3.Region.Message { Name = "ヒント血文字_大広間", MessageID = 3001, UnkT02 = 2, Hidden = true, EntityID = 4002280, Shape = new MSB.Shape.Point() });
        ds3.Regions.Messages.Add(new MSB3.Region.Message { Name = "no text", MessageID = -1, Shape = new MSB.Shape.Point() });
        ds3.Regions.InvasionPoints.Add(new MSB3.Region.InvasionPoint { Name = "400001_0100", Priority = 100, ActivationPartName = "h000100_0000",
            Position = new Vector3(2.9f, 39.4f, -19.6f), Rotation = new Vector3(0, -85.3f, 0), Shape = new MSB.Shape.Point() });
        ds3.Regions.InvasionPoints.Add(new MSB3.Region.InvasionPoint { Name = "400001_0200", Priority = 200, ActivationPartName = "h009999_0000", Shape = new MSB.Shape.Sphere { Radius = 2 } });

        // Without a host message: Elden Ring's settings are "none".
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result = RegionPort.Convert(ds3, layout.Msb, Ds3Id, ErId, new Dictionary<string, string>());
        Expect(result.Messages == 2 && result.InvasionPoints == 2, result.Summary);
        Expect(result.Notes.Any(n => n.Contains("1 left out")), "a message with no text number is left out: " + string.Join("; ", result.Notes));
        var msb = MSBE.Read(layout.Msb.Write());
        var gate = msb.Regions.Messages.Single(m => m.MessageID == 23000);
        Expect(gate.Position == new Vector3(26.77f, -25.23f, -24.04f) && gate.EnableEventFlagID == 0 && gate.CharacterModelName == -1 && gate.NPCParamID == -1 && !gate.Hidden,
            "the gate message keeps its spot, needs no flag and draws no character");
        var hall = msb.Regions.Messages.Single(m => m.MessageID == 23001);
        Expect(hall.EntityID == 45002280 && hall.UnkT02 == 2 && hall.Hidden, $"the hall message keeps its moved entity ID ({hall.EntityID}) and DS3's flags");
        Expect(gate.MapID == -1 && gate.UnkE08 == 255 && gate.UnkS0C == -1, "RegionPort's region settings");
        var spot = msb.Regions.InvasionPoints.Single(r => r.Priority == 100);
        Expect(spot.ActivationPartName == "h000100_0000" && spot.Rotation == new Vector3(0, -85.3f, 0), $"the invasion spot is tied to its DS3 ground ({spot.ActivationPartName}) and keeps its turn");
        Expect(string.IsNullOrEmpty(msb.Regions.InvasionPoints.Single(r => r.Priority == 200).ActivationPartName), "a spot on ground that wasn't ported is placed on none");
        Expect(!result.LeftOut.ContainsKey("Message") && !result.LeftOut.ContainsKey("InvasionPoint"), "neither is counted as left out");

        // With a host message: its Elden Ring settings are copied, but never a character.
        var host = new MSBE();
        host.Regions.Messages.Add(new MSBE.Region.Message { Name = "er scene", CharacterModelName = 2010, NPCParamID = 5 });
        host.Regions.Messages.Add(new MSBE.Region.Message { Name = "er plain", MessageSfxID = 7, UnkT08 = 3, CharacterModelName = -1, NPCParamID = 0, AnimationID = 0, CharaInitParamID = 0 });
        var template = MapMessages.Template(host);
        Expect(template?.Name == "er plain", "the template is a host message with no character");
        var layout2 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        RegionPort.Convert(ds3, layout2.Msb, Ds3Id, ErId, new Dictionary<string, string>(), template);
        var copied = MSBE.Read(layout2.Msb.Write()).Regions.Messages.First();
        Expect(copied.MessageSfxID == 7 && copied.UnkT08 == 3 && copied.NPCParamID == 0, "Elden Ring's settings come from the template");

        RegionPort.Strip(msb);
        Expect(msb.Regions.Messages.Count == 0 && msb.Regions.InvasionPoints.Count == 0, "Strip takes them out again");
        Expect(MapMessages.MessageId(10_000) is null && MapMessages.MessageId(0) is null && MapMessages.MessageId(9_999) == 29_999, "only 1..9999 move (Elden Ring's words start at 30000)");
    }

    private static void MessageText()
    {
        var fmg = new FMG();
        fmg.Entries.Add(new FMG.Entry(2000, "Shadow bathes in light and knows weakness"));
        fmg.Entries.Add(new FMG.Entry(23005, "ours from an earlier run"));
        fmg.Entries.Add(new FMG.Entry(30000, "Enemies"));
        var erOwn = new HashSet<int> { 2000, 30000, 23002 };
        var ds3 = new Dictionary<int, string> { [3000] = "Hidden path ahead", [3001] = "Be wary of right", [3002] = "clash", [12000] = "too big" };
        var (added, clashes) = MapMessages.Merge(fmg, ds3, erOwn);
        Expect(added == 2 && clashes.SequenceEqual([23002]), $"two added, Elden Ring's 23002 kept ({added}, {string.Join(" ", clashes)})");
        Expect(fmg.Entries.Single(e => e.ID == 23000).Text == "Hidden path ahead" && fmg.Entries.All(e => e.ID != 23005), "DS3 3000 is 23000; ours from before are replaced");
        Expect(fmg.Entries.Single(e => e.ID == 2000).Text.StartsWith("Shadow") && fmg.Entries.Single(e => e.ID == 30000).Text == "Enemies", "Elden Ring's own text is untouched");
        MapMessages.Merge(fmg, ds3, erOwn);
        Expect(fmg.Entries.Count(e => MapMessages.IsOurs(e.ID)) == 2, "a rerun adds them once");
    }

    private static void MapEffects()
    {
        var ds3 = Ds3WithRegions();
        ds3.Regions.SFX.Add(new MSB3.Region.SFX { Name = "candle", EffectID = 840060, EntityID = 4003500, Position = new Vector3(273, -49, 615), Rotation = new Vector3(0, 30, 0),
            Shape = new MSB.Shape.Point(), StartDisabled = true });
        ds3.Regions.SFX.Add(new MSB3.Region.SFX { Name = "candle", EffectID = 840060, EntityID = -1 });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var converted = new Dictionary<int, int> { [840060] = FxrPort.IdBase + 840060 };
        var result = MapSfx.Convert(ds3, layout.Msb, Ds3Id, ErId, converted);
        Expect(result.Added == 2 && result.Missing == 1 && result.MissingByEffect.GetValueOrDefault(30010) == 1, $"two candles added, the unconverted flame left out ({result})");
        var msb = MSBE.Read(layout.Msb.Write());
        var candle = msb.Regions.SFX.Single(r => r.EntityID == 45003500);
        Expect(candle.EffectID == 900_840_060 && candle.StartDisabled == 1, $"effect {candle.EffectID} and start state kept");
        Expect(candle.Position == new Vector3(273, -49, 615) && candle.Rotation == new Vector3(0, 30, 0), "spot and rotation kept");
        Expect(candle.MapID == -1 && candle.UnkE08 == 255 && candle.UnkS0C == -1 && candle.MapStudioLayer == 0xFFFFFFFF, "RegionPort's region settings");
        Expect(msb.Regions.SFX.Count(r => r.EntityID == 0 && r.StartDisabled == 0) == 1, "an SFX region with no DS3 entity ID gets none");
        Expect(msb.Regions.SFX.Select(r => r.Name).Distinct().Count() == 2, "duplicate names are made unique");
        var ids = msb.Regions.GetEntries().Select(r => r.RegionID).ToList();
        Expect(ids.Distinct().Count() == ids.Count, "every region has its own RegionID");
        // A rerun replaces the regions it added instead of adding them twice.
        MapSfx.Convert(ds3, msb, Ds3Id, ErId, converted);
        Expect(msb.Regions.SFX.Count == 2, $"a rerun keeps two SFX regions ({msb.Regions.SFX.Count})");
        Expect(MapSfx.Convert(ds3, msb, Ds3Id, ErId, new Dictionary<int, int>()).Added == 0 && msb.Regions.SFX.Count == 0, "with no converted effects none are added");
    }

    private static void ObjectEffects()
    {
        // DS3's rows: o391000's lit candle 391000000 = effect 839010 on dummy 200 (as in DS3's regulation), a second
        // row whose effect doesn't convert, and o001240's brazier with two slots.
        var ds3Def = new PARAMDEF { ParamType = "MODEL_SFX_PARAM_ST", DataVersion = 1 };
        for (int i = 1; i <= ObjectSfx.Ds3Slots; i++)
        {
            ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.s32, $"VfxId{i}"));
            ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.s32, $"DummyPolyId{i}"));
        }
        PARAM.Row Ds3Row(int id, params (int Fx, int Dummy)[] slots)
        {
            var row = new PARAM.Row(id, "", ds3Def);
            for (int i = 0; i < slots.Length; i++)
            {
                row[$"VfxId{i + 1}"].Value = slots[i].Fx;
                row[$"DummyPolyId{i + 1}"].Value = slots[i].Dummy;
            }
            return row;
        }
        var ds3Param = new PARAM { ParamType = ds3Def.ParamType, Rows =
            [Ds3Row(1240000, (839010, 200), (34, 202)), Ds3Row(391000000, (839010, 200)), Ds3Row(391000001, (839012, 200))] };
        var erDef = new PARAMDEF { ParamType = "ASSET_MODEL_SFX_PARAM_ST", DataVersion = 1 };
        for (int i = 0; i < ObjectSfx.ErSlots; i++)
        {
            erDef.Fields.Add(new PARAMDEF.Field(erDef, PARAMDEF.DefType.s32, $"sfxId_{i}") { Default = -1 });
            erDef.Fields.Add(new PARAMDEF.Field(erDef, PARAMDEF.DefType.s32, $"dmypolyId_{i}") { Default = -1 });
        }
        var vanilla = new PARAM.Row(228039000, "Roundtable candle", erDef);
        vanilla["sfxId_0"].Value = 800401;
        vanilla["dmypolyId_0"].Value = 200;
        var erParam = new PARAM { ParamType = erDef.ParamType, Rows = [vanilla] };

        var ds3 = SyntheticDs3();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o391000" });
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o001240" });
        MSB3.Part.Object Obj(string name, string model, short rel)
        {
            var o = new MSB3.Part.Object { Name = name, ModelName = model };
            o.ModelSfxParamRelativeIDs[0] = rel;
            ds3.Parts.Objects.Add(o);
            return o;
        }
        Obj("o391000_1000", "o391000", 0);    // lit
        Obj("o391000_1001", "o391000", -1);   // unlit
        Obj("o391000_1002", "o391000", 1);    // its effect isn't converted
        Obj("o001240_1000", "o001240", 0);    // brazier: one of two effects converts
        Obj("o001240_1001", "o001240", 5);    // names a row DS3 doesn't have
        Expect(ObjectSfx.Wanted(ds3, ds3Param).SequenceEqual([34, 839010, 839012]), "port-weapons asks for every effect the parts' rows name");
        Expect(ObjectSfx.ModelNumber("o391000") == 391000 && ObjectSfx.ModelNumber("m391000") == -1 && ObjectSfx.AssetRow("AEG920_207") == 920207,
            "model and asset row numbers");

        var msb = new MSBE();
        msb.Models.Assets.Add(new MSBE.Model.Asset { Name = "AEG920_207" });
        msb.Models.Assets.Add(new MSBE.Model.Asset { Name = "AEG920_010" });
        var names = new Dictionary<string, string>();
        foreach (var (src, asset, i) in new[] { ("o391000_1000", "AEG920_207", 0), ("o391000_1001", "AEG920_207", 1), ("o391000_1002", "AEG920_207", 2),
                     ("o001240_1000", "AEG920_010", 0), ("o001240_1001", "AEG920_010", 1) })
        {
            var part = ObjectPort.NewPart();
            part.Name = $"{asset}_{9000 + i:D4}";
            part.ModelName = asset;
            part.AssetSfxParamRelativeID = 7;   // a stale value from nowhere: every placed part is set
            msb.Parts.Assets.Add(part);
            names[src] = part.Name;
        }
        var converted = new Dictionary<int, int> { [839010] = FxrPort.IdBase + 839010 };
        var result = ObjectSfx.Convert(ds3, msb, names, ds3Param, converted, erParam);
        Expect(result.Parts == 2 && result.Rows == 2 && result.NoRow == 1 && result.NotConverted == 1 && result.MissingByEffect.GetValueOrDefault(839012) == 1,
            $"two lit parts, two rows; one part with no DS3 row, one with nothing converted ({result.Summary(Ds3Id, ErId)})");
        int Rel(string asset, int i) => msb.Parts.Assets.Single(a => a.Name == $"{asset}_{9000 + i:D4}").AssetSfxParamRelativeID;
        Expect(Rel("AEG920_207", 0) == 0 && Rel("AEG920_207", 1) == -1 && Rel("AEG920_207", 2) == -1 && Rel("AEG920_010", 0) == 0 && Rel("AEG920_010", 1) == -1,
            "lit parts get DS3's relative ID, the rest -1");
        var candle = erParam[920207000];
        Expect(candle is not null && (int)candle["sfxId_0"].Value == 900_839_010 && (int)candle["dmypolyId_0"].Value == 200 && (int)candle["sfxId_1"].Value == -1,
            "the candle's row: asset row * 1000 + rel, converted effect on DS3's dummy poly, other slots empty");
        var brazier = erParam[920010000];
        Expect(brazier is not null && (int)brazier["sfxId_0"].Value == 900_839_010 && (int)brazier["dmypolyId_1"].Value == -1, "an unconverted slot is left out, not written as DS3's ID");
        Expect(erParam[920207001] is null && erParam[228039000] is not null, "no row without a converted effect; vanilla rows kept");
        Expect(erParam.Rows.Select(r => r.ID).SequenceEqual(erParam.Rows.Select(r => r.ID).Order()), "rows in ID order");
        MSBE.Read(msb.Write());
        // A rerun replaces its rows instead of adding them twice.
        ObjectSfx.Convert(ds3, msb, names, ds3Param, converted, erParam);
        Expect(erParam.Rows.Count == 3, $"a rerun keeps three rows ({erParam.Rows.Count})");
    }

    private static void MapFileEvents()
    {
        var (msb, result) = ConvertWithRegions();
        Expect(result.Patrols == 1 && result.EnemiesOnPatrol == 1 && result.Platoons == 1 && result.Generators == 1, result.Summary);
        Expect(result.Notes.Any(n => n.Contains("1 patrol routes left out")), "a route whose points weren't carried is left out and reported");
        var patrol = msb.Events.PatrolInfo.Single(p => p.WalkRegionNames[0] is not null);
        Expect(patrol.WalkRegionNames[0] == "p1" && patrol.WalkRegionNames[1] == "p2" && patrol.WalkRegionNames[2] is null, "the route's points, in order");
        Expect(patrol.PatrolType == 1, "DS3's route kind is kept");
        var walker = msb.Parts.Enemies.Single(e => e.EntityID == 45000100);
        Expect(walker.WalkRouteName == patrol.Name, "the enemy walks its DS3 route");
        // DS3 keeps a move type on the enemy as well: one that wanders around its spot gets a pointless wander route.
        var wander = msb.Events.PatrolInfo.Single(p => p.WalkRegionNames[0] is null);
        Expect(wander.PatrolType == RegionPort.WalkAround && msb.Parts.Enemies.Single(e => e.EntityID == 45000101).WalkRouteName == wander.Name,
            "an enemy DS3 has wander without a route gets a wander route of its own");
        Expect(result.Notes.Any(n => n.Contains("1 enemies without a route wander")), "and the log counts it");
        Expect(RegionPort.MoveType(0, [1, 1]) == 1 && RegionPort.MoveType(0, [1, 0]) == 0 && RegionPort.MoveType(5, [1]) == 5 && RegionPort.MoveType(0, []) == 0,
            "a plain route takes the move type its enemies agree on; a route with its own kind keeps it");
        var platoon = msb.Events.PlatoonInfo.Single();
        Expect(platoon.GroupPartsNames[0] == walker.Name && platoon.GroupPartsNames[1] is not null && platoon.PlatoonIDScriptActivate == 900007,
            "the platoon names the ported enemy parts and its marching order under the number it has in Elden Ring");
        Expect(Enemies.GroupLeaders.OrderFor(-1) == -1 && Enemies.GroupLeaders.OrderFor(0) == 0 && Enemies.GroupLeaders.OrderFor(100) == 100 && Enemies.GroupLeaders.OrderFor(300) == 900300,
            "both games share order 100; DS3's 300 is not Elden Ring's caravan");
        var generator = msb.Events.Generators.Single();
        Expect(generator.EntityID == 45003100 && generator.MaxNum == 3 && generator.MaxInterval == 4, "the generator keeps its entity ID and numbers");
        Expect(generator.SpawnRegionNames[0] == "spawn 1" && generator.SpawnPartNames[0] == msb.Parts.Enemies.Single(e => e.EntityID == 45000101).Name, "and names the ported point and enemy");
        var eventIds = msb.Events.GetEntries().Select(e => e.EventID).ToList();
        Expect(eventIds.Distinct().Count() == eventIds.Count, "every map-file event has its own ID");
    }

    private static void ObjectNumbers()
    {
        var plan = ObjectPort.Plan(["o302590", "O000100", "o000100", "", "o400300"]);
        Expect(plan.Count == 3 && plan[0] == ("o000100", 0) && plan[2] == ("o400300", 2), "distinct, lower case, in name order");
        Expect(ObjectPort.AssetName(920, 0) == "AEG920_000" && ObjectPort.AssetName(920, 1001) == "AEG921_001", "1000 models per asset group");
        Expect(ObjectPort.FreeGroup(["/asset/aeg/aeg099/aeg099_001.geombnd.dcx", null, "/map/x"], 2) == 920, "920 when it is free");
        Expect(ObjectPort.FreeGroup(["/asset/aeg/aeg920/aeg920_001.geombnd.dcx", "/asset/aeg/aeg922/aeg922_000.geombnd.dcx"], 2) == 923, "the first run of free groups");
        var asset = new ObjectPort.Asset { Ds3Model = "o000100", Index = 1001, Name = ObjectPort.AssetName(920, 1001) };
        Expect(asset.Row == 921001 && asset.Group == "AEG921", $"row {asset.Row} is the asset's group and number");
        Expect(ObjectPort.GeomBndPath("AEG921_001") == "/asset/aeg/aeg921/aeg921_001.geombnd.dcx"
               && ObjectPort.GeomHkxBndPath("AEG921_001") == "/asset/aeg/aeg921/aeg921_001_l.geomhkxbnd.dcx", "file paths as JortPob writes them");
    }

    /// <summary>A DS3 object: the root, a node 5 m up with one triangle bound to it, and a dummy point on that node.</summary>
    private static FLVER2 SyntheticObject()
    {
        var flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\obj\O[ARSN].mtd", ("g_DiffuseTexture", @"N:\FDP\data\Model\obj\o30\o302590\tex\o302590_a.tga"),
            ("g_BumpmapTexture", @"N:\FDP\data\Model\obj\o30\o302590\tex\o302590_n.tga"));
        flver.Nodes.Add(new FLVER.Node { Name = "arm", ParentIndex = 0, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1, Translation = new Vector3(0, 5, 0), Scale = Vector3.One });
        flver.Nodes[0].FirstChildIndex = 1;
        flver.Nodes[0].Scale = Vector3.One;
        var mesh = flver.Meshes[0];
        mesh.NodeIndex = 1;
        foreach (var v in mesh.Vertices)
            v.NormalWs[0] = 1;
        flver.Dummies.Add(new FLVER.Dummy { ReferenceID = 200, ParentBoneIndex = 1, AttachBoneIndex = -1, Position = new Vector3(0, 1, 0) });
        return flver;
    }

    /// <summary>Nodes survive what the conversion does to vertices: Half4 node numbers, copies and cut-in vertices.</summary>
    private static void ObjectNodeCarry()
    {
        // Half4 normals: W is a half float (raw 16384 = 2.0), read by SoulsFormats as the raw bits.
        var half = SyntheticObject();
        half.Nodes.Add(new FLVER.Node { Name = "far", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1, Translation = new Vector3(100, 0, 0), Scale = Vector3.One });
        foreach (var layout in half.BufferLayouts)
            for (int i = 0; i < layout.Count; i++)
                if (layout[i].Semantic == FLVER.LayoutSemantic.Normal)
                    layout[i] = new FLVER.LayoutMember(FLVER.LayoutType.Half4, FLVER.LayoutSemantic.Normal, layout[i].Index, layout[i].Stream);
        foreach (var v in half.Meshes[0].Vertices)
            v.NormalWs[0] = 16384;
        Expect(MapModelPort.DecodeHalfNodes(half) == half.Meshes[0].Vertices.Count && half.Meshes[0].Vertices.All(v => v.NormalWs[0] == 2), "a Half4 normal's W is read as a half float: raw 16384 is node 2");
        Expect(MapModelPort.DecodeHalfNodes(half) == 0, "decoding twice changes nothing");
        var kept = MapModelPort.KeepNodes(half);
        Expect(kept.Values.All(n => n == 2), "so the vertices stay on the node DS3 means, not the mesh's");

        // A copy and a cut-in vertex keep their source's node through RestoreNodes.
        var flver = SyntheticObject();
        var nodes = MapModelPort.KeepNodes(flver);
        var mesh = flver.Meshes[0];
        var copy = MapOverlays.Copy(mesh);
        var cut = MapLayerContours.Lerp(mesh.Vertices[0], mesh.Vertices[1], 0.25f);
        copy.Vertices.Add(cut);
        flver.Meshes.Add(copy);
        var note = MapModelPort.RestoreNodes(flver, nodes);
        Expect(note is null && copy.Vertices.All(v => v.NormalWs[0] == 1), $"copied and cut-in vertices stay on their source's node ({note})");
    }

    /// <summary>Twins DS3 never draws together (Gael's second night sky dome, 1.0.863): no floor shows both.</summary>
    private static void ObjectTwins()
    {
        var ds3 = new MSB3();
        MSB3.Part.Collision Hit(string name, uint bits)
        {
            var c = new MSB3.Part.Collision { Name = name, ModelName = "h000000" };
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = bits;
            ds3.Parts.Collisions.Add(c);
            return c;
        }
        MSB3.Part.Object Obj(string name, string model, uint bits, int entity, Vector3 at)
        {
            var o = new MSB3.Part.Object { Name = name, ModelName = model, Position = at, EntityID = entity };
            Array.Clear(o.DrawGroups);
            o.DrawGroups[0] = bits;
            ds3.Parts.Objects.Add(o);
            return o;
        }
        Hit("h1", 1); Hit("h2", 1); Hit("h3", 2);
        Obj("o517010_9000", "o517010", 1, 5111821, Vector3.Zero);
        Obj("o517010_9100", "o517010", 2, -1, Vector3.Zero);
        var plan = MapViewLists.Build([new MapViewLists.MapData(Ds3Id, ErId, ds3)])[Ds3Id];
        var parts = MapViewLists.PartGroups(ds3);
        foreach (var hit in ds3.Parts.Collisions)
        {
            var shown = ds3.Parts.Objects.Where(o =>
            {
                var asset = ObjectPort.NewPart();
                MapViewLists.Write(asset.Unk1, MapViewLists.GroupsOf(o, parts));
                return MapViewLists.ShownInEldenRing(asset.Unk1, plan.Floors[hit.Name]);
            }).Select(o => o.Name).ToList();
            Expect(shown.SequenceEqual([hit.Name == "h3" ? "o517010_9100" : "o517010_9000"]), $"{hit.Name} shows one of the twins: {string.Join(" ", shown)}");
        }
    }

    private static void ObjectModel()
    {
        var (port, _) = VisualPort();
        var source = SyntheticObject();
        var before = source.Meshes[0].Vertices.Select(v => v.Position).ToList();
        var objbnd = new BND4();
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 100, @"N:\FDP\data\INTERROOT_win64\obj\o302590\o302590.tpf", ObjectTpf().Write()));
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 201, @"N:\FDP\data\INTERROOT_win64\obj\o302590\o302590_1.flver", SyntheticFlver(0x20014, @"N:\x\O[ARSN].mtd").Write()));
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\FDP\data\INTERROOT_win64\obj\o302590\o302590.flver", source.Write()));
        var result = ObjectPort.ConvertBinder(objbnd, "o302590", "AEG920_007", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1);

        var file = BND4.Read(result.Binder.Write()).Files.Single();
        Expect(file.ID == 200 && file.Name == @"N:\GR\data\INTERROOT_win64\asset\aeg\aeg920\aeg920_007\sib\aeg920_007.flver", $"the model's binder entry: {file.ID} {file.Name}");
        var flver = FLVER2.Read(file.Bytes);
        Expect(flver.Header.Version == 0x2001A, "written in Elden Ring's FLVER version");
        var after = flver.Meshes.Single().Vertices.Select(v => v.Position).ToList();
        Expect(before.Zip(after).All(p => Vector3.Distance(p.First + new Vector3(0, 5, 0), p.Second) < 1e-3f), "vertices bound to the raised node are moved up into model space");
        Expect(flver.Meshes[0].NodeIndex == 0 && !flver.Meshes[0].UseBoneWeights && flver.Meshes[0].Vertices.All(v => v.NormalWs[0] == 0), "the mesh sits on the root, like a map piece's");
        Expect(flver.Nodes.Count == 2 && flver.Dummies.Single() is { ReferenceID: 200, ParentBoneIndex: 1 }, "nodes and dummy points are kept (effects, prompts and ladders use them)");
        Expect(flver.Nodes[0].Name == "AEG920_007", "the root is named after the asset");
        var material = flver.Materials.Single();
        Expect(material.Name.StartsWith("DKS_00_00_00_00_") && port.Textures.SetEquals(["o302590_a", "o302590_n"]), $"its own material naming the object's textures ({material.Name}; {string.Join(", ", port.Textures)})");
        Expect(result.Textures.Keys.Order().SequenceEqual(["o302590_a", "o302590_n"]), "the objbnd's textures come along");

        // The textures reach the map's texture binder under their names.
        var area = new MapTextures(ErId);
        foreach (var (name, texture) in result.Textures)
            area.Provide(name, texture);
        area.Need(port.Textures, Ds3Id);
        Expect(area.Count == 2, "and are named as needed");

        // Two objects with a texture of the same name but other bytes: the same copy is kept whichever converts first.
        var real = result.Textures.Values.First();
        var otherBytes = (byte[])real.Bytes.Clone();
        otherBytes[^1] ^= 0xFF;
        var copyA = new TPF.Texture("IronLadder_00_n", real.Format, real.Flags1, real.Bytes, TPF.TPFPlatform.PC);
        var copyB = new TPF.Texture("IronLadder_00_n", real.Format, real.Flags1, otherBytes, TPF.TPFPlatform.PC);
        var aFirst = new Dictionary<string, (string From, TPF.Texture Texture)>(StringComparer.OrdinalIgnoreCase);
        ObjectPort.KeepTextures(aFirst, "AEG099_200", [new("IronLadder_00_n", copyA)]);
        ObjectPort.KeepTextures(aFirst, "AEG099_100", [new("IronLadder_00_n", copyB)]);
        var bFirst = new Dictionary<string, (string From, TPF.Texture Texture)>(StringComparer.OrdinalIgnoreCase);
        ObjectPort.KeepTextures(bFirst, "AEG099_100", [new("IronLadder_00_n", copyB)]);
        ObjectPort.KeepTextures(bFirst, "AEG099_200", [new("IronLadder_00_n", copyA)]);
        Expect(aFirst["IronLadder_00_n"].Texture == copyB && bFirst["IronLadder_00_n"].Texture == copyB,
            "a texture two objects carry is the first-named asset's copy, in whatever order the objects convert");

        // The same, where the later-named asset carries the copy with more pixels (Candle_00_a, warm9 vs warm10): that
        // copy is kept, in either order.
        var big = (byte[])real.Bytes.Clone();
        BitConverter.GetBytes(BitConverter.ToUInt32(big, 12) * 2).CopyTo(big, 12);
        var whole = new TPF.Texture("Candle_00_a", real.Format, real.Flags1, big, TPF.TPFPlatform.PC);
        var small = new TPF.Texture("Candle_00_a", real.Format, real.Flags1, real.Bytes, TPF.TPFPlatform.PC);
        var smallFirst = new Dictionary<string, (string From, TPF.Texture Texture)>(StringComparer.OrdinalIgnoreCase);
        ObjectPort.KeepTextures(smallFirst, "AEG099_100", [new("Candle_00_a", small)]);
        ObjectPort.KeepTextures(smallFirst, "AEG099_200", [new("Candle_00_a", whole)]);
        var wholeFirst = new Dictionary<string, (string From, TPF.Texture Texture)>(StringComparer.OrdinalIgnoreCase);
        ObjectPort.KeepTextures(wholeFirst, "AEG099_200", [new("Candle_00_a", whole)]);
        ObjectPort.KeepTextures(wholeFirst, "AEG099_100", [new("Candle_00_a", small)]);
        Expect(ObjectPort.Pixels(real.Bytes) > 0 && ObjectPort.Pixels(big) == 2 * ObjectPort.Pixels(real.Bytes)
               && smallFirst["Candle_00_a"].Texture == whole && wholeFirst["Candle_00_a"].Texture == whole,
            "of two copies of one texture, the one with more pixels is kept, whichever asset is named first");

        var collision = BND4.Read(ObjectPort.CollisionBinder("AEG920_007", [1, 2, 3], new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1).Write()).Files.Single();
        Expect(collision.ID == 300 && collision.Name == @"N:\GR\data\INTERROOT_win64\asset\aeg\AEG920\AEG920_007\hkx_L\AEG920_007_L.hkx", $"the collision entry: {collision.ID} {collision.Name}");

        // A skinned mesh is already in model space: it is drawn in its rest pose and nothing moves.
        var skinned = SyntheticObject();
        skinned.Meshes[0].UseBoneWeights = true;
        var rest = skinned.Meshes[0].Vertices.Select(v => v.Position).ToList();
        Expect(MapModelPort.BakeNodes(skinned) == 0 && skinned.Meshes[0].Vertices.Select(v => v.Position).SequenceEqual(rest) && !skinned.Meshes[0].UseBoneWeights, "skinned meshes keep their vertices");
    }

    /// <summary>An object with nothing to draw is still placed (o000499, DS3's invisible point that prompts and items hang on).</summary>
    private static void InvisibleObject()
    {
        var (port, _) = VisualPort();
        BND4 Objbnd(Action<FLVER2> change)
        {
            var source = SyntheticObject();
            source.Meshes.Clear();
            source.Materials.Clear();
            source.Dummies.Add(new FLVER.Dummy { ReferenceID = 90, Position = new Vector3(0, 1, 0), ParentBoneIndex = 1, AttachBoneIndex = 7 });
            change(source);
            var objbnd = new BND4();
            objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\FDP\data\INTERROOT_win64\obj\o000499\o000499.flver", source.Write()));
            return objbnd;
        }
        var ds3 = Objbnd(f => (f.Header.BoundingBoxMin, f.Header.BoundingBoxMax) = (new Vector3(float.MaxValue), new Vector3(float.MinValue)));
        Exception? refused = null;
        try
        {
            ObjectPort.ConvertBinder(ds3, "o000499", "AEG920_008", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1);
        }
        catch (InvalidDataException ex)
        {
            refused = ex;
        }
        Expect(refused is not null && MapModelPort.NothingToDraw(refused) && !MapModelPort.NothingToDraw(new InvalidDataException("not a model")),
            $"a model without meshes is told from a broken one ({refused?.Message})");

        var result = ObjectPort.InvisibleBinder(ds3, "o000499", "AEG920_008", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1);
        var file = BND4.Read(result.Binder.Write()).Files.Single();
        Expect(file.ID == 200 && file.Name == @"N:\GR\data\INTERROOT_win64\asset\aeg\aeg920\aeg920_008\sib\aeg920_008.flver", $"the invisible model's binder entry: {file.ID} {file.Name}");
        var flver = FLVER2.Read(file.Bytes);
        Expect(flver.Header.Version == 0x2001A && flver.Meshes.Count == 0 && flver.Materials.Count == 0, "nothing to draw, in Elden Ring's FLVER version");
        Expect(flver.Skeletons is { } bones && bones.BaseSkeleton.Count == flver.Nodes.Count && bones.AllSkeletons.Count == flver.Nodes.Count, "with the bone lists Elden Ring's models have");
        Expect(flver.Nodes[0].Name == "AEG920_008" && flver.Dummies.Single(d => d.ReferenceID == 90) is { ParentBoneIndex: 1, AttachBoneIndex: -1 },
            "its dummy point 90 (what the effects hang on) is kept, and no longer points past the nodes");
        // The dummy stands 1 m over a node that is raised 5 m (SyntheticObject).
        var (min, max) = (flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax);
        Expect(min.Y < 6 && max.Y > 6 && max.Y < 20 && Math.Abs(min.X) < 20, $"an empty bounding box becomes one round its points ({min} to {max})");

        var sized = Objbnd(f => (f.Header.BoundingBoxMin, f.Header.BoundingBoxMax) = (new Vector3(-3, 0, -3), new Vector3(3, 4, 3)));
        var moving = ObjectPort.InvisibleBinder(sized, "o000499", "AEG920_008", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1,
            new Dictionary<string, string> { [SyntheticObject().Nodes[1].Name] = "bone_1" }).Flver;
        Expect(moving.Header.BoundingBoxMin == new Vector3(-3, 0, -3) && moving.Header.BoundingBoxMax == new Vector3(3, 4, 3), "a bounding box DS3 gives is kept");
        Expect(moving.Nodes[1].Name == "bone_1" && moving.Nodes.Any(n => n.Name == "AEG920_008"), "one that moves has its nodes under their Elden Ring names");

        var small = new ObjectPort.Asset { Ds3Model = "o000499", Index = 8, Name = "AEG920_008", Radius = 1 };
        short before = small.DrawRow;
        small.Invisible = true;
        Expect(before == ObjectPort.DrawRowFor(1) && small.DrawRow == ObjectPort.DrawRowFor(10) && small.DrawRow > before, "what hangs on it is seen from further than a pebble");
    }

    private static void ObjectPoseBake()
    {
        // Two bones: a root at the origin and an arm 1 m up. A skinned vertex fully on the arm (at its tip, 1 m
        // above the arm's joint), one half on each bone, one unskinned vertex hanging off the arm.
        FLVER.Node Node(string name, int parent, Vector3 at) => new() { Name = name, ParentIndex = (short)parent, Translation = at, Scale = Vector3.One, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 };
        var flver = new FLVER2();
        flver.Nodes.Add(Node("root", -1, Vector3.Zero));
        flver.Nodes.Add(Node("arm", 0, new Vector3(0, 1, 0)));
        FLVER.Vertex Vertex(Vector3 at, int a, float wa, int b, float wb)
        {
            var v = new FLVER.Vertex { Bitangent = new Vector4(1, 0, 0, 1) };
            v.Positions.Add(at);
            v.Normals.Add(Vector3.UnitY);
            v.BoneIndices[0] = a;
            v.BoneIndices[1] = b;
            v.BoneWeights[0] = wa;
            v.BoneWeights[1] = wb;
            v.NormalWs.Add(1);
            return v;
        }
        var skinnedMesh = new FLVER2.Mesh { UseBoneWeights = true, BoneIndices = [0, 1] };
        skinnedMesh.Vertices.Add(Vertex(new Vector3(0, 2, 0), 1, 1, 0, 0));
        skinnedMesh.Vertices.Add(Vertex(new Vector3(0, 2, 0), 0, 0.5f, 1, 0.5f));
        var rigidMesh = new FLVER2.Mesh { UseBoneWeights = false, BoneIndices = [0, 1] };
        rigidMesh.Vertices.Add(Vertex(new Vector3(0, 1, 0), 0, 0, 0, 0));
        flver.Meshes.Add(skinnedMesh);
        flver.Meshes.Add(rigidMesh);
        Expect(ObjectPoses.Skinned(flver), "the corpse model is skinned");
        // The treasure's dummy point: 1 m up the arm (at its tip in the bind pose), following the arm.
        flver.Dummies.Add(new FLVER.Dummy { ReferenceID = 200, ParentBoneIndex = 1, AttachBoneIndex = 1, Position = new Vector3(0, 1, 0), Forward = Vector3.UnitZ, Upward = Vector3.UnitY });
        // One with no parent (model space) that follows the arm: at the tip as well.
        flver.Dummies.Add(new FLVER.Dummy { ReferenceID = 201, ParentBoneIndex = -1, AttachBoneIndex = 1, Position = new Vector3(0, 2, 0), Forward = Vector3.UnitZ, Upward = Vector3.UnitY });

        // The pose turns the arm 90 degrees about Z: its tip (0,2,0) goes to (-1,1,0).
        var pose = new Dictionary<string, ObjectPoses.Local> { ["arm"] = new(new Vector3(0, 1, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2), Vector3.One) };
        int moved = ObjectPoses.Apply(flver, pose);
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;
        Expect(Near(skinnedMesh.Vertices[0].Position, new Vector3(-1, 1, 0)), $"the vertex on the arm follows it: {skinnedMesh.Vertices[0].Position}");
        Expect(Near(skinnedMesh.Vertices[1].Position, new Vector3(-0.5f, 1.5f, 0)), $"a half-weighted vertex lands half way: {skinnedMesh.Vertices[1].Position}");
        Expect(Near(rigidMesh.Vertices[0].Position, new Vector3(-1, 1, 0)), $"an unskinned vertex follows the node it hangs off: {rigidMesh.Vertices[0].Position}");
        Expect(Near(skinnedMesh.Vertices[0].Normal, new Vector3(-1, 0, 0)), $"normals turn with the bone: {skinnedMesh.Vertices[0].Normal}");
        Expect(flver.Dummies.All(d => Near(d.Position, new Vector3(-1, 1, 0)) && d.ParentBoneIndex == 0 && d.AttachBoneIndex == 0),
            "dummy points (the item's spot on a corpse) follow the pose and hang off the root: " + string.Join(" ", flver.Dummies.Select(d => $"{d.Position}@{d.ParentBoneIndex}/{d.AttachBoneIndex}")));
        Expect(Near(flver.Dummies[0].Upward, new Vector3(-1, 0, 0)) && Near(flver.Dummies[0].Forward, Vector3.UnitZ), $"dummy directions turn with the bone: {flver.Dummies[0].Upward}");
        Expect(moved == 3 && flver.Meshes.All(m => !m.UseBoneWeights && m.BoneIndices.Count == 0 && m.Vertices.All(v => v.NormalWs[0] == 0)),
            "every mesh ends rigid on the root");
        // The object conversion then leaves the posed vertices where they are.
        var before = skinnedMesh.Vertices.Select(v => v.Position).ToList();
        MapModelPort.BakeNodes(flver);
        Expect(skinnedMesh.Vertices.Select(v => v.Position).SequenceEqual(before), "baking the nodes afterwards moves nothing");

        // Parts: a posed part gets its posed copy once that converted, the plain model otherwise.
        var plain = new ObjectPort.Asset { Ds3Model = "o000250", Index = 0, Name = "AEG920_000", Converted = true };
        var posed = new ObjectPort.Asset { Ds3Model = "o000250", Pose = 10, Index = 1, Name = "AEG920_001" };
        var table = new Dictionary<string, ObjectPort.Asset>(StringComparer.OrdinalIgnoreCase) { ["o000250"] = plain, [ObjectPoses.Key("o000250", 10)] = posed };
        var part = new MSB3.Part.Object { Name = "o000250_1000", ModelName = "o000250" };
        part.AnimIDs[0] = 10;
        Expect(ObjectPort.AssetFor(part, k => table.GetValueOrDefault(k)) == plain, "a posed copy that didn't convert falls back to the plain model");
        posed.Converted = true;
        Expect(ObjectPort.AssetFor(part, k => table.GetValueOrDefault(k)) == posed, "a posed part is placed as its posed copy");
        var still = new MSB3.Part.Object { Name = "o000250_1001", ModelName = "o000250" };
        still.AnimIDs[0] = -1;
        Expect(ObjectPort.AssetFor(still, k => table.GetValueOrDefault(k)) == plain, "a part without a pose is the plain model");
        var planned = ObjectPort.PlanPoses([part, still, part]);
        Expect(planned.Count == 1 && planned[0] == ("o000250", 10), $"one posed copy per model and pose: {string.Join(", ", planned)}");
    }

    private static TPF ObjectTpf()
    {
        var tpf = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
        tpf.Textures.Add(new TPF.Texture("o302590_a", 0, 0, ModelPort.FlatNormalDds(), TPF.TPFPlatform.PC));
        tpf.Textures.Add(new TPF.Texture("o302590_n", 0, 0, ModelPort.FlatNormalDds(), TPF.TPFPlatform.PC));
        return tpf;
    }

    private static void FogWallObjects()
    {
        // DS3's three fog models as read from the game (2026-11-25): no mesh, dummy 101 (and 110 on o000401), a wall
        // 0.15 m deep of 2.5 x 4, 5 x 8 and 15 x 15 m.
        FLVER2 Model(params int[] dummies)
        {
            var flver = new FLVER2();
            foreach (var d in dummies)
                flver.Dummies.Add(new FLVER.Dummy { ReferenceID = (short)d });
            return flver;
        }
        var o400 = FogWalls.Recognise([Model(101)], new Vector3(2.5f, 4f, 0.15f), out _);
        var o401 = FogWalls.Recognise([Model(101, 110)], new Vector3(5f, 8f, 0.15f), out _);
        var o402 = FogWalls.Recognise([Model(101)], new Vector3(15f, 15f, 0.15f), out _);
        Expect(o401 is { Fog.Model: "AEG099_001" } && MathF.Abs(o401.Scale - 1) < 1e-4, $"o000401 is AEG099_001 as it is ({o401?.Note})");
        Expect(o400 is { Fog.Model: "AEG099_001" } && MathF.Abs(o400.Scale - 0.5f) < 1e-4, $"o000400 (Deacons) is AEG099_001 at half size ({o400?.Note})");
        Expect(o402 is { Fog.Model: "AEG099_003" } && MathF.Abs(o402.Scale * 5.98f - 15f) < 0.01f, $"o000402 is the square AEG099_003 scaled to 15 m ({o402?.Note})");
        Expect(FogWalls.Recognise([Model(101)], null, out var why) is null && why.Contains("not read"), "collision is only read once the model passes");
        var withMesh = Model(101);
        withMesh.Meshes.Add(new FLVER2.Mesh());
        Expect(FogWalls.Recognise([withMesh], new Vector3(5, 8, 0.15f), out why) is null && why.Contains("meshes"), "a drawn model is no fog wall");
        Expect(FogWalls.Recognise([Model(100)], new Vector3(5, 8, 0.15f), out why) is null && why.Contains("101"), "a model with no dummy 101 is no fog wall");
        Expect(FogWalls.Recognise([Model(101)], new Vector3(5, 8, 3), out why) is null && why.Contains("thin wall"), "a block of collision is no fog wall");
        Expect(FogWalls.Recognise([Model(101, 999)], new Vector3(5, 8, 0.15f), out why) is null, "no fog asset has a dummy poly the scripts may ask for");

        // Placed: Elden Ring's model, DS3's entity moved, DS3's scale times the fog's, no draw row of ours.
        var ds3 = Ds3WithRegions();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o000400" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o000400_9000", ModelName = "o000400", EntityID = 4001800, Position = new Vector3(3, 4, 5), Rotation = new Vector3(0, 239, 0), Scale = Vector3.One });
        ds3.Parts.Objects[^1].ModelSfxParamRelativeIDs[0] = 0;
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var fogAsset = new ObjectPort.Asset { Ds3Model = "o000400", Index = 5, Name = "AEG920_005", Converted = true, Collision = true, Fog = o400 };
        var placed = ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, m => m.Equals("o000400", StringComparison.OrdinalIgnoreCase) ? fogAsset : null);
        Expect(placed.Placed == 1 && placed.WithCollision == 1, placed.Summary);
        var msb = MSBE.Read(layout.Msb.Write());
        var part = msb.Parts.Assets.Single(a => a.EntityID == 45001800);
        Expect(part.ModelName == "AEG099_001" && part.Name == "AEG099_001_9000" && part.Scale == new Vector3(0.5f), $"Elden Ring's fog asset at DS3's size ({part.Name}, {part.Scale})");
        Expect(part.Position == new Vector3(3, 4, 5) && part.Rotation == new Vector3(0, 239, 0) && part.AssetUnk2.Unk04 == -1, "DS3's spot and turn; no draw row, like Elden Ring's own fog walls");
        Expect(msb.Models.Assets.Single().SibPath == @"N:\GR\data\Asset\Environment\geometry\AEG099\AEG099_001\sib\AEG099_001.sib", "the model entry is Elden Ring's");
        Expect(placed.PartNames["o000400_9000"] == part.Name, "scripts and regions naming DS3's part find the fog asset");

        // No asset row of ours (Elden Ring's 99001 is vanilla), and no AssetModelSfxParam row over a vanilla one.
        var assetDef = new PARAMDEF { ParamType = "ASSET_GEOMETORY_PARAM_ST", DataVersion = 1 };
        assetDef.Fields.Add(new PARAMDEF.Field(assetDef, PARAMDEF.DefType.s8, "hitCreateType"));
        var assetParam = new PARAM { ParamType = assetDef.ParamType, Rows = [new PARAM.Row(ObjectPort.TemplateRow, "stone ruin", assetDef)] };
        Expect(ObjectPort.ForRows([fogAsset]).AddRows(assetParam, null) == 0 && assetParam.Rows.Count == 1, "no asset row for a fog wall");
        var sfxDef = new PARAMDEF { ParamType = "ASSET_MODEL_SFX_PARAM_ST", DataVersion = 1 };
        foreach (var f in new[] { "sfxId_0", "dmypolyId_0" })
            sfxDef.Fields.Add(new PARAMDEF.Field(sfxDef, PARAMDEF.DefType.s32, f));
        var ds3SfxDef = new PARAMDEF { ParamType = "MODEL_SFX_PARAM_ST", DataVersion = 1 };
        foreach (var f in new[] { "sfxId_0", "dmypolyId_0" })
            ds3SfxDef.Fields.Add(new PARAMDEF.Field(ds3SfxDef, PARAMDEF.DefType.s32, f));
        var ds3Row = new PARAM.Row(400000, "fog", ds3SfxDef);
        ds3Row["sfxId_0"].Value = 2; ds3Row["dmypolyId_0"].Value = 101;
        var erSfx = new PARAM { ParamType = sfxDef.ParamType, Rows = [new PARAM.Row(1, "template", sfxDef)] };
        ObjectSfx.Convert(ds3, layout.Msb, placed.PartNames, new PARAM { ParamType = ds3SfxDef.ParamType, Rows = [ds3Row] }, new Dictionary<int, int> { [2] = 900000002 }, erSfx);
        Expect(erSfx.Rows.Count == 1 && layout.Msb.Parts.Assets.Single().AssetSfxParamRelativeID == -1, "no effect row: the script hangs the fog's look on dummy 101");
    }

    private static void ObjectParts()
    {
        var ds3 = Ds3WithRegions();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o302590" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0000", ModelName = "o302590", EntityID = 4001500, Position = new Vector3(3, 4, 5), Rotation = new Vector3(0, 90, 0), Scale = new Vector3(2, 2, 2) });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0001", ModelName = "o302590" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o000404_0000", ModelName = "o000404", EntityID = 4001501 });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "by the door", EntityID = 4002810, ActivationPartName = "o302590_0000" });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var assets = new Dictionary<string, ObjectPort.Asset>(StringComparer.OrdinalIgnoreCase)
        {
            ["o302590"] = new() { Ds3Model = "o302590", Index = 7, Name = "AEG920_007", Converted = true, Collision = true },
            ["o000404"] = new() { Ds3Model = "o000404", Index = 0, Name = "AEG920_000", Failure = "DS3 has no /obj/o000404.objbnd.dcx" },
        };
        var placed = ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, m => assets.GetValueOrDefault(m));
        Expect(placed.Placed == 2 && placed.LeftOut == 1 && placed.WithCollision == 2 && placed.Models == 1, placed.Summary);
        Expect(placed.Notes.Any(n => n.Contains("o000404.objbnd")), "an object that didn't convert is left out and the report says why");
        var regions = RegionPort.Convert(ds3, layout.Msb, Ds3Id, ErId, placed.PartNames);

        var msb = MSBE.Read(layout.Msb.Write());
        var part = msb.Parts.Assets.Single(a => a.EntityID == 45001500);
        Expect(part.Name == "AEG920_007_9000" && part.ModelName == "AEG920_007" && part.InstanceID == 9000, $"named after its asset ({part.Name})");
        Expect(part.Position == new Vector3(3, 4, 5) && part.Rotation == new Vector3(0, 90, 0) && part.Scale == new Vector3(2, 2, 2), "spot, rotation and scale kept");
        Expect(part.UnkT54PartName == part.Name && part.UnkPartNames[4] == part.Name && part.UnkPartNames[5] == part.Name, "names itself where JortPob's assets do");
        Expect(part.AssetSfxParamRelativeID == -1 && part.UnkE0F == 1 && part.TileLoad.MapID.All(b => b == 255) && part.AssetUnk2.Unk04 == 100
               && part.AssetUnk3.DisableWhenMapLoadedMapID.All(b => b == -1), "JortPob's generic asset settings");
        Expect(MapDrawGroups.Display(part.Unk1).SequenceEqual(MapViewLists.GroupsOf(ds3.Parts.Objects.First(o => o.EntityID == 4001500), MapViewLists.PartGroups(ds3))),
            "shown by DS3's draw groups, like the map pieces (MapViewLists)");
        Expect(msb.Parts.Assets.Count == 2 && msb.Parts.Assets[1].Name == "AEG920_007_9001", "the second instance gets the next number");
        var model = msb.Models.Assets.Single();
        Expect(model.Name == "AEG920_007" && model.SibPath == @"N:\GR\data\Asset\Environment\geometry\AEG920\AEG920_007\sib\AEG920_007.sib", $"one model entry ({model.SibPath})");
        Expect(msb.Regions.Others.Single(r => r.EntityID == 45002810).ActivationPartName == part.Name, "a region tied to the object names the asset part");
        Expect(regions.Regions > 0, "regions carried");

        Expect(ObjectPort.Strip(msb) == 2 && msb.Parts.Assets.Count == 0 && msb.Models.Assets.Count == 0, "Strip takes the assets out");
        Expect(msb.Regions.Others.Single(r => r.EntityID == 45002810).ActivationPartName is null, "and unties what named them");
        MSBE.Read(msb.Write());
    }

    private static void ScriptLadderModels()
    {
        var msb = new MSB3();
        msb.Parts.Objects.Add(new MSB3.Part.Object { Name = "o450740_7500", ModelName = "o450740", EntityID = 4501502 });
        msb.Parts.Objects.Add(new MSB3.Part.Object { Name = "o381020_7000", ModelName = "o381020", EntityID = 3801402 });
        msb.Parts.Objects.Add(new MSB3.Part.Object { Name = "o300100_0000", ModelName = "o300100", EntityID = 3001000 });
        var grouped = new MSB3.Part.Object { Name = "o300200_0000", ModelName = "o300200", EntityID = 3001001 };
        grouped.EntityGroups[0] = 3006000;
        msb.Parts.Objects.Add(grouped);
        static EMEVD.Instruction Register(int entity) =>
            new(2009, 0, [.. BitConverter.GetBytes(14500502), .. BitConverter.GetBytes(14500503), .. BitConverter.GetBytes(entity)]);
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var plain = new EMEVD.Event(14505500);
        plain.Instructions.Add(Register(4501502));
        plain.Instructions.Add(Register(3006000));
        var passed = new EMEVD.Event(14505501);
        passed.Instructions.Add(Register(3801402));
        passed.Parameters.Add(new EMEVD.Parameter(0, 8, 0, 4));
        script.Events.Add(plain);
        script.Events.Add(passed);
        var models = ObjectPort.LadderModels([(msb, script)]);
        Expect(models.SetEquals(["o450740", "o300200"]), $"the registered part and the group member are ladders, nothing else (got {string.Join(" ", models)})");
    }

    private static void ScriptAnimatedModels()
    {
        var msb = new MSB3();
        msb.Parts.Objects.Add(new MSB3.Part.Object { Name = "o300720_0000", ModelName = "o300720", EntityID = 3001150 });   // kick ladder
        msb.Parts.Objects.Add(new MSB3.Part.Object { Name = "o300100_0000", ModelName = "o300100", EntityID = 3001000 });   // a door a map line opens
        msb.Parts.Objects.Add(new MSB3.Part.Object { Name = "o300200_0000", ModelName = "o300200", EntityID = 3001001 });   // only passed elsewhere
        static EMEVD.Instruction Pose(int entity, int anim) => new(2003, 18, [.. BitConverter.GetBytes(entity), .. BitConverter.GetBytes(anim), 0, 1, 0, 0]);
        // common_func 20005640, shortened: X0 flag, X4 ladder; the drop plays on the ladder passed in.
        var common = new EMEVD(EMEVD.Game.DarkSouls3);
        var kick = new EMEVD.Event(20005640);
        kick.Instructions.Add(Pose(0, 1));
        kick.Parameters.Add(new EMEVD.Parameter(0, 0, 4, 4));
        common.Events.Add(kick);
        var other = new EMEVD.Event(20005700);
        other.Instructions.Add(new EMEVD.Instruction(2003, 2, [.. BitConverter.GetBytes(0), 1, 0, 0, 0]));
        other.Parameters.Add(new EMEVD.Parameter(0, 0, 4, 4));
        common.Events.Add(other);
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(0);
        start.Instructions.Add(new EMEVD.Instruction(2000, 6, [.. BitConverter.GetBytes(20005640), .. BitConverter.GetBytes(13000500), .. BitConverter.GetBytes(3001150)]));
        start.Instructions.Add(new EMEVD.Instruction(2000, 6, [.. BitConverter.GetBytes(20005700), .. BitConverter.GetBytes(13000501), .. BitConverter.GetBytes(3001001)]));
        start.Instructions.Add(Pose(3001000, 0));
        script.Events.Add(start);
        var models = ObjectPort.ScriptAnimatedModels([(msb, script)], common);
        Expect(models.SetEquals(["o300720", "o300100"]), $"the kick ladder (through the common event) and the door (map line) are animated, nothing else (got {string.Join(" ", models)})");
        Expect(ObjectPort.ScriptAnimatedModels([(msb, script)], null).SetEquals(["o300100"]), "without common_func only map lines count");
    }

    private static void IllusoryWalls()
    {
        var msb = new MSB3();
        foreach (var (model, entity) in new[] { ("o401500", 4001430), ("o371120", 3701535), ("o300200", 3001001) })
            msb.Parts.Objects.Add(new MSB3.Part.Object { Name = model + "_0000", ModelName = model, EntityID = entity });
        static EMEVD.Instruction Struck(byte group, int target) => new(3, 23, [group, 0, 0, 0, .. BitConverter.GetBytes(target), .. BitConverter.GetBytes(10000), .. BitConverter.GetBytes(0)]);
        // common_func 20005650, shortened: X0 flag, X4 the wall; it waits for the player's blow on the wall passed in.
        var common = new EMEVD(EMEVD.Game.DarkSouls3);
        var wall = new EMEVD.Event(20005650);
        wall.Instructions.Add(Struck(0, 0));
        wall.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        common.Events.Add(wall);
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(0);
        start.Instructions.Add(new EMEVD.Instruction(2000, 6, [.. BitConverter.GetBytes(20005650), .. BitConverter.GetBytes(14000430), .. BitConverter.GetBytes(4001430)]));
        start.Instructions.Add(Struck(1, 3701535)); // a wall with an event of its own (Irithyll)
        script.Events.Add(start);
        var models = ObjectPort.ScriptStruckModels([(msb, script)], common);
        Expect(models.SetEquals(["o401500", "o371120"]), $"the wall passed to the common event and the map's own, nothing else (got {string.Join(" ", models)})");

        // DS3's row: no hit points, "breaks by an animation". The bridge's row says so too, but no script breaks it.
        var illusion = new ObjectPort.Asset { Ds3Model = "o401500", Index = 0, Name = "AEG920_000", Converted = true, Animated = true, Breakable = true, BrokenByScript = true, Struck = true, Moving = true, Collision = true };
        var notMoving = new ObjectPort.Asset { Ds3Model = "o401501", Index = 1, Name = "AEG920_001", Converted = true, Animated = true, Breakable = true, BrokenByScript = true, Struck = true };
        var bridge = new ObjectPort.Asset { Ds3Model = "o389041", Index = 2, Name = "AEG920_002", Converted = true, Animated = true, Breakable = true, Hp = 999 };
        var pot = new ObjectPort.Asset { Ds3Model = "o001091", Index = 3, Name = "AEG920_003", Converted = true, Breakable = true, Breaks = true, Hp = 1, Struck = true, Collision = true };
        var floor = new ObjectPort.Asset { Ds3Model = "o311910", Index = 4, Name = "AEG920_004", Converted = true, Animated = true, Breakable = true, BrokenByScript = true, Hp = 999, Moving = true, Collision = true };
        Expect(ObjectPort.Moves(illusion, true) && ObjectPort.Moves(floor, true) && !ObjectPort.Moves(bridge, true) && !ObjectPort.Moves(pot, true), "what a script breaks by an animation moves; other breaking objects stay still");
        // The Catacombs' ball of bones: a script rolls it (animation 10), and one blow scatters it.
        var ball = new ObjectPort.Asset { Ds3Model = "o381070", Index = 5, Name = "AEG920_005", Converted = true, Animated = true, Breakable = true, Breaks = true, Hp = 1, Moving = true, Collision = true };
        Expect(ObjectPort.Moves(ball, true) && !ObjectPort.Moves(ball, false), "one that breaks into pieces moves too when a script moves it");
        var def = new PARAMDEF { ParamType = "ASSET_GEOMETORY_PARAM_ST", DataVersion = 1 };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.u8, "behaviorType"), (PARAMDEF.DefType.s16, "hp"), (PARAMDEF.DefType.u16, "defense") })
            def.Fields.Add(new PARAMDEF.Field(def, type, name) { Default = name == "hp" ? -1 : 0 });
        var param = new PARAM { ParamType = def.ParamType, Rows = [new PARAM.Row(ObjectPort.TemplateRow, "stone ruin", def)] };
        ObjectPort.ForRows([illusion, notMoving, bridge, pot, floor, ball]).AddRows(param, null);
        (int Hp, int Defense, int Behavior) Row(int id) => ((short)param[id]["hp"].Value, (ushort)param[id]["defense"].Value, (byte)param[id]["behaviorType"].Value);
        Expect(Row(920000) == (9999, 1, 0), $"an illusory wall has the row of Elden Ring's own (got {Row(920000)})");
        Expect(Row(920001).Hp == -1 && Row(920002).Hp == -1 && Row(920004) == (-1, 0, 0), "one that couldn't be made to move takes no blow, and no blow breaks the Greatwood's floor");
        Expect(Row(920003) == (1, 0, 0) && Row(920005) == (1, 0, 0), "one that breaks into pieces keeps DS3's hit points, moving or not");
    }

    private static void ObjectAnimEvents()
    {
        static byte[] Values(params object[] v) => [.. v.SelectMany(x => x is float f ? BitConverter.GetBytes(f) : BitConverter.GetBytes((int)x))];
        var anim = new TAE.Animation(1, new TAE.Animation.AnimMiniHeader.Standard(), "a000_000001.hkt");
        anim.Events.Add(new TAE.Event(0, 1.5f, 193, 0, Values(1f, 0f, 0, 0), false));
        anim.Events.Add(new TAE.Event(0, 0.1f, 108, 0, Values(1000, 200, 3, 1), false));
        anim.Events.Add(new TAE.Event(0, 0.1f, 108, 0, Values(1001, 200, 4, 1), false));
        anim.Events.Add(new TAE.Event(1, 1.1f, 110, 0, Values(3, 0, 0, 0), false));
        anim.Events.Add(new TAE.Event(0, 1, 194, 0, Values(0, 0, 1f, 0), false));
        anim.Events.Add(new TAE.Event(0, 1, 193, 0, Values(0f, 1f, 0, 0), false));
        var alike = ObjectAnims.AlikeEvents(anim, false);
        Expect(alike.Select(e => e.Type).SequenceEqual([193, 110, 193]) && alike[0].EndTime == 1.5f && alike[0].GetParameterBytes(false).SequenceEqual(Values(1f, 0f, 0, 0)),
            "the fade and the end of a slot's effect, with DS3's times and values");
        Expect(ReferenceEquals(alike[0].Group, alike[2].Group) && !ReferenceEquals(alike[0].Group, alike[1].Group), "one group per type");
        var (effects, dropped) = ObjectAnims.EffectEvents(anim, false, new Dictionary<int, int> { [1000] = 900001000 });
        Expect(effects.Count == 1 && dropped == 1 && effects[0].Type == 108 && effects[0].GetParameterBytes(false).SequenceEqual(Values(900001000, 200, 3, 1)),
            "an effect with a slot names the converted effect; one that wasn't converted is dropped");
        Expect(ObjectAnims.Effects(new TAE { Format = TAE.TAEFormat.DS3, Animations = [anim] }).SetEquals([1000, 1001]), "and both are asked of the effect port");
    }

    private static void ScriptPoseSwaps()
    {
        var ds3Id = MapId.Parse("m45_00_00_00");
        var erId = MapId.Parse("m19_70_00_00");
        var msb = new MSB3();
        var bridge = new MSB3.Part.Object { Name = "o459001_7000", ModelName = "o459001", EntityID = 4501500, MapStudioLayer = 1 };
        bridge.EntityGroups[0] = 4506500;
        bridge.AnimIDs[0] = 0;
        var still = new MSB3.Part.Object { Name = "o450740_7500", ModelName = "o450740", EntityID = 4501502, MapStudioLayer = 1 };
        msb.Parts.Objects.Add(bridge);
        msb.Parts.Objects.Add(still);
        // Entity 9600 and group 7900 are taken, so the first new numbers are 9601 and 7901.
        msb.Regions.Events.Add(new MSB3.Region.Event { Name = "taken", EntityID = 4509600 });
        still.EntityGroups[0] = 4500000 + EntityGroups.FirstPose;
        static EMEVD.Instruction Line(int bank, int id, int entity, int anim) =>
            new(bank, id, [.. BitConverter.GetBytes(entity), .. BitConverter.GetBytes(anim), 1, 0, 0, 0]);
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14505500);
        e.Instructions.Add(Line(2003, 18, 4506500, 1));   // the fall, on the bridge's group
        e.Instructions.Add(Line(2005, 7, 4501500, 2));    // hanging, on the part
        e.Instructions.Add(Line(2003, 18, 4501502, 3));   // a part with no pose: untouched
        e.Instructions.Add(Line(2003, 18, 4506500, 0));   // back to its own pose
        script.Events.Add(e);
        var passed = new EMEVD.Event(14505501);
        passed.Instructions.Add(Line(2003, 18, 4501500, 5));
        passed.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        script.Events.Add(passed);

        var plan = ScriptPoses.Make(msb, script, ds3Id);
        Expect(plan.Copies.Count == 2 && plan.Copies.All(c => c.PartName == "o459001_7000" && c.GroupLocal == EntityGroups.FirstPose + 1) && plan.Copies.Select(c => c.Anim).Order().SequenceEqual([1, 2]),
            $"the bridge gets copies for poses 1 and 2 in one group (got {string.Join("; ", plan.Copies)})");
        Expect(plan.Copies.All(c => c.Local == 9601 + c.Anim - 1 && EntityGroups.IsGroup(erId.EntityBase + c.GroupLocal) && !EntityGroups.IsGroup(erId.EntityBase + c.Local)),
            "Elden Ring takes the group's number for a group and the copies' for single entities");
        Expect(plan.Sites.Count == 3 && !plan.Sites.ContainsKey((4501502, 3)) && !plan.Sites.ContainsKey((4501500, 5)),
            "a site for each pose asked of the posed part; none for an unposed part or a parameterized line");
        Expect(plan.Sites[(4506500, 0)].Steps.Single() is { CopyLocal: null, Ds3PartEntity: 4501500 }, "its own pose turns the part back on");

        var (events, ctor) = ScriptPoses.Build(plan, ds3Id, erId);
        var fall = events.Single(x => x.ID == erId.EntityBase + plan.Sites[(4506500, 1)].EventLocal);
        int copy1 = erId.EntityBase + plan.Copies.Single(c => c.Anim == 1).Local;
        Expect(fall.Instructions.Count == 3 && fall.Instructions.All(i => i.Bank == 2005 && i.ID == 3)
               && BitConverter.ToInt32(fall.Instructions[0].ArgData, 0) == erId.EntityBase + EntityGroups.FirstPose + 1 && fall.Instructions[0].ArgData[4] == 0
               && BitConverter.ToInt32(fall.Instructions[1].ArgData, 0) == 19701500 && fall.Instructions[1].ArgData[4] == 0
               && BitConverter.ToInt32(fall.Instructions[2].ArgData, 0) == copy1 && fall.Instructions[2].ArgData[4] == 1,
            "the fall's event hides the copies' group and the bridge, then shows the fallen copy");
        Expect(ctor.Count == 1 && BitConverter.ToInt32(ctor[0].ArgData, 0) == erId.EntityBase + EntityGroups.FirstPose + 1, "the constructor hides the copies' group");

        var placedMsb = new MSBE();
        var placed = ObjectPort.PlaceParts(msb, placedMsb, ds3Id, erId, key => key.Contains('@') || key == "o459001" || key == "o450740"
            ? new ObjectPort.Asset { Ds3Model = key, Index = key.Contains("@1") ? 3 : key.Contains("@2") ? 4 : key.Contains("@0") ? 2 : key == "o459001" ? 0 : 1, Name = key.Contains("@1") ? "AEG920_003" : key.Contains("@2") ? "AEG920_004" : key.Contains("@0") ? "AEG920_002" : key == "o459001" ? "AEG920_000" : "AEG920_001", Converted = true }
            : null, objActs: false, plan);
        var copyPart = placedMsb.Parts.Assets.FirstOrDefault(a => a.EntityID == copy1);
        Expect(copyPart is { ModelName: "AEG920_003" } && copyPart.EntityGroupIDs[0] == erId.EntityBase + EntityGroups.FirstPose + 1 && copyPart.EntityGroupIDs.Skip(1).All(g => g == 0),
            $"the fallen copy is placed with its entity and only its group ({string.Join(" ", placed.Notes)})");

        var defs = Emedf.Parse(Ds3Defs);
        var erDefs = Emedf.Parse(ErDefs);
        var port = new EventPort(defs, erDefs, [(ds3Id, erId)], new FlagMap())
        {
            PoseSwap = (t, a) => plan.Sites.TryGetValue((t, a), out var site) ? erId.EntityBase + site.EventLocal : null,
        };
        var converted = port.Convert(script, EMEVD.Game.Sekiro, id => id);
        var lines = converted.Events.Single(x => x.ID == 14505500).Instructions;
        Expect(lines[0] is { Bank: 2000, ID: 0 } && BitConverter.ToInt32(lines[0].ArgData, 4) == fall.ID && port.PoseSwaps == 3,
            "the script's fall line starts the fall's event");
    }

    private static void ObjectBehaviour()
    {
        var defs = new Dictionary<PARAM, PARAMDEF>();
        PARAM Table(string type, params string[] fields)
        {
            var def = new PARAMDEF { ParamType = type, DataVersion = 1 };
            foreach (var name in fields)
                def.Fields.Add(new PARAMDEF.Field(def, name.EndsWith('f') ? PARAMDEF.DefType.f32 : PARAMDEF.DefType.s32, name.TrimEnd('f')));
            var table = new PARAM { ParamType = type, Rows = [] };
            defs[table] = def;
            return table;
        }
        PARAM.Row Row(PARAM table, int id, params (string Field, double Value)[] cells)
        {
            var row = new PARAM.Row(id, "", defs[table]);
            foreach (var (field, value) in cells)
                row[field].Value = Convert.ChangeType(value, row[field].Value!.GetType());
            table.Rows.Add(row);
            return row;
        }
        string[] four = ["0", "1", "2", "3"], fires = ["", "_1", "_2", "_3"];
        var ds3 = Table("OBJECT_PARAM_ST", ["HP", "materialId", "isAttackBacklash", "isAnimPauseOnRemoPlay", "isDisableBreakForFirstAppear", "UnkBool3", "mapRelated", "IsBreakByCollide2",
            "breakSfxId", "behParamId0", "HavokSystem_Wind", "HavokSystem_BreakObj", "WindEffectRatef", "Unk7f", "breakObjRatef", "burnLifeTimef", "breakUpdatef", "burnInterval", "Unk20", "Unk22",
            "BurnBehaviorTimef", "aiSoundParamId", "Unk32f", "Unk33f",
            .. four.SelectMany(i => new[] { $"burnVfxId{i}", $"burnBehaviorId{i}", $"BurnTimeBegin{i}f", $"BurnTimeEnd{i}f" })]);
        var er = Table("ASSET_GEOMETORY_PARAM_ST", ["behaviorType", "isAttackBacklash", "isAnimPauseOnRemoPlay", "windEffectType_0", "windEffectType_1", "windEffectRate_0f", "windEffectRate_1f",
            "isBreakByEnemyCollide", "isBreak_ByChrRide", "isDisableBreakForFirstAppear", "breakStopTimef", "breakSfxId", "breakSfxCpId", "FragmentInvisibleWaitTimef", "FragmentInvisibleTimef",
            "BreakAiSoundID", "overrideMaterialId", "collisionType", "navimeshFlag", "navimeshFlag_after", "isBurn", "burnTimef", "burnBraekRatef", "burnBulletInterval", "burnBulletDelayTimef",
            .. fires.SelectMany(i => new[] { $"burnSfxId{i}", $"burnBulletBehaviorId{i}", $"burnSfxDelayTimeMin{i}f", $"burnSfxDelayTimeMax{i}f" })]);
        (string, double)[] ruin = [("behaviorType", 1), ("isAttackBacklash", 1), ("breakStopTime", 30), ("breakSfxId", -1), ("overrideMaterialId", -1), .. fires.Select(i => ($"burnSfxId{i}", -1d))];
        (string, double)[] none = [("breakSfxId", -1), ("behParamId0", -1), .. four.SelectMany(i => new[] { ($"burnVfxId{i}", -1d), ($"burnBehaviorId{i}", -1d) })];

        var chair = Row(ds3, 304854, [.. none, ("HP", 1), ("materialId", 4), ("mapRelated", 1), ("IsBreakByCollide2", 1), ("UnkBool3", 1), ("breakSfxId", 810000), ("behParamId0", 200),
            ("Unk20", 1), ("Unk33", 5), ("aiSoundParamId", 3010), ("burnLifeTime", 15), ("breakUpdate", 0.5), ("burnInterval", 9999), ("BurnBehaviorTime", 10),
            ("burnVfxId0", 830062), ("burnVfxId1", 830061), ("burnBehaviorId0", 9950), ("BurnTimeBegin1", 5), ("BurnTimeEnd1", 10)]);
        var wall = Row(ds3, 301896, [.. none, ("HP", -1), ("materialId", -1), ("isAttackBacklash", 1), ("mapRelated", 1), ("burnLifeTime", 15), ("burnVfxId0", 830065), ("Unk20", 2), ("breakSfxId", 7)]);
        var candle = Row(ds3, 344859, [.. none, ("HP", 1), ("Unk22", 1), ("Unk20", 4), ("aiSoundParamId", 3020)]);
        var bonfire = Row(ds3, 100, [.. none, ("HP", -1), ("mapRelated", 1), ("burnLifeTime", 30), ("Unk22", 4)]);
        Expect(ObjectActs.MissingFields(er, ds3).Count == 0, $"the settings' names are the tables' ({string.Join(", ", ObjectActs.MissingFields(er, ds3))})");
        Expect(ObjectActs.WantedEffects(ds3).SetEquals([810000, 810030, 830061, 830062, 830065]) && ObjectActs.WantedBehaviors(ds3).SetEquals([9950]),
            $"the dust and flames to convert, with the dust of an object that names none ({string.Join(" ", ObjectActs.WantedEffects(ds3))})");

        var tally = new ObjectActs.Tally();
        var ported = new ObjectActs.Ported(id => id is 830061 or 830065 ? null : 900_000_000 + id, id => 1_600_000_000 + id, id => 2_000_000 + id);
        PARAM.Row Filled(int id, PARAM.Row source, bool breaks, bool solid = true, bool near = true)
        {
            var row = Row(er, id, ruin);
            ObjectActs.Fill(row, source, solid, breaks, near, ported, tally);
            return row;
        }
        double V(PARAM.Row row, string field) => Convert.ToDouble(row[field].Value);

        var a = Filled(920000, chair, breaks: true);
        Expect(V(a, "isBurn") == 1 && V(a, "behaviorType") == 0 && V(a, "burnTime") == 15 && V(a, "burnBraekRate") == 0.5 && V(a, "burnBulletInterval") == 9999 && V(a, "burnBulletDelayTime") == 10
               && V(a, "burnSfxId") == 900_830_062 && V(a, "burnSfxId_1") == -1 && V(a, "burnSfxDelayTimeMin_1") == 5 && V(a, "burnSfxDelayTimeMax_1") == 10 && V(a, "burnBulletBehaviorId") == 1_600_009_950,
            "a chair burns as in DS3 and lights its neighbours; a flame that wasn't converted stays off");
        Expect(V(a, "breakSfxId") == 900_810_000 && V(a, "breakSfxCpId") == 200 && V(a, "BreakAiSoundID") == 2_003_010 && V(a, "breakStopTime") == 0 && V(a, "FragmentInvisibleTime") == 5
               && V(a, "isBreakByEnemyCollide") == 1 && V(a, "isBreak_ByChrRide") == 1 && V(a, "isAttackBacklash") == 0 && V(a, "overrideMaterialId") == HitMaterials.Map(4)
               && V(a, "navimeshFlag") == 1 && V(a, "navimeshFlag_after") == 0 && V(a, "collisionType") == 0,
            "it breaks under an enemy or a foot with DS3's dust, noise and pieces, throws no blade back, and enemies path through it");
        var b = Filled(920001, wall, breaks: false);
        Expect(V(b, "isBurn") == 1 && V(b, "behaviorType") == 0 && V(b, "burnSfxId") == -1 && V(b, "breakSfxId") == -1 && V(b, "isAttackBacklash") == 1 && V(b, "overrideMaterialId") == -1
               && V(b, "navimeshFlag") == 2 && V(b, "navimeshFlag_after") == 2 && V(b, "BreakAiSoundID") == 0,
            "a wall that never breaks burns too, keeps its own material and stays shut to paths");
        var c = Filled(920002, candle, breaks: true);
        Expect(V(c, "collisionType") == ObjectActs.NoCameraCollision && V(c, "navimeshFlag") == 2 && V(c, "navimeshFlag_after") == 0 && V(c, "breakSfxId") == 900_810_030 && V(c, "isBurn") == 0 && V(c, "behaviorType") == 1,
            "the camera passes a candlestick, which blocks paths until it is broken and raises both games' default dust");
        var d = Filled(920003, bonfire, breaks: false);
        Expect(V(d, "isBurn") == 0 && V(d, "behaviorType") == 1 && V(d, "collisionType") == 0, "a bonfire, whose burning shows nothing, stays as it was, and a rare collision type stays ordinary");
        var e = Filled(920004, chair, breaks: false, solid: false);
        var f = Filled(920005, wall, breaks: false, near: false);
        Expect(V(e, "isBurn") == 0 && V(e, "navimeshFlag") == 0 && V(e, "breakSfxId") == -1 && V(e, "isAttackBacklash") == 0 && V(f, "isBurn") == 0 && V(f, "behaviorType") == 1,
            "without collision nothing breaks, burns or blocks; a far copy doesn't burn");
        Expect(tally.NoEffect.SetEquals([830061, 830065]) && tally.NoBehavior.Count == 0 && tally.Models("burn") == 2 && tally.Summary.Contains("830061"), tally.Summary);
        Expect(ObjectActs.PathFlags(3) == (3, 3) && ObjectActs.PathFlags(0) == (0, 0), "the other path flags");
    }

    private static void ObjectBreakRows()
    {
        var def = new PARAMDEF { ParamType = "ASSET_GEOMETORY_PARAM_ST", DataVersion = 1 };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.u8, "behaviorType"), (PARAMDEF.DefType.s16, "hp"), (PARAMDEF.DefType.u16, "defense") })
            def.Fields.Add(new PARAMDEF.Field(def, type, name) { Default = name == "hp" ? -1 : 0 });
        foreach (var name in new[] { "isBreakByPlayerCollide", "isAnimBreak", "isLadder", "isMoveObj" })
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, name) { BitSize = 1 });
        var param = new PARAM { ParamType = def.ParamType, Rows = [new PARAM.Row(ObjectPort.TemplateRow, "stone ruin", def)] };
        var port = ObjectPort.ForRows(
        [
            new ObjectPort.Asset { Ds3Model = "o373016", Index = 0, Name = "AEG920_000", Converted = true, Collision = true, Breaks = true, Breakable = true, Hp = 1, Defense = 0 },
            new ObjectPort.Asset { Ds3Model = "o381034", Index = 1, Name = "AEG920_001", Converted = true, Collision = true, Breaks = true, Breakable = true, Hp = 1, Defense = 90, BreakByPlayerCollide = true },
            new ObjectPort.Asset { Ds3Model = "o389041", Index = 2, Name = "AEG920_002", Converted = true, Breakable = true, Hp = 999 },
            new ObjectPort.Asset { Ds3Model = "o302590", Index = 3, Name = "AEG920_003", Converted = true, Collision = true },
            new ObjectPort.Asset { Ds3Model = "o510701", Index = 4, Name = "AEG920_004", Converted = true, Collision = true, Ladder = true },
        ]);
        port.AddRows(param, null);
        var chair = param[920000];
        var wall = param[920001];
        Expect((short)chair["hp"].Value == 1 && (ushort)wall["defense"].Value == 90 && (byte)wall["isBreakByPlayerCollide"].Value == 1 && (byte)chair["isBreakByPlayerCollide"].Value == 0,
            "DS3's hit points, defence and break-by-collide");
        Expect((byte)chair["behaviorType"].Value == 0, "behaviorType 0, as Elden Ring's crates have");
        var ds3 = new PARAMDEF { ParamType = "OBJECT_PARAM_ST", DataVersion = 1 };
        foreach (var name in new[] { "HP", "isBreakByPlayerCollide", "isAnimBreak" })
            ds3.Fields.Add(new PARAMDEF.Field(ds3, PARAMDEF.DefType.s16, name));
        bool CanBreak(short hp, short collide, short anim)
        {
            var row = new PARAM.Row(1, "", ds3);
            (row["HP"].Value, row["isBreakByPlayerCollide"].Value, row["isAnimBreak"].Value) = (hp, collide, anim);
            return ObjectPort.CanBreak(row);
        }
        Expect(CanBreak(1, 0, 0) && CanBreak(0, 0, 0) && CanBreak(-1, 0, 1) && !CanBreak(-1, 1, 0) && !CanBreak(-1, 0, 0),
            "without hit points a player walking into it breaks nothing (o381041, 184 with its twin in the Catacombs): it stands, and is solid");
        Expect((short)param[920002]["hp"].Value == -1 && (short)param[920003]["hp"].Value == -1 && (byte)param[920003]["behaviorType"].Value == 1,
            "an object that breaks by animation, and a still one, never break");
        Expect((byte)param[920004]["isLadder"].Value == 1 && (byte)param[920004]["behaviorType"].Value == 0,
            "a ladder with collision keeps behaviorType 0, as every Elden Ring ladder row has (behaviorType 1 ladders offered no climb)");

        var objbnd = new BND4();
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\o380015.flver", new FLVER2().Write()));
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 201, @"N:\o381015.flver", new FLVER2().Write()));
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 300, @"N:\o381015.hkx", []));
        Expect(ObjectPort.MainModelFile(objbnd, "o381015").ID == 200 && ObjectPort.IsPieceFile(objbnd.Files[1], "o381015", ".flver")
               && !ObjectPort.IsPieceFile(objbnd.Files[2], "o381015", ".hkx") && ObjectPort.IsPieceFile(new BinderFile(Binder.FileFlags.Flag1, 999, @"N:\o373016_1.hkx", []), "o373016", ".hkx"),
            "the whole model is 200 when the object's name sits on the pieces (201); pieces by ID or by _1");

        var root = new HKLib.hk2018.hkRootLevelContainer();
        var system = new HKLib.hk2018.hknpPhysicsSystemData();
        system.m_bodyCinfos.Add(new HKLib.hk2018.hknpPhysicsSystemData.bodyCinfoWithAttachment { m_name = "o373016_1_00" });
        system.m_bodyCinfos.Add(new HKLib.hk2018.hknpPhysicsSystemData.bodyCinfoWithAttachment { m_name = "o373016_1_01" });
        var scene = new HKLib.hk2018.hknpPhysicsSceneData();
        scene.m_systemDatas.Add(system);
        root.m_namedVariants.Add(new HKLib.hk2018.hkRootLevelContainer.NamedVariant { m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData", m_variant = scene });
        Expect(ObjectPort.FallingBodies(root) == 2 && system.m_bodyCinfos.All(b => b.m_motionType == 2 && b.m_mass == 1 && b.m_motionId == 0x7FFFFFFF)
               && system.m_motionProperties.Count == 2 && system.m_bodyCinfos[1].m_motionPropertiesId == 1 && system.m_motionProperties[1].m_gravityFactor == 1,
            "every piece body falls freely with its own motion properties");
    }

    private static void DefVersionFit()
    {
        static PARAMDEF Def(short version, int fields)
        {
            var def = new PARAMDEF { ParamType = "ASSET_GEOMETORY_PARAM_ST", DataVersion = version, FormatVersion = 203, Unicode = true };
            for (int i = 0; i < fields; i++)
                def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, $"f{i}"));
            return def;
        }
        var game = Def(5, 3);
        var param = new PARAM { ParamType = game.ParamType, ParamdefDataVersion = 5, ParamdefFormatVersion = 203, Rows = [new PARAM.Row(7077, "", game), new PARAM.Row(7078, "", game)] };
        param.ApplyParamdef(game);
        var back = PARAM.Read(param.Write());
        Expect(back.DetectedSize == 12, $"row size read back {back.DetectedSize}");
        Expect(!back.ApplyParamdefCarefully(Def(4, 3)) && ParamStore.FitsButForVersion(back, Def(4, 3)), "same type and size, other data version: fits");
        Expect(!ParamStore.FitsButForVersion(back, Def(4, 4)), "another row size must not fit");
        Expect(!ParamStore.FitsButForVersion(back, Def(5, 3)), "the same version is the careful path's job");
        back.ApplyParamdef(Def(4, 3));
        Expect(back.Rows.Count == 2 && back[7077] is not null, "rows readable after applying");
    }

    private static void ObjectRows()
    {
        var assetDef = new PARAMDEF { ParamType = "ASSET_GEOMETORY_PARAM_ST", DataVersion = 1 };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.s32, "soundBankId"), (PARAMDEF.DefType.s32, "soundBreakSEId"), (PARAMDEF.DefType.s32, "refDrawParamId"), (PARAMDEF.DefType.s8, "hitCreateType"), (PARAMDEF.DefType.u8, "behaviorType") })
            assetDef.Fields.Add(new PARAMDEF.Field(assetDef, type, name));
        assetDef.Fields.Add(new PARAMDEF.Field(assetDef, PARAMDEF.DefType.u8, "isLadder") { BitSize = 1 });
        assetDef.Fields.Add(new PARAMDEF.Field(assetDef, PARAMDEF.DefType.u8, "isMoveObj") { BitSize = 1 });
        var assetParam = new PARAM { ParamType = assetDef.ParamType, Rows = [] };
        var template = new PARAM.Row(ObjectPort.TemplateRow, "stone ruin", assetDef);
        template["soundBankId"].Value = 42;
        template["soundBreakSEId"].Value = -1;
        template["refDrawParamId"].Value = 2046;
        template["hitCreateType"].Value = (sbyte)2;
        assetParam.Rows.Add(template);
        assetParam.Rows.Add(new PARAM.Row(920000, "stale", assetDef));

        var drawDef = new PARAMDEF { ParamType = "PARTS_DRAW_PARAM_ST", DataVersion = 1 };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.f32, "lv01_BorderDist"), (PARAMDEF.DefType.f32, "drawDist"), (PARAMDEF.DefType.f32, "drawFadeRange"), (PARAMDEF.DefType.u8, "lodType") })
            drawDef.Fields.Add(new PARAMDEF.Field(drawDef, type, name));
        var drawParam = new PARAM { ParamType = drawDef.ParamType, Rows = [new PARAM.Row(MapDrawParams.TemplateRow, "", drawDef)] };

        var port = ObjectPort.ForRows(
        [
            new ObjectPort.Asset { Ds3Model = "o000100", Index = 0, Name = "AEG920_000", Converted = true, Radius = 0.6f, Ladder = true },
            new ObjectPort.Asset { Ds3Model = "o302590", Index = 1, Name = "AEG920_001", Converted = true, Collision = true, Radius = 9f },
            new ObjectPort.Asset { Ds3Model = "o999999", Index = 2, Name = "AEG920_002", Failure = "no model" },
            new ObjectPort.Asset { Ds3Model = "o311500", Index = 3, Name = "AEG920_003", Converted = true, Moving = true, SoundBank = 990003, SoundBankWritten = true },
            new ObjectPort.Asset { Ds3Model = "o304822", Index = 4, Name = "AEG920_004", Converted = true, Moving = true, SoundBank = 990004 },
            new ObjectPort.Asset { Ds3Model = "o001080", Index = 5, Name = "AEG920_005", Converted = true, Collision = true, Breaks = true, Hp = 1, SoundBank = 990005, SoundBankWritten = true, BreakSound = 990005000 },
            new ObjectPort.Asset { Ds3Model = "o001090", Index = 6, Name = "AEG920_006", Converted = true, Collision = true, Breaks = true, Hp = 1, SoundBank = 990006, BreakSound = 990006000 },
        ]);
        Expect(port.AddRows(assetParam, drawParam) == 6, "one row per converted object");
        Expect(assetParam.Rows.Select(r => r.ID).SequenceEqual([ObjectPort.TemplateRow, 920000, 920001, 920003, 920004, 920005, 920006]), "rows in ID order, the stale one replaced, none for a failed model");
        Expect((int)assetParam[920005]["soundBreakSEId"].Value == 990005000 && (int)assetParam[920005]["soundBankId"].Value == 990005
               && (int)assetParam[920006]["soundBreakSEId"].Value == -1 && (int)assetParam[920003]["soundBreakSEId"].Value == -1,
            "a breaking object names DS3's break sound in its own bank once the bank was written; the others keep none");
        Expect(ObjectSounds.BreakSound("o001080") == 1080000 && ObjectSounds.BreakSound("o459002") == 459002000 && ObjectSounds.BreakSound("m001080") is null && ObjectSounds.BreakSound("o00108") is null,
            "DS3's break sound is the event named after the object alone (o001080 -> o001080000)");
        Expect((int)assetParam[920003]["soundBankId"].Value == 990003 && (int)assetParam[920004]["soundBankId"].Value == 42,
            "a moving object names its sound bank (aeg990_003) once it was written; one whose bank wasn't keeps the template's");
        var small = assetParam[920000];
        var big = assetParam[920001];
        Expect(small.Name == "[DS3] o000100" && (int)small["soundBankId"].Value == 42, "a copy of the template row, named after the DS3 object");
        Expect((byte)small["isLadder"].Value == 1 && (byte)big["isLadder"].Value == 0, "a DS3 ladder's row says it is a ladder");
        Expect((sbyte)small["hitCreateType"].Value == 0 && (byte)small["behaviorType"].Value == 0 && (byte)big["behaviorType"].Value == 1, "low collision only; behaviorType 1 only with collision");
        Expect((int)small["refDrawParamId"].Value == ObjectPort.FirstDrawRow && (int)big["refDrawParamId"].Value == ObjectPort.FirstDrawRow + 3, "draw distance row by size");
        var rows = drawParam.Rows.Where(r => r.ID >= ObjectPort.FirstDrawRow).ToList();
        Expect(rows.Count == ObjectPort.DrawBySize.Length && (float)rows[0]["drawDist"].Value == 64f && (float)rows[^1]["drawDist"].Value == 99999f, "the draw distance rows");
        Expect(!MapDrawParams.IsOurs(ObjectPort.FirstDrawRow) || ObjectPort.FirstDrawRow > MapDrawParams.FirstRow, "they don't collide with the map pieces' row");
        // Again: nothing doubles.
        port.AddRows(assetParam, drawParam);
        Expect(assetParam.Rows.Count == 7 && drawParam.Rows.Count == 1 + ObjectPort.DrawBySize.Length, "a second pass replaces the rows");
        // A sky (Archdragon Peak's) takes its row of Elden Ring's sky phase, once those rows are there; land as wide doesn't.
        var skies = ObjectPort.ForRows(
        [
            new ObjectPort.Asset { Ds3Model = "o328000", Index = 7, Name = "AEG920_007", Converted = true, Radius = 14312, Dome = true },
            new ObjectPort.Asset { Ds3Model = "o328001", Index = 8, Name = "AEG920_008", Converted = true, Radius = 14312 },
        ]);
        MapDrawParams.AddRow(drawParam);
        skies.AddRows(assetParam, drawParam);
        Expect((int)assetParam[920007]["refDrawParamId"].Value == MapSkyDraw.RowFor(14312) && (int)assetParam[920008]["refDrawParamId"].Value == ObjectPort.DrawRowFor(14312),
            "an object that is a sky names a row of the skies'");
        // The eclipse's sky, which no map shows from the start, lies behind every other.
        var eclipse = ObjectPort.ForRows([new ObjectPort.Asset { Ds3Model = "o008960", Index = 7, Name = "AEG920_007", Converted = true, Radius = 13858, Dome = true, OtherState = true }]);
        eclipse.AddRows(assetParam, drawParam);
        Expect((int)assetParam[920007]["refDrawParamId"].Value == MapSkyDraw.OtherStateRow && MapSkyDraw.IsOurs(MapSkyDraw.OtherStateRow) && MapSkyDraw.OtherStateRow > MapSkyDraw.RowFor(14574),
            "a sky of another state of the map is drawn before (behind) DS3's largest dome");
        // Without PartsDrawParam the objects keep the template's row.
        var alone = new PARAM { ParamType = assetDef.ParamType, Rows = [new PARAM.Row(template)] };
        port.AddRows(alone, null);
        Expect((int)alone[920000]["refDrawParamId"].Value == 2046, "no draw rows: the template's draw distance stays");
    }
}
