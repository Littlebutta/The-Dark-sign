using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's floor materials in Elden Ring. Every collision triangle names a hit material (fsnp primitive data
/// m_materialNameData: the HitMtrlParam row, plus a multiple of 100 for a variant: 143 is material 43), and both
/// games read it from their own HitMtrlParam: the footstep sound family, what the floor does to whoever stands on
/// it (SpEffects), how far steps on it are heard, and whether a fall onto it hurts.
/// <para><b>Why DS3's floors need rows of their own.</b> Stone, wood, soil, snow and the like say the same in both games
/// and keep their number. The rows that do something don't (both games' HitMtrlParam and the effects they name, read
/// 2026-11-22 and 2026-12-24), so DS3's take the rows of <see cref="Floors"/>, above Elden Ring's (0 to 62), and Elden
/// Ring's own stay as they are for its own maps:</para>
/// <list type="bullet">
/// <item>Water (20, 21, 22, 27): Elden Ring's gives 10% less fire and 10% more lightning damage while you stand in it (4010)
/// and for 30 s after (4511, 4512). DS3's only wets you (130000). Its deep water is loud to enemies (aiVolumeRate 1.75).</item>
/// <item>Poison swamps (23 to 26, 48): Elden Ring's leaves its poison building up for 30 s after you left (4521 and 4522 give
/// 4525 every 0.1 s) and takes 7 health a second beside the share, DS3's 3. DS3's knee-deep swamp (25) poisons like its deep
/// one, Elden Ring's like the shallow one.</item>
/// <item>Toxic (30, 37, 38, 39): Elden Ring has none; its rows 37 to 39 are swamps that only slow.</item>
/// <item>Fire (7): DS3 burns every 0.5 s and lets you run, Elden Ring's lava burns every 2.1 s and slows (4101).</item>
/// <item>36 and 46 are swamp-coloured ground that does nothing (Elden Ring's 46 is its scarlet swamp); 44 is loud "rain dirt"
/// in Elden Ring; 41 (a strong slow) and 42 have no row there.</item>
/// <item>31 to 35, 40 and 42 take no health for a fall from below 20 m (DS3's bit is disableFallDamage's, read at +0x9d6a4e);
/// Elden Ring's rows of these numbers do, and no row of its own up to 62 has the bit.</item>
/// <item>47, 48 and 49 "No Fall Damage": the floors under DS3's designed drops, such as the pit into the Demon Prince's
/// arena. Elden Ring's 47 slows and its 49 is the Lake of Rot.</item>
/// </list>
/// <para><b>When a floor gives its effects</b> (Elden Ring 2.7.2, +0x3ff85b..+0x3ff8b1): in every frame a character stands on
/// it, both spEffectIdOnHit columns and all five spEffectId_forWet columns, with no other condition. 4500 and 4501 say how deep
/// the wet goes (wetConditionDepth), 4510 and 4520 are the wet look alone and stay.</para>
/// <para><b>How a DS3 floor saves a fall</b> (DS3's HitMtrlParam, read from Data0.bdt 2026-11-30): rows 47, 48 and 49 give
/// whoever lands on them SpEffect 4080 for 0.3 s (stateInfo 266), in every NG+ cycle column too, as well as setting
/// disableFallDamage. It takes both: the program asks the floor before it takes health (Elden Ring 2.7.2 +0x44ed70), and the
/// character's own script lets a high fall kill unless 266 is on. Up to 1.0.792 our rows only set disableFallDamage, and the
/// player still died jumping into the Demon Prince's pit (Devin, 2026-11-30). Elden Ring has stateInfo 266 itself (its
/// SpEffect 4080, 180 s, and 8541, 6 s), so our rows give <see cref="NoFallDamageEffect"/>: a copy of Elden Ring's 4080 that
/// lasts DS3's 0.3 s, so a fall after leaving the floor hurts again. (DS3 also gives 4085, stateInfo 221, which Elden Ring
/// has no row with; left out.)</para>
/// <para><b>A drop onto an ordinary floor</b> has no floor to ask, so it needs the state the program does ask for as well: 47, "a
/// fall takes no health" (+0x44e638; 464, the spirit springs', does the same). Elden Ring gives the two together too (8540 and
/// 8541, 6 s each). See <see cref="ScriptedDropEffects"/>.</para>
/// Steps on every floor raise DS3's dust under DS3's characters (<see cref="Enemies.FootEffects"/>).
/// </summary>
public static class HitMaterials
{
    public const int NoFallDamage = 70, NoFallDamagePoison = 71;

