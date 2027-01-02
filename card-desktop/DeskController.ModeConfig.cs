using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;
public sealed partial class DeskController
{
    private void OnLayoutChanged()
    {
        RepositionAll();
        _view.RefreshShell();
    }

    private void OnLayoutSettled()
    {
        if (_viewMode != "desktop" || _state.ColumnSpans.Length != _state.VisibleCardIndices.Length)
        {
            return;
        }
        var visibleCount = _state.ColumnSpans.Length;
        if (visibleCount == 3)
        {
            _settings.ThreeSpans = _state.ColumnSpans.ToArray();
        }
        else if (visibleCount == 2)
        {
            _settings.TwoSpans = _state.ColumnSpans.ToArray();
        }
        else
        {
            return;
        }
        SettingsStore.Save(_settings);
        SetBottomStatus(Loc.F("卡片宽度：{0} 列（12 列网格）", string.Join(" / ", _state.ColumnSpans)), 5000);
        _view.RefreshShell();
    }

    private void ResetGrid()
    {
        if (_modeSwitching || _exiting || _viewMode != "desktop" || _settings.Layout == "one")
        {
            return;
        }
        var visibleCount = _state.ColumnSpans.Length;
        var even = DeskGeometry.EvenSpans(visibleCount);
        if (visibleCount == 3)
        {
            _settings.ThreeSpans = even;
        }
        else if (visibleCount == 2)
        {
            _settings.TwoSpans = even;
        }
        else
        {
            return;
        }
        _state.ColumnSpans = even;
        SettingsStore.Save(_settings);
        RepositionAll();
        SetBottomStatus(Loc.F("已均分卡片：{0} 列", string.Join(" / ", even)));
        _view.RefreshShell();
    }

