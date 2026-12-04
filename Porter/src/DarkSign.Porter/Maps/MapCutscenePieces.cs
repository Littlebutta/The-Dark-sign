using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Map pieces DS3 draws only during a cutscene.
/// <para>
/// A DS3 cutscene's camera is not the player, so each cut casts a collision and the game draws what standing on that
/// collision shows (<see cref="CutsceneHitParts"/>). Some of these collisions exist for cutscenes alone: small squares
/// nobody stands on (m51_00's h014000-h016000 row at y 0, 12-16 floor cells; m30_00's h995xxx; m31_00's h023000). A
/// piece whose DS3 draw groups meet only such collisions is drawn in DS3 only while that cutscene plays. Read on
/// Devin's files (2026-12-04, DS3 remo binders + world-collisions/points): the Ringed City's arrival cutscene
/// s51_00_0000 casts h014500, the only collision showing m000004-m000009, m000014 and m000017, 450 to 600 m tall
/// cliffs west of the city; the Undead Settlement's s31_00_0010 casts h023000, the only collision showing m901xxx
/// and m903xxx (600,000 vertices of mountains and low copies of the settlement's roofs); Yhorm's s39_00_0020/0030
/// casts h021010 (m003001_7000-7005); s32_00_0030 casts h000800 (m004090_1000/1001).
/// </para>
/// <para>
/// Elden Ring ignores ported pieces' draw groups (proven in game on 1.0.681, see MapConnectDisplay), so the port
/// drew these pieces everywhere: the "giant LOD cliff wall" in the Ringed City (1.0.9xx playtest, 2026-12-04). They
/// are now left out, as DS3's other never-seen-in-play pieces are. The cutscene loses them; play matches DS3.
/// </para>
/// A collision counts as cutscene-only when some DS3 cutscene casts it and no character or object of the map
/// stands on it (MSB CollisionName). Collisions that cutscenes cast and that the player really walks on (boss arena
/// floors: m33_00 h006400, m45_00 h005000, m51_00 h009600) hold characters and are never counted.
/// </summary>
public static partial class MapCutscenePieces
{
    [GeneratedRegex(@"h(\d\d)_(\d\d)_(\d\d)_(\d\d)_(\d{6})", RegexOptions.IgnoreCase)]
    private static partial Regex CastRegex();

    private static readonly ConcurrentDictionary<GameArchives, IReadOnlyDictionary<MapId, HashSet<string>>> Cache = new();

    /// <summary>
    /// Every collision a DS3 cutscene casts, by the map it belongs to ("h014500" under m51_00_00_00). Cutscenes can
    /// cast collisions of other maps (s51_01_0000 casts the Ringed City's h016000), so every remo binder is read once.
    /// </summary>
    public static IReadOnlyDictionary<MapId, HashSet<string>> CastCollisions(GameArchives ds3) =>
        Cache.GetOrAdd(ds3, archives =>
        {
            var result = new Dictionary<MapId, HashSet<string>>();
            var paths = archives.Entries.Where(e => e.Path is not null && e.Path.StartsWith("/remo/", StringComparison.OrdinalIgnoreCase)
                                                    && e.Path.EndsWith(".remobnd.dcx", StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Path!).ToList();
            foreach (var path in paths)
            {
                List<string> names;
                try { names = CastNames(BND4.Read(archives.Read(path))); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
                foreach (var name in names)
                    Add(result, name);
            }
            return result;
        });

    /// <summary>The collision cast names ("h51_00_00_00_014500") of a remo binder: the part resources of its timelines.</summary>
    public static List<string> CastNames(BND4 remo)
    {
        var names = new List<string>();
        foreach (var f in remo.Files.Where(f => f.Name.EndsWith(".mqb", StringComparison.OrdinalIgnoreCase)))
        {
            var mqb = MQB.Read(f.Bytes);
            names.AddRange(mqb.Resources.Select(r => r.Name).Where(n => n is not null && CastRegex().IsMatch(n)));
        }
        return names;
    }

    /// <summary>Files a cast name under its map.</summary>
    public static void Add(Dictionary<MapId, HashSet<string>> byMap, string castName)
    {
        var m = CastRegex().Match(castName);
        if (!m.Success)
            return;
        var map = new MapId(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value));
        if (!byMap.TryGetValue(map, out var set))
            byMap[map] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        set.Add("h" + m.Groups[5].Value);
    }

    /// <summary>The collisions of a map that only cutscenes use: cast by a cutscene, and no character or object stands on them.</summary>
    public static HashSet<string> CutsceneOnly(MSB3 msb, IReadOnlySet<string> cast)
    {
        var stoodOn = msb.Parts.Enemies.Select(e => e.CollisionName)
            .Concat(msb.Parts.Objects.Select(o => o.CollisionName))
            .Where(n => !string.IsNullOrEmpty(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return msb.Parts.Collisions.Select(c => c.Name).Where(n => cast.Contains(n) && !stoodOn.Contains(n))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The map pieces DS3 draws only from cutscene-only collisions (<paramref name="cutsceneOnly"/>), with the
    /// collisions that draw each. A piece with no draw groups is drawn from everywhere and never counts.
    /// </summary>
    public static Dictionary<string, List<string>> Find(MSB3 msb, IReadOnlySet<string> cutsceneOnly)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (cutsceneOnly.Count == 0)
            return result;
        var collisions = msb.Parts.Collisions;
        foreach (var p in msb.Parts.MapPieces)
        {
            if (MapDrawGroups.IsEmpty(p.DrawGroups))
                continue;
            var from = collisions.Where(c => Meets(p.DrawGroups, c.DispGroups)).Select(c => c.Name).ToList();
            if (from.Count > 0 && from.All(cutsceneOnly.Contains))
                result[p.Name] = from;
        }
        return result;
    }

    private static bool Meets(uint[] draw, uint[] display)
    {
        for (int i = 0; i < Math.Min(draw.Length, display.Length); i++)
            if ((draw[i] & display[i]) != 0)
                return true;
        return false;
    }

    /// <summary>The port log line.</summary>
    public static string Summary(IReadOnlySet<string> cutsceneOnly, IReadOnlyDictionary<string, List<string>> pieces) =>
        pieces.Count == 0
            ? $"cutscene-only pieces: none (cutscene-only collisions: {(cutsceneOnly.Count == 0 ? "none" : string.Join(", ", cutsceneOnly.Order()))})"
            : $"cutscene-only pieces: {pieces.Count} left out, DS3 draws them only from collisions its cutscenes cast and nobody stands on ("
              + string.Join(", ", pieces.GroupBy(k => string.Join("/", k.Value)).Select(g => $"{string.Join(" ", g.Select(k => k.Key).Order())} from {g.Key}")) + ")";
}
