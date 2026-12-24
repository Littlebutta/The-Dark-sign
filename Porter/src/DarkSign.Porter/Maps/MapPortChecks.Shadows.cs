using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of what casts shadows (<see cref="PartShadows"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> ShadowChecks()
    {
        yield return ("shadows: each piece and object casts from the sun and from lamps as its DS3 placement says", ShadowsAsPlaced);
        yield return ("shadows: pieces and objects too wide to cast (skies, mountain rings) cast nothing, whatever DS3 says", ShadowsOfWideParts);
    }

    /// <summary>The bytes Elden Ring's program reads, at their places in the part's entity block.</summary>
    private static (byte SunDecides, byte Sun, byte LampsDecide, byte Lamps) ShadowBytes(MSBE.Part part) =>
        (part.IsCascade3ShadowSrc, part.UnkE0F, part.IsShadowSrc ? (byte)1 : (byte)0, part.IsStaticShadowSrc);

    private static void ShadowsAsPlaced()
    {
        var ds3 = SyntheticDs3();
        ds3.Parts.MapPieces.Clear();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o302590" });
        var cases = new (bool Sun, bool Lamps)[] { (false, false), (true, false), (false, true), (true, true) };
        for (int i = 0; i < cases.Length; i++)
        {
            // One model four ways: the switch is the placement's, not the model's.
            ds3.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = $"m000100_000{i}", ModelName = "m000100", ShadowSource = cases[i].Sun, PointLightShadowSource = cases[i].Lamps, ShadowDest = i % 2 == 0 });
            ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = $"o302590_000{i}", ModelName = "o302590", ShadowSource = cases[i].Sun, PointLightShadowSource = cases[i].Lamps });
        }
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var asset = new ObjectPort.Asset { Ds3Model = "o302590", Index = 7, Name = "AEG920_007", Converted = true, Radius = 3 };
        ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, _ => asset);
        var msb = MSBE.Read(layout.Msb.Write());
        var want = cases.Select(c => ((byte)1, (byte)(c.Sun ? 1 : 0), (byte)1, (byte)(c.Lamps ? 1 : 0))).ToList();
        Expect(msb.Parts.MapPieces.Select(ShadowBytes).SequenceEqual(want), $"pieces: {string.Join(" ", msb.Parts.MapPieces.Select(ShadowBytes))}");
        Expect(msb.Parts.Assets.Select(ShadowBytes).SequenceEqual(want), $"objects: {string.Join(" ", msb.Parts.Assets.Select(ShadowBytes))}");
        Expect(msb.Parts.MapPieces.All(p => p.UnkE10 == 0 && p is { DrawOnlyReflectCam: false, EnableOnAboveShadow: 0 }), "every piece takes shadows, DS3's ShadowDest or not, and is drawn");
        // A piece drawn into shadows alone (the colosseums' own) is not counted among the scenery.
        var hidden = new MSBE.Part.MapPiece { Name = "m998000_0000", ModelName = "m998000", DrawOnlyReflectCam = true, EnableOnAboveShadow = 1 };
        PartShadows.Set(hidden, sun: true, lamps: false);
        layout.Msb.Parts.MapPieces.Add(hidden);
        var line = PartShadows.Line(ds3, layout.Msb);
        Expect(line.Contains("2 of 4 pieces from the sun and 2 from lamps") && line.Contains("2 of 4 objects from the sun and 2 from lamps") && !line.Contains("wider"), line);
        var own = ObjectPort.NewPart();
        Expect(PartShadows.Sun(own) is null && PartShadows.Lamps(own) is null, "an asset DS3 doesn't place (a grace) goes by Elden Ring's own row");
    }

    private static void ShadowsOfWideParts()
    {
        var ds3 = SyntheticDs3();
        ds3.Parts.MapPieces.Clear();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o302590" });
        foreach (var (name, scale) in new[] { ("m000100_0000", 1f), ("m000100_0001", 2f) })
            ds3.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = name, ModelName = "m000100", ShadowSource = true, PointLightShadowSource = true, Scale = new Vector3(1, scale, 1) });
        foreach (var (name, scale) in new[] { ("o302590_0000", 1f), ("o302590_0001", 2f) })
            ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = name, ModelName = "o302590", ShadowSource = true, PointLightShadowSource = true, Scale = new Vector3(scale, 1, 1) });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        // Both models are 200 m in radius: only the ones placed at twice that are too wide.
        MapDrawParams.PointBySize(layout.Msb, _ => 200f);
        var asset = new ObjectPort.Asset { Ds3Model = "o302590", Index = 7, Name = "AEG920_007", Converted = true, Radius = 200 };
        ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, _ => asset);
        foreach (var parts in new IReadOnlyList<MSBE.Part>[] { layout.Msb.Parts.MapPieces, layout.Msb.Parts.Assets })
            Expect(ShadowBytes(parts[0]) == (1, 1, 1, 1) && ShadowBytes(parts[1]) == (1, 0, 1, 0), $"{parts[0].Name}: {ShadowBytes(parts[0])}, at twice the size {ShadowBytes(parts[1])}");
        Expect(PartShadows.Line(ds3, layout.Msb).Contains("1 pieces DS3 lets cast are wider than 512 m and don't (m000100_0001)"), PartShadows.Line(ds3, layout.Msb));
    }
}
