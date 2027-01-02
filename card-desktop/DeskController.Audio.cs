using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;
public sealed partial class DeskController
{
    private void MonitorAppMessages()
    {
        if ((DateTime.UtcNow - _lastTitleMonitorUtc).TotalSeconds < 10)
        {
            return;
        }
        _lastTitleMonitorUtc = DateTime.UtcNow;
        var candidates = GetTickCandidates().Where(candidate => !Native.IsIconic(candidate.Handle)).ToList();
        var alive = new HashSet<IntPtr>();
        foreach (var candidate in candidates)
        {
            var process = (candidate.ProcessName ?? "").ToLowerInvariant();
            var isWechat = process.Contains("wechat") || process.Contains("weixin");
            var isQq = process == "qq" || process == "qqnt";
            if (!isWechat && !isQq)
            {
                continue;
            }
            alive.Add(candidate.Handle);
            if (_lastWindowTitles.TryGetValue(candidate.Handle, out var oldTitle) && oldTitle == candidate.Title)
            {
                continue;
            }
            _lastWindowTitles[candidate.Handle] = candidate.Title;
            if (string.IsNullOrWhiteSpace(candidate.Title)
                || !Regex.IsMatch(candidate.Title, @"[\(\[]\s*\d+\s*[\)\]]|\d+\s*条|未读|新消息"))
            {
                continue;
            }
            AddMessage(isWechat ? "微信" : "QQ", candidate.Title.Trim());
        }
        if (_lastWindowTitles.Count > 128)
        {
            foreach (var handle in _lastWindowTitles.Keys.Where(handle => !alive.Contains(handle)).ToList())
            {
                _lastWindowTitles.Remove(handle);
            }
        }
    }

