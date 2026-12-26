using System.Numerics;
using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Ports DS3's map objects (obj/oNNNNNN.objbnd: statues, candles, crates, doors, ladders, corpses, the bonfire's
/// sword) into Elden Ring assets and places them where DS3's map files have them, with DS3's entity IDs moved to the
/// slot so the converted event scripts find them.
///
/// Elden Ring replaced DS3's objects with "assets". How one is built is taken from JortPob (infernoplus), the
/// Morrowind port, which makes thousands of them (Common/Bind.cs BindAsset, Common/MakePart.cs Asset,
/// Paramanager.cs GenerateAssetRows):
/// <list type="bullet">
/// <item>the model: asset/aeg/aegGGG/aegGGG_NNN.geombnd.dcx, a BND4 (07D7R6) holding the FLVER under file ID 200 as
/// N:\GR\data\INTERROOT_win64\asset\aeg\aegGGG\aegGGG_NNN\sib\aegGGG_NNN.flver;</item>
/// <item>its collision, when it has one: aegGGG_NNN_l.geomhkxbnd.dcx holding ...\hkx_L\AEGGGG_NNN_L.hkx under file
/// ID 300, in the same format as map collision (JortPob makes both with one converter);</item>
/// <item>a row GGGNNN in AssetEnvironmentGeometryParam, a copy of row 7077 (a stone ruin) with its draw distance
/// row, hitCreateType 0 (low collision only) and behaviorType 1 with collision, 0 without (ladders always 0, as all of Elden Ring's);</item>
/// <item>the map part: a new asset part with the settings of JortPob's generic asset (taken from AEG007_077).</item>
/// </list>
/// The model itself is converted like a map piece (<see cref="MapModelPort.ConvertObject"/>): the same cloned
/// materials, with the object's own textures (inside its objbnd) added to the map texture binder.
///
/// Every DS3 object model used by a map that has a slot gets a number, in name order, so each PC gives the same
/// model the same asset ID: aeg{first free group from 920}_{000-999}.
///
/// Every object is drawn. Objects that never move or break get their collision as it is. Objects that move (an
/// animation binder in the objbnd: doors, gates, lifts, levers, chests) get their animations and moving collision
/// (<see cref="ObjectAnims"/>), their meshes stay on their nodes (<see cref="MapModelPort.KeepNodes"/>), and the
/// DS3 map's ObjAct events (open this door, pull this lever) are placed with DS3's ObjActParam rows, moved to
/// <see cref="ObjActBase"/> + the DS3 ID (<see cref="AddObjActRows"/>). Lifts need nothing more: DS3's scripts drive
/// them ("Force Animation Playback" on the lift's entity, converted by <see cref="EventPort"/>), and their asset rows
/// say they carry the player (isMoveObj, from DS3's ObjectParam). Objects that break (hit points) still have no
/// collision, so none of them can block the way.
/// </summary>
public sealed class ObjectPort
{
    /// <summary>Full: objects get their collision. NoCollision: DS3's ObjectParam couldn't be read, so none does.</summary>
    public enum Method { Full, NoCollision }

    /// <summary>
    /// Ported ObjActParam rows are DS3's at this base + the DS3 ID: Elden Ring already has 49 of DS3's 118 IDs (its own
    /// door 219000 among its 198 rows, which run 0-9,999,992), and nothing between 70,000,000 and 75,000,000.
    /// </summary>
    public const int ObjActBase = 70_000_000;

    /// <summary>The Elden Ring ObjActParam row of a DS3 one (0 and less stay: "none").</summary>
    public static long ObjActRow(long ds3Id) => ds3Id > 0 && ds3Id < 5_000_000 ? ObjActBase + ds3Id : ds3Id;

    /// <summary>Elden Ring's one-way door row (219000), the template the ported rows start from.</summary>
    public const int ObjActTemplateRow = 219000;

    /// <summary>
    /// Ported ObjAct events carry DS3's flag until the event scripts are converted (the flag numbers are given out
    /// there, <see cref="RemapObjActFlags"/>); their names start with this until then, and with "[DS3] " after.
    /// </summary>
    public const string PendingFlag = "[DS3 flag] ";

    /// <summary>The first asset group tried for ported objects; Elden Ring's own stop well below, JortPob uses 900-911.</summary>
    public const int FirstGroupWanted = 920;
    public const string ManifestFile = "darksign_object_files.txt";
    public const string TableFile = "darksign_objects.tsv";
    public const string ReportFile = "object-port.tsv";
    /// <summary>JortPob's template row, a stone ruin at the Church of Elleh.</summary>
    public const int TemplateRow = 7077;
    /// <summary>Hit points and defence of Elden Ring's own illusory walls: more than the one blow their script waits for takes.</summary>
    public const short StruckHp = 9999;
    public const ushort StruckDefense = 1;

    /// <summary>Ported materials are named DKS_{map}_{hash}; objects are shared by every map, so theirs carry no map.</summary>
    public static readonly MapId MaterialId = new(0, 0, 0, 0);

    /// <summary>One DS3 object model and the Elden Ring asset it becomes.</summary>
    public sealed class Asset
    {
        public required string Ds3Model { get; init; }
        /// <summary>A posed copy of the model (<see cref="ObjectPoses"/>): the DS3 animation baked into it; -1 for the plain model.</summary>
        public int Pose { get; init; } = -1;
        /// <summary>How DS3's maps show it (<see cref="MapObjectViews"/>); null takes the High Wall's brightness and no fog of its own.</summary>
        public MapObjectViews.View? View { get; init; }
        /// <summary>A second asset of the model, drawn in the fog row DS3 gives it as one map's far scenery.</summary>
        public bool Far => View?.Fog is not null;
        /// <summary>A far scenery asset that wasn't needed: too near, or its row looks like the map's. Its parts take the plain one.</summary>
        public bool Spare;
        public required int Index { get; init; }
        public required string Name { get; init; }          // "AEG920_001"
        public string Group => Name[..6];                   // "AEG920"
        public int Row => int.Parse(Name[3..6]) * 1000 + int.Parse(Name[7..10]);

        public bool Tried, Converted;
        /// <summary>Only DS3's cutscenes use it (an object no map places, or a map piece a cutscene animates).</summary>
        public bool CutsceneOnly { get; init; }
        /// <summary>A map piece that copies a neighbour map, placed as an asset that hides while the neighbour is loaded (<see cref="MapNeighbourCopies"/>).</summary>
        public bool NeighbourCopy { get; set; }
        /// <summary>DS3's cutscenes move it by its bones (<see cref="CutsceneCast.BonedModels"/>): it keeps its nodes and
        /// gets a skeleton even when it doesn't move in play.</summary>
        public bool CutsceneBones;
        /// <summary>It has nodes and a skeleton for the cutscenes only: no animation, collision and ObjActs of a still object.</summary>
        public bool CutscenePosed;
        public string? Failure;
        public bool Collision;
        public string CollisionNote = "";
        public int Meshes, Dummies, Placed;
        public float Radius;
        /// <summary>A sky (<see cref="MapSkyDraw.IsDome"/>): Archdragon Peak's, Gael's, the eclipse.</summary>
        public bool Dome;
        /// <summary>No map shows it from the start, only in a later state (<see cref="MapStates"/>): the eclipse's sky.</summary>
        public bool OtherState;
        /// <summary>A sky whose see-through layers stand in an asset of their own (<see cref="MapSkyLayers"/>).</summary>
        public bool LayersApart;
        /// <summary>The sky whose see-through layers this asset is (<see cref="ConvertSkyLayers"/>); null for every other asset.</summary>
        public Asset? LayersOf { get; init; }
        /// <summary>The PartsDrawParam row it is drawn with.</summary>
        public short DrawRow => LayersOf is { } sky ? MapSkyDraw.LayerRowFor(sky.DrawRow) : !Dome ? DrawRowFor(Invisible ? Math.Max(Radius, InvisibleRadius) : Radius) : OtherState ? MapSkyDraw.OtherStateRow : MapSkyDraw.RowFor(Radius);
        public bool Animated, Breakable, Ladder, ObjActTarget;
        /// <summary>
        /// It breaks in Elden Ring as in DS3 (<see cref="Breaks"/>): DS3's hit points and defence in its row, its
        /// collision, and its broken pieces (DS3's oNNNNNN_1 model and collision) as the asset's _1 files.
        /// </summary>
        public bool Breaks;
        public int Hp = -1, Defense;
        public bool BreakByPlayerCollide;
        /// <summary>
        /// DS3 breaks it by an animation (ObjectParam isAnimBreak) that one of its scripts plays: the illusory walls'
        /// fade, the fall of the floor under the Greatwood. The script does the rest (it turns the object off, or on
        /// before the fall), so it moves here like a door: solid until then, gone or fallen after.
        /// </summary>
        public bool BrokenByScript;
        /// <summary>A DS3 script waits for it to be struck (<see cref="ScriptStruckModels"/>): it can take a blow.</summary>
        public bool Struck;
        /// <summary>Its broken pieces: how many piece nodes the _1 model has, whether they have collision, and what became of them.</summary>
        public int Pieces, PieceBodies;
        public string BreakNote = "";
        /// <summary>DS3 drew none of its meshes in a way Elden Ring has a material for (a bridge's rope anchor): only its collision is placed.</summary>
        public bool Invisible;
        /// <summary>One with nothing to draw has no size to choose a distance by; what hangs on it (an item's glow) is seen from as far as an object this big (m).</summary>
        private const float InvisibleRadius = 10;
        /// <summary>It moves in Elden Ring: animations, nodes and moving collision were ported.</summary>
        public bool Moving;
        /// <summary>DS3's ObjectParam marks it as something the player rides (a lift).</summary>
        public bool MoveObj;
        public string MovingNote = "";
        public int Animations, MovingBodies;
        /// <summary>Its sound bank's number (aegGGG_NNN = GGGNNN, <see cref="ObjectSounds"/>), and its sounds: DS3 ID -> new g ID.</summary>
        public int SoundBank = -1;
        public IReadOnlyDictionary<int, int> Sounds = new Dictionary<int, int>();
        /// <summary>The bank was written (the row names it only then), and what became of it.</summary>
        public bool SoundBankWritten;
        /// <summary>
        /// The sound of its breaking (the row's soundBreakSEId, a g sound in its bank), from DS3's event named after
        /// the object alone (<see cref="ObjectSounds.BreakSound"/>); -1 when DS3 has none or its bank wasn't written.
        /// </summary>
        public int BreakSound = -1;
        public string SoundNote = "";
        public string Contents = "";
        public List<string> Textures = [];
        /// <summary>A DS3 fog wall: placed as Elden Ring's own fog asset (<see cref="FogWalls"/>), nothing of ours written.</summary>
        public FogWalls.Match? Fog;
        /// <summary>The model its parts are placed with: ours, or Elden Ring's fog asset for a fog wall.</summary>
        public string PlacedModel => Fog?.Fog.Model ?? Name;
        public int PlacedRow => Fog?.Fog.Row ?? Row;
    }

