using SoulsFormats;
using SoulsFormats.Cryptography;

namespace DarkSign.Porter;

/// <summary>A game's regulation params, with Paramdex defs applied and Paramdex row names filled in.</summary>
public sealed class ParamStore
{
    private readonly Dictionary<string, PARAM> _params = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _misplaced = new(StringComparer.OrdinalIgnoreCase); // rows out of order as read
    private readonly Dictionary<string, BinderFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly PorterGame _game;
    private readonly ExternalData _data;

    public BND4 Regulation { get; }

    private ParamStore(PorterGame game, BND4 regulation, ExternalData data)
    {
        _game = game;
        _data = data;
        Regulation = regulation;
        foreach (var file in regulation.Files.Where(f => f.Name.EndsWith(".param", StringComparison.OrdinalIgnoreCase)))
            _files[ParamName(file.Name)] = file;
    }

    /// <summary>DS3 keeps its regulation as Data0.bdt; Elden Ring as regulation.bin. An Elden Ring regulation whose
    /// write is deferred (<see cref="DeferWrites"/>) is read from memory, as the last save left it.</summary>
    public static ParamStore Load(PorterGame game, string gameDir, ExternalData data)
    {
        if (game == PorterGame.EldenRing && Deferred(Path.Combine(gameDir, "regulation.bin")) is { } kept)
            return new ParamStore(game, kept, data);
        var regulation = game == PorterGame.DarkSouls3
            ? RegulationDecryptor.DecryptDS3Regulation(Path.Combine(gameDir, "Data0.bdt"))
            : RegulationDecryptor.DecryptERRegulation(Path.Combine(gameDir, "regulation.bin"));
        return new ParamStore(game, regulation, data);
    }

    // ---- Deferred writes. Writing the Elden Ring regulation is slow: its DCX is zstd at the level the game's own file
    // names (24 s for the mod's regulation on a Ryzen 5800X, one core), and port-maps used to save it 15 times, one
    // step after another, after the maps (about 6 of the build's last 7 minutes ran on one core, 2026-12-21). With
    // writes deferred for a path, Save keeps the regulation in memory (uncompressed, a copy), Load of that path reads
    // the copy, and FlushWrites writes the last one once. The file written is the one the last Save would have written.
    private static readonly object DeferLock = new();
    private static string? _deferredPath;
    private static (byte[] Bnd, DCX.CompressionInfo Compression)? _deferred;

    /// <summary>From now on, saves of the Elden Ring regulation at <paramref name="path"/> stay in memory until
    /// <see cref="FlushWrites"/>. Saves done so far are on disk.</summary>
    public static void DeferWrites(string path)
    {
        lock (DeferLock)
        {
            if (_deferred is not null && _deferredPath is not null)
                throw new InvalidOperationException($"a deferred write of {_deferredPath} isn't flushed yet");
            _deferredPath = Path.GetFullPath(path);
        }
    }

    /// <summary>True when the regulation at <paramref name="path"/> has a save that isn't on disk yet.</summary>
    public static bool HasDeferred(string path)
    {
        lock (DeferLock)
            return _deferred is not null && SamePath(path);
    }

    /// <summary>Writes the deferred save, if any, and stops deferring. Returns the number of files written (0 or 1).</summary>
    public static int FlushWrites()
    {
        lock (DeferLock)
        {
            var path = _deferredPath;
            var kept = _deferred;
            if (path is null || kept is null)
            {
                _deferredPath = null;
                return 0;
            }
            // Kept until written: a write that fails leaves it for the next flush (port-maps tries again at its end).
            WriteErRegulation(path, kept.Value.Bnd, kept.Value.Compression);
            _deferredPath = null;
            _deferred = null;
            return 1;
        }
    }

    private static bool SamePath(string path) =>
        _deferredPath is not null && string.Equals(Path.GetFullPath(path), _deferredPath, StringComparison.OrdinalIgnoreCase);

    private static BND4? Deferred(string path)
    {
        lock (DeferLock)
        {
            if (_deferred is not { } kept || !SamePath(path))
                return null;
            var bnd = BND4.Read(kept.Bnd);
            bnd.Compression = kept.Compression;
            return bnd;
        }
    }

    public IEnumerable<string> ParamNames => _files.Keys;

    /// <summary>The named param file as the regulation holds it (for params Paramdex has no def for), or null.</summary>
    public byte[]? RawFile(string name) => _files.TryGetValue(name, out var file) ? file.Bytes.ToArray() : null;

    /// <summary>
    /// The first row of a param as the regulation holds it, or null: for reading a table Paramdex's def no longer fits
    /// (GameSystemCommonParam grew by 224 bytes at its end), without loading it to be written back.
    /// </summary>
    public byte[]? FirstRow(string name)
    {
        if (!_files.TryGetValue(name, out var file) || PARAM.Read(file.Bytes) is not { Rows.Count: > 0, DetectedSize: > 0 and <= int.MaxValue } param)
            return null;
        param.ApplyParamdef(PlainDef(param));
        return param.Rows[0].Cells[0].Value as byte[];
    }

