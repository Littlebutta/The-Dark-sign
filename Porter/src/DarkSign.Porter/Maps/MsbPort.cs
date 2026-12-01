using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Builds an Elden Ring map layout (MSBE) from a Dark Souls III one (MSB3).
///
/// Elden Ring parts carry many fields DS3 has no equivalent for (shadow flags, tile loading, gparam slots). Each
/// converted part is a copy of a vanilla part of the same kind from the host map's own MSB, so those fields hold
/// values the game already accepts, and only what DS3 defines is overwritten: name, model, position, rotation,
/// scale, entity ID and, for collisions, the hit filter. This is the same "template part" approach Smithbox's
/// map editor uses when it duplicates parts.
///
/// Stage 1 ports map pieces, collisions and the player start points. Objects, enemies, regions and events follow
/// once the enemy porter can place DS3 characters.
/// </summary>
public static class MsbPort
{
    public sealed record Result(MSBE Msb, int MapPieces, int Collisions, int Players, int StartEntityId,
        List<string> Notes);

    /// <summary>The entity ID of the player start the "Start DS3 run" warp lands on: 990 in the host map's range.</summary>
    public static int StartEntityId(MapId er) => er.EntityBase + 990;

    /// <param name="slots">Every ported DS3 map and its slot, so connect collisions can point at the right map.</param>
    /// <param name="connectTemplate">An Elden Ring connect collision to copy (the host map usually has none).</param>
    /// <param name="fightAreas">DS3 regions that begin a boss fight, kept clear of the run's start (<see cref="ChooseStart"/>).</param>
    public static Result Convert(MSB3 ds3, MSBE host, MapId ds3Id, MapId erId,
        IReadOnlyList<(MapId Ds3, MapId Er)>? slots = null, MSBE.Part.ConnectCollision? connectTemplate = null, IReadOnlySet<int>? fightAreas = null)
    {
        var notes = new List<string>();
        var msb = new MSBE();

        // An ordinary piece when the host has one. The colosseums hold a single map piece, a proxy drawn only in
        // reflections, so whatever is copied is then set to draw normally (DrawNormally).
        var mapPieceTemplate = host.Parts.MapPieces.FirstOrDefault(p => !p.DrawOnlyReflectCam && !p.IsShadowOnly)
                               ?? host.Parts.MapPieces.FirstOrDefault() ?? NewMapPiece();
        if (mapPieceTemplate.DrawOnlyReflectCam || mapPieceTemplate.IsShadowOnly)
            notes.Add("the host's map pieces are drawn only in reflections or shadows; the ported pieces get ordinary draw flags");
        var collisionTemplate = host.Parts.Collisions.FirstOrDefault() ?? NewCollision();
        var playerTemplate = host.Parts.Players.FirstOrDefault() ?? NewPlayer();
        if (host.Parts.MapPieces.Count == 0 || host.Parts.Collisions.Count == 0 || host.Parts.Players.Count == 0)
            notes.Add("the host MSB lacks a map piece, collision or player part to copy; defaults were used");

        var mapPieceModel = host.Models.MapPieces.FirstOrDefault();
        var collisionModel = host.Models.Collisions.FirstOrDefault();
        var playerModel = host.Models.Players.FirstOrDefault();

        // DS3's helper pieces are not scenery. Every ported piece is drawn as ordinary geometry (DrawNormally), so up
        // to 1.0.299 they stood in the map as untextured slabs and low detail doubles of the ground and rocks.
        var layerOk = BaseLayerMeans(ds3);
        // Every state of the map DS3's scripts switch it to (MapStates): their parts are placed, and the parts that
        // switch get an entity ID the map's state events turn them on and off by.
        var layers = MapStates.Layers(ds3, ds3Id);
        var states = MapStates.Plan(ds3, ds3Id, erId);
        var helpers = new Dictionary<string, List<string>>();
        foreach (var src in ds3.Parts.MapPieces)
        {
            if (HelperKind(src, layers) is { } helper)
            {
                if (!helpers.TryGetValue(helper, out var names))
                    helpers[helper] = names = [];
                names.Add(src.Name);
                continue;
            }
            var part = (MSBE.Part.MapPiece)mapPieceTemplate.DeepCopy();
            CopyCommon(src, part, ds3Id, erId);
            part.EntityID = MapStates.EntityFor(states, MapStates.Kind.MapPiece, src.Name, part.EntityID);
            ApplyPieceGroups(part.Unk1);
            DrawNormally(part, MapDrawParams.FirstRow);
            msb.Parts.MapPieces.Add(part);
            AddModel(msb.Models.MapPieces, src.ModelName, mapPieceModel, erId);
        }

        foreach (var (kind, names) in helpers.OrderBy(h => h.Key))
            notes.Add($"helper pieces left out: {names.Count} {kind} ({string.Join(", ", names.Take(12))}{(names.Count > 12 ? ", ..." : "")})");
        if (!layerOk)
            notes.Add("most of this map's pieces are off DS3's base layer; layers are not used to leave pieces out");

        var remapped = new List<string>();
        var unknownFilter = new List<string>();
        foreach (var src in ds3.Parts.Collisions)
        {
            if (!ErKnowsFilter(src.HitFilterID))
            {
                unknownFilter.Add($"{src.Name} (filter {src.HitFilterID})");
                continue;
            }
            var part = (MSBE.Part.Collision)collisionTemplate.DeepCopy();
            CopyCommon(src, part, ds3Id, erId);
            part.EntityID = MapStates.EntityFor(states, MapStates.Kind.Collision, src.Name, part.EntityID);
            ApplyGroups(part.Unk1);
            if (part.Unk2 is { } unk2)
                for (int i = 0; i < unk2.DispGroups.Length; i++)
                    unk2.DispGroups[i] = 0xFFFFFFFF;
            part.HitFilterID = HitFilter(src.HitFilterID);
            if (part.HitFilterID != (MSBE.Part.Collision.HitFilterType)src.HitFilterID)
                remapped.Add(src.Name);
            // Online/region IDs from the colosseum would only confuse the game; Elden Ring treats 0/-1 as unset.
            part.PlayRegionID = -1;
            // DS3's area name for this ground ("High Wall of Lothric"), shown as a banner when the area changes and on
            // every load: the copy of DS3's name the map text step writes (MapText). Unnamed ground is filled below.
            part.LocationTextID = MapText.CollisionPlace(src.MapNameID);
            msb.Parts.Collisions.Add(part);
            AddModel(msb.Models.Collisions, src.ModelName, collisionModel, erId);
        }

        int placesFilled = MapText.FillCollisionPlaces(msb.Parts.Collisions);
        if (placesFilled > 0)
            notes.Add($"area names: {placesFilled} collisions with no DS3 name take the map's main one");

        if (unknownFilter.Count > 0)
            notes.Add($"hit filters: {unknownFilter.Count} DS3 collisions left out, their filter is one Elden Ring never uses and the layout "
                      + $"would not read back: {string.Join(", ", unknownFilter.Take(12))}{(unknownFilter.Count > 12 ? ", ..." : "")}");
        if (remapped.Count > 0)
            notes.Add($"hit filters: {remapped.Count} DS3 filter-{Ds3FloorCopyFilter} collisions written as normal floor ({(int)MSBE.Part.Collision.HitFilterType.Standard}): "
                      + $"{string.Join(", ", remapped.Take(12))}{(remapped.Count > 12 ? ", ..." : "")}");

        // Connect collisions load the neighbouring map when the player stands on them: the DS3 map they name moves to
        // its slot. One that names a map with no slot would load nothing, so it's left out.
        connectTemplate ??= host.Parts.ConnectCollisions.FirstOrDefault();
        int connects = 0, connectsSkipped = 0;
        foreach (var src in ds3.Parts.ConnectCollisions)
        {
            MapId? target = slots is null ? null : ConnectTarget(src.MapID, slots.Select(s => s.Ds3)) is { } ds3To
                ? slots.First(s => s.Ds3 == ds3To).Er : null;
            if (target is not { } to || connectTemplate is null || msb.Parts.Collisions.All(c => c.Name != src.CollisionName))
            {
                connectsSkipped++;
                continue;
            }
            var part = (MSBE.Part.ConnectCollision)connectTemplate.DeepCopy();
            CopyCommon(src, part, ds3Id, erId);
            ApplyGroups(part.Unk1);
            part.CollisionName = src.CollisionName;
            part.MapID = [(byte)to.Area, (byte)to.Block, (byte)to.Region, (byte)to.Index];
            msb.Parts.ConnectCollisions.Add(part);
            AddModel(msb.Models.Collisions, src.ModelName, collisionModel, erId);
            connects++;
        }
        if (ds3.Parts.ConnectCollisions.Count > 0)
            notes.Add($"connect collisions: {connects} ported, {connectsSkipped} left out (map not ported"
                      + (connectTemplate is null ? ", or no Elden Ring connect collision to copy" : "") + ")");

        // Player parts are spawn points (warps, respawns). The run's start point gets a fixed entity ID.
        var start = ChooseStart(ds3, ds3Id, fightAreas);
        foreach (var src in ds3.Parts.Players)
        {
            var part = (MSBE.Part.Player)playerTemplate.DeepCopy();
            CopyCommon(src, part, ds3Id, erId);
            ApplyGroups(part.Unk1);
            if (src == start)
            {
                part.Name = "c0000_9990";
                part.InstanceID = 9990;
                part.EntityID = (uint)StartEntityId(erId);
            }
            msb.Parts.Players.Add(part);
            AddModel(msb.Models.Players, "c0000", playerModel, erId);
        }
        if (start is null)
            notes.Add("DS3 map has no player start point; the run warp has nowhere to land");
        else
        {
            var guarded = ds3.Parts.Players.Where(p => Guarded(ds3, p)).Select(p => $"{p.Name} ({p.EntityID})").ToList();
            notes.Add($"start: {start.Name} (DS3 entity {start.EntityID}) at {start.Position.X:F0} {start.Position.Y:F0} {start.Position.Z:F0}"
                      + (guarded.Count > 0 ? $"; passed over with an enemy within {StartClearance:F0} m: {string.Join(", ", guarded)}" : "")
                      + (fightAreas is { Count: > 0 } ? $"; boss fight start areas kept clear: {string.Join(", ", fightAreas.Order())}" : "")
                      + (Guarded(ds3, start) ? "; every point has an enemy beside it" : ""));
        }

        notes.Add("draw groups: off; every piece is drawn from everywhere, nothing is culled");

        // Elden Ring's MSBs have one layer table entry list and reference models by index; SoulsFormats rebuilds
        // indices from names on write.
        return new Result(msb, msb.Parts.MapPieces.Count, msb.Parts.Collisions.Count, msb.Parts.Players.Count,
            StartEntityId(erId), notes);
    }

