using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The movement of DS3's soft cloud cards (M[A]_al_m_NoLight_Opacity): Archdragon Peak's sea of clouds, the cloud banks of
/// the Ringed City and the Dreg Heap, the mist in Irithyll's valley, the clouds below the High Wall.
/// <para>
/// <b>DS3</b> draws a card as colour * mask 1 * mask 2 * the vertex's fade and moves the three textures at three speeds
/// (GXMD <see cref="MapTextureDrift.CardIds"/>). Its shader reads each at <c>(uv + time * speed) * tiling</c>, so a speed is
/// in the card's texture coordinates a second, whatever the tiling. Archdragon Peak's largest card is 2.9 km across for one
/// unit of them, so its masks pass at 29 and 87 m a second. The port baked the card once, fade and all, into a texture laid over the
/// mesh, which can't move: the fade would move with it. So every cloud stood still.
/// </para>
/// <para>
/// <b>Elden Ring</b> has no shader that moves two masks apart and multiplies them (all its unlit, sky and cloud shaders were
/// looked through, 2026-12-24: M[3Mask]_NoLight_Alpha adds its masks, Fujir_SkyWithLerpClouds has no alpha). Its legacy sky
/// material (<see cref="MapModelPort.LegacyBlendMatbin"/>) multiplies one texture with the vertex's alpha and moves that
/// texture (<see cref="MapTextureDrift"/>). So a card's fade goes into its vertices, as DS3 has it, and the product of its
/// three textures into a texture that repeats, which moves as one.
/// </para>
/// <para>
/// <b>The repeat</b> is the shortest stretch of the card's texture coordinates over which all three textures come round
/// (<see cref="Repeat"/>). A few cards have tilings that never do (1.4 beside 1.5): theirs are stretched by up to 1/20, or
/// 1/8 where nothing less fits.
/// </para>
/// <para>
/// <b>The speed</b> is the one that follows DS3's moving picture most closely: the least squares of the change DS3's picture
/// makes in an instant against the change its slope makes under one movement (<see cref="Follow"/>), from DS3's own textures
/// over a few moments. A texture with sharp outlines counts for more than a soft one, as to the eye. What is lost is the
/// clouds' change of shape while they move; the log says how much of the picture's change is kept.
/// </para>
/// <para>
/// <b>What stands still:</b> a card whose two masks lie on it differently (the Ringed City's aurora, which DS3 moves by 0.002
/// a second) keeps the one baked texture.
/// </para>
/// </summary>
public static class MapCloudDrift
{
    /// <summary>One of a card's textures: its tiles per unit of the card's texture coordinates, and how far off and how fast
    /// it moves over them (in the same units).</summary>
    public sealed record Layer(string Name, Vector2 Scale, Vector2 Offset, Vector2 Speed);

    /// <summary>A card's repeating texture: its size in the card's texture coordinates, how many of those sizes it moves a
    /// second, the tilings that fit it and how much of DS3's movement that follows (null when the textures aren't known).</summary>
    public sealed record Plan(Vector2 Size, Vector2 Drift, IReadOnlyList<Vector2> Scales, float? Kept);

    /// <summary>The longest repeat, in units of a card's texture coordinates, and the stretch taken for it: at most
    /// <see cref="Stretch"/>, or <see cref="MostStretch"/> when no repeat manages that.</summary>
    public const float Longest = 8, Stretch = 0.05f, MostStretch = 0.125f;

    /// <summary>
    /// The length over which textures of these tilings all come round, or null when none up to <see cref="Longest"/> does
    /// nearly enough: the shortest within <see cref="Stretch"/> (a short one leaves more texels to a tile), else the closest.
    /// </summary>
    public static float? Repeat(IReadOnlyList<float> scales)
    {
        (float Length, float Off)? closest = null;
        foreach (var length in scales.Where(s => s > 0).SelectMany(s => Enumerable.Range(1, (int)MathF.Ceiling(Longest * s)).Select(n => n / s))
                     .Where(l => l <= Longest + 1e-3f).Distinct().Order())
        {
            float off = scales.Max(s => MathF.Abs(Tiles(s, length) / (s * length) - 1));
            if (off <= Stretch)
                return length;
            if (off <= MostStretch && (closest is null || off < closest.Value.Off))
                closest = (length, off);
        }
        return closest?.Length;
    }

    private static float Tiles(float scale, float length) => MathF.Max(1, MathF.Round(scale * length));

