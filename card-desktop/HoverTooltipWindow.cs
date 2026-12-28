using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace CardDesk;

public sealed class HoverTooltipWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    private readonly TextBlock _text = new();

    public HoverTooltipWindow()
    {
        Title = "CardDeskTooltip";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        _text.FontFamily = new FontFamily("Microsoft YaHei UI");
        _text.FontSize = 12;
        _text.Foreground = new SolidColorBrush(Color.FromRgb(242, 246, 250));
        _text.TextWrapping = TextWrapping.NoWrap;
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(246, 10, 18, 26)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(48, 68, 86)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(11, 7, 11, 8),
            Child = _text,
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var style = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, style | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public void ShowText(string text, Point anchor)
    {
        _text.Text = text;
        Opacity = 0;
        if (!IsVisible)
        {
            Show();
        }
        UpdateLayout();
        var width = ActualWidth;
        var height = ActualHeight;
        var screenWidth = SystemParameters.PrimaryScreenWidth;
        var screenHeight = SystemParameters.PrimaryScreenHeight;
        var left = anchor.X + 14;
        var top = anchor.Y + 20;
        if (left + width > screenWidth - 8)
        {
            left = screenWidth - width - 8;
        }
        if (left < 8)
        {
            left = 8;
        }
        if (top + height > screenHeight - 8)
        {
            top = anchor.Y - height - 10;
        }
        if (top < 8)
        {
            top = 8;
        }
        Left = left;
        Top = top;
        Opacity = 1;
    }

    public void HideTooltip()
    {
        if (IsVisible)
        {
            Hide();
        }
    }
}
