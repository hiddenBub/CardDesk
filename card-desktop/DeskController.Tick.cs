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
        if ((DateTime.UtcNow - _lastMemoryTrimUtc).TotalSeconds >= 300
            && _viewMode == "desktop"
            && _cardPrismOverlay is null
            && _pageTransitionOverlay is null
            && _settingsWindow is null
            && _appPicker is null
            && _appCatalogWindow is null
            && _messageCenterWindow is null)
        {
            _lastMemoryTrimUtc = DateTime.UtcNow;
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            MemoryTrim.TrimWorkingSet();
        }
        _view.RefreshShell();
        RenderStats.OnTickTicks += Stopwatch.GetTimestamp() - tickStart;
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
