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
    private void EnsureLayoutSpans()
    {
        var threeCount = Math.Min(3, _settings.Cards.Count);
        if (_settings.ThreeSpans is null
            || _settings.ThreeSpans.Length != threeCount
            || _settings.ThreeSpans.Sum() != 12
            || _settings.ThreeSpans.Any(span => span < DeskGeometry.MinCardSpan))
        {
            _settings.ThreeSpans = DeskGeometry.EvenSpans(threeCount);
        }
        var twoCount = Math.Min(2, _settings.Cards.Count);
        if (_settings.TwoSpans is null
            || _settings.TwoSpans.Length != twoCount
            || _settings.TwoSpans.Sum() != 12
            || _settings.TwoSpans.Any(span => span < DeskGeometry.MinCardSpan))
        {
            _settings.TwoSpans = DeskGeometry.EvenSpans(twoCount);
        }
    }

    private void ResetLayoutSpansForCardCount()
    {
        _settings.ThreeSpans = DeskGeometry.EvenSpans(Math.Min(3, _settings.Cards.Count));
        _settings.TwoSpans = DeskGeometry.EvenSpans(Math.Min(2, _settings.Cards.Count));
    }

    private int[] ComputeVisibleIndices()
    {
        var count = _settings.Cards.Count;
        if (count == 0)
        {
            return Array.Empty<int>();
        }
        var pageCount = Math.Max(1, (count + 2) / 3);
        var currentPage = Math.Clamp(_settings.CurrentPage, 0, pageCount - 1);
        var pageBase = currentPage * 3;
        var pageIndices = Enumerable.Range(pageBase, Math.Min(3, count - pageBase))
            .Where(i => !string.IsNullOrEmpty(_settings.Cards[i].AppKey))
            .ToArray();
        if (pageIndices.Length == 0)
        {
            return new[] { pageBase };
        }
        if (_viewMode != "desktop")
        {
            if (_selectedCardIndex >= 0 && _selectedCardIndex < count
                && !string.IsNullOrEmpty(_settings.Cards[_selectedCardIndex].AppKey))
            {
                return new[] { _selectedCardIndex };
            }
            return new[] { pageIndices[0] };
        }
        var requested = _settings.Layout == "one" ? 1 : _settings.Layout == "two" ? 2 : 3;
        var visibleCount = Math.Min(requested, pageIndices.Length);
        if (visibleCount >= pageIndices.Length)
        {
            return pageIndices;
        }
        var localSelected = Array.FindIndex(pageIndices, i => i == _selectedCardIndex);
        if (localSelected < 0)
        {
            localSelected = 0;
        }
        var start = _settings.Layout == "one"
            ? localSelected
            : Math.Clamp(localSelected - (visibleCount - 1) / 2, 0, pageIndices.Length - visibleCount);
        return pageIndices.Skip(start).Take(visibleCount).ToArray();
    }

    private void UpdateVisibleLayout(bool applyVisibility)
    {
        if (_viewMode != "focus" && _viewMode != "detail")
        {
            _viewMode = "desktop";
        }
        var previousPage = _state.CurrentPage;
        var previousSelected = _lastRenderedSelectedCardIndex >= 0 ? _lastRenderedSelectedCardIndex : _state.SelectedCardIndex;
        var previousVisible = _state.VisibleCardIndices;
        var previousSpans = _state.ColumnSpans;
        var previousViewMode = _state.ViewMode;
        var previousRect = previousViewMode == "desktop"
            ? FindVisibleCardRect(previousVisible, previousSpans, previousSelected, _view.ActualWidth, _view.ActualHeight)
            : Rect.Empty;
        _state.ViewMode = _viewMode;
        _state.CurrentLayout = _settings.Layout;
        var pageCount = Math.Max(1, (_settings.Cards.Count + 2) / 3);
        _settings.CurrentPage = Math.Clamp(_settings.CurrentPage, 0, pageCount - 1);
        var newPage = _settings.CurrentPage;
        var pageOverlayStarted = false;
        if (applyVisibility && _viewMode == "desktop" && previousViewMode == "desktop" && newPage != previousPage)
        {
            pageOverlayStarted = TryStartPageOverlay(previousPage, newPage);
        }
        _state.CurrentPage = _settings.CurrentPage;
        if (_viewMode == "desktop")
        {
            if (!_exiting && _state.CurrentPage != previousPage)
            {
                _pageSlidePendingDirection = _state.CurrentPage > previousPage ? 1 : -1;
                if (pageOverlayStarted)
                {
                    _pageSlidePendingDirection = 0;
                }
                else
                {
                    SchedulePageSlideFlush();
                }
            }
        }
        else
        {
            CancelPageSlide();
        }
        _state.PageCount = pageCount;
        var pageBase = _settings.CurrentPage * 3;
        _state.PageCardIndices = Enumerable.Range(pageBase, Math.Min(3, _settings.Cards.Count - pageBase))
            .Where(i => !string.IsNullOrEmpty(_settings.Cards[i].AppKey))
            .ToArray();
        EnsureLayoutSpans();
        var indices = ComputeVisibleIndices();
        _state.VisibleCardIndices = indices;
        _state.SelectedCardIndex = _selectedCardIndex;
        _state.ColumnSpans = _viewMode != "desktop"
            ? new[] { 12 }
            : indices.Length <= 1
                ? new[] { 12 }
                : indices.Length == 2
                    ? _settings.TwoSpans.Take(2).ToArray()
                    : _settings.ThreeSpans.Take(3).ToArray();
        _state.QuickActions = BuildQuickActions();
        _lastRenderedSelectedCardIndex = _state.SelectedCardIndex;
        if (_state.CurrentPage != previousPage || _viewMode != "desktop")
        {
            _view.CancelSelectionAnimation();
            _pendingSelectionFrom = Rect.Empty;
            _pendingSelectionTo = Rect.Empty;
        }
        else if (previousViewMode == "desktop" && previousSelected != _state.SelectedCardIndex && !previousRect.IsEmpty)
        {
            var currentRect = FindVisibleCardRect(_state.VisibleCardIndices, _state.ColumnSpans, _state.SelectedCardIndex, _view.ActualWidth, _view.ActualHeight);
            if (!currentRect.IsEmpty)
            {
                if (_cardPrismOverlay is not null || _pageTransitionOverlay is not null)
                {
                    // The topmost transition sheet would hide the border
                    // animation. Replay it once the sheet has closed.
                    _pendingSelectionFrom = previousRect;
                    _pendingSelectionTo = currentRect;
                }
                else
                {
                    _view.AnimateSelectionFrame(previousRect, currentRect);
                }
            }
        }
        if (applyVisibility)
        {
            ApplyViewVisibility();
            if (pageOverlayStarted)
            {
                SchedulePageOverlaySlide(_state.CurrentPage > previousPage ? 1 : -1);
            }
            else
            {
                // Start immediately on the calling stack so the very first native
                // window move already carries the slide offset.
                FlushPageSlide();
            }
        }
    }

    private static Rect FindVisibleCardRect(int[]? visibleIndices, int[]? spans, int cardIndex, double width, double height)
    {
        if (visibleIndices is null || spans is null || width < 10 || height < 10)
        {
            return Rect.Empty;
        }
        var columns = DeskGeometry.ColumnRects(width, height, spans);
        for (var i = 0; i < columns.Length && i < visibleIndices.Length; i++)
        {
            if (visibleIndices[i] == cardIndex)
            {
                return columns[i];
            }
        }
        return Rect.Empty;
    }

    private void SchedulePageSlideFlush()
    {
        if (_pageSlideScheduled || _exiting)
        {
            return;
        }
        _pageSlideScheduled = true;
        _view.Dispatcher.BeginInvoke(new Action(() =>
        {
            _pageSlideScheduled = false;
            FlushPageSlide();
        }), DispatcherPriority.Render);
    }

    private void FlushPageSlide()
    {
        if (_exiting || _pageSlidePendingDirection == 0
            || _modeSwitching || _viewMode != "desktop")
        {
            return;
        }
        var direction = _pageSlidePendingDirection;
        _pageSlidePendingDirection = 0;
        StartPageSlide(direction);
    }

    /// <summary>
    /// New page slides in from the direction of travel. Native application
    /// windows are moved in the same eased coordinate system by RepositionAll;
    /// WPF card frames are translated in DeskView, so they never separate.
    /// </summary>
    private void StartPageSlide(int direction)
    {
        _pageSlideDirection = direction >= 0 ? 1 : -1;
        _pageSlideOffset = _pageSlideDirection * PageSlideDistanceDip;
        AppLog.Write($"PageSlide: start dir={_pageSlideDirection} distance={PageSlideDistanceDip}");
        if (_pageSlideTimer is null)
        {
            _pageSlideTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(15),
            };
            _pageSlideTimer.Tick += OnPageSlideTick;
        }
        _pageSlideClock.Restart();
        _view.SetPageSlideOffset(_pageSlideOffset);
        if (!_pageSlideTimer.IsEnabled)
        {
            _pageSlideTimer.Start();
        }
        RepositionAll();
    }

    private void OnPageSlideTick(object? sender, EventArgs e)
    {
        if (_exiting || _viewMode != "desktop")
        {
            CancelPageSlide();
            return;
        }
        var progress = Math.Clamp(_pageSlideClock.Elapsed.TotalMilliseconds / PageSlideDurationMs, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        _pageSlideOffset = _pageSlideDirection * PageSlideDistanceDip * (1 - eased);
        _view.SetPageSlideOffset(_pageSlideOffset);
        RepositionAll();
        if (progress >= 1)
        {
            _pageSlideTimer?.Stop();
            _pageSlideOffset = 0;
            _pageSlideDirection = 0;
            _view.SetPageSlideOffset(0);
            RepositionAll();
            _view.RefreshShell();
            AppLog.Write("PageSlide: complete");
        }
    }

    private void CancelPageSlide()
    {
        _pageSlidePendingDirection = 0;
        _pageSlideTimer?.Stop();
        _pageSlideDirection = 0;
        if (Math.Abs(_pageSlideOffset) > 0.001)
        {
            _pageSlideOffset = 0;
            _view.SetPageSlideOffset(0);
        }
    }

    private void ApplyViewVisibility()
    {
        var visibleHandles = new HashSet<IntPtr>();
        if (_viewMode == "focus" || _viewMode == "detail")
        {
            var selected = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex);
            if (selected is not null)
            {
                visibleHandles.Add(selected.Handle);
            }
        }
        else
        {
            foreach (var cardIndex in _state.VisibleCardIndices ?? Array.Empty<int>())
            {
                var managed = _managed.FirstOrDefault(item => item.SlotIndex == cardIndex);
                if (managed is not null)
                {
                    visibleHandles.Add(managed.Handle);
                }
            }
        }

        foreach (var managed in _managed.ToList())
        {
            if (!_windows.IsAlive(managed))
            {
                continue;
            }
            if (visibleHandles.Contains(managed.Handle))
            {
                if (_viewHidden.Remove(managed.Handle))
                {
                    _windows.Unpark(managed);
                }
            }
            else if (!Native.IsIconic(managed.Handle))
            {
                _windows.ParkOffscreen(managed);
                _viewHidden.Add(managed.Handle);
                managed.IsMinimized = true;
            }
        }
    }

}
