using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How DS3's objects act when something touches, hits or burns them. DS3 says it in each model's ObjectParam row; a
/// ported object's asset row (<see cref="ObjectPort.AddRows"/>) took only the hit points, the defence and "a player
/// walking into it breaks it", and kept everything else from the stone ruin it is copied from. So nothing burned, a big
/// enemy or a character standing on it broke nothing, breaking raised one dust cloud for every object and no noise, the
/// pieces faded away, every chair threw a blade back like stone and sounded like its collision mesh, enemies took a
/// chair for a gap in their way, and 2,400 candlesticks, tubs and chains pushed the camera (all before this step).
/// <para>
/// Both programs keep a row's values the same way: a getter for each field, in the same order. Read side by side
/// (DS3 1.15.2 +0x65fe50 to +0x660780, Elden Ring 2.7.2 +0x6c4f60 to +0x6c60a0) they say what the DS3 fields are that
/// Paramdex (soulsmods, see CREDITS.md) has no name for: Unk20 is the pathfinding flag, Unk22 the collision type,
/// Unk32/33 how long the pieces stay, mapRelated "it burns", UnkBool3 "it breaks when stood on", IsBreakByCollide2
/// "an enemy walking into it breaks it".
/// </para>
/// <list type="bullet">
/// <item><b>Fire.</b> Elden Ring still has DS3's burning (+0x6bdb9f, +0x694cd0), although only one of its own 24,106
/// rows is set to burn (60 seconds, DS3's flames 130000): a fire hit lights the object, its effects burn on its dummy polys 200 to 203, its broken pieces go on burning,
/// and once it has burned for <c>burnBulletDelayTime</c> it fires bullets that light the objects next to it.</item>
/// <item><b>Camera.</b> DS3's collision types 1 and 2 leave out the group the following camera feels its way with (47;
/// ChrExFollowCam +0x515790), as Elden Ring's type 13 does (91; +0x3b8780), which 1,356 of its own 2,968 breakable
/// objects have. The other types differ in groups nobody has named, or are on nine parts, and stay ordinary.</item>
/// </list>
/// Not ported: "arrows fly through it" (Elden Ring's setting is an enumeration nobody has read yet) and the sound of
/// touching a chain (contactSeId), both of which need more than the row.
/// </summary>
public static class ObjectActs
{
    public const string Ds3ParamName = "ObjectParam", ErParamName = "AssetEnvironmentGeometryParam";

    /// <summary>The effect both programs play for a breaking object that names none (DS3 +0xe69911, Elden Ring +0xd9c6c4).</summary>
    public const int DefaultBreakEffect = 810030;

    /// <summary>How many fires, delays and bullets a row has, in both games.</summary>
    private const int Fires = 4;

    /// <summary>Elden Ring's collision type of an object the camera passes through.</summary>
    public const int NoCameraCollision = 13;

    // Paramdex's names for the DS3 fields (its DS3 definition); the ones in Always, Breaking and Burning are copied as they are.
    private const string Material = "materialId", Collision = "Unk22", Path = "Unk20", Noise = "aiSoundParamId", BreakEffect = "breakSfxId", IsBurn = "mapRelated";

    /// <summary>Copied for every object.</summary>
    private static readonly (string Ds3, string Er)[] Always =
    [
        ("isAttackBacklash", "isAttackBacklash"),
        ("isAnimPauseOnRemoPlay", "isAnimPauseOnRemoPlay"),
        ("HavokSystem_Wind", "windEffectType_0"), ("HavokSystem_BreakObj", "windEffectType_1"),
        ("WindEffectRate", "windEffectRate_0"), ("Unk7", "windEffectRate_1"),
    ];

    /// <summary>Copied for an object that breaks here.</summary>
    private static readonly (string Ds3, string Er)[] Breaking =
    [
        ("IsBreakByCollide2", "isBreakByEnemyCollide"), ("UnkBool3", "isBreak_ByChrRide"),
        ("isDisableBreakForFirstAppear", "isDisableBreakForFirstAppear"),
        ("breakObjRate", "breakStopTime"), ("behParamId0", "breakSfxCpId"),
        ("Unk32", "FragmentInvisibleWaitTime"), ("Unk33", "FragmentInvisibleTime"),
    ];

    /// <summary>Copied for an object that burns.</summary>
    private static readonly (string Ds3, string Er)[] Burning =
    [
        ("burnLifeTime", "burnTime"), ("breakUpdate", "burnBraekRate"),
        ("burnInterval", "burnBulletInterval"), ("BurnBehaviorTime", "burnBulletDelayTime"),
        .. Enumerable.Range(0, Fires).SelectMany(i => new[]
        {
            ($"BurnTimeBegin{i}", Numbered("burnSfxDelayTimeMin", i)), ($"BurnTimeEnd{i}", Numbered("burnSfxDelayTimeMax", i)),
        }),
    ];

    // Elden Ring numbers its four fires "", _1, _2 and _3.
    private static string Numbered(string field, int i) => i == 0 ? field : $"{field}_{i}";

