using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Ports DS3 bullets (projectiles) into Elden Ring's Bullet param under new IDs: the Moonlight Greatsword's wave, the
/// frost Friede's scythes throw along the ground, the Dragonslayer Swordspear's lightning, a Crystal Sage's Rapier
/// soul dart. A move fires one through a behaviour row (BehaviorParam_PC refType 1) that names the bullet; DS3's IDs
/// name unrelated Elden Ring bullets (or none), so until now the row was replaced by the template weapon's or left
/// out, and no DS3 weapon threw anything.
/// <para>Elden Ring's bullet struct is DS3's with fields added at the end and a few bits regrouped, under the
/// official field names (Paramdex's DS3 names are community guesses), so the copy goes field by field in struct
/// order: the same field under its Elden Ring name. What a bullet references is ported with it: its effects (FXR,
/// filled in by <see cref="Bind"/> once the effect port has run), its attack (AtkParam_Pc), the SpEffects it gives
/// the shooter and the target, and the bullets it turns into on hit or emits as it flies. Elden Ring-only fields
/// take the value most Elden Ring bullets have.</para>
/// Method (RULE 3): which fields tie a bullet to its effects, attack and follow-up bullets follows sn0wsh00's
/// Elden Ring bullet articles (Nexus Mods article 396) and Paramdex's defs for both games.
/// </summary>
public sealed class BulletPort
{
    /// <summary>
    /// A DS3 bullet event (TAE type 2) in Elden Ring's layout. Both games start the same: dummy poly, an index, the
    /// behaviour judge, attachment type, enable, state info (DSAnimStudio's TAE templates for both games, RULE 3).
    /// The four bytes at offset 16 differ. Every DS3 player bullet event but seven has FF FF 00 00 there (a short of
    /// -1); Elden Ring's 2,106 never do: its byte 16 is 0, 1 or 2, and its byte 18 is FF (none) in more than half of
    /// them (survey: attack-events). Copied as they were, a ported event carried a value Elden Ring never uses in
    /// byte 16 and 0 where it means "none" with FF, so the four bytes are written the way most of Elden Ring's own are.
    /// </summary>
    internal static byte[] ConvertEvent(byte[] ds3)
    {
        var er = (byte[])ds3.Clone();
        if (er.Length < 20)
            return er;
        er[16] = 0;
        er[17] = 0;
        er[18] = 0xFF;
        er[19] = 0;
        return er;
    }

    /// <summary>First ID of the ported bullets; Elden Ring's own stop far below.</summary>
    public const int FirstNewId = 69_000_000;

    internal static readonly string[] Ds3EffectFields = ["sfxIdBullet", "sfxIdHit", "sfxIdFlick"];
    internal static readonly string[] Ds3BulletFields = ["hitBulletId", "bulletEmitter_bulletId"];
    internal static readonly string[] Ds3SpEffectFields = ["spEffectIdForShooter", "spEffectId0", "spEffectId1", "spEffectId2", "spEffectId3", "spEffectId4"];
    internal const string Ds3AttackField = "atkBullet_Id";