    /// <summary>What a floor leaves on the body that stands in it.</summary>
    public enum Wet { No, Water, DeepWater, Swamp, DeepSwamp }

    /// <summary>
    /// A DS3 floor's own HitMtrlParam row: the DS3 materials that become it, and the Elden Ring row it starts from (hardness,
    /// how high splashes stand, and its rows in the tables of <see cref="SoundTables"/>). The rest is DS3's: how loud steps are
    /// to enemies, the slow, what it does on contact, the wet look, and whether it saves a fall.
    /// </summary>
    public sealed record Floor(int Row, int[] Ds3, int Like, string Name)
    {
        public float Hearing { get; init; } = 1f;
        public int Slow { get; init; } = -1;
        public int Marker { get; init; } = -1;
        public int Contact { get; init; } = -1;
        public Wet Wet { get; init; }
        /// <summary>The program takes no health for a fall onto it; one from 20 m still kills.</summary>
        public bool SparesFall { get; init; }
        /// <summary>No fall onto it hurts or kills.</summary>
        public bool SavesFall { get; init; }
    }

    // Both games' floors slow with the same two effects; Elden Ring marks whoever stands in water (0.3 s, nothing else).
    private const int WeakSlow = 4100, StrongSlow = 4101, InWater = 4190;

    // What DS3's floors do on contact, in the ported-SpEffect numbering (700,000,000 + DS3's number).
    private const int StrongPoison = 700_004_001, WeakPoison = 700_004_003, StrongToxic = 700_004_010, WeakToxic = 700_004_012, Fire = 700_004_020;

    /// <summary>DS3's floors whose number means something else in Elden Ring, or nothing.</summary>
    public static readonly Floor[] Floors =
    [
        new(NoFallDamage, [47, 49], 2, "No Fall Damage") { SavesFall = true },
        new(NoFallDamagePoison, [48], 23, "No Fall Damage - Poison") { SavesFall = true, Contact = StrongPoison, Wet = Wet.Swamp },
        new(72, [20], 20, "Water (puddle)") { Hearing = 1.75f, Marker = InWater },
        new(73, [21], 21, "Water (ankle)") { Hearing = 1.75f, Marker = InWater, Wet = Wet.Water },
        new(74, [22], 22, "Water (knee)") { Hearing = 1.75f, Marker = InWater, Slow = WeakSlow, Wet = Wet.Water },
        new(75, [23], 23, "Poison swamp (shallow)") { Contact = WeakPoison, Wet = Wet.Swamp },
        new(76, [24], 24, "Poison swamp (deep)") { Slow = StrongSlow, Contact = StrongPoison, Wet = Wet.DeepSwamp },
        new(77, [25], 25, "Poison swamp (knee)") { Slow = WeakSlow, Contact = StrongPoison, Wet = Wet.Swamp },
        new(78, [26], 26, "Poison swamp (puddle)") { Contact = WeakPoison },
        new(79, [27], 27, "Water (waist)") { Hearing = 1.75f, Marker = InWater, Slow = StrongSlow, Wet = Wet.DeepWater },
        new(80, [36, 46], 36, "Harmless swamp"),
        new(81, [37], 37, "Toxic swamp") { Contact = WeakToxic, Wet = Wet.Swamp },
        new(82, [38], 38, "Toxic swamp (weak slow)") { Slow = WeakSlow, Contact = StrongToxic, Wet = Wet.Swamp },
        new(83, [39], 39, "Toxic swamp (strong slow)") { Slow = StrongSlow, Contact = StrongToxic, Wet = Wet.DeepSwamp },
        new(84, [44], 44, "Wet ground"),
        new(85, [30], 30, "Toxic ground") { Contact = StrongToxic },
        new(86, [7], 7, "Fire") { Contact = Fire },
        new(87, [41], 39, "Strong slow") { Slow = StrongSlow, Wet = Wet.DeepWater },
        new(88, [42], 40, "Soft ground (42)") { SparesFall = true },
        new(89, [31], 31, "Net") { SparesFall = true },
        new(90, [32], 32, "Soft ground (32)") { SparesFall = true },
        new(91, [33], 33, "Soft ground (33)") { SparesFall = true },
        new(92, [34], 34, "Soft ground (34)") { SparesFall = true },
        new(93, [35], 35, "Soft ground (35)") { SparesFall = true },
        new(94, [40], 40, "Soft ground (40)") { SparesFall = true },
    ];

