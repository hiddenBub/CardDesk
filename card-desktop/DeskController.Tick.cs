using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;
public sealed partial class DeskController
{
    private void OnTick()
    {
        if (_exiting)
        {
            return;
        }
        var tickStart = Stopwatch.GetTimestamp();
        RenderStats.TickCount++;
        if (ProcessCommandFile())
        {
            return;
        }
        _state.Now = DateTime.Now;
        RefreshPetVisual();
        PersistRecoverySnapshotIfDirty();
        TickCycleMode();
        var sectionStart = Stopwatch.GetTimestamp();
        UpdateMetrics();
        RenderStats.MetricsTicks += Stopwatch.GetTimestamp() - sectionStart;
        sectionStart = Stopwatch.GetTimestamp();
        RefreshTrayItems();
        RenderStats.TrayTicks += Stopwatch.GetTimestamp() - sectionStart;
        sectionStart = Stopwatch.GetTimestamp();
        RefreshManagedMetadata();
        RenderStats.MetadataTicks += Stopwatch.GetTimestamp() - sectionStart;
        AdoptPendingTargets();
        CleanupOrphanManagedWindows();
        MonitorAppMessages();
        sectionStart = Stopwatch.GetTimestamp();
        MonitorNotifications();
        MonitorAudioAlerts();
        RenderStats.NotifyTicks += Stopwatch.GetTimestamp() - sectionStart;
        if (_viewMode == "detail")
        {
            var detailManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (detailManaged is not null && Native.IsZoomed(detailManaged.Handle))
            {
                AppLog.Write("Detail native maximize intercepted -> desktop");
                ExitToDesktop("three");
            }
        }
        if (_viewMode == "detail"
            && !_managed.Any(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item)))
        {
            ExitToDesktop("three");
        }
        ApplyViewVisibility();
        sectionStart = Stopwatch.GetTimestamp();
        BuildSlots();
        RenderStats.BuildSlotsTicks += Stopwatch.GetTimestamp() - sectionStart;
        sectionStart = Stopwatch.GetTimestamp();
        if ((DateTime.UtcNow - _lastTickRepositionUtc).TotalSeconds >= 15)
        {
            _lastTickRepositionUtc = DateTime.UtcNow;
            RepositionAll();
        }
        RenderStats.RepositionTicks += Stopwatch.GetTimestamp() - sectionStart;
        if (!_taskbarHidden)
        {
            HideTaskbar();
        }
        if (_bottomStatusUntil != DateTime.MinValue && DateTime.Now > _bottomStatusUntil)
        {
            _bottomStatusUntil = DateTime.MinValue;
            _state.BottomStatus = "";
        }
        RefreshRecentAppsThrottled();
        // Periodic memory maintenance runs off the UI thread and is skipped
        // during transitions/modals. EmptyWorkingSet alone only hid pages while
        // forcing the collect on the UI thread could stall animations.
        if ((DateTime.UtcNow - _lastMemoryTrimUtc).TotalSeconds >= 300
            && _viewMode == "desktop"
            && !_modeSwitching
            && _cardPrismOverlay is null
            && _pageTransitionOverlay is null
            && _pageSlideTimer?.IsEnabled != true
            && _settingsWindow is null
            && _appPicker is null
            && _appCatalogWindow is null
            && _messageCenterWindow is null
            && _recentDeleteDialog is null
            && Interlocked.Exchange(ref _memoryTrimInFlight, 1) == 0)
        {
            _lastMemoryTrimUtc = DateTime.UtcNow;
            AppLog.Write("MemoryTrim: scheduled");
            _ = Task.Run(() =>
            {
                try
                {
                    GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
                    MemoryTrim.TrimWorkingSet();
                    AppLog.Write("MemoryTrim: complete");
                }
                catch
                {
                }
                finally
                {
                    Interlocked.Exchange(ref _memoryTrimInFlight, 0);
                }
            });
        }
        // Redraw only when something visible actually changed. The old
        // unconditional InvalidateVisual every second forced a full 2560x1600
        // OnRender (and its allocations) even while the desktop was idle.
        var shellSignature = ComputeShellSignature();
        if (!_hasTickShellSignature || shellSignature != _lastTickShellSignature)
        {
            _hasTickShellSignature = true;
            _lastTickShellSignature = shellSignature;
            _view.RefreshShell();
        }
        RenderStats.OnTickTicks += Stopwatch.GetTimestamp() - tickStart;
    }

    private int ComputeShellSignature()
    {
        var hash = new HashCode();
        hash.Add(_viewMode);
        hash.Add(_settings.Layout);
        hash.Add(_state.ViewMode);
        hash.Add(_state.CurrentLayout);
        hash.Add(_state.CurrentPage);
        hash.Add(_state.PageCount);
        hash.Add(_state.SelectedCardIndex);
        hash.Add(_state.CurrentMode);
        hash.Add(_state.ModeLabel);
        hash.Add(_state.Now.Hour);
        hash.Add(_state.Now.Minute);
        hash.Add(_state.BottomStatus);
        hash.Add(_state.LatestMessage);
        hash.Add(_state.MessageCount);
        hash.Add(_state.UnreadMessages);
        hash.Add(_state.ManagedCount);
        hash.Add(_state.CycleModeEnabled);
        hash.Add(_state.CycleRemainingSeconds);
        // Pet visuals have their own targeted invalidation path in
        // RefreshPetVisual/DesktopPet.Changed; including their changing frames
        // here would force a full-shell redraw every few seconds for nothing.
        foreach (var item in _state.LeftItems)
        {
            hash.Add(item.Id);
            hash.Add(item.Title);
            hash.Add(item.Value);
            hash.Add(item.Tooltip);
            hash.Add(item.Icon);
            hash.Add(item.Accent);
        }
        foreach (var item in _state.RightItems)
        {
            hash.Add(item.Id);
            hash.Add(item.Title);
            hash.Add(item.Value);
            hash.Add(item.Tooltip);
            hash.Add(item.Icon);
            hash.Add(item.Accent);
        }
        foreach (var item in _state.PinnedTrayItems)
        {
            hash.Add(item.Id);
            hash.Add(item.Title);
            hash.Add(item.Icon);
            hash.Add(item.Accent);
        }
        foreach (var slot in _state.Slots)
        {
            if (slot is null) continue;
            hash.Add(slot.HasWindow);
            hash.Add(slot.Handle);
            hash.Add(slot.AppKey);
            hash.Add(slot.Title);
            hash.Add(slot.Category);
            hash.Add(slot.Subtitle);
            hash.Add(slot.Icon);
            hash.Add(slot.AppIcon);
            hash.Add(slot.Accent);
            hash.Add(slot.Minimized);
            hash.Add(slot.NativeChrome);
            hash.Add(slot.BoundCount);
            hash.Add(slot.Span);
            hash.Add(slot.Selected);
        }
        foreach (var item in _state.RecentApps)
        {
            hash.Add(item.Key);
            hash.Add(item.Title);
            hash.Add(item.Icon);
            hash.Add(item.AppIcon);
            hash.Add(item.Accent);
            hash.Add(item.IsActive);
            hash.Add(item.IsClosing);
            hash.Add(item.IsFixed);
            hash.Add(item.InstanceCount);
            hash.Add(item.NotificationCount);
            hash.Add(item.AudioAlertCount);
        }
        hash.Add(_state.ColumnSpans?.Length ?? 0);
        if (_state.ColumnSpans is not null)
        {
            foreach (var span in _state.ColumnSpans) hash.Add(span);
        }
        hash.Add(_state.VisibleCardIndices?.Length ?? 0);
        if (_state.VisibleCardIndices is not null)
        {
            foreach (var index in _state.VisibleCardIndices) hash.Add(index);
        }
        return hash.ToHashCode();
    }

    private void TickCycleMode()
    {
        _state.CycleModeEnabled = _settings.CycleModeEnabled;
        _state.CycleIntervalMinutes = _settings.CycleIntervalMinutes;
        if (!_settings.CycleModeEnabled || _modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey) || _recentDeleteDialog is not null)
        {
            _nextCycleAtUtc = DateTime.MinValue;
            _state.CycleRemainingSeconds = 0;
            return;
        }
        if (_nextCycleAtUtc == DateTime.MinValue)
        {
            _nextCycleAtUtc = DateTime.UtcNow.AddMinutes(_settings.CycleIntervalMinutes);
        }
        var remaining = _nextCycleAtUtc - DateTime.UtcNow;
        _state.CycleRemainingSeconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
        if (remaining.TotalSeconds > 0)
        {
            return;
        }
        _nextCycleAtUtc = DateTime.UtcNow.AddMinutes(_settings.CycleIntervalMinutes);
        if (_viewMode != "desktop")
        {
            ExitToDesktop("three");
        }
        var modes = ScenarioModes.All;
        var current = Array.FindIndex(modes, mode => mode.Id == _settings.CurrentMode);
        var next = modes[(Math.Max(0, current) + 1) % modes.Length];
        _cycleIndex++;
        AppLog.Write($"CycleMode: rotate mode {_settings.CurrentMode} -> {next.Id} interval={_settings.CycleIntervalMinutes}m");
        ApplyMode(next.Id);
    }

}