    /// <summary>The named param (e.g. "EquipParamWeapon") with its def applied, or null if the game has none.</summary>
    public PARAM? Get(string name)
    {
        if (_params.TryGetValue(name, out var cached))
            return cached;
        if (!_files.TryGetValue(name, out var file))
            return null;

        var param = PARAM.Read(file.Bytes);
        var defFile = _data.ParamDef(_game, name) ?? _data.ParamDef(_game, param.ParamType)
            ?? _data.ParamDef(_game, PascalCase(param.ParamType))
            // Paramdex names a few Elden Ring defs without the "Param" suffix (SpEffectParam -> SpEffect.xml).
            ?? (name.EndsWith("Param", StringComparison.Ordinal) ? _data.ParamDef(_game, name[..^5]) : null)
            // Params that share one def carry a suffix (ItemLotParam_enemy and ItemLotParam_map -> ItemLotParam.xml).
            ?? (name.LastIndexOf('_') is > 0 and var cut ? _data.ParamDef(_game, name[..cut]) : null)
            // AssetEnvironmentGeometryParam's def is AssetGeometryParam.xml (its type is ASSET_GEOMETORY_PARAM_ST).
            ?? (name.Contains("Environment", StringComparison.Ordinal) ? _data.ParamDef(_game, name.Replace("Environment", "")) : null)
            ?? throw new FileNotFoundException($"Paramdex has no def for {_game.ShortName} {name} ({param.ParamType}).");
        var def = PARAMDEF.XmlDeserialize(defFile, versionAware: true, validateFields: false);
        if (RestoreDefaults(def, defFile) < 0)
            Console.WriteLine($"params: FAIL {_game.ShortName} {name}: the default values in {Path.GetFileName(defFile)} couldn't be matched with its fields; new rows and cleared fields get 0");
        bool applied;
        try
        {
            applied = param.ApplyParamdefCarefully(def);
        }
        catch (InvalidDataException e) when (e.Message.Contains("bits would be lost", StringComparison.Ordinal))
        {
            // The game set flags Paramdex doesn't name yet (Elden Ring 2.7.2's SpEffectParam at +0x352): the unnamed
            // bits of each bitfield byte get filler fields, so they are read and written back unchanged.
            Console.WriteLine($"params: {_game.ShortName} {name}: {FillBitfields(def)} unnamed bitfield bits kept ({e.Message})");
            applied = param.ApplyParamdefCarefully(def);
        }
        if (!applied && FitsButForVersion(param, def))
        {
            // Same type and row size, only the def's data version number differs (Elden Ring's
            // AssetEnvironmentGeometryParam: Paramdex's def says 4). The fields are laid out the same, so it is applied.
            Console.WriteLine($"params: {_game.ShortName} {name}: Paramdex def {def.ParamType} data version {def.DataVersion} applied to the game's version {param.ParamdefDataVersion} (row size {param.DetectedSize} matches)");
            param.ApplyParamdef(def);
            applied = true;
        }
        if (!applied)
            throw new InvalidDataException(
                $"{_game.ShortName} {name}: Paramdex def {param.ParamType} does not fit this game version " +
                $"(row size {param.DetectedSize}, the def's {def.GetRowSize()}; data version {param.ParamdefDataVersion}, the def's {def.DataVersion}).");

        var names = _data.ParamNames(_game, name);
        if (names is not null)
            ApplyNames(param, names);
        _misplaced[name] = Misplaced(param, out int twice) + twice;
        _params[name] = param;
        return param;
    }

    /// <summary>
    /// The named param with each row as one run of bytes, for copying whole rows of a param Paramdex has no def for (the
    /// WwiseValueToStrParam tables), or null if the game has none. <see cref="Save"/> writes it back like any other. A param
    /// already loaded comes as it was loaded.
    /// </summary>
    public PARAM? GetPlain(string name)
    {
        if (_params.TryGetValue(name, out var cached))
            return cached;
        if (!_files.TryGetValue(name, out var file))
            return null;
        var param = PARAM.Read(file.Bytes);
        if (param.DetectedSize is <= 0 or > int.MaxValue)
            throw new InvalidDataException($"{_game.ShortName} {name}: the size of its rows can't be told ({param.Rows.Count} rows).");
        param.ApplyParamdef(PlainDef(param));
        _misplaced[name] = Misplaced(param, out int twice) + twice;
        _params[name] = param;
        return param;
    }

