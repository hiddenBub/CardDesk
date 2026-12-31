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
    public int VoiceThresholdMs { get; set; } = 4500;
    public int VoiceGapGraceMs { get; set; } = 500;
    public int ShortIdleMs { get; set; } = 700;
    public int VoiceIdleMs { get; set; } = 3000;
    /// <summary>连续宽带/节奏候选达到此值才升级为语音通话。</summary>
    public int BroadbandSustainMs { get; set; } = 4500;
    /// <summary>通话期间允许的短暂静音空档；超过后仍按会话状态判定。</summary>
    public int CallGapToleranceMs { get; set; } = 4500;
    /// <summary>通话弱证据可以匹配到已配置指纹的最高分数。</summary>
    public double FingerprintMatchThreshold { get; set; } = 0.72;
    public double FixedNotificationThreshold { get; set; } = 0.80;
    public double BroadbandRatioThreshold { get; set; } = 0.35;
    public double RhythmThreshold { get; set; } = 0.45;
    public bool FixedNotificationAudio { get; private set; }
    /// <summary>尚无频谱证据时，是否仍按旧的“连续活跃即语音”兼容判定。</summary>
    public bool LegacyDurationOnly { get; set; }
    public bool BroadbandCandidate { get; private set; }
    public double FingerprintScore { get; private set; }
    public WeChatAudioDecision LastDecision { get; private set; } = default;

    private bool _episode;
    private bool _voice;
    private DateTime _continuousActiveSinceUtc;
    private DateTime _lastActiveUtc;
    private DateTime _broadbandSinceUtc;
    private DateTime _callEvidenceSinceUtc;
    private bool _broadbandEpisode;
    private bool _callEvidenceEpisode;
    private bool _callEvidenceIsTone;

    public bool IsVoiceActive => _voice;
    public bool HasEpisode => _episode;

    public WeChatAudioEvent Advance(
        DateTime nowUtc,
        bool active,
        WeChatAudioFrame? frame = null,
        ReadOnlySpan<WeChatFingerprint> knownFingerprints = default)
    {
        var fingerprint = 0.0;
        var fixedNotification = false;
        var broadband = false;
        var rhythm = false;
        if (frame is { } value && value.TotalEnergy > 1e-7f)
        {
            var total = Math.Max(value.TotalEnergy, 1e-12f);
            var broadbandRatio = (value.LowEnergy + value.HighEnergy) / total;
            broadband = broadbandRatio >= BroadbandRatioThreshold;
            var lowHigh = value.LowEnergy / Math.Max(value.HighEnergy, 1e-12f);
            rhythm = lowHigh >= 0.15f && lowHigh <= 6.0f;
            foreach (var known in knownFingerprints)
            {
                fingerprint = Math.Max(fingerprint, known.Score(value.Fingerprint));
            }
            fixedNotification = fingerprint >= FixedNotificationThreshold;
        }

        var decision = new WeChatAudioDecision
        {
            Active = active,
            Energy = frame?.TotalEnergy ?? 0f,
            LowEnergy = frame?.LowEnergy ?? 0f,
            MidEnergy = frame?.MidEnergy ?? 0f,
            HighEnergy = frame?.HighEnergy ?? 0f,
            Broadband = broadband,
            Rhythm = rhythm,
            FingerprintScore = fingerprint,
            FixedNotification = fixedNotification,
            CallCandidate = broadband && rhythm,
        };

        if (fixedNotification)
        {
            // 固定新消息提示音优先；即使当前已有通话提示，也明确归为新消息。
            _episode = false;
            _voice = false;
            FixedNotificationAudio = true;
            BroadcastIfChanged(decision);
            return WeChatAudioEvent.ShortAlert;
        }
        FixedNotificationAudio = false;

        if (active)
        {
            if (_voice)
            {
                _lastActiveUtc = nowUtc;
                BroadcastIfChanged(decision with { CallCandidate = true });
                return WeChatAudioEvent.None;
            }
            if (!_episode)
            {
                _episode = true;
                _voice = false;
                _continuousActiveSinceUtc = nowUtc;
                _lastActiveUtc = nowUtc;
                _broadbandEpisode = false;
                _callEvidenceEpisode = false;
            }
            var gapMs = (nowUtc - _lastActiveUtc).TotalMilliseconds;
            _lastActiveUtc = nowUtc;
            if (gapMs > VoiceGapGraceMs) _continuousActiveSinceUtc = nowUtc;

            if (decision.CallCandidate)
            {
                if (!_broadbandEpisode)
                {
                    _broadbandEpisode = true;
                    _broadbandSinceUtc = nowUtc;
                }
                if (!_callEvidenceEpisode)
                {
                    _callEvidenceEpisode = true;
                    _callEvidenceSinceUtc = nowUtc;
                }
                BroadbandCandidate = true;
            }
            else if (_broadbandEpisode
                && (nowUtc - _broadbandSinceUtc).TotalMilliseconds > CallGapToleranceMs)
            {
                _broadbandEpisode = false;
                BroadbandCandidate = false;
            }

            var sustained = (nowUtc - _continuousActiveSinceUtc).TotalMilliseconds >= VoiceThresholdMs;
            var broadbandFor = _broadbandEpisode ? (nowUtc - _broadbandSinceUtc).TotalMilliseconds : 0;
            var evidenceFor = _callEvidenceEpisode ? (nowUtc - _callEvidenceSinceUtc).TotalMilliseconds : 0;
            var fingerprintMatched = fingerprint >= FingerprintMatchThreshold;
            var hasSpectrumEvidence = frame is not null;
            if (hasSpectrumEvidence && !decision.CallCandidate && !fingerprintMatched)
            {
                // 纯人声中频、没有固定提示音指纹或铃声宽带特征的长时间活动，不升级为通话。
                _broadbandEpisode = false;
                _callEvidenceEpisode = false;
                _callEvidenceIsTone = false;
                BroadbandCandidate = false;
            }
            var strongTone = decision.CallCandidate && broadbandFor >= BroadbandSustainMs;
            var ringtoneStrong = fingerprintMatched && sustained;
            var callCandidate = hasSpectrumEvidence
                ? (sustained && (strongTone || ringtoneStrong)
                    || (broadbandFor >= BroadbandSustainMs && evidenceFor >= BroadbandSustainMs)
                    || (_callEvidenceIsTone && evidenceFor >= BroadbandSustainMs))
                : LegacyDurationOnly && sustained;
            decision = decision with
            {
                CallCandidate = callCandidate,
                BroadbandSustained = broadbandFor >= BroadbandSustainMs,
                FingerprintMatched = fingerprintMatched,
            };
            if (callCandidate)
            {
                _voice = true;
                _callEvidenceIsTone = broadband || fingerprintMatched;
                _callEvidenceSinceUtc = nowUtc;
                decision = decision with { VoiceStarted = true };
                BroadcastIfChanged(decision);
                return WeChatAudioEvent.VoiceStarted;
            }
            BroadcastIfChanged(decision);
            return WeChatAudioEvent.None;
        }

        if (!_episode) return WeChatAudioEvent.None;
        var idleMs = (nowUtc - _lastActiveUtc).TotalMilliseconds;
        if (_voice)
        {
            if (idleMs < VoiceIdleMs)
            {
                BroadcastIfChanged(decision with { VoiceStarted = false });
                return WeChatAudioEvent.None;
            }
            _episode = false;
            _voice = false;
            _callEvidenceEpisode = false;
            _callEvidenceIsTone = false;
            BroadcastIfChanged(decision with { VoiceStarted = false });
            return WeChatAudioEvent.VoiceEnded;
        }
        if (idleMs < ShortIdleMs) return WeChatAudioEvent.None;
        _episode = false;
        _broadbandEpisode = false;
        _callEvidenceEpisode = false;
        _callEvidenceIsTone = false;
        BroadcastIfChanged(decision);
        return WeChatAudioEvent.ShortAlert;
    }

    private void BroadcastIfChanged(WeChatAudioDecision decision)
    {
        LastDecision = decision;
    }

    public WeChatAudioEvent Advance(DateTime nowUtc, bool active)
    {
        return Advance(nowUtc, active, null, default);
    }

    public void Reset()
    {
        EndSession(default);
    }

    /// <summary>通话音频会话状态变为无活动时，立即结束当前提示而不等待静音宽限。</summary>
    public bool EndSession(DateTime nowUtc)
    {
        var wasActive = _voice || _episode;
        _episode = false;
        _voice = false;
        _continuousActiveSinceUtc = default;
        _lastActiveUtc = default;
        _broadbandEpisode = false;
        _callEvidenceEpisode = false;
        _broadbandSinceUtc = default;
        _callEvidenceSinceUtc = default;
        BroadbandCandidate = false;
        FixedNotificationAudio = false;
        FingerprintScore = 0;
        LastDecision = default;
        return wasActive;
    }
}

