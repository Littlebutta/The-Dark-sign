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
/// <item>The player's critical hits on the character, from DS3's own rows of it (<see cref="Criticals"/>), with Elden
/// Ring's player animations. Up to PR #611 they were the template's rows, so 86 of the 157 ported characters took hits DS3
/// doesn't allow (Gundyr, Vordt and the Pus of Man could be backstabbed) or lacked ones it does. Of the template's rows only
/// those for an attack of its own (throwTypeId 20, Inescapable Frenzy) are copied, with its ID replaced by the new one.</item>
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
/// What the numbers of a critical hit mean (Elden Ring +0x485FD0, DS3 +0x5F8D10 and +0x5F9110): throwType names the state the
/// victim must be in, which its reaction puts on as a SpEffect with that throwCondition, and no other. 1 is a backstab: no such
/// state, or parried. DS3's 8 is the hit after a parry, a broken guard or a broken stance alike (SpEffect 30); Elden Ring has
/// 20 for the first two (SpEffect 30), 25 for the broken stance (36, see <see cref="ScriptMarks.Window"/>), 24 for a victim
/// asleep (33) and 23 for one taken by stealth, for each of which it needs a row. DS3's 11, 12 and 15 are the same hits again
/// for a player with SpEffect 36. 10 is the plunge in both (<see cref="Plunge"/>).
/// Rows go at <see cref="Base"/> + new character ID * 100 + n.
/// </summary>
public static class ThrowRows
{
    public const int Base = 950_000_000;

    /// <param name="Criticals">the player's critical hits by DS3's rows; Unhurt: characters DS3 has none for.</param>
    public sealed record Result(int Copied, int Ds3Grabs, int Characters, int Criticals = 0, int Unhurt = 0);

    /// <summary>
    /// The player's critical hits on a DS3 character as Elden Ring's rows: the row of its own each is shaped after (throwType, player's
    /// move), the throwType it gets and the DS3 row. DS3's one hit on a parried or broken enemy (type 8) is one row for each state Elden
    /// Ring tells apart; from behind, a broken enemy takes DS3's backstab. A big enemy is hit at a point of its body
    /// (DS3's 30410 and 30420, into the head): the player's move for that is 31750.
    /// </summary>
    private static IEnumerable<(int ShapeType, int ShapeAnim, int Type, PARAM.Row Ds3)> Criticals(IEnumerable<PARAM.Row> ds3)
    {
        foreach (var row in ds3)
        {
            if (Int(row, "throwType") == 1)
                foreach (int type in new[] { 1, Broken, Asleep })
                    yield return (type == 1 ? 1 : Broken, 31710, type, row);
            if (Int(row, "throwType") == 8)
                foreach (int type in new[] { Parried, Broken, Asleep })
                    yield return (type == Asleep ? Broken : type, AtPoint(row) ? 31750 : 31700, type, row);
            if (Int(row, "throwType") == Plunge)
                yield return (Plunge, 31760, Plunge, row);
        }
    }

    /// <summary>
    /// The plunging attack's critical hit, which DS3 has for the Ancient Wyvern (the hit that kills it: its reaction 11000 drains its
    /// health, SpEffect 11012 and 11013) and the Harald knights, Elden Ring for the Flame Chariots (15446000, the player's 31760).
    /// DS3's follows when a falling attack has hit (its AtkParam rows name ThrowTypeID 1), so its range only says how far off a hit still
    /// counts, 10 m for "anywhere". Elden Ring's has no hit before it: a jump attack puts SpEffect 32 on, which the type asks for, and the
    /// range alone starts it. So the victim's point may not be higher above the player than Elden Ring has it (a jump
    /// attack from the ground beside a wyvern is no plunge), and where DS3 says "anywhere" Elden Ring's own range stands.
    /// </summary>
    private const int Plunge = 10;
    private const float Anywhere = 10;

    private const int Parried = 20, Asleep = 24, Broken = 25;

    /// <summary>Whether DS3 joins the player to a point of the victim's body (a big enemy's head) and not to where it stands.</summary>
    private static bool AtPoint(PARAM.Row ds3) => Int(ds3, "subDefSorbDmyId") > 0;

    /// <summary>The distance within which nearly every person can be hit, DS3's; what a row has more or less, the ported one has too.</summary>
    private const float UsualDist = 1.5f;

