using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3 characters nobody sees that fight all the same: the model has bones and dummy points but no meshes, and the
/// character has moves, attack rows and a battle script of its own. DS3's bosses and casters use them to attack from
/// somewhere else than their own body. The map's script puts the helper on the caster (warp to its dummy point, copy its
/// target) the moment the caster's move calls for it, and the helper then does the attack:
/// <list type="bullet">
/// <item>c3071, the Demon Cleric's fire orbs (Catacombs, Smouldering Lake; event 20005440);</item>
/// <item>c5021 and c5022, the Demon Prince's great orb, beam and falling fire (event 15005825);</item>
/// <item>c6281, the spirits the Judicator Giants call (events 15105310 to 15105320);</item>
/// <item>c5251, the younger prince's health and miracles once he rides on his brother's back.</item>
/// </list>
/// Up to the full build b1224c they stood on Elden Ring's talk dummy (<see cref="ChrPort.UnseenTemplate"/>), which has
/// no moves and no goals, so none of these attacks ever came. They are now built like every other character, on a model
/// with nothing to draw: Elden Ring's own c0000 is one (488 bones, 513 dummy points, no mesh, material or GX list).
/// </summary>
public static partial class UnseenHelpers
{
    /// <summary>The unseen characters that are no helpers: people (c0000, dressed by their equipment), the talk dummy and the group leader (<see cref="GroupLeaders"/>).</summary>
    private static readonly HashSet<int> Others = [0, GroupLeaders.Ds3Chr, 1000];

    [GeneratedRegex(@"^a\d{3}_003\d{3}\.hkx$", RegexOptions.IgnoreCase)]
    private static partial Regex AttackLeaf();

    /// <summary>Whether an animation binder holds attacks (3000 to 3999, what both games' battle scripts ask for).</summary>
    public static bool HasAttacks(IEnumerable<string> animationFiles) => animationFiles.Any(f => AttackLeaf().IsMatch(ItemText.Leaf(f)));

    /// <summary>Whether DS3 gives a character with nothing to draw attacks of its own (its own binder, not its base character's).</summary>
    public static bool Is(GameArchives ds3, int chr)
    {
        var path = $"/chr/c{chr:D4}.anibnd.dcx";
        if (Others.Contains(chr) || !ds3.Contains(path))
            return false;
        try
        {
            return HasAttacks(BND4.Read(ds3.Read(path)).Files.Select(f => f.Name));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>
    /// A DS3 model with nothing to draw as an Elden Ring one: DS3's bones and dummy points (where its bullets leave)
    /// under <paramref name="template"/>'s header, without a mesh, material, layout or GX list, as Elden Ring's c0000 is.
    /// </summary>
    public static void Convert(FLVER2 flver, FLVER2 template)
    {
        flver.Header = template.Header;
        // What a model without a vertex has in both games' c0000: a box nothing is in.
        flver.Header.BoundingBoxMin = new(float.MaxValue);
        flver.Header.BoundingBoxMax = new(float.MinValue);
        flver.Meshes.Clear();
        flver.Materials.Clear();
        flver.GXLists.Clear();
        flver.BufferLayouts.Clear();
        ChrModel.SetNodeFlags(flver);
        flver.Skeletons = new FLVER2.SkeletonSet { BaseSkeleton = ChrModel.SkeletonFromNodes(flver), AllSkeletons = ChrModel.SkeletonFromNodes(flver) };
    }

    /// <summary>
    /// Leaves a texture file its smallest texture, called <paramref name="name"/>: nothing draws the template's, and the
    /// game finds textures by name across every character it has loaded. Returns how many went.
    /// </summary>
    public static int Trim(TPF tpf, string name)
    {
        if (tpf.Textures.Count == 0)
            return 0;
        var kept = tpf.Textures.MinBy(t => t.Bytes.Length)!;
        kept.Name = name;
        return tpf.Textures.RemoveAll(t => t != kept);
    }
}