    // DS3 field -> Elden Ring field at the same place in the struct, where the names differ. Fields with the same
    // name (ignoring case) are copied as they are.
    private static readonly (string Ds3, string Er)[] Renamed =
    [
        ("homingStopRange", "hormingStopRange"), ("homingOffsetRange", "hormingOffsetRange"),
        ("magicDamageDamp", "spelDamageDamp"), ("prevVellocityDirRate", "prevVelocityDirRate"),
        ("IsUseShardHitList", "isUseSharedHitList"),
        // Three flags Paramdex's DS3 def names after a guess at another bit: matched by place in the struct, not by
        // name (see the note under Shared).
        ("IsInheritLifeToChild", "isInheritSfxToChild"), ("IsPosHitBullet", "isInheritSpeedToChild"), ("IsLockModule", "isEnableAutoHoming"),
        ("bulletHitType0", "bulletSfxDeleteType_byHit"), ("bulletHitType1", "bulletSfxDeleteType_byLifeDead"),
        ("SpHomingYAngle", "targetYOffsetRange"), ("rand_ShootAngleXZ", "shootAngleYMaxRandom"), ("rand_ShootANgleY", "shootAngleXMaxRandom"),
        ("bulletEmitter_ShootInterval0", "intervalCreateTimeMin"), ("bulletEmitter_InitInterval", "intervalCreateTimeMax"),
        ("SpHomingYAngleForEnemy", "predictionShootObserveTime"), ("bulletEmitter_ShootInterval1", "intervalCreateWaitTime"),
        ("LaunchType", "sfxPostureType"), ("EmittePosRadius", "randomCreateRadius"), ("subLife", "lifeRandomRange"),
        ("subHomingAngle", "homingAngleX"),
        // Three more flags by place (0x9C bit 6, 0xC3 bits 1 and 6), read by the same functions in both programs (DS3
        // 1.15.2 +0x97c6d2, +0x979d21, +0x9754b1; Elden Ring 2.7.2 +0x39c6a7, +0x398c59, +0x392dc1): beams that start
        // where their owner looks, arrows and breath that leave no hit effect on what they go through, and soul masses
        // whose number doesn't follow the caster's intelligence (Halflight's).
        ("IsEmittedBullet", "isOwnerOverrideInitAngle"), ("IsAttachAttackSfx", "isDisableHitSfx_byChrAndObj"), ("IsDisableIntScale", "isNonDependenceMagicForFunnleNum"),
    ];

    /// <summary>
    /// The NpcThinkParam row a floating bullet looks for targets with, of Elden Ring's Glintblade Phalanx. Both programs
    /// treat a bullet as one of a mass that hovers by its caster and flies off by itself only when it names such a row
    /// (autoSearchNPCThinkID above 0: DS3 +0x97534e, Elden Ring +0x392c70). The field used to be cleared, so
    /// Homing Soulmass, Homing Crystal Soulmass, Affinity, the Crystal Sage's, Halflight's and the Soul of Cinder's
    /// masses were plain bullets. DS3's rows see 10 to 15 m, this one 13 m.
    /// </summary>
    internal const int Seeker = 1_000_100;

    /// <summary>DS3's groups of bullets with a most at a time (Poison Mist 1, Warmth 1) get rows of their own from here,
    /// in the order of DS3's param; the field is one byte and Elden Ring's groups end at 93.</summary>
    internal const int FirstLimit = 100;

    // Same name in both games and the same meaning.
    private static readonly string[] Shared =
    [
        "life", "dist", "shootInterval", "gravityInRange", "gravityOutRange", "initVellocity", "accelInRange", "accelOutRange",
        "maxVellocity", "minVellocity", "accelTime", "homingBeginDist", "hitRadius", "hitRadiusMax", "spreadTime", "expDelay",
        "dmgHitRecordLifeTime", "externalForce", "numShoot", "homingAngle", "shootAngle", "shootAngleInterval", "shootAngleXInterval",
        "damageDamp", "fireDamageDamp", "thunderDamageDamp", "staminaDamp", "knockbackDamp", "shootAngleXZ", "lockShootLimitAng",
        "Material_AttackType", "launchConditionType",
        "isAttackSFX", "isEndlessHit", "isPenetrateMap", "isHitBothTeam", "isUseMultiDmyPolyIfPlace", "isHitForceMagic",
        "isIgnoreSfxIfHitWater", "isIgnoreMoveStateIfHitWater", "isHitDarkForceMagic", "darkDamageDamp",
    ];

