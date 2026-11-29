using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> AmbientChecks()
    {
        yield return ("ambient sounds: DS3 environment Sound regions become Elden Ring Sound regions (type 0, new a IDs, children kept, other map state and soundless regions left out)", AmbientRegions);
        yield return ("ambient sounds: each slot's bank is named like Elden Ring's per-block map banks (cs_m11_010 for m11_10) and the IDs fit nine digits", AmbientNames);
    }

    private static void AmbientRegions()
    {
        var ds3 = new MSB3();
        MSB3.Region.Sound Env(string name, int entity, int sound, uint layer = 0xFFFFFFFF) => new()
        {
            Name = name, EntityID = entity, SoundID = sound, SoundType = MSB3.Region.Sound.SndType.Environment,
            Shape = new MSB.Shape.Box { Width = 30, Depth = 20, Height = 10 }, Position = new Vector3(1, 2, 3), MapStudioLayer = layer,
        };
        var wind = Env("wind 1", 4004300, 400000100);
        wind.ChildRegionNames[0] = "wind 1.1";
        ds3.Regions.Sounds.Add(wind);
        ds3.Regions.Sounds.Add(Env("wind 1.1", 0, 0));
        ds3.Regions.Sounds.Add(Env("crows", 0, 400000500));
        ds3.Regions.Sounds.Add(Env("eclipse wind", 0, 400000600, layer: 0x400));
        ds3.Regions.Sounds.Add(Env("no sample", 0, 400000700));
        ds3.Regions.Sounds.Add(new MSB3.Region.Sound { Name = "boss", SoundID = 400000, SoundType = MSB3.Region.Sound.SndType.BGM });
        ds3.Regions.Others.Add(new MSB3.Region.Other { Name = "base layer user", MapStudioLayer = 1 });

        var plan = MapAmbientSound.PlanOf(ds3);
        Expect(plan.Sounds.SequenceEqual([400000100, 400000500, 400000700]) && plan.OtherState == 1 && plan.Children == 1, $"plan: {string.Join(",", plan.Sounds)} other {plan.OtherState} children {plan.Children}");

        var msb = new MSBE();
        var ids = new Dictionary<int, int> { [400000100] = MapAmbientSound.SoundId(1, 0), [400000500] = MapAmbientSound.SoundId(1, 1) };
        var result = MapAmbientSound.Convert(ds3, msb, Ds3Id, ErId, ids);
        Expect(result is { Added: 2, Children: 1, Missing: 1, OtherState: 1 }, $"result {result}");
        var placed = msb.Regions.Sounds.Single(r => r.Name == MapAmbientSound.NamePrefix + "wind 1");
        Expect(placed.SoundType == MapAmbientSound.ErSoundType && placed.SoundID == MapAmbientSound.SoundId(1, 0) && placed.Position == new Vector3(1, 2, 3)
               && placed.Shape is MSB.Shape.Box { Width: 30 } && placed.EntityID == (uint)Ds3Id.MoveEntity(4004300, ErId), "the region keeps DS3's spot, shape and moved entity ID");
        Expect(placed.ChildRegionNames[0] == MapAmbientSound.NamePrefix + "wind 1.1"
               && msb.Regions.Sounds.Single(r => r.Name == placed.ChildRegionNames[0]).SoundID == 0, "the child is placed (sound 0) and named by its parent");
        Expect(!msb.Regions.Sounds.Any(r => r.Name.Contains("boss") || r.Name.Contains("eclipse") || r.Name.Contains("no sample")), "music, other-state and soundless regions stay out");

        var back = MSBE.Read(msb.Write());
        Expect(back.Regions.Sounds.Count == 3 && back.Regions.Sounds.Single(r => r.Name == placed.Name).ChildRegionNames[0] == placed.ChildRegionNames[0], "the regions survive a write");
        MapAmbientSound.Convert(ds3, back, Ds3Id, ErId, ids);
        Expect(back.Regions.Sounds.Count == 3, "a rebuild replaces our regions, never doubles them");
    }

    private static void AmbientNames()
    {
        Expect(MapAmbientSound.BankName(MapId.Parse("m11_10_00_00")) == "cs_m11_010" && MapAmbientSound.BankName(MapId.Parse("m45_03_00_00")) == "cs_m45_003", "bank names");
        int last = MapAmbientSound.SoundId(MapSlots.All.Count, MapAmbientSound.MaxPerSlot - 1);
        Expect(last <= 999_999_999 && MapAmbientSound.ErName(last).Length == 10, $"IDs fit nine digits ({last})");
    }
}