    /// <summary>
    /// The DS3 map a connect collision names, among <paramref name="maps"/>. Most DS3 maps write the full number
    /// (m30_01's [30, 0, 0, 0] for the High Wall), but Road of Sacrifices, the Cathedral and the Catacombs write only the
    /// area, the rest 255 ([31, 255, 255, 255] for the Undead Settlement; read from Devin's DS3 files 2026-11-20): 255
    /// means "that area's map", block 0 where the area has several. Up to the 1.0.52x build those connects found no
    /// map, so all 37 of them were left out and those three maps never loaded their neighbours. [255, 255, 255, 255]
    /// (two in m33) names no map.
    /// </summary>
    public static MapId? ConnectTarget(IReadOnlyList<byte> mapId, IEnumerable<MapId> maps)
    {
        if (mapId.Count < 2 || mapId[0] == 255)
            return null;
        var inArea = maps.Where(m => m.Area == mapId[0]).Distinct().OrderBy(m => m.Block).ToList();
        if (mapId[1] != 255)
            return inArea.Where(m => m.Block == mapId[1]).Select(m => (MapId?)m).FirstOrDefault();
        return inArea.Where(m => m.Block == 0).Select(m => (MapId?)m).FirstOrDefault()
               ?? (inArea.Count == 1 ? inArea[0] : null);
    }

