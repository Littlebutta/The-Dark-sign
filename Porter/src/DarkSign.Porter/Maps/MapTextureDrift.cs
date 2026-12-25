using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The drift of a DS3 map texture: clouds that cross the sky, water and sand that fall in the distance.
/// <para>
/// <b>DS3</b> keeps it in the model, in item GX20 of the material's GX list: how many tiles the texture moves along u and
/// along v each second (and a third number, 0 on every sky model). 27 sky layers have one: 0.0008 to 0.015 for clouds, 0.2
/// to 0.45 down for the falls of the far views. Up to 1.0.111x the port wrote GX20 as zeros, so every one stood still.
/// </para>
/// <para>
/// <b>Elden Ring</b> has the same item for the legacy sky material the port draws DS3's see-through layers with
/// (<see cref="MapModelPort.LegacyBlendMatbin"/> on GXFlver_Col; vanilla s83200 has it, at zero), and its MATBIN has no
/// drift of its own. Both games' GXFlver_Col vertex shaders (read 2026-12-24) do
/// <code>uv / 2048 * VC_TexScroll_0.xy + VC_TexScroll_0.zw</code>
/// with the tiling in xy and the drift in zw, so it moves the texture after its tiling and DS3's numbers fit as they are,
/// also where the port moved the tiling into the texture coordinates. That the game turns GX20 into zw at the same rate
/// (tiles a second) isn't seen in game yet.
/// </para>
/// <para>
/// The soft cloud cards ("nolight-opacity"), whose three textures DS3 moves at three speeds (<see cref="CardIds"/>), get one
/// drift for all of them (<see cref="MapCloudDrift"/>).
/// </para>
/// <para>
/// <b>What stands still:</b> opaque one-texture domes, whose Elden Ring shader (M[A]_NoLight) has no drift (DS3 moves them by
/// 0.0008 tiles a second at most); lit surfaces; and a cloud card with no texture that repeats. The log counts them. A two-layer dome drifts by its own numbers (<see cref="MapSkyDomes"/>).
/// </para>
/// </summary>
public static class MapTextureDrift
{
    /// <summary>GXMD parameters of DS3's cloud cards: the drift of the picture and of its two masks.</summary>
    public static readonly int[] CardIds = [95, 100, 105];

    // Some models hold a rounding leftover (2e-10) for "none".
    private const float Least = 1e-6f;

    /// <summary>The drift in a GX list, in tiles a second; zero when it holds none.</summary>
    public static Vector2 Of(IReadOnlyList<FLVER2.GXItem> list) =>
        list.FirstOrDefault(x => x.ID == "GX20") is { Data.Length: >= 8 } item
            ? Usable(BitConverter.ToSingle(item.Data, 0), BitConverter.ToSingle(item.Data, 4)) : Vector2.Zero;

    /// <summary>The drift of a material by its model's GX lists; zero when it has none.</summary>
    public static Vector2 Of(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material m) =>
        m.GXIndex >= 0 && m.GXIndex < gxLists.Count ? Of(gxLists[m.GXIndex]) : Vector2.Zero;

    private static Vector2 Usable(float u, float v) =>
        float.IsFinite(u + v) ? new Vector2(MathF.Abs(u) < Least ? 0 : u, MathF.Abs(v) < Least ? 0 : v) : Vector2.Zero;

    /// <summary>Writes a drift into a GX list's GX20. False when it has none to write to.</summary>
    public static bool Write(FLVER2.GXList list, Vector2 drift)
    {
        int at = list.FindIndex(x => x.ID == "GX20" && x.Data.Length >= 8);
        if (at < 0)
            return false;
        var data = (byte[])list[at].Data.Clone();
        BitConverter.GetBytes(drift.X).CopyTo(data, 0);
        BitConverter.GetBytes(drift.Y).CopyTo(data, 4);
        list[at] = new FLVER2.GXItem(list[at].ID, list[at].Unk04, data);
        return true;
    }

    /// <summary>A copy of a GX list with this drift in its GX20, which it gets if it has none.</summary>
    public static FLVER2.GXList With(FLVER2.GXList list, Vector2 drift)
    {
        var copy = new FLVER2.GXList { TerminatorID = list.TerminatorID, TerminatorLength = list.TerminatorLength };
        copy.AddRange(list);
        if (!copy.Any(x => x.ID == "GX20" && x.Data.Length >= 8))
            copy.Add(new FLVER2.GXItem("GX20", 100, new byte[12]));
        Write(copy, drift);
        return copy;
    }

    /// <summary>The speeds of a cloud card's picture and two masks, in the card's texture coordinates a second.</summary>
    public static Vector2[] CardSpeeds(IReadOnlyList<MapUnlitLight.Param> gxmd) =>
        CardIds.Select(id => gxmd.Where(p => p.Id == id && p.Type == 2).Select(p => Usable(p.Values[0], p.Values[1])).FirstOrDefault()).ToArray();

    /// <summary>Whether DS3 moves any of a cloud card's three textures.</summary>
    public static bool CardDrifts(IReadOnlyList<MapUnlitLight.Param> gxmd) => CardSpeeds(gxmd).Any(s => s != Vector2.Zero);

    /// <summary>What drifts and what stands still, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>The drifting layers by texture and kind, and how many materials DS3 moves and the port doesn't, by kind.</summary>
        public readonly SortedDictionary<string, Vector2> Drifts = new(StringComparer.OrdinalIgnoreCase);
        public readonly SortedDictionary<string, int> Still = new(StringComparer.Ordinal);

        public string Summary => string.Create(CultureInfo.InvariantCulture, $"drifting textures: {Drifts.Count} see-through layers move at DS3's speed")
            + (Drifts.Count > 0 ? " (" + string.Join(", ", Drifts.Take(24).Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Key} {d.Value.X:0.####} {d.Value.Y:0.####}")))
                + (Drifts.Count > 24 ? ", ..." : "") + ")" : "")
            + (Still.Count > 0 ? $"; {Still.Values.Sum()} that DS3 moves stand still ({string.Join(", ", Still.Select(s => $"{s.Key} {s.Value}"))})" : "");
    }
}
