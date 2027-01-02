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
    private void UpdateMetrics()
    {
        var nowMetrics = DateTime.UtcNow;
        // PDH CPU sampling costs several ms. The top bar does not need a new
        // sample every second; three-second values keep it useful while
        // avoiding per-tick native queries and unnecessary full redraws.
        if (_lastMetricsSampleUtc == DateTime.MinValue
            || (nowMetrics - _lastMetricsSampleUtc).TotalSeconds >= 3)
        {
            _lastMetricsSampleUtc = nowMetrics;
            _batteryText = SystemMetrics.BatteryText(out _batteryPercent, out _batteryOnline);
            _cpuText = _cpu.Sample() is int cpu ? $"{cpu}%" : "—";
            _memoryText = $"{SystemMetrics.MemoryUsagePercent()}%";
        }
        // NetworkInterface.GetIsNetworkAvailable() costs ~20-30ms on this
        // machine; only query it when the network status item is visible and
        // cache the answer instead of probing every second.
        if (_settings.TopItems.Any(item => item.Visible && string.Equals(item.Id, "network", StringComparison.Ordinal)))
        {
            var nowNetwork = DateTime.UtcNow;
            if (_lastNetworkCheckUtc == DateTime.MinValue
                || (nowNetwork - _lastNetworkCheckUtc).TotalSeconds >= 15)
            {
                _lastNetworkCheckUtc = nowNetwork;
                _networkOnlineCache = SystemMetrics.NetworkOnline();
            }
            _networkText = _networkOnlineCache ? "在线" : "离线";
        }
        KickDshUpdate();
        _dshSnapshot = _dsh.Snapshot;
        UpdateTopItems();
    }

    private DateTime _lastDshKickUtc = DateTime.MinValue;
    private int _dshUpdateInFlight;

    /// <summary>
    /// DSH session decoding can take tens of milliseconds on large sessions, so
    /// it runs on the thread pool at a bounded cadence. The UI keeps rendering
    /// the last snapshot and picks up the new one on the next tick.
    /// </summary>
    private void KickDshUpdate()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastDshKickUtc).TotalMilliseconds < 2200) return;
        if (Interlocked.CompareExchange(ref _dshUpdateInFlight, 1, 0) != 0) return;
        _lastDshKickUtc = now;
        Task.Run(() =>
        {
            RenderStats.DshUpdateCount++;
            var dshStart = Stopwatch.GetTimestamp();
            try
            {
                _dsh.Update();
            }
            catch (Exception error)
            {
                AppLog.Warn("DshMetrics: background update failed " + error.Message);
            }
            finally
            {
                RenderStats.DshUpdateTicks += Stopwatch.GetTimestamp() - dshStart;
                Interlocked.Exchange(ref _dshUpdateInFlight, 0);
            }
        });
    }

    private void UpdateTopItems()
    {
        var left = new List<TopStatusItem>();
        var right = new List<TopStatusItem>();
        foreach (var setting in _settings.TopItems)
        {
            if (!setting.Visible)
            {
                continue;
            }
            var definition = StatusItemCatalog.Get(setting.Id);
            var item = new TopStatusItem
            {
                Id = setting.Id,
                Title = definition.ShortTitle,
                Icon = definition.Icon,
                Value = "",
                Accent = Color.FromRgb(159, 179, 200),
                Tooltip = Loc.T(definition.Title),
            };
            switch (setting.Id)
            {
                case "battery":
                    item.Value = _batteryPercent >= 0 ? _batteryPercent + "%" : "—";
                    item.Tooltip = Loc.T("电量：") + _batteryText;
                    item.Accent = _batteryPercent >= 0 && _batteryPercent <= 20 ? Color.FromRgb(248, 113, 113) : Color.FromRgb(74, 222, 128);
                    break;
                case "cpu":
                    item.Value = _cpuText;
                    item.Tooltip = Loc.T("CPU 占用：") + _cpuText;
                    item.Accent = Color.FromRgb(255, 180, 84);
                    break;
                case "memory":
                    item.Value = _memoryText;
                    item.Tooltip = Loc.T("内存占用：") + _memoryText;
                    item.Accent = Color.FromRgb(77, 163, 255);
                    break;
                case "agent":
                    item.Value = "";
                    item.Tooltip = Loc.T("Agent：") + Loc.T(_dshSnapshot.AgentStatus);
                    item.Accent = _dshSnapshot.AgentStatus switch
                    {
                        "工作中" => Color.FromRgb(74, 222, 128),
                        "等待授权" => Color.FromRgb(255, 180, 84),
                        "待命" => Color.FromRgb(77, 163, 255),
                        _ => Color.FromRgb(147, 168, 186),
                    };
                    break;
                case "tokens":
                    item.Value = _dshSnapshot.TotalTokens > 0 ? FormatTokens(_dshSnapshot.TotalTokens) : "—";
                    item.Tooltip = Loc.T("Token 用量：") + item.Value;
                    item.Accent = Color.FromRgb(181, 156, 255);
                    break;
                case "clock":
                    item.Value = _state.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
                    item.Tooltip = Loc.T("时间：") + item.Value;
                    item.Accent = Color.FromRgb(77, 163, 255);
                    break;
                case "network":
                    item.Value = "";
                    item.Tooltip = Loc.T("网络：") + Loc.T(_networkText);
                    item.Accent = _networkText == "在线" ? Color.FromRgb(74, 222, 128) : Color.FromRgb(248, 113, 113);
                    break;
                default:
                    continue;
            }
            if (setting.Side == Side.Left)
            {
                left.Add(item);
            }
            else
            {
                right.Add(item);
            }
        }
        _state.LeftItems = left;
        _state.RightItems = right;
        var signature = "L[" + string.Join(",", left.Select(item => item.Id)) + "] R[" + string.Join(",", right.Select(item => item.Id)) + "]";
        if (signature != _lastTopSignature)
        {
            _lastTopSignature = signature;
            AppLog.Write("TopItems: " + signature);
        }
    }

    private static string FormatTokens(long value)
    {
        if (value >= 1_000_000)
        {
            return (value / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        }
        if (value >= 1_000)
        {
            return (value / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K";
        }
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private void RefreshManagedMetadata()
    {
        foreach (var managed in _managed.ToList())
        {
            if (!_windows.IsAlive(managed))
            {
            _managed.Remove(managed);
            _backgroundMinimized.Remove(managed.Handle);
            _backgroundParked.Remove(managed.Handle);
            _viewHidden.Remove(managed.Handle);
                _windows.Forget(managed.Handle);
                continue;
            }
            _windows.UpdateMetadata(managed);
        }
        // Background windows are not in _managed; prune them here so a normally
        // closed application disappears from recent apps on the same tick.
        foreach (var handle in _backgroundMinimized.Where(item => !Native.IsWindow(item)).ToList())
        {
            _backgroundMinimized.Remove(handle);
            _backgroundParked.Remove(handle);
            _viewHidden.Remove(handle);
            _windows.Forget(handle);
        }
        _viewHidden.RemoveWhere(handle => !Native.IsWindow(handle));
    }

    private void BuildSlots()
    {
        var cards = _settings.Cards;
        var slots = new DeskSlot[cards.Count];
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            var target = AppCatalog.Get(card.AppKey);
            var managed = _managed.FirstOrDefault(item => item.SlotIndex == i && _windows.IsAlive(item));
            if (target?.IsLocalPet == true)
            {
                slots[i] = new DeskSlot
                {
                    HasWindow = false,
                    AppKey = DesktopPetService.AppKey,
                    Title = DesktopPetService.PetTitle,
                    Category = "DeepSeek Harness · 本地桌宠",
                    Subtitle = "常驻本地 · 0 token · 点击陪伴",
                    Icon = IconKind.DesktopPet,
                    AppIcon = AppCatalog.GetAppIconSource(DesktopPetService.AppKey),
                    Accent = Color.FromRgb(255, 166, 102),
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
            else if (managed is not null)
            {
                var visual = AppVisuals.Describe(managed.ProcessName, managed.Title);
                slots[i] = new DeskSlot
                {
                    HasWindow = true,
                    Handle = managed.Handle,
                    AppKey = card.AppKey,
                    Title = managed.Title,
                    Category = visual.Category == "应用" && target is not null ? target.Label : visual.Category,
                    Icon = visual.Icon,
                    AppIcon = target is null ? null : AppCatalog.GetInstalledIconSource(target.Key),
                    Accent = visual.Accent,
                    Minimized = managed.IsMinimized,
                    NativeChrome = !managed.CustomChrome,
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
            else if (target is not null)
            {
                var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
                slots[i] = new DeskSlot
                {
                    HasWindow = false,
                    AppKey = card.AppKey,
                    Title = target.Label,
                    Category = _modeSwitching ? "正在启动" : "等待应用",
                    Subtitle = _modeSwitching ? "正在启动…" : "点击重试或切换应用",
                    Icon = visual.Icon,
                    AppIcon = AppCatalog.GetInstalledIconSource(card.AppKey),
                    Accent = visual.Accent,
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
            else
            {
                slots[i] = new DeskSlot
                {
                    HasWindow = false,
                    AppKey = "",
                    Title = "空闲卡片",
                    Category = "可切换应用",
                    Subtitle = "点击选择应用",
                    Icon = IconKind.Add,
                    Accent = Color.FromRgb(159, 179, 200),
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
        }
        _state.Slots = slots;
        _state.SelectedCardIndex = _selectedCardIndex;
        _state.ManagedCount = _managed.Count;
    }

    private List<BottomQuickAction> BuildQuickActions()
    {
        var actions = new List<BottomQuickAction>();
        foreach (var key in new[] { "dsh", "edge" })
        {
            var target = AppCatalog.Get(key);
            if (target is null)
            {
                continue;
            }
            var index = -1;
            for (var i = 0; i < _settings.Cards.Count; i++)
            {
                if (_settings.Cards[i].HasBoundApp(key))
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
            {
                continue;
            }
            var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
            actions.Add(new BottomQuickAction
            {
                Label = target.Label,
                SlotIndex = index,
                Icon = target.Icon,
                Accent = visual.Accent,
            });
        }
        return actions;
    }

    private void SetBottomStatus(string text, int milliseconds = 6000)
    {
        text = Loc.T(text);
        _state.BottomStatus = text;
        _bottomStatusUntil = DateTime.Now.AddMilliseconds(milliseconds);
        _view.RefreshShell();
    }

    /// <summary>Writes a local health report and logs its summary.</summary>
    private void RunSelfCheck()
    {
        try
        {
            var recovery = RecoveryService.Load();
            var card = _selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
                ? _settings.Cards[_selectedCardIndex]
                : null;
            var input = new SelfCheckInput
            {
                Version = Program.AppVersion,
                ProcessId = Environment.ProcessId,
                Elevated = Native.IsCurrentProcessElevated(),
                Layout = _settings.Layout,
                CardCount = _settings.Cards.Count,
                ManagedWindows = _managed.Count,
                ParkedWindows = _backgroundParked.Count,
                ViewHiddenWindows = _viewHidden.Count,
                GesturesStarted = _edgeGestures.IsStarted,
                PointerFreeze = _edgeGestures.PointerFreeze,
                GestureLastState = _edgeGestures.LastState,
                TaskbarHidden = _taskbarHidden,
                RecoverySnapshotPresent = recovery is not null,
                RecoveryWindowCount = recovery?.Windows.Count ?? 0,
                NotificationStatus = _lastNotificationStatus,
                DshStatus = _dshSnapshot.AgentStatus + " / " + _dshSnapshot.SessionId,
                SettingsFileExists = File.Exists(SettingsStore.FilePath),
                SettingsBackupExists = File.Exists(SettingsStore.BackupPath),
                StartupBackupExists = File.Exists(SettingsStore.StartupBackupPath),
                SettingsHash = SettingsStore.SettingsHash(),
                LogBytes = SelfCheckService.CurrentLogBytes(),
                LogArchives = SelfCheckService.CountLogArchives(),
                PetSource = _desktopPet.SourceLabel
                    + (string.IsNullOrWhiteSpace(_settings.PetAssetDirectory) ? "" : " 素材目录=" + _settings.PetAssetDirectory)
                    + (string.IsNullOrWhiteSpace(_settings.PetPeekDirectory) ? "" : " 偷看图目录=" + _settings.PetPeekDirectory),
                PetState = _desktopPet.ActiveState,
                SelectedCard = card is null ? "-" : $"C{_selectedCardIndex + 1}[{card.AppKey}]",
                Display = DescribeDisplay(),
                ExcludedProcesses = string.Join(", ", _settings.ExcludedProcesses),
                MessageCount = _messages.Count,
                MutedMessageCount = _messages.Count(message => message.Muted),
                MutedSources = string.Join(", ", _settings.MutedMessageSources),
                UnreadMessages = _unreadMessages,
            };
            SelfCheckService.WriteReport(input);
            AppLog.Write("SelfCheck: report written version=" + input.Version + " pid=" + input.ProcessId
                + " managed=" + input.ManagedWindows + " gestures=" + input.GesturesStarted
                + " recoveryWindows=" + input.RecoveryWindowCount + " logBytes=" + input.LogBytes);
            SetBottomStatus(Loc.T("自检报告已生成：") + SelfCheckService.FilePath, 6000);
        }
        catch (Exception error)
        {
            AppLog.Warn("SelfCheck: failed " + error.Message);
            SetBottomStatus(Loc.T("自检失败：") + error.Message, 6000);
        }
    }

    private static bool IsPetCardCard(CardConfig card)
    {
        return card is not null && string.Equals(card.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyExcludedProcesses()
    {
        WindowManager.SetUserExcludedProcesses(_settings.ExcludedProcesses);
        if (_settings.ExcludedProcesses.Count > 0)
        {
            AppLog.Write("Exclusions: " + string.Join(",", _settings.ExcludedProcesses));
        }
    }

    /// <summary>Short display/DPI summary used by diagnostics and startup log.</summary>
    private string DescribeDisplay()
    {
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            var parts = screens.Select(screen =>
                screen.DeviceName + "=" + screen.Bounds.Width + "x" + screen.Bounds.Height
                + (screen.Primary ? "(primary)" : "")
                + (screen.WorkingArea.X + "," + screen.WorkingArea.Y + "," + screen.WorkingArea.Width + "x" + screen.WorkingArea.Height));
            double scale = 1.0;
            try
            {
                scale = VisualTreeHelper.GetDpi(_view).DpiScaleX;
            }
            catch { }
            return screens.Length + " 屏 [" + string.Join("; ", parts) + "] DPI缩放=" + scale.ToString("0.##", CultureInfo.InvariantCulture);
        }
        catch (Exception error)
        {
            return "unavailable: " + error.Message;
        }
    }

}
