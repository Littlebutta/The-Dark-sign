namespace DarkSign.Porter;

/// <summary>
/// "fsb-decode-check &lt;file.fsb&gt;...": decodes every sample of DS3 sound banks with both Vorbis decoders and prints,
/// per sample, the channels, length and the share of samples pinned at full scale for each, and how far the two
/// are apart. A garbled decode shows as the two far apart, with a clipped share of a percent or more where the other decoder has next to none
/// (NVorbis on DS3's 8-channel cutscene tracks, fdp_rm*.fsb: see <see cref="Fsb5.DecodePcm"/>). The files are read
/// from the paths given (DS3 keeps its banks loose in Game\sound), so the command needs no game setup.
/// </summary>
public static class FsbDecodeCheck
{
    public static int Run(IReadOnlyList<string> paths)
    {
        int bad = 0, total = 0, disagree = 0;
        foreach (var path in paths)
        {
            var bytes = File.ReadAllBytes(path);
            var fsb = Fsb5.Read(Fsb5.Decrypt(bytes) ?? bytes);
            Console.WriteLine($"{Path.GetFileName(path)}: {fsb.Samples.Count} samples");
            foreach (var s in fsb.Samples)
            {
                total++;
                string line = $"  {s.Name} {s.Channels} ch {s.Rate} Hz {(s.Rate > 0 ? (double)s.Frames / s.Rate : 0):0.0} s setup {s.SetupCrc:X8}: ";
                if (VorbisSetups.Find(s.SetupCrc) is not { } setup)
                {
                    bad++;
                    Console.WriteLine(line + "NO SETUP HEADER");
                    continue;
                }
                var ogg = Fsb5.ToOgg(s, setup);
                var stb = Fsb5.DecodeStb(ogg, s.Channels);
                List<short>? nv = null;
                string nvNote = "";
                try { nv = Fsb5.DecodeNVorbis(ogg, s); }
                catch (Exception e) when (e is not OutOfMemoryException) { nvNote = e.Message; }
                short[] used;
                try { used = Fsb5.DecodePcm(s); }
                catch (Exception e) when (e is not OutOfMemoryException) { used = []; nvNote += " / decode: " + e.Message; }
                double clip = Maps.CutsceneSound.ClippedShare(used);
                // Usable: something decoded, and by stb_vorbis whenever the sample has more than two channels (NVorbis,
                // the fallback, garbles those).
                bool ok = used.Length > 0 && (stb is not null || s.Channels <= 2);
                if (!ok)
                    bad++;
                long apart = 0;
                if (stb is not null && nv is not null)
                    for (int i = 0; i < Math.Min(stb.Count, nv.Count); i++)
                        apart = Math.Max(apart, Math.Abs(stb[i] - nv[i]));
                if (apart > 64)
                    disagree++;
                Console.WriteLine(line + $"{(ok ? "ok" : "BAD")}, {used.Length / Math.Max(1, s.Channels)} of {s.Frames} frames, clipped {clip:P4}; "
                    + $"stb_vorbis {(stb is null ? "refused" : $"clipped {Maps.CutsceneSound.ClippedShare([.. stb]):P4}")}, "
                    + $"NVorbis {(nv is null ? "failed (" + nvNote + ")" : $"clipped {Maps.CutsceneSound.ClippedShare([.. nv]):P4}")}"
                    + (stb is not null && nv is not null ? $", furthest apart {apart}" : ""));
            }
        }
        Console.WriteLine($"fsb-decode-check: {total} samples, {bad} not usable, {disagree} where NVorbis is far from stb_vorbis (its garbled decodes)");
        return bad == 0 ? 0 : 1;
    }
}