    private static int Ds3(PARAM.Row row, string field) => ParamDefaults.Int(row, field);

    private static IEnumerable<int> FireEffects(PARAM.Row ds3) => Enumerable.Range(0, Fires).Select(i => Ds3(ds3, $"burnVfxId{i}"));
    private static IEnumerable<int> FireBullets(PARAM.Row ds3) => Enumerable.Range(0, Fires).Select(i => Ds3(ds3, $"burnBehaviorId{i}"));

    private static bool Breaks(PARAM.Row ds3) => Ds3(ds3, "HP") > 0;

    /// <summary>DS3 burns it, and something comes of it: it shows, spreads or breaks (its bonfires burn with nothing to see).</summary>
    private static bool Burns(PARAM.Row ds3) =>
        Ds3(ds3, IsBurn) > 0 && (Breaks(ds3) || FireEffects(ds3).Concat(FireBullets(ds3)).Any(id => id > 0));

    /// <summary>The DS3 effects objects play when they break or burn, for port-weapons to convert (every row's: 46, of which placed objects name 34).</summary>
    public static SortedSet<int> WantedEffects(PARAM ds3) =>
        [.. ds3.Rows.Where(Breaks).Select(r => BreakEffectOf(r)).Concat(ds3.Rows.Where(Burns).SelectMany(FireEffects)).Where(id => id > 0)];

    /// <summary>The DS3 behaviour rows burning objects light their neighbours with (9950), for the enemy params step to port.</summary>
    public static SortedSet<int> WantedBehaviors(PARAM ds3) => [.. ds3.Rows.Where(Burns).SelectMany(FireBullets).Where(id => id > 0)];

    private static int BreakEffectOf(PARAM.Row ds3) => Ds3(ds3, BreakEffect) is >= 0 and var own ? own : DefaultBreakEffect;

    /// <summary>
    /// The pathfinding flag before and after breaking: 1 = enemies path through it, breaking it (gone once broken), 2 and
    /// 3 = never through, 4 = not until it is broken. Elden Ring has no 4, but a flag of its own for the broken object
    /// (DS3 +0xdc5760, Elden Ring +0xc30db0).
    /// </summary>
    public static (int Whole, int Broken) PathFlags(int ds3) => ds3 switch
    {
        1 => (1, 0),
        2 or 3 => (ds3, ds3),
        4 => (2, 0),
        _ => (0, 0),
    };

    /// <summary>What <see cref="Fill"/> asks the rest of the port for: DS3's number to the ported one, null (or 0 for a noise) when there is none.</summary>
    public sealed record Ported(Func<int, int?> Effect, Func<int, int?> Behavior, Func<int, int> Noise);

    /// <summary>What the rows were given, counted in models and in placed objects.</summary>
    public sealed class Tally
    {
        private readonly SortedDictionary<string, (int Models, int Parts)> _done = new(StringComparer.Ordinal);
        public SortedSet<int> NoEffect { get; } = [];
        public SortedSet<int> NoBehavior { get; } = [];

        public void Add(string what, int parts) => _done[what] = _done.TryGetValue(what, out var had) ? (had.Models + 1, had.Parts + parts) : (1, parts);
        public int Models(string what) => _done.GetValueOrDefault(what).Models;

        public string Summary => string.Join(", ", _done.Select(d => $"{d.Value.Models} {d.Key} ({d.Value.Parts:N0} placed)"))
            + (NoEffect.Count == 0 ? "" : $"; FAIL {NoEffect.Count} effects not converted (run port-weapons again): {string.Join(" ", NoEffect.Take(12))}")
            + (NoBehavior.Count == 0 ? "" : $"; FAIL no fire spreads by DS3's behaviours {string.Join(" ", NoBehavior.Take(8))}, which weren't ported");
    }

