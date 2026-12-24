using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's height fog on a slot: the step after <see cref="MapAtmosphere"/>, which has written the draw params with DS3's distance fog
/// alone. It can take one of two forms (<see cref="Ds3FogBoxes"/>, <see cref="Ds3HeightFog"/>). Mist over the sky and far land is
/// drawn on those pieces instead (<see cref="MapFarFog"/>).
/// </summary>
public static class MapMist
{
    public enum Form { None, Box, Layer }

    /// <summary>The form port-maps writes. None until job FOG5 (/mnt/project-files/fog-slots/fog5) has shown in game which of the two holds:
    /// each rests on something not seen in a frame yet. map-diag mist puts either on a built mod.</summary>
    public const Form Built = Form.None;

    /// <summary>The draw params the mod has for a slot: the map's own file (0) and its places'.</summary>
    public static List<(int Place, string File)> Files(PorterContext ctx, MapId erId) =>
        Enumerable.Range(0, 100).Select(place => (Place: place, File: ctx.ModPath(MapPorter.ModParts(MapAtmosphere.GparamPath(erId, place))))).Where(f => File.Exists(f.File)).ToList();

    /// <summary>The mod's fog box file for a slot.</summary>
    public static string BoxFile(PorterContext ctx, MapId erId) => ctx.ModPath(MapPorter.ModParts(MapFogVolumes.PathOf(erId, 0)));

    /// <summary>Reads a file of a game by its archive path; null when the game has none.</summary>
    public delegate (byte[] Bytes, DCX.CompressionInfo Compression)? Source(string path);

    public static Source From(GameArchives archives) => path => archives.Contains(path) ? archives.ReadWithCompression(path) : null;

    /// <summary>Writes a slot's height fog into the files the mod has for it. Returns the lines for the log.</summary>
    /// <param name="save">Writes a file (map-diag mist keeps what was there).</param>
    public static List<string> Write(PorterContext ctx, Source ds3, Source er, MapId ds3Id, MapId erId, MSB3 ds3Msb, Form form, Action<string, byte[]> save)
    {
        if (form == Form.None)
            return [];
        var places = Ds3HeightFog.Places.Of(ds3Msb);
        var files = Files(ctx, erId).Select(f => (f.Place, f.File, Draw: Ds3Draw(ds3, ds3Id, f.Place))).Where(f => f.Draw is not null).ToList();
        if (form == Form.Layer)
            return files.Select(f => (f.Place, Note: Change(f.File, save, g => Ds3HeightFog.Apply(g, f.Draw!, places, f.Place)))).Where(f => f.Note is not null).Select(f => Say(f.Place, f.Note!)).ToList();

        var airs = files.ToDictionary(f => f.Place, f => Ds3FogBoxes.For(places, f.Place, f.Draw!));
        var boxes = Ds3FogBoxes.Boxes(places, airs.Values);
        var said = airs.Where(a => a.Value.Note is not null).Select(a => Say(a.Key, a.Value.Note!)).ToList();
        said.AddRange(boxes.Select(b => string.Create(CultureInfo.InvariantCulture,
            $"height fog: box {b.Row}, top at {b.Top:0.#}, centre {b.Centre.X:0} {b.Centre.Y:0} {b.Centre.Z:0}, half size {b.Half.X:0} {b.Half.Y:0} {b.Half.Z:0}")));
        if (boxes.Count > 0)
            said.AddRange(WriteBoxes(ctx, er, erId, boxes, place => boxes.Select(b => (b.Row, airs.GetValueOrDefault(place).In(b))).ToList(), save));
        return said;
    }

    /// <summary>Writes fog boxes: their rows into every draw params file of a slot, then the box file. All or nothing: a file
    /// that can't take the rows leaves the slot without boxes. Returns what went wrong or in, for the log.</summary>
    public static List<string> WriteBoxes(PorterContext ctx, Source er, MapId erId, IReadOnlyList<Ds3FogBoxes.Box> boxes,
        Func<int, IReadOnlyList<(int Id, Dictionary<string, object> Values)>> rows, Action<string, byte[]> save)
    {
        if (er(MapAtmosphere.GparamPath(Ds3FogBoxes.RowsFrom)) is not { } from || er(MapFogVolumes.Template) is not var (template, compression))
            return ["height fog: NO FOG BOXES on this map: Elden Ring's own to take the rest from are missing"];
        var spare = GPARAM.Read(from.Bytes);
        var changed = new List<(string File, byte[] Bytes)>();
        foreach (var (place, file) in Files(ctx, erId))
            if (Change(file, (path, bytes) => changed.Add((path, bytes)), g => Ds3FogBoxes.WriteRows(g, spare, rows(place)) ?? "") is { Length: > 0 } wrong)
                return [Say(place, $"NO FOG BOXES on this map: {wrong}")];
        changed.Add((BoxFile(ctx, erId), DcxPack.Compress(MapFogVolumes.With(template, boxes), compression)));
        foreach (var (file, bytes) in changed)
            save(file, bytes);
        return [$"height fog: {boxes.Count} fog boxes in {Path.GetFileName(changed[^1].File)}{(er(MapFogVolumes.PathOf(erId, 0)) is not null ? "" : " (Elden Ring has no such file for this map)")}, their rows in {changed.Count - 1} draw params files"];
    }

    /// <summary>Changes a draw params file; it is saved unless there is nothing to say (null).</summary>
    private static string? Change(string file, Action<string, byte[]> save, Func<GPARAM, string?> change)
    {
        var (bytes, compression) = GameArchives.SplitCompression(File.ReadAllBytes(file));
        var gparam = GPARAM.Read(bytes);
        var note = change(gparam);
        if (note is not null)
            save(file, DcxPack.Compress(gparam.Write(), compression));
        return note;
    }

    /// <summary>DS3's draw params of a map (0) or one of its places, laid over the map's own.</summary>
    private static GPARAM? Ds3Draw(Source ds3, MapId map, int place)
    {
        var draw = First(MapAtmosphere.Ds3GparamPaths(map));
        return place == 0 || draw is null ? draw : First(MapAtmosphere.Ds3GparamPaths(map, place)) is { } own ? MapAtmosphere.MergePlace(draw, own) : null;

        GPARAM? First(IEnumerable<string> paths) => paths.Select(p => ds3(p)).FirstOrDefault(f => f is not null) is var (bytes, _) ? GPARAM.Read(bytes) : null;
    }

    private static string Say(int place, string note) => place == 0 ? note : $"place {place} {note}";
}