    /// <summary>A def of one field that covers the whole row.</summary>
    internal static PARAMDEF PlainDef(PARAM param)
    {
        var def = new PARAMDEF { ParamType = param.ParamType, DataVersion = param.ParamdefDataVersion, Unicode = true, Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.dummy8, "row") { ArrayLength = (int)param.DetectedSize });
        return def;
    }

    /// <summary>The def has the param's type and row size, and differs only in its data version number.</summary>
    public static bool FitsButForVersion(PARAM param, PARAMDEF def) =>
        param.ParamType == def.ParamType && param.ParamdefDataVersion != def.DataVersion
        && param.DetectedSize > 0 && param.DetectedSize == def.GetRowSize();

    /// <summary>Writes every loaded param back into the regulation and saves it, encrypted, to a new file.</summary>
    public void Save(string path)
    {
        foreach (var (name, param) in _params)
            _files[name].Bytes = param.Write();
        foreach (var (name, param) in _params)
            if (Misplaced(param, out int twice) is var at && at + twice > _misplaced[name])
                Console.WriteLine($"params: FAIL {name}: {at} row(s) stand before a lower ID and {twice} ID(s) stand twice; the game searches a table by halves, so some rows are never found. Sort the rows by ID after adding to them.");
        if (_params.TryGetValue("SpEffectParam", out var effects) && ParamDefaults.Blank(effects) is { Count: > 0 } blank)
            Console.WriteLine($"params: FAIL {blank.Count} SpEffects are blank rows, whoever wears one takes and deals no damage: {string.Join(" ", blank.Take(10))}. Start new rows with ParamDefaults.Fill");
        if (_game == PorterGame.EldenRing)
            lock (DeferLock)
                if (SamePath(path))
                {
                    _deferred = (Regulation.Write(new DCX.NoCompressionInfo()), Regulation.Compression);
                    return;
                }
        if (_game == PorterGame.DarkSouls3)
            RegulationDecryptor.EncryptDS3Regulation(path, Regulation);
        else
            WriteErRegulation(path, Regulation.Write(new DCX.NoCompressionInfo()), Regulation.Compression);
    }

    /// <summary>
    /// How many rows stand before a row with a lower ID, and how many repeat the ID before them. Elden Ring looks a row up
    /// by halving the table, so it misses rows that are out of order. The game's own PhantomParam has one such row, so
    /// <see cref="Save"/> only names tables with more of them than they were read with.
    /// </summary>
    internal static int Misplaced(PARAM param, out int twice)
    {
        int before = 0;
        twice = 0;
        for (int i = 1; i < param.Rows.Count; i++)
            if (param.Rows[i].ID < param.Rows[i - 1].ID)
                before++;
            else if (param.Rows[i].ID == param.Rows[i - 1].ID)
                twice++;
        return before;
    }

    // SoulsFormats' own regulation encryption (AES with the game's key), without its compression: the regulation's DCX
    // comes from DcxPack (zstd at a faster level, the header unchanged, the build cache). Null if SoulsFormats renames
    // it; the regulation is then written by EncryptERRegulation as before.
    private static readonly Func<byte[], byte[]>? EncryptEr = MakeEncryptEr();

    /// <summary>False when SoulsFormats' encryption wasn't found and every regulation save compresses at level 21.</summary>
    internal static bool FastRegulationWrites => EncryptEr is not null;

    private static Func<byte[], byte[]>? MakeEncryptEr()
    {
        var method = typeof(RegulationDecryptor).GetMethod("EncryptByteArray",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, [typeof(RegulationDecryptor.RegulationKey), typeof(byte[])]);
        return method is null || method.ReturnType != typeof(byte[]) ? null
            : bytes => (byte[])method.Invoke(null, [RegulationDecryptor.RegulationKey.EldenRing, bytes])!;
    }

    /// <summary>
    /// Writes an Elden Ring regulation the game reads (what <see cref="RegulationDecryptor.EncryptERRegulation"/> writes):
    /// <paramref name="bnd"/> is the regulation binder uncompressed, compressed here with <see cref="DcxPack"/> at the
    /// declared <paramref name="compression"/> (the game's zstd level 21 took 21 s on one core each save).
    /// </summary>
    internal static void WriteErRegulation(string path, byte[] bnd, DCX.CompressionInfo compression)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (EncryptEr is { } encrypt)
        {
            // An uncompressed regulation (no DCX) is encrypted as it is, as SoulsFormats writes one.
            File.WriteAllBytes(path, encrypt(compression is null or DCX.NoCompressionInfo ? bnd : DcxPack.Compress(bnd, compression)));
            return;
        }
        var binder = BND4.Read(bnd);
        binder.Compression = compression;
        RegulationDecryptor.EncryptERRegulation(path, binder);
    }

    /// <summary>
    /// Gives a definition's fields the default values its file names ("s32 loadAssetId = -1"). SoulsFormats reads them and
    /// drops them (PARAMDEF's XmlSerializer never keeps ParseVariableValue's result), so a new row was all zeros and a field
    /// set back to its default became 0: up to 2026-12-25 all 742 ported enemies had asset 0, footprint decals 0, extra
    /// material looks 0 and role name 0 for "none" (-1), and an effect made from nothing took all damage away. Returns
    /// how many fields got one, -1 (and none set) when the file doesn't list the same fields.
    /// </summary>
    internal static int RestoreDefaults(PARAMDEF def, string defFile)
    {
        var listed = System.Xml.Linq.XDocument.Load(defFile).Descendants("Field").Select(f => FieldDefault.Match((string?)f.Attribute("Def") ?? "")).ToList();
        if (listed.Count != def.Fields.Count || listed.Zip(def.Fields).Any(p => p.First.Groups["name"].Value != p.Second.InternalName))
            return -1;
        int restored = 0;
        foreach (var (match, field) in listed.Zip(def.Fields))
        {
            if (field.DisplayType is PARAMDEF.DefType.dummy8 or PARAMDEF.DefType.fixstr or PARAMDEF.DefType.fixstrW
                || !double.TryParse(match.Groups["default"].Value, System.Globalization.CultureInfo.InvariantCulture, out double value))
                continue;
            field.Default = field.DisplayType switch
            {
                PARAMDEF.DefType.s8 => (sbyte)Math.Clamp(value, sbyte.MinValue, sbyte.MaxValue),
                PARAMDEF.DefType.u8 => (byte)Math.Clamp(value, byte.MinValue, byte.MaxValue),
                PARAMDEF.DefType.s16 => (short)Math.Clamp(value, short.MinValue, short.MaxValue),
                PARAMDEF.DefType.u16 => (ushort)Math.Clamp(value, ushort.MinValue, ushort.MaxValue),
                PARAMDEF.DefType.s32 or PARAMDEF.DefType.b32 => (int)Math.Clamp(value, int.MinValue, int.MaxValue),
                PARAMDEF.DefType.u32 => (uint)Math.Clamp(value, uint.MinValue, uint.MaxValue),
                PARAMDEF.DefType.f64 => value,
                _ => (float)value,
            };
            restored++;
        }
        return restored;
    }

    // "u8 isWeakC:1 = 0", "u8 pad[3]", "f32 maxHpRate = 1", "s16 Blowing Correction": the name without its bits or length, and the default.
    private static readonly System.Text.RegularExpressions.Regex FieldDefault = new(@"^\S+\s+(?<name>.+?)\s*(?::\s*\d+|\[\s*\d+\])?(?:\s*=\s*(?<default>\S+))?$");

    /// <summary>Adds a filler field after each run of bitfields that leaves bits of its unit unnamed; returns the bit count.</summary>
    internal static int FillBitfields(PARAMDEF def)
    {
        int filled = 0;
        var fields = def.Fields;
        for (int i = 0; i < fields.Count; i++)
        {
            var f = fields[i];
            if (f.BitSize <= 0 || !ParamUtil.IsBitType(f.DisplayType))
                continue;
            int limit = ParamUtil.GetBitLimit(f.DisplayType), used = 0, j = i;
            // A run: consecutive bitfields of the same unit size that fit in one unit.
            while (j < fields.Count && fields[j].BitSize > 0 && ParamUtil.IsBitType(fields[j].DisplayType)
                   && ParamUtil.GetBitLimit(fields[j].DisplayType) == limit && used + fields[j].BitSize <= limit)
                used += fields[j++].BitSize;
            if (used < limit)
            {
                var filler = new PARAMDEF.Field(def, f.DisplayType, $"darksignBits{filled}_{i}") { BitSize = limit - used };
                fields.Insert(j, filler);
                filled += limit - used;
                j++;
            }
            i = j - 1;
        }
        return filled;
    }

    // Binder names are Windows paths ("N:\\GR\\data\\Param\\param\\GameParam\\EquipParamWeapon.param") on every OS.
    private static string ParamName(string binderName) =>
        Path.GetFileNameWithoutExtension(binderName.Replace('\\', '/').Split('/')[^1]);

    // MAGIC_PARAM_ST -> MagicParam, the other way Paramdex names Elden Ring defs.
    private static string PascalCase(string paramType) => string.Concat(
        paramType.Replace("_ST", "").Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));

    private static void ApplyNames(PARAM param, string namesFile)
    {
        var names = new Dictionary<int, string>();
        foreach (var line in File.ReadLines(namesFile))
        {
            var space = line.IndexOf(' ');
            if (space > 0 && int.TryParse(line[..space], out var id))
                names.TryAdd(id, line[(space + 1)..].Trim());
        }
        foreach (var row in param.Rows)
            if (string.IsNullOrEmpty(row.Name) && names.TryGetValue(row.ID, out var n))
                row.Name = n;
    }
}
