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
    private int _lastPeekSide = -1;
    private string _lastPeekState = "";
    private bool _lastPeekWalking;
    private int _lastPeekFrame = -1;
    private double _lastPeekLeft = double.NaN;
    private double _lastPeekTop = double.NaN;
    private double _lastPeekWidth = double.NaN;
    private double _lastPeekHeight = double.NaN;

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
            Background = UiTheme.Brush(15, 25, 35, 215),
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
        var custom = _pet?.PeekImage(info.Side);
        var w = Math.Max(64, info.Rect.Width);
        var h = custom is not null ? w : Math.Max(70, info.Rect.Height) + 20;
        var left = info.Rect.Left;
        var top = custom is not null ? info.Rect.Top : info.Rect.Top - 20;
        var sideKey = (int)info.Side;
        var stateText = state ?? "";
        var frameIndex = custom is not null ? -1 : _pet?.FrameIndex ?? -1;
        if (_initialized && IsVisible
            && _lastPeekSide == sideKey && _lastPeekState == stateText && _lastPeekWalking == walking
            && _lastPeekFrame == frameIndex
            && _lastPeekLeft.Equals(left) && _lastPeekTop.Equals(top)
            && _lastPeekWidth.Equals(w) && _lastPeekHeight.Equals(h))
        {
            return;
        }
        var sideChanged = _lastPeekSide != sideKey;
        _lastPeekSide = sideKey;
        _lastPeekState = stateText;
        _lastPeekWalking = walking;
        _lastPeekFrame = frameIndex;
        _lastPeekLeft = left;
        _lastPeekTop = top;
        _lastPeekWidth = w;
        _lastPeekHeight = h;
        if (!_initialized || !IsVisible) Show();
        if (sideChanged)
        {
            _label.Child = new TextBlock
            {
                Text = info.Side switch
                {
                    PetPeekSide.Left => Loc.T("左偷看"),
                    PetPeekSide.Right => Loc.T("右偷看"),
                    PetPeekSide.Top => Loc.T("顶部偷看"),
                    _ => Loc.T("底部偷看"),
                },
                Foreground = UiTheme.Brush(242, 246, 250),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
            };
        }
        _label.Visibility = Visibility.Collapsed;
        if (Math.Abs(Width - w) > 0.01) Width = w;
        if (Math.Abs(Height - h) > 0.01) Height = h;
        if (Math.Abs(Left - left) > 0.01) Left = left;
        if (Math.Abs(Top - top) > 0.01) Top = top;
        var source = custom ?? _pet?.FrameImage(walking ? "walk" : stateText, out _) ?? _pet?.Icon;
        if (!ReferenceEquals(_image.Source, source))
        {
            _image.Source = source;
        }
        if (Math.Abs(_image.Width - w) > 0.01) _image.Width = w;
        if (Math.Abs(_image.Height - (h - 20)) > 0.01) _image.Height = h - 20;
        _image.VerticalAlignment = VerticalAlignment.Top;
        _image.HorizontalAlignment = HorizontalAlignment.Center;
    }

    public void HidePeek()
    {
        if (IsVisible) Hide();
    }

    public void RefreshLanguage()
    {
        if (_label.Child is TextBlock text)
        {
            text.Text = Loc.T(text.Text);
        }
        Loc.Apply(this);
    }

    public void Dispose()
    {
        try { Close(); } catch { }
    }
}
