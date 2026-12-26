using SoulsFormats;

namespace DarkSign.Porter.Maps;

// Offline checks for the text DS3's maps show by number (MapText): event messages and area names.
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> TextChecks()
    {
        yield return ("map text: a script's dialog, status and message lines name DS3's event text at 1,000,000,000 + the DS3 number, written in the line or passed in", TextInScripts);
        yield return ("map text: an area welcome line and a collision's positive area name point at DS3's place name, a negative one names its area, unnamed ground takes the map's main area", TextPlaces);
        yield return ("camera shakes: a DS3 script's shake that is another one in Elden Ring gets the port's number, the rest keep theirs", ScriptShakes);
        yield return ("boss banners: DS3's banner types become Elden Ring's, with HEIR OF FIRE DESTROYED and LORD OF CINDER FALLEN in rows of their own", TextBanners);
        yield return ("event items: an item number handed to an event becomes the ported item where the event is started (the cinders on the thrones)", TextPassedItems);
        yield return ("event lines: the Fire Keeper's ending runs, the opening stays out, ways between maps land where DS3's do", EndingsAndWays);
        yield return ("event lines: DS3's achievements unlock none of Elden Ring's", TextAchievements);
        yield return ("DS3 run rows: DS3's camera, push and bonfire words stand beside Elden Ring's rows, once, with a list for the DLL", RowsOfADs3Run);
        yield return ("boss souls: DS3's reward of each ported boss is under the number its ported fight ends with, once, and a boss line without one is reported", BossRewards);
        yield return ("hit parts: DS3's hit-mask lines name the parts its RagdollParam bits stand for (Gundyr's three, a sac's value passed in, a common event's), lines are added without breaking a skip, and one that can't be told is a FAIL", HitParts);
        yield return ("map text: a door's 'can't do that' message names DS3's event text and the prompt message is Elden Ring's", TextObjAct);
        yield return ("map text: DS3's text is merged into an Elden Ring text file, replacing an earlier run's and keeping Elden Ring's", TextMerge);
    }

    // DarkScript3's names and layouts (ds3-common / er-common) for the lines that show text.
    private const string Ds3TextDefs = """
    { "main_classes": [
      { "index": 2000, "instrs": [
        { "name": "Initialize Event", "index": 0, "args": [ { "name": "Event Slot ID", "type": 5 }, { "name": "Event ID", "type": 2 }, { "name": "Parameters", "type": 2 } ] } ] },
      { "index": 3, "instrs": [
        { "name": "IF Action Button", "index": 5, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity Type", "type": 5 },
          { "name": "Target Entity ID", "type": 5 }, { "name": "Reaction Angle (deg)", "type": 6 },
          { "name": "Dummypoly ID", "type": 4 }, { "name": "Reaction Distance", "type": 6 },
          { "name": "Help Message ID", "type": 5 }, { "name": "Reaction Type", "type": 0 }, { "name": "Pad ID", "type": 5 } ] } ] },
      { "index": 2007, "instrs": [
        { "name": "Display Generic Dialog", "index": 1, "args": [
          { "name": "Message ID", "type": 5 }, { "name": "Dialog Type", "type": 4 }, { "name": "Number of Options", "type": 4 },
          { "name": "Entity ID", "type": 5 }, { "name": "Display Distance", "type": 6 } ] },
        { "name": "Display Status Message", "index": 3, "args": [ { "name": "Message ID", "type": 5 }, { "name": "Pad State", "type": 0 } ] },
        { "name": "Display Message", "index": 4, "args": [ { "name": "Message ID", "type": 5 }, { "name": "Screen Location Index", "type": 0 } ] },
        { "name": "Display Area Welcome Message", "index": 11, "args": [ { "name": "Area Name Message ID", "type": 5 } ] } ] }
    ] }
    """;

    private const string ErTextDefs = """
    { "main_classes": [
      { "index": 2000, "instrs": [
        { "name": "Initialize Event", "index": 0, "args": [ { "name": "Event Slot ID", "type": 5 }, { "name": "Event ID", "type": 2 }, { "name": "Parameters", "type": 2 } ] } ] },
      { "index": 2007, "instrs": [
        { "name": "Display Generic Dialog", "index": 1, "args": [
          { "name": "Message ID", "type": 5 }, { "name": "Dialog Type", "type": 4 }, { "name": "Number of Options", "type": 4 },
          { "name": "Entity ID", "type": 2 }, { "name": "Display Distance", "type": 6 } ] },
        { "name": "Display Status Message", "index": 3, "args": [ { "name": "Message ID", "type": 5 }, { "name": "Pad State", "type": 0 } ] },
        { "name": "Display Blinking Message", "index": 4, "args": [ { "name": "Message ID", "type": 5 } ] },
        { "name": "Display Area Welcome Message", "index": 14, "args": [ { "name": "Message ID", "type": 5 } ] } ] }
    ] }
    """;

    private static EventPort TextPort(MapText.Used? used = null) =>
        new(Emedf.Parse(Ds3TextDefs), Emedf.Parse(ErTextDefs), [(Ds3Id, ErId)], new FlagMap()) { Texts = used };

    private static void TextInScripts()
    {
        var er = Emedf.Parse(ErTextDefs);
        // Event 0 starts event 14000200 and passes it a message number; that event shows it as a status message.
        var script = OneEvent(0,
            Ins(2000, 0, 0, 14000200u, 10010161),
            Ins(2007, 1, 10010160, (short)0, (short)1, 4001500, 3f),    // "Door is locked", written in the line
            Ins(2007, 4, 10010700, (byte)0),                            // DS3's "Display Message" is the blinking one
            Ins(2007, 1, -1, (short)0, (short)1, 4001500, 3f));         // no message stays none
        var shown = new EMEVD.Event(14000200, EMEVD.Event.RestBehaviorType.Default);
        shown.Instructions.Add(Ins(2007, 3, 0, (byte)1));
        shown.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        script.Events.Add(shown);

        var used = new MapText.Used();
        var port = TextPort(used);
        port.Learn(script);
        var result = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot);
        var main = result.Events[0].Instructions;
        Expect(BitConverter.ToInt32(main[0].ArgData, 8) == MapText.Base + 10010161, $"a message passed to an event moves where the event is started ({BitConverter.ToInt32(main[0].ArgData, 8)})");
        Expect(Arg(main[1], "Message ID", er) == MapText.Base + 10010160, $"a dialog's message moves ({Arg(main[1], "Message ID", er)})");
        Expect(main[2].Bank == 2007 && main[2].ID == 4 && Arg(main[2], "Message ID", er) == MapText.Base + 10010700, "Display Message becomes Display Blinking Message with DS3's words");
        Expect(Arg(main[3], "Message ID", er) == -1, "no message (-1) stays none");
        var passed = result.Events[1].Instructions[0];
        Expect(Arg(passed, "Message ID", er) == 0 && result.Events[1].Parameters.Count == 1, "the line that takes the passed-in number keeps its placeholder and its parameter");
        Expect(used.Messages.SetEquals([10010160, 10010161, 10010700]) && used.Places.Count == 0, $"the numbers named are collected ({string.Join(" ", used.Messages)})");
        Expect(port.Stats.TextsMoved == 3 && port.Stats.ToString().Contains("3 messages"), port.Stats.ToString());
        result.Write();

        // An action button's "Help Message ID" is not event text handled here (ActionButtons gives it a row).
        Expect(EventPort.KindOf("Help Message ID") == EventPort.Kind.Other && EventPort.KindOf("Event Message ID") == EventPort.Kind.Other
               && EventPort.KindOf("Message Entity ID") == EventPort.Kind.Entity && EventPort.KindOf("Subarea Name Popup Message ID") == EventPort.Kind.Other,
            "only a plain Message ID is event text");

        // A boss health bar's name is an NpcName number: DS3's (Iudex Gundyr 905110) names nothing in Elden Ring.
        var names = new MapText.Used();
        var namePort = TextPort(names);
        Expect(EventPort.KindOf("Name ID") == EventPort.Kind.NpcName && namePort.Move(905110, EventPort.Kind.NpcName) == MapText.Base + 905110
               && names.Names.SetEquals([905110]) && namePort.Move(-1, EventPort.Kind.NpcName) == -1, "boss bar names move to DS3's own names");

        // Item lots the scripts award and AI rows they switch to move to the ported rows (Ds3Ids); unknown ones stay.
        var chrMap = EnemyPort.ChrMap.Parse(["think\t124000\tc7130\t71309000\tPus of Man"]);
        var idPort = new EventPort(Emedf.Parse(Ds3TextDefs), Emedf.Parse(ErTextDefs), [(Ds3Id, ErId)], new FlagMap())
        {
            Ids = new Ds3Ids(new Dictionary<long, long> { [4000505] = 900_000_100 }, chrMap, (type, id) => type == 3 && id == 2137 ? 8_000_100 : null),
        };
        Expect(EventPort.KindOf("Item Lot ID") == EventPort.Kind.ItemLot && EventPort.KindOf("AI ID") == EventPort.Kind.Think, "item lot and AI arguments are known");
        Expect(idPort.Move(4000505, EventPort.Kind.ItemLot) == 900_000_100 && idPort.Move(4700, EventPort.Kind.ItemLot) == 4700, "a ported script lot moves, an unported one stays");
        Expect(idPort.Move(124000, EventPort.Kind.Think) == 71309000 && idPort.Move(110070, EventPort.Kind.Think) == 110070, "a ported AI row moves, an unported one stays");
        idPort.Ids!.WithBehaviors(new() { [5810] = 1_600_005_810 }).WithSfx(new() { [830095] = 900_830_095 }).WithCameras(new() { [5250] = 900_005_250 });
        Expect(EventPort.KindOf("Behavior ID") == EventPort.Kind.Behavior && EventPort.KindOf("SFX ID") == EventPort.Kind.Sfx
               && EventPort.KindOf("Normal Camera ID") == EventPort.Kind.Camera && EventPort.KindOf("Locked Camera ID") == EventPort.Kind.Camera, "behaviour, effect and camera arguments are known");
        Expect(idPort.Move(5810, EventPort.Kind.Behavior) == 1_600_005_810 && idPort.Move(830095, EventPort.Kind.Sfx) == 900_830_095
               && idPort.Move(5250, EventPort.Kind.Camera) == 900_005_250 && idPort.Move(7000, EventPort.Kind.Behavior) == 7000, "ported behaviours, effects and cameras move, others stay");
        Expect(idPort.Ids.Item(3, 2137) == 8_000_100 && idPort.Ids.Item(3, 350) is null && idPort.Ids.Item(9, 2137) is null, "items by type");
    }

    /// <summary>DS3's achievements unlock none of Elden Ring's: the numbers are each game's own.</summary>
    private static void TextAchievements()
    {
        const string defs = """
        { "main_classes": [ { "name": "Event", "index": 2003, "instrs": [
            { "name": "Set Event Flag", "index": 2, "args": [ { "name": "Target Event Flag ID", "type": 5, "default": 0 }, { "name": "Desired Flag State", "type": 0, "default": 0 } ] },
            { "name": "Award Achievement", "index": 28, "args": [ { "name": "Achievement ID", "type": 5, "default": 0 } ] } ] } ] }
        """;
        var port = new EventPort(Emedf.Parse(defs), Emedf.Parse(defs), [(Ds3Id, ErId)], new FlagMap());
        var script = OneEvent(250, Ins(2003, 28, 27), Ins(2003, 28, 0), Ins(2003, 2, 6900, (byte)1));
        script.Events[0].Parameters.Add(new EMEVD.Parameter(1, 0, 0, 4));
        port.Learn(script);
        var lines = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0];
        Expect(EventPort.IsNoOp(lines.Instructions[0]) && EventPort.IsNoOp(lines.Instructions[1]) && lines.Instructions[2] is { Bank: 2003, ID: 2 } && lines.Parameters.Count == 0,
            "an achievement is not awarded, written in the line or handed over; the rest of the event runs");
    }

    /// <summary>
    /// The Fire Keeper's ending (14100100) waits for its cutscene to end, which Elden Ring's scripts do anyway; the opening
    /// (14000100) stays out; and a warp into another map lands where DS3's does, whichever script holds it.
    /// </summary>
    private static void EndingsAndWays()
    {
        const string defs = """
        { "main_classes": [ { "name": "Condition - Event", "index": 3, "instrs": [
            { "name": "IF Event Flag", "index": 0, "args": [ { "name": "Result Condition Group", "type": 3, "default": 0 }, { "name": "Desired Flag State", "type": 0, "default": 0 },
              { "name": "Target Event Flag Type", "type": 0, "default": 0 }, { "name": "Target Event Flag ID", "type": 2, "default": 0 } ] }
            FINISHED ] },
          { "name": "Event", "index": 2003, "instrs": [
            { "name": "Set Event Flag", "index": 2, "args": [ { "name": "Target Event Flag ID", "type": 5, "default": 0 }, { "name": "Desired Flag State", "type": 0, "default": 0 } ] },
            { "name": "Warp Player", "index": 14, "args": [ { "name": "Area ID", "type": 0, "default": 0 }, { "name": "Block ID", "type": 0, "default": 0 }, { "name": "Initial Area Entity ID", "type": 5, "default": 0 } ] } ] } ] }
        """;
        var ds3Defs = Emedf.Parse(defs.Replace("FINISHED", """, { "name": "IF Ongoing Cutscene Finished", "index": 31, "args": [ { "name": "Result Condition Group", "type": 3, "default": 0 }, { "name": "Cutscene ID", "type": 5, "default": 0 } ] }"""));
        var port = new EventPort(ds3Defs, Emedf.Parse(defs.Replace("FINISHED", "")), [(Ds3Id, ErId)], new FlagMap());
        var script = OneEvent(14100100, Ins(3, 31, (sbyte)0, 4102110), Ins(2003, 2, 6400, (byte)1));
        foreach (var other in new[] { OneEvent(14100109, Ins(3, 31, (sbyte)1, 4102110)), OneEvent(14000100, Ins(2003, 2, 6400, (byte)1)) })
            script.Events.AddRange(other.Events);
        port.Learn(script);
        var events = port.Convert(script, EMEVD.Game.Sekiro, e => e).Events;
        Expect(events.Select(e => e.ID).SequenceEqual([14100100L]) && EventPort.IsNoOp(events[0].Instructions[0]) && events[0].Instructions[1] is { Bank: 2003, ID: 2 },
            "the ending goes on after its cutscene; a group that asks for a cutscene's end and the opening are left out: " + string.Join(" ", events.Select(e => e.ID)));

        var kiln = OneEvent(14105510, Ins(2003, 14, (byte)50, (byte)0, 5002110));
        var dreg = OneEvent(15005000, Ins(2003, 14, (byte)50, (byte)0, 5002200));
        Expect(MapEvents.WarpPoints(ds3Defs, null, [kiln, dreg]).SequenceEqual([5002110, 5002200]) && MapEvents.WarpPoints(ds3Defs, null, [dreg]).SequenceEqual([5002200]),
            "the way into a map counts from every script, not only the map's own");
    }

    /// <summary>An item number handed to an event moves where the event is started (Firelink's thrones, 14000121).</summary>
    private static void TextPassedItems()
    {
        const string defs = """
        { "main_classes": [ { "name": "Condition - Event", "index": 3, "instrs": [
            { "name": "IF Player Has/Doesn't Have Item", "index": 4, "args": [ { "name": "Result Condition Group", "type": 3, "default": 0 }, { "name": "Item Type", "type": 0, "default": 0 },
              { "name": "Item ID", "type": 5, "default": 0 }, { "name": "Desired Possession State", "type": 0, "default": 0 } ] } ] } ] }
        """;
        var port = new EventPort(Emedf.Parse(defs), Emedf.Parse(defs), [(Ds3Id, ErId)], new FlagMap())
        {
            Ids = new Ds3Ids([], null, (type, id) => type == 3 && id is 2123 or 2126 ? 4_000_000 + id : type == 2 && id == 10040 ? 9_999 : null),
        };
        var script = OneEvent(0, Ins(2000, 0, 0, 14000121, 9213, 2123), Ins(2000, 0, 1, 9080, 2, 10040), Ins(2000, 0, 2, 9080, 3, 10040), Ins(2000, 0, 3, 14000121, 9214, 0));
        var throne = new EMEVD.Event(14000121);
        throne.Instructions.Add(Ins(3, 4, (sbyte)1, (byte)3, 0, (byte)1));
        throne.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        var covenant = new EMEVD.Event(9080);
        covenant.Instructions.Add(Ins(3, 4, (sbyte)1, (byte)0, 0, (byte)1));
        covenant.Parameters.Add(new EMEVD.Parameter(0, 1, 0, 1));
        covenant.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        script.Events.Add(throne);
        script.Events.Add(covenant);
        port.Learn(script);
        port.Learn(script);
        var calls = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions.Select(i => BitConverter.ToInt32(i.ArgData, 12)).ToList();
        Expect(calls.SequenceEqual([4_002_123, 9_999, 10040, 0]), "a throne's cinders and a covenant's ring become the ported items, an item of another type and none stay: " + string.Join(" ", calls));
        Expect(port.Stats is { IdsMoved: 2, IdsKept: >= 1 }, $"and are counted once ({port.Stats.IdsMoved} moved, {port.Stats.IdsKept} kept)");
    }

    // DS3's Painted World asks for 50 (m45, event 14505381), which is a shorter shake in Elden Ring; 104 is the same in both.
    private static void ScriptShakes()
    {
        const string both = """
        { "main_classes": [ { "name": "Camera", "index": 2008, "instrs": [
            { "name": "Set Camera Vibration", "index": 2, "args": [ { "name": "Vibration ID", "type": 5, "default": 0 }, { "name": "Entity ID", "type": 5, "default": 0 } ] } ] } ] }
        """;
        var defs = Emedf.Parse(both);
        var port = new EventPort(defs, defs, [(Ds3Id, ErId)], new FlagMap());
        var script = OneEvent(0, Ins(2008, 2, 50, 0), Ins(2008, 2, 104, 0));
        port.Learn(script);
        var numbers = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions.Select(l => Arg(l, "Vibration ID", defs)).ToList();
        Expect(numbers.SequenceEqual([550, 104]), "the shakes' numbers: " + string.Join(" ", numbers));
    }

    private static void TextBanners()
    {
        const string ds3 = """
        { "main_classes": [ { "name": "Event", "index": 2003, "instrs": [
            { "name": "Handle Boss Defeat", "index": 12, "args": [ { "name": "Entity ID", "type": 5, "default": 0 } ] },
            { "name": "Handle Boss Defeat and Display Banner", "index": 74, "args": [ { "name": "Entity ID", "type": 5, "default": 0 }, { "name": "Banner Type", "type": 0, "default": 0 } ] } ] },
          { "name": "Message", "index": 2007, "instrs": [ { "name": "Display Banner", "index": 2, "args": [ { "name": "Banner Type", "type": 0, "default": 0 } ] } ] } ] }
        """;
        const string er = """
        { "main_classes": [ { "name": "Event", "index": 2003, "instrs": [
            { "name": "Handle Boss Defeat and Display Banner", "index": 12, "args": [ { "name": "Entity ID", "type": 2, "default": 0 }, { "name": "Banner Type", "type": 0, "default": 8 } ] } ] },
          { "name": "Message", "index": 2007, "instrs": [ { "name": "Display Banner", "index": 2, "args": [ { "name": "Banner Type", "type": 0, "default": 0 } ] } ] } ] }
        """;
        var erDefs = Emedf.Parse(er);
        var port = new EventPort(Emedf.Parse(ds3), erDefs, [(Ds3Id, ErId)], new FlagMap());
        var script = OneEvent(0, Ins(2003, 12, 0), Ins(2003, 74, 0, (byte)1), Ins(2003, 74, 0, (byte)22), Ins(2003, 74, 0, (byte)19), Ins(2007, 2, (byte)15), Ins(2007, 2, (byte)8));
        port.Learn(script);
        var lines = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions;
        var types = lines.Select(l => Arg(l, "Banner Type", erDefs)).ToList();
        Expect(lines.Take(3).All(l => l is { Bank: 2003, ID: 12 }) && lines[3] is { Bank: 2007, ID: 2 } && types.SequenceEqual([23, 23, 24, 20, 33, 0]),
            "DS3's plain boss line and its two boss banners, duty fulfilled (no boss: the banner alone), victory, and one Elden Ring lacks: " + string.Join(" ", types));

        var def = new PARAMDEF { ParamType = "FE_TEXT_EFFECT_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s16, "resId"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, "textId"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, "seId"));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        foreach (var id in new[] { 1, 2, 3, 21 })
            param.Rows.Add(new PARAM.Row(id, "", def));
        Ds3Banners.AddRows(param);
        Ds3Banners.AddRows(param);
        Expect(param.Rows.Select(r => r.ID).SequenceEqual([1, 2, 3, 18, 19, 21]) && Convert.ToInt32(param[18]!["resId"].Value) == 3
               && Convert.ToInt32(param[19]!["textId"].Value) == Ds3Banners.All[1].TextId && Convert.ToInt32(param[18]!["seId"].Value) == 988880000,
            "a row each, once, sorted, with DS3's words and sound: " + string.Join(" ", param.Rows.Select(r => r.ID)));
        Expect(Ds3Banners.All.Select(b => b.TextId).Distinct().Count() == 2 && Ds3Banners.All.All(b => MapText.IsOurs(b.TextId)), "the words have numbers of their own");
    }

    /// <summary>The rows the program picks by itself: DS3's version beside each, and the list for the DLL.</summary>
    private static void RowsOfADs3Run()
    {
        static PARAM Table(string type, (string Name, PARAMDEF.DefType Type)[] fields, params (int Id, object[] Values)[] rows)
        {
            var def = new PARAMDEF { ParamType = type, DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
            foreach (var (name, kind) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, kind, name));
            var param = new PARAM { ParamType = type, Rows = [] };
            param.ApplyParamdef(def);
            foreach (var (id, values) in rows)
            {
                var row = new PARAM.Row(id, "", def);
                for (int i = 0; i < values.Length; i++)
                    row.Cells[i].Value = values[i];
                param.Rows.Add(row);
            }
            return param;
        }
        const PARAMDEF.DefType F = PARAMDEF.DefType.f32, S = PARAMDEF.DefType.s32;
        var er = new Dictionary<string, PARAM>
        {
            ["LockCamParam"] = Table("LOCK_CAM_PARAM_ST", [("camDistTarget", F), ("camFovY", F), ("lockTgtKeepTime", F)], (0, [3.8f, 48f, 2f]), (1, [4f, 43f, 2f])),
            ["KnockBackParam"] = Table("KNOCKBACK_PARAM_ST", [("damage_M_DecTime", F)], (0, [0.42f]), (1, [0.99f])),
            ["EnemyCommonParam"] = Table("ENEMY_COMMON_PARAM_ST", [("soundTargetTryApproachTime", S), ("searchTargetTryApproachTime", S), ("memoryTargetTryApproachTime", S)], (0, [30, 30, 30])),
            ["ActionButtonParam"] = Table("ACTIONBUTTON_PARAM_ST", [("radius", F), ("textId", S)], (1000, [1f, 1000]), (2000, [1f, 2000]), (2001, [1f, 2001]), (6100, [1.5f, 1800]), (6101, [1.5f, 1810])),
            ["FeTextEffectParam"] = Table("FE_TEXT_EFFECT_PARAM_ST", [("resId", S), ("textId", S)], (11, [11, 331311])),
            ["CalcCorrectGraph"] = Table("CACL_CORRECT_GRAPH_ST", [("stageMaxVal1", F), ("stageMaxGrowVal1", F)], (100, [25f, 800f]), (101, [15f, 95f]), (104, [15f, 105f]),
                (110, [150f, 105f]), (111, [150f, 105f]), (112, [150f, 105f]), (113, [150f, 105f]), (116, [150f, 105f]), (126, [35f, 10f]), (132, [20f, 40f]), (135, [20f, 40f]),
                (WeaponCurves.First, [18f, 25f]), (RunRows.Base + WeaponCurves.First, [20f, 40f])),
            ["EquipParamGoods"] = Table("EQUIP_PARAM_GOODS_ST", [("refId_default", S)], (1000, [-1]), (1001, [501000]), (1003, [501001]), (1005, [501002]), (1051, [501050])),
            ["SpEffectParam"] = Table("SP_EFFECT_PARAM_ST", [("changeHpEstusFlaskPoint", S), ("changeMpEstusFlaskPoint", S)], (501000, [-250, 0]), (501001, [-345, 0]), (501002, [-430, 0]), (501050, [0, -80]),
                (PeopleStats.LevelsBase + 5, [0, 0]), (RunRows.Base + PeopleStats.LevelsBase + 5, [0, 0])),
            ["ReinforceParamWeapon"] = Table("REINFORCE_PARAM_WEAPON_ST", [("physicsAtkRate", F)], (0, [1f]), (20000, [1f]), (20001, [1.15f]), (RunRows.Base + 20000, [1f]), (RunRows.Base + 20001, [1.1f])),
        };
        var ds3 = new Dictionary<string, PARAM>
        {
            ["LockCamParam"] = Table("LOCK_CAM_PARAM_ST", [("CamDistTarget", F), ("FovYChange", F)], (0, [4f, 43f]), (1, [4f, 43f])),
            ["KnockBackParam"] = Table("KNOCKBACK_PARAM_ST", [("damage_M_DecTime", F)], (0, [0.69f]), (1, [0.59f])),
            ["CalcCorrectGraph"] = Table("CACL_CORRECT_GRAPH_ST", [("stageMaxVal1", F), ("stageMaxGrowVal1", F)], (100, [15f, 550f]), (101, [20f, 150f]),
                (110, [150f, 120f]), (111, [150f, 121f]), (112, [150f, 122f]), (113, [150f, 123f]), (114, [150f, 124f]), (123, [35f, 0f]), (132, [35f, 30f]), (135, [35f, 30f])),
            ["EquipParamGoods"] = Table("EQUIP_PARAM_GOODS_ST", [("refId1", S), ("SuppleItemType", S)], (151, [2000, 1]), (153, [2001, 1]), (191, [2020, 2])),
            ["SpEffectParam"] = Table("SP_EFFECT_PARAM_ST", [("subHpPoint", S), ("subMpPoint", S)], (2000, [-250, 0]), (2001, [-335, 0]), (2020, [0, -85])),
        };
        List<string> notes = [], lines = [];
        for (int build = 0; build < 2; build++)
            lines = RunRows.AddRows(er.GetValueOrDefault, ds3.GetValueOrDefault, notes);
        float Value(string param, int id, string field) => Convert.ToSingle(er[param][id]![field].Value);
        Expect(notes.Count == 0 && lines.Count == RunRows.All.Count + 8 && lines[0] == "LOCK_CAM_PARAM_ST\t0\t900000000\tcamera" && lines.All(l => l.Split('\t')[3].Length < 40),
            "a line for each row, each name short enough for the DLL: " + string.Join(" | ", lines.Concat(notes)));
        Expect(Value("LockCamParam", 0, "camFovY") == 48 && Value("LockCamParam", RunRows.Base, "camFovY") == 43 && Value("LockCamParam", RunRows.Base, "camDistTarget") == 4
               && Value("LockCamParam", RunRows.Base, "lockTgtKeepTime") == 2 && Value("KnockBackParam", RunRows.Base + 1, "damage_M_DecTime") == 0.59f,
            "Elden Ring's rows stay, DS3's values stand beside them, and what DS3 lacks is Elden Ring's");
        Expect(er["LockCamParam"].Rows.Count == 4 && Value("ActionButtonParam", RunRows.Base + 6101, "radius") == 1.5f
               && RunRows.All.Where(s => s.Words is not null).All(s => MapText.IsOurs(s.TextId) && Value(s.Param, s.Source, "textId") == (float)s.TextId)
               && RunRows.All.Where(s => s.Words is not null).Select(s => s.TextId).Concat(Ds3Banners.All.Select(b => b.TextId)).Distinct().Count() == 8,
            "one row each after two builds, a prompt keeps its reach, and the words have numbers of their own");
        float[] Way(int id) => [.. new[] { "sound", "search", "memory" }.Select(what => Value("EnemyCommonParam", id, what + "TargetTryApproachTime"))];
        Expect(Way(RunRows.Base).SequenceEqual([1, 30, 1]) && Way(0).SequenceEqual([30, 30, 30]), "in a DS3 run an enemy goes after a noise or a lost target for a second before it begins to forget");
        Expect(Value("CalcCorrectGraph", RunRows.Base + 113, "stageMaxGrowVal1") == 124 && Value("CalcCorrectGraph", RunRows.Base + 116, "stageMaxGrowVal1") == 123
               && Value("CalcCorrectGraph", RunRows.Base + 110, "stageMaxGrowVal1") == 120, "frost and curse have other numbers in DS3 than in Elden Ring");
        var laid = RunRows.CurvesInRun(er["CalcCorrectGraph"], ds3["CalcCorrectGraph"]);
        Expect(Convert.ToSingle(laid[113]!["stageMaxGrowVal1"].Value) == 124 && Convert.ToSingle(laid[104]!["stageMaxGrowVal1"].Value) == 160 && Value("CalcCorrectGraph", 113, "stageMaxGrowVal1") == 105,
            "the curves of a DS3 run, for the steps that work with them");
        Expect(lines.Contains($"CACL_CORRECT_GRAPH_ST\t{WeaponCurves.First}\t{RunRows.Base + WeaponCurves.First}\tweapons by attributes") && lines.Count(l => l.StartsWith("REINFORCE_PARAM_WEAPON_ST")) == 2
               && Value("CalcCorrectGraph", RunRows.Base + 100, "stageMaxGrowVal1") == 550 && Value("CalcCorrectGraph", 100, "stageMaxGrowVal1") == 800
               && Value("CalcCorrectGraph", RunRows.Base + 104, "stageMaxVal1") == 40 && Value("CalcCorrectGraph", RunRows.Base + 104, "stageMaxGrowVal1") == 160,
            "what levels give is DS3's too, stamina by the curve made from its program, and every pair another step wrote is listed: " + string.Join(" | ", lines));
        Expect(Value("SpEffectParam", RunRows.Base + 501001, "changeHpEstusFlaskPoint") == -335 && Value("SpEffectParam", RunRows.Base + 501002, "changeHpEstusFlaskPoint") == -335
               && Value("SpEffectParam", RunRows.Base + 501050, "changeMpEstusFlaskPoint") == -85 && Value("SpEffectParam", 501001, "changeHpEstusFlaskPoint") == -345
               && lines.Contains($"SP_EFFECT_PARAM_ST\t501001\t{RunRows.Base + 501001}\thealth of a flask"),
            "a flask gives what DS3's Estus does at that upgrade, the last of DS3's from there on: " + string.Join(" | ", lines));
        ds3.Remove("KnockBackParam");
        Expect(RunRows.AddRows(er.GetValueOrDefault, ds3.GetValueOrDefault, notes).Count == RunRows.All.Count + 7 && notes is [{ } note] && note.Contains("DS3 has no KnockBackParam 1"),
            "a row DS3 lacks is left out and said: " + string.Join(" | ", notes));
    }

    private static void BossRewards()
    {
        static PARAM Table(params string[] fields)
        {
            var def = new PARAMDEF { ParamType = "GAME_AREA_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
            foreach (var f in fields)
                def.Fields.Add(new PARAMDEF.Field(def, f.EndsWith("TextId") ? PARAMDEF.DefType.s32 : PARAMDEF.DefType.u32, f));
            var param = new PARAM { ParamType = def.ParamType, Rows = [] };
            param.ApplyParamdef(def);
            return param;
        }
        // Paramdex spells DS3's field with a capital B.
        var ds3 = Table("BonusSoul_single", "BonusSoul_multi");
        foreach (var (id, souls) in new[] { (100, 15_000u), (3_000_800, 3000u), (4_000_800, 3000u), (4_000_830, 60_000u), (4_100_800, 100_000u) })
        {
            var row = new PARAM.Row(id, $"boss {id}", ds3.AppliedParamdef);
            row["BonusSoul_single"].Value = souls;
            row["BonusSoul_multi"].Value = souls + 1;
            ds3.Rows.Add(row);
        }
        var er = Table("bonusSoul_single", "bonusSoul_multi", "foundBossTextId", "notFindBossTextId", "defeatBossFlagId");
        foreach (var id in new[] { 10_000_800, 60_000_800 })
            er.Rows.Add(new PARAM.Row(id, "", er.AppliedParamdef));

        var rewards = BossSouls.Rewards(ds3, [(Ds3Id, ErId)]);
        BossSouls.AddRows(er, rewards);
        BossSouls.AddRows(er, rewards); // a second build
        int first = ErId.EntityBase + 800, second = ErId.EntityBase + 830;
        Expect(er.Rows.Select(r => r.ID).SequenceEqual(new[] { 10_000_800, 60_000_800, first, second }.Order()),
            "the ported map's two bosses, no other map's and none of DS3's leftovers: " + string.Join(" ", er.Rows.Select(r => r.ID)));
        Expect((uint)er[second]!["bonusSoul_single"].Value == 60_000 && (uint)er[second]!["bonusSoul_multi"].Value == 60_001
               && (int)er[second]!["foundBossTextId"].Value == -1 && (uint)er[second]!["defeatBossFlagId"].Value == 0, "DS3's souls, no summon sign text");
        var script = OneEvent(0, RunEvents.Make(2003, 12, first, (byte)23), RunEvents.Make(2003, 12, ErId.EntityBase + 860, (byte)23), RunEvents.Make(2003, 12, 0, (byte)23));
        Expect(BossSouls.Unpaid(script, er).SequenceEqual([ErId.EntityBase + 860]), "a boss line that pays nothing is found");
    }

    private static void HitParts()
    {
        // A .hkxpwv of DS3's: header, 4 bytes a body, 8 a bone, then 16 a body (group, FFFF, part number).
        static byte[] Pwv(params (short Group, byte Part)[] bodies)
        {
            var bytes = new byte[32 + bodies.Length * 4 + 2 * 8 + bodies.Length * 16];
            BitConverter.GetBytes((ushort)bodies.Length).CopyTo(bytes, 6);
            BitConverter.GetBytes((ushort)2).CopyTo(bytes, 8);
            for (int i = 0; i < bodies.Length; i++)
            {
                int at = 32 + bodies.Length * 4 + 2 * 8 + i * 16;
                BitConverter.GetBytes(bodies[i].Group).CopyTo(bytes, at);
                bytes[at + 4] = bodies[i].Part;
            }
            return bytes;
        }
        // RagdollParam: Gundyr's Pus of Man 1000 = bit 0, a sac 5186 = bit 7; row 0 says -1 (no bit).
        static int? Bit(int group) => group switch { 1000 => 0, 5186 => 7, 1600 => 1, 0 => -1, _ => null };
        var bodies = new Dictionary<string, HitPartSwitches.Body>
        {
            ["c5110"] = HitPartSwitches.Read(Pwv((-1, 0), (-1, 31), (1000, 3), (1000, 1), (1000, 2), (1000, 1), (0, 30)), Bit),
            ["c5180"] = HitPartSwitches.Read(Pwv((5186, 9), (-1, 7)), Bit),
            ["c3020"] = HitPartSwitches.Read(Pwv((1600, 5), (-1, 0)), Bit),
        };
        Expect(bodies["c5110"].For(0).SequenceEqual([1, 2, 3]) && bodies["c5110"].For(4).SequenceEqual([29]) && bodies["c5180"].For(7).SequenceEqual([9])
               && bodies["c5180"].Parts.Count == 1, "a bit's parts, once each; a bit no body has gives a part number none has");

        static EMEVD.Instruction Hit(int who, byte bit, byte mode) => RunEvents.Make(2004, 27, who, bit, mode);
        static EMEVD.Instruction Skip(byte lines) => RunEvents.Make(1000, 7, lines, (byte)1, (byte)1);
        const int Gundyr = 4000800, Tree = 3100800, Giant = 3700325;
        var defs = Emedf.Parse(Ds3SetupDefs);
        var switches = new HitPartSwitches(bodies.GetValueOrDefault, defs);
        HitPartSwitches.Map Map(EMEVD script) => new("m", script, id => id switch { Gundyr => ["c5110"], Tree => ["c5180"], Giant => ["c3020"], 7 => ["c5110", "c5180"], 8 => ["c9999"], _ => [] });

        var script = OneEvent(100, Skip(1), Skip(2), Skip(0), Hit(Gundyr, 0, 1), RunEvents.Make(2004, 1, 5, (byte)1));
        script.Events[0].Parameters.Add(new EMEVD.Parameter(4, 0, 0, 4));
        // The sac's event takes its bit as its third value; line 1 asks for the other two.
        var sac = new EMEVD.Event(200, EMEVD.Event.RestBehaviorType.Default);
        sac.Instructions.AddRange([Hit(Tree, 0, 1), RunEvents.Make(2004, 1, 0, (byte)0), Hit(Tree, 0, 0)]);
        sac.Parameters.AddRange([new(0, 4, 8, 1), new(1, 0, 0, 4), new(1, 4, 4, 1), new(2, 4, 8, 1)]);
        script.Events.Add(sac);
        script.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default) { Instructions = [RunEvents.Make(2000, 0, 0, 200, 6, 7, 7), RunEvents.Make(2000, 6, 300, Giant)] });
        var common = OneEvent(300, Hit(0, 1, 2));
        common.Events[0].Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        var note = switches.Apply([Map(script)], common);
        var own = script.Events[0];
        Expect(own.Instructions.Count == 7 && Enumerable.Range(0, 3).All(i => own.Instructions[3 + i].ArgData.Take(6).SequenceEqual(Hit(Gundyr, (byte)(i + 1), 1).ArgData.Take(6))),
            "Gundyr's line becomes one for each of the three parts");
        Expect(own.Instructions[0].ArgData[0] == 1 && own.Instructions[1].ArgData[0] == 4 && own.Instructions[2].ArgData[0] == 0 && own.Parameters.Single().InstructionIndex == 6,
            "a skip past the line skips them all, one that ends before it stays, the parameter follows its line");
        var starts = script.Events[2].Instructions;
        Expect(BitConverter.ToInt32(starts[0].ArgData, 16) == 9 && BitConverter.ToInt32(starts[0].ArgData, 12) == 7 && sac.Instructions[0].ArgData[4] == 0, "the sac's event is started with part 9 for bit 7");
        Expect(common.Events[0].Instructions.Single().ArgData[4] == 5 && !note.Contains("FAIL") && note.Contains("4 lines") && note.Contains("2 lines added"), "the common event names the giant's part: " + note);

        // Two characters with different parts there, one without records, and a value another line uses too.
        foreach (var (line, why) in new[] { (Hit(7, 0, 1), "different parts"), (Hit(8, 0, 1), "c9999"), (Hit(9, 0, 1), "no character") })
        {
            var odd = OneEvent(400, line);
            Expect(switches.Apply([Map(odd)]) is var told && told.Contains("FAIL hit parts: m event 400 line 0") && told.Contains(why) && odd.Events[0].Instructions[0].ArgData[4] == 0, "told: " + why);
        }
        sac.Parameters.Add(new EMEVD.Parameter(1, 4, 8, 1));
        Expect(switches.Apply([Map(script)]).Contains("serves another line too") && BitConverter.ToInt32(starts[0].ArgData, 16) == 9, "a value with two uses stays");
        Expect(switches.Apply([Map(OneEvent(500, Skip(1)))]) == "", "no such line, nothing said");
    }

    private static void TextPlaces()
    {
        var er = Emedf.Parse(ErTextDefs);
        var script = OneEvent(0, Ins(2007, 11, 3000));
        var used = new MapText.Used();
        var port = TextPort(used);
        port.Learn(script);
        var line = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions[0];
        Expect(line.Bank == 2007 && line.ID == 14 && Arg(line, "Message ID", er) == MapText.Base + 3000, $"the welcome line names DS3's area name ({line.Bank}[{line.ID}] {Arg(line, "Message ID", er)})");
        Expect(used.Places.SetEquals([3000]) && used.Messages.Count == 0, "an area name is a place name, not an event message");

        Expect(MapText.CollisionPlace(3000) == MapText.Base + 3000, "a collision's area name moves");
        Expect(MapText.CollisionPlace(-1) == -1 && MapText.CollisionPlace(0) == -1, "a collision with no area name (or 0) names none before filling");
        Expect(MapText.CollisionPlace(-3000) == MapText.Base + 3000,
            "a negative area name (DS3: the rest of the area, no banner) names the area: Elden Ring shows the name on every load, and -1 showed ?PlaceName? on respawn (1.0.721)");
        var ground = new List<MSBE.Part.Collision>();
        foreach (var n in new short[] { 3000, -3000, -3000, -3100, -1, 0 })
            ground.Add(new MSBE.Part.Collision { LocationTextID = MapText.CollisionPlace(n) });
        Expect(MapText.FillCollisionPlaces(ground) == 2 && ground.All(c => c.LocationTextID > 0) && ground[4].LocationTextID == MapText.Base + 3000
               && ground[3].LocationTextID == MapText.Base + 3100, "unnamed collisions take the map's main area name; named ones keep theirs");
        Expect(MapText.Message(10010160) == MapText.Base + 10010160 && MapText.Message(MapText.Base + 5) == MapText.Base + 5,
            "messages move, and a moved number doesn't move twice");
    }

    private static void TextObjAct()
    {
        PARAMDEF Def(params (PARAMDEF.DefType Type, string Name)[] fields)
        {
            var def = new PARAMDEF { ParamType = "OBJ_ACT_PARAM_ST", DataVersion = 1 };
            foreach (var (t, n) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, t, n));
            return def;
        }
        var ds3Def = Def((PARAMDEF.DefType.s32, "actionEnableMsgId"), (PARAMDEF.DefType.s32, "actionFailedMsgId"), (PARAMDEF.DefType.s32, "spQualifiedPassEventFlag"),
            (PARAMDEF.DefType.u8, "spQualifiedType"), (PARAMDEF.DefType.s32, "actionButtonParamId"));
        var erDef = Def((PARAMDEF.DefType.s32, "actionEnableMsgId"), (PARAMDEF.DefType.s32, "actionFailedMsgId"), (PARAMDEF.DefType.u32, "spQualifiedPassEventFlag"),
            (PARAMDEF.DefType.u8, "spQualifiedType"), (PARAMDEF.DefType.s32, "actionButtonParamId"));
        var ds3 = new PARAM { ParamType = ds3Def.ParamType, Rows = [] };
        void Ds3Row(int id, int failed)
        {
            var row = new PARAM.Row(id, "", ds3Def);
            row["actionEnableMsgId"].Value = 10010400;
            row["actionFailedMsgId"].Value = failed;
            row["spQualifiedPassEventFlag"].Value = -1;
            row["actionButtonParamId"].Value = -1;
            ds3.Rows.Add(row);
        }
        Ds3Row(300310, 10010161); // "Does not open from this side"
        Ds3Row(300320, -1);
        PARAM Er()
        {
            var er = new PARAM { ParamType = erDef.ParamType, Rows = [] };
            var template = new PARAM.Row(ObjectPort.ObjActTemplateRow, "door", erDef);
            template["actionEnableMsgId"].Value = -1;
            template["actionFailedMsgId"].Value = 4000;
            er.Rows.Add(template);
            return er;
        }

        var notes = new List<string>();
        var used = new HashSet<int>();
        var er = Er();
        ObjectPort.AddObjActRows(er, ds3, null, notes, used);
        Expect((int)er[70300310]["actionFailedMsgId"].Value == MapText.Base + 10010161, $"the failed message names DS3's text ({er[70300310]["actionFailedMsgId"].Value})");
        Expect((int)er[70300320]["actionFailedMsgId"].Value == -1, "a row with no failed message keeps none");
        Expect((int)er[70300310]["actionEnableMsgId"].Value == -1, "the prompt message is the template's (Elden Ring prompts come from the action button row)");
        Expect(used.SetEquals([10010161]) && notes.Single().Contains("1 \"can't do that\" messages"), notes[0]);

    }

    private static void TextMerge()
    {
        var fmg = new FMG { Version = FMG.FMGVersion.DarkSouls3 };
        fmg.Entries.Add(new FMG.Entry(4000, "Elden Ring's own line"));
        fmg.Entries.Add(new FMG.Entry(MapText.Base + 7, "from an earlier run"));
        var own = new Dictionary<int, string> { [10010160] = "Door is locked", [10010161] = "Does not open from this side", [0] = "zero" };
        var other = new Dictionary<int, string> { [9000] = "Lever does not move", [10010160] = "a conversation line with the same number" };
        var (added, fromOther, missing) = MapText.Merge(fmg, own, other, [10010160, 9000, 9001, 9000, -1]);
        Expect(added == 2 && fromOther == 1 && missing.SequenceEqual([9001]), $"{added} of DS3's own, {fromOther} from other files, missing {string.Join(" ", missing)}");
        Expect(fmg.Entries.Select(e => e.ID).SequenceEqual([4000, MapText.Base + 9000, MapText.Base + 10010160, MapText.Base + 10010161]),
            $"Elden Ring's text stays, the earlier run's goes, in order: {string.Join(" ", fmg.Entries.Select(e => e.ID))}");
        Expect(fmg.Entries.Single(e => e.ID == MapText.Base + 10010160).Text == "Door is locked", "the event text file's words win over another file's under the same number");
        var again = FMG.Read(fmg.Write());
        Expect(again.Entries.Count == 4 && again.Entries[^1].Text == "Does not open from this side", "the file writes and reads back");
        var goods = new Dictionary<int, string> { [2001] = "Tower Key " };
        Expect(MapText.GoodsTags("Used <?gdsparam@2001?>", goods) == "Used Tower Key" && MapText.GoodsTags("Used <?gdsparam@7?> and <?hostName?>", goods) == "Used <?gdsparam@7?> and <?hostName?>",
            "an item tag becomes DS3's item name; a tag with no name, and other tags, stay");
        Expect(MapText.IsOurs(MapText.Base + 1) && MapText.IsOurs(-(MapText.Base + 1)) && !MapText.IsOurs(99_999_999), "our numbers are told from Elden Ring's");
    }
}
