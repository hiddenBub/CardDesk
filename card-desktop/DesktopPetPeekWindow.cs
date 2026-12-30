using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace CardDesk;

/// <summary>
/// Small topmost, click-through overlay for the pet while it peeks over a
/// hosted app card. It is deliberately a narrow window, never a full-screen
/// surface, and does not take focus or change z-order of hosted applications.
/// </summary>
public sealed class DesktopPetPeekWindow : Window, IDisposable
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    private readonly Image _image = new();
    private readonly Border _label;
    private readonly DesktopPetService? _pet;
    private bool _initialized;

    public DesktopPetPeekWindow(DesktopPetService? pet = null)
    {
        _pet = pet;
        Title = "CardDeskPetPeek";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        _image.Stretch = Stretch.Uniform;
        _label = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(215, 15, 25, 35)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 2, 7, 3),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
        };
        Content = new Grid
        {
            IsHitTestVisible = false,
            Children = { _image, _label },
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !_initialized) InitializeOverlay();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        InitializeOverlay();
    }

    private void InitializeOverlay()
    {
        if (_initialized) return;
        _initialized = true;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var style = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, style | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public void ShowPeek(PetPlacementInfo info, string state, bool walking)
    {
        _image.Source = null;
        var custom = _pet?.PeekImage(info.Side);
        var w = Math.Max(64, info.Rect.Width);
        var h = custom is not null ? w : Math.Max(70, info.Rect.Height) + 20;
        Width = w;
        Height = h;
        Left = info.Rect.Left;
        Top = custom is not null ? info.Rect.Top : info.Rect.Top - 20;
        _label.Visibility = Visibility.Collapsed;
        _label.Child = new TextBlock
        {
            Text = info.Side switch
            {
                PetPeekSide.Left => "左偷看",
                PetPeekSide.Right => "右偷看",
                PetPeekSide.Top => "顶部偷看",
                _ => "底部偷看",
            },
            Foreground = new SolidColorBrush(Color.FromRgb(242, 246, 250)),
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
        };
        if (!_initialized) Show();
        else if (!IsVisible) Show();
        _image.Source = custom ?? _pet?.FrameImage(walking ? "walk" : state, out _);
        if (_image.Source is null)
        {
            _image.Source = _pet?.Icon;
        }
        _image.Width = w;
        _image.Height = h - 20;
        _image.VerticalAlignment = VerticalAlignment.Top;
        _image.HorizontalAlignment = HorizontalAlignment.Center;
    }

    public void HidePeek()
    {
        if (IsVisible) Hide();
    }

    public void Dispose()
    {
        try { Close(); } catch { }
    }
}
