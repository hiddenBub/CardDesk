using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace CardDesk;

public sealed class TrayFlyoutWindow : Window
{
    private static readonly SolidColorBrush PanelBrush = UiTheme.Brush(11, 20, 29);
    private static readonly SolidColorBrush SurfaceBrush = UiTheme.Brush(17, 27, 36);
    private static readonly SolidColorBrush SurfaceAltBrush = UiTheme.Brush(21, 34, 46);
    private static readonly SolidColorBrush StrokeBrush = UiTheme.Brush(42, 61, 77);
    private static readonly SolidColorBrush TextPrimary = UiTheme.Brush(242, 246, 250);
    private static readonly SolidColorBrush TextSecondary = UiTheme.Brush(147, 168, 186);
    private static readonly SolidColorBrush Accent = UiTheme.Brush(255, 138, 61);
    private static readonly SolidColorBrush DarkInk = UiTheme.RawBrush(27, 18, 11);

    private readonly Func<IReadOnlyList<TrayItem>> _itemsProvider;
    private readonly Action<string> _invoke;
    private readonly Action<string> _togglePin;
    private readonly Action _exit;
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll = new();
    private DateTime _activatedAt = DateTime.MinValue;
    private bool _closing;
    public void RefreshLanguage()
    {
        Rebuild();
        Loc.Apply(this);
    }

    public TrayFlyoutWindow(
        Func<IReadOnlyList<TrayItem>> itemsProvider,
        Action<string> invokeItem,
        Action<string> togglePin,
        Action exitRequested)
    {
        _itemsProvider = itemsProvider;
        _invoke = invokeItem;
        _togglePin = togglePin;
        _exit = exitRequested;

        Title = "系统托盘";
        Width = 390;
        Height = 720;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = SystemParameters.PrimaryScreenWidth - Width - 18;
        Top = DeskGeometry.TopBarHeight + 4;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        Content = BuildContent();
        Rebuild();
        Loc.Apply(this);
        Loaded += (_, _) => Loc.Apply(this);
        Closing += (_, _) => _closing = true;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _activatedAt = DateTime.UtcNow;
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (_closing || !IsVisible) return;
        if (_activatedAt != DateTime.MinValue && (DateTime.UtcNow - _activatedAt).TotalMilliseconds > 250)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing && IsVisible) Close();
            }));
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private UIElement BuildContent()
    {
        var border = new Border
        {
            Background = PanelBrush,
            BorderBrush = StrokeBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14),
            Margin = new Thickness(6),
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid { Margin = new Thickness(2, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var copy = new StackPanel();
        copy.Children.Add(new TextBlock
        {
            Text = "系统托盘",
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
        });
        copy.Children.Add(new TextBlock
        {
            Text = "固定后显示在顶部右侧，点击即可打开",
            FontSize = 10.5,
            Foreground = TextSecondary,
            Margin = new Thickness(0, 4, 0, 0),
        });
        header.Children.Add(copy);
        var close = new Button
        {
            Content = "×",
            Style = CreateButtonStyle(row: false),
            Width = 30,
            Height = 28,
            Padding = new Thickness(0),
            Background = SurfaceAltBrush,
            Foreground = TextPrimary,
            BorderBrush = StrokeBrush,
            VerticalAlignment = VerticalAlignment.Top,
        };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _scroll.Padding = new Thickness(0, 0, 4, 0);
        _scroll.Content = _list;
        Grid.SetRow(_scroll, 1);
        root.Children.Add(_scroll);

        var footer = new Button
        {
            Content = "还原桌面并退出",
            Style = CreateButtonStyle(row: false),
            Background = SurfaceAltBrush,
            Foreground = TextPrimary,
            BorderBrush = Accent,
            Height = 38,
            Margin = new Thickness(0, 12, 0, 0),
        };
        footer.Click += (_, _) => _exit();
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        border.Child = root;
        return border;
    }

    private void Rebuild()
    {
        var offset = _scroll.VerticalOffset;
        _list.Children.Clear();
        var items = _itemsProvider();
        if (items.Count == 0)
        {
            _list.Children.Add(new TextBlock
            {
                Text = "未发现系统托盘项",
                Foreground = TextSecondary,
                Margin = new Thickness(8, 16, 8, 16),
            });
            Loc.Apply(this);
            return;
        }
        foreach (var item in items)
        {
            _list.Children.Add(BuildRow(item));
        }
        Loc.Apply(this);
        Dispatcher.BeginInvoke(new Action(() => _scroll.ScrollToVerticalOffset(offset)));
    }

    private UIElement BuildRow(TrayItem item)
    {
        var row = new Border
        {
            Background = SurfaceBrush,
            BorderBrush = StrokeBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(0, 0, 0, 8),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var action = new Button
        {
            Style = CreateButtonStyle(row: true),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = TextPrimary,
            Padding = new Thickness(4),
            Height = 46,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = item.Detail,
        };
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var badge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(40, item.Accent.R, item.Accent.G, item.Accent.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(80, item.Accent.R, item.Accent.G, item.Accent.B)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(item.Title) ? "?" : item.Title.Substring(0, 1),
                Foreground = new SolidColorBrush(item.Accent),
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        content.Children.Add(badge);
        var copy = new StackPanel { Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        copy.Children.Add(new TextBlock
        {
            Text = item.Detail,
            FontSize = 10,
            Foreground = TextSecondary,
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(copy, 1);
        content.Children.Add(copy);
        action.Content = content;
        action.Click += (_, _) =>
        {
            Close();
            _invoke(item.Id);
        };
        grid.Children.Add(action);

        var pin = new Button
        {
            Content = item.Pinned ? "已固定" : "固定",
            Style = CreateButtonStyle(row: false),
            Width = 64,
            Height = 30,
            Padding = new Thickness(0),
            FontSize = 11,
            Background = item.Pinned ? Accent : SurfaceAltBrush,
            Foreground = item.Pinned ? DarkInk : TextPrimary,
            BorderBrush = item.Pinned ? Accent : StrokeBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        pin.Click += (_, _) =>
        {
            _togglePin(item.Id);
            Rebuild();
        };
        Grid.SetColumn(pin, 1);
        grid.Children.Add(pin);
        row.Child = grid;
        return row;
    }

    private static Style CreateButtonStyle(bool row)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, row ? HorizontalAlignment.Stretch : HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };

        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.TemplateProperty, template));
        style.Setters.Add(new Setter(Button.FontFamilyProperty, new FontFamily("Microsoft YaHei UI")));
        style.Setters.Add(new Setter(Button.FontSizeProperty, 12.0));
        style.Setters.Add(new Setter(Button.FontWeightProperty, FontWeights.SemiBold));
        style.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86));
        style.Triggers.Add(hover);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.7));
        style.Triggers.Add(pressed);
        return style;
    }

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        return UiTheme.Brush(r, g, b);
    }
}