    private static readonly Dictionary<int, int> RowOf = Floors.SelectMany(f => f.Ds3.Select(d => (d, f.Row))).ToDictionary(x => x.d, x => x.Row);

    /// <summary>The rows of our own above Elden Ring's, for the tables that go by hit material.</summary>
    public static readonly int[] OwnRows = [.. Floors.Select(f => f.Row)];
    public static bool IsOwn(int row) => OwnRows.Contains(row);

    /// <summary>
    /// What a floor holds on whoever stands on it and the ailment that gives: a copy of Elden Ring's poison swamp pair, 4001
    /// (every 0.1 s) giving 4002, with DS3's numbers (its SpEffects 4001 to 4004 and 4010 to 4013). Elden Ring has no toxic; as
    /// everywhere in the port (<see cref="SpEffectPort"/>) it is Elden Ring's poison with DS3's numbers. Every DS3 enemy
    /// resists poison and toxic alike, so nobody at home in these pools is harmed (all 1,077 NpcParam rows, resistPoison =
    /// resistToxic).
    /// </summary>
    public sealed record Ailment(int Floor, int Gives, string Name, float Seconds, float HealthRate, int Health, int Stamina, byte BuildUp);

    public static readonly Ailment[] Ailments =
    [
        new(StrongPoison, 700_004_002, "Poison", 180, 0.07f, 3, 0, 3), new(WeakPoison, 700_004_004, "Poison", 180, 0.07f, 3, 0, 2),
        new(StrongToxic, 700_004_011, "Toxic", 300, 0.1f, 13, -15, 3), new(WeakToxic, 700_004_013, "Toxic", 300, 0.1f, 13, -15, 2),
    ];
    private const int ErPoisonFloor = 4001, ErPoison = 4002;

    /// <summary>DS3's burning floor (4020): the same 172 fire damage as Elden Ring's lava (4040, by its behaviour 280000), at DS3's pace.</summary>
    private const int ErLava = 4040;
    private const float FireSeconds = 0.2f, FireInterval = 0.5f;

    /// <summary>
    /// The four wet states: how deep (Elden Ring's, 0.06 s), the look alone (Elden Ring's, 30 s), and our copy of the third
    /// effect its floors give for 30 s, which carries the depth and the look on and, in Elden Ring, the changed damage or the
    /// poison. DS3's 130000 and 130010 have neither.
    /// </summary>
    private static readonly Dictionary<Wet, (int Depth, int Look, int Er, int After, string Name)> WetStates = new()
    {
        [Wet.Water] = (4500, 4510, 4511, 689_981_000, "Wet (water)"), [Wet.DeepWater] = (4501, 4510, 4512, 689_981_001, "Wet (deep water)"),
        [Wet.Swamp] = (4500, 4520, 4521, 689_981_010, "Wet (swamp)"), [Wet.DeepSwamp] = (4501, 4520, 4522, 689_981_011, "Wet (deep swamp)"),
    };