    /// <summary>
    /// DS3's hit filter 24. Every DS3 map uses it for copies of its floors (m31: the 19 h00XX05 models, m40: the 7
    /// h00XX09), lying on the ordinary filter-8 floor where measured (same height or a few cm off); DS3 places none of its 175
    /// m31 / 100 m40 enemies on one. Elden Ring's filter 24 means something else (soulstruct and SoulsFormats call it
    /// unknown; Bloodborne's list, the nearest documented one, stops at 23). On 1.0.347 debug-spawned enemies fell
    /// through map 3 wherever such a copy lay level with or above the filter-8 floor (Soul of Cinder at m31
    /// 198.1,-198.3,-735.3, on h001500 + h001505 at y -198.03), and stood where the filter-8 floor was the top surface
    /// (the run start, h003400 3 cm above h001505), while the player stood on both. Measured with map-diag collision.
    /// </summary>
    public const byte Ds3FloorCopyFilter = 24;

    /// <summary>
    /// Whether Elden Ring's layout format names this hit filter. DS3 uses a few that Elden Ring never does (14 on one
    /// special h900001 collision in Irithyll, Road of Sacrifices, Cathedral and Grand Archives); written as they are,
    /// the layout no longer reads back, and from 1.0.5xx (#228) every step that reads the ported layouts again failed
    /// on them: bonfires (no site of grace anywhere: nothing to rest at, no fire), map effects and object effects.
    /// Such a collision is left out.
    /// </summary>
    public static bool ErKnowsFilter(byte ds3) =>
        ds3 == Ds3FloorCopyFilter || Enum.IsDefined(typeof(MSBE.Part.Collision.HitFilterType), ds3);

