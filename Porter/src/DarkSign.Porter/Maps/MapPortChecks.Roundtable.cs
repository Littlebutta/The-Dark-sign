using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> RoundtableChecks()
    {
        yield return ("roundtable fire keeper: her DS3 menu gets Travel to Lothric (start request), Travel to a bonfire (lit bonfires only) and Wave survival before Leave", RoundtableMenu);
        yield return ("roundtable fire keeper: a script without a Leave entry is refused (she isn't placed)", RoundtableNoMenu);
        yield return ("roundtable fire keeper: she stands ahead of the return point facing it, as a copy of a Roundtable person with her rows", RoundtablePlace);
        yield return ("boss rush menus: six entries (DS3, ER, both, end, next boss, trade) before Leave (free numbers, own text run), each sets its request flag and leaves", BossRushMenuEntries);
    }

    private static void BossRushMenuEntries()
    {
        var esd = KeeperMenu();
        var used = BossRushMenu.AddTo(esd, 700);
        esd = ESD.Read(esd.Write());
        Expect(used.SequenceEqual([61, 62, 63, 64, 65, 66]), $"free entries: {string.Join(",", used)}");
        var g = esd.StateGroups[0x7FFFFFE6];
        string Hex(byte[] b) => System.Convert.ToHexString(b);
        var order = g[1].EntryCommands.Where(c => c.CommandBank == 1 && c.CommandID == 19).Select(c => Hex(c.Arguments[0])).ToList();
        Expect(order.IndexOf(Hex(Num(66))) == order.IndexOf(Hex(Num(BonfireTravel.BackEntry))) - 1 && order.IndexOf(Hex(Num(61))) >= 0, "entries before Leave");
        var texts = g[1].EntryCommands.Where(c => c.CommandBank == 1 && c.CommandID == 19 && Hex(c.Arguments[0]) == Hex(Num(62))).Single();
        Expect(Hex(texts.Arguments[1]) == Hex(Num(701)), "text numbers from the base");
        var pick = g[2];
        for (int i = 0; i < BossRushMenu.Choices; i++)
        {
            var go = g[pick.Conditions[i].TargetState!.Value];
            Expect(go.EntryCommands.Any(c => c.CommandBank == 1 && c.CommandID == 11 && c.Arguments[0].SequenceEqual(Num(BossRushMenu.RequestFlag(i))))
                   && go.Conditions.Single().TargetState == 4, $"choice {i} sets {BossRushMenu.RequestFlag(i)} and leaves");
        }
        Expect(pick.Conditions[BossRushMenu.Choices].Evaluator.Length > 0 && pick.Conditions[^1].TargetState == 4, "the script's own branches kept after ours");
        Expect(BossRushMenu.RequestFlag(0) == 1039290170 && BossRushMenu.RequestFlag(4) == 1039290174 && BossRushMenu.RequestFlag(5) == 1039290175 && BossRushMenu.IsKeeperScript(TalkPort.TalkIdBase + 999_123) == (TalkPort.IsOurs(TalkPort.TalkIdBase + 999_123) && (TalkPort.TalkIdBase + 999_123) / 1000 % 1000 == 999),
            "flags and keeper script ids");
        var kesd = KeeperMenu();
        BossRushMenu.AddTo(kesd, 700, fireKeeper: true);
        var kg = kesd.StateGroups[0x7FFFFFE6];
        var trade = kg[kg[2].Conditions[BossRushMenu.Choices - 1].TargetState!.Value];
        Expect(trade.EntryCommands.Any(c => c.CommandBank == 1 && c.CommandID == 11 && c.Arguments[0].SequenceEqual(Num(BossRushMenu.FireKeeperTradeFlag)))
               && BossRushMenu.FireKeeperTradeFlag == 1039290176, "the Fire Keeper's trade entry sets her own flag (DS3 wares)");
        var fmg = new FMG();
        int b1 = BossRushMenu.AddTexts(fmg), b2 = BossRushMenu.AddTexts(fmg);
        Expect(b1 == b2 && fmg.Entries.Count == BossRushMenu.Texts.Length && fmg.Entries[0].Text == BossRushMenu.Marker, "texts reuse their run on a rerun");
    }

    private static byte[] Rt(params TalkPort.Node[] nodes) => TalkPort.Emit([new TalkPort.Op(0xA1, [.. nodes])]);

    /// <summary>A DS3 talk menu in small: entries built with 5:19 and 1:19, Leave last, a pick whose first branch keeps
    /// function 23 in the register, and an "else" out of the menu.</summary>
    private static ESD KeeperMenu()
    {
        var esd = new ESD(true, 3) { StateGroups = new() };
        var g = new Dictionary<long, ESD.State>();
        ESD.State St(params ESD.CommandCall[] entry) { var s = new ESD.State(); s.EntryCommands.AddRange(entry); return s; }
        g[0] = St(new ESD.CommandCall(1, 20)); g[0].Conditions.Add(new ESD.Condition(1, Num(1)));
        var flag = new TalkPort.Op(0x95, [new TalkPort.Call(new TalkPort.Lit(15), [new TalkPort.Lit(74000135)]), new TalkPort.Lit(0)]);
        g[1] = St(new ESD.CommandCall(5, 19, Rt(flag), Num(1), Num(15000010), Num(-1)), new ESD.CommandCall(1, 19, Num(2), Num(15000020), Num(-1)),
            new ESD.CommandCall(1, 19, Num(BonfireTravel.BackEntry), Num(15000005), Num(-1)), new ESD.CommandCall(1, 10, Num(1)));
        var wait = Rt(new TalkPort.Op(0x95, [new TalkPort.Call(new TalkPort.Lit(59), [new TalkPort.Lit(1), new TalkPort.Lit(0)]), new TalkPort.Lit(0)]));
        g[1].Conditions.Add(new ESD.Condition(2, wait));
        var pick = St();
        pick.Conditions.Add(new ESD.Condition(3, Rt(new TalkPort.Op(0x95, [new TalkPort.Op(0xA7, [new TalkPort.Call(new TalkPort.Lit(23), [])]), new TalkPort.Lit(1)]))));
        pick.Conditions.Add(new ESD.Condition(3, Rt(new TalkPort.Op(0x95, [new TalkPort.Raw([0xAF]), new TalkPort.Lit(2)]))));
        pick.Conditions.Add(new ESD.Condition(4, Num(1)));
        g[2] = pick;
        g[3] = St(new ESD.CommandCall(1, 31)); g[3].Conditions.Add(new ESD.Condition(0, Num(1)));
        g[4] = St(); var ret = new ESD.Condition { Evaluator = Num(1) }; ret.PassCommands.Add(new ESD.CommandCall(7, -1, Num(0))); g[4].Conditions.Add(ret);
        esd.StateGroups[0x7FFFFFE6] = g;
        return esd;
    }

    private static BonfireTravel.SubMenu GraceSubMenu()
    {
        var wait = Rt(new TalkPort.Op(0x95, [new TalkPort.Call(new TalkPort.Lit(59), [new TalkPort.Lit(1), new TalkPort.Lit(0)]), new TalkPort.Lit(0)]));
        return new BonfireTravel.SubMenu([new ESD.CommandCall(1, 20)], [new ESD.CommandCall(1, 10, Num(1))], wait);
    }

    private static void RoundtableMenu()
    {
        var sorted = BonfireTravel.Sort(TravelSample());
        var areas = BonfireTravel.Areas(sorted);
        var texts = new BonfireTravel.Texts(1, 2, 3, [.. areas.Select((_, i) => 10 + i)], [.. sorted.Select(d => 100 + d.Index)], 4);
        var esd = KeeperMenu();
        var menu = RoundtableKeeper.FindMenu(esd);
        Expect(menu is { Group: 0x7FFFFFE6, Leave: 4 } && menu.UsedEntries.SetEquals([1, 2, 99]), $"menu found: leave {menu?.Leave}, entries {string.Join(",", menu?.UsedEntries ?? [])}");
        var (lothric, bonfires) = RoundtableKeeper.FreeEntries(menu!.UsedEntries);
        Expect((lothric, bonfires) == (61, 62) && RoundtableKeeper.FreeEntries(new HashSet<long> { 61, 63 }) == (62, 64), "free entry numbers");
        int added = RoundtableKeeper.AddTo(esd, GraceSubMenu(), new RoundtableKeeper.Entries(lothric, bonfires, 900, 901), sorted, texts);
        esd = ESD.Read(esd.Write());
        Expect(added == areas.Count + 2 && esd.StateGroups.Count == 1 + added, $"{added} lists added, {esd.StateGroups.Count} groups");
        var g = esd.StateGroups[0x7FFFFFE6];
        string Hex(byte[] b) => System.Convert.ToHexString(b);
        var order = g[1].EntryCommands.Select(c => c.CommandBank == 1 && c.CommandID == 19 ? Hex(c.Arguments[0]) : c.CommandBank == 5 && c.CommandID == 19 ? Hex(c.Arguments[1]) : "").ToList();
        int iL = order.IndexOf(Hex(Num(lothric))), iB = order.IndexOf(Hex(Num(bonfires))), i99 = order.IndexOf(Hex(Num(BonfireTravel.BackEntry)));
        Expect(iL >= 0 && iB == iL + 1 && i99 == iB + 1, $"entries before Leave: {iL} {iB} {i99}");
        var bonfireAdd = g[1].EntryCommands[iB];
        Expect(bonfireAdd.CommandBank == 5 && Hex(bonfireAdd.Arguments[0]).Contains(Hex(BitConverter.GetBytes(45010005))), "the bonfire entry shows only once a DS3 bonfire is lit");
        var pick = g[2];
        Expect(pick.Conditions.Count == 5 && pick.Conditions[2].Evaluator.Length > 0 && pick.Conditions[^1].TargetState == 4, "two branches first, the script's own kept in order");
        Expect(pick.Conditions[0].Evaluator.SequenceEqual(Rt(new TalkPort.Op(0x95, [new TalkPort.Call(new TalkPort.Lit(23), []), new TalkPort.Lit(lothric)]))),
            "the new branches call function 23 themselves");
        var go = g[pick.Conditions[0].TargetState!.Value];
        Expect(go.EntryCommands.Any(c => c.CommandBank == 1 && c.CommandID == 11 && c.Arguments[0].SequenceEqual(Num(RunEvents.StartDs3Request)) && c.Arguments[1].SequenceEqual(Num(1)))
               && go.Conditions.Single().TargetState == 4, "Travel to Lothric sets the start request and leaves like Leave does");
        var travel = g[pick.Conditions[1].TargetState!.Value];
        Expect(travel.EntryCommands.Single().CommandBank == 6 && esd.StateGroups.ContainsKey(travel.EntryCommands.Single().CommandID)
               && travel.Conditions.All(c => c.Subconditions.Single().TargetState == 4), "Travel to a bonfire opens the area lists and leaves afterwards");
        foreach (var (id, grp) in esd.StateGroups)
            foreach (var s in grp.Values)
            {
                foreach (var c in s.Conditions.SelectMany(TalkPort.Flatten))
                    Expect(c.TargetState is null || grp.ContainsKey(c.TargetState.Value), $"group {id} names state {c.TargetState} it lacks");
                foreach (var c in s.EntryCommands.Where(c => c.CommandBank == 6))
                    Expect(esd.StateGroups.ContainsKey(c.CommandID), $"group {id} calls missing group {c.CommandID}");
            }
        Expect(esd.StateGroups.Values.SelectMany(x => x.Values).SelectMany(s => s.EntryCommands)
            .Any(c => c.CommandBank == 1 && c.CommandID == 11 && c.Arguments[0].SequenceEqual(Num(BonfireTravel.RequestFlag(3)))), "a bonfire pick asks for the bonfire menu's own warp");

        // No bonfires yet: only Travel to Lothric.
        var plain = KeeperMenu();
        Expect(RoundtableKeeper.AddTo(plain, GraceSubMenu(), new RoundtableKeeper.Entries(61, 62, 900, 901), [], null) == 0
               && plain.StateGroups.Count == 1 && plain.StateGroups[0x7FFFFFE6][2].Conditions.Count == 4, "no bonfire list without destinations");
        // Wave survival: a third entry that sets the begin request and leaves the menu.
        var waves = KeeperMenu();
        RoundtableKeeper.AddTo(waves, GraceSubMenu(), new RoundtableKeeper.Entries(61, 62, 900, 901, 63, 902), [], null);
        var wg = waves.StateGroups[0x7FFFFFE6];
        Expect(wg[1].EntryCommands.Any(c => c.CommandBank == 1 && c.CommandID == 19 && c.Arguments[0].SequenceEqual(Num(63)) && c.Arguments[1].SequenceEqual(Num(902))),
            "the Wave survival entry is listed");
        Expect(wg.Values.SelectMany(st => st.EntryCommands).Any(c => c.CommandBank == 1 && c.CommandID == 11 && c.Arguments[0].SequenceEqual(Num(BossArenas.WaveModeRequest))),
            "picking it sets the wave survival request");
        Expect(wg[2].Conditions.Count == 5, "and the pick reads it");
        Expect(BossArenas.WaveModeRequest == 1039292499 && BossArenas.WaveModeRequest != BossArenas.WaveRequestFlag(BossArenas.MaxFights - 1),
            "the request is the arena range's last flag, clear of every wave warp");
        Expect(RoundtableKeeper.ThirdFreeEntry(new HashSet<long> { 61, 63 }) == 65 && RoundtableKeeper.ThirdFreeEntry(Enumerable.Range(1, 99).Select(i => (long)i).ToHashSet()) == 0,
            "the third free entry");
        Expect(RoundtableKeeper.TalkIdFor(905_400_120) == 905_999_120 && RoundtableKeeper.TalkIdFor(905_400_120) / 1_000_000 == 905, "her Roundtable script keeps her voice bank prefix");
    }

    private static void RoundtableNoMenu()
    {
        var esd = KeeperMenu();
        esd.StateGroups[0x7FFFFFE6][1].EntryCommands.RemoveAll(c => c.CommandBank == 1 && c.CommandID == 19 && c.Arguments[0].SequenceEqual(Num(99)));
        Expect(RoundtableKeeper.FindMenu(esd) is null, "no Leave, no menu");
        bool threw = false;
        try { RoundtableKeeper.AddTo(esd, GraceSubMenu(), new RoundtableKeeper.Entries(61, 62, 900, 901), [], null); }
        catch (InvalidDataException) { threw = true; }
        Expect(threw, "AddTo refuses it");
    }

    private static void RoundtablePlace()
    {
        var (p0, r0) = RoundtableKeeper.Spot(new Vector3(10, 5, 20), new Vector3(0, 0, 0));
        Expect(Vector3.Distance(p0, new Vector3(10, 5, 22.5f)) < 1e-3 && MathF.Abs(r0.Y - 180) < 1e-3, $"facing 0: {p0} {r0}");
        var (p1, r1) = RoundtableKeeper.Spot(Vector3.Zero, new Vector3(0, 90, 0));
        Expect(Vector3.Distance(p1, new Vector3(2.5f, 0, 0)) < 1e-3 && MathF.Abs(r1.Y + 90) < 1e-3, $"facing 90: {p1} {r1}");

        var msb = new MSBE();
        msb.Models.Collisions.Add(new MSBE.Model.Collision { Name = "h000000" });
        msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c0000" });
        msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c3000" });
        msb.Parts.Collisions.Add(new MSBE.Part.Collision { Name = "h000000_0000", ModelName = "h000000" });
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c0000_0001", ModelName = "c0000", EntityID = 11100700, NPCParamID = 1, TalkID = 110000000, CollisionPartName = "h000000_0000",
            Position = new Vector3(100, 0, 0), ChrActivateCondParamID = 5, EntityGroupIDs = [11105000, 0, 0, 0, 0, 0, 0, 0] });
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c0000_0002", ModelName = "c0000", EntityID = 11100701, NPCParamID = 2, TalkID = 110000001, CollisionPartName = "h000000_0000",
            Position = new Vector3(3, 0, 0) });
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c3000_0000", ModelName = "c3000", EntityID = 11100702, Position = new Vector3(2, 0, 0) });   // no talk, no collision
        msb.Regions.SpawnPoints.Add(new MSBE.Region.SpawnPoint { Name = "back", EntityID = 11102020, Position = new Vector3(0, 0, 0), Rotation = new Vector3(0, 90, 0) });
        var landing = RoundtableKeeper.Find(msb, 11102020);
        Expect(landing is { } l && l.Rotation.Y == 90, "the return point is found among the regions");
        var (pos, rot) = RoundtableKeeper.Spot(landing!.Value.Position, landing.Value.Rotation);
        var template = RoundtableKeeper.Template(msb, pos);
        Expect(template?.Name == "c0000_0002", $"template is the nearest talking person on a collision ({template?.Name})");
        var keeper = new MSBE.Part.Enemy { Name = "c7140_0000", ModelName = "c7140", EntityID = 45000720, NPCParamID = 523140000, ThinkParamID = 7140, CharaInitID = 0, TalkID = 905400120,
            BackupEventAnimID = 90250, CollisionPartName = "h_slot", Scale = Vector3.One };
        var model = new MSBE.Model.Enemy { Name = "c7140" };
        var part = RoundtableKeeper.Place(msb, template!, keeper, model, RoundtableKeeper.TalkIdFor(keeper.TalkID), pos, rot);
        Expect(part.ModelName == "c7140" && part.NPCParamID == 523140000 && part.ThinkParamID == 7140 && part.TalkID == 905999120 && part.BackupEventAnimID == 90250
               && part.CollisionPartName == "h000000_0000" && part.EntityID == 11100990 && part.ChrActivateCondParamID == 0 && part.EntityGroupIDs.All(e => e == 0),
            "her rows on the template's groups and collision, a free entity, no appearance condition or groups");
        Expect(msb.Models.Enemies.Count(m => m.Name == "c7140") == 1, "her model is listed");
        var again = RoundtableKeeper.Place(msb, template!, keeper, model, 905999120, pos, rot);   // a rerun replaces her
        Expect(msb.Parts.Enemies.Count(e => e.ModelName == "c7140") == 1 && msb.Models.Enemies.Count(m => m.Name == "c7140") == 1, "a rerun leaves one of her"); Expect(again.EntityID == 11100990, "and keeps her entity");
        msb = MSBE.Read(msb.Write());
        Expect(msb.Parts.Enemies.Single(e => e.ModelName == "c7140").CollisionPartName == "h000000_0000", "survives a write");
    }
}
