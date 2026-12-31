using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CardDesk;

public sealed class MessageCenterWindow : Window
{
    private readonly Func<IReadOnlyList<DeskMessage>> _itemsProvider;
    private readonly Action _clearRequested;
    private readonly Action<string>? _messageActivated;
    private readonly Func<string, bool>? _isSourceMuted;
    private readonly Action<string>? _toggleMute;
    private readonly StackPanel _list = new();
    private readonly TextBlock _countLabel = new();

    public MessageCenterWindow(
        Func<IReadOnlyList<DeskMessage>> itemsProvider,
        Action clearRequested,
        Action<string>? messageActivated = null,
        Func<string, bool>? isSourceMuted = null,
        Action<string>? toggleMute = null)
    {
        _itemsProvider = itemsProvider;
        _clearRequested = clearRequested;
        _messageActivated = messageActivated;
        _isSourceMuted = isSourceMuted;
        _toggleMute = toggleMute;
        Title = "消息中心";
        Width = 540;
        Height = 600;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        Content = BuildContent();
        Rebuild();
        Loc.Apply(this);
    }

    public void RefreshLanguage()
    {
        Rebuild();
        Loc.Apply(this);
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
        var panel = new Border
        {
            Background = Brush(11, 19, 28),
            BorderBrush = Brush(48, 68, 86),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(18),
            Margin = new Thickness(8),
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = new Grid { Margin = new Thickness(2, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock { Text = "消息中心", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brush(242, 246, 250) });
        _countLabel.FontSize = 10.5;
        _countLabel.Foreground = Brush(147, 168, 186);
        _countLabel.Margin = new Thickness(0, 4, 0, 0);
        titleStack.Children.Add(_countLabel);
        header.Children.Add(titleStack);
        var close = MakeButton("×", Close, false);
        close.Width = 32;
        close.Height = 30;
        close.Padding = new Thickness(0);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        root.Children.Add(header);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 4, 0),
        };
        scroll.Content = _list;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var clear = MakeButton("清空消息", () =>
        {
            _clearRequested();
            Rebuild();
        }, false);
        clear.Margin = new Thickness(0, 0, 8, 0);
        footer.Children.Add(clear);
        footer.Children.Add(MakeButton("关闭", Close, true));
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        panel.Child = root;
        return panel;
    }

    private void Rebuild()
    {
        _list.Children.Clear();
        var messages = _itemsProvider();
        var mutedCount = messages.Count(message => message.Muted);
        var totalText = Loc.IsEnglish
            ? (messages.Count == 1 ? "1 message" : Loc.F("共 {0} 条消息", messages.Count))
            : Loc.F("共 {0} 条消息", messages.Count);
        var mutedText = mutedCount <= 0
            ? ""
            : Loc.IsEnglish && mutedCount == 1
                ? " (1 arrived muted)"
                : Loc.F("（其中 {0} 条为静音到达）", mutedCount);
        _countLabel.Text = messages.Count == 0 ? Loc.T("暂无消息") : totalText + mutedText;
        if (messages.Count == 0)
        {
            _list.Children.Add(new TextBlock
            {
                Text = "还没有应用消息。点击任意消息可清空该应用提示并打开对应应用。",
                Foreground = Brush(147, 168, 186),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 20, 4, 20),
            });
            Loc.Apply(this);
            return;
        }
        foreach (var message in messages)
        {
            var row = MakeClickableRow(() => OnMessageRowActivated(message));
            row.Background = Brush(18, 30, 42);
            row.BorderBrush = Brush(36, 54, 69);
            row.BorderThickness = new Thickness(1);
            row.CornerRadius = new CornerRadius(12);
            row.Padding = new Thickness(12, 9, 12, 9);
            row.Margin = new Thickness(0, 0, 0, 8);
            var stack = new StackPanel();
            var sourceLabel = string.IsNullOrWhiteSpace(message.Source) ? "应用" : message.Source.Trim();
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var meta = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            meta.Children.Add(new TextBlock { Text = sourceLabel, Foreground = Brush(255, 138, 61), FontWeight = FontWeights.SemiBold, FontSize = 11.5 });
            meta.Children.Add(new TextBlock { Text = "  " + message.Time.ToString("MM-dd HH:mm"), Foreground = Brush(147, 168, 186), FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center });
            if (message.Muted)
            {
                meta.Children.Add(new TextBlock { Text = "  · 静音到达", Foreground = Brush(255, 190, 110), FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center });
            }
            top.Children.Add(meta);
            if (_toggleMute is not null)
            {
                var mutedNow = _isSourceMuted?.Invoke(sourceLabel) ?? false;
                var muteButton = MakeButton(mutedNow ? "取消静音" : "静音", () =>
                {
                    _toggleMute(sourceLabel);
                    Rebuild();
                }, false);
                muteButton.FontSize = 10.5;
                muteButton.Padding = new Thickness(9, 3, 9, 3);
                muteButton.Margin = new Thickness(8, 0, 0, 0);
                muteButton.ToolTip = "静音后该来源只记录到消息中心，不再弹出提示或增加未读数";
                Grid.SetColumn(muteButton, 1);
                top.Children.Add(muteButton);
            }
            stack.Children.Add(top);
            stack.Children.Add(new TextBlock
            {
                Text = message.Text,
                Foreground = Brush(242, 246, 250),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0),
            });
            row.Child = stack;
            _list.Children.Add(row);
        }
        Loc.Apply(this);
    }

    private void OnMessageRowActivated(DeskMessage message)
    {
        var source = string.IsNullOrWhiteSpace(message.Source) ? "应用" : message.Source.Trim();
        _messageActivated?.Invoke(source);
    }

    private Border MakeClickableRow(Action onClick)
    {
        var row = new Border
        {
            Cursor = Cursors.Hand,
            Background = Brush(17, 28, 38),
            BorderBrush = Brush(36, 54, 69),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 8),
        };
        row.MouseLeftButtonUp += (_, _) => onClick();
        row.MouseEnter += (_, _) =>
        {
            row.Background = Brush(25, 40, 54);
            row.BorderBrush = Brush(255, 138, 61);
        };
        row.MouseLeave += (_, _) =>
        {
            row.Background = Brush(17, 28, 38);
            row.BorderBrush = Brush(36, 54, 69);
        };
        return row;
    }

    private static Button MakeButton(string text, Action onClick, bool accent)
    {
        var button = new Button
        {
            Content = text,
            Background = accent ? Brush(255, 138, 61) : Brush(21, 34, 46),
            Foreground = accent ? Brush(27, 18, 11) : Brush(242, 246, 250),
            BorderBrush = accent ? Brush(255, 138, 61) : Brush(36, 54, 69),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 6, 14, 6),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
        };
        button.Click += (_, _) => onClick();
        return button;
    }

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        return UiTheme.Brush(r, g, b);
    }
}
