using System.Diagnostics;
using System.Runtime;

namespace DarkSign.Porter;

/// <summary>
/// What a build holds in memory between its big steps, and a full collection between them. Why (12-21 builds on a
/// 16-thread, 64 GB PC): port-maps held 45-50 GB of private memory going into the area textures, which then added
/// their own, past the PC's memory (92 GB, then 65 GB with MapTextures' own fix): it paged, at 0-11% CPU, for minutes.
/// The server collector, sized for every core, keeps what the maps and the enemy port left until it needs the room;
/// a compacting collection that gives the free memory back to Windows before the textures start leaves the textures
/// only what is still in use.
/// </summary>
public static class BuildMemory
{
    /// <summary>
    /// A "memory:" line: the process's private bytes, the collector's heap as of its last collection, and how long
    /// the collector has stopped the process in all (time no step makes progress).
    /// </summary>
    public static string Line(string when)
    {
        var info = GC.GetGCMemoryInfo(GCKind.Any);
        using var process = Process.GetCurrentProcess();
        return $"memory {when}: {Gb(process.PrivateMemorySize64)} private; heap {Gb(info.HeapSizeBytes)} after the last collection "
               + $"({Gb(info.FragmentedBytes)} of it free), {Gb(info.TotalCommittedBytes)} committed; "
               + $"the collector has paused every thread for {GC.GetTotalPauseDuration().TotalSeconds:F0} s so far "
               + $"({GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)} collections of generation 0/1/2)";
    }

    /// <summary>A blocking, compacting collection of every generation (large objects too) that decommits what it frees.</summary>
    public static string Collect(string when)
    {
        var before = Line(when);
        var clock = Stopwatch.StartNew();
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return before + Environment.NewLine + Line($"after a full collection ({clock.Elapsed.TotalSeconds:F1} s)");
    }

    private static string Gb(long bytes) => $"{bytes / (double)(1L << 30):F1} GB";
}

/// <summary>
/// Lets parallel work that needs a lot of memory per item run on every core without exhausting the PC: each item
/// takes its estimated bytes from the budget before it starts and gives them back when done. An item bigger than the
/// whole budget runs alone.
/// </summary>
public sealed class MemoryBudget(long bytes)
{
    private readonly object _gate = new();
    private long _used;

    public long Bytes { get; } = bytes;

    /// <summary>A share of the machine's memory: a third of what the runtime may use, at least 2 GB.</summary>
    public static MemoryBudget Share(double fraction = 1.0 / 3) =>
        new(Math.Max(2L << 30, (long)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes * fraction)));

    public IDisposable Take(long estimate)
    {
        lock (_gate)
        {
            while (_used > 0 && _used + estimate > Bytes)
                Monitor.Wait(_gate);
            _used += estimate;
        }
        return new Lease(this, estimate);
    }

    private void Release(long estimate)
    {
        lock (_gate)
        {
            _used -= estimate;
            Monitor.PulseAll(_gate);
        }
    }

    private sealed class Lease(MemoryBudget budget, long estimate) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
                budget.Release(estimate);
        }
    }
}
