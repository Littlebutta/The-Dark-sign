using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of boss kits: a DS3 boss's own map events, carried into common.emevd under fixed IDs.</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> KitChecks()
    {
        yield return ("boss kits: the fight's events that only touch its characters travel, arena lines are blanked, the rest stay", KitFind);
        yield return ("boss kits: kit events wait for the kit, use kit entities/flags/SpEffects, hide late companions, rerun-safe", KitEvents);
        yield return ("action buttons: a DS3 row named by IF Action Button in Area gets an Elden Ring copy, once", FightActionButtons);
        yield return ("warp points: DS3 warp destinations become player parts with their moved entity ID, once", FightWarpPoints);
        yield return ("boss arenas: arrival on a player point, else a DS3 warp point in the area, else the boss's floor + 0.5 m", FightArrival);
        yield return ("boss arenas: a first encounter waiting on a flag only dialogue sets is opened near the talk prompt", FightTalkGate);
        yield return ("boss kits: the F1 spawner's table names the boss, its kit entity and its companions, only when all are ported", KitLines);
        yield return ("boss spawns: bars, music and later characters as steps the F1 menu can check; AI-message steps listed as left out", SpawnSteps);
        yield return ("boss spawns: people come with their look, the player's arrival begins the fight, a boss always gets its bar, partners stay near", SpawnPeople);
    }

    // Both games' forms of what the kit checks use (DarkScript3's names; DS3 and Elden Ring share these layouts).
    private const string KitDefs = """
    { "main_classes": [
      { "index": 0, "instrs": [
        { "name": "IF Condition Group", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Condition Group State", "type": 0 },
          { "name": "Target Condition Group", "type": 3 } ] } ] },
      { "index": 3, "instrs": [
        { "name": "IF Event Flag", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Action Button in Area", "index": 24, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Action Button Parameter ID", "type": 5 },
          { "name": "Starting Point Area Entity ID", "type": 5 } ] },
        { "name": "IF In/Outside Area", "index": 2, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired State", "type": 0 },
          { "name": "Target Entity ID", "type": 2 }, { "name": "Area Entity ID", "type": 2 },
          { "name": "Number of Target Characters", "type": 5 } ] } ] },
      { "index": 4, "instrs": [
        { "name": "IF Character Has SpEffect", "index": 5, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "SpEffect ID", "type": 5 }, { "name": "Should Have", "type": 0 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] },
        { "name": "IF Character Has Event Message", "index": 8, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Event Message ID", "type": 5 }, { "name": "Should Have", "type": 0 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] } ] },
      { "index": 1001, "instrs": [
        { "name": "WAIT Fixed Time (Seconds)", "index": 0, "args": [ { "name": "Time (Seconds)", "type": 6 } ] } ] },
      { "index": 1003, "instrs": [
        { "name": "END IF Event Flag", "index": 2, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] } ] },
      { "index": 2000, "instrs": [
        { "name": "Initialize Event", "index": 0, "args": [
          { "name": "Event Slot Number", "type": 5 }, { "name": "Event ID", "type": 2 }, { "name": "Additional Arguments", "type": 2 } ] } ] },
      { "index": 2003, "instrs": [
        { "name": "Set Event Flag", "index": 2, "args": [ { "name": "Event Flag ID", "type": 2 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Warp Player", "index": 14, "args": [
          { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Initial Area ID", "type": 5 } ] } ] },
      { "index": 2004, "instrs": [
        { "name": "Change Character Enable State", "index": 5, "args": [
          { "name": "Character Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Set SpEffect", "index": 8, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "SpEffect ID", "type": 5 } ] } ] }
    ] }
    """;

    // A Pontiff-like fight in m40: the boss (group 4005850, first health bar), his clone outside the group that the
    // half-health event enables, a person, an ordinary enemy, and one event of each kind that must stay with the map.
    private static (MSB3 Msb, EMEVD Script) PontiffLike()
    {
        var ds3 = SyntheticDs3();
        var collision = ds3.Parts.Collisions[0].Name;
        foreach (var model in new[] { "c5140", "c1240" })
            ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = model });
        MSB3.Part.Enemy Enemy(string name, int entity, int npc, int think, int group = 0)
        {
            var e = new MSB3.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = npc, ThinkParamID = think, CollisionName = collision };
            e.EntityGroups[0] = group;
            return e;
        }
        ds3.Parts.Enemies.Add(Enemy("c5140_0000", 4000850, 514000, 514000, 4005850));
        ds3.Parts.Enemies.Add(Enemy("c5140_0001", 4000851, 514001, 514001));
        ds3.Parts.Enemies.Add(Enemy("c0000_0170", 4000870, 100000, 0));
        ds3.Parts.Enemies.Add(Enemy("c1240_0000", 4000100, 124000, 124000));
        var area = new MSB3.Region.Event { Name = "boss area", EntityID = 4002850, Position = new Vector3(0, 10, 0), Shape = new MSB.Shape.Box(20, 20, 6) };
        ds3.Regions.Add(area);

        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            script.Events.Add(e);
            return e;
        }
        Event(14005899, RunEvents.Make(2000, 6, BossArenas.Ds3BossFight, 14000850, 4001850, 4002850, 14005855, 4001850, 4005850, 14000851, 0));
        Event(14005860, RunEvents.Make(2003, 11, (byte)1, 4000850, (short)0, 905140));
        // The half-health switch: waits on the boss's AI message, buffs him, brings the clone in behind a cutscene.
        Event(14005880,
            RunEvents.Make(1003, 2, (byte)0, (byte)1, (byte)0, 14000850),
            RunEvents.Make(4, 5, (sbyte)1, 4000850, 10636, (byte)0, (sbyte)0, 1f),
            RunEvents.Make(4, 8, (sbyte)1, 4000850, 10, (byte)1, (sbyte)0, 1f),
            RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)1),
            RunEvents.Make(2002, 4, 45000010, 0, 4002812, (byte)40, (byte)0, 10000),
            RunEvents.Make(2004, 8, 4000850, 10636),
            RunEvents.Make(2004, 5, 4000851, (byte)1),
            RunEvents.Make(2003, 2, 14005801, (byte)1));
        Event(14005881, RunEvents.Make(3, 2, (sbyte)0, (byte)1, 10000, 4002850, 1), RunEvents.Make(2004, 8, 4000850, 10637)); // waits on a region
        Event(14005882, RunEvents.Make(4, 8, (sbyte)0, 4000850, 20, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 8, 4000870, 10638)); // acts on a person only
        Event(14005883, RunEvents.Make(4, 8, (sbyte)0, 4000850, 30, (byte)1, (sbyte)0, 1f), RunEvents.Make(2000, 0, 0, 14005880u, 0u)); // starts an event
        Event(14005884, RunEvents.Make(4, 8, (sbyte)0, 4000850, 40, (byte)1, (sbyte)0, 1f), RunEvents.Make(2003, 2, 14000850, (byte)1)); // ends the fight
        Event(14005885, RunEvents.Make(4, 8, (sbyte)0, 4000100, 50, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 8, 4000100, 10639)); // not the boss
        return (ds3, script);
    }

    private static void KitFind()
    {
        var (msb, script) = PontiffLike();
        var kits = BossKits.Find(msb, script, Ds3Id, Emedf.Parse(KitDefs));
        Expect(kits.Count == 1, $"{kits.Count} kits");
        var k = kits[0];
        Expect(k.Boss.Ds3Entity == 4000850 && k.Boss.Model == "c5140" && k.Boss.NpcParam == 514000, "the boss is the health-bar member");
        Expect(k.Companions.Select(c => c.Ds3Entity).SequenceEqual([4000851]), "the clone is a companion; the person and other enemies aren't: "
            + string.Join(" ", k.Companions.Select(c => c.Ds3Entity)));
        Expect(k.Events.Select(e => e.ID).SequenceEqual([14005880L]), "only the half-health event travels: " + string.Join(" ", k.Events.Select(e => e.ID)));
        Expect(k.Defeated == 14000850 && k.Entry == 14005855 && k.FirstEncounter == 14000851, "the fight's flags");
        var cut = k.Events[0].Instructions[4];
        Expect(EventPort.IsNoOp(cut), "the cutscene line is blanked, keeping the line count");
        Expect(BossKits.LateCharacters(k).SequenceEqual([4000851]), "the clone is brought in later");
        Expect(script.Events.Single(e => e.ID == 14005880).Instructions[4].Bank == 2002, "the map's own script is untouched");
    }

    private static void KitEvents()
    {
        var (msb, script) = PontiffLike();
        var defs = Emedf.Parse(KitDefs);
        var kits = BossKits.Find(msb, script, Ds3Id, defs);
        var common = SyntheticCommon();
        long? Sp(long id) => id == 10636 ? 700_010_636 : null;
        var note = BossKits.AddTo(common, kits, defs, defs, new FlagMap(), Sp);
        BossKits.AddTo(common, kits, defs, defs, new FlagMap(), Sp);
        common = EMEVD.Read(common.Write());
        Expect(note.Contains("1 of 1"), note);
        var events = common.Events.Where(e => BossKits.IsKitEvent(e.ID)).OrderBy(e => e.ID).ToList();
        Expect(events.Count == 2, $"the kit event and its start, once after a rerun: {events.Count}");
        var inits = common.Events.Single(e => e.ID == 0).Instructions.Where(i => i.Bank == 2000 && i.ID == 0).Select(i => BitConverter.ToUInt32(i.ArgData, 4)).ToList();
        Expect(events.All(e => inits.Count(id => id == e.ID) == 1), "each started once from the constructor");

        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        uint boss = BossKits.KitEntity(4000850), clone = BossKits.KitEntity(4000851);
        Expect(boss == 1_194_000_850, $"kit entity {boss}");
        var phase = events[0].Instructions;
        Expect(phase[0].Bank == 3 && phase[0].ID == 0 && U(phase[0], 4) is var ready && ready >= BossKits.FirstFlag && ready < BossKits.FirstFlag + BossKits.FlagCount,
            "waits for the kit's ready flag first");
        var end = phase[1];
        Expect(end.Bank == 1003 && end.ID == 2 && U(end, 4) >= BossKits.FirstFlag && U(end, 4) < BossKits.FirstFlag + BossKits.FlagCount, "the defeated flag is a kit flag");
        Expect(phase.Any(i => i.Bank == 4 && i.ID == 8 && U(i, 4) == boss), "the AI message is read from the kit boss");
        Expect(phase.Any(i => i.Bank == 2004 && i.ID == 8 && U(i, 0) == boss && BitConverter.ToInt32(i.ArgData, 4) == 700_010_636), "the SpEffect goes to its ported row");
        Expect(phase.Any(i => i.Bank == 2004 && i.ID == 5 && U(i, 0) == clone && i.ArgData[4] == 1), "the clone is enabled by kit entity");
        Expect(!phase.Any(i => i.Bank == 2002), "no cutscene");

        var start = events[1].Instructions;
        int Index(Func<EMEVD.Instruction, bool> f) => start.FindIndex(i => f(i));
        int loadedBoss = Index(i => i.Bank == 4 && i.ID == 7 && U(i, 4) == boss), loadedClone = Index(i => i.Bank == 4 && i.ID == 7 && U(i, 4) == clone);
        int hide = Index(i => i.Bank == 2004 && i.ID == 5 && U(i, 0) == clone && i.ArgData[4] == 0);
        int readyOn = Index(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == U(phase[0], 4) && i.ArgData[8] == 1);
        int readyOff = Index(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == U(phase[0], 4) && i.ArgData[8] == 0);
        Expect(readyOff >= 0 && readyOff < loadedBoss && loadedBoss < hide && loadedClone < hide && hide < readyOn && readyOn == start.Count - 1,
            $"start: flags off, wait for both, hide the clone, then ready ({readyOff} {loadedBoss} {loadedClone} {hide} {readyOn})");
        Expect(start.Count(i => i.Bank == 2003 && i.ID == 66 && i.ArgData[8] == 1) == 3, "entry, first encounter and ready turn on");
    }

    private static void KitLines()
    {
        var (msb, script) = PontiffLike();
        var kits = BossKits.Find(msb, script, Ds3Id, Emedf.Parse(KitDefs));
        EnemyPort.ErEnemy? Ported(BossKits.Character c) =>
            c.Model == "c5140" ? new EnemyPort.ErEnemy("c7140", 71400000 + c.NpcParam % 10, 71400000, "Pontiff Sulyvahn", true, "test") : null;
        var lines = BossKits.Lines(kits, Ported);
        Expect(lines.Count == 2 && lines[0].StartsWith('#'), $"{lines.Count} lines");
        Expect(lines[1] == $"c7140\t71400000\t1194000850\tBoss 14000850\tc7140:71400001:71400000:1194000851", lines[1]);
        Expect(BossKits.Lines(kits, c => c.Ds3Entity == 4000850 ? Ported(c) : null).Count == 1,
            "a kit with an unported companion has no line: its start would wait for the companion for ever");
        Expect(BossKits.Lines(kits, _ => null).Count == 1, "an unported boss has no line");
    }

    private static void SpawnSteps()
    {
        var (msb, script) = PontiffLike();
        msb.Regions.Add(new MSB3.Region.Sound { Name = "boss bgm 1", EntityID = 4003850, SoundID = 371000, SoundType = MSB3.Region.Sound.SndType.BGM });
        msb.Regions.Add(new MSB3.Region.Sound { Name = "boss bgm 2", EntityID = 4003851, SoundID = 371001, SoundType = MSB3.Region.Sound.SndType.BGM });
        // The clone stands 4 m ahead of Pontiff (yaw 90: DS3 yaw 0 looks along -Z, so 90 looks along -X).
        var boss = msb.Parts.Enemies.Single(e => e.EntityID == 4000850);
        boss.Rotation = new Vector3(0, 90, 0);
        msb.Parts.Enemies.Single(e => e.EntityID == 4000851).Position = boss.Position + new Vector3(-4, 1, 0);
        EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            script.Events.Add(e);
            return e;
        }
        // Phase-1 music once the entry flag is on; phase 2 (music, the clone's bar, the clone) through a flag that an
        // HP event turns on.
        Event(14005861, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14005855u), RunEvents.Make(2010, 4, 4003850, (byte)1));
        Event(14005862, RunEvents.Make(4, 2, (sbyte)0, 4000850, (sbyte)5, 0.5f, (sbyte)0, 1f), RunEvents.Make(2003, 2, 14005802u, (byte)1));
        Event(14005863, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14005802u), RunEvents.Make(2010, 4, 4003851, (byte)1),
            RunEvents.Make(2003, 11, (byte)1, 4000851, (short)1, 905141), RunEvents.Make(2004, 5, 4000851, (byte)1));
        var fights = BossSpawns.Find(msb, script, Ds3Id);
        Expect(fights.Count == 1, $"{fights.Count} fights");
        var f = fights[0];
        Expect(f.Characters.Select(c => (c.Ds3Entity, c.Late)).SequenceEqual([(4000850, false), (4000851, true)]),
            "Pontiff, then his clone brought in later: " + string.Join(" ", f.Characters.Select(c => $"{c.Ds3Entity}{(c.Late ? "*" : "")}")));
        var off = f.Characters[1].Offset;
        Expect(MathF.Abs(off.Z - 4) < 0.01f && MathF.Abs(off.X) < 0.01f && MathF.Abs(off.Y - 1) < 0.01f, $"the clone's offset in Pontiff's frame: {off}");
        Expect(f.Steps.Count == 3 && f.Steps.Count(s => s.When is BossSpawns.Begun) == 2, "bar and phase-1 music as the fight begins, one HP step: "
            + string.Join(" ", f.Steps.Select(s => $"{s.Event}:{s.When}")));
        var hp = f.Steps.Single(s => s.When is BossSpawns.HpAtMost);
        Expect(hp.When == new BossSpawns.HpAtMost(4000850, 0.5f) && hp.Do.Count == 3, "the flag is followed to the HP event that sets it");
        Expect(f.LeftOut.Any(l => l.StartsWith("14005880:") && l.Contains("AI event message")), "the AI-message event is left out: " + string.Join("; ", f.LeftOut));

        EnemyPort.ErEnemy? Ported(BossSpawns.Character c) =>
            c.Model == "c5140" ? new EnemyPort.ErEnemy("c7140", 71400000 + c.NpcParam % 10, 71400000, "Pontiff Sulyvahn", true, "test") : null;
        var lines = BossSpawns.Lines(fights, Ported, id => id + 700_000_000, n => MapText.Base + n);
        Expect(lines.Count == 2 && lines[0].StartsWith('#'), $"{lines.Count} lines");
        var cols = lines[1].Split('\t');
        Expect(cols.Length == 5 && cols[0] == "c7140" && cols[1] == "71400000", lines[1]);
        Expect(cols[3] == "c7140:71400000:71400000:0:0:0:0,c7140:71400001:71400000:0:1:4:1", cols[3]);
        Expect(cols[4] == $"start>b:0:0:{MapText.Base + 905140};start>m:m000371000.wav;hp:0:0.5>m:m000371001.wav,b:1:1:{MapText.Base + 905141},c:1", cols[4]);
        Expect(BossSpawns.Lines(fights, c => c.Ds3Entity == 4000850 ? Ported(c) : null, null, n => n).Count == 1, "an unported partner: no line");
        // The unseen helpers a boss attacks with stay out (only the map's scripts bring them to it), unless the fight shows a bar for one.
        var orb = f with { Characters = [.. f.Characters, new BossSpawns.Character(4000852, "c5021", 502100, 502100, default, false)] };
        Expect(BossSpawns.WithoutHelpers(orb, m => m == "c5021").Characters.Count == 2 && BossSpawns.WithoutHelpers(orb, _ => true).Characters.Count == 2
               && BossSpawns.WithoutHelpers(orb, _ => false).Characters.Count == 3, "an unseen helper without a bar stays out of a spawned fight");
        // Each character thinks with its own DS3 row, listed by the Elden Ring model (Friede's second stage).
        var thinks = EnemyPort.ChrMap.Parse(["npc\t514001\tc7140\t71400001\t71409000\tPontiff", "think\t514000\tc7140\t71409000\tPontiff", "think\t514010\tc7140\t71409010\tPontiff"]);
        var stage = new EnemyPort.ErEnemy("c7140", 71400001, 71409000, "Pontiff", true, "test");
        Expect(BossSpawns.WithThink(thinks, stage, 514010)?.ThinkParam == 71409010 && BossSpawns.WithThink(thinks, stage, 999999)?.ThinkParam == 71409000
               && BossSpawns.WithThink(thinks, null, 514010) is null, "a spawned character keeps its own row's script");
    }

    private static void SpawnPeople()
    {
        // The Champion's Gravetender's fight, shaped like DS3's m45_00_00_00: the Greatwolf (on its ledge) and the
        // Gravetender (a person, 22 m below and 20 m behind it) in the boss group; music as the player walks in as
        // the host, the wolf and its bar once the Gravetender is below 45%, and music that waits on the wolf reaching
        // an area.
        (MSB3 Msb, EMEVD Script) Gravetender(bool barOnlyOnAiMessage)
        {
            var ds3 = SyntheticDs3();
            var collision = ds3.Parts.Collisions[0].Name;
            foreach (var model in new[] { "c6030", "c0000" })
                ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = model });
            MSB3.Part.Enemy Enemy(string name, int entity, int npc, Vector3 at)
            {
                var e = new MSB3.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = npc, ThinkParamID = npc, CollisionName = collision, Position = at };
                e.EntityGroups[0] = 4005860;
                return e;
            }
            ds3.Parts.Enemies.Add(Enemy("c6030_0000", 4000861, 603001, new Vector3(0, 30, 0)));
            ds3.Parts.Enemies.Add(Enemy("c0000_0009", 4000860, 21300, new Vector3(0, 8, 20)));
            ds3.Regions.Add(new MSB3.Region.Event { Name = "boss area", EntityID = 4002850, Position = new Vector3(0, 10, 0), Shape = new MSB.Shape.Box(80, 80, 40) });
            ds3.Regions.Add(new MSB3.Region.Sound { Name = "bgm 1", EntityID = 4003860, SoundID = 375000, SoundType = MSB3.Region.Sound.SndType.BGM });
            ds3.Regions.Add(new MSB3.Region.Sound { Name = "bgm 2", EntityID = 4003861, SoundID = 375001, SoundType = MSB3.Region.Sound.SndType.BGM });
            var script = new EMEVD(EMEVD.Game.DarkSouls3);
            void Event(long id, params EMEVD.Instruction[] lines)
            {
                var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
                e.Instructions.AddRange(lines);
                script.Events.Add(e);
            }
            Event(14005899, RunEvents.Make(2000, 6, BossArenas.Ds3BossFight, 14000860, 4001860, 4002850, 14005865, 4001860, 4005860, 14000861, 0));
            Event(14005870, RunEvents.Make(3, 2, (sbyte)0, (byte)1, 10000, 4002850, 1), RunEvents.Make(4, 3, (sbyte)0, 10000, (byte)2, 1f),
                RunEvents.Make(2010, 4, 4003860, (byte)1));
            Event(14005871, barOnlyOnAiMessage ? RunEvents.Make(4, 8, (sbyte)0, 4000861, 10, (byte)1, (sbyte)0, 1f)
                    : RunEvents.Make(4, 2, (sbyte)0, 4000860, (sbyte)3, 0.45f, (sbyte)0, 1f),
                RunEvents.Make(2004, 5, 4000861, (byte)1), RunEvents.Make(2003, 11, (byte)1, 4000861, (short)1, 906030));
            Event(14005872, RunEvents.Make(3, 2, (sbyte)0, (byte)1, 4000861, 4002850, 1), RunEvents.Make(2010, 4, 4003861, (byte)1));
            return (ds3, script);
        }
        var (msb, script) = Gravetender(false);
        var fights = BossSpawns.Find(msb, script, Ds3Id);
        Expect(fights.Count == 1, $"{fights.Count} fights");
        var f = fights[0];
        Expect(f.Characters.Select(c => (c.Ds3Entity, c.Late)).SequenceEqual([(4000861, true), (4000860, false)]),
            "the wolf (its bar is the fight's) comes later; the Gravetender, whose health a step watches, is a partner: "
            + string.Join(" ", f.Characters.Select(c => $"{c.Ds3Entity}{(c.Late ? "*" : "")}")));
        Expect(f.Characters[1].Offset == new Vector3(0, 0, -BossSpawns.MaxReach),
            $"the Gravetender stands level with the wolf, at most {BossSpawns.MaxReach} m away: {f.Characters[1].Offset}");
        Expect(f.Steps.Count == 2 && f.Steps[0].Event == 14005870 && f.Steps[0].When is BossSpawns.Begun,
            "the player's arrival as the host is the fight beginning: " + string.Join(" ", f.Steps.Select(s => $"{s.Event}:{s.When}")));
        Expect(f.Steps[1].When == new BossSpawns.HpAtMost(4000860, 0.45f), "the person's health is a condition the menu checks");
        Expect(f.LeftOut.Any(l => l.StartsWith("14005872:") && l.Contains("a character in an area")),
            "another character reaching an area still waits: " + string.Join("; ", f.LeftOut));

        static EnemyPort.ErEnemy Person(int look) =>
            new("c0000", 1500021300, 1500021300, "Gravetender", true, "test", new MSBE.Part.Enemy { CharaInitID = look });
        EnemyPort.ErEnemy? Ported(BossSpawns.Character c, int look) =>
            c.Model == "c6030" ? new EnemyPort.ErEnemy("c7135", 71350001, 71359000, "Gravetender's Greatwolf", true, "test")
            : c.Model == "c0000" ? Person(look) : null;
        var music = MapMusic.SoundName(375000);
        var lines = BossSpawns.Lines(fights, c => Ported(c, 3021300), null, n => n);
        Expect(lines.Count == 2, $"{lines.Count} lines");
        var cols = lines[1].Split('\t');
        Expect(cols[3] == "c7135:71350001:71359000:0:0:0:1,c0000:1500021300:1500021300:0:0:-12:0:3021300", "the person's look is its eighth field: " + cols[3]);
        Expect(cols[4] == $"start>m:{music}.wav;hp:1:0.45>c:0,b:0:1:906030", cols[4]);
        lines = BossSpawns.Lines(fights, c => Ported(c, -1), null, n => n);
        Expect(lines.Count == 2 && lines[1].Split('\t') is var bare && bare[3] == "c7135:71350001:71359000:0:0:0:1" && bare[4] == $"start>m:{music}.wav",
            "a person without a look stays out, with the step on it: " + lines.Last());

        // A bar DS3 shows only on a condition the menu can't check (an AI message) shows as the fight begins.
        (msb, script) = Gravetender(true);
        f = BossSpawns.Find(msb, script, Ds3Id).Single();
        Expect(f.Characters[0].Ds3Entity == 4000861 && f.Steps[0].When is BossSpawns.Begun
            && f.Steps[0].Do.SequenceEqual([new BossSpawns.ShowBar(4000861, 1, 906030)]),
            "the boss's own bar as the fight begins: " + string.Join(" ", f.Steps.Select(s => $"{s.Event}:{s.When}:{string.Join(",", s.Do)}")));

        // A fight led by a person (Halflight): its line leads with c0000 and the look; without one, no line.
        var halflight = new BossSpawns.Fight(Ds3Id, "Halflight", [new BossSpawns.Character(4000860, "c0000", 21800, 21800, Vector3.Zero, false)],
            [new BossSpawns.Step(new BossSpawns.Begun(), [new BossSpawns.ShowBar(4000860, 0, 906022)], 14005870)]);
        lines = BossSpawns.Lines([halflight], _ => Person(3021800), null, n => n);
        Expect(lines.Count == 2 && lines[1] == "c0000\t1500021300\tHalflight\tc0000:1500021300:1500021300:0:0:0:0:3021800\tstart>b:0:0:906022", lines.Last());
        Expect(BossSpawns.Lines([halflight], _ => Person(-1), null, n => n).Count == 1, "a person-led fight without a look: no line");
    }

    private static void FightActionButtons()
    {
        var defs = Emedf.Parse(KitDefs);
        var buttons = new ActionButtons(id => id == ActionButtons.FirstRow);
        var port = new EventPort(defs, defs, [(Ds3Id, ErId)], new FlagMap()) { Buttons = buttons };
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14005811, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(RunEvents.Make(3, 24, (sbyte)0, 8900, 4000800));
        e.Instructions.Add(RunEvents.Make(3, 24, (sbyte)1, 8900, 4000800));
        e.Instructions.Add(RunEvents.Make(3, 24, (sbyte)2, 4001800, 4001800));
        script.Events.Add(e);
        var converted = port.Convert(script, EMEVD.Game.DarkSouls3, id => id).Events.Single().Instructions;
        Expect(buttons.Ds3Rows.Count == 2 && buttons.Ds3Rows[8900] == ActionButtons.FirstRow + 1, "one copy per DS3 row, skipping taken rows: "
            + string.Join(" ", buttons.Ds3Rows.Select(kv => $"{kv.Key}->{kv.Value}")));
        Expect(BitConverter.ToInt32(converted[0].ArgData, 4) == buttons.Ds3Rows[8900] && BitConverter.ToInt32(converted[1].ArgData, 4) == buttons.Ds3Rows[8900],
            "both prompts name the copy");
        Expect(BitConverter.ToInt32(converted[2].ArgData, 4) == buttons.Ds3Rows[4001800] && BitConverter.ToInt32(converted[2].ArgData, 8) == ErId.EntityBase + 1800,
            "the fog wall's row is copied and its entity moves to the slot");
        Expect(port.Stats.ActionButtonsMoved == 3, port.Stats.ToString());
    }

    private static void FightWarpPoints()
    {
        var defs = Emedf.Parse(KitDefs);
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14005900, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(RunEvents.Make(2003, 14, (byte)40, (byte)0, 4002810));
        e.Instructions.Add(RunEvents.Make(2003, 14, (byte)40, (byte)0, 4000990)); // already a player part
        script.Events.Add(e);
        var warps = new EventPort(defs, defs, [], new FlagMap()).WarpPoints([script]);
        Expect(warps.SetEquals([4002810, 4000990]), "warp destinations: " + string.Join(" ", warps));

        var ds3 = SyntheticDs3();
        ds3.Regions.Add(new MSB3.Region.Event { Name = "after cutscene", EntityID = 4002810, Position = new Vector3(5, -24.5f, 7), Rotation = new Vector3(0, 90, 0) });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId).Msb;
        var notes = new List<string>();
        var players = layout.Parts.Players.Count;
        var moved = (uint)Ds3Id.MoveEntity(4002810, ErId);
        Expect(RegionPort.AddWarpPoints(ds3, layout, Ds3Id, ErId, warps, notes) == 1, "one new player part: " + string.Join("; ", notes));
        Expect(RegionPort.AddWarpPoints(ds3, layout, Ds3Id, ErId, warps, notes) == 0, "none again on a rerun");
        var point = layout.Parts.Players.Single(p => p.EntityID == moved);
        Expect(point.Position == new Vector3(5, -24.5f, 7) && point.Rotation.Y == 90 && layout.Parts.Players.Count == players + 1, "at the region's spot and turn");
        Expect(layout.Regions.GetEntries().All(r => r.EntityID != moved), "the region gives up the ID");
        Expect(MSBE.Read(layout.Write()).Parts.Players.Count(p => p.EntityID == moved) == 1, "reads back");
    }

    private static void FightArrival()
    {
        var ds3 = SyntheticDs3();
        var area = new MSB3.Region.Event { Name = "boss area", EntityID = 4002830, Position = new Vector3(100, -52f, 100), Shape = new MSB.Shape.Box(30, 30, 8) };
        ds3.Regions.Add(area);
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c5150" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5150_0000", ModelName = "c5150", EntityID = 4000830, Position = new Vector3(102, -50f, 98) });
        var boss = new HashSet<int> { 4000830 };
        var (floor, _) = BossArenas.ArrivalPoint(ds3, area, null, boss);
        Expect(floor == new Vector3(100, -49.5f, 100), $"the boss's floor + 0.5 m, not inside the floor: {floor}");
        Expect(BossArenas.ArrivalPoint(ds3, area).Point == new Vector3(100, -50.5f, 100), "without a boss: the area's bottom + 1.5 m");
        // A boss below the area (Gundyr: the area is a strip at the way in): his floor, 8 m from him toward the area.
        var strip = new MSB3.Region.Event { Name = "way in", EntityID = 4002831, Position = new Vector3(102, -46f, 118), Shape = new MSB.Shape.Box(10, 4, 6) };
        var (near, why) = BossArenas.ArrivalPoint(ds3, strip, null, boss);
        Expect(Vector3.Distance(near, new Vector3(102, -49.5f, 106)) < 0.001f, $"on the boss's floor, 8 m toward the way in: {near} ({why})");
        var close = new MSB3.Region.Event { Name = "close", EntityID = 4002832, Position = new Vector3(102, -46f, 101), Shape = new MSB.Shape.Box(10, 4, 6) };
        Expect(Vector3.Distance(BossArenas.ArrivalPoint(ds3, close, null, boss).Point, new Vector3(102, -49.5f, 101)) < 0.001f, "never past the area");
        ds3.Regions.Add(new MSB3.Region.Event { Name = "warp", EntityID = 4002812, Position = new Vector3(95, -50f, 95) });
        Expect(BossArenas.ArrivalPoint(ds3, area, new HashSet<int> { 4002812 }, boss).Point == new Vector3(95, -49.9f, 95), "a DS3 warp point in the area wins");
        ds3.Parts.Players.Add(new MSB3.Part.Player { Name = "c0000_0030", ModelName = "c0000", Position = new Vector3(105, -50f, 105) });
        Expect(BossArenas.ArrivalPoint(ds3, area, new HashSet<int> { 4002812 }, boss).Point == new Vector3(105, -50f, 105), "a player point in the area wins");
    }

    private static void FightTalkGate()
    {
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var first = new EMEVD.Event(14005810, EMEVD.Event.RestBehaviorType.Default);
        first.Instructions.Add(RunEvents.Make(3, 0, (sbyte)1, (byte)1, (byte)0, 74000300)); // only dialogue sets it
        first.Instructions.Add(RunEvents.Make(3, 0, (sbyte)1, (byte)1, (byte)0, 14005802)); // a script sets this one
        first.Instructions.Add(RunEvents.Make(3, 24, (sbyte)1, 9373, 4000803));
        first.Instructions.Add(RunEvents.Make(2003, 2, 14000801, (byte)1));
        script.Events.Add(first);
        var other = new EMEVD.Event(14005820, EMEVD.Event.RestBehaviorType.Default);
        other.Instructions.Add(RunEvents.Make(2003, 2, 14005802, (byte)1));
        script.Events.Add(other);
        var (flags, entity) = BossArenas.TalkGate(script, [script], 14000801);
        Expect(flags.SequenceEqual([74000300u]) && entity == 4000803, $"talk gate: {string.Join(" ", flags)} at {entity}");
        Expect(BossArenas.TalkGate(script, [script], 14000830).Flags.Count == 0, "a fight whose first encounter nothing sets has no gate");

        // The warp lands at the talk (Friede, 1.0.894: 41 m away, and the arrive event's flags left the fight half-started).
        var ds3 = new MSB3();
        var area = new MSB3.Region.Event { Name = "fight", EntityID = 4002800, Position = new Vector3(40, 0, 0), Shape = new MSB.Shape.Box(10, 10, 4) };
        ds3.Regions.Add(area);
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c6010_0001", ModelName = "c6010", EntityID = 4000803, Position = new Vector3(0, 2, 0) });
        var at = BossArenas.TalkPoint(ds3, 4000803, area);
        Expect(at is { } t && t.Point == new Vector3(BossArenas.TalkLanding, 2.5f, 0), $"lands {BossArenas.TalkLanding} m from the talk toward the area: {at?.Point}");
        Expect(BossArenas.TalkLanding < BossArenas.TalkReach, "the landing is inside the talk's reach");
        Expect(BossArenas.TalkPoint(ds3, 4000899, area) is null, "a talk character the layout doesn't hold: the usual landing");
        first.Instructions.Add(RunEvents.Make(2002, 4, 40000000, 0u, 4002810, 40, 0, 10000));
        ds3.Regions.Add(new MSB3.Region.Event { Name = "talk warp", EntityID = 4002810, Position = new Vector3(11, 2, 1) });
        var points = BossArenas.TalkWarpPoints(script, 14000801);
        Expect(points.SequenceEqual([4002810]), $"the talk event's cutscene warp point: {string.Join(" ", points)}");
        Expect(BossArenas.TalkPoint(ds3, 4000803, area, points)?.Point == new Vector3(11, 2.1f, 1), "DS3's own point after the talk wins when near");
        ds3.Regions.GetEntries().First(r => r.EntityID == 4002810).Position = new Vector3(60, 2, 1);
        Expect(BossArenas.TalkPoint(ds3, 4000803, area, points)?.Point == new Vector3(BossArenas.TalkLanding, 2.5f, 0), "a far one doesn't");
        var arena = new BossArenas.Arena(Ds3Id, ErId, "Test map", "Friede", 45000800, 45005805, 45000801, [], 45009970)
        {
            Index = 2, LandsAtTalk = true, TalkFlags = [74000300], TalkEntity = 45000803,
        };
        var common = new EMEVD(EMEVD.Game.Sekiro);
        BossArenas.AddWarps(common, [arena], f => f + 1);
        Expect(common.Events.All(e => e.ID != BossArenas.ArriveEventId(2)), "a fight that begins with a talk gets no arrive event");
        var warp = common.Events.Single(e => e.ID == BossArenas.EventId(2));
        bool Sets(EMEVD.Event e, uint flag, byte state) => e.Instructions.Any(i => i.Bank == 2003 && i.ID == 66 && i.ArgData.Length >= 9
            && BitConverter.ToUInt32(i.ArgData, 4) == flag && i.ArgData[8] == state);
        Expect(!Sets(warp, BossArenas.PendingFlag(2), 1), "and no pending flag");
        Expect(Sets(warp, 45000801, 0) && !common.Events.Any(e => Sets(e, 45000801, 1)), "its first encounter is turned off before the warp and never on");
        Expect(common.Events.Any(e => e.ID == BossArenas.TalkEventId(2) && Sets(e, 74000301, 1)), "the talk flags still turn on near the talk");

        // Just outside the fog wall (Devin, 4 Dec): Friede's wall at x -193.1 faces along X (yaw -90), her area lies at
        // x -199.8, so the landing is 3 m on the +X side; Vordt's wall (yaw 180) with its area 13 m to -Z lands on +Z.
        var fogWall = new MSB3.Part.Object { Name = "o000401_0000", ModelName = "o000401", EntityID = 4501800, Position = new Vector3(-193.1f, 27.28f, -230.14f), Rotation = new Vector3(0, -90, 0) };
        var friedeArea = new MSB3.Region.Event { Name = "fight", EntityID = 4502800, Position = new Vector3(-199.78f, 26, -230.32f), Shape = new MSB.Shape.Box(18.9f, 4, 12.6f) };
        var outside = BossArenas.OutsideFog(fogWall, friedeArea);
        Expect(outside is { } o && Math.Abs(o.Point.X - (-190.1f)) < 0.01f && Math.Abs(o.Point.Z - (-230.14f)) < 0.01f && Math.Abs(o.Point.Y - 27.58f) < 0.01f
               && !BossArenas.Contains(friedeArea, o.Point), $"Friede: 3 m outside her fog wall, out of her area ({outside?.Point})");
        var vordtFog = new MSB3.Part.Object { Name = "o000401_0001", ModelName = "o000401", EntityID = 3001800, Position = new Vector3(27.66f, -25.54f, 44.87f), Rotation = new Vector3(0, 180, 0) };
        var vordtArea = new MSB3.Region.Event { Name = "fight", EntityID = 3002800, Position = new Vector3(27.9f, -26.56f, 31.91f), Shape = new MSB.Shape.Box(10, 10, 10) };
        Expect(BossArenas.OutsideFog(vordtFog, vordtArea)?.Point is { } v && v.Z > 47.8f && v.Z < 47.9f && Math.Abs(v.X - 27.66f) < 0.01f, "Vordt: on the far side from his area");
        // Midir (1.0.949): the chapel altar (o512160) stands right in front of his fog wall, so the 3 m landing was inside
        // it; the point steps out until no object is within 1.5 m. A second fog wall at the same way in doesn't block.
        var midirFog = new MSB3.Part.Object { Name = "o000401_9502", ModelName = "o000401", EntityID = 5101850, Position = new Vector3(-481.85f, -83.04f, -396.25f) };
        var midirArea = new MSB3.Region.Event { Name = "fight", EntityID = 5102800, Position = new Vector3(-481.85f, -83f, -380f), Shape = new MSB.Shape.Box(10, 10, 10) };
        var chapel = new MSB3();
        chapel.Parts.Objects.Add(midirFog);
        chapel.Parts.Objects.Add(new MSB3.Part.Object { Name = "o000401_9503", ModelName = "o000401", Position = new Vector3(-481.85f, -83.04f, -399.5f) });
        foreach (var (n, x, z) in new[] { ("o512160_1001", -481.14f, -398.68f), ("o512160_1000", -482.65f, -398.0f), ("o000250_0070", -481.78f, -401.69f) })
            chapel.Parts.Objects.Add(new MSB3.Part.Object { Name = n, ModelName = n[..7], Position = new Vector3(x, -82.04f, z) });
        var plain = BossArenas.OutsideFog(midirFog, midirArea);
        var clear = BossArenas.OutsideFog(midirFog, midirArea, chapel);
        Expect(plain?.Point.Z is > -399.3f and < -399.2f && clear?.Point.Z is > -403.3f and < -403.2f && clear?.From.Contains("o512160") == true,
            $"Midir: steps out past the altar to 7 m ({plain?.Point} -> {clear?.Point}, {clear?.From})");
        Expect(BossArenas.OutsideFog(vordtFog, vordtArea, new MSB3())?.Point == BossArenas.OutsideFog(vordtFog, vordtArea)?.Point, "a clear landing stays 3 m out");
        // Slave Knight Gael (1.0.971): rubble map pieces stood 1.3-2.3 m from the 3 m landing and the player was stuck in
        // them. A map piece with a triangle through the body pushes the landing out; the floor under it does not.
        var gaelFog = new MSB3.Part.Object { Name = "o000400_1000", ModelName = "o000400", EntityID = 5111800, Position = new Vector3(217.1f, 527f, 190.5f), Rotation = new Vector3(0, -100, 0) };
        var gaelArea = new MSB3.Region.Event { Name = "fight", EntityID = 5112800, Position = new Vector3(200f, 527f, 187.5f), Shape = new MSB.Shape.Box(20, 10, 20) };
        var desert = new MSB3();
        desert.Parts.Objects.Add(gaelFog);
        desert.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m050100_1001", ModelName = "m050100", Position = new Vector3(220.1f, 527f, 189.7f) });
        desert.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m000000_0000", ModelName = "m000000", Position = new Vector3(220f, 527f, 190f) });
        static FLVER2 Quad(params Vector3[] corners)
        {
            var flver = new FLVER2();
            var mesh = new FLVER2.Mesh();
            foreach (var c in corners)
                mesh.Vertices.Add(new FLVER.Vertex { Positions = [c] });
            mesh.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, true, 0, [0, 1, 2, 0, 2, 3]));
            flver.Meshes.Add(mesh);
            return flver;
        }
        // A 2 m rubble block face across the landing, and a 20 m floor at the wall's base.
        var rubble = Quad(new(0, 0, -1), new(0, 2, -1), new(0, 2, 1), new(0, 0, 1));
        var floor = Quad(new(-10, -0.05f, -10), new(-10, -0.05f, 10), new(10, -0.05f, 10), new(10, -0.05f, -10));
        IReadOnlyList<FLVER2>? Models(string m) => m == "m050100" ? [rubble] : m == "m000000" ? [floor] : null;
        var gaelPlain = BossArenas.OutsideFog(gaelFog, gaelArea, desert);
        var gaelClear = BossArenas.OutsideFog(gaelFog, gaelArea, desert, Models);
        var floorOnly = BossArenas.OutsideFog(gaelFog, gaelArea, desert, m => m == "m000000" ? [floor] : null);
        Expect(gaelPlain is { } gp && gaelClear is { } gc && Vector3.Distance(gc.Point, gaelFog.Position) > Vector3.Distance(gp.Point, gaelFog.Position) + 0.4f
               && gc.From.Contains("m050100_1001") && BossArenas.PieceBlocker(BossArenas.NearPieces(desert, gaelFog.Position, Models), gc.Point) is null,
            $"Gael: a rubble map piece across the 3 m landing pushes it out ({gaelPlain?.Point} -> {gaelClear?.Point}, {gaelClear?.From})");
        Expect(floorOnly?.Point == gaelPlain?.Point, "the floor under the landing doesn't block it");
        Expect(!BossArenas.TriangleTouchesBox(new(5, 0, 0), new(6, 0, 0), new(5, 1, 0), -Vector3.One, Vector3.One)
               && BossArenas.TriangleTouchesBox(new(-5, 0, -5), new(5, 0, -5), new(0, 0, 5), -Vector3.One, Vector3.One),
            "triangle-box test: a far triangle misses, a big one through the box hits");
        var walk = new BossArenas.Arena(Ds3Id, ErId, "Test map", "Vordt", 45000800, 45005805, 45000801, [45005810], 45009971) { Index = 3, WalksIn = true };
        var common2 = new EMEVD(EMEVD.Game.Sekiro);
        BossArenas.AddWarps(common2, [walk], f => f);
        var walkWarp = common2.Events.Single(e => e.ID == BossArenas.EventId(3));
        Expect(common2.Events.All(e => e.ID != BossArenas.ArriveEventId(3)) && !Sets(walkWarp, BossArenas.PendingFlag(3), 1),
            "a walk-in warp has no arrive event and no pending flag");
        Expect(Sets(walkWarp, 45000800, 0) && Sets(walkWarp, 45005805, 0) && Sets(walkWarp, 45000801, 0) && Sets(walkWarp, 45005810, 0)
               && !common2.Events.Any(e => Sets(e, 45005805, 1) || Sets(e, 45000801, 1)),
            "it resets the fight (defeated, entry, first encounter, its events) and turns nothing of it on: the intro plays again");
    }
}
