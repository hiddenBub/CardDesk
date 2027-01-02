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
    private void TouchRecentApp(string key)
    {
        if (AppCatalog.Get(key) is null)
        {
            return;
        }
        _recentAppKeys.Remove(key);
        _recentAppKeys.Insert(0, key);
        if (_recentAppKeys.Count > 30)
        {
            _recentAppKeys.RemoveRange(30, _recentAppKeys.Count - 30);
        }
        // Updating the active icon is O(recent items). A full candidate scan
        // here used to block card selection/animation for hundreds of ms.
        UpdateRecentActiveState();
    }

    private void OnRecentAppDeleteRequested(string key)
    {
        // Let the input/timer callback return before the nested modal loop starts,
        // so the clock, progress feedback and verification commands keep pumping.
        if (_exiting || _recentDeleteDialog is not null || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        _view.Dispatcher.BeginInvoke(new Action(() => ShowRecentAppDeleteDialog(key)));
    }

    private void ShowRecentAppDeleteDialog(string key)
    {
        if (_exiting) return;
        if (_recentDeleteDialog is not null || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍候再试");
            return;
        }
        var target = AppCatalog.Get(key);
        if (target is null) return;
        var instances = GetAppInstanceHandles(key);
        AppLog.Write($"RecentDelete: confirm-ui key={key} instances={instances.Count}");
        if (instances.Count == 0)
        {
            RemoveRecentHistoryKey(key);
            RefreshRecentApps();
            _view.RefreshShell();
        SetBottomStatus(Loc.F("{0} 已在工作台中移除", target.Label));
            return;
        }
        var dialog = new RecentAppDeleteDialog(target.Label, instances.Count);
        _recentDeleteDialog = dialog;
        bool? accepted = null;
        try
        {
            accepted = dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            AppLog.Write("RecentDelete: dialog error " + ex.Message);
        }
        finally
        {
            _recentDeleteDialog = null;
            RestoreBackdropOrder();
        }
        if (accepted == true && !_exiting)
        {
            AppLog.Write($"RecentDelete: confirmed key={key}");
            _ = RemoveRecentAppCloseAllAsync(key, removeIdentityAliases: true);
        }
        else
        {
            AppLog.Write($"RecentDelete: cancelled key={key}");
        }
    }

    private void RemoveRecentHistoryKey(string key)
    {
        _recentAppKeys.RemoveAll(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));
    }

    private sealed record CloseAttemptResult(bool Success, string Failure, HashSet<IntPtr> Requested, int PostedOk, int PostFailed);

    /// <summary>
    /// Closes every live instance of one application identity using the common
    /// transaction: request WM_CLOSE, wait for exit, allow tray-hidden apps to be
    /// force-ended after the grace period, and never touch visible save dialogs.
    /// It does not modify card bindings; callers decide how to commit success.
    /// </summary>
    private async Task<CloseAttemptResult> AttemptCloseAppInstancesAsync(string key, string label)
    {
        var requested = new HashSet<IntPtr>();
        var postedOk = 0;
        var postFailed = 0;
        var success = false;
        var failure = "";
        var forceAttempted = false;
        var forceDeadline = DateTime.MaxValue;
        var deadline = DateTime.UtcNow.AddMilliseconds(RecentRemovalTimeoutMs);
        try
        {
            while (true)
            {
                if (_exiting)
                {
                    failure = "desktop-exiting";
                    break;
                }
                RefreshManagedMetadata();
                var handles = GetAppInstanceHandles(key);
                if (handles.Count == 0)
                {
                    success = true;
                    break;
                }
                foreach (var handle in handles)
                {
                    if (!requested.Add(handle)) continue;
                    var posted = Native.IsWindow(handle) && Native.PostMessage(handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    if (posted) postedOk++; else postFailed++;
                    AppLog.Write($"RecentDelete: request-close key={key} hwnd=0x{handle.ToInt64():X} posted={posted}");
                }
                if (DateTime.UtcNow >= deadline)
                {
                    if (!forceAttempted)
                    {
                        forceAttempted = true;
                        var anyVisible = handles.Any(handle => Native.IsWindow(handle)
                            && Native.IsWindowVisible(handle) && !Native.IsIconic(handle)
                            && !_viewHidden.Contains(handle) && !_backgroundMinimized.Contains(handle));
                        // A hidden/minimized-only remainder means the app intercepted
                        // WM_CLOSE by going to tray. Explicit close must finish in that
                        // case; visible save/confirm dialogs are never force-killed here.
                        if (IsSharedSystemHostOnly(handles))
                        {
                            forceDeadline = DateTime.UtcNow.AddMilliseconds(SharedHostCloseGraceMs);
                            AppLog.Write($"RecentDelete: shared-host grace key={key} remaining={handles.Count}");
                        }
                        else if (!anyVisible && TryForceCloseTrayHiddenApp(key, handles))
                        {
                            forceDeadline = DateTime.UtcNow.AddMilliseconds(4000);
                            AppLog.Write($"RecentDelete: grace timeout; app only hid/minimized, force-closing key={key}");
                        }
                        else
                        {
                            failure = $"timeout-remaining={handles.Count}";
                            break;
                        }
                    }
                    else if (DateTime.UtcNow >= forceDeadline)
                    {
                        failure = $"force-timeout-remaining={handles.Count}";
                        break;
                    }
                }
                RefreshRecentApps();
                BuildSlots();
                _view.RefreshShell();
                await Task.Delay(180);
            }
        }
        catch (Exception ex)
        {
            failure = "exception: " + ex.Message;
            AppLog.Write($"RecentDelete: exception key={key} " + ex);
        }
        return new CloseAttemptResult(success, failure, requested, postedOk, postFailed);
    }

    private async Task RemoveRecentAppCloseAllAsync(string key, bool removeIdentityAliases = false)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        var target = AppCatalog.Get(key);
        if (target is null) return;
        _removingRecentKey = key;
        AppLog.Write($"RecentDelete: begin key={key} label={target.Label}");
        var result = await AttemptCloseAppInstancesAsync(key, target.Label);
        var needApply = false;
        try
        {
            if (result.Success)
            {
                foreach (var handle in result.Requested)
                {
                    if (!Native.IsWindow(handle)) _windows.Forget(handle);
                }
                RemoveRecentHistoryKey(key);
                RefreshManagedMetadata();
                var cardResult = RemoveDeletedAppFromCards(key, removeIdentityAliases);
                needApply = cardResult.NeedsApply;
                RefreshRecentApps();
                BuildSlots();
                RepositionAll();
                SetBottomStatus(Loc.F("{0} 的全部实例已关闭，已从工作台移除", target.Label));
                AppLog.Write($"RecentDelete: completed key={key} requested={result.Requested.Count} posted={result.PostedOk} postFailed={result.PostFailed} cardBindingsUpdated={cardResult.Changed} activeSwitchNeeded={cardResult.NeedsApply}");
            }
            else
            {
                var remaining = GetAppInstanceHandles(key).Count;
                SetBottomStatus(Loc.F("未能关闭 {0}：仍有 {1} 个实例在运行，工作台与卡片保留", target.Label, remaining), 7000);
                AppLog.Write($"RecentDelete: failed key={key} reason={result.Failure} requested={result.Requested.Count} remaining={remaining} posted={result.PostedOk} postFailed={result.PostFailed}");
            }
        }
        finally
        {
            _removingRecentKey = null;
            RefreshRecentApps();
            _view.RefreshShell();
        }
        if (result.Success && needApply && !_exiting)
        {
            _ = ApplyConfigurationAsync("正在切换应用…", "应用已切换", launchSlot: LaunchNoSlots);
        }
    }
    private static bool IsSharedSystemHostName(string? name)
    {
        var value = (name ?? "").Trim();
        return value.Equals("explorer", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("SearchHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("LockApp", StringComparison.OrdinalIgnoreCase)
            || value.Equals("dwm", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSharedSystemHostOnly(List<IntPtr> handles)
    {
        if (handles.Count == 0) return false;
        var sawWindow = false;
        foreach (var handle in handles)
        {
            if (!Native.IsWindow(handle)) continue;
            sawWindow = true;
            Native.GetWindowThreadProcessId(handle, out var pid);
            if (pid == 0) return false;
            try
            {
                if (!IsSharedSystemHostName(Process.GetProcessById((int)pid).ProcessName)) return false;
            }
            catch
            {
                return false;
            }
        }
        return sawWindow;
    }

    /// <summary>
    /// Kill process trees whose windows already hid/minimized themselves after
    /// WM_CLOSE. Never touches shell/shared system hosts (explorer, UWP frame
    /// host, input host, etc.); if none are killable returns false so the caller
    /// keeps the recent entry and card binding and reports the failure.
    /// </summary>
    private static bool TryForceCloseTrayHiddenApp(string key, List<IntPtr> handles)
    {
        var pids = new HashSet<int>();
        foreach (var handle in handles)
        {
            if (!Native.IsWindow(handle)) continue;
            Native.GetWindowThreadProcessId(handle, out var pid);
            if (pid != 0) pids.Add((int)pid);
        }
        // A launcher process may have no matching top-level window anymore (or
        // only a hidden helper) yet still respawn the main app after the window
        // owner is killed (e.g. BaiduNetdisk.exe -> BaiduNetdiskUnite.exe).
        // Include processes whose executable is the target's resolved launcher.
        try
        {
            var target = AppCatalog.Get(key);
            var executableHint = target is null ? null : AppCatalog.ResolveExecutableHint(target);
            if (!string.IsNullOrWhiteSpace(executableHint))
            {
                var expectedName = Path.GetFileNameWithoutExtension(executableHint);
                foreach (var candidate in Process.GetProcesses())
                {
                    try
                    {
                        var path = candidate.MainModule?.FileName;
                        var samePath = !string.IsNullOrWhiteSpace(path)
                            && string.Equals(Path.GetFullPath(path), Path.GetFullPath(executableHint), StringComparison.OrdinalIgnoreCase);
                        var sameExactName = string.Equals(candidate.ProcessName, expectedName, StringComparison.OrdinalIgnoreCase);
                        if (samePath || sameExactName) pids.Add(candidate.Id);
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"RecentDelete: launcher enumeration failed key={key}: {ex.Message}");
        }
        var killed = 0;
        var ownPid = Environment.ProcessId;
        foreach (var pid in pids)
        {
            if (pid == ownPid) continue;
            try
            {
                var process = Process.GetProcessById(pid);
                var name = process.ProcessName;
                if (IsSharedSystemHostName(name))
                {
                    AppLog.Write($"RecentDelete: force-kill skipped shared system process pid={pid} name={name} key={key}");
                    continue;
                }
                process.Kill(entireProcessTree: true);
                killed++;
                AppLog.Write($"RecentDelete: force-kill pid={pid} name={name} tree=true key={key}");
            }
            catch (Exception ex)
            {
                AppLog.Write($"RecentDelete: force-kill pid={pid} failed key={key}: {ex.Message}");
            }
        }
        return killed > 0;
    }

    /// <summary>
    /// A successful explicit recent-app deletion removes that app's bindings from
    /// all cards. Cards left with no other bound apps become empty and are hidden
    /// by the normal visible-card computation. If another bound app remains, make
    /// it the card's top app and let ApplyConfiguration attach/launch it.
    /// </summary>
    private (bool Changed, bool NeedsApply) RemoveDeletedAppFromCards(string key, bool removeIdentityAliases = false)
    {
        var changed = false;
        var needsApply = false;
        var target = AppCatalog.Get(key);
        var identity = removeIdentityAliases && target is not null ? AppCatalog.AppIdentityKey(target) : null;
        foreach (var card in _settings.Cards)
        {
            var bound = card.BoundApps;
            if (bound is null || bound.Count == 0) continue;
            var matches = new List<string>();
            foreach (var item in bound)
            {
                if (string.Equals(item, key, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(item);
                    continue;
                }
                if (identity is null) continue;
                var itemTarget = AppCatalog.Get(item);
                if (itemTarget is not null
                    && string.Equals(AppCatalog.AppIdentityKey(itemTarget), identity, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(item);
                }
            }
            if (matches.Count == 0) continue;
            changed = true;
            foreach (var match in matches.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                bound.RemoveAll(item => string.Equals(item, match, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(card.AppKey)
                && matches.Any(item => string.Equals(item, card.AppKey, StringComparison.OrdinalIgnoreCase)))
            {
                var next = bound.LastOrDefault();
                if (!string.IsNullOrWhiteSpace(next))
                {
                    card.AppKey = next;
                    needsApply = true;
                }
                else
                {
                    card.AppKey = "";
                }
            }
        }
        if (!changed) return (false, false);
        RemoveEmptyPages();
        MarkCustom();
        if (_selectedCardIndex < 0 || _selectedCardIndex >= _settings.Cards.Count
            || string.IsNullOrWhiteSpace(_settings.Cards[_selectedCardIndex].AppKey))
        {
            var fallback = Enumerable.Range(0, _settings.Cards.Count)
                .FirstOrDefault(i => !string.IsNullOrWhiteSpace(_settings.Cards[i].AppKey));
            _selectedCardIndex = fallback;
            _state.SelectedCardIndex = _selectedCardIndex;
            _settings.CurrentPage = _selectedCardIndex / 3;
        }
        EnsureLayoutSpans();
        UpdateVisibleLayout(applyVisibility: true);
        SettingsStore.Save(_settings);
        return (true, needsApply);
    }

    /// <summary>
    /// One application identity may only own one card binding. Legacy settings
    /// could contain aliases of the same executable on several cards (for
    /// example static clash plus the Clash Verge AUMID, or several explorer
    /// aliases). Keep the first binding, clear later duplicates and let the
    /// existing empty-page cleanup collapse screens that become empty.
    /// </summary>
    private void NormalizeDuplicateIdentityBindings()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var removed = new List<string>();
        var changed = false;
        foreach (var card in _settings.Cards)
        {
            var bound = card.BoundApps;
            if (bound is null || bound.Count == 0) continue;
            var keep = new List<string>();
            foreach (var key in bound)
            {
                var target = AppCatalog.Get(key);
                if ((target is not null && AppCatalog.IsSelfTarget(target))
                    || key.IndexOf("carddesk", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    removed.Add(key);
                    changed = true;
                    continue;
                }
                var identity = target is null ? "missing:" + key : AppCatalog.AppIdentityKey(target);
                if (seen.Add(identity))
                {
                    keep.Add(key);
                }
                else
                {
                    removed.Add(key);
                    changed = true;
                }
            }
            if (keep.Count == bound.Count) continue;
            card.BoundApps = keep;
            if (!keep.Any(key => string.Equals(key, card.AppKey, StringComparison.OrdinalIgnoreCase)))
            {
                card.AppKey = keep.LastOrDefault() ?? "";
            }
        }
        if (!changed) return;
        MarkCustom();
        RemoveEmptyPages();
        _selectedCardIndex = Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1));
        _state.SelectedCardIndex = _selectedCardIndex;
        SettingsStore.Save(_settings);
        AppLog.Write($"IdentityNormalize: removed=[{string.Join(",", removed)}] cards={_settings.Cards.Count} page={_settings.CurrentPage} selected={_selectedCardIndex} cards=[{CardsSummary()}]");
    }

    /// <summary>
    /// Drop completely empty pages (3-card groups) so a screen created for
    /// overflow disappears again after its last application is closed/removed.
    /// Keeps at least page 1 and shifts managed slot indices when a middle page
    /// is compacted.
    /// </summary>
    private bool RemoveEmptyPages()
    {
        var changed = false;
        while (_settings.Cards.Count > 3)
        {
            var pageCount = _settings.Cards.Count / 3;
            var removePage = -1;
            for (var page = 0; page < pageCount; page++)
            {
                var pageBaseSlot = page * 3;
                var hasApps = false;
                for (var i = 0; i < 3 && pageBaseSlot + i < _settings.Cards.Count; i++)
                {
                    var card = _settings.Cards[pageBaseSlot + i];
                    if (card.BoundCount() > 0 || !string.IsNullOrWhiteSpace(card.AppKey))
                    {
                        hasApps = true;
                        break;
                    }
                }
                if (!hasApps)
                {
                    removePage = page;
                    break;
                }
            }
            if (removePage < 0) break;
            var baseSlot = removePage * 3;
            _settings.Cards.RemoveRange(baseSlot, 3);
            changed = true;
            if (_settings.CurrentPage > removePage) _settings.CurrentPage--;
            else if (_settings.CurrentPage == removePage) _settings.CurrentPage = Math.Max(0, removePage - 1);
            if (_selectedCardIndex >= baseSlot + 3) _selectedCardIndex -= 3;
            else if (_selectedCardIndex >= baseSlot) _selectedCardIndex = Math.Max(0, baseSlot - 1);
            foreach (var managed in _managed)
            {
                if (managed.SlotIndex >= baseSlot + 3) managed.SlotIndex -= 3;
            }
        }
        if (!changed) return false;
        var pageCountNow = Math.Max(1, _settings.Cards.Count / 3);
        _settings.CurrentPage = Math.Clamp(_settings.CurrentPage, 0, pageCountNow - 1);
        if (_selectedCardIndex < 0 || _selectedCardIndex >= _settings.Cards.Count
            || string.IsNullOrWhiteSpace(_settings.Cards[_selectedCardIndex].AppKey))
        {
            var pageBase = _settings.CurrentPage * 3;
            var chosen = -1;
            for (var i = 0; i < 3 && pageBase + i < _settings.Cards.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(_settings.Cards[pageBase + i].AppKey))
                {
                    chosen = pageBase + i;
                    break;
                }
            }
            if (chosen < 0)
            {
                chosen = Enumerable.Range(0, _settings.Cards.Count)
                    .FirstOrDefault(i => !string.IsNullOrWhiteSpace(_settings.Cards[i].AppKey), 0);
                _settings.CurrentPage = chosen / 3;
            }
            _selectedCardIndex = chosen;
            _state.SelectedCardIndex = _selectedCardIndex;
        }
        AppLog.Write($"PagesTrim: cards={_settings.Cards.Count} page={_settings.CurrentPage} selected={_selectedCardIndex}");
        return true;
    }

}
