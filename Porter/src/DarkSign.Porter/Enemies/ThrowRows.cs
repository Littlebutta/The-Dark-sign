using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Backstabs, ripostes and grabs for ported characters (ThrowParam). Both games find a throw by the attacker's and the
/// defender's character IDs (AtkChrId, DefChrId; 0 is the player) and the attack's ThrowTypeID: Elden Ring has
/// 1,597 rows of the player backstabbing or riposting a character (DefChrId = that character) and 189 of a character
/// grabbing the player; DS3 440 and 82 (both games' ThrowParam dumped 2026-11-23). A ported character has a new ID
/// (c7xxx) that no row named, so up to 1.0.58x the player could not backstab or riposte any ported DS3 enemy, and a
/// DS3 grab (Pus of Man, Iudex Gundyr's second phase, hollows, rats) found no row and did nothing.
/// <list type="bullet">
/// <item>Every row of the character's Elden Ring template, with the template's ID replaced by the new one: the
/// player's backstab and riposte work as on the template, with Elden Ring's player animations and the template's
/// reaction slots (which a ported character's animation binder fills with DS3's moves).</item>
/// <item>Every DS3 row of the DS3 character grabbing the player (AtkChrId = the DS3 character, DefChrId 0), for the
/// grab attacks the ported AtkParam rows name by DS3's ThrowTypeID, with the new ID as attacker, DS3's attack animation
/// and DS3's own moves for the player (<see cref="ThrowVictims"/>). The template's grabs of the player are left out:
/// they belong to its own attacks, which a ported character doesn't have.</item>
/// </list>
/// What the numbers of a grab mean, read in both programs (DS3 1.15.2, Elden Ring 2.7.2) and both games' rows:
/// <list type="bullet">
/// <item>The angle between the two (DiffAngMin, DiffAngMax) is 0 to 180 to either side in DS3 and -180 to 180 in Elden
/// Ring: up to 1.0.119x DS3's 0 to 180 let a grab connect only when the player stood on the enemy's one side, and
/// behind (90 to 180) only behind that side. DiffAngMyToDef is one number to either side in both.</item>
/// <item>The points the two are joined at: DS3 reads subAtkSorbDmyId and subDefSorbDmyId (its older AtkSorbDmyId and
/// DefSorbDmyId only in rows of an older version), Elden Ring atkSorbDmyId and defSorbDmyId. The attacker's is a dummy
/// poly of the ported model and stays; the player's is <see cref="PlayerPoint"/>.</item>
/// <item>throwType 8, a grab no attack names (ThrowTypeID 0), is 20 in Elden Ring; DS3's bit after isSkipSphereCast is
/// isEnableCorrectPos_forThrowAdjust, SelfEscCycleInt selfEscCycleCnt, performDmyId0 and 1 judgeRangeBasePosDmyId1 and 2.</item>
/// </list>
/// Rows go at <see cref="Base"/> + new character ID * 100 + n.
/// </summary>
public static class ThrowRows
{
    public const int Base = 950_000_000;

    public sealed record Result(int Copied, int Ds3Grabs, int Characters);

