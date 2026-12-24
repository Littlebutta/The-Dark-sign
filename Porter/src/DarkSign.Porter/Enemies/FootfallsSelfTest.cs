using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks of the ported footsteps and of the settings of a DS3 row Elden Ring has under another name.</summary>
internal static class FootfallsSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        const float frame = 1 / 30f, speed = 1.5f;
        // A walk of one stride a second, straight ahead (-Z): the foot stands for 18 frames, the body passing over it, then
        // swings to the front in 12. Phase 0 is the frame it comes down.
        const int stride = 30, stands = 18;
        static Footfalls.Step At(int f, int offset, float rise)
        {
            int phase = (f + offset) % stride;
            float body = -speed * f * frame, front = -speed * stands * frame / 2;
            float z = phase <= stands ? front + speed * phase * frame : -front + 2 * front * (phase - stands) / (stride - stands);
            float y = phase <= stands ? 0.01f : 0.01f + 0.12f * MathF.Sin(MathF.PI * (phase - stands) / (stride - stands));
            return new Footfalls.Step(new Vector3(0.1f, y, z), new Vector3(0.1f, y + rise * f, z + body), new Vector3(0, 0, -1));
        }

        static List<Footfalls.Step> Walk(int offset, int frames = stride, float rise = 0) => [.. Enumerable.Range(0, frames + 1).Select(f => At(f, offset, rise))];
        var falls = Footfalls.Plants(Walk(20), frame);
        check("footsteps: a walk gives one a stride and foot, on the frame the foot comes down",
            falls.Count == 1 && MathF.Abs(falls[0] - 11 * frame) < 1e-4f);
        check("footsteps: a foot already down as the animation starts steps where its next stride ends",
            Footfalls.Plants(Walk(5), frame) is [var later] && MathF.Abs(later - 26 * frame) < 1e-4f);
        check("footsteps: a foot that stands, or a body that leaves the floor, gives none",
            Footfalls.Plants([.. Enumerable.Repeat(new Footfalls.Step(new Vector3(0, 0.01f, 0.2f), new Vector3(0, 0.01f, 0.2f), Vector3.Zero), 60)], frame).Count == 0
            && Footfalls.Plants(Walk(20, stride, 0.01f), frame).Count == 0);
        check("footsteps: DS3 follows body points 400-409 and 420-429",
            Footfalls.IsFoot(400) && Footfalls.IsFoot(421) && !Footfalls.IsFoot(410) && !Footfalls.IsFoot(430));

        // On the ported move: Elden Ring's event, at DS3's time, in a group of its own; the template's own steps gone.
        var move = new TAE.Animation(2000, new TAE.Animation.AnimMiniHeader.Standard(), "a000_002000.hkt") { Events = [], EventGroups = [] };
        move.Events.Add(Footfalls.Event(0.5f, 420));
        var merged = ChrTae.Merge([], move, new Dictionary<int, int>(), new Dictionary<int, TAE.EventGroup>(), 1, 1, steps: [(0.2f, 400), (0.7f, 420)]);
        check("footsteps: a ported move has DS3's and none of the template's, as Elden Ring's event with number 0",
            merged.Count == 2 && merged.All(e => e.Type == Footfalls.EventType && e.Group is not null && e.GetParameterBytes(false).Length == 16)
            && merged.Select(e => (MathF.Round(e.StartTime, 3), BitConverter.ToInt32(e.GetParameterBytes(false), 0), BitConverter.ToInt32(e.GetParameterBytes(false), 4)))
                .SequenceEqual([(0.2f, 0, 400), (0.7f, 0, 420)]));

        static PARAMDEF Def(params (PARAMDEF.DefType Type, string Name)[] fields)
        {
            var def = new PARAMDEF { ParamType = "NPC_PARAM_ST", Fields = [] };
            foreach (var (type, name) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, type, name));
            return def;
        }
        const PARAMDEF.DefType u8 = PARAMDEF.DefType.u8, f32 = PARAMDEF.DefType.f32, s32 = PARAMDEF.DefType.s32;
        var ds3Def = Def((u8, "footStepId"), (u8, "isDemon"), (u8, "isWeakSaint"), (u8, "isWeakA"), (u8, "isWeakB"), (u8, "moveType"),
            (u8, "partsDamageType"), (f32, "weakPartsDamageRate"), (f32, "partsDamageRate1"), (f32, "gameSystemParamCorrection"));
        var erDef = Def((s32, "autoFootEffectSfxId"), (u8, "isWeakA"), (u8, "isWeakB"), (u8, "isWeakC"), (u8, "isWeakD"), (u8, "isWeakE"), (u8, "isWeakF"),
            (u8, "moveType"), (u8, "partsDamageType"), (f32, "weakPartsDamageRate"), (f32, "partsDamageRate1"), (f32, "toughnessRecoverCorrection"));
        PARAM.Row Port(params (string Field, object Value)[] own)
        {
            var ds3 = new PARAM.Row(128000, "ds3", ds3Def);
            foreach (var (field, value) in own)
                ds3[field]!.Value = value;
            var er = new PARAM.Row(1, "er dragon", erDef);
            foreach (var (field, value) in new (string, object)[] { ("autoFootEffectSfxId", 3), ("isWeakC", (byte)1), ("isWeakD", (byte)1), ("moveType", (byte)11),
                         ("partsDamageType", (byte)1), ("weakPartsDamageRate", 3f), ("partsDamageRate1", 0f), ("toughnessRecoverCorrection", 1f) })
                er[field]!.Value = value;
            ChrPort.CopyDs3Fields(ds3, er);
            ChrPort.ClearTemplateOnly(er);
            Footfalls.SetSize(ds3, er);
            return er;
        }
        static string Kinds(PARAM.Row r) => string.Concat("ABCDEF".Where(c => Convert.ToInt32(r["isWeak" + c]!.Value) == 1));
        var knight = Port(("footStepId", (byte)2), ("isWeakA", (byte)1), ("moveType", (byte)3), ("weakPartsDamageRate", 1.5f), ("partsDamageRate1", 1f), ("gameSystemParamCorrection", 0.4f));
        check("footsteps: the size is DS3's, in the column its effects have (none for a character without one)",
            (int)knight["autoFootEffectSfxId"]!.Value == FootEffects.Column(2) && (int)Port()["autoFootEffectSfxId"]!.Value == -1);
        check("NpcParam: movement type, body part rates and poise recovery are DS3's",
            (byte)knight["moveType"]!.Value == 3 && (byte)knight["partsDamageType"]!.Value == 0 && (float)knight["weakPartsDamageRate"]!.Value == 1.5f
            && (float)knight["partsDamageRate1"]!.Value == 1f && (float)knight["toughnessRecoverCorrection"]!.Value == 0.4f);
        check("NpcParam: DS3's demons, reanimated, hollows and Abyss creatures are kinds A, B, F and E, never the template's dragons",
            Kinds(Port(("isDemon", (byte)1))) == "A" && Kinds(Port(("isWeakSaint", (byte)1))) == "B" && Kinds(knight) == "F" && Kinds(Port(("isWeakB", (byte)1))) == "E");
    }
}
