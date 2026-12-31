using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EdgeGlide.Core;

namespace CardDesk;

/// <summary>
/// Two independent transparent, click-through vertical slivers anchored to the
/// content edges: brightness at the far left and volume at the far right. Each
/// sliver has no opaque full-screen surface and hides automatically.
/// </summary>
public sealed class EdgeGestureHudWindow : Window
{
    private readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(1200) };
    private readonly TextBlock _brightnessValue = new();
    private readonly TextBlock _volumeValue = new();
    private readonly Border _brightnessFill = new();
    private readonly Border _volumeFill = new();
    private readonly Image _brightnessIcon = new();
    private readonly Image _volumeIcon = new();
    private readonly Border _brightnessLane = new();
    private readonly Border _volumeLane = new();
    private readonly Border _brightnessTrack = new();
    private readonly Border _volumeTrack = new();
    private const double LaneWidth = 52;
    private const double LaneHeight = 270;
    private const double BarHeight = 190;
    private const double ScreenMargin = 8;

    public EdgeGestureHudWindow()
    {
        Title = "CardDeskEdgeGestureHud";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = (int)SystemParameters.PrimaryScreenWidth;
        Height = (int)SystemParameters.PrimaryScreenHeight;
        Left = 0;
        Top = 0;
        Opacity = 1;
        Content = BuildContent();
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            _brightnessLane.Visibility = Visibility.Collapsed;
            _volumeLane.Visibility = Visibility.Collapsed;
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var style = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            style |= 0x20 | 0x80 | 0x80000 | 0x08000000;
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(style));
        };
        Show();
        _brightnessLane.Visibility = Visibility.Collapsed;
        _volumeLane.Visibility = Visibility.Collapsed;
    }

    private UIElement BuildContent()
    {
        var root = new Grid();
        root.Width = Width;
        root.Height = Height;
        root.Background = Brushes.Transparent;
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ScreenMargin + LaneWidth) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LaneWidth + ScreenMargin) });

        ConfigureLane(_brightnessLane, _brightnessIcon, _brightnessValue, _brightnessFill, _brightnessTrack,
            "亮度", isBrightness: true, HorizontalAlignment.Left, ScreenMargin);
        ConfigureLane(_volumeLane, _volumeIcon, _volumeValue, _volumeFill, _volumeTrack,
            "音量", isBrightness: false, HorizontalAlignment.Right, ScreenMargin);
        root.Children.Add(_brightnessLane);
        Grid.SetColumn(_brightnessLane, 0);
        root.Children.Add(_volumeLane);
        Grid.SetColumn(_volumeLane, 2);
        return root;
    }

    private void ConfigureLane(Border lane, Image icon, TextBlock value, Border fill, Border track,
        string label, bool isBrightness, HorizontalAlignment alignment, double horizontalMargin)
    {
        lane.Width = LaneWidth;
        lane.Height = double.NaN;
        lane.HorizontalAlignment = alignment;
        lane.VerticalAlignment = VerticalAlignment.Top;
        lane.Margin = new Thickness(
            alignment == HorizontalAlignment.Left ? horizontalMargin : 0,
            Math.Max(DeskGeometry.TopBarHeight + 20, SystemParameters.PrimaryScreenHeight * 0.20),
            alignment == HorizontalAlignment.Right ? horizontalMargin : 0,
            0);
        lane.Padding = new Thickness(8, 10, 8, 10);
        lane.CornerRadius = new CornerRadius(14);
        lane.Background = Freeze(Color.FromArgb(228, 15, 25, 35));
        lane.BorderBrush = Freeze(Color.FromArgb(190, 70, 94, 118));
        lane.BorderThickness = new Thickness(1);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarHeight + 8) });

        icon.Width = 16;
        icon.Height = 16;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Visibility = Visibility.Visible;
        icon.Source = BuildIcon(isBrightness);
        if (icon.Source is null)
        {
            icon.Source = new DrawingImage(BuildFallbackIcon(isBrightness));
        }
        grid.Children.Add(icon);

        value.Text = "0%";
        value.FontSize = 11;
        value.FontWeight = FontWeights.SemiBold;
        value.Foreground = Freeze(Color.FromRgb(242, 246, 250));
        value.TextAlignment = TextAlignment.Center;
        value.Margin = new Thickness(0, 2, 0, 6);
        Grid.SetRow(value, 1);
        grid.Children.Add(value);

        track.Width = 8;
        track.Height = BarHeight;
        track.CornerRadius = new CornerRadius(5);
        track.Background = Freeze(Color.FromRgb(37, 52, 67));
        track.HorizontalAlignment = HorizontalAlignment.Center;
        track.VerticalAlignment = VerticalAlignment.Center;
        track.ClipToBounds = true;
        fill.Width = 8;
        fill.Height = 0;
        fill.CornerRadius = new CornerRadius(5);
        fill.VerticalAlignment = VerticalAlignment.Bottom;
        fill.Background = Freeze(isBrightness
            ? Color.FromRgb(255, 138, 61)
            : Color.FromRgb(74, 222, 128));
        track.Child = fill;
        Grid.SetRow(track, 2);
        grid.Children.Add(track);

        lane.Child = grid;
        lane.ToolTip = Loc.T(label);
    }

    private static ImageSource BuildIcon(bool isBrightness)
    {
        var svg = isBrightness
            ? "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><circle cx='12' cy='12' r='4' fill='none' stroke='#FFD29C' stroke-width='2'/><path d='M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M19.1 4.9L17 7M7 17l-2.1 2.1' fill='none' stroke='#FFD29C' stroke-width='2' stroke-linecap='round'/></svg>"
            : "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><path d='M4 9h4l5-4v14l-5-4H4z' fill='none' stroke='#D8E6F2' stroke-width='2' stroke-linejoin='round'/><path d='M16 9c1.3 1.7 1.3 4.3 0 6M19 6.5c2.7 3 2.7 8 0 11' fill='none' stroke='#D8E6F2' stroke-width='2' stroke-linecap='round'/></svg>";
        try
        {
            using var stream = new System.IO.MemoryStream(Encoding.UTF8.GetBytes(svg));
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null!;
        }
    }

    private static DrawingGroup BuildFallbackIcon(bool isBrightness)
    {
        var group = new DrawingGroup();
        var stroke = new Pen(Freeze(isBrightness ? Color.FromRgb(255, 210, 156) : Color.FromRgb(216, 230, 242)), 2.0);
        if (isBrightness)
        {
            group.Children.Add(new GeometryDrawing(null, stroke,
                new EllipseGeometry(new Point(12, 12), 4, 4)));
            foreach (var (x1, y1, x2, y2) in new[]
            {
                (12d, 2d, 12d, 5d), (12d, 19d, 12d, 22d), (2d, 12d, 5d, 12d), (19d, 12d, 22d, 12d),
                (4.9d, 4.9d, 7d, 7d), (17d, 17d, 19.1d, 19.1d), (19.1d, 4.9d, 17d, 7d), (7d, 17d, 4.9d, 19.1d),
            })
            {
                group.Children.Add(new GeometryDrawing(null, stroke,
                    new LineGeometry(new Point(x1, y1), new Point(x2, y2))));
            }
        }
        else
        {
            foreach (var (x1, y1, x2, y2) in new[]
            {
                (4d, 9d, 8d, 9d), (8d, 9d, 13d, 5d), (13d, 5d, 13d, 19d), (13d, 19d, 8d, 15d), (8d, 15d, 4d, 15d),
                (16d, 9d, 17d, 12d), (17d, 12d, 16d, 15d), (19d, 6.5d, 21d, 12d), (21d, 12d, 19d, 17.5d),
            })
            {
                group.Children.Add(new GeometryDrawing(null, stroke,
                    new LineGeometry(new Point(x1, y1), new Point(x2, y2))));
            }
        }
        group.Freeze();
        return group;
    }

    public void ShowFeedback(HudFeedback feedback)
    {
        var percent = Math.Clamp(feedback.Percent, 0, 100);
        if (feedback.Kind == HudControlKind.Brightness)
        {
            _brightnessValue.Text = ((int)Math.Round(percent)) + "%";
            _brightnessFill.Height = Math.Max(2, BarHeight * percent / 100.0);
            _brightnessFill.Visibility = Visibility.Visible;
            _brightnessTrack.Visibility = Visibility.Visible;
            _brightnessLane.Visibility = Visibility.Visible;
            _volumeLane.Visibility = Visibility.Collapsed;
            _brightnessLane.Opacity = 1;
        }
        else
        {
            _volumeValue.Text = feedback.IsMuted ? "静音" : ((int)Math.Round(percent)) + "%";
            _volumeFill.Height = Math.Max(2, BarHeight * percent / 100.0);
            _volumeFill.Visibility = Visibility.Visible;
            _volumeTrack.Visibility = Visibility.Visible;
            _volumeLane.Visibility = Visibility.Visible;
            _brightnessLane.Visibility = Visibility.Collapsed;
            _volumeLane.Opacity = 1;
        }
        // First Show() is done by the controller once; never toggle Visibility
        // here, otherwise the layered WPF surface can disappear after a hide.
        Opacity = 1;
        // Changing window styles on a live layered WPF window can invalidate its
        // DWM surface. The style is already applied once in SourceInitialized.
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    public void RefreshLanguage()
    {
        _brightnessLane.ToolTip = Loc.T("亮度");
        _volumeLane.ToolTip = Loc.T("音量");
        Loc.Apply(this);
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(UiTheme.MapColor(color));
        brush.Freeze();
        return brush;
    }
}
