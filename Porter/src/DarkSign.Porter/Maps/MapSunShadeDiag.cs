using System.Globalization;
using System.Numerics;
using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// "map-diag sun-shade [DS3 map...]": where the sun reaches a map's walls and floors in DS3 (the mask baked into its
/// lightmaps, dol_00.a) against where the port's geometry lets it through (<see cref="MapSunShade"/>), read-only, to
/// Work\reports\map-diag\sun-shade.txt and sun-shade-pieces.tsv.
/// <list type="bullet">
/// <item>The sun's direction: the share of surfaces on which mask and geometry agree, for the sun all the way round.</item>
/// <item>The shade: how much sun DS3 has, and how much too much and too little the port would have, by what casts.</item>
/// <item>How much of the excess sits on pieces DS3 keeps wholly out of the sun, which a light set without a sun would settle.</item>
/// <item>The bonfires: the same within 40 m, with the pieces that get the most sun they shouldn't.</item>
/// </list>
/// "--view 3301950" (any number of them) also draws what stands around that spot, sunlight only: a row for each heading of
/// the test shots (0, 90, 180, 270), a column for DS3's mask and for each of <see cref="Rules"/>, to
/// sun-shade-3301950.png. Laid beside a shot from the game it shows which rule Elden Ring follows.
/// Not counted: objects, and other maps' pieces seen from this one.
/// </summary>
public static class MapSunShadeDiag
{
    private const float FineCell = 0.25f, CoarseCell = 1;
    private const int MaxFine = 48_000_000, MaxCoarse = 6_000_000;
    /// <summary>Surfaces the sun only grazes get next to none of it and shade themselves in any shadow map.</summary>
    private const float Grazing = 0.1f;

    /// <summary>What the port could let cast the sun's shadows, from least to most.</summary>
    public static readonly (string Name, MapSunShade.Caster[] Casts)[] Rules =
    [
        ("sides that face the sun", [MapSunShade.Caster.Cut, MapSunShade.Caster.Front]),
        ("sides that face away", [MapSunShade.Caster.Cut, MapSunShade.Caster.Back]),
        ("both sides", [MapSunShade.Caster.Cut, MapSunShade.Caster.Front, MapSunShade.Caster.Back]),
        ("both sides, large pieces too", [MapSunShade.Caster.Cut, MapSunShade.Caster.Front, MapSunShade.Caster.Back, MapSunShade.Caster.Big]),
        ("and DS3's shadow-only pieces", [MapSunShade.Caster.Cut, MapSunShade.Caster.Front, MapSunShade.Caster.Back, MapSunShade.Caster.Big, MapSunShade.Caster.Only]),
        ("the pieces that cast in DS3, and the port's shade cards", [MapSunShade.Caster.Source, MapSunShade.Caster.Card]),
    ];

