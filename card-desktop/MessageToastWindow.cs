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

    public bool IsPersistent { get; private set; }
    public bool IsVoiceAlert { get; private set; }
    private ImageSource? _appIcon;

    public MessageToastWindow(DeskMessage message, ImageSource? appIcon = null, bool persistent = false, bool voiceAlert = false)
    {
        IsPersistent = persistent;
        IsVoiceAlert = voiceAlert;
        _appIcon = appIcon;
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
        Left = persistent ? _targetX : _startX;
        Top = DeskGeometry.TopBarHeight + 10;
        Opacity = persistent ? 1 : 0;
        Content = BuildContent(message, appIcon);
        Loc.Apply(this);
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            if (IsPersistent)
            {
                Left = _targetX;
                Opacity = 1;
            }
            _watch.Start();
            _timer.Start();
        };
    }

    /// <summary>Shows or refreshes the short one-line WeChat "new message" audio alert.</summary>
    public void RefreshWeChatAlert(ImageSource? appIcon)
    {
        if (IsPersistent) return;
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = "微信",
            Text = "您有一条新消息",
        };
        Content = BuildContent(message, appIcon);
        Loc.Apply(this);
        IsVoiceAlert = false;
        _watch.Restart();
        Opacity = 1;
        Left = _targetX;
        Top = DeskGeometry.TopBarHeight + 10;
        Topmost = true;
        Visibility = Visibility.Visible;
        UpdateLayout();
    }

    public void RefreshLanguage()
    {
        if (IsPersistent)
        {
            var message = new DeskMessage
            {
                Time = DateTime.Now,
                Source = "微信",
                Text = "微信语音提示",
            };
            Content = BuildContent(message, _appIcon);
        }
        Loc.Apply(this);
    }

    /// <summary>
    /// Converts this toast in place into the persistent WeChat voice-call alert.
    /// It stays visible (no 5.35-second timeout) until the caller closes it.
    /// </summary>
    public void ShowVoiceAlert(ImageSource? appIcon)
    {
        IsPersistent = true;
        IsVoiceAlert = true;
        _appIcon = appIcon;
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = "微信",
            Text = "微信语音提示",
        };
        Content = BuildContent(message, appIcon);
        Loc.Apply(this);
        _watch.Restart();
        Left = _targetX;
        Top = DeskGeometry.TopBarHeight + 10;
        Topmost = true;
        Opacity = 1;
        if (!IsVisible) Show();
        Visibility = Visibility.Visible;
        UpdateLayout();
        _timer.Start();
    }

    private UIElement BuildContent(DeskMessage message, ImageSource? appIcon)
    {
        var border = new Border
        {
            Background = UiTheme.Brush(14, 23, 32, 246),
            BorderBrush = UiTheme.Brush(255, 138, 61),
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
        _badge.Background = UiTheme.Brush(255, 138, 61, 42);
        _badge.BorderBrush = UiTheme.Brush(255, 138, 61, 95);
        _badge.BorderThickness = new Thickness(1);
        _badge.VerticalAlignment = VerticalAlignment.Center;
        _badge.Child = appIcon is null
            ? new TextBlock
            {
                Text = "!",
                Foreground = UiTheme.Brush(255, 138, 61),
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
            Text = string.IsNullOrWhiteSpace(message.Source) ? Loc.T("应用消息") : Loc.T(message.Source),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Brush(255, 138, 61),
        });
        copy.Children.Add(head);
        var isOneLineAlert = message.Source == "微信"
            && (message.Text == "您有一条新消息" || message.Text == "微信语音提示");
        if (!isOneLineAlert)
        {
            head.Children.Add(new TextBlock
            {
                Text = "  " + message.Time.ToString("HH:mm"),
                FontSize = 10.5,
                Foreground = UiTheme.Brush(147, 168, 186),
            });
            copy.Children.Add(new TextBlock
            {
                Text = Loc.T(message.Text),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.Brush(242, 246, 250),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                Margin = new Thickness(0, 3, 0, 0),
            });
        }
        else
        {
            _headline.Text = message.Text == "微信语音提示" ? Loc.T("语音提示") : Loc.T(message.Text);
            _headline.FontSize = 13.5;
            _headline.FontWeight = FontWeights.SemiBold;
            _headline.Foreground = UiTheme.Brush(242, 246, 250);
            _headline.TextTrimming = TextTrimming.CharacterEllipsis;
            _headline.TextWrapping = TextWrapping.NoWrap;
            _headline.Margin = new Thickness(8, 1, 0, 0);
            head.Children.Add(_headline);
        }
        Grid.SetColumn(copy, 1);
        grid.Children.Add(copy);
        border.Child = grid;
        return border;
    }

    private void Tick()
    {
        if (IsPersistent)
        {
            Left = _targetX;
            Opacity = 1;
            return;
        }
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
