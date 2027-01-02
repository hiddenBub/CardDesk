using System;
using System.Diagnostics;
using System.Text;

namespace CardDesk;

/// <summary>
/// Low-overhead render and loop profile counters. Accumulates stopwatch ticks
/// for the timer-driven work so the `perf` command can report where idle CPU
/// is spent. Counters are process-local and reset on demand.
/// </summary>
public static class RenderStats
{
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;

    public static long RenderCount;
    public static long ShellInvalidates;
    public static long PetInvalidates;
    public static long TickCount;
    public static long GuardTickCount;
    public static long PetRefreshCount;
    public static long RecentRefreshCount;

    public static long OnTickTicks;
    public static long GuardTicks;
    public static long PetTicks;
    public static long RecentTicks;
    public static long RecentTargetLoopTicks;
    public static long RecentHandleTicks;
    public static long RecentCandidateTicks;
    public static long RecentCandidateCount;
    public static long DshUpdateCount;
    public static long DshUpdateTicks;
    public static long RepositionTicks;
    public static long BuildSlotsTicks;
    public static long MetadataTicks;
    public static long MetricsTicks;
    public static long TrayTicks;
    public static long NotifyTicks;

    private static long _resetTimestamp = Stopwatch.GetTimestamp();
    private static long _resetAllocBase = GC.GetTotalAllocatedBytes(false);

    public static void Render() => RenderCount++;

    public static string Snapshot()
    {
        var now = Stopwatch.GetTimestamp();
        var elapsed = (now - _resetTimestamp) / (double)Stopwatch.Frequency;
        if (elapsed < 0.001) elapsed = 0.001;
        var process = Process.GetCurrentProcess();
        var sb = new StringBuilder();
        sb.Append($"Perf: elapsed={elapsed:0.0}s renders={RenderCount} ({RenderCount / elapsed:0.0}/s) shellInv={ShellInvalidates} petInv={PetInvalidates}");
        sb.Append($" ticks={TickCount} tickAvg={Average(OnTickTicks, TickCount):0.000}ms");
        sb.Append($" guard={GuardTickCount} ({GuardTickCount / elapsed:0.0}/s avg {Average(GuardTicks, GuardTickCount):0.000}ms)");
        sb.Append($" pet={PetRefreshCount} ({PetRefreshCount / elapsed:0.0}/s avg {Average(PetTicks, PetRefreshCount):0.000}ms)");
        sb.Append($" recent={RecentRefreshCount} (avg {Average(RecentTicks, RecentRefreshCount):0.000}ms)");
        sb.Append($" recentDetail: targetLoop={Average(RecentTargetLoopTicks, RecentRefreshCount):0.000}ms handles={Average(RecentHandleTicks, RecentRefreshCount):0.000}ms candidates={Average(RecentCandidateTicks, RecentRefreshCount):0.000}ms lastCandidates={(RecentRefreshCount > 0 ? RecentCandidateCount / RecentRefreshCount : 0)}");
        sb.Append($" | tickSections: reposition={Average(RepositionTicks, TickCount):0.000}ms slots={Average(BuildSlotsTicks, TickCount):0.000}ms metadata={Average(MetadataTicks, TickCount):0.000}ms metrics={Average(MetricsTicks, TickCount):0.000}ms tray={Average(TrayTicks, TickCount):0.000}ms notify={Average(NotifyTicks, TickCount):0.000}ms");
        sb.Append($" | dshBg={DshUpdateCount} (avg {Average(DshUpdateTicks, DshUpdateCount):0.000}ms)");
        sb.Append($" | ws={process.WorkingSet64 / 1048576.0:0.0}MB private={process.PrivateMemorySize64 / 1048576.0:0.0}MB managed={GC.GetTotalMemory(false) / 1048576.0:0.0}MB alloc={GC.GetTotalAllocatedBytes(false) / 1048576.0:0.0}MB pause={GC.GetTotalPauseDuration().TotalMilliseconds:0.0}ms gc0={GC.CollectionCount(0)} gc1={GC.CollectionCount(1)} gc2={GC.CollectionCount(2)}");
        sb.Append($" allocInterval={(GC.GetTotalAllocatedBytes(false) - _resetAllocBase) / 1048576.0:0.0}MB");
        process.Dispose();
        return sb.ToString();
    }

    public static void Reset()
    {
        RenderCount = 0;
        ShellInvalidates = 0;
        PetInvalidates = 0;
        TickCount = 0;
        GuardTickCount = 0;
        PetRefreshCount = 0;
        RecentRefreshCount = 0;
        OnTickTicks = 0;
        GuardTicks = 0;
        PetTicks = 0;
        RecentTicks = 0;
        RecentTargetLoopTicks = 0;
        RecentHandleTicks = 0;
        RecentCandidateTicks = 0;
        RecentCandidateCount = 0;
        DshUpdateCount = 0;
        DshUpdateTicks = 0;
        RepositionTicks = 0;
        BuildSlotsTicks = 0;
        MetadataTicks = 0;
        MetricsTicks = 0;
        TrayTicks = 0;
        NotifyTicks = 0;
        _resetTimestamp = Stopwatch.GetTimestamp();
        _resetAllocBase = GC.GetTotalAllocatedBytes(false);
    }

    private static double Average(long ticks, long count)
    {
        return count <= 0 ? 0 : ticks * MsPerTick / count;
    }
}
