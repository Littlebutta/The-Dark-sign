using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// effects-selftest: checks the visual-row and bullet ports on small params built in memory (no game files), so CI
/// catches a broken field mapping: IDs renumbered, effects bound only once converted, DS3 references that mean
/// nothing in Elden Ring cleared, bit fields regrouped, chains of bullets followed and ended.
/// </summary>
public static class EffectSelfTest
{
    internal static PARAM Param(params (string Name, PARAMDEF.DefType Type)[] fields)
    {
        var def = new PARAMDEF();
        foreach (var (name, type) in fields)
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var param = new PARAM { Rows = [] };
        param.ApplyParamdef(def);
        return param;
    }

    internal static PARAM.Row Add(PARAM param, int id, params (string Field, object Value)[] values)
    {
        var row = new PARAM.Row(id, "", param.AppliedParamdef);
        foreach (var (field, value) in values)
            row[field].Value = Convert.ChangeType(value, row[field].Value.GetType());
        param.Rows.Add(row);
        return row;
    }

    /// <summary>A one-triangle effect model: one mesh per material, with or without tangents.</summary>
    private static byte[] Model(int version, bool tangents, params (string Mtd, (string Slot, string Path)[] Textures)[] materials)
    {
        var flver = new FLVER2();
        flver.Header.Version = version;
        flver.Nodes.Add(new FLVER.Node { Name = "Master" });
        var layout = new FLVER2.BufferLayout
        {
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
        };
        if (tangents)
            layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0));
        flver.BufferLayouts.Add(layout);
        if (version >= 0x2001A)
        {
            flver.GXLists.Add([]);
            flver.Skeletons = new FLVER2.SkeletonSet { BaseSkeleton = [new FLVER2.SkeletonSet.Bone(0)], AllSkeletons = [new FLVER2.SkeletonSet.Bone(0)] };
        }
        foreach (var (mtd, textures) in materials)
        {
            var material = new FLVER2.Material("m", mtd, 0) { GXIndex = version >= 0x2001A ? 0 : -1 };
            foreach (var (slot, path) in textures)
                material.Textures.Add(new FLVER2.Texture(slot, path, System.Numerics.Vector2.One, default, default, 0, 0, 0));
            var mesh = new FLVER2.Mesh { MaterialIndex = flver.Materials.Count, NodeIndex = 0, BoundingBox = new FLVER2.Mesh.BoundingBoxes() };
            for (int i = 0; i < 3; i++)
            {
                var vertex = new FLVER.Vertex();
                vertex.Positions.Add(new System.Numerics.Vector3(i, 0, 0));
                vertex.Normals.Add(System.Numerics.Vector3.UnitY);
                vertex.NormalWs.Add(0);
                if (tangents)
                    vertex.Tangents.Add(new System.Numerics.Vector4(1, 0, 0, 1));
                vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 1f, 1f));
                vertex.UVs.Add(System.Numerics.Vector3.Zero);
                mesh.Vertices.Add(vertex);
            }
            mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
            mesh.VertexBuffers.Add(new FLVER2.VertexBuffer(0));
            flver.Materials.Add(material);
            flver.Meshes.Add(mesh);
        }
        return flver.Write();
    }

    public static int Run()
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U8 = PARAMDEF.DefType.u8, S8 = PARAMDEF.DefType.s8, F32 = PARAMDEF.DefType.f32, S16 = PARAMDEF.DefType.s16;
        GoodsPort.SelfTest((ok, what) => Check(ok, what));
        BuffIcons.SelfTest((ok, what) => Check(ok, what));
        GoodsUseSelfTest.Run((ok, what) => Check(ok, what));
        UpgradeChoice.SelfTest((ok, what) => Check(ok, what));
        WeaponUpgrades.SelfTest((ok, what) => Check(ok, what));
        WeaponCurves.SelfTest((ok, what) => Check(ok, what));

        // Visual rows.
        var ds3Vfx = Param([("midstSfxId", S32), ("InitSfxId", S32), ("finishSfxId", S32), ("midstSeId", S32), ("midstDmyId", S16), ("effectType", U8),
            ("soulParamIdForWepEnchant1", U8), ("isInvisibleWeapon", U8), ("EmissiveIntensityScale", F32), ("CinderIntensityScale", F32),
            ("isGauntletProtectorId", U8), ("Unk1", U8), ("Unk2", U8), ("Unk3", U8), ("Unk4", U8), ("existEffectForLarge", U8), (SwingTrails.Ds3KindField, U8),
            ("transformProtectorId", S32), ("isFullBodyProtectorId", U8), .. Enumerable.Range(0, 16).Select(k => ($"SpSfxId{k}", S32))]);
        var erVfx = Param([("midstSfxId", S32), ("initSfxId", S32), ("finishSfxId", S32), ("midstSeId", S32), ("midstDmyId", S16), ("effectType", U8),
            ("soulParamIdForWepEnchant", U8), ("isInvisibleWeapon", U8), ("isUseOffsetEnchantSfxSize", U8), ("decalId1", S32),
            ("isMidstFullbody", U8), ("isInitFullbody", U8), ("isFinishFullbody", U8), ("isVisibleDeadChr", U8), ("existEffectForLarge", U8), (SwingTrails.ErKindField, U8),
            ("materialParamId", S32), ("materialParamInitValue", F32), ("materialParamTargetValue", F32), ("materialParamFadeTime", F32),
            ("transformProtectorId", S32), ("isFullBodyTransformProtectorId", U8), .. Enumerable.Range(0, 8).SelectMany(k => new[] { ($"enchantStartDmyId_{k}", S32), ($"enchantEndDmyId_{k}", S32) })]);
        for (int i = 0; i < 3; i++)
            Add(erVfx, 10 + i, ("midstSfxId", -1), ("initSfxId", -1), ("finishSfxId", -1), ("midstSeId", -1), ("decalId1", -1), ("effectType", 1),
                ("isUseOffsetEnchantSfxSize", 1), ("enchantStartDmyId_0", 10300), ("enchantEndDmyId_0", -1), ("enchantStartDmyId_1", 11300));
        Add(ds3Vfx, 500, ("midstSfxId", 440151), ("InitSfxId", 440210), ("midstSeId", 777), ("midstDmyId", 220), ("effectType", 1), ("soulParamIdForWepEnchant1", 8));
        Add(ds3Vfx, 501, ("midstSfxId", 402000), ("effectType", 2), ("SpSfxId0", 206), ("SpSfxId1", 206));
        Add(ds3Vfx, 502, ("midstSeId", 5));
        Add(ds3Vfx, 503, ("EmissiveIntensityScale", 3f));
        Add(ds3Vfx, 504, ("midstSeId", 5), ("EmissiveIntensityScale", -1f));
        Add(ds3Vfx, 505, ("CinderIntensityScale", 1f));
        Add(ds3Vfx, 506, ("CinderIntensityScale", 1f), ("EmissiveIntensityScale", 3f));
        Add(ds3Vfx, 507, ("midstSfxId", 4051), ("midstDmyId", -1), ("isGauntletProtectorId", 1), ("Unk2", 1));
        Add(ds3Vfx, 511, (SwingTrails.Ds3KindField, 2));
        Add(ds3Vfx, 508, ("midstSfxId", 303001), ("effectType", 1), ("Unk4", 1));
        Add(ds3Vfx, 509, ("midstSfxId", 303011), ("effectType", 1), ("Unk4", 1));
        Add(ds3Vfx, 510, ("midstSfxId", 4010), ("InitSfxId", 4012), ("midstDmyId", -1), ("isGauntletProtectorId", 1), ("existEffectForLarge", 1));
        Add(ds3Vfx, 512, ("InitSfxId", 840), ("transformProtectorId", 1_000_000), ("isFullBodyProtectorId", 1));
        Add(ds3Vfx, 513, ("InitSfxId", 840), ("transformProtectorId", 48_500_000));
        var vfx = new VfxPort(erVfx, ds3Vfx) { Armour = Param([("equipModelId", S32)]) };
        Add(vfx.Armour, Maps.PeopleArmour.ProtectorBase + 1_000_000);
        int a = vfx.Port(500), b = vfx.Port(501);
        Check(a >= VfxPort.FirstNewId && b == a + 1 && vfx.Port(500) == a, "visual rows: new IDs from the base, the same DS3 row ported once");
        Check(vfx.Port(502) == -1 && vfx.Port(999) == -1, "visual rows: a row that shows nothing, or that DS3 lacks, is not ported");
        var rowA = erVfx[a];
        Check(erVfx[vfx.Port(503)] is { } lit && ParamDefaults.Int(lit, "materialParamId") == Ds3Glow.LiveParam && (float)lit["materialParamInitValue"].Value == 3
              && (float)lit["materialParamTargetValue"].Value == 3 && vfx.Port(504) == -1 && ParamDefaults.Int(rowA, "materialParamId") == -1,
            "visual rows: a row that only changes how its character glows is ported, onto Elden Ring's glow strength (row 10000) at DS3's value; one at -1 changes nothing");
        Check(vfx.Embers(505) is var embers && embers > 0 && vfx.Embers(506) == embers && erVfx[embers] is { } burn && ParamDefaults.Int(burn, "materialParamId") == Enemies.ChrEmber.LiveParam
              && (float)burn["materialParamInitValue"].Value == 1 && (float)burn["materialParamTargetValue"].Value == 1 && ParamDefaults.Int(burn, "midstSfxId") == -1
              && vfx.Embers(503) == -1 && vfx.Embers(999) == -1 && vfx.Burns(505) && !vfx.Burns(503) && vfx.Port(505) == -1,
            "visual rows: a row that lights a Lord of Cinder's embers gets a second one for them (row 1050), the same for every such row");
        Check(ParamDefaults.Int(rowA, "midstSfxId") == -1 && ParamDefaults.Int(rowA, "initSfxId") == -1, "visual rows: no DS3 effect number before the effects are converted");
        var converted = new FxrPort.Result();
        converted.Effects[440151] = FxrPort.IdBase + 440151;
        vfx.Bind(converted);
        Check(ParamDefaults.Int(rowA, "midstSfxId") == FxrPort.IdBase + 440151 && ParamDefaults.Int(rowA, "initSfxId") == -1,
            "visual rows: a converted effect gets its new ID, an unconverted one stays empty");
        Check(ParamDefaults.Int(rowA, "midstSeId") == SoundPort.Number(777) && ParamDefaults.Int(erVfx[b]!, "midstSeId") == -1 && vfx.SoundIds.Order().SequenceEqual([5, 777]),
            "visual rows: the sound a DS3 row plays while its effect lasts, under its number in the ported bank");
        List<(int, int)> bankList = [(1, 777), (5, 999_999_994)];
        Check(SoundPort.More(bankList, [(5, 777), (5, 777), (5, 99_999_994), (5, 5)]) == 2 && bankList.Count == 4,
            "visual rows: their sounds join the bank's list once each, never two under one number");
        Check(ParamDefaults.Int(rowA, "soulParamIdForWepEnchant") == 0 && ParamDefaults.Int(rowA, "isUseOffsetEnchantSfxSize") == 0
              && ParamDefaults.Int(rowA, "midstDmyId") == 220, "visual rows: DS3 tint reference cleared, dummy poly kept, no size offset");
        Check(ParamDefaults.Int(rowA, "enchantStartDmyId_0") == 10300 && ParamDefaults.Int(rowA, "enchantStartDmyId_1") == 11300,
            "visual rows: an enchant without a span of its own takes Elden Ring's usual blade span");
        var rowB = erVfx[b];
        Check(ParamDefaults.Int(rowB, "enchantStartDmyId_0") == 206 && ParamDefaults.Int(rowB, "enchantEndDmyId_0") == 206 && ParamDefaults.Int(rowB, "enchantStartDmyId_1") == -1,
            "visual rows: DS3's own span is kept in order (start, end)");
        Check(erVfx[vfx.Port(512)] is { } dragon && ParamDefaults.Int(dragon, "transformProtectorId") == Maps.PeopleArmour.ProtectorBase + 1_000_000 && ParamDefaults.Int(dragon, "isFullBodyTransformProtectorId") == 1
              && erVfx[vfx.Port(513)] is { } wax && ParamDefaults.Int(wax, "transformProtectorId") == -1 && ParamDefaults.Int(rowA, "transformProtectorId") == -1,
            "visual rows: what an effect puts on its character is the ported piece (the wax head, the dragon's head and body); a piece that isn't ported leaves the armour alone");
        Check(vfx.Port(501) == b && ParamDefaults.Int(rowB, "midstSfxId") == -1, "visual rows: bound rows keep an unconverted effect empty");

        var body = erVfx[vfx.Port(507)]!;
        Check(ParamDefaults.Int(body, "isMidstFullbody") == 1 && ParamDefaults.Int(body, "isInitFullbody") == 0 && ParamDefaults.Int(body, "isFinishFullbody") == 1
              && ParamDefaults.Int(body, "midstDmyId") == -1 && ParamDefaults.Int(rowA, "isMidstFullbody") == 0, "visual rows: DS3's poison or frost is drawn over the whole body");
        converted.Effects[303001] = FxrPort.IdBase + 303001;
        converted.Effects[303011] = FxrPort.IdBase + 303011;
        converted.Sizes[(303001, VfxPort.SizedBy.Weapon)] = 990_000_000;
        var (sized, single) = (erVfx[vfx.Port(508)]!, erVfx[vfx.Port(509)]!);
        Check(VfxPort.Sized(ds3Vfx).SetEquals([(303001, VfxPort.SizedBy.Weapon), (303011, VfxPort.SizedBy.Weapon), (4010, VfxPort.SizedBy.Body), (4012, VfxPort.SizedBy.BodyEnds)]) && ParamDefaults.Int(sized, "midstSfxId") == 990_000_000 && ParamDefaults.Int(sized, "isUseOffsetEnchantSfxSize") == 1
              && ParamDefaults.Int(single, "midstSfxId") == FxrPort.IdBase + 303011 && ParamDefaults.Int(single, "isUseOffsetEnchantSfxSize") == 0,
            "visual rows: a grease burns in the weapon's size when all its sizes were converted, else in one");
        converted.Effects[4010] = FxrPort.IdBase + 4010;
        converted.Sizes[(4010, VfxPort.SizedBy.Body)] = 990_000_010;
        converted.Sizes[(4012, VfxPort.SizedBy.BodyEnds)] = 990_000_020;
        var poison = erVfx[vfx.Port(510)]!;
        Check(ParamDefaults.Int(poison, "midstSfxId") == 990_000_010 && ParamDefaults.Int(poison, "initSfxId") == 990_000_020 && ParamDefaults.Int(poison, "existEffectForLarge") == 1
              && ParamDefaults.Int(body, "existEffectForLarge") == 0, "visual rows: poison comes in the character's size, its first moment too");
        var ds3Has = new HashSet<int> { 303001, 303002, 303004, 303006, 4010, 14010 };
        var files = FxrPort.SizeFiles([(303001, VfxPort.SizedBy.Weapon), (303011, VfxPort.SizedBy.Weapon)], ds3Has.Contains);
        Check(FxrPort.SizeFiles([(4010, VfxPort.SizedBy.Body)], ds3Has.Contains).Select(f => (f.Id, f.Source)).SequenceEqual([(990_000_000, 4010), (990_000_001, 14010), (990_000_002, 4010)]),
            "sized effects: Elden Ring's +1 is DS3's +10,000 and +2 its +20,000, or the first size where DS3 has none");
        Check(files.Select(f => f.Id - 990_000_000).SequenceEqual(Enumerable.Range(0, 9)) && files.Select(f => f.Source - 303001).SequenceEqual([0, 1, 1, 3, 3, 5, 0, 5, 3])
              && files.All(f => f.Family.Fxr == 303001), $"weapon enchants: an effect for each of Elden Ring's nine weapon sizes, from the nearest DS3 has ({string.Join(" ", files.Select(f => f.Source))})");
        Check(VfxPort.ErEnchantSize(0, 6) == 6 && VfxPort.ErEnchantSize(0, 7) == 0 && VfxPort.ErEnchantSize(4, 3) == 4 && VfxPort.ErEnchantSize(5, 0) == 7,
            "weapon enchants: a ported weapon has DS3's size; a dagger keeps Elden Ring's small one, a fist its own");

        // Blood and sparks: DS3's effects behind the material numbers both games share.
        var ds3Npcs = Param(("materialSfx", S16), ("subMaterialSfx", S16), ("materialSfx_Weak", S16), ("subMaterialSfx_weak", S16));
        Add(ds3Npcs, 1, ("materialSfx", 110), ("subMaterialSfx", 109), ("materialSfx_Weak", 139), ("subMaterialSfx_weak", 106));
        Add(ds3Npcs, 2, ("materialSfx", 151), ("subMaterialSfx", 150), ("materialSfx_Weak", 139), ("subMaterialSfx_weak", 139));
        var ds3Concepts = Param([.. Enumerable.Range(0, 30).Select(i => ($"SfxConceptId{i}", S16))]);
        Add(ds3Concepts, 106, ("SfxConceptId0", 10), ("SfxConceptId4", 20), ("SfxConceptId6", 20));
        Add(ds3Concepts, 109, ("SfxConceptId0", 210), ("SfxConceptId4", 210), ("SfxConceptId6", 210));
        Add(ds3Concepts, 110, ("SfxConceptId0", 210), ("SfxConceptId1", 210), ("SfxConceptId4", 210), ("SfxConceptId5", 210), ("SfxConceptId6", 210), ("SfxConceptId7", 210));
        Add(ds3Concepts, 139);
        Add(ds3Concepts, 150, ("SfxConceptId0", 520));
        var ds3Hits = Param([.. Enumerable.Range(0, 16).Select(i => ($"HitSfxId{i}", S32))]);
        foreach (int id in new[] { 10, 20, 210, 211, 520 })
            Add(ds3Hits, id, [.. Enumerable.Range(0, 15).Select(i => ($"HitSfxId{i}", (object)(200_000 + id * 100 + i % 5)))]);
        string[] classes = ["atkIron", "atkLeather", "atkWood", "atkBody", "atkStone", "atkNone"], sizes = ["Normal", "S", "L", "Specific1", "Specific2"];
        var erConcepts = Param([.. classes.SelectMany(c => new[] { ($"{c}_1", S16), ($"{c}_2", S16) })]);
        foreach (int id in new[] { 106, 109, 110, 139, 145 })
            Add(erConcepts, id, ("atkIron_2", 200));
        var erHits = Param([.. new[] { "Slash", "Blow", "Thrust", "Neutral" }.SelectMany(b => sizes.Select(s => ($"{b}_{s}", S32)))]);
        Add(erHits, 200, ("Slash_Normal", 220001));
        var hitFxr = HitEffectPort.Wanted(ds3Npcs, ds3Concepts, ds3Hits).ToDictionary(id => id, id => FxrPort.IdBase + id);
        string hitLine = HitEffectPort.AddRows(erConcepts, erHits, ds3Npcs, ds3Concepts, ds3Hits, hitFxr);
        HitEffectPort.AddRows(erConcepts, erHits, ds3Npcs, ds3Concepts, ds3Hits, hitFxr); // a second build
        Check(hitFxr.Count == 25 && erConcepts.Rows.Select(r => r.ID).SequenceEqual([106, 109, 110, 139, 145, 1106, 1109, 1110, 1150]) && erHits.Rows.Select(r => r.ID).SequenceEqual([200, 10010, 10020, 10210, 10211, 10520]),
            $"hit effects: DS3's rows beside Elden Ring's, with the blood settings that follow a row ({hitLine})");
        Check(ParamDefaults.Int(erConcepts[1106]!, "atkIron_1") == 10010 && ParamDefaults.Int(erConcepts[1106]!, "atkStone_1") == 10010 && ParamDefaults.Int(erConcepts[1106]!, "atkLeather_1") == 10020
              && ParamDefaults.Int(erConcepts[1110]!, "atkBody_2") == 10210 && ParamDefaults.Int(erConcepts[1109]!, "atkBody_2") == 0 && ParamDefaults.Int(erConcepts[1109]!, "atkNone_1") == 0,
            "hit effects: sparks off metal, blood off flesh, twice as much off a weak spot");
        Check(ParamDefaults.Int(erHits[10210]!, "Slash_S") == 900_221_000 && ParamDefaults.Int(erHits[10210]!, "Slash_Normal") == 900_221_001 && ParamDefaults.Int(erHits[10210]!, "Thrust_L") == 900_221_002
              && ParamDefaults.Int(erHits[10210]!, "Neutral_Normal") == 0, "hit effects: DS3 counts small, normal, large; Elden Ring normal, small, large");
        var erNpcs = Param([.. new[] { "Se1", "Sfx1", "Se_Weak1", "Sfx_Weak1", "Se2", "Sfx2", "Se_Weak2", "Sfx_Weak2" }.Select(f => ("material" + f, PARAMDEF.DefType.u16))]);
        string Made(int ds3)
        {
            var npc = Add(erNpcs, ds3);
            Enemies.ChrPort.CopyDs3Fields(ds3Npcs[ds3]!, npc);
            foreach (var kind in new[] { "1", "_Weak1", "2", "_Weak2" })
                ParamDefaults.Set(npc, "materialSe" + kind, ParamDefaults.Int(npc, "materialSfx" + kind)); // alike on every DS3 row
            HitEffectPort.Point(erConcepts, npc);
            return string.Join(" ", npc.Cells.Select(c => c.Value));
        }
        Check(Made(1) == "109 1109 110 1110 106 1106 139 139", $"hit effects: a hollow soldier is flesh with a weak spot, and metal where its armour is ({Made(1)})");
        Check(Made(2) == "145 1150 146 139 139 139 139 139", $"hit effects: a murkman keeps DS3's look and sounds like a body of fluid, its weak spot too ({Made(2)})");
        Check(new[] { 109, 106, 124, 148, 133, 139, 0, 126, 125, 141, 149 }.Select(HitEffectPort.Sound).SequenceEqual([109, 106, 124, 148, 133, 139, 0, 117, 120, 147, 128]),
            "hit sounds: DS3's numbers for flesh, iron, bone and ghosts are Elden Ring's; its rock, demon skin, rot and tree women sound like Elden Ring's stone, lava, rot and wood");

        // Bullets.
        var ds3Bullets = Param(("atkBullet_Id", S32), ("sfxIdBullet", S32), ("sfxIdHit", S32), ("sfxIdFlick", S32), ("life", F32), ("hitBulletId", S32),
            ("spEffectId0", S32), ("shootAngleXZ", U8), ("isPenetrate", U8), ("FollowType0", U8), ("FollowType1", U8), ("FollowType2", U8),
            ("EmittePosType0", U8), ("EmittePosType1", U8), ("EmittePosType2", U8), ("IsAttackSfx", U8), ("bulletEmitter_bulletId", S32),
            ("bulletEmitter_ShootInterval0", F32), ("magicDamageDamp", U8), ("spEffectIdForShooter", S32),
            ("IsInheritEffectToChild", U8), ("IsInheritSpeedToChild", U8), ("IsLockModule", U8), ("IsInheritLifeToChild", U8), ("IsPosHitBullet", U8),
            ("launchConditionType", U8), ("autoSearchNpcThinkId", S32), ("LimitBulletParamId", S32), ("IsEmittedBullet", U8), ("IsAttachAttackSfx", U8), ("IsDisableIntScale", U8));
        var erBullets = Param(("atkId_Bullet", S32), ("sfxId_Bullet", S32), ("sfxId_Hit", S32), ("sfxId_Flick", S32), ("life", F32), ("HitBulletID", S32),
            ("spEffectId0", S32), ("shootAngleXZ", S8), ("isPenetrateChr", U8), ("isPenetrateObj", U8), ("FollowType", U8), ("EmittePosType", U8),
            ("isAttackSFX", U8), ("intervalCreateBulletId", S32), ("intervalCreateTimeMin", F32), ("spelDamageDamp", S8), ("spEffectIDForShooter", S32),
            ("seId_Bullet1", S32), ("assetNo_Hit", S32), ("spBulletDistUpRate", F32),
            ("isInheritSfxToChild", U8), ("isInheritSpeedToChild", U8), ("isEnableAutoHoming", U8),
            ("launchConditionType", U8), ("autoSearchNPCThinkID", S32), ("createLimitGroupId", U8), ("isOwnerOverrideInitAngle", U8), ("isDisableHitSfx_byChrAndObj", U8), ("isNonDependenceMagicForFunnleNum", U8));
        var ds3Limits = Param(("maxAmmount", U8));
        Add(ds3Limits, 0);
        Add(ds3Limits, 4, ("maxAmmount", 1));
        var erLimits = Param(("limitNum_byGroup", U8), ("isLimitEachOwner", U8));
        Add(erLimits, 4, ("limitNum_byGroup", 5), ("isLimitEachOwner", 1));
        for (int i = 0; i < 3; i++)
            Add(erBullets, 1 + i, ("atkId_Bullet", 1), ("life", 3f), ("isPenetrateChr", 1), ("isPenetrateObj", 1), ("spBulletDistUpRate", 1f), ("seId_Bullet1", 123), ("assetNo_Hit", 9));
        Add(ds3Bullets, 100063200, ("atkBullet_Id", 2513106), ("sfxIdBullet", 440034), ("sfxIdHit", 440033), ("life", 0.3f), ("hitBulletId", 100063201),
            ("shootAngleXZ", 226), ("EmittePosType1", 1), ("FollowType0", 1), ("FollowType2", 1), ("IsAttackSfx", 1), ("magicDamageDamp", 50), ("spEffectId0", 6904),
            ("IsInheritLifeToChild", 1), ("IsPosHitBullet", 1), ("IsLockModule", 1), ("launchConditionType", 255), ("autoSearchNpcThinkId", 10000), ("LimitBulletParamId", 4), ("IsDisableIntScale", 1));
        Add(ds3Bullets, 100063201, ("sfxIdHit", 440033), ("hitBulletId", 100063200), ("bulletEmitter_bulletId", 100063201), ("bulletEmitter_ShootInterval0", 0.06f), ("isPenetrate", 1),
            ("IsInheritEffectToChild", 1), ("IsInheritSpeedToChild", 1), ("launchConditionType", 254), ("IsEmittedBullet", 1), ("IsAttachAttackSfx", 1));
        var attacks = new List<int>();
        var bullets = new BulletPort(erBullets, ds3Bullets, null, id => { attacks.Add(id); return id + 7; }, erLimits, ds3Limits);
        int wave = bullets.Port(100063200);
        var w = erBullets[wave];
        int hit = ParamDefaults.Int(w, "HitBulletID");
        Check(wave >= BulletPort.FirstNewId && hit > wave && bullets.Count == 2, "bullets: a bullet and the bullet it turns into on hit are ported under new IDs");
        var h = erBullets[hit];
        Check(ParamDefaults.Int(h, "HitBulletID") == wave && ParamDefaults.Int(h, "intervalCreateBulletId") == hit, "bullets: bullets that name each other, or themselves, end");
        var fixedId = new BulletPort(erBullets, ds3Bullets, null, id => id + 7, erLimits, ds3Limits);
        Check(fixedId.PortAt(100063201, 13700100) && ParamDefaults.Int(erBullets[13700100]!, "HitBulletID") is >= BulletPort.FirstNewId and var next && erBullets[next] is not null && !fixedId.PortAt(5, 5)
              && fixedId.PortAt(5, 13700100), "bullets: one Elden Ring asks for by DS3's number gets that number, the one it turns into a new one; a number that has a bullet keeps it");
        Check(ParamDefaults.Int(w, "atkId_Bullet") == 2513113 && attacks.SequenceEqual([2513106]) && ParamDefaults.Int(h, "atkId_Bullet") == -1, "bullets: the attack is ported, none stays none");
        Check(Convert.ToSingle(w["life"].Value) == 0.3f && Convert.ToSingle(w["spBulletDistUpRate"].Value) == 1f, "bullets: DS3's values over Elden Ring's usual values for Elden Ring-only fields");
        Check(ParamDefaults.Int(w, "shootAngleXZ") == -30 && ParamDefaults.Int(w, "spelDamageDamp") == 50, "bullets: unsigned DS3 bytes read as Elden Ring's signed ones (226 = -30), renamed fields copied");
        Check(ParamDefaults.Int(w, "FollowType") == 5 && ParamDefaults.Int(w, "EmittePosType") == 2 && ParamDefaults.Int(w, "isAttackSFX") == 1, "bullets: DS3's one-bit fields regrouped into Elden Ring's numbers");
        Check(ParamDefaults.Int(w, "isInheritSfxToChild") == 1 && ParamDefaults.Int(w, "isInheritSpeedToChild") == 1 && ParamDefaults.Int(w, "isEnableAutoHoming") == 1
              && ParamDefaults.Int(h, "isInheritSfxToChild") == 0 && ParamDefaults.Int(h, "isInheritSpeedToChild") == 0,
            "bullets: DS3's inherit-effect, inherit-speed and auto-homing bits go by place in the struct, not by Paramdex's guessed names");
        Check(ParamDefaults.Int(w, "isPenetrateChr") == 0 && ParamDefaults.Int(h, "isPenetrateChr") == 1 && ParamDefaults.Int(h, "isPenetrateObj") == 1, "bullets: DS3's penetrate byte sets both Elden Ring bits");
        Check(ParamDefaults.Int(w, "seId_Bullet1") == -1 && ParamDefaults.Int(w, "assetNo_Hit") == -1 && ParamDefaults.Int(w, "spEffectId0") == -1 && ParamDefaults.Int(w, "spEffectIDForShooter") == -1,
            "bullets: sounds, objects and unported SpEffects cleared, never DS3 numbers");
        Check(ParamDefaults.Int(w, "sfxId_Bullet") == -1 && ParamDefaults.Int(w, "sfxId_Hit") == -1, "bullets: no DS3 effect number before the effects are converted");
        converted.Effects[440034] = FxrPort.IdBase + 440034;
        bullets.Bind(converted);
        Check(ParamDefaults.Int(w, "sfxId_Bullet") == FxrPort.IdBase + 440034 && ParamDefaults.Int(w, "sfxId_Hit") == -1 && ParamDefaults.Int(w, "sfxId_Flick") == -1,
            "bullets: a converted effect gets its new ID, an unconverted one stays empty");
        Check(bullets.Port(5) == -1, "bullets: a bullet DS3 lacks is not ported");
        Check(BulletPort.LaunchCondition(4) == 4 && BulletPort.LaunchCondition(0) == 0 && ParamDefaults.Int(w, "launchConditionType") == 5 && ParamDefaults.Int(h, "launchConditionType") == 4,
            "bullets: DS3's follow-ups for a hit (255) and for a life that ran out (254) are Elden Ring's 5 and 4, the shared ones stay");
        Check(ParamDefaults.Int(w, "autoSearchNPCThinkID") == BulletPort.Seeker && ParamDefaults.Int(h, "autoSearchNPCThinkID") == 0, "bullets: a soul mass hovers and seeks with Elden Ring's think row, others don't");
        int group = ParamDefaults.Int(w, "createLimitGroupId");
        Check(group == BulletPort.FirstLimit + 1 && erLimits[group] is { } limit && ParamDefaults.Int(limit, "limitNum_byGroup") == 1 && ParamDefaults.Int(limit, "isLimitEachOwner") == 1
              && ParamDefaults.Int(erLimits[4]!, "limitNum_byGroup") == 5 && ParamDefaults.Int(h, "createLimitGroupId") == 0,
            "bullets: DS3's most at a time comes along in a group of its own, Elden Ring's groups stay");
        Check(ParamDefaults.Int(w, "isNonDependenceMagicForFunnleNum") == 1 && ParamDefaults.Int(h, "isOwnerOverrideInitAngle") == 1 && ParamDefaults.Int(h, "isDisableHitSfx_byChrAndObj") == 1
              && ParamDefaults.Int(h, "isNonDependenceMagicForFunnleNum") == 0 && ParamDefaults.Int(w, "isOwnerOverrideInitAngle") == 0,
            "bullets: the owner's aim, no hit effect and fixed number flags come along");
        // The Moonlight Greatsword's charged wave in DS3 (a158:30320) and the same event as Elden Ring writes one.
        var ds3Event = Convert.FromHexString("88270000000000006A00000000000000FFFF0000000000000000000000000000");
        Check(Convert.ToHexString(BulletPort.ConvertEvent(ds3Event)) == "88270000000000006A000000000000000000FF00000000000000000000000000",
            "bullet events: dummy poly, judge and state stay, the four bytes after them are Elden Ring's \"none\"");

        // Resident effects on the weapon model.
        var ds3Weapons = Param([.. Enumerable.Range(0, 8).Select(k => ($"weaponVfx{k}", S32))]);
        var friede = Add(ds3Weapons, 16040000, ("weaponVfx0", 303151), ("weaponVfx1", 303151), ("weaponVfx2", -1), ("weaponVfx4", 300), ("weaponVfx5", 301));
        var resident = Ds3EffectRefs.Resident(friede).ToList();
        Check(resident.SequenceEqual([(1, 303151, 300), (2, 303151, 301)]), "resident effects: DS3's weaponVfx0-3 are the effects, weaponVfx4-7 their dummy polys");
        var erWeapons = Param(("residentSfxId_1", S32), ("residentSfxId_2", S32), ("residentSfx_DmyId_1", S32), ("residentSfx_DmyId_2", S32));
        var ported = Add(erWeapons, 80000000, ("residentSfxId_1", -1), ("residentSfxId_2", -1), ("residentSfx_DmyId_1", -1), ("residentSfx_DmyId_2", -1));
        var plan = new WeaponPlan(16040000, "Dancer's Enchanted Swords", 50, 1, "t", 80000000, 9000, "port");
        Check(MovesetPort.ResidentEffects([plan], ds3Weapons, erWeapons, converted) == 0 && ParamDefaults.Int(ported, "residentSfxId_1") == -1, "resident effects: an unconverted effect leaves the row as it was");
        converted.Effects[303151] = FxrPort.IdBase + 303151;
        Check(MovesetPort.ResidentEffects([plan], ds3Weapons, erWeapons, converted) == 1 && ParamDefaults.Int(ported, "residentSfxId_2") == FxrPort.IdBase + 303151
              && ParamDefaults.Int(ported, "residentSfx_DmyId_2") == 301, "resident effects: converted effects go on the same dummy polys of the ported weapon");
        Add(ds3Weapons, 10180000, ("weaponVfx0", 303151), ("weaponVfx4", 300));
        var scythe = Add(erWeapons, 81190000, ("residentSfxId_1", -1), ("residentSfxId_2", -1), ("residentSfx_DmyId_1", -1), ("residentSfx_DmyId_2", -1));
        Check(MovesetPort.ResidentEffects([new WeaponPlan(10180000, "Friede's Great Scythe", 50, 1, "t", 81190000, 9119, "port")], ds3Weapons, erWeapons, converted) == 1
              && ParamDefaults.Int(scythe, "residentSfxId_1") == FxrPort.IdBase + 303151 && ParamDefaults.Int(scythe, "residentSfx_DmyId_1") == 300,
            "resident effects: Friede's Great Scythe keeps DS3's always-on frost on its main scythe");
        // What the program plays by itself: the DLL's list, only with both of the souls effects next to each other.
        Check(ProgramEffects.Lines(new Dictionary<int, int> { [50] = FxrPort.IdBase + 50, [51] = FxrPort.IdBase + 51 }, wetLook: true, falls: true) is ["souls\t900000050", "wet\t30", "falls\t900210"]
              && ProgramEffects.Lines(new Dictionary<int, int> { [50] = FxrPort.IdBase + 50 }, wetLook: false, falls: false).Count == 0,
            "program effects: DS3's souls flying to the player are listed for the DLL when both their effects were converted");
        GroundMarksSelfTest.Run(Check);
        CameraShakesSelfTest.Run(Check);
        // Wet, muddy, frosted and iron bodies: DS3's rows beside Elden Ring's, and the effects that paint them.
        var ds3Wet = Param([.. new[] { "R1", "G1", "B1", "R2", "G2", "B2", "WetCorrection" }.Select(f => (f, U8)), .. new[] { "Alpha1", "Alpha2", "WetRate" }.Select(f => (f, F32))]);
        foreach (int id in new[] { 1, 2, 4, 6, 10 })
            Add(ds3Wet, id, ("R1", 28), ("G1", 20), ("B1", 5), ("Alpha1", 0.85f), ("R2", 28), ("G2", 22), ("B2", 15), ("Alpha2", 0.7f), ("WetRate", 0.8f), ("WetCorrection", 140));
        var erWet = Param([.. new[] { "baseColorR", "baseColorG", "baseColorB", "metallic", "shininess" }.Select(f => (f, U8)), .. new[] { "baseColorA", "metallicRate", "shininessRate" }.Select(f => (f, F32))]);
        for (int id = 0; id < 20; id++)
            Add(erWet, id, ("baseColorG", id), ("baseColorA", id == 2 ? 0.6f : 0f));
        WetLook.AddRows(erWet, ds3Wet);
        var (wetAdded, _) = WetLook.AddRows(erWet, ds3Wet); // a second build
        var mud = erWet[32]!;
        Check(wetAdded && erWet.Rows.Count == 24 && ParamDefaults.Int(erWet[2]!, "baseColorG") == 2 && Convert.ToSingle(mud["baseColorA"].Value) == 0.85f
              && ParamDefaults.Int(mud, "baseColorR") is > 28 and < 70 && ParamDefaults.Int(mud, "baseColorB") < 28 && ParamDefaults.Int(mud, "metallic") is > 60 and < 180
              && WetLook.AddRows(erWet, null).Added == false,
            $"wet look: DS3's swamp mud is a row of its own ({string.Join(" ", mud.Cells.Select(c => c.Value))}), Elden Ring's swamp keeps its green");
        var wetEffects = Param(("stateInfo", S32), ("Unk23", U8));
        Check(WetLook.Type(Add(wetEffects, 130000, ("stateInfo", 281))) == 1 && WetLook.Type(Add(wetEffects, 130010, ("stateInfo", 281), ("Unk23", 1))) == 2
              && WetLook.Type(Add(wetEffects, 102430300, ("stateInfo", 325), ("Unk23", 6))) == 9 && WetLook.Type(Add(wetEffects, 24110, ("stateInfo", 260), ("Unk23", 6))) == 0,
            "wet look: DS3's water, swamp and Iron Flesh paint the body, a frost weapon's build-up doesn't");
        // What a fall costs: DS3's four curves beside Elden Ring's.
        (string, PARAMDEF.DefType)[] curve = [.. Enumerable.Range(0, 5).SelectMany(i => new[] { $"stageMaxVal{i}", $"stageMaxGrowVal{i}", $"adjPt_maxGrowVal{i}" }).Select(f => (f, F32))];
        var (erCurves, ds3Curves) = (Param(curve), Param(curve));
        for (int id = 210; id < 214; id++)
        {
            Add(erCurves, id, ("stageMaxVal0", 5f), ("stageMaxGrowVal0", 20f));
            if (id < 213)
                Add(ds3Curves, id, ("stageMaxVal0", 5f), ("stageMaxGrowVal0", id - 202f), ("adjPt_maxGrowVal4", 1f));
        }
        Check(!FallCurves.AddRows(erCurves, ds3Curves).Added && erCurves.Rows.Count == 4 && !FallCurves.AddRows(erCurves, null).Added, "falls: with a curve missing in DS3 none goes in, and it is reported");
        Add(ds3Curves, 213, ("stageMaxGrowVal0", 120f));
        FallCurves.AddRows(erCurves, ds3Curves);
        var (fallsAdded, fallLog) = FallCurves.AddRows(erCurves, ds3Curves); // a second build
        Check(fallsAdded && erCurves.Rows.Count == 8 && Convert.ToSingle(erCurves[210]!["stageMaxGrowVal0"].Value) == 20f && Convert.ToSingle(erCurves[900210]!["stageMaxGrowVal0"].Value) == 8f
              && Convert.ToSingle(erCurves[900212]!["adjPt_maxGrowVal4"].Value) == 1f && Convert.ToSingle(erCurves[900213]!["stageMaxGrowVal0"].Value) == 120f,
            "falls: DS3's four curves are rows of their own, Elden Ring's stay: " + fallLog);
        // The streak behind the blade: the weapon's own trails, and every buff's colour of them.
        var ds3Swings = Param([.. Enumerable.Range(0, 8).SelectMany(n => new[] { $"Group{n}_AtkVfxId", $"Group{n}_DummyPolyId0", $"Group{n}_DummyPolyId1" }).Select(f => (f, S32))]);
        var erSwings = Param([.. Enumerable.Range(0, 8).SelectMany(n => new[] { $"traceSfxId{n}", $"traceDmyIdHead{n}", $"traceDmyIdTail{n}" }).Select(f => (f, S32))]);
        (string, object)[] noSwing = [.. ds3Swings.AppliedParamdef.Fields.Select(f => (f.InternalName, (object)-1))];
        var plow = Add(ds3Swings, 9100000, [.. noSwing, ("Group0_AtkVfxId", 401000), ("Group0_DummyPolyId0", 300), ("Group1_AtkVfxId", 401000), ("Group1_DummyPolyId0", 310), ("Group1_DummyPolyId1", 311)]);
        Add(ds3Swings, 100000, noSwing);
        for (int i = 0; i < 2; i++)
            foreach (var affinity in new[] { 0, 100 })
                Add(erSwings, 80000000 + i * 10000 + affinity, ("traceSfxId0", 401000), ("traceDmyIdHead0", 300), ("traceDmyIdTail0", 304));
        converted.Effects[401000] = FxrPort.IdBase + 401000;
        var swings = SwingTrails.PortWeapons([new WeaponPlan(9100000, "Four-Pronged Plow", 50, 1, "t", 80000000, 9000, "port"), new WeaponPlan(100000, "Fists", 50, 1, "t", 80010000, 9001, "port")],
            ds3Swings, erSwings, converted);
        string Swing(int id) => string.Join(" ", Enumerable.Range(0, 3).Select(n => $"{erSwings[id]![$"traceSfxId{n}"].Value}/{erSwings[id]![$"traceDmyIdHead{n}"].Value}/{erSwings[id]![$"traceDmyIdTail{n}"].Value}"));
        Check(swings.Contains("1 weapons draw") && Swing(80000100) == "900401000/300/-1 900401000/310/311 -1/-1/-1" && Swing(80000000) == Swing(80000100) && Swing(80010000) == "-1/-1/-1 -1/-1/-1 -1/-1/-1",
            $"swing trails: a weapon draws DS3's own between DS3's dummy polys, whatever its template had, and none where DS3 has none ({Swing(80000100)})");
        Check(SwingTrails.Offset(0) == 0 && SwingTrails.Offset(1) == 10_000 && SwingTrails.Offset(3) == 12_000 && SwingTrails.Offset(10) == 19_000 && SwingTrails.Offset(28) == 37_000 && SwingTrails.Offset(29) == 0
              && SwingTrails.InEveryColour(SwingTrails.Effects(SwingTrails.OfWeapon(plow)), id => id is 412000 or 413000).SequenceEqual([401000, 412000, 413000])
              && SwingTrails.ErOnly.First() == 421000 && SwingTrails.ErOnly.Last() == 438000,
            "swing trails: a buff's colour is a fixed distance from the plain trail, in both games alike");
        var fxrHead = new byte[0x20];
        Check(BitConverter.ToInt32(FxrPort.Renumbered(fxrHead, 900421000), 0x0C) == 900421000 && fxrHead[0x0C] == 0, "swing trails: Elden Ring's own colours get a number next to the ported trail");
        Check(erVfx[vfx.Port(511)] is { } burning && ParamDefaults.Int(burning, SwingTrails.ErKindField) == 2 && ParamDefaults.Int(rowA, SwingTrails.ErKindField) == 0,
            "visual rows: a fire buff colours the trail");
        // Holds (stand / walk pose): DS3's where Elden Ring uses the value, weapon grips only for the two-handed one.
        var erHolds = new HashSet<int> { 0, 2, 3, 10, 12, 13, 14, 15, 16 };
        Check(WeaponPort.Ds3HoldFor(0, 13, 3, 13, erHolds) == (0, null), "holds: a DS3 scythe is carried at the side as in DS3, not on the shoulder like Elden Ring's scythes");
        Check(WeaponPort.Ds3HoldFor(0, 10, 3, 13, erHolds) == (0, 10), "holds: both holds follow DS3 when they differ");
        Check(WeaponPort.Ds3HoldFor(0, 10, 0, 15, erHolds) == (null, null), "holds: a catalyst keeps Elden Ring's 'no two-handed grip' hold");
        Check(WeaponPort.Ds3HoldFor(0, 15, 0, 10, erHolds) == (null, null) && WeaponPort.Ds3HoldFor(0, 0, 0, 10, erHolds) == (null, null), "holds: DS3's 'no two-handed grip' isn't given to a weapon");
        Check(WeaponPort.Ds3HoldFor(7, 11, 3, 13, erHolds) == (null, null), "holds: a hold Elden Ring never uses stays the template's");

        // DS3's poise damage, crit, parry window, guard and hit material on the ported weapon, not the template's;
        // DS3's rates against kinds of enemy in place of the template's.
        var ds3Stats = Param(("saWeaponDamage", S16), ("throwAtkRate", S16), ("parryDamageLife", S16), ("defMaterial", S16), ("enableParry", U8), ("guardLevel", U8),
            ("antiDemonDamageRate", F32), ("antHollowDamageRate", F32));
        var erStats = Param(("saWeaponDamage", F32), ("throwAtkRate", S16), ("parryDamageLife", S16), ("defSeMaterial1", PARAMDEF.DefType.u16), ("enableParry", U8),
            ("guardLevel", S8), ("weakA_DamageRate", F32), ("weakD_DamageRate", F32), ("weakF_DamageRate", F32), ("wepmotionCategory", U8));
        var ds3Dagger = Add(ds3Stats, 1000000, ("saWeaponDamage", 8), ("throwAtkRate", 30), ("parryDamageLife", 14), ("defMaterial", 3), ("enableParry", 1), ("guardLevel", 1),
            ("antiDemonDamageRate", 1f), ("antHollowDamageRate", 1.2f));
        var erCopy = Add(erStats, 80000000, ("saWeaponDamage", 12f), ("throwAtkRate", 130), ("parryDamageLife", -1), ("defSeMaterial1", 50), ("enableParry", 0),
            ("guardLevel", 3), ("weakA_DamageRate", 1.2f), ("weakD_DamageRate", 1.3f), ("weakF_DamageRate", 1f), ("wepmotionCategory", 33));
        Check(WeaponPort.CopyShared(ds3Dagger, erCopy) == 6 && (float)erCopy["saWeaponDamage"].Value == 8f && Convert.ToInt32(erCopy["throwAtkRate"].Value) == 30
              && Convert.ToInt32(erCopy["parryDamageLife"].Value) == 14 && Convert.ToInt32(erCopy["defSeMaterial1"].Value) == 3 && Convert.ToInt32(erCopy["enableParry"].Value) == 1
              && Convert.ToInt32(erCopy["guardLevel"].Value) == 1 && (float)erCopy["weakA_DamageRate"].Value == 1f
              && (float)erCopy["weakD_DamageRate"].Value == 1f && (float)erCopy["weakF_DamageRate"].Value == 1.2f && Convert.ToInt32(erCopy["wepmotionCategory"].Value) == 33,
            "weapons: DS3's poise damage, crit, parry window, guard and block sound replace the template's; its bonus rates give way to DS3's (hollows, kind F); its class stays");

        // The weapon's own share of a swing's stamina, and the values Paramdex has no DS3 name for but stand in the same
        // place: toxic and frost through a block, the second blade in a phantom's colour. No share (0) keeps the template's.
        var ds3Share = Param(("StaminaConsumeRate", F32), ("toxicGuardResist", U8), ("Unk31", U8), ("Unk9", U8), ("WepSpMask5", U8));
        var erShare = Param(("staminaConsumptionRate", F32), ("diseaseGuardResist", U8), ("freezeGuardResist", U8), ("wepCollidableType1", U8), ("isSoulParamIdChange_model1", U8));
        var erTwin = Add(erShare, 80010000, ("staminaConsumptionRate", 1f), ("diseaseGuardResist", 15), ("freezeGuardResist", 15), ("wepCollidableType1", 1));
        var erArrow = Add(erShare, 80020000, ("staminaConsumptionRate", 1.07f));
        Check(WeaponPort.CopyShared(Add(ds3Share, 6000000, ("StaminaConsumeRate", 1.182f), ("toxicGuardResist", 20), ("Unk31", 25), ("Unk9", 2), ("WepSpMask5", 1)), erTwin) == 5
              && (float)erTwin["staminaConsumptionRate"].Value == 1.182f && Convert.ToInt32(erTwin["diseaseGuardResist"].Value) == 20 && Convert.ToInt32(erTwin["freezeGuardResist"].Value) == 25
              && Convert.ToInt32(erTwin["wepCollidableType1"].Value) == 2 && Convert.ToInt32(erTwin["isSoulParamIdChange_model1"].Value) == 1,
            "weapons: a swing costs DS3's share of stamina, a block holds off toxic and frost like DS3's, and the second blade takes a phantom's colour");
        Check(WeaponPort.CopyShared(Add(ds3Share, 100000), erArrow) == 4 && (float)erArrow["staminaConsumptionRate"].Value == 1.07f, "weapons: a DS3 row without a share of stamina doesn't make swings free");

        // How far a move goes on through a hit: DS3's rows under numbers Elden Ring's table leaves free, in two forms.
        var ds3Swing = Add(Param(("Unk12", F32), ("Unk13", U8)), 6000000, ("Unk12", 0.211f), ("Unk13", 1));
        var erSwing = Add(Param(("toughnessCorrectRate", F32), ("isValidTough_ProtSADmg", U8)), 3000000, ("toughnessCorrectRate", 0.059f));
        Check(WeaponPort.CopyShared(ds3Swing, erSwing) == 2 && (float)erSwing["toughnessCorrectRate"].Value == 0.211f && Convert.ToInt32(erSwing["isValidTough_ProtSADmg"].Value) == 1,
            "poise: a greatsword's own poise during a swing, and that it counts without any armour, replace the template's");
        int[] ds3Poise = [1, 2, 18, 50, 100, 150, 160, 170, 180, 200, 202, 218], erPoise = [0, 2, 18, 50, 100, 150, 160, 170, 180, 200, 205, 251];
        var numbers = ds3Poise.SelectMany(n => new[] { PoisePort.Number(n, true), PoisePort.Number(n, false) }).ToList();
        Check(numbers.All(n => n is > 0 and < 256 && !erPoise.Contains(n.Value)) && numbers.Distinct().Count() == numbers.Count && PoisePort.Number(300, true) is null && PoisePort.Number(0, false) is null,
            "poise: every DS3 row has two numbers of its own that fit the event's byte and none of Elden Ring's");
        Check(PoisePort.Convert([160, 1, 0, 0, 0, 0, 0x80, 0x3F]) is { } swing && swing[0] == PoisePort.Number(160, true) && swing[1] == 1 && swing[7] == 0x3F
              && PoisePort.Convert([202, 0, 0, 0, 0, 0, 0x80, 0x3F]) is { } roll && roll[0] == PoisePort.Number(202, false) && PoisePort.Convert([99, 1, 0, 0, 0, 0, 0x80, 0x3F]) is null,
            "poise: a move's event names the row that takes the weapon's poise or the one that doesn't, and one that names no DS3 row is left out");
        var ds3Rows = Param(("Toughness", F32), ("DamageLvlThreshold", S32), ("IsToughnessEffective", U8), ("SpEffectId", S32));
        Add(ds3Rows, 160, ("Toughness", 1f), ("DamageLvlThreshold", 80), ("SpEffectId", 6352));
        Add(ds3Rows, 1, ("Toughness", 1f), ("SpEffectId", -1));
        Add(ds3Rows, 50, ("Toughness", 0.15f), ("DamageLvlThreshold", 5), ("IsToughnessEffective", 1), ("SpEffectId", 6360));
        var erRows = Param(("correctionRate", F32), ("minToughness", S32), ("isNonEffectiveCorrectionForMin", U8), ("spEffectId", S32), ("proCorrectionRate", F32), ("pad", F32));
        Add(erRows, 2, ("correctionRate", 0.2f), ("spEffectId", 6352), ("proCorrectionRate", 0.5f), ("pad", 1f));
        PARAM Hits(params (int Id, int Small)[] rows) { var p = Param(("dmgLv_S", S8)); foreach (var (id, small) in rows) Add(p, id, ("dmgLv_S", small)); return p; }
        PARAM erTaken = Hits((6352, 1), (6360, 2)), ds3Taken = Hits((6352, 1), (6360, 0));
        var poiseLine = PoisePort.AddRows(erRows, ds3Rows, erTaken, ds3Taken, id => id + 1_000_000);
        string Row(int ds3, bool weapon) => erRows[PoisePort.Number(ds3, weapon)!.Value] is { } r ? string.Join(' ', r.Cells.Select(c => Convert.ToString(c.Value, System.Globalization.CultureInfo.InvariantCulture))) : "none";
        Check(Row(160, true) == "1 80 0 6352 1 1" && Row(160, false) == "0 100 1 6352 1 1" && Row(1, false) == "0 100 1 -1 1 1" && Row(50, false) == "0 15 1 1006360 1 1"
              && Row(50, true) == "0.15 5 1 1006360 1 1" && Row(2, true) == "none" && (float)erRows[2]["correctionRate"].Value == 0.2f && !poiseLine.Contains("FAIL"),
            $"poise: a row says DS3's rate and minimum, or the same in points without a weapon, with DS3's way of taking hits ({poiseLine}; {Row(160, false)}; {Row(50, true)})");
        Check(PoisePort.AddRows(erRows, ds3Rows, erTaken, ds3Taken, null).Contains("6 there already") && erRows.Rows.Count == 7, "poise: the weapons' and the enemies' step can both add the rows");

        // What kind of hit an attack, a bullet and a weapon deal: DS3's numbers in Elden Ring's.
        var ds3Hit = Param(("AtkAttribute", U8), ("spAttribute", S8), ("atkMaterial", S8), ("atkPowForSfxSe", U8));
        var erHit = Param(("atkAttribute", U8), ("spAttribute", U8), ("spAttributeVariationValue", U8), ("atkMaterial", U8), ("atkPow_forSfx", U8));
        int[] Hit(int id, int blow, int element, int material, int size)
        {
            var to = Add(erHit, id, ("atkAttribute", 253), ("spAttribute", 22), ("spAttributeVariationValue", 3), ("atkMaterial", 4), ("atkPow_forSfx", 4));
            HitKinds.Attack(Add(ds3Hit, id, ("AtkAttribute", blow), ("spAttribute", element), ("atkMaterial", material), ("atkPowForSfxSe", size)), to);
            return to.Cells.Select(c => Convert.ToInt32(c.Value)).ToArray();
        }
        Check(Hit(1, 1, 1, 0, 1).SequenceEqual([0, 0, 0, 0, 0]) && Hit(2, 2, 2, 1, 2).SequenceEqual([1, 11, 0, 6, 2])
              && Hit(3, 3, 6, 5, 0).SequenceEqual([2, 12, 0, 6, 1]) && Hit(4, 4, 9, 3, 2).SequenceEqual([3, 13, 1, 3, 2])
              && Hit(5, 0, 3, 4, 4).SequenceEqual([3, 10, 0, 3, 1]) && Hit(6, 4, -1, -1, 0).SequenceEqual([3, 255, 0, 255, 1]),
            "hits: DS3's slash, strike, thrust and plain are one number lower, its elements, materials and sizes Elden Ring's; the weapon's own stays the weapon's");

        var ds3Named = Param(("pad1", U8));
        var erNamed = Param(("atkBehaviorId", U8));
        int Named(int id, int ds3Name, int template)
        {
            var to = Add(erNamed, id, ("atkBehaviorId", template));
            HitKinds.Attack(Add(ds3Named, id, ("pad1", ds3Name)), to);
            return Convert.ToInt32(to.Cells[0].Value);
        }
        Check(Named(1, 0, 9) == 9 && Named(2, 1, 0) == 1 && Named(3, 9, 9) == 2 && Named(4, 6, 0) == HitKinds.Shove && Named(5, 7, 0) == 107 && Named(6, 5, 0) == 0,
            "hits: an attack names itself to the script as in DS3 (roll, shove, kick, burning ground), under numbers Elden Ring's scripts don't use for something else");

        // The noise an attack makes: DS3's distances under numbers that mean others in Elden Ring.
        var ds3Noise = Param(("Radius", F32), ("lifeFrame", F32), ("bSpEffectEnable", U8), ("Type", U8), ("fakeTargetType", U8), ("InterestCategory", U8));
        var erNoise = Param(("radius", F32), ("lifeFrame", F32), ("bSpEffectEnable", U8), ("type", U8), ("opposeTarget", U8), ("friendlyTarget", U8), ("rank", U8), ("aiSoundLevel", U8));
        Add(ds3Noise, 2030, ("Radius", 8f), ("lifeFrame", 0.1f), ("fakeTargetType", 1));
        Add(ds3Noise, 2300, ("Radius", 4f), ("fakeTargetType", 1));
        Add(ds3Noise, 4010, ("Radius", 5f), ("fakeTargetType", 2), ("InterestCategory", 1));
        Add(ds3Noise, 1500, ("Radius", 6f), ("fakeTargetType", 1), ("InterestCategory", 2));
        Add(erNoise, 0, ("aiSoundLevel", 50));
        Add(erNoise, 1500, ("radius", 7f), ("rank", 2));
        Add(erNoise, 2030, ("radius", 20f), ("lifeFrame", 0.5f), ("opposeTarget", 1), ("aiSoundLevel", 80));
        string Noise(int id)
        {
            int to = AttackNoise.Port(erNoise, ds3Noise, id);
            return $"{to}: " + string.Join(" ", erNoise[to]?.Cells.Select(c => Convert.ToString(c.Value, System.Globalization.CultureInfo.InvariantCulture)) ?? []);
        }
        Check(Noise(2030) == "2002030: 8 0.1 0 0 1 0 0 80" && Noise(2030).StartsWith("2002030") && Noise(2300) == "2002300: 4 0 0 0 1 0 0 50"
              && Noise(4010) == "2004010: 5 0 0 0 0 1 1 50" && Noise(1500).StartsWith("1500: 7") && Noise(0).StartsWith("0: ") && Noise(9999).StartsWith("0: ") && erNoise.Rows.Count == 6,
            "noise: enemies hear DS3's attacks as far as in DS3, on rows of their own; lures keep Elden Ring's, and an unknown noise is silent");
        var ds3Shot = Param(("atkAttribute", U8), ("spAttribute", U8), ("Material_AttackMaterial", U8));
        int[] Shot(int id, int blow, int element, int material)
        {
            var to = Add(ds3Shot, 100 + id, ("atkAttribute", 254), ("spAttribute", 254), ("Material_AttackMaterial", 254));
            HitKinds.Bullet(Add(ds3Shot, id, ("atkAttribute", blow), ("spAttribute", element), ("Material_AttackMaterial", material)), to);
            return to.Cells.Select(c => Convert.ToInt32(c.Value)).ToArray();
        }
        Check(Shot(1, 4, 2, 5).SequenceEqual([3, 11, 6]) && Shot(2, 0, 0, 0).SequenceEqual([254, 254, 0]) && Shot(3, 3, 255, 6).SequenceEqual([2, 254, 6]),
            "hits: a bullet without a kind or element of its own keeps its attack's");
        var erEffect = Param(("stateInfo", S32), ("poizonAttackPower", S32), ("bloodAttackPower", S32), ("freezeAttackPower", S32), ("spAttribute", U8), ("spAttributeVariationValue", U8));
        var ds3Effect = Param(("spAttribute", U8));
        int[] Status(int id, int ds3Element, params (string, object)[] values)
        {
            var to = Add(erEffect, id, values);
            HitKinds.Effect(Add(ds3Effect, id, ("spAttribute", ds3Element)), to);
            return to.Cells.TakeLast(2).Select(c => Convert.ToInt32(c.Value)).ToArray();
        }
        Check(Status(1, 4, ("bloodAttackPower", 33)).SequenceEqual([22, 0]) && Status(2, 4, ("stateInfo", 2)).SequenceEqual([20, 0])
              && Status(3, 1, ("freezeAttackPower", 60)).SequenceEqual([23, 0]) && Status(4, 9, ("stateInfo", 61)).SequenceEqual([13, 1])
              && Status(5, 0).SequenceEqual([254, 0]),
            "hits: each status effect has Elden Ring's own element, a weapon's coating the element of its damage");
        var armament = Param(("atkAttribute", U8), ("atkAttribute2", U8), ("spAttribute", U8), ("spAttributeVariationValue", U8), ("atkMaterial", U8),
            ("isNormalAttackType", U8), ("isSlashAttackType", U8), ("isThrustAttackType", U8));
        var darkBlade = Add(armament, 1, ("spAttribute", 9), ("isSlashAttackType", 1), ("isThrustAttackType", 1));
        PARAM.Row Blade(int id, int element) => Add(armament, id, ("atkAttribute", 3), ("atkAttribute2", 3), ("spAttribute", element), ("atkMaterial", 4));
        var (standard, fire) = (Blade(10, 0), Blade(20, 11));
        var (onStandard, onFire) = (Blade(11, 0), Blade(21, 11));
        HitKinds.Weapon(darkBlade, onStandard, standard, standard);
        HitKinds.Weapon(darkBlade, onFire, fire, standard);
        Check(onStandard.Cells.Take(5).Select(c => Convert.ToInt32(c.Value)).SequenceEqual([0, 2, 13, 1, 0])
              && onFire.Cells.Take(5).Select(c => Convert.ToInt32(c.Value)).SequenceEqual([0, 2, 11, 0, 0]),
            "hits: a weapon has DS3's blows, element and material; an affinity's element stays Elden Ring's");

        // A DS3 pyromancy flame (enablePyromancy, no miracle bit) casts Elden Ring incantations (the spell port's pyromancies).
        var ds3Catalyst = Param(("enableMagic", U8), ("enablePyromancy", U8), ("enableMiracle", U8));
        var erCatalyst = Param(("enableMagic", U8), ("enableSorcery", U8), ("enableMiracle", U8));
        var pyroFlame = Add(ds3Catalyst, 13400000, ("enableMagic", 0), ("enablePyromancy", 1), ("enableMiracle", 0));
        var flameCopy = Add(erCatalyst, 81520000, ("enableMagic", 0), ("enableSorcery", 0), ("enableMiracle", 1));
        WeaponPort.CopyShared(pyroFlame, flameCopy);
        var staff = Add(ds3Catalyst, 13060000, ("enableMagic", 1), ("enablePyromancy", 0), ("enableMiracle", 0));
        var staffCopy = Add(erCatalyst, 81300000, ("enableMagic", 1), ("enableSorcery", 0), ("enableMiracle", 0));
        WeaponPort.CopyShared(staff, staffCopy);
        Check(Convert.ToInt32(flameCopy["enableMiracle"].Value) == 1 && Convert.ToInt32(staffCopy["enableMiracle"].Value) == 0 && Convert.ToInt32(staffCopy["enableMagic"].Value) == 1,
            "weapons: a DS3 pyromancy flame casts incantations (pyromancies), a staff stays a sorcery catalyst");

        // Which stats raise a weapon's damage: DS3's flags under whichever number Elden Ring has them, else a row of their own.
        PARAM Sets(params (int Id, string Flags, int Rate)[] rows)
        {
            var param = Param([.. Enumerable.Range(0, 25).Select(i => ($"flag{i}", U8)), ("overwrite", S32)]);
            foreach (var (id, flags, rate) in rows)
                Add(param, id, [.. flags.Replace("/", "").Select((c, i) => ($"flag{i}", (object)(c - '0'))), ("overwrite", rate)]);
            return param;
        }
        const string ds3Usual = "11000/00100/00110/00010/00110", allFaith = "00010/00010/00010/00010/00010", allMagic = "00100/00100/00100/00100/00100";
        var ds3Sets = Sets((10000, ds3Usual, 0), (12000, "11010/00100/00110/00010/00110", 0), (10131100, "11000/00010/00110/00010/00110", 0));
        var erSets = Sets((10000, "11000/00100/00010/01000/00010", -1), (20000, allMagic, -1), (30000, allFaith, -1), (10010009, ds3Usual, 50), (10010010, ds3Usual, -1));
        var scaling = new ScalingStats(ds3Sets, erSets);
        string Flags(int? id) => string.Join("/", erSets[id ?? -1]?.Cells.Take(25).Select(c => Convert.ToString(c.Value)).Chunk(5).Select(kind => string.Concat(kind)) ?? []);
        int? faithBlade = scaling.Port(12000);
        Check(scaling.Port(10000) == 10010010 && faithBlade >= ScalingStats.Base && Flags(faithBlade) == "11010/00100/00110/00010/00110" && scaling.Port(12000) == faithBlade
              && Convert.ToInt32(erSets[faithBlade.Value]!["overwrite"].Value) == -1 && scaling.Port(-1) is null && scaling.Port(5) is null && scaling.Added == 1,
            "scaling: DS3's lightning goes with faith and its fire with intelligence too, under Elden Ring's number for those flags or a new one");
        Check(Flags(scaling.Catalyst(10131100, true, false)) == "00010/00010/00010/00010/00110" && Flags(scaling.Catalyst(10000, false, false)) == "00010/00010/00110/00010/00110"
              && Flags(scaling.Catalyst(10000, false, true)) == "00110/00110/00110/00110/00110",
            "scaling: a staff's sorceries go with its stats for magic, a talisman's miracles with faith, a flame's pyromancies with intelligence and faith");
        var ds3Armament = Param(("attackElementCorrectId", S32), ("enablePyromancy", U8), ("enableMiracle", U8));
        var erArmament = Param(("attackElementCorrectId", S32), ("enableMagic", U8), ("enableMiracle", U8));
        int Scaled(int id, int ds3Set, int erSet, int magic, int pyromancy, out bool changed)
        {
            var to = Add(erArmament, id, ("attackElementCorrectId", erSet), ("enableMagic", magic), ("enableMiracle", pyromancy));
            changed = scaling.Weapon(Add(ds3Armament, id, ("attackElementCorrectId", ds3Set), ("enablePyromancy", pyromancy)), to);
            return Convert.ToInt32(to["attackElementCorrectId"].Value);
        }
        Check(Scaled(1, 10000, 10000, 1, 0, out bool halberd) == 10010010 && halberd && Flags(Scaled(2, 10000, 30000, 0, 1, out _)) == "00110/00110/00110/00110/00110"
              && Scaled(3, 0, 10000, 0, 0, out bool none) == 10000 && !none,
            "scaling: a halberd that casts sorceries scales as a weapon, a pyromancy flame as a catalyst");

        // Effect models.
        var erModel = Model(0x2001A, true, (@"N:\GR\data\Material\mtd\sfx\matxml\S[A]_add_Soft.matxml", [("M_A__snp_Texture2D_0_AlbedoMap_0", @"N:\GR\data\Sfx\Tex\s00001_a.tif")]),
            (@"N:\GR\data\Material\mtd\sfx\matxml\S[ARSN]_em.matxml", [("S_ARSN__snp_Texture2D_2_AlbedoMap_0", ""), ("S_ARSN__snp_Texture2D_7_NormalMap_4", ""), ("S_ARSN__snp_Texture2D_1_EmissiveMap", "")]));
        var own = Model(0x2001A, true, (@"N:\GR\data\Material\mtd\sfx\matxml\s80010_S[AMSN]_em.matxml", [("x_AlbedoMap_0", "")]));
        var modelPort = new EffectModelPort([("s80201.flver", erModel), ("s80010.flver", own)]);
        Check(modelPort.TemplateCount == 2, "effect models: Elden Ring's general effect materials are the templates, not one model's own");
        Check(EffectModelPort.Candidates(@"N:\FDP\data\Material\mtd\sfx\S[ARSN]_glow_al _Soft.mtd").SequenceEqual(["s[arsn]_glow_al_soft", "s[amsn]_glow_al_soft", "s[arsn]_al", "s[amsn]_al"])
              && EffectModelPort.Candidates("S[A]_add.mtd").Contains("s[a]_add_soft") && EffectModelPort.Candidates("S[ARSN]_e.mtd").Contains("s[amsn]_em"),
            "effect models: a DS3 material takes Elden Ring's of the same name, then the nearest one");
        var frost = Model(0x20014, false, (@"N:\FDP\data\Material\mtd\sfx\S[A]_add_Soft.mtd", [("g_DiffuseTexture", @"N:\FDP\data\Sfx\Tex\s11655.tif")]),
            (@"N:\FDP\data\Material\mtd\sfx\S[ARSN]_em_Soft.mtd", [("g_DiffuseTexture", @"N:\FDP\data\Sfx\Tex\s08120_a.tif"), ("g_BumpmapTexture", @"N:\FDP\data\Sfx\Tex\s08120_n.tif"),
                ("g_EmissiveTexture", @"N:\FDP\data\Sfx\Tex\s00004.tif"), ("g_DisplacementTexture", @"N:\LiveTokyo\data\model\common\tex\dummy128.tga")]));
        Check(EffectModelPort.TextureIds(frost).Order().SequenceEqual([4, 8120, 11655]), "effect models: a model's effect textures are found from its materials (not shared dummies)");
        Check(modelPort.Unsupported(frost) is null && modelPort.Unsupported(Model(0x20014, false, (@"N:\FDP\data\Material\mtd\map\M[ARSN].mtd", [("g_DiffuseTexture", "")]))) is not null,
            "effect models: a model is convertible only when every material has an Elden Ring equivalent");
        var portedModel = FLVER2.Read(modelPort.Convert(frost, t => t == 4 ? null : 900000 + t));
        Check(portedModel.Header.Version == 0x2001A && portedModel.Skeletons?.AllSkeletons.Count == portedModel.Nodes.Count, "effect models: Elden Ring's FLVER version, with a skeleton set");
        Check(portedModel.Materials[0].MTD.EndsWith("S[A]_add_Soft.matxml") && portedModel.Materials[1].MTD.EndsWith("S[ARSN]_em.matxml"), "effect models: materials are Elden Ring's");
        Check(portedModel.Materials[0].Textures.Single().Path == @"N:\GR\data\Sfx\Tex\s911655.tif"
              && portedModel.Materials[1].Textures.Select(t => t.Path).SequenceEqual([@"N:\GR\data\Sfx\Tex\s908120_a.tif", @"N:\GR\data\Sfx\Tex\s908120_n.tif", ""]),
            "effect models: textures go into the Elden Ring slots of the same kind under their new names; an unported one stays the default");
        Check(portedModel.Meshes.All(m => m.Vertices.All(v => v.Tangents.Count == 1)) && portedModel.Meshes[0].Vertices[1].Position.X == 1f, "effect models: DS3's geometry, with the tangent Elden Ring's layout carries");

        // The nodes an effect model's pieces hang on: marked as Elden Ring marks its own, with the box where the node puts
        // the piece; one a vertex names but the model doesn't hold (DS3's 127) is its mesh's own; a skinned mesh's bone
        // list goes, its vertices name the bones themselves.
        var hung = FLVER2.Read(Model(0x20014, false, (@"N:\FDP\data\Material\mtd\sfx\S[A]_add_Soft.mtd", [("g_DiffuseTexture", "")]), (@"N:\FDP\data\Material\mtd\sfx\S[A]_add_Soft.mtd", [("g_DiffuseTexture", "")])));
        hung.Nodes[0].ParentIndex = -1;
        foreach (var name in new[] { "carrier", "shard", "bone", "unused" })
            hung.Nodes.Add(new FLVER.Node { Name = name, ParentIndex = (short)(name == "shard" ? 1 : -1), FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        hung.Nodes[1].Translation = new System.Numerics.Vector3(0, 10, 0);
        foreach (var (v, node) in hung.Meshes[0].Vertices.Zip([2, 2, 127]))
            v.NormalWs[0] = node;
        hung.BufferLayouts.Add([.. hung.BufferLayouts[0], new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0), new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0)]);
        hung.Meshes[1].VertexBuffers[0] = new FLVER2.VertexBuffer(1);
        hung.Meshes[1].UseBoneWeights = true;
        hung.Meshes[1].NodeIndex = 12;
        hung.Meshes[1].BoneIndices = [3];
        foreach (var v in hung.Meshes[1].Vertices)
            v.BoneWeights = new FLVER.VertexBoneWeights { [0] = 1f };
        int before = modelPort.Strayed;
        hung = FLVER2.Read(modelPort.Convert(hung.Write(), _ => null));
        Check(hung.Meshes[0].Vertices.Select(v => v.NormalW).SequenceEqual([2, 2, 0]) && modelPort.Strayed == before + 1 && hung.Meshes[1].NodeIndex == 0
              && hung.Meshes[1].BoneIndices.Count == 0 && hung.Meshes[1].Vertices.All(v => v.BoneIndices[0] == 3),
            "effect models: every piece names a node the model holds, a skinned one its bones themselves");
        Check(hung.Nodes.Select(n => (int)n.Flags).SequenceEqual([12, 8, 12, 8, 1]) && hung.Header.BoundingBoxMax is { X: 2, Y: 10 } && hung.Meshes[0].BoundingBox.Unk.Y == 5,
            "effect models: nodes are marked as Elden Ring marks its own (pieces, bones, carriers, unused), and the boxes hold each piece where its node puts it");

        // A sound an effect holds while its node lives: played once (flag cleared) unless the map lists it as a
        // sound with a Stop event, which Elden Ring can end; either way it is renumbered.
        var js = new FxrPort.FxrScript();
        var holding = js.Sample(440501, 0, 5, heldSound: 660200);
        Check(js.Inspect(holding) is { } heldInfo && heldInfo.HeldSounds is [660200] && heldInfo.Sounds.Contains(660200) && heldInfo.UnheldSounds is [],
            "held sounds: a DS3 effect's held sound is read, and is not among the ones it plays without holding");
        const string renumber = "\"3\":{\"660200\":900660200}";
        var once = js.SoundsOfConverted(js.Convert(holding, 900440501, $"{{\"once\":{{\"all\":1}},\"held\":{{}},{renumber}}}"));
        Check(once.Held.Length == 0 && once.Sounds is [900660200], "held sounds: without a Stop event the sound plays once");
        var kept = js.SoundsOfConverted(js.Convert(holding, 900440501, $"{{\"once\":{{\"all\":1}},\"held\":{{\"660200\":1}},{renumber}}}"));
        Check(kept.Held is [900660200] && kept.Sounds is [900660200], "held sounds: a sound with a Stop event stays held");
        var other = js.SoundsOfConverted(js.Convert(holding, 900440501, $"{{\"once\":{{\"all\":1}},\"held\":{{\"660201\":1}},{renumber}}}"));
        Check(other.Held.Length == 0, "held sounds: another sound's Stop event doesn't keep this one held");
        var all = js.SoundsOfConverted(js.Convert(holding, 900440501, $"{{\"once\":{{}},{renumber}}}"));
        Check(all.Held is [900660200], "held sounds: kept as they are when nothing asks to play them once");

        // An enemy's effect with a moving model (a Judicator's ghost knights, an infested corpse's maggots): the model's
        // animations come along under the model's new number; animations no model has the number of get one of their own.
        var movingFx = new FxrPort.Ds3Effects();
        void Ds3Add(string name, byte[] bytes, FxrPort.Kind? kind, int id)
        {
            var file = new FxrPort.Ds3File(new BinderFile(Binder.FileFlags.Flag1, id, name, bytes), "test");
            if (kind is { } k)
                movingFx.Resources[(k, id)] = file;
            else
                movingFx.Fxr[id] = file;
        }
        foreach (var (id, model, anibnd) in new[] { (700, 4002, 4002), (701, 4003, 4100), (702, 4003, 4101), (703, 4003, 4102), (704, 4003, 0) })
            Ds3Add($"f{id:D9}.fxr", js.MovingSample(id, model, anibnd, 3), null, id);
        foreach (var m in new[] { 4000, 4002, 4003 })
            Ds3Add($"s{m:D5}.flver", Model(0x20014, false, (@"N:\FDP\data\Material\mtd\sfx\S[A]_add_Soft.mtd", [("g_DiffuseTexture", "")])), FxrPort.Kind.Model, m);
        foreach (var ani in new[] { 4002, 4100, 4102 })
            Ds3Add($"s{ani:D5}.anibnd", BitConverter.GetBytes(ani), FxrPort.Kind.Anibnd, ani);
        var movingBinder = new BND4();
        movingBinder.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\GR\data\INTERROOT_win64\sfx\effect\f000000001.fxr", [1]));
        var movingLayout = new FxrPort.ChrBinderLayout([(movingBinder, new DCX.NoCompressionInfo())]);
        (movingBinder, _) = movingLayout.Create();
        var moving = new FxrPort.ChrConverter(movingFx, () => [("s80201.flver", erModel)])
        {
            ConvertAnimations = (ds3, newId) => BitConverter.ToInt32(ds3) == 4102 ? throw new InvalidDataException("broken") : ([.. ds3, .. BitConverter.GetBytes(newId)], "2 bones"),
        };
        var movingAdded = moving.AddTo(movingBinder, [700, 701, 702, 703, 704], movingLayout);
        int[][] Moves(int id) => js.MovingOfConverted(movingBinder.Files.Single(f => f.Name.EndsWith($"f{800_000_000 + id}.fxr")).Bytes);
        Check(movingAdded.Effects.Keys.Order().SequenceEqual([700, 701, 704]) && Moves(700) is [[950_001, 950_001, 3]] && Moves(701) is [[950_002, 950_003, 3]] && Moves(704) is [[950_002, 0, 3]],
            "moving effect models: an enemy's effect names the model's animations by their new number, the model's own in both games");
        Check(movingAdded.Reasons[702].Contains("s4101 missing") && movingAdded.Reasons[703].Contains("broken"),
            "moving effect models: an effect whose animations DS3 lacks or that can't be converted is left out with the reason");
        Check(movingBinder.Files.Where(f => f.Name.EndsWith(".anibnd")).Select(f => (f.ID, f.Name, BitConverter.ToInt32(f.Bytes, 4))).SequenceEqual(
                  [(300_000, @"N:\GR\data\INTERROOT_win64\sfx\hkx\s950001.anibnd", 950_001), (300_001, @"N:\GR\data\INTERROOT_win64\sfx\hkx\s950003.anibnd", 950_003)])
              && System.Text.Encoding.ASCII.GetString(movingBinder.Files.Single(f => f.Name.EndsWith("f800000700.ffxreslist")).Bytes) == "s950001.sib\r\ns950001_skeleton.hkt\r\n",
            "moving effect models: the animations are in the enemy's effect binder, their skeleton in the effect's list");

        // Lighting: DS3 billboards have none, Elden Ring draws an unset one unlit, as DS3 draws them all: smoke and fog
        // cards (Normal, Unk6) stay unlit like glows (lit, the High Wall's fog banks vanished in shade, 2026-12-23).
        var smoke = js.Sample(830050, 0, 5);
        var glow = js.Sample(830051, 0, 5, blendMode: 4);
        var unk6 = js.Sample(830052, 0, 5, blendMode: 6);
        const string noSounds = "\"once\":{},\"held\":{}";
        var portMap = $"{{{noSounds},\"lights\":{{\"all\":1}}}}";
        Check(js.LightingOfConverted(js.Convert(smoke, 900830050, portMap)) is [-1], "lighting: a DS3 smoke billboard (Normal blend) stays unlit, as DS3 draws it");
        Check(js.LightingOfConverted(js.Convert(unk6, 900830052, portMap)) is [-1], "lighting: a DS3 Unk6 billboard (fog card) stays unlit too");
        Check(js.LightingOfConverted(js.Convert(glow, 900830051, portMap)) is [-1], "lighting: an additive DS3 billboard (a glow) stays unlit");

        // How bright an effect is drawn (EffectStrength): by DS3's exposure of its map, never by the port's.
        Check(MathF.Abs(EffectStrength.Of(null) - 0.872f) < 1e-3f && EffectStrength.Of(0) == EffectStrength.Of(null)
              && MathF.Abs(EffectStrength.Of(2f) / EffectStrength.Of(null) - 2 / 2.3f) < 1e-3f,
            $"effect strength: 0.87 of DS3's on the High Wall whatever the port's exposure ({EffectStrength.Of(null):0.###}), a map's own by its DS3 exposure");
        Check(EffectStrength.AreaOf("/sfx/frpg_sfxbnd_m35_effect.ffxbnd.dcx") == 35 && EffectStrength.AreaOf("/sfx/frpg_sfxbnd_commoneffects_effect.ffxbnd.dcx") is null
              && EffectStrength.AreaOf("/sfx/frpg_sfxbnd_dlc1_effect.ffxbnd.dcx") is null && EffectStrength.AreaOf("/sfx/frpg_sfxbnd_c1280.ffxbnd.dcx") is null,
            "effect strength: an effect of a map's own binder takes that map's exposure");
        // Billboards in Source, Normal, Multiply, Add, Subtract, Unk6 and Unk7, a heat shimmer, a blur, a lit and an unlit model, all at 2.
        var layers = js.StrengthSample(835030, 5, [1, 2, 3, 4, 5, 6, 7], 7013, 4050);
        var halved = js.StrengthsOfConverted(js.Convert(layers, 900835030, $"{{{noSounds},\"strength\":{{\"all\":0.25,\"835030\":0.5}},\"litModels\":{{\"7013\":1}}}}"));
        Check(halved.Length == 11 && halved.Zip([1f, 1, 2, 1, 1, 1, 1, 2, 2, 2, 1]).All(p => MathF.Abs(p.First - p.Second) < 1e-3f),
            $"effect strength: every layer takes the effect's, but not a filter over the scene, a heat shimmer, a blur or a model the scene lights ({string.Join(" ", halved)})");
        Check(js.StrengthsOfConverted(js.Convert(layers, 900835031, $"{{{noSounds},\"strength\":{{\"all\":0.25,\"1\":0.5}}}}")) is { Length: 11 } common && common[0] == 0.5f
              && js.StrengthsOfConverted(js.Convert(layers, 900835030, $"{{{noSounds}}}")).All(v => v == 2),
            "effect strength: an effect no map owns takes the common one; without one it keeps DS3's");
        Check(EffectModelPort.LitMaterial(@"N:\FDP\data\Sfx\Material\S[ARSN]_e.mtd") && !EffectModelPort.LitMaterial("S[ARSN]_em.mtd") && !EffectModelPort.LitMaterial("S[A]_add_Soft.mtd"),
            "effect strength: a lit effect model is one with lit materials that don't glow");

        // What an effect does to the light around it, for the lamps the map port places at DS3's flames: a flame
        // glows (additive) warm without a light of its own; smoke doesn't glow; an effect it plays counts with it.
        var flame = js.Inspect(js.FlameSample(839010, 5, 1, 0.6f, 0.3f, false));
        Check(flame is { Lights: 0, Glow: 1 } && flame.GlowColour is [1, > 0.59f and < 0.61f, > 0.29f and < 0.31f], $"looks: a DS3 flame glows warm with no light of its own ({flame.Lights}, {flame.Glow})");
        var lantern = js.Inspect(js.FlameSample(840060, 5, 1, 0.6f, 0.3f, true));
        Check(lantern is { Lights: 1, Glow: 1 }, "looks: a light the effect carries itself is counted");
        Check(js.Inspect(smoke) is { Lights: 0, Glow: 0, GlowColour: null } && js.Inspect(glow).Glow == 1 && js.Inspect(unk6).Glow == 0,
            "looks: smoke (Normal, Unk6 blend) doesn't glow, an additive billboard does");
        var family = new Dictionary<int, (byte[] Bytes, FxrPort.FxrScript.Info Info)>
        {
            [1] = ([], js.Inspect(js.Sample(1, 2, 5))),
            [2] = ([], flame),
            [3] = ([], lantern),
        };
        Check(FxrPort.LookOf(1, family) is { Lights: 0, Glow: 1, IsFlame: true, Why: "flame" } && FxrPort.LookOf(3, family) is { IsFlame: false, Why: "carries its own light" },
            "looks: an effect takes the look of the effects it plays; one with its own light is not a flame");

        // Point lights: DS3's are a tenth of Elden Ring's in the dark and half fade out within centimetres (falloff
        // 0.01); with map.lights they take Elden Ring's settings (fxr-port.js erLight), without it they stay as converted.
        var candle = js.FlameSample(839010, 5, 1, 0.6f, 0.3f, true, 0.01f);
        var erLit = js.LightsOfConverted(js.Convert(candle, 900839010, $"{{{noSounds},\"lights\":{{\"all\":1}},\"strength\":{{\"all\":0.8715}}}}"));
        var asRead = js.LightsOfConverted(js.Convert(candle, 900839010, $"{{{noSounds},\"lights\":{{}}}}"));
        static bool Near(float? v, float want) => v is { } x && Math.Abs(x - want) < 0.01f * Math.Max(1, want);
        Check(erLit is [{ } l] && Near(l.Strength, 100) && Near(l.Adaptation, 1) && Near(l.Falloff, 0.25f) && Near(l.Radius, 3) && Near(l.Volume, 0.5f),
            $"lights: a DS3 point light takes Elden Ring's settings (x10 strength, adaptation 1, volume 0.5) and DS3's tight falloff 0.01 becomes 0.25, a small pool (0.01 puts the light out in Elden Ring): {string.Join(" ", erLit.Select(x => x.ToString()))}");
        // DS3's other lights (falloff 1, an ordinary falloff) keep DS3's value; a quarter of the radius (#234) spread
        // a light of radius over 4 m almost evenly over its radius.
        var wide = js.LightsOfConverted(js.Convert(js.FlameSample(839012, 5, 1, 0.6f, 0.3f, true, 1f), 900839012, $"{{{noSounds},\"lights\":{{\"all\":1}},\"strength\":{{\"all\":0.8715}}}}"));
        Check(wide is [{ } o] && Near(o.Strength, 100) && Near(o.Falloff, 1),
            $"lights: a DS3 light with an ordinary falloff (1) keeps it: {string.Join(" ", wide.Select(x => x.ToString()))}");
        Check(asRead is [{ } r] && Near(r.Strength, 10) && Near(r.Adaptation, 0) && Near(r.Falloff, 0.01f) && Near(r.Volume, 0),
            $"lights: an effect not named in map.lights keeps the light as converted: {string.Join(" ", asRead.Select(x => x.ToString()))}");
        var dimmer = js.LightsOfConverted(js.Convert(candle, 900839010, $"{{{noSounds},\"lights\":{{\"all\":1}},\"strength\":{{\"all\":0.13}}}}"));
        Check(dimmer is [{ } d2] && Near(d2.Strength, 100 * 0.13f / 0.8715f), $"lights: an effect's light follows the exposure with what it draws: {string.Join(" ", dimmer.Select(x => x.ToString()))}");
        var glowOnly = js.LightsOfConverted(js.Convert(js.FlameSample(839011, 5, 1, 0.6f, 0.3f, false), 900839011, $"{{{noSounds},\"lights\":{{\"all\":1}},\"strength\":{{\"all\":0.8715}}}}"));
        Check(glowOnly.Length == 0, "lights: an effect without a light gets none");
        // Spot lights (Friede's hall windows, f845210/f845211): the same strength, dimming and glow in the air, which
        // draws the light shaft inside the cone.
        var window = js.SpotSample(845210);
        var spotLit = js.LightsOfConverted(js.Convert(window, 900845210, $"{{{noSounds},\"lights\":{{\"all\":1}},\"strength\":{{\"all\":0.8715}}}}"));
        var spotRead = js.LightsOfConverted(js.Convert(window, 900845210, $"{{{noSounds},\"lights\":{{}}}}"));
        Check(spotLit is [{ Kind: "spot" } sl] && Near(sl.Strength, 25.5f) && Near(sl.Adaptation, 1) && Near(sl.Volume, 0.5f) && Near(sl.Radius, 48),
            $"lights: a DS3 spot light takes Elden Ring's settings (x10 strength, adaptation 1, volume 0.5, reach kept): {string.Join(" ", spotLit.Select(x => x.ToString()))}");
        Check(spotRead is [{ Kind: "spot" } sr] && Near(sr.Strength, 2.55f) && Near(sr.Volume, 0),
            $"lights: an effect not named in map.lights keeps the spot light as converted: {string.Join(" ", spotRead.Select(x => x.ToString()))}");

        Console.WriteLine(failures == 0 ? "effects-selftest: all checks passed" : $"effects-selftest: {failures} FAILED");
        return failures == 0 ? 0 : 1;
    }
}
