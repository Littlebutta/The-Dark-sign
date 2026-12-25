using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The words across the screen when a fight ends: DS3's "HEIR OF FIRE DESTROYED" and "LORD OF CINDER FALLEN".
/// <para>Both games' event lines name a banner by number (2003[74] / 2003[12] "Handle Boss Defeat and Display Banner",
/// 2007[02] "Display Banner"), but not by the same numbers. Up to 2026-12-24 DS3's went over as they were, so no ported
/// boss had a banner, and the five Lords of Cinder (type 22) had Elden Ring's "MAP FOUND".</para>
/// <para>Read in the two programs (2026-12-24):</para>
/// <list type="bullet">
/// <item>DS3 1.15.2: a table of 23 at +0x4628c30, each with the banner's own name and its sound (1 VictoryAchieved
/// 888880000, 22 LoadOfCinderFallen 444444448). Its plain "Handle Boss Defeat" 2003[12] asks for type 1 (+0x7ad6db).</item>
/// <item>Elden Ring 2.7.2: a banner type becomes a FeTextEffectParam row (+0x577620: 15 to row 2, 17 to row 3...; any
/// other type, 1 and 8 among them, shows nothing), and the row names the look (a clip of the HUD), the words
/// (GR_MenuText) and the sound (a "v" sound). Types 23 and 24 lead to rows 18 and 19, which the game doesn't have.</item>
/// </list>
/// So DS3's two boss banners become rows 18 and 19 with DS3's words and sound, in the look of Elden Ring's own boss
/// banners, and every other type goes to Elden Ring's banner for the same thing.
/// </summary>
public static class Ds3Banners
{
    /// <summary>What DS3 shows for a boss, and for a Lord of Cinder.</summary>
    public const int BossDefeated = 1, LordOfCinder = 22;

    /// <summary>DS3's words, in Elden Ring's banner <paramref name="Type"/> (FeTextEffectParam row <paramref name="Row"/>).</summary>
    /// <param name="Look">The HUD clip (TextEffect_N): 3 is GREAT ENEMY FELLED's, 2 LEGEND FELLED's.</param>
    /// <param name="Sound">DS3's "v" sound for it.</param>
    public sealed record Own(int Ds3, int Type, int Row, short Look, string Text, int Sound)
    {
        public int TextId => MapText.Base + 331_300 + Row;
    }

    public static readonly IReadOnlyList<Own> All =
    [
        new(BossDefeated, 23, 18, 3, "HEIR OF FIRE DESTROYED", 888_880_000),
        new(LordOfCinder, 24, 19, 2, "LORD OF CINDER FALLEN", 444_444_448),
    ];

    /// <summary>The kind of the banners' sounds ("v"), and the sounds themselves (<see cref="SoundPort"/> ports them).</summary>
    public const int SoundKind = 7;
    public static IEnumerable<(int Kind, int Id)> Sounds => All.Select(b => (SoundKind, b.Sound));

    // DS3's name for the type: Elden Ring's banner with the same meaning (most have the same sound number too).
    private static readonly Dictionary<long, int> Same = new()
    {
        [2] = 2,    // YouDied: YOU DIED
        [5] = 5,    // TargetWasDestroyed: HOST VANQUISHED (444444441 in both)
        [6] = 2,    // YouDied, as a phantom
        [7] = 7,    // InvaderBanished: BLOODY FINGER VANQUISHED (444444440 in both)
        [12] = 31,  // MatchStart: COMMENCE
        [13] = 13,  // BonfireLit: LOST GRACE DISCOVERED (444444444 in both)
        [14] = 32,  // YouDraw: STALEMATE
        [15] = 33,  // YouWin: VICTORY
        [16] = 34,  // YouLose: DEFEAT
        [19] = 20,  // RedHunterOK: DUTY FULFILLED (444444446 in both)
        [20] = 20,  // BerserkerOK
    };

    /// <summary>Elden Ring's banner type for DS3's; 0 (no banner) for a type Elden Ring has nothing like.</summary>
    public static long Type(long ds3) => All.FirstOrDefault(b => b.Ds3 == ds3)?.Type ?? Same.GetValueOrDefault(ds3);

    /// <summary>DS3's "Handle Boss Defeat and Display Banner" (bank 2003), and whether its banner is one for a duty done in another's world.</summary>
    public const int BossLine = 74;
    public static bool Duty(long ds3) => ds3 is 19 or 20;

    public const string ParamName = "FeTextEffectParam", TextFile = "GR_MenuText";

    /// <summary>Writes the two rows (a second run writes the same).</summary>
    public static void AddRows(PARAM param)
    {
        foreach (var banner in All)
        {
            var row = param[banner.Row];
            if (row is null)
            {
                var basis = param[banner.Look] ?? throw new InvalidDataException($"{ParamName} has no row {banner.Look} to take the look from");
                row = MapSoundPlace.Copy(param, basis, banner.Row, $"[DS3] {banner.Text}");
                param.Rows.Add(row);
            }
            row["resId"].Value = banner.Look;
            row["textId"].Value = banner.TextId;
            row["seId"].Value = SoundPort.Number(banner.Sound);
        }
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
    }

    /// <summary>The port-maps step, after the events step: the rows, and the words in the mod's menu text.</summary>
    public static string Apply(PorterContext ctx, GameArchives er)
    {
        var regulation = ActionButtons.LoadRegulation(ctx);
        AddRows(regulation.Get(ParamName) ?? throw new InvalidDataException($"Elden Ring has no {ParamName}"));
        regulation.Save(ctx.ModPath("regulation.bin"));
        MapText.AddTo(ctx, er, ActionButtons.ModMenu, TextFile, All.ToDictionary(b => b.TextId, b => b.Text));
        return "boss banners: " + string.Join(", ", All.Select(b => $"{b.Text} (type {b.Type}, row {b.Row}, sound v{SoundPort.Number(b.Sound)})"));
    }
}
