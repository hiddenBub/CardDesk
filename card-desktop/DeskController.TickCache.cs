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
    private readonly List<int> _cachedWeChatPids = new();
    private List<WindowCandidate> _tickCandidates = new();
    private DateTime _tickCandidatesUtc = DateTime.MinValue;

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
            _tickCandidates = _windows.GetCandidates(includeMinimized: true);
            _tickCandidatesUtc = DateTime.UtcNow;
        }
        return _tickCandidates;
    }
}