    /// <summary>
    /// The Elden Ring hit filter for a DS3 collision. Both games share 8 (normal), 9 (camera only), 11 (NPCs only),
    /// 13 (fall death camera) and 15 (kill plane) by soulstruct's lists (horkrux), so those and the other numbers
    /// pass through. DS3's floor copies (<see cref="Ds3FloorCopyFilter"/>) become normal floor, so a character that
    /// finds one under it stands on it.
    /// </summary>
    public static MSBE.Part.Collision.HitFilterType HitFilter(byte ds3) =>
        ds3 == Ds3FloorCopyFilter ? MSBE.Part.Collision.HitFilterType.Standard : (MSBE.Part.Collision.HitFilterType)ds3;

    public const string ReflectionOnly = "drawn only in water reflections", ShadowOnly = "shadow casters only",
        OffBaseLayer = "not in the map's base state";

    /// <summary>
    /// Why DS3 never draws a map piece in the ordinary view of the map as the port shows it, or null for scenery:
    /// <list type="bullet">
    /// <item>a reflection proxy (DrawOnlyReflectCam): a low detail double of a whole area with small textures,
    /// drawn only into water reflections (m40's m200000 and m200010 lie over the Cemetery and the Untended Graves);</item>
    /// <item>a shadow caster (IsShadowOnly): flat cards and boxes that only shape the light, such as leaf-cut
    /// cards that dapple a courtyard (none of Stormveil's 343 pieces has the flag, so it is not relied on);</item>
    /// <item>a piece that is off the map's base layer (MapStudioLayer bit 0: m40's Cemetery of Ash; bit 1 is the
    /// Untended Graves), when <paramref name="layerOk"/> says the bit means that in this map.</item>
    /// </list>
    /// </summary>
    public static string? HelperKind(MSB3.Part.MapPiece piece, bool layerOk = true) =>
        piece.DrawOnlyReflectCam ? ReflectionOnly
        : piece.IsShadowOnly ? ShadowOnly
        : layerOk && (piece.MapStudioLayer & 1) == 0 ? OffBaseLayer
        : null;

    /// <summary>
    /// A part that belongs to another state of the map than the one the game starts in: off layer bit 0, where
    /// <paramref name="layerOk"/> says the bit means that (<see cref="BaseLayerMeans"/>). DS3's m40 keeps the
    /// Untended Graves in the same file and at the same place as the Cemetery of Ash and Firelink Shrine: its Black
    /// Knights, Champion Gundyr and dark shrine are on layer bit 1 only, and DS3 shows one state at a time.
    /// </summary>
    public static bool OtherState(MSB3.Part part, bool layerOk) => layerOk && (part.MapStudioLayer & 1) == 0;

