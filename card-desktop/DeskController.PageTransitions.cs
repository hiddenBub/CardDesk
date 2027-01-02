using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;

public sealed partial class DeskController
{
    private PageTransitionOverlayHost? _pageTransitionOverlay;

    /// <summary>
    /// Captures the currently visible page as an opaque sheet and shows it over
    /// the content area before the target page is switched/pre-rendered beneath.
    /// </summary>
    private bool TryStartPageOverlay(int previousPage, int newPage)
    {
        if (_exiting || _viewMode != "desktop" || _view.ActualWidth < 10 || _view.ActualHeight < 10
            || _settingsWindow is not null || _appPicker is not null || _appCatalogWindow is not null
            || _messageCenterWindow is not null || _recentDeleteDialog is not null)
        {
            return false;
        }
        if (_pageTransitionOverlay is not null)
        {
            // Never snapshot while an older topmost overlay may still be on
            // screen; close it and let the lightweight fallback slide run.
            ClosePageTransitionOverlay();
            return false;
        }
        var content = DeskGeometry.MiddleAreaRect(_view.ActualWidth, _view.ActualHeight);
        var snapshot = CaptureDipRegion(content, 0.75);
        if (snapshot is null)
        {
            return false;
        }
        try
        {
            var direction = newPage > previousPage ? 1 : -1;
            var host = new PageTransitionOverlayHost(content, snapshot, direction, 420);
            _pageTransitionOverlay = host;
            host.Closed += () =>
            {
                if (ReferenceEquals(_pageTransitionOverlay, host))
                {
                    _pageTransitionOverlay = null;
                }
                _view.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_exiting) return;
                    // Only re-anchor when the guard actually sees the backdrop
                    // above an app. Unconditionally calling
                    // SetWindowPos(HWND_BOTTOM) as the topmost transition window
                    // closes makes DWM drop the opaque backdrop for one frame,
                    // exposing the desktop/wallpaper as a flash.
                    if (_backdropHandle != IntPtr.Zero)
                    {
                        if (!Native.IsWindowVisible(_backdropHandle))
                        {
                            Native.ShowWindow(_backdropHandle, Native.SW_SHOWNOACTIVATE);
                        }
                        EnsureBackdropBehindApps();
                    }
                    PlayPendingSelectionAnimation();
                }));
            };
            AppLog.Write($"PageOverlay: shown oldPage={previousPage + 1} newPage={newPage + 1} direction={direction}");
            return true;
        }
        catch (Exception error)
        {
            AppLog.Warn("PageOverlay: start failed " + error.Message);
            _pageTransitionOverlay = null;
            return false;
        }
    }

    private void SchedulePageOverlaySlide(int direction)
    {
        var host = _pageTransitionOverlay;
        if (host is null)
        {
            return;
        }
        _view.Dispatcher.BeginInvoke(new Action(() =>
        {
            // Render priority runs as soon as the new page layout is queued,
            // instead of waiting behind idle/background work. A short prewarm
            // gives WPF a frame to paint the target beneath the sheet.
            host.StartSlideAfterPrewarm(40);
        }), DispatcherPriority.Render);
    }

    private void ClosePageTransitionOverlay()
    {
        var host = _pageTransitionOverlay;
        _pageTransitionOverlay = null;
        if (host is not null)
        {
            try { host.Close(); } catch { }
        }
    }
}
