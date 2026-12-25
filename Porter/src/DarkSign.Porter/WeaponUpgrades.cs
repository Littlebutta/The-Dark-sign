using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's upgrade path for the ported weapons: titanite to +10 (shards, large shards, chunks, slab) or twinkling titanite
/// to +5, as each weapon has it in DS3, instead of the Elden Ring template's smithing stones to +25 / somber to +10.
/// DS3's titanite is what the ported lots and shops give by default (<see cref="GoodsPort"/>, Devin 2026-11-29), and
/// without this nothing took it.
/// <para>Both games find a level's materials the same way: EquipMtrlSetParam row = the weapon's materialSetId + the
/// materialSetId (a small offset) of its reinforce row for that level. So the DS3 material sets are copied as they are
/// (<see cref="MtrlBase"/> + DS3 set ID, items mapped to the ported goods), the weapon names that base, and each level's
/// row keeps DS3's offset.</para>
/// <para>The strength per level stays Elden Ring's, spread over DS3's levels: DS3 +k uses the template reinforce row of
/// level round(k * Elden Ring max / DS3 max), so a +10 DS3 weapon hits like its template at +25. One new reinforce type
/// per template type and DS3 path (reinforceTypeId is s16: free 20-blocks from <see cref="FirstType"/>).</para>
/// While the Smithing Choice item has Elden Ring's stones chosen, titanite turns into stones, so the ported weapons
/// can't be upgraded until titanite is chosen again.
/// </summary>
public static class WeaponUpgrades
{
    /// <summary>New EquipMtrlSetParam rows: this + DS3's set ID.</summary>
    public const int MtrlBase = 9_000_000;

    /// <summary>New reinforce types: free blocks of <see cref="TypeStep"/> rows from here (below s16's 32767). DS3's
    /// paths have at most 11 levels; 100-blocks ran out after 128 types (goods-plan 2026-11-29, most shields left out).</summary>
    public const int FirstType = 20000, LastType = 32740, TypeStep = 20;

    /// <summary>Applies DS3's paths to the ported weapons' rows; returns the report line.</summary>
    /// <param name="goods">DS3 goods ID -> Elden Ring goods ID (the goods port's pairs).</param>
    public static string Apply(IEnumerable<WeaponPlan> plans, PARAM ds3Weapons, PARAM erWeapons, ParamStore ds3, ParamStore er, IReadOnlyDictionary<int, int> goods)
    {
        var ds3Reinforce = ds3.Get("ReinforceParamWeapon") ?? throw new InvalidDataException("DS3 has no ReinforceParamWeapon");
        var ds3Mtrl = ds3.Get("EquipMtrlSetParam") ?? throw new InvalidDataException("DS3 has no EquipMtrlSetParam");
        var erReinforce = er.Get("ReinforceParamWeapon") ?? throw new InvalidDataException("Elden Ring has no ReinforceParamWeapon");
        var erMtrl = er.Get("EquipMtrlSetParam") ?? throw new InvalidDataException("Elden Ring has no EquipMtrlSetParam");
        var plan = new Planner(ds3Reinforce, ds3Mtrl, erReinforce, erMtrl, goods);
        var weaponsByPath = new Dictionary<string, int>();
        int rows = 0;
        var skipped = new List<string>();
        foreach (var p in plans.Where(p => p.Status == "port" && p.NewId is not null))
        {
            if (ds3Weapons[p.Ds3Id] is not { } source)
                continue;
            int ds3Type = ParamDefaults.Int(source, "reinforceTypeId"), ds3Set = ParamDefaults.Int(source, "materialSetId");
            var path = plan.Path(ds3Type, ds3Set, out var why);
            if (path is null)
            {
                skipped.Add($"{p.Name} ({why})");
                continue;
            }
            for (int offset = 0; offset < 10000; offset += 100)
            {
                if (erWeapons[p.NewId.Value + offset] is not { } row)
                    continue;
                int type = plan.Type(ParamDefaults.Int(row, "reinforceTypeId"), path, out why);
                if (type < 0)
                {
                    skipped.Add($"{p.Name} +{offset} ({why})");
                    continue;
                }
                ParamDefaults.Set(row, "reinforceTypeId", type);
                ParamDefaults.Set(row, "materialSetId", MtrlBase + ds3Set);
                rows++;
            }
            var key = $"+{path.Levels.Count - 1}";
            weaponsByPath[key] = weaponsByPath.GetValueOrDefault(key) + 1;
        }
        erReinforce.Rows.AddRange(plan.NewReinforce);
        erReinforce.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        erMtrl.Rows.AddRange(plan.NewMtrl);
        erMtrl.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"weapon upgrades: DS3 paths on {weaponsByPath.Values.Sum()} weapons ({string.Join(", ", weaponsByPath.OrderBy(k => k.Key).Select(k => $"{k.Value} to {k.Key}"))}), "
               + $"{rows} affinity rows, {plan.NewReinforce.Count} reinforce rows in {plan.TypeCount} types, {plan.NewMtrl.Count} material sets"
               + (skipped.Count > 0 ? $"; kept the template's path: {string.Join(", ", skipped.Take(20))}{(skipped.Count > 20 ? $" and {skipped.Count - 20} more" : "")}" : "");
    }

