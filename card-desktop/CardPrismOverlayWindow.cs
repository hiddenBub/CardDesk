using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;

public sealed class CardPrismFace
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public ImageSource? Icon { get; init; }
    public ImageSource? Snapshot { get; init; }
    public Color Accent { get; init; } = Color.FromRgb(255, 138, 61);
}

public sealed class CardPrismOverlayWindow : Window
{
    private readonly PrismFaceView _view;
    private readonly Stopwatch _clock = new();
    private readonly double _durationMs;
    private readonly double _rotationDegrees;
    private bool _started;
    private bool _closed;
    private bool _slideStarted;
    private double _slideStartLeft;
    private double _slideDistance;
    private int _slideDurationMs;
    private readonly Stopwatch _slideClock = new();
    public event Action? AnimationCompleted;

    public CardPrismOverlayWindow(Rect cardRect, IReadOnlyList<CardPrismFace> faces, double rotationDegrees, bool selected, int targetFaceIndex, double durationMs = 420)
    {
        WindowStyle = WindowStyle.None;
        // Keep the overlay opaque. A layered window here (for the earlier fade
        // experiment) combined with SetWindowRgn/Topmost left a persistent 1px
        // white DWM ghost line across the C1 header after the overlay closed.
        AllowsTransparency = false;
        Background = new SolidColorBrush(Color.FromRgb(17, 26, 35));
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = cardRect.Left;
        Top = cardRect.Top;
        Width = cardRect.Width;
        Height = cardRect.Height;
        _durationMs = durationMs;
        _rotationDegrees = rotationDegrees;
        _view = new PrismFaceView(faces, cardRect.Width, cardRect.Height, selected, targetFaceIndex);
        Content = _view;
        AppLog.Write($"CardPrismOverlay: create rect={cardRect.Left:0},{cardRect.Top:0},{cardRect.Width:0}x{cardRect.Height:0} rotation={rotationDegrees:0} faces={faces.Count} selected={selected}");
        Loaded += (_, _) =>
        {
            AppLog.Write("CardPrismOverlay: ready");
        };
        Closed += (_, _) =>
        {
            _started = false;
            _closed = true;
            _slideStarted = false;
            CompositionTarget.Rendering -= OnRendering;
            CompositionTarget.Rendering -= OnSlideRendering;
            _view.Clear();
            AppLog.Write("CardPrismOverlay: closed");
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var exStyle = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            exStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW;
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(exStyle));
            if (Native.GetWindowRect(handle, out var windowRect))
            {
                var dpi = Native.GetDpiForWindow(handle);
                var scale = dpi > 0 ? dpi / 96.0 : 1.0;
                var radius = (int)Math.Round(DeskGeometry.CardRadius * scale);
                var region = Native.CreateRoundRectRgn(0, 0, windowRect.Width + 1, windowRect.Height + 1, radius * 2, radius * 2);
                if (region != IntPtr.Zero && Native.SetWindowRgn(handle, region, true) == 0)
                {
                    Native.DeleteObject(region);
                }
            }
            AppLog.Write($"CardPrismOverlay: shown hwnd=0x{handle.ToInt64():X} size={Width:0}x{Height:0}");
        };
    }

    public void StartAnimation()
    {
        if (_started) return;
        _started = true;
        _clock.Restart();
        CompositionTarget.Rendering -= OnRendering;
        CompositionTarget.Rendering += OnRendering;
        AppLog.Write("CardPrismOverlay: animation started");
    }

    /// <summary>
    /// Replaces the destination face with a fresh capture of the real target
    /// window just before the overlay is removed, so removing the final frame
    /// is visually seamless instead of cutting from an icon card to the app.
    /// Must be called on this window's dispatcher thread.
    /// </summary>
    public void SetFinalSnapshot(ImageSource? snapshot)
    {
        _view.SetFinalSnapshot(snapshot);
    }

    /// <summary>
    /// Fallback reveal when no live target surface could be captured: slide the
    /// remaining sheet off the card over a few frames instead of hard-cutting
    /// from the styled face to the app. Must be called on this window's thread.
    /// </summary>
    public void SlideAwayAndClose(int durationMs = 160)
    {
        if (_slideStarted || _closed) return;
        _slideStarted = true;
        _slideStartLeft = Left;
        _slideDistance = ActualWidth > 1 ? ActualWidth : Width;
        _slideDurationMs = Math.Max(1, durationMs);
        _slideClock.Restart();
        CompositionTarget.Rendering -= OnSlideRendering;
        CompositionTarget.Rendering += OnSlideRendering;
        AppLog.Write("CardPrismOverlay: slide-away reveal");
    }

    private void OnSlideRendering(object? sender, EventArgs e)
    {
        if (!_slideStarted || _closed) return;
        var progress = Math.Clamp(_slideClock.Elapsed.TotalMilliseconds / _slideDurationMs, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        Left = _slideStartLeft - _slideDistance * eased;
        if (progress < 1) return;
        _slideStarted = false;
        CompositionTarget.Rendering -= OnSlideRendering;
        Close();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_started) return;
        var progress = Math.Clamp(_clock.Elapsed.TotalMilliseconds / _durationMs, 0, 1);
        var eased = progress < 0.5
            ? 4 * progress * progress * progress
            : 1 - Math.Pow(-2 * progress + 2, 3) / 2;
        _view.RotationDegrees = _rotationDegrees * eased;
        _view.InvalidateVisual();
        if (progress < 1) return;
        // Release the vsync callback and fire completion exactly once.
        _started = false;
        _view.RotationDegrees = _rotationDegrees;
        _view.InvalidateVisual();
        CompositionTarget.Rendering -= OnRendering;
        AppLog.Write("CardPrismOverlay: animation complete");
        AnimationCompleted?.Invoke();
    }

    private sealed class PrismFaceView : FrameworkElement
    {
        private IReadOnlyList<CardPrismFace> _faces;
        private readonly double _fallbackWidth;
        private readonly double _fallbackHeight;
        private readonly bool _selected;
        private readonly int _targetIndex;
        private ImageSource? _finalSnapshot;
        public double RotationDegrees { get; set; }

        public PrismFaceView(IReadOnlyList<CardPrismFace> faces, double width, double height, bool selected, int targetIndex)
        {
            _faces = faces;
            _fallbackWidth = width;
            _fallbackHeight = height;
            _selected = selected;
            _targetIndex = targetIndex;
        }

        public void Clear() => _faces = Array.Empty<CardPrismFace>();
        public void SetFinalSnapshot(ImageSource? snapshot)
        {
            _finalSnapshot = snapshot;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var faces = _faces;
            var count = faces.Count;
            if (count < 2) return;
            var width = ActualWidth > 0 ? ActualWidth : _fallbackWidth;
            var height = ActualHeight > 0 ? ActualHeight : _fallbackHeight;
            if (width < 4 || height < 4) return;
            var apothem = count == 2 ? 0 : width / (2 * Math.Tan(Math.PI / count));
            var visible = new List<(CardPrismFace Face, double Cos, double Sin, int Index)>();
            for (var i = 0; i < count; i++)
            {
                var angle = i * 360.0 / count + RotationDegrees;
                var radians = angle * Math.PI / 180.0;
                var cos = Math.Cos(radians);
                // Keep an edge-on face for the 2-face flip midpoint instead of
                // dropping both faces and flashing the whole card background.
                if (cos >= -0.01) visible.Add((faces[i], cos, Math.Sin(radians), i));
            }
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (var item in visible.OrderBy(v => v.Cos))
            {
                var faceWidth = Math.Max(1, width * Math.Abs(item.Cos));
                var centerX = width / 2 + apothem * item.Sin;
                var rect = new Rect(centerX - faceWidth / 2, 0, faceWidth, height);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));
                dc.PushClip(new RectangleGeometry(rect, DeskGeometry.CardRadius, DeskGeometry.CardRadius));
                var snapshot = item.Index == _targetIndex && _finalSnapshot is not null
                    ? _finalSnapshot
                    : item.Face.Snapshot;
                if (snapshot is not null)
                {
                    dc.DrawImage(snapshot, rect);
                }
                else
                {
                    DrawStyledFace(dc, item.Face, rect, item.Index, count, dpi);
                }
                if (item.Cos < 0.999)
                {
                    var shade = (byte)Math.Clamp((1 - item.Cos) * 150, 0, 170);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(shade, 0, 0, 0)), null, rect);
                }
                dc.Pop();
                dc.Pop();
            }
            var borderBrush = _selected
                ? new SolidColorBrush(Color.FromRgb(255, 138, 61))
                : new SolidColorBrush(Color.FromRgb(38, 56, 71));
            var border = new Pen(borderBrush, _selected ? 2.0 : 1.0);
            dc.DrawRoundedRectangle(null, border, new Rect(1.5, 1.5, width - 3, height - 3), DeskGeometry.CardRadius - 1, DeskGeometry.CardRadius - 1);
        }

        private void DrawStyledFace(DrawingContext dc, CardPrismFace face, Rect rect, int index, int count, double dpi)
        {
            var background = new LinearGradientBrush(Color.FromRgb(28, 42, 57), Color.FromRgb(12, 20, 29), new Point(0, 0), new Point(0.7, 1));
            dc.DrawRectangle(background, null, rect);
            var accentBrush = new SolidColorBrush(Color.FromArgb(70, face.Accent.R, face.Accent.G, face.Accent.B));
            var tileSize = Math.Clamp(rect.Width * 0.34, 24, 130);
            var tile = new Rect(rect.Left + (rect.Width - tileSize) / 2, rect.Top + rect.Height * 0.30, tileSize, tileSize);
            dc.DrawRoundedRectangle(accentBrush, null, tile, tileSize * 0.22, tileSize * 0.22);
            if (face.Icon is not null)
            {
                var pad = tileSize * 0.18;
                dc.DrawImage(face.Icon, new Rect(tile.Left + pad, tile.Top + pad, tileSize - pad * 2, tileSize - pad * 2));
            }
            else
            {
                var initial = string.IsNullOrWhiteSpace(face.Label) ? "?" : face.Label.Substring(0, 1);
                var text = new FormattedText(initial, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface("Microsoft YaHei UI"), Math.Max(12, tileSize * 0.42), Brushes.White, dpi);
                dc.DrawText(text, new Point(tile.Left + (tileSize - text.Width) / 2, tile.Top + (tileSize - text.Height) / 2));
            }
            var titleSize = Math.Clamp(rect.Width * 0.075, 12, 24);
            var title = new FormattedText(string.IsNullOrWhiteSpace(face.Label) ? face.Key : face.Label,
                CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), titleSize, Brushes.White, dpi)
            {
                MaxTextWidth = Math.Max(10, rect.Width * 0.78), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center,
            };
            dc.DrawText(title, new Point(rect.Left + rect.Width * 0.11, rect.Top + rect.Height * 0.56));
            var subtitle = new FormattedText(Loc.F("卡片应用 {0}/{1}", index + 1, count),
                CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), Math.Clamp(rect.Width * 0.045, 9, 14),
                new SolidColorBrush(Color.FromRgb(147, 168, 186)), dpi)
            {
                MaxTextWidth = Math.Max(10, rect.Width * 0.78), MaxLineCount = 1, TextAlignment = TextAlignment.Center,
            };
            dc.DrawText(subtitle, new Point(rect.Left + rect.Width * 0.11, rect.Top + rect.Height * 0.62));
        }
    }
}