    // Why three of DS3's flags go to Elden Ring fields of another name (2026-12-07). Paramdex's DS3
    // names are community guesses; Elden Ring's are FromSoftware's own, and the struct is DS3's with fields added.
    // Up to 1.0.967 the port matched these flags by name: DS3's "IsInheritSpeedToChild" (byte 0x9C bit 3) went to
    // Elden Ring's isInheritSpeedToChild (0xC3 bit 0) and "IsInheritEffectToChild" (0x9C bit 2) to
    // isInheritSfxToChild (0x9C bit 7). Neither DS3 bit is set on any of DS3's 2,694 bullets (Elden Ring's two bits
    // there are dmgCalcSide, set on none of its 6,953), so no ported bullet ever passed its speed or its effect on to
    // the bullet it turns into. The bits at Elden Ring's places are set in DS3 and read as the same thing:
    // 0x9C bit 7 ("IsInheritLifeToChild") on 27 DS3 bullets, 24 of them with a follow-up (isInheritSfxToChild:
    // 247 of 286 Elden Ring bullets have one); 0xC3 bit 0 ("IsPosHitBullet") on 32, 18 with a follow-up
    // (isInheritSpeedToChild: 146 of 157); 0x9C bit 4 ("IsLockModule") on 100, 56 of them homing
    // (isEnableAutoHoming: 289 of 446 homing). Slave Knight Gael's red skulls (DS3 6200900/6200920) set the first
    // two: each skull turns into one that homes (25 degrees, DS3 6200901) and should carry on from the parent's
    // flight; in game only a few skulls tracked the player (Devin, 1.0.967). That the missing speed is the reason
    // is an inference from the params, not seen in game.

    private static readonly (string Ds3, string Er)[] EffectFields =
        [("sfxIdBullet", "sfxId_Bullet"), ("sfxIdHit", "sfxId_Hit"), ("sfxIdFlick", "sfxId_Flick")];

    private readonly PARAM _er, _ds3;
    private readonly PARAM? _erLimits, _ds3Limits;
    private readonly object?[] _defaults;
    private readonly SpEffectPort? _spEffects;
    private readonly Func<int, int> _portAttack;
    private readonly Dictionary<int, int> _ported = [];
    private readonly List<(PARAM.Row Row, string Field, int Ds3Fxr)> _pending = [];
    private int _next = FirstNewId;
    private int _bound, _unbound;
    private FxrPort.Result? _effects;

    /// <param name="portAttack">Ports a DS3 AtkParam_Pc row and returns its Elden Ring ID (the DS3 ID when it has no row).</param>
    public BulletPort(ParamStore er, ParamStore ds3, SpEffectPort? spEffects, Func<int, int> portAttack)
        : this(er.Get("Bullet") ?? throw new InvalidDataException("Elden Ring has no Bullet param"),
            ds3.Get("Bullet") ?? throw new InvalidDataException("DS3 has no Bullet param"), spEffects, portAttack, er.Get("BulletCreateLimitParam"), ds3.Get("BulletCreateLimitParam"))
    {
    }

    internal BulletPort(PARAM er, PARAM ds3, SpEffectPort? spEffects, Func<int, int> portAttack, PARAM? erLimits = null, PARAM? ds3Limits = null)
    {
        _erLimits = erLimits;
        _ds3Limits = ds3Limits;
        _er = er;
        _ds3 = ds3;
        _defaults = ParamDefaults.Common(_er);
        _spEffects = spEffects;
        _portAttack = portAttack;
    }

    public int Count => _ported.Count(p => p.Value > 0);

    public string Summary => $"{Count} DS3 bullets ported, {_bound} of their effects shown, {_unbound} left empty (effect not converted), " +
        $"{_ported.Values.Count(id => id > 0 && ParamDefaults.Int(_er[id]!, "autoSearchNPCThinkID") > 0)} of them hover and seek by themselves";

    /// <summary>The Elden Ring ID for a DS3 bullet, porting it (and what it references) on first use; -1 when DS3 has none.</summary>
    public int Port(int ds3Id) => Port(ds3Id, null);

