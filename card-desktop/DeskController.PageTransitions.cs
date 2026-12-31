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
        if (_exiting || _viewMode != "desktop" || _view.ActualWidth < 10 || _view.ActualHeight < 10)
        {
            return false;
        }
        ClosePageTransitionOverlay();
        var content = DeskGeometry.MiddleAreaRect(_view.ActualWidth, _view.ActualHeight);
        var snapshot = CaptureDipRegion(content, 0.5);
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
            host.StartSlideAfterPrewarm(140);
        }), DispatcherPriority.Background);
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
