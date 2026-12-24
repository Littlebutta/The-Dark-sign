using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's people with their DS3 faces. A person's CharaInitParam row names a FaceParam row (npcPlayerFaceGenId): the
/// sliders of their face, the numbers of their hair, eyebrows, beard, lashes and eyes, and every colour. Up to 1.0.111x
/// a DS3 person kept the face of the Elden Ring person whose row theirs is a copy of (<see cref="PeopleArmour"/>).
/// <list type="bullet">
/// <item><b>Sliders</b>: both games ship the same face model (other/facegen.fgbnd is the same file, byte for byte), so
/// age, sex, build and shape are copied as they are, onto Elden Ring's head of the same number.</item>
/// <item><b>Hair, eyebrows and beards</b>: the same number is another style in each game, so DS3's own are ported
/// (<see cref="ChrHair"/>), fitted to Elden Ring's head (<see cref="HeadFit"/>), under numbers from <see cref="FirstPart"/> on.</item>
/// <item><b>Colours</b>: each game turns a row's byte into a colour by a range of its own (FaceRangeParam) and a formula
/// of its own (its skin, hair and eye shaders, read 2026-12-24). The bytes here are the ones that make Elden Ring draw
/// the colour DS3 draws: <see cref="Skin"/>, <see cref="Hair"/>, <see cref="Iris"/>.</item>
/// <item><b>Shown and hidden parts</b>: hair and beards are cut in pieces that a helm hides one by one. The people get a
/// helm row of their own with DS3's flags for DS3's pieces (<see cref="HeadRow"/>), also when they wear none.</item>
/// </list>
/// Elden Ring's make-up, stubble and scars are turned off: DS3's rows have none. Left out: DS3's face paint (decalPartsId
/// 39, 51 and 52: Cornyx, Cuculus, Irina), whose pictures Elden Ring doesn't have.
/// </summary>
public sealed class PeopleFaces
{
    /// <summary>Elden Ring's FaceParam rows end at 2,024,510.</summary>
    public const int FaceBase = 3_000_000;
    /// <summary>A ported hair, eyebrow or beard number: one byte in FaceParam; Elden Ring's own end at 124, and 255 is in use.</summary>
    public const int FirstPart = 200, LastPart = 254;
    /// <summary>The row of a person's helm is this far above the row of the helm itself (DS3's helms lie 10,000 or more apart, a set's pieces 1,000).</summary>
    public const int HeadRowStep = 500;
    /// <summary>The rows of "no helm" in both games: no model, and the hair pieces that only show under a helm hidden.</summary>
    public const int Ds3BareHead = 900_000, ErBareHead = 10_000;

    /// <param name="At">Where the part's number is in DS3's FaceParam row; its colour follows.</param>
    /// <param name="Offset">What the file's number adds to the part's.</param>
    /// <param name="Template">The Elden Ring part of the kind that is copied.</param>
    /// <param name="Er">The start of its Elden Ring field names.</param>
    public sealed record Kind(string Name, string Prefix, int Offset, int At, int Template, string Er);

    public static readonly Kind[] Kinds = [new("hair", "hr_a_", 0, 4, 2, "hair"), new("eyebrows", "fg_a_", 2000, 16, 1, "eyebrow"), new("beard", "fg_a_", 3000, 24, 2, "beard")];

    /// <summary>A DS3 FaceParam row: 192 bytes. The names Paramdex has for them are one kind off, so they are read by place.</summary>
    public sealed record Face(int Id, string Name, byte[] Row);

    public const int RowSize = 192;
    private const int HeadAt = 0, SkinAt = 1, EyeLAt = 8, EyeRAt = 12, LashAt = 20, BuildAt = 40, AgeAt = 47, GeoAt = 51, TexAt = 112, AsymAt = 148;
    private static readonly string[] Build = ["Head", "Breast", "Abdomen", "RArm", "RLeg", "LArm", "LLeg"];

    private readonly Dictionary<int, Face> _faces = [];
    /// <summary>DS3 CharaInit row -> the DS3 face it names.</summary>
    private readonly Dictionary<int, int> _people = [];
    private readonly Dictionary<(string Kind, int Ds3), int> _parts = [];
    private readonly HashSet<(string Kind, int Ds3)> _converted = [];
    private readonly Dictionary<int, byte[]> _hides = [];
    public List<string> Notes { get; } = [];