    private readonly PorterContext _ctx;
    private readonly GameArchives _ds3, _er;
    private readonly MapModelPort _models;
    private readonly Method _method;
    private readonly PARAM? _objectParam;
    private readonly ErCollisionTemplate? _collisionTemplate;
    private readonly Dictionary<string, Asset> _assets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _objActTargets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string From, TPF.Texture Texture)> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _written = [];
    private readonly BND4 _binderTemplate;
    private readonly DCX.CompressionInfo _compression;
    private readonly Binder.FileFlags _fileFlags;

    /// <summary>Object models DS3's map scripts register as ladders (<see cref="LadderModels"/>).</summary>
    public IReadOnlySet<string> ScriptLadders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Object models whose parts a DS3 script animates (<see cref="ScriptAnimatedModels"/>).</summary>
    public IReadOnlySet<string> ScriptAnimated { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Object models a DS3 script waits to be struck (<see cref="ScriptStruckModels"/>).</summary>
    public IReadOnlySet<string> ScriptStruck { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>The poses DS3's map scripts ask of posed objects, by DS3 map (<see cref="Maps.ScriptPoses"/>).</summary>
    private readonly Dictionary<MapId, ScriptPoses.Plan> _scriptPoses = new();
    public ScriptPoses.Plan ScriptPosesOf(MapId ds3) => _scriptPoses.GetValueOrDefault(ds3) ?? ScriptPoses.Plan.Empty;

    /// <summary>DS3's ObjActParam, for the rows ported ObjActs name (null: no ObjAct rows, so no ObjActs).</summary>
    public PARAM? Ds3ObjActParam { get; init; }
    private ObjectAnims.Template? _animTemplate;
    private bool _animTemplateTried, _effectsTried;
    /// <summary>DS3 effect -> converted effect (MapSfx's table), for the effect events of the animations.</summary>
    private IReadOnlyDictionary<int, int>? _effects;

    public MapModelPort Models => _models;
    public IReadOnlyCollection<Asset> Assets => _assets.Values;
    public int FirstGroup { get; }
    /// <summary>The asset index the layers of the sky with index 0 would have (<see cref="ConvertSkyLayers"/>).</summary>
    private int FirstLayersIndex { get; }
    /// <summary>The first sound group the objects' banks are named in (<see cref="ObjectSounds.SoundGroup"/>).</summary>
    public int FirstSoundGroup { get; }
    public List<string> Notes { get; } = [];

    /// <param name="models">A fresh model port with the run's material templates; objects get their own materials.</param>
    /// <param name="ds3Maps">Every DS3 map file of a map that has a slot (not only the ones being ported now), so
    /// asset numbers don't depend on which maps a run rebuilds.</param>
    /// <param name="views">The same maps with their DS3 draw params, for what of an object's look belongs to its map.</param>
    public ObjectPort(PorterContext ctx, GameArchives ds3, GameArchives er, MapModelPort models, Method method,
        IEnumerable<MSB3> ds3Maps, PARAM? ds3ObjectParam, ErCollisionTemplate? collisionTemplate,
        IReadOnlyList<(MapId Ds3, MSB3 Msb, EMEVD Script)>? scripts = null, EMEVD? ds3Common = null,
        IReadOnlyList<MapObjectViews.Map>? views = null)
    {
        _ctx = ctx;
        _ds3 = ds3;
        _er = er;
        _models = models;
        _method = method;
        _objectParam = ds3ObjectParam;
        _collisionTemplate = collisionTemplate;

        var maps = ds3Maps.ToList();
        foreach (var msb in maps)
            foreach (var act in msb.Events.ObjActs)
                if (msb.Parts.Objects.FirstOrDefault(o => o.Name == act.ObjActPartName) is { } target)
                    _objActTargets.Add(target.ModelName);
        var names = Plan(maps.SelectMany(m => m.Parts.Objects).Select(o => o.ModelName));
        // Posed copies (corpses, ObjectPoses) after the plain models, so the plain models keep their numbers.
        var poses = PlanPoses(maps.SelectMany(m => m.Parts.Objects));
        // Scripted ladders and the poses scripts ask of posed objects (the cut bridges).
        ScriptLadders = LadderModels((scripts ?? []).Select(s => (s.Msb, s.Script)));
        ScriptAnimated = ScriptAnimatedModels((scripts ?? []).Select(s => (s.Msb, s.Script)), ds3Common);
        ScriptStruck = ScriptStruckModels((scripts ?? []).Select(s => (s.Msb, s.Script)), ds3Common);
        foreach (var (id, msb, script) in scripts ?? [])
            _scriptPoses[id] = ScriptPoses.Make(msb, script, id);
        poses = poses.Concat(_scriptPoses.Values.SelectMany(p => p.Copies).Select(c => (c.Model, Pose: c.Anim))).Distinct()
            .OrderBy(p => p.Model, StringComparer.Ordinal).ThenBy(p => p.Pose).ToList();
        // Models only DS3's cutscenes use (objects and map pieces, CutsceneCast.CastModels) after those, so every
        // placed model keeps its number; built by ConvertCutsceneModels for the cutscene port to cast.
        var placed = names.Select(n => n.Model).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cutsceneOnly = CutsceneCast.CastModels(ds3, MapSlots.All.Where(s => !s.Probe).Select(s => s.Ds3), Notes).Where(m => !placed.Contains(m)).ToList();
        // Far scenery in a fog row of its own, a second asset per map that has one, after all others for the same reason.
        var plain = MapObjectViews.Plain(views ?? []);
        var far = MapObjectViews.Far(views ?? []);
        if (views is not null)
            Notes.Add(MapObjectViews.Summary(plain.Values));
        int total = names.Count + poses.Count + cutsceneOnly.Count + far.Count;
        int groups = (total + 999) / 1000;
        // Room for a layers asset per asset (ConvertSkyLayers), numbered by its sky so that a run that ports a few maps
        // gives the numbers a full build does; the group between is the neighbour copies' (ConvertNeighbourCopies).
        FirstGroup = FreeGroup(er.Entries.Select(e => e.Path), 2 * groups + 1);
        FirstLayersIndex = 1000 * (groups + 1);
        FirstSoundGroup = ObjectSounds.FirstGroupWanted;
        try
        {
            var index = er.Contains(SoundIndex.ArchivePath) ? SoundIndex.Read(er.Read(SoundIndex.ArchivePath)) : null;
            FirstSoundGroup = ObjectSounds.SoundGroup(index is null ? null : index.HasBank, groups);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Notes.Add($"object sounds: the game's sound index is unreadable ({ex.Message}); banks named from group {FirstSoundGroup}");
        }
        foreach (var (model, index) in names)
            _assets[model] = new Asset { Ds3Model = model, Index = index, Name = AssetName(FirstGroup, index), View = plain.GetValueOrDefault(model) };
        for (int i = 0; i < poses.Count; i++)
        {
            int index = names.Count + i;
            _assets[ObjectPoses.Key(poses[i].Model, poses[i].Pose)] = new Asset
            {
                Ds3Model = poses[i].Model, Pose = poses[i].Pose, Index = index, Name = AssetName(FirstGroup, index), View = plain.GetValueOrDefault(poses[i].Model),
            };
        }
        for (int i = 0; i < cutsceneOnly.Count; i++)
        {
            int index = names.Count + poses.Count + i;
            _assets[cutsceneOnly[i]] = new Asset { Ds3Model = cutsceneOnly[i], Index = index, Name = AssetName(FirstGroup, index), CutsceneOnly = true };
        }
        for (int i = 0; i < far.Count; i++)
        {
            int index = names.Count + poses.Count + cutsceneOnly.Count + i;
            _assets[MapObjectViews.Key(far[i].Model, far[i].Map)] = new Asset { Ds3Model = far[i].Model, Index = index, Name = AssetName(FirstGroup, index), View = far[i].View };
        }

        var later = LaterStateModels((views ?? []).Select(v => (v.Id, v.Msb)));
        foreach (var asset in _assets.Values.Where(a => !a.CutsceneOnly))
            asset.OtherState = later.Contains(asset.Ds3Model);

        // Models DS3's cutscenes move by their bones keep their nodes and get a skeleton, moving in play or not.
        foreach (var model in CutsceneCast.BonedModels(ds3, MapSlots.All.Where(s => !s.Probe).Select(s => s.Ds3), Notes))
            if (_assets.TryGetValue(model, out var boned))
                boned.CutsceneBones = true;

        // The binder settings and the FLVER entry's flags come from a vanilla asset when the game has it.
        _binderTemplate = new BND4 { Version = "07D7R6" };
        _compression = MapTextures.EntryCompression;
        _fileFlags = Binder.FileFlags.Flag1;
        try
        {
            if (er.Contains(MapPorter.TemplateAsset))
            {
                var (bytes, compression) = er.ReadWithCompression(MapPorter.TemplateAsset);
                _binderTemplate = BND4.Read(bytes);
                _compression = compression;
                if (_binderTemplate.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) is { } flver)
                    _fileFlags = flver.Flags;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Notes.Add($"vanilla asset {ItemText.Leaf(MapPorter.TemplateAsset)} unreadable ({ex.Message}); binder defaults used");
        }
    }

    /// <summary>A port that only knows these assets: for <see cref="AddRows"/> in the offline checks.</summary>
    public static ObjectPort ForRows(IEnumerable<Asset> assets) => new(assets);

    private ObjectPort(IEnumerable<Asset> assets)
    {
        _ctx = null!;
        _ds3 = null!;
        _er = null!;
        _models = null!;
        _binderTemplate = new BND4();
        _compression = MapTextures.EntryCompression;
        foreach (var asset in assets)
            _assets[asset.Ds3Model] = asset;
        FirstGroup = FirstGroupWanted;
    }

    /// <summary>The object models no map shows from the start, only in a later state of it (<see cref="MapStates.ShownFirst"/>).</summary>
    public static HashSet<string> LaterStateModels(IEnumerable<(MapId Ds3, MSB3 Msb)> maps) =>
        maps.SelectMany(m => m.Msb.Parts.Objects.Select(o => (o.ModelName, First: MapStates.ShownFirst(m.Ds3, o.MapStudioLayer))))
            .GroupBy(o => o.ModelName, StringComparer.OrdinalIgnoreCase).Where(g => g.All(o => !o.First)).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The object models DS3's map scripts register as ladders: the object part (or entity group) named by a
    /// "Register Ladder" line (2009[00]: flag, flag, object entity) whose entity is written in the line. Lines that
    /// take the entity from their event's parameters are not followed (DS3 has none for ladders).
    /// </summary>
    public static HashSet<string> LadderModels(IEnumerable<(MSB3 Msb, EMEVD Script)> maps)
    {
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (msb, script) in maps)
        {
            var entities = new HashSet<int>();
            foreach (var e in script.Events)
                for (int i = 0; i < e.Instructions.Count; i++)
                {
                    var ins = e.Instructions[i];
                    if (ins.Bank == 2009 && ins.ID == 0 && ins.ArgData.Length >= 12
                        && !e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte == 8)
                        && BitConverter.ToInt32(ins.ArgData, 8) is var entity and > 0)
                        entities.Add(entity);
                }
            foreach (var part in msb.Parts.Objects)
                if (!string.IsNullOrWhiteSpace(part.ModelName) && (entities.Contains(part.EntityID) || part.EntityGroups.Any(g => g > 0 && entities.Contains(g))))
                    models.Add(part.ModelName.ToLowerInvariant());
        }
        return models;
    }

    /// <summary>
    /// The object models whose parts a DS3 script plays an animation on ("Force Animation Playback" 2003[18] or
    /// "Reproduce Object Animation" 2005[07]): written in a map script's line, or passed to a common event whose line
    /// takes its entity from that parameter. DS3's kick-down ladders are the second kind: m30 and the rest pass each
    /// ladder to common_func 20005640, which waits for the kick prompt (action button 9200), plays the player's kick
    /// 60210 and the ladder's drop (animation 1, wait for it to end), then registers the ladder; on a reload it puts the
    /// ladder straight into its dropped pose (animation 2).
    /// </summary>
    public static HashSet<string> ScriptAnimatedModels(IEnumerable<(MSB3 Msb, EMEVD Script)> maps, EMEVD? common) =>
        ScriptNamedModels(maps, common, ScriptPoses.IsPoseLine, 0);

    /// <summary>
    /// The object models whose parts a DS3 script waits to be struck ("IF Damage Type", 3[23]: group, target, attacker,
    /// type): the illusory walls (common_func 20005650, which every one of them but Irithyll's is passed to). Elden
    /// Ring's own illusory walls run the same script line for line (common_func 90005525).
    /// </summary>
    public static HashSet<string> ScriptStruckModels(IEnumerable<(MSB3 Msb, EMEVD Script)> maps, EMEVD? common) =>
        ScriptNamedModels(maps, common, ins => ins.Bank == 3 && ins.ID == 23, 4);

    /// <summary>
    /// The object models whose parts (or entity groups) a script line of one kind names, <paramref name="at"/> bytes into
    /// the line: written in a map's line, or passed to the map's or the common event that holds it.
    /// </summary>
    private static HashSet<string> ScriptNamedModels(IEnumerable<(MSB3 Msb, EMEVD Script)> maps, EMEVD? common, Func<EMEVD.Instruction, bool> line, int at)
    {
        // event -> the parameter bytes its lines take the entity from
        Dictionary<long, HashSet<long>> Passed(EMEVD? script)
        {
            var passed = new Dictionary<long, HashSet<long>>();
            foreach (var e in script?.Events ?? [])
                for (int i = 0; i < e.Instructions.Count; i++)
                    if (line(e.Instructions[i]) && e.Parameters.FirstOrDefault(p => p.InstructionIndex == i && p.TargetStartByte == at) is { } param)
                    {
                        if (!passed.TryGetValue(e.ID, out var sources))
                            passed[e.ID] = sources = [];
                        sources.Add(param.SourceStartByte);
                    }
            return passed;
        }
        var inCommon = Passed(common);
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (msb, script) in maps)
        {
            var inMap = Passed(script);
            var entities = new HashSet<int>();
            foreach (var e in script.Events)
                for (int i = 0; i < e.Instructions.Count; i++)
                {
                    var ins = e.Instructions[i];
                    if (line(ins) && ins.ArgData.Length >= at + 4 && !e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte == at)
                        && BitConverter.ToInt32(ins.ArgData, at) is var entity and > 0)
                        entities.Add(entity);
                    // "Initialize Common Event" (2000[06]): event ID, then the parameters. "Initialize Event" (2000[00])
                    // has a slot number before the event ID.
                    if (ins.Bank != 2000 || ins.ID is not (0 or 6))
                        continue;
                    int id = ins.ID == 0 ? 4 : 0;
                    if (ins.ArgData.Length >= id + 4 && (id == 0 ? inCommon : inMap).TryGetValue(BitConverter.ToUInt32(ins.ArgData, id), out var sources))
                        foreach (int source in sources)
                            if (ins.ArgData.Length >= id + 4 + source + 4 && BitConverter.ToInt32(ins.ArgData, id + 4 + source) is var passed and > 0)
                                entities.Add(passed);
                }
            foreach (var part in msb.Parts.Objects)
                if (!string.IsNullOrWhiteSpace(part.ModelName) && (entities.Contains(part.EntityID) || part.EntityGroups.Any(g => g > 0 && entities.Contains(g))))
                    models.Add(part.ModelName.ToLowerInvariant());
        }
        return models;
    }

    /// <summary>Each distinct object model and its number, in name order.</summary>
    public static List<(string Model, int Index)> Plan(IEnumerable<string> models) =>
        models.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.ToLowerInvariant()).Distinct()
            .OrderBy(m => m, StringComparer.Ordinal).Select((m, i) => (m, i)).ToList();

    /// <summary>Each distinct (model, pose) DS3's object parts ask for (<see cref="ObjectPoses.PoseOf"/>), in order.</summary>
    public static List<(string Model, int Pose)> PlanPoses(IEnumerable<MSB3.Part.Object> parts) =>
        parts.Where(p => !string.IsNullOrWhiteSpace(p.ModelName) && ObjectPoses.PoseOf(p) >= 0)
            .Select(p => (Model: p.ModelName.ToLowerInvariant(), Pose: ObjectPoses.PoseOf(p))).Distinct()
            .OrderBy(p => p.Model, StringComparer.Ordinal).ThenBy(p => p.Pose).ToList();

    /// <summary>The asset a DS3 object part is placed as: its posed copy when it asks for a pose and that converted, the
    /// far scenery one of its map when there is one, else the plain model's.</summary>
    public static Asset? AssetFor(MSB3.Part.Object part, Func<string, Asset?> lookup, MapId? map = null)
    {
        int pose = ObjectPoses.PoseOf(part);
        var own = pose >= 0 ? lookup(ObjectPoses.Key(part.ModelName, pose)) : map is { } id ? lookup(MapObjectViews.Key(part.ModelName, id)) : null;
        return own is { Converted: true } ? own : lookup(part.ModelName);
    }

    public static string AssetName(int firstGroup, int index) => $"AEG{firstGroup + index / 1000:D3}_{index % 1000:D3}";

    /// <summary>
    /// The first run of <paramref name="count"/> asset groups from <see cref="FirstGroupWanted"/> up that Elden Ring
    /// has no file in (by the archive's file names). 920 when the names say nothing.
    /// </summary>
    public static int FreeGroup(IEnumerable<string?> archivePaths, int count)
    {
        count = Math.Max(1, count);
        var used = new HashSet<int>();
        foreach (var path in archivePaths)
        {
            if (path is null || !path.StartsWith("/asset/aeg/aeg", StringComparison.OrdinalIgnoreCase) || path.Length < 17)
                continue;
            if (int.TryParse(path.AsSpan(14, 3), out var group))
                used.Add(group);
        }
        for (int g = FirstGroupWanted; g + count <= 1000; g++)
            if (Enumerable.Range(g, count).All(x => !used.Contains(x)))
                return g;
        return FirstGroupWanted;
    }

    public sealed record Result(int Placed, int Models, int LeftOut, int WithCollision, IReadOnlyDictionary<string, string> PartNames,
        IReadOnlyList<string> Notes)
    {
        /// <summary>The object actions at objects that don't move (<see cref="StillObjActs"/>).</summary>
        public IReadOnlyList<StillObjActs.Act> StillActs { get; init; } = [];

        public string Summary => $"objects: {Placed} placed as assets ({Models} models, {WithCollision} parts with collision), {LeftOut} left out";
    }

    /// <summary>
    /// Converts the models this map's objects use (once per run) and adds an asset part for every DS3 object part.
    /// </summary>
    public Result Place(MSB3 ds3, MSBE msb, MapId ds3Id, MapId erId)
    {
        var partNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var notes = new List<string>();

        var wanted = ds3.Parts.Objects.Select(o => o.ModelName)
            .Concat(ds3.Parts.Objects.Where(o => ObjectPoses.PoseOf(o) >= 0).Select(o => ObjectPoses.Key(o.ModelName, ObjectPoses.PoseOf(o))))
            .Concat(ScriptPosesOf(ds3Id).Copies.Select(c => ObjectPoses.Key(c.Model, c.Anim)))
            .Concat(ds3.Parts.Objects.Select(o => MapObjectViews.Key(o.ModelName ?? "", ds3Id)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(m => _assets.GetValueOrDefault(m)).Where(a => a is not null && !a.Tried).Select(a => a!).ToList();
        ConvertAll(wanted);

        var result = PlaceParts(ds3, msb, ds3Id, erId, m => _assets.GetValueOrDefault(m), objActs: Ds3ObjActParam is not null, ScriptPosesOf(ds3Id));
        if (Ds3ObjActParam is null)
            return result with { Notes = [.. result.Notes, "no ObjActs placed: DS3's ObjActParam could not be read, so doors and levers can't be used"] };
        StillObjActs.Set(ds3Id, [.. result.StillActs.Select(a => StillObjActs.WithRow(a, Ds3ObjActParam))]);
        return result;
    }

    /// <summary>
    /// Builds the assets of the models only DS3's cutscenes use (<see cref="CutsceneCast.CastModels"/>): objects no
    /// map places and map pieces a cutscene animates. Run once after every map is placed, before
    /// <see cref="WriteReports"/> (whose table the cutscene port reads) and <see cref="WriteParams"/>.
    /// </summary>
    public string ConvertCutsceneModels()
    {
        var wanted = _assets.Values.Where(a => a.CutsceneOnly && !a.Tried).OrderBy(a => a.Index).ToList();
        if (wanted.Count == 0)
            return "cutscene models: none to build";
        ConvertAll(wanted);
        var failed = wanted.Where(a => !a.Converted).ToList();
        return $"cutscene models: {wanted.Count - failed.Count} of {wanted.Count} models only DS3's cutscenes use built as assets "
               + $"({wanted.Count(a => a.Converted && a.Ds3Model.StartsWith('o'))} objects, {wanted.Count(a => a.Converted && a.Ds3Model.StartsWith('m'))} map pieces)"
               + (failed.Count == 0 ? "" : $"; FAILED {failed.Count}: "
                   + string.Join("; ", failed.GroupBy(a => a.Failure ?? "?").OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Count()} x {g.Key} (e.g. {g.First().Ds3Model})")));
    }

    /// <summary>The key of the asset that holds the see-through layers of the sky with this key.</summary>
    public static string LayersKey(string sky) => sky + "~layers";

    /// <summary>
    /// Builds an asset for the see-through layers of every sky converted in this run that would draw over them
    /// (<see cref="MapSkyLayers"/>): the same DS3 object, converted again with only those layers left, its nodes and
    /// animation included, so the layers of a sky that turns turn with it. Run once after every map is placed, before
    /// <see cref="WriteReports"/> and <see cref="WriteParams"/>. Returns sky asset -> layers asset, for
    /// <see cref="MapSkyLayers.Place"/>, and a line for the port log.
    /// </summary>
    public (IReadOnlyDictionary<string, string> Layers, string Note) ConvertSkyLayers()
    {
        var wanted = new List<Asset>();
        foreach (var (key, sky) in _assets.Where(a => a.Value.LayersApart && a.Value.Converted).OrderBy(a => a.Value.Index).ToList())
        {
            int index = FirstLayersIndex + sky.Index;
            var layers = new Asset
            {
                Ds3Model = sky.Ds3Model, View = sky.View, Index = index, Name = AssetName(FirstGroup, index), LayersOf = sky,
                OtherState = sky.OtherState, CutsceneBones = sky.CutsceneBones,
            };
            _assets[LayersKey(key)] = layers;
            wanted.Add(layers);
        }
        if (wanted.Count == 0)
            return (new Dictionary<string, string>(), "object skies: none has see-through layers under a two-layer sky");
        ConvertAll(wanted);
        var made = wanted.Where(a => a.Converted).ToList();
        var failed = wanted.Where(a => !a.Converted).ToList();
        return (made.ToDictionary(a => a.LayersOf!.Name, a => a.Name),
            "object skies: see-through layers in an asset of their own for "
            + string.Join(", ", made.Select(a => $"{Label(a.LayersOf!)} ({a.LayersOf!.Name}, {a.LayersOf.Meshes} meshes; layers {a.Name}, {a.Meshes})"))
            + (failed.Count == 0 ? "" : $"; FAILED (their clouds are missing): {string.Join("; ", failed.Select(a => $"{Label(a.LayersOf!)}: {a.Failure}"))}"));
    }

    /// <summary>
    /// Leaves a sky's see-through layers to the asset they get of their own, or keeps only them in that asset
    /// (<see cref="MapSkyLayers.Part"/>); every other model stays as it is.
    /// </summary>
    private void PartSky(Asset asset, FLVER2 flver, BND4 bnd)
    {
        if (asset.LayersOf is not null)
        {
            if (!MapSkyLayers.Part(flver, _models.KindOf, layers: true))
                throw new InvalidDataException("the sky has no see-through layers to part");
        }
        else if (!asset.CutsceneOnly && IsDome(asset, flver, bnd))
            asset.LayersApart = MapSkyLayers.Part(flver, _models.KindOf, layers: false);
    }

    private void ConvertAll(List<Asset> wanted)
    {
        var moving = new System.Collections.Concurrent.ConcurrentBag<Asset>();
        Parallel.ForEach(wanted, Parallelism.Options, asset =>
        {
            asset.Tried = true;
            try
            {
                if (Convert(asset, movingPass: false))
                    asset.Converted = !asset.Spare;
                else
                    moving.Add(asset);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                asset.Failure = ex.Message;
            }
        });
        // Objects that move, one at a time: their animations go through HKLib under AnimPort's lock, while the
        // collision files above serialize without it (CollisionPort.LockFree), so the two must not overlap.
        foreach (var asset in moving.OrderBy(a => a.Index))
            try
            {
                Convert(asset, movingPass: true);
                asset.Converted = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                asset.Failure = ex.Message;
            }
    }

    /// <summary>
    /// The object parts DS3 never draws together with a twin: the same model at the same place, turn and size as
    /// another part, with draw groups that share no bit with it, so no collision shows both. The port draws assets
    /// from everywhere (<see cref="MsbPort.ApplyPieceGroups"/>), so both twins would be drawn into each other: Gael's
    /// arena has its night sky dome twice (o517010_9000, switched by the fight's script, and o517010_9100, no entity,
    /// shown from one far collision only), and the second lay over whichever dome the script had on, patches of one
    /// sky showing through the other (the "squares in the sky", 1.0.863). Of such twins the one more collisions show
    /// stays (then the one scripts can address, then the first).
    /// </summary>
    public static HashSet<string> ExclusiveTwins(MSB3 ds3, Func<MSB3.Part.Object, bool>? skip = null)
    {
        static bool Shares(uint[] a, uint[] b)
        {
            for (int w = 0; w < a.Length && w < b.Length; w++)
                if ((a[w] & b[w]) != 0)
                    return true;
            return false;
        }
        var collisions = ds3.Parts.Collisions.ToList();
        int Seen(MSB3.Part.Object o) => collisions.Count(c => Shares(o.DrawGroups, c.DispGroups));
        var result = new HashSet<string>(StringComparer.Ordinal);
        var groups = ds3.Parts.Objects
            .Where(o => !string.IsNullOrWhiteSpace(o.ModelName) && o.DrawGroups.Any(g => g != 0) && skip?.Invoke(o) != true)
            .GroupBy(o => (o.ModelName.ToLowerInvariant(), o.Position, o.Rotation, o.Scale));
        foreach (var group in groups)
        {
            var twins = group.Select((o, i) => (Part: o, Index: i, Seen: Seen(o)))
                .OrderByDescending(t => t.Seen).ThenByDescending(t => t.Part.EntityID > 0).ThenBy(t => t.Index).ToList();
            var kept = new List<MSB3.Part.Object>();
            foreach (var twin in twins)
            {
                // Twins that share a group are drawn together in DS3 too: both stay.
                if (kept.Count > 0 && kept.All(k => !Shares(k.DrawGroups, twin.Part.DrawGroups)))
                    result.Add(twin.Part.Name);
                else
                    kept.Add(twin.Part);
            }
        }
        return result;
    }

    /// <summary>
    /// Adds an asset part for every DS3 object part whose model <paramref name="lookup"/> has converted, and an ObjAct
    /// event for every DS3 ObjAct whose object moves (<paramref name="objActs"/>: off for the offline checks of parts).
    /// </summary>
    public static Result PlaceParts(MSB3 ds3, MSBE msb, MapId ds3Id, MapId erId, Func<string, Asset?> lookup, bool objActs = true,
        ScriptPoses.Plan? scriptPoses = null)
    {
        var placedAssets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        var partNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var notes = new List<string>();
        var names = msb.Parts.GetEntries().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextInstance = new Dictionary<string, int>();
        int placed = 0, leftOut = 0, withCollision = 0, otherState = 0, startAnims = 0;
        var failures = new Dictionary<string, int>();
        // Every state of the map DS3's scripts switch it to (MapStates); the parts that switch carry an entity ID.
        var layers = MapStates.Layers(ds3, ds3Id);
        var states = MapStates.Plan(ds3, ds3Id, erId);
        var twins = ExclusiveTwins(ds3, o => MsbPort.OtherState(o, layers));
        int twinsLeftOut = 0;
        foreach (var src in ds3.Parts.Objects)
        {
            if (MsbPort.OtherState(src, layers))
            {
                otherState++;
                continue;
            }
            if (twins.Contains(src.Name))
            {
                twinsLeftOut++;
                continue;
            }
            var asset = AssetFor(src, lookup, ds3Id);
            if (asset is null || !asset.Converted)
            {
                leftOut++;
                var why = asset?.Failure ?? "no asset number";
                failures[why] = failures.GetValueOrDefault(why) + 1;
                continue;
            }
            var part = NewPart();
            MsbPort.CopyCommon(src, part, ds3Id, erId);
            part.EntityID = MapStates.EntityFor(states, MapStates.Kind.Asset, src.Name, part.EntityID);
            MsbPort.ApplyPieceGroups(part.Unk1);
            var model = asset.PlacedModel;
            var instance = nextInstance.GetValueOrDefault(model, 9000);
            while (names.Contains($"{model}_{instance:D4}"))
                instance++;
            nextInstance[model] = instance + 1;
            part.Name = $"{model}_{instance:D4}";
            part.InstanceID = instance;
            part.ModelName = model;
            if (asset.Fog is { } fog)
            {
                part.Scale *= fog.Scale;
                // Elden Ring's own fog walls name no PartsDrawParam row (Stormveil's four), like its graces.
                part.AssetUnk2.Unk04 = -1;
            }
            // DS3 starts the part's first animation when the map loads (AnimIDs[0]). A corpse's is baked into a posed
            // copy; an unskinned object that moves has no such copy (the drifting Dreg Heap buildings o502080: 21 of
            // its 28 bones rest 300-485 m from where animation 0 holds them), so the part asks for the animation the
            // way Elden Ring's own posed assets do (AEG099_610's poses 0, 1, 10, 20 on Stormveil).
            if (asset.Pose < 0 && asset.Moving && ObjectPoses.PoseOf(src) is var startAnim and >= 0)
            {
                part.UnkModelMaskAndAnimID = startAnim;
                startAnims++;
            }
            // JortPob's asset names itself in these three slots.
            part.UnkT54PartName = part.Name;
            part.UnkPartNames[4] = part.Name;
            part.UnkPartNames[5] = part.Name;
            names.Add(part.Name);
            partNames[src.Name] = part.Name;
            placedAssets[part.Name] = asset;
            msb.Parts.Assets.Add(part);
            if (msb.Models.Assets.All(m => m.Name != model))
                msb.Models.Assets.Add(new MSBE.Model.Asset
                {
                    Name = model,
                    SibPath = $@"N:\GR\data\Asset\Environment\geometry\{model[..6]}\{model}\sib\{model}.sib",
                });
            asset.Placed++;
            placed++;
            if (asset.Collision)
                withCollision++;
        }
        // The poses scripts ask of posed parts (ScriptPoses): a copy beside the part, in its own entity and its part's group.
        if (scriptPoses is { Copies.Count: > 0 })
        {
            int copies = 0, missing = 0;
            foreach (var copy in scriptPoses.Copies)
            {
                var original = partNames.TryGetValue(copy.PartName, out var placedName) ? msb.Parts.Assets.FirstOrDefault(a => a.Name == placedName) : null;
                if (original is null || lookup(ObjectPoses.Key(copy.Model, copy.Anim)) is not { Converted: true } posed)
                {
                    missing++;
                    continue;
                }
                var part = (MSBE.Part.Asset)original.DeepCopy();
                var model = posed.PlacedModel;
                var instance = nextInstance.GetValueOrDefault(model, 9000);
                while (names.Contains($"{model}_{instance:D4}"))
                    instance++;
                nextInstance[model] = instance + 1;
                part.Name = $"{model}_{instance:D4}";
                part.InstanceID = instance;
                part.ModelName = model;
                part.UnkT54PartName = part.Name;
                part.UnkPartNames[4] = part.Name;
                part.UnkPartNames[5] = part.Name;
                part.EntityID = (uint)(erId.EntityBase + copy.Local);
                Array.Clear(part.EntityGroupIDs);
                part.EntityGroupIDs[0] = (uint)(erId.EntityBase + copy.GroupLocal);
                names.Add(part.Name);
                msb.Parts.Assets.Add(part);
                if (msb.Models.Assets.All(m => m.Name != model))
                    msb.Models.Assets.Add(new MSBE.Model.Asset
                    {
                        Name = model,
                        SibPath = $@"N:\GR\data\Asset\Environment\geometry\{model[..6]}\{model}\sib\{model}.sib",
                    });
                posed.Placed++;
                copies++;
            }
            notes.Add($"script poses: {copies} posed copies placed beside the parts DS3's scripts move ({string.Join(", ", scriptPoses.Copies.Select(c => $"{c.PartName} pose {c.Anim}").Distinct().Take(6))})"
                      + (missing > 0 ? $"; {missing} not placed (part or posed model missing)" : ""));
            notes.AddRange(scriptPoses.Notes);
        }
        foreach (var f in failures.OrderByDescending(f => f.Value).Take(8))
            notes.Add($"{f.Value} object parts left out: {f.Key}");
        var stillActs = new List<StillObjActs.Act>();
        if (objActs)
            notes.Add(PlaceObjActs(ds3, msb, ds3Id, erId, partNames, placedAssets, stillActs));
        if (otherState > 0)
            notes.Add($"{otherState} object parts left out: they belong to another state of the map, on no layer of a state DS3's scripts put the map in");
        if (twinsLeftOut > 0)
            notes.Add($"{twinsLeftOut} object parts left out: twins of a part at the same place that DS3 never draws with it ({string.Join(" ", twins.Order(StringComparer.Ordinal).Take(6))})");
        if (startAnims > 0)
            notes.Add($"{startAnims} moving object parts start the animation DS3 starts on them at load");
        if (placedAssets.Values.Count(a => a.Pose >= 0) is var posedParts and > 0)
            notes.Add($"{posedParts} object parts (corpses) in their DS3 pose, on {placedAssets.Values.Where(a => a.Pose >= 0).Select(a => a.Name).Distinct().Count()} posed models");
        return new Result(placed, ds3.Parts.Objects.Select(o => o.ModelName).Distinct(StringComparer.OrdinalIgnoreCase).Count(m => lookup(m)?.Converted == true),
            leftOut + otherState, withCollision, partNames, notes) { StillActs = stillActs };
    }

    /// <summary>
    /// DS3's ObjAct events (open this door, pull this lever, open this chest) for the placed objects that move, laid
    /// out like Elden Ring's own (Stormveil's: no part, region or map of its own, UnkE0C 255, UnkS0C -1; the object
    /// by part name; the row by ObjActID; the state type DS3's, whose values mean the same in both: 0 a lever, 1 a
    /// one-way door, 4 a two-way door, 5 a chest). The ObjAct's flag stays DS3's until the scripts are converted
    /// (<see cref="RemapObjActFlags"/>). An object that doesn't move gets none: there would be nothing to open. What the
    /// player does there becomes an event instead (<see cref="StillObjActs"/>, from <paramref name="stillActs"/>).
    /// </summary>
    public static string PlaceObjActs(MSB3 ds3, MSBE msb, MapId ds3Id, MapId erId, IReadOnlyDictionary<string, string> partNames,
        IReadOnlyDictionary<string, Asset> placedAssets, List<StillObjActs.Act>? stillActs = null)
    {
        var eventNames = msb.Events.GetEntries().Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        int nextEventId = msb.Events.GetEntries().Select(e => e.EventID).DefaultIfEmpty(-1).Max() + 1;
        int placed = 0, noPart = 0, still = 0;
        uint Entity(int id) => id <= 0 ? 0 : (uint)(ds3Id.OwnsDs3Id(id) ? ds3Id.MoveEntity(id, erId) : id);
        foreach (var src in ds3.Events.ObjActs)
        {
            if (src.ObjActPartName is not { Length: > 0 } target || !partNames.TryGetValue(target, out var part))
            {
                noPart++;
                continue;
            }
            if (!placedAssets.TryGetValue(part, out var asset) || !asset.Moving)
            {
                still++;
                stillActs?.Add(new StillObjActs.Act(target, ds3.Parts.Objects.FirstOrDefault(o => o.Name == target)?.EntityID ?? 0, src.ObjActParamID,
                    src.EventFlagID, src.ObjActStateType == MSB3.Event.ObjAct.ObjActState.OneState));
                continue;
            }
            var baseName = string.IsNullOrEmpty(src.Name) ? $"ObjAct {part}" : src.Name;
            var name = PendingFlag + baseName;
            for (int n = 2; !eventNames.Add(name); n++)
                name = $"{PendingFlag}{baseName} ({n})";
            msb.Events.ObjActs.Add(new MSBE.Event.ObjAct
            {
                Name = name,
                EventID = nextEventId++,
                EntityID = Entity(src.EntityID),
                MapID = -1,
                UnkE0C = 255,
                UnkS0C = -1,
                ObjActEntityID = Entity(src.ObjActEntityID),
                ObjActPartName = part,
                ObjActID = (int)ObjActRow(src.ObjActParamID),
                StateType = (byte)src.ObjActStateType,
                EventFlagID = src.EventFlagID > 0 ? (uint)src.EventFlagID : 0,
            });
            placed++;
        }
        return $"ObjActs: {placed} placed" + (still > 0 ? $", {still} left out (their object doesn't move)" : "")
               + (noPart > 0 ? $", {noPart} left out (their object wasn't placed)" : "");
    }

    /// <summary>
    /// Gives the ObjAct events <see cref="PlaceObjActs"/> wrote into this map file their Elden Ring flags (DS3's door
    /// flags, e.g. 63000155, are global flags that get new numbers; a map's own move with the map), the way the
    /// scripts that wait on them were converted. Returns how many were changed.
    /// </summary>
    public static int RemapObjActFlags(PorterContext ctx, MapId erId, Func<long, long> moveFlag)
    {
        var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(erId)));
        if (!File.Exists(path))
            return 0;
        var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
        int changed = RemapObjActFlags(msb, moveFlag);
        if (changed > 0)
            File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
        return changed;
    }

    public static int RemapObjActFlags(MSBE msb, Func<long, long> moveFlag)
    {
        int changed = 0;
        foreach (var e in msb.Events.ObjActs.Where(e => e.Name?.StartsWith(PendingFlag, StringComparison.Ordinal) == true))
        {
            var moved = e.EventFlagID > 0 ? moveFlag(e.EventFlagID) : 0;
            e.EventFlagID = moved is > 0 and <= uint.MaxValue ? (uint)moved : 0;
            e.Name = "[DS3] " + e.Name[PendingFlag.Length..];
            changed++;
        }
        return changed;
    }

    /// <summary>
    /// A new asset part with the settings of JortPob's generic asset (Common/MakePart.cs Asset, values "taken from
    /// a random stone ruin in the church of elleh area 'AEG007_077'"), which thousands of its placements share.
    /// </summary>
    public static MSBE.Part.Asset NewPart()
    {
        var asset = new MSBE.Part.Asset
        {
            AssetSfxParamRelativeID = -1,
            MapStudioLayer = 0xFFFFFFFF,
            IsShadowDest = true,
            UnkE0F = 1,
            UnkE3C = -1,
            UnkT12 = 255,
            UnkT1E = -1,
            UnkT24 = -1,
            UnkT30 = -1,
            UnkT34 = -1,
            UnkModelMaskAndAnimID = -1,
            UnkT5C = -1,
            UnkT60 = -1,
            UnkT64 = -1,
        };
        asset.Gparam.FogParamID = -1;
        asset.Gparam.LightSetID = -1;
        asset.Unk1.UnkC4 = -1;
        asset.Unk2.Condition = -1;
        asset.Unk2.Unk26 = -1;
        asset.TileLoad.MapID = [255, 255, 255, 255];
        asset.TileLoad.CullingHeightBehavior = -1;
        asset.Grass.Unk18 = -1;
        asset.AssetUnk1.Unk1C = -1;
        asset.AssetUnk1.Unk24 = -1;
        asset.AssetUnk1.Unk26 = -1;
        asset.AssetUnk1.Unk28 = -1;
        asset.AssetUnk1.Unk2C = -1;
        asset.AssetUnk2.Unk04 = 100;
        asset.AssetUnk2.Unk14 = -1f;
        asset.AssetUnk2.Unk1C = 255;
        asset.AssetUnk2.Unk1D = 255;
        asset.AssetUnk2.Unk1E = 255;
        asset.AssetUnk2.Unk1F = 255;
        asset.AssetUnk3.Unk04 = 64.808716f;
        asset.AssetUnk3.Unk09 = 255;
        asset.AssetUnk3.Unk0B = 255;
        asset.AssetUnk3.Unk0C = -1;
        asset.AssetUnk3.Unk10 = -1f;
        asset.AssetUnk3.DisableWhenMapLoadedMapID = [-1, -1, -1, -1];
        asset.AssetUnk3.Unk18 = -1;
        asset.AssetUnk3.Unk1C = -1;
        asset.AssetUnk3.Unk20 = -1;
        asset.AssetUnk3.Unk24 = 255;
        asset.AssetUnk4.Unk01 = 255;
        asset.AssetUnk4.Unk02 = 255;
        return asset;
    }

    public static string ObjBndPath(string model) => $"/obj/{model.ToLowerInvariant()}.objbnd.dcx";
    public static string GeomBndPath(string asset) => $"/asset/aeg/{asset[..6].ToLowerInvariant()}/{asset.ToLowerInvariant()}.geombnd.dcx";
    public static string GeomHkxBndPath(string asset) => $"/asset/aeg/{asset[..6].ToLowerInvariant()}/{asset.ToLowerInvariant()}_l.geomhkxbnd.dcx";

    /// <summary>
    /// Whether DS3 breaks an object: it has hit points, or an animation breaks it. "Broken by a player walking into it"
    /// counts for nothing without hit points (DS3 1.15.2 +0x660590 looks at them first): the 184 objects o381041 and
    /// o381043 of the Catacombs have that mark and hit points -1. They stand for good, solid; taken for breaking
    /// objects, they had no collision.
    /// </summary>
    public static bool CanBreak(PARAM.Row ds3) => Number(ds3, "HP") >= 0 || Number(ds3, "isAnimBreak") != 0;

    /// <summary>
    /// Objects that move: animations, nodes and moving collision (on the moving pass). Breaking objects stay
    /// still (their animations are the breaking; ported, they would block the way while unbreakable), but for those
    /// a script breaks: standing still they had no collision either, so every illusory wall could be walked through,
    /// took no blow and never went away. One that breaks into pieces and is moved by a script does both: the balls of
    /// bones that roll through the Catacombs (o381070, animations 10, 11, 21 and 22, one hit point) lay still.
    /// A ladder stays put too (Elden Ring climbs a still asset), unless DS3 marks it a moving object: Ariandel's
    /// lever-lowered ladder (o459150, isMoveObj and isLadder) has to come down before it can be climbed, and
    /// standing still it never did (2026-11-20). The same goes for a ladder a script animates: a kick-down ladder
    /// (common_func 20005640 plays its drop, animation 1) stood still, so kicking it registered the ladder with no
    /// drop to see or hear (1.0.931 playtest).
    /// </summary>
    public static bool Moves(Asset asset, bool scriptAnimated) =>
        asset.Animated && (!asset.Breakable || asset.BrokenByScript || asset.Breaks && scriptAnimated) && (!asset.Ladder || asset.MoveObj || scriptAnimated);

    /// <summary>
    /// Converts one object model. Returns false, having done nothing, when the object moves and this isn't the
    /// moving pass (<see cref="Place"/> converts those one at a time afterwards).
    /// </summary>
    private bool Convert(Asset asset, bool movingPass)
    {
        var path = CutsceneCast.Ds3ModelPath(asset.Ds3Model);
        if (!_ds3.Contains(path))
            throw new FileNotFoundException($"DS3 has no {path}");
        var bnd = BND4.Read(_ds3.Read(path));
        asset.Contents = Describe(bnd);
        if (asset.Pose >= 0)
        {
            ConvertPosed(asset, bnd);
            return true;
        }
        // A fog wall (no mesh, dummy 101, one thin collision wall): Elden Ring's own fog asset, scaled to DS3's.
        if (FogWalls.Recognise(bnd, out _) is { } fog)
        {
            if (!_er.Contains(GeomBndPath(fog.Fog.Model)))
                throw new FileNotFoundException($"a fog wall, but Elden Ring has no {GeomBndPath(fog.Fog.Model)}");
            asset.Fog = fog;
            asset.Collision = true;
            asset.CollisionNote = fog.Note;
            asset.Dummies = fog.Fog.Dummies.Length;
            asset.Radius = fog.Ds3Width / 2;
            return true;
        }
        asset.Animated = bnd.Files.Any(f => ItemText.Leaf(f.Name).EndsWith(".anibnd", StringComparison.OrdinalIgnoreCase));
        asset.ObjActTarget = _objActTargets.Contains(asset.Ds3Model);
        asset.Struck = ScriptStruck.Contains(asset.Ds3Model);
        if (_objectParam is not null && int.TryParse(asset.Ds3Model.AsSpan(1), out var objectId) && _objectParam[objectId] is { } row)
        {
            asset.Breakable = CanBreak(row);
            asset.Hp = (int)Number(row, "HP");
            asset.Defense = (int)Number(row, "Defense");
            asset.BreakByPlayerCollide = Number(row, "isBreakByPlayerCollide") != 0;
            // By an animation a script plays (the cut bridges, whose poses are copies of their own, stay with those).
            asset.BrokenByScript = Number(row, "isAnimBreak") != 0 && ScriptAnimated.Contains(asset.Ds3Model)
                                   && !_scriptPoses.Values.Any(p => p.Copies.Any(c => asset.Ds3Model.Equals(c.Model, StringComparison.OrdinalIgnoreCase)));
            // Into pieces (not by an animation): see Breaks.
            asset.Breaks = asset.Breakable && asset.Hp > 0 && Number(row, "isAnimBreak") == 0 && asset.LayersOf is null;
            asset.Ladder = Number(row, "isLadder") != 0;
            asset.MoveObj = Number(row, "isMoveObj") != 0;
        }

        // A model DS3's scripts register as a ladder ("Register Ladder" on one of its parts) is one, whatever its
        // ObjectParam row says: Ariandel's and the Catacombs' cut bridges climb as o450740 and o381020, rows that
        // don't set isLadder, and the asset row is what tells Elden Ring.
        if (ScriptLadders.Contains(asset.Ds3Model))
            asset.Ladder = true;

        bool moves = Moves(asset, ScriptAnimated.Contains(asset.Ds3Model));
        if (asset.Far && (moves || asset.Breaks || asset.Ladder))
        {
            asset.Spare = true;
            return true;
        }
        // Both write Havok files, which the moving pass does one at a time.
        if ((moves || asset.CutsceneBones) && !movingPass)
            return false;
        if (moves)
        {
            try
            {
                ConvertMoving(asset, bnd);
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                asset.Moving = false;
                asset.Animations = 0;
                asset.MovingBodies = 0;
                asset.MovingNote = $"stands still: {ex.Message}";
            }
        }
        else if (asset.Animated)
            asset.MovingNote = asset.Breakable ? "stands still: it breaks" : "stands still: a ladder";

        // A model DS3's cutscenes move by its bones that doesn't move in play (the demons that carry the player off
        // the High Wall break; Friede's chapel props have a binder with no animation; others have no binder at all):
        // nodes and a skeleton, so the cutscene's animation has bones to move. Up to 1.0.66x it was built as a still
        // model, one rigid mesh on its root, and stood in its rest pose through the cutscene.
        if (asset.CutsceneBones)
            try
            {
                ConvertMoving(asset, bnd, cutscenePose: true);
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                asset.CutscenePosed = false;
                asset.MovingNote = (asset.MovingNote.Length > 0 ? asset.MovingNote + "; " : "") + $"no bones for DS3's cutscenes: {ex.Message}";
            }

        var result = Model(asset, bnd, null, out _);
        if (asset.Far && !_models.InOwnFog(asset.View!.Name))
        {
            asset.Spare = true;
            return true;
        }
        if (asset.Breaks)
            AddPieces(asset, bnd, result.Binder);
        asset.Meshes = result.Flver.Meshes.Count;
        asset.Dummies = result.Flver.Dummies.Count;
        Measure(asset, result.Flver, bnd);
        asset.Textures = result.Textures.Keys.ToList();
        KeepTextures(_textures, asset.Name, result.Textures);
        Write(GeomBndPath(asset.Name), DcxPack.Compress(result.Binder.Write(), _compression));

        // Collision, for objects that stay put.
        if (_method == Method.NoCollision)
            asset.CollisionNote = "off (DS3's ObjectParam unreadable)";
        else if (asset.CutsceneOnly)
            asset.CollisionNote = "none: only DS3's cutscenes use it";
        else if (asset.NeighbourCopy)
            asset.CollisionNote = "none: a low-detail copy of a neighbour map (its map's collision stays)";
        else if (asset.LayersOf is not null)
            asset.CollisionNote = "none: a sky's see-through layers";
        else
            StillCollision(asset, bnd);
        return true;
    }

    /// <summary>
    /// Builds the assets of map pieces that copy a neighbour map (<see cref="MapNeighbourCopies"/>), keyed by
    /// <see cref="MapNeighbourCopies.ModelKey"/>: numbered after every other asset, converted like the map pieces DS3's
    /// cutscenes cast. Run in the "world stand-ins" step, before <see cref="ConvertCutsceneModels"/>,
    /// <see cref="WriteReports"/> and <see cref="WriteParams"/>. Returns a line for the port log.
    /// </summary>
    public string ConvertNeighbourCopies(IEnumerable<string> keys)
    {
        var wanted = new List<Asset>();
        int next = _assets.Count == 0 ? 0 : _assets.Values.Max(a => a.Index) + 1;
        var usedGroups = _er.Entries.Select(e => e.Path).Where(p => p is not null && p.StartsWith("/asset/aeg/aeg", StringComparison.OrdinalIgnoreCase) && p.Length >= 17)
            .Select(p => int.TryParse(p!.AsSpan(14, 3), out var g) ? g : -1).ToHashSet();
        int skipped = 0;
        foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!_assets.TryGetValue(key, out var asset))
            {
                // A group our other assets already fill is ours; a new one must be free in Elden Ring.
                int group = FirstGroup + next / 1000;
                bool ours = _assets.Values.Any(a => FirstGroup + a.Index / 1000 == group);
                if (group > 999 || !ours && usedGroups.Contains(group))
                {
                    skipped++;
                    continue;
                }
                _assets[key] = asset = new Asset { Ds3Model = key, Index = next, Name = AssetName(FirstGroup, next) };
                next++;
            }
            asset.NeighbourCopy = true;
            if (!asset.Tried)
                wanted.Add(asset);
        }
        ConvertAll(wanted);
        var failed = wanted.Where(a => !a.Converted).ToList();
        return $"neighbour copies: {wanted.Count - failed.Count} of {wanted.Count} models built as assets"
               + (skipped > 0 ? $"; {skipped} not numbered (asset group taken by Elden Ring)" : "")
               + (failed.Count == 0 ? "" : $"; FAILED {failed.Count}: "
                   + string.Join("; ", failed.GroupBy(a => a.Failure ?? "?").Take(4).Select(g => $"{g.Count()} x {g.Key} (e.g. {g.First().Ds3Model})")));
    }

    /// <summary>An asset by its key (a DS3 object model, or a map piece's <see cref="MapNeighbourCopies.ModelKey"/>).</summary>
    public Asset? Find(string key) => _assets.GetValueOrDefault(key);

    /// <summary>
    /// A posed copy of a skinned object (a corpse): the DS3 pose baked into a still model (<see cref="ObjectPoses"/>),
    /// without collision (DS3's is the bind pose's). Throws when the model isn't skinned or the pose can't be read;
    /// the part then falls back to the plain model.
    /// </summary>
    private void ConvertPosed(Asset asset, BND4 bnd)
    {
        asset.Animated = true;
        var pose = ObjectPoses.Sample(bnd, asset.Pose);
        int moved = 0;
        var result = ConvertBinder(bnd, asset.Ds3Model, asset.Name, _models, _binderTemplate, _fileFlags, null, out _, flver =>
        {
            if (!ObjectPoses.Skinned(flver))
                throw new InvalidDataException($"not skinned: DS3 pose {asset.Pose} is left to the plain model");
            moved = ObjectPoses.Apply(flver, pose);
        }, asset.View);
        asset.MovingNote = $"posed: DS3 animation {asset.Pose} baked in ({pose.Count} bones posed, {moved} vertices moved)";
        asset.Meshes = result.Flver.Meshes.Count;
        asset.Dummies = result.Flver.Dummies.Count;
        Measure(asset, result.Flver, bnd);
        asset.Textures = result.Textures.Keys.ToList();
        KeepTextures(_textures, asset.Name, result.Textures);
        Write(GeomBndPath(asset.Name), DcxPack.Compress(result.Binder.Write(), _compression));
        asset.CollisionNote = "none: a posed corpse (DS3's collision is the unposed model's)";
    }

    /// <summary>
    /// The collision of an object that stands still in Elden Ring. A ladder gets its own, as in DS3: up to 1.0.75x
    /// every ladder was left without one ("so nothing blocks the way"), and the player walked through ladders they
    /// could still climb (Devin, 2026-11-29). A ladder is thin and stands where DS3 stood it, in the pose its model
    /// is drawn in, so its collision matches what is seen. Other animated objects that stand still, and ObjAct
    /// targets, stay without (their collision would be in the wrong pose); so do breakables not yet ported.
    /// </summary>
    private void StillCollision(Asset asset, BND4 bnd)
    {
        if (asset.Ladder)
        {
            ConvertCollision(asset, bnd, null);
            if (asset.Collision)
                asset.CollisionNote = "a ladder: " + asset.CollisionNote;
        }
        else if (asset.Breaks)
        {
            ConvertCollision(asset, bnd, null);
            if (asset.Collision)
                asset.CollisionNote = "breaks: " + asset.CollisionNote;
        }
        else if (asset.Animated || asset.ObjActTarget)
            asset.CollisionNote = "none: the object doesn't move here (see moves); it would block the way";
        else if (asset.Breakable)
            asset.CollisionNote = "none yet: the object breaks; it would block the way";
        else
            ConvertCollision(asset, bnd, null);
    }

    /// <summary>
    /// The object's collision from its first DS3 collision file that converts: compressed meshes and convex hulls.
    /// <paramref name="adjust"/> renames and sets up moving bodies (<see cref="ObjectAnims.MovingBodies"/>).
    /// </summary>
    private void ConvertCollision(Asset asset, BND4 bnd, Action<HKLib.hk2018.hkRootLevelContainer, List<string>>? adjust)
    {
        var hkxFiles = bnd.Files.Where(f => ItemText.Leaf(f.Name).EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)).ToList();
        // A breaking object's broken pieces (oNNNNNN_1.hkx) are its _1 collision, not the whole object's.
        var piecesFile = asset.Breaks ? hkxFiles.FirstOrDefault(f => IsPieceFile(f, asset.Ds3Model, ".hkx")) : null;
        if (piecesFile is not null)
            hkxFiles.Remove(piecesFile);
        if (hkxFiles.Count == 0)
            asset.CollisionNote = "none in DS3";
        var errors = new List<string>();
        foreach (var file in hkxFiles)
        {
            try
            {
                var hkx = DCX.Is(file.Bytes) ? DCX.Decompress(file.Bytes) : file.Bytes;
                // A still object (no adjust: nothing moves) collides as Elden Ring's still assets do, with meshes only.
                var converted = CollisionPort.Convert(hkx, _collisionTemplate, xml: false, keepSimdTree: false, adjust, dropBroken: true, stillHullsAsMesh: adjust is null);
                if (converted.Triangles == 0 && converted.Convex == 0)
                {
                    errors.Add($"{ItemText.Leaf(file.Name)}: no mesh or convex shape" + (converted.Notes.Count > 0 ? $" ({string.Join("; ", converted.Notes.Distinct().Take(3))})" : ""));
                    continue;
                }
                var collisionBinder = CollisionBinder(asset.Name, converted.Bytes, _binderTemplate, _fileFlags);
                if (piecesFile is not null)
                    AddPieceCollision(asset, piecesFile, collisionBinder);
                Write(GeomHkxBndPath(asset.Name), DcxPack.Compress(collisionBinder.Write(), _compression));
                asset.Collision = true;
                asset.CollisionNote = $"{converted.Triangles} triangles, {converted.Convex} convex bodies from {ItemText.Leaf(file.Name)}"
                                      + (converted.Notes.Count > 0 ? $" ({string.Join("; ", converted.Notes.Distinct().Take(5))})" : "");
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                errors.Add($"{ItemText.Leaf(file.Name)}: {ex.Message}");
            }
        }
        if (!asset.Collision && errors.Count > 0)
            asset.CollisionNote = "not converted (" + string.Join("; ", errors.Take(3)) + ")";
    }

    /// <summary>
    /// An object's model as an asset binder. One with nothing to draw still stands on the map (<see cref="InvisibleBinder"/>):
    /// DS3's scripts hang prompts, messages, effects, damage and treasure on such objects. o000499, one invisible point
    /// placed 111 times, holds the prompt that raises the banner at the end of the High Wall, the items dead people leave
    /// and those of the gestures; up to 1.0.12xx it and 80 others were left out, with everything that hangs on them.
    /// </summary>
    private Converted Model(Asset asset, BND4 bnd, IReadOnlyDictionary<string, string>? moving, out string? nodeNote)
    {
        try
        {
            return ConvertBinder(bnd, asset.Ds3Model, asset.Name, _models, _binderTemplate, _fileFlags, moving, out nodeNote, view: asset.View, converted: f => PartSky(asset, f, bnd));
        }
        catch (InvalidDataException ex) when (MapModelPort.NothingToDraw(ex) && asset is { Far: false, NeighbourCopy: false, LayersOf: null } && asset.Ds3Model.StartsWith('o'))
        {
            asset.Invisible = true;
            nodeNote = "nothing to draw: " + ex.Message;
            return InvisibleBinder(bnd, asset.Ds3Model, asset.Name, _models, _binderTemplate, _fileFlags, moving);
        }
    }

    /// <summary>
    /// An object that moves: the model with its meshes on their nodes, the animation binder (<see cref="ObjectAnims"/>)
    /// as file 400 of the asset binder, and collision whose bodies follow the bones they are named after. The DS3
    /// root's name ("o300310") becomes the asset name in the model, the skeleton and the collision alike, so they keep
    /// matching each other. Throws when the animations can't be ported (the caller then makes it a still object).
    /// </summary>
    /// <param name="cutscenePose">The model only gets its nodes and a skeleton, for DS3's cutscenes to move
    /// (<see cref="Asset.CutscenePosed"/>): no animation of its own, and the collision of a still object.</param>
    private void ConvertMoving(Asset asset, BND4 bnd, bool cutscenePose = false)
    {
        if (!_animTemplateTried)
            lock (_assets)
                if (!_animTemplateTried)
                {
                    try
                    {
                        _animTemplate = ObjectAnims.LoadTemplate(_er);
                        Notes.AddRange(_animTemplate.Notes);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        Notes.Add($"moving objects: Elden Ring's door {ItemText.Leaf(ObjectAnims.TemplateAsset)} unreadable ({ex.Message}); doors and lifts stand still");
                    }
                    _animTemplateTried = true;
                }
        var template = _animTemplate ?? throw new InvalidDataException("no Elden Ring animation template");
        var rename = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [asset.Ds3Model] = asset.Name };
        if (!_effectsTried)
            lock (_assets)
                if (!_effectsTried)
                {
                    try { _effects = MapSfx.ReadTable(_ctx); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { Notes.Add($"moving objects: the effect table is unreadable ({ex.Message}); animations play no effects"); }
                    _effectsTried = true;
                }
        var bank = ObjectSounds.BankOf(FirstSoundGroup, asset.Index);
        var anims = cutscenePose
            ? ObjectAnims.Build(bnd, asset.Name, template, rename, cutsceneBones: Ds3Model(bnd, asset.Ds3Model))
            : asset.LayersOf is not null ? ObjectAnims.Build(bnd, asset.Name, template, rename) // its sky plays the sounds and effects
            : ObjectAnims.Build(bnd, asset.Name, template, rename, _effects, played => played.Take(ObjectSounds.MaxPerAsset).Select((id, n) => (id, n)).ToDictionary(x => x.id, x => ObjectSounds.SoundId(bank, x.n)));
        if (anims.Sounds.Count > 0)
        {
            asset.SoundBank = bank;
            asset.Sounds = anims.Sounds;
        }
        var result = Model(asset, bnd, rename, out var nodeNote);
        var nodeNames = result.Flver.Nodes.Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unmatched = anims.Bones.Skip(1).Where(b => !nodeNames.Contains(b)).ToList();
        if (asset.Breaks)
            AddPieces(asset, bnd, result.Binder);
        result.Binder.Files.Add(new BinderFile(_fileFlags, 400, ObjectAnims.AnibndName(asset.Name), anims.Anibnd));
        asset.Moving = !cutscenePose;
        asset.CutscenePosed = cutscenePose;
        asset.Animations = anims.Animations;
        asset.MovingNote = (cutscenePose && asset.MovingNote.Length > 0 ? asset.MovingNote + "; " : "") + anims.Summary + (nodeNote is null ? "" : "; " + nodeNote)
                           + (unmatched.Count > 0 ? $"; bones with no model node: {string.Join(" ", unmatched.Take(4))}" : "");
        asset.Meshes = result.Flver.Meshes.Count;
        asset.Dummies = result.Flver.Dummies.Count;
        Measure(asset, result.Flver, bnd);
        asset.Textures = result.Textures.Keys.ToList();
        KeepTextures(_textures, asset.Name, result.Textures);
        Write(GeomBndPath(asset.Name), DcxPack.Compress(result.Binder.Write(), _compression));

        if (_method == Method.NoCollision)
            asset.CollisionNote = "off (DS3's ObjectParam unreadable)";
        else if (asset.CutsceneOnly)
            asset.CollisionNote = "none: only DS3's cutscenes use it";
        else if (asset.LayersOf is not null)
            asset.CollisionNote = "none: a sky's see-through layers";
        else if (cutscenePose)
        {
            // As a still object's (Convert): the bodies stay where DS3 put them.
            StillCollision(asset, bnd);
        }
        else
        {
            var movingBones = anims.Bones.Skip(1).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int bodies = 0;
            ConvertCollision(asset, bnd, (root, notes) => bodies = ObjectAnims.MovingBodies(root, movingBones, rename, template, notes));
            asset.MovingBodies = asset.Collision ? bodies : 0;
            if (asset.Collision)
                asset.CollisionNote += $", {bodies} moving";
        }
    }

    /// <summary>The DS3 model of a binder, as <see cref="ConvertBinder(BND4, string, string, MapModelPort, BND4, Binder.FileFlags)"/> picks it.</summary>
    public static FLVER2 Ds3Model(BND4 objbnd, string ds3Model) =>
        FLVER2.Read((objbnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals(ds3Model + ".flver", StringComparison.OrdinalIgnoreCase))
                     ?? objbnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes))
                     ?? throw new InvalidDataException("the objbnd holds no model")).Bytes);

    public sealed record Converted(BND4 Binder, FLVER2 Flver, Dictionary<string, TPF.Texture> Textures);

    /// <summary>
    /// A DS3 objbnd's model as an Elden Ring asset binder, and the textures the objbnd carries. The model is the
    /// FLVER named after the object (its other FLVERs are broken pieces and low-detail copies).
    /// </summary>
    public static Converted ConvertBinder(BND4 objbnd, string ds3Model, string assetName, MapModelPort models, BND4 template, Binder.FileFlags flags,
        MapObjectViews.View? view = null) =>
        ConvertBinder(objbnd, ds3Model, assetName, models, template, flags, null, out _, view: view);

    /// <param name="moving">For an object that moves: its meshes stay on their nodes, and nodes are renamed by this
    /// (the DS3 root to the asset name, as in <see cref="ObjectAnims.Build"/>); a node named after the asset is added
    /// when none is, as Elden Ring's door has one. Null: a still object (meshes baked onto the root).</param>
    /// <param name="view">What of its look belongs to its map (<see cref="MapObjectViews"/>).</param>
    /// <param name="converted">What to change in the finished model before it is written.</param>
    public static Converted ConvertBinder(BND4 objbnd, string ds3Model, string assetName, MapModelPort models, BND4 template, Binder.FileFlags flags,
        IReadOnlyDictionary<string, string>? moving, out string? nodeNote, Action<FLVER2>? prepare = null, MapObjectViews.View? view = null,
        Action<FLVER2>? converted = null)
    {
        var file = MainModelFile(objbnd, ds3Model);
        var flver = FLVER2.Read(file.Bytes);
        prepare?.Invoke(flver);
        if (moving is not null)
            RenameNodes(flver, moving, assetName);
        var textures = OwnTextures(objbnd);
        nodeNote = models.ConvertObject(flver, MaterialId, keepNodes: moving is not null, Shines(textures, models), view);
        if (moving is null && flver.Nodes.Count > 0 && flver.Nodes.All(n => !n.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)))
            flver.Nodes[0].Name = assetName;

        var lower = assetName.ToLowerInvariant();
        var binder = NewBinder(template);
        FlverMaterialNumbers.Apply(flver);
        // One vertex buffer per mesh: DS3's two-buffer meshes made Elden Ring's ray tracing flicker (ChrModel.OneVertexBuffer).
        Enemies.ChrModel.OneVertexBuffer(flver);
        converted?.Invoke(flver);
        binder.Files.Add(new BinderFile(flags, 200, $@"N:\GR\data\INTERROOT_win64\asset\aeg\{lower[..6]}\{lower}\sib\{lower}.flver", flver.Write()));
        return new Converted(binder, flver, textures);
    }

    /// <summary>A moving object's nodes under their Elden Ring names, one of them the asset's own.</summary>
    private static void RenameNodes(FLVER2 flver, IReadOnlyDictionary<string, string> names, string assetName)
    {
        foreach (var node in flver.Nodes)
            if (node.Name is not null && names.TryGetValue(node.Name, out var renamed))
                node.Name = renamed;
        // Added last, so no vertex's or dummy's node number changes.
        if (flver.Nodes.Count > 0 && flver.Nodes.All(n => !assetName.Equals(n.Name, StringComparison.OrdinalIgnoreCase)))
            flver.Nodes.Add(new FLVER.Node { Name = assetName, ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
    }

    /// <summary>The textures an objbnd carries, by name.</summary>
    private static Dictionary<string, TPF.Texture> OwnTextures(BND4 objbnd)
    {
        var textures = new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in objbnd.Files.Where(f => ItemText.Leaf(f.Name).EndsWith(".tpf", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                foreach (var t in TPF.Read(DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes).Textures)
                    textures.TryAdd(t.Name, t);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // An unreadable texture file leaves grey stand-ins, not a missing object.
            }
        }
        return textures;
    }

    /// <summary>
    /// Whether a reflectance map of an object needs a metal map (<see cref="MapModelPort.Shines"/>): the object's own, else
    /// the map texture of that name.
    /// </summary>
    private static Func<string, bool> Shines(Dictionary<string, TPF.Texture> own, MapModelPort models) => path =>
    {
        var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(path));
        return own.TryGetValue(name, out var texture) ? MapSurfaces.Shines(texture.Bytes) : models.Shines?.Invoke(path) ?? false;
    };

    /// <summary>The collision binder JortPob writes next to an asset: one low-detail .hkx under file ID 300.</summary>
    /// <summary>
    /// A DS3 breaking object's broken-pieces file: binder ID 201 (model) or 301 (collision), as Elden Ring numbers
    /// them too, usually named "o373016_1.flver" / "o373016_1.hkx". The Catacombs' bridge anchor o381015 names its
    /// pieces "o381015.flver" (201) and its whole model "o380015.flver" (200), so the ID decides.
    /// </summary>
    public static bool IsPieceFile(BinderFile file, string ds3Model, string extension) =>
        ItemText.Leaf(file.Name).EndsWith(extension, StringComparison.OrdinalIgnoreCase)
        && (file.ID == (extension == ".flver" ? 201 : 301) || ItemText.Leaf(file.Name).Equals(ds3Model + "_1" + extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The broken pieces of an object that breaks, as Elden Ring's own breakables carry theirs (the crate AEG099_200,
    /// read 2026-11-29): file 201 of the asset binder, "AEGggg_nnn_1.flver", one node per piece with each vertex on its
    /// piece. DS3 ships the same thing as oNNNNNN_1.flver (the chair o373016: the pieces skinned to one bone each), so
    /// each vertex rides the bone it is weighted to, as a moving object's do (<see cref="MapModelPort.KeepNodes"/>).
    /// No _1 model: the object breaks with no pieces.
    /// </summary>
    private void AddPieces(Asset asset, BND4 objbnd, BND4 assetBinder)
    {
        var file = objbnd.Files.FirstOrDefault(f => IsPieceFile(f, asset.Ds3Model, ".flver"));
        if (file is null)
        {
            asset.BreakNote = "no broken pieces in DS3";
            return;
        }
        try
        {
            var flver = FLVER2.Read(file.Bytes);
            _models.ConvertObject(flver, MaterialId, keepNodes: true, Shines(OwnTextures(objbnd), _models), asset.View);
            FlverMaterialNumbers.Apply(flver);
            Enemies.ChrModel.OneVertexBuffer(flver);
            var lower = asset.Name.ToLowerInvariant();
            assetBinder.Files.Add(new BinderFile(_fileFlags, 201, $@"N:\GR\data\INTERROOT_win64\asset\aeg\{lower[..6]}\{lower}\sib\{lower}_1.flver", flver.Write()));
            asset.Pieces = flver.Nodes.Count;
            asset.BreakNote = $"{flver.Nodes.Count} piece nodes";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            asset.BreakNote = $"broken pieces not converted ({ex.Message})";
        }
    }

    /// <summary>
    /// The pieces' collision, file 301 of the collision binder ("AEGggg_nnn_1_L.hkx"): every body falls freely, as in
    /// Elden Ring's crate (motion type 2, mass 1, its own motion properties of gravity 1, the body named after its
    /// piece's node, which DS3's file already is).
    /// </summary>
    private void AddPieceCollision(Asset asset, BinderFile file, BND4 collisionBinder)
    {
        try
        {
            var hkx = DCX.Is(file.Bytes) ? DCX.Decompress(file.Bytes) : file.Bytes;
            int bodies = 0;
            var converted = CollisionPort.Convert(hkx, _collisionTemplate, xml: false, keepSimdTree: false, (root, _) => bodies = FallingBodies(root), dropBroken: true);
            var upper = asset.Name.ToUpperInvariant();
            collisionBinder.Files.Add(new BinderFile(_fileFlags, 301, $@"N:\GR\data\INTERROOT_win64\asset\aeg\{upper[..6]}\{upper}\hkx_L\{upper}_1_L.hkx", converted.Bytes));
            asset.PieceBodies = bodies;
            asset.BreakNote += $", {bodies} falling piece bodies";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            asset.BreakNote += $", piece collision not converted ({ex.Message})";
        }
    }

    /// <summary>Makes every body of a converted collision file fall freely (Elden Ring's crate pieces' settings). Returns how many.</summary>
    public static int FallingBodies(HKLib.hk2018.hkRootLevelContainer root)
    {
        int count = 0;
        foreach (var system in root.m_namedVariants.Select(v => v.m_variant).OfType<HKLib.hk2018.hknpPhysicsSceneData>().SelectMany(s => s.m_systemDatas))
        {
            if (system is null)
                continue;
            foreach (var body in system.m_bodyCinfos)
            {
                if (body is null)
                    continue;
                system.m_motionProperties.Add(new HKLib.hk2018.hknpMotionProperties { m_gravityFactor = 1, m_timeFactor = 1, m_maxLinearSpeed = 200, m_maxAngularSpeed = 100 });
                body.m_motionPropertiesId = (ushort)(system.m_motionProperties.Count - 1);
                body.m_motionType = 2;
                body.m_motionId = 0x7FFFFFFF;
                body.m_qualityId = 255;
                body.m_mass = 1;
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// An asset binder whose model has the DS3 model's nodes and dummy points but no meshes, for an object DS3 draws
    /// nothing of, or only what no Elden Ring material fits: scripts, effects, treasure and blows still find it there.
    /// </summary>
    /// <param name="moving">As for <see cref="ConvertBinder(BND4, string, string, MapModelPort, BND4, Binder.FileFlags, IReadOnlyDictionary{string, string}?, out string?, Action{FLVER2}?, MapObjectViews.View?, Action{FLVER2}?)"/>.</param>
    public static Converted InvisibleBinder(BND4 objbnd, string ds3Model, string assetName, MapModelPort models, BND4 template, Binder.FileFlags flags,
        IReadOnlyDictionary<string, string>? moving = null)
    {
        var flver = FLVER2.Read(MainModelFile(objbnd, ds3Model).Bytes);
        if (moving is not null)
            RenameNodes(flver, moving, assetName);
        models.ConvertInvisible(flver);
        if (moving is null)
            flver.Nodes[0].Name = assetName;
        var lower = assetName.ToLowerInvariant();
        var binder = NewBinder(template);
        binder.Files.Add(new BinderFile(flags, 200, $@"N:\GR\data\INTERROOT_win64\asset\aeg\{lower[..6]}\{lower}\sib\{lower}.flver", flver.Write()));
        return new Converted(binder, flver, new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The objbnd's whole model: the one named after the object, unless that is the broken pieces (ID 201) and a model
    /// sits at 200 (o381015, see <see cref="IsPieceFile"/>); else the first model.
    /// </summary>
    public static BinderFile MainModelFile(BND4 objbnd, string ds3Model)
    {
        var named = objbnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals(ds3Model + ".flver", StringComparison.OrdinalIgnoreCase));
        if (named is { ID: 201 } && objbnd.Files.FirstOrDefault(f => f.ID == 200 && FLVER2.Is(f.Bytes)) is { } whole)
            return whole;
        return named ?? objbnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) ?? throw new InvalidDataException("the objbnd holds no model");
    }

    public static BND4 CollisionBinder(string assetName, byte[] hkx, BND4 template, Binder.FileFlags flags)
    {
        var upper = assetName.ToUpperInvariant();
        var binder = NewBinder(template);
        binder.Files.Add(new BinderFile(flags, 300, $@"N:\GR\data\INTERROOT_win64\asset\aeg\{upper[..6]}\{upper}\hkx_L\{upper}_L.hkx", hkx));
        return binder;
    }

    private static BND4 NewBinder(BND4 template) => new()
    {
        Version = template.Version, Format = template.Format, BigEndian = template.BigEndian, BitBigEndian = template.BitBigEndian,
        Unicode = template.Unicode, Extended = template.Extended, Unk04 = template.Unk04, Unk05 = template.Unk05,
    };

    /// <summary>"flver x2, tpf, hkx x3 (o302590_c.hkx ...), anibnd": what an objbnd holds, for the report.</summary>
    private static string Describe(BND4 bnd) => string.Join(", ", bnd.Files
        .GroupBy(f => Path.GetExtension(ItemText.Leaf(f.Name)).TrimStart('.').ToLowerInvariant())
        .Select(g => g.Key == "hkx" ? $"hkx ({string.Join(" ", g.Select(f => ItemText.Leaf(f.Name)).Take(4))})"
            : g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key));

    private static double Number(PARAM.Row row, string field) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName == field)?.Value is { } v ? System.Convert.ToDouble(v) : 0;

    private void Write(string archivePath, byte[] bytes)
    {
        File.WriteAllBytes(_ctx.ModPath(MapPorter.ModParts(archivePath)), bytes);
        lock (_written)
            _written.Add(archivePath);
    }

    /// <summary>Hands the objects' own textures to an area's texture binder, and names the ones they use.</summary>
    public void GiveTextures(MapTextures area, MapId anyDs3Map)
    {
        lock (_textures)
            foreach (var (name, (_, texture)) in _textures)
                area.Provide(name, texture);
        area.Need(_models.Textures, anyDs3Map, _models.Normals);
    }

    /// <summary>
    /// Adds one converted object's textures to <paramref name="table"/>. Objects convert side by side, and two of them
    /// can carry a texture of the same name with different bytes: kept first come, the copy the maps got changed from
    /// build to build (IronLadder_00_n, one 16-byte block, in all four area binders: warm4 vs warm6 and warm7 vs warm8,
    /// 12-21). Some objects carry a smaller copy of a texture another object carries whole: of Candle_00_a, o4822_02_n
    /// and o007080_02_n one copy is a quarter of the other's size (warm9 vs warm10, 12-21), and keeping the copy
    /// of the asset whose name sorts first (#486) gave the maps the small Candle_00_a. So the copy with the most pixels
    /// is kept, then the longest, then the first-named asset's, whatever order the objects finish in.
    /// </summary>
    public static void KeepTextures(Dictionary<string, (string From, TPF.Texture Texture)> table, string from, IEnumerable<KeyValuePair<string, TPF.Texture>> textures)
    {
        lock (table)
            foreach (var (name, texture) in textures)
                if (!table.TryGetValue(name, out var kept) || Better(texture, from, kept.Texture, kept.From))
                    table[name] = (from, texture);
    }

    /// <summary>Whether copy <paramref name="a"/> (of asset <paramref name="aFrom"/>) is kept over copy <paramref name="b"/>.</summary>
    private static bool Better(TPF.Texture a, string aFrom, TPF.Texture b, string bFrom)
    {
        int pixels = Pixels(a.Bytes).CompareTo(Pixels(b.Bytes));
        if (pixels != 0)
            return pixels > 0;
        if (a.Bytes.Length != b.Bytes.Length)
            return a.Bytes.Length > b.Bytes.Length;
        return string.CompareOrdinal(aFrom, bFrom) < 0;
    }

    /// <summary>Width times height of a DDS file's top level, from its header (0 when the bytes are no DDS file).</summary>
    public static long Pixels(byte[] dds) =>
        dds.Length >= 20 && dds[0] == 'D' && dds[1] == 'D' && dds[2] == 'S' && dds[3] == ' '
            ? (long)BitConverter.ToUInt32(dds, 12) * BitConverter.ToUInt32(dds, 16)
            : 0;

    // ---- Params ----

    /// <summary>
    /// Draw distance by size, JortPob's table (Const.ASSET_LOD_VALUES) with every distance doubled: size, distance, fade.
    /// Behind: how much further than its middle a wide object counts when see-through surfaces are sorted, as for map
    /// pieces (<see cref="MapDrawParams.TextureBySize"/>, <see cref="MapSkyDraw"/>).
    /// </summary>
    public static readonly (float Size, float Distance, float Fade, float Behind)[] DrawBySize =
    [
        (1f, 64f, 8f, 0f), (3f, 128f, 16f, 0f), (7f, 256f, 32f, 0f), (14f, 512f, 64f, 0f), (22f, 1024f, 64f, 0f), (64f, 99999f, 0f, 0f),
        (256f, 99999f, 0f, 256f), (1024f, 99999f, 0f, 1024f), (4096f, 99999f, 0f, 4096f), (float.MaxValue, 99999f, 0f, 32768f),
    ];

    /// <summary>The PartsDrawParam rows of <see cref="DrawBySize"/>, after the map pieces' row.</summary>
    public const short FirstDrawRow = MapDrawParams.FirstRow + 10;

    /// <summary>Notes how large a converted object is and whether it is a sky, which its DS3 model says.</summary>
    private static void Measure(Asset asset, FLVER2 flver, BND4 objbnd)
    {
        asset.Radius = Radius(flver);
        asset.Dome = !asset.Invisible && IsDome(asset, flver, objbnd);
    }

    private static float Radius(FLVER2 flver) => Vector3.Distance(flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax) / 2;

    private static bool IsDome(Asset asset, FLVER2 flver, BND4 objbnd) =>
        Radius(flver) >= MapSkyDraw.MinRadius && MapSkyDraw.IsDome(MapModelPort.Describe(Ds3Model(objbnd, asset.Ds3Model)), Radius(flver));

    /// <summary>What the reports call an asset: its DS3 object, and what of it.</summary>
    private static string Label(Asset a) => a.LayersOf is { } sky ? Label(sky) + " see-through layers"
        : a.Pose >= 0 ? $"{a.Ds3Model} pose {a.Pose}" : a.Far ? a.View!.Name : a.Ds3Model;

    public static short DrawRowFor(float radius)
    {
        for (int i = 0; i < DrawBySize.Length; i++)
            if (radius < DrawBySize[i].Size)
                return (short)(FirstDrawRow + i);
        return (short)(FirstDrawRow + DrawBySize.Length - 1);
    }

    /// <summary>
    /// Adds the draw distance rows and one AssetEnvironmentGeometryParam row per converted object to the regulation
    /// (in memory; the caller saves it). Returns how many asset rows were added.
    /// </summary>
    public int AddRows(PARAM assetParam, PARAM? drawParam)
    {
        bool drawRows = false;
        if (drawParam is not null && (drawParam[MapDrawParams.TemplateRow] ?? drawParam.Rows.FirstOrDefault()) is { } drawTemplate)
        {
            drawParam.Rows.RemoveAll(r => r.ID >= FirstDrawRow && r.ID < FirstDrawRow + DrawBySize.Length);
            for (int i = 0; i < DrawBySize.Length; i++)
            {
                var row = new PARAM.Row(drawTemplate) { ID = FirstDrawRow + i, Name = $"DS3 object, size under {DrawBySize[i].Size:0}" };
                Set(row, "lv01_BorderDist", 99999f);
                Set(row, "lv01_PlayDist", 0f);
                Set(row, "drawDist", DrawBySize[i].Distance);
                Set(row, "drawFadeRange", DrawBySize[i].Fade);
                Set(row, "zSortOffsetForNoFarClipDraw", DrawBySize[i].Behind);
                Set(row, "tex_lv01_BorderDist", 256f);
                Set(row, "tex_lv01_PlayDist", 32f);
                Set(row, "IncludeLodMapLv", (sbyte)0);
                Set(row, "lodType", (byte)1);
                Set(row, "DistantViewModel_BorderDist", 99999f);
                Set(row, "DistantViewModel_PlayDist", 0f);
                Set(row, "isShadowOnly", (sbyte)0);
                Set(row, "drawOnlyReflectCam", (sbyte)0);
                drawParam.Rows.Add(row);
            }
            drawParam.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            drawRows = true;
        }

        var template = assetParam[TemplateRow] ?? assetParam.Rows.FirstOrDefault()
                       ?? throw new InvalidDataException("AssetEnvironmentGeometryParam has no rows to copy");
        var ours = _assets.Values.Select(a => a.Row).ToHashSet();
        assetParam.Rows.RemoveAll(r => ours.Contains(r.ID));
        int added = 0;
        // Fog walls use Elden Ring's own fog assets, whose rows are vanilla.
        bool noBreakField = false;
        foreach (var asset in _assets.Values.Where(a => a.Converted && a.Fog is null).OrderBy(a => a.Row))
        {
            var row = new PARAM.Row(template) { ID = asset.Row, Name = $"[DS3] {asset.Ds3Model}" };
            if (drawRows)
                Set(row, "refDrawParamId", drawParam[asset.DrawRow] is { } own ? own.ID : DrawRowFor(asset.Radius));
            Set(row, "hitCreateType", (sbyte)0);
            // Elden Ring's own moving assets (the door 219000, the lift 219020) have collision and behaviorType 0;
            // JortPob's still ones 1 with collision.
            // A ladder keeps 0 whatever its collision: every one of Elden Ring's 168 ladder rows (isLadder 1) has
            // behaviorType 0. Ladders got collision in #355 (2026-11-29) and with it behaviorType 1, and from then on
            // no ported ladder offered a climb, from the top or the bottom (Midir's o510701, Devin 6 and 8 Dec); before
            // #355 they had no collision, behaviorType 0, and could be climbed.
            Set(row, "behaviorType", (byte)(asset.Collision && !asset.Moving && !asset.Ladder ? 1 : 0));
            // A lift: the player rides it (DS3's ObjectParam isMoveObj, Elden Ring's lift 219020 has it too).
            Set(row, "isMoveObj", (byte)(asset.Moving && asset.MoveObj ? 1 : 0));
            // DS3's scripts register each ladder by its entity (Register Ladder, converted to Elden Ring's); the
            // asset row says the asset is one, as DS3's ObjectParam row did.
            Set(row, "isLadder", (byte)(asset.Ladder ? 1 : 0));
            // An object that breaks (Breaks): DS3's hit points and defence (the same fields in both games), and
            // behaviorType 0 like Elden Ring's own crates (AEG099_200, AEG001_290). Others keep the template's hp -1:
            // they never break. What breaking looks and sounds like, and the rest of DS3's settings: ObjectActs.
            if (asset.Breaks && asset.Collision)
            {
                Set(row, "hp", (short)Math.Clamp(asset.Hp, 1, short.MaxValue));
                Set(row, "defense", (ushort)Math.Clamp(asset.Defense, 0, ushort.MaxValue));
                Set(row, "isBreakByPlayerCollide", (byte)(asset.BreakByPlayerCollide ? 1 : 0));
                Set(row, "isAnimBreak", (byte)0);
                Set(row, "behaviorType", (byte)0);
            }
            else if (asset.Struck && asset.Collision)
            {
                // One a script waits to be struck, the illusory walls: DS3's rows give them no hit points at all (-1, some
                // have no row), Elden Ring's own walls (AEG257_035, AEG257_039), which run the same script, these.
                Set(row, "hp", StruckHp);
                Set(row, "defense", StruckDefense);
                Set(row, "behaviorType", (byte)0);
            }
            // Its own sound bank (aegGGG_NNN), loaded with it as Elden Ring's door and lift load theirs; the others
            // keep the template's.
            if (asset.SoundBankWritten)
                Set(row, "soundBankId", asset.SoundBank);
            // The sound of its breaking, in that bank (WriteSounds); the others keep the template's (none).
            if (asset.SoundBankWritten && asset.BreakSound >= 0 && asset.Breaks && asset.Collision)
            {
                if (row.Cells.Any(c => c.Def.InternalName == "soundBreakSEId"))
                    Set(row, "soundBreakSEId", asset.BreakSound);
                else if (!noBreakField)
                {
                    noBreakField = true;
                    Notes.Add("object sounds: Elden Ring's asset rows have no soundBreakSEId field; objects break silently");
                }
            }
            assetParam.Rows.Add(row);
            added++;
        }
        assetParam.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return added;
    }

    /// <summary>
    /// Adds every DS3 ObjActParam row at <see cref="ObjActBase"/> + its DS3 ID (ours from an earlier run replaced), as a
    /// copy of Elden Ring's door row with each field DS3 has of the same name (the two layouts differ only in the
    /// case of a few names and Elden Ring's added fields). The player's and object's animation IDs mean the same in
    /// both games (60000 open a door, 60200 pull a lever, 60080 open a chest; object animations 0 and 1). Changed:
    /// <list type="bullet">
    /// <item>an item requirement (spQualifiedType 1, a key) is dropped here and put back once the keys are ported and can be
    /// found (<see cref="DoorKeys"/>, a later step); the "only from this side" check (type 2) stays;</item>
    /// <item>DS3's "no flag" (-1) is Elden Ring's 0;</item>
    /// <item>a prompt row Elden Ring doesn't have becomes its door prompt (7200) or lever prompt (8301).</item>
    /// </list>
    /// Returns how many rows were added.
    /// </summary>
    public static int AddObjActRows(PARAM erParam, PARAM ds3Param, PARAM? actionButtons, List<string>? notes = null,
        ISet<int>? used = null)
    {
        int messages = 0;
        var template = erParam[ObjActTemplateRow] ?? erParam.Rows.FirstOrDefault() ?? throw new InvalidDataException("ObjActParam has no rows to copy");
        erParam.Rows.RemoveAll(r => r.ID >= ObjActBase && r.ID < ObjActBase + 5_000_000);
        var buttons = actionButtons?.Rows.Select(r => r.ID).ToHashSet();
        int added = 0, keys = 0, prompts = 0;
        foreach (var src in ds3Param.Rows.Where(r => r.ID > 0 && r.ID < 5_000_000))
        {
            var row = new PARAM.Row(template) { ID = (int)ObjActRow(src.ID), Name = $"[DS3] {src.ID} {src.Name}".TrimEnd() };
            foreach (var cell in row.Cells)
            {
                if (cell.Value is byte[])
                    continue;
                var from = src.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(cell.Def.InternalName, StringComparison.OrdinalIgnoreCase));
                if (from?.Value is null or byte[])
                    continue;
                try { cell.Value = System.Convert.ChangeType(from.Value, cell.Value.GetType()); }
                catch (Exception ex) when (ex is OverflowException or InvalidCastException or FormatException) { }
            }
            // The player's move, by the number DS3's has here (PlayerEventAnims.ObjectMoves).
            if ((int)Number(row, "playerAnimId") is > 0 and var move && PeoplePoses.Number(move) is var own && own != move)
                Set(row, "playerAnimId", own);
            for (int slot = 0; slot < Requirements.Length; slot++)
            {
                var (type, id) = Requirements[slot];
                bool key = Number(row, type) == KeyQualified;
                SetRequirement(row, slot, key ? 0 : (int)Number(row, type), key ? 0 : (int)Number(row, id));
                if (key)
                    keys++;
            }
            if (Number(row, "spQualifiedPassEventFlag") < 0)
                Set(row, "spQualifiedPassEventFlag", 0);
            // Text by number (MapText). The message shown when the action fails ("Does not open from this side",
            // "Locked") is DS3's event text: it names the copy of DS3's words. The prompt comes from the action
            // button row in Elden Ring, so DS3's "action enabled" message (10010400) gives way to the template's.
            var failed = (long)Number(row, "actionFailedMsgId");
            if (MapText.Message(failed) is var failedText && failedText != failed)
            {
                Set(row, "actionFailedMsgId", (int)failedText);
                messages++;
                used?.Add((int)failed);
            }
            if (template.Cells.FirstOrDefault(c => c.Def.InternalName == "actionEnableMsgId")?.Value is { } enable)
                Set(row, "actionEnableMsgId", enable);
            var button = (int)Number(row, "actionButtonParamId");
            if (buttons is not null && button > 0 && !buttons.Contains(button))
            {
                Set(row, "actionButtonParamId", button / 1000 % 10 == 8 ? 8301 : 7200);
                prompts++;
            }
            erParam.Rows.Add(row);
            added++;
        }
        erParam.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        notes?.Add($"ObjActParam: {added} DS3 rows at {ObjActBase:N0} + the DS3 ID ({keys} key requirements left to the door keys step; {prompts} prompts Elden Ring lacks use its door/lever prompt; {messages} \"can't do that\" messages name DS3's text)");
        return added;
    }

    /// <summary>An ObjAct row's two requirements, either of which is enough (what it asks for, and which).</summary>
    internal static readonly (string Type, string Id)[] Requirements = [("spQualifiedType", "spQualifiedId"), ("spQualifiedType2", "spQualifiedId2")];

    /// <summary>Requirement type 1: the player holds these goods (a key).</summary>
    internal const int KeyQualified = 1;

    /// <summary>
    /// Writes a requirement of an Elden Ring ObjAct row. Elden Ring's rows (data version 3) hold the two IDs a second time as
    /// 32-bit numbers at +0x38 and +0x3C, which Paramdex's def (version 2) still calls the padding "pad2", and its program
    /// reads those (2.7.2 +0x5bbc20: the 16-bit ones only from older data). Every vanilla row has its ID in both places,
    /// except IDs over 65,535, which only fit the second.
    /// </summary>
    internal static void SetRequirement(PARAM.Row row, int slot, int type, int id)
    {
        Set(row, Requirements[slot].Type, (byte)type);
        Set(row, Requirements[slot].Id, id is >= 0 and <= ushort.MaxValue ? id : 0);
        if (row.Cells.FirstOrDefault(c => c.Def.InternalName == "pad2") is { Value: byte[] { Length: >= 8 } wide } cell)
        {
            var copy = (byte[])wide.Clone();
            BitConverter.TryWriteBytes(copy.AsSpan(4 * slot, 4), id);
            cell.Value = copy;
        }
    }

    /// <summary>
    /// The SpEffects the ported ObjAct rows ask the player to have (spQualifiedType 2: DS3's one-way doors' 4150
    /// "inside of the door"). The field is 16 bits wide in both games (DS3 s16, Elden Ring u16), so a row can only
    /// name a SpEffect under 65,536: it cannot follow the scripts to the enemy port's rows at 700,000,000 + the ID.
    /// PR #260 tried that; the write threw ("too large for a UInt16"), the rows kept 4150 while DS3's door event
    /// (20005610) gave the player 700004150, and no one-way door opened from either side on any map (build log of
    /// 1.0.729: "ObjAct SpEffect checks: NOT moved"; the wider copy of the field was found later, see
    /// <see cref="SetRequirement"/>). So the scripts stay with the row instead
    /// (<see cref="MapEvents.SpEffectMap"/>): Elden Ring's own doors work the same way, 26 of its ObjAct rows ask
    /// for 4150 and its SpEffect 4150 is the same 3-second marker as DS3's.
    /// </summary>
    public static SortedSet<int> ObjActSpEffects(PARAM objAct)
    {
        var ids = new SortedSet<int>();
        foreach (var row in objAct.Rows.Where(r => r.ID >= ObjActBase && r.ID < ObjActBase + 5_000_000))
            foreach (var (type, id) in Requirements)
                if (Number(row, type) == SpEffectQualified && Number(row, id) is > 0 and <= ushort.MaxValue and var n)
                    ids.Add((int)n);
        return ids;
    }

    /// <summary>
    /// Gives every SpEffect a ported ObjAct row asks for (<see cref="ObjActSpEffects"/>) a row at that very ID: where
    /// Elden Ring has none, the enemy port's copy of DS3's row (<paramref name="ported"/>: 700,000,000 + the ID) is
    /// copied there. Elden Ring's own rows are never changed. Returns the IDs added.
    /// </summary>
    public static List<int> HomeObjActSpEffects(PARAM objAct, PARAM spEffects, Func<int, int> ported)
    {
        var added = new List<int>();
        foreach (var id in ObjActSpEffects(objAct))
        {
            if (spEffects[id] is not null || spEffects[ported(id)] is not { } source)
                continue;
            var row = new PARAM.Row(id, $"[DS3] {source.Name}", source.Def);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = source.Cells[i].Value is byte[] b ? b.Clone() : source.Cells[i].Value;
            spEffects.Rows.Add(row);
            added.Add(id);
        }
        if (added.Count > 0)
            spEffects.Rows.Sort((x, y) => x.ID.CompareTo(y.ID));
        return added;
    }

    /// <summary>ObjActParam spQualifiedType 2: the action needs the player to have the SpEffect in spQualifiedId.</summary>
    public const int SpEffectQualified = 2;

    private static void Set(PARAM.Row row, string field, object value)
    {
        var cell = row.Cells.FirstOrDefault(c => c.Def.InternalName == field);
        if (cell is not null)
            cell.Value = System.Convert.ChangeType(value, cell.Value.GetType());
    }

    public const string SoundReportFile = "object-sounds.tsv";

    /// <summary>
    /// Builds every sounding object's bank (<see cref="ObjectSoundBanks"/>) and lists them in the game's sound index,
    /// before <see cref="WriteParams"/> (which names a bank in an asset's row only when it was written). After
    /// port-weapons, whose sound index this adds to. Writes Work\reports\object-sounds.tsv: one line per object.
    /// </summary>
    public string WriteSounds()
    {
        var moving = _assets.Values.Where(a => a.Converted && a.Moving && a.Sounds.Count > 0).ToList();
        var breaking = _assets.Values.Where(a => a.Converted && a.Fog is null && a.Breaks && a.Collision).ToList();
        if (moving.Count + breaking.Count == 0)
            return "object sounds: no object plays a DS3 sound";
        var notes = new List<string>();
        var banks = ObjectSoundBanks.Create(_ctx, _ds3, _er, notes);
        if (banks is null)
            return string.Join("; ", notes);
        // The sound of breaking: DS3 plays the event named after the object alone (o001080000 for the crate o001080)
        // when it breaks, with no row or animation naming it; Elden Ring's row names a g sound of the asset's bank
        // (its own crate AEG099_200: bank 840005, soundBreakSEId 840005000). So each breaking object whose event
        // DS3 has gets it in its bank, after the sounds its animations play.
        var breakSounds = new Dictionary<Asset, (int Ds3Id, int ErId)>();
        int noBreakEvent = 0;
        foreach (var asset in breaking)
        {
            if (ObjectSounds.BreakSound(asset.Ds3Model) is not { } ds3Id || !banks.Known(ds3Id))
            {
                noBreakEvent++;
                continue;
            }
            bool plays = asset.Moving && asset.Sounds.Count > 0;
            int bank = plays ? asset.SoundBank : ObjectSounds.BankOf(FirstSoundGroup, asset.Index);
            if (plays && asset.Sounds.TryGetValue(ds3Id, out int played))
                breakSounds[asset] = (ds3Id, played);
            else if (!plays || asset.Sounds.Count < ObjectSounds.MaxPerAsset)
            {
                asset.SoundBank = bank;
                breakSounds[asset] = (ds3Id, ObjectSounds.SoundId(bank, plays ? asset.Sounds.Count : 0));
            }
        }
        var sounding = moving.Concat(breakSounds.Keys).Distinct().OrderBy(a => a.Index).ToList();
        int written = 0, sounds = 0, looping = 0, breakWritten = 0;
        var report = new StringBuilder("DS3 object\tasset\tbank\tsounds wanted\tsounds ported\tlooping\tresult\tDS3 sound -> Elden Ring sound\tbreak sound\n");
        foreach (var asset in sounding)
        {
            var list = (asset.Moving ? asset.Sounds : new Dictionary<int, int>()).OrderBy(kv => kv.Value).Select(kv => (kv.Key, kv.Value)).ToList();
            if (breakSounds.TryGetValue(asset, out var breakSound) && !list.Contains(breakSound))
                list.Add(breakSound);
            ObjectSoundBanks.BankResult result;
            try
            {
                result = banks.Build(asset.SoundBank, list);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                result = new ObjectSoundBanks.BankResult($"FAILED: {ex.Message}", [], [], null);
            }
            asset.SoundBankWritten = result.File is not null;
            asset.SoundNote = result.Log;
            asset.BreakSound = asset.SoundBankWritten && breakSounds.TryGetValue(asset, out var b) && result.Ported.Contains(b.Ds3Id) ? b.ErId : -1;
            if (asset.BreakSound >= 0)
                breakWritten++;
            if (asset.SoundBankWritten)
            {
                written++;
                sounds += result.Ported.Count;
                looping += result.Looping.Count;
            }
            report.Append(string.Join('\t', asset.Ds3Model, asset.Name, ObjectSounds.BankName(asset.SoundBank), list.Count, result.Ported.Count, result.Looping.Count,
                Clean(result.Log), string.Join(" ", list.Select(s => $"{ObjectSounds.Ds3Name(s.Key)}->{ObjectSounds.ErName(s.Value)}{(result.Ported.Contains(s.Key) ? "" : "(silent)")}")),
                asset.BreakSound >= 0 ? ObjectSounds.ErName(asset.BreakSound) : breakSounds.ContainsKey(asset) ? "not ported" : "")).Append('\n');
        }
        File.WriteAllText(_ctx.WorkPath("reports", SoundReportFile), report.ToString());
        string index;
        try { index = banks.Finish(_er); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { index = $"index: FAILED ({ex.Message})"; }
        var silent = sounding.Where(a => !a.SoundBankWritten).Select(a => a.Ds3Model).ToList();
        return $"object sounds: {written} of {sounding.Count} sounding objects got a bank ({sounds} DS3 sounds, {looping} looping, copied from {banks.TemplateName}, " +
               $"groups from aeg{FirstSoundGroup:D3}), break sounds: {breakWritten} of {breaking.Count} breaking objects ({noBreakEvent} have no DS3 break event, " +
               $"{breakSounds.Count - breakWritten} not ported), {index}" + (silent.Count > 0 ? $"; silent: {string.Join(" ", silent.Take(8))}" : "") +
               $" (Work\\reports\\{SoundReportFile})";
    }

    /// <summary>Writes the rows into the mod's regulation. Throws when it can't: the caller then takes the assets out of the maps.</summary>
    public string WriteParams()
    {
        var regulation = ActionButtons.LoadRegulation(_ctx);
        var assetParam = regulation.Get("AssetEnvironmentGeometryParam") ?? throw new InvalidDataException("Elden Ring has no AssetEnvironmentGeometryParam");
        PARAM? drawParam = null;
        try { drawParam = regulation.Get(MapDrawParams.ParamName); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Notes.Add($"PartsDrawParam unavailable ({ex.Message}); objects keep row {TemplateRow}'s draw distance"); }
        var hadTemplate = assetParam[TemplateRow] is not null;
        var added = AddRows(assetParam, drawParam);
        var objActNotes = new List<string>();
        if (Ds3ObjActParam is not null)
        {
            var objAct = regulation.Get("ObjActParam") ?? throw new InvalidDataException("Elden Ring has no ObjActParam");
            PARAM? buttons = null;
            try { buttons = regulation.Get("ActionButtonParam"); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { objActNotes.Add($"ActionButtonParam unreadable ({ex.Message}); ObjAct prompts kept as DS3's"); }
            AddObjActRows(objAct, Ds3ObjActParam, buttons, objActNotes);
        }
        regulation.Save(_ctx.ModPath("regulation.bin"));
        return $"object params: {added} AssetEnvironmentGeometryParam rows (copies of row {(hadTemplate ? TemplateRow : assetParam.Rows[0].ID)}), "
               + (drawParam is null ? "no draw distance rows" : $"draw distance rows {FirstDrawRow}-{FirstDrawRow + DrawBySize.Length - 1} by size")
               + (_assets.Values.Where(a => a.Converted && a.Dome).Select(a => $"{Label(a)} ({a.Radius / 1000:0.0} km, row {a.DrawRow}{(a.OtherState ? ", a later state's: behind every other sky" : "")})").ToList() is { Count: > 0 } skies
                   ? $"; skies drawn first, in Elden Ring's sky phase: {string.Join(", ", skies)}" : "")
               + string.Concat(objActNotes.Select(n => "\n  " + n));
    }

    /// <summary>Takes every ported object out of a written map file (when their param rows couldn't be written).</summary>
    public static int Strip(PorterContext ctx, MapId erId)
    {
        var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(erId)));
        if (!File.Exists(path))
            return 0;
        var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
        var removed = Strip(msb);
        if (removed > 0)
            File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
        return removed;
    }

    /// <summary>Removes the asset parts and whatever names them; returns how many parts went.</summary>
    public static int Strip(MSBE msb)
    {
        var gone = msb.Parts.Assets.Select(a => a.Name).ToHashSet(StringComparer.Ordinal);
        if (gone.Count == 0)
            return 0;
        msb.Parts.Assets.Clear();
        msb.Models.Assets.Clear();
        foreach (var region in msb.Regions.GetEntries().Where(r => r.ActivationPartName is not null && gone.Contains(r.ActivationPartName)))
            region.ActivationPartName = null;
        msb.Events.ObjActs.RemoveAll(e => e.ObjActPartName is not null && gone.Contains(e.ObjActPartName));
        msb.Events.Treasures.RemoveAll(e => e.TreasurePartName is not null && gone.Contains(e.TreasurePartName));
        foreach (var e in msb.Events.GetEntries().Where(e => e.PartName is not null && gone.Contains(e.PartName)))
            e.PartName = null;
        return gone.Count;
    }

    // ---- Files and reports ----

    /// <summary>Deletes the asset files an earlier run wrote (listed in <see cref="ManifestFile"/>).</summary>
    public static void CleanOutputs(PorterContext ctx)
    {
        ObjectSoundBanks.Clean(ctx);
        var manifest = ctx.ModPath(ManifestFile);
        if (!File.Exists(manifest))
            return;
        foreach (var line in File.ReadAllLines(manifest))
        {
            if (!line.StartsWith("/asset/aeg/", StringComparison.OrdinalIgnoreCase) || line.Contains(".."))
                continue;
            try
            {
                var path = ctx.ModPath(MapPorter.ModParts(line));
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"  could not delete {line}: {ex.Message}");
            }
        }
        File.Delete(manifest);
        var table = ctx.ModPath(TableFile);
        if (File.Exists(table))
            File.Delete(table);
    }

    /// <summary>
    /// Writes the file list (for the next run's clean-up), darksign_objects.tsv (DS3 model -> asset, for the F1 menu
    /// and later port steps) and the report Work\reports\object-port.tsv (one line per model: what its objbnd holds,
    /// what was converted and why collision was or wasn't), and returns a summary.
    /// </summary>
    public string WriteReports()
    {
        // A partial run adds to what earlier runs wrote.
        var manifest = _ctx.ModPath(ManifestFile);
        var files = File.Exists(manifest) ? File.ReadAllLines(manifest).ToHashSet(StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);
        files.UnionWith(_written);
        File.WriteAllLines(manifest, files.Order(StringComparer.Ordinal));

        var tried = _assets.Values.Where(a => a.Tried && !a.Spare).OrderBy(a => a.Index).ToList();
        File.WriteAllLines(_ctx.ModPath(TableFile),
            ["# DS3 object\tElden Ring asset\tasset row\tcollision (written by DarkSignPorter port-maps)",
             .. tried.Where(a => a.Converted && a.Pose < 0 && !a.Far && a.LayersOf is null).Select(a => $"{a.Ds3Model}\t{a.PlacedModel}\t{a.PlacedRow}\t{(a.Collision ? 1 : 0)}")]);

        var report = new StringBuilder("DS3 object\tasset\tparts placed\tresult\tmeshes\tdummy points\tradius\tcollision\tanimated\tmoves in Elden Ring\tlift\tbreaks\tladder\tObjAct target\ttextures\tobjbnd holds\n");
        foreach (var a in tried)
            report.Append(string.Join('\t', Label(a), a.PlacedModel, a.Placed, a.Converted ? a.Invisible ? "ok, nothing to draw" : "ok" : "FAILED: " + Clean(a.Failure), a.Meshes, a.Dummies,
                a.Radius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Clean(a.CollisionNote), a.Animated ? 1 : 0,
                a.Moving ? "yes: " + Clean(a.MovingNote) : Clean(a.MovingNote), a.MoveObj ? 1 : 0,
                a.Breaks && a.Collision ? $"yes: hp {a.Hp}, defence {a.Defense}" + (a.Invisible ? ", invisible" : "") + (a.BreakNote.Length > 0 ? ", " + Clean(a.BreakNote) : "")
                    : a.BrokenByScript && a.Moving ? "by its script's animation" + (a.Struck ? ", when struck" : "")
                    : a.Breakable ? "1 (does not break here)" : "0",
                a.Ladder ? 1 : 0, a.ObjActTarget ? 1 : 0, a.Textures.Count, Clean(a.Contents))).Append('\n');
        File.WriteAllText(_ctx.WorkPath("reports", ReportFile), report.ToString());

        var failed = tried.Where(a => !a.Converted).ToList();
        var summary = $"object port: {tried.Count(a => a.Converted)} of {tried.Count} DS3 object models are Elden Ring assets "
                      + $"{AssetName(FirstGroup, 0)} and up ({tried.Count(a => a.Collision)} with collision, "
                      + $"{tried.Count(a => a.Converted && a.Breaks && a.Collision)} break as in DS3 ({tried.Count(a => a.Converted && a.Breaks && a.Pieces > 0)} into pieces, {tried.Count(a => a.Converted && a.Breaks && a.PieceBodies > 0)} with falling piece collision, {tried.Count(a => a.Converted && a.Invisible)} invisible), "
                      + $"{tried.Count(a => a.Converted && a.Breakable && !(a.Breaks && a.Collision) && !(a.BrokenByScript && a.Moving))} that break in DS3 don't here; "
                      + $"{tried.Count(a => a.Converted && a.Struck && a.Collision && !a.Breaks)} of {tried.Count(a => a.Converted && a.Struck && !a.Breaks)} illusory walls (a script waits for a blow) can be struck, "
                      + $"{tried.Count(a => a.Converted && a.BrokenByScript && a.Moving)} of {tried.Count(a => a.Converted && a.BrokenByScript)} that a script breaks by an animation play it; "
                      + $"{tried.Count(a => a.Converted && a.Ladder && a.Collision)} of {tried.Count(a => a.Converted && a.Ladder)} ladders with collision; "
                      + $"{tried.Count(a => a.Moving)} move: doors, levers, lifts ({tried.Count(a => a.Moving && a.MoveObj)} lifts, {tried.Count(a => a.Moving && a.MovingBodies > 0)} with moving collision), "
                      + $"{tried.Count(a => a.Converted && a.Animated && !a.Moving && a.Pose < 0)} animated ones stand still, "
                      + $"{tried.Count(a => a.CutscenePosed)} of {tried.Count(a => a.CutsceneBones)} that DS3's cutscenes move by their bones have bones for them without moving in play "
                      + $"({tried.Count(a => a.CutsceneBones && a.Moving)} more move in play), "
                      + $"{tried.Count(a => a.Converted && a.Pose >= 0)} posed copies of corpses, "
                      + $"{tried.Count(a => a.Fog is not null)} fog walls as Elden Ring's own fog assets: "
                      + $"{string.Join(", ", tried.Where(a => a.Fog is not null).Select(a => $"{a.Ds3Model} -> {a.PlacedModel} x{a.Fog!.Scale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}"))}); "
                      + $"report Work\\reports\\{ReportFile}";
        if (tried.Where(a => a.Converted && a.Invisible).ToList() is { Count: > 0 } unseen)
            summary += $"\n  {unseen.Count} objects have nothing to draw and are placed unseen, for the prompts, items, messages and effects that hang on them ({unseen.Sum(a => a.Placed)} parts): "
                       + string.Join(", ", unseen.OrderByDescending(a => a.Placed).Select(a => $"{Label(a)} x{a.Placed}{(a.Collision ? " solid" : "")}{(a.Moving ? " moving" : "")}"));
        if (_models.FarFogs.Drawn.Count + _models.FarFogs.Kept.Count > 0)
            summary += "\n  objects' " + _models.FarFogs.Summary;
        if (failed.Count > 0)
            summary += $"\n  FAIL {failed.Count} object models not converted: "
                       + string.Join("; ", failed.GroupBy(a => a.Failure ?? "?").OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} x {g.Key}"));
        var noCollision = tried.Where(a => a.Converted && !a.Collision && a.CollisionNote.StartsWith("not converted")).ToList();
        if (noCollision.Count > 0)
            summary += $"\n  note: {noCollision.Count} standing objects have no collision (DS3's file didn't convert): e.g. {noCollision[0].Ds3Model}: {noCollision[0].CollisionNote}";
        var still = tried.Where(a => a.Converted && a.Animated && !a.Moving && a.MovingNote.StartsWith("stands still: ") && !a.Breakable && !a.Ladder).ToList();
        if (still.Count > 0)
            summary += $"\n  note: {still.Count} animated objects couldn't be made to move: "
                       + string.Join("; ", still.GroupBy(a => a.MovingNote).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Count()} x {g.Key} (e.g. {g.First().Ds3Model})"));
        foreach (var note in Notes.Distinct())
            summary += "\n  note: " + note;
        return summary;
    }

    private static string Clean(string? s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}
