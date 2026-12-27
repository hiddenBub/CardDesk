using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CardDesk;

public sealed class DetailTopShieldWindow : Window
{
    public Action? Clicked { get; set; }

    public DetailTopShieldWindow()
    {
        Title = "CardDeskDetailTopShield";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = DeskGeometry.TopBarHeight;
        Left = 0;
        Top = 0;
        Background = new SolidColorBrush(Color.FromRgb(11, 20, 29));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var grid = new Grid { Background = Background };
        grid.Children.Add(new TextBlock
        {
            Text = "点击返回主页",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(147, 168, 186)),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 24, 0),
        });
        Content = grid;
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            Clicked?.Invoke();
            e.Handled = true;
        };
    }
}
