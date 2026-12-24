using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3 character materials that are see-through: their DS3 material file (MTD) blends them (g_BlendMode 2 alpha,
/// 3 modulate, 4 additive) instead of drawing them solid. Up to 1.0.567 every plain ported material was written with
/// g_BlendMode 0 and, unless its MTD's name said "_e"/"_al"/"_alp", no alpha cut: the Dancer of the Boreal Valley's
/// veil, waist cloth and shoulder cloth (c5270[Veil].mtd / c5270[Veil]_cloth.mtd, g_BlendMode 2, no depth write) drew
/// as one solid white sheet. The 2026-11-21 survey of DS3's 165 character models found 14 such MTDs used 26 times
/// (blend 2: C[ARSN]_al, _al_Decal, _al_hair, the Ghost, Veil and P[ARSN]_al ones; 3: c6232_modulate; 4: C[ARSN]_Add,
/// C[ARSN]_Add_Cloth_Decal), so every one of those characters (c1480/c1490 ghosts, c2030/c2040, c2170/c2230 veils,
/// c5180, c5270, c6020, c6090, c6100, c6120/c6121, c6232, c6240, c6250, c6310, c6330/c6331, c1391) had the same fault.
/// <para>The blend mode and alpha cut now come from DS3's own MTD (/mtd/allmaterialbnd.mtdbnd.dcx), not its name.
/// A blended material is a copy of Elden Ring's plain see-through character material (shader C[AMSN]_Alpha: the same
/// albedo / metallic / normal samplers as the plain C[AMSN], g_BlendMode 2; vanilla C[c2180]_Eyebrow_Transparence),
/// found once per run, and given DS3's blend mode (modulate becomes alpha: Elden Ring's characters never modulate),
/// DS3's choice whether it hides what is drawn after it (g_GX_bDisableDepthWrite), and an alpha cut of at least 1, so
/// fully clear texels are not drawn at all. A DS3 MTD that cuts by alpha (g_AlphaRef above 0 with blend 0:
/// C[ARSN]_e_Decal's 128) is cut out whatever its name.</para>
/// <para>Up to 1.0.111x the copy was made from C[c2100]_BD_MeshDecal, the first of that shader by name and the only
/// one of Elden Ring's materials with g_GX_bMeshDecal: a blood stain, blended into the surface behind it instead of drawn
/// in front of it, with a GX list that says the same (GX00's third number is 2). So the see-through parts of DS3's
/// characters, armour and weapons coloured the wall or the ground behind them, and were gone in front of the sky.</para>
/// </summary>
public static class ChrBlend
{
    public const string MtdBinder = "/mtd/allmaterialbnd.mtdbnd.dcx";

    /// <summary>The plain see-through shader of Elden Ring's characters.</summary>
    public const string AlphaShader = "C[AMSN]_Alpha";

    /// <summary>
    /// How DS3 draws one material: its MTD's g_BlendMode, the two values of its g_AlphaRef (the alpha below which a
    /// pixel is not drawn, and how far a screen pattern spreads that line), and whether the MTD cuts out by alpha some
    /// other way (<see cref="CutsOut"/>: a hair or edge shader, or an alpha-test switch). <paramref name="Emission"/> and
    /// <paramref name="Bloom"/> are what the file says of a glowing material (<see cref="Ds3Glow.Read"/>), <paramref name="Layers"/>
    /// how its shader mixes two layers (<see cref="ChrLayers"/>), <paramref name="Ghost"/> a ghost's outline (<see cref="ChrGhost"/>),
    /// <paramref name="NoDepth"/> whether it leaves the depth alone, so that it never hides what is drawn after it.
    /// </summary>
    public readonly record struct Ds3Draw(int BlendMode, int AlphaRef, bool CutOut = false, int AlphaSpread = 0, float Emission = 1, float Bloom = 0,
        ChrLayers.Mix Layers = ChrLayers.Mix.None, ChrGhost.Edge? Ghost = null, bool NoDepth = false)
    {
        /// <summary>The name of the DS3 shader that draws it ("GXFlver_ColDifSpcBumpDOL"), "" when the file names none.</summary>
        public string Shader { get; init; } = "";

        /// <summary>The cut of a material DS3 cuts out without a g_AlphaRef (its hair): Elden Ring's own hair and fur use 50.</summary>
        public const int DefaultCut = 50;

        /// <summary>
        /// The g_AlphaRef a solid, cut-out copy gets: DS3's own. Both games' shaders make the same test with it
        /// (GXFlver_ColDifSpcBumpIbl_Bloody_Gbuf_[A] and C[AMSN]_Gbuf_[A], read 2026-12-24): a pixel is dropped when
        /// alpha + pattern * spread is under the first value. 40 of DS3's character MTDs cut at 128 (every C[ARSN]_e
        /// one), 13 at 50 (fur, the Df and P[ARSN]_SSS ones), C[ARSN]_di at 255 with a spread of 255 (a dither). Up to
        /// 1.0.1110 all were cut at 50, which drew hair, fur and torn cloth thicker and harder edged than DS3's.
        /// </summary>
        public (int Ref, int Spread) Cut => AlphaRef > 0 ? (AlphaRef, AlphaSpread) : (DefaultCut, 0);

        /// <summary>Drawn see-through (alpha, modulate or additive blending).</summary>
        public bool Blended => BlendMode is 2 or 3 or 4 or 5 or 6 or 7 or 8;

        /// <summary>The blend mode its Elden Ring copy gets: modulate (3) becomes alpha (2), additive (4) stays.</summary>
        public int ErBlendMode => BlendMode == 4 ? 4 : 2;

        /// <summary>Cut out by alpha while drawn solid.</summary>
        public bool AlphaTested => !Blended && (BlendMode == 1 || AlphaRef > 0 || CutOut);
    }

    /// <summary>The key both a FLVER's MTD path and an MTD binder entry are looked up by: leaf, no extension, no spaces, lower case.</summary>
    public static string Key(string mtd) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(mtd.Replace('/', '\\'))).Replace(" ", "").ToLowerInvariant();

    private static readonly object Lock = new();
    private static IReadOnlyDictionary<string, Ds3Draw>? _mtds;
    private static bool _searched;
    private static ChrGlow.Template? _template;

    /// <summary>DS3's character MTDs by <see cref="Key"/>, read once per run (empty when blending is off or the binder can't be read).</summary>
    public static IReadOnlyDictionary<string, Ds3Draw> Ds3Mtds(GameArchives ds3)
    {
        lock (Lock)
        {
            if (_mtds is not null)
                return _mtds;
            var table = new Dictionary<string, Ds3Draw>(StringComparer.Ordinal);
            try
            {
                foreach (var f in BND4.Read(ds3.Read(MtdBinder)).Files)
                {
                    MTD mtd;
                    try { mtd = MTD.Read(f.Bytes); }
                    catch (Exception e) when (e is not OutOfMemoryException) { continue; }
                    table.TryAdd(Key(f.Name), Read(mtd, f.Name));
                }
                Console.WriteLine($"enemies: {table.Count} DS3 MTDs read, {table.Values.Count(d => d.Blended)} of them blended, "
                                  + $"{table.Values.Count(d => d.AlphaTested)} cut out by alpha ({table.Values.Count(d => d.AlphaTested && d.AlphaRef <= 0 && d.BlendMode != 1)} by their hair/edge shader or alpha-test switch alone)");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"enemies: DS3 MTDs not read ({ChrPort.Describe(e)}); see-through DS3 materials are drawn solid");
            }
            return _mtds = table;
        }
    }

    public static Ds3Draw Read(MTD mtd, string name = "")
    {
        int blend = 0, alphaRef = 0, alphaSpread = 0;
        bool alphaSwitch = false, noDepth = false;
        foreach (var p in mtd.Params)
            if (p.Name == "g_BlendMode" && p.Value is int b)
                blend = b;
            else if (p.Name == "g_AlphaRef" && p.Value is int[] { Length: > 0 } r)
                (alphaRef, alphaSpread) = (r[0], r.Length > 1 ? r[1] : 0);
            else if (p.Name == "g_GX_bDisableDepthWrite" && p.Value is bool off)
                noDepth = off;
            else if (p.Name.Contains("AlphaTest", StringComparison.OrdinalIgnoreCase) && p.Value is true or int and > 0)
                alphaSwitch = true;
        var (emission, bloom) = Ds3Glow.Read(mtd);
        return new Ds3Draw(blend, alphaRef, alphaSwitch || CutsOut(mtd.ShaderPath ?? "") || CutsOut(name), alphaSpread, emission, bloom, ChrLayers.MixOf(mtd.ShaderPath), ChrGhost.Read(mtd), noDepth)
            { Shader = Path.GetFileNameWithoutExtension(ItemText.Leaf((mtd.ShaderPath ?? "").Replace('/', '\\'))) };
    }

    /// <summary>
    /// A DS3 shader or MTD name whose material cuts out by alpha although its g_BlendMode is 0 and it has no
    /// g_AlphaRef: hair ("hair" anywhere: hair cards, beards, manes) and edge shaders ("_e" / "_Edge" / "_Alp" /
    /// "_al" after the bracket, <see cref="ChrModel.IsAlphaTested"/>). DS3's hair shader cuts its strand cards out
    /// itself, so its MTDs need no g_AlphaRef; Elden Ring's plain character shader only cuts out when g_AlphaRef is set.
    /// Up to 1.0.792 such materials were written solid: every texel of a hair card drew, the Fire Keeper's and Father
    /// Ariandel's hair showed as flat ribbons (2026-11-30).
    /// </summary>
    public static bool CutsOut(string mtdOrShader)
    {
        var leaf = Path.GetFileNameWithoutExtension(ItemText.Leaf(mtdOrShader.Replace('/', '\\')));
        return leaf.Contains("hair", StringComparison.OrdinalIgnoreCase) || (leaf.Length > 0 && ChrModel.IsAlphaTested(leaf));
    }

    /// <summary>How a MATBIN ranks as the see-through template, or null when it isn't one the port can fill.</summary>
    public static int? Score(MATBIN matbin)
    {
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? ""));
        if (!shader.Equals(AlphaShader, StringComparison.OrdinalIgnoreCase) || IsMeshDecal(matbin))
            return null;
        var kinds = matbin.Samplers.Select(s => ModelPort.SlotKind(s.Type)).ToList();
        if (kinds.Any(k => k is null) || !kinds.Contains("albedo"))
            return null;
        return (kinds.Contains("normal") ? 2 : 0) + (kinds.Contains("metallic") ? 1 : 0);
    }

    // A stain on the surface behind it. Of Elden Ring's materials only C[c2100]_BD_MeshDecal is one: c2100's blood.
    private static bool IsMeshDecal(MATBIN matbin) => matbin.Params.Any(p => p.Name == "g_GX_bMeshDecal" && p.Value is true);

    /// <summary>
    /// Elden Ring's see-through character material as a template, or null when none of these is one. Its GX list is the
    /// one Elden Ring draws its own see-through materials with, the same as a solid one's (all 36 of the staged models
    /// and parts, 2026-12-24; hair and brows only have another draw order in it).
    /// </summary>
    public static ChrGlow.Template? TemplateOf(IEnumerable<(string Name, MATBIN Matbin)> materials) =>
        materials.Select(m => (m.Name, m.Matbin, Score: Score(m.Matbin))).Where(m => m.Score is not null)
            .OrderByDescending(m => m.Score).ThenBy(m => m.Name, StringComparer.Ordinal)
            .Select(m => new ChrGlow.Template(m.Name, AlphaShader, m.Matbin.Samplers.Select(s => s.Type).ToList(),
                new FLVER2.Material { Name = m.Name, MTD = m.Matbin.SourcePath }, [new FLVER2.GXItem("GX00", 102, Maps.MapLayeredMaterials.Gx00())]))
            .FirstOrDefault();

    /// <summary>Elden Ring's see-through character material, found once per run; null when there is none.</summary>
    public static ChrGlow.Template? Find(GameArchives er)
    {
        lock (Lock)
        {
            if (_searched)
                return _template;
            _searched = true;
            try
            {
                _template = TemplateOf(Explore.MaterialBinders.Where(er.Contains).SelectMany(binder => BND4.Read(er.Read(binder)).Files)
                    .Select(f => (Name: Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)), File: f))
                    .Where(f => f.Name.StartsWith("C[c", StringComparison.OrdinalIgnoreCase)).Select(f => (f.Name, MATBIN.Read(f.File.Bytes))));
                Console.WriteLine(_template is null ? "enemies: no see-through Elden Ring character material found; see-through DS3 materials are drawn solid"
                    : $"enemies: see-through DS3 materials use Elden Ring's {_template.Matbin} (samplers {string.Join(", ", _template.Samplers)})");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"enemies: no see-through character material ({ChrPort.Describe(e)}); see-through DS3 materials are drawn solid");
            }
            return _template;
        }
    }
}