    public IReadOnlyDictionary<int, Face> Faces => _faces;
    public IReadOnlyDictionary<(string Kind, int Ds3), int> Parts => _parts;

    /// <summary>The FaceParam row of a DS3 person, or null when DS3's has none.</summary>
    public int? FaceOf(int ds3CharaInit) => _people.TryGetValue(ds3CharaInit, out var face) ? FaceBase + face : null;

    public static string PartPath(Kind kind, int number, bool lod) => $"/parts/{kind.Prefix}{kind.Offset + number:D4}{(lod ? "_l" : "")}.partsbnd.dcx";

    /// <summary>Plans the faces of the DS3 people <paramref name="charaInits"/> and the parts they need.</summary>
    /// <param name="erHas">Whether Elden Ring ships a file.</param>
    public static PeopleFaces Plan(PARAM ds3CharaInit, PARAM ds3Face, PARAM ds3Protector, IEnumerable<int> charaInits, Func<string, bool> erHas)
    {
        var plan = new PeopleFaces();
        foreach (var id in charaInits.Where(i => i > 0).Distinct().Order())
            if (ds3CharaInit[id] is { } person && PeopleArmour.Cell(person, "npcPlayerFaceGenId") is >= 0 and var face && ds3Face[face] is { } row)
            {
                if (Bytes(row) is { Length: RowSize } bytes)
                    plan.Add(id, new Face(face, row.Name ?? "", bytes));
                else
                    plan.Notes.Add($"DS3 face {face}: not {RowSize} bytes long; its people keep their stand-in's");
            }
        foreach (var row in ds3Protector.Rows)
            if (PeopleArmour.Cell(row, "equipModelCategory") == 5 && PeopleArmour.Ds3Hides(row) is { } hides)
                plan._hides[row.ID] = hides;
        plan.Number(erHas);
        return plan;
    }

    /// <summary>Adds a person and their face.</summary>
    public void Add(int ds3CharaInit, Face face)
    {
        _faces.TryAdd(face.Id, face);
        _people[ds3CharaInit] = face.Id;
    }

    /// <summary>Gives every hair, eyebrow and beard the faces name a number Elden Ring has no file for.</summary>
    public void Number(Func<string, bool> erHas)
    {
        foreach (var kind in Kinds)
        {
            int next = FirstPart;
            foreach (var part in _faces.Values.Select(f => (int)f.Row[kind.At]).Where(n => n > 0).Distinct().Order())
            {
                while (next <= LastPart && erHas(PartPath(kind, next, false)))
                    next++;
                if (next > LastPart)
                    Notes.Add($"{kind.Name} {part}: no number left; its people go without");
                else
                    _parts[(kind.Name, part)] = next++;
            }
        }
    }

    private static byte[] Bytes(PARAM.Row row) => [.. row.Cells.SelectMany(c => c.Value is byte[] many ? many : [System.Convert.ToByte(c.Value)])];

    // ---- The parts' models.

    /// <summary>
    /// The number a mesh of a DS3 hair or beard is shown and hidden by on Elden Ring. The hair pieces 60 to 65 keep
    /// theirs. 66 to 69 (long hair) can't: Elden Ring's chest armour hides those numbers, which DS3's never does. They
    /// and the beard's two pieces take numbers of the hair and beards of Elden Ring that no such person wears.
    /// </summary>
    public static int Mask(string kind, int ds3) => (kind, ds3) switch
    {
        ("hair", 66) => 74, ("hair", 67) => 75, ("hair", 68) => 76, ("hair", 69) => 80,
        ("beard", 1) => 78, ("beard", 2) => 79,
        _ => ds3,
    };

