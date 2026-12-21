using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Adds ported weapons' names and descriptions to Elden Ring's English text. They go into the DLC02 item binder's
/// *_dlc02 text files, which ship almost empty, so no existing Elden Ring text is touched.
/// </summary>
public static class WeaponText
{
    private const string Binder = "/msg/engus/item_dlc02.msgbnd.dcx";
    private const int WeaponNameDlc02 = 410, WeaponCaptionDlc02 = 412;

    /// <summary>Adds the weapons' names and captions to <paramref name="run"/>'s text and returns the new names by weapon ID.</summary>
    public static Dictionary<int, string> Write(ItemPortRun run, IEnumerable<WeaponPlan> plans, PARAM erWeapons)
    {
        var erNames = ItemText.Load(run.ErArchives, "WeaponName");
        var ds3Captions = ItemText.Load(run.Ds3Archives, "WeaponCaption");
        var ids = erWeapons.Rows.Select(r => r.ID).ToHashSet();
        var added = new Dictionary<int, string>();

        foreach (var plan in plans.Where(p => p.Status == "port"))
        {
            var templateName = erNames.GetValueOrDefault(plan.TemplateId!.Value, plan.TemplateName ?? "");
            ds3Captions.TryGetValue(plan.Ds3Id, out var caption);
            for (int offset = 0; offset < 10000; offset += 100)
            {
                if (!ids.Contains(plan.NewId!.Value + offset))
                    continue;
                // Affinity names follow Elden Ring's own pattern: "Heavy Longsword" -> "Heavy Astora Straight Sword".
                var pattern = erNames.GetValueOrDefault(plan.TemplateId.Value + offset, templateName);
                var name = templateName.Length > 0 && pattern.Contains(templateName)
                    ? pattern.Replace(templateName, plan.Name)
                    : plan.Name;
                run.AddText("WeaponName_dlc02", plan.NewId.Value + offset, name);
                added[plan.NewId.Value + offset] = name;
                run.AddText("WeaponCaption_dlc02", plan.NewId.Value + offset, caption);
            }
        }
        return added;
    }

    /// <summary>
    /// Writes every item port's text into the DLC02 item binder's *_dlc02 files (which ship almost empty, so no Elden
    /// Ring text is touched) as one file in the mod. Files are found by name (WeaponName_dlc02.fmg ...); the binder IDs
    /// are only a fallback, since a wrong ID once put the names in another text file and the weapons showed none.
    /// </summary>
    public static void WriteMod(ItemPortRun run)
    {
        var (bytes, compression) = run.ErArchives.ReadWithCompression(Binder);
        var bnd = BND4.Read(bytes);
        int entries = 0;
        foreach (var (stem, texts) in run.Text.OrderBy(t => t.Key, StringComparer.OrdinalIgnoreCase))
        {
            BinderFile file;
            try
            {
                file = Fmg(bnd, stem, KnownIds.GetValueOrDefault(stem, -1));
            }
            catch (InvalidDataException e)
            {
                // One kind's text missing costs that kind its names, not every item port's.
                Console.WriteLine($"text: {e.Message}; {texts.Count} entries left out");
                continue;
            }
            var fmg = FMG.Read(file.Bytes);
            foreach (var (id, text) in texts.OrderBy(t => t.Key))
            {
                fmg.Entries.RemoveAll(e => e.ID == id);
                fmg.Entries.Add(new FMG.Entry(id, text));
                entries++;
            }
            fmg.Entries.Sort((a, b) => a.ID.CompareTo(b.ID));
            file.Bytes = fmg.Write();
        }
        File.WriteAllBytes(run.Ctx.ModPath("msg", "engus", "item_dlc02.msgbnd.dcx"), DcxPack.Compress(bnd.Write(), compression));
        Console.WriteLine($"text: {entries} entries in {run.Text.Count} item text files");
    }

    private static readonly Dictionary<string, int> KnownIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WeaponName_dlc02"] = WeaponNameDlc02, ["WeaponCaption_dlc02"] = WeaponCaptionDlc02,
    };

    private static BinderFile Fmg(BND4 bnd, string stem, int id) =>
        bnd.Files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)).Equals(stem, StringComparison.OrdinalIgnoreCase))
        ?? bnd.Files.FirstOrDefault(f => id >= 0 && f.ID == id)
        ?? throw new InvalidDataException($"{Binder} has no {stem}.fmg (ID {id})");
}
