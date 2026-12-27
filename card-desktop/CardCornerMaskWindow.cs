using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CardDesk;

public sealed class CardCornerMaskWindow : Window
{
    private readonly MaskCanvas _canvas = new();

    public CardCornerMaskWindow()
    {
        Title = "CardDeskCornerMask";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        Left = 0;
        Top = 0;
        _canvas.Width = Width;
        _canvas.Height = Height;
        _canvas.HorizontalAlignment = HorizontalAlignment.Stretch;
        _canvas.VerticalAlignment = VerticalAlignment.Stretch;
        Content = _canvas;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            var style = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            style |= 0x20 | 0x80 | 0x80000 | 0x08000000; // transparent, toolwindow, layered, noactivate
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(style));
        };
    }

    public void UpdateMasks(IReadOnlyList<(Rect Card, double ContentBottom)> masks)
    {
        _canvas.Masks = masks;
        _canvas.InvalidateVisual();
        if (masks.Count > 0)
        {
            if (!IsVisible)
            {
                Show();
            }
        }
        else if (IsVisible)
        {
            Hide();
        }
    }

    public void ClearMasks()
    {
        _canvas.Masks = Array.Empty<(Rect, double)>();
        _canvas.InvalidateVisual();
        if (IsVisible)
        {
            Hide();
        }
    }

    private sealed class MaskCanvas : FrameworkElement
    {
        private static readonly Brush MaskBrush = Freeze(new SolidColorBrush(Color.FromRgb(13, 22, 30)));

        public IReadOnlyList<(Rect Card, double ContentBottom)> Masks { get; set; } = Array.Empty<(Rect, double)>();

        protected override Size MeasureOverride(Size availableSize)
        {
            var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
            var height = double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height;
            return new Size(width, height);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            foreach (var (card, contentBottom) in Masks)
            {
                var radius = Math.Max(4, DeskGeometry.CardRadius - DeskGeometry.WindowInset);
                if (card.Width <= radius * 2 || contentBottom - card.Top <= radius * 2)
                {
                    continue;
                }
                dc.DrawGeometry(MaskBrush, null, CornerMasks(card.Left, card.Right, contentBottom, radius));
            }
        }

        private static Geometry CornerMasks(double left, double right, double bottom, double radius)
        {
            var r = Math.Min(radius, (right - left) / 2);
            const int segments = 128;
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                // Bottom-left: the area outside the rounded corner, inside the corner square.
                ctx.BeginFigure(new Point(left, bottom - r), true, true);
                ctx.LineTo(new Point(left, bottom), true, false);
                ctx.LineTo(new Point(left + r, bottom), true, false);
                for (var i = 1; i <= segments; i++)
                {
                    var angle = Math.PI / 2 + Math.PI / 2 * i / segments;
                    ctx.LineTo(new Point(left + r + r * Math.Cos(angle), bottom - r + r * Math.Sin(angle)), true, false);
                }
                ctx.LineTo(new Point(left, bottom - r), true, false);
                // Bottom-right.
                ctx.BeginFigure(new Point(right, bottom - r), true, true);
                ctx.LineTo(new Point(right, bottom), true, false);
                ctx.LineTo(new Point(right - r, bottom), true, false);
                for (var i = 1; i <= segments; i++)
                {
                    var angle = Math.PI / 2 - Math.PI / 2 * i / segments;
                    ctx.LineTo(new Point(right - r + r * Math.Cos(angle), bottom - r + r * Math.Sin(angle)), true, false);
                }
                ctx.LineTo(new Point(right, bottom - r), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }
}
