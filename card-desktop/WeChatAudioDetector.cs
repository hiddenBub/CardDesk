using System;

namespace CardDesk;

public enum WeChatAudioEvent
{
    None,
    ShortAlert,
    VoiceStarted,
    VoiceEnded,
}

/// <summary>
/// Pure, testable classifier for WeChat audio-session activity. A short active
/// pulse is treated as a notification sound; audio that stays active (allowing
/// only tiny polling gaps) for VoiceThresholdMs is treated as a voice call and
/// emits VoiceStarted. VoiceEnded fires only after a longer silent grace so a
/// call is not torn down by a brief pause.
/// </summary>
public sealed class WeChatAudioDetector
{
    public int VoiceThresholdMs { get; set; } = 2500;
    public int VoiceGapGraceMs { get; set; } = 500;
    public int ShortIdleMs { get; set; } = 700;
    public int VoiceIdleMs { get; set; } = 3000;

    private bool _episode;
    private bool _voice;
    private DateTime _continuousActiveSinceUtc;
    private DateTime _lastActiveUtc;

    public bool IsVoiceActive => _voice;
    public bool HasEpisode => _episode;

    public WeChatAudioEvent Advance(DateTime nowUtc, bool active)
    {
        if (active)
        {
            if (!_episode)
            {
                _episode = true;
                _voice = false;
                _continuousActiveSinceUtc = nowUtc;
                _lastActiveUtc = nowUtc;
                return WeChatAudioEvent.None;
            }
            var gapMs = (nowUtc - _lastActiveUtc).TotalMilliseconds;
            _lastActiveUtc = nowUtc;
            if (gapMs > VoiceGapGraceMs)
            {
                _continuousActiveSinceUtc = nowUtc;
            }
            if (!_voice && (nowUtc - _continuousActiveSinceUtc).TotalMilliseconds >= VoiceThresholdMs)
            {
                _voice = true;
                return WeChatAudioEvent.VoiceStarted;
            }
            return WeChatAudioEvent.None;
        }

        if (!_episode) return WeChatAudioEvent.None;
        var idleMs = (nowUtc - _lastActiveUtc).TotalMilliseconds;
        if (_voice)
        {
            if (idleMs < VoiceIdleMs) return WeChatAudioEvent.None;
            _episode = false;
            _voice = false;
            return WeChatAudioEvent.VoiceEnded;
        }
        if (idleMs < ShortIdleMs) return WeChatAudioEvent.None;
        _episode = false;
        return WeChatAudioEvent.ShortAlert;
    }

    public void Reset()
    {
        _episode = false;
        _voice = false;
        _continuousActiveSinceUtc = default;
        _lastActiveUtc = default;
    }
}