    private void SelectCard(int index)
    {
        if (_settings.Cards.Count == 0 || _viewMode == "detail")
        {
            return;
        }
        _selectedCardIndex = Math.Clamp(index, 0, _settings.Cards.Count - 1);
        var petSelectionChanged = _selectedCardIndex != _lastPetSelectedIndex;
        if (petSelectionChanged) TriggerPetWalkIfChanged();
        ClearNotificationStateForApp(_settings.Cards[_selectedCardIndex].AppKey);
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        AppLog.Write($"SelectCard: index={_selectedCardIndex} mode={_viewMode} layout={_settings.Layout}");
        var targetPage = _selectedCardIndex / 3;
        if (_settings.CurrentPage != targetPage)
        {
            _settings.CurrentPage = targetPage;
            SettingsStore.Save(_settings);
        }
        TouchRecentApp(_settings.Cards[_selectedCardIndex].AppKey);
        _state.SelectedCardIndex = _selectedCardIndex;
        UpdateVisibleLayout(applyVisibility: true);
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex);
        if (managed is not null && _windows.IsAlive(managed))
        {
            if (Native.IsIconic(managed.Handle) || !Native.IsWindowVisible(managed.Handle))
            {
                Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
                managed.IsMinimized = false;
            }
            _viewHidden.Remove(managed.Handle);
            _backgroundMinimized.Remove(managed.Handle);
            _backgroundParked.Remove(managed.Handle);
        }
        BuildSlots();
        RepositionAll();
        if (managed is not null && _windows.IsAlive(managed) && _viewMode != "detail")
        {
            // Selecting a card (including from the recent dock) brings that card's
            // actual application window to the foreground instead of only changing
            // the colored border behind another overlapping window.
            _expectedActivationHandle = managed.Handle;
            _expectedActivationUntilUtc = DateTime.UtcNow.AddSeconds(6);
            _windows.Activate(managed);
        }
        RefreshPetVisual(force: true);
        _view.RefreshShell();
    }

    private void ApplyMode(string modeId)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            return;
        }
        var mode = ScenarioModes.Get(modeId);
        if (_viewMode != "desktop")
        {
            _viewMode = "desktop";
            _settings.Layout = "three";
            SetDetailChrome(false);
        }
        var resetSpans = false;
        if (_settings.Cards.Count == 3)
        {
            for (var i = 0; i < 3; i++)
            {
                _settings.Cards[i].SetSingleApp(mode.Targets[i].Key);
            }
        }
        else
        {
            _settings.Cards = mode.Targets.Select(target => new CardConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                AppKey = target.Key,
                BoundApps = new List<string> { target.Key },
                Span = 4,
            }).ToList();
            resetSpans = true;
        }
        _selectedCardIndex = 0;
        _state.SelectedCardIndex = 0;
        _settings.CurrentMode = mode.Id;
        _state.CurrentMode = mode.Id;
        _state.ModeLabel = mode.Label;
        if (resetSpans)
        {
            ResetLayoutSpansForCardCount();
        }
        else
        {
            EnsureLayoutSpans();
        }
        UpdateVisibleLayout(applyVisibility: true);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        var modeLabel = Loc.T(mode.Label);
        _ = ApplyConfigurationAsync(
            Loc.F("正在切换到{0}模式…", modeLabel),
            Loc.F("已切换到{0}模式", modeLabel));
    }

    private async Task ApplyConfigurationAsync(string workingStatus, string doneStatus, bool activateSelected = false, int launchSlot = LaunchAllSlots)
    {
        workingStatus = Loc.T(workingStatus);
        doneStatus = Loc.T(doneStatus);
        if (_modeSwitching || _exiting)
        {
            return;
        }
        var applyWatch = Stopwatch.StartNew();
        _modeSwitching = true;
        _lastActivatedHandleRaw = 0;
        AppLog.Write($"ApplyConfig: begin cards={_settings.Cards.Count} mode={_settings.CurrentMode}");
        _state.BottomStatus = workingStatus;
        _bottomStatusUntil = DateTime.MinValue;
        _view.RefreshShell();
        try
        {
            // Let the UI thread paint the switched-in card (and process user
            // input) before the heavy window scan, settings write and layout
            // pass start. Previously all of this ran synchronously inside the
            // button-click / command handling and froze input right after a
            // switch. A yield resumes on the WPF dispatcher at normal priority.
            await Task.Yield();
            var cards = _settings.Cards;
            var targets = cards.Select(card => AppCatalog.Get(card.AppKey)).ToArray();
            // Enumerate top-level windows once and derive both the visible/
            // tracked working set and the hidden-hostable superset locally.
            InvalidateCandidateCache();
            var allCandidates = GetAllCandidatesCached();
            var candidates = GetTrackedCandidatesCached();
            var handles = new IntPtr[cards.Count];
            for (var i = 0; i < cards.Count; i++)
            {
                if (targets[i] is not null)
                {
                    handles[i] = FindTargetCandidate(targets[i]!, candidates, handles);
                }
            }
            var hiddenHostable = allCandidates.Where(item => !Native.IsWindowAboveSelfPrivilege(item.Handle)).ToList();
            for (var i = 0; i < cards.Count; i++)
            {
                if (targets[i] is null || handles[i] != IntPtr.Zero) continue;
                var hidden = ApplicationWindowResolver.FindBestCandidate(targets[i]!, hiddenHostable, handles);
                if (hidden is null) continue;
                handles[i] = hidden.Handle;
                if (!candidates.Any(item => item.Handle == hidden.Handle)) candidates.Add(hidden);
                AppLog.Write($"ApplyConfig: existing hidden key={targets[i]!.Key} hwnd=0x{hidden.Handle.ToInt64():X} -> reveal");
            }
            if (_preferredInstanceHandle != IntPtr.Zero)
            {
                var preferredHandle = _preferredInstanceHandle;
                var preferredKey = _preferredInstanceKey;
                var preferredSlot = _preferredInstanceSlot;
                _preferredInstanceHandle = IntPtr.Zero;
                _preferredInstanceKey = "";
                _preferredInstanceSlot = -1;
                if (preferredSlot >= 0 && preferredSlot < cards.Count
                    && Native.IsWindow(preferredHandle) && !Native.IsWindowAboveSelfPrivilege(preferredHandle)
                    && targets[preferredSlot] is not null
                    && string.Equals(cards[preferredSlot].AppKey, preferredKey, StringComparison.OrdinalIgnoreCase))
                {
                    var preferredCandidate = candidates.FirstOrDefault(item => item.Handle == preferredHandle);
                    if (preferredCandidate is null)
                    {
                        preferredCandidate = hiddenHostable.FirstOrDefault(item => item.Handle == preferredHandle);
                        if (preferredCandidate is not null) candidates.Add(preferredCandidate);
                    }
                    if (preferredCandidate is not null)
                    {
                        var previousHandle = handles[preferredSlot];
                        for (var j = 0; j < handles.Length; j++)
                        {
                            if (j != preferredSlot && handles[j] == preferredHandle) handles[j] = previousHandle;
                        }
                        handles[preferredSlot] = preferredHandle;
                        AppLog.Write($"ApplyConfig: preferred-instance key={preferredKey} slot={preferredSlot} hwnd=0x{preferredHandle.ToInt64():X} previous=0x{previousHandle.ToInt64():X}");
                    }
                }
            }
            AppLog.Write("ApplyConfig: handles=" + string.Join(",", handles.Select(handle => handle == IntPtr.Zero ? "missing" : "0x" + handle.ToInt64().ToString("X"))));
            // Remember windows that existed before a cold launch so that a new
            // top-level window produced by a launcher/helper process can be
            // attributed to the card that requested it.
            _launchSnapshots.Clear();
            foreach (var c in candidates) _launchSnapshots.Add(c.Handle);
            _launchCandidates.Clear();
            var launchToken = Guid.NewGuid();
            var launchIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var launchedSlots = new HashSet<int>();
            for (var i = 0; i < cards.Count; i++)
            {
                if (targets[i] is not null && handles[i] == IntPtr.Zero
                    && (launchSlot == LaunchAllSlots || launchSlot == i))
                {
                    var identity = AppCatalog.AppIdentityKey(targets[i]!);
                    if (!launchIdentities.Add(identity))
                    {
                        AppLog.Write($"Launch: skip duplicate-in-flight identity={identity} key={targets[i]!.Key}");
                        continue;
                    }
                    // Local pet cards have no window to wait for; TryLaunch still
                    // performs the pet trigger, but must not enter the launch wait.
                    if (TryLaunch(targets[i]!, launchToken) && !targets[i]!.IsLocalPet)
                    {
                        launchedSlots.Add(i);
                    }
                }
            }

            // Wait only for windows this pass actually launched. Previously the
            // loop waited for every missing card, so a single unembeddable app
            // (or a missing card this call was never asked to launch) made every
            // switch and removal wait the full 15 second deadline.
            var waitSlots = LaunchWaitPolicy.PendingLaunches(launchedSlots, handles);
            if (waitSlots.Length > 0)
            {
                // Chromium/UWP launchers may take more than 8 seconds to publish their first
                // top-level window (cold Windows Security, Electron shells, browser first-run).
                // Keep waiting long enough for slow system sandboxed apps, but poll often
                // enough to bind ordinary Win32 windows immediately.
                var deadline = DateTime.UtcNow.AddSeconds(15);
                while (DateTime.UtcNow < deadline)
                {
                    await Task.Delay(200);
                    InvalidateCandidateCache();
                    candidates = GetTrackedCandidatesCached();
                    RefreshLaunchCandidates(candidates);
                    for (var i = 0; i < cards.Count; i++)
                    {
                        if (targets[i] is not null && !targets[i]!.IsLocalPet && handles[i] == IntPtr.Zero)
                        {
                            handles[i] = FindTargetCandidate(targets[i]!, candidates, handles);
                        }
                    }
                    if (LaunchWaitPolicy.PendingLaunches(waitSlots, handles).Length == 0)
                    {
                        break;
                    }
                }
            }

            var oldManagedToPark = new List<ManagedWindow>();
            foreach (var managed in _managed.ToList())
            {
                if (handles.Contains(managed.Handle))
                {
                    continue;
                }
                if (!_windows.IsAlive(managed))
                {
                    _managed.Remove(managed);
                    _viewHidden.Remove(managed.Handle);
                    _backgroundMinimized.Remove(managed.Handle);
                    _backgroundParked.Remove(managed.Handle);
                    continue;
                }
                _viewHidden.Remove(managed.Handle);
                _managed.Remove(managed);
                oldManagedToPark.Add(managed);
            }

            for (var i = 0; i < cards.Count; i++)
            {
                if (handles[i] == IntPtr.Zero)
                {
                    continue;
                }
                var existing = _managed.FirstOrDefault(item => item.Handle == handles[i]);
                if (existing is null && _backgroundParked.TryGetValue(handles[i], out var reused))
                {
                    // Reuse the already-attached window wrapper instead of
                    // re-applying chrome/region on a warm-parked WebView2/Qt
                    // surface. Re-attaching could trigger a white repaint flash.
                    _backgroundParked.Remove(handles[i]);
                    _backgroundMinimized.Remove(handles[i]);
                    _warmParked.Remove(handles[i]);
                    _warmParkBodies.Remove(handles[i]);
                    reused.SlotIndex = i;
                    reused.IsMinimized = false;
                    _windows.PrepareManaged(reused);
                    _managed.Add(reused);
                    existing = reused;
                    AppLog.Write($"ApplyConfig: reuse-parked key={targets[i]?.Key} hwnd=0x{reused.Handle.ToInt64():X} slot={i}");
                }
                if (existing is not null)
                {
                    existing.SlotIndex = i;
                    if (Native.IsIconic(existing.Handle) || !Native.IsWindowVisible(existing.Handle))
                    {
                        Native.ShowWindow(existing.Handle, Native.SW_RESTORE);
                    }
                    _backgroundMinimized.Remove(existing.Handle);
                    _backgroundParked.Remove(existing.Handle);
                    _warmParkBodies.Remove(existing.Handle);
                    continue;
                }
                var candidate = candidates.FirstOrDefault(item => item.Handle == handles[i]);
                if (candidate is null)
                {
                    continue;
                }
                var managed = _windows.Attach(candidate, i);
                _managed.Add(managed);
                _backgroundMinimized.Remove(managed.Handle);
                _backgroundParked.Remove(managed.Handle);
                if (!Native.IsWindowVisible(managed.Handle) || Native.IsIconic(managed.Handle))
                {
                    _windows.Unpark(managed);
                    AppLog.Write($"ApplyConfig: revealed hidden key={targets[i]?.Key} hwnd=0x{managed.Handle.ToInt64():X}");
                }
            }

            if (oldManagedToPark.Count > 0)
            {
                // Position and show the incoming windows first while the outgoing
                // windows still occupy their cards; then park the outgoing ones.
                // This avoids a blank card frame between detach and attach.
                RepositionAll();
                foreach (var managed in oldManagedToPark)
                {
                    if (!_windows.IsAlive(managed)) continue;
                    var slot = managed.SlotIndex;
                    var hasIncomingWindow = slot >= 0 && slot < handles.Length && handles[slot] != IntPtr.Zero;
                    var warm = hasIncomingWindow
                        && (_viewMode == "desktop" || _viewMode == "focus")
                        && Native.IsWindowVisible(managed.Handle)
                        && !Native.IsIconic(managed.Handle);
                    if (warm)
                    {
                        // Keep the outgoing app at the same on-screen rect behind
                        // the incoming app. Moving a Chromium/WebView2 window
                        // offscreen makes it suspend and repaint blank white when
                        // restored, which is the flash seen on switching back.
                        _warmParked.Add(managed.Handle);
                        if (TryGetWarmParkBody(managed, out var parkedBody))
                        {
                            _warmParkBodies[managed.Handle] = parkedBody;
                        }
                        else
                        {
                            _warmParkBodies.Remove(managed.Handle);
                        }
                    }
                    else
                    {
                        _windows.ParkOffscreen(managed);
                        _warmParked.Remove(managed.Handle);
                        _warmParkBodies.Remove(managed.Handle);
                    }
                    _backgroundMinimized.Add(managed.Handle);
                    _backgroundParked[managed.Handle] = managed;
                    AppLog.Write($"ApplyConfig: {(warm ? "warm-park" : "park-old")} hwnd=0x{managed.Handle.ToInt64():X} slot={managed.SlotIndex}");
                }
            }

            var boundTargets = _settings.Cards
                .SelectMany(card => card.BoundApps ?? new List<string>())
                .Select(key => AppCatalog.Get(key))
                .Where(target => target is not null)
                .ToList();
            var visibleOthers = candidates;
            foreach (var candidate in visibleOthers)
            {
                if (handles.Contains(candidate.Handle) || _managed.Any(item => item.Handle == candidate.Handle))
                {
                    continue;
                }
                if (_backgroundMinimized.Contains(candidate.Handle))
                {
                    continue;
                }
                if (Native.IsWindowAboveSelfPrivilege(candidate.Handle))
                {
                    if (boundTargets.Any(target => ApplicationWindowResolver.IsMatch(target!, candidate)))
                    {
                        AppLog.Write($"ApplyConfig: skip-elevated-bound hwnd=0x{candidate.Handle.ToInt64():X} class={candidate.ClassName} title={candidate.Title}");
                    }
                    continue;
                }
                if (boundTargets.Any(target => ApplicationWindowResolver.IsMatch(target!, candidate)))
                {
                    var parked = _windows.TrackAndPark(candidate);
                    _backgroundMinimized.Add(parked.Handle);
                    _backgroundParked[parked.Handle] = parked;
                    AppLog.Write($"ApplyConfig: park-background hwnd=0x{parked.Handle.ToInt64():X} class={candidate.ClassName} title={candidate.Title}");
                    continue;
                }
                if (Native.IsWindowVisible(candidate.Handle))
                {
                    AppLog.Write($"ApplyConfig: hide-unhandled hwnd=0x{candidate.Handle.ToInt64():X} class={candidate.ClassName} title={candidate.Title}");
                }
                _windows.MinimizeWindow(candidate.Handle);
                _backgroundMinimized.Add(candidate.Handle);
            }

            SettingsStore.Save(_settings);
            var missingLabels = cards.Select((card, index) =>
            {
                if (targets[index] is null || targets[index]!.IsLocalPet || handles[index] != IntPtr.Zero
                    || (launchSlot == LaunchAllSlots || launchSlot != index))
                {
                    return null;
                }
                var missingTarget = targets[index]!;
                if (AppCatalog.IsTaskManagerTarget(missingTarget)
                    && Process.GetProcessesByName("Taskmgr").Any(process => Native.IsProcessAboveSelfPrivilege(process.Id)))
                {
                    return Loc.T(missingTarget.Label) + Loc.T("（管理员权限，无法嵌入）");
                }
                return Loc.T(missingTarget.Label);
            }).Where(label => label is not null).ToArray();
            SetBottomStatus(missingLabels.Length == 0
                ? doneStatus
                : Loc.F("{0}，未找到：{1}", doneStatus, string.Join(Loc.IsEnglish ? ", " : "、", missingLabels)), 8000);
            AppLog.Write($"ApplyConfig: completed {doneStatus} elapsedMs={applyWatch.ElapsedMilliseconds} launched=[{string.Join(",", launchedSlots)}] waited=[{string.Join(",", waitSlots)}]");
        }
        catch (Exception error)
        {
            AppLog.Write("ApplyConfig error: " + error);
            SetBottomStatus(Loc.F("更新卡片失败：{0}", error.Message), 8000);
        }
        finally
        {
            _modeSwitching = false;
            // Launch ancestry is only needed while this apply pass is polling.
            _launchedRootProcesses.Clear();
            _launchCandidates.Clear();
            _launchSnapshots.Clear();
            RefreshManagedMetadata();
            EnsureLayoutSpans();
            UpdateVisibleLayout(applyVisibility: true);
            BuildSlots();
            RepositionAll();
            FlushPageSlide();
            if (_viewMode == "detail" && !_managed.Any(item => item.SlotIndex == _selectedCardIndex))
            {
                ExitToDesktop("three");
            }
            _view.RefreshShell();
            RefreshPetVisual(force: true);
            PersistRecoverySnapshotIfDirty();
            if (activateSelected && !_exiting && _viewMode != "detail")
            {
                var activeWindow = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
                if (activeWindow is not null)
                {
                    _expectedActivationHandle = activeWindow.Handle;
                    _expectedActivationUntilUtc = DateTime.UtcNow.AddSeconds(6);
                    _lastSwitchActivityUtc = DateTime.UtcNow;
                    _windows.Activate(activeWindow);
                    Interlocked.Exchange(ref _lastActivatedHandleRaw, activeWindow.Handle.ToInt64());
                    AppLog.Write($"ApplyConfig: activated slot={_selectedCardIndex} app={_settings.Cards[Math.Clamp(_selectedCardIndex, 0, _settings.Cards.Count - 1)].AppKey} hwnd=0x{activeWindow.Handle.ToInt64():X}");
                }
            }
        }
    }

}
