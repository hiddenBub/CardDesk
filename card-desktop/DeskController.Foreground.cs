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
    private void UpdateSelectedCardFromForeground()
    {
        if (_exiting || _viewMode == "detail" || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            return;
        }
        if (IsExpectedActivation())
        {
            return;
        }
        if (DateTime.UtcNow - _lastSwitchActivityUtc < SwitchSettleWindow)
        {
            // A card app switch just finished; the window it activated is
            // already the intended top app for its card.
            return;
        }
        if (DateTime.UtcNow < _selectionOverrideUntilUtc)
        {
            return;
        }
        var foreground = Native.GetForegroundWindow();
        if (_selectionOverrideForeground != IntPtr.Zero && foreground == _selectionOverrideForeground)
        {
            // The caller explicitly selected a card while the system still reports the
            // previous foreground window. Do not undo that selection until focus really moves.
            return;
        }
        _selectionOverrideForeground = IntPtr.Zero;
        if (foreground == IntPtr.Zero)
        {
            return;
        }
        if (_startupForeground != IntPtr.Zero)
        {
            if (foreground == _startupForeground)
            {
                return;
            }
            _startupForeground = IntPtr.Zero;
        }
        Native.GetWindowThreadProcessId(foreground, out var processId);
        if (processId == (uint)Environment.ProcessId)
        {
            _lastForegroundAppProbe = foreground;
            _lastForegroundAppProbeValid = true;
            return;
        }

        // The actual foreground HWND matters, not just its process: Edge and Weixin
        // can own several top-level windows while only one is mounted in a card.
        var managed = _managed.FirstOrDefault(item => _windows.IsAlive(item) && item.Handle == foreground);
        if (managed is not null)
        {
            var visible = _state.VisibleCardIndices;
            if (visible is not null && visible.Contains(managed.SlotIndex))
            {
                if (managed.SlotIndex == _selectedCardIndex)
                {
                    return;
                }
                _selectedCardIndex = managed.SlotIndex;
                _state.SelectedCardIndex = _selectedCardIndex;
                TriggerPetWalkIfChanged();
                UpdateRecentIndicators();
                RefreshPetVisual(force: true);
                _view.RefreshShell();
                return;
            }
            if (_viewMode == "desktop")
            {
                // The window already belongs to a card's top app, but that card is on
                // another screen or hidden by the current layout. Follow the app.
                _lastForegroundAppProbe = foreground;
                _lastForegroundAppProbeValid = true;
                AppLog.Write($"ForegroundApp: hwnd=0x{foreground.ToInt64():X} managed-slot={managed.SlotIndex + 1} page-switch");
                SelectCard(managed.SlotIndex);
            }
            return;
        }

        if (_viewMode != "desktop")
        {
            return;
        }
        if (_lastForegroundAppProbeValid && foreground == _lastForegroundAppProbe)
        {
            return;
        }
        _lastForegroundAppProbe = foreground;
        _lastForegroundAppProbeValid = true;
        TryActivateBoundAppForForeground(foreground);
    }

    /// <summary>
    /// If the newly focused window is an app stored in a card's BoundApps stack,
    /// bring that exact window into its home card (switching the card's top app
    /// when needed and following the card to its screen). Unbound apps are ignored.
    /// </summary>
    private bool TryActivateBoundAppForForeground(IntPtr foreground)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)
            || _viewMode != "desktop" || Native.IsWindowAboveSelfPrivilege(foreground)
            || WindowManager.IsTransientTopmostOverlay(foreground))
        {
            return false;
        }
        var candidate = GetAllCandidatesCached()
            .FirstOrDefault(item => item.Handle == foreground);
        if (candidate is null)
        {
            return false;
        }
        var homeSlot = ForegroundCardSwitchPolicy.FindHomeSlot(_settings, candidate, out var boundKey);
        if (homeSlot < 0 || homeSlot >= _settings.Cards.Count)
        {
            return false;
        }
        var card = _settings.Cards[homeSlot];
        if (card.BoundApps is null)
        {
            return false;
        }
        var normalized = card.BoundApps.FirstOrDefault(item =>
            string.Equals(item, boundKey, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }
        var topChanged = !string.Equals(card.AppKey, normalized, StringComparison.OrdinalIgnoreCase);
        var current = _managed.FirstOrDefault(item => item.SlotIndex == homeSlot && _windows.IsAlive(item));
        var instanceChanged = current is null || current.Handle != foreground;
        if (!topChanged && !instanceChanged)
        {
            // Only the highlight or page was out of sync.
            if (_selectedCardIndex != homeSlot || _settings.CurrentPage != homeSlot / 3)
            {
                SelectCard(homeSlot);
            }
            return true;
        }
        var prismStarted = false;
        if (topChanged)
        {
            prismStarted = TryStartCardPrismAnimation(homeSlot, card.AppKey, normalized);
            card.ActivateBoundApp(normalized);
        }
        _selectedCardIndex = homeSlot;
        _settings.CurrentPage = homeSlot / 3;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = foreground;
        _preferredInstanceHandle = foreground;
        _preferredInstanceKey = normalized;
        _preferredInstanceSlot = homeSlot;
        TouchRecentApp(normalized);
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        AppLog.Write($"ForegroundApp: hwnd=0x{foreground.ToInt64():X} slot={homeSlot + 1} key={normalized} topChanged={topChanged} instanceChanged={instanceChanged} -> pull-to-card");
        var applyTask = ApplyConfigurationAsync("正在切换应用…", "应用已切换", activateSelected: true, launchSlot: homeSlot);
        if (prismStarted)
        {
            TrackCardPrismSwitch(applyTask);
        }
        return true;
    }

    /// <summary>
    /// True while a foreground window matches the window this controller just
    /// activated on purpose (recent dock, card header switch, picker). Alt+Tab
    /// and the system's own activation notifications report that same window
    /// back to us; without this both the explicit switch and the foreground
    /// watch (which also pulls WeChat instances from another process/HWND) fire
    /// and the flip animation plays twice.
    /// </summary>
    private bool IsExpectedActivation()
    {
        if (_expectedActivationHandle == IntPtr.Zero || DateTime.UtcNow > _expectedActivationUntilUtc)
        {
            _expectedActivationHandle = IntPtr.Zero;
            return false;
        }
        var foreground = Native.GetForegroundWindow();
        if (foreground == _expectedActivationHandle)
        {
            return true;
        }
        // Qt (Weixin) and Chromium (Edge/DSH) can report a child/owner handle as
        // the foreground window right after activation. Root-owning that handle
        // keeps the suppression scoped to exactly the window we activated.
        if (foreground != IntPtr.Zero
            && Native.GetAncestor(foreground, 2) == Native.GetAncestor(_expectedActivationHandle, 2))
        {
            return true;
        }
        return false;
    }

    /// <summary>
    /// Short-lived shared snapshot of all top-level candidates. WindowManager
    /// has to enumerate and query every top-level window (class, title,
    /// process name, AUMID, image path); repeating that synchronously for
    /// foreground watch, recent apps, tray and ApplyConfig in the same second
    /// was the main input stall after switching applications.
    /// </summary>
    private List<WindowCandidate> GetAllCandidatesCached()
    {
        var now = DateTime.UtcNow;
        if (_cachedAllCandidates is null || now - _cachedCandidatesUtc >= CandidateCacheLifetime)
        {
            _cachedAllCandidates = _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
            _cachedTrackedCandidates = null;
            _cachedCandidatesUtc = now;
        }
        return _cachedAllCandidates;
    }

    private List<WindowCandidate> GetTrackedCandidatesCached()
    {
        if (_cachedTrackedCandidates is null || DateTime.UtcNow - _cachedCandidatesUtc >= CandidateCacheLifetime)
        {
            var all = GetAllCandidatesCached();
            _cachedTrackedCandidates = FilterTrackedCandidates(all);
        }
        return _cachedTrackedCandidates;
    }

    private void InvalidateCandidateCache()
    {
        _cachedAllCandidates = null;
        _cachedTrackedCandidates = null;
        _cachedCandidatesUtc = DateTime.MinValue;
    }

}