    /// <summary>A DS3 path: per level (0 = unupgraded) its material set offset.</summary>
    public sealed record Ds3Path(int Ds3Type, IReadOnlyList<int> Levels);

    internal sealed class Planner(PARAM ds3Reinforce, PARAM ds3Mtrl, PARAM erReinforce, PARAM erMtrl, IReadOnlyDictionary<int, int> goods)
    {
        private readonly Dictionary<(int, int), Ds3Path?> _paths = [];
        private readonly Dictionary<(int ErType, string Levels), int> _types = [];
        private readonly HashSet<int> _mtrlDone = [];
        private int _nextType = FirstType;
        public List<PARAM.Row> NewReinforce { get; } = [];
        public List<PARAM.Row> NewMtrl { get; } = [];
        public int TypeCount => _types.Count;

        /// <summary>The DS3 type's levels, with every level's material set copied (mapped to ported goods); null when one can't be.</summary>
        public Ds3Path? Path(int ds3Type, int ds3Set, out string why)
        {
            why = "";
            if (ds3Set < 0)
            {
                why = "no DS3 material set";
                return null;
            }
            if (_paths.TryGetValue((ds3Type, ds3Set), out var known))
            {
                why = known is null ? "a DS3 material isn't ported" : "";
                return known;
            }
            var levels = new List<int>();
            for (int k = 0; ds3Reinforce[ds3Type + k] is { } r && k < 100; k++)
                levels.Add(ParamDefaults.Int(r, "materialSetId"));
            Ds3Path? path = levels.Count >= 2 ? new Ds3Path(ds3Type, levels) : null;
            if (path is null)
                why = $"DS3 reinforce type {ds3Type} has no levels";
            else
            {
                var sets = new List<PARAM.Row>();
                foreach (var offset in levels.Distinct())
                {
                    int id = MtrlBase + ds3Set + offset;
                    if (_mtrlDone.Contains(id))
                        continue;
                    if (ds3Mtrl[ds3Set + offset] is not { } from)
                        continue; // the last level has no next upgrade; DS3 leaves its set out
                    if (erMtrl[id] is not null)
                    {
                        why = $"material set {id} is taken";
                        path = null;
                        break;
                    }
                    var to = new PARAM.Row(id, $"[DS3] {from.Name}", erMtrl.AppliedParamdef);
                    for (int i = 1; i <= 6; i++)
                    {
                        // A place without a material, as Elden Ring's rows have it. A new row has zeros: none of item 0.
                        ParamDefaults.Set(to, $"materialId{i:D2}", -1);
                        ParamDefaults.Set(to, $"itemNum{i:D2}", -1);
                        ParamDefaults.Set(to, $"materialCate{i:D2}", 4);
                    }
                    bool ok = true;
                    for (int i = 1; i <= 5 && ok; i++)
                    {
                        int item = ParamDefaults.Int(from, $"MaterialId{i:D2}"), count = ParamDefaults.Int(from, $"ItemNum{i:D2}");
                        if (item <= 0 || count <= 0)
                            continue;
                        if (!goods.TryGetValue(item, out var erItem))
                        {
                            why = $"DS3 goods {item} isn't ported";
                            ok = false;
                            break;
                        }
                        ParamDefaults.Set(to, $"materialId{i:D2}", erItem);
                        ParamDefaults.Set(to, $"itemNum{i:D2}", count);
                        ParamDefaults.Set(to, $"materialCate{i:D2}", 4); // goods
                        ParamDefaults.Copy(from, $"isDisableDispNum{i:D2}", to, $"isDisableDispNum{i:D2}");
                    }
                    if (!ok)
                    {
                        path = null;
                        break;
                    }
                    sets.Add(to);
                }
                if (path is not null)
                    foreach (var s in sets)
                    {
                        NewMtrl.Add(s);
                        _mtrlDone.Add(s.ID);
                    }
            }
            _paths[(ds3Type, ds3Set)] = path;
            return path;
        }

