using System.Buffers.Binary;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's camera shakes and controller vibrations. Both games keep them by number in /other/default.rumblebnd: a file per
/// shake and padRumble.rmb, a table of the vibrations. A move (TAE types 144 to 146), a map script (2008[02]) and a
/// cutscene (event kind 24, "rumbleId") name the number.
/// <para>What was missing up to 26 Dec 2026, when the two games' files were compared: Elden Ring has no shake under 46 of
/// DS3's 115 numbers, and a number without a shake plays nothing, its vibration neither. They are the sway of the camera
/// while an enemy holds or throws the player (41 to 46, 48, 49, 51, 52, 94, 300, 301 and 304 in the moves 70140 to
/// 70730), of a few of the player's own moves, and the vibrations of cutscenes (246 to 255). And 46 numbers are something
/// else in Elden Ring (<see cref="Moved"/>): under 210 to 245 a DS3 cutscene had the vibration of one of Elden
/// Ring's.</para>
/// <para>DS3's own files go in as they are. DS3 has shakes as .sibcam, Elden Ring as Havok animations, but its program
/// still plays both (eldenring.exe 2.7.2: the loader +0xd62480 takes file IDs under 10,000 as a .sibcam of that number and
/// 100,000 + number as Havok; +0x5661d0 plays the .sibcam, 30 frames a second, where there is no Havok one). Of the shakes
/// both games have under one number, the rest are the same motion, so moves keep those numbers.</para>
/// </summary>
public static class CameraShakes
{
    public const string BinderFile = "/other/default.rumblebnd.dcx";

    /// <summary>The TAE types that name a shake (s16 at byte 0): at the character's place, the player's own, and at a body point.</summary>
    public static bool IsShake(int type) => type is 144 or 145 or 146;

    /// <summary>How the cutscenes' vibration events name their number.</summary>
    public const string CutsceneParam = "rumbleId";

    /// <summary>File IDs in the binder: the vibrations, and where Elden Ring's Havok shakes begin.</summary>
    internal const int VibrationsId = 10_000, HavokBase = 100_000;

    /// <summary>What DS3's numbers move by that are something else in Elden Ring: far from both games' (0 to 401).</summary>
    internal const int Shift = 500;

    /// <summary>
    /// DS3's numbers under which Elden Ring has another shake or another vibration: 25, 30 to 35 (Elden Ring's 30 is DS3's
    /// 32, and so on), 50 (DS3's lasts 2.3 seconds, Elden Ring's 0.7), 200 and 201 (no shake there) and 210 to 245, the
    /// cutscenes'.
    /// </summary>
    public static bool Moved(int ds3) => ds3 is 25 or (>= 30 and <= 35) or 50 or 200 or 201 or (>= 210 and <= 245);

    /// <summary>The number of a DS3 shake in the port.</summary>
    public static int Number(int ds3) => Moved(ds3) ? ds3 + Shift : ds3;

    /// <summary>Points a DS3 move's event at the port's number (nothing for another type of event).</summary>
    public static void Rewrite(int type, byte[] bytes)
    {
        if (IsShake(type) && bytes.Length >= 2)
            BinaryPrimitives.WriteInt16LittleEndian(bytes, (short)Number(BinaryPrimitives.ReadInt16LittleEndian(bytes)));
    }

    /// <summary>Points a DS3 cutscene's vibration events at the port's numbers. Returns how many events have one.</summary>
    public static int MapCutscene(MQB mqb)
    {
        int events = 0;
        foreach (var p in mqb.Cuts.SelectMany(c => c.Timelines).SelectMany(t => t.Events).SelectMany(e => e.Parameters))
            if (p.Name == CutsceneParam && p.Value is int number and > 0)
            {
                p.Value = Number(number);
                events++;
            }
        return events;
    }

    /// <summary>
    /// What was added to Elden Ring's binder. <paramref name="Clashes"/>: numbers the port takes for the same in both games
    /// that aren't (a game update changed them): they belong in <see cref="Moved"/>.
    /// </summary>
    public sealed record Result(int Shakes, int Vibrations, int Shared, IReadOnlyList<int> Clashes);

    /// <summary>Adds DS3's shakes and vibrations to Elden Ring's binder, each under its <see cref="Number"/>.</summary>
    internal static Result Add(BND4 er, BND4 ds3)
    {
        var numbers = er.Files.Select(f => f.ID >= HavokBase ? f.ID - HavokBase : f.ID).Where(n => n < VibrationsId).ToHashSet();
        var first = er.Files.FirstOrDefault(f => f.ID >= HavokBase) ?? throw new InvalidDataException("no Havok shakes (file IDs from 100000) in Elden Ring's binder");
        string folder = first.Name[..(first.Name.LastIndexOfAny(['\\', '/']) + 1)];
        int shakes = 0, shared = 0;
        foreach (var file in ds3.Files.Where(f => f.ID is >= 0 and < VibrationsId).OrderBy(f => f.ID))
        {
            int number = Number(file.ID);
            if (!numbers.Add(number))
            {
                shared++;
                continue;
            }
            er.Files.Add(new BinderFile(first.Flags, number, $"{folder}camera_{number:000}.sibcam", file.Bytes));
            shakes++;
        }
        var clashes = new List<int>();
        int vibrations = 0;
        if (er.Files.FirstOrDefault(f => f.ID == VibrationsId) is { } pads && ds3.Files.FirstOrDefault(f => f.ID == VibrationsId) is { } own)
        {
            var table = Vibrations.Read(pads.Bytes);
            foreach (var (ds3Number, vibration) in Vibrations.Read(own.Bytes))
            {
                int number = Number(ds3Number);
                if (!table.TryGetValue(number, out var has))
                {
                    table[number] = vibration;
                    vibrations++;
                }
                else if (!has.Equals(vibration))
                    clashes.Add(ds3Number);
            }
            if (vibrations > 0)
                pads.Bytes = Vibrations.Write(table);
        }
        er.Files.Sort((a, b) => a.ID.CompareTo(b.ID));
        return new Result(shakes, vibrations, shared, clashes);
    }