    /// <summary>Our SpEffect row the no-fall-damage floors give: ported-SpEffect numbering (700,000,000 + DS3's 4080).</summary>
    public const int NoFallDamageEffect = 700_004_080;

    /// <summary>Elden Ring's own SpEffects our rows copy, with their stateInfo: no death by height, and no health lost.</summary>
    private static readonly (int Effect, int State) NoFallDeath = (4080, 266), NoFallHarm = (8540, 47);

    /// <summary>How long DS3's floors give theirs.</summary>
    private const float Ds3NoFallDamageSeconds = 0.3f;

    /// <summary>
    /// Our SpEffect rows DS3's fog-wall drop lines give the player (<see cref="EventPort"/> 2004[59]): copies of
    /// 4080 and 8540, long enough for the longest scripted drop (Midir's, about 190 m, some 7 s of falling) plus the walk from
    /// the 5 m line through the fog. Outside the ported-SpEffect ranges (700M + DS3 ID, rings 690M, 689,990,000).
    /// </summary>
    public static readonly int[] ScriptedDropEffects = [689_980_000, 689_980_001];
    public const float ScriptedDropSeconds = 20f;

    /// <summary>
    /// The other tables Elden Ring looks a floor up in by its number: the footstep sounds, and the sparks and sounds of a blow
    /// on it. Our floors had no rows there, so steps on them made no sound of their own. (FootSfxParam, the dust, is
    /// <see cref="Enemies.FootEffects"/>'.)
    /// </summary>
    public static readonly string[] SoundTables =
        [FloorSounds.Table, "SeMaterialConvertParam", "HitEffectSfxConceptParam", "AssetMaterialSfxParam"];

    /// <summary>The Elden Ring floor a DS3 floor sounds like: the one our row of it starts from, else the same number.</summary>
    public static int StartsFrom(int ds3) => Floors.FirstOrDefault(f => f.Ds3.Contains(ds3))?.Like ?? ds3;

    /// <summary>A DS3 triangle's hit material as Elden Ring's (the variant hundreds kept).</summary>
    public static uint Map(uint ds3)
    {
        uint variant = ds3 / 100 * 100, material = ds3 % 100;
        return variant + (RowOf.TryGetValue((int)material, out int own) ? (uint)own : material);
    }

