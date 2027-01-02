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
    private void RefreshRecentApps()
    {
        var visibleOrTracked = GetTrackedCandidatesCached();
        var allInstances = GetAllCandidatesCached();
        RefreshRecentAppsCore(visibleOrTracked, allInstances);
    }

    /// <summary>
    /// Lightweight indicator refresh for hot paths (card selection, foreground
    /// changes, notification badges). Never enumerates top-level windows.
    /// </summary>
    private void UpdateRecentIndicators()
    {
        var activeKey = _selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
            ? _settings.Cards[_selectedCardIndex].AppKey : "";
        var activeTarget = string.IsNullOrWhiteSpace(activeKey) ? null : AppCatalog.Get(activeKey);
        var activeIdentity = activeTarget is null ? "" : AppCatalog.AppIdentityKey(activeTarget);
        foreach (var item in _state.RecentApps)
        {
            var target = AppCatalog.Get(item.Key);
            item.IsActive = target is not null && activeIdentity.Length > 0
                && string.Equals(AppCatalog.AppIdentityKey(target), activeIdentity, StringComparison.OrdinalIgnoreCase);
            item.NotificationCount = target is null ? 0 : GetNotificationCount(target);
            item.AudioAlertCount = target is null ? 0 : GetAudioAlertCount(target);
        }
    }

    private void UpdateRecentActiveState()
    {
        var activeKey = _selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
            ? _settings.Cards[_selectedCardIndex].AppKey : "";
        var activeTarget = string.IsNullOrWhiteSpace(activeKey) ? null : AppCatalog.Get(activeKey);
        var activeIdentity = activeTarget is null ? "" : AppCatalog.AppIdentityKey(activeTarget);
        foreach (var item in _state.RecentApps)
        {
            var target = AppCatalog.Get(item.Key);
            item.IsActive = target is not null && activeIdentity.Length > 0
                && string.Equals(AppCatalog.AppIdentityKey(target), activeIdentity, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Tick-driven refresh. Building the list matches every catalog target
    /// against every candidate window (tens of milliseconds with ~120 targets),
    /// so skip it while the window set, bindings, selection and counters are
    /// unchanged. A periodic forced refresh picks up catalog changes.
    /// </summary>
    private void RefreshRecentAppsThrottled()
    {
        var nowPeriodic = DateTime.UtcNow;
        if ((nowPeriodic - _lastRecentPeriodicUtc).TotalSeconds < 180) return;
        // Never run the expensive scan in the middle of a transition or modal
        // dialog; leave the timestamp untouched so it retries next tick.
        if (_exiting || _modeSwitching || _removingRecentKey is not null
            || _cardPrismOverlay is not null || _pageTransitionOverlay is not null
            || _pageSlideTimer?.IsEnabled == true || _pageSlidePendingDirection != 0
            || _settingsWindow is not null || _appPicker is not null
            || _appCatalogWindow is not null || _messageCenterWindow is not null
            || _recentDeleteDialog is not null)
        {
            return;
        }
        _lastRecentPeriodicUtc = nowPeriodic;
        var candidatesStart = Stopwatch.GetTimestamp();
        // One EnumWindows pass: the untracked-hidden superset is filtered down
        // to the visible/tracked set instead of enumerating the shell twice.
        var allInstances = GetAllCandidatesCached();
        var visibleOrTracked = GetTrackedCandidatesCached();
        _tickCandidates = visibleOrTracked;
        _tickCandidatesUtc = nowPeriodic;
        RenderStats.RecentCandidateTicks += Stopwatch.GetTimestamp() - candidatesStart;
        RenderStats.RecentCandidateCount += allInstances.Count;
        var hash = new HashCode();
        hash.Add(_selectedCardIndex);
        hash.Add(_removingRecentKey ?? "");
        hash.Add(_modeSwitching);
        hash.Add(_view.IsRecentEditMode);
        hash.Add(AppCatalog.GetAllTargets().Length);
        foreach (var candidate in allInstances)
        {
            hash.Add(candidate.Handle);
            hash.Add(candidate.ProcessId);
            hash.Add(candidate.ProcessName ?? "");
            hash.Add(candidate.Title ?? "");
            hash.Add(candidate.ClassName ?? "");
        }
        foreach (var candidate in visibleOrTracked)
        {
            hash.Add(candidate.Handle);
        }
        foreach (var card in _settings.Cards)
        {
            hash.Add(card.AppKey ?? "");
            foreach (var bound in card.BoundApps ?? new List<string>())
            {
                hash.Add(bound);
            }
        }
        foreach (var managed in _managed)
        {
            hash.Add(managed.Handle);
            hash.Add(managed.SlotIndex);
            hash.Add(managed.Title ?? "");
            hash.Add(managed.IsMinimized);
        }
        foreach (var pair in _notificationCounts)
        {
            hash.Add(pair.Key);
            hash.Add(pair.Value);
        }
        foreach (var pair in _audioAlertCounts)
        {
            hash.Add(pair.Key);
            hash.Add(pair.Value);
        }
        var signature = hash.ToHashCode();
        if (signature == _lastRecentInputHash && (nowPeriodic - _lastRecentComputeUtc).TotalSeconds < 15)
        {
            return;
        }
        _lastRecentInputHash = signature;
        _lastRecentComputeUtc = nowPeriodic;
        RenderStats.RecentRefreshCount++;
        var start = Stopwatch.GetTimestamp();
        try
        {
            RefreshRecentAppsCore(visibleOrTracked, allInstances);
        }
        finally
        {
            RenderStats.RecentTicks += Stopwatch.GetTimestamp() - start;
        }
    }

    private void RefreshRecentAppsCore(List<WindowCandidate> visibleOrTracked, List<WindowCandidate> allInstances)
    {
        var targetLoopStart = Stopwatch.GetTimestamp();
        var previousIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _state.RecentApps)
        {
            var prior = AppCatalog.Get(item.Key);
            if (prior is not null) previousIdentities.Add(AppCatalog.AppIdentityKey(prior));
        }
        var activeTarget = _selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
            ? AppCatalog.Get(_settings.Cards[_selectedCardIndex].AppKey) : null;
        var activeIdentity = activeTarget is null ? "" : AppCatalog.AppIdentityKey(activeTarget);
        var removingTarget = string.IsNullOrEmpty(_removingRecentKey) ? null : AppCatalog.Get(_removingRecentKey);
        var removingIdentity = removingTarget is null ? "" : AppCatalog.AppIdentityKey(removingTarget);
        var targetsByIdentity = new Dictionary<string, List<ModeTarget>>(StringComparer.OrdinalIgnoreCase);
        var runningKeys = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in AppCatalog.GetAllTargets())
        {
            var identity = AppCatalog.AppIdentityKey(target);
            if (!targetsByIdentity.TryGetValue(identity, out var group))
            {
                group = new List<ModeTarget>();
                targetsByIdentity[identity] = group;
                runningKeys[identity] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            if (!group.Any(item => string.Equals(item.Key, target.Key, StringComparison.OrdinalIgnoreCase)))
                group.Add(target);
            if (visibleOrTracked.Any(candidate => ApplicationWindowResolver.IsMatch(target, candidate))
                || (previousIdentities.Contains(identity)
                    && allInstances.Any(candidate => ApplicationWindowResolver.IsMatch(target, candidate))))
                runningKeys[identity].Add(target.Key);
        }
        RenderStats.RecentTargetLoopTicks += Stopwatch.GetTimestamp() - targetLoopStart;
        foreach (var managed in _managed)
        {
            if (managed.SlotIndex < 0 || managed.SlotIndex >= _settings.Cards.Count || !_windows.IsAlive(managed)) continue;
            var key = _settings.Cards[managed.SlotIndex].AppKey;
            if (string.IsNullOrEmpty(key)) continue;
            var target = AppCatalog.Get(key);
            if (target is null) continue;
            var identity = AppCatalog.AppIdentityKey(target);
            if (!targetsByIdentity.TryGetValue(identity, out var group))
            {
                group = new List<ModeTarget>();
                targetsByIdentity[identity] = group;
                runningKeys[identity] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            if (!group.Any(item => string.Equals(item.Key, target.Key, StringComparison.OrdinalIgnoreCase)))
                group.Add(target);
            runningKeys[identity].Add(target.Key);
        }
        var items = new List<RecentAppItem>();
        var representatives = new List<(RecentAppItem Item, string Semantic, string Identity)>();
        var fixedKeys = new[] { "dsh", "edge" };
        foreach (var pair in targetsByIdentity)
        {
            var identity = pair.Key;
            var targets = pair.Value;
            var running = runningKeys[identity];
            if (running.Count == 0) continue;
            var repKey = "";
            var orderedSlots = Enumerable.Range(0, _settings.Cards.Count)
                .OrderBy(slot => slot == _selectedCardIndex ? 0 : 1)
                .ThenBy(slot => slot)
                .ToList();
            foreach (var slot in orderedSlots)
            {
                if (!_managed.Any(managed => managed.SlotIndex == slot && _windows.IsAlive(managed))) continue;
                var card = _settings.Cards[slot];
                foreach (var bound in card.BoundApps ?? new List<string>())
                {
                    if (!running.Contains(bound)) continue;
                    var boundTarget = AppCatalog.Get(bound);
                    if (boundTarget is not null
                        && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                    {
                        repKey = bound;
                        break;
                    }
                }
                if (repKey.Length > 0) break;
            }
            if (repKey.Length == 0)
            {
                foreach (var card in _settings.Cards)
                {
                    foreach (var bound in card.BoundApps ?? new List<string>())
                    {
                        if (!running.Contains(bound)) continue;
                        var boundTarget = AppCatalog.Get(bound);
                        if (boundTarget is not null
                            && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                        {
                            repKey = bound;
                            break;
                        }
                    }
                    if (repKey.Length > 0) break;
                }
            }
            if (repKey.Length == 0)
            {
                var runningTargets = targets.Where(item => running.Contains(item.Key)).ToList();
                repKey = runningTargets.FirstOrDefault(item => fixedKeys.Contains(item.Key, StringComparer.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.FirstOrDefault(item => string.Equals(item.Key, "clash", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.FirstOrDefault(item => string.Equals(item.Key, "explorer", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.FirstOrDefault(item => string.Equals(item.Key, "notepad", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).FirstOrDefault()?.Key
                    ?? "";
            }
            var target = AppCatalog.Get(repKey);
            if (target is null) continue;
            var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
            var handlesStart = Stopwatch.GetTimestamp();
            var instanceHandles = GetAppDisplayInstanceHandles(target.Key, allInstances);
            RenderStats.RecentHandleTicks += Stopwatch.GetTimestamp() - handlesStart;
            var item = new RecentAppItem
            {
                Key = target.Key,
                Title = target.Label,
                Icon = target.Icon,
                AppIcon = AppCatalog.GetAppIconSource(target.Key),
                Accent = visual.Accent,
                IsFixed = fixedKeys.Contains(target.Key, StringComparer.OrdinalIgnoreCase),
                InstanceCount = instanceHandles.Count,
                NotificationCount = GetNotificationCount(target),
                AudioAlertCount = GetAudioAlertCount(target),
                IsActive = activeIdentity.Length > 0
                    && string.Equals(identity, activeIdentity, StringComparison.OrdinalIgnoreCase),
                IsClosing = removingIdentity.Length > 0
                    && string.Equals(identity, removingIdentity, StringComparison.OrdinalIgnoreCase),
            };
            if (item.InstanceCount == 0) continue;
            representatives.Add((item, SemanticBucket(target), identity));
        }
        foreach (var item in representatives.Where(entry => entry.Item.IsFixed)
                     .OrderBy(entry => Array.FindIndex(fixedKeys, key => string.Equals(key, entry.Item.Key, StringComparison.OrdinalIgnoreCase))))
        {
            items.Add(item.Item);
        }
        foreach (var item in representatives.Where(entry => !entry.Item.IsFixed)
                     .OrderBy(entry => SemanticRank(entry.Semantic))
                     .ThenBy(entry => entry.Item.Key, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(item.Item);
        }
        _state.RecentApps = items.Take(20).ToList();
        if (_view.IsRecentEditMode && _state.RecentApps.Count == 0)
        {
            _view.ExitRecentEditMode();
        }
        var recentSignature = string.Join("|", _state.RecentApps.Select(item => $"{item.Key}#{item.InstanceCount}#{(item.IsClosing ? "closing" : "ready")}#n{item.NotificationCount}#a{item.AudioAlertCount}"));
        if (!string.Equals(_lastRecentSignature, recentSignature, StringComparison.Ordinal))
        {
            _lastRecentSignature = recentSignature;
            AppLog.Write("RecentApps: " + (_state.RecentApps.Count == 0 ? "(none)" : string.Join(", ", _state.RecentApps.Select(item => $"{item.Title}[{item.Key}]x{item.InstanceCount}" + (item.IsClosing ? ":closing" : "") + (item.AudioAlertCount > 0 ? $":alert{item.AudioAlertCount}" : "") + (item.NotificationCount > 0 ? $":notify{item.NotificationCount}" : "")))));
        }
    }

    /// <summary>
    /// Collect every live top-level window belonging to the application identity:
    /// managed cards, parked/focus-hidden windows, tracked background windows and
    /// untracked hidden instances of the same executable/AUMID.
    /// </summary>
    private List<IntPtr> GetAppInstanceHandles(string key, List<WindowCandidate>? candidates = null)
    {
        var target = AppCatalog.Get(key);
        var result = new HashSet<IntPtr>();
        if (target is null) return new List<IntPtr>();
        candidates ??= GetAllCandidatesCached();
        foreach (var candidate in candidates)
        {
            if (ApplicationWindowResolver.IsMatch(target, candidate) && Native.IsWindow(candidate.Handle))
            {
                result.Add(candidate.Handle);
            }
        }
        // A managed handle is authoritative even if an unusual wrapper failed the
        // generic candidate filter. Never close our own process.
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed) || managed.ProcessId == (uint)Environment.ProcessId) continue;
            if (result.Contains(managed.Handle)) continue;
            var managedCandidate = new WindowCandidate
            {
                Handle = managed.Handle,
                ProcessId = managed.ProcessId,
                Title = managed.Title,
                ClassName = managed.ClassName,
                ProcessName = managed.ProcessName,
                AppUserModelId = WindowIdentityReader.GetAppUserModelId(managed.Handle),
                ImagePath = WindowIdentityReader.GetProcessPath(managed.ProcessId),
            };
            var cardMatches = !_modeSwitching
                && managed.SlotIndex >= 0
                && managed.SlotIndex < _settings.Cards.Count
                && string.Equals(_settings.Cards[managed.SlotIndex].AppKey, key, StringComparison.OrdinalIgnoreCase);
            if (ApplicationWindowResolver.IsMatch(target, managedCandidate) || cardMatches)
            {
                result.Add(managed.Handle);
            }
        }
        return result.ToList();
    }

    /// <summary>All live top-level windows of the same application identity, including alias targets.</summary>
    private List<IntPtr> GetAppIdentityInstanceHandles(string key, List<WindowCandidate>? candidates = null)
    {
        var target = AppCatalog.Get(key);
        if (target is null) return new List<IntPtr>();
        var identity = AppCatalog.AppIdentityKey(target);
        var result = new HashSet<IntPtr>();
        foreach (var candidateTarget in AppCatalog.GetAllTargets())
        {
            if (!string.Equals(AppCatalog.AppIdentityKey(candidateTarget), identity, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            foreach (var handle in GetAppInstanceHandles(candidateTarget.Key, candidates))
            {
                result.Add(handle);
            }
        }
        foreach (var handle in GetAppInstanceHandles(key, candidates))
        {
            result.Add(handle);
        }
        return result.ToList();
    }

    /// <summary>
    /// Windows the user can meaningfully cycle through for an identity. When a
    /// high-confidence main window is identifiable (for example Weixin's
    /// "Weixin" window versus its "Photos and Videos" helper), keep only that
    /// main window and its peer main windows; otherwise keep all instances.
    /// </summary>
    private List<IntPtr> GetAppDisplayInstanceHandles(string key, List<WindowCandidate>? candidates = null)
    {
        var target = AppCatalog.Get(key);
        if (target is null) return new List<IntPtr>();
        var identity = AppCatalog.AppIdentityKey(target);
        candidates ??= GetAllCandidatesCached();
        var groupTargets = AppCatalog.GetAllTargets()
            .Where(item => string.Equals(AppCatalog.AppIdentityKey(item), identity, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ranked = new List<(IntPtr Handle, int Rank)>();
        var seen = new HashSet<IntPtr>();
        foreach (var candidate in candidates)
        {
            var bestRank = -1;
            foreach (var groupTarget in groupTargets)
            {
                if (!ApplicationWindowResolver.IsMatch(groupTarget, candidate)) continue;
                bestRank = Math.Max(bestRank, ApplicationWindowResolver.TieRank(groupTarget, candidate));
            }
            if (bestRank >= 0 && seen.Add(candidate.Handle))
                ranked.Add((candidate.Handle, bestRank));
        }
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed) || seen.Contains(managed.Handle)) continue;
            var managedCandidate = new WindowCandidate
            {
                Handle = managed.Handle,
                ProcessId = managed.ProcessId,
                Title = managed.Title,
                ClassName = managed.ClassName,
                ProcessName = managed.ProcessName,
                AppUserModelId = WindowIdentityReader.GetAppUserModelId(managed.Handle),
                ImagePath = WindowIdentityReader.GetProcessPath(managed.ProcessId),
            };
            var bestRank = -1;
            foreach (var groupTarget in groupTargets)
            {
                if (!ApplicationWindowResolver.IsMatch(groupTarget, managedCandidate)) continue;
                bestRank = Math.Max(bestRank, ApplicationWindowResolver.TieRank(groupTarget, managedCandidate));
            }
            if (bestRank >= 0)
            {
                ranked.Add((managed.Handle, bestRank));
                seen.Add(managed.Handle);
            }
        }
        if (ranked.Count == 0) return new List<IntPtr>();
        var maxRank = ranked.Max(item => item.Rank);
        if (maxRank >= 6)
        {
            return ranked.Where(item => item.Rank == maxRank).Select(item => item.Handle).ToList();
        }
        return ranked.Select(item => item.Handle).ToList();
    }

    private static string SemanticBucket(ModeTarget target)
    {
        var semantic = target.ProcessPatterns.FirstOrDefault() ?? target.Key;
        if (semantic.Contains("msedge", StringComparison.OrdinalIgnoreCase)) return "edge";
        if (semantic.Contains("deepseek", StringComparison.OrdinalIgnoreCase)) return "dsh";
        if (semantic.Contains("clash", StringComparison.OrdinalIgnoreCase) || semantic.Contains("verge", StringComparison.OrdinalIgnoreCase)) return "clash";
        if (semantic.Contains("explorer", StringComparison.OrdinalIgnoreCase)) return "explorer";
        if (semantic.Contains("code", StringComparison.OrdinalIgnoreCase)) return "code";
        if (semantic.Contains("notepad", StringComparison.OrdinalIgnoreCase)) return "notepad";
        if (semantic.Contains("powershell", StringComparison.OrdinalIgnoreCase) || semantic.Contains("cmd", StringComparison.OrdinalIgnoreCase)) return "terminal";
        return semantic.ToLowerInvariant();
    }

    private static int SemanticRank(string semantic) => semantic switch
    {
        "clash" => 0,
        "explorer" => 1,
        "terminal" => 2,
        "code" => 3,
        "notepad" => 4,
        _ => 10,
    };

    private static void AddRecentItem(List<RecentAppItem> items, string key, bool isFixed = false)
    {
        var target = AppCatalog.Get(key);
        if (target is null)
        {
            return;
        }
        var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
        items.Add(new RecentAppItem
        {
            Key = target.Key,
            Title = target.Label,
            Icon = target.Icon,
            AppIcon = AppCatalog.GetAppIconSource(target.Key),
            Accent = visual.Accent,
            IsFixed = isFixed,
        });
    }

    private void OpenRecentApp(string key)
    {
        if (!string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在关闭应用，请稍候再试");
            return;
        }
        var target = AppCatalog.Get(key);
        if (target is null)
        {
            return;
        }
        AppLog.Write($"RecentApp: key={key} selected={_selectedCardIndex} view={_viewMode} page={_settings.CurrentPage} cards=[{CardsSummary()}]");
        var homeIndex = FindHomeCard(key);
        var boundKey = key;
        if (homeIndex < 0)
        {
            var identityHome = FindHomeCardByIdentity(key, out var identityBoundKey);
            if (identityHome >= 0)
            {
                homeIndex = identityHome;
                boundKey = identityBoundKey;
            }
        }
        if (homeIndex >= 0)
        {
            var liveManaged = _managed.Any(item => item.SlotIndex == homeIndex && _windows.IsAlive(item));
            if (!liveManaged)
            {
                var liveIdentityHome = FindIdentityManagedHome(boundKey, homeIndex);
                if (liveIdentityHome >= 0)
                {
                    AppLog.Write($"RecentApp: key={key} dead-home={homeIndex} -> identity-home={liveIdentityHome}");
                    homeIndex = liveIdentityHome;
                    boundKey = FindIdentityBoundKey(homeIndex, key);
                }
            }
            var instanceCount = GetAppDisplayInstanceHandles(boundKey).Count;
            if (instanceCount > 1)
            {
                CycleRecentAppInstance(key, homeIndex, boundKey);
                return;
            }
            AppLog.Write($"RecentApp: key={key} homeSlot={homeIndex} boundKey={boundKey} instances={instanceCount} action=dispatch");
            ActivateBoundApp(homeIndex, boundKey, fromRecent: true);
            return;
        }
        // Opening a running/fixed application that has no card yet follows the
        // capacity policy in the highlighted card context of the current screen.
        AppLog.Write($"RecentApp: key={key} homeSlot=-1 action=place-from-recent highlighted={_selectedCardIndex} page={_settings.CurrentPage}");
        PlaceNewApp(key, fromButton: false, sourceSlot: -1, highlightedForPlacement: _selectedCardIndex, origin: "recent");
    }

    private int FindIdentityManagedHome(string key, int excludeSlot)
    {
        var target = AppCatalog.Get(key);
        if (target is null) return -1;
        var identity = AppCatalog.AppIdentityKey(target);
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            if (i == excludeSlot) continue;
            if (!_managed.Any(item => item.SlotIndex == i && _windows.IsAlive(item))) continue;
            foreach (var bound in _settings.Cards[i].BoundApps ?? new List<string>())
            {
                var boundTarget = AppCatalog.Get(bound);
                if (boundTarget is not null
                    && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }
        return -1;
    }

    private string FindIdentityBoundKey(int slot, string key)
    {
        if (slot < 0 || slot >= _settings.Cards.Count) return key;
        var target = AppCatalog.Get(key);
        if (target is null) return key;
        var identity = AppCatalog.AppIdentityKey(target);
        var card = _settings.Cards[slot];
        var appTarget = AppCatalog.Get(card.AppKey);
        if (appTarget is not null
            && string.Equals(AppCatalog.AppIdentityKey(appTarget), identity, StringComparison.OrdinalIgnoreCase))
            return card.AppKey;
        foreach (var bound in card.BoundApps ?? new List<string>())
        {
            var boundTarget = AppCatalog.Get(bound);
            if (boundTarget is not null
                && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                return bound;
        }
        return key;
    }

    private void CycleRecentAppInstance(string key, int homeSlot, string boundKey)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍后再试");
            return;
        }
        var target = AppCatalog.Get(boundKey) ?? AppCatalog.Get(key);
        if (target is null) return;
        var instances = GetAppDisplayInstanceHandles(boundKey);
        if (instances.Count <= 1)
        {
            ActivateBoundApp(homeSlot, boundKey, fromRecent: true);
            return;
        }
        var current = _managed.FirstOrDefault(item => item.SlotIndex == homeSlot && _windows.IsAlive(item))?.Handle ?? IntPtr.Zero;
        var ordered = instances.OrderBy(handle => handle.ToInt64()).ToList();
        var index = ordered.IndexOf(current);
        var next = ordered[(index + 1) % ordered.Count];
        if (next == current) return;
        _preferredInstanceHandle = next;
        _preferredInstanceKey = boundKey;
        _preferredInstanceSlot = homeSlot;
        var card = _settings.Cards[homeSlot];
        var topChanged = !string.Equals(card.AppKey, boundKey, StringComparison.OrdinalIgnoreCase);
        AppLog.Write($"RecentCycle: key={key} homeSlot={homeSlot} boundKey={boundKey} current=0x{current.ToInt64():X} next=0x{next.ToInt64():X} instances={ordered.Count}");
        if (topChanged)
        {
            ActivateBoundApp(homeSlot, boundKey, fromRecent: false);
            return;
        }
        if (_viewMode == "detail") ExitToDesktop("three");
        _selectedCardIndex = homeSlot;
        _settings.CurrentPage = homeSlot / 3;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        _ = ApplyConfigurationAsync("正在切换应用实例…", "已切换应用实例", activateSelected: true, launchSlot: homeSlot);
    }

    private void OpenRecentAppNewInstance(string key)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍后再试");
            return;
        }
        var target = AppCatalog.Get(key);
        if (target is null) return;
        var launchKey = key;
        var launchTarget = target;
        var identityHome = FindHomeCardByIdentity(key, out var boundKey);
        if (identityHome >= 0 && AppCatalog.Get(boundKey) is { } boundTarget)
        {
            launchKey = boundKey;
            launchTarget = boundTarget;
        }
        var beforeHandles = new HashSet<IntPtr>(GetAppDisplayInstanceHandles(key));
        var before = beforeHandles.Count;
        AppLog.Write($"RecentNewInstance: key={key} launchKey={launchKey} label={launchTarget.Label} existing={before} action=launch");
        if (!TryLaunch(launchTarget, launchToken: null, allowNewInstance: true))
        {
            SetBottomStatus(Loc.F("无法创建“{0}”新实例", launchTarget.Label), 6000);
            AppLog.Write($"RecentNewInstance: launch-failed key={key} launchKey={launchKey}");
            return;
        }
        SetBottomStatus(Loc.F("正在创建“{0}”新实例…", launchTarget.Label), 4000);
        _ = ReportNewInstanceAsync(key, launchTarget.Label, beforeHandles);
    }

    private async Task ReportNewInstanceAsync(string key, string label, HashSet<IntPtr> beforeHandles)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(200);
            var afterHandles = GetAppDisplayInstanceHandles(key);
            var created = afterHandles.FirstOrDefault(handle => !beforeHandles.Contains(handle));
            if (created != IntPtr.Zero)
            {
                AppLog.Write($"RecentNewInstance: created key={key} before={beforeHandles.Count} after={afterHandles.Count} hwnd=0x{created.ToInt64():X}");
                SetBottomStatus(Loc.F("已创建“{0}”新实例", label), 4000);
                TryAttachCreatedInstance(key, created);
                return;
            }
        }
        var finalCount = GetAppDisplayInstanceHandles(key).Count;
        AppLog.Write($"RecentNewInstance: no-new-window key={key} before={beforeHandles.Count} after={finalCount}");
        SetBottomStatus(Loc.F("“{0}”未创建新窗口（可能不支持多实例）", label), 6000);
    }

    private void TryAttachCreatedInstance(string key, IntPtr handle)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        var target = AppCatalog.Get(key);
        if (target is null || !Native.IsWindow(handle)) return;
        var home = FindHomeCard(key);
        var boundKey = key;
        if (home < 0)
        {
            var identityHome = FindHomeCardByIdentity(key, out var identityBoundKey);
            if (identityHome >= 0)
            {
                home = identityHome;
                boundKey = identityBoundKey;
            }
        }
        if (home < 0) return;
        var card = _settings.Cards[home];
        if (!string.Equals(card.AppKey, boundKey, StringComparison.OrdinalIgnoreCase)) return;
        if (GetAppDisplayInstanceHandles(boundKey).Count <= 1) return;
        _preferredInstanceHandle = handle;
        _preferredInstanceKey = boundKey;
        _preferredInstanceSlot = home;
        AppLog.Write($"RecentNewInstance: attach-to-card key={boundKey} slot={home} hwnd=0x{handle.ToInt64():X}");
        _ = ApplyConfigurationAsync("正在打开新实例…", "已创建新实例", activateSelected: true, launchSlot: home);
    }

}