    /// <param name="ported">(template character ID, new character ID, DS3 character ID) of each fully ported character.</param>
    public static Result Port(PARAM er, PARAM? ds3, IEnumerable<(int Template, int New, int Ds3)> ported)
    {
        er.Rows.RemoveAll(r => r.ID >= Base && r.ID < Base + 10_000 * 100);
        var erRows = er.Rows.ToList();
        // What Elden Ring adds to a grab (how the player follows the hands) is written as in most of its own.
        var shapes = erRows.Where(r => Int(r, "AtkChrId") > 0 && Int(r, "DefChrId") == 0).GroupBy(r => Int(r, "throwTypeId") > 0)
            .ToDictionary(g => g.Key, g => g.GroupBy(r => string.Join(",", ErOnly.Select(f => Cell(r, f)?.Value))).MaxBy(k => k.Count())!.First());
        int copied = 0, grabs = 0, chars = 0;
        foreach (var (template, chr, ds3Chr) in ported.Distinct())
        {
            int n = 0;
            var added = new List<PARAM.Row>();
            PARAM.Row New(PARAM.Row from)
            {
                var row = new PARAM.Row(Base + chr * 100 + n++, from.Name ?? "", er.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                    row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
                return row;
            }
            var templateRows = erRows.Where(r => Int(r, "AtkChrId") == template && (ds3 is null || Int(r, "DefChrId") != 0) || Int(r, "DefChrId") == template).ToList();
            foreach (var source in templateRows)
            {
                if (n >= 100)
                    break;
                var row = New(source);
                if (Int(row, "AtkChrId") == template)
                    Set(row, "AtkChrId", chr);
                if (Int(row, "DefChrId") == template)
                    Set(row, "DefChrId", chr);
                row.Name = $"[DS3 port] {source.Name}";
                added.Add(row);
                copied++;
            }
            foreach (var source in ds3?.Rows.Where(r => Int(r, "AtkChrId") == ds3Chr && Int(r, "DefChrId") == 0) ?? [])
            {
                if (n >= 100 || !(shapes.TryGetValue(Int(source, "throwTypeId") > 0, out var shape) || shapes.TryGetValue(true, out shape)))
                    break;
                var row = New(shape);
                row.Name = $"[DS3] {source.Name}";
                foreach (var (to, from) in Fields)
                    if (Cell(source, from) is { Value: { } value and not byte[] })
                        Set(row, to, Convert.ToDouble(value));
                if (Cell(source, "DiffAngMin") is { Value: { } low } && Cell(source, "DiffAngMax") is { Value: { } high })
                {
                    var (min, max) = Angles(Convert.ToSingle(low), Convert.ToSingle(high));
                    Set(row, "DiffAngMin", min);
                    Set(row, "DiffAngMax", max);
                }
                Set(row, "AtkChrId", chr);
                Set(row, "DefChrId", 0);
                Set(row, "defAnimId", ThrowVictims.NewId(Int(source, "defAnimId")));
                Set(row, "throwType", Int(source, "throwType") is 8 ? 20 : Math.Max(0, Int(source, "throwType")));
                Set(row, "defSorbDmyId", PlayerPoint(Math.Max(0, Int(source, "subDefSorbDmyId"))));
                added.Add(row);
                grabs++;
            }
            if (added.Count > 0)
                chars++;
            er.Rows.AddRange(added);
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return new Result(copied, grabs, chars);
    }

    /// <summary>Elden Ring field, DS3 field: the ones both games read alike (see the class summary).</summary>
    private static readonly (string Er, string Ds3)[] Fields =
    [
        ("Dist", "Dist"), ("upperYRange", "UpperYrange"), ("lowerYRange", "LowerYrange"), ("diffAngMyToDef", "DiffAngMyToDef"), ("throwTypeId", "throwTypeId"),
        ("atkAnimId", "atkAnimId"), ("escHp", "escHp"), ("selfEscCycleTime", "selfEscCycleTime"), ("selfEscCycleCnt", "SelfEscCycleInt"), ("PadType", "PadType"),
        ("sphereCastRadiusRateTop", "SphereCastRadiusRateTop"), ("sphereCastRadiusRateLow", "SphereCastRadiusRateLow"), ("dmyHasChrDirType", "DmyHasChrDirType"),
        ("isTurnAtker", "isTurnAtker"), ("isSkipWepCate", "isSkipWepCate"), ("isSkipSphereCast", "isSkipSphereCast"), ("isEnableCorrectPos_forThrowAdjust", "Unk1"),
        ("atkSorbDmyId", "subAtkSorbDmyId"), ("judgeRangeBasePosDmyId1", "performDmyId0"), ("judgeRangeBasePosDmyId2", "performDmyId1"),
    ];

    private static readonly string[] ErOnly = ["throwFollowingType", "isEnableThrowFollowingFallAssist", "isEnableThrowFollowingFeedback", "adsrobModelPosInterpolationTime", "throwFollowingEndEasingTime", "AtkEnableState"];

    /// <summary>DS3's 0 to 180 to either side as Elden Ring's -180 to 180: 0 to 60 is -60 to 60, 90 to 180 (behind) wraps, 90 to -90.</summary>
    public static (float Min, float Max) Angles(float min, float max) => min <= 0 ? (-max, max) : (min, -min);

    /// <summary>
    /// The player's joining point for DS3's: a dummy poly of c0000.flver at the ground, 230, 231, 233 and 236 alike in
    /// both games. Elden Ring's has none or another for these, so the nearest that faces the same way: 239 the same
    /// place, 234 and 232 within 4 cm, 249 (c6020's) 12 cm to the side, 271 (c1210's) 21 cm nearer.
    /// </summary>
    public static int PlayerPoint(int ds3) => ds3 switch { 239 => 237, 234 => 430, 232 => 701, 249 => 238, 271 => 249, _ => ds3 };

    /// <summary>Offline checks on small params built in memory (part of enemy-selftest).</summary>
    public static void SelfTest(Action<string, bool> check)
    {
        static PARAM Param(params string[] names)
        {
            var def = new PARAMDEF();
            foreach (var name in names)
                def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, name));
            var param = new PARAM { Rows = [] };
            param.ApplyParamdef(def);
            return param;
        }
        static void Row(PARAM p, int id, int atk, int def, int type, int atkAnim, int defAnim)
        {
            var row = new PARAM.Row(id, "", p.AppliedParamdef);
            row["AtkChrId"].Value = atk; row["DefChrId"].Value = def; row["throwTypeId"].Value = type;
            row["atkAnimId"].Value = atkAnim; row["defAnimId"].Value = defAnim; row["Dist"].Value = 1;
            p.Rows.Add(row);
        }
        var er = Param("AtkChrId", "DefChrId", "Dist", "DiffAngMin", "DiffAngMax", "throwTypeId", "atkAnimId", "defAnimId", "throwType", "atkSorbDmyId", "defSorbDmyId", "throwFollowingType");
        Row(er, 10301000, 0, 3010, 20, 40090, 11010);    // the player backstabs the template
        Row(er, 10301001, 3010, 0, 300, 3300, 70120);    // the template grabs the player (type 300)
        Row(er, 10500000, 0, 5000, 20, 40090, 11010);    // another character's row
        var ds3 = Param("AtkChrId", "DefChrId", "Dist", "DiffAngMin", "DiffAngMax", "throwTypeId", "atkAnimId", "defAnimId", "ThrowType", "AtkSorbDmyId", "subAtkSorbDmyId", "subDefSorbDmyId");
        Row(ds3, 510900, 1090, 0, 4100, 4100, 70810);    // Pus of Man grabs the player (type 4100)
        Row(ds3, 510901, 1090, 0, 0, 4001, 70010);       // and once more, by no attack, from behind
        Row(ds3, 109000, 0, 1090, 0, 30400, 11000);      // the player backstabs it (DS3's row: not used)
        static void With(PARAM p, int id, params (string Name, int Value)[] cells)
        {
            foreach (var (name, value) in cells)
                p[id]![name].Value = value;
        }
        With(ds3, 510900, ("DiffAngMax", 60), ("AtkSorbDmyId", 246), ("subAtkSorbDmyId", 230), ("subDefSorbDmyId", 239));
        With(ds3, 510901, ("DiffAngMin", 90), ("DiffAngMax", 180), ("ThrowType", 8));
        var result = Port(er, ds3, [(3010, 7120, 1090)]);
        var mine = er.Rows.Where(r => r.ID >= Base).ToList();
        static bool Is(PARAM.Row row, params (string Name, int Value)[] cells) => cells.All(c => (int)row[c.Name].Value == c.Value);
        check("throws: the template's backstab row is copied under the new character ID, its own grab of the player is not",
            result.Copied == 1 && mine.Count == 3 && mine.Any(r => Is(r, ("DefChrId", 7120), ("AtkChrId", 0), ("defAnimId", 11010))));
        check("throws: DS3's grab comes along with its type, attack animation and joining points, to both sides of the enemy, with DS3's own moves for the player",
            result.Ds3Grabs == 2 && mine.Any(r => Is(r, ("AtkChrId", 7120), ("throwTypeId", 4100), ("atkAnimId", 4100), ("defAnimId", 72810), ("DiffAngMin", -60), ("DiffAngMax", 60),
                ("atkSorbDmyId", 230), ("defSorbDmyId", 237), ("throwType", 0))));
        check("throws: a grab from behind wraps, and one no attack names has Elden Ring's kind for it",
            mine.Any(r => Is(r, ("AtkChrId", 7120), ("throwTypeId", 0), ("DiffAngMin", 90), ("DiffAngMax", -90), ("throwType", 20), ("defAnimId", 72010))) && Angles(0, 180) == (-180, 180));
        // The build check: a grab whose number the player has no moves for is named.
        var a00 = new TAE { Format = TAE.TAEFormat.SDT, Flags = new byte[8], SkeletonName = "skeleton.hkt", SibName = "c0000.sib", Animations = [.. new[] { 72810, 72811, 72812, 72010, 72011 }.Select(id => new TAE.Animation(id, new TAE.Animation.AnimMiniHeader.Standard(), ""))] };
        var report = new ModValidate.Report();
        ModValidate.CheckGrabs(report, er, new BND4 { Files = [new BinderFile(Binder.FileFlags.Flag1, 5000000, "a00.tae", a00.Write())] });
        check("throws: the build check names the grab the player has no death pose for", report.ErrorLines.Count == 1 && report.ErrorLines[0].Contains("72010"));
        check("throws: other characters' rows are untouched and a rerun replaces ours", er.Rows.Count(r => r.ID < Base) == 3
            && Port(er, ds3, [(3010, 7120, 1090)]).Copied == 1 && er.Rows.Count(r => r.ID >= Base) == 3);
    }

    private static PARAM.Cell? Cell(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static int Int(PARAM.Row row, string name) =>
        Cell(row, name)?.Value is { } v and not byte[] ? Convert.ToInt32(v) : -1;

    private static void Set(PARAM.Row row, string name, double value)
    {
        if (Cell(row, name) is { Value: { } v } cell)
            try { cell.Value = Convert.ChangeType(value, v.GetType()); }
            catch (Exception e) when (e is InvalidCastException or OverflowException) { }
    }
}
