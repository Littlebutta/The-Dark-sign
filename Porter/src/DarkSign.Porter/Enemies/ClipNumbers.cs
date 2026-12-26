using System.Runtime.InteropServices;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's animation files hold invalid numbers (NaN) for some bones they hide: whoever exported them had shrunk a bone to
/// nothing, and what hangs on it has no place or size of its own then. Iudex Gundyr's death in his second form
/// (c5110 a001_010000) and the pose he lies in after it (a001_010001) do so for 90 bones, the whole head of the Pus of Man
/// among them, and those bones carry hit shapes. DS3 lives with it; none of the moves of the 19 characters of Elden Ring's own
/// that were looked at (2026-12-26) has such a number, so what its physics make of a hit shape that is nowhere is unknown.
/// <para>
/// A bone of that kind gets the number DS3's own files hide bones with, 0.01: a hundredth of its size, one centimetre from the
/// bone it hangs on (in the same clip everything else of the Pus of Man shrinks to 0.01 halfway through). It stays unseen, as
/// a bone that is nowhere is, and every rule of the game can reckon with it.
/// </para>
/// <para>
/// Both files keep a bone's way as curves between a smallest and a largest number, or as one number that never changes, all
/// plain 32-bit numbers. An invalid way is therefore a run of invalid numbers, which is what is looked for: a single word that
/// looks like one can also be two of the packed 16-bit steps in between. It is mended in DS3's file, before anything reads it,
/// so a clip without one keeps its saved conversion (<see cref="BuildCache"/>).
/// </para>
/// </summary>
public static class ClipNumbers
{
    /// <summary>What an invalid number becomes.</summary>
    public const float Hidden = 0.01f;

    /// <summary>The file with every run of invalid numbers mended, or the very same array when it has none.</summary>
    public static byte[] Mend(byte[] ds3Hkx, out int mended)
    {
        mended = 0;
        var made = ds3Hkx;
        var words = MemoryMarshal.Cast<byte, uint>(ds3Hkx.AsSpan(0, ds3Hkx.Length & ~3));
        for (int i = 0; i + 1 < words.Length; i++)
        {
            if (!Invalid(words[i]) || !Invalid(words[i + 1]))
                continue;
            if (ReferenceEquals(made, ds3Hkx))
                made = (byte[])ds3Hkx.Clone();
            for (; i < words.Length && Invalid(words[i]); i++, mended++)
                BitConverter.TryWriteBytes(made.AsSpan(i * 4, 4), Hidden);
        }
        return made;
    }

    /// <summary>The "no number" a processor answers a calculation without a result with, of either sign.</summary>
    private static bool Invalid(uint word) => word is 0xFFC00000 or 0x7FC00000;
}