    /// <summary>
    /// A part none of the map's states the port shows has (<see cref="MapStates.Layers"/>: the layer bits of the
    /// ceremonies DS3's scripts switch the map to, else bit 0).
    /// </summary>
    public static bool OtherState(MSB3.Part part, uint layers) => MapStates.LeftOut(part.MapStudioLayer, layers);

    /// <summary><see cref="HelperKind(MSB3.Part.MapPiece, bool)"/> with the map's shown layers (<see cref="MapStates.Layers"/>).</summary>
    public static string? HelperKind(MSB3.Part.MapPiece piece, uint layers) =>
        piece.DrawOnlyReflectCam ? ReflectionOnly
        : piece.IsShadowOnly ? ShadowOnly
        : MapStates.LeftOut(piece.MapStudioLayer, layers) ? OffBaseLayer
        : null;

    /// <summary>
    /// True when layer bit 0 can be read as "in the map's base state": nearly every piece has it (all but 0 of
    /// m40's 4057). A map where a fifth of the pieces lack it uses the bits some other way.
    /// </summary>
    public static bool BaseLayerMeans(MSB3 ds3) =>
        ds3.Parts.MapPieces.Count(p => (p.MapStudioLayer & 1) == 0) * 5 <= ds3.Parts.MapPieces.Count;

    /// <summary>
    /// The DS3 player part the run starts at: one whose map-local entity number is 990-999 (arrival points), else
    /// one at a bonfire's respawn point, else the first with one of the map's entity IDs, else the first with any
    /// entity ID, else the first; in each case the first one no enemy stands beside. Some player
    /// parts are where DS3's scripts drop the player into a fight: m30's first one (3000974) is half a metre from the
    /// Dancer of the Boreal Valley, and starting there had the Dancer knock the player down on arrival (1.0.340 and
    /// 1.0.353). Such a point is used only when every point has someone beside it.
    /// <para>Among the quiet points, one at a bonfire's respawn point (a SpawnPoint region) comes before the map's
    /// other points, and a point with one of the map's own entity IDs before any other. DS3's maps begin with
    /// placeholder player parts numbered 1 and 2: Filianore's Rest's c0000_0000 (entity 1) sits at 0 500 0 with no
    /// floor under it, and as "the first with an entity ID" it was the run's start, so the map warp dropped the player
    /// to their death 11 s after arriving (1.0.894). The Ringed City (-500 0 -500), the Kiln (0 1500 0), Farron Keep
    /// and the Cathedral started at their entity 1 too. A respawn point is where DS3 itself stands the player.</para>
    /// </summary>
    /// <param name="fightAreas">
    /// DS3 region entity IDs a map script waits for the player to enter to begin a boss fight (<see cref="FightAreas"/>).
    /// A point inside one is passed over like a guarded one: the Dreg Heap's first point with an entity (5000970, by
    /// the boss-floor bonfire) sits inside the Demon Prince fight's start box 5002800, 29 m from the Demon in Pain, so
    /// every run arrival began the fight at once (1.0.851). DS3 itself only reaches that spot after the fight.
    /// </param>
    public static MSB3.Part.Player? ChooseStart(MSB3 ds3, MapId ds3Id, IReadOnlySet<int>? fightAreas = null)
    {
        var all = ds3.Parts.Players;
        var areas = fightAreas is null ? [] : ds3.Regions.GetEntries().Where(r => r.EntityID > 0 && fightAreas.Contains(r.EntityID)).ToList();
        var quiet = all.Where(p => !Guarded(ds3, p) && !areas.Any(r => Inside(r, p.Position))).ToList();
        bool Owned(MSB3.Part.Player p) => ds3Id.OwnsDs3Id(p.EntityID);
        bool Arrival(MSB3.Part.Player p) => Owned(p) && (p.EntityID - ds3Id.Ds3EntityBase) is >= 990 and < 1000;
        var respawns = ds3.Regions.SpawnPoints.Select(r => r.Position).ToList();
        bool AtRespawn(MSB3.Part.Player p) => Owned(p) && respawns.Any(r => Vector3.Distance(r, p.Position) <= RespawnReach);
        return quiet.FirstOrDefault(Arrival) ?? quiet.FirstOrDefault(AtRespawn) ?? quiet.FirstOrDefault(Owned)
            ?? all.FirstOrDefault(Arrival) ?? all.FirstOrDefault(AtRespawn) ?? all.FirstOrDefault(Owned)
            ?? quiet.FirstOrDefault(p => p.EntityID > 0) ?? all.FirstOrDefault(p => p.EntityID > 0)
            ?? quiet.FirstOrDefault() ?? all.FirstOrDefault();
    }

