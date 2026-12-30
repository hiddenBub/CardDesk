using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CardDesk;

public sealed class DeskWindow : Window
{
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_1 = 0x31;
    private const uint VK_2 = 0x32;
    private const uint VK_3 = 0x33;
    private const uint VK_R = 0x52;
    private const uint VK_F = 0x46;
    private const uint VK_S = 0x53;
    private const uint VK_Q = 0x51;
    private const int HotkeyDefault = 101;
    private const int HotkeyProgramming = 102;
    private const int HotkeyCopywriting = 103;
    private const int HotkeyReset = 104;
    private const int HotkeyAspect = 105;
    private const int HotkeySettings = 106;
    private const int HotkeyExit = 107;

    private readonly DeskView _view;
    private readonly DeskController _controller;
    private IntPtr _handle;
    private HwndSource? _source;

    public DeskWindow(DeskView view, DeskController controller)
    {
        _view = view;
        _controller = controller;
        Title = "车机桌面";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        // The shell covers the full primary screen and paints its own opaque
        // background. Keeping it non-layered avoids a WPF/DWM issue where a
        // layered backdrop can present black after a topmost dialog closes.
        AllowsTransparency = false;
        Background = new SolidColorBrush(Color.FromRgb(6, 11, 17));
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        Content = view;
        Loaded += OnLoaded;
        SizeChanged += (_, _) => _controller.RepositionAll();
        Closing += OnClosing;
        Closed += OnClosed;
        _controller.ExitCompleted += () => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsVisible)
            {
                Close();
            }
        }));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        AppLog.Write("DeskWindow: OnSourceInitialized");
        _handle = new WindowInteropHelper(this).Handle;
        _controller.AttachHandle(_handle);
        var exStyle = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE).ToInt64();
        exStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
        exStyle &= ~(Native.WS_EX_APPWINDOW | Native.WS_EX_LAYERED);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, new IntPtr(exStyle));
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WndProc);
        RegisterHotKeys();
    }

    private void ApplyDesktopZOrder()
    {
        if (_handle == IntPtr.Zero)
        {
            return;
        }
        var progman = Native.FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            Native.SetWindowLongPtr(_handle, Native.GWLP_HWNDPARENT, progman);
        }
        Native.SetWindowPos(
            _handle,
            Native.HWND_BOTTOM,
            0,
            0,
            0,
            0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AppLog.Write("DeskWindow: Loaded");
        ApplyDesktopZOrder();
        _controller.Start(new WindowInteropHelper(this).Handle);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            ApplyDesktopZOrder();
            _controller.RepositionAll();
        }));
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_controller.IsExiting)
        {
            e.Cancel = true;
            _controller.RequestExit();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        AppLog.Write("DeskWindow: Closed");
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
        foreach (var id in HotkeyIds())
        {
            Native.UnregisterHotKey(_handle, id);
        }
        _controller.Dispose();
        Application.Current?.Shutdown();
    }

    private void RegisterHotKeys()
    {
        var modifiers = MOD_CONTROL | MOD_ALT | MOD_NOREPEAT;
        Native.RegisterHotKey(_handle, HotkeyDefault, modifiers, VK_1);
        Native.RegisterHotKey(_handle, HotkeyProgramming, modifiers, VK_2);
        Native.RegisterHotKey(_handle, HotkeyCopywriting, modifiers, VK_3);
        Native.RegisterHotKey(_handle, HotkeyReset, modifiers, VK_R);
        Native.RegisterHotKey(_handle, HotkeyAspect, modifiers, VK_F);
        Native.RegisterHotKey(_handle, HotkeySettings, modifiers, VK_S);
        Native.RegisterHotKey(_handle, HotkeyExit, modifiers, VK_Q);
    }

    private static int[] HotkeyIds()
    {
        return new[]
        {
            HotkeyDefault, HotkeyProgramming, HotkeyCopywriting, HotkeyReset,
            HotkeyAspect, HotkeySettings, HotkeyExit,
        };
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x007E) // WM_DISPLAYCHANGE: resolution / monitor topology changed
        {
            Dispatcher.BeginInvoke(new Action(SyncDisplayBounds));
            return IntPtr.Zero;
        }
        if (msg == Native.WM_HOTKEY)
        {
            handled = true;
            switch (wParam.ToInt32())
            {
                case HotkeyDefault:
                    _controller.RequestMode("default");
                    break;
                case HotkeyProgramming:
                    _controller.RequestMode("programming");
                    break;
                case HotkeyCopywriting:
                    _controller.RequestMode("copywriting");
                    break;
                case HotkeyReset:
                    _controller.RequestReset();
                    break;
                case HotkeyAspect:
                    _controller.RequestSwitchApp();
                    break;
                case HotkeySettings:
                    _controller.RequestOpenSettings();
                    break;
                case HotkeyExit:
                    _controller.RequestExit();
                    break;
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Re-fits the shell window to the primary display after a resolution,
    /// scaling or monitor-topology change, then lets the controller re-layout
    /// the cards and managed windows.
    /// </summary>
    private void SyncDisplayBounds()
    {
        try
        {
            var width = SystemParameters.PrimaryScreenWidth;
            var height = SystemParameters.PrimaryScreenHeight;
            if (width > 0 && height > 0)
            {
                if (Math.Abs(Width - width) > 0.5) Width = width;
                if (Math.Abs(Height - height) > 0.5) Height = height;
                if (Math.Abs(Left) > 0.5) Left = 0;
                if (Math.Abs(Top) > 0.5) Top = 0;
            }
            _controller.OnDisplayChanged();
        }
        catch (Exception error)
        {
            AppLog.Warn("Display: resize after display change failed " + error.Message);
        }
    }
}
