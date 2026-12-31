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
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private readonly double _durationMs;
    private readonly double _rotationDegrees;
    private bool _started;
    private DispatcherTimer? _autoStartTimer;
    public event Action? AnimationCompleted;

    public CardPrismOverlayWindow(Rect cardRect, IReadOnlyList<CardPrismFace> faces, double rotationDegrees, bool selected, double durationMs = 420)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = false;
        Background = new SolidColorBrush(Color.FromRgb(10, 17, 24));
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
        _view = new PrismFaceView(faces, cardRect.Width, cardRect.Height, selected);
        Content = _view;
        AppLog.Write($"CardPrismOverlay: create rect={cardRect.Left:0},{cardRect.Top:0},{cardRect.Width:0}x{cardRect.Height:0} rotation={rotationDegrees:0} faces={faces.Count} selected={selected}");
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        _timer.Tick += (_, _) =>
        {
            var progress = Math.Clamp(_clock.Elapsed.TotalMilliseconds / _durationMs, 0, 1);
            var eased = progress < 0.5
                ? 4 * progress * progress * progress
                : 1 - Math.Pow(-2 * progress + 2, 3) / 2;
            _view.RotationDegrees = _rotationDegrees * eased;
            _view.InvalidateVisual();
            if (progress >= 1)
            {
                _timer.Stop();
                AppLog.Write("CardPrismOverlay: animation complete");
                AnimationCompleted?.Invoke();
            }
        };
        Loaded += (_, _) =>
        {
            if (_started || _autoStartTimer is not null) return;
            _autoStartTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _autoStartTimer.Tick += (_, _) => StartAnimation();
            _autoStartTimer.Start();
            AppLog.Write("CardPrismOverlay: ready (waiting for switch)");
        };
        Closed += (_, _) =>
        {
            _autoStartTimer?.Stop();
            _timer.Stop();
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
        _autoStartTimer?.Stop();
        _clock.Start();
        _timer.Start();
        AppLog.Write("CardPrismOverlay: animation started");
    }

    private sealed class PrismFaceView : FrameworkElement
    {
        private IReadOnlyList<CardPrismFace> _faces;
        private readonly double _fallbackWidth;
        private readonly double _fallbackHeight;
        private readonly bool _selected;
        public double RotationDegrees { get; set; }

        public PrismFaceView(IReadOnlyList<CardPrismFace> faces, double width, double height, bool selected)
        {
            _faces = faces;
            _fallbackWidth = width;
            _fallbackHeight = height;
            _selected = selected;
        }

        public void Clear() => _faces = Array.Empty<CardPrismFace>();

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
                if (cos > 0.01) visible.Add((faces[i], cos, Math.Sin(radians), i));
            }
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (var item in visible.OrderBy(v => v.Cos))
            {
                var faceWidth = width * item.Cos;
                if (faceWidth < 1) continue;
                var centerX = width / 2 + apothem * item.Sin;
                var rect = new Rect(centerX - faceWidth / 2, 0, faceWidth, height);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));
                dc.PushClip(new RectangleGeometry(rect, DeskGeometry.CardRadius, DeskGeometry.CardRadius));
                if (item.Face.Snapshot is not null)
                {
                    dc.DrawImage(item.Face.Snapshot, rect);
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
