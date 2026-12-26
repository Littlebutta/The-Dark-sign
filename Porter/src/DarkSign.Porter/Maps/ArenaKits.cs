using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's fight scripts and the arenas of a randomized world (<see cref="Rando.RandoApply"/>).
/// <para>A DS3 boss that moves to another arena takes the arena boss's part, and with it the arena's entity number: the
/// arena's own scripts then start the fight, show the bar and end it. What DS3's map scripts did for him stayed behind:
/// Pontiff Sulyvahn asked for his clone and waited for it for good, and Gael never changed. Here his kit
/// (<see cref="BossKits"/>, in common_func.emevd for wave survival) runs in the arena's map script with the arena's number, and
/// his partners stand there too.</para>
/// <para>The other way round, a DS3 arena's scripts still belonged to its old boss: a new one that sent the message
/// Pontiff sends got Pontiff's clone beside him. The old boss's fight events are not started and his partners stay
/// hidden once somebody else has the arena.</para>
/// The build writes what this needs to <see cref="FileName"/>, since a randomized world is made without DS3's files.
/// </summary>
public static class ArenaKits
{
    public const string FileName = "darksign_boss_kits.tsv";

    /// <summary>Someone of a fight: the ported character, where he stands from the first stage (right, up, ahead), whether a
    /// kit event brings him in later, and his entity number in his own ported arena (0: that map isn't in this build).</summary>
    public sealed record Person(string Model, int NpcParam, int ThinkParam, Vector3 At, bool Late, uint Entity);

    /// <summary>A fight with scripts: its templates in common_func.emevd, its people (the first stage first), and in its own
    /// arena the numbers whose death ends it and the events that are the boss's.</summary>
    /// <param name="Map">The Elden Ring slot of its own arena, "" when that map isn't in this build.</param>
    /// <param name="Flags">Flags of its own (<see cref="BossKits.Template"/>).</param>
    /// <param name="Ends">Places among <paramref name="People"/> of those whose death ends it.</param>
    /// <param name="NeedSpots">Those of <paramref name="Events"/> that need an arena with places to jump to (<see cref="ArenaSpots"/>).</param>
    public sealed record Entry(string Name, string Map, int Flags, IReadOnlyList<(uint Event, IReadOnlyList<int> Takes)> Events,
        IReadOnlyList<Person> People, IReadOnlyList<int> Ends, IReadOnlyList<long> Own, IReadOnlySet<uint> NeedSpots)
    {
        /// <summary>Whether this build has everyone the fight names, so it can be held elsewhere.</summary>
        public bool Travels => People.All(p => p.Model.Length > 0 && p.NpcParam > 0);
        public bool IsHome(string map, long entity) => Map.Equals(map, StringComparison.OrdinalIgnoreCase) && entity > 0 && People.Any(p => p.Entity == entity);
        public bool Has(string model, int npcParam) => People.Any(p => p.NpcParam == npcParam && p.Model.Equals(model, StringComparison.OrdinalIgnoreCase));
    }

    private static string F(float v) => MathF.Round(v, 3).ToString(CultureInfo.InvariantCulture);