    /// <summary>
    /// Adds the rows of our own to Elden Ring's HitMtrlParam and SpEffectParam (ours from an earlier run replaced);
    /// returns a log line.
    /// </summary>
    public static string AddRows(PARAM hitMtrl, PARAM spEffect)
    {
        string effectNote = AddNoFallDamageEffect(spEffect, NoFallDeath, NoFallDamageEffect, "[DS3] No Fall Damage (floor)", Ds3NoFallDamageSeconds);
        string dropNote = string.Join(" and ", new[] { NoFallDeath, NoFallHarm }.Zip(ScriptedDropEffects, (from, id) =>
            $"{id}, {AddNoFallDamageEffect(spEffect, from, id, "[DS3] No Fall Damage (fog-wall drop)", ScriptedDropSeconds)}"));
        var problems = new List<string>();
        AddAilments(spEffect, problems);
        AddFire(spEffect, problems);
        AddWetStates(spEffect, problems);
        spEffect.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));

        hitMtrl.Rows.RemoveAll(r => IsOwn(r.ID));
        foreach (var floor in Floors)
        {
            if (hitMtrl[floor.Like] is not { } like)
            {
                problems.Add($"Elden Ring has no floor {floor.Like}, so DS3's {string.Join(" and ", floor.Ds3)} ({floor.Name}) does nothing");
                continue;
            }
            int Known(int effect) => effect > 0 && spEffect[effect] is null ? -1 : effect;
            var row = CopyRow(like, floor.Row, $"[DS3] {floor.Name}", hitMtrl);
            row["aiVolumeRate"].Value = floor.Hearing;
            Set(row, "disableFallDamage", floor.SavesFall || floor.SparesFall ? 1 : 0);
            Set(row, "replaceMateiralId_Rain", -1);
            SetEffect(row, 0, floor.SavesFall ? NoFallDamageEffect : floor.Slow);
            SetEffect(row, 1, floor.Marker);
            var wet = WetStates.GetValueOrDefault(floor.Wet, (Depth: -1, Look: -1, Er: -1, After: -1, Name: ""));
            foreach (var (slot, effect) in new[] { floor.Contact, wet.Depth, wet.Look, wet.After, -1 }.Select((e, i) => (i, e)))
                Set(row, $"spEffectId_forWet0{slot}", Known(effect));
            hitMtrl.Rows.Add(row);
        }
        hitMtrl.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        var added = Floors.Where(f => hitMtrl[f.Row] is not null).ToList();
        return (problems.Count > 0 ? $"FAIL hit materials: {string.Join("; ", problems)}. " : "") +
               $"hit materials: {added.Count} of {Floors.Length} DS3 floors have rows of their own " +
               $"({string.Join(", ", added.Select(f => $"{string.Join("/", f.Ds3)} as {f.Row}"))}), Elden Ring's own are unchanged; water changes no damage, " +
               $"poison stops building up on leaving and hurts as in DS3, fire burns every {FireInterval} s; " +
               $"the no-fall-damage floors give SpEffect {NoFallDamageEffect} on landing ({effectNote}); fog-wall drops (2004[59]) give {dropNote}";
    }

    /// <summary>
    /// Gives our floors the rows of the Elden Ring floor they start from in the tables of <see cref="SoundTables"/>
    /// (<paramref name="table"/>: the param by name, copied byte for byte). Returns a log line.
    /// </summary>
    public static string AddSounds(Func<string, PARAM?> table)
    {
        var notes = new List<string>();
        foreach (var name in SoundTables)
        {
            if (table(name) is not { } param)
            {
                notes.Add($"FAIL {name}: Elden Ring has no such table, so DS3's floors have no sound or sparks of their own in it");
                continue;
            }
            param.Rows.RemoveAll(r => IsOwn(r.ID));
            var rows = Floors.Where(f => param[f.Like] is not null).Select(f => CopyRow(param[f.Like]!, f.Row, param[f.Like]!.Name ?? "", param)).ToList();
            param.Rows.AddRange(rows);
            param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            notes.Add($"{name} {rows.Count}");
        }
        return "floor sounds and sparks: rows for our floors in " + string.Join(", ", notes);
    }

    /// <summary>DS3's poison and toxic floors (<see cref="Ailments"/>).</summary>
    private static void AddAilments(PARAM spEffect, List<string> problems)
    {
        if (spEffect[ErPoisonFloor] is not { } floor || spEffect[ErPoison] is not { } poison
            || Convert.ToInt32(floor["cycleOccurrenceSpEffectId"].Value) != ErPoison || Convert.ToInt32(poison["stateInfo"].Value) != 2)
        {
            foreach (var a in Ailments)
                spEffect.Rows.RemoveAll(r => r.ID == a.Floor || r.ID == a.Gives);
            problems.Add($"Elden Ring's poison swamp is no longer SpEffect {ErPoisonFloor} giving {ErPoison} (poison), so DS3's poison and toxic floors harm nobody");
            return;
        }
        foreach (var a in Ailments)
        {
            Replace(spEffect, floor, a.Floor, $"[DS3] {a.Name} floor")["cycleOccurrenceSpEffectId"].Value = a.Gives;
            var row = Replace(spEffect, poison, a.Gives, $"[DS3] {a.Name} (floor)");
            row["effectEndurance"].Value = a.Seconds;
            row["changeHpRate"].Value = a.HealthRate;
            Set(row, "changeHpPoint", a.Health);
            Set(row, "staminaRecoverChangeSpeed", a.Stamina);
            Set(row, "poizonAttackPower", a.BuildUp);
        }
    }

    private static void AddFire(PARAM spEffect, List<string> problems)
    {
        if (spEffect[ErLava] is not { } lava)
        {
            spEffect.Rows.RemoveAll(r => r.ID == Fire);
            problems.Add($"Elden Ring has no SpEffect {ErLava} (lava), so DS3's fire floors burn nobody");
            return;
        }
        var row = Replace(spEffect, lava, Fire, "[DS3] Fire floor");
        row["effectEndurance"].Value = FireSeconds;
        row["motionInterval"].Value = FireInterval;
    }

    /// <summary>Elden Ring's lasting wet states without what they do beside the look.</summary>
    private static void AddWetStates(PARAM spEffect, List<string> problems)
    {
        foreach (var (depth, look, er, after, name) in WetStates.Values)
        {
            if (spEffect[er] is not { } from)
            {
                spEffect.Rows.RemoveAll(r => r.ID == after);
                problems.Add($"Elden Ring has no SpEffect {er}, so \"{name}\" fades at once");
                continue;
            }
            var row = Replace(spEffect, from, after, $"[DS3] {name}");
            row["fireDamageCutRate"].Value = 1f;
            row["thunderDamageCutRate"].Value = 1f;
            row["motionInterval"].Value = 0f;
            Set(row, "cycleOccurrenceSpEffectId", -1);
        }
    }

    /// <summary>A copy of a row under a number of ours, in the place of an earlier run's.</summary>
    private static PARAM.Row Replace(PARAM param, PARAM.Row from, int id, string name)
    {
        param.Rows.RemoveAll(r => r.ID == id);
        var row = CopyRow(from, id, name, param);
        param.Rows.Add(row);
        return row;
    }

    private static PARAM.Row CopyRow(PARAM.Row from, int id, string name, PARAM param)
    {
        var row = new PARAM.Row(id, name, param.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
        return row;
    }

    /// <summary>A hit-material effect slot (0 or 1), in its base column and every NG+ cycle column (ClearCount_2..8).</summary>
    private static void SetEffect(PARAM.Row row, int slot, int effect)
    {
        foreach (var cell in row.Cells)
        {
            var name = cell.Def.InternalName;
            if (name == $"spEffectIdOnHit{slot}" || name.StartsWith($"spEffectIdOnHit{slot}_ClearCount_", StringComparison.Ordinal))
                cell.Value = Convert.ChangeType(effect, cell.Value!.GetType());
        }
    }

    /// <summary>A copy of Elden Ring's no-fall-damage SpEffect lasting <paramref name="seconds"/> (replaced on every run).</summary>
    private static string AddNoFallDamageEffect(PARAM spEffect, (int Effect, int State) from, int id, string name, float seconds)
    {
        var er = spEffect[from.Effect] ?? throw new InvalidDataException($"SpEffectParam has no row {from.Effect}");
        if (Convert.ToInt32(er["stateInfo"].Value) != from.State)
            throw new InvalidDataException($"Elden Ring's SpEffect {from.Effect} is no longer stateInfo {from.State} (no fall damage)");
        Replace(spEffect, er, id, name)["effectEndurance"].Value = seconds;
        return $"a copy of Elden Ring's {from.Effect} (stateInfo {from.State}) lasting {seconds} s";
    }

    private static void Set(PARAM.Row row, string field, int value)
    {
        if (row.Cells.FirstOrDefault(c => c.Def.InternalName == field) is { Value: { } v } cell)
            cell.Value = Convert.ChangeType(value, v.GetType());
    }
}
