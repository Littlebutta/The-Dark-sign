using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>Checks of DS3's marks on the ground (<see cref="GroundMarks"/>) on small params, pictures and moves made in memory.</summary>
internal static class GroundMarksSelfTest
{
    private static PARAM Param(params (string Name, PARAMDEF.DefType Type, int Bits)[] fields)
    {
        var def = new PARAMDEF();
        foreach (var (name, type, bits) in fields)
            def.Fields.Add(new PARAMDEF.Field(def, type, name) { BitSize = bits });
        var param = new PARAM { Rows = [] };
        param.ApplyParamdef(def);
        return param;
    }

    private static PARAM.Row Add(PARAM param, int id, params (string Field, object Value)[] values)
    {
        var row = new PARAM.Row(id, "", param.AppliedParamdef);
        foreach (var (field, value) in values)
            row[field].Value = Convert.ChangeType(value, row[field].Value.GetType());
        param.Rows.Add(row);
        return row;
    }

    public static void Run(Action<bool, string> check)
    {
        const PARAMDEF.DefType s32 = PARAMDEF.DefType.s32, f32 = PARAMDEF.DefType.f32, u8 = PARAMDEF.DefType.u8, s16 = PARAMDEF.DefType.s16;
        check(GroundMarks.IdFor(8010530) == 910530 && GroundMarks.IdFor(7000100) == 930100 && GroundMarks.IdFor(9000020) == 960020
              && GroundMarks.IdFor(1090000) is null && GroundMarks.IdFor(430700) is null && GroundMarks.IdFor(8100000) is null,
            "ground marks: DS3's rows get numbers under a million (all Elden Ring reads of a move's number), blood stays Elden Ring's");

        // The same bytes under other names and types: a pair of s16 that Elden Ring takes for one s32, and shifted bit names.
        var ds3 = Param(("tex", s32, 0), ("low", s16, 0), ("high", s16, 0), ("a", u8, 1), ("b", u8, 2), ("c", u8, 5), ("x", u8, 0), ("y", s16, 0), ("begin", f32, 0));
        var er = Param(("textureId", s32, 0), ("diffuseTextureId", s32, 0), ("useEmissive", u8, 3), ("rest", u8, 5), ("blendMode", u8, 0), ("pad", s16, 0),
            ("emissiveValueBegin", f32, 0), ("later", s32, 0));
        var from = Add(ds3, 8010530, ("tex", 5000000), ("low", 100), ("high", 1), ("a", 1), ("b", 2), ("c", 9), ("x", 7), ("y", -3), ("begin", 1.5f));
        Add(er, 100, ("later", 42));
        Add(er, 200, ("later", 42));
        var copied = new PARAM.Row(1, "", er.AppliedParamdef);
        copied["later"].Value = 5;
        GroundMarks.CopyByPlace(from, copied, 16);
        check(ParamDefaults.Int(copied, "textureId") == 5000000 && ParamDefaults.Int(copied, "diffuseTextureId") == 0x10064
              && ParamDefaults.Int(copied, "useEmissive") == 5 && ParamDefaults.Int(copied, "rest") == 9 && ParamDefaults.Int(copied, "blendMode") == 7
              && ParamDefaults.Int(copied, "pad") == -3 && (float)copied["emissiveValueBegin"].Value == 1.5f && ParamDefaults.Int(copied, "later") == 5,
            "ground marks: a row is copied by place, whatever the two games' fields are called, and no further than the shared bytes");

        // Pictures: DS3's own beside Elden Ring's; the same picture keeps its number.
        byte[] one = ModelPort.SolidDxt1(0x1234), two = ModelPort.SolidDxt1(0x4321);
        static TPF Pictures(params (string Name, byte[] Bytes)[] textures)
        {
            var tpf = new TPF();
            tpf.Textures.AddRange(textures.Select(t => new TPF.Texture(t.Name, 0, 0, t.Bytes, tpf.Platform)));
            return tpf;
        }
        var theirs = Pictures(("dp000100000_n", one), ("dp000110100_a", one));
        var ours = Pictures(("dp000100000_n", one), ("dp000110100_a", two), ("dp005000000_a", two), ("dp005000000_e", one), ("dp005000000_h", one), ("dp000000077_a", one));
        var moved = GroundMarks.AddPictures(theirs, ours, [100000, 110100, 5000000, 5000000, 999]);
        check(moved.Count == 2 && moved[110100] == 900110100 && moved[5000000] == 905000000
              && theirs.Textures.Select(t => t.Name).SequenceEqual(["dp000100000_n", "dp000110100_a", "dp900110100_a", "dp905000000_a", "dp905000000_e"])
              && theirs.Textures[1].Bytes.SequenceEqual(one) && theirs.Textures[2].Bytes.SequenceEqual(two),
            "ground marks: DS3's pictures come beside Elden Ring's under new numbers, the ones both games have stay");

        Add(ds3, 1090000, ("tex", 7));
        GroundMarks.AddRows(er, ds3, moved);
        var line = GroundMarks.AddRows(er, ds3, moved); // a second build
        var row = er[910530];
        check(er.Rows.Select(r => r.ID).SequenceEqual([100, 200, 910530]) && row is not null && ParamDefaults.Int(row, "textureId") == 905000000
              && ParamDefaults.Int(row, "later") == 42 && Math.Abs((float)row["emissiveValueBegin"].Value - 1.5f * MapUnlitLight.Scale(null)) < 1e-5f
              && line.Contains("1 of DS3's 2"),
            "ground marks: a row takes DS3's look, the moved pictures, Elden Ring's exposure and Elden Ring's usual rest, once");
        int before = er.Rows.Count;
        check(GroundMarks.AddRows(er, ds3, null).Contains("NOT PORTED") && er.Rows.Count == before, "ground marks: no row without its picture");

        // The moves.
        static byte[] Bytes(params int[] numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];
        var merged = ChrTae.Merge([new(0.5f, 0.6f, 137, 0, Bytes(8010530), false), new(0.7f, 0.8f, 138, 0, Bytes(8010560, 230), false), new(0.7f, 0.8f, 137, 0, Bytes(1090000), false)],
            new TAE.Animation(0, new TAE.Animation.AnimMiniHeader.Standard(), "a000_003000.hkt") { Events = [new(0.1f, 0.2f, 137, 0, Bytes(430700, 0, 0, 0), false)] },
            new Dictionary<int, int>(), new Dictionary<int, TAE.EventGroup>(), 1, 1);
        check(merged.Where(e => GroundMarks.IsMark(e.Type)).Select(e => (e.Type, BitConverter.ToInt32(e.GetParameterBytes(false), 0), BitConverter.ToInt32(e.GetParameterBytes(false), 4)))
                .SequenceEqual([(137, 910530, 0), (138, 910560, 230)]) && merged.All(e => !GroundMarks.IsMark(e.Type) || e.Group is not null),
            "ground marks: a move leaves DS3's marks on DS3's frames, at DS3's body point, and none of the Elden Ring template's");
    }
}