    /// <param name="ported">(template character ID, new character ID, DS3 character ID) of each fully ported character.</param>
    public static Result Port(PARAM er, PARAM ds3, IEnumerable<(int Template, int New, int Ds3)> ported)
    {
        er.Rows.RemoveAll(r => r.ID >= Base && r.ID < Base + 10_000 * 100);
        var erRows = er.Rows.ToList();
        // What Elden Ring adds to a grab (how the player follows the hands) is written as in most of its own.
        var shapes = erRows.Where(r => Int(r, "AtkChrId") > 0 && Int(r, "DefChrId") == 0).GroupBy(r => Int(r, "throwTypeId") > 0)
            .ToDictionary(g => g.Key, g => g.GroupBy(r => string.Join(",", ErOnly.Select(f => Cell(r, f)?.Value))).MaxBy(k => k.Count())!.First());
        // ... and to a critical hit, as in most of its own of that kind.
        string[] own = ["DefChrId", "defAnimId", "Dist"];
        var criticals = erRows.Where(r => Int(r, "AtkChrId") == 0 && Int(r, "DefChrId") > 0 && Int(r, "throwTypeId") == 0)
            .GroupBy(r => (Int(r, "throwType"), Int(r, "atkAnimId")))
            .ToDictionary(g => g.Key, g => g.GroupBy(r => string.Join(",", r.Cells.Where(c => c.Value is not byte[] && !own.Contains(c.Def.InternalName)).Select(c => c.Value)))
                .MaxBy(k => k.Count())!.GroupBy(r => Cell(r, "Dist")?.Value).MaxBy(k => k.Count())!.First());
        int copied = 0, grabs = 0, chars = 0, hits = 0, unhurt = 0;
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
            var templateRows = erRows.Where(r => Int(r, "AtkChrId") == template && Int(r, "DefChrId") != 0
                || Int(r, "DefChrId") == template && (Int(r, "AtkChrId") != 0 || Int(r, "throwTypeId") != 0)).ToList();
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
            int before = added.Count;
            foreach (var (shapeType, shapeAnim, type, source) in Criticals(ds3.Rows.Where(r => Int(r, "AtkChrId") == 0 && Int(r, "DefChrId") == ds3Chr && (Int(r, "throwTypeId") == 0 || Int(r, "throwType") == Plunge))))
            {
                if (n >= 100 || !criticals.TryGetValue((shapeType, shapeAnim), out var shape))
                    continue;
                foreach (var (min, max) in AtPoint(source) ? Sides(Float(source, "DiffAngMin"), Float(source, "DiffAngMax")) : [(Float(shape, "DiffAngMin"), Float(shape, "DiffAngMax"))])
                {
                    var row = New(shape);
                    row.Name = $"[DS3] {source.Name}";
                    if (AtPoint(source))
                        foreach (var (to, from) in PointFields)
                            Set(row, to, Float(source, from));
                    else
                        Set(row, "Dist", Math.Round(Float(shape, "Dist") + Float(source, "Dist") - UsualDist, 2));
                    if (type == Plunge)
                    {
                        Set(row, "upperYRange", Math.Min(Float(shape, "upperYRange"), Float(source, "UpperYrange")));
                        if (Float(source, "Dist") >= Anywhere)
                            foreach (var field in new[] { "Dist", "lowerYRange" })
                                Set(row, field, Float(shape, field));
                    }
                    Set(row, "DiffAngMin", min);
                    Set(row, "DiffAngMax", max);
                    Set(row, "DefChrId", chr);
                    Set(row, "defAnimId", Int(source, "defAnimId"));
                    Set(row, "throwType", type);
                    added.Add(row);
                    hits++;
                }
            }
            if (added.Count == before)
                unhurt++;
            foreach (var source in ds3.Rows.Where(r => Int(r, "AtkChrId") == ds3Chr && Int(r, "DefChrId") == 0))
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
        return new Result(copied, grabs, chars, hits, unhurt);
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

    /// <summary>The same for a critical hit at a point of a big enemy: where it is, from how far and which side.</summary>
    private static readonly (string Er, string Ds3)[] PointFields =
    [
        ("Dist", "Dist"), ("upperYRange", "UpperYrange"), ("lowerYRange", "LowerYrange"), ("diffAngMyToDef", "DiffAngMyToDef"),
        ("dmyHasChrDirType", "DmyHasChrDirType"), ("isSkipSphereCast", "isSkipSphereCast"),
        ("defSorbDmyId", "subDefSorbDmyId"), ("judgeRangeBasePosDmyId1", "performDmyId0"), ("judgeRangeBasePosDmyId2", "performDmyId1"),
    ];

    private static readonly string[] ErOnly = ["throwFollowingType", "isEnableThrowFollowingFallAssist", "isEnableThrowFollowingFeedback", "adsrobModelPosInterpolationTime", "throwFollowingEndEasingTime", "AtkEnableState"];

    /// <summary>DS3's 0 to 180 to either side as Elden Ring's -180 to 180: 0 to 60 is -60 to 60, 90 to 180 (behind) wraps, 90 to -90.</summary>
    public static (float Min, float Max) Angles(float min, float max) => min <= 0 ? (-max, max) : (min, -min);

    /// <summary>The same for a range that ends short of the back: one to each side, 60 to 90 (Midir's second point) is also -90 to -60.</summary>
    private static (float Min, float Max)[] Sides(float min, float max) => min > 0 && max < 180 ? [(min, max), (-max, -min)] : [Angles(min, max)];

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
        var er = Param("AtkChrId", "DefChrId", "Dist", "upperYRange", "lowerYRange", "DiffAngMin", "DiffAngMax", "throwTypeId", "atkAnimId", "defAnimId", "throwType", "atkSorbDmyId", "defSorbDmyId", "throwFollowingType", "judgeRangeBasePosDmyId2");
        Row(er, 10301000, 0, 3010, 20, 40090, 11010);    // the player's Inescapable Frenzy on the template
        Row(er, 10301001, 3010, 0, 300, 3300, 70120);    // the template grabs the player (type 300)
        Row(er, 10500000, 0, 5000, 20, 40090, 11010);    // another character's row
        var ds3 = Param("AtkChrId", "DefChrId", "Dist", "UpperYrange", "LowerYrange", "DiffAngMin", "DiffAngMax", "throwTypeId", "atkAnimId", "defAnimId", "ThrowType", "AtkSorbDmyId", "subAtkSorbDmyId", "subDefSorbDmyId", "performDmyId1");
        Row(ds3, 510900, 1090, 0, 4100, 4100, 70810);    // Pus of Man grabs the player (type 4100)
        Row(ds3, 510901, 1090, 0, 0, 4001, 70010);       // and once more, by no attack, from behind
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
        check("throws: the template's Inescapable Frenzy row is copied under the new character ID, its own grab of the player is not",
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
        // Critical hits: the templates' (a backstab, a riposte and the hits after a broken stance of the template 3010, a giant's of 5000)
        // are only what DS3's are shaped after.
        var kinds = new[] { (3010, 1, 31710, 11000), (3010, 20, 31700, 11010), (3010, 25, 31700, 11060), (3010, 25, 31710, 11070), (5000, 20, 31750, 11010), (5000, 25, 31750, 11060) };
        foreach (var ((victim, type, move, reaction), i) in kinds.Select((k, i) => (k, i)))
        {
            Row(er, 12000000 + i, 0, victim, 0, move, reaction);
            With(er, 12000000 + i, ("throwType", type), ("DiffAngMin", move == 31710 ? -90 : 90), ("DiffAngMax", move == 31710 ? 90 : -90), ("throwFollowingType", move == 31750 ? 0 : 1), ("judgeRangeBasePosDmyId2", -1));
        }
        void Hit(int id, int victim, int type, int move, int reaction, int min, int max, int point, int from)
        {
            Row(ds3, id, 0, victim, 0, move, reaction);
            With(ds3, id, ("ThrowType", type), ("DiffAngMin", min), ("DiffAngMax", max), ("subDefSorbDmyId", point), ("performDmyId1", from), ("Dist", point > 0 ? 3 : 1));
        }
        Hit(110000, 1100, 1, 30400, 11000, 0, 110, 0, -1);      // a hollow: from behind,
        Hit(110001, 1100, 8, 30201, 11010, 90, 180, 0, -1);     // parried or broken,
        Hit(110002, 1100, 11, 30402, 11000, 0, 110, 0, -1);     // and the same for a player with DS3's effect 36
        Hit(511000, 5110, 8, 30410, 11010, 70, 180, 232, 235);  // Gundyr: into the head only
        Hit(621000, 6210, 8, 30420, 11000, 60, 90, 231, 231);   // Midir's second point, to either side
        Row(er, 12000008, 0, 4460, 0, 31760, 11040);            // the plunge onto a Flame Chariot
        With(er, 12000008, ("throwType", 10), ("Dist", 3), ("upperYRange", 1), ("lowerYRange", 4), ("DiffAngMin", -180), ("DiffAngMax", 180), ("defSorbDmyId", 231), ("judgeRangeBasePosDmyId2", 241));
        foreach (var (id, victim, move, far, high, from) in new[] { (731410, 3141, 30860, 5, 3, 7), (763200, 6320, 30870, 10, 10, 260) }) // ... a wyvern and a Harald knight
        {
            Row(ds3, id, 0, victim, 1, move, 11000);
            With(ds3, id, ("ThrowType", 10), ("Dist", far), ("UpperYrange", high), ("LowerYrange", high), ("DiffAngMax", 180), ("subDefSorbDmyId", 235), ("performDmyId1", from));
        }
        Row(ds3, 763201, 0, 6320, 100, 30870, 11000);           // an attack of its own (another ThrowTypeID)
        var hits = Port(er, ds3, [(3010, 7120, 1090), (3010, 7001, 1100), (3010, 7002, 5110), (3010, 7003, 6210), (5000, 7004, 6320), (5000, 7005, 3141)]);
        List<PARAM.Row> On(int chr) => [.. er.Rows.Where(r => r.ID >= Base && (int)r["DefChrId"].Value == chr && (int)r["throwTypeId"].Value == 0)];
        check("throws: an enemy without DS3 critical hits has none, whatever its template allows", On(7120).Count == 0 && hits.Unhurt == 1);
        check("throws: the plunge onto a wyvern is Elden Ring's (31760), at DS3's point and range but never from below",
            On(7005).Count == 1 && Is(On(7005)[0], ("throwType", 10), ("atkAnimId", 31760), ("defAnimId", 11000), ("defSorbDmyId", 235), ("judgeRangeBasePosDmyId2", 7),
                ("Dist", 5), ("upperYRange", 1), ("lowerYRange", 3), ("DiffAngMin", -180), ("DiffAngMax", 180)));
        check("throws: ... and where DS3 lets a falling hit count anywhere, Elden Ring's own range starts it",
            On(7004).Count == 1 && Is(On(7004)[0], ("throwType", 10), ("defSorbDmyId", 235), ("judgeRangeBasePosDmyId2", 260), ("Dist", 3), ("upperYRange", 1), ("lowerYRange", 4)));
        check("throws: a hollow is backstabbed, and hit in front when parried, broken or asleep and from behind when broken or asleep, with DS3's reactions",
            On(7001).Count == 6 && On(7001).All(r => (int)r["throwFollowingType"].Value == 1 && (int)r["defAnimId"].Value == ((int)r["atkAnimId"].Value == 31710 ? 11000 : 11010))
            && On(7001).Select(r => ((int)r["throwType"].Value, (int)r["atkAnimId"].Value)).Order().SequenceEqual([(1, 31710), (20, 31700), (24, 31700), (24, 31710), (25, 31700), (25, 31710)]));
        check("throws: Gundyr is only hit into the head, where and from how far DS3 has it",
            On(7002).Count == 3 && On(7002).All(r => Is(r, ("atkAnimId", 31750), ("defAnimId", 11010), ("defSorbDmyId", 232), ("judgeRangeBasePosDmyId2", 235), ("Dist", 3), ("DiffAngMin", 70), ("DiffAngMax", -70)))
            && On(7002).Select(r => (int)r["throwType"].Value).Order().SequenceEqual([20, 24, 25]));
        check("throws: a point DS3 has to either side has a row for each", On(7003).Count == 6 && On(7003).Count(r => Is(r, ("DiffAngMin", -90), ("DiffAngMax", -60))) == 3 && hits.Criticals == 17);
        er.Rows.RemoveAll(r => r.ID is >= 12000000 and < 12000010);
        check("throws: other characters' rows are untouched and a rerun replaces ours", er.Rows.Count(r => r.ID < Base) == 3
            && Port(er, ds3, [(3010, 7120, 1090)]).Copied == 1 && er.Rows.Count(r => r.ID >= Base) == 3);
    }

    private static PARAM.Cell? Cell(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static int Int(PARAM.Row row, string name) =>
        Cell(row, name)?.Value is { } v and not byte[] ? Convert.ToInt32(v) : -1;

    private static float Float(PARAM.Row row, string name) =>
        Cell(row, name)?.Value is { } v and not byte[] ? Convert.ToSingle(v) : 0;

    private static void Set(PARAM.Row row, string name, double value)
    {
        if (Cell(row, name) is { Value: { } v } cell)
            try { cell.Value = Convert.ChangeType(value, v.GetType()); }
            catch (Exception e) when (e is InvalidCastException or OverflowException) { }
    }
}
