using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Glowing DS3 character materials (an emissive texture: the Jailer's lantern c2230_weapon_e, all fifteen of the Soul
/// of Cinder's) on an Elden Ring material that glows. The plain character material (C[AMSN].spx) has no emissive
/// slot, so up to 1.0.326 they were drawn without their glow, and the only glow a ported Jailer showed was the cyan
/// lantern light and blue effect of its DS3 SpEffects (see <see cref="ScriptEffects"/>), not its orange lantern.
/// <para>The template is one of Elden Ring's own glowing character materials, found once per run: a C[...] MATBIN
/// that samples albedo, normal and emissive maps (and nothing the port can't fill), preferring the plain glowing
/// shader C[AMSN]_Glow, with the FLVER material and GX list its character uses for it. Its own numbers are replaced
/// by DS3's (<see cref="Ds3Glow"/>): white colours, so the glow is the colour of DS3's own emissive texture (the
/// Jailer's is orange), at DS3's strength. The weapon port does the same for weapons (<see cref="WeaponMaterials"/>).</para>
/// <para>A second one, on C[AMSN]_Glow[Int], is for the glow maps whose strength a SpEffect changes in a fight
/// (<see cref="Ds3Glow"/>): the Abyss Watchers' swords, Yhorm's machete, Friede's robe, the Demon Prince.</para>
/// </summary>
public static class ChrGlow
{
    /// <summary>A glowing Elden Ring character material: its MATBIN, sampler types, the FLVER material and GX list.</summary>
    public sealed record Template(string Matbin, string Shader, IReadOnlyList<string> Samplers, FLVER2.Material Material, FLVER2.GXList GX)
    {
        /// <summary>The same kind of material on the shader whose glow a SpEffect can change; null when none was found.</summary>
        public Template? Live { get; init; }
        public string? Sampler(string kind) => Samplers.FirstOrDefault(s => ModelPort.SlotKind(s) == kind);
    }

    private static readonly object Lock = new();
    private static Template? _found;
    private static bool _searched;

    /// <summary>The template, found once per run; null when glowing is off or Elden Ring has none the port can fill.</summary>
    public static Template? Find(GameArchives er)
    {
        lock (Lock)
        {
            if (_searched)
                return _found;
            _searched = true;
            try
            {
                var candidates = Candidates(er);
                bool live(MATBIN m) => ShaderOf(m).Equals(Ds3Glow.LiveShader, StringComparison.OrdinalIgnoreCase);
                _found = Search(er, candidates, "glowing DS3 materials stay plain");
                var second = Search(er, candidates.Where(c => live(c.Matbin)).ToList(), "a SpEffect changes no glow");
                _found = _found is null ? second : _found with { Live = second };
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"enemies: no glowing character material ({ChrPort.Describe(e)}); glowing DS3 materials stay plain");
            }
            return _found;
        }
    }

    /// <summary>How a candidate MATBIN ranks, or null when the port can't fill it (a sampler of a kind it has no texture for).</summary>
    public static int? Score(MATBIN matbin)
    {
        var kinds = matbin.Samplers.Select(s => ModelPort.SlotKind(s.Type)).ToList();
        if (kinds.Any(k => k is null) || !kinds.Contains("emissive") || !kinds.Contains("albedo") || !kinds.Contains("normal"))
            return null;
        var shader = ShaderOf(matbin);
        // 2026-11-11 survey of Elden Ring's 321 glowing character materials: 47 on C[AMSN]_Glow, all with the plain
        // character samplers plus an EmissiveMap; most have white colours and a full g_GlowScale.
        bool neutral = matbin.Params.Where(IsColour).All(p => ((float[])p.Value).Take(3).All(v => v == 1f))
                       && (matbin.Params.FirstOrDefault(p => p.Name == "g_GlowScale")?.Value is not float[] { Length: 4 } scale || scale[3] >= 0.5f);
        return (shader.Equals("C[AMSN]_Glow", StringComparison.OrdinalIgnoreCase) ? 4 : shader.StartsWith("C[AMSN]_Glow", StringComparison.OrdinalIgnoreCase) ? 2 : 0)
               + (kinds.Contains("metallic") ? 1 : 0) + (neutral ? 1 : 0);
    }

    private static string ShaderOf(MATBIN matbin) => Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath));

    private static List<(string Name, MATBIN Matbin, int Score)> Candidates(GameArchives er)
    {
        var candidates = new List<(string Name, MATBIN Matbin, int Score)>();
        foreach (var binder in Explore.MaterialBinders.Where(er.Contains))
            foreach (var f in BND4.Read(er.Read(binder)).Files)
            {
                var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name));
                if (!name.StartsWith("C[c", StringComparison.OrdinalIgnoreCase))
                    continue;
                var matbin = MATBIN.Read(f.Bytes);
                if (Score(matbin) is { } score)
                    candidates.Add((name, matbin, score));
            }
        return candidates;
    }

    private static Template? Search(GameArchives er, List<(string Name, MATBIN Matbin, int Score)> candidates, string without)
    {
        foreach (var (name, matbin, _) in candidates.DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(c => c.Score).ThenBy(c => c.Name, StringComparer.Ordinal).Take(40))
        {
            // C[c3570]_Body_Glow -> chr\c3570.chrbnd: the character that wears it, for the GX list it is drawn with.
            int close = name.IndexOf(']');
            if (close < 3 || !int.TryParse(name[3..close], out int chr))
                continue;
            var path = $"/chr/c{chr:D4}.chrbnd.dcx";
            if (!er.Contains(path))
                continue;
            foreach (var f in BND4.Read(er.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)))
            {
                var flver = FLVER2.Read(f.Bytes);
                var mat = flver.Materials.FirstOrDefault(m => ModelPort.MatbinName(m.MTD).Equals(name, StringComparison.OrdinalIgnoreCase));
                if (mat is null || mat.GXIndex < 0 || mat.GXIndex >= flver.GXLists.Count)
                    continue;
                var shader = ShaderOf(matbin);
                var template = new Template(name, shader, matbin.Samplers.Select(s => s.Type).ToList(), mat, flver.GXLists[mat.GXIndex]);
                Console.WriteLine($"enemies: glowing DS3 materials use Elden Ring's {name} ({shader}; samplers {string.Join(", ", template.Samplers)}; " +
                                  $"params {string.Join(", ", matbin.Params.Select(p => $"{p.Name}={Format(p.Value)}"))}; {candidates.Count} candidates)");
                return template;
            }
        }
        Console.WriteLine($"enemies: no glowing Elden Ring character material found ({candidates.Count} candidates); {without}");
        return null;
    }

    private static string Format(object? v) => v is Array a ? "[" + string.Join(" ", a.Cast<object>()) + "]" : v?.ToString() ?? "";

    /// <summary>
    /// A colour parameter of the glowing material (g_DiffuseMapColor, C_AMSN__Glow_snp_0_color_N, g_GlowScale: a tint on
    /// the albedo or the glow).
    /// </summary>
    public static bool IsColour(MATBIN.Param p) =>
        p.Value is float[] { Length: >= 3 } && (p.Name.Contains("color", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("colour", StringComparison.OrdinalIgnoreCase)
                                                || p.Name.Equals("g_GlowScale", StringComparison.OrdinalIgnoreCase));
}