    /// <summary>The plan for a card of these textures, or null when it has no short enough repeat or DS3 doesn't move it.</summary>
    /// <param name="find">DS3's textures by name; null or a null answer leaves the tilings alone to weigh the speeds.</param>
    public static Plan? For(IReadOnlyList<Layer> layers, Func<string, MapMasks.Mask?>? find)
    {
        if (layers.All(l => l.Speed == Vector2.Zero) || layers.Any(l => l.Scale.X <= 0 || l.Scale.Y <= 0)
            || Repeat(layers.Select(l => l.Scale.X).ToList()) is not { } u || Repeat(layers.Select(l => l.Scale.Y).ToList()) is not { } v)
            return null;
        var size = new Vector2(u, v);
        // Whole tiles in the repeat, and the drifts in repeats a second.
        var tiles = layers.Select(l => new Vector2(Tiles(l.Scale.X, u), Tiles(l.Scale.Y, v))).ToList();
        var scales = tiles.Select(t => t / size).ToList();
        var speeds = layers.Select(l => l.Speed / size).ToList();
        var masks = layers.Select(l => find?.Invoke(l.Name)).ToList();
        if (masks.Any(m => m is null))
        {
            // Textures of one roughness: a slope grows with the tiling, its weight with the square.
            Vector2 sum = Vector2.Zero, weight = Vector2.Zero;
            for (int i = 0; i < layers.Count; i++)
                (sum, weight) = (sum + tiles[i] * tiles[i] * speeds[i], weight + tiles[i] * tiles[i]);
            return new Plan(size, sum / weight, scales, null);
        }
        var (drift, kept) = Follow(layers.Select((l, i) => (masks[i]!, tiles[i], l.Offset / size * tiles[i], speeds[i])).ToList());
        return new Plan(size, drift, scales, kept);
    }

    // The picture's points on each side, and the moments it is looked at: the textures lie differently on each other at each.
    private const int Points = 192, Moments = 6;
    private const float Seconds = 17;

    /// <summary>
    /// The one movement that follows a product of moving textures most closely, in repeats a second, and the share of the
    /// picture's change it accounts for. Each texture has whole tiles in the repeat, a start and a speed (in repeats a second).
    /// </summary>
    public static (Vector2 Drift, float Kept) Follow(IReadOnlyList<(MapMasks.Mask Mask, Vector2 Tiles, Vector2 Start, Vector2 Speed)> layers)
    {
        const int N = Points;
        double xx = 0, xy = 0, yy = 0, xt = 0, yt = 0, tt = 0;
        var grids = new float[layers.Count][];
        for (int moment = 0; moment < Moments; moment++)
        {
            for (int k = 0; k < layers.Count; k++)
            {
                var (mask, tiles, start, speed) = layers[k];
                int level = mask.LevelFor(MathF.Max(tiles.X, tiles.Y) / N);
                var grid = grids[k] = new float[N * N];
                var moved = start + speed * tiles * (moment * Seconds);
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                        grid[y * N + x] = mask.Sample(new Vector2(x + 0.5f, y + 0.5f) / N * tiles + moved, level);
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int left = y * N + (x + N - 1) % N, right = y * N + (x + 1) % N, up = (y + N - 1) % N * N + x, down = (y + 1) % N * N + x;
                    double gx = 0, gy = 0, gt = 0;
                    for (int k = 0; k < layers.Count; k++)
                    {
                        double others = 1;
                        for (int j = 0; j < layers.Count; j++)
                            if (j != k)
                                others *= grids[j][y * N + x];
                        double sx = others * (grids[k][right] - grids[k][left]) * N / 2, sy = others * (grids[k][down] - grids[k][up]) * N / 2;
                        (gx, gy, gt) = (gx + sx, gy + sy, gt + sx * layers[k].Speed.X + sy * layers[k].Speed.Y);
                    }
                    xx += gx * gx; xy += gx * gy; yy += gy * gy;
                    xt += gx * gt; yt += gy * gt; tt += gt * gt;
                }
        }
        // Where the picture has no slope along an axis, nothing tells its movement along it: the textures' mean, lightly held.
        var mean = layers.Aggregate(Vector2.Zero, (sum, l) => sum + l.Speed) / layers.Count;
        double hold = 1e-3 * (xx + yy) + 1e-12;
        double a = xx + hold, d = yy + hold, p = xt + hold * mean.X, q = yt + hold * mean.Y, det = a * d - xy * xy;
        double u = (p * d - q * xy) / det, v = (q * a - p * xy) / det;
        double left2 = tt - 2 * (u * xt + v * yt) + u * u * xx + 2 * u * v * xy + v * v * yy;
        return (new Vector2((float)u, (float)v), tt <= 0 ? 1 : (float)Math.Clamp(1 - left2 / tt, 0, 1));
    }

    /// <summary>A card's drift as the port log names it, in the card's texture coordinates a second.</summary>
    public static string Describe(Plan plan) => string.Create(CultureInfo.InvariantCulture,
        $"{plan.Drift.X * plan.Size.X:0.####} {plan.Drift.Y * plan.Size.Y:0.####}") + (plan.Kept is { } kept ? string.Create(CultureInfo.InvariantCulture, $" keeps {kept * 100:0}%") : "");
}
