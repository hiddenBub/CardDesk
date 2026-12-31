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
    private void AddCardToWorkspace(string appKey)
    {
        // Legacy automation entry; UI add/recent flows use the same capacity policy.
        PlaceNewApp(appKey, fromButton: true,
            sourceSlot: Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1)),
            highlightedForPlacement: _selectedCardIndex, origin: "addcard-command");
    }

    private int FindHomeCard(string appKey)
    {
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            if (_settings.Cards[i].HasBoundApp(appKey)) return i;
        }
        return -1;
    }

    private int FindHomeCardByIdentity(string appKey, out string boundKey)
    {
        boundKey = "";
        var target = AppCatalog.Get(appKey);
        if (target is null) return -1;
        var identity = AppCatalog.AppIdentityKey(target);
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            foreach (var bound in _settings.Cards[i].BoundApps ?? new List<string>())
            {
                if (string.Equals(bound, appKey, StringComparison.OrdinalIgnoreCase)) continue;
                var boundTarget = AppCatalog.Get(bound);
                if (boundTarget is not null
                    && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                {
                    boundKey = bound;
                    return i;
                }
            }
        }
        return -1;
    }

    private string CardsSummary()
    {
        return string.Join(" | ", _settings.Cards.Select((card, index) =>
            $"C{index + 1}[" + string.Join(",", card.BoundApps ?? new List<string>()) + "]=>" + card.AppKey));
    }

    private bool PlaceNewApp(string appKey, bool fromButton, int sourceSlot, int highlightedForPlacement, string origin, bool allowMoveOwned = false)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换应用，请稍后再试");
            return false;
        }
        var targetApp = AppCatalog.Get(appKey);
        if (targetApp is null) return false;
        var normalized = CanonicalAppKey(appKey);

        // An application already bound to a card is never added a second time.
        // Flows opened for a specific destination card may move that existing
        // binding to the destination; every other entry point still dispatches
        // to the fixed home card.
        var existingHome = FindHomeCard(normalized);
        if (existingHome >= 0)
        {
            if (allowMoveOwned && sourceSlot >= 0 && sourceSlot < _settings.Cards.Count && sourceSlot != existingHome)
            {
                return MoveBoundApp(existingHome, normalized, sourceSlot, origin);
            }
            AppLog.Write($"PlaceApp: key={normalized} already-bound-home={existingHome} origin={origin} -> dispatch");
            ActivateBoundApp(existingHome, normalized, fromRecent: false);
            return true;
        }
        var identityHome = FindHomeCardByIdentity(normalized, out var identityBoundKey);
        if (identityHome >= 0)
        {
            if (allowMoveOwned && sourceSlot >= 0 && sourceSlot < _settings.Cards.Count && sourceSlot != identityHome)
            {
                return MoveBoundApp(identityHome, identityBoundKey, sourceSlot, origin);
            }
            AppLog.Write($"PlaceApp: key={normalized} already-bound-identity-home={identityHome} boundKey={identityBoundKey} origin={origin} -> dispatch");
            ActivateBoundApp(identityHome, identityBoundKey, fromRecent: false);
            return true;
        }

        var page = Math.Clamp(_settings.CurrentPage, 0, Math.Max(0, _settings.Cards.Count / 3 - 1));
        _settings.CurrentPage = page;
        var highlighted = Math.Clamp(highlightedForPlacement, 0, Math.Max(0, _settings.Cards.Count - 1));
        int? buttonSlot = fromButton && sourceSlot >= 0 && sourceSlot < _settings.Cards.Count ? sourceSlot : null;
        var decision = CardPlacementPlanner.Plan(_settings.Cards, page, highlighted, buttonSlot);
        if (decision is null)
        {
            SetBottomStatus("所有屏幕的卡片已满（每卡最多 3 个应用）", 5000);
            AppLog.Write($"PlaceApp: key={normalized} origin={origin} highlighted={highlighted} button={buttonSlot?.ToString() ?? "-"} rejected=full pages={_settings.Cards.Count / 3}");
            return false;
        }
        if (decision.NeedsNewPage)
        {
            for (var i = 0; i < CardPlacementPlanner.CardsPerPage; i++)
            {
                _settings.Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0, BoundApps = new List<string>() });
            }
        }
        while (_settings.Cards.Count <= decision.Slot)
        {
            _settings.Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0, BoundApps = new List<string>() });
        }
        if (!_settings.Cards[decision.Slot].TryAddBoundApp(normalized, CardPlacementPlanner.AppsPerCard))
        {
            AppLog.Write($"PlaceApp: failed bind key={normalized} slot={decision.Slot} count={_settings.Cards[decision.Slot].BoundCount()}");
            SetBottomStatus("该卡片暂时无法添加应用");
            return false;
        }

        _selectedCardIndex = decision.Slot;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        _settings.CurrentPage = decision.Page;
        SetDetailChrome(false);
        _viewMode = "desktop";
        MarkCustom();
        EnsureLayoutSpans();
        TouchRecentApp(normalized);
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        AppLog.Write($"PlaceApp: key={normalized} origin={origin} highlighted={highlighted} button={buttonSlot?.ToString() ?? "-"} -> slot={decision.Slot} page={decision.Page} count={_settings.Cards[decision.Slot].BoundCount()} reason={decision.Reason} needsNewPage={decision.NeedsNewPage} pages={decision.PageCountAfter} cards=[{CardsSummary()}]");
        _ = ApplyConfigurationAsync("正在打开应用…", "应用已打开", activateSelected: true, launchSlot: decision.Slot);
        return true;
    }

    private bool MoveBoundApp(int sourceSlot, string boundKey, int targetSlot, string origin)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换应用，请稍后再试");
            return false;
        }
        if (targetSlot < 0 || targetSlot >= _settings.Cards.Count)
        {
            return false;
        }
        var destinationCard = _settings.Cards[targetSlot];
        var outcome = CardAppMovePolicy.Move(_settings.Cards, sourceSlot, boundKey, targetSlot);
        if (!outcome.Moved)
        {
            AppLog.Write($"MoveApp: rejected key={boundKey} from={sourceSlot} to={targetSlot} origin={origin} reason={outcome.Message}");
            SetBottomStatus(Loc.T("无法移动应用：") + outcome.Message, 5000);
            return false;
        }
        if (_viewMode == "detail")
        {
            ExitToDesktop("three");
        }
        _viewMode = "desktop";
        SetDetailChrome(false);
        RemoveEmptyPages();
        MarkCustom();
        var targetIndex = _settings.Cards.IndexOf(destinationCard);
        if (targetIndex < 0) targetIndex = Math.Clamp(targetSlot, 0, _settings.Cards.Count - 1);
        _selectedCardIndex = targetIndex;
        _settings.CurrentPage = targetIndex / 3;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        EnsureLayoutSpans();
        TouchRecentApp(outcome.AppKey);
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        AppLog.Write($"MoveApp: key={outcome.AppKey} from={sourceSlot} to={targetIndex} origin={origin} sourceTop={outcome.SourceTop} destinationTop={outcome.DestinationTop} cards=[{CardsSummary()}]");
        _ = ApplyConfigurationAsync("正在移动应用…", "应用已移动", activateSelected: true, launchSlot: targetIndex);
        return true;
    }

    private void ActivateBoundApp(int homeSlot, string appKey, bool fromRecent)
    {
        if (!string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在关闭应用，请稍候再试");
            return;
        }
        if (homeSlot < 0 || homeSlot >= _settings.Cards.Count) return;
        var card = _settings.Cards[homeSlot];
        if (!card.HasBoundApp(appKey)) return;
        var normalized = card.BoundApps!.First(item => string.Equals(item, appKey, StringComparison.OrdinalIgnoreCase));
        ClearNotificationStateForApp(normalized);
        var topChanged = !string.Equals(card.AppKey, normalized, StringComparison.OrdinalIgnoreCase);
        if (topChanged)
        {
            if (_modeSwitching || _exiting)
            {
                SetBottomStatus("正在切换应用，请稍后再试");
                return;
            }
            var prismStarted = false;
            if (_viewMode == "desktop")
            {
                prismStarted = TryStartCardPrismAnimation(homeSlot, card.AppKey, normalized);
            }
            if (_viewMode == "detail") ExitToDesktop("three");
            card.ActivateBoundApp(normalized);
            _selectedCardIndex = homeSlot;
            _settings.CurrentPage = homeSlot / 3;
            _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
            _selectionOverrideForeground = Native.GetForegroundWindow();
            TouchRecentApp(normalized);
            UpdateVisibleLayout(applyVisibility: false);
            SettingsStore.Save(_settings);
            _view.RefreshShell();
            AppLog.Write($"BoundActivate: key={normalized} homeSlot={homeSlot} topChanged=true selected={_selectedCardIndex} page={_settings.CurrentPage} view={_viewMode} cards=[{CardsSummary()}]");
            var applyTask = ApplyConfigurationAsync("正在切换应用…", "应用已切换", activateSelected: true, launchSlot: homeSlot);
            if (prismStarted)
            {
                TrackCardPrismSwitch(applyTask);
            }
            return;
        }

        if (fromRecent && _viewMode != "detail" && _selectedCardIndex == homeSlot && _settings.CurrentPage == homeSlot / 3)
        {
            // Re-clicking the recent icon of the already-active/top app keeps the
            // existing zoom behavior; it never changes card ownership.
            _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
            EnterFocus(homeSlot);
            return;
        }
        if (_viewMode == "detail") ExitToDesktop("three");
        _selectedCardIndex = homeSlot;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        AppLog.Write($"BoundActivate: key={normalized} homeSlot={homeSlot} topChanged=false action=select cards=[{CardsSummary()}]");
        SelectCard(homeSlot);
    }

}