    /// <summary>The file's lines for the kits common_func.emevd carries.</summary>
    /// <param name="ported">The ported character of a DS3 one, null when this build has none.</param>
    /// <param name="slot">Where a DS3 map went, null when this build doesn't have it.</param>
    public static List<string> Lines(IEnumerable<BossSpawns.Fight> fights, Func<BossSpawns.Character, EnemyPort.ErEnemy?> ported,
        Func<MapId, MapId?> slot, Func<MapId, MapId, long, long> moveEvent)
    {
        var lines = new List<string> { "# fight\town arena\tflags\tevent:value,...[:needs places];...\tmodel:NpcParam:ThinkParam:right:up:ahead:late:entity|...\tends\tevents of its own arena"
            + " (written by DarkSignPorter port-maps; read by rando-apply)" };
        foreach (var fight in fights)
        {
            if (fight.Kit is not { } kit || BossKits.Templates([kit]) is not [var template])
                continue;
            var home = slot(kit.Map);
            var late = BossKits.LateCharacters(kit).ToHashSet();
            var people = kit.Characters.Zip(fight.KitPlaces, (c, at) =>
            {
                var p = ported(new BossSpawns.Character(c.Ds3Entity, c.Model, c.NpcParam, c.ThinkParam, at, false));
                return string.Join(':', p?.Model, p?.NpcParam ?? 0, p?.ThinkParam ?? 0, F(at.X), F(at.Y), F(at.Z), late.Contains(c.Ds3Entity) ? 1 : 0,
                    home is null ? 0 : kit.Map.MoveEntity(c.Ds3Entity, home.Value));
            });
            lines.Add(Line(fight.Name, kit, template, home, people, home is null ? [] : kit.Events.Select(e => moveEvent(kit.Map, home.Value, e.ID % BossKits.PartStep))));
        }
        return lines;
    }

    /// <summary>The same line for a fight of Elden Ring's (<see cref="ErBossKits"/>), whose people stand in its own arena's layout as they are; null when common_func doesn't carry it.</summary>
    public static string? ErLine(BossKits.Kit kit, MSBE layout)
    {
        MSBE.Part.Enemy? Placed(int entity) => layout.Parts.Enemies.FirstOrDefault(e => e.EntityID == (uint)entity);
        if (BossKits.Templates([kit]) is not [var template] || Placed(kit.Boss.Ds3Entity) is not { } boss)
            return null;
        var late = BossKits.LateCharacters(kit).ToHashSet();
        var people = kit.Characters.Select(c =>
        {
            var at = BossSpawns.Local(boss.Position, boss.Rotation.Y, Placed(c.Ds3Entity)?.Position ?? boss.Position);
            return string.Join(':', c.Model, c.NpcParam, c.ThinkParam, F(at.X), F(at.Y), F(at.Z), late.Contains(c.Ds3Entity) ? 1 : 0, c.Ds3Entity);
        });
        return Line(kit.Name, kit, template, kit.Map, people, kit.Events.Select(e => e.ID % BossKits.PartStep));
    }

    private static string Line(string name, BossKits.Kit kit, BossKits.Template template, MapId? home, IEnumerable<string> people, IEnumerable<long> own)
    {
        var order = kit.Characters.Select(c => c.Ds3Entity).ToList();
        return string.Join('\t', name.Replace('\t', ' '), home?.ToString() ?? "", template.Flags,
            string.Join(';', template.Events.Select(e => $"{e.Event}:{string.Join(',', e.Takes)}" + (template.NeedSpots.Contains(e.Event) ? ":1" : ""))), string.Join('|', people),
            string.Join(',', kit.Ends.Select(e => order.IndexOf(e))), string.Join(',', own.Distinct()));
    }

    /// <summary>Reads the file back. A line another version wrote is left out, and one that asks for a value or a person it doesn't have.</summary>
    public static List<Entry> Parse(IEnumerable<string> lines)
    {
        var list = new List<Entry>();
        foreach (var c in lines.Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).Where(c => c.Length == 7))
            try
            {
                static List<int> Ints(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
                float N(string s) => float.Parse(s, CultureInfo.InvariantCulture);
                var entry = new Entry(c[0], c[1], int.Parse(c[2]),
                    c[3].Split(';').Select(e => e.Split(':')).Select(e => (uint.Parse(e[0]), (IReadOnlyList<int>)Ints(e[1]))).ToList(),
                    c[4].Split('|').Select(p => p.Split(':')).Select(p => new Person(p[0], int.Parse(p[1]), int.Parse(p[2]),
                        new Vector3(N(p[3]), N(p[4]), N(p[5])), p[6] == "1", uint.Parse(p[7]))).ToList(),
                    Ints(c[5]), c[6].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToList(),
                    c[3].Split(';').Select(e => e.Split(':')).Where(e => e is [_, _, "1"]).Select(e => uint.Parse(e[0])).ToHashSet());
                var values = BossKits.Values(0, 0, entry.Flags, entry.People.Select(p => p.Entity), []).Length;
                if (entry.Events.All(e => e.Takes.All(t => t >= 0 && t < values)) && entry.Ends.All(e => e >= 0 && e < entry.People.Count))
                    list.Add(entry);
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or OverflowException) { }
        return list;
    }

