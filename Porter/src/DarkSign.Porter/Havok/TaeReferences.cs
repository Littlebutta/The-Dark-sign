using System.Runtime.CompilerServices;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// A TAE entry that plays another entry (SoulsFormats' ImportOtherAnim, a reference). Both games follow it once, while they load the
/// character's files (DarkSoulsIII.exe 1.15.2 +0x828160, eldenring.exe 2.7.2 +0x1b51c0): up to 30 references in a row, and then
/// the entry's motion and its events are the other's. What stands beside the reference is never read: 696 of the 2,126 references
/// of DS3's player still hold events, mostly older copies, and 82 name a file that isn't the one they play. A reference below zero, or
/// to an entry no file has, is none: the entry plays what it holds.
/// </summary>
internal static class TaeReferences
{
    private const int MostHops = 30;

    /// <summary>The entry that is really played, and its section. IDs are section * 1,000,000 + entry.</summary>
    public static (int Section, TAE.Animation Entry) Follow(int section, TAE.Animation entry, Func<int, TAE?> file)
    {
        for (int hop = 0; hop < MostHops && entry.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim { ImportFromAnimID: >= 0 and var id }; hop++)
        {
            if (file(id / 1_000_000)?.Animations.FirstOrDefault(a => a.ID == id % 1_000_000) is not { } other)
                break;
            (section, entry) = (id / 1_000_000, other);
        }
        return (section, entry);
    }

    private static readonly ConditionalWeakTable<BND4, Dictionary<int, TAE?>> Files = [];

    /// <summary>A section's TAE file in a character's binder, read once; null when there is none (both games ship a few empty ones).</summary>
    public static TAE? File(BND4 binder, int section)
    {
        var read = Files.GetOrCreateValue(binder);
        if (read.TryGetValue(section, out var tae))
            return tae;
        TAE.ValidateEventBank = false;
        var file = binder.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals($"a{section:D2}.tae", StringComparison.OrdinalIgnoreCase));
        return read[section] = file is { Bytes.Length: > 0 } ? TAE.Read(file.Bytes) : null;
    }

    /// <summary>
    /// Gives an Elden Ring entry a ported move is built on the events the game would play, when it is a reference: copies, in
    /// groups of its own. Returns whether it was one.
    /// </summary>
    public static bool TakeEvents(TAE.Animation anim, int section, BND4 main)
    {
        if (anim.MiniHeader is not TAE.Animation.AnimMiniHeader.ImportOtherAnim)
            return false;
        var (_, entry) = Follow(section, anim, s => File(main, s));
        if (ReferenceEquals(entry, anim))
            return false;
        var groups = new Dictionary<TAE.EventGroup, TAE.EventGroup>(ReferenceEqualityComparer.Instance);
        TAE.EventGroup Own(TAE.EventGroup group) => groups.TryGetValue(group, out var copy) ? copy : groups[group] = group.GetClone();
        anim.EventGroups = [.. (entry.EventGroups ?? []).Select(Own)];
        anim.Events = [.. entry.Events.Select(e => new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, (byte[])e.GetParameterBytes(false).Clone(), false)
            { Group = e.Group is null ? null : Own(e.Group) })];
        return true;
    }
}