public readonly record struct WeChatAudioDecision
{
    public bool Active { get; init; }
    public float Energy { get; init; }
    public float LowEnergy { get; init; }
    public float MidEnergy { get; init; }
    public float HighEnergy { get; init; }
    public bool Broadband { get; init; }
    public bool Rhythm { get; init; }
    public bool BroadbandSustained { get; init; }
    public bool FingerprintMatched { get; init; }
    public double FingerprintScore { get; init; }
    public bool FixedNotification { get; init; }
    public bool CallCandidate { get; init; }
    public bool VoiceStarted { get; init; }
}

/// <summary>对已知提示音/铃声的 33 维频谱指纹做余弦相似度比较。</summary>
public readonly record struct WeChatFingerprint(int[] Bands)
{
    public double Score(ReadOnlySpan<int> candidate)
    {
        if (Bands.Length == 0 || candidate.Length == 0) return 0;
        var length = Math.Min(Bands.Length, candidate.Length);
        double dot = 0, a = 0, b = 0;
        for (var i = 0; i < length; i++)
        {
            dot += Bands[i] * (double)candidate[i];
            a += Bands[i] * (double)Bands[i];
            b += candidate[i] * (double)candidate[i];
        }
        var denominator = Math.Sqrt(a) * Math.Sqrt(b);
        return denominator > 1e-12 ? Math.Clamp(dot / denominator, 0, 1) : 0;
    }
}