    /// <summary>An arena whose boss is somebody else now.</summary>
    /// <param name="Boss">The entity number the new boss has: the arena's first stage.</param>
    /// <param name="Kit">The new boss's own scripts, null when he has none.</param>
    /// <param name="Home">The old boss's, null when the arena's scripts have none this port knows.</param>
    public sealed record Arena(uint Boss, Entry? Kit, Entry? Home)
    {
        /// <summary>The new boss's partners in this arena (<see cref="PlacePartners"/>).</summary>
        public IReadOnlyList<uint> Partners { get; set; } = [];
        /// <summary>The arena's places to jump to (<see cref="ArenaSpots.In"/>), none when it has none.</summary>
        public IReadOnlyList<uint> Spots { get; set; } = [];
        /// <summary>DS3's health bars of the kit's people, by their place in it (<see cref="BossNames"/>). The arena's own lines show the first of them.</summary>
        public IReadOnlyDictionary<int, BossNames.Bar> Bars { get; set; } = new Dictionary<int, BossNames.Bar>();
        /// <summary>The partner the arena's own bar shows because DS3 has none for the boss himself, 0 when it shows the boss.</summary>
        public uint Shown => Bars.Count > 0 && Bars.Keys.Min() is > 0 and var at && at <= Partners.Count ? Partners[at - 1] : 0;
    }

    /// <summary>Kit flags can hold this many fights at once: wave survival's slots and the F1 menu's, which a randomized world's arenas share.</summary>
    public const int Slots = WaveRosters.Bosses + SpawnKits.Rounds;

    // Event numbers outside every block of flags, after the F1 menu's rounds (SpawnKits).
    private const uint FirstArenaEvent = 1_179_001_000;
    private const uint FirstBarEvent = FirstArenaEvent + 100;

