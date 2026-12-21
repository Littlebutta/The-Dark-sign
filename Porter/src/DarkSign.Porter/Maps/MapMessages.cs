using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's ground messages: the orange developer messages its maps place by hand (MSB Message regions, named
/// "ヒント血文字" = hint blood message; the High Wall has two, 3000 by the gate and 3001 in the great hall). Each
/// names its words by a short text number in DS3's blood message text (血文字), and Elden Ring's Message region
/// does the same with its own BloodMsg text (its developer messages are BloodMsg 2000-2040 and 7000-7200, its
/// templates 10000-10024 and its words 30000-32045; English 1.x text, elden-ring-data/msg).
/// <para>
/// The number is a 16-bit field, so the 1,000,000,000 + N rule of the other DS3 text (<see cref="MapText.Base"/>)
/// can't be used. A DS3 message number N (1..<see cref="MaxDs3Id"/>) is <see cref="Offset"/> + N instead: Elden
/// Ring's BloodMsg has nothing from 20,000 to 29,999, so no Elden Ring message changes, and the map step and the
/// text step find the number without a shared table. The text step (<see cref="WriteText"/>) writes DS3's
/// blood message text there in the mod's menu binder, and reports any number Elden Ring's own text already holds.
/// </para>
/// <para>
/// The settings Elden Ring added to the region (an event flag that must be on, an effect, a character drawn with
/// the message) are copied from a message in the host map when it has one; otherwise "none": flag 0 (always shown),
/// no character (-1).
/// </para>
/// </summary>
public static class MapMessages
{
    /// <summary>Elden Ring BloodMsg number of DS3 message 0.</summary>
    public const int Offset = 20_000;

    /// <summary>
    /// Largest DS3 message number moved: 20,000-29,999 is empty in Elden Ring's BloodMsg, 30,000 up are its words
    /// (in the base binder, which the DLC02 file can't see, so a clash there would go unnoticed).
    /// </summary>
    public const int MaxDs3Id = 9_999;

    /// <summary>The Elden Ring message number of a DS3 one, or null when it has none (0 or less, or too big).</summary>
    public static short? MessageId(int ds3Id) => ds3Id is > 0 and <= MaxDs3Id ? (short)(Offset + ds3Id) : null;

    /// <summary>Whether an Elden Ring BloodMsg number is in the range DS3's messages move to.</summary>
    public static bool IsOurs(int id) => id > Offset && id <= Offset + MaxDs3Id;

    /// <summary>Fills an Elden Ring message from DS3's (and the Elden Ring-only settings from the template).</summary>
    public static void Apply(MSBE.Region.Message region, MSB3.Region.Message ds3, short id, MSBE.Region.Message? template)
    {
        region.MessageID = id;
        region.UnkT02 = ds3.UnkT02;
        region.Hidden = ds3.Hidden;
        region.EnableEventFlagID = 0;
        if (template is not null)
        {
            region.UnkT08 = template.UnkT08;
            region.MessageSfxID = template.MessageSfxID;
            // A character drawn with the message is the template's own scene: never copied.
            region.CharacterModelName = template.CharacterModelName > 0 ? -1 : template.CharacterModelName;
            region.NPCParamID = template.CharacterModelName > 0 ? -1 : template.NPCParamID;
            region.AnimationID = template.CharacterModelName > 0 ? -1 : template.AnimationID;
            region.CharaInitParamID = template.CharacterModelName > 0 ? -1 : template.CharaInitParamID;
        }
        else
        {
            region.UnkT08 = 0;
            region.MessageSfxID = 0;
            region.CharacterModelName = -1;
            region.NPCParamID = -1;
            region.AnimationID = -1;
            region.CharaInitParamID = -1;
        }
    }

    /// <summary>The host map's message to copy Elden Ring's settings from: one with no character drawn, else any.</summary>
    public static MSBE.Region.Message? Template(MSBE host) =>
        host.Regions.Messages.FirstOrDefault(m => m.CharacterModelName <= 0) ?? host.Regions.Messages.FirstOrDefault();

    // 血文字 = blood message (DS3 names its text files in Japanese).
    private static readonly string[] Ds3Names = ["血文字", "BloodMsg"];

    /// <summary>
    /// Writes DS3's blood message text that the moved numbers name into BloodMsg of the mod's menu binder (ours from
    /// an earlier run replaced; Elden Ring's own text is never changed). Returns the port log line.
    /// </summary>
    public static string WriteText(PorterContext ctx, GameArchives ds3, GameArchives er, string[] ds3Binders)
    {
        try
        {
            var (own, _, ownFiles) = MapText.LoadDs3(ds3, ds3Binders, Ds3Names);
            var modPath = ctx.ModPath(MapPorter.ModParts(ActionButtons.ModMenu));
            var (vanilla, compression) = er.ReadWithCompression(ActionButtons.ModMenu);
            var binder = BND4.Read(File.Exists(modPath) ? DCX.Decompress(File.ReadAllBytes(modPath)) : vanilla);
            var file = MapText.Target(binder, "BloodMsg") ?? throw new InvalidDataException($"{ItemText.Leaf(ActionButtons.ModMenu)} has no BloodMsg file");
            // Elden Ring's own numbers in that file (from the game's copy): never replaced, and reported if DS3's would land there.
            var vanillaFile = MapText.Target(BND4.Read(vanilla), "BloodMsg");
            var erOwn = vanillaFile is null ? new HashSet<int>() : FMG.Read(vanillaFile.Bytes).Entries.Select(e => e.ID).ToHashSet();
            var fmg = FMG.Read(file.Bytes);
            var (added, clashes) = Merge(fmg, own, erOwn);
            file.Bytes = fmg.Write();
            Directory.CreateDirectory(Path.GetDirectoryName(modPath)!);
            File.WriteAllBytes(modPath, DcxPack.Compress(binder.Write(), compression));
            return $"map text: ground messages: {added} of DS3's blood message texts ({(ownFiles.Count == 0 ? "NO DS3 FILE FOUND BY NAME" : string.Join(", ", ownFiles))}) "
                   + $"in {ItemText.Leaf(file.Name)} at {Offset:N0} + the DS3 number"
                   + (clashes.Count > 0 ? $"; WARN {clashes.Count} numbers are Elden Ring's own text and keep it ({string.Join(" ", clashes.Take(20))})" : "");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return $"map text: ground messages: FAILED ({ex.Message}); DS3's ground messages show no words";
        }
    }

    /// <summary>Adds DS3's texts at <see cref="Offset"/> + N, replacing ours from an earlier run and skipping Elden Ring's numbers.</summary>
    public static (int Added, List<int> Clashes) Merge(FMG target, IReadOnlyDictionary<int, string> ds3, IReadOnlySet<int> erOwn)
    {
        target.Entries.RemoveAll(e => IsOurs(e.ID) && !erOwn.Contains(e.ID));
        int added = 0;
        var clashes = new List<int>();
        foreach (var (ds3Id, words) in ds3.OrderBy(t => t.Key))
        {
            if (MessageId(ds3Id) is not { } id)
                continue;
            if (erOwn.Contains(id))
            {
                clashes.Add(id);
                continue;
            }
            target.Entries.Add(new FMG.Entry(id, words));
            added++;
        }
        target.Entries.Sort((a, b) => a.ID.CompareTo(b.ID));
        return (added, clashes);
    }
}