    public static int Run(PorterContext ctx, List<string> args)
    {
        var views = new List<uint>();
        for (int i = args.IndexOf("--view"); i >= 0 && i + 1 < args.Count; i = args.IndexOf("--view"))
        {
            views.Add(uint.Parse(args[i + 1], CultureInfo.InvariantCulture));
            args = [.. args.Take(i), .. args.Skip(i + 2)];
        }
        var maps = args.Count > 0 ? args.Select(MapId.Parse).ToList() : MapSlots.All.Select(s => s.Ds3).Distinct().ToList();
        var report = new StringBuilder();
        var pieces = new StringBuilder("map\tpart\tlightSet\tarea\tsunward\tds3Sun\t" + string.Join('\t', Rules.Select(r => "over: " + r.Name)) + "\n");
        void Line(string s) { report.AppendLine(s); Console.WriteLine(s); }
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        Line("Sun in m2 of surface square to it. DS3: by its baked mask. Over and under: sun the port would have and DS3 hasn't, and the other way round, as a share of all surfaces turned to the sun.");
        var dir = ctx.WorkPath("reports", "map-diag");
        Directory.CreateDirectory(dir);
        foreach (var map in maps)
            try { Map(ds3, map, Line, pieces, views, dir); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Line($"  failed: {ex.GetType().Name}: {ex.Message}"); }
        File.WriteAllText(Path.Combine(dir, "sun-shade.txt"), report.ToString());
        File.WriteAllText(Path.Combine(dir, "sun-shade-pieces.tsv"), pieces.ToString());
        Console.WriteLine($"reports: {Path.Combine(dir, "sun-shade.txt")}, sun-shade-pieces.tsv");
        return 0;
    }

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static string P(double v) => (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    /// <summary>One point's sun: how much surface it stands for square to the light, DS3's mask, and what shades it.</summary>
    public readonly record struct Seen(float Weight, float Mask, int By, int Part, Vector3 Position);

    /// <summary>Sun too much and too little by a rule, and DS3's own.</summary>
    public static (double Total, double Ds3, double Over, double Under) Sum(IEnumerable<Seen> points, IReadOnlyList<MapSunShade.Caster> casts)
    {
        int bits = casts.Aggregate(0, (b, k) => b | 1 << (int)k);
        double total = 0, own = 0, over = 0, under = 0;
        foreach (var p in points)
        {
            total += p.Weight;
            own += p.Weight * p.Mask;
            if ((p.By & bits) == 0)
                over += p.Weight * (1 - p.Mask);
            else
                under += p.Weight * p.Mask;
        }
        return (total, own, over, under);
    }

    private static void Map(GameArchives ds3, MapId map, Action<string> line, StringBuilder table, IReadOnlyList<uint> views, string dir)
    {
        var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(map)));
        var light = MapAtmosphere.Group(MapLightScale.ReadDs3(ds3, map) ?? new GPARAM(), "LightSet");
        float offset = MapLighting.OffsetDegrees(msb);
        Vector2 Angle(int set) => light is not null && MapLightSets.ValueOf(light, "Directional Light Angle0", set) is Vector2 a ? a : default;
        var angle = Angle(0);
        line($"--- {map}: DS3's sun {N(MapAtmosphere.SunHeight(angle))} degrees up, yaw {N(angle.Y * 180 / MathF.PI)}; map offset {N(offset)} degrees");
        if (light is null || MapAtmosphere.SunHeight(angle) <= 0)
        {
            line("  no sun over the horizon");
            return;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var pieces = MapSurfaceLight.Pieces(msb);
        var points = MapSurfaceLight.Read(ds3, map, pieces, _ => 1f, new MapSurfaceLight.Tally());
        if (points.Count == 0)
        {
            line("  no lightmaps");
            return;
        }
        var angles = points.GroupBy(p => pieces[p.Part].Gparam.LightSetID).Select(g => (Set: (int)g.Key, Angle: Angle(g.Key), Area: g.Sum(p => (double)p.Area)))
            .Where(s => s.Angle != default && Vector2.Distance(s.Angle, angle) > 0.02f).OrderByDescending(s => s.Area).ToList();
        if (angles.Count > 0)
            line("  light sets of pieces with another sun: " + string.Join(", ", angles.Take(6).Select(s => $"{s.Set} ({N(MapAtmosphere.SunHeight(s.Angle))} up, yaw {N(s.Angle.Y * 180 / MathF.PI)}, {s.Area:N0} m2)")));

        // The sun with the map's turn, up close; and all the way round, coarsely.
        var turned = MapAtmosphere.SunTurn(angle, offset);
        var fine = new MapSunShade(MapSunShade.ToSun(turned), points.Select(p => p.Position), FineCell, MaxFine);
        var round = new List<(string Name, MapSunShade View)>();
        void Round(string name, float yaw) =>
            round.Add((name, new MapSunShade(MapSunShade.ToSun(angle with { Y = yaw }), points.Where((_, i) => i % 7 == 0).Select(p => p.Position), CoarseCell, MaxCoarse)));
        Round("turned with the map", turned.Y);
        if (offset != 0)
            Round("as written", angle.Y);
        for (int d = 15; d < 360; d += 15)
            Round($"{d}", turned.Y + d * MathF.PI / 180);
        var (casting, sources, sided) = Draw(ds3, map, msb, fine, round.Select(r => r.View).ToList());
        var cardClock = System.Diagnostics.Stopwatch.StartNew();
        var made = MapSunCards.Make(ds3, map, msb, MapWorldFloor.Sample(ds3, map, msb));
        foreach (var card in made.Cards)
            for (int k = 2; k < card.Corners.Length; k++)
                fine.Draw(card.Corners[0], card.Corners[k - 1], card.Corners[k], MapSunShade.Caster.Card);
        foreach (var text in made.Lines)
            line("  " + text);
        line($"  {MapSunCards.Tiles(made.Cards).Count} pieces of cards, {made.Cards.Sum(c => c.Corners.Length - 2):N0} triangles, {cardClock.Elapsed.TotalSeconds:0} s");
        line($"  {points.Count:N0} points, {casting} pieces that could cast, {sources} that do in DS3, {P(sided)} of their one-sided faces turned as the cards are, cells of {N(fine.Cell)} m, {clock.Elapsed.TotalSeconds:0} s");

        line("  sun and geometry agree (half right by chance 50%): " + string.Join(", ", round.Select((r, i) => $"{(i < round.Count - 23 ? r.Name : "+" + r.Name)} {P(Agree(r.View, points))}")));

        var toSun = Look(fine, points).Where(s => s.Weight > 0).ToList();
        var all = Sum(toSun, []);
        line($"  surfaces turned to the sun {all.Total:N0} m2; DS3's sun reaches {P(all.Ds3 / all.Total)}");
        foreach (var rule in Rules)
        {
            var s = Sum(toSun, rule.Casts);
            line($"    shade cast by {rule.Name}: over {P(s.Over / s.Total)}, under {P(s.Under / s.Total)}");
        }
        var lit = toSun.Where(s => s.Mask < 0.25f && s.By == 0).Sum(s => (double)s.Weight);
        line($"    in DS3's shade with nothing of this map towards the sun: {P(lit / all.Total)}");
        line($"    in DS3's sun behind both sides of a surface: {P(toSun.Where(s => s.Mask > 0.75f && (s.By & 3) == 3).Sum(s => (double)s.Weight) / all.Total)}; behind alpha-tested surfaces alone: {P(toSun.Where(s => s.Mask > 0.75f && s.By == 1 << (int)MapSunShade.Caster.Cut).Sum(s => (double)s.Weight) / all.Total)}");

        var byPart = toSun.GroupBy(s => s.Part).Select(g => (Part: g.Key, Points: g.ToList())).ToList();
        foreach (var rule in Rules.Where((_, i) => i is 0 or 2 or 4 or 5))
        {
            var over = byPart.Select(p => Sum(p.Points, rule.Casts)).ToList();
            double sum = Math.Max(1e-9, over.Sum(o => o.Over));
            line($"    of the excess with shade cast by {rule.Name}, on pieces DS3 gives less sun than 2/5/10%: "
                 + string.Join(" ", new[] { 0.02, 0.05, 0.1 }.Select(t => P(over.Where(o => o.Ds3 / o.Total < t).Sum(o => o.Over) / sum))));
        }
        var areas = points.GroupBy(p => p.Part).ToDictionary(g => g.Key, g => g.Sum(p => (double)p.Area));
        foreach (var (part, of) in byPart)
        {
            var own = Sum(of, []);
            table.AppendLine(string.Join('\t', [map.ToString(), pieces[part].Name, pieces[part].Gparam.LightSetID.ToString(), N(areas[part]), N(own.Total), N(own.Ds3 / own.Total),
                .. Rules.Select(r => N(Sum(of, r.Casts).Over / own.Total))]));
        }
        foreach (var part in msb.Parts.GetEntries().Where(p => p.EntityID % 1000 is >= 950 and < 960 && p is not MSB3.Part.MapPiece).OrderBy(p => p.EntityID))
        {
            var near = toSun.Where(s => Vector3.Distance(s.Position, part.Position) < 40).ToList();
            if (near.Count == 0)
                continue;
            var own = Sum(near, []);
            line($"  spot {part.EntityID}: {own.Total:N0} m2, DS3's sun {P(own.Ds3 / own.Total)}; over/under by rule "
                 + string.Join(", ", Rules.Select(r => Sum(near, r.Casts)).Select(s => $"{P(s.Over / s.Total)}/{P(s.Under / s.Total)}"))
                 + "; most excess (both sides) on " + string.Join(", ", near.GroupBy(s => s.Part).Select(g => (Name: pieces[g.Key].Name, Sum: Sum(g, Rules[2].Casts)))
                     .OrderByDescending(g => g.Sum.Over).Take(4).Select(g => $"{g.Name} {g.Sum.Over:N0} m2")));
            if (!views.Contains((uint)part.EntityID))
                continue;
            float Close(Vector3 p) => MathF.Max(0.02f, 0.02f * Vector3.DistanceSquared(p, part.Position) / 900);
            View(MapSurfaceLight.Read(ds3, map, pieces, p => MathF.Min(1, Close(p)), new MapSurfaceLight.Tally()), fine, part.Position, i => pieces[i].Name,
                Path.Combine(dir, $"sun-shade-{part.EntityID}.png"), line, rays => MapSunShade.Each(ds3, map, MapSunShade.Casting(msb), rays.Take));
        }
    }