        /// <summary>The new reinforce type for a template type and a DS3 path (made once); -1 when there is none.</summary>
        public int Type(int erType, Ds3Path path, out string why)
        {
            why = "";
            var levelsKey = string.Join(',', path.Levels);
            if (_types.TryGetValue((erType, levelsKey), out var known))
                return known;
            if (erReinforce[erType] is not { } first)
            {
                why = $"template reinforce type {erType} has no rows";
                return -1;
            }
            int erMax = ParamDefaults.Int(first, "maxReinforceLevel");
            if (erMax <= 0)
                for (erMax = 0; erReinforce[erType + erMax + 1] is not null && erMax < 99; erMax++) { }
            int ds3Max = path.Levels.Count - 1;
            if (ds3Max >= TypeStep)
            {
                why = $"DS3 path of {ds3Max} levels";
                return -1;
            }
            while (_nextType <= LastType && Enumerable.Range(_nextType, TypeStep).Any(id => erReinforce[id] is not null))
                _nextType += TypeStep;
            if (_nextType > LastType)
            {
                why = "no reinforce type number left";
                return -1;
            }
            int type = _nextType;
            _nextType += TypeStep;
            for (int k = 0; k <= ds3Max; k++)
            {
                int erLevel = (int)Math.Round((double)k * erMax / ds3Max, MidpointRounding.AwayFromZero);
                var from = erReinforce[erType + erLevel] ?? first;
                var row = new PARAM.Row(type + k, from.Name, erReinforce.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                    row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
                ParamDefaults.Set(row, "materialSetId", path.Levels[k]);
                ParamDefaults.Set(row, "maxReinforceLevel", ds3Max);
                NewReinforce.Add(row);
            }
            _types[(erType, levelsKey)] = type;
            return type;
        }
    }

    /// <summary>Offline checks (part of effects-selftest).</summary>
    public static void SelfTest(Action<bool, string> check)
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, S8 = PARAMDEF.DefType.s8, U8 = PARAMDEF.DefType.u8, F32 = PARAMDEF.DefType.f32, S16 = PARAMDEF.DefType.s16;
        static PARAM Param(params (string Name, PARAMDEF.DefType Type)[] fields)
        {
            var def = new PARAMDEF();
            foreach (var (name, type) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, type, name));
            var param = new PARAM { Rows = [] };
            param.ApplyParamdef(def);
            return param;
        }
        static PARAM.Row Add(PARAM param, int id, params (string Field, object Value)[] values)
        {
            var row = new PARAM.Row(id, "", param.AppliedParamdef);
            foreach (var (field, value) in values)
                row[field].Value = Convert.ChangeType(value, row[field].Value.GetType());
            param.Rows.Add(row);
            return row;
        }
        var ds3R = Param(("physicsAtkRate", F32), ("materialSetId", U8));
        var erR = Param(("physicsAtkRate", F32), ("materialSetId", U8), ("maxReinforceLevel", U8));
        var ds3M = Param(("MaterialId01", S32), ("ItemNum01", S8), ("isDisableDispNum01", U8));
        var erM = Param(("materialId01", S32), ("itemNum01", S8), ("materialCate01", U8), ("isDisableDispNum01", U8));
        // DS3 type 0: +0..+2, sets 10000 (+1: 1 shard) and 10001 (+2: 2 shards). Elden Ring type 0: +0..+4.
        for (int k = 0; k <= 2; k++)
            Add(ds3R, k, ("physicsAtkRate", 1 + 0.1 * k), ("materialSetId", k));
        Add(ds3M, 10000, ("MaterialId01", 1000), ("ItemNum01", 1));
        Add(ds3M, 10001, ("MaterialId01", 1000), ("ItemNum01", 2));
        for (int k = 0; k <= 4; k++)
            Add(erR, k, ("physicsAtkRate", 1 + k), ("materialSetId", k), ("maxReinforceLevel", 4));
        Add(erR, 20005, ("physicsAtkRate", 9)); // makes 20000-20019 taken
        var p = new Planner(ds3R, ds3M, erR, erM, new Dictionary<int, int> { [1000] = 90_001_000 });
        var path = p.Path(0, 10000, out _);
        int type = path is null ? -1 : p.Type(0, path, out _);
        check(path is not null && type == 20020 && p.NewReinforce.Count == 3, "weapon upgrades: a DS3 +2 path makes a new reinforce type in the first free block, one row per DS3 level");
        check(type > 0 && p.NewReinforce.Select(r => Convert.ToSingle(r["physicsAtkRate"].Value)).SequenceEqual([1f, 3f, 5f])
              && p.NewReinforce.All(r => ParamDefaults.Int(r, "maxReinforceLevel") == 2) && ParamDefaults.Int(p.NewReinforce[1], "materialSetId") == 1,
            "weapon upgrades: DS3 +1 of +2 hits like the template's +2 of +4 (+3 rounds up), keeps DS3's material offset, max level DS3's");
        check(p.NewMtrl.Count == 2 && ParamDefaults.Int(p.NewMtrl[1], "materialId01") == 90_001_000 && ParamDefaults.Int(p.NewMtrl[1], "itemNum01") == 2
              && p.NewMtrl[0].ID == MtrlBase + 10000 && ParamDefaults.Int(p.NewMtrl[0], "materialCate01") == 4,
            "weapon upgrades: DS3's material sets copied at the base + DS3 ID, titanite as the ported goods row");
        check(p.Type(0, path!, out _) == type && p.NewReinforce.Count == 3, "weapon upgrades: a type made once per template type and DS3 path");
        var none = new Planner(ds3R, ds3M, erR, erM, new Dictionary<int, int>()).Path(0, 10000, out var why);
        check(none is null && why.Contains("1000"), "weapon upgrades: a material that isn't ported keeps the template's path");
    }
}
