using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;

/// <summary>
/// Opaque old-page sheet shown above the target page while it is being
/// pre-rendered, then slid fully off-screen. Only one image is animated.
/// </summary>
public sealed class PageTransitionOverlayWindow : Window
{
    private readonly Stopwatch _clock = new();
    private readonly double _startLeft;
    private readonly double _distance;
    private readonly int _direction;
    private readonly double _durationMs;
    private bool _started;
    private bool _closed;

    public PageTransitionOverlayWindow(Rect contentRect, ImageSource snapshot, int direction, double durationMs = 420)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = false;
        Background = new SolidColorBrush(Color.FromRgb(6, 11, 17));
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = contentRect.Left;
        Top = contentRect.Top;
        Width = contentRect.Width;
        Height = contentRect.Height;
        _startLeft = contentRect.Left;
        _distance = contentRect.Width;
        _direction = direction >= 0 ? 1 : -1;
        _durationMs = durationMs;
        Content = new Image { Source = snapshot, Stretch = Stretch.Fill };
        Loaded += (_, _) => AppLog.Write("PageOverlay: ready");
        Closed += (_, _) =>
        {
            _started = false;
            _closed = true;
            CompositionTarget.Rendering -= OnRendering;
            Content = null;
            AppLog.Write("PageOverlay: closed");
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var exStyle = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            exStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW;
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(exStyle));
        };
        AppLog.Write($"PageOverlay: create rect={contentRect.Left:0},{contentRect.Top:0},{contentRect.Width:0}x{contentRect.Height:0} direction={_direction}");
    }

    public void StartSlide()
    {
        if (_started || _closed) return;
        _started = true;
        _clock.Restart();
        CompositionTarget.Rendering -= OnRendering;
        CompositionTarget.Rendering += OnRendering;
        AppLog.Write("PageOverlay: slide start");
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_started || _closed) return;
        var progress = Math.Clamp(_clock.Elapsed.TotalMilliseconds / _durationMs, 0, 1);
        var eased = progress < 0.5
            ? 4 * progress * progress * progress
            : 1 - Math.Pow(-2 * progress + 2, 3) / 2;
        Left = _startLeft - _direction * _distance * eased;
        if (progress < 1) return;
        _started = false;
        CompositionTarget.Rendering -= OnRendering;
        AppLog.Write("PageOverlay: slide complete");
        Close();
    }
}