    /// <summary>
    /// Writes Elden Ring's binder with DS3's shakes added to the mod folder. Returns the file written (null when either
    /// game's couldn't be read) and a line for the log.
    /// </summary>
    public static (string? Path, string Line) Write(PorterContext ctx, GameArchives er, GameArchives ds3)
    {
        if (!er.Contains(BinderFile) || !ds3.Contains(BinderFile))
            return (null, $"camera shakes: NOT PORTED (no {BinderFile} in {(er.Contains(BinderFile) ? "DS3" : "Elden Ring")}: verify that game's files in Steam and build again)");
        var (bytes, compression) = er.ReadWithCompression(BinderFile);
        var binder = BND4.Read(bytes);
        int before = binder.Files.Count;
        var added = Add(binder, BND4.Read(ds3.Read(BinderFile)));
        var path = ctx.ModPath(BinderFile.TrimStart('/').Split('/'));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, DcxPack.Compress(binder.Write(), compression));
        return (path, $"camera shakes: {added.Shakes} of DS3's added to Elden Ring's {before} files, {added.Shared} are in both games; {added.Vibrations} controller vibrations added"
            + (added.Clashes.Count == 0 ? "" : $"; WARN other vibrations in this Elden Ring under {string.Join(" ", added.Clashes)}: they belong in CameraShakes.Moved"));
    }

    /// <summary>
    /// padRumble.rmb, the same in both games: u16 how many numbers, u32 at 4 where their list is; for each number u16 and
    /// u16 how many steps the two motors have and u32 at 8 and u32 at 12 where they are; a step is 8 bytes. The program
    /// looks a number up in the list and takes one past its end for none (eldenring.exe 2.7.2 +0xd60f50).
    /// </summary>
    internal static class Vibrations
    {
        private const int Head = 16, Entry = 16, Step = 8;

        /// <summary>One number's steps for each motor, as they are in the file.</summary>
        internal sealed record Vibration(byte[] Strong, byte[] Weak)
        {
            public bool Equals(Vibration? other) => other is not null && Strong.AsSpan().SequenceEqual(other.Strong) && Weak.AsSpan().SequenceEqual(other.Weak);
            public override int GetHashCode() => HashCode.Combine(Strong.Length, Weak.Length);
        }

        /// <summary>The numbers that have a vibration.</summary>
        internal static SortedDictionary<int, Vibration> Read(byte[] file)
        {
            var all = new SortedDictionary<int, Vibration>();
            int count = BitConverter.ToUInt16(file, 0), list = BitConverter.ToInt32(file, 4);
            byte[] Steps(int steps, int at) => steps == 0 || at == 0 ? [] : file[at..(at + steps * Step)];
            for (int number = 0; number < count; number++)
            {
                int at = list + number * Entry;
                var vibration = new Vibration(Steps(BitConverter.ToUInt16(file, at), BitConverter.ToInt32(file, at + 8)), Steps(BitConverter.ToUInt16(file, at + 2), BitConverter.ToInt32(file, at + 12)));
                if (vibration.Strong.Length + vibration.Weak.Length > 0)
                    all[number] = vibration;
            }
            return all;
        }

        /// <summary>A file with these numbers, laid out as the games' are: the list, then each number's steps one after the other.</summary>
        internal static byte[] Write(SortedDictionary<int, Vibration> all)
        {
            int count = Math.Max(256, all.Count == 0 ? 0 : all.Keys.Max() + 1);
            var file = new List<byte>(new byte[Head + count * Entry]);
            void Put(int at, int value, int length) { for (int i = 0; i < length; i++) file[at + i] = (byte)(value >> 8 * i); }
            Put(0, count, 2);
            Put(4, Head, 4);
            foreach (var (number, vibration) in all)
                foreach (var (steps, motor) in new[] { (vibration.Strong, 0), (vibration.Weak, 1) })
                    if (steps.Length > 0)
                    {
                        int at = Head + number * Entry;
                        Put(at + 2 * motor, steps.Length / Step, 2);
                        Put(at + 8 + 4 * motor, file.Count, 4);
                        file.AddRange(steps);
                    }
            return [.. file];
        }
    }
}