    /// <summary>Every point with its share of the sun; no weight for one turned away from it.</summary>
    private static Seen[] Look(MapSunShade view, IReadOnlyList<MapSurfaceLight.Point> points)
    {
        var seen = new Seen[points.Count];
        Parallel.For(0, points.Count, Parallelism.Options, i =>
        {
            var p = points[i];
            float facing = Vector3.Dot(p.Normal, view.Sun);
            seen[i] = facing < Grazing ? default : new Seen(p.Area * facing, p.SunMask, view.ShadedBy(p.Position, p.Normal), p.Part, p.Position);
        });
        return seen;
    }

    private const int ViewWidth = 480, ViewHeight = 270;

    /// <summary>
    /// The sun on what stands around a spot, as a picture: points as dots, near ones over far ones. The camera stands
    /// where the test shots' does, 4 m behind and 2 m over the spot; heading 0 looks along -z, 90 along -x.
    /// </summary>
    private static void View(IReadOnlyList<MapSurfaceLight.Point> points, MapSunShade fine, Vector3 spot, Func<int, string> name, string file, Action<string> line, Action<Rays> cast)
    {
        var seen = Look(fine, points);
        var rays = new Rays(fine.Sun);
        var asked = new List<(int Heading, int Part, int First, int Count, double Share)>();
        int columns = Rules.Length + 1, wide = ViewWidth * columns, high = ViewHeight * 4;
        var picture = new byte[(wide * 3 + 1) * high];
        for (int row = 0; row < 4; row++)
        {
            var owner = Dots(points, spot, row * MathF.PI / 2, ViewWidth, ViewHeight);
            for (int i = 0; i < owner.Length; i++)
            {
                if (owner[i] < 0)
                    continue;
                var (p, s) = (points[owner[i]], seen[owner[i]]);
                float facing = s.Weight / p.Area;
                for (int c = 0; c < columns; c++)
                {
                    float sun = c == 0 ? s.Mask : (s.By & Rules[c - 1].Casts.Aggregate(0, (b, k) => b | 1 << (int)k)) == 0 ? 1 : 0;
                    byte v = (byte)(40 + 215 * Math.Clamp(sun * facing, 0, 1));
                    int at = (row * ViewHeight + i / ViewWidth) * (wide * 3 + 1) + 1 + (c * ViewWidth + i % ViewWidth) * 3;
                    (picture[at], picture[at + 1], picture[at + 2]) = (v, v, (byte)(sun * facing > 0 ? v * 0.7f : v));
                }
            }
            var held = owner.Where(o => o >= 0).ToList();
            foreach (var g in held.Where(o => seen[o].Weight > 0 && seen[o].Mask < 0.25f).GroupBy(o => points[o].Part).OrderByDescending(g => g.Count()).Take(5))
            {
                var of = g.ToList();
                int step = Math.Max(1, of.Count / 300), first = rays.Count;
                for (int i = 0; i < of.Count; i += step)
                    rays.Add(points[of[i]].Position, points[of[i]].Normal);
                asked.Add((row * 90, g.Key, first, rays.Count - first, of.Count / (double)held.Count));
            }
            line($"    heading {row * 90}: " + string.Join("; ", held.GroupBy(o => points[o].Part).OrderByDescending(g => g.Count()).Take(8).Select(g =>
                $"{name(g.Key)} {P(g.Count() / (double)held.Count)} of the view, DS3's sun {P(g.Average(o => seen[o].Weight > 0 ? seen[o].Mask : 0))}, by rule "
                + string.Join("/", Rules.Select(r => r.Casts.Aggregate(0, (b, k) => b | 1 << (int)k)).Select(bits => (g.Count(o => seen[o].Weight > 0 && (seen[o].By & bits) == 0) * 100.0 / g.Count()).ToString("0", CultureInfo.InvariantCulture))))));
        }
        cast(rays);
        line("    what stands between these pieces and the sun, where DS3 has shade (share of the spots, metres from surface to caster, the caster's radius; back = only its back faces the sun):");
        foreach (var (heading, part, first, count, share) in asked)
            line($"      heading {heading}, {name(part)} ({P(share)} of the view in DS3's shade): {rays.Text(first, count)}");
        File.WriteAllBytes(file, MapLightDiag.Png(picture, wide, high));
        line($"    picture {Path.GetFileName(file)}: rows heading 0, 90, 180, 270; columns DS3's mask, then shade cast by {string.Join(", ", Rules.Select(r => r.Name))}");
    }

