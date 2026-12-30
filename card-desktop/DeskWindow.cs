using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CardDesk;

public sealed class DeskWindow : Window
{
    private const int HotkeyIdBase = 200;

    private readonly DeskView _view;
    private readonly DeskController _controller;
    private readonly Dictionary<int, string> _activeHotkeys = new();
    private IntPtr _handle;
    private HwndSource? _source;

    public DeskWindow(DeskView view, DeskController controller)
    {
        _view = view;
        _controller = controller;
        _controller.HotkeysChanged += OnHotkeysChanged;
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
        _controller.HotkeysChanged -= OnHotkeysChanged;
        UnregisterHotKeys();
        _controller.Dispose();
        Application.Current?.Shutdown();
    }

    private void UnregisterHotKeys()
    {
        if (_handle == IntPtr.Zero)
        {
            _activeHotkeys.Clear();
            return;
        }
        foreach (var id in _activeHotkeys.Keys.ToList())
        {
            Native.UnregisterHotKey(_handle, id);
        }
        _activeHotkeys.Clear();
    }

    private void OnHotkeysChanged()
    {
        Dispatcher.BeginInvoke(new Action(RegisterHotKeys));
    }

    private void RegisterHotKeys()
    {
        if (_handle == IntPtr.Zero) return;
        UnregisterHotKeys();
        var map = _controller.HotkeySettings;
        var registered = new List<string>();
        var failures = new List<string>();
        for (var i = 0; i < HotkeyCatalog.All.Length; i++)
        {
            var action = HotkeyCatalog.All[i];
            var raw = map is not null && map.TryGetValue(action.Id, out var configured)
                ? configured
                : action.DefaultGesture;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (!HotkeyGesture.TryParse(raw, out var gesture, out var error) || gesture is null)
            {
                failures.Add(action.Id + "='" + raw + "' invalid:" + error);
                continue;
            }
            var id = HotkeyIdBase + i;
            if (Native.RegisterHotKey(_handle, id, gesture.Modifiers | HotkeyGesture.ModNoRepeat, gesture.VirtualKey))
            {
                _activeHotkeys[id] = action.Id;
                registered.Add(action.Id + "=" + gesture.Canonical);
            }
            else
            {
                failures.Add(action.Id + "=" + gesture.Canonical + " unavailable");
            }
        }
        AppLog.Write("Hotkeys: registered [" + string.Join(", ", registered) + "]");
        if (failures.Count > 0)
        {
            AppLog.Warn("Hotkeys: failed [" + string.Join(", ", failures) + "]");
        }
    }

    private void DispatchHotkey(string actionId)
    {
        switch (actionId)
        {
            case "mode:default":
                _controller.RequestMode("default");
                break;
            case "mode:programming":
                _controller.RequestMode("programming");
                break;
            case "mode:copywriting":
                _controller.RequestMode("copywriting");
                break;
            case "card:prev":
                _controller.RequestStepCard(-1);
                break;
            case "card:next":
                _controller.RequestStepCard(1);
                break;
            case "page:prev":
                _controller.RequestStepPage(-1);
                break;
            case "page:next":
                _controller.RequestStepPage(1);
                break;
            case "switchapp":
                _controller.RequestSwitchApp();
                break;
            case "reset":
                _controller.RequestReset();
                break;
            case "settings":
                _controller.RequestOpenSettings();
                break;
            case "exit":
                _controller.RequestExit();
                break;
        }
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
            if (!_controller.HotkeysSuppressed
                && _activeHotkeys.TryGetValue(wParam.ToInt32(), out var actionId))
            {
                DispatchHotkey(actionId);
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