    /// <summary>One converted parts binder: DS3's model, textures and face shape files in the Elden Ring part's layout.</summary>
    public static BND4 ConvertBinder(Kind kind, BND4 source, BND4 template, int number, bool lod, HeadFit fit, IReadOnlyDictionary<string, ChrBlend.Ds3Draw> ds3Mtds,
        IReadOnlyDictionary<string, int> erBlendModes, List<ChrMaterial> materials, List<string>? stiff = null)
    {
        string Tag(int n) => $"{kind.Prefix.ToUpperInvariant()}{kind.Offset + n:D4}";
        var from = template.Files.First(f => FLVER2.Is(f.Bytes));
        var folder = from.Name[..(from.Name.Replace('/', '\\').LastIndexOf('\\') + 1)].Replace(Tag(kind.Template), Tag(number), StringComparison.OrdinalIgnoreCase);
        var model = source.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) ?? throw new InvalidDataException("the DS3 binder has no model");
        var textures = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3, Textures = [.. source.Files.Where(f => TPF.Is(f.Bytes)).SelectMany(f => TPF.Read(f.Bytes).Textures)] };
        var flver = FLVER2.Read(model.Bytes);
        // Long hair and plaits move (ClothPort). The cloth keeps DS3's places, up to 5 mm from where the fit moves the rest.
        var (hkx, lists) = ClothPort.FilesOf(source);
        var (cloth, moving, clothNote) = ClothPort.Prepare(hkx, lists, flver, mask => Mask(kind.Name, mask));
        if (cloth is null && clothNote is not null)
            stiff?.Add($"{Tag(number)}: {clothNote}");
        fit.Move(flver);
        var low = lod ? "_L" : "";
        materials.AddRange(ChrHair.Convert(flver, FLVER2.Read(from.Bytes), Tag(number) + low, textures, ds3Mtds, erBlendModes, mask => Mask(kind.Name, mask), moving));
        // The files that move the vertices with the face's sliders (.egm, .tri, .flver2tri) have the same IDs and format in both games.
        var files = source.Files.Where(f => f.ID < 100 && Path.GetExtension(f.Name) is ".egm" or ".tri" or ".flver2tri")
            .Select(f => new BinderFile(template.Files.FirstOrDefault(t => t.ID == f.ID)?.Flags ?? from.Flags, f.ID, $"{folder}{Tag(number)}{low}{Path.GetExtension(f.Name)}",
                Path.GetExtension(f.Name) == ".tri" ? fit.Move(f.Bytes) : f.Bytes)).ToList();
        files.Add(new BinderFile(template.Files.FirstOrDefault(f => TPF.Is(f.Bytes))?.Flags ?? from.Flags, 100, $"{folder}{Tag(number)}{low}.tpf", textures.Write()));
        files.Add(new BinderFile(from.Flags, 200, $"{folder}{Tag(number)}{low}.flver", flver.Write()));
        if (cloth is not null)
            files.AddRange(ClothPort.PartFiles(cloth, lists!, flver, from.Flags, folder, Tag(number)));
        template.Files = [.. files.OrderBy(f => f.ID)];
        return template;
    }

    /// <summary>Converts and writes the parts; returns the report line.</summary>
    public string WriteModels(PorterContext ctx, GameArchives ds3, GameArchives er, List<ChrMaterial> materials)
    {
        var ds3Mtds = ChrBlend.Ds3Mtds(ds3);
        var templates = Kinds.SelectMany(kind => new[] { false, true }.Select(lod => (Key: (kind.Name, lod), Path: PartPath(kind, kind.Template, lod))))
            .Where(t => er.Contains(t.Path)).ToDictionary(t => t.Key, t => er.ReadWithCompression(t.Path));
        var modes = BlendModes(er, templates.Values.Select(t => BND4.Read(t.Bytes)));
        var fit = HeadFit.Read(ds3, er);
        int written = 0;
        foreach (var ((name, part), number) in _parts)
        {
            var kind = Kinds.First(k => k.Name == name);
            try
            {
                foreach (var lod in new[] { false, true })
                {
                    if (!templates.TryGetValue((name, lod), out var template))
                        continue;
                    // A low-detail file DS3 doesn't have: Elden Ring gets the full one.
                    var path = PartPath(kind, part, lod);
                    var own = new List<ChrMaterial>();
                    var binder = ConvertBinder(kind, BND4.Read(ds3.Read(ds3.Contains(path) ? path : PartPath(kind, part, false))), BND4.Read(template.Bytes), number, lod, fit, ds3Mtds, modes, own, Notes);
                    File.WriteAllBytes(ctx.ModPath(MapPorter.ModParts(PartPath(kind, number, lod))), DcxPack.Compress(binder.Write(), template.Compression));
                    materials.AddRange(own);
                    written++;
                }
                _converted.Add((name, part));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Notes.Add($"{name} {part}: not converted ({e.GetType().Name}: {e.Message}); its people go without");
            }
        }
        return $"people faces: {written} files written for {_converted.Count} of {_parts.Count} DS3 hairs, eyebrows and beards";
    }

    /// <summary>The blend mode of each material the templates draw with.</summary>
    private static Dictionary<string, int> BlendModes(GameArchives er, IEnumerable<BND4> templates)
    {
        var wanted = templates.SelectMany(t => t.Files).Where(f => FLVER2.Is(f.Bytes)).SelectMany(f => FLVER2.Read(f.Bytes).Materials)
            .Select(m => ModelPort.MatbinName(m.MTD)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Explore.MaterialBinders.SelectMany(b => BND4.Read(er.Read(b)).Files))
            if (Path.GetFileNameWithoutExtension(ItemText.Leaf(file.Name)) is var name && wanted.Contains(name) && !modes.ContainsKey(name))
                modes[name] = MATBIN.Read(file.Bytes).Params.FirstOrDefault(p => p.Name == "g_BlendMode")?.Value is int mode ? mode : 0;
        return modes;
    }

    // ---- The rows.

    // FaceRangeParam's ends of each game's ranges, and the colours' gamma in Elden Ring: its skin rows only give skin
    // colours when a byte's value is taken to the power of 2.2.
    private static float Ds3(byte b, float low, float high) => low + (high - low) * b / 255;
    private static byte Er(float linear, float low, float high) => (byte)Math.Clamp(MathF.Round((MathF.Pow(MathF.Max(0, linear), 1 / 2.2f) - low) / (high - low) * 255), 0, 255);

    /// <summary>
    /// DS3 draws skin as <c>(sqrt(texture) + colour)^2</c>, the texture's middle being 0.328 before the colour is added.
    /// Elden Ring draws <c>texture * colour</c>, its textures' middle being 0.85 with the shader's own factors.
    /// </summary>
    public static byte Skin(byte ds3) => Er(MathF.Pow(MathF.Max(0, 0.328f + Ds3(ds3, -1, 1)), 2) / 0.85f, 0.1f, 0.9f);

    /// <summary>DS3 draws hair as <c>texture * colour^2</c>, Elden Ring as <c>texture * colour</c>, with the texture <see cref="ChrHair"/> made.</summary>
    public static byte Hair(byte ds3) => (byte)Math.Clamp(MathF.Round(ChrHair.ErColour(Ds3(ds3, 0.098f, 0.882f)) / 0.8f * 255), 0, 255);

    /// <summary>Lashes keep Elden Ring's model of the same number, whose texture is 11 times brighter than DS3's.</summary>
    public static byte Lash(byte ds3) => Er(MathF.Pow(Ds3(ds3, 0.098f, 0.882f), 2) * 0.053f / 0.6f, 0, 0.8f);

    // A DS3 eye's iris: (sqrt(texture) + colour * a)^2 over its texels is A + B * colour + C * colour^2. Eyes 3 to 5 are
    // blind ones, clouded from the pupil to the iris' edge; 6 is a dark one.
    private static readonly (float A, float B, float C) PlainEye = (0.0838f, 0.2303f, 0.1582f), DarkEye = (0.0123f, 0.0850f, 0.1584f);
    private static readonly (float A, float B, float C)[] BlindEye = [(0.3558f, 0.6829f, 0.3443f), (0.3051f, 0.6353f, 0.3443f), (0.1922f, 0.5022f, 0.3443f)];
    // The mean of the mask Elden Ring lays its iris colour on with.
    private const float ErIris = 0.5525f;
    /// <summary>The iris size at which Elden Ring's is as wide as DS3's (5.6 mm from the pupil's middle to the edge); its own people mostly have 220.</summary>
    public const int IrisScale = 245;

    public static bool Blind(byte eye) => eye is 3 or 4 or 5;

    /// <summary>An eye's colour channel: the iris', or a blind eye's cloud.</summary>
    public static byte Iris(byte eye, byte ds3, int channel)
    {
        var (a, b, c) = Blind(eye) ? BlindEye[channel] : eye == 6 ? DarkEye : PlainEye;
        float colour = Ds3(ds3, -0.451f, 0.412f);
        float seen = MathF.Max(0, a + b * colour + c * colour * colour);
        return Er(Blind(eye) ? seen : seen / ErIris, 0, 1);
    }

    /// <summary>What a row starts from: no make-up, stubble, scars, face paint or jewellery, and the skin's own gloss and pores.</summary>
    private static readonly (string Field, int Value)[] Plain =
    [
        ("skin_gloss", 128), ("skin_pores", 255), ("face_beard", 0), ("face_aroundEye", 0), ("face_cheek", 0), ("face_eyeLine", 0), ("face_eyeShadowDown", 0),
        ("face_eyeShadowUp", 0), ("face_lip", 0), ("body_hair", 0), ("accessories_partsId", 0), ("decal_partsId", 0), ("burn_scar", 0), ("eye_partsId", 0),
        ("override_eye_partsId", 0), ("override_eye_irisColor", 0), ("override_eye_cataract", 0), ("override_eye_cataractColor", 0), ("override_eye_scleraColor", 0), ("override_burn_scar", 0),
    ];

    /// <summary>Every field a DS3 face sets in an Elden Ring row.</summary>
    /// <param name="heads">The head numbers Elden Ring's own rows use.</param>
    /// <param name="part">The number of a DS3 hair, eyebrows or beard (by <see cref="Kind.Name"/>); 0 is none in both games.</param>
    public static IEnumerable<(string Field, int Value)> Fields(byte[] ds3, IReadOnlySet<int> heads, Func<string, int, int> part)
    {
        foreach (var plain in Plain)
            yield return plain;
        // Heads come in groups of ten, three ages to each; DS3's Gael has a fourth.
        int head = ds3[HeadAt];
        while (head % 10 > 0 && !heads.Contains(head))
            head--;
        yield return ("face_partsId", head);
        for (int c = 0; c < 3; c++)
        {
            char channel = "RGB"[c];
            yield return ($"skin_color_{channel}", Skin(ds3[SkinAt + c]));
            yield return ($"eyelash_color_{channel}", Lash(ds3[LashAt + 1 + c]));
            foreach (var kind in Kinds)
                yield return ($"{kind.Er}_color_{channel}", Hair(ds3[kind.At + 1 + c]));
            foreach (var (side, at) in new[] { ("L", EyeLAt), ("R", EyeRAt) })
            {
                int colour = Iris(ds3[at], ds3[at + 1 + c], c);
                yield return ($"eye{side}_irisColor_{channel}", colour);
                yield return ($"eye{side}_cataractColor_{channel}", colour);
                yield return ($"eye{side}_scleraColor_{channel}", 255);
            }
        }
        foreach (var (side, at) in new[] { ("L", EyeLAt), ("R", EyeRAt) })
        {
            yield return ($"eye{side}_cataract", Blind(ds3[at]) ? 255 : 0);
            yield return ($"eye{side}_irisScale", IrisScale);
            yield return ($"eye{side}_irisDistance", 128);
        }
        yield return ("eyelash_partsId", ds3[LashAt]);
        foreach (var kind in Kinds)
        {
            yield return ($"{kind.Er}_partsId", ds3[kind.At] == 0 ? 0 : part(kind.Name, ds3[kind.At]));
            // rootBlack 1: the texture alone gives the brightness (ChrHair). The shine is the one most of Elden Ring's people have.
            yield return ($"{kind.Er}_rootBlack", 255);
            yield return ($"{kind.Er}_whiteDensity", 0);
            yield return ($"{kind.Er}_shininess", 168);
        }
        for (int i = 0; i < Build.Length; i++)
            yield return ($"chrBodyScale{Build[i]}", ds3[BuildAt + i]);
        foreach (var (field, i) in new[] { "age", "gender", "caricatureGeometry", "caricatureTexture" }.Select((f, i) => (f, i)))
            yield return (field, ds3[AgeAt + i]);
        for (int at = GeoAt; at < TexAt; at++)
            yield return ($"faceGeoData{at - GeoAt:D2}", ds3[at]);
        for (int at = TexAt; at < AsymAt; at++)
            yield return ($"faceTexData{at - TexAt:D2}", ds3[at]);
        for (int at = AsymAt; at < AsymAt + 26; at++)
            yield return ($"faceGeoAsymData{at - AsymAt:D2}", ds3[at]);
    }

    /// <summary>Adds the faces' rows; returns the report line.</summary>
    public string WriteParams(ParamStore regulation) => WriteParams(regulation.Get("FaceParam") ?? throw new InvalidDataException("no FaceParam"));

    public string WriteParams(PARAM faceParam)
    {
        var template = faceParam.Rows.OrderBy(r => r.ID).First();
        var heads = faceParam.Rows.Select(r => PeopleArmour.Cell(r, "face_partsId")).ToHashSet();
        int rows = 0;
        var unknown = new HashSet<string>();
        foreach (var face in _faces.Values.Where(f => faceParam[FaceBase + f.Id] is null))
        {
            var row = PeopleArmour.CopyRow(faceParam, template, FaceBase + face.Id, face.Name);
            foreach (var (field, value) in Fields(face.Row, heads, (kind, ds3) => _converted.Contains((kind, ds3)) ? _parts[(kind, ds3)] : 0))
                if (!PeopleArmour.SetCell(row, field, value))
                    unknown.Add(field);
            faceParam.Rows.Add(row);
            rows++;
        }
        faceParam.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        if (unknown.Count > 0)
            Notes.Add($"FaceParam has no field {string.Join(", ", unknown.Order())}");
        return $"people faces: {rows} FaceParam rows (DS3 faces of {_people.Count} people)";
    }

    /// <summary>
    /// The row of the helm a person with a DS3 face wears: the helm's own (<paramref name="ds3Helm"/>'s ported row, or
    /// Elden Ring's bare head for 0), with DS3's flags for the pieces DS3's hair, eyebrows and beards are cut in. The
    /// player's rows keep Elden Ring's flags, which fit Elden Ring's hair. Null when there is no such row to copy.
    /// </summary>
    public int? HeadRow(PARAM protector, int ds3Helm)
    {
        int ds3 = ds3Helm > 0 ? ds3Helm : Ds3BareHead;
        int id = PeopleArmour.ProtectorBase + ds3 + HeadRowStep;
        if (protector[id] is not null)
            return id;
        if (protector[ds3Helm > 0 ? PeopleArmour.ProtectorBase + ds3Helm : ErBareHead] is not { } template || !_hides.TryGetValue(ds3, out var hides))
            return null;
        var row = PeopleArmour.CopyRow(protector, template, id, template.Name ?? "");
        foreach (var (er, hidden) in Flags(hides))
            PeopleArmour.SetCell(row, $"invisibleFlag_SexVer{er:D2}", hidden);
        protector.Rows.Add(row);
        return id;
    }

    /// <summary>
    /// Elden Ring's hide flags for a DS3 helm, by what each number is in the heads of both games (read off their models
    /// 2026-12-24): 0 the face down to the nose, with eyes and eyebrows; 1 in DS3 the face below it and the beard on it, in
    /// Elden Ring the jaw (1) and the mouth (2) on their own; 2 in DS3 the long beard; 3 the scalp and ears; 4 the neck. Hair
    /// is 60 to 69 (<see cref="Mask"/>).
    /// </summary>
    public static IEnumerable<(int Er, int Hidden)> Flags(byte[] ds3Hides)
    {
        foreach (var (er, ds3) in new[] { (0, 0), (1, 1), (2, 1), (3, 3), (4, 4) })
            yield return (er, ds3Hides[ds3]);
        for (int piece = 60; piece <= 69; piece++)
            yield return (Mask("hair", piece), ds3Hides[piece]);
        for (int piece = 1; piece <= 2; piece++)
            yield return (Mask("beard", piece), ds3Hides[piece]);
    }

    /// <summary>What DS3's helm rows hide (checks).</summary>
    public void Hides(int ds3Helm, byte[] flags) => _hides[ds3Helm] = flags;
}
