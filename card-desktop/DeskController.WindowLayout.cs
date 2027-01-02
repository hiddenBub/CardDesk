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
    public void RepositionAll()
    {
        foreach (var item in _managed)
        {
            item.CropTitlebar = _viewMode != "detail"
                && (IsChromiumProcess(item.ProcessName)
                    || item.ClassName.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase)
                    || WindowManager.IsSelfDrawnQtClassName(item.ClassName)
                    || WindowManager.IsApplicationFrameHostClass(item.ClassName)
                    || WindowManager.IsConsoleShellClass(item.ClassName));
        }
        if (_backdropHandle == IntPtr.Zero || _view.ActualWidth < 10 || _view.ActualHeight < 10)
        {
            return;
        }
        if (!Native.GetWindowRect(_backdropHandle, out var backdropRect) || backdropRect.Width <= 0 || backdropRect.Height <= 0)
        {
            return;
        }
        var scaleX = backdropRect.Width / _view.ActualWidth;
        var scaleY = backdropRect.Height / _view.ActualHeight;
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        if (!_loggedFirstReposition && _managed.Count > 0)
        {
            _loggedFirstReposition = true;
            AppLog.Write($"Reposition: view={_view.ActualWidth:0.##}x{_view.ActualHeight:0.##} backdrop={backdropRect.Width}x{backdropRect.Height} scale={scaleX:0.###},{scaleY:0.###} managed={_managed.Count} spans={string.Join("/", _state.ColumnSpans)} card0={columns.FirstOrDefault()}");
        }

        if (_viewMode == "detail")
        {
            var detailManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (detailManaged is not null)
            {
                detailManaged.CropTitlebar = false;
                detailManaged.ClipToCard = false;
                if (Native.IsZoomed(detailManaged.Handle))
                {
                    Native.ShowWindow(detailManaged.Handle, Native.SW_RESTORE);
                    detailManaged.IsMinimized = false;
                }
                _windows.Position(detailManaged, backdropRect);
            }
            _cornerMask?.ClearMasks();
            SynchronizeWarmParkedWindows();
            ClipWarmParkedToActive();
            return;
        }

        if (_viewMode == "focus")
        {
            var focusManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (focusManaged is null || focusManaged.IsMinimized || columns.Length == 0)
            {
                return;
            }
            PositionManaged(focusManaged, DeskGeometry.BodyRect(columns[0], !focusManaged.CustomChrome), backdropRect, scaleX, scaleY);
            SynchronizeWarmParkedWindows();
            ClipWarmParkedToActive();
            UpdateCornerMasks();
            return;
        }

        var indices = _state.VisibleCardIndices ?? Array.Empty<int>();
        var pageOffset = _pageSlideOffset;
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            var cardIndex = indices[columnIndex];
            var managed = _managed.FirstOrDefault(item => item.SlotIndex == cardIndex && _windows.IsAlive(item));
            if (managed is null || managed.IsMinimized)
            {
                continue;
            }
            var body = DeskGeometry.BodyRect(columns[columnIndex], !managed.CustomChrome);
            if (Math.Abs(pageOffset) > 0.001)
            {
                body.Offset(pageOffset, 0);
            }
            PositionManaged(managed, body, backdropRect, scaleX, scaleY);
        }
        UpdateCornerMasks();
        SynchronizeWarmParkedWindows();
        ClipWarmParkedToActive();
    }

    /// <summary>
    /// Warm-parked apps stay on-screen at the same card rect behind the active
    /// app so Chromium/WebView2 never suspends and repaints white on return.
    /// If layout/focus/detail changes the card rect (or the slot disappears),
    /// cold-park the stale surface so it cannot overlap a neighboring card.
    /// </summary>
    private void SynchronizeWarmParkedWindows()
    {
        if (_warmParked.Count == 0) return;
        // Re-applying the peer region every tick would spam SetWindowRgn and
        // log lines; ClipToPeer itself is idempotent per (parked, active) pair,
        // so only the cheap re-raise runs repeatedly.
        foreach (var handle in _warmParked.ToList())
        {
            if (!_backgroundParked.TryGetValue(handle, out var warm) || !_windows.IsAlive(warm))
            {
                _warmParked.Remove(handle);
                _warmParkBodies.Remove(handle);
                continue;
            }
            var target = _viewMode == "detail"
                ? null
                : _managed.FirstOrDefault(item => item.SlotIndex == warm.SlotIndex && _windows.IsAlive(item));
            var keep = false;
            if (target is not null
                && _warmParkBodies.TryGetValue(handle, out var parkedBody)
                && TryGetWarmParkBody(warm, out var currentBody))
            {
                // Compare the card body the warm window was parked at with the
                // body for its slot in the current layout. Comparing outer
                // window rects is wrong: Qt/custom-chrome shells and Chromium
                // add different invisible insets around the same card, which
                // previously cold-parked every warm window immediately.
                keep = Math.Abs(currentBody.Left - parkedBody.Left) <= 0.5
                    && Math.Abs(currentBody.Top - parkedBody.Top) <= 0.5
                    && Math.Abs(currentBody.Width - parkedBody.Width) <= 0.5
                    && Math.Abs(currentBody.Height - parkedBody.Height) <= 0.5;
            }
            if (keep) continue;
            _windows.ParkOffscreen(warm);
            _warmParked.Remove(handle);
            _warmParkBodies.Remove(handle);
            AppLog.Write($"WarmPark: cold-park hwnd=0x{warm.Handle.ToInt64():X} slot={warm.SlotIndex} target={(target is not null)} view={_viewMode}");
        }
    }

    /// <summary>
    /// Card body (DIP rect) where a warm-parked window's slot currently lives.
    /// Mirrors RepositionAll so focus/detail/page-slide/layout changes are
    /// detected and stale warm surfaces are cold-parked.
    /// </summary>
    private bool TryGetWarmParkBody(ManagedWindow warm, out Rect body)
    {
        body = Rect.Empty;
        if (_view.ActualWidth < 10 || _view.ActualHeight < 10) return false;
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        if (columns.Length == 0) return false;
        if (_viewMode == "focus")
        {
            if (warm.SlotIndex != _selectedCardIndex) return false;
            body = DeskGeometry.BodyRect(columns[0], !warm.CustomChrome);
            return true;
        }
        if (_viewMode != "desktop") return false;
        var indices = _state.VisibleCardIndices ?? Array.Empty<int>();
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            if (indices[columnIndex] != warm.SlotIndex) continue;
            body = DeskGeometry.BodyRect(columns[columnIndex], !warm.CustomChrome);
            if (Math.Abs(_pageSlideOffset) > 0.001) body.Offset(_pageSlideOffset, 0);
            return true;
        }
        return false;
    }

    private void PositionManaged(ManagedWindow managed, Rect body, Native.RECT backdropRect, double scaleX, double scaleY)
    {
        if (managed.CustomChrome)
        {
            var cardDip = new Rect(
                body.Left - DeskGeometry.WindowInset,
                body.Top - DeskGeometry.CardHeaderHeight,
                body.Width + DeskGeometry.WindowInset * 2,
                body.Height + DeskGeometry.CardHeaderHeight + DeskGeometry.WindowInset);
            managed.ClipToCard = true;
            var innerRadius = DeskGeometry.CardRadius - DeskGeometry.WindowInset;
            managed.ClipRect = new Native.RECT
            {
                Left = backdropRect.Left + (int)Math.Round(body.Left * scaleX),
                Top = backdropRect.Top + (int)Math.Round(cardDip.Top * scaleY),
                Right = backdropRect.Left + (int)Math.Round(body.Right * scaleX),
                Bottom = backdropRect.Top + (int)Math.Round(body.Bottom * scaleY),
            };
            managed.ClipRadius = (int)Math.Round(innerRadius * scaleX);
        }
        else
        {
            // Native windows (PowerShell, Notepad, etc.) live inside the full card body.
            // Apply the same rounded clipping so switching apps within the card never
            // leaves unclipped corners or a stale mask.
            managed.ClipToCard = true;
            managed.ClipRect = new Native.RECT
            {
                Left = backdropRect.Left + (int)Math.Round(body.Left * scaleX),
                Top = backdropRect.Top + (int)Math.Round(body.Top * scaleY),
                Right = backdropRect.Left + (int)Math.Round(body.Right * scaleX),
                Bottom = backdropRect.Top + (int)Math.Round(body.Bottom * scaleY),
            };
            managed.ClipRadius = (int)Math.Round((DeskGeometry.CardRadius - DeskGeometry.WindowInset) * scaleX);
        }
        if (Native.IsZoomed(managed.Handle))
        {
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
            managed.IsMinimized = false;
        }
        var left = backdropRect.Left + (int)Math.Round(body.Left * scaleX);
        var top = backdropRect.Top + (int)Math.Round(body.Top * scaleY);
        var target = new Native.RECT
        {
            Left = left,
            Top = top,
            Right = left + (int)Math.Round(body.Width * scaleX),
            Bottom = top + (int)Math.Round(body.Height * scaleY),
        };
        _windows.Position(managed, target);
        Native.RECT actual;
        var hasActual = managed.CustomChrome && managed.FitClientToTarget
            ? _windows.TryGetClientScreenRect(managed.Handle, out actual)
            : Native.GetWindowRect(managed.Handle, out actual);
        var actualTop = actual.Top;
        if (managed.CropTitlebar)
        {
            var dpi = Native.GetDpiForWindow(managed.Handle);
            var scale = dpi > 0 ? dpi / 96.0 : 1.0;
            actualTop += (int)Math.Round(managed.CropTitlebarDip * scale);
        }
        if (hasActual && !managed.IsSizeConstrained
            && (Math.Abs(actual.Left - target.Left) > 3
                || Math.Abs(actualTop - target.Top) > 3
                || Math.Abs(actual.Right - target.Right) > 3
                || Math.Abs(actual.Bottom - target.Bottom) > 3))
        {
            // Only a window that actually covers the monitor is a native
            // fullscreen takeover. A small/transient geometry mismatch (Electron
            // client insets, initial resize, DWM rounding) must be corrected by
            // repositioning, never by sending F11 which toggles the app's own
            // fullscreen mode and can hide/minimize it.
            Native.GetWindowRect(managed.Handle, out var windowRect);
            var coversMonitor = windowRect.Left <= backdropRect.Left + 4
                && windowRect.Top <= backdropRect.Top + 4
                && windowRect.Right >= backdropRect.Right - 4
                && windowRect.Bottom >= backdropRect.Bottom - 4;
            if (!coversMonitor)
            {
                EnsureRepositionRetryTimer();
            }
            else
            {
                var now = DateTime.UtcNow;
                var lastAttempt = _fullscreenExitLastAttempt.TryGetValue(managed.Handle, out var last) ? last : DateTime.MinValue;
                if ((!_fullscreenExitAttempts.TryGetValue(managed.Handle, out var attempts) || attempts < 2)
                    && (now - lastAttempt).TotalMilliseconds > 1500)
                {
                    _fullscreenExitAttempts[managed.Handle] = attempts + 1;
                    _fullscreenExitLastAttempt[managed.Handle] = now;
                    Native.PostMessage(managed.Handle, 0x0100, (IntPtr)0x7A, IntPtr.Zero);
                    Native.PostMessage(managed.Handle, 0x0101, (IntPtr)0x7A, IntPtr.Zero);
                    AppLog.Write($"Native fullscreen detected -> F11 exit requested hwnd=0x{managed.Handle.ToInt64():X}");
                    EnsureRepositionRetryTimer();
                }
            }
        }
        else
        {
            _fullscreenExitAttempts.Remove(managed.Handle);
            _fullscreenExitLastAttempt.Remove(managed.Handle);
        }
    }

    /// <summary>
    /// Warm-parked apps stay on-screen so Chromium/WebView2 never suspends, but
    /// their own window chrome can peek through wherever the active app is
    /// clipped. Qt Weixin, for example, draws a rounded white top edge above
    /// its client area; with Weixin behind DSH in the same card that 1px edge
    /// showed across the C1 header as a stray white line. Clip every
    /// warm-parked window to the active window's exact region (and raise the
    /// active window above it) so nothing outside the incoming surface can
    /// bleed through while the parked app keeps rendering.
    /// </summary>
    private void ClipWarmParkedToActive()
    {
        if (_warmParked.Count == 0) return;
        foreach (var handle in _warmParked.ToList())
        {
            if (!_backgroundParked.TryGetValue(handle, out var warm) || !_windows.IsAlive(warm))
            {
                _warmParked.Remove(handle);
                _warmParkBodies.Remove(handle);
                continue;
            }
            var active = _managed.FirstOrDefault(item =>
                item.SlotIndex == warm.SlotIndex && item.Handle != handle && _windows.IsAlive(item));
            if (active is not null)
            {
                var newlyClipped = warm.ClippedToPeer != active.Handle;
                _windows.ClipToPeer(warm, active);
                // Re-raise the active window every pass: the parked app is still
                // repainting and can otherwise surface above it for a frame.
                Native.BringWindowToTop(active.Handle);
                if (newlyClipped)
                {
                    AppLog.Write($"WarmPark: clip-to-peer parked=0x{warm.Handle.ToInt64():X} active=0x{active.Handle.ToInt64():X} slot={warm.SlotIndex} clipped={warm.ClippedToPeer != IntPtr.Zero}");
                }
                continue;
            }
            _windows.ParkOffscreen(warm);
            _warmParked.Remove(handle);
            _warmParkBodies.Remove(handle);
        }
    }

    private void UpdateCornerMasks()
    {
        _cornerMask ??= new CardCornerMaskWindow();
        if (_viewMode == "detail" || _backdropHandle == IntPtr.Zero
            || !Native.GetWindowRect(_backdropHandle, out var backdrop)
            || backdrop.Width <= 0 || backdrop.Height <= 0)
        {
            _cornerMask.ClearMasks();
            return;
        }
        var scaleY = backdrop.Height / _view.ActualHeight;
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        var indices = _state.VisibleCardIndices ?? Array.Empty<int>();
        var masks = new List<(Rect Card, double ContentBottom)>();
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            var managed = _managed.FirstOrDefault(item => item.SlotIndex == indices[columnIndex] && _windows.IsAlive(item));
            if (managed is null || managed.IsMinimized)
            {
                continue;
            }
            var hasClient = managed.CustomChrome && managed.FitClientToTarget
                ? _windows.TryGetClientScreenRect(managed.Handle, out var client)
                : Native.GetWindowRect(managed.Handle, out client);
            if (!hasClient)
            {
                continue;
            }
            var contentBottom = (client.Bottom - backdrop.Top) / scaleY;
            var card = columns[columnIndex];
            if (Math.Abs(_pageSlideOffset) > 0.001)
            {
                card.Offset(_pageSlideOffset, 0);
            }
        var innerTop = managed.CustomChrome ? card.Top + DeskGeometry.CardHeaderHeight : card.Top + DeskGeometry.WindowInset;
            var inner = new Rect(
                card.Left + DeskGeometry.WindowInset,
                innerTop,
                Math.Max(0, card.Width - DeskGeometry.WindowInset * 2),
                Math.Max(0, contentBottom - innerTop));
            masks.Add((inner, contentBottom));
        }
        _cornerMask.UpdateMasks(masks);
    }

    private static bool IsChromiumProcess(string processName)
    {
        var name = (processName ?? "").ToLowerInvariant();
        return name.Contains("msedge") || name.Contains("chrome") || name.Contains("brave") || name.Contains("chromium");
    }

    private void EnsureRepositionRetryTimer()
    {
        if (_repositionRetryTimer is null)
        {
            _repositionRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _repositionRetryTimer.Tick += (_, _) =>
            {
                _repositionRetryTimer.Stop();
                if (!_exiting)
                {
                    RepositionAll();
                }
            };
        }
        _repositionRetryTimer.Stop();
        _repositionRetryTimer.Start();
    }

    private void EnforceManagedWindowState()
    {
        if (_exiting)
        {
            return;
        }
        if (_viewMode == "detail")
        {
            var detailManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (detailManaged is not null && Native.IsZoomed(detailManaged.Handle))
            {
                AppLog.Write("Detail native maximize intercepted -> desktop");
                ExitToDesktop("three");
            }
            return;
        }
        var any = false;
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed))
            {
                continue;
            }
            if (!Native.IsZoomed(managed.Handle))
            {
                continue;
            }
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
            managed.IsMinimized = false;
            any = true;
        }
        if (any)
        {
            RepositionAll();
        }
    }

    private bool ShouldBlockManagedMouse(IntPtr root, int x, int y)
    {
        var managed = _managed.FirstOrDefault(item => item.Handle == root && _windows.IsAlive(item));
        if (managed is null || !Native.GetWindowRect(root, out var rect))
        {
            return false;
        }
        if (managed.CustomChrome)
        {
            // The native caption/maximize button was removed by ApplyCustomChrome.
            // The top of a custom window is ordinary client content (menu/toolbar/
            // terminal row), so blocking the old native-button coordinates would
            // swallow legitimate clicks and double-clicks. CropTitlebar shells
            // already clip this strip out of their hit region.
            return false;
        }
        var dpi = Native.GetDpiForWindow(root);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        if (y < rect.Top || y > rect.Top + 44 * scale)
        {
            return false;
        }
        const double buttonPadding = 6.0;
        if (x >= rect.Right - (92 + buttonPadding) * scale && x <= rect.Right - (46 - buttonPadding) * scale)
        {
            AppLog.Write($"Mouse guard: blocked maximize button hwnd=0x{root.ToInt64():X} at {x},{y} rect={rect.Left},{rect.Top},{rect.Right},{rect.Bottom} dpi={dpi}");
            return true;
        }
        var now = Environment.TickCount64;
        var isDoubleClick = _lastMouseClickHwnd == root
            && now - _lastMouseClickTime < 500
            && Math.Abs(x - _lastMouseClickX) < 6 * scale
            && Math.Abs(y - _lastMouseClickY) < 6 * scale;
        if (isDoubleClick)
        {
            AppLog.Write($"Mouse guard: blocked titlebar double-click hwnd=0x{root.ToInt64():X} at {x},{y} dpi={dpi}");
            _lastMouseClickHwnd = IntPtr.Zero;
            _lastMouseClickTime = 0;
            return true;
        }
        _lastMouseClickHwnd = root;
        _lastMouseClickTime = now;
        _lastMouseClickX = x;
        _lastMouseClickY = y;
        return false;
    }

    private void HookViewEvents()
    {
        _view.LayoutChanged += OnLayoutChanged;
        _view.LayoutSettled += OnLayoutSettled;
        _view.ModeRequested += ApplyMode;
        _view.QuickActionRequested += FocusSlot;
        _view.ResetRatiosRequested += ResetGrid;
        _view.SettingsRequested += OpenSettings;
        _view.WindowControlRequested += OnWindowControl;
        _view.CardActivateRequested += OnCardActivate;
        _view.SelectCardRequested += SelectCard;
        _view.TrayMenuRequested += OpenTrayFlyout;
        _view.PinnedTrayRequested += InvokeTrayItem;
        _view.LayoutRequested += SetLayout;
        _view.ReturnDesktopRequested += ReturnDesktop;
        _view.WallpaperRequested += OpenWallpaperPicker;
        _view.PageRequested += ChangePage;
        _view.PageSelectedRequested += GoToPage;
        _view.CardAppMoveRequested += OnCardAppMoveRequested;
        _view.CardAddRequested += OnCardAddRequested;
        _view.CardAppsRequested += OnCardAppsRequested;
        _view.MessagesRequested += OpenMessageCenter;
        _view.RecentAppRequested += OpenRecentApp;
        _view.RecentAppNewInstanceRequested += OpenRecentAppNewInstance;
        _view.RecentAppDeleteRequested += OnRecentAppDeleteRequested;
        _view.AppCatalogRequested += OpenAppCatalog;
    }

}
