using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The enemy effect, sound and ability port (<see cref="ChrEffects"/>) on small files and params built in memory (no
/// game files), run as part of enemy-selftest: a character's effect binder (layout, IDs, textures, resource lists),
/// its moves' events (effects, SpEffects, projectiles, sounds; the template's dropped), enemy SpEffect rows and the
/// NpcParam row.
/// </summary>
public static class ChrEffectsSelfTest
{
    private static PARAM Param(params (string Name, PARAMDEF.DefType Type)[] fields)
    {
        var def = new PARAMDEF();
        foreach (var (name, type) in fields)
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var param = new PARAM { Rows = [] };
        param.ApplyParamdef(def);
        return param;
    }

    private static PARAM.Row Add(PARAM param, int id, string name, params (string Field, object Value)[] values)
    {
        var row = new PARAM.Row(id, name, param.AppliedParamdef);
        foreach (var (field, value) in values)
            row[field].Value = Convert.ChangeType(value, row[field].Value.GetType());
        param.Rows.Add(row);
        return row;
    }

    private static byte[] Ints(params int[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    public static int Run()
    {
        try { return Checks(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"FAIL the effect checks stopped: {e}");
            return 1;
        }
    }

    private static int Checks()
    {
        int failures = 0;
        void Check(string what, bool ok)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, F32 = PARAMDEF.DefType.f32, U8 = PARAMDEF.DefType.u8, S8 = PARAMDEF.DefType.s8, S16 = PARAMDEF.DefType.s16;

        // A character effect binder as Elden Ring lays one out.
        var sampleBinder = new BND4();
        sampleBinder.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\GR\data\INTERROOT_win64\sfx\effect\f000450100.fxr", [1]));
        sampleBinder.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 100000, @"N:\GR\data\INTERROOT_win64\sfx\tex\s04500.tpf", [2]));
        sampleBinder.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 400000, @"N:\GR\data\INTERROOT_win64\sfx\ResourceList\f000450100.ffxreslist", [3]));
        var layout = new FxrPort.ChrBinderLayout([(sampleBinder, new DCX.NoCompressionInfo())]);
        var (binder, _) = layout.Create();
        {
            var vfxDef = new PARAMDEF { ParamType = "SP_EFFECT_VFX_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
            vfxDef.Fields.Add(new PARAMDEF.Field(vfxDef, PARAMDEF.DefType.s32, "midstSfxId"));
            vfxDef.Fields.Add(new PARAMDEF.Field(vfxDef, PARAMDEF.DefType.f32, "EmissiveIntensityScale"));
            vfxDef.Fields.Add(new PARAMDEF.Field(vfxDef, PARAMDEF.DefType.f32, "CinderIntensityScale"));
            var watcherFire = new PARAM.Row(50470, "", vfxDef); // DS3 12240's visual: emissive 3, cinder 1
            watcherFire["EmissiveIntensityScale"].Value = 3f;
            watcherFire["CinderIntensityScale"].Value = 1f;
            var none = new PARAM.Row(60220, "", vfxDef); // a visual that leaves the model's own strength: -1
            none["EmissiveIntensityScale"].Value = -1f;
            Check("ember glow: a DS3 visual that sets an emissive strength gives an ember glow map that one (3), one at -1 leaves the model's own",
                Ds3Glow.Lit(watcherFire) == 3f && Ds3Glow.Lit(none) is null && Ds3Glow.Burning(watcherFire) == 1f && Ds3Glow.Burning(none) is null);
        }
        Check("effect binder: a new one is empty and Elden Ring's kinds are known", layout.CanCreate && binder.Files.Count == 0 && layout.Known(".fxr") && layout.Known(".flver"));
        layout.Add(binder, ".ffxreslist", "f800000001.ffxreslist", [9]);
        layout.Add(binder, ".fxr", "f800000001.fxr", [9]);
        layout.Add(binder, ".flver", "s950000.flver", [9]);
        layout.Add(binder, ".fxr", "f800000002.fxr", [9]);
        layout.Add(binder, ".fxr", "f800000001.fxr", [7]);
        Check("effect binder: files sit by kind in ID order (effects from 0, models 200000, lists 400000), a kind Elden Ring's samples lack takes its usual folder, a file of the same name is replaced",
            binder.Files.Select(f => f.ID).SequenceEqual([0, 1, 200000, 400000]) && binder.Files[0].Bytes[0] == 7
            && binder.Files[2].Name == @"N:\GR\data\INTERROOT_win64\sfx\model\s950000.flver" && binder.Files[1].Name.EndsWith(@"\sfx\effect\f800000002.fxr"));

        // DS3 effects: 500 plays 501; 502 uses a texture DS3 doesn't ship; 503 plays 502.
        var js = new FxrPort.FxrScript();
        var ds3Fx = new FxrPort.Ds3Effects();
        void Fxr(int id, int child, int texture) =>
            ds3Fx.Fxr[id] = new FxrPort.Ds3File(new BinderFile(Binder.FileFlags.Flag1, id, $@"N:\FDP\data\Sfx\effect\f{id:D9}.fxr", js.Sample(id, child, texture)), "test");
        Fxr(500, 501, 30);
        Fxr(501, 0, 31);
        Fxr(502, 0, 99);
        Fxr(503, 502, 30);
        foreach (var t in new[] { 20, 30, 31 })
            ds3Fx.Resources[(FxrPort.Kind.Texture, t)] = new FxrPort.Ds3File(new BinderFile(Binder.FileFlags.Flag1, t, $@"N:\FDP\data\Sfx\Tex\s{t:D5}.tpf", [(byte)t]), "test");
        var converter = new FxrPort.ChrConverter(ds3Fx, () => []);
        (binder, _) = layout.Create();
        var added = converter.AddTo(binder, [500, 502, 503], layout);
        Check("enemy effects: an effect comes with the effect it plays, under 800,000,000 + the DS3 ID",
            added.Effects.Count == 2 && added.Effects[500] == 800_000_500 && added.Effects[501] == 800_000_501);
        Check($"enemy effects: one that needs a missing texture is left out with the reason, and so is one that plays it ({added.Reasons.GetValueOrDefault(503)})",
            added.Reasons.GetValueOrDefault(502, "").Contains("s99") && added.Reasons.GetValueOrDefault(503, "").Contains("f502"));
        var names = binder.Files.Select(f => f.Name[(f.Name.LastIndexOf('\\') + 1)..]).ToList();
        Check($"enemy effects: the binder holds the effects, their textures by DS3 rank (s30 -> 950001, s31 -> 950002) and a resource list each ({string.Join(" ", names)})",
            names.SequenceEqual(["f800000500.fxr", "f800000501.fxr", "s950001.tpf", "s950002.tpf", "f800000500.ffxreslist", "f800000501.ffxreslist"])
            && binder.Files.Select(f => f.ID).SequenceEqual([0, 1, 100000, 100001, 400000, 400001]));
        var convertedFxr = binder.Files[0].Bytes;
        bool Names(int id) => convertedFxr.AsSpan().IndexOf(BitConverter.GetBytes(id)) >= 0;
        Check("enemy effects: the converted effect is Elden Ring's format (version 5) and names its child and texture (a number property) by their new IDs",
            BitConverter.ToInt16(convertedFxr, 6) == 5 && BitConverter.ToInt16(ds3Fx.Fxr[500].File.Bytes, 6) == 4 && Names(800_000_501)
            && convertedFxr.AsSpan().IndexOf(BitConverter.GetBytes(950_001f)) >= 0 && convertedFxr.AsSpan().IndexOf(BitConverter.GetBytes(30f)) < 0);
        ds3Fx.Fxr[504] = new FxrPort.Ds3File(new BinderFile(Binder.FileFlags.Flag1, 504, @"N:\FDP\data\Sfx\effect\f000000504.fxr", js.FlameSample(504, 30, 1, 0.6f, 0.3f, true, 0.01f)), "test");
        var torchLight = js.LightsOfConverted(converter.Get(504)!.Fxr);
        Check($"enemy effects: the light an effect carries (a hollow's torch) gets Elden Ring's settings and lights the room, as a weapon's does ({string.Join(" ", torchLight.Select(x => x.ToString()))})",
            torchLight is [{ Adaptation: 1, Falloff: 0.25f, Volume: 0.5f }]);
        var (second, _) = layout.Create();
        var again = converter.AddTo(second, [501], layout);
        Check("enemy effects: an effect is the same bytes in every character's binder",
            again.Effects.Count == 1 && second.Files[0].Bytes.AsSpan().SequenceEqual(binder.Files[1].Bytes));

        // Enemy SpEffects.
        static PARAMDEF.DefType TypeOf(string f) => f.EndsWith("Rate", StringComparison.Ordinal) || f == "effectEndurance" ? F32 : S32;
        var (ds3Fields, erFields) = SpEffectPort.TestFields;
        var ds3Sp = Param([.. ds3Fields.Distinct().Select(f => (f, TypeOf(f)))]);
        var erSp = Param([.. erFields.Distinct().Select(f => (f, TypeOf(f))), ("iconId", S32), ("erOnly", U8), ("invocationConditionsStateChange1", S32)]);
        for (int i = 0; i < 3; i++)
            Add(erSp, 10 + i, "", ("iconId", -1), ("erOnly", 4), ("maxHpRate", 1f), ("physicsDiffenceRate", 1f), ("replaceSpEffectId", -1));
        Add(ds3Sp, 11880, "Jailer - HP Reduction", ("maxHpRate", 0.9f), ("physDefRate", 0.5f), ("lifeReductionRate", 0.25f), ("effectEndurance", 10f), ("replaceSpEffectId", 11890),
            ("spCategory", 100), ("categoryPriority", 4));
        Add(ds3Sp, 11890, "Jailer - HP Reduction 2", ("changeHpPoint", 30), ("maxHpRate", 1f), ("physDefRate", 1f));
        Add(ds3Sp, 11900, "Jailer - Lantern VFX", ("EffectVfx0", 4000), ("maxHpRate", 1f), ("physDefRate", 1f));
        Add(ds3Sp, 7000, "NG+ scaling", ("maxHpRate", 2f), ("physDefRate", 1f));
        Add(ds3Sp, 5, "[HKS] marker", ("maxHpRate", 1f), ("physDefRate", 1f), ("effectEndurance", 1f));
        Add(ds3Sp, 6, "taken", ("changeHpPoint", 5), ("maxHpRate", 1f), ("physDefRate", 1f));
        Add(erSp, ChrEffects.SpEffectId(6), "someone else's", ("iconId", -1));
        var ds3Vfx = Param(("midstSfxId", S32), ("InitSfxId", S32), ("finishSfxId", S32), ("isInvisibleWeapon", U8), ("EmissiveIntensityScale", F32), ("CinderIntensityScale", F32));
        var erVfx = Param(("midstSfxId", S32), ("initSfxId", S32), ("finishSfxId", S32), ("isInvisibleWeapon", U8), ("materialParamId", S32), ("materialParamInitValue", F32), ("materialParamTargetValue", F32));
        Add(erVfx, 1, "", ("midstSfxId", -1), ("initSfxId", -1), ("finishSfxId", -1));
        Add(ds3Vfx, 4000, "", ("midstSfxId", 500), ("InitSfxId", -1), ("finishSfxId", -1));
        var weapons = Param(("spEffectBehaviorId0", S32), ("spEffectBehaviorId1", S32), ("spEffectBehaviorId2", S32));
        var sp = new SpEffectPort(erSp, ds3Sp, erVfx, ds3Vfx, weapons, ChrEffects.SpEffectId, full: true);
        int drain = sp.Port(11880);
        var drainRow = erSp[drain];
        Check("enemy SpEffects: the new ID is 700,000,000 + the DS3 ID, one row (no upgrade rows)", drain == 700_011_880 && erSp[drain + 1] is null && erSp.Rows.Count(r => r.ID >= 700_000_000 && r.ID <= 700_011_880) == 2);
        Check("enemy SpEffects: DS3's values, defence, life drain and category included, over Elden Ring's usual values for its own fields",
            drainRow is not null && Convert.ToSingle(drainRow["maxHpRate"].Value) == 0.9f && Convert.ToSingle(drainRow["physicsDiffenceRate"].Value) == 0.5f
            && Convert.ToSingle(drainRow["lifeReductionRate"].Value) == 0.25f && ParamDefaults.Int(drainRow, "erOnly") == 4 && ParamDefaults.Int(drainRow, "iconId") == -1
            && ParamDefaults.Int(drainRow, "spCategory") == 100 && ParamDefaults.Int(drainRow, "categoryPriority") == 4);
        Check("enemy SpEffects: the effect it turns into is ported and named by its new ID; no chain stays none",
            ParamDefaults.Int(drainRow!, "replaceSpEffectId") == 700_011_890 && erSp[700_011_890] is { } next && ParamDefaults.Int(next, "changeHpPoint") == 30
            && ParamDefaults.Int(next, "replaceSpEffectId") == -1 && ParamDefaults.Int(drainRow!, "cycleOccurrenceSpEffectId") == -1);
        Check("enemy SpEffects: an effect whose new ID is taken, or that DS3 lacks, is not ported", sp.Port(6) == -1 && sp.Port(123456) == -1
            && ChrEffects.SpEffectId(0) == -1 && ChrEffects.SpEffectId(300_000_000) == -1);
        // The Black Eye Orb's effect (DS3 15) asks for the visit to another character's world (Maps/Visits.cs).
        Add(ds3Sp, 15, "Black Eye Orb", ("requestNpcInvade", 1), ("maxHpRate", 1f), ("physDefRate", 1f));
        Check("enemy SpEffects: the bit that asks for a visit is carried under Elden Ring's name",
            sp.Port(15) is > 0 and var visit && ParamDefaults.Int(erSp[visit], "requestNpcInveda") == 1);
        int lantern = sp.Port(11900);
        var lanternVfx = lantern > 0 ? ParamDefaults.Int(erSp[lantern], erFields.First(f => f.Contains("fx", StringComparison.OrdinalIgnoreCase))) : -1;
        var bound = new FxrPort.Result();
        bound.Effects[500] = 800_000_500;
        sp.BindVisuals(bound);
        Check("enemy SpEffects: an effect that only shows something is ported with its visual row, which names the converted effect",
            lantern == 700_011_900 && lanternVfx > 0 && erVfx[lanternVfx] is { } vfxRow && ParamDefaults.Int(vfxRow, "midstSfxId") == 800_000_500);
        // The Abyss Watchers' second phase (DS3 12240): one visual row that sets the glow and lights the embers.
        Add(ds3Vfx, 50470, "", ("midstSfxId", -1), ("InitSfxId", -1), ("finishSfxId", -1), ("EmissiveIntensityScale", 3f), ("CinderIntensityScale", 1f));
        Add(ds3Sp, 12240, "Abyss Watchers - burning", ("EffectVfx0", 50470), ("maxHpRate", 1f), ("physDefRate", 1f));
        var watchers = erSp[sp.Port(12240)];
        var shown = watchers is null ? [] : Enumerable.Range(0, 8).Select(k => ParamDefaults.Cell(watchers, k == 0 ? "vfxId" : $"vfxId{k}")).Where(c => c is not null && Convert.ToInt32(c.Value) > 0)
            .Select(c => erVfx[Convert.ToInt32(c!.Value)]!).Select(v => (ParamDefaults.Int(v, "materialParamId"), Convert.ToSingle(v["materialParamTargetValue"].Value))).ToList();
        Check($"enemy SpEffects: one that sets a boss's glow and lights the embers gets a visual row for each ({string.Join(" ", shown)})",
            shown.SequenceEqual([(Ds3Glow.LiveParam, 3f), (ChrEmber.LiveParam, 1f)]));
        // Sister Friede's phase-2 revival (DS3 13132: state 143, nothing else); a DS3-only state stays out.
        Add(ds3Sp, 13132, "Sister Friede Ressurection Effect", ("stateInfo", 143), ("maxHpRate", 1f), ("physDefRate", 1f));
        Add(ds3Sp, 13133, "state only DS3 has", ("stateInfo", 296), ("changeHpPoint", 5), ("maxHpRate", 1f), ("physDefRate", 1f));
        int revive = sp.Port(13132), other = sp.Port(13133);
        Check("enemy SpEffects: a revival (state 143) is ported with its state even when it has nothing else; other DS3 states stay out",
            revive == 16_013_132 && ParamDefaults.Int(erSp[revive]!, "stateInfo") == 143
            && other == 16_013_133 && ParamDefaults.Int(erSp[other]!, "stateInfo") == 0);
        // Gael and Midir don't see whoever carries their fight's mark, by a pair of states each in DS3; Elden Ring kept one.
        foreach (var (id, state) in new[] { (16188, 331), (16189, 332), (16555, 335), (16556, 336) })
            Add(ds3Sp, id, "doesn't see", ("stateInfo", state), ("maxHpRate", 1f), ("physDefRate", 1f));
        var unseeing = new[] { 16188, 16189, 16555, 16556 }.Select(id => erSp[sp.Port(id)] is { } r ? ParamDefaults.Int(r, "stateInfo") : -1).ToList();
        Check($"enemy SpEffects: the marks that keep Gael and Midir from seeing you are ported with Elden Ring's pair of states ({string.Join(" ", unseeing)})",
            unseeing.SequenceEqual([331, 332, 331, 332]));
        Add(ds3Sp, 12180, "", ("stateInfo", SpEffectPort.WingedState), ("maxHpRate", 1f), ("physDefRate", 1f));
        Check("enemy SpEffects: the mark of the Archives' Winged Knights keeps the state their moves' wing sound waits for",
            erSp[sp.Port(12180)] is { } winged && ParamDefaults.Int(winged, "stateInfo") == SpEffectPort.WingedState);
        // Marks the game's shared behaviour script reads: DS3 5830 (a skeleton that rises again, with glowing eyes).
        Add(ds3Sp, 5830, "Skeleton revival", ("stateInfo", 143), ("spCategory", 110), ("categoryPriority", 2), ("EffectVfx0", 4000), ("maxHpRate", 1f), ("physDefRate", 1f));
        Add(ds3Sp, 5832, "Skeleton revival, no glow", ("stateInfo", 143), ("spCategory", 110), ("categoryPriority", 2), ("maxHpRate", 1f), ("physDefRate", 1f));
        Add(erSp, 5830, "Elden Ring's own", ("stateInfo", 143), ("spCategory", 110), ("categoryPriority", 2), ("maxHpRate", 1f), ("erOnly", 4));
        int skeleton = sp.Port(5830), swordsman = sp.Port(5832), glow = sp.ShownBeside(5830);
        Check("script marks: a mark becomes Elden Ring's own row, untouched; what DS3's shows is a row beside it that waits for the mark's state and has no category",
            skeleton == 5830 && swordsman == 5830 && erSp.Rows.Count(r => r.ID == 5830) == 1 && erSp[5830]!.Name == "Elden Ring's own" && erSp[700_005_832] is null
            && glow == 700_005_830 && erSp[glow] is { } glowRow && ParamDefaults.Int(glowRow, "invocationConditionsStateChange1") == 143
            && ParamDefaults.Int(glowRow, "spCategory") == 0 && ParamDefaults.Int(glowRow, "stateInfo") == 0 && sp.ShownBeside(5832) == -1);
        Check("script marks: DS3's many fire-recoil numbers are Elden Ring's one; a number with another meaning in Elden Ring's script gets a new ID; every mark is one the script can hold (a 32-bit float)",
            new[] { 5701, 5709, 5714, 5720 }.All(id => ChrEffects.SpEffectId(id) == 5700) && ChrEffects.SpEffectId(5831) == 5833 && ChrEffects.SpEffectId(5712) == 5712
            && new[] { 5719, 5721, 5730, 5741 }.All(id => ChrEffects.SpEffectId(id) == ScriptRules.OwnBase + id) && ChrEffects.SpEffectId(5731) == 700_005_731 && ScriptMarks.All.All(id => ScriptMarks.ErId(id) is > 0 and < 1 << 24));
        // Marks for the rules in a character's own script (ScriptRules): a new row like any other, under an ID a script can hold.
        Add(ds3Sp, 5741, "[HKS] DLC2 black knight", ("maxHpRate", 1f), ("physDefRate", 1f));
        int fallen = sp.Port(5741), fallenAgain = sp.Port(5741);
        Check("script marks: a mark only DS3's script reads gets a row of its own in the script's range, once",
            fallen == 16_005_741 && fallenAgain == fallen && erSp.Rows.Count(r => r.ID == fallen) == 1 && sp.ShownBeside(5741) == -1 && erSp[700_005_741] is null);
        Check("enemy SpEffects: a throw condition takes Elden Ring's number (parried 2 is 10, falling 4 is 2, soul drain 6 is 3, can't be thrown stays 1)",
            new[] { 0, 1, 2, 4, 5, 6 }.Select(SpEffectPort.ThrowCondition).SequenceEqual([0, 1, 10, 2, 0, 3]));
        // The Pilgrim Angels' eyes (DS3 16259), a person's stamina use, the frost immunity and the war cries' strength bit.
        var ds3Eyes = Param([.. ds3Fields.Distinct().Select(f => (f, TypeOf(f))), ("Unk10", S32), ("Unk20", F32), ("Unk24", U8), ("disableFrost", U8)]);
        var erEyes = Param([.. erFields.Distinct().Select(f => (f, TypeOf(f))), ("iconId", S32), ("eye_angX", U8), ("eye_angY", U8), ("consumeStaminaRate", F32), ("disableFreeze", U8), ("bAdjustStrengthAblity", U8)]);
        Add(erEyes, 3381, "Elden Ring's own", ("stateInfo", 267), ("iconId", -1), ("maxHpRate", 1f), ("consumeStaminaRate", 1f), ("eye_angX", 180), ("eye_angY", 180));
        Add(ds3Eyes, 16259, "Pilgrim Angel", ("stateInfo", 267), ("maxHpRate", 1f), ("Unk10", 18000), ("Unk20", 1f));
        Add(ds3Eyes, 16347, "Big Locust", ("stateInfo", 267), ("maxHpRate", 1f), ("Unk10", -19411), ("Unk20", 1f));
        Add(ds3Eyes, 225300, "a person", ("maxHpRate", 1f), ("Unk20", 0.75f), ("disableFrost", 1));
        Add(ds3Eyes, 30040, "NPC: Disable Frostbite", ("maxHpRate", 1f), ("Unk20", 1f), ("Unk24", 1));
        var sighted = new SpEffectPort(erEyes, ds3Eyes, null, null, weapons, ChrEffects.SpEffectId, full: true);
        int At(int id, string field) => erEyes[sighted.Port(id)] is { } r ? ParamDefaults.Int(r, field) : -1;
        Check("enemy SpEffects: a sight effect brings its cone (without it whoever wears one is blind); stamina use, frost immunity and the war cries' strength bit are read where DS3 has them",
            (At(16259, "stateInfo"), At(16259, "eye_angX"), At(16259, "eye_angY")) == (267, 80, 70) && (At(16347, "eye_angX"), At(16347, "eye_angY")) == (45, 180)
            && Convert.ToSingle(erEyes[sighted.Port(225300)]!["consumeStaminaRate"].Value) == 0.75f && (At(225300, "bAdjustStrengthAblity"), At(225300, "disableFreeze")) == (1, 0)
            && (At(30040, "disableFreeze"), At(30040, "eye_angX")) == (1, 0));
        // Scarlet rot, sleep and madness, which DS3 knows under another name or not at all.
        string[] rates = ["registPoisonChangeRate", "registToxicChangeRate", "registBloodChangeRate"];
        var ds3Resist = Param([.. ds3Fields.Concat(rates).Distinct().Select(f => (f, F32)), ("disableToxic", U8)]);
        var erResist = Param([.. erFields.Concat(["registPoizonChangeRate", "registDiseaseChangeRate", "registBloodChangeRate", "registSleepChangeRate", "registMadnessChangeRate"])
            .Distinct().Select(f => (f, F32)), ("disableDisease", U8), ("disableSleep", U8), ("disableMadness", U8)]);
        Add(erResist, 90010, "no rot", ("maxHpRate", 1f), ("disableDisease", 1));
        Add(erResist, 90060, "no madness", ("maxHpRate", 1f), ("disableMadness", 1));
        Add(erResist, 90300, "no sleep", ("maxHpRate", 1f), ("disableSleep", 1));
        Add(erResist, 90400, "a mark", ("maxHpRate", 1f));
        Add(ds3Resist, 7170, "area strength", ("maxHpRate", 1f), ("registPoisonChangeRate", 1.336f), ("registToxicChangeRate", 1.336f), ("registBloodChangeRate", 1.336f));
        Add(ds3Resist, 30010, "NPC: Disable Toxic", ("maxHpRate", 1f), ("registPoisonChangeRate", 1f), ("registToxicChangeRate", 1f), ("registBloodChangeRate", 1f), ("disableToxic", 1));
        var resisting = new SpEffectPort(erResist, ds3Resist, null, null, weapons, ChrEffects.SpEffectId, full: true);
        var strength = erResist[resisting.Port(7170)]!;
        var never = erResist[resisting.Port(30010)];
        var immune = Param(("disableDisease", U8), ("disableSleep", U8));
        Check("enemy SpEffects: who can't be poisoned by toxic can't rot, and an area raises the resistance to rot, sleep and madness as it does the others",
            never is not null && ParamDefaults.Int(never, "disableDisease") == 1 && ParamDefaults.Int(never, "disableSleep") == 0
            && new[] { "registDiseaseChangeRate", "registSleepChangeRate", "registMadnessChangeRate" }.All(f => Convert.ToSingle(strength[f].Value) == 1.336f)
            && SpEffectPort.SetsDs3Value(Add(immune, 90010, "", ("disableDisease", 1))) && !SpEffectPort.SetsDs3Value(Add(immune, 90300, "", ("disableSleep", 1))));
        var ds3Bodies = Param(("resistToxic", S32), ("resistBlood", S32), ("toxicGuardResist", U8), ("bloodGuardResist", U8), ("npcType", U8));
        var erBodies = Param([("resist_desease", S32), ("resist_sleep", S32), ("resist_madness", S32), ("diseaseGuardResist", U8), ("sleepGuardResist", U8), ("madnessGuardResist", U8),
            .. Enumerable.Range(0, TemplateEffects.Slots).Select(k => ($"spEffectID{k}", S32))]);
        Add(ds3Bodies, 1, "a knight", ("resistToxic", 84), ("resistBlood", 112), ("toxicGuardResist", 60), ("bloodGuardResist", 75));
        Add(ds3Bodies, 2, "Yhorm", ("resistToxic", 999), ("resistBlood", 252), ("npcType", 1));
        Add(ds3Bodies, 3, "a skeleton", ("resistToxic", 999), ("resistBlood", 999));
        string Resisting(int id, bool boss, params int[] template)
        {
            var body = Add(erBodies, 10 + id, "", [("resist_desease", 112), ("resist_sleep", 20), ("resist_madness", 5), .. template.Select((e, k) => ($"spEffectID{k}", (object)e))]);
            Resistances.Apply(ds3Bodies[id]!, body, boss, erResist);
            return $"{ParamDefaults.Int(body, "resist_desease")} {ParamDefaults.Int(body, "resist_sleep")} {ParamDefaults.Int(body, "resist_madness")}, "
                + $"{ParamDefaults.Int(body, "diseaseGuardResist")} {ParamDefaults.Int(body, "sleepGuardResist")}: {string.Join(" ", TemplateEffects.Effects(body))}";
        }
        string[] resists = [Resisting(1, false, 90300, 90400), Resisting(2, false, 90060, 90400), Resisting(3, false), Resisting(1, true, 90400)];
        Check($"resistances: rot by DS3's toxic, sleep as bleeding, a boss never sleeps, whatever the template does ({string.Join("; ", resists)})", resists.SequenceEqual([
            "84 112 999, 60 75: 90060 90400", "999 999 999, 0 0: 90060 90300 90400", "999 999 999, 0 0: 90060 90300", "84 999 999, 60 75: 90060 90300 90400"]));
        // A field Paramdex types as padding: SpEffectParam's "pad3" starts with the stamina a guarded hit costs (1 = all of it).
        var padDef = new PARAMDEF { ParamType = "TEST" };
        padDef.Fields.Add(new PARAMDEF.Field(padDef, F32, "maxHpRate"));
        padDef.Fields.Add(new PARAMDEF.Field(padDef, PARAMDEF.DefType.dummy8, "pad3") { ArrayLength = 8 });
        var padded = new PARAM { ParamType = padDef.ParamType, Rows = [] };
        padded.ApplyParamdef(padDef);
        byte[] one = [0, 0, 128, 63, 0, 0, 0, 0];
        for (int i = 0; i < 3; i++)
            padded.Rows.Add(new PARAM.Row(i, "", padDef));
        padded.Rows[0]["pad3"].Value = one;
        padded.Rows[2]["pad3"].Value = one.Clone();
        var fresh = new PARAM.Row(9, "", padDef);
        ParamDefaults.Fill(fresh, ParamDefaults.Common(padded));
        Check("new rows: what Elden Ring keeps in a field Paramdex calls padding comes along too, as a copy (a 0 there took the stamina cost off every guarded hit)",
            fresh["pad3"].Value is byte[] pad && pad.SequenceEqual(one) && !ReferenceEquals(pad, padded.Rows[0]["pad3"].Value));
        // Weapon effects (no Elden Ring row to start from): 1.0.353, a blank row put every damage multiplier at 0.
        var weaponErSp = Param([.. erFields.Distinct().Select(f => (f, TypeOf(f))), ("iconId", S32), ("erOnly", U8), ("defPlayerDmgCorrectRate_Physics", F32)]);
        for (int i = 0; i < 3; i++)
            Add(weaponErSp, 10 + i, "", ("iconId", -1), ("erOnly", 4), ("maxHpRate", 1f), ("physicsDiffenceRate", 1f), ("replaceSpEffectId", -1), ("defPlayerDmgCorrectRate_Physics", 1f));
        Add(ds3Sp, 143021910, "Friede's Great Scythe - Elfriede's Stance - Left", ("maxHpRate", 1f), ("physDefRate", 1f), ("changeHpPoint", 1), ("effectEndurance", 0.13f));
        var weaponSp = new SpEffectPort(weaponErSp, ds3Sp, null, null, weapons);
        int stance = weaponSp.Port(143021910);
        // The Storm Ruler's blast puts 11420 on Yhorm, the mark his rule asks for: nothing but its 0.1 seconds.
        Add(ds3Sp, 11420, "Yhorm - Storm Ruler", ("maxHpRate", 1f), ("physDefRate", 1f), ("effectEndurance", 0.1f));
        Check("weapon SpEffects: a bare mark an enemy's behaviour script asks for is the enemy port's row for it",
            weaponSp.Port(11420) == 16_011_420 && weaponErSp[16_011_420] is null);
        var stanceRow = stance > 0 ? weaponErSp[stance] : null;
        Check("weapon SpEffects: an effect with no Elden Ring row to start from gets Elden Ring's usual values (damage taken and dealt x1, not x0), DS3's where it sets them",
            stanceRow is not null && Convert.ToSingle(stanceRow["defPlayerDmgCorrectRate_Physics"].Value) == 1f && Convert.ToSingle(stanceRow["physicsDiffenceRate"].Value) == 1f
            && ParamDefaults.Int(stanceRow, "erOnly") == 4 && ParamDefaults.Int(stanceRow, "changeHpPoint") == 1 && ParamDefaults.Int(stanceRow, "replaceSpEffectId") == -1
            && Convert.ToSingle(stanceRow["effectEndurance"].Value) == 0.13f);

        Check("script effects: ones that show, chain or change health start on the row; a stat change is left to the converted script",
            ChrEffects.ShowsOrChains(ds3Sp[11900]) && ChrEffects.ShowsOrChains(ds3Sp[11880]) && ChrEffects.ShowsOrChains(ds3Sp[11890]) && !ChrEffects.ShowsOrChains(ds3Sp[7000]));

        // What an enemy's effect does beyond the shared fields: stagger rules, frost auras, counters, sword hits.
        (string, PARAMDEF.DefType)[] ds3More = [("iconId", S32), ("dmgLv_S", U8), ("dmgLv_M", U8), ("behaviorId", S32), ("stateSpEffect0", S32), ("stateSpEffect1", S32), ("stateSpEffect2", S32),
            ("stabilityVal", S32), ("addBehaviorJudgeId_condition", S32), ("Unk40", U8), ("Unk41", U8), ("Unk8", S16), ("sightSearchEnemyCut", F32), ("Unk1", F32), ("DamageChangeState [ON_OFF]", U8), ("moveType", U8), ("poisonAtkRate", F32), ("toxicAtkRate", F32), ("bleedAtkRate", F32), ("toxicAtkRate", F32)];
        (string, PARAMDEF.DefType)[] erMore = [("dmgLv_S", S8), ("dmgLv_M", S8), ("behaviorId", S32), ("accumuOverFireId", S32), ("accumuOverVal", S32), ("accumuUnderFireId", S32),
            ("accumuVal", S32), ("addBehaviorJudgeId_condition", S32), ("addBehaviorJudgeId_add", S16), ("dmypolyId", S16), ("sightSearchEnemyRate", F32), ("sightSearchRate", F32), ("repAtkDmgLv", S8), ("moveType", U8),
            ("slashAttackPowerRate", F32), ("blowAttackPowerRate", F32), ("thrustAttackPowerRate", F32), ("neutralAttackPowerRate", F32)];
        static PARAMDEF.DefType RowType(string f, bool er) => f == "categoryPriority" ? er ? U8 : S8 : TypeOf(f);
        var ds3Mech = Param([.. ds3Fields.Distinct().Select(f => (f, RowType(f, false))), .. ds3More]);
        var erMech = Param([.. erFields.Distinct().Select(f => (f, RowType(f, true))), ("iconId", S32), .. erMore]);
        // DS3's def names two fields "toxicAtkRate"; a row finds the first by name, so the last (standard hits) is set by its place.
        void Ds3(int id, string name, params (string, object)[] values) => Ds3Row(id, name, values).Cells[^1].Value = 1f;
        PARAM.Row Ds3Row(int id, string name, params (string, object)[] values) => Add(ds3Mech, id, name,
            [("maxHpRate", 1f), ("physDefRate", 1f), ("Unk1", 1f), ("stateSpEffect1", -1), ("addBehaviorJudgeId_condition", -1), ("behaviorId", -1), ("Unk8", -1),
             ("poisonAtkRate", 1f), ("toxicAtkRate", 1f), ("bleedAtkRate", 1f), .. values]);
        void Er(int id, params (string, object)[] values) => Add(erMech, id, "",
            [("maxHpRate", 1f), ("physicsDiffenceRate", 1f), ("sightSearchEnemyRate", 1f), ("sightSearchRate", 1f), ("accumuOverVal", -1), ("addBehaviorJudgeId_condition", -1),
             ("behaviorId", -1), ("accumuOverFireId", -1), ("accumuUnderFireId", -1), ("dmypolyId", -1),
             ("slashAttackPowerRate", 1f), ("blowAttackPowerRate", 1f), ("thrustAttackPowerRate", 1f), ("neutralAttackPowerRate", 1f), .. values]);
        for (int i = 0; i < 6; i++)
            Er(10 + i);
        Er(5360, ("stateInfo", 120), ("dmgLv_S", 1), ("spCategory", 1001));
        Er(505, ("stateInfo", 275), ("behaviorId", 2105));
        Er(16000, ("stateInfo", 303), ("accumuVal", 1));
        Er(7140, ("maxHpRate", 6.563f));
        Er(5400, ("spCategory", 100), ("categoryPriority", 255));
        Er(700, ("stateInfo", 5));
        Ds3(5362, "Poise Damage Level Changes", ("stateInfo", 120), ("spCategory", 1001), ("categoryPriority", -106), ("dmgLv_S", 1), ("dmgLv_M", 4));
        Ds3(11922, "Vordt - Frost Breath", ("stateInfo", 275), ("behaviorId", 1040), ("motionInterval", 1), ("Unk8", 90));
        Ds3(11550, "Deacons of the Deep", ("stateInfo", 303), ("stateSpEffect0", 11554), ("stateSpEffect1", 60), ("stabilityVal", 1));
        Ds3(11554, "Deacons of the Deep", ("changeHpPoint", 5));
        Ds3(10642, "Pontiff Sulyvahn - Heat Up", ("addBehaviorJudgeId_condition", 2), ("Unk40", 44), ("Unk41", 1));
        Ds3Row(112054000, "Flynn's Ring", ("physAtkPowerRate", 1.15f), ("poisonAtkRate", 1.16f), ("toxicAtkRate", 1.17f), ("bleedAtkRate", 1.18f)).Cells[^1].Value = 1.19f;
        Ds3(4630, "Sneaking", ("sightSearchEnemyCut", 90f), ("Unk1", 0.25f));
        Ds3(5020, "General effect for logic judgment 1");
        Ds3(6100, "toxic", ("stateInfo", 5));
        Ds3(12040, "Giant Crab - Bubblebeam Slow", ("stateInfo", 286));
        Ds3(102430100, "Iron Flesh", ("stateInfo", 287), ("moveType", 5));
        var mech = new SpEffectPort(erMech, ds3Mech, null, null, weapons, ChrEffects.SpEffectId, full: true) { BehaviorRows = id => AttackParamPort.ScriptRowBase + id };
        PARAM.Row Mech(int id) => erMech[mech.Port(id)]!;
        var stagger = Mech(5362);
        Check("enemy SpEffects: a stagger rule keeps its damage levels, its poise state (120) and its priority as the same byte (-106 is 150: the lowest number wins in both games)",
            ParamDefaults.Int(stagger, "dmgLv_S") == 1 && ParamDefaults.Int(stagger, "dmgLv_M") == 4 && ParamDefaults.Int(stagger, "stateInfo") == 120
            && ParamDefaults.Int(stagger, "categoryPriority") == 150 && ParamDefaults.Int(stagger, "spCategory") == 1001);
        var breath = Mech(11922);
        Check("enemy SpEffects: an effect that hits what is near it (Vordt's frost breath) names the ported behaviour row and its dummy poly, in the state that fires it",
            ParamDefaults.Int(breath, "behaviorId") == AttackParamPort.ScriptRowBase + 1040 && ParamDefaults.Int(breath, "dmypolyId") == 90 && ParamDefaults.Int(breath, "stateInfo") == 275
            && ParamDefaults.Int(Mech(11550), "behaviorId") == -1);
        Ds3(9800, "Spear of the Church - Holy Soulmass", ("stateInfo", 334), ("behaviorId", 40000), ("motionInterval", 18), ("Unk8", 220));
        var soulmass = Mech(9800);
        Check("enemy SpEffects: DS3's second state that fires a behaviour row (334, the Spear of the Church's) is Elden Ring's one (275)",
            ParamDefaults.Int(soulmass, "stateInfo") == 275 && ParamDefaults.Int(soulmass, "behaviorId") == AttackParamPort.ScriptRowBase + 40000
            && ParamDefaults.Int(soulmass, "motionInterval") == 18 && ParamDefaults.Int(soulmass, "dmypolyId") == 220);
        CheckScriptedPictures(Check);
        var counter = Mech(11550);
        Check("enemy SpEffects: a counter (the Deacons') adds up and starts the ported effect at DS3's mark",
            ParamDefaults.Int(counter, "accumuOverFireId") == 700_011_554 && ParamDefaults.Int(counter, "accumuOverVal") == 60 && ParamDefaults.Int(counter, "accumuVal") == 1
            && ParamDefaults.Int(counter, "stateInfo") == 303 && ParamDefaults.Int(counter, "accumuUnderFireId") == -1 && erMech[700_011_554] is not null);
        Check("enemy SpEffects: what slows you in DS3 by its state alone (the great crab's bubbles) makes you walk as Elden Ring's own slowing effects do; a walk of its own stays",
            ParamDefaults.Int(Mech(12040), "moveType") == 4 && ParamDefaults.Int(Mech(102430100), "moveType") == 5 && ParamDefaults.Int(breath, "moveType") == 0
            && ParamDefaults.Int(Mech(12040), "stateInfo") == 0 && SpEffectPort.HasEnemyValues(ds3Mech[12040]!));
        var sword = Mech(10642);
        var sneak = Mech(4630);
        Check("enemy SpEffects: Pontiff's sword effect moves his hits 300 judges on (two bytes in DS3's def: 44 and 1), and what is taken from the sight on a character is what is left of it",
            ParamDefaults.Int(sword, "addBehaviorJudgeId_condition") == 2 && ParamDefaults.Int(sword, "addBehaviorJudgeId_add") == 300
            && Math.Abs(Convert.ToSingle(sneak["sightSearchEnemyRate"]!.Value) - 0.1f) < 1e-4f && Convert.ToSingle(sneak["sightSearchRate"]!.Value) == 0.25f);
        var flynn = Mech(112054000);
        Check("enemy SpEffects: the attack power of slashes, blows, thrusts and standard hits is DS3's, each its own (Flynn's Ring)",
            Rate(flynn, "slashAttackPowerRate") == 1.16f && Rate(flynn, "blowAttackPowerRate") == 1.17f && Rate(flynn, "thrustAttackPowerRate") == 1.18f
            && Rate(flynn, "neutralAttackPowerRate") == 1.19f && Rate(sword, "neutralAttackPowerRate") == 1f);
        Check("enemy SpEffects: a bare marker is ported too (the AI asks for it by ID) but does nothing; DS3's toxic state isn't Elden Ring's scarlet rot",
            mech.Port(5020) == 700_005_020 && !SpEffectPort.HasEnemyValues(ds3Mech[5020]!) && SpEffectPort.HasEnemyValues(ds3Mech[5362]!)
            && ParamDefaults.Int(Mech(6100), "stateInfo") == 0);
        Check("template effects: the template's area scaling and stagger rules set what DS3's effects set; a bare marker and a counter don't",
            SpEffectPort.SetsDs3Value(erMech[7140]!) && SpEffectPort.SetsDs3Value(erMech[5360]!) && !SpEffectPort.SetsDs3Value(erMech[5400]!) && !SpEffectPort.SetsDs3Value(erMech[16000]!));

        // What an item, a spell or a weapon art puts on the player takes the same fields (up to 1.0.1110 only the shared ones).
        Er(503040, ("stateInfo", 95));
        Er(3226, ("stateInfo", 16));
        Er(510, ("stateInfo", 188));
        Er(1650, ("spCategory", 1001), ("dmgLv_S", 1), ("dmgLv_M", 1), ("iconId", 20430));
        Ds3(3870, "Item - Young White Branch", ("stateInfo", 95), ("sightSearchEnemyCut", 100f), ("effectEndurance", -1f), ("spCategory", 20), ("categoryPriority", 2));
        Ds3(3220, "Item - Coiled Sword Fragment", ("stateInfo", 302));
        Ds3(9010, "Ring - Blade of the Darkmoon", ("stateInfo", 188));
        Ds3(9011, "a state Elden Ring never uses", ("stateInfo", 296));
        Ds3(120751, "Weapon Art - Perserverence: Damage Replacement", ("effectEndurance", 1f), ("spCategory", 1001), ("categoryPriority", 2), ("dmgLv_S", 1));
        Ds3(120910, "Weapon Art - Greatbow: Puncturing Arrow Lack of FP", ("effectEndurance", 1f), ("DamageChangeState [ON_OFF]", 5));
        var items = new SpEffectPort(erMech, ds3Mech, null, null, weapons);
        var branch = erMech[items.Port(3870)];
        Check("item SpEffects: DS3's disguise is Elden Ring's (state 95), hides from sight and takes the place of what it would in DS3",
            branch is not null && ParamDefaults.Int(branch, "stateInfo") == 95 && Convert.ToSingle(branch["sightSearchEnemyRate"]!.Value) == 0f
            && ParamDefaults.Int(branch, "spCategory") == 20 && ParamDefaults.Int(branch, "categoryPriority") == 2);
        Check("item SpEffects: an effect that is only a state is ported (Homeward Bone, in the number Elden Ring's Memory of Grace has), one Elden Ring never uses isn't",
            erMech[items.Port(3220)] is { } home && ParamDefaults.Int(home, "stateInfo") == 16 && items.Port(9011) == -1 && items.Port(5020) == -1);
        Check("item SpEffects: a covenant ring's effect never signs the player up with the servers", items.PortEquipped(9010) == -1);
        Check("item SpEffects: a weapon art without the focus points for it knocks back as hard as DS3 says",
            erMech[items.Port(120910)] is { } weak && ParamDefaults.Int(weak, "repAtkDmgLv") == 5 && ParamDefaults.Int(branch, "repAtkDmgLv") == 0);
        var lastStep = erMech[items.Port(120751)];
        Check("item SpEffects: a weapon art that starts from Elden Ring's row for the icon does only what DS3's does",
            lastStep is not null && ParamDefaults.Int(lastStep, "dmgLv_S") == 1 && ParamDefaults.Int(lastStep, "dmgLv_M") == 0 && ParamDefaults.Int(lastStep, "categoryPriority") == 2);

        // When and for which attacks an effect counts, and what a ring does (a ring starts from Elden Ring's talisman of the same state).
        (string Ds3, string Er, PARAMDEF.DefType Type)[] marks =
        [
            ("magParamChange", "magParamChange", U8), ("miracleParamChange", "miracleParamChange", U8), ("Unk37", "shamanParamChange", U8), ("enableEquipSlotCheck", "throwAttackParamChange", U8),
            ("conditionMaxHp", "conditionHpRate", F32), ("ConditionHpChange0", "invocationConditionsStateChange1", S16), ("Unk26", "isWaitModeDelete", U8), ("Unk27", "isIgnoreNoDamage", U8),
            ("Unk25", "isContractSpEffectLife", U8), ("Unk39", "contractLifeRate", F32), ("isFireDamageCancel", "deleteCriteriaDamage", U8), ("Unk12", "AppearAiSoundId", S32),
            ("dropRate", "itemDropRate", F32), ("Luck", "addLuckStatus", S8), ("Unk17", "darkAttackRate", F32), ("physDamageRate2", "atkEnemyDmgCorrectRate_Physics", F32),
        ];
        string[] hitFields = ["behaviorId", "accumuVal", "stabilityVal", "stateSpEffect0", "stateSpEffect1", "accumuOverFireId", "accumuOverVal"];
        var ds3Marks = Param([.. ds3Fields.Distinct().Except(marks.Select(m => m.Ds3)).Select(f => (f, TypeOf(f))), .. marks.Select(m => (m.Ds3, m.Type)), ("instaDeath", U8), ("throwCondition", U8), ("physSpAttackRate", F32), ("iconId", S32), .. hitFields.Except(ds3Fields).Select(f => (f, S32))]);
        var erMarks = Param([.. erFields.Distinct().Except(marks.Select(m => m.Er)).Select(f => (f, TypeOf(f))), .. marks.Select(m => (m.Er, m.Type)), ("iconId", S32), ("changeStrengthPoint", S32), .. hitFields.Except(erFields).Select(f => (f, S32))]);
        void Ds3Mark(int id, string name, params (string, object)[] values) => Add(ds3Marks, id, name,
            [("maxHpRate", 1f), ("physDefRate", 1f), ("physAtkRate", 1f), ("magicAtkRate", 1f), ("fireAtkRate", 1f), ("thunderAtkRate", 1f), ("physAtkPowerRate", 1f), ("conditionMaxHp", -1f), ("Unk17", 1f), ("physDamageRate2", 1f), ("stateSpEffect1", -1), ("Unk39", 1f), .. values]);
        void ErMark(int id, params (string, object)[] values) => Add(erMarks, id, "",
            [("maxHpRate", 1f), ("physicsAttackRate", 1f), ("physicsAttackPowerRate", 1f), ("conditionHpRate", -1f), ("darkAttackRate", 1f), ("atkEnemyDmgCorrectRate_Physics", 1f), ("contractLifeRate", 1f), .. values]);
        for (int i = 0; i < 9; i++)
            ErMark(10 + i);
        ErMark(330000, ("stateInfo", 71), ("magParamChange", 1), ("physicsAttackRate", 1.04f));
        ErMark(311000, ("stateInfo", 66), ("itemDropRate", 0.75f));
        ErMark(350300, ("stateInfo", 199), ("applyIdOnGetSoul", 350301));
        ErMark(1811, ("stateInfo", 28), ("changeStrengthPoint", 9), ("iconId", 20006));
        ErMark(340600, ("stateInfo", 335), ("iconId", 20284));
        ErMark(8001, ("stateInfo", 298));
        Ds3Mark(112025000, "Ring - Morne's Ring", ("stateInfo", 71), ("miracleParamChange", 1), ("physAtkPowerRate", 1.12f));
        Ds3Mark(112039200, "Ring - Covetous Gold Serpent Ring+2", ("stateInfo", 66), ("dropRate", 1f));
        Ds3Mark(112059000, "Ring - Ring of the Evil Eye", ("stateInfo", 199), ("DeathOccurenceSpEffectId", 112059010));
        Ds3Mark(112059010, "health for a kill", ("changeHpPoint", -30));
        Ds3Mark(112066000, "Ring - Lloyd's Sword Ring", ("physAtkPowerRate", 1.1f), ("conditionMaxHp", 99f), ("Unk37", 1));
        Ds3Mark(112038000, "Ring - Hornet Ring", ("stateInfo", 213), ("throwCondition", 5), ("enableEquipSlotCheck", 1));
        Ds3Mark(46, "critical hits with the Hornet Ring", ("physAtkRate", 1.3f), ("Unk17", 1.3f), ("physDamageRate2", 0.9f), ("ConditionHpChange0", 213));
        Ds3Mark(112083000, "Ring - Dragonscale Ring", ("stateInfo", 298), ("iconId", 10011));
        Ds3Mark(1062301, "Weapon Art - Warcry 1 - Right", ("stateInfo", 28), ("effectEndurance", 30f), ("physAtkPowerRate", 1.075f), ("physSpAttackRate", BitConverter.Int32BitsToSingle(5)));
        Ds3Mark(130062310, "Yhorm's Great Machete - Warcry - Right", ("effectEndurance", 30f), ("physAtkPowerRate", 1.1f), ("ConditionHpChange0", 323), ("Unk26", 1));
        Ds3Mark(6501, "Poison 2", ("changeHpRate", 0.5f), ("Unk27", 1));
        Ds3Mark(3350, "Duel Charm", ("effectEndurance", 5f), ("stateInfo", 301), ("Unk39", 60f));
        Ds3Mark(2100, "Item - Charcoal Pine Resin", ("effectEndurance", 60f), ("physAtkPowerRate", 1.1f), ("Unk25", 1));
        Ds3Mark(5105, "Maggots", ("effectEndurance", 40f), ("changeHpRate", 0.5f), ("isFireDamageCancel", 1));
        Ds3Mark(101356000, "Sorcery - Aural Decoy", ("effectEndurance", 5f), ("Unk12", 4));
        Ds3Mark(129001500, "Infusion - Hollow", ("Luck", 5), ("instaDeath", 1));
        Ds3Mark(3880, "Item - Rusted Coin", ("dropRate", 0.5f));
        var worn = new SpEffectPort(erMarks, ds3Marks, null, null, weapons) { TalismanStates = new Dictionary<int, int> { [71] = 330000, [66] = 311000, [199] = 350300, [335] = 340600 }, Noises = id => AttackNoise.FirstNewId + id };
        PARAM.Row Worn(int id) => erMarks[worn.PortEquipped(id)]!;
        PARAM.Row Used(int id) => erMarks[worn.Port(id)]!;
        float Rate(PARAM.Row row, string field) => Convert.ToSingle(row[field]!.Value);
        var morne = Worn(112025000);
        Check("ring SpEffects: Morne's Ring raises miracles by DS3's 12%, nothing of the sorcery talisman it takes its look from",
            (ParamDefaults.Int(morne, "miracleParamChange"), ParamDefaults.Int(morne, "magParamChange"), ParamDefaults.Int(morne, "stateInfo")) == (1, 0, 71)
            && Rate(morne, "physicsAttackPowerRate") == 1.12f && Rate(morne, "physicsAttackRate") == 1f);
        var eye = Worn(112059000);
        Check("ring SpEffects: item discovery of exactly 1 is a value too (Gold Serpent Ring+2), and the Evil Eye gives DS3's health for a kill",
            Rate(Worn(112039200), "itemDropRate") == 1f && ParamDefaults.Int(eye, "applyIdOnGetSoul") is > 0 and not 350301 and var heal && ParamDefaults.Int(erMarks[heal]!, "changeHpPoint") == -30);
        var lloyd = Worn(112066000);
        Check("ring SpEffects: Lloyd's Sword Ring works at full health only, for pyromancies too; every other effect at any health",
            Rate(lloyd, "conditionHpRate") == 99f && ParamDefaults.Int(lloyd, "shamanParamChange") == 1 && Rate(morne, "conditionHpRate") == -1f && ParamDefaults.Int(morne, "shamanParamChange") == 0);
        var hornet = Worn(112038000);
        Check("ring SpEffects: the Hornet Ring raises critical hits only, by the effect that waits for its state in DS3",
            ParamDefaults.Int(hornet, "throwAttackParamChange") == 1 && Rate(hornet, "physicsAttackRate") == 1.3f && Rate(hornet, "darkAttackRate") == 1.3f
            && Rate(hornet, "atkEnemyDmgCorrectRate_Physics") == 0.9f && ParamDefaults.Int(hornet, "stateInfo") == 213);
        Check("ring SpEffects: the Dragonscale Ring guards against critical hits only, by Elden Ring's number for it, and doesn't mark its wearer as sneaking",
            ParamDefaults.Int(Worn(112083000), "stateInfo") == 335);
        var cry = Used(1062301);
        Check("item SpEffects: a war cry adds DS3's points by strength, a weapon's own buff ends when the grip changes, and poison also reaches who can't be hit",
            ParamDefaults.Int(cry, "changeStrengthPoint") == 5 && ParamDefaults.Int(cry, "isWaitModeDelete") == 0
            && Used(130062310) is var warcry && (ParamDefaults.Int(warcry, "invocationConditionsStateChange1"), ParamDefaults.Int(warcry, "isWaitModeDelete")) == (323, 1)
            && (ParamDefaults.Int(Used(6501), "isIgnoreNoDamage"), ParamDefaults.Int(cry, "isIgnoreNoDamage")) == (1, 0));
        Check("item SpEffects: a Duel Charm makes buffs run out 60 times as fast, fire burns the maggots off, and Aural Decoy makes its noise",
            (Rate(Used(3350), "contractLifeRate"), ParamDefaults.Int(Used(2100), "isContractSpEffectLife"), Rate(Used(2100), "contractLifeRate")) == (60f, 1, 1f)
            && (ParamDefaults.Int(Used(5105), "deleteCriteriaDamage"), ParamDefaults.Int(Used(6501), "deleteCriteriaDamage")) == (9, 0)
            && (ParamDefaults.Int(Used(101356000), "AppearAiSoundId"), ParamDefaults.Int(Used(2100), "AppearAiSoundId")) == (AttackNoise.FirstNewId + 4, 0));
        Check("item SpEffects: a rusted coin finds more; a hollow infusion's luck, for hollows only, isn't given to everyone",
            Rate(Used(3880), "itemDropRate") == 0.5f && worn.Port(129001500) == -1);

        // What a weapon's hit gives its owner: the game's own points for hits in a row, a ring's health on critical hits, stolen health.
        ErMark(6904, ("stateInfo", 314), ("accumuVal", 10));
        ErMark(320800, ("stateInfo", 303), ("accumuOverFireId", 320804), ("accumuOverVal", 17));
        Ds3Mark(6904, "Weapon Hit Increment - 10", ("stateInfo", 314), ("stabilityVal", 10));
        Ds3Mark(112062001, "Ring - Aldrich's Ruby - Condition", ("ConditionHpChange0", 288), ("replaceSpEffectId", 112062002));
        Ds3Mark(112062002, "Ring - Aldrich's Ruby - Effect", ("ConditionHpChange0", 288), ("changeHpPoint", -85));
        ErMark(9000275, ("stateInfo", 275));
        Ds3Mark(103730000, "Miracle - Lifehunt Scythe", ("stateInfo", 275), ("behaviorId", 13731000));
        var hits = new SpEffectPort(erMarks, ds3Marks, null, null, weapons) { BehaviorRows = id => AttackParamPort.ScriptRowBase + id };
        PARAM.Row Hit(int id) => erMarks[hits.Port(id)]!;
        var ruby = Hit(112062001);
        Check("hits: a point for the hits in a row is Elden Ring's own row, Aldrich's Ruby waits for the ring and heals",
            hits.Port(6904) == 6904 && ParamDefaults.Int(ruby, "invocationConditionsStateChange1") == 288
            && ParamDefaults.Int(erMarks[ParamDefaults.Int(ruby, "replaceSpEffectId")]!, "changeHpPoint") == -85);
        Check("hits: Lifehunt Scythe sets off the row that brings the health back",
            (ParamDefaults.Int(Hit(103730000), "stateInfo"), ParamDefaults.Int(Hit(103730000), "behaviorId")) == (275, AttackParamPort.ScriptRowBase + 13731000));
        Ds3Mark(112075000, "Ring - Pontiff's Right Eye", ("stateInfo", 303), ("stateSpEffect0", 112075100), ("stateSpEffect1", 17));
        Ds3Mark(112075100, "Ring - Pontiff's Right Eye - Effect", ("stateInfo", 303), ("physAtkPowerRate", 1.03f));
        hits.TalismanStates = new Dictionary<int, int> { [303] = 320800 };
        var pontiff = erMarks[hits.PortEquipped(112075000)]!;
        var bonus = erMarks[ParamDefaults.Int(pontiff, "accumuOverFireId")]!;
        Check("hits: 17 points start the bonus of Pontiff's Right Eye, which starts nothing itself (not the talisman's it takes its look from)",
            (ParamDefaults.Int(pontiff, "accumuOverVal"), ParamDefaults.Int(bonus, "accumuOverFireId"), Rate(bonus, "physicsAttackPowerRate"), ParamDefaults.Int(bonus, "stateInfo")) == (17, -1, 1.03f, 303));
        var strikes = Param([.. Enumerable.Range(0, 5).Select(i => ($"spEffectId{i}", S32))]);
        void Strike(int id, params int[] effects) => Add(strikes, id, "", [.. Enumerable.Range(0, 5).Select(i => ($"spEffectId{i}", (object)effects.ElementAtOrDefault(i)))]);
        for (int i = 0; i < 2 * AttackParamPort.OpeningUsers; i++)
            Strike(1000 + i, i % 2 == 0 ? [6904, 1665, 350501, 20382301] : [6904, 1665, i < 60 ? 6400 : 0]);
        Strike(1, 6904, 112062001);
        Strike(2, 11, 12, 13, 14);
        int Waits(int id) => id switch { 1665 => 384, 350501 or 112062001 => 288, 20382301 => 483, 6400 => 28, _ => 0 };
        var openings = AttackParamPort.Openings(strikes.Rows.Where(r => r.ID >= 1000), Waits);
        bool roomy = AttackParamPort.AddOpenings(strikes[1000]!, strikes[1]!, openings, Waits), tight = AttackParamPort.AddOpenings(strikes[1000]!, strikes[2]!, openings, Waits);
        string Effects(int id) => string.Join(" ", Enumerable.Range(0, 5).Select(i => ParamDefaults.Int(strikes[id]!, $"spEffectId{i}")));
        Check($"hits: a DS3 weapon's critical hit serves Elden Ring's talismans too, but for the one DS3's ring stands for ({Effects(1)}; {Effects(2)})",
            openings.Keys.Order().SequenceEqual([1665, 350501, 20382301]) && roomy && Effects(1) == "6904 112062001 20382301 1665 0" && !tight && Effects(2) == "11 12 13 14 350501");

        // Status effects: Elden Ring's row for the status (a weapon's; for curse an enemy's, no weapon has one), DS3's numbers.
        (string, PARAMDEF.DefType)[] erMeters = [("poizonAttackPower", S32), ("bloodAttackPower", S32), ("curseAttackPower", S32), ("freezeAttackPower", S32), ("spAttribute", U8)];
        var ds3Status = Param([.. ds3Fields.Distinct().Select(f => (f, TypeOf(f))), ("registPoison", S32), ("registToxic", S32), ("registBlood", S32), ("registCurse", S32), ("registFrost", S32)]);
        var erStatus = Param([.. erFields.Distinct().Concat(erMeters.Select(m => m.Item1)).Distinct().Select(f => (f, erMeters.FirstOrDefault(m => m.Item1 == f) is { Item1: not null } m ? m.Item2 : TypeOf(f)))]);
        Add(erStatus, 6400, "", ("poizonAttackPower", 40), ("stateInfo", 2), ("effectEndurance", 90f), ("changeHpRate", 0.07f), ("changeHpPoint", 7), ("replaceSpEffectId", -1));
        Add(erStatus, 23000, "", ("curseAttackPower", 100), ("stateInfo", 116), ("replaceSpEffectId", 70), ("spAttribute", 26));
        Add(erStatus, 70, "", ("stateInfo", 117));
        var hilt = Param(("spEffectBehaviorId0", S32), ("spEffectBehaviorId1", S32), ("spEffectBehaviorId2", S32));
        Add(hilt, 1_000_000, "", ("spEffectBehaviorId0", 6400));
        Add(ds3Status, 23019, "Basilisk mist", ("registCurse", 200), ("replaceSpEffectId", 33), ("stateInfo", 116));
        Add(ds3Status, 33, "Petrified", ("stateInfo", 117));
        Add(ds3Status, 21017, "NPC: Toxic", ("registToxic", 180), ("stateInfo", 5), ("effectEndurance", 300f), ("changeHpRate", 0.33f), ("changeHpPoint", 13));
        Add(ds3Status, 3094, "Purging Stone", ("registCurse", -99999), ("stateInfo", 116));
        var statuses = new SpEffectPort(erStatus, ds3Status, null, null, hilt, ChrEffects.SpEffectId, full: true);
        var curse = erStatus[statuses.Port(23019)];
        var toxic = erStatus[statuses.Port(21017)];
        Check("status effects: DS3's curse fills Elden Ring's death blight meter and ends in its death",
            curse is not null && ParamDefaults.Int(curse, "curseAttackPower") == 200 && ParamDefaults.Int(curse, "replaceSpEffectId") == 70 && ParamDefaults.Int(curse, "stateInfo") == 116);
        Check("status effects: a full meter does what DS3's row says (toxic: 13 health and a third of a percent each second for 300 s)",
            toxic is not null && ParamDefaults.Int(toxic, "poizonAttackPower") == 180 && ParamDefaults.Int(toxic, "changeHpPoint") == 13 && ParamDefaults.Int(toxic, "stateInfo") == 2
            && Convert.ToSingle(toxic["changeHpRate"]!.Value) == 0.33f && Convert.ToSingle(toxic["effectEndurance"]!.Value) == 300f);
        Check("status effects: a cure still empties the meter",
            erStatus[statuses.Port(3094)] is { } cure && ParamDefaults.Int(cure, "curseAttackPower") == -99999);

        // The streaks behind a blade: DS3's effects between DS3's dummy polys, nothing of the template's left.
        var ds3Attack = Param([.. Enumerable.Range(0, 8).SelectMany(n => new[] { n == 1 ? "Hit1_VfxId1" : $"Hit{n}_VfxId", $"Hit{n}_DummyPolyId0", $"Hit{n}_DummyPolyId1" }).Select(f => (f, S32))]);
        var erAttack = Param([.. Enumerable.Range(0, 8).SelectMany(n => new[] { $"traceSfxId{n}", $"traceDmyIdHead{n}", $"traceDmyIdTail{n}" }).Select(f => (f, S32))]);
        (string, object)[] noTrails = [.. ds3Attack.AppliedParamdef.Fields.Select(f => (f.InternalName, (object)-1))];
        Add(ds3Attack, 1, "Dancer: fire sword, and one that isn't converted", [.. noTrails, ("Hit0_VfxId", 652705), ("Hit0_DummyPolyId0", 300), ("Hit0_DummyPolyId1", 301),
            ("Hit1_VfxId1", 662020), ("Hit1_DummyPolyId0", 310), ("Hit1_DummyPolyId1", 311)]);
        Add(ds3Attack, 2, "a kick: no trail, written as 0");
        Add(ds3Attack, 3, "a plain sword", [.. noTrails, ("Hit0_VfxId", 401000), ("Hit0_DummyPolyId0", 320), ("Hit0_DummyPolyId1", 321)]);
        for (int i = 1; i < 4; i++)
            Add(erAttack, i, "the template's", ("traceSfxId0", 600031), ("traceDmyIdHead0", 100), ("traceDmyIdTail0", 101), ("traceSfxId2", 401000), ("traceDmyIdHead2", 7), ("traceDmyIdTail2", 8));
        var trailEffects = new FxrPort.Result();
        trailEffects.Effects[652705] = 800_652_705;
        trailEffects.Effects[401000] = 800_401_000;
        var trailsLeftOut = new SortedSet<int>();
        string Trail(int id, FxrPort.Result? effects) => SwingTrails.Write(erAttack[id]!, SwingTrails.OfAttack(ds3Attack[id]!), effects, trailsLeftOut) + ": "
            + string.Join(" ", Enumerable.Range(0, 3).Select(n => $"{erAttack[id]![$"traceSfxId{n}"].Value}/{erAttack[id]![$"traceDmyIdHead{n}"].Value}/{erAttack[id]![$"traceDmyIdTail{n}"].Value}"));
        Check("enemy attacks: a swing draws DS3's own trail between DS3's dummy polys, and none of the template's",
            Trail(1, trailEffects) == "1: 800652705/300/301 -1/-1/-1 -1/-1/-1" && Trail(2, trailEffects) == "0: -1/-1/-1 -1/-1/-1 -1/-1/-1"
            && Trail(3, trailEffects) == "1: 800401000/320/321 -1/-1/-1 -1/-1/-1" && trailsLeftOut.SequenceEqual([662020])
            && SwingTrails.Effects(SwingTrails.OfAttack(ds3Attack[1]!)).SequenceEqual([652705, 662020]));
        Check("enemy attacks: without ported effects the usual trail is Elden Ring's of the same number", Trail(3, null) == "1: 401000/320/321 -1/-1/-1 -1/-1/-1");
        Check("attacks: whether a parry turns one aside is DS3's setting", AttackParamPort.Aliases["IsChargeAtk3"] == "isDisableParry");
        // DS3's def calls six bits in a row "0x18A"; the first is the one that takes the two-handed bonus away.
        var bits = Param(("IsChargeAtk3", U8), ("0x18A", U8), ("0x18A", U8), ("0x18B", U8));
        PARAM.Row anArt = Add(bits, 1, "an art", ("0x18A", 1)), aSwing = Add(bits, 2, "a swing", ("0x18B", 3));
        aSwing.Cells[2].Value = (byte)1;
        Check("attacks: whether two hands add to one, and how it staggers a player, are DS3's too",
            AttackParamPort.NoBothHandsBonus(anArt) && !AttackParamPort.NoBothHandsBonus(aSwing)
            && AttackParamPort.Aliases["0x18B"] == "dmgLevel_vsPlayer" && AttackParamPort.Aliases["0x195"] == "throwDamageAttribute");

        // One character's moves.
        var erEvents = new List<TAE.Event> { new(0, 1, 2, 0, new byte[32], false), new(0, 1, 96, 0, new byte[16], false) };
        var events = EffectEvents.ForTest(new() { [96] = [0] }, new() { [96] = Ints(0, 0, -1, 7) });
        var planned = new SpEffectPort(Param([.. erFields.Distinct().Select(f => (f, TypeOf(f)))]), ds3Sp, null, null, weapons, ChrEffects.SpEffectId, full: true);
        var swing = new byte[32];
        var ctx = new PorterContext(Path.Combine(Path.GetTempPath(), "darksign-selftest-" + Guid.NewGuid().ToString("N")));
        var fx = ChrEffects.ForTest(ctx, null, ds3Sp, events, new FxrPort.ChrConverter(ds3Fx, () => []), layout, planned, swing, erEvents);
        var template = new EnemyPort.ErEnemy("c4300", 43000000, 43000000, "Knight", false, "test");
        var plan = new ChrPort.Plan(new ChrPort.Ds3Chr(1280, "Jailer", false, [128000]), template, 4300, 1, ChrPort.Method.Full, 7005);
        var ds3Events = new List<TAE.Event>
        {
            new(0.1f, 0.2f, 96, 0, Ints(500, 220, 0), false),      // an effect that converts (12 bytes; Elden Ring's has 16)
            new(0.2f, 0.3f, 96, 0, Ints(502, 220, 0), false),      // an effect that doesn't
            new(0.3f, 0.4f, 67, 0, Ints(11880, 0), false),         // casts a SpEffect
            new(0.4f, 0.5f, 67, 0, Ints(5, 0), false),             // casts a script marker
            new(0.5f, 0.6f, 2, 0, Convert.FromHexString("88270000000000006A00000000000000FFFF0000000000000000000000000000"), false), // fires a projectile
            new(0.6f, 0.7f, 128, 0, Ints(1, 128000100, 0, 0), false), // its own sound (no DS3 bank in this test)
        };
        var binders = new Dictionary<string, (BND4 Bnd, DCX.CompressionInfo Compression)>();
        var notes = new List<string>();
        var session = fx.Open(plan, binders, ds3Events, notes);
        Check($"enemy moves: the character without an effect binder gets one of its own with its moves' effects ({notes.LastOrDefault()})",
            binders.TryGetValue("/sfx/sfxbnd_c7005.ffxbnd.dcx", out var own) && own.Bnd.Files.Count(f => f.Name.EndsWith(".fxr")) == 2
            && session.Built is { HasBinder: true, BinderCreated: true, EffectsWanted: 2, EffectsPorted: 1 });
        var effect = session.Convert(ds3Events[0]);
        Check("enemy moves: a DS3 effect event names the converted effect, at Elden Ring's length with Elden Ring's usual tail",
            effect.Fate == ChrEffects.Session.Fate.Add && effect.Bytes!.AsSpan().SequenceEqual(Ints(800_000_500, 220, 0, 7)));
        Check("enemy moves: an effect event whose effect wasn't converted is dropped, never left with a DS3 number", session.Convert(ds3Events[1]).Fate == ChrEffects.Session.Fate.Drop);
        var cast = session.Convert(ds3Events[2]);
        Check("enemy moves: a SpEffect event casts the ported effect; a script marker is dropped",
            cast.Fate == ChrEffects.Session.Fate.Add && BitConverter.ToInt32(cast.Bytes!, 0) == 700_011_880 && session.Convert(ds3Events[3]).Fate == ChrEffects.Session.Fate.Drop);
        var shot = session.Convert(ds3Events[4]);
        Check("enemy moves: a projectile event keeps its dummy poly and behaviour judge in Elden Ring's layout",
            shot.Fate == ChrEffects.Session.Fate.Add && Convert.ToHexString(shot.Bytes!) == "88270000000000006A000000000000000000FF00000000000000000000000000");
        Check("enemy moves: without a DS3 sound bank the sound events are left to the template",
            !session.HasSounds && session.Convert(ds3Events[5]).Fate == ChrEffects.Session.Fate.Other && !session.DropsTemplate(new TAE.Event(0, 1, 128, 0, Ints(1, 430000100, 0, 0), false)));
        Check("enemy moves: the template's effect events go (they were timed for another animation), its other events stay",
            session.DropsTemplate(new TAE.Event(0, 1, 96, 0, new byte[16], false)) && !session.DropsTemplate(new TAE.Event(0, 1, 0, 0, new byte[16], false)));
        var anim = new TAE.Animation(3000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkx");
        var jump = new TAE.EventGroup(0);
        anim.EventGroups.Add(jump);
        anim.Events.Add(new TAE.Event(1f, 2f, 0, 0, [28, .. new byte[15]], false) { Group = jump });
        anim.Events.Add(new TAE.Event(0.5f, 0.6f, 96, 0, Ints(450100, 0, -1, 7), false) { Group = new TAE.EventGroup(96) });
        var merged = ChrTae.Merge(ds3Events, anim, new Dictionary<int, int> { [0] = 16 }, new Dictionary<int, TAE.EventGroup>(), 2f, 2f, session,
            new Dictionary<int, TAE.EventGroup> { [67] = new TAE.EventGroup(67), [2] = new TAE.EventGroup(2) });
        Check($"TAE merge with effects: the template's effect is replaced by DS3's, DS3's SpEffect and projectile are added with groups from other Elden Ring files ({string.Join(",", merged.Select(e => e.Type))})",
            merged.Select(e => e.Type).SequenceEqual([96, 67, 2, 0]) && BitConverter.ToInt32(merged[0].GetParameterBytes(false), 0) == 800_000_500 && merged.All(e => e.Group is not null));
        // SpEffects on moves: DS3's own come with DS3's move, the template's (its super armour 13082, its critical window 36,
        // its hit rules 40) go; a move DS3 has none of keeps Elden Ring's marks.
        Add(ds3Sp, 30, "parried", ("maxHpRate", 1f), ("physDefRate", 1f), ("effectEndurance", 0.1f));
        TAE.Event Sp(int id, float start = 0, int type = 67) => new(start, start + 0.5f, type, 0, Ints(id, 0), false) { Group = new TAE.EventGroup(type) };
        var windows = new List<TAE.Event> { new(0.2f, 1.6f, 67, 0, Ints(30, 0), false), new(0.3f, 0.4f, 67, 0, Ints(11880, 0), false) };
        var stanceSession = fx.Open(plan with { NewChr = 7006 }, [], windows, notes);
        string Marks(long entry, List<TAE.Event> ds3, bool standIn)
        {
            var broken = new TAE.Animation(entry, new TAE.Animation.AnimMiniHeader.Standard(), "a000_008700.hkx");
            broken.Events.AddRange([Sp(36), Sp(40), Sp(13082), Sp(5025, 0, 66), Sp(50, 0, 66)]);
            var all = ChrTae.Merge(ds3, broken, new Dictionary<int, int> { [67] = 8, [66] = 8 }, new Dictionary<int, TAE.EventGroup>(), 2f, 2f, stanceSession, standIn: standIn);
            return string.Join(" ", all.Select(e => BitConverter.ToInt32(e.GetParameterBytes(false), 0)).Order());
        }
        Check("enemy moves: a DS3 move has DS3's SpEffects only, its critical window as Elden Ring's stance-break mark on 87xx and its parry mark elsewhere",
            Marks(8700, windows, false) == "36 700011880" && Marks(8500, windows, false) == "30 700011880" && Marks(3000, [], false) == "" && Marks(1_008_703, windows, false) == "36 700011880");
        Check("enemy moves: a move filled with the nearest DS3 one keeps Elden Ring's marks, not the template's own effects; DS3's critical window replaces the template's",
            Marks(8700, [], true) == "36 40 50" && Marks(8700, windows, true) == "36 40 50 700011880" && stanceSession.Built.TemplateSpEffects > 0);
        var floor = new TAE.Event(0, 1, 131, 0, Ints(8, 511001001, 0, 0), false);
        Check("enemy sounds: a DS3 floor-material sound event (kind 8, Corrupted Gundyr's steps) is ported as the c-sound of its ID, not left with DS3's kind",
            fx.PortedSound(floor) == (1, 511001001) && fx.PortedSound(ds3Events[5]) == (1, 128000100) && ChrEffects.IsOwnSoundKind(ChrEffects.FloorSoundKind));
        var numbers = ChrSounds.Numbering(7113, [(1, 514001001), (1, 514001001), (1, 790001001), (1, 514008000), (5, 525503), (1, 128000100)]);
        Check($"enemy sounds: every ported sound plays under a nine-digit number, DS3 creature sounds in the character's own range ({string.Join(", ", numbers.Select(kv => $"{kv.Key.Kind}:{kv.Key.Id}->{kv.Value}"))})",
            numbers[(1, 514001001)] == 711301001 && numbers[(1, 790001001)] == 711399999 && numbers[(1, 514008000)] == 711308000
            && numbers[(5, 525503)] == 900_525_503 && numbers[(1, 128000100)] == 711300100 && numbers.Values.All(n => n <= ChrSounds.MaxNumber));
        numbers = ChrSounds.Numbering(7100, [(ChrEffects.FloorSoundKind, 110001001), (1, 110001001), (ChrEffects.FloorSoundKind, 110002001)]);
        Check($"enemy sounds: a sound that goes by the floor and the plain one of the same DS3 number get two numbers ({string.Join(", ", numbers.Values)})",
            numbers[(1, 110001001)] == 710001001 && numbers[(ChrEffects.FloorSoundKind, 110001001)] == 710099999 && numbers[(ChrEffects.FloorSoundKind, 110002001)] == 710002001
            && ChrSounds.Has(ChrEffects.FloorSoundKind) && !ChrSounds.Has(9));
        var sound = fx.SoundEvent(1, 900_128_000);
        // Elden Ring's event has room for a second sound, and picks a footfall of its own where it is 0.
        Check("enemy sounds: a ported sound plays once, through Elden Ring's one-shot sound event, with neither itself nor Elden Ring's footfall over it",
            sound is { Type: 129 } && BitConverter.ToInt32(sound.Value.Bytes, 4) == 900_128_000 && BitConverter.ToInt32(sound.Value.Bytes, 24) < 0
            && BitConverter.ToInt32(sound.Value.Bytes, 12) == -1 && sound.Value.Bytes[18] == 0);
        string Place(int type, params int[] values) =>
            fx.SoundEvent(1, 900_128_000, false, ChrEffects.SoundPlace.Of(new TAE.Event(0, 1, type, 0, Ints(values), false))) is { } s
                ? $"{BitConverter.ToInt32(s.Bytes, 8)} {BitConverter.ToInt32(s.Bytes, 12)} {BitConverter.ToInt16(s.Bytes, 16)} {s.Bytes[18]}" : "none";
        var places = new[]
        {
            Place(128, 1, 5, 0, 0), Place(131, 1, 621100100, 420, 0), Place(131, 1, 5, -1, 0), Place(129, 8, 518001101, 20, -1, 0, 0, 0, 0),
            Place(129, 1, 604008007, 7, 1, 0, 0, 0, 0), Place(129, 1, 129007001, 5, -1, 65, 0, 0, 0),
        };
        Check($"enemy sounds: each plays where, for how long and in which state DS3's event says (centre, Midir's, centre, Greatwood's, a wolf's held one, the Archives' Winged Knights': {string.Join(", ", places)})",
            places.SequenceEqual(["-1 -1 0 0", "420 -1 0 0", "-1 -1 0 0", "20 -1 0 0", "7 1 0 1", "5 -1 65 0"]));
        Check("enemy sounds: a loop ends with its event", fx.SoundEvent(1, 5, true)!.Value.Bytes[18] == 1);

        // The NpcParam row.
        Add(ds3Sp, 7400, "NG+ Scaling - High Wall", ("maxHpRate", 1.5f), ("physDefRate", 1f));
        var ds3Npc = Param([.. Enumerable.Range(0, 4).Select(k => ($"spEffectId{k}", S32)), ("GameClearSpEffectID", S32)]);
        var erNpc = Param([.. Enumerable.Range(0, 4).Select(k => ($"spEffectID{k}", S32)), ("GameClearSpEffectID", S32), ("SfxResBankId", S32), ("SoundBankId", S32), ("SoundAddBankId", S32), ("enableSoundObjDist", F32)]);
        var ds3Row = Add(ds3Npc, 128000, "Jailer", ("spEffectId0", 11900), ("spEffectId1", 7000), ("spEffectId2", 5), ("spEffectId3", 11880), ("GameClearSpEffectID", 7400));
        var row = Add(erNpc, 70050000, "Jailer", ("GameClearSpEffectID", 7140), ("spEffectID0", 1234), ("spEffectID1", -1), ("spEffectID2", -1), ("spEffectID3", -1), ("SfxResBankId", -1), ("SoundBankId", 4300), ("SoundAddBankId", -1), ("enableSoundObjDist", 50f));
        fx.UseForTest(sp);
        fx.ApplyNpc(row, ds3Row, plan);
        Check("NpcParam: DS3's own effects fill the template's free slots (the lantern glow, its area scaling, the drain), a script marker is skipped, and the row names the character's effect binder and DS3's new game plus scaling",
            Enumerable.Range(0, 4).Select(k => ParamDefaults.Int(row, $"spEffectID{k}")).SequenceEqual([1234, 700_011_900, 700_007_000, 700_011_880])
            && ParamDefaults.Int(row, "SfxResBankId") == 7005 && ParamDefaults.Int(row, "GameClearSpEffectID") == 700_007_400 && session.Built is { NpcEffects: 3, NpcEffectsSkipped: 1 });
        Check("NpcParam: without a DS3 sound bank the template's bank stays", ParamDefaults.Int(row, "SoundBankId") == 4300 && ParamDefaults.Int(row, "SoundAddBankId") == -1);
        float Heard() => Convert.ToSingle(row["enableSoundObjDist"]!.Value);
        bool kept = Heard() == 50;
        session.Built.Sounds = new ChrSounds.Result { BankFile = "cs_c7005.bnk", Reach = 79 };
        fx.ApplyNpc(row, ds3Row, plan);
        Check($"NpcParam: a character with DS3's sounds is heard as far as the farthest of them ({Heard()} m), never less far than its template, and everywhere where one of the two is",
            kept && ParamDefaults.Int(row, "SoundBankId") == 7005 && Heard() == 79
            && ChrEffects.SoundReach(200, 79) == 200 && ChrEffects.SoundReach(-1, 79) == -1 && ChrEffects.SoundReach(50, 10_000) == -1 && ChrEffects.SoundReach(50, 0) == 50);
        session.Built.Sounds = null;

        // DS3's map scripts: Pontiff's sword auras are set by m37's script on his entity; the Jailer's script takes its
        // blue lights off (the entity comes from the event's parameters), and puts the orange eye glow back on.
        var jailerEvent = new EMEVD.Event(13905220);
        jailerEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(0, 11890)));
        jailerEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.ClearId, Ints(0, 11900)));
        jailerEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.ClearId, Ints(0, 11899)));
        jailerEvent.Parameters.AddRange([new EMEVD.Parameter(0, 0, 0, 4), new EMEVD.Parameter(1, 0, 0, 4), new EMEVD.Parameter(2, 0, 0, 4)]);
        var jailerEvent2 = new EMEVD.Event(13905225);
        jailerEvent2.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.ClearId, Ints(0, 11890)));
        jailerEvent2.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(0, 11899)));
        jailerEvent2.Parameters.AddRange([new EMEVD.Parameter(0, 0, 4, 4), new EMEVD.Parameter(1, 0, 4, 4)]);
        var starter = new EMEVD.Event(0);
        starter.Instructions.Add(new EMEVD.Instruction(2000, 0, Ints(0, 13905220, 3900800)));
        starter.Instructions.Add(new EMEVD.Instruction(2000, 0, Ints(1, 13905225, 0, 3900800)));
        starter.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3700850, 10640)));
        starter.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3700850, 10641)));
        starter.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(999, 12345)));
        var m39 = new EMEVD();
        m39.Events.AddRange([starter, jailerEvent, jailerEvent2]);
        var placed = new Dictionary<int, int> { [223000] = 3, [514000] = 1, [223010] = 1 };
        var scripts = ScriptEffects.From([m39], new Dictionary<int, HashSet<int>> { [3900800] = [223000], [3700850] = [514000] }, placed,
            new Dictionary<int, int> { [3900800] = 223000, [3700850] = 514000 });
        Check($"scripts: SpEffects set and cleared are found by the DS3 NpcParam row of the enemy they name, entities from the event's starting calls too ({scripts.Resolved} of {scripts.Instructions}, {scripts.Unresolved} not an enemy)",
            scripts.Instructions == 8 && scripts.Resolved == 7 && scripts.Unresolved == 1
            && scripts.Set(514000).SetEquals([10640, 10641]) && scripts.Set(223000).SetEquals([11890, 11899]) && scripts.Cleared(223000).SetEquals([11890, 11899, 11900]));
        var jailerFx = scripts.Apply(223000, [5330, 11900, 11899, 11902]);
        Check("scripts: a swap on one of three placed Jailers changes nothing on their shared row",
            jailerFx.Dropped.Count == 0 && jailerFx.Added.Count == 0 && jailerFx.Effects.SequenceEqual([5330, 11900, 11899, 11902]));
        var lone = ScriptEffects.From([m39], new Dictionary<int, HashSet<int>> { [3900800] = [223000] }, new Dictionary<int, int> { [223000] = 1 },
            new Dictionary<int, int> { [3900800] = 223000 }).Apply(223000, [5330, 11900, 11899, 11902]);
        Check("scripts: on a row whose only placed enemy the scripts switch a light off for good, the light is left out; one they put back (11899) stays",
            lone.Dropped.SequenceEqual([11900]) && lone.Added.Count == 0 && lone.Effects.SequenceEqual([5330, 11899, 11902]));
        // Sister Friede: m45's 14505813 takes the phase-2 revive (13132) off only after waiting for her phase-3 rising
        // (4[08] event message): her row starts with it (5 Dec: left out, phase-2 Friede died for good).
        var friedeEvent = new EMEVD.Event(14505813);
        friedeEvent.Instructions.Add(new EMEVD.Instruction(3, 0, Ints(0, 1, 0, 74500332)));
        friedeEvent.Instructions.Add(new EMEVD.Instruction(4, 8, Ints(0, 4500800, 10, 1)));
        friedeEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.ClearId, Ints(4500800, 13132)));
        var friedeMap = new EMEVD();
        friedeMap.Events.Add(friedeEvent);
        var friedeScripts = ScriptEffects.From([friedeMap], new Dictionary<int, HashSet<int>> { [4500800] = [602001] }, new Dictionary<int, int> { [602001] = 1 },
            new Dictionary<int, int> { [4500800] = 602001 });
        var friedeFx = friedeScripts.Apply(602001, [5362, 13202, 13132]);
        Check("scripts: an effect a script takes off only after a character condition (Friede's revive 13132, cleared at her phase-3 rising) stays on the row",
            friedeFx.Dropped.Count == 0 && friedeFx.Effects.SequenceEqual([5362, 13202, 13132]) && friedeScripts.ClearedLater(602001).SetEquals([13132]));
        var pontiffFx = scripts.Apply(514000, [5404, 10642]);
        Check("scripts: Pontiff's row gains the sword auras his script puts on him and never takes off",
            pontiffFx.Added.SequenceEqual([10640, 10641]) && pontiffFx.Dropped.Count == 0 && pontiffFx.Effects.SequenceEqual([5404, 10642, 10640, 10641]));
        // Effects of one category: the Jailer's three (100, three priorities) all show; Wolnir's whole and broken bracelet
        // (165) and the Old Demon King's two fires (155) take each other's place; the stagger rules (1001) never do.
        var orange = Add(ds3Sp, 11899, "Jailer - Weapon VFX", ("spCategory", 100), ("categoryPriority", 4));
        var eyes = Add(ds3Sp, 11902, "Jailer - Eye VFX", ("spCategory", 100), ("categoryPriority", 2));
        var cyan = Add(ds3Sp, 11901, "Jailer - Lantern VFX", ("spCategory", 100), ("categoryPriority", 1));
        var handmaid = Add(ds3Sp, 11904, "Jailer", ("spCategory", 100), ("categoryPriority", 1));
        var bracelet = Add(ds3Sp, 12250, "", ("spCategory", 165), ("categoryPriority", 1));
        var broken = Add(ds3Sp, 12251, "", ("spCategory", 165), ("categoryPriority", 2));
        var poise = Add(ds3Sp, 5362, "", ("spCategory", 1001), ("categoryPriority", 1));
        var poise2 = Add(ds3Sp, 5363, "", ("spCategory", 1001), ("categoryPriority", 1));
        Check("category: the Jailer's lantern, eyes and iron (100, three priorities) don't clash; equal priorities in 100 do, any in 165 do, none in 1001; an effect never clashes with itself",
            !ChrEffects.Clash(orange, eyes) && !ChrEffects.Clash(orange, cyan) && !ChrEffects.Clash(eyes, cyan) && ChrEffects.Clash(cyan, handmaid)
            && ChrEffects.Clash(bracelet, broken) && !ChrEffects.Clash(poise, poise2) && !ChrEffects.Clash(bracelet, orange) && !ChrEffects.Clash(bracelet, bracelet));
        Add(ds3Sp, 10572, "Self-Enhancement", ("spCategory", 155), ("categoryPriority", 2));
        Add(ds3Sp, 10575, "", ("spCategory", 155), ("categoryPriority", 2));
        Check("category: an effect a script puts on in the place of one the enemy starts with (the Old Demon King's 10575 for 10572) is left to the script",
            ChrEffects.TakeAnothersPlace([10572, 11901], [10575, 11899], id => ds3Sp[id]).SequenceEqual([10575]));
        // Wolnir: 13805813 waits for a bracelet's health (4[06]) and only then puts the broken one's effect on.
        var braceletEvent = new EMEVD.Event(13805813);
        braceletEvent.Instructions.Add(new EMEVD.Instruction(4, 6, Ints(0x00000000, 3800800, 40, 0, 1)));
        braceletEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3800800, 12251)));
        var wolnirStart = new EMEVD.Event(13805810);
        wolnirStart.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3800800, 12250)));
        var wolnirMap = new EMEVD();
        wolnirMap.Events.AddRange([braceletEvent, wolnirStart]);
        var wolnirFx = ScriptEffects.From([wolnirMap], new Dictionary<int, HashSet<int>> { [3800800] = [516000] }, new Dictionary<int, int> { [516000] = 1 }).Apply(516000, []);
        Check("scripts: an effect set only after a body part's health runs out (Wolnir's broken bracelet) stays out of the row", wolnirFx.Added.SequenceEqual([12250]));
        var aura = Add(ds3Sp, 10640, "Pontiff - Heat Up", ("EffectVfx0", 4000), ("maxHpRate", 1f), ("physDefRate", 1f), ("effectEndurance", -1f));
        var pontiffNpc = Add(ds3Npc, 514000, "Pontiff", ("spEffectId0", 7000), ("spEffectId1", -1), ("spEffectId2", -1), ("spEffectId3", -1));
        var pontiffRow = Add(erNpc, 71050000, "Pontiff", ("spEffectID0", 5400), ("spEffectID1", -1), ("spEffectID2", -1), ("spEffectID3", -1),
            ("SfxResBankId", -1), ("SoundBankId", 3560), ("SoundAddBankId", 3570));
        var pontiffPlan = plan with { Ds3 = new ChrPort.Ds3Chr(5140, "Pontiff Sulyvahn", true, [514000]), NewChr = 7105 };
        var pontiffFx2 = ChrEffects.ForTest(ctx, null, ds3Sp, events, new FxrPort.ChrConverter(ds3Fx, () => []), layout, planned, swing, erEvents, scripts);
        pontiffFx2.Open(pontiffPlan, [], [], []);
        pontiffFx2.UseForTest(sp);
        pontiffFx2.ApplyNpc(pontiffRow, pontiffNpc, pontiffPlan);
        Check("NpcParam: an effect DS3's script puts on the boss goes in a free slot of its ported row after its own; the report lists it",
            ParamDefaults.Int(pontiffRow, "spEffectID1") == 700_007_000 && ParamDefaults.Int(pontiffRow, "spEffectID2") == 700_010_640 && pontiffFx2.Characters[7105].ScriptAdded.SequenceEqual([10640, 10641]));
        // Yhorm: m39's script answers a Storm Ruler hit with a one-off health cut (11430: over at once, a quarter of
        // his health). It is not an effect he starts with (1.0.894: dead as he loaded).
        Add(ds3Sp, 11430, "Yhorm - Storm Ruler - Debuff", ("changeHpRate", 25f), ("effectEndurance", 0f));
        var yhormEvent = new EMEVD.Event(13905860);
        yhormEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3900800, 11430)));
        var yhormMap = new EMEVD();
        yhormMap.Events.Add(yhormEvent);
        var yhormScripts = ScriptEffects.From([yhormMap], new Dictionary<int, HashSet<int>> { [3900800] = [526000] }, new Dictionary<int, int> { [526000] = 1 });
        var yhormNpc = Add(ds3Npc, 526000, "Yhorm the Giant", ("spEffectId0", -1), ("spEffectId1", -1), ("spEffectId2", -1), ("spEffectId3", -1));
        var yhormPlan = plan with { Ds3 = new ChrPort.Ds3Chr(5260, "Yhorm the Giant", true, [526000]), NewChr = 7129 };
        var yhormFx = ChrEffects.ForTest(ctx, null, ds3Sp, events, new FxrPort.ChrConverter(ds3Fx, () => []), layout, planned, swing, erEvents, yhormScripts);
        yhormFx.Open(yhormPlan, [], [], []);
        yhormFx.UseForTest(sp);
        var yhormRow = Add(erNpc, 71290000, "Yhorm", ("spEffectID0", -1), ("spEffectID1", -1), ("spEffectID2", -1), ("spEffectID3", -1),
            ("SfxResBankId", -1), ("SoundBankId", -1), ("SoundAddBankId", -1));
        yhormFx.ApplyNpc(yhormRow, yhormNpc, yhormPlan);
        Check("NpcParam: an effect DS3's script puts on a boss that is over at once (Yhorm's Storm Ruler health cut) stays out of his row; the report lists it",
            Enumerable.Range(0, 4).All(k => ParamDefaults.Int(yhormRow, $"spEffectID{k}") <= 0) && yhormFx.Characters[7129].ScriptMoments.SequenceEqual([11430])
            && ChrEffects.Lasts(aura) && ChrEffects.ShowsOrChains(ds3Sp[11430]!));
        // The Abyss Watchers: the burning sword (12241) is set only after the script waits for the phase-change marker
        // 12246; Pontiff's auras after he starts fighting (AI state) stay part of how he starts.
        var phaseEvent = new EMEVD.Event(13305814);
        phaseEvent.Instructions.Add(new EMEVD.Instruction(4, 5, Ints(0x00000101, 3300801, 12246, 0x00000100, 1)));
        phaseEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3300801, 12241)));
        var auraEvent = new EMEVD.Event(13705886);
        auraEvent.Instructions.Add(new EMEVD.Instruction(4, 9, Ints(0x00000300, 3700850, 3, 1)));
        auraEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(3700850, 10640)));
        var phaseMap = new EMEVD();
        phaseMap.Events.AddRange([phaseEvent, auraEvent]);
        var phaseScripts = ScriptEffects.From([phaseMap], new Dictionary<int, HashSet<int>> { [3300801] = [304000], [3700850] = [514000] },
            new Dictionary<int, int> { [304000] = 1, [514000] = 1 });
        var watcherFx = phaseScripts.Apply(304000, [7000]);
        Check("scripts: an effect set only after the script waits for a phase marker (the Watchers' burning sword) stays out of the row",
            phaseScripts.Phased(304000).SetEquals([12241]) && watcherFx.Added.Count == 0
            && phaseScripts.Apply(514000, []).Added.SequenceEqual([10640]) && phaseScripts.Phased(514000).Count == 0);
        // Ariandel's wolf: m45's script puts the pack marker 13032 on its wolves once the leader is gone; DS3's wolf AI
        // checks it (only circling and guarding in that branch). Its row's own marker 5020 stays; the script's stays off.
        // (A value that shows nothing, so the effect port has something to carry, as DS3's markers do.)
        Add(ds3Sp, 13032, "Wolf", ("maxHpRate", 1.5f), ("physDefRate", 1f));
        Add(ds3Sp, 5020, "General effect for logic judgment 1", ("maxHpRate", 1.5f), ("physDefRate", 1f));
        var packEvent = new EMEVD.Event(14505200);
        packEvent.Instructions.Add(new EMEVD.Instruction(ScriptEffects.Bank, ScriptEffects.SetId, Ints(4505201, 13032)));
        var m45 = new EMEVD();
        m45.Events.Add(packEvent);
        var packScripts = ScriptEffects.From([m45], new Dictionary<int, HashSet<int>> { [4505201] = [604010] }, new Dictionary<int, int> { [604010] = 1 });
        var wolfNpc = Add(ds3Npc, 604010, "Wolf - Ariandel", ("spEffectId0", 5020), ("spEffectId1", -1), ("spEffectId2", -1), ("spEffectId3", -1));
        var wolfPlan = plan with { Ds3 = new ChrPort.Ds3Chr(6040, "Wolf - Ariandel", false, [604010]), NewChr = 7128 };
        var wolfFx = ChrEffects.ForTest(ctx, null, ds3Sp, events, new FxrPort.ChrConverter(ds3Fx, () => []), layout, planned, swing, erEvents, packScripts);
        wolfFx.AiSpEffectIds = new HashSet<int> { 5020, 13032 };
        wolfFx.Open(wolfPlan, [], [], []);
        wolfFx.UseForTest(sp);
        int Slots(PARAM.Row r, int id) => Enumerable.Range(0, 4).Count(k => ParamDefaults.Int(r, $"spEffectID{k}") == id);
        var wolfRow = Add(erNpc, 71280000, "Wolf", ("spEffectID0", -1), ("spEffectID1", -1), ("spEffectID2", -1), ("spEffectID3", -1),
            ("SfxResBankId", -1), ("SoundBankId", -1), ("SoundAddBankId", -1));
        wolfFx.ApplyNpc(wolfRow, wolfNpc, wolfPlan);
        Check("NpcParam: an AI marker DS3's script puts on the wolf pack (13032) stays off the ported wolf; the marker its row names (5020) is kept",
            Slots(wolfRow, 700_005_020) == 1 && Slots(wolfRow, 700_013_032) == 0 && wolfFx.Characters[7128].ScriptMarkers.SequenceEqual([13032]));

        // Glowing materials: DS3's emissive map on Elden Ring's glowing character material, with its colours white.
        var glowMatbin = new MATBIN { ShaderPath = @"N:\GR\data\Material\mtd\Chr\shader\C[AMSN]_Glow.spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3570]_Body_Glow.matxml" };
        foreach (var type in new[] { "C_AMSN__Glow_snp_Texture2D_2_AlbedoMap_0", "C_AMSN__Glow_snp_Texture2D_0_MetallicMap_0", "C_AMSN__Glow_snp_Texture2D_7_NormalMap_4", "C_AMSN__Glow_snp_Texture2D_1_EmissiveMap" })
            glowMatbin.Samplers.Add(new MATBIN.Sampler { Type = type, Path = @"N:\GR\data\Model\chr\c3570\tex\c3570_x.tif" });
        glowMatbin.Params.Add(new MATBIN.Param { Name = "C_AMSN__Glow_snp_0_color_1", Type = MATBIN.ParamType.Float5, Value = new[] { 1f, 1f, 1f, 1f, 1f } });
        glowMatbin.Params.Add(new MATBIN.Param { Name = "C_AMSN__Glow_snp_0_float_1", Type = MATBIN.ParamType.Float, Value = 0.15f });
        glowMatbin.Params.Add(new MATBIN.Param { Name = "g_GlowScale", Type = MATBIN.ParamType.Float4, Value = new[] { 1f, 1f, 1f, 0.8f } });
        var tinted = new MATBIN { ShaderPath = glowMatbin.ShaderPath };
        tinted.Samplers.AddRange(glowMatbin.Samplers);
        tinted.Params.Add(new MATBIN.Param { Name = "C_AMSN__Glow_snp_0_color_1", Type = MATBIN.ParamType.Float5, Value = new[] { 0.41f, 0.59f, 0.67f, 1f, 3f } });
        var detailMatbin = new MATBIN { ShaderPath = "C[DetailBlend]_Glow.spx" };
        detailMatbin.Samplers.Add(new MATBIN.Sampler { Type = "Detail_BlendMask", Path = "" });
        detailMatbin.Samplers.AddRange(glowMatbin.Samplers);
        Check("glow: Elden Ring's plain glowing shader with white colours ranks first; a tinted one after it; a material with a slot the port can't fill (a blend mask) is no candidate",
            ChrGlow.Score(glowMatbin) == 6 && ChrGlow.Score(tinted) == 5 && ChrGlow.Score(detailMatbin) is null && ChrGlow.Score(new MATBIN()) is null);
        var glowTemplate = new ChrGlow.Template("C[c3570]_Body_Glow", "C[AMSN]_Glow", glowMatbin.Samplers.Select(x => x.Type).ToList(),
            new FLVER2.Material(), new FLVER2.GXList());
        var glowModel = new FLVER2();
        glowModel.Header.Version = 0x20014;
        glowModel.Nodes.Add(new FLVER.Node { Name = "Master" });
        glowModel.GXLists.Add(new FLVER2.GXList());
        glowModel.Materials.Add(new FLVER2.Material { Name = "#08#lantern", MTD = @"N:\FDP\data\Material\mtd\character\C[ARSN]_em_Glow.mtd", Textures =
        [
            new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\chr\c2230\tex\c2230_weapon_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("g_EmissiveTexture", @"N:\FDP\chr\c2230\tex\c2230_weapon_e.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
        ] });
        glowModel.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\FDP\data\Material\mtd\character\C[ARSN].mtd", Textures =
        [
            new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\chr\c2230\tex\c2230_body_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("g_EmissiveTexture", @"N:\FDP\data\Model\SYSTEX_DummyBurn_em.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
        ] });
        var glowTemplateModel = new FLVER2();
        glowTemplateModel.Header.Version = 0x2001A;
        glowTemplateModel.Nodes.Add(new FLVER.Node { Name = "Master" });
        glowTemplateModel.GXLists.Add(new FLVER2.GXList());
        glowTemplateModel.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3900]_Body.matxml" });
        var glowMesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0 };
        glowMesh.Vertices.Add(new FLVER.Vertex());
        glowMesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 0, 0] });
        glowTemplateModel.Meshes.Add(glowMesh);
        glowTemplateModel.BufferLayouts.Add(new FLVER2.BufferLayout { new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0) });
        var glowMade = ChrModel.Convert(glowModel, glowTemplateModel, 2230, 7071, plainMaterials: true, erNodes: false, glow: glowTemplate);
        Check($"glow: a DS3 material with a glow map goes on the glowing material with its own GX list and samplers; a SYSTEX dummy glow map is no glow ({ChrModel.Glowing})",
            ChrModel.Glowing == 1 && glowMade.Count == 2 && glowMade[0] is { TemplateMatbin: "C[c3570]_Body_Glow", Emissive: "c7071_weapon_e" }
            && glowMade[1] is { TemplateMatbin: ChrMaterial.PlainSource, Emissive: null }
            && glowModel.Materials[0].GXIndex == 1 && glowModel.GXLists.Count == 2 && glowModel.Materials[0].Textures.Count == 4 && glowModel.Materials[1].GXIndex == 0);
        // The Soul of Cinder's mantle: EmissiveMap_0 is the ramp its embers scroll through (c5280_mantle_e, which no binder
        // holds; 1.0.353: a white strip), EmissiveMap_1 its _em glow map; a material whose only glow map is missing glows not at all.
        var cinder = new FLVER2();
        cinder.Header.Version = 0x20014;
        cinder.Nodes.Add(new FLVER.Node { Name = "Master" });
        cinder.GXLists.Add(new FLVER2.GXList());
        cinder.Materials.Add(new FLVER2.Material { Name = "mantle", MTD = @"N:\FDP\data\Material\mtd\character\C[ARSN][cinder]_em_e_Glow.mtd", Textures =
        [
            new FLVER2.Texture("C_ARSN_cinder_em_snp_Texture2D_5_AlbedoMap_0", @"N:\FDP\data\Model\chr\c5280\tex\c5280_mantle_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("C_ARSN_cinder_em_snp_Texture2D_0_EmissiveMap_0", @"N:\FDP\data\Model\chr\c5280\tex\c5280_mantle_ramp.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("C_ARSN_cinder_em_snp_Texture2D_6_EmissiveMap_1", @"N:\FDP\data\Model\chr\c5280\tex\c5280_mantle_em.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
        ] });
        cinder.Materials.Add(new FLVER2.Material { Name = "hood", MTD = @"N:\FDP\data\Material\mtd\character\C[ARSN]_em_Glow.mtd", Textures =
        [
            new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\data\Model\chr\c5280\tex\c5280_HD_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("g_EmissiveTexture", @"N:\FDP\data\Model\chr\c5280\tex\c5280_HD_e.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
        ] });
        var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "c7121_mantle_a", "c7121_mantle_em", "c7121_mantle_ramp", "c7121_HD_a" };
        var cinderMade = ChrModel.Convert(cinder, glowTemplateModel, 5280, 7121, plainMaterials: true, erNodes: false, textureArea: name => held.Contains(name) ? 1024 : 0, glow: glowTemplate);
        Check($"glow: an ember material's steady glow map is used, not its embers' ramp (Cinder's mantle: _em, not _e); one whose only glow map is missing gets none ({string.Join(" ", cinderMade.Select(c => c.Emissive ?? "-"))})",
            cinderMade.Count == 2 && cinderMade[0].Emissive == "c7121_mantle_em" && cinderMade[1].Emissive is null && ChrModel.Glowing == 1);
        // The Pilgrim Angel (DS3 c6250): wings on C[ARSN]_em (GX03 0.15, a shader that doesn't bloom) and a feather fringe on
        // C[ARSN]_em_al_Glow (see-through, GX03 0.045). 1.0.894 drew both solid at Elden Ring's own strength: white blobs.
        // An ember material is drawn at GXMD 338 (0 on the Watchers' swords, unless a SpEffect gives it 3), C_ARSN_em at 351 x 8.
        var angel = new FLVER2();
        angel.Header.Version = 0x20014;
        angel.Nodes.Add(new FLVER.Node { Name = "Master" });
        FLVER2.GXList Gx03(float v) => [new FLVER2.GXItem("GX03", 100, [.. BitConverter.GetBytes(v), .. new byte[8]])];
        FLVER2.GXList Gxmd(int id, float v) => [new FLVER2.GXItem("GXMD", 258, [.. BitConverter.GetBytes(1), .. BitConverter.GetBytes(id), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(v)])];
        angel.GXLists.AddRange([Gx03(0.15f), Gx03(0.045f), Gxmd(338, 0), Gxmd(351, 0.5f)]);
        foreach (var (mtd, map, gx) in new[] { ("C[ARSN]_em", "g_EmissiveTexture", 0), ("C[ARSN]_em_al_Glow", "g_EmissiveTexture", 1),
                     ("C[ARSN][cinder]_em_Glow", "C_ARSN_cinder_em_snp_Texture2D_6_EmissiveMap_1", 2), ("c5160_C[ARSN]_em_e_Glow", "C_ARSN_em_snp_Texture2D_6_EmissiveMap_0", 3) })
            angel.Materials.Add(new FLVER2.Material { Name = "wings", MTD = $@"N:\FDP\data\Material\mtd\character\{mtd}.mtd", GXIndex = gx, Textures =
            [
                new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\chr\c6250\tex\c6250_Wings_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
                new FLVER2.Texture(map, @"N:\FDP\chr\c6250\tex\c6250_Wings_em.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            ] });
        MTD File(string shader, params (string Name, object Value)[] numbers)
        {
            var mtd = new MTD { ShaderPath = $@"N:\FDP\data\Material\sat\OutputData\SPX\{shader}.spx", Params = [] };
            foreach (var (name, value) in numbers)
                mtd.Params.Add(new MTD.Param { Name = name, Value = value });
            return mtd;
        }
        var bloomScale = ("g_GlowScale", (object)new[] { 1f, 1f, 1f, 0.5f });
        var angelMtds = new Dictionary<string, ChrBlend.Ds3Draw>
        {
            ["c[arsn]_em"] = ChrBlend.Read(File("GXFlver_ColDifSpcBumpEmiIbl_Bloody", bloomScale)),
            ["c[arsn]_em_al_glow"] = ChrBlend.Read(File("GXFlver_ColDifSpcBumpEmiIblGlow_Bloody", ("g_BlendMode", 2), bloomScale)),
            ["c[arsn][cinder]_em_glow"] = ChrBlend.Read(File("C_ARSN_cinder_em", ("C_ARSN_cinder_em_snp_0_float_1", 2f), ("C_ARSN_cinder_em_snp_0_float_2", 1f), bloomScale)),
            ["c5160_c[arsn]_em_e_glow"] = ChrBlend.Read(File("C_ARSN_em", ("C_ARSN_em_snp_0_float_1", 8f), bloomScale)),
        };
        var ds3Angel = angel.Write();
        List<ChrMaterial> Angel(ChrGlow.Template template) => ChrModel.Convert(FLVER2.Read(ds3Angel), glowTemplateModel, 6250, 7155, plainMaterials: true, erNodes: false, glow: template, ds3Mtds: angelMtds);
        var angelMade = Angel(glowTemplate);
        int angelDark = ChrModel.GlowDark;
        var angelLit = Angel(glowTemplate with { Live = glowTemplate with { Matbin = "C[c4980]_Glow[Int]" } });
        float unit = Maps.MapUnlitLight.Scale(null);
        bool Look(ChrMaterial made, float strength, float bloom) => made.Emissive is not null && MathF.Abs(made.Glow.Strength * made.Glow.Unit - strength * unit) < 1e-4f && made.Glow.Bloom == bloom;
        Check($"glow: DS3's strength of each material is the glow map's ({string.Join(" ", angelMade.Concat(angelLit).Select(m => $"{m.Glow.Strength * m.Glow.Unit / unit:0.###}/{m.Glow.Bloom}/{m.BlendMode}"))}), only a Glow shader blooms, a see-through glow stays see-through; an ember one at 0 is on the shader a SpEffect can light, ready for DS3's number, and plain where Elden Ring has none",
            angelMade.Count == 4 && Look(angelMade[0], 0.15f, 0) && Look(angelMade[1], 0.045f, 0.5f) && angelMade[0].BlendMode == 0 && angelMade[1].BlendMode == 2
            && angelMade[2] is { Emissive: null, TemplateMatbin: ChrMaterial.PlainSource } && angelDark == 1 && Look(angelMade[3], 4, 0.5f)
            && ChrModel.GlowDark == 0 && Look(angelLit[2], 0, 0.5f) && angelLit[2] is { TemplateMatbin: "C[c4980]_Glow[Int]", Glow.Unit: var ready } && MathF.Abs(ready - unit) < 1e-4f
            && Look(angelLit[3], 4, 0.5f) && angelLit[3].TemplateMatbin == "C[c3570]_Body_Glow");
        var liveMatbin = new MATBIN { ShaderPath = @"N:\GR\data\Material\mtd\Chr\shader\C[AMSN]_Glow[Int].spx" };
        foreach (var (name, value) in new (string, object)[] { ("color_0", new[] { 1f, 1f, 1f, 1f, 2f }), ("color_1", new[] { 1f, 1f, 1f, 1f, 1f }), ("float_0", 0.5f), ("float_1", 1f) })
            liveMatbin.Params.Add(new MATBIN.Param { Name = "C_AMSN__Glow_Int__snp_0_" + name, Type = value is float ? MATBIN.ParamType.Float : MATBIN.ParamType.Float5, Value = value });
        Ds3Glow.Neutral(liveMatbin, new Ds3Glow.Look(3, 1, 0.25f));
        Check("glow: a strength a SpEffect can change stays DS3's number, and what the port adds is the glow colour's brightness, not the body colour's",
            ((float[])liveMatbin.Params[0].Value)[4] == 1 && ((float[])liveMatbin.Params[1].Value)[4] == 0.25f && (float)liveMatbin.Params[2].Value == 0 && (float)liveMatbin.Params[3].Value == 3);
        int named = glowMade[0].Apply(glowMatbin);
        Ds3Glow.Neutral(tinted, new Ds3Glow.Look(2, 1));
        Check("glow: the copy names DS3's colour and glow textures, clears the slots DS3 has nothing for, and its numbers are DS3's: white at brightness 1, strength 1 (no GX03), full bloom for a Glow MTD that was not read",
            named == 2 && glowMatbin.Samplers[3].Path.EndsWith(@"\c7071_weapon_e.tif") && glowMatbin.Samplers[0].Path.EndsWith(@"\c7071_weapon_a.tif") && glowMatbin.Samplers[1].Path == ""
            && ((float[])tinted.Params[0].Value).SequenceEqual([1f, 1f, 1f, 1f, 1f])
            && ((float[])glowMatbin.Params[2].Value).SequenceEqual([1f, 1f, 1f, 1f]) && (float)glowMatbin.Params[1].Value == unit);
        var noGlow = new FLVER2();
        noGlow.Header.Version = 0x20014;
        noGlow.Nodes.Add(new FLVER.Node { Name = "Master" });
        noGlow.GXLists.Add(new FLVER2.GXList());
        noGlow.Materials.Add(glowModel.Materials[0]);
        noGlow.Materials[0].MTD = @"N:\FDP\data\Material\mtd\character\C[ARSN]_em_Glow.mtd";
        noGlow.Materials[0].Textures =
        [
            new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\chr\c2230\tex\c2230_weapon_a.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
            new FLVER2.Texture("g_EmissiveTexture", @"N:\FDP\chr\c2230\tex\c2230_weapon_e.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0),
        ];
        var plainMade = ChrModel.Convert(noGlow, glowTemplateModel, 2230, 7071, plainMaterials: true, erNodes: false, glow: null);
        Check("glow: with no glowing material (none found) the material is plain as before",
            plainMade.Single() is { TemplateMatbin: ChrMaterial.PlainSource, Emissive: null } && noGlow.GXLists.Count == 1 && ChrModel.Glowing == 0);


        // DS3's encrypted sound files.
        var plain = new byte[0x40];
        "FSB5"u8.CopyTo(plain);
        BitConverter.GetBytes(3).CopyTo(plain, 8);
        plain[0x3F] = 0xA5;
        var key = "FDPrVuT4fAFvdHJYAgyMzRF4EcBAnKg"u8.ToArray();
        var encrypted = plain.Select((b, i) =>
        {
            int x = b ^ key[i % key.Length];
            x = ((x & 0xF0) >> 4) | ((x & 0x0F) << 4);
            x = ((x & 0xCC) >> 2) | ((x & 0x33) << 2);
            return (byte)(((x & 0xAA) >> 1) | ((x & 0x55) << 1));
        }).ToArray();
        Check("sound files: an encrypted DS3 FSB decrypts to the plain one, a plain one is not taken for encrypted",
            Fsb5.Decrypt(encrypted) is { } back && back.AsSpan().SequenceEqual(plain) && Fsb5.Decrypt(plain) is null);

        // How far away a character keeps its detail: DS3's distances on rows of their own, by DS3's size class.
        var erDetail = Param(("lv01_BorderDist", PARAMDEF.DefType.f32), ("lv12_BorderDist", PARAMDEF.DefType.f32), ("drawDist", PARAMDEF.DefType.f32), ("shadowDrawDist", PARAMDEF.DefType.f32));
        foreach (var (id, far, shadow) in new[] { (10, 100, 30), (11, 150, 60), (12, 250, 180), (13, 500, 220), (15, 2000, 300) })
            Add(erDetail, id, "", ("lv01_BorderDist", 20), ("lv12_BorderDist", 40), ("drawDist", far), ("shadowDrawDist", shadow));
        var ds3Detail = Param(("lv01_BorderDist", PARAMDEF.DefType.f32), ("lv12_BorderDist", PARAMDEF.DefType.f32), ("lv23_BorderDist", PARAMDEF.DefType.f32));
        foreach (var (id, near, middle, gone) in new[] { (12, 30, 50, 120), (19, 9998, 9999, 9999), (88, 40, 80, 1000) })
            Add(ds3Detail, id, "", ("lv01_BorderDist", near), ("lv12_BorderDist", middle), ("lv23_BorderDist", gone));
        ChrDetail.AddRows(erDetail, ds3Detail);
        ChrDetail.AddRows(erDetail, ds3Detail); // a second build
        var sized = Param(("defaultLodParamId", PARAMDEF.DefType.s8));
        PARAM.Row vordt = Add(sized, 1, "", ("defaultLodParamId", 12)), helper = Add(sized, 2, "", ("defaultLodParamId", -1)), onTemplate = Add(sized, 3, "", ("defaultLodParamId", 11));
        float Far(int id, string field) => (float)erDetail[id]![field].Value;
        Check("detail distances: a class DS3 doesn't set keeps the template's, Vordt's is DS3's large one (30 and 50 m, Elden Ring's shadow and draw distance)",
            !ChrDetail.Point(erDetail, helper, onTemplate) && (sbyte)onTemplate["defaultLodParamId"].Value == 11
            && ChrDetail.Point(erDetail, vordt, onTemplate) && (sbyte)onTemplate["defaultLodParamId"].Value == 93 && erDetail.Rows.Count == 8
            && Far(93, "lv01_BorderDist") == 30 && Far(93, "lv12_BorderDist") == 50 && Far(93, "drawDist") == 250 && Far(93, "shadowDrawDist") == 180);
        Check("detail distances: Midir never changes to a simpler model, a Judicator is drawn as far as DS3 draws it",
            Far(95, "lv01_BorderDist") == 9998 && Far(95, "drawDist") == 9999 && Far(97, "drawDist") == 1000);

        // How long a hit slides a character back: Elden Ring's row with DS3's values, whatever its number and the names' case.
        var erSlide = Param(("damage_S_ContTime", PARAMDEF.DefType.f32), ("damage_M_DecTime", PARAMDEF.DefType.f32));
        foreach (var (id, hold, brake) in new[] { (0, 0.06, 0.42), (1, 0.2, 0.99), (10, 0.3, 0.5), (21, 0.01, 0.69), (30, 0.01, 0.69), (300, 0.2, 0.59) })
            Add(erSlide, id, "", ("damage_S_ContTime", hold), ("damage_M_DecTime", brake));
        var ds3Slide = Param(("damage_S_ContTime", PARAMDEF.DefType.f32), ("damage_M_decTime", PARAMDEF.DefType.f32));
        foreach (var (id, hold, brake) in new[] { (0, 0.01, 0.69), (1, 0.2, 0.59), (10, 0.3, 0.5) })
            Add(ds3Slide, id, "", ("damage_S_ContTime", hold), ("damage_M_decTime", brake));
        var slides = ChrKnockback.Match(erSlide, ds3Slide);
        var slid = Param(("knockbackParamId", PARAMDEF.DefType.u8));
        PARAM.Row hollow = Add(slid, 1, "", ("knockbackParamId", 0)), player = Add(slid, 2, "", ("knockbackParamId", 1)), portedHollow = Add(slid, 3, "", ("knockbackParamId", 0));
        Check("knockback: DS3's generic row is Elden Ring's 21, the same number wins, one whose values Elden Ring has only past a byte or not at all has none",
            slides.Count == 2 && slides[0] == 21 && slides[10] == 10);
        Check("knockback: a character gets the row with DS3's values, one without such a row keeps its template's",
            ChrKnockback.Point(slides, hollow, portedHollow) && (byte)portedHollow["knockbackParamId"].Value == 21
            && !ChrKnockback.Point(slides, player, portedHollow) && (byte)portedHollow["knockbackParamId"].Value == 21
            && ChrKnockback.Report(erSlide, ds3Slide, slides).StartsWith("knockback:") && ChrKnockback.Report(null, ds3Slide, slides).StartsWith("FAIL"));
        return failures;
    }

    // The pictures of what scripts give and traps fire: found in both games' pairs of tables, taken from the common effect file.
    private static void CheckScriptedPictures(Action<string, bool> check)
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32;
        var effects = Param(("behaviorId", S32));
        Add(effects, 9800, "Spear of the Church - Holy Soulmass", ("behaviorId", 40000));
        Add(effects, 11922, "Vordt - Frost Breath", ("behaviorId", 1040));
        var bullets = Param([.. BulletPort.Ds3EffectFields.Concat(BulletPort.Ds3BulletFields).Append(BulletPort.Ds3AttackField).Select(f => (f, S32))]);
        var picture = BulletPort.Ds3EffectFields.First();
        Add(bullets, 40000, "", (picture, 530012), (BulletPort.Ds3BulletFields.First(), 40001));
        Add(bullets, 40001, "", (picture, 530013));
        Add(bullets, 2240260, "", (picture, 622400));
        Add(bullets, 15310, "Ballista Arrow", (picture, 612391));
        PARAM enemies = Param(("variationId", S32), ("refType", S32), ("refId", S32)), people = Param(("variationId", S32), ("refType", S32), ("refId", S32));
        Add(people, 40000, "", ("refType", 1), ("refId", 40000));
        Add(enemies, 1040, "", ("refType", 1), ("refId", 2240260));
        Add(enemies, 5310, "", ("refType", 1), ("refId", 15310));
        var refs = new Ds3EffectRefs(effects, null, bullets, null, enemies, Array.Empty<PARAM.Row>().ToLookup(_ => 0), null, people);
        var walks = new[] { refs, refs.Fresh() };
        foreach (var walk in walks)
        {
            walk.AddSpEffect(9800);
            walk.AddSpEffect(11922);
            walk.AddBehaviorRow(5310);
        }
        check("scripted effects: what an effect sets off is found in the enemies' table and in the people's, a trap's shot by its row",
            walks.All(w => w.Fxr.Order().SequenceEqual([530012, 530013, 612391, 622400]) && w.Bullets.Order().SequenceEqual([15310, 40000, 40001, 2240260])));

        var ported = new Dictionary<int, int> { [622400] = 800622400, [530012] = 800530012 };
        var common = new Dictionary<int, int> { [530012] = 900530012, [612391] = 900612391, [830000] = 900830000 };
        var note = ChrEffects.ScriptedPictures(ported, refs.Fxr.ToHashSet(), common);
        check("scripted effects: their pictures are the common effect file's, a character's own keeps what is only there, and one nobody converted is named",
            ported.Count == 3 && ported[530012] == 900530012 && ported[612391] == 900612391 && ported[622400] == 800622400
            && note.Contains("2 of the 4") && note.Contains("not seen: 530013 "));
    }
}