    /// <summary>Ports a DS3 bullet under an ID Elden Ring asks for itself (<see cref="SystemRows"/>). Returns whether that ID has a bullet now.</summary>
    public bool PortAt(int ds3Id, int id) => _er[id] is not null || Port(ds3Id, id) == id;

    private int Port(int ds3Id, int? at)
    {
        if (ds3Id <= 0)
            return -1;
        if (_ported.TryGetValue(ds3Id, out var done))
            return done;
        if (_ds3[ds3Id] is not { } source)
            return _ported[ds3Id] = -1;
        while (at is null && _er[_next] is not null)
            _next++;
        var row = new PARAM.Row(at ?? _next++, source.Name ?? "", _er.AppliedParamdef);
        // Registered before its references are followed, so bullets that name each other (or themselves) end.
        _ported[ds3Id] = row.ID;
        ParamDefaults.Fill(row, _defaults);
        foreach (var field in Shared)
            ParamDefaults.Copy(source, Ds3Name(source, field), row, field);
        foreach (var (ds3Field, erField) in Renamed)
            ParamDefaults.Copy(source, ds3Field, row, erField);
        HitKinds.Bullet(source, row);
        // DS3 keeps these as one bit per field; Elden Ring as a 3-bit number in the same bits.
        ParamDefaults.Set(row, "FollowType", Bits(source, "FollowType0", "FollowType1", "FollowType2"));
        ParamDefaults.Set(row, "EmittePosType", Bits(source, "EmittePosType0", "EmittePosType1", "EmittePosType2"));
        ParamDefaults.Set(row, "attachEffectType", Bits(source, "attachEffectType0", "attachEffectType1"));
        ParamDefaults.Set(row, "launchConditionType", LaunchCondition(ParamDefaults.Int(source, "launchConditionType")));
        // DS3's one "goes through" byte is Elden Ring's two bits, characters and objects.
        int penetrate = ParamDefaults.Int(source, "isPenetrate") != 0 ? 1 : 0;
        ParamDefaults.Set(row, "isPenetrateChr", penetrate);
        ParamDefaults.Set(row, "isPenetrateObj", penetrate);
        ParamDefaults.Set(row, "autoSearchNPCThinkID", ParamDefaults.Int(source, "autoSearchNpcThinkId") > 0 ? Seeker : 0);
        ParamDefaults.Set(row, "createLimitGroupId", Limit(ParamDefaults.Int(source, "LimitBulletParamId")));
        // References to DS3 things Elden Ring numbers differently or doesn't have: objects, sounds.
        ParamDefaults.Set(row, "assetNo_Hit", -1);
        foreach (var sound in new[] { "seId_Bullet1", "seId_Bullet2", "seId_Hit", "seId_Flick" })
            ParamDefaults.Set(row, sound, -1);
        ParamDefaults.Set(row, "sfxId_ForceErase", -1);

        foreach (var (ds3Field, erField) in EffectFields)
        {
            ParamDefaults.Set(row, erField, -1);
            if (ParamDefaults.Int(source, ds3Field) is > 0 and var fxr)
                _pending.Add((row, erField, fxr));
        }
        int attack = ParamDefaults.Int(source, Ds3AttackField);
        ParamDefaults.Set(row, "atkId_Bullet", attack > 0 ? _portAttack(attack) : -1);
        ParamDefaults.Set(row, "HitBulletID", Port(ParamDefaults.Int(source, "hitBulletId")));
        ParamDefaults.Set(row, "intervalCreateBulletId", Port(ParamDefaults.Int(source, "bulletEmitter_bulletId")));
        ParamDefaults.Set(row, "spEffectIDForShooter", PortEffect(ParamDefaults.Int(source, "spEffectIdForShooter")));
        for (int i = 0; i < 5; i++)
            ParamDefaults.Set(row, $"spEffectId{i}", PortEffect(ParamDefaults.Int(source, $"spEffectId{i}")));

        _er.Rows.Add(row);
        _er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        if (_effects is not null)
            BindPending();
        return row.ID;
    }