    /// <summary>How far a player part may stand from a bonfire respawn point to count as being at it.</summary>
    public const float RespawnReach = 1.5f;

    /// <summary>
    /// The DS3 regions a map script waits for the player to enter to begin a boss fight: every literal region of an
    /// "IF In/outside Area" (3[03]) on the player (10000) in an event that shows a boss health bar (2003[11]), and the
    /// arena and first-encounter areas of each call of the shared boss fight event 20005800 (<see cref="BossArenas"/>).
    /// DS3 EMEDF (DarkScript3 ds3-common.emedf.json): 3[03] (s8 group, u8 state, s32 entity, s32 region, s32 count),
    /// 2003[11] Display Boss Health Bar.
    /// </summary>
    public static HashSet<int> FightAreas(EMEVD mapScript)
    {
        var areas = new HashSet<int>();
        foreach (var e in mapScript.Events)
        {
            bool bossBar = e.Instructions.Any(i => i.Bank == 2003 && i.ID == 11);
            foreach (var i in e.Instructions)
            {
                if (bossBar && i.Bank == 3 && i.ID == 3 && i.ArgData.Length >= 12 && BitConverter.ToInt32(i.ArgData, 4) == 10000
                    && BitConverter.ToInt32(i.ArgData, 8) is > 0 and var region)
                    areas.Add(region);
                if (i.Bank == 2000 && i.ID == 6 && i.ArgData.Length >= 32 && BitConverter.ToInt32(i.ArgData, 0) == BossArenas.Ds3BossFight)
                    foreach (int k in new[] { 3, 7 })
                        if (BitConverter.ToInt32(i.ArgData, k * 4) is > 0 and var area)
                            areas.Add(area);
            }
        }
        return areas;
    }

    /// <summary>
    /// Whether a point lies in a region's shape: boxes and cylinders stand on their position (DS3's MSB places them by
    /// the bottom centre) and turn about Y; spheres are centred on it. Other shapes hold no point.
    /// </summary>
    public static bool Inside(MSB3.Region r, Vector3 point)
    {
        var d = point - r.Position;
        float yaw = -r.Rotation.Y * MathF.PI / 180f;
        float lx = d.X * MathF.Cos(yaw) - d.Z * MathF.Sin(yaw), lz = d.X * MathF.Sin(yaw) + d.Z * MathF.Cos(yaw);
        return r.Shape switch
        {
            MSB.Shape.Box b => Math.Abs(lx) <= b.Width / 2 && Math.Abs(lz) <= b.Depth / 2 && d.Y >= 0 && d.Y <= b.Height,
            MSB.Shape.Cylinder c => d.X * d.X + d.Z * d.Z <= c.Radius * c.Radius && d.Y >= 0 && d.Y <= c.Height,
            MSB.Shape.Sphere sp => d.LengthSquared() <= sp.Radius * sp.Radius,
            _ => false,
        };
    }

    /// <summary>How close an enemy may stand to a start point.</summary>
    public const float StartClearance = 10f;

    /// <summary>
    /// Whether an enemy of the map's starting state stands within <see cref="StartClearance"/> of this player part.
    /// People (c0000 and anyone with a talk script) and DS3's invisible dummy (c1000) don't count.
    /// </summary>
    public static bool Guarded(MSB3 ds3, MSB3.Part.Player p)
    {
        var layerOk = BaseLayerMeans(ds3);
        return ds3.Parts.Enemies.Any(e => !OtherState(e, layerOk) && e.TalkID <= 0
            && !e.ModelName.StartsWith("c0000", StringComparison.OrdinalIgnoreCase) && !e.ModelName.StartsWith("c1000", StringComparison.OrdinalIgnoreCase)
            && Vector3.Distance(e.Position, p.Position) < StartClearance);
    }

