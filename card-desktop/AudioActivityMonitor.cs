using System;
using System.Collections.Generic;
using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace CardDesk;

/// <summary>
/// Polls the default playback endpoint's per-process audio sessions and raises a
/// short "activity" pulse when a watched process transitions Inactive -> Active.
/// This is a notification-sound heuristic, not a claim about real unread messages.
/// </summary>
public sealed class AudioActivityMonitor : IDisposable
{
    private readonly HashSet<int> _watchedPids = new();
    private readonly Dictionary<int, bool> _activeByPid = new();
    private readonly HashSet<int> _activeScratch = new();
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private DateTime _deviceRetryAfterUtc = DateTime.MinValue;
    private long _lastPulseMs = long.MinValue;
    private bool _disposed;

    public int PollIntervalMs { get; set; } = 100;
    public int CooldownMs { get; set; } = 900;
    public int LastPeakMilli { get; private set; }
    public string LastSessionStatus { get; private set; } = "";
    public string LastError { get; private set; } = "";
    /// <summary>True when at least one watched session was active on the last poll.</summary>
    public bool AnyActive { get; private set; }

    public void SetWatchedPids(IEnumerable<int> pids)
    {
        var next = new HashSet<int>();
        foreach (var pid in pids)
        {
            if (pid > 0) next.Add(pid);
        }
        if (next.Count == _watchedPids.Count)
        {
            var same = true;
            foreach (var pid in next)
            {
                if (!_watchedPids.Contains(pid)) { same = false; break; }
            }
            if (same) return;
        }
        foreach (var stale in new List<int>(_activeByPid.Keys))
        {
            if (!next.Contains(stale)) _activeByPid.Remove(stale);
        }
        _watchedPids.Clear();
        foreach (var pid in next) _watchedPids.Add(pid);
    }

    /// <summary>
    /// Returns the PID that just became active, or 0 when no watched session
    /// transitioned. The caller is responsible for turning this into UI events.
    /// </summary>
    public int Poll(bool discard = false)
    {
        if (_disposed || _watchedPids.Count == 0)
        {
            AnyActive = false;
            return 0;
        }
        var now = DateTime.UtcNow;
        if (now < _deviceRetryAfterUtc)
        {
            AnyActive = false;
            return 0;
        }
        try
        {
            EnsureDevice();
            if (_device is null)
            {
                AnyActive = false;
                return 0;
            }
            var sessions = _device.AudioSessionManager.Sessions;
            var activeNow = _activeScratch;
            activeNow.Clear();
            // The alert path calls Poll(discard:true) and only needs AnyActive.
            // Skip peak/status formatting and its COM property reads there.
            var statusParts = discard ? null : new List<string>();
            for (var i = 0; i < sessions.Count; i++)
            {
                var session = sessions[i];
                if (session is null) continue;
                try
                {
                    var pid = checked((int)session.GetProcessID);
                    if (!_watchedPids.Contains(pid)) continue;
                    var isActive = session.State == AudioSessionState.AudioSessionStateActive;
                    if (statusParts is not null)
                    {
                        statusParts.Add(pid.ToString() + ":" + session.State.ToString().Replace("AudioSessionState", "") + ":" + session.AudioMeterInformation.MasterPeakValue.ToString("F3"));
                    }
                    if (isActive)
                    {
                        activeNow.Add(pid);
                        if (!_activeByPid.GetValueOrDefault(pid))
                        {
                            _activeByPid[pid] = true;
                            if (!discard)
                            {
                                var peak = session.AudioMeterInformation.MasterPeakValue;
                                LastPeakMilli = (int)Math.Round(peak * 1000);
                            }
                        }
                    }
                }
                catch
                {
                    // A session can expire between enumeration and inspection.
                }
                finally
                {
                    try { session?.Dispose(); } catch { }
                }
            }
            if (statusParts is not null) LastSessionStatus = string.Join("|", statusParts);
            AnyActive = activeNow.Count > 0;
            foreach (var pid in new List<int>(_activeByPid.Keys))
            {
                if (!activeNow.Contains(pid)) _activeByPid[pid] = false;
            }
            if (discard) return 0;
            if (activeNow.Count == 0) return 0;
            var nowMs = Environment.TickCount64;
            if (_lastPulseMs != long.MinValue
                && nowMs - _lastPulseMs < Math.Max(0, CooldownMs))
            {
                return 0;
            }
            foreach (var pid in activeNow)
            {
                _lastPulseMs = nowMs;
                return pid;
            }
            return 0;
        }
        catch (Exception error)
        {
            LastError = error.Message;
            _deviceRetryAfterUtc = now.AddSeconds(3);
            ResetDevice();
            AnyActive = false;
            return 0;
        }
    }

    private void EnsureDevice()
    {
        if (_device is not null) return;
        _enumerator ??= new MMDeviceEnumerator();
        try
        {
            _device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }
        catch
        {
            // No active render endpoint: setup them again when the device returns.
            _device = null;
            _deviceRetryAfterUtc = DateTime.UtcNow.AddSeconds(3);
        }
    }

    private void ResetDevice()
    {
        try { _device?.Dispose(); } catch { }
        _device = null;
        try { _enumerator?.Dispose(); } catch { }
        _enumerator = null;
        _activeByPid.Clear();
        AnyActive = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ResetDevice();
    }
}