    /// <summary>
    /// When a bullet's follow-up (HitBulletID) is not made, in Elden Ring's numbers. Both programs decide it by the same
    /// rule (DS3 1.15.2 +0x97d5b0, Elden Ring 2.7.2 +0x39da50) from what the bullet hit: 0 always made, 1 not in water, 2
    /// not in water or a swamp, 3 only when what it hit survives a check of its own. DS3's 254, made only when the bullet hit
    /// nothing (its life ran out), is Elden Ring's 4, and DS3's 255, made only when it did hit something, Elden Ring's 5;
    /// Elden Ring never makes one for a number it doesn't know, which is why ported ground trails didn't show with 255
    /// kept (1.0.417). After that both were 0, so the fireballs of the Demon Prince and Midir also burst in
    /// mid-air when they had missed (306 bullets), and Hexing Urns and jailers' breath went on after a hit (41).
    /// </summary>
    internal static int LaunchCondition(int ds3) => ds3 switch { 254 => 4, 255 => 5, _ => ds3 };

    /// <summary>The BulletCreateLimitParam row for DS3's group, 0 (no limit) when there is none.</summary>
    private int Limit(int ds3Group)
    {
        if (ds3Group <= 0 || _erLimits is null || _ds3Limits?[ds3Group] is not { } source || ParamDefaults.Int(source, "maxAmmount") is not (> 0 and var most))
            return 0;
        int id = FirstLimit + _ds3Limits.Rows.IndexOf(source);
        if (id > byte.MaxValue)
            return 0;
        if (_erLimits[id] is null)
        {
            var row = new PARAM.Row(id, "[DS3 port]", _erLimits.AppliedParamdef);
            ParamDefaults.Set(row, "limitNum_byGroup", most);
            ParamDefaults.Set(row, "isLimitEachOwner", 1); // as every group of Elden Ring's
            _erLimits.Rows.Add(row);
            _erLimits.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        }
        return id;
    }

    private int PortEffect(int ds3Id) => ds3Id > 0 && _spEffects?.Port(ds3Id) is > 0 and var id ? id : -1;

    // Paramdex's DS3 def capitalises some names Elden Ring's doesn't (IsAttackSfx / isAttackSFX).
    private static string Ds3Name(PARAM.Row ds3, string erName) =>
        ds3.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(erName, StringComparison.OrdinalIgnoreCase))?.Def.InternalName ?? erName;

    private static int Bits(PARAM.Row row, params string[] fields) =>
        fields.Select((f, bit) => ParamDefaults.Int(row, f) != 0 ? 1 << bit : 0).Sum();

    /// <summary>Gives every ported bullet (and the ones ported after this) the Elden Ring IDs of its converted effects.</summary>
    public void Bind(FxrPort.Result effects)
    {
        _effects = effects;
        BindPending();
        _siblings.ForEach(s => s.Bind(effects));
    }

    /// <summary>
    /// A port of the same bullets for another kind of shooter, whose attacks are in another table (a bullet's row names its
    /// attack by number alone, so each kind needs rows of its own). It gets its effects when this one does.
    /// </summary>
    public BulletPort Sibling(Func<int, int> portAttack)
    {
        var sibling = new BulletPort(_er, _ds3, _spEffects, portAttack, _erLimits, _ds3Limits);
        if (_effects is not null)
            sibling.Bind(_effects);
        _siblings.Add(sibling);
        return sibling;
    }

    private readonly List<BulletPort> _siblings = [];

    private void BindPending()
    {
        foreach (var (row, field, fxr) in _pending)
        {
            if (_effects!.Map(fxr) is { } id)
            {
                ParamDefaults.Set(row, field, id);
                _bound++;
            }
            else
                _unbound++;
        }
        _pending.Clear();
    }
}