    /// <summary>Puts the kit's partners into the arena's layout: those the scripts bring in later on the boss's own spot, the others where DS3 has them.</summary>
    public static void PlacePartners(MSBE msb, Arena arena)
    {
        if (arena.Kit is not { } kit || msb.Parts.Enemies.FirstOrDefault(p => p.EntityID == arena.Boss) is not { } boss)
            return;
        arena.Spots = ArenaSpots.In(msb, boss.Position);
        var taken = msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => r.EntityID))
            .Concat(msb.Events.GetEntries().Select(e => e.EntityID)).ToHashSet();
        var names = msb.Parts.GetEntries().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        uint first = arena.Boss / 10_000 * 10_000;
        int local = 8999;
        float yaw = boss.Rotation.Y * MathF.PI / 180f;
        var ahead = new Vector3(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
        var right = new Vector3(-MathF.Cos(yaw), 0, MathF.Sin(yaw));
        var partners = new List<uint>();
        foreach (var person in kit.People.Skip(1))
        {
            while (local >= 8000 && (taken.Contains(first + (uint)local) || names.Contains($"{person.Model}_{local:D4}")))
                local--;
            if (local < 8000)
                return;
            var c = (MSBE.Part.Enemy)boss.DeepCopy();
            c.ModelName = person.Model;
            c.Name = $"{person.Model}_{local:D4}";
            c.InstanceID = local;
            c.EntityID = first + (uint)local--;
            c.EntityGroupIDs = new uint[boss.EntityGroupIDs?.Length is > 0 and var n ? n : 8]; // the arena's lines for its boss are not for him
            c.NPCParamID = person.NpcParam;
            c.ThinkParamID = person.ThinkParam > 0 ? person.ThinkParam : c.ThinkParamID;
            c.BackupEventAnimID = -1;
            if (!person.Late)
                c.Position = boss.Position + right * person.At.X + ahead * person.At.Z + new Vector3(0, MathF.Max(0, person.At.Y), 0);
            msb.Parts.Enemies.Add(c);
            Rando.RandoApply.AddModel(msb, person.Model);
            partners.Add(c.EntityID);
        }
        arena.Partners = partners;
    }

    /// <summary>
    /// The arena's side in its map script: the old boss's fight events aren't started any more, the new one's are, and an
    /// event of our own starts them once he fights and hides whoever isn't to be seen. Returns what couldn't be done, "" when all could.
    /// </summary>
    /// <param name="firstSlot">The kit flag slot of the first arena; the others take the next ones.</param>
    public static string Script(EMEVD script, IReadOnlyList<Arena> arenas, int firstSlot)
    {
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            return "the map script has no constructor";
        if (constructor.Parameters.Count > 0)
            return "the map script's constructor takes parameters";
        // Lines that skip others count them, so a start that goes is replaced by a line that does nothing.
        var gone = arenas.SelectMany(a => a.Home?.Own ?? []).ToHashSet();
        for (var i = 0; i < constructor.Instructions.Count; i++)
            if (constructor.Instructions[i] is { Bank: 2000, ID: 0 } start && start.ArgData.Length >= 8 && gone.Contains(BitConverter.ToUInt32(start.ArgData, 4)))
                constructor.Instructions[i] = RunEvents.Make(1000, 3, (byte)0); // SKIP Unconditionally: none
        // A boss his arena keeps alive until his next half begins (Malenia, 2004[12] at 15002810's start) leaves that behind: whoever stands there now has no
        // event that ends it, and the arena's own is gone. (His own lines for a stage of his are in common_func.)
        var mortal = arenas.Where(a => a.Home is not null).Select(a => a.Boss).ToHashSet();
        foreach (var ins in script.Events.Select(e => e.Instructions))
            for (var i = 0; i < ins.Count; i++)
                if (ins[i] is { Bank: 2004, ID: 12, ArgData.Length: >= 5 } line && line.ArgData[4] == 1 && mortal.Contains(BitConverter.ToUInt32(line.ArgData, 0)))
                    ins[i] = RunEvents.Make(1000, 3, (byte)0);
        var links = BossKits.LinksCommonFunc(script);
        var lines = new List<EMEVD.Instruction>();
        var missing = new List<string>();
        for (var n = 0; n < arenas.Count; n++)
        {
            var arena = arenas[n];
            var kit = links && arena.Partners.Count == (arena.Kit?.People.Count ?? 1) - 1 ? arena.Kit : null;
            if (arena.Kit is not null && kit is null)
                missing.Add($"{arena.Kit.Name}: {(links ? "no room for his partners in the layout" : "the map script doesn't load common_func.emevd")}");
            var slot = (firstSlot + n) % Slots;
            var e = Fight(FirstArenaEvent + (uint)n, arena, kit, slot);
            if (e.Instructions.Count == 0)
                continue;
            script.Events.Add(e);
            lines.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));
            if (kit is null)
                continue;
            var values = BossKits.Values(BossKits.Out(slot), slot, kit.Flags, arena.Partners.Prepend(arena.Boss), arena.Spots);
            lines.AddRange(kit.Events.Where(t => arena.Spots.Count > 0 || !kit.NeedSpots.Contains(t.Event)).Select(t => RunEvents.Make(2000, 6, [0, t.Event, .. t.Takes.Select(at => values[at])])));
            foreach (var bar in Bars(arena, slot, FirstBarEvent + (uint)(script.Events.Count(x => x.ID is >= FirstBarEvent and < FirstBarEvent + 1000))))
            {
                script.Events.Add(bar);
                lines.Add(RunEvents.Make(2000, 0, 0, (uint)bar.ID, 0u));
            }
        }
        constructor.Instructions.InsertRange(0, lines); // first: a map's constructor may end early
        return string.Join(", ", missing);
    }

    /// <summary>
    /// The health bars of a fight's later stages and partners: the arena's scripts know only its boss. Each shows from the moment he
    /// fights (the Nameless King's when the Storm King is down) until he or the fight is over; one in the first stage's place takes it.
    /// </summary>
    private static IEnumerable<EMEVD.Event> Bars(Arena arena, int slot, uint id)
    {
        const byte Off = 0, On = 1, Combat = 3;
        const sbyte Main = 0, Either = -1, Equal = 0;
        for (var n = 0; n < arena.Partners.Count; n++)
        {
            if (!arena.Bars.TryGetValue(n + 1, out var bar) || arena.Partners[n] == arena.Shown)
                continue;
            var (who, place) = (arena.Partners[n], (short)bar.Slot);
            var e = new EMEVD.Event(id++, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.Add(RunEvents.Make(4, 9, Main, who, Combat, Equal, 1f)); // IF Character AI State
            if (arena.Bars.TryGetValue(0, out var first) && first.Slot == bar.Slot)
                e.Instructions.Add(RunEvents.Make(2003, 11, Off, arena.Boss, place, first.Name)); // Display Boss Health Bar
            e.Instructions.Add(RunEvents.Make(2003, 11, On, who, place, bar.Name));
            e.Instructions.Add(RunEvents.Make(3, 0, Either, On, (byte)0, BossKits.Done(slot)));
            e.Instructions.Add(RunEvents.Make(4, 0, Either, who, On, Equal, 1f)); // IF Character Dead
            e.Instructions.Add(RunEvents.Make(0, 0, Main, On, Either));
            e.Instructions.Add(RunEvents.Make(2003, 11, Off, who, place, bar.Name));
            yield return e;
        }
    }

    // Runs again when the player rests, as the kit's events do.
    private static EMEVD.Event Fight(uint id, Arena arena, Entry? kit, int slot)
    {
        const byte Off = 0, On = 1, Combat = 3;
        const sbyte Main = 0, Equal = 0, AtMost = 5;
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
        var ins = e.Instructions;
        void Hide(uint entity)
        {
            ins.Add(RunEvents.Make(2004, 5, entity, Off)); // Change Character Enable State
            ins.Add(RunEvents.Make(2004, 1, entity, Off)); // Set Character AI State
        }
        if (kit is not null)
            ins.Add(RunEvents.Make(2003, 22, BossKits.SlotFlag(slot, 0), BossKits.SlotFlag(slot, BossKits.SlotFlags - 1), Off)); // Batch Set Event Flags
        foreach (var old in arena.Home?.People.Select(p => p.Entity).Where(p => p != arena.Boss) ?? [])
            Hide(old);
        // Whose death the arena waits for: a new boss's last stage has a number of its own, an old one's was somebody else's.
        var ends = new List<uint>();
        if (kit is not null)
        {
            foreach (var partner in arena.Partners)
                Hide(partner);
            ins.Add(RunEvents.Make(4, 9, Main, arena.Boss, Combat, Equal, 1f)); // IF Character AI State
            ins.Add(RunEvents.Make(2003, 66, (byte)0, BossKits.Out(slot), On));
            if (!kit.Ends.Contains(0))
                ends.Add(arena.Boss);
        }
        if (arena.Home is { } home && !home.Ends.Contains(home.People.ToList().FindIndex(p => p.Entity == arena.Boss)))
            ends.AddRange(home.Ends.Select(at => home.People[at].Entity));
        if (ends.Count == 0)
            return e;
        ins.Add(kit is not null ? RunEvents.Make(3, 0, Main, On, (byte)0, BossKits.Done(slot)) : RunEvents.Make(4, 2, Main, arena.Boss, AtMost, 0f, (sbyte)0, 1f));
        ins.AddRange(ends.Select(end => RunEvents.Make(2004, 4, end, Off))); // Force Character Death, no souls
        return e;
    }
}