    /// <summary>
    /// Gives an asset row its object's DS3 settings. <paramref name="solid"/>: it has collision here;
    /// <paramref name="breaks"/>: it breaks here (<see cref="ObjectPort.Asset.Breaks"/> with collision);
    /// <paramref name="near"/>: it isn't the copy drawn as another map's far scenery.
    /// </summary>
    public static void Fill(PARAM.Row er, PARAM.Row ds3, bool solid, bool breaks, bool near, Ported ported, Tally tally, int parts = 1)
    {
        void Set(string field, double value) => ParamDefaults.Set(er, field, value);
        void Copy((string Ds3, string Er)[] fields)
        {
            foreach (var (from, to) in fields)
                ParamDefaults.Copy(ds3, from, er, to);
        }
        // An effect that wasn't converted leaves the field alone: Elden Ring's own dust, or no fire.
        void Effect(string field, int id)
        {
            if (ported.Effect(id) is { } own)
                Set(field, own);
            else
                tally.NoEffect.Add(id);
        }

        Copy(Always);
        if (Ds3(ds3, "isAttackBacklash") == 0)
            tally.Add("don't throw a blade back", parts);
        // -1 keeps what the collision mesh says, as DS3's floor sounds do.
        if (Ds3(ds3, Material) is >= 0 and var material)
            Set("overrideMaterialId", HitMaterials.Map((uint)material));
        if (solid)
        {
            if (Ds3(ds3, Collision) is 1 or 2)
            {
                Set("collisionType", NoCameraCollision);
                tally.Add("let the camera pass", parts);
            }
            var (whole, broken) = PathFlags(Ds3(ds3, Path));
            Set("navimeshFlag", whole);
            Set("navimeshFlag_after", broken);
            if (whole > 0)
                tally.Add(whole == 1 ? "are paths enemies break through" : "are walls to enemies' paths", parts);
        }
        if (breaks)
        {
            Copy(Breaking);
            Effect("breakSfxId", BreakEffectOf(ds3));
            Set("BreakAiSoundID", ported.Noise(Ds3(ds3, Noise)));
            tally.Add("break with DS3's dust and noise", parts);
            if (Ds3(ds3, "IsBreakByCollide2") > 0)
                tally.Add("are smashed by enemies", parts);
            if (Ds3(ds3, "UnkBool3") > 0)
                tally.Add("break when stood on", parts);
        }
        if (solid && near && Burns(ds3))
        {
            Copy(Burning);
            Set("isBurn", 1);
            // The program lights nothing of behaviorType 1, the still objects' (+0x6bab80); its own burnable setting is 0.
            Set("behaviorType", 0);
            foreach (var (id, i) in FireEffects(ds3).Select((id, i) => (id, i)).Where(f => f.id > 0))
                Effect(Numbered("burnSfxId", i), id);
            foreach (var (id, i) in FireBullets(ds3).Select((id, i) => (id, i)).Where(f => f.id > 0))
                if (ported.Behavior(id) is { } own)
                    Set(Numbered("burnBulletBehaviorId", i), own);
                else
                    tally.NoBehavior.Add(id);
            tally.Add("burn", parts);
        }
    }

    /// <summary>Every field name above that a game's table doesn't have: Paramdex renamed one, and the setting would be lost silently.</summary>
    public static List<string> MissingFields(PARAM er, PARAM ds3)
    {
        var fields = Always.Concat(Breaking).Concat(Burning).ToList();
        var ds3Fields = fields.Select(f => f.Ds3).Concat([Material, Collision, Path, Noise, BreakEffect, IsBurn, "HP"])
            .Concat(Enumerable.Range(0, Fires).SelectMany(i => new[] { $"burnVfxId{i}", $"burnBehaviorId{i}" }));
        var erFields = fields.Select(f => f.Er).Concat(["overrideMaterialId", "collisionType", "navimeshFlag", "navimeshFlag_after", "breakSfxId", "BreakAiSoundID", "isBurn", "behaviorType"])
            .Concat(Enumerable.Range(0, Fires).SelectMany(i => new[] { Numbered("burnSfxId", i), Numbered("burnBulletBehaviorId", i) }));
        return [.. Missing(ds3, ds3Fields).Select(f => $"DS3's {f}"), .. Missing(er, erFields).Select(f => $"Elden Ring's {f}")];

        static IEnumerable<string> Missing(PARAM param, IEnumerable<string> fields) =>
            param.Rows.FirstOrDefault() is { } row ? fields.Where(f => ParamDefaults.Cell(row, f) is null) : [];
    }

    /// <summary>The port step: every ported object's row, once the enemies' step has ported the bullets fires spread with.</summary>
    public static string Apply(PorterContext ctx, IEnumerable<ObjectPort.Asset> assets)
    {
        var ds3Store = ctx.LoadParams(PorterGame.DarkSouls3);
        var ds3 = ds3Store.Get(Ds3ParamName) ?? throw new InvalidDataException($"DS3 has no {Ds3ParamName}");
        var regulation = ActionButtons.LoadRegulation(ctx);
        var er = regulation.Get(ErParamName) ?? throw new InvalidDataException($"Elden Ring has no {ErParamName}");
        PARAM? erNoise = regulation.Get(AttackNoise.Param), ds3Noise = ds3Store.Get(AttackNoise.Param);
        var effects = MapSfx.ReadTable(ctx);
        var behaviors = Ds3Ids.ReadTable(ctx, Ds3Ids.ScriptBehaviorsFile);
        var ported = new Ported(id => effects.TryGetValue(id, out var own) ? own : null, id => behaviors.TryGetValue(id, out var own) ? (int)own : null,
            id => AttackNoise.Port(erNoise, ds3Noise, id));
        var tally = new Tally();
        foreach (var asset in assets.Where(a => a.Converted && a.Fog is null))
            if (ObjectSfx.ModelNumber(asset.Ds3Model) is >= 0 and var model && ds3[model] is { } source && er[asset.Row] is { } row)
                Fill(row, source, asset.Collision, asset.Breaks && asset.Collision, !asset.Far, ported, tally, asset.Placed);
        regulation.Save(ctx.ModPath("regulation.bin"));
        return $"object behaviour: {tally.Summary}" + (MissingFields(er, ds3) is { Count: > 0 } missing ? $"; FAIL no such field: {string.Join(", ", missing)}" : "");
    }
}
