using System.Collections.Concurrent;
using System.Diagnostics;

namespace DarkSign.Porter;

/// <summary>Prints how long a build stage took ("time: models 85.2 s"), to see where port-weapons spends its time.</summary>
public sealed class Timing : IDisposable
{
    private readonly string _stage;
    private readonly Stopwatch _watch = Stopwatch.StartNew();

    private Timing(string stage) => _stage = stage;

    public static Timing Stage(string stage) => new(stage);

    public void Dispose() => Console.WriteLine($"time: {_stage} {_watch.Elapsed.TotalSeconds:F1} s");

    // Time spent in shared, one-thread-at-a-time sections (the Havok lock, the sound bank builder, the effect
    // converter), summed over every thread: a section whose total comes near a stage's wall time is what keeps the
    // stage's other threads waiting, so it is the one to speed up or cache.
    private static readonly ConcurrentDictionary<string, (double Seconds, int Calls)> _busy = new();

    /// <summary>Adds time to a named total (see <see cref="BusyReport"/>).</summary>
    public static void Add(string bucket, TimeSpan time) =>
        _busy.AddOrUpdate(bucket, (time.TotalSeconds, 1), (_, v) => (v.Seconds + time.TotalSeconds, v.Calls + 1));

    /// <summary>Runs a function and adds its time to a named total.</summary>
    public static T Measure<T>(string bucket, Func<T> f)
    {
        var watch = Stopwatch.StartNew();
        try { return f(); }
        finally { Add(bucket, watch.Elapsed); }
    }

    /// <summary>Takes a lock, adding the wait for it and the time holding it to two named totals.</summary>
    public static T Locked<T>(object gate, string bucket, Func<T> f)
    {
        var watch = Stopwatch.StartNew();
        lock (gate)
        {
            Add(bucket + " (waiting)", watch.Elapsed);
            watch.Restart();
            try { return f(); }
            finally { Add(bucket + " (held)", watch.Elapsed); }
        }
    }

    /// <summary>"busy:" lines for every total so far, largest first, and clears them.</summary>
    public static string BusyReport()
    {
        var lines = _busy.OrderByDescending(b => b.Value.Seconds)
            .Select(b => $"busy: {b.Key} {b.Value.Seconds:F1} s over {b.Value.Calls} calls").ToList();
        _busy.Clear();
        return string.Join(Environment.NewLine, lines);
    }
}