    private void MonitorNotifications()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastNotificationPollUtc).TotalSeconds < 5)
        {
            return;
        }
        _lastNotificationPollUtc = now;
        var snapshot = _notificationService.Poll();
        if (snapshot is null) return;
        if (!string.Equals(_lastNotificationStatus, snapshot.Status, StringComparison.Ordinal))
        {
            _lastNotificationStatus = snapshot.Status;
            AppLog.Write($"Notification: status={snapshot.Status} active={snapshot.Items.Count}");
        }
        var supported = snapshot.Items.Where(item => item.Kind != NotificationAppKind.Other).ToList();
        var firstSnapshot = !_notificationBaselineReady;
        if (firstSnapshot)
        {
            _notificationBaselineReady = true;
            foreach (var item in supported)
            {
                _seenNotificationKeys.Add(item.Key);
            }
        }
        else
        {
            foreach (var item in supported)
            {
                if (!_seenNotificationKeys.Add(item.Key)) continue;
                AddMessage(NotificationMonitorService.Label(item.Kind), BuildNotificationText(item));
                AppLog.Write($"Notification: new kind={item.Kind} source={item.DisplayName} titleLength={item.Title.Length}");
            }
        }
        var changed = false;
        foreach (var kind in new[] { NotificationAppKind.WeChat, NotificationAppKind.WeCom, NotificationAppKind.DingTalk })
        {
            var count = supported.Count(item => item.Kind == kind);
            if (_notificationCounts.GetValueOrDefault(kind) == count) continue;
            _notificationCounts[kind] = count;
            changed = true;
        }
        if (_seenNotificationKeys.Count > 512)
        {
            var activeKeys = new HashSet<string>(supported.Select(item => item.Key), StringComparer.Ordinal);
            _seenNotificationKeys.RemoveWhere(key => !activeKeys.Contains(key));
        }
        if (changed)
        {
            UpdateRecentIndicators();
            _view.RefreshShell();
        }
    }

    private static string BuildNotificationText(DesktopNotification item)
    {
        var title = (item.Title ?? "").Trim();
        var body = (item.Body ?? "").Trim();
        var text = title.Length > 0 && body.Length > 0
            ? title + "：" + body
            : title.Length > 0 ? title : body;
        if (text.Length == 0) text = Loc.T("新通知");
        if (text.Length > 240) text = text[..240] + "…";
        return text;
    }

    private void MonitorAudioAlerts()
    {
        var now = DateTime.UtcNow;
        if (now < _nextAudioPollUtc) return;
        // Session enumeration is a COM round-trip through every session on
        // the default endpoint. Three seconds keeps notification-sound alerts
        // responsive while cutting the idle polling cost substantially.
        _nextAudioPollUtc = now.AddMilliseconds(3000);
        try
        {
            if (_lastAudioProcessScanUtc == DateTime.MinValue
                || (now - _lastAudioProcessScanUtc).TotalSeconds >= 30)
            {
                _lastAudioProcessScanUtc = now;
                _cachedWeChatPids.Clear();
                foreach (var processName in new[] { "Weixin", "WeChat" })
                {
                    foreach (var process in Process.GetProcessesByName(processName))
                    {
                        try
                        {
                            if (!process.HasExited && !_cachedWeChatPids.Contains(process.Id))
                            {
                                _cachedWeChatPids.Add(process.Id);
                            }
                        }
                        catch { }
                        finally
                        {
                            try { process.Dispose(); } catch { }
                        }
                    }
                }
            }
            var pids = new List<int>(_cachedWeChatPids);
            var signature = string.Join(",", _cachedWeChatPids.OrderBy(id => id));
            if (!string.Equals(signature, _lastAudioWatchedSignature, StringComparison.Ordinal))
            {
                _lastAudioWatchedSignature = signature;
                _audioMonitor.SetWatchedPids(pids);
                AppLog.Write("Audio: watching Weixin pids=" + (signature.Length == 0 ? "(none)" : signature));
            }
            if (pids.Count == 0)
            {
                _lastAudioPollState = false;
                _nextAudioPollUtc = now.AddSeconds(3);
                _wechatAudioDetector.Reset();
                _wechatAudioCapture.Suspend();
                EndWeChatVoiceAlert();
                return;
            }
            var foreground = IsWeChatForeground(pids);
            if (foreground)
            {
                // 微信窗口在前台时用户正在查看对话，不应累计底部提醒次数。
                _audioMonitor.Poll(discard: true);
                _wechatAudioDetector.Reset();
                _wechatAudioCapture.Poll(gateActive: false);
                _wechatAudioCapture.Reset();
                EndWeChatVoiceAlert();
                return;
            }
            _audioMonitor.Poll(discard: true);
            if (_wechatAudioDetector.IsVoiceActive)
            {
                _wechatAudioCapture.Poll(gateActive: true);
            }
            var frame = _wechatAudioDetector.IsVoiceActive
                ? null
                : _wechatAudioCapture.Poll(gateActive: _audioMonitor.AnyActive);
            if (frame is not null)
            {
                var analysis = _wechatAudioCapture.LatestAnalysis!;
                var decisionFrame = new WeChatAudioFrame(
                    analysis.LowEnergy,
                    analysis.MidEnergy,
                    analysis.HighEnergy,
                    analysis.TotalEnergy,
                    analysis.SpectralCentroidHz,
                    analysis.SpectralBandwidthHz,
                    analysis.Fingerprint);
                var analysisMode = _wechatAudioCapture.CaptureMode;
                if (!string.Equals(analysisMode, _lastWeChatAnalysisMode, StringComparison.Ordinal))
                {
                    _lastWeChatAnalysisMode = analysisMode;
                    AppLog.Write("Audio: spectrum capture mode=" + analysisMode
                        + " error=" + _wechatAudioCapture.LastError);
                }
                var notificationFingerprint = WeChatFingerprintStore.Load();
                var spectrumEvent = notificationFingerprint is { } known
                    ? _wechatAudioDetector.Advance(now, _audioMonitor.AnyActive, decisionFrame, new[] { known })
                    : _wechatAudioDetector.Advance(now, _audioMonitor.AnyActive, decisionFrame);
                if (spectrumEvent == WeChatAudioEvent.ShortAlert)
                {
                    RegisterWeChatAudioAlert();
                }
                else if (spectrumEvent == WeChatAudioEvent.VoiceStarted)
                {
                    RegisterWeChatVoiceAlert();
                }
                else if (spectrumEvent == WeChatAudioEvent.VoiceEnded)
                {
                    EndWeChatVoiceAlert();
                }
            }
            var audioEvent = WeChatAudioEvent.None;
            if (frame is null && !_wechatAudioCapture.IsRunning)
            {
                audioEvent = _wechatAudioDetector.Advance(now, _audioMonitor.AnyActive);
            }
            if (!_audioMonitor.AnyActive && _wechatAudioDetector.IsVoiceActive)
            {
                _wechatAudioDetector.EndSession(now);
                EndWeChatVoiceAlert();
            }
            if (audioEvent == WeChatAudioEvent.ShortAlert)
            {
                RegisterWeChatAudioAlert();
            }
            else if (audioEvent == WeChatAudioEvent.VoiceStarted)
            {
                RegisterWeChatVoiceAlert();
            }
            else if (audioEvent == WeChatAudioEvent.VoiceEnded)
            {
                EndWeChatVoiceAlert();
            }
            var pollingFailed = !string.IsNullOrEmpty(_audioMonitor.LastError);
            if (pollingFailed != _lastAudioPollState)
            {
                _lastAudioPollState = pollingFailed;
                if (pollingFailed)
                {
                    AppLog.Write("Audio: poll error=" + _audioMonitor.LastError);
                }
            }
            if (pollingFailed) _lastAudioErrorCount++;
        }
        catch (Exception error)
        {
            if (++_lastAudioErrorCount <= 5)
            {
                AppLog.Write("Audio: monitor error=" + error.Message);
            }
        }
    }

    private static bool IsWeChatForeground(IEnumerable<int> weChatPids)
    {
        var foreground = Native.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(foreground, out var foregroundPid);
        if (foregroundPid == 0) return false;
        foreach (var pid in weChatPids)
        {
            if (foregroundPid == (uint)pid) return true;
        }
        // Some WeChat builds host the visible window in a child process;
        // fall back to the window class/title when the PID is not the main process.
        var className = WindowManager.GetClassName(foreground);
        if (className is not null && className.Contains("Qt51514QWindowIcon", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new System.Text.StringBuilder(128);
            Native.GetWindowText(foreground, builder, builder.Capacity);
            var title = builder.ToString().Trim();
            if (title.Length > 0 && title.Contains("Weixin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private void RegisterWeChatAudioAlert()
    {
        var nowUtc = DateTime.UtcNow;
        if (_audioLastAlertUtc.TryGetValue(NotificationAppKind.WeChat, out var lastUtc)
            && (nowUtc - lastUtc).TotalMilliseconds < 900)
        {
            return;
        }
        _audioLastAlertUtc[NotificationAppKind.WeChat] = nowUtc;
        _audioAlertCounts[NotificationAppKind.WeChat] =
            _audioAlertCounts.GetValueOrDefault(NotificationAppKind.WeChat) + 1;
        var count = _audioAlertCounts[NotificationAppKind.WeChat];
        AppLog.Write("Audio: WeChat sound alert count=" + count.ToString(CultureInfo.InvariantCulture)
            + " peakMilli=" + _audioMonitor.LastPeakMilli.ToString(CultureInfo.InvariantCulture));

        // The bottom rail and the floating corner toast collapse repeated
        // sound triggers into one stable entry so a busy chat cannot flood the UI.
        var muted = IsMessageSourceMuted("微信");
        AddOrMergeWeChatMessage("微信有新消息", merge: true);
        if (!muted)
        {
            ShowWeChatCornerToast();
        }
        UpdateRecentIndicators();
        _view.RefreshShell();
    }

    private void RegisterWeChatVoiceAlert()
    {
        if (_wechatVoiceAlertActive) return;
        _wechatVoiceAlertActive = true;
        var decision = _wechatAudioDetector.LastDecision;
        AppLog.Write($"Audio: WeChat voice evidence low={decision.LowEnergy:F5} mid={decision.MidEnergy:F5} high={decision.HighEnergy:F5} broadband={decision.Broadband} rhythm={decision.Rhythm} fingerprint={decision.FingerprintScore:F3} capture={_wechatAudioCapture.CaptureMode}");
        var muted = IsMessageSourceMuted("微信");
        AddOrMergeWeChatMessage("微信语音提示", merge: true);
        if (!muted)
        {
            ShowWeChatVoiceToast();
        }
        AppLog.Write("Audio: WeChat voice alert started");
        UpdateRecentIndicators();
        _view.RefreshShell();
    }

    private void EndWeChatVoiceAlert()
    {
        if (!_wechatVoiceAlertActive) return;
        _wechatVoiceAlertActive = false;
        if (_messageToastWindow is { IsVoiceAlert: true } voiceToast)
        {
            try { voiceToast.Close(); } catch { }
        }
        AppLog.Write("Audio: WeChat voice alert ended");
    }

    private void AddOrMergeWeChatMessage(string text, bool merge)
    {
        if (merge)
        {
            var existing = _messages.FirstOrDefault(message =>
                string.Equals(message.Source, "微信", StringComparison.Ordinal)
                && string.Equals(message.Text, text, StringComparison.Ordinal));
            if (existing is not null)
            {
                existing.Time = DateTime.Now;
                if (!IsMessageSourceMuted(existing.Source))
                {
                    _state.LatestMessage = text;
                }
                _state.BottomStatus = "";
                _bottomStatusUntil = DateTime.MinValue;
                MessageStore.Save(_messages);
                _view.RefreshShell();
                return;
            }
        }
        var sourceLabel = "微信";
        var muted = IsMessageSourceMuted(sourceLabel);
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = sourceLabel,
            Text = text,
            Muted = muted,
        };
        _messages.Insert(0, message);
        if (_messages.Count > MessageStore.MaxMessages)
        {
            _messages.RemoveAt(_messages.Count - 1);
        }
        if (!muted)
        {
            _unreadMessages = 1;
            _state.LatestMessage = text;
        }
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.BottomStatus = "";
        _bottomStatusUntil = DateTime.MinValue;
        MessageStore.Save(_messages);
        _view.RefreshShell();
        AppLog.Write($"Message: {message.Source} | {text}" + (muted ? " (muted)" : ""));
    }

    private void ShowWeChatCornerToast()
    {
        var icon = AppCatalog.GetAppIconSource(ResolveWeChatTargetKey());
        if (_messageToastWindow is { IsPersistent: true }) return;
        if (_messageToastWindow is not null && _messageToastWindow.IsLoaded && _messageToastWindow.IsVisible)
        {
            try
            {
                _messageToastWindow.RefreshWeChatAlert(icon);
                _messageToastWindow.Activate();
                AppLog.Write("Toast: refreshed WeChat corner alert");
                return;
            }
            catch (Exception error)
            {
                AppLog.Write("Toast: refresh failed " + error.Message);
                try { _messageToastWindow.Close(); } catch { }
                _messageToastWindow = null;
            }
        }
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = "微信",
            Text = "您有一条新消息",
        };
        var window = new MessageToastWindow(message, icon);
        _messageToastWindow = window;
        AttachToastClosed(window);
        window.Show();
        window.ShowActivated = false;
        window.Topmost = true;
        window.Visibility = Visibility.Visible;
        window.UpdateLayout();
        AppLog.Write("Toast: shown WeChat corner alert visible=" + window.IsVisible + " topmost=" + window.Topmost);
    }

    private void ShowWeChatVoiceToast()
    {
        var icon = AppCatalog.GetAppIconSource(ResolveWeChatTargetKey());
        if (_messageToastWindow is not null && _messageToastWindow.IsLoaded && _messageToastWindow.IsVisible)
        {
            try
            {
                _messageToastWindow.ShowVoiceAlert(icon);
                AppLog.Write("Toast: WeChat voice alert persistent=True");
                return;
            }
            catch (Exception error)
            {
                AppLog.Write("Toast: voice refresh failed " + error.Message);
                try { _messageToastWindow.Close(); } catch { }
                _messageToastWindow = null;
            }
        }
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = "微信",
            Text = "微信语音提示",
        };
        var window = new MessageToastWindow(message, icon, persistent: true, voiceAlert: true);
        _messageToastWindow = window;
        AttachToastClosed(window);
        window.Show();
        window.ShowActivated = false;
        window.Topmost = true;
        window.Visibility = Visibility.Visible;
        window.UpdateLayout();
        AppLog.Write("Toast: shown WeChat voice alert persistent=True visible=" + window.IsVisible + " topmost=" + window.Topmost);
    }

    private static string ResolveWeChatTargetKey()
    {
        var known = AppCatalog.All.FirstOrDefault(target =>
            NotificationMonitorService.ClassifyTarget(target) == NotificationAppKind.WeChat
            || (target.ProcessPatterns ?? Array.Empty<string>()).Any(pattern =>
                pattern.Contains("weixin", StringComparison.OrdinalIgnoreCase)
                || pattern.Contains("wechat", StringComparison.OrdinalIgnoreCase)));
        return known?.Key ?? "";
    }

    private int GetNotificationCount(ModeTarget target)
    {
        var kind = NotificationMonitorService.ClassifyTarget(target);
        if (kind == NotificationAppKind.WeChat)
        {
            return _audioAlertCounts.GetValueOrDefault(kind);
        }
        return _notificationCounts.GetValueOrDefault(kind);
    }

    private int GetAudioAlertCount(ModeTarget target)
    {
        var kind = NotificationMonitorService.ClassifyTarget(target);
        return _audioAlertCounts.GetValueOrDefault(kind);
    }

}
