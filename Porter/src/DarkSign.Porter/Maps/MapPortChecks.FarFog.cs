using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for far scenery in a DS3 fog row of its own (<see cref="MapFarFog"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> FarFogChecks()
    {
        yield return ("far fog: a piece with a fog row of its own shows as DS3's row draws it, whatever the map's fog is", FarFogFormula);
        yield return ("far fog: only far pieces take it; rooms' pieces and rows like the map's keep the map's fog", FarFogPieces);
        yield return ("far fog: a converted piece gets a copy in DS3's fog and a black one that is subtracted", FarFogCopies);
    }

    // The High Wall's far towers (m30 row 310) and Irithyll's dome (m37 row 9, no distance fog).
    private static readonly MapFarFog.Row TowerFog = new(new(new(0.59f, 0.55f, 0.51f, 0.5f), 850, 220, 1, 0.5f),
        new(new(0.59f, 0.55f, 0.51f, 0.5f), 234, -66.7f, -1, 1), 0),
        DomeFog = new(new(new(0.588f, 0.863f, 1, 0), 1000, 0, 1, 0.55f), new(new(2.6479f, 3.4704f, 4, 1), 233.3f, 1600, -0.01f, 1), -241.76f);

    // The far castle over the Undead Settlement (m31 row 19).
    private static readonly MapFarFog.Row CliffFog = new(new(new(0.176f, 0.235f, 0.275f, 0.8f), 200, 300, 1, 0),
        new(new(0.326f, 0.375f, 0.39f, 1), 1.5f, -20, -0.01f, 1), -155);

    private static MapFarFog.Piece FarPiece(MapFarFog.Row own, Ds3Fog.Row map, float distance, float reach = 200) =>
        new(310, own, new MapFarFog.Row(map, null, 0), Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(map)), Matrix4x4.CreateTranslation(distance, 0, 0), Vector3.Zero, reach);

    private static readonly Ds3Fog.Row IrithyllMapFog = new(new(0.588f, 0.863f, 1, 1), 1000, 0.5f, 0.7f, 0.55f);

    private static void FarFogFormula()
    {
        // What the game shows of a scene of light S: the piece, then the fog copies blended over it, then the black copy
        // subtracted, each with the game's fog (through T, its light F) on it.
        static Vector3 Shown(Vector3 scene, float through, Vector3 fog, IEnumerable<(Vector3 Colour, float Share)> covers) =>
            covers.Aggregate(scene * through + fog, (shown, c) => shown * (1 - c.Share) + (c.Colour * through + fog) * c.Share) - fog;

        // The cliff under Lothric Castle reaches from the haze at its top into the mist at its foot (m31 row 19): each has its
        // own colour there, not the average of the two.
        Vector3[] tower = [new(-10, -100, 0), new(10, -200, 0), new(0, -300, 0)], cliff = [new(0, 0, 0), new(5, -100, 0), new(0, -200, 0), new(-5, -250, 0), new(0, -300, 0), new(0, -400, 0)];
        foreach (var (name, own, map, distance, lit, at) in new[]
                 {
                     ("Irithyll's dome", DomeFog, IrithyllMapFog, 8000f, false, tower), ("the High Wall's towers", TowerFog, HighWallFog, 1000f, true, tower),
                     ("an unlit tower", TowerFog, HighWallFog, 1000f, false, tower), ("Lothric Castle's cliff", CliffFog, HighWallFog, 950f, true, cliff), ("an unlit cliff", CliffFog, HighWallFog, 950f, false, cliff),
                 })
        {
            var piece = FarPiece(own, map, distance);
            var plan = MapFarFog.Of(piece, at, lit);
            Expect(plan is not null, $"{name}: worth its own row");
            var covers = plan!.Covers(at, lit);
            Expect(covers.Count == (own == DomeFog ? 1 : 2), $"{name}: a copy for each of the row's fogs, {covers.Count}");
            for (int i = 0; i < at.Length; i++)
            {
                var place = Vector3.Transform(at[i], piece.Place);
                var (share, light) = own.At(place.Length(), place.Y);
                foreach (var scene in new[] { new Vector3(0.05f), new Vector3(0.2f, 0.3f, 0.4f), new Vector3(2, 1, 0.5f) })
                    // The game's own fog light doesn't matter: right, five times too bright, or none.
                    foreach (var fog in new[] { new Vector3(0.1f, 0.2f, 0.3f), new Vector3(0.5f, 1, 1.5f), Vector3.Zero })
                    {
                        var shown = Shown(scene * (lit ? 1 : plan.Lift), plan.Through, fog, covers.Select(c => (c.Colour, c.Shares[i])));
                        var want = scene * (1 - share) + light;
                        // A lit mesh counts what the map's fog already hides as one part of every vertex's share.
                        Expect(Vector3.Distance(shown, want) < 0.002f + (lit ? 0.06f : 0.005f) * Math.Max(want.Length(), scene.Length()), $"{name}, vertex {i}, scene {scene}, fog {fog}: {shown}, DS3 {want}");
                    }
            }
        }
    }

    private static void FarFogPieces()
    {
        Vector3[] at = [new(-10, 0, 0), new(10, 5, 0), new(0, 10, 0)];
        // A room's thick fog (m31 row 3's kind) on a piece players walk round, and the same row far away.
        var room = new MapFarFog.Row(new(new(0.41f, 0.45f, 0.46f, 0.75f), 150, 30, 1, 0), null, 0);
        Expect(MapFarFog.Of(FarPiece(room, HighWallFog, 20), at, lit: true) is null, "a fixed fog can't stand in for a room's");
        Expect(MapFarFog.Of(FarPiece(room, HighWallFog, 3000), at, lit: true) is not null, "far away it can");
        Expect(MapFarFog.Of(FarPiece(new MapFarFog.Row(HighWallFog, null, 0), HighWallFog, 3000), at, lit: true) is null, "a row like the map's is left alone");

        // Which models: from the parts' fog numbers and the file's rows. Two rows on one model, a row the file lacks and
        // no row at all stay with the map's fog.
        var ds3 = FogDs3(HighWallFog);
        var fog = MapAtmosphere.Group(ds3, "Fog")!;
        foreach (var (name, value) in new (string, object)[] { ("Fog-Color", new Vector4(0.59f, 0.55f, 0.51f, 0.5f)), ("Fog-Dist", 850f), ("Fog-DistOffset", 220f), ("Fog-fogAlpha", 1f), ("Fog-fogContrast", 0.5f) })
        {
            var p = fog.Params.Single(x => x.Name1 == name);
            p.ValueIDs ??= [0];
            p.ValueIDs.Add(310);
            p.Values.Add(value);
        }
        var msb = SyntheticDs3();
        msb.Parts.MapPieces.Clear();
        foreach (var (model, row) in new[] { ("m903100", 310), ("m903200", 310), ("m903200", 0), ("m000100", 0), ("m000101", -1), ("m000102", 77) })
            msb.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = $"{model}_{msb.Parts.MapPieces.Count:0000}", ModelName = model, Position = new Vector3(0, -70, 0), Gparam = { FogParamID = row } });
        var pieces = MapFarFog.Pieces(msb, ds3, MapPorter.ModelNumber);
        Expect(pieces.Keys.SequenceEqual(["903100"]) && pieces["903100"] is { RowId: 310, Own.Distance.Dist: 850 } p0 && p0.Place.Translation == new Vector3(0, -70, 0),
            $"the pieces with a row of their own: {string.Join(", ", pieces.Select(p => p.Key + " " + p.Value.RowId))}");

        // Farron Keep's row 0 has a mist that grows upwards: its sky and far land take it, a piece players stand at doesn't, and
        // neither does a model used twice.
        var farron = FogDs3(FarronFog);
        var own = MapAtmosphere.Group(farron, "Fog")!;
        own.Params.Add(P("Fog-heightColor", GPARAM.ParamType.Float4, new Vector4(0.749f, 0.752f, 0.766f, 0.245f)));
        foreach (var (name, value) in new[] { ("heightDist", 1.8f), ("HeightOffset", 30f), ("heightFogIntencity", 0.01f) })
            own.Params.Add(P("Fog-" + name, GPARAM.ParamType.Float, value));
        msb.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m900110_2000", ModelName = "m900110" });
        msb.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m000100_0001", ModelName = "m000100", Position = new Vector3(5, 0, 0) });
        pieces = MapFarFog.Pieces(msb, farron, MapPorter.ModelNumber);
        Expect(string.Join(" ", pieces.Keys.Order()) == "000101 900110" && pieces.Values.All(p => p.RowId == 0), $"row 0's own mist: {string.Join(" ", pieces.Keys.Order())}");
        Vector3[] sky = [new(-3000, 500, 0), new(3000, 1500, 0), new(0, 3000, 0)], near = [new(-10, 0, 0), new(10, 60, 0), new(0, 30, 0)];
        Expect(MapFarFog.Of(pieces["900110"], sky, lit: false) is { } dome && Near(dome.Piece.Own.At(3000, 1500).Share, 1 - 0.65f * 0.755f, 0.01f), "the sky takes a quarter of the mist over the distance fog");
        Expect(MapFarFog.Of(pieces["000101"], near, lit: true) is null, "a piece near by keeps the map's fog");
    }

    private static readonly Ds3Fog.Row FarronFog = new(new(0.506f, 0.49f, 0.456f, 0.35f), 30, 15, 1, 0.4f);

    private static void FarFogCopies()
    {
        var (port, hostBnd) = VisualPort(legacy: true);
        port.UnlitScale = 0.5f;
        port.FarFog = new Dictionary<string, MapFarFog.Piece> { ["000100"] = FarPiece(DomeFog, IrithyllMapFog, 8000) };
        // A dome of one layer and a cloud band over it, which fades by its vertex colour.
        var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_NoLight.mtd", ("g_DiffuseTexture", @"N:\x\m37_00_sky_a.tif"));
        ds3.Materials.Add(new FLVER2.Material("band", @"N:\FDP\data\Material\mtd\map\M[A]_al_NoLight.mtd", 0) { GXIndex = 0 });
        ds3.Materials[1].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\x\m37_00_band_a.tif", Vector2.One, 0, 0, 0, 0, 0));
        ds3.BufferLayouts[0].Insert(1, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor));
        foreach (var v in ds3.Meshes[0].Vertices)
            v.Colors.Add(new FLVER.VertexColor(0.4f, 1f, 1f, 1f));
        var band = FLVER2.Read(ds3.Write()).Meshes[0];
        band.MaterialIndex = 1;
        ds3.Meshes.Add(band);
        var flver = ConvertOne(port, hostBnd, FLVER2.Read(ds3.Write()));

        var bins = port.MatbinFiles(0).Select(f => MATBIN.Read(f.Bytes)).ToDictionary(b => ModelPort.MatbinName(b.SourcePath), StringComparer.OrdinalIgnoreCase);
        var drawn = flver.Meshes.Select(m =>
        {
            var bin = bins[ModelPort.MatbinName(flver.Materials[m.MaterialIndex].MTD)];
            return (Mesh: m, Bin: bin, Blend: bin.Params.FirstOrDefault(p => p.Name == "g_BlendMode")?.Value as int? ?? 0, Texture: bin.Samplers[0].Path, Power: bin.Params.FirstOrDefault(p => p.Name == "g_DiffuseColorPower")?.Value as float? ?? -1);
        }).ToList();
        Expect(string.Join(" ", drawn.Select(d => $"{d.Texture}:{d.Blend}")) == $"m37_00_sky_a:0 m37_00_band_a:2 {MapFarFog.White}:2 {MapFarFog.White}:5 m37_00_band_a:5",
            $"the dome, the band, DS3's fog and the take-off on the dome, the take-off alone on the band: {string.Join(" ", drawn.Select(d => $"{d.Texture}:{d.Blend}"))}");
        Expect(drawn[3].Power == 0 && drawn[4].Power == 0 && drawn[2].Power > 0, "the subtracted copies are black");
        float through = port.FarFog["000100"].Through(8000), lifted = ((float[])drawn[0].Bin.Params.Single(p => p.Name.EndsWith("_color_0")).Value)[4];
        Expect(Near(lifted, 0.5f / through, 0.01f) && Near(drawn[1].Power, 0.5f / through, 0.01f), $"the dome and band are stronger by what the map's fog hides: {lifted}, {drawn[1].Power} for {0.5f / through}");
        Expect(drawn[3].Mesh.Vertices.All(v => v.Colors.Single().A == 1) && drawn[4].Mesh.Vertices.All(v => Near(v.Colors.Single().A, 0.4f, 0.003f)), "the take-off fades as its mesh does");
        // Each copy a little closer to the eye than what it covers, so it isn't hidden by it.
        float Far(int i) => drawn[i].Mesh.Vertices.Min(v => Vector3.Distance(Vector3.Transform(v.Position, port.FarFog["000100"].Place), Vector3.Zero));
        Expect(Far(0) > Far(2) + 1 && Far(2) > Far(3) + 1 && Far(3) > Far(0) * 0.99f, $"each copy lies just before the last: {Far(0)}, {Far(2)}, {Far(3)} m");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the copies");
        Expect(!port.Textures.Contains(MapFarFog.White) && port.FarFogs is { Meshes: 3, Drawn.Count: 1 }, $"counted: {port.FarFogs.Summary}");
    }
}