    internal static void CopyCommon(MSB3.Part src, MSBE.Part part, MapId ds3Id, MapId erId)
    {
        part.Name = src.Name;
        part.InstanceID = InstanceOf(src.Name);
        part.ModelName = src.ModelName;
        part.Position = src.Position;
        part.Rotation = src.Rotation;
        part.Scale = src.Scale == Vector3.Zero ? Vector3.One : src.Scale;
        // DS3's light set for map pieces and objects, Elden Ring's for floors (MapLightSets.Carry).
        MapLightSets.Carry(src, part);
        part.EntityID = src.EntityID > 0 ? (uint)ds3Id.MoveEntity(src.EntityID, erId) : 0;
        part.EntityGroupIDs = new uint[part.EntityGroupIDs?.Length ?? 8];
        for (int i = 0; i < Math.Min(part.EntityGroupIDs.Length, src.EntityGroups.Length); i++)
            part.EntityGroupIDs[i] = src.EntityGroups[i] > 0 ? (uint)ds3Id.MoveEntity(src.EntityGroups[i], erId) : 0;
    }

    /// <summary>
    /// The draw flags of an ordinary Elden Ring map piece (314 of Stormveil's 343): drawn by the main camera and
    /// receiving shadows. The colosseums' only map piece, the template every ported piece was copied from, is a
    /// reflection proxy (DrawOnlyReflectCam), which left every DS3 map invisible (2026-11-09 playtest).
    /// </summary>
    internal static void DrawNormally(MSBE.Part part, short drawParamId = MapDrawParams.VanillaRow)
    {
        // Every vanilla map piece names a PartsDrawParam row (draw distance, LOD distances); the proxy names none.
        part.isUsePartsDrawParamID = 1;
        part.PartsDrawParamID = drawParamId;
        part.DrawOnlyReflectCam = false;
        part.DrawByReflectCam = false;
        part.IsShadowOnly = false;
        part.IsShadowDest = true;
        part.EnableOnAboveShadow = 0;
        part.IsCascade3ShadowSrc = 0;
    }

    // "m000100_0003" -> 3
    private static int InstanceOf(string name)
    {
        var underscore = name.LastIndexOf('_');
        return underscore >= 0 && int.TryParse(name[(underscore + 1)..], out var n) ? n : 0;
    }

    /// <summary>
    /// Map pieces and objects: no group masks, as every part the colosseums draw (483 assets) and JortPob's map pieces
    /// have them, which Elden Ring draws from everywhere. (DS3's own culling groups hid the wrong things in game in
    /// 1.0.414-1.0.417.)
    /// </summary>
    internal static void ApplyPieceGroups(MSBE.Part.UnkStruct1? unk1) => MapDrawGroups.Clear(unk1);

    /// <summary>Collisions, enemies and player points: every group on (drawn from everywhere, showing everything).</summary>
    internal static void ApplyGroups(MSBE.Part.UnkStruct1? unk1) => MapDrawGroups.SetAll(unk1);

    internal static void AddModel<T>(List<T> models, string name, T? template, MapId erId) where T : MSBE.Model, new()
    {
        if (models.Any(m => m.Name == name))
            return;
        var model = template is null ? new T() : (T)template.DeepCopy();
        model.Name = name;
        model.SibPath = template is null ? "" : SibPathFor(template.SibPath, template.Name, name, erId);
        models.Add(model);
    }

    /// <summary>The host model's SIB path with the model name (and map) swapped for the new model's.</summary>
    private static string SibPathFor(string templatePath, string templateName, string name, MapId erId)
    {
        if (string.IsNullOrEmpty(templatePath))
            return "";
        var path = templatePath.Replace(templateName, name, StringComparison.OrdinalIgnoreCase);
        return System.Text.RegularExpressions.Regex.Replace(path, @"m\d\d_\d\d_\d\d_\d\d", erId.ToString());
    }

    private static MSBE.Part.MapPiece NewMapPiece() => new();
    private static MSBE.Part.Collision NewCollision() => new();
    private static MSBE.Part.Player NewPlayer() => new();
}
