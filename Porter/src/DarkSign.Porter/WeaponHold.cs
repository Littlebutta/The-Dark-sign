using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The hold turn for ported shields (fx20, 2026-11-12 17:17 playtest: "shields still don't look right when held in the
/// defensive position"). A weapon model sits on a dummy poly of the player model, in that dummy's frame (forward and
/// up). DS3 hangs a shield in the left hand on dummy 23 on L_Weapon, up +Z; Elden Ring's shield rows hang it on dummy
/// 98 (row 47) or 23 (row 49) on L_Shield, whose up lies in the XY plane: the two frames differ by about 90° about
/// forward. Elden Ring's shields are built for its frame (long along Y, thin along Z: 2208 X0.60 Y1.24 Z0.13), the
/// ported ones for DS3's (Havel's X1.25 Y0.76, Knight Shield X0.82 Y0.51), so every ported shield was held turned 90°
/// about its face. The guard pose is Elden Ring's own animation (the guard states play a000_0190xx), which shows it
/// most. Each ported shield is turned by DS3's dummy frame times the inverse of Elden Ring's (both at the player
/// model's bind pose), so it sits on Elden Ring's dummy as it sat on DS3's.
/// </summary>
public static class WeaponHold
{
    /// <summary>Turns under this many degrees are left alone.</summary>
    public const float MinDegrees = 5f;

    public readonly record struct Frame(string Bone, Vector3 Forward, Vector3 Up);

    /// <summary>Each dummy poly of c0000 in model space at the bind pose. The FLVER stores a dummy's forward and up in
    /// model space already: putting them through the bone's world matrix again (bbbf969) turned DS3's dummy 23 "up" onto
    /// its forward, and the ported shields ended 61-68° off DS3's hold (fx20 part 2). As stored, vanilla Elden Ring's
    /// 2208 on dummy 98 and 0503 on dummy 23 sit within 7-13° of DS3's Havel's / Knight Shield on DS3's dummy 23.</summary>
    public static Dictionary<int, Frame> PlayerFrames(GameArchives game)
    {
        var result = new Dictionary<int, Frame>();
        const string path = "/chr/c0000.chrbnd.dcx";
        if (!game.Contains(path))
            return result;
        var file = BND4.Read(game.Read(path)).Files.FirstOrDefault(f => FLVER2.Is(f.Bytes));
        if (file is null)
            return result;
        var flver = FLVER2.Read(file.Bytes);
        foreach (var d in flver.Dummies)
        {
            int bone = d.AttachBoneIndex >= 0 ? d.AttachBoneIndex : d.ParentBoneIndex;
            if (bone < 0 || bone >= flver.Nodes.Count)
                continue;
            result.TryAdd(d.ReferenceID, new Frame(flver.Nodes[bone].Name, d.Forward, d.Upward));
        }
        return result;
    }

    /// <summary>
    /// The rotation a dummy frame puts a model through (row vectors: model point times this = world). Model X goes to
    /// up x forward, model Y to up, model Z to forward (the convention the fx20 hold check was validated with: vanilla
    /// shields on Elden Ring's dummies and DS3's on DS3's agree within 7-13°; not Matrix4x4.CreateWorld, which sends
    /// model Z to -forward).
    /// </summary>
    public static Matrix4x4? Rotation(Frame f)
    {
        if (f.Forward.LengthSquared() < 1e-8f || f.Up.LengthSquared() < 1e-8f)
            return null;
        var forward = Vector3.Normalize(f.Forward);
        var right = Vector3.Cross(f.Up, forward);
        if (right.LengthSquared() < 1e-8f)
            return null;
        right = Vector3.Normalize(right);
        var up = Vector3.Cross(forward, right);
        return new Matrix4x4(
            right.X, right.Y, right.Z, 0,
            up.X, up.Y, up.Z, 0,
            forward.X, forward.Y, forward.Z, 0,
            0, 0, 0, 1);
    }

    /// <summary>The turn that puts a model held on DS3's dummy frame onto Elden Ring's: DS3's frame times the inverse of Elden Ring's.</summary>
    public static Matrix4x4? Turn(Frame ds3, Frame er)
    {
        if (Rotation(ds3) is not { } d || Rotation(er) is not { } e)
            return null;
        return d * Matrix4x4.Transpose(e); // a rotation's inverse is its transpose
    }

    public static float Degrees(Matrix4x4 m)
    {
        var q = Quaternion.CreateFromRotationMatrix(m);
        return 2f * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0f, 1f)) * 180f / MathF.PI;
    }

    /// <summary>
    /// The turn per ported shield (by plan), from the left-hand slot: DS3's OneHandDamipolyId1 against the template's
    /// absorb row left_0. Only weapons Elden Ring hangs on a shield bone are turned.
    /// </summary>
    /// <summary>A shield's hold: the turn per model (part 0-3; parts not listed take part 0's), and whether its shape is
    /// then laid on the template's (only when it hangs on the template's own dummy, where the template is held).</summary>
    public sealed record Hold(IReadOnlyDictionary<int, Matrix4x4> PartTurns, bool MatchShape)
    {
        public Matrix4x4 TurnFor(int part) =>
            PartTurns.TryGetValue(part, out var t) ? t : PartTurns.TryGetValue(0, out var t0) ? t0 : Matrix4x4.Identity;
    }

    public static Dictionary<WeaponPlan, Hold> Plan(GameArchives er, GameArchives ds3, ParamStore erParams, ParamStore ds3Params, IReadOnlyList<WeaponPlan> plans)
    {
        var result = new Dictionary<WeaponPlan, Hold>();
        var erWeapons = erParams.Get("EquipParamWeapon");
        var ds3Weapons = ds3Params.Get("EquipParamWeapon");
        var erAbsorp = erParams.Get("WepAbsorpPosParam");
        var ds3Absorp = ds3Params.Get("WepAbsorpPosParam") ?? ds3Params.Get("WEP_ABSORP_POS_PARAM_ST");
        if (erWeapons is null || ds3Weapons is null || erAbsorp is null || ds3Absorp is null)
        {
            Console.WriteLine("models: shield hold turn skipped (a param is missing)");
            return result;
        }
        var erFrames = PlayerFrames(er);
        var ds3Frames = PlayerFrames(ds3);
        if (erFrames.Count == 0 || ds3Frames.Count == 0)
        {
            Console.WriteLine("models: shield hold turn skipped (c0000 dummy polys unreadable)");
            return result;
        }
        var byPair = new Dictionary<(int, int), List<string>>();
        // Every ported weapon Elden Ring hangs on a shield bone is a shield (the entry marks it for ShieldShape, even when
        // its turn is nothing). Single-model shields DS3 hangs on the body start from the turn of DS3's usual hand-held
        // shield dummy, and ShieldShape lays them on their template from there; shields with several models keep DS3's
        // positions (below).
        var shields = new List<(WeaponPlan Plan, int Ds3Dummy, int ErDummy, bool Hand)>();
        foreach (var plan in plans.Where(p => p.Status == "port" && p.TemplateId is not null))
        {
            if (ds3Weapons[plan.Ds3Id] is not { } ds3Row || erWeapons[plan.TemplateId!.Value] is not { } template)
                continue;
            var ds3AbsorpRow = ds3Absorp[Convert.ToInt32(ds3Row["wepAbsorpPosId"]!.Value)];
            var erAbsorpRow = erAbsorp[Convert.ToInt32(template["absorpParamId"]!.Value)];
            if (ds3AbsorpRow?["OneHandDamipolyId1"] is not { } ds3Cell || erAbsorpRow?["left_0"] is not { } erCell)
                continue;
            int ds3Dummy = Convert.ToInt32(ds3Cell.Value), erDummy = Convert.ToInt32(erCell.Value);
            if (!erFrames.TryGetValue(erDummy, out var to) || !to.Bone.Contains("Shield", StringComparison.OrdinalIgnoreCase))
                continue;
            shields.Add((plan, ds3Dummy, erDummy, ds3Frames.TryGetValue(ds3Dummy, out var from) && HandBone(from.Bone)));
        }
        int? usualHand = shields.Where(s => s.Hand).GroupBy(s => s.Ds3Dummy).OrderByDescending(g => g.Count()).Select(g => (int?)g.Key).FirstOrDefault();
        // A shield whose DS3 part holds several models gets a row of its own from AbsorpPort, with each model on the
        // Elden Ring dummy matched to its DS3 one (the Giant Door Shield: model 0 on dummy 33 on the body), not on the
        // template's hand dummy. Up to 1.0.4xx (#186) it was turned for the hand dummy anyway and laid on the hand-held
        // template's shape: turned about 96° on the body, so the door faced backwards and swung to the other side
        // ("flipped 180 degrees and in the wrong hands", 2026-11-13). Each model is now turned from its DS3 dummy's frame
        // onto the frame of the dummy it really sits on, and its shape is left alone.
        var placement = AbsorpPort.Ds3Placement(ds3, er, 2);
        var body = new List<string>();
        var split = new List<string>();
        foreach (var (plan, ds3Dummy, erDummy, hand) in shields)
        {
            int models = placement is null ? 0 : AbsorpPort.ModelCount(ds3, Convert.ToInt32(ds3Weapons[plan.Ds3Id]!["equipModelId"]!.Value));
            if (placement is not null && models >= 2)
            {
                var ds3Row = ds3Absorp[Convert.ToInt32(ds3Weapons[plan.Ds3Id]!["wepAbsorpPosId"]!.Value)]!;
                var templateRow = erAbsorp[Convert.ToInt32(erWeapons[plan.TemplateId!.Value]!["absorpParamId"]!.Value)]!;
                var turns = new Dictionary<int, Matrix4x4>();
                var parts = new List<string>();
                for (int k = 0; k < Math.Min(models, 4); k++)
                {
                    // The model is turned for the hand it is held in, not for its left-hand slot: a shield in the left
                    // hand puts the Giant Door Shield's model 0 (the right door) on the back (DS3 dummy 33), and two-handing
                    // or the art (Lockout) brings it to the right hand (dummy 22). Turned for the back, it sat 160° off in the
                    // right hand ("one of the doors isn't oriented right", 2026-11-29). The slots on the body are then
                    // matched to this turn by AbsorpPort (FitToTurn).
                    var (d, slot) = HandSlot(ds3Row, k, ds3Frames);
                    // AbsorpPort leaves a slot it can't match at the template's value.
                    int e = d > 0 && placement.TryGetValue(d, out var m) ? m
                        : templateRow[slot] is { } tc ? Convert.ToInt32(tc.Value) : -1;
                    var turn = d > 0 && ds3Frames.TryGetValue(d, out var from) && erFrames.TryGetValue(e, out var onto)
                               && Turn(from, onto) is { } t && Degrees(t) >= MinDegrees ? t : Matrix4x4.Identity;
                    turns[k] = turn;
                    parts.Add($"model {k}: DS3 {d}{(ds3Frames.TryGetValue(d, out var f) ? " on " + f.Bone : "")} -> {e}{(erFrames.TryGetValue(e, out var g) ? " on " + g.Bone : "")} {Degrees(turn):0}°");
                }
                result[plan] = new Hold(turns, MatchShape: false);
                split.Add($"{plan.Name} ({string.Join(", ", parts)})");
                continue;
            }
            int from0 = hand ? ds3Dummy : usualHand ?? ds3Dummy;
            if (!hand)
                body.Add($"{plan.Name} (DS3 dummy {ds3Dummy}{(ds3Frames.TryGetValue(ds3Dummy, out var bf) ? " on " + bf.Bone : "")})");
            var handTurn = ds3Frames.TryGetValue(from0, out var fromFrame) && Turn(fromFrame, erFrames[erDummy]) is { } ht && Degrees(ht) >= MinDegrees
                ? ht : Matrix4x4.Identity;
            result[plan] = new Hold(new Dictionary<int, Matrix4x4> { [0] = handTurn }, MatchShape: true);
            if (handTurn.IsIdentity)
                continue;
            if (!byPair.TryGetValue((from0, erDummy), out var names))
                byPair[(from0, erDummy)] = names = [];
            names.Add(plan.Name);
        }
        foreach (var ((d, e), names) in byPair)
        {
            var turn = Turn(ds3Frames[d], erFrames[e])!.Value;
            Console.WriteLine($"models: shield hold: DS3 dummy {d} on {ds3Frames[d].Bone} (up {Fmt(ds3Frames[d].Up)}) -> Elden Ring dummy {e} on {erFrames[e].Bone} " +
                              $"(up {Fmt(erFrames[e].Up)}): turned {Degrees(turn):0}° for {names.Count} weapons ({string.Join(", ", names.Take(6))}{(names.Count > 6 ? ", ..." : "")})");
        }
        if (body.Count > 0)
            Console.WriteLine($"models: shield hold: {body.Count} single-model shields DS3 hangs on the body start from DS3's hand-held shield dummy {usualHand?.ToString() ?? "(none)"}: {string.Join(", ", body)}");
        if (split.Count > 0)
            Console.WriteLine($"models: shield hold: {split.Count} shields keep DS3's model positions (several models, own absorb row), turned for the dummy each model sits on, shape not matched: {string.Join("; ", split)}");
        Console.WriteLine($"models: shield hold: {result.Count} ported shields ({byPair.Values.Sum(n => n.Count)} turned onto the template's hand dummy and checked against its shape)");
        return result;
    }

    /// <summary>
    /// The DS3 dummy poly a split weapon's model k is held on in a hand, with the Elden Ring absorb field of that slot:
    /// the left-hand slot first (a shield's own hand), then right hand, two-handed in the left, two-handed in the right.
    /// A model no slot puts in a hand keeps its left-hand slot (the turn before 2026-11-29).
    /// </summary>
    internal static (int Dummy, string ErField) HandSlot(PARAM.Row ds3Absorp, int k, IReadOnlyDictionary<int, Frame> ds3Frames)
    {
        (string Ds3, string Er)[] slots =
        [
            ($"OneHandDamipolyId{2 * k + 1}", $"left_{k}"), ($"OneHandDamipolyId{2 * k}", $"right_{k}"),
            ($"BothHandDamipolyId{4 + k}", $"leftBoth_{k}"), ($"BothHandDamipolyId{k}", $"both_{k}"),
        ];
        int Dummy(string field) => ds3Absorp[field] is { } c ? Convert.ToInt32(c.Value) : -1;
        foreach (var (ds3Field, erField) in slots)
            if (Dummy(ds3Field) is > 0 and var d && ds3Frames.TryGetValue(d, out var f) && HandBone(f.Bone))
                return (d, erField);
        return (Dummy(slots[0].Ds3), slots[0].Er);
    }

    /// <summary>
    /// How far off a model turned by <paramref name="turn"/> sits on Elden Ring dummy frame <paramref name="er"/>, against
    /// where DS3 holds it on <paramref name="ds3"/> (degrees). The model's world rotation is turn · R(er); DS3's is R(ds3).
    /// </summary>
    public static float Residual(Matrix4x4 turn, Frame ds3, Frame er) =>
        Turn(ds3, er) is { } t ? Degrees(turn * Matrix4x4.Transpose(t)) : 0f;

    /// <summary>DS3 left-hand hold bones. The Giant Door Shield hangs on the body in DS3 (dummy 33 on Spine2): turning
    /// that pose onto Elden Ring's hand dummy left it 37°/70° off vanilla shields (fx20 part 3), so it starts from DS3's
    /// usual hand-held shield dummy instead (see Plan).</summary>
    internal static bool HandBone(string bone) => bone is not null && (bone.Equals("L_Weapon", StringComparison.OrdinalIgnoreCase)
        || bone.Equals("L_Hand", StringComparison.OrdinalIgnoreCase) || bone.Equals("L_Shield", StringComparison.OrdinalIgnoreCase)
        || bone.Equals("R_Weapon", StringComparison.OrdinalIgnoreCase) || bone.Equals("R_Hand", StringComparison.OrdinalIgnoreCase)
        || bone.Equals("R_Shield", StringComparison.OrdinalIgnoreCase));

    private static string Fmt(Vector3 v) => $"{v.X:0.##},{v.Y:0.##},{v.Z:0.##}";

    /// <summary>Turns a model's vertices (normals, tangents) and its dummy polys. False when a node isn't at identity
    /// (a skinned model DS3's nodes were kept for), which the turn would tear apart.</summary>
    public static bool Apply(FLVER2 flver, Matrix4x4 turn)
    {
        if (flver.Nodes.Any(n => n.Translation != Vector3.Zero || n.Rotation != Vector3.Zero || n.Scale != Vector3.One))
            return false;
        foreach (var mesh in flver.Meshes)
            foreach (var v in mesh.Vertices)
            {
                for (int p = 0; p < v.Positions.Count; p++)
                    v.Positions[p] = Vector3.Transform(v.Positions[p], turn);
                for (int n = 0; n < v.Normals.Count; n++)
                    v.Normals[n] = Vector3.TransformNormal(v.Normals[n], turn);
                for (int t = 0; t < v.Tangents.Count; t++)
                    v.Tangents[t] = Rotate(v.Tangents[t], turn);
                if (v.Bitangent != Vector4.Zero)
                    v.Bitangent = Rotate(v.Bitangent, turn);
            }
        foreach (var d in flver.Dummies)
        {
            d.Position = Vector3.Transform(d.Position, turn);
            d.Forward = Vector3.TransformNormal(d.Forward, turn);
            d.Upward = Vector3.TransformNormal(d.Upward, turn);
        }
        return true;
    }

    private static Vector4 Rotate(Vector4 t, Matrix4x4 m)
    {
        var xyz = Vector3.TransformNormal(new Vector3(t.X, t.Y, t.Z), m);
        return new Vector4(xyz, t.W);
    }

    public static int SelfTest()
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;
        // DS3: forward +X, up +Z (dummy 23 on L_Weapon); Elden Ring: same forward, up +Y (a shield dummy on L_Shield).
        var ds3 = new Frame("L_Weapon", Vector3.UnitX, Vector3.UnitZ);
        var er = new Frame("L_Shield", Vector3.UnitX, Vector3.UnitY);
        var turn = Turn(ds3, er)!.Value;
        var dWorld = Rotation(ds3)!.Value;
        var eWorld = Rotation(er)!.Value;
        foreach (var p in new[] { new Vector3(1.25f, 0, 0), new Vector3(0, 0.76f, 0), new Vector3(0.1f, 0.2f, 0.3f) })
            Check(Near(Vector3.Transform(Vector3.Transform(p, turn), eWorld), Vector3.Transform(p, dWorld)),
                $"hold: a point {p} sits where it did on DS3's dummy once turned onto Elden Ring's");
        Check(MathF.Abs(Degrees(turn) - 90f) < 0.01f, "hold: frames 90° apart about forward give a 90° turn");
        Check(Degrees(Turn(ds3, ds3)!.Value) < 0.01f, "hold: the same frame needs no turn");
        Check(Near(Vector3.Transform(Vector3.UnitY, eWorld), Vector3.UnitY) && Near(Vector3.Transform(Vector3.UnitZ, eWorld), Vector3.UnitX),
            "hold: a frame puts model Y on its up and model Z on its forward");
        // Unit-less dummy vectors (c0000 stores them scaled, e.g. forward 0.115, up 0.072) give the same frame.
        Check(Near(Vector3.Transform(new Vector3(0.3f, 0.2f, 0.1f), Rotation(new Frame("L_Shield", 0.3f * Vector3.UnitX, 0.07f * Vector3.UnitY))!.Value),
            Vector3.Transform(new Vector3(0.3f, 0.2f, 0.1f), eWorld)), "hold: dummy vector lengths don't matter");
        Check(!HandBone("Spine2") && HandBone("L_Weapon") && HandBone("L_Shield"), "hold: a shield DS3 hangs on the body (Giant Door Shield, Spine2) is not turned");
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "WP_A_1409", ParentIndex = -1 });
        var mesh = new FLVER2.Mesh { NodeIndex = 0, BoneIndices = [0] };
        mesh.Vertices.Add(new FLVER.Vertex { Positions = [new Vector3(1, 0, 0)], Normals = [new Vector3(0, 0, 1)] });
        flver.Meshes.Add(mesh);
        flver.Dummies.Add(new FLVER.Dummy { Position = new Vector3(1, 0, 0), Forward = Vector3.UnitZ, Upward = Vector3.UnitX });
        Check(Apply(flver, turn), "hold: a model with identity nodes is turned");
        var expected = Vector3.Transform(new Vector3(1, 0, 0), turn);
        Check(Near(mesh.Vertices[0].Position, expected) && Near(flver.Dummies[0].Position, expected), "hold: vertices and dummy polys turn together");
        flver.Nodes[0].Rotation = new Vector3(0, 0, 1);
        Check(!Apply(flver, turn), "hold: a model whose nodes still turn it is left alone");
        // Split shields (Giant Door Shield): model 0 sits on the back in the left-hand slot (33, Spine2) and in the right hand
        // two-handed (22, R_Weapon): its turn is taken from the hand. Its back slot then takes the Elden Ring dummy on that
        // bone near it that holds the turned model closest to DS3's pose.
        {
            var ds3F = new Dictionary<int, Frame>
            {
                [22] = new("R_Weapon", Vector3.UnitX, Vector3.UnitZ), [33] = new("Spine2", Vector3.UnitZ, Vector3.UnitY),
            };
            var erF = new Dictionary<int, Frame>
            {
                [22] = new("R_Shield", Vector3.UnitX, Vector3.UnitY), [33] = new("Spine1", -Vector3.UnitZ, Vector3.UnitX),
                [113] = new("Spine1", Vector3.UnitY, -Vector3.UnitX), [37] = new("Spine1", Vector3.UnitY, -Vector3.UnitX),
            };
            var spots = new Dictionary<int, (string Bone, Vector3 Pos)>
            {
                [22] = ("R_Shield", Vector3.Zero), [33] = ("Spine1", Vector3.Zero), [113] = ("Spine1", new Vector3(0.04f, 0, 0)), [37] = ("Spine1", new Vector3(0.32f, 0, 0)),
            };
            var paramdef = new PARAMDEF { ParamType = "WEP_ABSORP_POS_PARAM_ST" };
            foreach (var f in new[] { "OneHandDamipolyId0", "OneHandDamipolyId1", "BothHandDamipolyId0", "BothHandDamipolyId4" })
                paramdef.Fields.Add(new PARAMDEF.Field(paramdef, PARAMDEF.DefType.s32, f));
            var row = new PARAM.Row(147, "", paramdef);
            row["OneHandDamipolyId0"].Value = 22; row["OneHandDamipolyId1"].Value = 33; row["BothHandDamipolyId0"].Value = 22; row["BothHandDamipolyId4"].Value = 22;
            Check(HandSlot(row, 0, ds3F) == (22, "right_0"), "hold: a split shield's model on the back in the left-hand slot is turned for the hand it is held in (right, 22)");
            row["OneHandDamipolyId1"].Value = 22;
            Check(HandSlot(row, 0, ds3F) == (22, "left_0"), "hold: a model held in the left hand takes its left-hand slot first");
            var handTurn = Turn(ds3F[22], erF[22])!.Value;
            // Dummy 113: the frame that holds the hand-turned model exactly as DS3 holds it on 33 (R = turnᵀ · R(DS3 33));
            // 37 has the same frame but sits farther away, 33 itself is far off.
            var fit = Matrix4x4.Transpose(handTurn) * Rotation(ds3F[33])!.Value;
            erF[113] = erF[37] = new Frame("Spine1", new Vector3(fit.M31, fit.M32, fit.M33), new Vector3(fit.M21, fit.M22, fit.M23));
            Check(Residual(handTurn, ds3F[22], erF[22]) < 0.01f, "hold: the turned model sits exactly on the hand dummy it was turned for");
            var log = new List<string>();
            float before = Residual(handTurn, ds3F[33], erF[33]);
            int picked = AbsorpPort.FitToTurn(handTurn, 33, 33, ds3F, erF, spots, "door", log);
            Check(before > AbsorpPort.FitTolerance && picked == 113 && Residual(handTurn, ds3F[33], erF[113]) < before && log.Count == 1,
                $"hold: the back slot moves to the nearest dummy that holds the hand-turned model closer to DS3's pose (got {picked}, {before:0}° before)");
            Check(AbsorpPort.FitToTurn(handTurn, 22, 22, ds3F, erF, spots, "door", log) == 22 && log.Count == 1, "hold: a slot that already fits keeps its dummy");
        }
        Console.WriteLine(failures == 0 ? "weapon-hold selftest: all checks passed" : $"weapon-hold selftest: {failures} failed");
        return failures == 0 ? 0 : 1;
    }
}
