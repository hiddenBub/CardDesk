using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;

public sealed class MessageToastWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _watch = new();
    private readonly double _startX;
    private readonly double _targetX;
    private readonly double _centerX;
    private readonly Border _badge = new();
    private readonly TextBlock _headline = new();

    public MessageToastWindow(DeskMessage message, ImageSource? appIcon = null)
    {
        Title = "消息提示";
        Width = 390;
        Height = 86;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        Focusable = false;
        var screenWidth = SystemParameters.PrimaryScreenWidth;
        _startX = screenWidth;
        _targetX = screenWidth - Width - 20;
        _centerX = screenWidth / 2 - Width / 2;
        Left = _startX;
        Top = DeskGeometry.TopBarHeight + 10;
        Opacity = 0;
        Content = BuildContent(message, appIcon);
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            _watch.Start();
            _timer.Start();
        };
    }

    public void RefreshWeChatAlert(ImageSource? appIcon)
    {
        if (appIcon is not null)
        {
            _badge.Child = new Image
            {
                Source = appIcon,
                Width = 28,
                Height = 28,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
        _headline.Text = "您有一条新消息";
        _watch.Restart();
        Opacity = 1;
        Left = _targetX;
        Top = DeskGeometry.TopBarHeight + 10;
        Topmost = true;
        Visibility = Visibility.Visible;
        UpdateLayout();
    }

    private UIElement BuildContent(DeskMessage message, ImageSource? appIcon)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(246, 14, 23, 32)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(255, 138, 61)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16, 11, 16, 11),
            Margin = new Thickness(5),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _badge.Width = 36;
        _badge.Height = 36;
        _badge.CornerRadius = new CornerRadius(11);
        _badge.Background = new SolidColorBrush(Color.FromArgb(42, 255, 138, 61));
        _badge.BorderBrush = new SolidColorBrush(Color.FromArgb(95, 255, 138, 61));
        _badge.BorderThickness = new Thickness(1);
        _badge.VerticalAlignment = VerticalAlignment.Center;
        _badge.Child = appIcon is null
            ? new TextBlock
            {
                Text = "!",
                Foreground = new SolidColorBrush(Color.FromRgb(255, 138, 61)),
                FontWeight = FontWeights.Bold,
                FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            }
            : new Image
            {
                Source = appIcon,
                Width = 28,
                Height = 28,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        grid.Children.Add(_badge);
        var copy = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(message.Source) ? "应用消息" : message.Source,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(255, 138, 61)),
        });
        copy.Children.Add(head);
        var isOneLineAlert = message.Source == "微信" && message.Text == "您有一条新消息";
        if (!isOneLineAlert)
        {
            head.Children.Add(new TextBlock
            {
                Text = "  " + message.Time.ToString("HH:mm"),
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(147, 168, 186)),
            });
            copy.Children.Add(new TextBlock
            {
                Text = message.Text,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(242, 246, 250)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                Margin = new Thickness(0, 3, 0, 0),
            });
        }
        else
        {
            _headline.Text = message.Text;
            _headline.FontSize = 13.5;
            _headline.FontWeight = FontWeights.SemiBold;
            _headline.Foreground = new SolidColorBrush(Color.FromRgb(242, 246, 250));
            _headline.TextTrimming = TextTrimming.CharacterEllipsis;
            _headline.TextWrapping = TextWrapping.NoWrap;
            _headline.Margin = new Thickness(0, 1, 0, 0);
            head.Children.Add(_headline);
        }
        Grid.SetColumn(copy, 1);
        grid.Children.Add(copy);
        border.Child = grid;
        return border;
    }

    private void Tick()
    {
        var elapsed = _watch.Elapsed.TotalSeconds;
        double left;
        double opacity = 1;
        if (elapsed < 0.35)
        {
            var progress = elapsed / 0.35;
            var eased = 1 - Math.Pow(1 - progress, 3);
            left = _startX + (_targetX - _startX) * eased;
        }
        else if (elapsed < 5.35)
        {
            left = _targetX;
        }
        else if (elapsed < 6.15)
        {
            var progress = (elapsed - 5.35) / 0.8;
            var eased = progress * progress * (3 - 2 * progress);
            left = _targetX + (_centerX - _targetX) * eased;
            opacity = 1 - progress;
        }
        else
        {
            _timer.Stop();
            Close();
            return;
        }
        Left = left;
        Opacity = opacity;
    }
}
