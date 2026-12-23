using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of the cutscene port: IDs and names, timeline conversion and the scripts' cutscene lines.</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> CutsceneChecks()
    {
        yield return ("cutscenes: DS3 sAA_BB_NNNN moves to the slot's area and block; paths go from remo to cutscene", CutsceneIds);
        yield return ("cutscenes: timelines keep Elden Ring's resource kinds and parameters, rename parts and move the map", CutsceneTimeline);
        yield return ("cutscenes: script lines play converted cutscenes in Elden Ring's forms; others are left out or keep their warp", CutsceneScriptLines);
        yield return ("cutscenes: CutsceneMapIdParam rows place each cutscene on its slot", CutsceneRows);
        yield return ("cutscenes: sound events become Elden Ring's kind 135 form with the cutscene's own IDs; armour to seType 15, speech to its voice", CutsceneSoundEvents);
        yield return ("cutscenes: a timeline with no main audio gets DS3's p<ID*10+n> per cut; events of sounds the bank lacks are stripped", CutsceneSoundAutoAndStrip);
        yield return ("cutscenes: converted timelines take Elden Ring's shape: event fields, timeline Unk10 and full parameter lists", CutsceneShapeConform);
        yield return ("cutscenes: the F1 Cutscenes tab warps to the map in one event and plays the pending cutscene after the load in another; its list names the characters", CutsceneMenuEvents);
        yield return ("cutscenes: the cast resolves to the parts the map places or copies of models it loads (as Elden Ring casts); cutscene-only assets get hidden anchors; DS3 draw settings are left out", CutsceneCastResolve);
        yield return ("cutscenes: each cut's Havok file becomes cutNNNN\\a0000.hkx at ID NNNN*10000; files no cut plays are left out", CutsceneCutFiles);
        yield return ("cutscenes: events keep their own and their parent's timeline numbers when timelines are taken out or added (1.0.460 Friede crash)", CutsceneTimelineRelink);
        yield return ("cutscenes: bones carry the Elden Ring part's name, effect events play converted DS3 effects, a solid model under the decal shader is drawn", CutsceneBonesAndEffects);
        yield return ("cutscenes: a cutscene warp to a player part gets an Elden Ring warp region (Other sphere at the part) and the script points at it", CutsceneWarpRegions);
        yield return ("cutscenes: DS3 light events keep the parameters Elden Ring has (ShadingModel dropped, a spot light's Width/Height become FovH/FovV); events mostly unknown are left out", CutsceneLightParams);
        yield return ("cutscenes: DS3 draw-setting events (199 light set, 215 post-process) become Elden Ring's 197 with both events' choices; light sets in the cutscene's file are listed", CutsceneDrawSettings);
        yield return ("cutscenes: a DS3 light set hung on one part (183/187) becomes Elden Ring's one-part light set (199) and stays off the scene", CutscenePartLights);
        yield return ("cutscenes: an object a DS3 cutscene animates by bones keeps a skeleton of its model nodes", CutsceneNodeSkeleton);
        yield return ("cutscenes: a cut's offset moves by where DS3's map places the collision it is measured from (Twin Princes' intro outside the hall, 1.0.735)", CutsceneAnchors);
        yield return ("cutscenes: each cut names the collision DS3 cast in it as the one it is drawn from (Twin Princes' intro: no hall in its second cut, 1.0.739)", CutsceneHitPartEvents);
        yield return ("cutscenes: Clear played cutscenes lists each cutscene's seen flags (set and checked by its event, parameters followed) and its event's own flag", CutsceneReplayFlags);
    }

    private static void CutsceneHitPartEvents()
    {
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s34_01_0010", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "c5250_0000", ParentIndex = -1, Unk48 = 1, Path = "", Parameters = [] });
        mqb.Resources.Add(new MQB.Resource { Name = "h34_01_00_00_995000", ParentIndex = -1, Unk48 = 1, Path = "", Parameters = [] });
        mqb.Resources.Add(new MQB.Resource { Name = "h34_01_00_00_000100", ParentIndex = -1, Unk48 = 1, Path = "", Parameters = [] });
        mqb.Resources.Add(new MQB.Resource { Name = "h30_00_00_00_995000", ParentIndex = -1, Unk48 = 1, Path = "", Parameters = [] });
        MQB.Cut Cut(string name, int duration, params int[] resources)
        {
            var cut = new MQB.Cut { Name = name, Duration = duration, Timelines = [] };
            foreach (var r in resources)
            {
                var tl = new MQB.Timeline { Unk10 = -1 };
                tl.Events.Add(new MQB.Event { ID = cut.Timelines.Count + 1, ResourceIndex = r, Duration = duration, Unk08 = cut.Timelines.Count, Unk28 = -1 });
                cut.Timelines.Add(tl);
            }
            return cut;
        }
        // The cutscene collision; one the ported map lacks; another map's collision; no collision.
        mqb.Cuts.AddRange([Cut("cut0010", 279, 0, 1), Cut("cut0020", 216, 0, 2), Cut("cut0030", 209, 3), Cut("cut0040", 259, 0)]);
        var map = new MapId(34, 1, 0, 0);
        var cast = CutsceneHitParts.CastCollisions(mqb, map);
        Expect(cast.Count == 2 && cast[mqb.Cuts[0]] == "h34_01_00_00_995000" && cast[mqb.Cuts[1]] == "h34_01_00_00_000100",
            "each cut's cast collision of its own map is found; another map's collision and other parts are not one");
        Expect(CutsceneHitParts.Number("h995000") == 995000 && CutsceneHitParts.Number("h020000") == 20000 && CutsceneHitParts.Number("c5250_0000") is null,
            "a collision part's number is its name's digits (Elden Ring's h020000 is 20000)");
        var links = CutsceneTimelineLinks.Take(mqb);
        var named = new SortedSet<string>();
        int added = CutsceneHitParts.Add(mqb, cast, map, new HashSet<string> { "h995000" }.Contains, named);
        Expect(added == 1 && named.SetEquals(["h995000"]), $"only a collision the ported map has is named ({added})");
        var resource = mqb.Resources.FindIndex(r => r.Unk48 == CutsceneHitParts.Kind);
        Expect(resource == 4 && mqb.Resources[resource].Name == "HitPartsSpecified_1" && mqb.Resources[resource].ParentIndex == -1, "one resource of Elden Ring's kind 237");
        var line = mqb.Cuts[0].Timelines[^1];
        var ev = line.Events.Single();
        Expect(mqb.Cuts[0].Timelines.Count == 3 && ev.ResourceIndex == resource && ev.StartFrame == 0 && ev.Duration == 279 && ev.Unk18 == 101 && ev.Unk1C == 101
               && ev.Transforms.Count == 1 && ev.ID == 3, "its event runs the cut's whole length, shaped like Elden Ring's, under a new event number");
        Expect(string.Join(",", line.Parameters.Select(p => p.Name)) == "areaNo,blockNo,mapNo,altNo,HitParts" && line.Parameters[^1].Value is uint n && n == 995000
               && line.Parameters.Take(4).All(p => p.Value is sbyte v && v == -1), "its timeline names the cutscene's own map (-1) and the collision's number");
        Expect(mqb.Cuts.Skip(1).All(c => c.Timelines.SelectMany(t => t.Events).All(e => e.ResourceIndex != resource)), "the other cuts get none");
        CutsceneTimelineLinks.Relink(mqb, links);
        Expect(ev.Unk08 == 2 && ev.Unk28 == -1 && line.Unk10 == -1, "it is numbered as its own timeline and hangs on nothing");
        Expect(CutsceneHitParts.Add(mqb, cast, map, _ => true) == 1 && mqb.Cuts[0].Timelines.Count == 3, "a cut that names one keeps it; a rerun adds only what is missing");
        var again = MQB.Read(mqb.Write());
        Expect(again.Cuts[0].Timelines[^1].Parameters[^1].Value is uint back && back == 995000, "the timeline reads back with the collision's number");
    }

    private static void CutsceneAnchors()
    {
        // The Twin Princes' intro: DS3 measures each cut's offset from h995000, which the map places off the origin.
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s34_01_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "offset.sib", ParentIndex = -1, Unk48 = CutsceneAnchor.OffsetKind });
        mqb.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266 });
        MQB.Cut Cut(string name)
        {
            var tl = new MQB.Timeline();
            tl.Events.Add(new MQB.Event { ResourceIndex = 0, Duration = 100, Transforms = [new MQB.Transform { Frame = 0, Translation = new(59.12f, 149.27f, 346.34f) }, new MQB.Transform { Frame = 100, Translation = new(59.12f, 149.27f, 346.34f) }] });
            tl.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = 100, Transforms = [new MQB.Transform { Frame = 0, Translation = new(1, 2, 3) }] });
            return new MQB.Cut { Name = name, Duration = 100, Timelines = [tl] };
        }
        mqb.Cuts.AddRange([Cut("cut0010"), Cut("cut0020"), Cut("cut0030"), Cut("cut0040")]);
        var map = new MapId(34, 1, 0, 0);
        Expect(CutsceneAnchor.CollisionPart("h34_01_00_00_995000", map) == "h995000" && CutsceneAnchor.CollisionPart("h30_00_00_00_995000", map) is null
               && CutsceneAnchor.CollisionPart("c5250_0000", map) is null, "a cast collision of this map is its part hNNNNNN; another map's and other parts are not");
        var parts = new Dictionary<string, List<string>>
        {
            ["cut0010"] = ["c5250_0000", "cam0010", "h34_01_00_00_995000"],   // placed off the origin
            ["cut0020"] = ["c5250_0000", "h34_01_00_00_008100"],              // placed at the origin: stays
            ["cut0030"] = ["c5250_0000", "cam0030"],                          // no collision: stays
            ["cut0040"] = ["h34_01_00_00_001210"],                            // turned a quarter about the vertical
        };
        (System.Numerics.Vector3, System.Numerics.Vector3)? Placed(string cast) => cast switch
        {
            "h34_01_00_00_995000" => (new(-17.5f, -3.6f, -6.3f), default),
            "h34_01_00_00_008100" => (default, default),
            "h34_01_00_00_001210" => (new(10, 0, 0), new(0, 90, 0)),
            _ => null,
        };
        var moved = new SortedSet<string>();
        int cuts = CutsceneAnchor.Apply(mqb, parts, Placed, moved);
        System.Numerics.Vector3 At(int cut, int ev = 0, int t = 0) => mqb.Cuts[cut].Timelines[0].Events[ev].Transforms[t].Translation;
        bool Near(System.Numerics.Vector3 a, float x, float y, float z) => System.Numerics.Vector3.Distance(a, new(x, y, z)) < 0.01f;
        Expect(cuts == 2 && moved.Count == 2, $"two cuts moved ({cuts}: {string.Join("; ", moved)})");
        Expect(Near(At(0), 41.62f, 145.67f, 340.04f) && Near(At(0, 0, 1), 41.62f, 145.67f, 340.04f), $"the offset moves by the collision's place, every key ({At(0)})");
        Expect(Near(At(0, 1), 1, 2, 3), "only the offset event moves");
        Expect(Near(At(1), 59.12f, 149.27f, 346.34f) && Near(At(2), 59.12f, 149.27f, 346.34f), "a collision at the origin, or none, leaves the offset");
        Expect(Near(At(3), 10 + 346.34f, 149.27f, -59.12f) && MathF.Abs(mqb.Cuts[3].Timelines[0].Events[0].Transforms[0].Rotation.Y - MathF.PI / 2) < 0.001f,
            $"a turned collision turns the cut about it ({At(3)})");
    }
    private static (MQB Mqb, MQB.Timeline Main, MQB.Timeline Fx, MQB.Timeline Talk, MQB.Timeline Armour) SoundSample()
    {
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s45_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266 });
        mqb.Resources.Add(new MQB.Resource { Name = "カットシーンSE", ParentIndex = -1, Unk48 = 138 });
        mqb.Resources.Add(new MQB.Resource { Name = "SE", ParentIndex = -1, Unk48 = 135 });
        mqb.Resources.Add(new MQB.Resource { Name = "字幕", ParentIndex = -1, Unk48 = 27 });
        mqb.Resources.Add(new MQB.Resource { Name = "動作音　中", ParentIndex = -1, Unk48 = 135 });
        var cut = new MQB.Cut { Name = "cut0010", Duration = 300, Timelines = [] };
        var main = new MQB.Timeline();
        main.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = 300, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 4u), P("seId", MQB.Parameter.DataType.Int, 450000002)] });
        var fx = new MQB.Timeline();
        fx.Events.Add(new MQB.Event { ResourceIndex = 2, StartFrame = 10, Duration = 8, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 4u), P("seId", MQB.Parameter.DataType.Int, 140000050), P("dmypolyId", MQB.Parameter.DataType.Int, 3), P("slotNo", MQB.Parameter.DataType.Int, -1)] });
        fx.Events.Add(new MQB.Event { ResourceIndex = 2, StartFrame = 20, Duration = 8, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 4u), P("seId", MQB.Parameter.DataType.Int, 140000099), P("dmypolyId", MQB.Parameter.DataType.Int, -1), P("slotNo", MQB.Parameter.DataType.Int, -1)] });
        fx.Events.Add(new MQB.Event { ResourceIndex = 2, StartFrame = 30, Duration = 8, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 4u), P("seId", MQB.Parameter.DataType.Int, 140000050), P("dmypolyId", MQB.Parameter.DataType.Int, -1), P("slotNo", MQB.Parameter.DataType.Int, -1)] });
        var talk = new MQB.Timeline();
        talk.Events.Add(new MQB.Event { ResourceIndex = 3, StartFrame = 40, Duration = 90, Parameters = [P("talkParamId", MQB.Parameter.DataType.Int, 45001000), P("dmypolyId", MQB.Parameter.DataType.Int, -1)] });
        talk.Events.Add(new MQB.Event { ResourceIndex = 3, StartFrame = 140, Duration = 90, Parameters = [P("talkParamId", MQB.Parameter.DataType.Int, 777), P("dmypolyId", MQB.Parameter.DataType.Int, -1)] });
        var armour = new MQB.Timeline();
        armour.Events.Add(new MQB.Event { ResourceIndex = 4, StartFrame = 5, Duration = 20, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 9u), P("seId", MQB.Parameter.DataType.Int, 100), P("dmypolyId", MQB.Parameter.DataType.Int, -1), P("slotNo", MQB.Parameter.DataType.Int, -1)] });
        cut.Timelines.AddRange([main, fx, talk, armour]);
        mqb.Cuts.Add(cut);
        return (mqb, main, fx, talk, armour);
    }

    private static void CutsceneSoundEvents()
    {
        var known = new HashSet<string> { "p450000002", "p140000050", "v004005000" };
        int Id(MQB.Event e) => (int)e.Parameters.First(p => p.Name == "seId").Value;
        uint Type(MQB.Event e) => (uint)e.Parameters.First(p => p.Name == "seType").Value;
        int? Voice(int t) => t == 45001000 ? 4005000 : null;

        var (mqb, main, fx, talk, armour) = SoundSample();
        var plan = CutsceneSound.Prepare(mqb, "s19_70_0000", 2, known.Contains, Voice);
        Expect(mqb.Resources[1].Unk48 == 135, "cutscene SE resource becomes kind 135");
        Expect(Id(main.Events[0]) == 990_002_000 && main.Events[0].Parameters.Count == 5 && main.Events[0].Parameters[4].Name == "IsForceRefLocalPlayerEquipData",
            "main audio: first new ID of cutscene 2, Elden Ring's five parameters");
        Expect(fx.Events.Count == 2 && Id(fx.Events[0]) == 990_002_001 && Id(fx.Events[1]) == 990_002_001 && (int)fx.Events[0].Parameters[2].Value == 3,
            "an effect sound keeps its dummy poly; the same sound twice gets one ID; an unknown one is left out");
        Expect(Type(armour.Events[0]) == 15 && Id(armour.Events[0]) == 100, "armour movement: DS3 seType 9 -> 15");
        Expect(plan.Main == 1 && plan.Effects == 2 && plan.Armour == 1, plan.ToString());

        // Subtitles: the subtitle stays a kind 27 event, its voice goes in the bank as Play_v<new ID>.
        Expect(talk.Events.Count == 2 && talk.Events.All(e => e.ResourceIndex == 3) && mqb.Resources.Count == 5,
            "subtitles stay on their kind 27 resource; no sound resource is added for them");
        Expect(plan.VoiceOfTalk.Count == 1 && plan.VoiceOfTalk[45001000] == 990_002_002 && plan.VoiceIds.SetEquals([990_002_002]) && plan.Voices == 1 && plan.Dropped == 1,
            plan.ToString());
        var lines = CutsceneSubtitles.Prepare(mqb, 2, t => t == 45001000 ? "Words" : null, plan.VoiceOfTalk, out int noText);
        int TalkId(MQB.Event e) => (int)e.Parameters.First(p => p.Name == "talkParamId").Value;
        Expect(noText == 1 && talk.Events.Count == 1 && TalkId(talk.Events[0]) == CutsceneSubtitles.RowId(2, 0) && CutsceneSubtitles.RowId(2, 0) == 1_100_002_000,
            $"a subtitle points at the port's row (cutscene 2, line 0); one with no DS3 words is left out ({noText})");
        Expect(lines.Count == 1 && lines[0] is { RowId: 1_100_002_000, Ds3Talk: 45001000, VoiceId: 990_002_002, Words: "Words" }, string.Join(" ", lines));
        Expect(CutsceneSubtitles.IsOurs(1_100_002_000) && !CutsceneSubtitles.IsOurs(TalkPort.TextBase + 5) && !CutsceneSubtitles.IsOurs(CutsceneSubtitles.TemplateRow),
            "the cutscenes' rows don't overlap the talk port's or Elden Ring's");

        // The rewritten timeline survives the cutscene port's filter of Elden Ring kinds and parameters.
        var catalog = new CutscenePort.Catalog();
        var er = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s10_00_0050", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        er.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266 });
        er.Resources.Add(new MQB.Resource { Name = "SE_1", ParentIndex = -1, Unk48 = 135 });
        er.Resources.Add(new MQB.Resource { Name = "字幕", ParentIndex = -1, Unk48 = 27 });
        var erCut = new MQB.Cut { Name = "cut0010", Duration = 100, Timelines = [] };
        var erTl = new MQB.Timeline();
        erTl.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = 100, Parameters = CutsceneSound.SoundParams(4, 100000500) });
        erTl.Events.Add(new MQB.Event { ResourceIndex = 2, StartFrame = 10, Duration = 50, Parameters = [P("talkParamId", MQB.Parameter.DataType.Int, 2003000), P("dmypolyId", MQB.Parameter.DataType.Int, -1)] });
        erCut.Timelines.Add(erTl);
        er.Cuts.Add(erCut);
        catalog.Add(er);
        var stats = CutscenePort.ConvertMqb(mqb, "s45_00_0000", "s19_70_0000", _ => null, MapId.Parse("m45_00_00_00"), MapId.Parse("m19_70_00_00"), catalog);
        Expect(stats.EventsDropped == 0 && talk.Events.Count == 1, $"sound and subtitle events kept by the filter ({stats.EventsDropped} dropped)");
    }

    private static void CutsceneSoundAutoAndStrip()
    {
        // s40_00_0000: no sound events at all; DS3 has p400000001 and p400000002 (numbers from 1: cuts 0 and 1).
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s40_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266 });
        foreach (var (name, frames) in new[] { ("cut0010", 200), ("cut0020", 150) })
        {
            var cut = new MQB.Cut { Name = name, Duration = frames, Timelines = [] };
            var tl = new MQB.Timeline { Unk10 = 7 };
            tl.Events.Add(new MQB.Event { ID = 4, ResourceIndex = 0, Duration = frames, Unk20 = 1 });
            cut.Timelines.Add(tl);
            mqb.Cuts.Add(cut);
        }
        var known = new HashSet<string> { "p400000001", "p400000002", "p400000010" };
        var plan = CutsceneSound.Prepare(mqb, "s45_01_0000", 9, known.Contains, _ => null);
        Expect(plan.Main == 2 && plan.Auto == 2 && plan.Sounds.Count == 2 && plan.Sounds["p400000001"] == 990_009_000, plan.ToString());
        var added = mqb.Cuts.Select(c => c.Timelines.Last().Events.Single()).ToList();
        Expect(mqb.Resources[^1].Name == "SE_main" && mqb.Resources[^1].Unk48 == 135 && added.All(e => e.ResourceIndex == mqb.Resources.Count - 1),
            "a new SE_main sound resource");
        Expect(added[0].StartFrame == 0 && added[0].Duration == 200 && added[1].Duration == 150 && added[0].ID == 5 && added[1].ID == 6 && added[0].Unk20 == 1
               && mqb.Cuts[0].Timelines.Last().Unk10 == 7, "one event per cut from its start, new IDs, fields like the cut's first event");
        Expect((int)added[0].Parameters[1].Value == 990_009_000 && (int)added[1].Parameters[1].Value == 990_009_001, "p...1 on cut 0, p...2 on cut 1");

        // A timeline that names its main audio gets nothing added.
        var named = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s40_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        named.Resources.Add(new MQB.Resource { Name = "カットシーンSE", ParentIndex = -1, Unk48 = 138 });
        var namedCut = new MQB.Cut { Name = "cut0010", Duration = 100, Timelines = [new MQB.Timeline()] };
        namedCut.Timelines[0].Events.Add(new MQB.Event { ResourceIndex = 0, Duration = 100, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 4u), P("seId", MQB.Parameter.DataType.Int, 400000001)] });
        named.Cuts.Add(namedCut);
        var namedPlan = CutsceneSound.Prepare(named, "s45_01_0000", 9, known.Contains, _ => null);
        Expect(namedPlan.Auto == 0 && namedPlan.Main == 1 && named.Cuts[0].Timelines.Count == 1, "no main audio added when the timeline has its own");

        // Friede's cutscenes: the timeline names p...2 on cut 1 but not p...1, the first cut's audio DS3 plays by itself.
        var mixed = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s40_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mixed.Resources.Add(new MQB.Resource { Name = "カットシーンSE", ParentIndex = -1, Unk48 = 138 });
        foreach (var name in new[] { "cut0010", "cut0020" })
            mixed.Cuts.Add(new MQB.Cut { Name = name, Duration = 100, Timelines = [new MQB.Timeline()] });
        mixed.Cuts[1].Timelines[0].Events.Add(new MQB.Event { ResourceIndex = 0, Duration = 100, Parameters = [P("seType", MQB.Parameter.DataType.UInt, 4u), P("seId", MQB.Parameter.DataType.Int, 400000002)] });
        var mixedPlan = CutsceneSound.Prepare(mixed, "s45_01_0000", 9, known.Contains, _ => null);
        Expect(mixedPlan.Auto == 1 && mixedPlan.Main == 2 && mixed.Cuts[0].Timelines.Count == 2 && mixed.Cuts[1].Timelines.Count == 1
               && (int)mixed.Cuts[0].Timelines[1].Events[0].Parameters[1].Value == mixedPlan.Sounds["p400000001"],
            $"the first cut's unnamed audio is added beside the named ones: {mixedPlan}");

        // Strip: a sound the bank couldn't build loses its events; the others stay.
        var bnd = new BND4();
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, "s45_01_0000.mqb", mqb.Write()));
        int removed = CutsceneSound.Strip(bnd, new HashSet<int> { 990_009_001 });
        var back = MQB.Read(bnd.Files[0].Bytes);
        var left = back.Cuts.SelectMany(c => c.Timelines).SelectMany(t => t.Events).Where(e => e.Parameters.Any(p => p.Name == "seId")).ToList();
        Expect(removed == 1 && left.Count == 1 && (int)left[0].Parameters[1].Value == 990_009_000, $"strip removed {removed}, {left.Count} left");
        Expect(back.Cuts[1].Timelines.Count == 1 && back.Cuts[0].Timelines.Count == 2 && !CutsceneTimelineLinks.Problems(back).Any(),
            "the timeline the strip emptied goes; the rest are renumbered: " + string.Join("; ", CutsceneTimelineLinks.Problems(back)));
    }

    private static MQB ShapeSample(string name, int cutFrames, bool er)
    {
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = name, Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "offset.sib", ParentIndex = -1, Unk48 = 265 });
        mqb.Resources.Add(new MQB.Resource { Name = "c1000_0000", ParentIndex = -1, Unk48 = 1 });
        var cut = new MQB.Cut { Name = "cut0010", Duration = cutFrames, Timelines = [] };
        var off = new MQB.Timeline();
        off.Events.Add(new MQB.Event { ResourceIndex = 0, Duration = cutFrames + 1, Unk18 = er ? cutFrames + 1 : 0, Unk1C = er ? cutFrames + 1 : 0, Unk28 = er ? -1 : 0 });
        var part = new MQB.Timeline
        {
            Unk10 = er ? 1 : 0,
            Parameters = er
                ? [P("areaNo", MQB.Parameter.DataType.Int, -1), P("blockNo", MQB.Parameter.DataType.Int, -1), P("mapNo", MQB.Parameter.DataType.Int, -1), P("equipDispType", MQB.Parameter.DataType.Int, 0)]
                : [P("areaNo", MQB.Parameter.DataType.Int, 45), P("blockNo", MQB.Parameter.DataType.Int, 0)],
        };
        part.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = cutFrames + 1, Parameters = [P("ZSortOffset", MQB.Parameter.DataType.Float, 0f)] });
        if (!er)
        {
            // DS3 events that run past the cut's end, or start after it, and a cut Unk44 Elden Ring never uses.
            part.Events.Add(new MQB.Event { ResourceIndex = 1, StartFrame = cutFrames - 5, Duration = 30, Parameters = [P("ZSortOffset", MQB.Parameter.DataType.Float, 0f)] });
            part.Events.Add(new MQB.Event { ResourceIndex = 1, StartFrame = cutFrames + 4, Duration = 10, Parameters = [P("ZSortOffset", MQB.Parameter.DataType.Float, 0f)] });
            cut.Unk44 = 2;
        }
        cut.Timelines.AddRange([off, part]);
        mqb.Cuts.Add(cut);
        return mqb;
    }

    private static void CutsceneShapeConform()
    {
        var shape = CutsceneShape.Learn(Enumerable.Range(0, 8).Select(i => ShapeSample($"s10_00_00{i}0", 100 + i * 7, er: true)));
        var ds3 = ShapeSample("s45_00_0000", 300, er: false);
        var before = shape.Check(ds3);
        Expect(shape.NeverPastCut(1) && shape.CutUnk44 is { Value: 0, Holds: true }, "learned: Elden Ring's kind 1 events never end after their cut; cut Unk44 0");
        Expect(before.Any(l => l.Contains("ends after its cut")) && before.Any(l => l.Contains("cut Unk44 2")), string.Join(" | ", before));
        Expect(before.Any(l => l.Contains("kind 265 event Unk18")) && before.Any(l => l.Contains("kind 1 timeline params")) && !before.Any(l => l.Contains("Unk10")),
            string.Join(" | ", before));
        int changed = shape.Conform(ds3);
        var after = shape.Check(ds3);
        Expect(after.Count == 0, $"{changed} changes, left: {string.Join(" | ", after)}");
        var off = ds3.Cuts[0].Timelines[0].Events[0];
        Expect(off.Unk18 == 301 && off.Unk1C == 301, $"offset event fields follow the cut ({off.Unk18} {off.Unk1C})");
        Expect(off.Unk28 == 0, $"Unk28 is a timeline link, left to CutsceneTimelineLinks ({off.Unk28})");
        var tl = ds3.Cuts[0].Timelines[1];
        Expect(tl.Unk10 == 0 && string.Join(",", tl.Parameters.Select(p => p.Name)) == "areaNo,blockNo,mapNo,equipDispType"
               && (int)tl.Parameters[0].Value == 45 && (int)tl.Parameters[2].Value == -1 && (int)tl.Parameters[3].Value == 0,
            "part timeline: its parent link (Unk10) left to CutsceneTimelineLinks; DS3's map kept, Elden Ring's other parameters added at its usual values, in its order");
        Expect(ds3.Cuts[0].Unk44 == 0, "cut Unk44 set to Elden Ring's 0");
        Expect(tl.Events.Count == 2 && tl.Events[1].StartFrame == 295 && tl.Events[1].Duration == 6,
            $"an event past the cut is cut short to cut + 1 (301), one starting after it is left out ({string.Join(" ", tl.Events.Select(x => $"{x.StartFrame}+{x.Duration}"))})");
    }

    private static void CutsceneMenuEvents()
    {
        var slot = MapId.Parse("m19_70_00_00");
        var infos = new[]
        {
            new CutscenePort.Info("s45_00_0010", "s19_70_0010", slot, [], 12.5),
            new CutscenePort.Info("s45_00_0000", "s19_70_0000", slot, ["c6010", "c6020"], 46),
            new CutscenePort.Info("s30_00_0000", "s45_01_0000", MapId.Parse("m45_01_00_00"), [], 10), // map not ported: left out
        };
        var maps = new Dictionary<MapId, (string Name, uint StartEntity)> { [slot] = ("Painted World of Ariandel", 19700990u) };
        var entries = CutsceneMenu.Entries(infos, maps, m => m == "c6020" ? "Sister Friede" : null);
        Expect(entries.Count == 2 && entries[0].ErName == "s19_70_0000" && entries[0].Index == 0 && entries[1].Index == 1, "entries in name order, unported maps left out");
        Expect(entries[0].Label == "Sister Friede, c6010" && entries[1].Label == "cutscene 0010", entries[0].Label + " / " + entries[1].Label);

        var common = new EMEVD { Format = EMEVD.Game.Sekiro };
        common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        CutsceneMenu.AddEvents(common, entries);
        CutsceneMenu.AddEvents(common, entries); // again: replaced, not doubled
        var e = common.Events.Single(x => x.ID == CutsceneMenu.EventId(0));
        var p = common.Events.Single(x => x.ID == CutsceneMenu.PlayEventId(0));
        Expect(common.Events.Count(x => CutsceneMenu.IsMenuEvent(x.ID)) == 4, "a request and a play event per cutscene");
        Expect(common.Events[0].Instructions.Count(i => i.Bank == 2000) == 4, "started once each from the constructor");
        var warp = e.Instructions.Single(i => i.Bank == 2003 && i.ID == 14);
        Expect(warp.ArgData[0] == 19 && warp.ArgData[1] == 70 && BitConverter.ToUInt32(warp.ArgData, 4) == 19700990, "warps to the map's start point");
        Expect(e.Instructions.All(i => i.Bank != 2002) && e.Instructions.Any(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == CutsceneMenu.PendingFlag(0) && i.ArgData[8] == 1),
            "the request marks the cutscene pending and plays nothing itself");
        Expect(e.Instructions.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == CutsceneMenu.PendingFlag(0)) < e.Instructions.IndexOf(warp), "pending before the warp");
        var play = p.Instructions.Single(i => i.Bank == 2002);
        Expect(play.ID == 11 && play.ArgData.Length == 28 && BitConverter.ToInt32(play.ArgData, 0) == 19700000 && BitConverter.ToUInt32(play.ArgData, 4) == 0
               && BitConverter.ToUInt32(play.ArgData, 8) == 19700990 && BitConverter.ToInt32(play.ArgData, 12) == 19700000 && BitConverter.ToUInt32(play.ArgData, 16) == 10000,
            "plays the cutscene to the player and warps back to the start point (2002[11], Elden Ring's own form)");
        var loaded = p.Instructions.Single(i => i.Bank == 3 && i.ID == 30);
        Expect(loaded.ArgData[0] == 0 && loaded.ArgData[1] == 19 && loaded.ArgData[2] == 70, "waits for the map to load");
        Expect(BitConverter.ToUInt32(p.Instructions[0].ArgData, 4) == CutsceneMenu.PendingFlag(0) && p.Instructions[0].Bank == 1003, "the play event waits for the pending flag");
        var clear = p.Instructions.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == CutsceneMenu.PendingFlag(0) && i.ArgData[8] == 0);
        Expect(p.Instructions.IndexOf(loaded) < clear && clear < p.Instructions.IndexOf(play), "map loaded, pending cleared, then play");
        Expect(BitConverter.ToUInt32(e.Instructions[0].ArgData, 4) == CutsceneMenu.RequestFlag(0), "waits for its request flag");
        Expect(CutsceneMenu.PendingFlag(0) == 1039290300 && CutsceneMenu.PlayEventId(0) == 1039291700 && CutsceneMenu.IsMenuEvent(1039291700) && !CutsceneMenu.IsMenuEvent(1039291600),
            "pending flag in the saved range, play event IDs");
        var lines = CutsceneMenu.ListLines(entries).ToList();
        Expect(lines.Count == 3 && lines[1] == $"s45_00_0000\ts19_70_0000\tPainted World of Ariandel\tSister Friede, c6010\t46\t{CutsceneMenu.RequestFlag(0)}\t{CutsceneMenu.PendingFlag(0)}", lines[1]);
        var withFlags = CutsceneMenu.ListLines(entries, new Dictionary<int, SortedSet<uint>> { [19700000] = [19700801, 19705810] }).ToList();
        Expect(withFlags[1].EndsWith($"\t{CutsceneMenu.PendingFlag(0)} 19700801 19705810") && withFlags[2].EndsWith($"\t{CutsceneMenu.PendingFlag(1)}"), withFlags[1] + " / " + withFlags[2]);
        Expect(CutsceneMenu.RequestFlag(0) == 1039292300 && CutsceneMenu.EventId(0) == 1039291300, "flag and event IDs");
    }

    private static void CutsceneIds()
    {
        Expect(CutscenePort.IdOf("s45_00_0010") == 45000010, "IdOf");
        Expect(CutscenePort.Name(19700010) == "s19_70_0010", CutscenePort.Name(19700010));
        Expect(CutscenePort.ErId(45000031, MapId.Parse("m19_70_00_00")) == 19700031, "ErId");
        Expect(CutscenePort.PackedMap(MapId.Parse("m19_70_00_00")) == 19700000, "PackedMap");
        var path = CutscenePort.RePath(@"N:\FDP\data\Model\remo\scn\s45_00_0000\cut0010\hkx\a0000.HKT", "s45_00_0000", "s19_70_0000");
        Expect(path == @"N:\GR\data\Model\cutscene\scn\s19_70_0000\cut0010\hkx\a0000.HKT", path);
        var file = CutscenePort.RePath(@"N:\FDP\data\INTERROOT_win64\remo\s45_00_0000\s45_00_0000.mqb", "s45_00_0000", "s19_70_0000");
        Expect(file == @"N:\GR\data\INTERROOT_win64\cutscene\s19_70_0000\s19_70_0000.mqb", file);
        var rename = CutscenePort.Renamer(new Dictionary<string, string> { ["c6020_0000"] = "c6020_9000", ["o459020_0000"] = "AEG099_001_9000" });
        Expect(rename("c6020_0000") == "c6020_9000" && rename("cam0010") is null && rename("c0000_0000") is null, "part renames");
        Expect(rename("o459020") == "AEG099", "a renamed part's model");
        Expect(CutsceneCast.CutFileId("cut0145") == 1_450_000 && CutsceneCast.CutFileId("cut0011") == 110_000 && CutsceneCast.CutFileId("standby") == -1, "Elden Ring cut file IDs");
    }

    private static void CutsceneCastResolve()
    {
        // Friede's intro as DS3 names it (cutscene-survey 2026-11-12): placed parts, an object in another state, a collision.
        var partNames = new Dictionary<string, string> { ["c6020_0000"] = "c7120_9000", ["o459020_0000"] = "AEG920_001_9000", ["c3000_0001"] = "c7000_9000" };
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "c7120", "c7000", "c7010", "AEG920_001", "c4750" };
        var resolve = CutsceneCast.Resolver(partNames, m => m == "c6010" ? "c7010" : null, models.Contains);
        Expect(resolve("c6020_0000") == "c7120_9000", "a placed part takes its map name");
        Expect(resolve("o459020_8000") == "AEG920_001_8000", "another instance of a placed model is a spawned copy (s19_00_0010 casts AEG228_215_0001, m19 places _1000+)");
        Expect(resolve("c3000_0005") == "c7000_0005", "a copy of a placed character too (s14_00_0000 casts c2040_0000+, m14 places c2040_9000+)");
        Expect(resolve("c6010_0001") is null, "a character whose model the map doesn't place is left out");
        Expect(resolve("c0000_0013") is null, "a c0000 part that isn't the player and isn't placed is left out");
        Expect(resolve("c3000_0001") == "c7000_9000", "a placed character keeps its map name");
        Expect(resolve("h45_00_00_00_008100") is null && resolve("o459200_8000") is null && resolve("c9999_0000") is null, "a collision, an unported object or character: no model");
        Expect(resolve("c0000_0000") == "c0000_0000" && resolve("cam0010") == "cam0010" && resolve("d0003_0004") == "d0003_0004", "player, camera and dummies keep their names");
        Expect(resolve("c4750_0000") is null, "an Elden Ring model's name that isn't placed on the map is left out");
        Expect(CutsceneCast.ModelOf("AEG920_001_9000") == "AEG920_001" && CutsceneCast.ModelOf("c7120_9000") == "c7120" && CutsceneCast.ModelOf("o459020_0000") is null, "models of names");

        // Cutscene-only models (High Wall's s30_00_0000, 2026-11-22 port log): objects no map places and map pieces of
        // another map, both built as assets by the object port and found through its table.
        Expect(CutsceneCast.CastModel("o007010_0002") == "o007010" && CutsceneCast.CastModel("m31_00_00_00_005810_1000") == "m31_00_00_00_005810"
               && CutsceneCast.CastModel("h30_00_00_00_995000") is null && CutsceneCast.CastModel("c1100_0000") is null && CutsceneCast.CastModel("d0200_0000") is null,
            "cast models: objects and map pieces only");
        Expect(CutsceneCast.Ds3ModelPath("m31_00_00_00_005810") == "/map/m31_00_00_00/m31_00_00_00_005810.mapbnd.dcx"
               && CutsceneCast.Ds3ModelPath("o007010") == "/obj/o007010.objbnd.dcx", "cast models: DS3 binders");
        var castAssets = new Dictionary<string, string> { ["o007010"] = "AEG920_400", ["m31_00_00_00_005810"] = "AEG920_401" };
        var models2 = new HashSet<string>(models, StringComparer.OrdinalIgnoreCase) { "AEG920_400", "AEG920_401" };
        // Placed for the cutscene by the map port (Elden Ring casts only map parts, CutsceneCast.OnlyPlaced).
        var placedForCutscene = new Dictionary<string, string>(partNames) { ["(cutscene part 1)"] = "AEG920_400_0002", ["(cutscene part 2)"] = "AEG920_401_1000" };
        var resolve2 = CutsceneCast.Resolver(placedForCutscene, _ => null, models2.Contains, m => castAssets.GetValueOrDefault(m));
        Expect(resolve2("o007010_0002") == "AEG920_400_0002", "a cutscene-only object takes its built asset");
        Expect(resolve2("m31_00_00_00_005810_1000") == "AEG920_401_1000", "a cutscene's map piece takes its built asset");
        Expect(resolve2("o007030_0000") is null, "a cast object with no asset is still left out");
        // Not placed anywhere on the map: the cast keeps its copy and the model gets a hidden anchor part.
        var anchors = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var resolve3 = CutsceneCast.Resolver(partNames, _ => null, models2.Contains, m => castAssets.GetValueOrDefault(m), anchors);
        Expect(resolve3("o007010_0002") == "AEG920_400_0002" && resolve3("m31_00_00_00_005810_1000") == "AEG920_401_1000" && anchors.SetEquals(["AEG920_400", "AEG920_401"]),
            "cutscene-only assets are kept and listed for anchors");
        Expect(resolve3("c4750_0000") is null && anchors.Count == 2, "characters get no anchor");
        var anchorMsb = new MSBE();
        anchorMsb.Parts.Players.Add(new MSBE.Part.Player { Name = "c0000_9000", ModelName = "c0000", Position = new Vector3(5, 6, 7) });
        anchorMsb.Parts.Assets.Add(new MSBE.Part.Asset { Name = "AEG920_401_9950", ModelName = "AEG920_999" });
        var placedAnchors = CutsceneCast.PlaceAnchors(anchorMsb, anchors);
        var a0 = anchorMsb.Parts.Assets.First(a => a.ModelName == "AEG920_400");
        Expect(placedAnchors.SequenceEqual(["AEG920_400_9950", "AEG920_401_9951"]) && a0.Position == new Vector3(5, 6 - CutsceneCast.AnchorDepth, 7) && a0.EntityID == 0
               && a0.Unk1.DrawGroups.All(g => g == 0) && a0.Unk1.DisplayGroups.All(g => g == 0) && anchorMsb.Models.Assets.Count == 2
               && anchorMsb.Models.Assets[0].SibPath == @"N:\GR\data\Asset\Environment\geometry\AEG920\AEG920_400\sib\AEG920_400.sib",
            $"one hidden part per model far below the player part, free instance numbers ({string.Join(" ", placedAnchors)})");
        Expect(CutsceneCast.PlaceAnchors(anchorMsb, anchors).Count == 0, "a model the map already has a part of gets none");

        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "NEW_SCENE", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266, Path = @"N:\FDP\data\Model\remo\scn\s45_00_0000\cut0010\hkx\a0000.HKT" }); // 0
        mqb.Resources.Add(new MQB.Resource { Name = "c6020_0000", ParentIndex = 0, Unk48 = 1 });                  // 1 kept, renamed
        mqb.Resources.Add(new MQB.Resource { Name = "h45_00_00_00_008100", ParentIndex = 0, Unk48 = 1 });         // 2 left out
        mqb.Resources.Add(new MQB.Resource { Name = "under the collision", ParentIndex = 2, Unk48 = 103 });       // 3 left out with it
        mqb.Resources.Add(new MQB.Resource { Name = "インゲーム描画", ParentIndex = -1, Unk48 = 239 });             // 4 DS3 draw setting
        mqb.Resources.Add(new MQB.Resource { Name = "SE", ParentIndex = -1, Unk48 = 135 });                        // 5
        var cut = new MQB.Cut { Name = "cut0010", Duration = 100, Timelines = [] };
        MQB.Timeline Tl(params int[] res)
        {
            var tl = new MQB.Timeline();
            foreach (var r in res)
                tl.Events.Add(new MQB.Event { ResourceIndex = r, Duration = 100 });
            return tl;
        }
        cut.Timelines.AddRange([Tl(0), Tl(1), Tl(2), Tl(3), Tl(4), Tl(5, 5)]);
        mqb.Cuts.Add(cut);
        var stats = new CutsceneCast.CastStats();
        var drop = CutsceneCast.Unplayable(mqb, resolve, stats);
        Expect(drop.SetEquals([2, 3, 4]), $"left out: the collision, what hangs under it, the draw setting ({string.Join(",", drop)})");
        Expect(stats.Kept == 1 && stats.Renamed == 1 && stats.LeftOut.Single() == "h45_00_00_00_008100" && stats.DrawLeftOut == 1, stats.ToString());
        CutsceneCast.Remove(mqb, drop);
        Expect(mqb.Resources.Count == 3 && mqb.Resources[2].Name == "SE" && mqb.Resources[1].ParentIndex == 0, "resources re-indexed");
        Expect(cut.Timelines.Count == 3 && cut.Timelines[2].Events.All(e => e.ResourceIndex == 2), "their timelines go, the others point at the moved indices");

        // Through the whole binder conversion with an Elden Ring catalog that knows every kind.
        var catalog = new CutscenePort.Catalog();
        foreach (var k in new[] { 1, 103, 135, 239, 266 })
            catalog.Kinds.Add(k);
        var ds3 = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "NEW_SCENE", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        ds3.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266, Path = @"N:\FDP\data\Model\remo\scn\s45_00_0000\cut0010\hkx\a0000.HKT" });
        ds3.Resources.Add(new MQB.Resource { Name = "c6020_0000", ParentIndex = 0, Unk48 = 1 });
        ds3.Resources.Add(new MQB.Resource { Name = "h45_00_00_00_008100", ParentIndex = 0, Unk48 = 1 });
        var c2 = new MQB.Cut { Name = "cut0010", Duration = 100, Timelines = [Tl(0), Tl(1), Tl(2)] };
        ds3.Cuts.Add(c2);
        var bnd = new BND4();
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 100_000_000, @"N:\FDP\data\INTERROOT_win64\remo\s45_00_0000\s45_00_0000.mqb", ds3.Write()));
        var side = new CutscenePort.ErSide { Layout = new BND4(), Compression = new DCX.DcxDfltCompressionInfo(DCX.DfltCompressionPreset.DCX_DFLT_11000_44_9), Havok = new CutscenePort.HavokTemplate { Hkx = [] }, Catalog = catalog };
        var (outBnd, outStats) = CutscenePort.ConvertBinder(bnd, "s45_00_0000", "s19_70_0000", _ => null, MapId.Parse("m45_00_00_00"), MapId.Parse("m19_70_00_00"), side, null, resolve);
        var outMqb = MQB.Read(outBnd.Files.Single().Bytes);
        Expect(outMqb.Resources.Select(r => r.Name).SequenceEqual(["a0000.HKT", "c7120_9000"]), string.Join(" ", outMqb.Resources.Select(r => r.Name)));
        Expect(outStats.Cast.LeftOut.Count == 1 && outMqb.Cuts[0].Timelines.Count == 2, outStats.Cast.ToString());
        Expect(!CutsceneTimelineLinks.Problems(outMqb).Any(), "every event's timeline numbers inside its cut after the binder conversion: "
            + string.Join("; ", CutsceneTimelineLinks.Problems(outMqb)));
    }

    private static void CutsceneTimelineRelink()
    {
        // offset.sib, the cut's Havok timeline on it, part A and part B on that, an effect on B, an effect on A.
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s45_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        foreach (var (name, kind) in new[] { ("offset.sib", 265), ("a0000.HKT", 266), ("c6020_0000", 1), ("h45_00_00_00_008100", 1), ("sfx_b", 103), ("sfx_a", 103) })
            mqb.Resources.Add(new MQB.Resource { Name = name, ParentIndex = -1, Unk48 = kind });
        var cut = new MQB.Cut { Name = "cut0010", Duration = 100, Timelines = [] };
        int[] hangsOn = [-1, 0, 1, 1, 3, 2];
        for (int i = 0; i < hangsOn.Length; i++)
        {
            // As in every DS3 and Elden Ring timeline: its Unk10 is the parent its events' Unk28 names.
            var tl = new MQB.Timeline { Unk10 = hangsOn[i] };
            tl.Events.Add(new MQB.Event { ID = i, ResourceIndex = i, Duration = 100, Unk08 = i, Unk28 = hangsOn[i] });
            cut.Timelines.Add(tl);
        }
        mqb.Cuts.Add(cut);
        var before = CutsceneTimelineLinks.Take(mqb);
        // Cutscene sound adds a timeline as CutsceneSound does (fields copied from the cut's first events).
        var sound = new MQB.Timeline();
        sound.Events.Add(new MQB.Event { ID = 9, ResourceIndex = 5, Duration = 100, Unk08 = 0, Unk28 = 1 });
        cut.Timelines.Add(sound);
        CutsceneCast.Remove(mqb, new HashSet<int> { 3 });
        Expect(cut.Timelines.Count == 6 && CutsceneTimelineLinks.Problems(mqb).Any(), "taking B out leaves numbers pointing past their timelines (1.0.460's crash)");
        var result = CutsceneTimelineLinks.Relink(mqb, before);
        var events = cut.Timelines.Select(t => t.Events.Single()).ToList();
        Expect(events.Select(e => e.ID).SequenceEqual([0, 1, 2, 5, 9]), $"B's effect goes with B ({string.Join(",", events.Select(e => e.ID))}, {result})");
        Expect(events.Select(e => e.Unk08).SequenceEqual([0, 1, 2, 3, 4]), "Unk08: the event's own timeline");
        Expect(events.Select(e => e.Unk28).SequenceEqual([-1, 0, 1, 2, 1]), $"Unk28: the same timeline as before ({string.Join(",", events.Select(e => e.Unk28))})");
        Expect(cut.Timelines.Select(t => t.Unk10).SequenceEqual([-1, 0, 1, 2, 1]), $"timeline Unk10 renumbered with its events' Unk28 ({string.Join(",", cut.Timelines.Select(t => t.Unk10))}; 1.0.549's Friede/Cathedral hang)");
        Expect(result.EventsDropped == 1 && result.TimelinesDropped == 1 && !CutsceneTimelineLinks.Problems(mqb).Any(), result.ToString());
        // The shape rules never touch the link fields.
        Expect(CutsceneShape.IsLink(0) && CutsceneShape.IsLink(5) && !CutsceneShape.IsLink(2), "Unk08/Unk28 are links");
    }

    private static void CutsceneBonesAndEffects()
    {
        // Bone names: DS3's boss "c6020_0000_Pelvis", DS3's player "c0000_0000Pelvis" (no underscore), Elden Ring's "c0000_0000_Pelvis".
        Expect(CutscenePort.BareBone("c6020_0000_Pelvis", "c6020_0000") == "Pelvis" && CutscenePort.BareBone("c0000_0000Pelvis", "c0000_0000") == "Pelvis"
               && CutscenePort.BareBone("c0000_0000_Pelvis", "c0000_0000") == "Pelvis", "a bone without its part, with or without DS3's underscore");
        Expect(CutscenePort.BareBone("c6020_0000", "c6020_0000") == "" && CutscenePort.BareBone("Master", "c6020_0000") == "Master", "the root is the part; other names are kept");
        Expect(CutscenePort.PartBone("Pelvis", "c7126_9000") == "c7126_9000_Pelvis" && CutscenePort.PartBone("", "c7126_9000") == "c7126_9000", "a bone under the Elden Ring part's name");

        // Effect events: a converted effect is played under its new ID; one that didn't convert goes, and its emptied timeline with it.
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s30_00_0010", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        foreach (var (name, kind) in new[] { ("offset.sib", 265), ("a0001.HKT", 266), ("d0200_1000", 1), ("Custom96_1", 103), ("Custom96_2", 103) })
            mqb.Resources.Add(new MQB.Resource { Name = name, ParentIndex = -1, Unk48 = kind });
        var cut = new MQB.Cut { Name = "cut0011", Duration = 100, Timelines = [] };
        int[] hangsOn = [-1, 0, 1, 2, 2];
        for (int i = 0; i < hangsOn.Length; i++)
        {
            var tl = new MQB.Timeline();
            var ev = new MQB.Event { ID = i, ResourceIndex = i, Duration = 100, Unk08 = i, Unk28 = hangsOn[i] };
            if (i >= 3)
                ev.Parameters.Add(new MQB.Parameter { Name = CutscenePort.EffectParam, Type = MQB.Parameter.DataType.Int, Value = i == 3 ? 700010 : 700011 });
            tl.Events.Add(ev);
            cut.Timelines.Add(tl);
        }
        mqb.Cuts.Add(cut);
        Expect(CutscenePort.EffectIds(mqb).Order().SequenceEqual([700010, 700011]), "the effects a timeline plays");
        var before = CutsceneTimelineLinks.Take(mqb);
        var stats = new CutscenePort.BinderStats();
        CutscenePort.MapEffects(mqb, id => id == 700010 ? 900700010 : null, stats);
        CutsceneTimelineLinks.Relink(mqb, before);
        var left = cut.Timelines.SelectMany(t => t.Events).ToList();
        Expect(left.Count == 4 && (int)left[3].Parameters[0].Value == 900700010 && stats.EffectsMapped == 1 && stats.EffectsLeftOut == 1
               && stats.EffectsMissing.SequenceEqual([700011]) && !CutsceneTimelineLinks.Problems(mqb).Any(),
            $"the converted effect is played, the other left out ({left.Count} events, {stats.EffectsMapped} mapped, {stats.EffectsLeftOut} left out)");

        // A closed box of 150 vertices is solid; the same vertices all facing up are a surface patch (a decal).
        FLVER2.Mesh Mesh(Func<int, Vector3> normal)
        {
            var mesh = new FLVER2.Mesh { Vertices = [] };
            for (int i = 0; i < 150; i++)
            {
                var v = new FLVER.Vertex();
                v.Positions.Add(new Vector3(i % 5, i / 5 % 5, i / 25));
                v.Normals.Add(normal(i));
                mesh.Vertices.Add(v);
            }
            return mesh;
        }
        Vector3[] faces = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        Expect(MapModelPort.IsSolid(Mesh(i => faces[i % 6])) && !MapModelPort.IsSolid(Mesh(_ => Vector3.UnitY)) && !MapModelPort.IsSolid(Mesh(_ => Vector3.Zero)),
            "normals pointing every way: a solid; all one way, or none: a surface patch");
    }

    private static void CutsceneCutFiles()
    {
        // Dancer's layout: cut0011 played from a0001 at ID 110001; Friede's: cut0000 standby files no cut plays.
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s45_01_0010", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "a0001.HKT", ParentIndex = -1, Unk48 = 266, Path = @"N:\GR\data\Model\cutscene\scn\s45_01_0010\cut0011\hkx\a0001.HKT" });
        mqb.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266, Path = @"N:\GR\data\Model\cutscene\scn\s45_01_0010\cut0020\hkx\a0000.HKT" });
        var c1 = new MQB.Cut { Name = "cut0011", Duration = 10, Timelines = [] };
        var t1 = new MQB.Timeline();
        t1.Events.Add(new MQB.Event { ResourceIndex = 0, Duration = 10 });
        c1.Timelines.Add(t1);
        var c2 = new MQB.Cut { Name = "cut0020", Duration = 10, Timelines = [] };
        var t2 = new MQB.Timeline();
        t2.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = 10 });
        c2.Timelines.Add(t2);
        mqb.Cuts.AddRange([c1, c2]);
        var files = CutsceneCast.CutFiles(mqb);
        Expect(files["cut0011"] == "a0001" && files["cut0020"] == "a0000", string.Join(" ", files));
        Expect(CutsceneCast.RenameHkts(mqb) == 1 && mqb.Resources[0].Name == "a0000.HKT" && mqb.Resources[0].Path!.EndsWith(@"\cut0011\hkx\a0000.HKT"), mqb.Resources[0].Path ?? "");

        const string dir = @"N:\GR\data\INTERROOT_win64\cutscene\s45_01_0010\";
        var bnd = new BND4();
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, dir + @"cut0000\a0000.hkx", [1]));
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 110_001, dir + @"cut0011\a0001.hkx", [2]));
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200_000, dir + @"cut0020\a0000.hkx", [3]));
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 100_000_000, dir + "s45_01_0010.mqb", [4]));
        var stats = new CutsceneCast.CastStats();
        CutsceneCast.LayOutCutFiles(bnd, files, stats);
        Expect(bnd.Files.Count == 3 && bnd.Files[0].ID == 110_000 && bnd.Files[0].Name == dir + @"cut0011\a0000.hkx" && bnd.Files[1].ID == 200_000 && bnd.Files[2].ID == 100_000_000,
            string.Join(" ", bnd.Files.Select(f => $"[{f.ID}]{f.Name}")));
        Expect(stats.FilesRenamed == 1 && stats.FilesLeftOut == 1 && stats.Notes.Count == 0, stats.ToString());
    }

    private static MQB.Parameter P(string name, MQB.Parameter.DataType type, object value) => new() { Name = name, Type = type, Value = value, MemberCount = 1 };

    private static MQB CutsceneMqb()
    {
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "NEW_SCENE", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266, Path = @"N:\FDP\data\Model\remo\scn\s45_00_0000\cut0010\hkx\a0000.HKT" });
        mqb.Resources.Add(new MQB.Resource { Name = "DS3 only", ParentIndex = -1, Unk48 = 187 });
        mqb.Resources.Add(new MQB.Resource { Name = "c6020_0000", ParentIndex = 0, Unk48 = 1 });
        mqb.Resources.Add(new MQB.Resource { Name = "SE", ParentIndex = -1, Unk48 = 135 });
        var cut = new MQB.Cut { Name = "cut0010", Duration = 100, Timelines = [] };
        var part = new MQB.Timeline { Parameters = [P("areaNo", MQB.Parameter.DataType.Int, 45), P("blockNo", MQB.Parameter.DataType.Int, 0), P("ds3Only", MQB.Parameter.DataType.Int, 1)] };
        part.Events.Add(new MQB.Event { ResourceIndex = 2, Duration = 100, Parameters = [P("ZSortOffset", MQB.Parameter.DataType.Int, 0)] });
        var light = new MQB.Timeline();
        light.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = 10, Parameters = [P("beginLightId", MQB.Parameter.DataType.Int, 1001)] });
        var sound = new MQB.Timeline();
        sound.Events.Add(new MQB.Event { ResourceIndex = 3, Duration = 10, Parameters = [P("seType", MQB.Parameter.DataType.Int, 9), P("seId", MQB.Parameter.DataType.Int, 100)] });
        sound.Events.Add(new MQB.Event { ResourceIndex = 3, StartFrame = 20, Duration = 10, Parameters = [P("seType", MQB.Parameter.DataType.Int, 9), P("ds3Volume", MQB.Parameter.DataType.Float, 1f)] });
        cut.Timelines.AddRange([part, light, sound]);
        mqb.Cuts.Add(cut);
        return mqb;
    }

    private static void CutsceneLightParams()
    {
        const MQB.Parameter.DataType F = MQB.Parameter.DataType.Float, I = MQB.Parameter.DataType.Int;
        var catalog = new CutscenePort.Catalog();
        catalog.Events[243] = new() { ["DiffuseColor"] = F, ["Radius"] = F };
        catalog.Events[244] = new() { ["DiffuseColor"] = F, ["FovH"] = F, ["FovV"] = F };
        var point = new MQB.Event { Parameters = [P("DiffuseColor", F, 1f), P("Radius", F, 5f), P("ShadingModel", I, 1)] };
        Expect(CutscenePort.KeepFittingParams(point, 243, catalog) == 1 && point.Parameters.Select(p => p.Name).SequenceEqual(["DiffuseColor", "Radius"]), "a point light loses only ShadingModel");
        var spot = new MQB.Event { Parameters = [P("DiffuseColor", F, 1f), P("Width", F, 30f), P("Height", F, 20f), P("ShadingModel", I, 0)] };
        CutscenePort.KeepFittingParams(spot, 244, catalog);
        Expect(spot.Parameters.Select(p => p.Name).SequenceEqual(["DiffuseColor", "FovH", "FovV"]) && (float)spot.Parameters[1].Value == 30f, "a spot light's Width/Height become FovH/FovV");
        var odd = new MQB.Event { Parameters = [P("DiffuseColor", F, 1f), P("A", I, 0), P("B", I, 0)] };
        Expect(CutscenePort.KeepFittingParams(odd, 243, catalog) == 0 && odd.Parameters.Count == 3, "an event mostly of unknown parameters is left for the filter");
        catalog.Events[243]["ScatteringScale"] = F;
        var lit = new MQB.Event { Parameters = [P("DiffuseColor", F, 1f), P("Radius", F, 5f), P("ShadingModel", I, 1)] };
        CutscenePort.KeepFittingParams(lit, 243, catalog);
        Expect(lit.Parameters.FirstOrDefault(p => p.Name == "ScatteringScale") is { Value: float sc } && sc == 0f, "a DS3 light gets no volumetric glow (ScatteringScale 0, not Elden Ring's usual 1)");
        var none = new MQB.Event { Parameters = [P("X", I, 0)] };
        Expect(CutscenePort.KeepFittingParams(none, 999, catalog) == 0, "a kind Elden Ring lacks is left alone");
    }

    private static void CutsceneDrawSettings()
    {
        const MQB.Parameter.DataType I = MQB.Parameter.DataType.Int;
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s30_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        mqb.Resources.Add(new MQB.Resource { Name = "light", ParentIndex = -1, Unk48 = 199 });
        mqb.Resources.Add(new MQB.Resource { Name = "post", ParentIndex = -1, Unk48 = 215 });
        var cut = new MQB.Cut { Name = "cut0010", Duration = 221, Timelines = [] };
        var light = new MQB.Timeline();
        light.Events.Add(new MQB.Event { ResourceIndex = 0, Duration = 221, Parameters = [P("forChr", MQB.Parameter.DataType.Bool, true),
            P("beginLightBank", I, 0), P("beginLightId", I, 10), P("endLightBank", I, -1), P("endLightId", I, -1), P("beginFogBank", I, 1), P("beginFogId", I, 0)] });
        var post = new MQB.Timeline();
        post.Events.Add(new MQB.Event { ResourceIndex = 1, Duration = 221, Parameters = [P("beginShadowBank", I, 0), P("beginShadowId", I, 10),
            P("beginToneMapBank", I, 1), P("beginToneMapId", I, 0), P("beginDofBank", I, 0), P("beginDofId", I, 10)] });
        cut.Timelines.AddRange([light, post]);
        mqb.Cuts.Add(cut);
        // The Dancer's intro picks its light set through kind 183, which has 199's fields.
        mqb.Resources.Add(new MQB.Resource { Name = "light183", ParentIndex = -1, Unk48 = 183 });
        var cut2 = new MQB.Cut { Name = "cut0020", Duration = 400, Timelines = [] };
        var dancer = new MQB.Timeline();
        dancer.Events.Add(new MQB.Event { ResourceIndex = 2, Duration = 400, Parameters = [P("beginLightBank", I, 0), P("beginLightId", I, 120), P("endLightBank", I, -1), P("endLightId", I, -1)] });
        cut2.Timelines.Add(dancer);
        mqb.Cuts.Add(cut2);
        string[] names = ["beginLightSetAllBank", "beginLightSetAllId", "endLighSetAlltBank", "endLightSetAllId", "beginShadowBank", "beginShadowId",
            "beginToneMapBank", "beginToneMapId", "beginBloomBank", "beginBloomId", "endBloomBank", "endBloomId"];
        var result = CutsceneDrawParams.ConvertEvents(mqb, names.Select(n => (n, I)).ToList());
        Expect(mqb.Resources.All(r => r.Unk48 == 197), "DS3 kinds 199, 215 and 183 become 197");
        Expect((int)dancer.Events[0].Parameters.First(p => p.Name == "beginLightSetAllId").Value == 120, "a 183 event's light set is kept");
        Expect(result.Events == 3 && result.LightSets.SequenceEqual([10, 120]), $"three events, light sets 10 and 120 listed ({result.Events}, {string.Join(" ", result.LightSets)})");
        int V(MQB.Event e, string n) => (int)e.Parameters.First(p => p.Name == n).Value;
        foreach (var e in new[] { light.Events[0], post.Events[0] })
        {
            Expect(e.Parameters.Select(p => p.Name).SequenceEqual(names), "every 197 field in Elden Ring's order, DS3-only fields gone");
            Expect(V(e, "beginLightSetAllBank") == 0 && V(e, "beginLightSetAllId") == 10, "the light set from the 199 event, on both");
            Expect(V(e, "beginShadowBank") == 0 && V(e, "beginShadowId") == 0, "a bank-0 post-process choice takes the file's base");
            Expect(V(e, "beginToneMapBank") == 1 && V(e, "beginToneMapId") == 0, "a bank-1 choice is kept");
            Expect(V(e, "beginBloomBank") == 1 && V(e, "beginBloomId") == 0 && V(e, "endBloomBank") == -1, "fields neither sets take the default");
        }
    }

    /// <summary>
    /// A light set DS3 gives one part (187 or 183 on a timeline that hangs on the part's) becomes Elden Ring's 199 on
    /// that part and survives the cast; the scene-wide choice of the same cut stays the only 197.
    /// </summary>
    private static void CutscenePartLights()
    {
        const MQB.Parameter.DataType I = MQB.Parameter.DataType.Int;
        var mqb = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s30_00_0000", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        foreach (var (name, kind) in new[] { ("offset.sib", 265), ("a0000.HKT", 266), ("o008965_0000", 1), ("sky light", 187), ("scene", 199), ("sky fog", 188), ("dancer", 183), ("c5270_0000", 1), ("loose", 187) })
            mqb.Resources.Add(new MQB.Resource { Name = name, ParentIndex = -1, Unk48 = kind });
        var cut = new MQB.Cut { Name = "cut0030", Duration = 105, Timelines = [] };
        // timeline index -> the timeline it hangs on: the sky dome (2) and the Dancer (7) on the Havok file, their settings on them.
        int[] hangsOn = [-1, 0, 1, 2, -1, 2, 7, 1, 1];
        for (int i = 0; i < hangsOn.Length; i++)
        {
            var tl = new MQB.Timeline { Unk10 = hangsOn[i] };
            var ev = new MQB.Event { ID = i, ResourceIndex = i, Duration = 105, Unk08 = i, Unk28 = hangsOn[i] };
            if (i is 3 or 8)
                ev.Parameters.AddRange([P("beginLightBank", I, i == 3 ? 0 : 1), P("beginLightId", I, i == 3 ? 90 : 0), P("endLightBank", I, -1), P("endLightId", I, -1)]);
            if (i == 4)
                ev.Parameters.AddRange([P("forMap", MQB.Parameter.DataType.Bool, true), P("beginLightBank", I, 0), P("beginLightId", I, 30), P("endLightBank", I, -1), P("endLightId", I, -1), P("beginFogBank", I, 1), P("beginFogId", I, 100)]);
            if (i == 5)
                ev.Parameters.AddRange([P("beginFogBank", I, 1), P("beginFogId", I, 10)]);
            if (i == 6)
                ev.Parameters.AddRange([P("beginLightBank", I, 0), P("beginLightId", I, 120), P("endLightBank", I, -1), P("endLightId", I, -1), P("beginFogBank", I, 0), P("beginFogId", I, 120)]);
            tl.Events.Add(ev);
            cut.Timelines.Add(tl);
        }
        mqb.Cuts.Add(cut);
        var sky = mqb.Resources[3];
        var dancer = mqb.Resources[6];
        var loose = mqb.Resources[8];
        var part = CutsceneDrawParams.PartLightResources(mqb);
        Expect(part.Count == 2 && part.Contains(sky) && part.Contains(dancer) && !part.Contains(loose), $"187 and 183 on a part's timeline light that part; a 187 on the Havok file lights the scene ({part.Count})");

        string[] sceneFields = ["beginLightSetAllBank", "beginLightSetAllId", "endLighSetAlltBank", "endLightSetAllId"];
        string[] partFields = ["beginLightSetModelBank", "beginLightSetModelId", "endLightSetModelBank", "endLightSetModelId"];
        const MQB.Parameter.DataType S = MQB.Parameter.DataType.Short;
        var result = CutsceneDrawParams.ConvertEvents(mqb, sceneFields.Select(n => (n, S)).ToList(), partFields.Select(n => (n, S)).ToList());
        var skyEvent = cut.Timelines[3].Events[0];
        var dancerEvent = cut.Timelines[6].Events[0];
        Expect(sky.Unk48 == CutsceneDrawParams.ErPartLightKind && dancer.Unk48 == CutsceneDrawParams.ErPartLightKind && result.PartEvents == 2,
            $"both become Elden Ring's one-part light set ({sky.Unk48}, {dancer.Unk48}, {result.PartEvents} events)");
        Expect(skyEvent.Parameters.Select(p => p.Name).SequenceEqual(partFields) && skyEvent.Parameters.All(p => p.Value is short)
               && (short)skyEvent.Parameters[0].Value == 0 && (short)skyEvent.Parameters[1].Value == 90 && (short)skyEvent.Parameters[2].Value == -1,
            "the part's event carries Elden Ring's four fields with DS3's bank and ID");
        Expect((short)dancerEvent.Parameters[1].Value == 120 && dancerEvent.Parameters.Count == 4, "a 183's light set is kept, its fog choice has no Elden Ring field");
        Expect(mqb.Resources[4].Unk48 == CutsceneDrawParams.ErKind && loose.Unk48 == CutsceneDrawParams.ErKind && result.Events == 2,
            $"the scene-wide 199 and the loose 187 are the cut's 197 events ({result.Events})");
        Expect((short)cut.Timelines[4].Events[0].Parameters.First(p => p.Name == "beginLightSetAllId").Value == 30, "the scene keeps its own light set, not a part's");
        Expect(result.LightSets.SequenceEqual([30, 90, 120]), $"the cutscene file gets the sets the parts name too ({string.Join(" ", result.LightSets)})");

        // The scene's fog: the row DS3's scene event names (the map's row 100 here) takes row 0's place in the
        // cutscene's file, which the fog conversion reads; a part's own fog (188) doesn't count as the scene's.
        Expect(result.SceneFog == (1, 100) && result.SceneFogs.Count == 1, $"the scene's fog is the one its 199 names ({result.SceneFog})");
        var mapFile = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        mapFile.Groups.Add(G("Fog", P("Fog-Dist", GPARAM.ParamType.Float, 0f, 120f), P("Fog-DistOffset", GPARAM.ParamType.Float, 0f, 20f)));
        var cutFile = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        cutFile.Groups.Add(G("Fog", P("Fog-Dist", GPARAM.ParamType.Float, 0f, 50f), P("Fog-DistOffset", GPARAM.ParamType.Float)));
        Expect(CutsceneDrawParams.UseFogRow(cutFile, mapFile, 100), "the named row is found");
        var fogParams = cutFile.Groups[0].Params;
        Expect((float)fogParams[0].Values[0] == 120f && (float)fogParams[0].Values[1] == 50f && fogParams[1].ValueIDs.SequenceEqual([0]) && (float)fogParams[1].Values[0] == 20f,
            "row 0 of the cutscene's fog carries the named row's values (added where there was no row 0), the other rows stay");
        Expect(!CutsceneDrawParams.UseFogRow(cutFile, mapFile, 7), "a row the file doesn't have changes nothing");

        // The cast keeps the converted 199s (DS3's own 199 is a draw kind it leaves out) and drops the per-part fog.
        var stats = new CutsceneCast.CastStats();
        var drop = CutsceneCast.Unplayable(mqb, name => name, stats, result.ErResources);
        Expect(!drop.Contains(3) && !drop.Contains(6) && result.ErResources.Count == 2, "the cast keeps the one-part light sets");
        var plain = CutsceneCast.Unplayable(mqb, name => name, new CutsceneCast.CastStats());
        Expect(plain.Contains(3) && plain.Contains(6), "without that list a 199 is taken for DS3's and left out");

        // Without Elden Ring's 199 fields the per-part sets are left as DS3's, never turned scene-wide.
        var other = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        other.Resources.AddRange([new MQB.Resource { Name = "o1_0000", ParentIndex = -1, Unk48 = 1 }, new MQB.Resource { Name = "l", ParentIndex = -1, Unk48 = 187 }]);
        var c2 = new MQB.Cut { Name = "cut0010", Duration = 10, Timelines = [] };
        c2.Timelines.Add(new MQB.Timeline { Unk10 = -1, Events = [new MQB.Event { ResourceIndex = 0, Duration = 10 }] });
        c2.Timelines.Add(new MQB.Timeline { Unk10 = 0, Events = [new MQB.Event { ResourceIndex = 1, Duration = 10, Parameters = [P("beginLightBank", I, 1), P("beginLightId", I, 11)] }] });
        other.Cuts.Add(c2);
        var none = CutsceneDrawParams.ConvertEvents(other, sceneFields.Select(n => (n, S)).ToList());
        Expect(other.Resources[1].Unk48 == 187 && none.Events == 0 && none.PartEvents == 0, "no Elden Ring 199 fields: the part's light set stays DS3's, for the cast to leave out");
    }

    /// <summary>A skeleton from a model's nodes, for an object DS3's cutscenes move that has no skeleton file.</summary>
    private static void CutsceneNodeSkeleton()
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "body", ParentIndex = 1, Translation = new Vector3(0, 2, 0), Scale = Vector3.One });
        flver.Nodes.Add(new FLVER.Node { Name = "o302569", ParentIndex = -1, Translation = new Vector3(1, 0, 0), Scale = Vector3.One });
        flver.Nodes.Add(new FLVER.Node { Name = "wing", ParentIndex = 0, Translation = new Vector3(0, 0, 3), Rotation = new Vector3(0, MathF.PI / 2, 0), Scale = Vector3.One });
        flver.Nodes.Add(new FLVER.Node { Name = "loose", ParentIndex = -1, Scale = Vector3.One });
        var sk = ObjectAnims.NodeSkeleton(flver, "o302569");
        Expect(sk.Names.SequenceEqual(["o302569", "body", "wing", "loose"]), $"the root first, then the nodes in the model's order ({string.Join(" ", sk.Names)})");
        Expect(sk.Parents.SequenceEqual(new short[] { -1, 0, 1, 0 }), $"each bone under its node's parent, a loose node under the root ({string.Join(" ", sk.Parents)})");
        Expect(Vector3.Distance(sk.ReferencePose[0].Translation, new Vector3(1, 0, 0)) < 1e-4f && Vector3.Distance(sk.ReferencePose[2].Translation, new Vector3(0, 0, 3)) < 1e-4f,
            "the rest pose is the nodes' own");
        var turned = Vector3.Transform(Vector3.UnitX, sk.ReferencePose[2].Rotation);
        var expected = Vector3.TransformNormal(Vector3.UnitX, flver.Nodes[2].ComputeLocalTransform());
        Expect(Vector3.Distance(turned, expected) < 1e-4f, "a node's rotation carried over");
        var rootless = ObjectAnims.NodeSkeleton(flver, "m31_00_00_00_008322");
        Expect(rootless.Names.Count == 5 && rootless.Names[0] == "m31_00_00_00_008322" && rootless.Parents.SequenceEqual(new short[] { -1, 2, 0, 1, 0 }),
            $"no node of the model's name: a root is added above them ({string.Join(" ", rootless.Parents)})");
        Expect(CutsceneCast.ModelOf("AEG920_943_9950") == "AEG920_943" && CutsceneCast.ModelOf("c7126_9000") == "c7126" && CutsceneCast.ModelOf("cam0010") is null,
            "the model whose skeleton a cut animation is laid out on");
    }

    private static CutscenePort.Catalog CutsceneCatalog()
    {
        // What Elden Ring's own cutscenes have: HKT, parts and SE resources, no 187.
        var er = new MQB { Version = MQB.MQBVersion.DarkSouls3, Name = "s10_00_0050", Framerate = 30, ResourceDirectory = "", Resources = [], Cuts = [] };
        er.Resources.Add(new MQB.Resource { Name = "a0000.HKT", ParentIndex = -1, Unk48 = 266 });
        er.Resources.Add(new MQB.Resource { Name = "d5000_0010", ParentIndex = 0, Unk48 = 1 });
        er.Resources.Add(new MQB.Resource { Name = "SE_1", ParentIndex = -1, Unk48 = 135 });
        var cut = new MQB.Cut { Name = "cut0010", Duration = 150, Timelines = [] };
        var part = new MQB.Timeline { Parameters = [P("areaNo", MQB.Parameter.DataType.Int, -1), P("blockNo", MQB.Parameter.DataType.Int, -1)] };
        part.Events.Add(new MQB.Event { ResourceIndex = 1, Parameters = [P("ZSortOffset", MQB.Parameter.DataType.Int, 0)] });
        var se = new MQB.Timeline();
        se.Events.Add(new MQB.Event { ResourceIndex = 2, Parameters = [P("seType", MQB.Parameter.DataType.Int, 4), P("seId", MQB.Parameter.DataType.Int, 1)] });
        cut.Timelines.AddRange([part, se]);
        er.Cuts.Add(cut);
        var catalog = new CutscenePort.Catalog();
        catalog.Add(MQB.Read(er.Write()));
        return catalog;
    }

    private static void CutsceneTimeline()
    {
        var mqb = MQB.Read(CutsceneMqb().Write());
        var rename = CutscenePort.Renamer(new Dictionary<string, string> { ["c6020_0000"] = "c6020_9000" });
        var stats = CutscenePort.ConvertMqb(mqb, "s45_00_0000", "s19_70_0000", rename, MapId.Parse("m45_00_00_00"), MapId.Parse("m19_70_00_00"), CutsceneCatalog());
        var back = MQB.Read(mqb.Write());
        Expect(back.Name == "s19_70_0000", $"name {back.Name}");
        Expect(back.Resources.Count == 3 && back.Resources.All(r => r.Unk48 != 187), "the kind Elden Ring doesn't use is left out");
        Expect(back.Resources[0].Path == @"N:\GR\data\Model\cutscene\scn\s19_70_0000\cut0010\hkx\a0000.HKT", back.Resources[0].Path ?? "null");
        Expect(back.Resources[1].Name == "c6020_9000" && back.Resources[1].ParentIndex == 0, $"part renamed ({back.Resources[1].Name}, parent {back.Resources[1].ParentIndex})");
        var timelines = back.Cuts[0].Timelines;
        Expect(timelines.Count == 2, $"the light timeline goes with its only event ({timelines.Count} timelines)");
        Expect(timelines[0].Events[0].ResourceIndex == 1, "part event points at the moved resource");
        Expect(timelines[1].Events.Count == 1 && timelines[1].Events[0].ResourceIndex == 2, "the event with a DS3-only parameter is left out, the other kept and re-pointed");
        var area = timelines[0].Parameters.FirstOrDefault(p => p.Name == "areaNo");
        var block = timelines[0].Parameters.FirstOrDefault(p => p.Name == "blockNo");
        Expect(area?.Value is 19 && block?.Value is 70, $"map moved to the slot (area {area?.Value}, block {block?.Value})");
        Expect(timelines[0].Parameters.All(p => p.Name != "ds3Only"), "timeline parameter Elden Ring doesn't have is left out");
        Expect(stats.ResourcesDropped == 1 && stats.EventsDropped == 2 && stats.Renamed >= 1 && stats.MapsMoved == 2, $"stats {stats.ResourcesDropped} {stats.EventsDropped} {stats.Renamed} {stats.MapsMoved}");
    }

    private const string Ds3CutsceneDefs = """
    { "main_classes": [
      { "index": 2002, "instrs": [
        { "name": "Play Cutscene to All", "index": 1, "args": [ { "name": "Cutscene ID", "type": 5 }, { "name": "Playback Method", "type": 2 } ] },
        { "name": "Play Cutscene to Player", "index": 3, "args": [
          { "name": "Cutscene ID", "type": 5 }, { "name": "Playback Method", "type": 2 }, { "name": "Player Entity ID", "type": 5 } ] },
        { "name": "Play Cutscene and Warp Player", "index": 4, "args": [
          { "name": "Cutscene ID", "type": 5 }, { "name": "Playback Method", "type": 2 }, { "name": "Point Entity ID", "type": 5 },
          { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Player Entity ID", "type": 5 } ] },
      ] },
    ] }
    """;

    private const string ErCutsceneDefs = """
    { "main_classes": [
      { "index": 2002, "instrs": [
        { "name": "Play Cutscene To All", "index": 1, "args": [ { "name": "Cutscene ID", "type": 5 }, { "name": "Playback Method", "type": 2 } ] },
        { "name": "Play Cutscene to Player", "index": 3, "args": [
          { "name": "Cutscene ID", "type": 5 }, { "name": "Playback Method", "type": 2 }, { "name": "Player Entity ID", "type": 2 } ] },
        { "name": "Play Cutscene to Player and Warp", "index": 11, "args": [
          { "name": "Cutscene ID", "type": 5 }, { "name": "Playback Method", "type": 2 }, { "name": "Area Entity ID", "type": 2 },
          { "name": "Map ID", "type": 5 }, { "name": "Player Entity ID", "type": 2 }, { "name": "Unknown14", "type": 5 }, { "name": "Unknown18", "type": 0 } ] },
      ] },
      { "index": 2003, "instrs": [
        { "name": "Warp Player", "index": 14, "args": [
          { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Region ID", "type": 0 }, { "name": "Index ID", "type": 0 },
          { "name": "Initial Area Entity ID", "type": 2 }, { "name": "Subarea Name Popup Message ID", "type": 5 } ] },
      ] },
    ] }
    """;

    private static void CutsceneScriptLines()
    {
        var ds3Map = MapId.Parse("m45_00_00_00");
        var erMap = MapId.Parse("m19_70_00_00");
        EventPort Port(Func<long, long?>? cutscenes) =>
            new(Emedf.Parse(Ds3CutsceneDefs), Emedf.Parse(ErCutsceneDefs), [(ds3Map, erMap)], new FlagMap()) { Cutscenes = cutscenes };
        var er = Emedf.Parse(ErCutsceneDefs);
        // The Painted World's lines, as DS3's m45_00 has them (cutscene-survey, 2026-11-12).
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14505810, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(RunEvents.Make(2002, 4, 45000000, 10u, 4502810, (byte)45, (byte)0, 10000));
        e.Instructions.Add(RunEvents.Make(2002, 3, 45000000, 2u, 10000));
        e.Instructions.Add(RunEvents.Make(2002, 3, 45000090, 0u, 10000));
        script.Events.Add(e);
        Func<long, long> ids = id => ds3Map.OwnsDs3Id(id) ? ds3Map.MoveEntity((int)id, erMap) : id;

        var played = Port(id => id == 45000000 ? 19700000 : null);
        var lines = played.Convert(script, EMEVD.Game.Sekiro, ids).Events[0].Instructions;
        var warp = lines[0];
        Expect(warp.Bank == 2002 && warp.ID == 11, $"warping line becomes Play Cutscene to Player and Warp ({warp.Bank}[{warp.ID}])");
        long Arg(EMEVD.Instruction ins, string name) => Emedf.Read(ins.ArgData, er.Get(ins.Bank, ins.ID)!.Args.First(a => a.Name == name));
        Expect(Arg(warp, "Cutscene ID") == 19700000, $"cutscene {Arg(warp, "Cutscene ID")}");
        Expect(Arg(warp, "Playback Method") == 2, $"DS3 unskippable with fade-out (10) is Elden Ring's unskippable, no fade-out ({Arg(warp, "Playback Method")})");
        Expect(Arg(warp, "Area Entity ID") == 19702810, $"point moved to the slot ({Arg(warp, "Area Entity ID")})");
        Expect(Arg(warp, "Map ID") == 19700000, $"map ID is the slot ({Arg(warp, "Map ID")})");
        Expect(Arg(warp, "Player Entity ID") == 10000, "player");
        Expect(lines[1].Bank == 2002 && lines[1].ID == 3 && Arg(lines[1], "Playback Method") == 2, "Play Cutscene to Player stays, unskippable kept");
        Expect(EventPort.IsNoOp(lines[2]), "a cutscene that wasn't converted is left out (no-op)");
        Expect(played.Stats.CutscenesPlayed == 2 && played.Stats.CutscenesLeftOut == 1, $"stats {played.Stats.CutscenesPlayed}/{played.Stats.CutscenesLeftOut}");

        var off = Port(null).Convert(script, EMEVD.Game.Sekiro, ids).Events[0].Instructions;
        Expect(off[0].Bank == 2003 && off[0].ID == 14, $"without converted cutscenes the warping line keeps its warp ({off[0].Bank}[{off[0].ID}])");
        Expect(EventPort.IsNoOp(off[1]) && EventPort.IsNoOp(off[2]), "and the others are left out");
        Expect(EventPort.PlaybackMethod(8) == 0 && EventPort.PlaybackMethod(10) == 2 && EventPort.PlaybackMethod(0) == 0 && EventPort.PlaybackMethod(2) == 2, "playback method flags: DS3's fade-out is left out");
    }

    private static void CutsceneRows()
    {
        var def = new PARAMDEF { ParamType = "CUTSCENE_MAP_ID_PARAM_ST", DataVersion = 2, FormatVersion = 203, Unicode = true, Fields = [] };
        foreach (var (name, type) in new[] { ("PlayMapId", PARAMDEF.DefType.u32), ("RequireMapId0", PARAMDEF.DefType.u32), ("RefCamPosHitPartsID", PARAMDEF.DefType.s32), ("HitParts_0", PARAMDEF.DefType.s32), ("HitParts_1", PARAMDEF.DefType.s32) })
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        var template = new PARAM.Row(CutscenePort.TemplateRow, "s10_00_0050", def);
        template["PlayMapId"].Value = 10000000u;
        template["RefCamPosHitPartsID"].Value = 1200;
        param.Rows.Add(template);
        var rows = new List<(int, MapId)> { (19700000, MapId.Parse("m19_70_00_00")), (45000010, MapId.Parse("m45_00_00_00")) };
        CutscenePort.WriteRows(param, rows);
        var r = param[19700000];
        Expect(r is not null && (uint)r["PlayMapId"].Value == 19700000u && (int)r["RefCamPosHitPartsID"].Value == -1, "row placed on m19_70 with no hit parts");
        Expect(param[45000010] is { } r2 && (uint)r2["PlayMapId"].Value == 45000000u, "second slot");
        Expect(param.Rows.Select(x => x.ID).SequenceEqual(param.Rows.Select(x => x.ID).Order()), "rows sorted");
    }

    private const string ErFlagDefs = """
    { "main_classes": [
      { "index": 3, "instrs": [
        { "name": "IF Event Flag", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 },
          { "name": "Target Event Flag ID", "type": 2 } ] },
      ] },
      { "index": 1003, "instrs": [
        { "name": "END IF Event Flag", "index": 2, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 },
          { "name": "Target Event Flag ID", "type": 2 } ] },
      ] },
    ] }
    """;

    private static void CutsceneReplayFlags()
    {
        var defs = Emedf.Parse(ErFlagDefs);
        Expect(defs.Get(1003, 2)!.Args[3].Offset == 4, "flag argument at byte 4");
        EMEVD.Instruction EndIfOn(uint flag) => RunEvents.Make(1003, 2, (byte)0, (byte)1, (byte)0, flag);
        EMEVD.Instruction Set(uint flag, byte on) => RunEvents.Make(2003, 66, (byte)0, flag, on);
        EMEVD.Instruction Play(int id) => RunEvents.Make(2002, 3, id, 0u, 10000u);
        var map = new EMEVD(EMEVD.Game.Sekiro);
        var ctor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        map.Events.Add(ctor);
        // An intro: skips once its seen flag is on, plays, sets it. 19705555 is only set, 19700800 only checked.
        var intro = new EMEVD.Event(19705810, EMEVD.Event.RestBehaviorType.Default);
        intro.Instructions.Add(EndIfOn(19700801));
        intro.Instructions.Add(RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 19700800u));
        intro.Instructions.Add(Play(19700000));
        intro.Instructions.Add(Set(19700801, 1));
        intro.Instructions.Add(Set(19705555, 1));
        intro.Instructions.Add(Set(19700802, 0));
        map.Events.Add(intro);
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 0, 19705810u, 0u));
        // One event started twice with (cutscene, seen flag) as parameters.
        var shared = new EMEVD.Event(19705820, EMEVD.Event.RestBehaviorType.Default);
        shared.Instructions.Add(EndIfOn(0));
        shared.Instructions.Add(Play(0));
        shared.Instructions.Add(Set(0, 1));
        shared.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        shared.Parameters.Add(new EMEVD.Parameter(1, 0, 0, 4));
        shared.Parameters.Add(new EMEVD.Parameter(2, 4, 4, 4));
        map.Events.Add(shared);
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 0, 19705820u, 19700010, 19700811u));
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 1, 19705820u, 19700030, 19700831u));
        // A common event (its ID is shared by every start) and the F1 menu's own play event.
        var common = new EMEVD(EMEVD.Game.Sekiro);
        var ce = new EMEVD.Event(90005999, EMEVD.Event.RestBehaviorType.Default);
        ce.Instructions.Add(EndIfOn(19700851));
        ce.Instructions.Add(Play(19700031));
        ce.Instructions.Add(Set(19700851, 1));
        common.Events.Add(ce);
        ctor.Instructions.Add(RunEvents.Make(2000, 6, 0, 90005999u, 0u));
        var menu = new EMEVD.Event(CutsceneMenu.PlayEventId(0), EMEVD.Event.RestBehaviorType.Default);
        menu.Instructions.Add(Play(19700040));
        common.Events.Add(menu);

        var played = CutsceneFlags.Played(defs, [map, common], CutsceneMenu.IsMenuEvent);
        string Show(int id) => played.TryGetValue(id, out var f) ? string.Join(" ", f) : "-";
        Expect(Show(19700000) == "19700801 19705810", $"intro: seen flag and own event flag ({Show(19700000)})");
        Expect(Show(19700010) == "19700811 19705820" && Show(19700030) == "19700831 19705821", $"parameters per start ({Show(19700010)} / {Show(19700030)})");
        Expect(Show(19700031) == "19700851", $"common event: no own flag ({Show(19700031)})");
        Expect(!played.ContainsKey(19700040), "the menu's own events are left out");
    }

    private static void CutsceneWarpRegions()
    {
        var map = new MapId(45, 1, 0, 0);
        var msb = new MSBE();
        msb.Parts.Players.Add(new MSBE.Part.Player { Name = "c0000_2810", ModelName = "c0000", EntityID = 45012810, Position = new Vector3(1, 2, 3), Rotation = new Vector3(0, 90, 0) });
        msb.Parts.Players.Add(new MSBE.Part.Player { Name = "c0000_9990", ModelName = "c0000", EntityID = 45012950 });
        msb.Regions.Others.Add(new MSBE.Region.Other { Name = "warp", EntityID = 45012800, RegionID = 7 });
        static EMEVD.Instruction Warp(int cutscene, uint entity) => RunEvents.Make(2002, 11, cutscene, 0u, entity, 45010000, 10000u, 0, (byte)0);
        var script = new EMEVD();
        var e = new EMEVD.Event(45015810, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Warp(45010030, 45012810));
        e.Instructions.Add(Warp(45010030, 45012810));
        e.Instructions.Add(Warp(45010020, 45012800));
        e.Instructions.Add(Warp(45010010, 0));
        script.Events.Add(e);
        var param = new EMEVD.Event(45015811, EMEVD.Event.RestBehaviorType.Default);
        param.Instructions.Add(Warp(45010040, 0));
        param.Parameters.Add(new EMEVD.Parameter(0, 8, 0, 4));
        script.Events.Add(param);
        // A common event that takes its warp target (and map) from the line that starts it; one start passes the part.
        var common = new EMEVD();
        var passed = new EMEVD.Event(90005800, EMEVD.Event.RestBehaviorType.Default);
        passed.Instructions.Add(Warp(45010050, 0));
        passed.Instructions.Add(RunEvents.Make(2003, 14, (byte)45, (byte)1, (byte)0, (byte)0, 0u, 0));
        passed.Parameters.Add(new EMEVD.Parameter(0, 8, 4, 4));
        passed.Parameters.Add(new EMEVD.Parameter(0, 12, 8, 4));
        passed.Parameters.Add(new EMEVD.Parameter(1, 4, 4, 4));
        common.Events.Add(passed);
        var ctor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        ctor.Instructions.Add(RunEvents.Make(2000, 6, 0, 90005800u, 45015000u, 45012810u, 45010000));
        script.Events.Insert(0, ctor);
        var layouts = new CutsceneWarpPoints.Layouts(id => id == map ? msb : null);
        var counts = CutsceneWarpPoints.Fix([script, common], layouts);
        uint Target(EMEVD.Event ev, int i) => BitConverter.ToUInt32(ev.Instructions[i].ArgData, 8);
        var added = msb.Regions.Others.Where(r => r.Name.StartsWith("[DS3] cutscene warp point")).ToList();
        Expect(counts is { Warps: 6, Added: 1, Reused: 2, AlreadyRegion: 1, NotFound: 1, Parameterized: 1, ThroughCallers: 1 }, counts.ToString());
        Expect(BitConverter.ToUInt32(ctor.Instructions[0].ArgData, 12) == 45012951 && BitConverter.ToUInt32(ctor.Instructions[0].ArgData, 8) == 45015000,
            "a target passed in by the starting line is rewritten there (the event uses it only for warps)");
        Expect(added.Count == 1 && added[0].EntityID == 45012951 && added[0].Position == new Vector3(1, 2, 3) && added[0].Rotation == new Vector3(0, 90, 0)
               && added[0].Shape is MSB.Shape.Sphere { Radius: 1 } && added[0].RegionID == 8 && added[0].MapID == -1 && added[0].UnkS0C == -1,
            "one Other sphere (radius 1) at the part, first free ID in the map's range (2950 taken)");
        Expect(Target(script.Events[1], 0) == 45012951 && Target(script.Events[1], 1) == 45012951 && Target(script.Events[1], 2) == 45012800 && Target(param, 0) == 0, "warps to the part now name the region; others unchanged");
        Expect(msb.Parts.Players[0].EntityID == 45012810 && layouts.Changed.SetEquals([map]), "the part keeps its ID");
        Expect(CutsceneWarpPoints.FromPacked(19700000) == new MapId(19, 70, 0, 0), "packed map ID");
    }
}
