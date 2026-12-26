using System.Text;

namespace DarkSign.Porter;

/// <summary>
/// The samples of a DS3 sound bank by place. A DS3 event file names each wave twice: by its wave file and by the
/// how-manieth sample of the bank it is. The port goes by the file's name, which is the sample's name for nearly every
/// wave; where the bank has no sample of that name (written with other capitals, or renamed) the place finds it.
/// (The build report of 24 Dec: the sound the axe hollows' moves play most had an event and "no DS3 sample".)
/// </summary>
public sealed class SampleNames
{
    private readonly List<string> _names = [];
    private readonly HashSet<string> _known;

    /// <summary>The names in a plain FSB5 bank, in order; none when it has no name table.</summary>
    public SampleNames(byte[] fsb)
    {
        if (Fsb5.Is(fsb))
        {
            // The header as Fsb5.Read reads it: sample headers, then the names (one offset a sample, then the texts).
            int count = BitConverter.ToInt32(fsb, 8), namesSize = BitConverter.ToInt32(fsb, 16);
            int at = (BitConverter.ToInt32(fsb, 4) == 0 ? 0x40 : 0x3C) + BitConverter.ToInt32(fsb, 12);
            for (int i = 0; i < count && namesSize > 0; i++)
            {
                int start = at + BitConverter.ToInt32(fsb, at + 4 * i), end = start;
                while (end < fsb.Length && fsb[end] != 0)
                    end++;
                _names.Add(Encoding.ASCII.GetString(fsb, start, end - start));
            }
        }
        _known = new HashSet<string>(_names, StringComparer.Ordinal);
    }

    public int Count => _names.Count;

    /// <summary>The bank's name for a wave: its own when the bank has it, else that of the sample at its place; null when
    /// there is neither.</summary>
    public string? Of(string wave, Fev.Place place) =>
        _known.Contains(wave) ? wave : place.Index >= 0 && place.Index < _names.Count ? _names[place.Index] : null;
}
