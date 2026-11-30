using SoulsFormats;
using SoulsFormats.Cryptography;

namespace DarkSign.Porter;

/// <summary>A game's regulation params, with Paramdex defs applied and Paramdex row names filled in.</summary>
public sealed class ParamStore
{
    private readonly Dictionary<string, PARAM> _params = new(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>DS3 keeps its regulation as Data0.bdt; Elden Ring as regulation.bin.</summary>
    public static ParamStore Load(PorterGame game, string gameDir, ExternalData data)
    {
        var regulation = game == PorterGame.DarkSouls3
            ? RegulationDecryptor.DecryptDS3Regulation(Path.Combine(gameDir, "Data0.bdt"))
            : RegulationDecryptor.DecryptERRegulation(Path.Combine(gameDir, "regulation.bin"));
        return new ParamStore(game, regulation, data);
    }

    public IEnumerable<string> ParamNames => _files.Keys;

    /// <summary>The named param file as the regulation holds it (for params Paramdex has no def for), or null.</summary>
    public byte[]? RawFile(string name) => _files.TryGetValue(name, out var file) ? file.Bytes.ToArray() : null;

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
        _params[name] = param;
        return param;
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
        if (_game == PorterGame.DarkSouls3)
            RegulationDecryptor.EncryptDS3Regulation(path, Regulation);
        else
            RegulationDecryptor.EncryptERRegulation(path, Regulation);
    }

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
