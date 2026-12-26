using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of boss kits: a DS3 boss's own map events, carried into common_func.emevd as templates its copies start.</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> KitChecks()
    {
        yield return ("boss kits: the fight's events that only touch its characters travel, arena lines are blanked, the rest stay", KitFind);
        yield return ("boss kits: the arena counts as entered, partners, passed-in events, deaths and the start's lasting lines come along", KitWhole);
        yield return ("boss kits: what can't work without the arena stays behind, the fight begins with its first stage and ends as DS3's wait says", KitRuns);
        yield return ("boss kits: templates wait for the wave, take every character and flag as a passed-in value, hide late partners, end as DS3 does", KitEvents);
        yield return ("boss kits: a map script starts a slot's templates once with its own numbers; a script without common_func starts none", KitStarts);
        yield return ("boss kits: for a boss the F1 menu spawns, a round's event starts the fight's scripts from common.emevd with that round's numbers", KitSpawned);
        yield return ("boss kits: a boss that jumps between places of its arena goes to the new arena's own, his copies too; without any the rest of its fight still runs", KitJumps);
        yield return ("boss kits: Elden Ring's own bosses bring their fight's scripts too, beside DS3's, to a wave and to a randomized world", KitEldenRing);
        yield return ("action buttons: a DS3 row named by IF Action Button in Area gets an Elden Ring copy, once", FightActionButtons);
        yield return ("warp points: DS3 warp destinations become player parts with their moved entity ID, once", FightWarpPoints);
        yield return ("boss arenas: arrival on a player point, else a DS3 warp point in the area, else the boss's floor + 0.5 m", FightArrival);
        yield return ("boss arenas: a first encounter waiting on a flag only dialogue sets is opened near the talk prompt", FightTalkGate);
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
        { "name": "IF Character Dead/Alive", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Desired Life State", "type": 0 }, { "name": "Comparison Type", "type": 3 },
          { "name": "Number of Target Characters", "type": 6 } ] },
        { "name": "IF Character HP Ratio", "index": 2, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Target HP Ratio", "type": 6 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] },
        { "name": "IF Character Backread Status", "index": 7, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Desired Backread Status", "type": 0 }, { "name": "Comparison Type", "type": 3 },
          { "name": "Number of Target Characters", "type": 6 } ] },
        { "name": "IF Character HP Value", "index": 14, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Target HP Value", "type": 5 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] },
        { "name": "IF Character Has Event Message", "index": 8, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Event Message ID", "type": 5 }, { "name": "Should Have", "type": 0 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] } ] },
      { "index": 1001, "instrs": [
        { "name": "WAIT Fixed Time (Seconds)", "index": 0, "args": [ { "name": "Time (Seconds)", "type": 6 } ] } ] },
      { "index": 1003, "instrs": [
        { "name": "SKIP IF Event Flag", "index": 1, "args": [
          { "name": "Number Of Skipped Lines", "type": 0 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "END IF Event Flag", "index": 2, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "GOTO IF In/Outside Area", "index": 200, "args": [
          { "name": "Label", "type": 0 }, { "name": "Desired State", "type": 0 },
          { "name": "Target Entity ID", "type": 2 }, { "name": "Area Entity ID", "type": 2 } ] } ] },
      { "index": 2000, "instrs": [
        { "name": "Initialize Event", "index": 0, "args": [
          { "name": "Event Slot Number", "type": 5 }, { "name": "Event ID", "type": 2 }, { "name": "Additional Arguments", "type": 2 } ] } ] },
      { "index": 2003, "instrs": [
        { "name": "Set Event Flag", "index": 2, "args": [ { "name": "Event Flag ID", "type": 2 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Set Event Flag", "index": 66, "args": [
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Event Flag ID", "type": 2 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Randomly Set Event Flag In Range", "index": 17, "args": [
          { "name": "Event Flag ID Min", "type": 2 }, { "name": "Event Flag ID Max", "type": 2 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Warp Player", "index": 14, "args": [
          { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Initial Area ID", "type": 5 } ] } ] },
      { "index": 2009, "instrs": [
        { "name": "Activate Multiplayer-dependant Buffs", "index": 4, "args": [ { "name": "Entity ID", "type": 2 } ] } ] },
      { "index": 2004, "instrs": [
        { "name": "Set Character AI State", "index": 1, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Set Character Immortality", "index": 12, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Change Character Enable State", "index": 5, "args": [
          { "name": "Character Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Set SpEffect", "index": 8, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "SpEffect ID", "type": 5 } ] },
        { "name": "Warp Character and Copy Floor", "index": 42, "args": [
          { "name": "Entity ID", "type": 2 }, { "name": "Warp Entity Type", "type": 0 },
          { "name": "Warp Destination Entity ID", "type": 2 }, { "name": "Dummypoly ID", "type": 5 } ] } ] }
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

    private static void KitWhole()
    {
        var (msb, script) = PontiffLike();
        // A fight that begins in its arena: the boss (and his guard, in the group 4005855 of one) stands in the region the
        // player has to enter; the guard's partner is named by no event of the boss's, only by the guard's.
        foreach (var e in msb.Parts.Enemies.Where(e => e.EntityID is 4000850 or 4000851))
            e.Position = new Vector3(0, 11, 0);
        msb.Parts.Enemies.Single(e => e.EntityID == 4000851).EntityGroups[1] = 4005855;
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0001", ModelName = "c1240", EntityID = 4000852, NPCParamID = 124001, CollisionName = msb.Parts.Collisions[0].Name });
        msb.Regions.Add(new MSB3.Region.Event { Name = "cave", EntityID = 4002860, Position = new Vector3(90, 0, 0), Shape = new MSB.Shape.Box(20, 20, 6) });
        EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            script.Events.Add(e);
            return e;
        }
        script.Events.Single(e => e.ID == 14005860).Instructions.InsertRange(0, [
            RunEvents.Make(3, 2, (sbyte)0, (byte)1, 10000, 4002850, 1),
            RunEvents.Make(2004, 12, 4005855, (byte)1), RunEvents.Make(2004, 8, 4000850, 10575), RunEvents.Make(2004, 8, 4000870, 1),
            RunEvents.Make(2003, 2, 14005809, (byte)1), RunEvents.Make(2004, 1, 4000850, (byte)1)]);
        Event(14005886, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14005809u), RunEvents.Make(2004, 8, 4000851, 10640), RunEvents.Make(2004, 12, 4005855, (byte)0), RunEvents.Make(2004, 5, 4000852, (byte)1)); // and ends what kept him alive
        Event(14005887, RunEvents.Make(1003, 2, (byte)0, (byte)1, (byte)2, 0), RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14005886u), RunEvents.Make(2004, 8, 4000852, 10641));
        Event(14005888, RunEvents.Make(3, 2, (sbyte)0, (byte)1, 10000, 4002860, 1), RunEvents.Make(2004, 8, 4000850, 10642)); // elsewhere: stays
        var passed = Event(14005889, RunEvents.Make(4, 8, (sbyte)0, 4000850, 0, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 8, 4000850, 0));
        passed.Parameters.Add(new EMEVD.Parameter(0, 8, 0, 4));
        passed.Parameters.Add(new EMEVD.Parameter(1, 4, 4, 4));
        Event(0, RunEvents.Make(2000, 0, 0, 14005889u, 60, 10650), RunEvents.Make(2000, 0, 1, 14005889u, 70, 10651));
        Event(14000850, RunEvents.Make(4, 2, (sbyte)0, 4000851, (sbyte)5, 0f, (sbyte)0, 1f), RunEvents.Make(2003, 12, 4000850));
        var death = new EMEVD.Event(14005960, EMEVD.Event.RestBehaviorType.Restart);
        death.Instructions.Add(RunEvents.Make(2004, 12, 4000850, (byte)1));
        var stranger = new EMEVD.Event(14005961, EMEVD.Event.RestBehaviorType.Restart);
        stranger.Instructions.Add(RunEvents.Make(2004, 12, 4000100, (byte)1));

        var k = BossKits.Find(msb, script, Ds3Id, Emedf.Parse(KitDefs), null, [death, stranger]).Single();
        var ids = k.Events.Select(e => e.ID).ToList();
        Expect(ids.SequenceEqual([14005880L, 14005881L, 14005886L, 14005887L, 14005889L + 10_000_000_000L, 14005889L + 20_000_000_000L, 14005960L]),
            "the fight's events, the partner's, one per start with values and the boss's own death: " + string.Join(" ", ids));
        Expect(k.Companions.Select(c => c.Ds3Entity).SequenceEqual([4000851, 4000852]), "the partner's partner comes along");
        var inside = k.Events.Single(e => e.ID == 14005881).Instructions[0];
        Expect(inside is { Bank: 3, ID: 0 } && inside.ArgData[1] == 0 && BitConverter.ToInt32(inside.ArgData, 4) == 14000850,
            "the player in the arena is always so: the fight's defeated flag is off in a kit");
        Expect(k.Events.Single(e => e.ID == 14005887).Instructions[0] is { Bank: 1003, ID: 2 } before && before.ArgData[2] == 0 && BitConverter.ToInt32(before.ArgData, 4) == 14000850,
            "an event hasn't run before, whatever another copy's did");
        Expect(k.Events.Where(e => e.ID > 10_000_000_000L).Select(e => (BitConverter.ToInt32(e.Instructions[0].ArgData, 8), BitConverter.ToInt32(e.Instructions[1].ArgData, 4)))
            .SequenceEqual([(60, 10650), (70, 10651)]), "the values passed in are filled in");
        Expect(k.Events.Single(e => e.ID == 14005886).Instructions[^1] is { Bank: 2003, ID: 2 } own && BitConverter.ToInt32(own.ArgData, 0) == 14005886,
            "an event another one waits for turns its own flag on, as DS3 does when it ends");
        Expect(k.Ends.SequenceEqual([4000851]), "the fight ends with whom DS3's defeat event waits for");
        Expect(k.StartFlags.SequenceEqual([14005809]), "the flag the start turns on and a kit event waits for");
        Expect(k.Setup.Select(i => (i.ID, BitConverter.ToInt32(i.ArgData, 0))).SequenceEqual([(12, 4000851), (8, 4000850)]),
            "the start's lasting lines, a group of one kit character as that character, no person: " + string.Join(" ", k.Setup.Select(i => $"{i.ID}:{BitConverter.ToInt32(i.ArgData, 0)}")));
    }

    private static void KitRuns()
    {
        var defs = Emedf.Parse(KitDefs);
        static EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            return e;
        }
        static EMEVD.Instruction On(int flag, sbyte group = 0) => RunEvents.Make(3, 0, group, (byte)1, (byte)0, flag);
        static EMEVD.Instruction Health(int who, sbyte group = 0) => RunEvents.Make(4, 2, group, who, (sbyte)5, 0f, (sbyte)0, 1f);

        // The Crystal Sage: vanishes, and the arena's warp turns on the flag that brings it back.
        var (msb, script) = PontiffLike();
        script.Events.RemoveAll(e => e.ID == 14005880);
        var hide = Event(14005863, RunEvents.Make(4, 8, (sbyte)0, 4000850, 20, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 5, 4000850, (byte)0));
        var back = Event(14005864, On(14005899, 1), RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)1), RunEvents.Make(2004, 5, 4000850, (byte)1));
        var spell = Event(14005865, RunEvents.Make(4, 8, (sbyte)0, 4000850, 30, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 8, 4000850, 10640));
        script.Events.AddRange([hide, back, spell]);
        List<long> Ids() => [.. BossKits.Find(msb, script, Ds3Id, defs).SelectMany(k => k.Events).Select(e => e.ID)];
        Expect(!Ids().Contains(14005863) && !Ids().Contains(14005864) && Ids().Contains(14005865), "no vanishing without the way back: " + string.Join(" ", Ids()));
        spell.Instructions.Add(RunEvents.Make(2003, 2, 14005899, (byte)1));
        Expect(Ids().Contains(14005863) && Ids().Contains(14005864), "with it, both come along: " + string.Join(" ", Ids()));
        script.Events.RemoveAll(e => e.ID is 14005863 or 14005864 or 14005865 or 14005881);
        Expect(BossKits.Find(msb, script, Ds3Id, defs).Count == 0, "a fight with nothing left to do for its characters is no kit");

        // Gael: the health bar names the second stage, which an event puts in the first one's place at the first one's end.
        (msb, script) = PontiffLike();
        script.Events.Add(Event(14005866, RunEvents.Make(4, 14, (sbyte)0, 4000851, (sbyte)5, 1, (sbyte)0, 1f),
            RunEvents.Make(2004, 5, 4000851, (byte)0), RunEvents.Make(2004, 5, 4000850, (byte)1)));
        // The Demon Prince: whichever of the two an event says he became.
        script.Events.Add(Event(14005867, RunEvents.Make(4, 8, (sbyte)0, 4000850, 40, (byte)1, (sbyte)0, 1f), RunEvents.Make(2003, 2, 14005803, (byte)1), RunEvents.Make(2004, 8, 4000850, 10640)));
        script.Events.RemoveAll(e => e.ID == 14000850);
        script.Events.Add(Event(14000850, RunEvents.Make(1003, 2, (byte)0, (byte)1, (byte)0, 14000850), On(14005803, 1), Health(4000850, 1), Health(4000851, 2), On(14005804, 2),
            RunEvents.Make(0, 0, (sbyte)-1, (byte)1, (sbyte)1), RunEvents.Make(0, 0, (sbyte)-1, (byte)1, (sbyte)2), RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)-1),
            RunEvents.Make(4, 0, (sbyte)0, 4000850, (byte)1, (sbyte)0, 1f), RunEvents.Make(2003, 12, 4000850)));
        var k = BossKits.Find(msb, script, Ds3Id, defs).Single();
        Expect(k.Boss.Ds3Entity == 4000851 && k.Companions.Single().Ds3Entity == 4000850 && BossKits.LateCharacters(k).SequenceEqual([4000850]), $"the wave sends the first stage out: {k.Boss.Ds3Entity}");
        Expect(k.Ends.SequenceEqual([4000850, 4000851]) && k.EndWait.Count == 7 && k.EndWait[0] is { Bank: 3, ID: 0 } && k.EndWait[^1] is { Bank: 0, ID: 0 },
            $"the defeat event's conditions up to its first wait on their health ({k.EndWait.Count})");
        var common = SyntheticCommon();
        Expect(BossKits.AddTo(common, [k], defs, defs, new FlagMap(), null).Contains("1 of 1"), "converted");
        var over = common.Events.Single(e => BossKits.IsKitEvent(e.ID) && e.Instructions.Any(i => i.Bank == 0 && i.ArgData[0] == 0 && (sbyte)i.ArgData[2] == -1));
        Expect(over.Instructions.Skip(2).Take(7).Select(i => (i.Bank, i.ID, (sbyte)i.ArgData[0])).SequenceEqual(k.EndWait.Select(i => (i.Bank, i.ID, (sbyte)i.ArgData[0])))
               && over.Instructions[9] is { Bank: 2003, ID: 66 }, "and the wave's end waits for the same");

        // Gundyr: his fight begins once the sword is out, so the kit begins with that flag on.
        (msb, script) = PontiffLike();
        script.Events.Single(e => e.ID == 14005860).Instructions.Insert(0, On(14005802));
        script.Events.Add(Event(14005868, On(14005802), RunEvents.Make(2004, 8, 4000850, 10640)));
        Expect(BossKits.Find(msb, script, Ds3Id, defs).Single().StartFlags.SequenceEqual([14005802]), "a flag the start waits for is on when the fight begins");
        BossKits.Clear();
    }

    // The Crystal Sage's way of fighting (m33 13305863 to 13305885): his move asks for a new place, one of a few flags is
    // drawn, and an event started once per flag puts him, and in the second half a copy of him, where that flag says.
    private static void KitJumps()
    {
        var (msb, script) = PontiffLike();
        int[] places = [4002861, 4002862, 4002863];
        const int Side = 4002871, Copy = 4000852, Drawn = 14004870;
        void Region(int entity, float x, float z) =>
            msb.Regions.Add(new MSB3.Region.Event { Name = $"spot {entity}", EntityID = entity, Position = new Vector3(x, 10, z), Shape = new MSB.Shape.Sphere(1) });
        Region(places[0], 0, 9);
        Region(places[1], 9, -5);
        Region(places[2], -9, -5);
        Region(Side, 5, 5);
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5140_0002", ModelName = "c5140", EntityID = Copy, NPCParamID = 514002, CollisionName = msb.Parts.Collisions[0].Name });
        msb.Parts.Enemies[^1].EntityGroups[0] = 4005850; // the Sage's copies are in his group
        EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            script.Events.Add(e);
            return e;
        }
        Event(14005890, RunEvents.Make(4, 8, (sbyte)0, 4000850, 10, (byte)1, (sbyte)0, 1f), RunEvents.Make(1003, 200, (byte)0, (byte)1, 10000, Side),
            RunEvents.Make(2003, 17, Drawn, Drawn + 2, (byte)1));
        var goes = Event(14005891, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 0), RunEvents.Make(2004, 42, 0, (byte)1, 0, -1));
        goes.Parameters.AddRange([new EMEVD.Parameter(0, 4, 0, 4), new EMEVD.Parameter(1, 0, 4, 4), new EMEVD.Parameter(1, 8, 8, 4)]);
        var constructor = Event(0);
        for (var n = 0; n < 3; n++)
        {
            constructor.Instructions.Add(RunEvents.Make(2000, 0, n, 14005891u, Drawn + n, 4000850, places[n]));
            constructor.Instructions.Add(RunEvents.Make(2000, 0, n + 3, 14005891u, Drawn + n, Copy, places[(n + 1) % 3]));
        }

        var defs = Emedf.Parse(KitDefs);
        var kit = BossKits.Find(msb, script, Ds3Id, defs).Single();
        Expect(kit.Companions.Select(c => c.Ds3Entity).SequenceEqual([4000851, Copy]), "the copy that only jumps with him comes along: " + string.Join(" ", kit.Companions.Select(c => c.Ds3Entity)));
        Expect(kit.Events.Count == 8 && kit.NeedSpots.Count == 7 && !kit.NeedSpots.Contains(14005880), $"his places' events travel, and only they need places: {kit.Events.Count}, {kit.NeedSpots.Count}");
        // The places in the order they lie round him, a third of the circle apart as in his room; the side apart from them.
        int[] at = [.. places.Select(p => kit.Spots.GetValueOrDefault(p, -1))];
        Expect(at.All(a => a is >= 0 and < ArenaSpots.Places) && (at[1] - at[0] + ArenaSpots.Places) % ArenaSpots.Places == 4 && (at[2] - at[1] + ArenaSpots.Places) % ArenaSpots.Places == 4
               && kit.Spots[Side] is >= ArenaSpots.Places and < ArenaSpots.Count, "each region has a place of the arena: " + string.Join(" ", kit.Spots.Select(s => $"{s.Key}->{s.Value}")));
        Expect(BossKits.Find(PontiffLike().Msb, PontiffLike().Script, Ds3Id, defs).Single() is { Spots.Count: 0, NeedSpots.Count: 0 }, "a fight that stays where it is asks for none");

        var common = SyntheticCommon();
        BossKits.AddTo(common, [kit], defs, defs, new FlagMap(), _ => null);
        var template = BossKits.Templates([kit]).Single();
        var spots = Enumerable.Range(0, ArenaSpots.Count).Select(n => 10008000u + (uint)n).ToList();
        var map = LinkedScript();
        BossKits.StartIn(map, [(1, [new BossKits.Copy(0, kit, 10009816, [10009860, 10009861]) { Spots = spots }])]);
        // Every line as the game runs it: the values passed in filled in.
        var run = map.Events[0].Instructions.Where(i => i is { Bank: 2000, ID: 6 }).SelectMany(call =>
        {
            var e = common.Events.Single(x => x.ID == U(call, 4));
            return e.Instructions.Select((i, n) =>
            {
                var data = i.ArgData.ToArray();
                foreach (var p in e.Parameters.Where(p => p.InstructionIndex == n))
                    call.ArgData.AsSpan(8 + (int)p.SourceStartByte, p.ByteCount).CopyTo(data.AsSpan((int)p.TargetStartByte));
                return new EMEVD.Instruction(i.Bank, i.ID, data);
            });
        }).ToList();
        var draw = run.Single(i => i is { Bank: 2003, ID: 17 });
        Expect(U(draw, 4) - U(draw, 0) == 2 && U(draw, 0) >= BossKits.SlotFlag(0, BossKits.OwnFlags) && U(draw, 4) < BossKits.SlotFlag(1, 0), $"one of three flags of the slot's own is drawn: {U(draw, 0)} to {U(draw, 4)}");
        Expect(run.Any(i => i is { Bank: 1003, ID: 200 } && U(i, 4) == 10000 && U(i, 8) == spots[kit.Spots[Side]]), "the player's side is asked of the arena's side");
        var jumps = run.Where(i => i is { Bank: 2004, ID: 42 }).Select(i => (Who: U(i, 0), To: U(i, 8))).ToList();
        Expect(jumps.Count == 6 && Enumerable.Range(0, 3).All(n => jumps.Contains((10009816, spots[at[n]])) && jumps.Contains((10009861, spots[at[n]]))), "he and his copy go to the arena's places: " + string.Join(" ", jumps));
        Expect(Enumerable.Range(0, 3).All(n => run.Count(i => i is { Bank: 3, ID: 0 } && U(i, 4) == U(draw, 0) + n) == 2), "each when its flag is drawn");

        // An arena without places: what doesn't need any still runs, and nothing is passed a place that isn't there.
        var bare = LinkedScript();
        BossKits.StartIn(bare, [(1, [new BossKits.Copy(0, kit, 10009816, [10009860, 10009861])])]);
        var calls = bare.Events[0].Instructions.Where(i => i is { Bank: 2000, ID: 6 }).ToList();
        Expect(calls.Count == template.Events.Count - 7 && !calls.Any(i => template.NeedSpots.Contains(U(i, 4))) && calls.All(i => Enumerable.Range(2, i.ArgData.Length / 4 - 2).All(n => U(i, n * 4) != 0)),
            $"without places his other events run: {calls.Count} of {template.Events.Count}");
        // The randomizer's table keeps which ones those are.
        var fights = BossSpawns.Find(msb, script, Ds3Id, null, [kit]);
        var row = ArenaKits.Parse(ArenaKits.Lines(fights, _ => new("c7140", 1, 1, "Sage", true, "test"), _ => null, (_, _, id) => id)).Single();
        Expect(row.NeedSpots.SetEquals(template.NeedSpots) && row.Events.Select(e => e.Event).SequenceEqual(template.Events.Select(e => e.Event)), $"the randomizer's table names the {row.NeedSpots.Count} that need places");
        BossKits.Clear();
    }

    private static uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);

    // The kit of PontiffLike as templates, and the value each passed-in argument names: "run", "out", "done", "ready",
    // "flag n" or the character.
    private static (BossKits.Kit Kit, List<EMEVD.Event> Events, Func<EMEVD.Event, EMEVD.Instruction, int, string> Named) Templates(EMEVD commonFunc)
    {
        var (msb, script) = PontiffLike();
        var defs = Emedf.Parse(KitDefs);
        var kits = BossKits.Find(msb, script, Ds3Id, defs);
        long? Sp(long id) => id == 10636 ? 700_010_636 : null;
        BossKits.AddTo(commonFunc, kits, defs, defs, new FlagMap(), Sp);
        var note = BossKits.AddTo(commonFunc, kits, defs, defs, new FlagMap(), Sp);
        Expect(note.Contains("1 of 1"), note);
        var events = EMEVD.Read(commonFunc.Write()).Events.Where(e => BossKits.IsKitEvent(e.ID)).OrderBy(e => e.ID).ToList();
        // What a map script passes for a copy whose characters keep DS3's numbers. Its own flags: defeated 14000850, first
        // encounter ...851, the event's 14005801, entry 14005855 and nothing else.
        var names = new Dictionary<uint, string> { [1] = "run", [BossKits.Out(0)] = "out", [BossKits.Done(0)] = "done", [BossKits.Ready(0)] = "ready", [4000850] = "4000850", [4000851] = "4000851" };
        foreach (var (flag, n) in new[] { 14000850, 14000851, 14005801, 14005855 }.Select((f, n) => (f, n)))
            names[BossKits.SlotFlag(0, BossKits.OwnFlags + n)] = "flag " + flag;
        var map = LinkedScript();
        Expect(BossKits.StartIn(map, [(1, [new BossKits.Copy(0, kits[0], 4000850, [4000851])])]).Copies == 1, "started");
        var calls = map.Events[0].Instructions.Where(i => i is { Bank: 2000, ID: 6 }).ToDictionary(i => (long)U(i, 4));
        return (kits[0], events, (e, i, at) =>
            e.Parameters.FirstOrDefault(p => p.InstructionIndex == e.Instructions.IndexOf(i) && p.TargetStartByte == at) is { ByteCount: 4 } p
                ? names[U(calls[e.ID], 8 + (int)p.SourceStartByte)] : "literal " + U(i, at));
    }

    // A map script with a constructor of one line, linking a file by name as the games' scripts do.
    private static EMEVD LinkedScript(string? linked = "N:\\GR\\data\\Param\\event\\common_func.emevd")
    {
        var script = new EMEVD(EMEVD.Game.Sekiro);
        script.Events.Add(new EMEVD.Event(0));
        script.Events[0].Instructions.Add(RunEvents.Make(1000, 4, (byte)0));
        if (linked is not null)
        {
            script.StringData = System.Text.Encoding.Unicode.GetBytes("x\0" + linked + "\0");
            script.LinkedFileOffsets = [4];
        }
        return script;
    }

    private static void KitEvents()
    {
        var common = SyntheticCommon();
        var (_, events, named) = Templates(common);
        Expect(events.Count == 3 && events.All(e => e.RestBehavior == EMEVD.Event.RestBehaviorType.Restart), $"the kit event, its start and its end, once after a rerun: {events.Count}");
        Expect(!common.Events.Single(e => e.ID == 0).Instructions.Any(i => i.Bank == 2000 && BossKits.IsKitEvent(U(i, 4))), "nothing starts them but a map script");
        foreach (var e in events)
            Expect(e.Instructions.All(i => Enumerable.Range(0, i.ArgData.Length / 4).All(k => U(i, k * 4) is < 1_180_000_000 or >= 1_200_000_000)), $"{e.ID}: no stand-in number left");

        var phase = events[0];
        Expect(phase.Instructions.Take(3).All(i => i is { Bank: 3, ID: 0 } && i.ArgData[0] == 0 && i.ArgData[1] == 1)
               && phase.Instructions.Take(3).Select(i => named(phase, i, 4)).SequenceEqual(["run", "out", "ready"]), "waits for the run, the boss sent out and the kit ready");
        Expect(phase.Instructions[3] is { Bank: 1003, ID: 2 } end && named(phase, end, 4) == "flag 14000850", "the defeated flag is the slot's");
        Expect(phase.Instructions.Any(i => i is { Bank: 4, ID: 8 } && named(phase, i, 4) == "4000850"), "the AI message is read from the copy");
        Expect(phase.Instructions.Any(i => i is { Bank: 2004, ID: 8 } && named(phase, i, 0) == "4000850" && BitConverter.ToInt32(i.ArgData, 4) == 700_010_636),
            "the SpEffect goes to its ported row");
        Expect(phase.Instructions.Any(i => i is { Bank: 2004, ID: 5 } && named(phase, i, 0) == "4000851" && i.ArgData[4] == 1), "the clone's copy is enabled");
        Expect(!phase.Instructions.Any(i => i.Bank == 2002), "no cutscene");

        var start = events[1];
        int At(Func<EMEVD.Instruction, bool> f) => start.Instructions.FindIndex(i => f(i));
        int run = At(i => i is { Bank: 3, ID: 0 } && named(start, i, 4) == "run"), sent = At(i => i is { Bank: 3, ID: 0 } && named(start, i, 4) == "out");
        int loaded = At(i => i is { Bank: 4, ID: 7 } && named(start, i, 4) == "4000850");
        int hide = At(i => i is { Bank: 2004, ID: 5 } && named(start, i, 0) == "4000851" && i.ArgData[4] == 0);
        int ready = At(i => i is { Bank: 2003, ID: 66 } && named(start, i, 4) == "ready" && i.ArgData[8] == 1);
        Expect(run == 0 && sent == 1 && loaded == 2 && hide > loaded && ready == start.Instructions.Count - 1, $"start: run, out, loaded, hide the clone, then ready ({run} {sent} {loaded} {hide} {ready})");
        Expect(start.Instructions.Where(i => i is { Bank: 2003, ID: 66 }).Select(i => named(start, i, 4)).SequenceEqual(["flag 14005855", "flag 14000851", "ready"]),
            "the fight counts as begun: entry and first encounter on");
        foreach (var d in WaveRosters.Difficulties.Where(d => WaveRosters.DifficultyEffect(d) > 0))
        {
            int skip = At(i => i is { Bank: 1003, ID: 1 } && U(i, 4) == WaveRosters.DifficultyFlag(d) && i.ArgData[1] == 0);
            Expect(skip > hide && start.Instructions[skip].ArgData[0] == 1 && start.Instructions[skip + 1] is { Bank: 2004, ID: 8 } effect
                   && named(start, effect, 0) == "4000851" && U(effect, 4) == WaveRosters.DifficultyEffect(d), $"the clone is as strong as {d} makes the boss");
        }

        var over = events[2];
        int dead = over.Instructions.FindIndex(i => i is { Bank: 4, ID: 2 } && named(over, i, 4) == "4000850");
        int done = over.Instructions.FindIndex(i => i is { Bank: 2003, ID: 66 } && named(over, i, 4) == "done" && i.ArgData[8] == 1);
        int gone = over.Instructions.FindIndex(i => i is { Bank: 2004, ID: 5 } && named(over, i, 0) == "4000851" && i.ArgData[4] == 0);
        Expect(dead == 2 && done > dead && gone > done, $"the boss at no health ends the fight, then the clone goes ({dead} {done} {gone})");

        // An earlier build's kits in common.emevd go.
        var old = SyntheticCommon();
        old.Events.Add(new EMEVD.Event(BossKits.FirstEvent + 3));
        old.Events.Single(e => e.ID == 0).Instructions.Add(RunEvents.Make(2000, 0, 0, BossKits.FirstEvent + 3, 0u));
        int lines = old.Events.Single(e => e.ID == 0).Instructions.Count;
        Expect(BossKits.RemoveFrom(old) == 1 && old.Events.Single(e => e.ID == 0).Instructions.Count == lines - 1, "an earlier build's kit events leave common.emevd");
        BossKits.Clear();
    }

    private static void KitStarts()
    {
        var (kit, events, _) = Templates(SyntheticCommon());
        var first = new BossKits.Copy(0, kit, 45009816, [45009860]);
        var third = new BossKits.Copy(2, kit, 45009818, [45009861]);
        uint run = WaveRosters.ActiveFlag(7);

        var alone = LinkedScript(null);
        Expect(BossKits.StartIn(alone, [(run, [first])]) is (0, { Length: > 0 }) && !BossKits.Runs(first) && alone.Events[0].Instructions.Count == 1,
            "a script that doesn't link common_func starts nothing, and the wave goes by the boss's own death");
        var script = LinkedScript();
        BossKits.StartIn(script, [(run, [first, third])]);
        Expect(BossKits.StartIn(script, [(run, [first, third])]).Copies == 2 && BossKits.Runs(first) && BossKits.Runs(third), "two copies started");
        var calls = EMEVD.Read(script.Write()).Events[0].Instructions.TakeWhile(i => i is { Bank: 2000, ID: 6 }).ToList();
        Expect(calls.Count == 6 && calls.Select(c => (long)U(c, 4)).SequenceEqual(events.Concat(events).Select(e => e.ID)), $"every template once per copy, before the constructor's own lines, after a rerun too: {calls.Count}");
        foreach (var (call, copy) in calls.Select((c, i) => (c, i < 3 ? first : third)))
        {
            var args = Enumerable.Range(2, call.ArgData.Length / 4 - 2).Select(i => U(call, i * 4)).ToList();
            uint[] values = [run, BossKits.Out(copy.Slot), BossKits.Done(copy.Slot), BossKits.Ready(copy.Slot),
                .. Enumerable.Range(0, 4).Select(n => BossKits.SlotFlag(copy.Slot, BossKits.OwnFlags + n)), copy.Boss, copy.Companions[0]];
            Expect(args[0] == run && args.Count == args.Distinct().Count() && args.All(values.Contains) && args.Count < values.Length,
                "the run, the slot's flags, the boss and the partner, only what the event takes: " + string.Join(" ", args));
            Expect(events.Single(e => e.ID == U(call, 4)).Parameters.Select(p => (int)p.SourceStartByte / 4).Distinct().Order().SequenceEqual(Enumerable.Range(0, args.Count)), "no gaps");
        }
        Expect(BossKits.SlotFlag(0, BossKits.SlotFlags) == BossKits.SlotFlag(1, 0) && BossKits.SlotFlag(WaveRosters.Bosses, 0) <= BossKits.FirstFlag + BossKits.FlagCount,
            "each slot has flags of its own, in the kits' block");
        BossKits.StartIn(script, []);
        Expect(script.Events[0].Instructions.Count == 1, "a map without such a roster any more starts none");
        BossKits.Clear();
        Expect(!BossKits.Runs(first), "a new port starts from nothing");
    }

    private static void KitSpawned()
    {
        var commonFunc = SyntheticCommon();
        var (kit, templates, _) = Templates(commonFunc);
        var common = SyntheticCommon();
        var before = common.Events.Single(e => e.ID == 0).Instructions.Count;
        SpawnKits.AddTo(common, commonFunc, [kit]);
        var (entries, note) = SpawnKits.AddTo(common, commonFunc, [kit]); // a second build
        Expect(entries is [{ Index: 0 }] && entries[0].Kit == kit && note.Contains("1 run") && !note.Contains("FAIL"), note);
        common = EMEVD.Read(common.Write());
        var constructor = common.Events.Single(e => e.ID == 0);
        Expect(constructor.Instructions.Count == before + SpawnKits.Rounds && constructor.Instructions.Take(SpawnKits.Rounds)
            .Select((i, n) => i is { Bank: 2000, ID: 0 } && U(i, 4) == SpawnKits.RoundEvent(n)).All(x => x), "each round's event starts with every load, first");
        var ours = common.Events.Where(e => SpawnKits.IsOurs(e.ID)).ToDictionary(e => (uint)e.ID);
        Expect(ours.Count == SpawnKits.Rounds + templates.Count && !common.Events.Any(e => BossKits.IsKitEvent(e.ID)), $"{ours.Count} events, under numbers of their own");

        // The second round: its flags off, then a wait for any of its start flags, then the kit's events with its numbers.
        var round = ours[SpawnKits.RoundEvent(1)].Instructions;
        var slot = SpawnKits.Slot(1);
        Expect(round[0] is { Bank: 2003, ID: 22 } && U(round[0], 0) == BossKits.SlotFlag(slot, 0) && U(round[0], 4) == BossKits.SlotFlag(slot, BossKits.SlotFlags - 1) && round[0].ArgData[8] == 0
               && round[1] is { Bank: 2003, ID: 22 } && U(round[1], 0) == SpawnKits.StartFlag(1, 0) && U(round[1], 4) == SpawnKits.TakenFlag(1) && round[1].ArgData[8] == 0,
            "a load begins with the round's flags off");
        Expect(round[2] is { Bank: 3, ID: 1 } wait && wait.ArgData[0] == 0 && wait.ArgData[1] == 2 && U(wait, 4) == SpawnKits.StartFlag(1, 0) && U(wait, 8) == SpawnKits.TakenFlag(1) - 1,
            "waits for a start flag, not for the round being taken");
        Expect(round[3] is { Bank: 1003, ID: 1 } skip && skip.ArgData[0] == templates.Count && skip.ArgData[1] == 0 && U(skip, 4) == SpawnKits.StartFlag(1, 0) && round.Count == templates.Count + 5,
            "one kit's lines, passed over while its flag is off");
        Expect(round[^1] is { Bank: 2003, ID: 66 } sent && U(sent, 4) == BossKits.Out(slot) && sent.ArgData[8] == 1, "then the boss counts as sent out");
        uint[] values = [SpawnKits.StartFlag(1, 0), BossKits.Out(slot), BossKits.Done(slot), BossKits.Ready(slot),
            .. Enumerable.Range(0, 4).Select(n => BossKits.SlotFlag(slot, BossKits.OwnFlags + n)), SpawnKits.Entity(1, 0), SpawnKits.Entity(1, 1)];
        var map = LinkedScript();
        BossKits.StartIn(map, [(values[0], [new BossKits.Copy(slot, kit, values[^2], [values[^1]])])]);
        foreach (var (template, n) in templates.Select((t, n) => (t, n)))
        {
            var call = round[4 + n];
            var wave = map.Events[0].Instructions.Single(i => i is { Bank: 2000, ID: 6 } && U(i, 4) == template.ID);
            var copy = ours[U(call, 4)];
            Expect(call is { Bank: 2000, ID: 0 } && U(call, 0) == 1 && call.ArgData.AsSpan(8).SequenceEqual(wave.ArgData.AsSpan(8)), $"{template.ID}: the values a wave's copy gets, with this round's numbers");
            var near = template.Instructions.FindIndex(i => i is { Bank: 4, ID: 7 }); // the start's wait for the map to have the boss near
            Expect(near < 0 || copy.Instructions[near] is { Bank: 4, ID: 2 } there && there.ArgData[0] == 0 && there.ArgData[8] == 4 && BitConverter.ToSingle(there.ArgData, 12) == 0, "waits for him to be found instead");
            Expect(copy.RestBehavior == EMEVD.Event.RestBehaviorType.Default && copy.Instructions.Count == template.Instructions.Count
                   && copy.Parameters.Select(p => (p.InstructionIndex, p.TargetStartByte, p.SourceStartByte, p.ByteCount))
                       .SequenceEqual(template.Parameters.Select(p => (p.InstructionIndex, p.TargetStartByte, p.SourceStartByte, p.ByteCount))), $"{template.ID}: the same event, which a rest doesn't restart");
            for (var i = 0; i < copy.Instructions.Count; i++)
            {
                var (from, to) = (template.Instructions[i], copy.Instructions[i]);
                var difficulty = SpawnKits.IsDifficulty(from);
                Expect(i == near || (difficulty ? to is { Bank: 1000, ID: 3 } && to.ArgData[0] == from.ArgData[0] // wave survival's difficulty isn't for him
                    : to.Bank == from.Bank && to.ID == from.ID && to.ArgData.SequenceEqual(from.ArgData)), $"{template.ID} line {i}");
            }
        }
        // Normal has no flag: a line that takes its flag from the event's start (0 in the line itself) is the fight's own.
        Expect(SpawnKits.IsDifficulty(RunEvents.Make(1003, 1, (byte)2, (byte)0, (byte)0, WaveRosters.HardFlag)) && !SpawnKits.IsDifficulty(RunEvents.Make(1003, 1, (byte)3, (byte)1, (byte)0, 0u))
               && ours.Values.All(e => e.Parameters.All(p => p.TargetStartByte + p.ByteCount <= e.Instructions[(int)p.InstructionIndex].ArgData.Length)), "only wave survival's own lines are passed over");
        // Numbers clear of the waves' and inside what a load resets; the entity numbers are the menu's last hundred (spawnlookup.h).
        Expect(SpawnKits.Slot(0) == WaveRosters.Bosses && SpawnKits.StartFlag(0, 0) > BossKits.SlotFlag(SpawnKits.Slot(SpawnKits.Rounds - 1), BossKits.SlotFlags - 1)
               && SpawnKits.TakenFlag(SpawnKits.Rounds - 1) < BossKits.FirstFlag + BossKits.FlagCount && DarkSign.Core.Preflight.JortPobLayout(SpawnKits.TakenFlag(0)) == "temporary", "flags");
        Expect(SpawnKits.Entity(0, 0) == 1039298900 && SpawnKits.Entity(SpawnKits.Rounds - 1, SpawnKits.EntityStep - 1) <= 1039298999
               && !EntityGroups.IsGroup(SpawnKits.Entity(0, 0)) && SpawnKits.EntityStep > BossKits.MaxCompanions, "entity numbers");
        SpawnKits.RemoveFrom(common);
        Expect(!common.Events.Any(e => SpawnKits.IsOurs(e.ID)) && common.Events.Single(e => e.ID == 0).Instructions.Count == before, "and all of it leaves again");

        // The menu's table: the fight's column of scripts, the clone standing behind Pontiff as DS3's map has him.
        var (msb, script) = PontiffLike();
        var fights = BossSpawns.Find(msb, script, Ds3Id, null, [kit]);
        Expect(fights.Single().Kit == kit && fights.Single().KitPlaces.Count == 2, "the fight finds its kit");
        EnemyPort.ErEnemy? Ported(BossSpawns.Character c) => new("c7140", 71400000 + c.NpcParam % 10, 71400000, "Pontiff Sulyvahn", true, "test");
        var columns = BossSpawns.Lines(fights, Ported, null, n => n, entries)[1].Split('\t');
        Expect(columns.Length == 6 && columns[5] == $"4:{SpawnKits.StartFlag(0, 0)}:{SpawnKits.MaxKits + 1}:{SpawnKits.TakenFlag(0)}:{SpawnKits.MaxKits + 1}:{BossKits.Done(SpawnKits.Slot(0))}:{BossKits.SlotFlags}:1039298900:10"
            + "|c7140:71400000:71400000:0:0:0:0:0:0,c7140:71400001:71400000:0:0:0:0:0:-1", columns[^1]);
        Expect(BossSpawns.Lines(fights, c => c.Ds3Entity == 4000851 ? null : Ported(c), null, n => n, entries)[1].Split('\t').Length == 5, "no scripts without everyone they name");

        // The randomizer's table (rando-apply): the same kit, with the numbers of its own arena and the events that are his.
        var arena = MapId.Parse("m45_00_00_00");
        List<ArenaKits.Entry> Table(Func<BossSpawns.Character, EnemyPort.ErEnemy?> ported, MapId? at) =>
            ArenaKits.Parse(ArenaKits.Lines(fights, ported, _ => at, (from, to, id) => from.MoveEntity((int)id, to)));
        var own = Table(Ported, arena).Single();
        var carried = BossKits.Templates([kit]).Single();
        Expect(own.Travels && own.Map == "m45_00_00_00" && own.Flags == carried.Flags && own.Ends.SequenceEqual([0]) && own.Events.Count == carried.Events.Count
               && own.Events.Zip(carried.Events).All(e => e.First.Event == e.Second.Event && e.First.Takes.SequenceEqual(e.Second.Takes))
               && own.People.Select(p => p.Entity).SequenceEqual(kit.Characters.Select(c => (uint)kit.Map.MoveEntity(c.Ds3Entity, arena)))
               && own.People.Select(p => p.Late).SequenceEqual([false, BossKits.LateCharacters(kit).Contains(4000851)])
               && own.Own.Count == kit.Events.Count && own.IsHome("m45_00_00_00", own.People[1].Entity), "the randomizer's table");
        Expect(Table(Ported, null).Single() is { Map: "", Own.Count: 0, Travels: true } && !Table(_ => null, arena).Single().Travels, "a map or a character this build doesn't have");
        BossKits.Clear();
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