    /// <summary>Lines from surface points to the sun, and every face they pass through.</summary>
    public sealed class Rays(Vector3 sun)
    {
        private readonly Vector3 _right = Vector3.Normalize(Vector3.Cross(MathF.Abs(sun.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY, sun));
        private readonly List<(Vector3 From, float X, float Y)> _rays = [];
        private readonly Dictionary<(int, int), List<int>> _cells = [];
        private readonly System.Collections.Concurrent.ConcurrentBag<(int Ray, string Piece, float Radius, MapSunShade.Caster Kind, bool Back, float Distance)> _hits = [];
        private Vector3 Up => Vector3.Cross(sun, _right);
        private const float Side = 2;

        public int Count => _rays.Count;

        /// <summary>A line from 5 cm off a surface.</summary>
        public void Add(Vector3 point, Vector3 normal)
        {
            var from = point + normal * 0.05f;
            float x = Vector3.Dot(from, _right), y = Vector3.Dot(from, Up);
            var cell = ((int)MathF.Floor(x / Side), (int)MathF.Floor(y / Side));
            if (!_cells.TryGetValue(cell, out var list))
                _cells[cell] = list = [];
            list.Add(_rays.Count);
            _rays.Add((from, x, y));
        }

        public void Take(string piece, float radius, MapSunShade.Face f)
        {
            Vector3 View(Vector3 p) => new(Vector3.Dot(p, _right), Vector3.Dot(p, Up), Vector3.Dot(p, sun));
            var (a, b, c) = (View(f.A), View(f.B), View(f.C));
            float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            if (!(MathF.Abs(area) > 1e-9f))
                return;
            int x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / Side), x1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / Side);
            int y0 = (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) / Side), y1 = (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) / Side);
            // A face over more cells than there are lines' cells: those are looked through instead.
            var cells = (long)(x1 - x0 + 1) * (y1 - y0 + 1) > _cells.Count
                ? _cells.Where(k => k.Key.Item1 >= x0 && k.Key.Item1 <= x1 && k.Key.Item2 >= y0 && k.Key.Item2 <= y1).Select(k => k.Value)
                : Enumerable.Range(x0, x1 - x0 + 1).SelectMany(x => Enumerable.Range(y0, y1 - y0 + 1).Select(y => _cells.GetValueOrDefault((x, y)))).Where(l => l is not null).Select(l => l!);
            foreach (var list in cells)
                foreach (var i in list)
                {
                    var (from, x, y) = _rays[i];
                    float u = ((x - a.X) * (c.Y - a.Y) - (c.X - a.X) * (y - a.Y)) / area, v = ((b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y)) / area;
                    float distance = a.Z + u * (b.Z - a.Z) + v * (c.Z - a.Z) - Vector3.Dot(from, sun);
                    if (u >= 0 && v >= 0 && u + v <= 1 && distance > 0.1f)
                        _hits.Add((i, piece, radius, f.Kind, !f.TwoSided && Vector3.Dot(f.Normal, sun) < 0, distance));
                }
        }

        /// <summary>What shades the lines from <paramref name="first"/> on: how near the nearest caster is that Elden Ring draws (opaque or
        /// alpha-tested, its drawn side to the sun, not too large), and the pieces that shade most of them.</summary>
        public string Text(int first, int count)
        {
            var hits = _hits.Where(h => h.Ray >= first && h.Ray < first + count).ToList();
            var nearest = hits.Where(h => h.Kind is MapSunShade.Caster.Front or MapSunShade.Caster.Cut && !h.Back).GroupBy(h => h.Ray).Select(g => g.Min(h => h.Distance)).ToList();
            string Share(int n) => P(n / (double)Math.Max(1, count));
            var bounds = new[] { 0f, 10, 32, 100, 300, float.MaxValue };
            var spread = Enumerable.Range(0, 5).Select(i => $"{(i == 4 ? "over 300" : $"up to {bounds[i + 1]:0}")} m {Share(nearest.Count(d => d >= bounds[i] && d < bounds[i + 1]))}");
            var top = hits.GroupBy(h => (h.Piece, h.Kind, h.Back)).Select(g => (g.Key, Rays: g.Select(h => h.Ray).Distinct().Count(), Median: g.Select(h => h.Distance).Order().ElementAt(g.Count() / 2), g.First().Radius))
                .OrderByDescending(g => g.Rays).Take(6).Select(g => $"{g.Key.Piece}{(g.Key.Kind == MapSunShade.Caster.Front ? "" : $" {g.Key.Kind}")}{(g.Key.Back ? " back" : "")} {Share(g.Rays)} at {g.Median:0} m r {g.Radius:0}");
            return $"nearest caster {string.Join(", ", spread)}, none {Share(count - nearest.Count)}; {string.Join(", ", top)}";
        }
    }

    /// <summary>The point seen in each pixel, or -1: surfaces show only the side they are drawn on.</summary>
    public static int[] Dots(IReadOnlyList<MapSurfaceLight.Point> points, Vector3 spot, float heading, int width, int height)
    {
        var (sin, cos) = MathF.SinCos(heading);
        Vector3 ahead = new(-sin, 0, -cos), right = Vector3.Cross(Vector3.UnitY, ahead);
        var eye = spot - 4 * ahead + new Vector3(0, 2, 0);
        float focal = height / 2f / MathF.Tan(21.5f * MathF.PI / 180);
        var owner = new int[width * height];
        var depth = new float[owner.Length];
        Array.Fill(owner, -1);
        Array.Fill(depth, float.MaxValue);
        for (int i = 0; i < points.Count; i++)
        {
            var to = points[i].Position - eye;
            float z = Vector3.Dot(to, ahead);
            if (z < 0.5f || Vector3.Dot(points[i].Normal, to) > 0)
                continue;
            float x = width / 2f + focal * Vector3.Dot(to, right) / z, y = height / 2f - focal * to.Y / z;
            // A dot as wide as the point's share of the surface, seen square on.
            float half = Math.Clamp(0.7f * MathF.Sqrt(points[i].Area) * focal / z, 0.5f, 24);
            for (int py = Math.Max(0, (int)MathF.Round(y - half)); py < Math.Min(height, MathF.Round(y + half)); py++)
                for (int px = Math.Max(0, (int)MathF.Round(x - half)); px < Math.Min(width, MathF.Round(x + half)); px++)
                    if (z < depth[py * width + px])
                        (depth[py * width + px], owner[py * width + px]) = (z, i);
        }
        return owner;
    }

    /// <summary>Draws every casting piece of the map's base state into the views. Returns how many could cast and how many do in DS3, and the share of their one-sided faces whose normals point to the side <see cref="MapSunCards.Model"/> takes for the drawn one.</summary>
    private static (int Pieces, int Sources, double Sided) Draw(GameArchives ds3, MapId map, MSB3 msb, MapSunShade fine, IReadOnlyList<MapSunShade> round)
    {
        var casting = MapSunShade.Casting(msb);
        var sources = casting.Where(p => MapSunShade.Casts(p) && !p.IsShadowOnly).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        long faces = 0, reversed = 0;
        MapSunShade.Each(ds3, map, casting, (name, _, face) =>
        {
            if (!face.TwoSided)
                Interlocked.Increment(ref faces);
            if (!face.TwoSided && !face.Straight)
                Interlocked.Increment(ref reversed);
            fine.Draw(face);
            if (face.Kind is MapSunShade.Caster.Front or MapSunShade.Caster.Cut && sources.Contains(name) && (face.TwoSided || Vector3.Dot(face.Normal, fine.Sun) > 0))
                fine.Draw(face.A, face.B, face.C, MapSunShade.Caster.Source);
            foreach (var view in round)
                view.Draw(face.A, face.B, face.C, MapSunShade.Caster.Front);
        });
        return (casting.Count, sources.Count, reversed / Math.Max(1.0, faces));
    }

    /// <summary>How often the baked mask and the geometry agree for a sun: the mean of the shares right in DS3's shade and in its sun.</summary>
    public static double Agree(MapSunShade view, IReadOnlyList<MapSurfaceLight.Point> points)
    {
        double shade = 0, shadeRight = 0, sun = 0, sunRight = 0;
        for (int i = 0, step = Math.Max(1, points.Count / 400_000); i < points.Count; i += step)
        {
            var p = points[i];
            if (Vector3.Dot(p.Normal, view.Sun) < 0.3f || p.SunMask is > 0.25f and < 0.75f)
                continue;
            bool hit = view.ShadedBy(p.Position, p.Normal) != 0;
            if (p.SunMask < 0.5f)
                (shade, shadeRight) = (shade + 1, shadeRight + (hit ? 1 : 0));
            else
                (sun, sunRight) = (sun + 1, sunRight + (hit ? 0 : 1));
        }
        return ((shade > 0 ? shadeRight / shade : 0.5) + (sun > 0 ? sunRight / sun : 0.5)) / 2;
    }
}
