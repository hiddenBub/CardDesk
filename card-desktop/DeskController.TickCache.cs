using System;
using System.Collections.Generic;

namespace CardDesk;

public sealed partial class DeskController
{
    private DateTime _lastTickRepositionUtc = DateTime.MinValue;
    private DateTime _lastNotificationPollUtc = DateTime.MinValue;
    private DateTime _lastAdoptScanUtc = DateTime.MinValue;
    private DateTime _lastAudioProcessScanUtc = DateTime.MinValue;
    private DateTime _lastMemoryTrimUtc = DateTime.MinValue;
    private DateTime _lastMetricsSampleUtc = DateTime.MinValue;
    private int _lastTickShellSignature;
    private bool _hasTickShellSignature;
    private int _memoryTrimInFlight;
    private readonly List<int> _cachedWeChatPids = new();
    private List<WindowCandidate> _tickCandidates = new();
    private DateTime _tickCandidatesUtc = DateTime.MinValue;

    /// <summary>
    /// Projects an all-windows scan down to the visible plus tracked-background
    /// set without calling EnumWindows again (window enumeration is the single
    /// most expensive part of recent/adopt/apply refreshes).
    /// </summary>
    private List<WindowCandidate> FilterTrackedCandidates(IEnumerable<WindowCandidate> allCandidates)
    {
        return allCandidates
            .Where(candidate => !candidate.IsMinimized || Native.IsWindowVisible(candidate.Handle)
                || _backgroundMinimized.Contains(candidate.Handle))
            .ToList();
    }

    /// <summary>
    /// Short-lived window list shared by the periodic adopt and message
    /// monitors. Enumerating every top-level window is one of the most
    /// expensive UI-thread operations, so callers in the tick path reuse it
    /// instead of scanning independently.
    /// </summary>
    private List<WindowCandidate> GetTickCandidates()
    {
        if (_tickCandidatesUtc == DateTime.MinValue
            || (DateTime.UtcNow - _tickCandidatesUtc).TotalSeconds >= 8)
        {
            _tickCandidates = GetTrackedCandidatesCached();
            _tickCandidatesUtc = DateTime.UtcNow;
        }
        return _tickCandidates;
    }
}
