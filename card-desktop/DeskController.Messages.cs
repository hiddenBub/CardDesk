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
    private void AddMessage(string source, string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0)
        {
            return;
        }
        var sourceLabel = string.IsNullOrWhiteSpace(source) ? "应用" : source.Trim();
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
            _unreadMessages++;
            _state.LatestMessage = text;
        }
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.BottomStatus = "";
        _bottomStatusUntil = DateTime.MinValue;
        _view.RefreshShell();
        MessageStore.Save(_messages);
        AppLog.Write($"Message: {message.Source} | {text}" + (muted ? " (muted)" : ""));
        if (!muted)
        {
            EnqueueMessageToast(message);
        }
    }

    private void EnqueueMessageToast(DeskMessage message)
    {
        _messageQueue.Enqueue(message);
        if (_messageToastWindow is null)
        {
            ShowNextMessageToast();
        }
    }

    private void ShowNextMessageToast()
    {
        if (_exiting || _messageToastWindow is not null || _messageQueue.Count == 0)
        {
            return;
        }
        DeskMessage? message = null;
        while (_messageQueue.Count > 0)
        {
            var candidate = _messageQueue.Dequeue();
            if (IsMessageSourceMuted(candidate.Source)) continue;
            message = candidate;
            break;
        }
        if (message is null)
        {
            return;
        }
        var window = new MessageToastWindow(message, ResolveAppIconForSource(message.Source));
        _messageToastWindow = window;
        AttachToastClosed(window);
        window.Show();
    }

    private void AttachToastClosed(MessageToastWindow window)
    {
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_messageToastWindow, window)) _messageToastWindow = null;
            ShowNextMessageToast();
        };
    }

    private static ImageSource? ResolveAppIconForSource(string? source)
    {
        var normalized = (source ?? "").Trim();
        if (normalized.Length == 0) return null;
        var known = AppCatalog.All.FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase)
            || normalized.Contains(target.Label, StringComparison.OrdinalIgnoreCase));
        if (known is null)
        {
            known = AppCatalog.GetAllTargets().FirstOrDefault(target =>
                string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase));
        }
        return known is null ? null : AppCatalog.GetAppIconSource(known.Key);
    }

    private void OpenMessageCenter()
    {
        if (_messageCenterWindow is not null)
        {
            _messageCenterWindow.Activate();
            return;
        }
        if (_viewMode != "desktop")
        {
            ExitToDesktop("three");
        }
        _unreadMessages = 0;
        _state.UnreadMessages = 0;
        _view.RefreshShell();
        var window = new MessageCenterWindow(
            () => _messages.ToList(),
            ClearMessages,
            OnMessageCenterMessageActivated,
            IsMessageSourceMuted,
            OnMessageCenterToggleMute);
        _messageCenterWindow = window;
        window.Closed += (_, _) => _messageCenterWindow = null;
        window.Show();
    }

    private void ClearMessages()
    {
        _messages.Clear();
        _unreadMessages = 0;
        _state.MessageCount = 0;
        _state.UnreadMessages = 0;
        _state.LatestMessage = "";
        MessageStore.Save(_messages);
        AppLog.Write("MessageCenter: cleared");
        _view.RefreshShell();
    }

    private void LoadMessageHistory()
    {
        try
        {
            var loaded = MessageStore.Load();
            if (loaded.Count == 0) return;
            _messages.AddRange(loaded);
            _state.MessageCount = _messages.Count;
            _state.LatestMessage = _messages.FirstOrDefault(message => !message.Muted)?.Text ?? "";
            AppLog.Write("MessageStore: loaded " + _messages.Count + " messages");
        }
        catch (Exception error)
        {
            AppLog.Warn("MessageStore: load failed " + error.Message);
        }
    }

    private bool IsMessageSourceMuted(string? source)
    {
        return MessageStore.IsMuted(_settings.MutedMessageSources, source);
    }

    /// <summary>Adds or removes a source from the mute list and persists the setting.</summary>
    private void OnMessageCenterToggleMute(string source)
    {
        var label = (source ?? "").Trim();
        if (label.Length == 0) return;
        var muted = (_settings.MutedMessageSources ?? new List<string>()).ToList();
        if (MessageStore.IsMuted(muted, label))
        {
            muted.RemoveAll(entry =>
            {
                var rule = (entry ?? "").Trim();
                if (rule.Length == 0) return true;
                if (string.Equals(rule, label, StringComparison.OrdinalIgnoreCase)) return true;
                return rule.EndsWith("*", StringComparison.Ordinal)
                    && label.StartsWith(rule[..^1], StringComparison.OrdinalIgnoreCase);
            });
            SetBottomStatus(Loc.T("已取消静音：") + label, 4000);
        }
        else
        {
            muted.Add(label);
            SetBottomStatus(Loc.T("已静音：") + label + Loc.T("（仍会记录到消息中心）"), 4000);
        }
        _settings.MutedMessageSources = MessageStore.NormalizeSources(muted);
        SettingsStore.Save(_settings);
        AppLog.Write("MessageMute: [" + string.Join(",", _settings.MutedMessageSources) + "]");
        _view.RefreshShell();
    }

    private void ClearNotificationStateForApp(string? appKey)
    {
        var target = AppCatalog.Get(appKey);
        var kind = NotificationMonitorService.ClassifyTarget(target);
        if (kind != NotificationAppKind.Other)
        {
            _notificationCounts[kind] = 0;
            _audioAlertCounts[kind] = 0;
            _audioLastAlertUtc.Remove(kind);
        }
        if (target is null) return;
        var labels = new[] { target.Label, NotificationMonitorService.Label(kind) }
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .ToArray();
        _messages.RemoveAll(message => labels.Any(label =>
            string.Equals((message.Source ?? "").Trim(), label.Trim(), StringComparison.OrdinalIgnoreCase)));
        MessageStore.Save(_messages);
        _unreadMessages = _messages.Count == 0 ? 0 : 1;
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.LatestMessage = _messages.Count > 0 ? _messages[0].Text : "";
    }

    private void OnMessageCenterMessageActivated(string source)
    {
        var kind = ResolveAppKindForSource(source);
        _messages.RemoveAll(message =>
            string.Equals((message.Source ?? "").Trim(), (source ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        MessageStore.Save(_messages);
        _unreadMessages = _messages.Count == 0 ? 0 : 1;
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.LatestMessage = _messages.Count > 0 ? _messages[0].Text : "";
        _state.BottomStatus = "";
        _bottomStatusUntil = DateTime.MinValue;

        if (kind != NotificationAppKind.Other)
        {
            _notificationCounts[kind] = 0;
            _audioAlertCounts[kind] = 0;
            _audioLastAlertUtc.Remove(kind);
        }
        var target = ResolveAppTargetForSource(source);

        if (!string.IsNullOrEmpty(_removingRecentKey))
        {
            _removingRecentKey = null;
        }
        RefreshRecentApps();
        _view.RefreshShell();

        try { _messageCenterWindow?.Close(); } catch { }
        _messageCenterWindow = null;
        if (target is not null)
        {
            OpenRecentApp(target.Key);
        }
        else
        {
            SetBottomStatus(Loc.F("已清空 {0} 的消息提示", string.IsNullOrWhiteSpace(source) ? Loc.T("该应用") : source));
        }
    }

    private static NotificationAppKind ResolveAppKindForSource(string? source)
    {
        var normalized = (source ?? "").Trim();
        if (normalized.Length == 0) return NotificationAppKind.Other;
        var exact = AppCatalog.GetAllTargets().FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase));
        return NotificationMonitorService.ClassifyTarget(exact ?? AppCatalog.Get(normalized));
    }

    private static ModeTarget? ResolveAppTargetForSource(string? source)
    {
        var normalized = (source ?? "").Trim();
        if (normalized.Length == 0) return null;
        var exact = AppCatalog.GetAllTargets().FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var known = AppCatalog.All.FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase)
            || normalized.Contains(target.Label, StringComparison.OrdinalIgnoreCase)
            || (NotificationMonitorService.ClassifyTarget(target) == NotificationMonitorService.ClassifyApp(normalized, normalized)
                && NotificationMonitorService.ClassifyApp(normalized, normalized) != NotificationAppKind.Other));
        if (known is not null) return known;
        return AppCatalog.GetAllTargets().FirstOrDefault(target =>
            string.Equals(target.Key, normalized, StringComparison.OrdinalIgnoreCase));
    }

}
