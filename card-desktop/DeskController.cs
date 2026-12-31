using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;

public sealed class DeskController : IDisposable
{
    private readonly DeskView _view;
    private readonly WindowManager _windows = new();
    private readonly DshMetricsService _dsh = new();
    private readonly DesktopPetService _desktopPet = new();
    private DesktopPetPeekWindow? _petPeekWindow;
    private DispatcherTimer? _petTimer;
    private bool _petWalkInProgress;
    private DateTime _petWalkStartedUtc;
    private DateTime _petWalkEndUtc;
    private int _petLastPlacementSignature;
    private int _petIndexCache = -1;
    private int _petPreviousColumn = -1;
    private bool _petPreviousWasSelected;
    private string _petLastStatus = "";
    private string _petLastLoggedState = "";
    private readonly CpuSampler _cpu = new();
    private readonly TrayService _trayService = new();
    private readonly DispatcherTimer _timer;
    private readonly List<ManagedWindow> _managed = new();
    private readonly HashSet<IntPtr> _backgroundMinimized = new();
    private readonly Dictionary<IntPtr, ManagedWindow> _backgroundParked = new();
    private readonly HashSet<IntPtr> _viewHidden = new();
    private readonly List<DeskMessage> _messages = new();
    private readonly Queue<DeskMessage> _messageQueue = new();
    private readonly NotificationMonitorService _notificationService = new();
    private readonly HashSet<string> _seenNotificationKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<NotificationAppKind, int> _notificationCounts = new();
    private readonly AudioActivityMonitor _audioMonitor = new();
    private readonly WeChatAudioDetector _wechatAudioDetector = new();
    private readonly WeChatAudioCaptureService _wechatAudioCapture = new();
    private string _lastWeChatAnalysisMode = "";
    private bool _wechatVoiceAlertActive;
    private readonly Dictionary<NotificationAppKind, int> _audioAlertCounts = new();
    private readonly Dictionary<NotificationAppKind, DateTime> _audioLastAlertUtc = new();
    private DateTime _nextAudioPollUtc = DateTime.MinValue;
    private string _lastAudioWatchedSignature = "";
    private bool _lastAudioPollState;
    private int _lastAudioErrorCount;
    private bool _notificationBaselineReady;
    private string _lastNotificationStatus = "";
    private readonly Dictionary<IntPtr, string> _lastWindowTitles = new();
    private readonly List<string> _recentAppKeys = new();
    private IntPtr _preferredInstanceHandle;
    private string _preferredInstanceKey = "";
    private int _preferredInstanceSlot = -1;
    private const int LaunchAllSlots = -2;
    private const int LaunchNoSlots = -1;
    private string? _removingRecentKey;
    private RecentAppDeleteDialog? _recentDeleteDialog;
    private string _lastRecentSignature = "";
    private int _lastRecentInputHash;
    private DateTime _lastRecentComputeUtc = DateTime.MinValue;
    private DateTime _lastRecentPeriodicUtc = DateTime.MinValue;
    private const int RecentRemovalTimeoutMs = 8000;
    private const int SharedHostCloseGraceMs = 6000;
    private readonly System.Windows.Forms.NotifyIcon _tray;
    private DeskSettings _settings;
    private readonly DeskState _state;
    private IntPtr _backdropHandle;
    private bool _detailChromeActive;
    private IntPtr _taskbarHandle;
    private bool _taskbarHidden;
    private SettingsWindow? _settingsWindow;
    private AppPickerWindow? _appPicker;
    private int _pickerSourceSlot = -1;
    private int _pickerHighlightedSlot = -1;
    private bool _pickerIsAdd;
    private TrayFlyoutWindow? _trayFlyout;
    private List<TrayItem> _trayItems = new();
    private DshSnapshot _dshSnapshot = new();
    private string _batteryText = "—";
    private string _cpuText = "—";
    private string _memoryText = "—";
    private string _networkText = "—";
    private bool _networkOnlineCache = true;
    private DateTime _lastNetworkCheckUtc = DateTime.MinValue;
    private int _batteryPercent = -1;
    private bool _batteryOnline = true;
    private bool _started;
    private bool _modeSwitching;
    private bool _exiting;
    private bool _disposed;
    private bool _loggedFirstReposition;
    private string _lastTopSignature = "";
    private string _lastTraySignature = "";
    private string _lastPinnedSignature = "";
    private DateTime _bottomStatusUntil = DateTime.MinValue;
    private DateTime _lastTrayScanUtc = DateTime.MinValue;
    private int _selectedCardIndex;
    private string _viewMode = "desktop";
    private MessageToastWindow? _messageToastWindow;
    private MessageCenterWindow? _messageCenterWindow;
    private AppCatalogWindow? _appCatalogWindow;
    private DetailTopShieldWindow? _detailTopShield;
    private CardCornerMaskWindow? _cornerMask;
    private readonly CardDesk.EdgeGestures.EmbeddedEdgeGestureService _edgeGestures;
    private EdgeGestureHudWindow? _edgeGestureHud;
    private ManagedKeyboardGuard? _keyboardGuard;
    private ManagedMouseGuard? _mouseGuard;
    private DispatcherTimer? _windowGuardTimer;
    private DispatcherTimer? _commandTimer;
    private IntPtr _lastMouseClickHwnd;
    private long _lastMouseClickTime;
    private int _lastMouseClickX;
    private int _lastMouseClickY;
    private readonly Dictionary<IntPtr, int> _fullscreenExitAttempts = new();
    private readonly Dictionary<IntPtr, DateTime> _fullscreenExitLastAttempt = new();
    private DispatcherTimer? _repositionRetryTimer;
    private int _unreadMessages;
    private DateTime _lastTitleMonitorUtc = DateTime.MinValue;
    private DateTime _selectionOverrideUntilUtc = DateTime.MinValue;
    private IntPtr _selectionOverrideForeground;
    private IntPtr _lastForegroundAppProbe;
    private bool _lastForegroundAppProbeValid;
    private IntPtr _startupForeground;
    private int _pageSlidePendingDirection;
    private bool _pageSlideScheduled;
    private DispatcherTimer? _pageSlideTimer;
    private readonly Stopwatch _pageSlideClock = new();
    private double _pageSlideOffset;
    private int _pageSlideDirection;
    private const double PageSlideDistanceDip = 30;
    private const double PageSlideDurationMs = 190;
    private DateTime _nextCycleAtUtc = DateTime.MinValue;
    private int _cycleIndex;
    private readonly Dictionary<Guid, int> _launchedRootProcesses = new();
    private readonly Dictionary<string, List<IntPtr>> _launchCandidates = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<IntPtr> _launchSnapshots = new();
    private static string CommandFile => AppPaths.CommandFile;

    public event Action? ExitCompleted;
    public bool IsExiting => _exiting;

    public DeskController(DeskView view)
    {
        _view = view;
        _view.PetDrawRequested += DrawDesktopPet;
        _view.PetPokeRequested += OnPetPokeRequested;
        _desktopPet.Changed += () =>
        {
            if (!_exiting)
            {
                if (!string.Equals(_petLastLoggedState, _desktopPet.ActiveState, StringComparison.Ordinal))
                {
                    _petLastLoggedState = _desktopPet.ActiveState;
                    AppLog.Write("DesktopPet: state=" + _desktopPet.ActiveState + " source=" + _desktopPet.SourceLabel);
                }
                else
                {
                    AppLog.Debug("DesktopPet: frame=" + _desktopPet.FrameIndex);
                }
            }
            RefreshPetVisual(force: true);
        };
        _edgeGestures = new CardDesk.EdgeGestures.EmbeddedEdgeGestureService(action =>
            _view.Dispatcher.BeginInvoke(action));
        _edgeGestures.HudFeedbackRequested += feedback =>
        {
            _edgeGestureHud ??= new EdgeGestureHudWindow();
            _edgeGestureHud.ShowFeedback(feedback);
        };
        _settings = SettingsStore.Load();
        _settings.Normalize();
        ApplyExcludedProcesses();
        SyncScenarioModes();
        _petIndexCache = -1;
        _state = new DeskState
        {
            CurrentMode = _settings.CurrentMode,
            ModeLabel = GetModeLabel(_settings.CurrentMode),
            CurrentLayout = _settings.Layout,
            SelectedCardIndex = 0,
            Now = DateTime.Now,
            CycleModeEnabled = _settings.CycleModeEnabled,
            CycleIntervalMinutes = _settings.CycleIntervalMinutes,
        };
        _view.State = _state;
        LoadMessageHistory();
        InitializeDesktopPet();
        _windows.TrackHiddenBackground(_backgroundMinimized);
        UpdateVisibleLayout(applyVisibility: false);
        _view.SetWallpaper(_settings.WallpaperPath);
        HookViewEvents();
        _tray = CreateTray();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => OnTick();
        _commandTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(350),
        };
        _commandTimer.Tick += (_, _) =>
        {
            if (!_exiting && (_settingsWindow is not null || _appPicker is not null || _appCatalogWindow is not null || _messageCenterWindow is not null))
            {
        ProcessCommandFile();
            }
        };
        _commandTimer.Start();
        UpdateMetrics();
        RefreshTrayItems(force: true);
        BuildSlots();
    }

    public void AttachHandle(IntPtr backdropHandle)
    {
        _backdropHandle = backdropHandle;
    }

    public void Start(IntPtr backdropHandle)
    {
        if (_started)
        {
            return;
        }
        _backdropHandle = backdropHandle;
        _started = true;
        // Do not reinterpret whichever window happened to be active before launch
        // as a user-initiated switch. Keep the saved card/page configuration until
        // the foreground actually changes after startup.
        _startupForeground = Native.GetForegroundWindow();
        _lastForegroundAppProbe = _startupForeground;
        _lastForegroundAppProbeValid = _startupForeground != IntPtr.Zero;
        AppLog.Write("Controller: Start");
        AppLog.Write("Display: " + DescribeDisplay());
        AppCatalog.RefreshInstalledTargets();
        NormalizeDuplicateIdentityBindings();
        RefreshTrayItems(force: true);
        HideTaskbar();
        PersistRecoverySnapshotIfDirty(force: true);
        UpdateMetrics();
        RefreshManagedMetadata();
        EnsureLayoutSpans();
        UpdateVisibleLayout(applyVisibility: false);
        _view.SetWallpaper(_settings.WallpaperPath);
        BuildSlots();
        RefreshPetVisual(force: true);
        _view.RefreshShell();
        _timer.Start();
        StartEmbeddedEdgeGestures();
        _keyboardGuard = new ManagedKeyboardGuard
        {
            ShouldBlockForeground = handle => _managed.Any(item => item.Handle == handle),
            PageSelected = page => _view.Dispatcher.BeginInvoke(new Action(() => HandlePageShortcut(page))),
            PageStepRequested = step => _view.Dispatcher.BeginInvoke(new Action(() => HandlePageStepShortcut(step))),
        };
        if (!_keyboardGuard.Install())
        {
            AppLog.Write("Keyboard guard: install failed");
        }
        _mouseGuard = new ManagedMouseGuard { ShouldBlock = ShouldBlockManagedMouse };
        if (!_mouseGuard.Install())
        {
            AppLog.Write("Mouse guard: install failed");
        }
        _windowGuardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _windowGuardTimer.Tick += (_, _) =>
        {
            RenderStats.GuardTickCount++;
            var guardStart = Stopwatch.GetTimestamp();
            try
            {
                EnforceManagedWindowState();
                EnsureBackdropBehindApps();
                UpdateSelectedCardFromForeground();
            }
            finally
            {
                RenderStats.GuardTicks += Stopwatch.GetTimestamp() - guardStart;
            }
        };
        _windowGuardTimer.Start();
        _petTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(120) };
        _petTimer.Tick += (_, _) => RefreshPetVisual();
        _petTimer.Start();
        _ = ApplyConfigurationAsync("正在载入卡片…", "车机桌面已就绪");
    }

    public void RequestMode(string modeId)
    {
        ApplyMode(modeId);
    }

    public void RequestReset()
    {
        ResetGrid();
    }

    public void RequestOpenSettings()
    {
        OpenSettings();
    }

    public void RequestSwitchApp()
    {
        OpenSwitchAppPicker();
    }

    /// <summary>Raised after hotkey settings changed and must be re-registered by the window.</summary>
    public event Action? HotkeysChanged;

    public IReadOnlyDictionary<string, string> HotkeySettings => _settings.Hotkeys;

    /// <summary>Global hotkeys are ignored while modal-style UI is open (also protects key capture in settings).</summary>
    public bool HotkeysSuppressed =>
        _settingsWindow is not null || _appPicker is not null || _appCatalogWindow is not null;

    public void RequestStepCard(int delta)
    {
        StepCard(delta);
    }

    public void RequestStepPage(int delta)
    {
        HandlePageStepShortcut(delta);
    }

    private void StepCard(int delta)
    {
        if (_exiting || _modeSwitching || _settings.Cards.Count == 0) return;
        if (_appPicker is not null || _settingsWindow is not null || _appCatalogWindow is not null
            || _messageCenterWindow is not null || !string.IsNullOrEmpty(_removingRecentKey) || _recentDeleteDialog is not null)
        {
            return;
        }
        if (!string.Equals(_viewMode, "desktop", StringComparison.Ordinal))
        {
            ExitToDesktop(_settings.Layout);
        }
        var count = _settings.Cards.Count;
        var current = Math.Clamp(_selectedCardIndex, 0, count - 1);
        var direction = delta >= 0 ? 1 : -1;
        var target = current;
        for (var steps = 0; steps < count; steps++)
        {
            target = ((target + direction) % count + count) % count;
            var card = _settings.Cards[target];
            if ((card.BoundApps?.Count ?? 0) > 0 || !string.IsNullOrWhiteSpace(card.AppKey)) break;
        }
        if (target == current) return;
        SelectCard(target);
        AppLog.Write($"Hotkey: step-card delta={delta} selected={target}");
    }

    private string FindHotkeyConflict(string actionId, string canonical)
    {
        foreach (var other in HotkeyCatalog.All)
        {
            if (string.Equals(other.Id, actionId, StringComparison.OrdinalIgnoreCase)) continue;
            if (_settings.Hotkeys.TryGetValue(other.Id, out var configured)
                && string.Equals(configured, canonical, StringComparison.OrdinalIgnoreCase))
            {
                return other.Label;
            }
        }
        return "";
    }

    public void RequestExit()
    {
        Exit();
    }

    /// <summary>Called after WM_DISPLAYCHANGE or the displayrefresh diagnostic command.</summary>
    public void OnDisplayChanged()
    {
        if (_exiting) return;
        AppLog.Write("Display: changed " + DescribeDisplay());
        try
        {
            EnsureLayoutSpans();
            UpdateVisibleLayout(applyVisibility: false);
            BuildSlots();
            RepositionAll();
            _view.RefreshShell();
            SetBottomStatus("显示设置已变化，已重新布局卡片", 4000);
        }
        catch (Exception error)
        {
            AppLog.Warn("Display: re-layout failed " + error.Message);
        }
    }

    public void RepositionAll()
    {
        foreach (var item in _managed)
        {
            item.CropTitlebar = _viewMode != "detail"
                && (IsChromiumProcess(item.ProcessName)
                    || item.ClassName.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase)
                    || WindowManager.IsSelfDrawnQtClassName(item.ClassName)
                    || WindowManager.IsApplicationFrameHostClass(item.ClassName)
                    || WindowManager.IsConsoleShellClass(item.ClassName));
        }
        if (_backdropHandle == IntPtr.Zero || _view.ActualWidth < 10 || _view.ActualHeight < 10)
        {
            return;
        }
        if (!Native.GetWindowRect(_backdropHandle, out var backdropRect) || backdropRect.Width <= 0 || backdropRect.Height <= 0)
        {
            return;
        }
        var scaleX = backdropRect.Width / _view.ActualWidth;
        var scaleY = backdropRect.Height / _view.ActualHeight;
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        if (!_loggedFirstReposition && _managed.Count > 0)
        {
            _loggedFirstReposition = true;
            AppLog.Write($"Reposition: view={_view.ActualWidth:0.##}x{_view.ActualHeight:0.##} backdrop={backdropRect.Width}x{backdropRect.Height} scale={scaleX:0.###},{scaleY:0.###} managed={_managed.Count} spans={string.Join("/", _state.ColumnSpans)} card0={columns.FirstOrDefault()}");
        }

        if (_viewMode == "detail")
        {
            var detailManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (detailManaged is not null)
            {
                detailManaged.CropTitlebar = false;
                detailManaged.ClipToCard = false;
                if (Native.IsZoomed(detailManaged.Handle))
                {
                    Native.ShowWindow(detailManaged.Handle, Native.SW_RESTORE);
                    detailManaged.IsMinimized = false;
                }
                _windows.Position(detailManaged, backdropRect);
            }
            _cornerMask?.ClearMasks();
            return;
        }

        if (_viewMode == "focus")
        {
            var focusManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (focusManaged is null || focusManaged.IsMinimized || columns.Length == 0)
            {
                return;
            }
            PositionManaged(focusManaged, DeskGeometry.BodyRect(columns[0], !focusManaged.CustomChrome), backdropRect, scaleX, scaleY);
            UpdateCornerMasks();
            return;
        }

        var indices = _state.VisibleCardIndices ?? Array.Empty<int>();
        var pageOffset = _pageSlideOffset;
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            var cardIndex = indices[columnIndex];
            var managed = _managed.FirstOrDefault(item => item.SlotIndex == cardIndex && _windows.IsAlive(item));
            if (managed is null || managed.IsMinimized)
            {
                continue;
            }
            var body = DeskGeometry.BodyRect(columns[columnIndex], !managed.CustomChrome);
            if (Math.Abs(pageOffset) > 0.001)
            {
                body.Offset(pageOffset, 0);
            }
            PositionManaged(managed, body, backdropRect, scaleX, scaleY);
        }
        UpdateCornerMasks();
    }

    private void PositionManaged(ManagedWindow managed, Rect body, Native.RECT backdropRect, double scaleX, double scaleY)
    {
        if (managed.CustomChrome)
        {
            var cardDip = new Rect(
                body.Left - DeskGeometry.WindowInset,
                body.Top - DeskGeometry.CardHeaderHeight,
                body.Width + DeskGeometry.WindowInset * 2,
                body.Height + DeskGeometry.CardHeaderHeight + DeskGeometry.WindowInset);
            managed.ClipToCard = true;
            var innerRadius = DeskGeometry.CardRadius - DeskGeometry.WindowInset;
            managed.ClipRect = new Native.RECT
            {
                Left = backdropRect.Left + (int)Math.Round(body.Left * scaleX),
                Top = backdropRect.Top + (int)Math.Round(cardDip.Top * scaleY),
                Right = backdropRect.Left + (int)Math.Round(body.Right * scaleX),
                Bottom = backdropRect.Top + (int)Math.Round(body.Bottom * scaleY),
            };
            managed.ClipRadius = (int)Math.Round(innerRadius * scaleX);
        }
        else
        {
            // Native windows (PowerShell, Notepad, etc.) live inside the full card body.
            // Apply the same rounded clipping so switching apps within the card never
            // leaves unclipped corners or a stale mask.
            managed.ClipToCard = true;
            managed.ClipRect = new Native.RECT
            {
                Left = backdropRect.Left + (int)Math.Round(body.Left * scaleX),
                Top = backdropRect.Top + (int)Math.Round(body.Top * scaleY),
                Right = backdropRect.Left + (int)Math.Round(body.Right * scaleX),
                Bottom = backdropRect.Top + (int)Math.Round(body.Bottom * scaleY),
            };
            managed.ClipRadius = (int)Math.Round((DeskGeometry.CardRadius - DeskGeometry.WindowInset) * scaleX);
        }
        if (Native.IsZoomed(managed.Handle))
        {
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
            managed.IsMinimized = false;
        }
        var left = backdropRect.Left + (int)Math.Round(body.Left * scaleX);
        var top = backdropRect.Top + (int)Math.Round(body.Top * scaleY);
        var target = new Native.RECT
        {
            Left = left,
            Top = top,
            Right = left + (int)Math.Round(body.Width * scaleX),
            Bottom = top + (int)Math.Round(body.Height * scaleY),
        };
        _windows.Position(managed, target);
        Native.RECT actual;
        var hasActual = managed.CustomChrome && managed.FitClientToTarget
            ? _windows.TryGetClientScreenRect(managed.Handle, out actual)
            : Native.GetWindowRect(managed.Handle, out actual);
        var actualTop = actual.Top;
        if (managed.CropTitlebar)
        {
            var dpi = Native.GetDpiForWindow(managed.Handle);
            var scale = dpi > 0 ? dpi / 96.0 : 1.0;
            actualTop += (int)Math.Round(managed.CropTitlebarDip * scale);
        }
        if (hasActual && !managed.IsSizeConstrained
            && (Math.Abs(actual.Left - target.Left) > 3
                || Math.Abs(actualTop - target.Top) > 3
                || Math.Abs(actual.Right - target.Right) > 3
                || Math.Abs(actual.Bottom - target.Bottom) > 3))
        {
            // Only a window that actually covers the monitor is a native
            // fullscreen takeover. A small/transient geometry mismatch (Electron
            // client insets, initial resize, DWM rounding) must be corrected by
            // repositioning, never by sending F11 which toggles the app's own
            // fullscreen mode and can hide/minimize it.
            Native.GetWindowRect(managed.Handle, out var windowRect);
            var coversMonitor = windowRect.Left <= backdropRect.Left + 4
                && windowRect.Top <= backdropRect.Top + 4
                && windowRect.Right >= backdropRect.Right - 4
                && windowRect.Bottom >= backdropRect.Bottom - 4;
            if (!coversMonitor)
            {
                EnsureRepositionRetryTimer();
            }
            else
            {
                var now = DateTime.UtcNow;
                var lastAttempt = _fullscreenExitLastAttempt.TryGetValue(managed.Handle, out var last) ? last : DateTime.MinValue;
                if ((!_fullscreenExitAttempts.TryGetValue(managed.Handle, out var attempts) || attempts < 2)
                    && (now - lastAttempt).TotalMilliseconds > 1500)
                {
                    _fullscreenExitAttempts[managed.Handle] = attempts + 1;
                    _fullscreenExitLastAttempt[managed.Handle] = now;
                    Native.PostMessage(managed.Handle, 0x0100, (IntPtr)0x7A, IntPtr.Zero);
                    Native.PostMessage(managed.Handle, 0x0101, (IntPtr)0x7A, IntPtr.Zero);
                    AppLog.Write($"Native fullscreen detected -> F11 exit requested hwnd=0x{managed.Handle.ToInt64():X}");
                    EnsureRepositionRetryTimer();
                }
            }
        }
        else
        {
            _fullscreenExitAttempts.Remove(managed.Handle);
            _fullscreenExitLastAttempt.Remove(managed.Handle);
        }
    }

    private void UpdateCornerMasks()
    {
        _cornerMask ??= new CardCornerMaskWindow();
        if (_viewMode == "detail" || _backdropHandle == IntPtr.Zero
            || !Native.GetWindowRect(_backdropHandle, out var backdrop)
            || backdrop.Width <= 0 || backdrop.Height <= 0)
        {
            _cornerMask.ClearMasks();
            return;
        }
        var scaleY = backdrop.Height / _view.ActualHeight;
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        var indices = _state.VisibleCardIndices ?? Array.Empty<int>();
        var masks = new List<(Rect Card, double ContentBottom)>();
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            var managed = _managed.FirstOrDefault(item => item.SlotIndex == indices[columnIndex] && _windows.IsAlive(item));
            if (managed is null || managed.IsMinimized)
            {
                continue;
            }
            var hasClient = managed.CustomChrome && managed.FitClientToTarget
                ? _windows.TryGetClientScreenRect(managed.Handle, out var client)
                : Native.GetWindowRect(managed.Handle, out client);
            if (!hasClient)
            {
                continue;
            }
            var contentBottom = (client.Bottom - backdrop.Top) / scaleY;
            var card = columns[columnIndex];
            if (Math.Abs(_pageSlideOffset) > 0.001)
            {
                card.Offset(_pageSlideOffset, 0);
            }
        var innerTop = managed.CustomChrome ? card.Top + DeskGeometry.CardHeaderHeight : card.Top + DeskGeometry.WindowInset;
            var inner = new Rect(
                card.Left + DeskGeometry.WindowInset,
                innerTop,
                Math.Max(0, card.Width - DeskGeometry.WindowInset * 2),
                Math.Max(0, contentBottom - innerTop));
            masks.Add((inner, contentBottom));
        }
        _cornerMask.UpdateMasks(masks);
    }

    private static bool IsChromiumProcess(string processName)
    {
        var name = (processName ?? "").ToLowerInvariant();
        return name.Contains("msedge") || name.Contains("chrome") || name.Contains("brave") || name.Contains("chromium");
    }

    private void EnsureRepositionRetryTimer()
    {
        if (_repositionRetryTimer is null)
        {
            _repositionRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _repositionRetryTimer.Tick += (_, _) =>
            {
                _repositionRetryTimer.Stop();
                if (!_exiting)
                {
                    RepositionAll();
                }
            };
        }
        _repositionRetryTimer.Stop();
        _repositionRetryTimer.Start();
    }

    private void EnforceManagedWindowState()
    {
        if (_exiting)
        {
            return;
        }
        if (_viewMode == "detail")
        {
            var detailManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (detailManaged is not null && Native.IsZoomed(detailManaged.Handle))
            {
                AppLog.Write("Detail native maximize intercepted -> desktop");
                ExitToDesktop("three");
            }
            return;
        }
        var any = false;
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed))
            {
                continue;
            }
            if (!Native.IsZoomed(managed.Handle))
            {
                continue;
            }
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
            managed.IsMinimized = false;
            any = true;
        }
        if (any)
        {
            RepositionAll();
        }
    }

    private bool ShouldBlockManagedMouse(IntPtr root, int x, int y)
    {
        var managed = _managed.FirstOrDefault(item => item.Handle == root && _windows.IsAlive(item));
        if (managed is null || !Native.GetWindowRect(root, out var rect))
        {
            return false;
        }
        if (managed.CustomChrome)
        {
            // The native caption/maximize button was removed by ApplyCustomChrome.
            // The top of a custom window is ordinary client content (menu/toolbar/
            // terminal row), so blocking the old native-button coordinates would
            // swallow legitimate clicks and double-clicks. CropTitlebar shells
            // already clip this strip out of their hit region.
            return false;
        }
        var dpi = Native.GetDpiForWindow(root);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        if (y < rect.Top || y > rect.Top + 44 * scale)
        {
            return false;
        }
        const double buttonPadding = 6.0;
        if (x >= rect.Right - (92 + buttonPadding) * scale && x <= rect.Right - (46 - buttonPadding) * scale)
        {
            AppLog.Write($"Mouse guard: blocked maximize button hwnd=0x{root.ToInt64():X} at {x},{y} rect={rect.Left},{rect.Top},{rect.Right},{rect.Bottom} dpi={dpi}");
            return true;
        }
        var now = Environment.TickCount64;
        var isDoubleClick = _lastMouseClickHwnd == root
            && now - _lastMouseClickTime < 500
            && Math.Abs(x - _lastMouseClickX) < 6 * scale
            && Math.Abs(y - _lastMouseClickY) < 6 * scale;
        if (isDoubleClick)
        {
            AppLog.Write($"Mouse guard: blocked titlebar double-click hwnd=0x{root.ToInt64():X} at {x},{y} dpi={dpi}");
            _lastMouseClickHwnd = IntPtr.Zero;
            _lastMouseClickTime = 0;
            return true;
        }
        _lastMouseClickHwnd = root;
        _lastMouseClickTime = now;
        _lastMouseClickX = x;
        _lastMouseClickY = y;
        return false;
    }

    private void HookViewEvents()
    {
        _view.LayoutChanged += OnLayoutChanged;
        _view.LayoutSettled += OnLayoutSettled;
        _view.ModeRequested += ApplyMode;
        _view.QuickActionRequested += FocusSlot;
        _view.ResetRatiosRequested += ResetGrid;
        _view.SettingsRequested += OpenSettings;
        _view.WindowControlRequested += OnWindowControl;
        _view.CardActivateRequested += OnCardActivate;
        _view.SelectCardRequested += SelectCard;
        _view.TrayMenuRequested += OpenTrayFlyout;
        _view.PinnedTrayRequested += InvokeTrayItem;
        _view.LayoutRequested += SetLayout;
        _view.ReturnDesktopRequested += ReturnDesktop;
        _view.WallpaperRequested += OpenWallpaperPicker;
        _view.PageRequested += ChangePage;
        _view.PageSelectedRequested += GoToPage;
        _view.CardAppMoveRequested += OnCardAppMoveRequested;
        _view.CardAddRequested += OnCardAddRequested;
        _view.CardAppsRequested += OnCardAppsRequested;
        _view.MessagesRequested += OpenMessageCenter;
        _view.RecentAppRequested += OpenRecentApp;
        _view.RecentAppNewInstanceRequested += OpenRecentAppNewInstance;
        _view.RecentAppDeleteRequested += OnRecentAppDeleteRequested;
        _view.AppCatalogRequested += OpenAppCatalog;
    }

    private void EnsureLayoutSpans()
    {
        var threeCount = Math.Min(3, _settings.Cards.Count);
        if (_settings.ThreeSpans is null
            || _settings.ThreeSpans.Length != threeCount
            || _settings.ThreeSpans.Sum() != 12
            || _settings.ThreeSpans.Any(span => span < DeskGeometry.MinCardSpan))
        {
            _settings.ThreeSpans = DeskGeometry.EvenSpans(threeCount);
        }
        var twoCount = Math.Min(2, _settings.Cards.Count);
        if (_settings.TwoSpans is null
            || _settings.TwoSpans.Length != twoCount
            || _settings.TwoSpans.Sum() != 12
            || _settings.TwoSpans.Any(span => span < DeskGeometry.MinCardSpan))
        {
            _settings.TwoSpans = DeskGeometry.EvenSpans(twoCount);
        }
    }

    private void ResetLayoutSpansForCardCount()
    {
        _settings.ThreeSpans = DeskGeometry.EvenSpans(Math.Min(3, _settings.Cards.Count));
        _settings.TwoSpans = DeskGeometry.EvenSpans(Math.Min(2, _settings.Cards.Count));
    }

    private int[] ComputeVisibleIndices()
    {
        var count = _settings.Cards.Count;
        if (count == 0)
        {
            return Array.Empty<int>();
        }
        var pageCount = Math.Max(1, (count + 2) / 3);
        var currentPage = Math.Clamp(_settings.CurrentPage, 0, pageCount - 1);
        var pageBase = currentPage * 3;
        var pageIndices = Enumerable.Range(pageBase, Math.Min(3, count - pageBase))
            .Where(i => !string.IsNullOrEmpty(_settings.Cards[i].AppKey))
            .ToArray();
        if (pageIndices.Length == 0)
        {
            return new[] { pageBase };
        }
        if (_viewMode != "desktop")
        {
            if (_selectedCardIndex >= 0 && _selectedCardIndex < count
                && !string.IsNullOrEmpty(_settings.Cards[_selectedCardIndex].AppKey))
            {
                return new[] { _selectedCardIndex };
            }
            return new[] { pageIndices[0] };
        }
        var requested = _settings.Layout == "one" ? 1 : _settings.Layout == "two" ? 2 : 3;
        var visibleCount = Math.Min(requested, pageIndices.Length);
        if (visibleCount >= pageIndices.Length)
        {
            return pageIndices;
        }
        var localSelected = Array.FindIndex(pageIndices, i => i == _selectedCardIndex);
        if (localSelected < 0)
        {
            localSelected = 0;
        }
        var start = _settings.Layout == "one"
            ? localSelected
            : Math.Clamp(localSelected - (visibleCount - 1) / 2, 0, pageIndices.Length - visibleCount);
        return pageIndices.Skip(start).Take(visibleCount).ToArray();
    }

    private void UpdateVisibleLayout(bool applyVisibility)
    {
        if (_viewMode != "focus" && _viewMode != "detail")
        {
            _viewMode = "desktop";
        }
        var previousPage = _state.CurrentPage;
        _state.ViewMode = _viewMode;
        _state.CurrentLayout = _settings.Layout;
        var pageCount = Math.Max(1, (_settings.Cards.Count + 2) / 3);
        _settings.CurrentPage = Math.Clamp(_settings.CurrentPage, 0, pageCount - 1);
        _state.CurrentPage = _settings.CurrentPage;
        if (_viewMode == "desktop")
        {
            if (!_exiting && _state.CurrentPage != previousPage)
            {
                _pageSlidePendingDirection = _state.CurrentPage > previousPage ? 1 : -1;
                SchedulePageSlideFlush();
            }
        }
        else
        {
            CancelPageSlide();
        }
        _state.PageCount = pageCount;
        var pageBase = _settings.CurrentPage * 3;
        _state.PageCardIndices = Enumerable.Range(pageBase, Math.Min(3, _settings.Cards.Count - pageBase))
            .Where(i => !string.IsNullOrEmpty(_settings.Cards[i].AppKey))
            .ToArray();
        EnsureLayoutSpans();
        var indices = ComputeVisibleIndices();
        _state.VisibleCardIndices = indices;
        _state.SelectedCardIndex = _selectedCardIndex;
        _state.ColumnSpans = _viewMode != "desktop"
            ? new[] { 12 }
            : indices.Length <= 1
                ? new[] { 12 }
                : indices.Length == 2
                    ? _settings.TwoSpans.Take(2).ToArray()
                    : _settings.ThreeSpans.Take(3).ToArray();
        _state.QuickActions = BuildQuickActions();
        if (applyVisibility)
        {
            ApplyViewVisibility();
            // Start immediately on the calling stack so the very first native
            // window move already carries the slide offset. Deferring this to a
            // Dispatcher callback can let the new page flash at its final position
            // first when a heavy native window is being activated.
            FlushPageSlide();
        }
    }

    private void SchedulePageSlideFlush()
    {
        if (_pageSlideScheduled || _exiting)
        {
            return;
        }
        _pageSlideScheduled = true;
        _view.Dispatcher.BeginInvoke(new Action(() =>
        {
            _pageSlideScheduled = false;
            FlushPageSlide();
        }), DispatcherPriority.Render);
    }

    private void FlushPageSlide()
    {
        if (_exiting || _pageSlidePendingDirection == 0
            || _modeSwitching || _viewMode != "desktop")
        {
            return;
        }
        var direction = _pageSlidePendingDirection;
        _pageSlidePendingDirection = 0;
        StartPageSlide(direction);
    }

    /// <summary>
    /// New page slides in from the direction of travel. Native application
    /// windows are moved in the same eased coordinate system by RepositionAll;
    /// WPF card frames are translated in DeskView, so they never separate.
    /// </summary>
    private void StartPageSlide(int direction)
    {
        _pageSlideDirection = direction >= 0 ? 1 : -1;
        _pageSlideOffset = _pageSlideDirection * PageSlideDistanceDip;
        AppLog.Write($"PageSlide: start dir={_pageSlideDirection} distance={PageSlideDistanceDip}");
        if (_pageSlideTimer is null)
        {
            _pageSlideTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(15),
            };
            _pageSlideTimer.Tick += OnPageSlideTick;
        }
        _pageSlideClock.Restart();
        _view.SetPageSlideOffset(_pageSlideOffset);
        if (!_pageSlideTimer.IsEnabled)
        {
            _pageSlideTimer.Start();
        }
        RepositionAll();
    }

    private void OnPageSlideTick(object? sender, EventArgs e)
    {
        if (_exiting || _viewMode != "desktop")
        {
            CancelPageSlide();
            return;
        }
        var progress = Math.Clamp(_pageSlideClock.Elapsed.TotalMilliseconds / PageSlideDurationMs, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        _pageSlideOffset = _pageSlideDirection * PageSlideDistanceDip * (1 - eased);
        _view.SetPageSlideOffset(_pageSlideOffset);
        RepositionAll();
        if (progress >= 1)
        {
            _pageSlideTimer?.Stop();
            _pageSlideOffset = 0;
            _pageSlideDirection = 0;
            _view.SetPageSlideOffset(0);
            RepositionAll();
            _view.RefreshShell();
            AppLog.Write("PageSlide: complete");
        }
    }

    private void CancelPageSlide()
    {
        _pageSlidePendingDirection = 0;
        _pageSlideTimer?.Stop();
        _pageSlideDirection = 0;
        if (Math.Abs(_pageSlideOffset) > 0.001)
        {
            _pageSlideOffset = 0;
            _view.SetPageSlideOffset(0);
        }
    }

    private void ApplyViewVisibility()
    {
        var visibleHandles = new HashSet<IntPtr>();
        if (_viewMode == "focus" || _viewMode == "detail")
        {
            var selected = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex);
            if (selected is not null)
            {
                visibleHandles.Add(selected.Handle);
            }
        }
        else
        {
            foreach (var cardIndex in _state.VisibleCardIndices ?? Array.Empty<int>())
            {
                var managed = _managed.FirstOrDefault(item => item.SlotIndex == cardIndex);
                if (managed is not null)
                {
                    visibleHandles.Add(managed.Handle);
                }
            }
        }

        foreach (var managed in _managed.ToList())
        {
            if (!_windows.IsAlive(managed))
            {
                continue;
            }
            if (visibleHandles.Contains(managed.Handle))
            {
                if (_viewHidden.Remove(managed.Handle))
                {
                    _windows.Unpark(managed);
                }
            }
            else if (!Native.IsIconic(managed.Handle))
            {
                _windows.ParkOffscreen(managed);
                _viewHidden.Add(managed.Handle);
                managed.IsMinimized = true;
            }
        }
    }

    private void SetDetailChrome(bool detail)
    {
        if (_backdropHandle == IntPtr.Zero)
        {
            return;
        }
        if (detail)
        {
            if (!Native.GetWindowRect(_backdropHandle, out var rect) || rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }
            var scaleX = rect.Width / Math.Max(1.0, _view.ActualWidth);
            var scaleY = rect.Height / Math.Max(1.0, _view.ActualHeight);
            var overlayRects = _view.GetDetailOverlayRects();
            var combined = Native.CreateRectRgn(0, 0, 0, 0);
            foreach (var overlay in overlayRects)
            {
                var left = Math.Max(0, (int)Math.Floor(overlay.Left * scaleX) - 2);
                var top = Math.Max(0, (int)Math.Floor(overlay.Top * scaleY) - 2);
                var right = Math.Min(rect.Width, (int)Math.Ceiling(overlay.Right * scaleX) + 2);
                var bottom = Math.Min(rect.Height, (int)Math.Ceiling(overlay.Bottom * scaleY) + 2);
                var part = Native.CreateRectRgn(left, top, right, bottom);
                var next = Native.CreateRectRgn(0, 0, 0, 0);
                Native.CombineRgn(next, combined, part, Native.RGN_OR);
                Native.DeleteObject(combined);
                Native.DeleteObject(part);
                combined = next;
            }
            if (Native.SetWindowRgn(_backdropHandle, combined, true) == 0)
            {
                Native.DeleteObject(combined);
            }
            Native.SetWindowPos(
                _backdropHandle,
                Native.HWND_TOPMOST,
                0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            AppLog.Write("Detail chrome: overlay on");
            _detailTopShield ??= new DetailTopShieldWindow
            {
                Clicked = () =>
                {
                    if (_viewMode == "detail")
                    {
                        ExitToDesktop("three");
                    }
                },
            };
            _detailTopShield.Show();
            _detailTopShield.Topmost = true;
            _detailChromeActive = true;
        }
        else
        {
            if (!_detailChromeActive)
            {
                return;
            }
            _detailChromeActive = false;
            _detailTopShield?.Hide();
            Native.SetWindowRgn(_backdropHandle, IntPtr.Zero, true);
            Native.SetWindowPos(
                _backdropHandle,
                Native.HWND_BOTTOM,
                0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            AppLog.Write("Detail chrome: overlay off");
        }
    }

    private void EnterFocus(int cardIndex)
    {
        if (_modeSwitching || _exiting || _settings.Cards.Count == 0)
        {
            return;
        }
        if (_viewMode == "detail")
        {
            return;
        }
        _selectedCardIndex = Math.Clamp(cardIndex, 0, _settings.Cards.Count - 1);
        TouchRecentApp(_settings.Cards[_selectedCardIndex].AppKey);
        _viewMode = "focus";
        UpdateVisibleLayout(applyVisibility: true);
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex);
        if (managed is not null && _windows.IsAlive(managed))
        {
            if (Native.IsIconic(managed.Handle) || !Native.IsWindowVisible(managed.Handle))
            {
                Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
                managed.IsMinimized = false;
            }
            _windows.Activate(managed);
        }
        BuildSlots();
        RepositionAll();
        SetBottomStatus("卡片聚焦 · 点击标题返回三屏卡片", 8000);
        _view.RefreshShell();
    }

    private void EnterDetail(int cardIndex)
    {
        if (_modeSwitching || _exiting || _settings.Cards.Count == 0)
        {
            return;
        }
        _selectedCardIndex = Math.Clamp(cardIndex, 0, _settings.Cards.Count - 1);
        TouchRecentApp(_settings.Cards[_selectedCardIndex].AppKey);
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
        if (managed is null)
        {
            SetBottomStatus("应用尚未启动，无法进入详情");
            return;
        }
        _viewMode = "detail";
        UpdateVisibleLayout(applyVisibility: false);
        if (Native.IsIconic(managed.Handle) || !Native.IsWindowVisible(managed.Handle))
        {
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
            managed.IsMinimized = false;
        }
        ApplyViewVisibility();
        BuildSlots();
        RepositionAll();
        SetDetailChrome(true);
        _windows.Activate(managed);
        Native.SetForegroundWindow(managed.Handle);
        SetBottomStatus("应用详情 · 返回桌面恢复三分屏", 8000);
        _view.RefreshShell();
    }

    private void ExitToDesktop(string layout)
    {
        if (layout != "three" && layout != "two" && layout != "one")
        {
            layout = "three";
        }
        SetDetailChrome(false);
        _settings.Layout = layout;
        _viewMode = "desktop";
        UpdateVisibleLayout(applyVisibility: true);
        SettingsStore.Save(_settings);
        BuildSlots();
        RepositionAll();
        SetBottomStatus(layout == "three" ? "已返回三分屏桌面" : "已切换分屏布局");
        _view.RefreshShell();
    }

    private void SetLayout(string layout)
    {
        if (layout != "three" && layout != "two" && layout != "one")
        {
            return;
        }
        if (_viewMode != "desktop")
        {
            ExitToDesktop(layout);
            return;
        }
        _settings.Layout = layout;
        SettingsStore.Save(_settings);
        UpdateVisibleLayout(applyVisibility: true);
        BuildSlots();
        RepositionAll();
        SetBottomStatus(layout == "three" ? "三分屏布局" : layout == "two" ? "两分屏布局" : "单卡一屏布局");
        _view.RefreshShell();
    }

    private void ReturnDesktop()
    {
        ExitToDesktop("three");
    }

    private void CycleLayout()
    {
        var next = _settings.Layout == "three" ? "two" : _settings.Layout == "two" ? "one" : "three";
        // The user explicitly cycled the layout; keep their selected card as the
        // layout anchor until they actually move to another foreground window.
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(8);
        SetLayout(next);
    }

    private void ChangePage(int delta)
    {
        if (_viewMode == "detail") return;
        var pageCount = Math.Max(1, _settings.Cards.Count / 3);
        var step = delta >= 0 ? 1 : -1;
        var next = ((Math.Clamp(_settings.CurrentPage, 0, pageCount - 1) + step) % pageCount + pageCount) % pageCount;
        GoToPage(next);
    }

    private void HandlePageShortcut(int pageIndex)
    {
        if (_exiting || _modeSwitching || _appPicker is not null || _settingsWindow is not null || _appCatalogWindow is not null) return;
        GoToPage(pageIndex);
    }

    private void HandlePageStepShortcut(int step)
    {
        if (_exiting || _modeSwitching || _appPicker is not null || _settingsWindow is not null || _appCatalogWindow is not null) return;
        ChangePage(step);
    }

    private void GoToPage(int next)
    {
        if (_viewMode == "detail") return;
        var pageCount = Math.Max(1, _settings.Cards.Count / 3);
        if (next < 0 || next >= pageCount || next == _settings.CurrentPage && _viewMode == "desktop") return;
        _settings.CurrentPage = next;
        _viewMode = "desktop";
        SetDetailChrome(false);
        var baseIndex = next * 3;
        var selected = baseIndex;
        var found = false;
        for (var i = 0; i < 3 && baseIndex + i < _settings.Cards.Count; i++)
        {
            if (!string.IsNullOrEmpty(_settings.Cards[baseIndex + i].AppKey))
            {
                selected = baseIndex + i;
                found = true;
                break;
            }
        }
        _selectedCardIndex = selected;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        UpdateVisibleLayout(applyVisibility: true);
        SettingsStore.Save(_settings);
        BuildSlots();
        RepositionAll();
        if (!found)
        {
            // Empty new screen becomes visible for its first placement.
        }
        else
        {
            var active = _managed.FirstOrDefault(item => item.SlotIndex == selected && _windows.IsAlive(item));
            if (active is not null) _windows.Activate(active);
        }
        var label = next < 4 ? Loc.T(new[] { "屏幕一", "屏幕二", "屏幕三", "屏幕四" }[next]) : Loc.F("屏幕{0}", next + 1);
        SetBottomStatus(Loc.F("{0}（{1}/{2}）", label, next + 1, pageCount));
        AppLog.Write($"Page: {label} index={next} pageCount={pageCount} selected={_selectedCardIndex} cards=[{CardsSummary()}]");
        _view.RefreshShell();
    }
    private void AddCardToWorkspace(string appKey)
    {
        // Legacy automation entry; UI add/recent flows use the same capacity policy.
        PlaceNewApp(appKey, fromButton: true,
            sourceSlot: Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1)),
            highlightedForPlacement: _selectedCardIndex, origin: "addcard-command");
    }

    private int FindHomeCard(string appKey)
    {
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            if (_settings.Cards[i].HasBoundApp(appKey)) return i;
        }
        return -1;
    }

    private int FindHomeCardByIdentity(string appKey, out string boundKey)
    {
        boundKey = "";
        var target = AppCatalog.Get(appKey);
        if (target is null) return -1;
        var identity = AppCatalog.AppIdentityKey(target);
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            foreach (var bound in _settings.Cards[i].BoundApps ?? new List<string>())
            {
                if (string.Equals(bound, appKey, StringComparison.OrdinalIgnoreCase)) continue;
                var boundTarget = AppCatalog.Get(bound);
                if (boundTarget is not null
                    && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                {
                    boundKey = bound;
                    return i;
                }
            }
        }
        return -1;
    }

    private string CardsSummary()
    {
        return string.Join(" | ", _settings.Cards.Select((card, index) =>
            $"C{index + 1}[" + string.Join(",", card.BoundApps ?? new List<string>()) + "]=>" + card.AppKey));
    }

    private bool PlaceNewApp(string appKey, bool fromButton, int sourceSlot, int highlightedForPlacement, string origin, bool allowMoveOwned = false)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换应用，请稍后再试");
            return false;
        }
        var targetApp = AppCatalog.Get(appKey);
        if (targetApp is null) return false;
        var normalized = CanonicalAppKey(appKey);

        // An application already bound to a card is never added a second time.
        // Flows opened for a specific destination card may move that existing
        // binding to the destination; every other entry point still dispatches
        // to the fixed home card.
        var existingHome = FindHomeCard(normalized);
        if (existingHome >= 0)
        {
            if (allowMoveOwned && sourceSlot >= 0 && sourceSlot < _settings.Cards.Count && sourceSlot != existingHome)
            {
                return MoveBoundApp(existingHome, normalized, sourceSlot, origin);
            }
            AppLog.Write($"PlaceApp: key={normalized} already-bound-home={existingHome} origin={origin} -> dispatch");
            ActivateBoundApp(existingHome, normalized, fromRecent: false);
            return true;
        }
        var identityHome = FindHomeCardByIdentity(normalized, out var identityBoundKey);
        if (identityHome >= 0)
        {
            if (allowMoveOwned && sourceSlot >= 0 && sourceSlot < _settings.Cards.Count && sourceSlot != identityHome)
            {
                return MoveBoundApp(identityHome, identityBoundKey, sourceSlot, origin);
            }
            AppLog.Write($"PlaceApp: key={normalized} already-bound-identity-home={identityHome} boundKey={identityBoundKey} origin={origin} -> dispatch");
            ActivateBoundApp(identityHome, identityBoundKey, fromRecent: false);
            return true;
        }

        var page = Math.Clamp(_settings.CurrentPage, 0, Math.Max(0, _settings.Cards.Count / 3 - 1));
        _settings.CurrentPage = page;
        var highlighted = Math.Clamp(highlightedForPlacement, 0, Math.Max(0, _settings.Cards.Count - 1));
        int? buttonSlot = fromButton && sourceSlot >= 0 && sourceSlot < _settings.Cards.Count ? sourceSlot : null;
        var decision = CardPlacementPlanner.Plan(_settings.Cards, page, highlighted, buttonSlot);
        if (decision is null)
        {
            SetBottomStatus("所有屏幕的卡片已满（每卡最多 3 个应用）", 5000);
            AppLog.Write($"PlaceApp: key={normalized} origin={origin} highlighted={highlighted} button={buttonSlot?.ToString() ?? "-"} rejected=full pages={_settings.Cards.Count / 3}");
            return false;
        }
        if (decision.NeedsNewPage)
        {
            for (var i = 0; i < CardPlacementPlanner.CardsPerPage; i++)
            {
                _settings.Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0, BoundApps = new List<string>() });
            }
        }
        while (_settings.Cards.Count <= decision.Slot)
        {
            _settings.Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0, BoundApps = new List<string>() });
        }
        if (!_settings.Cards[decision.Slot].TryAddBoundApp(normalized, CardPlacementPlanner.AppsPerCard))
        {
            AppLog.Write($"PlaceApp: failed bind key={normalized} slot={decision.Slot} count={_settings.Cards[decision.Slot].BoundCount()}");
            SetBottomStatus("该卡片暂时无法添加应用");
            return false;
        }

        _selectedCardIndex = decision.Slot;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        _settings.CurrentPage = decision.Page;
        SetDetailChrome(false);
        _viewMode = "desktop";
        MarkCustom();
        EnsureLayoutSpans();
        TouchRecentApp(normalized);
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        AppLog.Write($"PlaceApp: key={normalized} origin={origin} highlighted={highlighted} button={buttonSlot?.ToString() ?? "-"} -> slot={decision.Slot} page={decision.Page} count={_settings.Cards[decision.Slot].BoundCount()} reason={decision.Reason} needsNewPage={decision.NeedsNewPage} pages={decision.PageCountAfter} cards=[{CardsSummary()}]");
        _ = ApplyConfigurationAsync("正在打开应用…", "应用已打开", activateSelected: true, launchSlot: decision.Slot);
        return true;
    }

    private bool MoveBoundApp(int sourceSlot, string boundKey, int targetSlot, string origin)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换应用，请稍后再试");
            return false;
        }
        if (targetSlot < 0 || targetSlot >= _settings.Cards.Count)
        {
            return false;
        }
        var destinationCard = _settings.Cards[targetSlot];
        var outcome = CardAppMovePolicy.Move(_settings.Cards, sourceSlot, boundKey, targetSlot);
        if (!outcome.Moved)
        {
            AppLog.Write($"MoveApp: rejected key={boundKey} from={sourceSlot} to={targetSlot} origin={origin} reason={outcome.Message}");
            SetBottomStatus(Loc.T("无法移动应用：") + outcome.Message, 5000);
            return false;
        }
        if (_viewMode == "detail")
        {
            ExitToDesktop("three");
        }
        _viewMode = "desktop";
        SetDetailChrome(false);
        RemoveEmptyPages();
        MarkCustom();
        var targetIndex = _settings.Cards.IndexOf(destinationCard);
        if (targetIndex < 0) targetIndex = Math.Clamp(targetSlot, 0, _settings.Cards.Count - 1);
        _selectedCardIndex = targetIndex;
        _settings.CurrentPage = targetIndex / 3;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        EnsureLayoutSpans();
        TouchRecentApp(outcome.AppKey);
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        AppLog.Write($"MoveApp: key={outcome.AppKey} from={sourceSlot} to={targetIndex} origin={origin} sourceTop={outcome.SourceTop} destinationTop={outcome.DestinationTop} cards=[{CardsSummary()}]");
        _ = ApplyConfigurationAsync("正在移动应用…", "应用已移动", activateSelected: true, launchSlot: targetIndex);
        return true;
    }

    private void ActivateBoundApp(int homeSlot, string appKey, bool fromRecent)
    {
        if (!string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在关闭应用，请稍候再试");
            return;
        }
        if (homeSlot < 0 || homeSlot >= _settings.Cards.Count) return;
        var card = _settings.Cards[homeSlot];
        if (!card.HasBoundApp(appKey)) return;
        var normalized = card.BoundApps!.First(item => string.Equals(item, appKey, StringComparison.OrdinalIgnoreCase));
        ClearNotificationStateForApp(normalized);
        var topChanged = !string.Equals(card.AppKey, normalized, StringComparison.OrdinalIgnoreCase);
        if (topChanged)
        {
            if (_modeSwitching || _exiting)
            {
                SetBottomStatus("正在切换应用，请稍后再试");
                return;
            }
            if (_viewMode == "detail") ExitToDesktop("three");
            card.ActivateBoundApp(normalized);
            _selectedCardIndex = homeSlot;
            _settings.CurrentPage = homeSlot / 3;
            _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
            _selectionOverrideForeground = Native.GetForegroundWindow();
            TouchRecentApp(normalized);
            UpdateVisibleLayout(applyVisibility: false);
            SettingsStore.Save(_settings);
            _view.RefreshShell();
            AppLog.Write($"BoundActivate: key={normalized} homeSlot={homeSlot} topChanged=true selected={_selectedCardIndex} page={_settings.CurrentPage} view={_viewMode} cards=[{CardsSummary()}]");
            _ = ApplyConfigurationAsync("正在切换应用…", "应用已切换", activateSelected: true, launchSlot: homeSlot);
            return;
        }

        if (fromRecent && _viewMode != "detail" && _selectedCardIndex == homeSlot && _settings.CurrentPage == homeSlot / 3)
        {
            // Re-clicking the recent icon of the already-active/top app keeps the
            // existing zoom behavior; it never changes card ownership.
            _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
            EnterFocus(homeSlot);
            return;
        }
        if (_viewMode == "detail") ExitToDesktop("three");
        _selectedCardIndex = homeSlot;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        AppLog.Write($"BoundActivate: key={normalized} homeSlot={homeSlot} topChanged=false action=select cards=[{CardsSummary()}]");
        SelectCard(homeSlot);
    }

    private void OpenWallpaperPicker()
    {
        if (_exiting)
        {
            return;
        }
        OpenSettings();
    }

    private void ApplyWallpaper(string? path)
    {
        _settings.WallpaperPath = path ?? "";
        SettingsStore.Save(_settings);
        _view.SetWallpaper(_settings.WallpaperPath);
        SetBottomStatus(string.IsNullOrWhiteSpace(_settings.WallpaperPath) ? "已清除壁纸" : "壁纸已更新");
        AppLog.Write("Wallpaper: " + _settings.WallpaperPath);
        _view.RefreshShell();
    }

    private async Task ApplyOnlineWallpaperAsync(string provider)
    {
        SetBottomStatus("正在下载壁纸…", 30000);
        try
        {
            var path = await WallpaperProviderService.DownloadRandomAsync(provider);
            ApplyWallpaper(path);
        }
        catch (Exception error)
        {
            AppLog.Write("Online wallpaper error: " + error.Message);
            SetBottomStatus(Loc.T("壁纸下载失败：") + error.Message, 8000);
        }
    }

    private void AddMessage(string source, string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0)
        {
            return;
        }
        var sourceLabel = string.IsNullOrWhiteSpace(source) ? "应用" : source.Trim();
        var muted = IsMessageSourceMuted(sourceLabel);
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = sourceLabel,
            Text = text,
            Muted = muted,
        };
        _messages.Insert(0, message);
        if (_messages.Count > MessageStore.MaxMessages)
        {
            _messages.RemoveAt(_messages.Count - 1);
        }
        if (!muted)
        {
            _unreadMessages++;
            _state.LatestMessage = text;
        }
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.BottomStatus = "";
        _bottomStatusUntil = DateTime.MinValue;
        _view.RefreshShell();
        MessageStore.Save(_messages);
        AppLog.Write($"Message: {message.Source} | {text}" + (muted ? " (muted)" : ""));
        if (!muted)
        {
            EnqueueMessageToast(message);
        }
    }

    private void EnqueueMessageToast(DeskMessage message)
    {
        _messageQueue.Enqueue(message);
        if (_messageToastWindow is null)
        {
            ShowNextMessageToast();
        }
    }

    private void ShowNextMessageToast()
    {
        if (_exiting || _messageToastWindow is not null || _messageQueue.Count == 0)
        {
            return;
        }
        DeskMessage? message = null;
        while (_messageQueue.Count > 0)
        {
            var candidate = _messageQueue.Dequeue();
            if (IsMessageSourceMuted(candidate.Source)) continue;
            message = candidate;
            break;
        }
        if (message is null)
        {
            return;
        }
        var window = new MessageToastWindow(message, ResolveAppIconForSource(message.Source));
        _messageToastWindow = window;
        AttachToastClosed(window);
        window.Show();
    }

    private void AttachToastClosed(MessageToastWindow window)
    {
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_messageToastWindow, window)) _messageToastWindow = null;
            ShowNextMessageToast();
        };
    }

    private static ImageSource? ResolveAppIconForSource(string? source)
    {
        var normalized = (source ?? "").Trim();
        if (normalized.Length == 0) return null;
        var known = AppCatalog.All.FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase)
            || normalized.Contains(target.Label, StringComparison.OrdinalIgnoreCase));
        if (known is null)
        {
            known = AppCatalog.GetAllTargets().FirstOrDefault(target =>
                string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase));
        }
        return known is null ? null : AppCatalog.GetAppIconSource(known.Key);
    }

    private void OpenMessageCenter()
    {
        if (_messageCenterWindow is not null)
        {
            _messageCenterWindow.Activate();
            return;
        }
        if (_viewMode != "desktop")
        {
            ExitToDesktop("three");
        }
        _unreadMessages = 0;
        _state.UnreadMessages = 0;
        _view.RefreshShell();
        var window = new MessageCenterWindow(
            () => _messages.ToList(),
            ClearMessages,
            OnMessageCenterMessageActivated,
            IsMessageSourceMuted,
            OnMessageCenterToggleMute);
        _messageCenterWindow = window;
        window.Closed += (_, _) => _messageCenterWindow = null;
        window.Show();
    }

    private void ClearMessages()
    {
        _messages.Clear();
        _unreadMessages = 0;
        _state.MessageCount = 0;
        _state.UnreadMessages = 0;
        _state.LatestMessage = "";
        MessageStore.Save(_messages);
        AppLog.Write("MessageCenter: cleared");
        _view.RefreshShell();
    }

    private void LoadMessageHistory()
    {
        try
        {
            var loaded = MessageStore.Load();
            if (loaded.Count == 0) return;
            _messages.AddRange(loaded);
            _state.MessageCount = _messages.Count;
            _state.LatestMessage = _messages.FirstOrDefault(message => !message.Muted)?.Text ?? "";
            AppLog.Write("MessageStore: loaded " + _messages.Count + " messages");
        }
        catch (Exception error)
        {
            AppLog.Warn("MessageStore: load failed " + error.Message);
        }
    }

    private bool IsMessageSourceMuted(string? source)
    {
        return MessageStore.IsMuted(_settings.MutedMessageSources, source);
    }

    /// <summary>Adds or removes a source from the mute list and persists the setting.</summary>
    private void OnMessageCenterToggleMute(string source)
    {
        var label = (source ?? "").Trim();
        if (label.Length == 0) return;
        var muted = (_settings.MutedMessageSources ?? new List<string>()).ToList();
        if (MessageStore.IsMuted(muted, label))
        {
            muted.RemoveAll(entry =>
            {
                var rule = (entry ?? "").Trim();
                if (rule.Length == 0) return true;
                if (string.Equals(rule, label, StringComparison.OrdinalIgnoreCase)) return true;
                return rule.EndsWith("*", StringComparison.Ordinal)
                    && label.StartsWith(rule[..^1], StringComparison.OrdinalIgnoreCase);
            });
            SetBottomStatus(Loc.T("已取消静音：") + label, 4000);
        }
        else
        {
            muted.Add(label);
            SetBottomStatus(Loc.T("已静音：") + label + Loc.T("（仍会记录到消息中心）"), 4000);
        }
        _settings.MutedMessageSources = MessageStore.NormalizeSources(muted);
        SettingsStore.Save(_settings);
        AppLog.Write("MessageMute: [" + string.Join(",", _settings.MutedMessageSources) + "]");
        _view.RefreshShell();
    }

    private void ClearNotificationStateForApp(string? appKey)
    {
        var target = AppCatalog.Get(appKey);
        var kind = NotificationMonitorService.ClassifyTarget(target);
        if (kind != NotificationAppKind.Other)
        {
            _notificationCounts[kind] = 0;
            _audioAlertCounts[kind] = 0;
            _audioLastAlertUtc.Remove(kind);
        }
        if (target is null) return;
        var labels = new[] { target.Label, NotificationMonitorService.Label(kind) }
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .ToArray();
        _messages.RemoveAll(message => labels.Any(label =>
            string.Equals((message.Source ?? "").Trim(), label.Trim(), StringComparison.OrdinalIgnoreCase)));
        MessageStore.Save(_messages);
        _unreadMessages = _messages.Count == 0 ? 0 : 1;
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.LatestMessage = _messages.Count > 0 ? _messages[0].Text : "";
    }

    private void OnMessageCenterMessageActivated(string source)
    {
        var kind = ResolveAppKindForSource(source);
        _messages.RemoveAll(message =>
            string.Equals((message.Source ?? "").Trim(), (source ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        MessageStore.Save(_messages);
        _unreadMessages = _messages.Count == 0 ? 0 : 1;
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.LatestMessage = _messages.Count > 0 ? _messages[0].Text : "";
        _state.BottomStatus = "";
        _bottomStatusUntil = DateTime.MinValue;

        if (kind != NotificationAppKind.Other)
        {
            _notificationCounts[kind] = 0;
            _audioAlertCounts[kind] = 0;
            _audioLastAlertUtc.Remove(kind);
        }
        var target = ResolveAppTargetForSource(source);

        if (!string.IsNullOrEmpty(_removingRecentKey))
        {
            _removingRecentKey = null;
        }
        RefreshRecentApps();
        _view.RefreshShell();

        try { _messageCenterWindow?.Close(); } catch { }
        _messageCenterWindow = null;
        if (target is not null)
        {
            OpenRecentApp(target.Key);
        }
        else
        {
            SetBottomStatus(Loc.F("已清空 {0} 的消息提示", string.IsNullOrWhiteSpace(source) ? Loc.T("该应用") : source));
        }
    }

    private static NotificationAppKind ResolveAppKindForSource(string? source)
    {
        var normalized = (source ?? "").Trim();
        if (normalized.Length == 0) return NotificationAppKind.Other;
        var exact = AppCatalog.GetAllTargets().FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase));
        return NotificationMonitorService.ClassifyTarget(exact ?? AppCatalog.Get(normalized));
    }

    private static ModeTarget? ResolveAppTargetForSource(string? source)
    {
        var normalized = (source ?? "").Trim();
        if (normalized.Length == 0) return null;
        var exact = AppCatalog.GetAllTargets().FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var known = AppCatalog.All.FirstOrDefault(target =>
            string.Equals(target.Label, normalized, StringComparison.OrdinalIgnoreCase)
            || normalized.Contains(target.Label, StringComparison.OrdinalIgnoreCase)
            || (NotificationMonitorService.ClassifyTarget(target) == NotificationMonitorService.ClassifyApp(normalized, normalized)
                && NotificationMonitorService.ClassifyApp(normalized, normalized) != NotificationAppKind.Other));
        if (known is not null) return known;
        return AppCatalog.GetAllTargets().FirstOrDefault(target =>
            string.Equals(target.Key, normalized, StringComparison.OrdinalIgnoreCase));
    }

    private void TouchRecentApp(string key)
    {
        if (AppCatalog.Get(key) is null)
        {
            return;
        }
        _recentAppKeys.Remove(key);
        _recentAppKeys.Insert(0, key);
        if (_recentAppKeys.Count > 30)
        {
            _recentAppKeys.RemoveRange(30, _recentAppKeys.Count - 30);
        }
        RefreshRecentApps();
    }

    private void OnRecentAppDeleteRequested(string key)
    {
        // Let the input/timer callback return before the nested modal loop starts,
        // so the clock, progress feedback and verification commands keep pumping.
        if (_exiting || _recentDeleteDialog is not null || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        _view.Dispatcher.BeginInvoke(new Action(() => ShowRecentAppDeleteDialog(key)));
    }

    private void ShowRecentAppDeleteDialog(string key)
    {
        if (_exiting) return;
        if (_recentDeleteDialog is not null || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍候再试");
            return;
        }
        var target = AppCatalog.Get(key);
        if (target is null) return;
        var instances = GetAppInstanceHandles(key);
        AppLog.Write($"RecentDelete: confirm-ui key={key} instances={instances.Count}");
        if (instances.Count == 0)
        {
            RemoveRecentHistoryKey(key);
            RefreshRecentApps();
            _view.RefreshShell();
        SetBottomStatus(Loc.F("{0} 已在工作台中移除", target.Label));
            return;
        }
        var dialog = new RecentAppDeleteDialog(target.Label, instances.Count);
        _recentDeleteDialog = dialog;
        bool? accepted = null;
        try
        {
            accepted = dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            AppLog.Write("RecentDelete: dialog error " + ex.Message);
        }
        finally
        {
            _recentDeleteDialog = null;
            RestoreBackdropOrder();
        }
        if (accepted == true && !_exiting)
        {
            AppLog.Write($"RecentDelete: confirmed key={key}");
            _ = RemoveRecentAppCloseAllAsync(key, removeIdentityAliases: true);
        }
        else
        {
            AppLog.Write($"RecentDelete: cancelled key={key}");
        }
    }

    private void RemoveRecentHistoryKey(string key)
    {
        _recentAppKeys.RemoveAll(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));
    }

    private sealed record CloseAttemptResult(bool Success, string Failure, HashSet<IntPtr> Requested, int PostedOk, int PostFailed);

    /// <summary>
    /// Closes every live instance of one application identity using the common
    /// transaction: request WM_CLOSE, wait for exit, allow tray-hidden apps to be
    /// force-ended after the grace period, and never touch visible save dialogs.
    /// It does not modify card bindings; callers decide how to commit success.
    /// </summary>
    private async Task<CloseAttemptResult> AttemptCloseAppInstancesAsync(string key, string label)
    {
        var requested = new HashSet<IntPtr>();
        var postedOk = 0;
        var postFailed = 0;
        var success = false;
        var failure = "";
        var forceAttempted = false;
        var forceDeadline = DateTime.MaxValue;
        var deadline = DateTime.UtcNow.AddMilliseconds(RecentRemovalTimeoutMs);
        try
        {
            while (true)
            {
                if (_exiting)
                {
                    failure = "desktop-exiting";
                    break;
                }
                RefreshManagedMetadata();
                var handles = GetAppInstanceHandles(key);
                if (handles.Count == 0)
                {
                    success = true;
                    break;
                }
                foreach (var handle in handles)
                {
                    if (!requested.Add(handle)) continue;
                    var posted = Native.IsWindow(handle) && Native.PostMessage(handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    if (posted) postedOk++; else postFailed++;
                    AppLog.Write($"RecentDelete: request-close key={key} hwnd=0x{handle.ToInt64():X} posted={posted}");
                }
                if (DateTime.UtcNow >= deadline)
                {
                    if (!forceAttempted)
                    {
                        forceAttempted = true;
                        var anyVisible = handles.Any(handle => Native.IsWindow(handle)
                            && Native.IsWindowVisible(handle) && !Native.IsIconic(handle)
                            && !_viewHidden.Contains(handle) && !_backgroundMinimized.Contains(handle));
                        // A hidden/minimized-only remainder means the app intercepted
                        // WM_CLOSE by going to tray. Explicit close must finish in that
                        // case; visible save/confirm dialogs are never force-killed here.
                        if (IsSharedSystemHostOnly(handles))
                        {
                            forceDeadline = DateTime.UtcNow.AddMilliseconds(SharedHostCloseGraceMs);
                            AppLog.Write($"RecentDelete: shared-host grace key={key} remaining={handles.Count}");
                        }
                        else if (!anyVisible && TryForceCloseTrayHiddenApp(key, handles))
                        {
                            forceDeadline = DateTime.UtcNow.AddMilliseconds(4000);
                            AppLog.Write($"RecentDelete: grace timeout; app only hid/minimized, force-closing key={key}");
                        }
                        else
                        {
                            failure = $"timeout-remaining={handles.Count}";
                            break;
                        }
                    }
                    else if (DateTime.UtcNow >= forceDeadline)
                    {
                        failure = $"force-timeout-remaining={handles.Count}";
                        break;
                    }
                }
                RefreshRecentApps();
                BuildSlots();
                _view.RefreshShell();
                await Task.Delay(180);
            }
        }
        catch (Exception ex)
        {
            failure = "exception: " + ex.Message;
            AppLog.Write($"RecentDelete: exception key={key} " + ex);
        }
        return new CloseAttemptResult(success, failure, requested, postedOk, postFailed);
    }

    private async Task RemoveRecentAppCloseAllAsync(string key, bool removeIdentityAliases = false)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        var target = AppCatalog.Get(key);
        if (target is null) return;
        _removingRecentKey = key;
        AppLog.Write($"RecentDelete: begin key={key} label={target.Label}");
        var result = await AttemptCloseAppInstancesAsync(key, target.Label);
        var needApply = false;
        try
        {
            if (result.Success)
            {
                foreach (var handle in result.Requested)
                {
                    if (!Native.IsWindow(handle)) _windows.Forget(handle);
                }
                RemoveRecentHistoryKey(key);
                RefreshManagedMetadata();
                var cardResult = RemoveDeletedAppFromCards(key, removeIdentityAliases);
                needApply = cardResult.NeedsApply;
                RefreshRecentApps();
                BuildSlots();
                RepositionAll();
                SetBottomStatus(Loc.F("{0} 的全部实例已关闭，已从工作台移除", target.Label));
                AppLog.Write($"RecentDelete: completed key={key} requested={result.Requested.Count} posted={result.PostedOk} postFailed={result.PostFailed} cardBindingsUpdated={cardResult.Changed} activeSwitchNeeded={cardResult.NeedsApply}");
            }
            else
            {
                var remaining = GetAppInstanceHandles(key).Count;
                SetBottomStatus(Loc.F("未能关闭 {0}：仍有 {1} 个实例在运行，工作台与卡片保留", target.Label, remaining), 7000);
                AppLog.Write($"RecentDelete: failed key={key} reason={result.Failure} requested={result.Requested.Count} remaining={remaining} posted={result.PostedOk} postFailed={result.PostFailed}");
            }
        }
        finally
        {
            _removingRecentKey = null;
            RefreshRecentApps();
            _view.RefreshShell();
        }
        if (result.Success && needApply && !_exiting)
        {
            _ = ApplyConfigurationAsync("正在切换应用…", "应用已切换", launchSlot: LaunchNoSlots);
        }
    }
    private static bool IsSharedSystemHostName(string? name)
    {
        var value = (name ?? "").Trim();
        return value.Equals("explorer", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("SearchHost", StringComparison.OrdinalIgnoreCase)
            || value.Equals("LockApp", StringComparison.OrdinalIgnoreCase)
            || value.Equals("dwm", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSharedSystemHostOnly(List<IntPtr> handles)
    {
        if (handles.Count == 0) return false;
        var sawWindow = false;
        foreach (var handle in handles)
        {
            if (!Native.IsWindow(handle)) continue;
            sawWindow = true;
            Native.GetWindowThreadProcessId(handle, out var pid);
            if (pid == 0) return false;
            try
            {
                if (!IsSharedSystemHostName(Process.GetProcessById((int)pid).ProcessName)) return false;
            }
            catch
            {
                return false;
            }
        }
        return sawWindow;
    }

    /// <summary>
    /// Kill process trees whose windows already hid/minimized themselves after
    /// WM_CLOSE. Never touches shell/shared system hosts (explorer, UWP frame
    /// host, input host, etc.); if none are killable returns false so the caller
    /// keeps the recent entry and card binding and reports the failure.
    /// </summary>
    private static bool TryForceCloseTrayHiddenApp(string key, List<IntPtr> handles)
    {
        var pids = new HashSet<int>();
        foreach (var handle in handles)
        {
            if (!Native.IsWindow(handle)) continue;
            Native.GetWindowThreadProcessId(handle, out var pid);
            if (pid != 0) pids.Add((int)pid);
        }
        // A launcher process may have no matching top-level window anymore (or
        // only a hidden helper) yet still respawn the main app after the window
        // owner is killed (e.g. BaiduNetdisk.exe -> BaiduNetdiskUnite.exe).
        // Include processes whose executable is the target's resolved launcher.
        try
        {
            var target = AppCatalog.Get(key);
            var executableHint = target is null ? null : AppCatalog.ResolveExecutableHint(target);
            if (!string.IsNullOrWhiteSpace(executableHint))
            {
                var expectedName = Path.GetFileNameWithoutExtension(executableHint);
                foreach (var candidate in Process.GetProcesses())
                {
                    try
                    {
                        var path = candidate.MainModule?.FileName;
                        var samePath = !string.IsNullOrWhiteSpace(path)
                            && string.Equals(Path.GetFullPath(path), Path.GetFullPath(executableHint), StringComparison.OrdinalIgnoreCase);
                        var sameExactName = string.Equals(candidate.ProcessName, expectedName, StringComparison.OrdinalIgnoreCase);
                        if (samePath || sameExactName) pids.Add(candidate.Id);
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"RecentDelete: launcher enumeration failed key={key}: {ex.Message}");
        }
        var killed = 0;
        var ownPid = Environment.ProcessId;
        foreach (var pid in pids)
        {
            if (pid == ownPid) continue;
            try
            {
                var process = Process.GetProcessById(pid);
                var name = process.ProcessName;
                if (IsSharedSystemHostName(name))
                {
                    AppLog.Write($"RecentDelete: force-kill skipped shared system process pid={pid} name={name} key={key}");
                    continue;
                }
                process.Kill(entireProcessTree: true);
                killed++;
                AppLog.Write($"RecentDelete: force-kill pid={pid} name={name} tree=true key={key}");
            }
            catch (Exception ex)
            {
                AppLog.Write($"RecentDelete: force-kill pid={pid} failed key={key}: {ex.Message}");
            }
        }
        return killed > 0;
    }

    /// <summary>
    /// A successful explicit recent-app deletion removes that app's bindings from
    /// all cards. Cards left with no other bound apps become empty and are hidden
    /// by the normal visible-card computation. If another bound app remains, make
    /// it the card's top app and let ApplyConfiguration attach/launch it.
    /// </summary>
    private (bool Changed, bool NeedsApply) RemoveDeletedAppFromCards(string key, bool removeIdentityAliases = false)
    {
        var changed = false;
        var needsApply = false;
        var target = AppCatalog.Get(key);
        var identity = removeIdentityAliases && target is not null ? AppCatalog.AppIdentityKey(target) : null;
        foreach (var card in _settings.Cards)
        {
            var bound = card.BoundApps;
            if (bound is null || bound.Count == 0) continue;
            var matches = new List<string>();
            foreach (var item in bound)
            {
                if (string.Equals(item, key, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(item);
                    continue;
                }
                if (identity is null) continue;
                var itemTarget = AppCatalog.Get(item);
                if (itemTarget is not null
                    && string.Equals(AppCatalog.AppIdentityKey(itemTarget), identity, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(item);
                }
            }
            if (matches.Count == 0) continue;
            changed = true;
            foreach (var match in matches.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                bound.RemoveAll(item => string.Equals(item, match, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(card.AppKey)
                && matches.Any(item => string.Equals(item, card.AppKey, StringComparison.OrdinalIgnoreCase)))
            {
                var next = bound.LastOrDefault();
                if (!string.IsNullOrWhiteSpace(next))
                {
                    card.AppKey = next;
                    needsApply = true;
                }
                else
                {
                    card.AppKey = "";
                }
            }
        }
        if (!changed) return (false, false);
        RemoveEmptyPages();
        MarkCustom();
        if (_selectedCardIndex < 0 || _selectedCardIndex >= _settings.Cards.Count
            || string.IsNullOrWhiteSpace(_settings.Cards[_selectedCardIndex].AppKey))
        {
            var fallback = Enumerable.Range(0, _settings.Cards.Count)
                .FirstOrDefault(i => !string.IsNullOrWhiteSpace(_settings.Cards[i].AppKey));
            _selectedCardIndex = fallback;
            _state.SelectedCardIndex = _selectedCardIndex;
            _settings.CurrentPage = _selectedCardIndex / 3;
        }
        EnsureLayoutSpans();
        UpdateVisibleLayout(applyVisibility: true);
        SettingsStore.Save(_settings);
        return (true, needsApply);
    }

    /// <summary>
    /// One application identity may only own one card binding. Legacy settings
    /// could contain aliases of the same executable on several cards (for
    /// example static clash plus the Clash Verge AUMID, or several explorer
    /// aliases). Keep the first binding, clear later duplicates and let the
    /// existing empty-page cleanup collapse screens that become empty.
    /// </summary>
    private void NormalizeDuplicateIdentityBindings()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var removed = new List<string>();
        var changed = false;
        foreach (var card in _settings.Cards)
        {
            var bound = card.BoundApps;
            if (bound is null || bound.Count == 0) continue;
            var keep = new List<string>();
            foreach (var key in bound)
            {
                var target = AppCatalog.Get(key);
                if ((target is not null && AppCatalog.IsSelfTarget(target))
                    || key.IndexOf("carddesk", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    removed.Add(key);
                    changed = true;
                    continue;
                }
                var identity = target is null ? "missing:" + key : AppCatalog.AppIdentityKey(target);
                if (seen.Add(identity))
                {
                    keep.Add(key);
                }
                else
                {
                    removed.Add(key);
                    changed = true;
                }
            }
            if (keep.Count == bound.Count) continue;
            card.BoundApps = keep;
            if (!keep.Any(key => string.Equals(key, card.AppKey, StringComparison.OrdinalIgnoreCase)))
            {
                card.AppKey = keep.LastOrDefault() ?? "";
            }
        }
        if (!changed) return;
        MarkCustom();
        RemoveEmptyPages();
        _selectedCardIndex = Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1));
        _state.SelectedCardIndex = _selectedCardIndex;
        SettingsStore.Save(_settings);
        AppLog.Write($"IdentityNormalize: removed=[{string.Join(",", removed)}] cards={_settings.Cards.Count} page={_settings.CurrentPage} selected={_selectedCardIndex} cards=[{CardsSummary()}]");
    }

    /// <summary>
    /// Drop completely empty pages (3-card groups) so a screen created for
    /// overflow disappears again after its last application is closed/removed.
    /// Keeps at least page 1 and shifts managed slot indices when a middle page
    /// is compacted.
    /// </summary>
    private bool RemoveEmptyPages()
    {
        var changed = false;
        while (_settings.Cards.Count > 3)
        {
            var pageCount = _settings.Cards.Count / 3;
            var removePage = -1;
            for (var page = 0; page < pageCount; page++)
            {
                var pageBaseSlot = page * 3;
                var hasApps = false;
                for (var i = 0; i < 3 && pageBaseSlot + i < _settings.Cards.Count; i++)
                {
                    var card = _settings.Cards[pageBaseSlot + i];
                    if (card.BoundCount() > 0 || !string.IsNullOrWhiteSpace(card.AppKey))
                    {
                        hasApps = true;
                        break;
                    }
                }
                if (!hasApps)
                {
                    removePage = page;
                    break;
                }
            }
            if (removePage < 0) break;
            var baseSlot = removePage * 3;
            _settings.Cards.RemoveRange(baseSlot, 3);
            changed = true;
            if (_settings.CurrentPage > removePage) _settings.CurrentPage--;
            else if (_settings.CurrentPage == removePage) _settings.CurrentPage = Math.Max(0, removePage - 1);
            if (_selectedCardIndex >= baseSlot + 3) _selectedCardIndex -= 3;
            else if (_selectedCardIndex >= baseSlot) _selectedCardIndex = Math.Max(0, baseSlot - 1);
            foreach (var managed in _managed)
            {
                if (managed.SlotIndex >= baseSlot + 3) managed.SlotIndex -= 3;
            }
        }
        if (!changed) return false;
        var pageCountNow = Math.Max(1, _settings.Cards.Count / 3);
        _settings.CurrentPage = Math.Clamp(_settings.CurrentPage, 0, pageCountNow - 1);
        if (_selectedCardIndex < 0 || _selectedCardIndex >= _settings.Cards.Count
            || string.IsNullOrWhiteSpace(_settings.Cards[_selectedCardIndex].AppKey))
        {
            var pageBase = _settings.CurrentPage * 3;
            var chosen = -1;
            for (var i = 0; i < 3 && pageBase + i < _settings.Cards.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(_settings.Cards[pageBase + i].AppKey))
                {
                    chosen = pageBase + i;
                    break;
                }
            }
            if (chosen < 0)
            {
                chosen = Enumerable.Range(0, _settings.Cards.Count)
                    .FirstOrDefault(i => !string.IsNullOrWhiteSpace(_settings.Cards[i].AppKey), 0);
                _settings.CurrentPage = chosen / 3;
            }
            _selectedCardIndex = chosen;
            _state.SelectedCardIndex = _selectedCardIndex;
        }
        AppLog.Write($"PagesTrim: cards={_settings.Cards.Count} page={_settings.CurrentPage} selected={_selectedCardIndex}");
        return true;
    }

    private void RefreshRecentApps()
    {
        var visibleOrTracked = _windows.GetCandidates(includeMinimized: true);
        var allInstances = _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
        RefreshRecentAppsCore(visibleOrTracked, allInstances);
    }

    /// <summary>
    /// Tick-driven refresh. Building the list matches every catalog target
    /// against every candidate window (tens of milliseconds with ~120 targets),
    /// so skip it while the window set, bindings, selection and counters are
    /// unchanged. A periodic forced refresh picks up catalog changes.
    /// </summary>
    private void RefreshRecentAppsThrottled()
    {
        var nowPeriodic = DateTime.UtcNow;
        if ((nowPeriodic - _lastRecentPeriodicUtc).TotalSeconds < 4) return;
        _lastRecentPeriodicUtc = nowPeriodic;
        var candidatesStart = Stopwatch.GetTimestamp();
        var visibleOrTracked = _windows.GetCandidates(includeMinimized: true);
        var allInstances = _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
        RenderStats.RecentCandidateTicks += Stopwatch.GetTimestamp() - candidatesStart;
        RenderStats.RecentCandidateCount += allInstances.Count;
        var hash = new HashCode();
        hash.Add(_selectedCardIndex);
        hash.Add(_removingRecentKey ?? "");
        hash.Add(_modeSwitching);
        hash.Add(_view.IsRecentEditMode);
        hash.Add(AppCatalog.GetAllTargets().Length);
        foreach (var candidate in allInstances)
        {
            hash.Add(candidate.Handle);
            hash.Add(candidate.ProcessId);
            hash.Add(candidate.ProcessName ?? "");
            hash.Add(candidate.Title ?? "");
            hash.Add(candidate.ClassName ?? "");
        }
        foreach (var candidate in visibleOrTracked)
        {
            hash.Add(candidate.Handle);
        }
        foreach (var card in _settings.Cards)
        {
            hash.Add(card.AppKey ?? "");
            foreach (var bound in card.BoundApps ?? new List<string>())
            {
                hash.Add(bound);
            }
        }
        foreach (var managed in _managed)
        {
            hash.Add(managed.Handle);
            hash.Add(managed.SlotIndex);
            hash.Add(managed.Title ?? "");
            hash.Add(managed.IsMinimized);
        }
        foreach (var pair in _notificationCounts)
        {
            hash.Add(pair.Key);
            hash.Add(pair.Value);
        }
        foreach (var pair in _audioAlertCounts)
        {
            hash.Add(pair.Key);
            hash.Add(pair.Value);
        }
        var signature = hash.ToHashCode();
        if (signature == _lastRecentInputHash && (nowPeriodic - _lastRecentComputeUtc).TotalSeconds < 15)
        {
            return;
        }
        _lastRecentInputHash = signature;
        _lastRecentComputeUtc = nowPeriodic;
        RenderStats.RecentRefreshCount++;
        var start = Stopwatch.GetTimestamp();
        try
        {
            RefreshRecentAppsCore(visibleOrTracked, allInstances);
        }
        finally
        {
            RenderStats.RecentTicks += Stopwatch.GetTimestamp() - start;
        }
    }

    private void RefreshRecentAppsCore(List<WindowCandidate> visibleOrTracked, List<WindowCandidate> allInstances)
    {
        var targetLoopStart = Stopwatch.GetTimestamp();
        var previousIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _state.RecentApps)
        {
            var prior = AppCatalog.Get(item.Key);
            if (prior is not null) previousIdentities.Add(AppCatalog.AppIdentityKey(prior));
        }
        var activeTarget = _selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
            ? AppCatalog.Get(_settings.Cards[_selectedCardIndex].AppKey) : null;
        var activeIdentity = activeTarget is null ? "" : AppCatalog.AppIdentityKey(activeTarget);
        var removingTarget = string.IsNullOrEmpty(_removingRecentKey) ? null : AppCatalog.Get(_removingRecentKey);
        var removingIdentity = removingTarget is null ? "" : AppCatalog.AppIdentityKey(removingTarget);
        var targetsByIdentity = new Dictionary<string, List<ModeTarget>>(StringComparer.OrdinalIgnoreCase);
        var runningKeys = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in AppCatalog.GetAllTargets())
        {
            var identity = AppCatalog.AppIdentityKey(target);
            if (!targetsByIdentity.TryGetValue(identity, out var group))
            {
                group = new List<ModeTarget>();
                targetsByIdentity[identity] = group;
                runningKeys[identity] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            if (!group.Any(item => string.Equals(item.Key, target.Key, StringComparison.OrdinalIgnoreCase)))
                group.Add(target);
            if (visibleOrTracked.Any(candidate => ApplicationWindowResolver.IsMatch(target, candidate))
                || (previousIdentities.Contains(identity)
                    && allInstances.Any(candidate => ApplicationWindowResolver.IsMatch(target, candidate))))
                runningKeys[identity].Add(target.Key);
        }
        RenderStats.RecentTargetLoopTicks += Stopwatch.GetTimestamp() - targetLoopStart;
        foreach (var managed in _managed)
        {
            if (managed.SlotIndex < 0 || managed.SlotIndex >= _settings.Cards.Count || !_windows.IsAlive(managed)) continue;
            var key = _settings.Cards[managed.SlotIndex].AppKey;
            if (string.IsNullOrEmpty(key)) continue;
            var target = AppCatalog.Get(key);
            if (target is null) continue;
            var identity = AppCatalog.AppIdentityKey(target);
            if (!targetsByIdentity.TryGetValue(identity, out var group))
            {
                group = new List<ModeTarget>();
                targetsByIdentity[identity] = group;
                runningKeys[identity] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            if (!group.Any(item => string.Equals(item.Key, target.Key, StringComparison.OrdinalIgnoreCase)))
                group.Add(target);
            runningKeys[identity].Add(target.Key);
        }
        var items = new List<RecentAppItem>();
        var representatives = new List<(RecentAppItem Item, string Semantic, string Identity)>();
        var fixedKeys = new[] { "dsh", "edge" };
        foreach (var pair in targetsByIdentity)
        {
            var identity = pair.Key;
            var targets = pair.Value;
            var running = runningKeys[identity];
            if (running.Count == 0) continue;
            var repKey = "";
            var orderedSlots = Enumerable.Range(0, _settings.Cards.Count)
                .OrderBy(slot => slot == _selectedCardIndex ? 0 : 1)
                .ThenBy(slot => slot)
                .ToList();
            foreach (var slot in orderedSlots)
            {
                if (!_managed.Any(managed => managed.SlotIndex == slot && _windows.IsAlive(managed))) continue;
                var card = _settings.Cards[slot];
                foreach (var bound in card.BoundApps ?? new List<string>())
                {
                    if (!running.Contains(bound)) continue;
                    var boundTarget = AppCatalog.Get(bound);
                    if (boundTarget is not null
                        && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                    {
                        repKey = bound;
                        break;
                    }
                }
                if (repKey.Length > 0) break;
            }
            if (repKey.Length == 0)
            {
                foreach (var card in _settings.Cards)
                {
                    foreach (var bound in card.BoundApps ?? new List<string>())
                    {
                        if (!running.Contains(bound)) continue;
                        var boundTarget = AppCatalog.Get(bound);
                        if (boundTarget is not null
                            && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                        {
                            repKey = bound;
                            break;
                        }
                    }
                    if (repKey.Length > 0) break;
                }
            }
            if (repKey.Length == 0)
            {
                var runningTargets = targets.Where(item => running.Contains(item.Key)).ToList();
                repKey = runningTargets.FirstOrDefault(item => fixedKeys.Contains(item.Key, StringComparer.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.FirstOrDefault(item => string.Equals(item.Key, "clash", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.FirstOrDefault(item => string.Equals(item.Key, "explorer", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.FirstOrDefault(item => string.Equals(item.Key, "notepad", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? runningTargets.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).FirstOrDefault()?.Key
                    ?? "";
            }
            var target = AppCatalog.Get(repKey);
            if (target is null) continue;
            var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
            var handlesStart = Stopwatch.GetTimestamp();
            var instanceHandles = GetAppDisplayInstanceHandles(target.Key, allInstances);
            RenderStats.RecentHandleTicks += Stopwatch.GetTimestamp() - handlesStart;
            var item = new RecentAppItem
            {
                Key = target.Key,
                Title = target.Label,
                Icon = target.Icon,
                AppIcon = AppCatalog.GetAppIconSource(target.Key),
                Accent = visual.Accent,
                IsFixed = fixedKeys.Contains(target.Key, StringComparer.OrdinalIgnoreCase),
                InstanceCount = instanceHandles.Count,
                NotificationCount = GetNotificationCount(target),
                AudioAlertCount = GetAudioAlertCount(target),
                IsActive = activeIdentity.Length > 0
                    && string.Equals(identity, activeIdentity, StringComparison.OrdinalIgnoreCase),
                IsClosing = removingIdentity.Length > 0
                    && string.Equals(identity, removingIdentity, StringComparison.OrdinalIgnoreCase),
            };
            if (item.InstanceCount == 0) continue;
            representatives.Add((item, SemanticBucket(target), identity));
        }
        foreach (var item in representatives.Where(entry => entry.Item.IsFixed)
                     .OrderBy(entry => Array.FindIndex(fixedKeys, key => string.Equals(key, entry.Item.Key, StringComparison.OrdinalIgnoreCase))))
        {
            items.Add(item.Item);
        }
        foreach (var item in representatives.Where(entry => !entry.Item.IsFixed)
                     .OrderBy(entry => SemanticRank(entry.Semantic))
                     .ThenBy(entry => entry.Item.Key, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(item.Item);
        }
        _state.RecentApps = items.Take(20).ToList();
        if (_view.IsRecentEditMode && _state.RecentApps.Count == 0)
        {
            _view.ExitRecentEditMode();
        }
        var recentSignature = string.Join("|", _state.RecentApps.Select(item => $"{item.Key}#{item.InstanceCount}#{(item.IsClosing ? "closing" : "ready")}#n{item.NotificationCount}#a{item.AudioAlertCount}"));
        if (!string.Equals(_lastRecentSignature, recentSignature, StringComparison.Ordinal))
        {
            _lastRecentSignature = recentSignature;
            AppLog.Write("RecentApps: " + (_state.RecentApps.Count == 0 ? "(none)" : string.Join(", ", _state.RecentApps.Select(item => $"{item.Title}[{item.Key}]x{item.InstanceCount}" + (item.IsClosing ? ":closing" : "") + (item.AudioAlertCount > 0 ? $":alert{item.AudioAlertCount}" : "") + (item.NotificationCount > 0 ? $":notify{item.NotificationCount}" : "")))));
        }
    }

    /// <summary>
    /// Collect every live top-level window belonging to the application identity:
    /// managed cards, parked/focus-hidden windows, tracked background windows and
    /// untracked hidden instances of the same executable/AUMID.
    /// </summary>
    private List<IntPtr> GetAppInstanceHandles(string key, List<WindowCandidate>? candidates = null)
    {
        var target = AppCatalog.Get(key);
        var result = new HashSet<IntPtr>();
        if (target is null) return new List<IntPtr>();
        candidates ??= _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
        foreach (var candidate in candidates)
        {
            if (ApplicationWindowResolver.IsMatch(target, candidate) && Native.IsWindow(candidate.Handle))
            {
                result.Add(candidate.Handle);
            }
        }
        // A managed handle is authoritative even if an unusual wrapper failed the
        // generic candidate filter. Never close our own process.
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed) || managed.ProcessId == (uint)Environment.ProcessId) continue;
            if (result.Contains(managed.Handle)) continue;
            var managedCandidate = new WindowCandidate
            {
                Handle = managed.Handle,
                ProcessId = managed.ProcessId,
                Title = managed.Title,
                ClassName = managed.ClassName,
                ProcessName = managed.ProcessName,
                AppUserModelId = WindowIdentityReader.GetAppUserModelId(managed.Handle),
                ImagePath = WindowIdentityReader.GetProcessPath(managed.ProcessId),
            };
            var cardMatches = !_modeSwitching
                && managed.SlotIndex >= 0
                && managed.SlotIndex < _settings.Cards.Count
                && string.Equals(_settings.Cards[managed.SlotIndex].AppKey, key, StringComparison.OrdinalIgnoreCase);
            if (ApplicationWindowResolver.IsMatch(target, managedCandidate) || cardMatches)
            {
                result.Add(managed.Handle);
            }
        }
        return result.ToList();
    }

    /// <summary>All live top-level windows of the same application identity, including alias targets.</summary>
    private List<IntPtr> GetAppIdentityInstanceHandles(string key, List<WindowCandidate>? candidates = null)
    {
        var target = AppCatalog.Get(key);
        if (target is null) return new List<IntPtr>();
        var identity = AppCatalog.AppIdentityKey(target);
        var result = new HashSet<IntPtr>();
        foreach (var candidateTarget in AppCatalog.GetAllTargets())
        {
            if (!string.Equals(AppCatalog.AppIdentityKey(candidateTarget), identity, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            foreach (var handle in GetAppInstanceHandles(candidateTarget.Key, candidates))
            {
                result.Add(handle);
            }
        }
        foreach (var handle in GetAppInstanceHandles(key, candidates))
        {
            result.Add(handle);
        }
        return result.ToList();
    }

    /// <summary>
    /// Windows the user can meaningfully cycle through for an identity. When a
    /// high-confidence main window is identifiable (for example Weixin's
    /// "Weixin" window versus its "Photos and Videos" helper), keep only that
    /// main window and its peer main windows; otherwise keep all instances.
    /// </summary>
    private List<IntPtr> GetAppDisplayInstanceHandles(string key, List<WindowCandidate>? candidates = null)
    {
        var target = AppCatalog.Get(key);
        if (target is null) return new List<IntPtr>();
        var identity = AppCatalog.AppIdentityKey(target);
        candidates ??= _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
        var groupTargets = AppCatalog.GetAllTargets()
            .Where(item => string.Equals(AppCatalog.AppIdentityKey(item), identity, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ranked = new List<(IntPtr Handle, int Rank)>();
        var seen = new HashSet<IntPtr>();
        foreach (var candidate in candidates)
        {
            var bestRank = -1;
            foreach (var groupTarget in groupTargets)
            {
                if (!ApplicationWindowResolver.IsMatch(groupTarget, candidate)) continue;
                bestRank = Math.Max(bestRank, ApplicationWindowResolver.TieRank(groupTarget, candidate));
            }
            if (bestRank >= 0 && seen.Add(candidate.Handle))
                ranked.Add((candidate.Handle, bestRank));
        }
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed) || seen.Contains(managed.Handle)) continue;
            var managedCandidate = new WindowCandidate
            {
                Handle = managed.Handle,
                ProcessId = managed.ProcessId,
                Title = managed.Title,
                ClassName = managed.ClassName,
                ProcessName = managed.ProcessName,
                AppUserModelId = WindowIdentityReader.GetAppUserModelId(managed.Handle),
                ImagePath = WindowIdentityReader.GetProcessPath(managed.ProcessId),
            };
            var bestRank = -1;
            foreach (var groupTarget in groupTargets)
            {
                if (!ApplicationWindowResolver.IsMatch(groupTarget, managedCandidate)) continue;
                bestRank = Math.Max(bestRank, ApplicationWindowResolver.TieRank(groupTarget, managedCandidate));
            }
            if (bestRank >= 0)
            {
                ranked.Add((managed.Handle, bestRank));
                seen.Add(managed.Handle);
            }
        }
        if (ranked.Count == 0) return new List<IntPtr>();
        var maxRank = ranked.Max(item => item.Rank);
        if (maxRank >= 6)
        {
            return ranked.Where(item => item.Rank == maxRank).Select(item => item.Handle).ToList();
        }
        return ranked.Select(item => item.Handle).ToList();
    }

    private static string SemanticBucket(ModeTarget target)
    {
        var semantic = target.ProcessPatterns.FirstOrDefault() ?? target.Key;
        if (semantic.Contains("msedge", StringComparison.OrdinalIgnoreCase)) return "edge";
        if (semantic.Contains("deepseek", StringComparison.OrdinalIgnoreCase)) return "dsh";
        if (semantic.Contains("clash", StringComparison.OrdinalIgnoreCase) || semantic.Contains("verge", StringComparison.OrdinalIgnoreCase)) return "clash";
        if (semantic.Contains("explorer", StringComparison.OrdinalIgnoreCase)) return "explorer";
        if (semantic.Contains("code", StringComparison.OrdinalIgnoreCase)) return "code";
        if (semantic.Contains("notepad", StringComparison.OrdinalIgnoreCase)) return "notepad";
        if (semantic.Contains("powershell", StringComparison.OrdinalIgnoreCase) || semantic.Contains("cmd", StringComparison.OrdinalIgnoreCase)) return "terminal";
        return semantic.ToLowerInvariant();
    }

    private static int SemanticRank(string semantic) => semantic switch
    {
        "clash" => 0,
        "explorer" => 1,
        "terminal" => 2,
        "code" => 3,
        "notepad" => 4,
        _ => 10,
    };

    private static void AddRecentItem(List<RecentAppItem> items, string key, bool isFixed = false)
    {
        var target = AppCatalog.Get(key);
        if (target is null)
        {
            return;
        }
        var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
        items.Add(new RecentAppItem
        {
            Key = target.Key,
            Title = target.Label,
            Icon = target.Icon,
            AppIcon = AppCatalog.GetAppIconSource(target.Key),
            Accent = visual.Accent,
            IsFixed = isFixed,
        });
    }

    private void OpenRecentApp(string key)
    {
        if (!string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在关闭应用，请稍候再试");
            return;
        }
        var target = AppCatalog.Get(key);
        if (target is null)
        {
            return;
        }
        AppLog.Write($"RecentApp: key={key} selected={_selectedCardIndex} view={_viewMode} page={_settings.CurrentPage} cards=[{CardsSummary()}]");
        var homeIndex = FindHomeCard(key);
        var boundKey = key;
        if (homeIndex < 0)
        {
            var identityHome = FindHomeCardByIdentity(key, out var identityBoundKey);
            if (identityHome >= 0)
            {
                homeIndex = identityHome;
                boundKey = identityBoundKey;
            }
        }
        if (homeIndex >= 0)
        {
            var liveManaged = _managed.Any(item => item.SlotIndex == homeIndex && _windows.IsAlive(item));
            if (!liveManaged)
            {
                var liveIdentityHome = FindIdentityManagedHome(boundKey, homeIndex);
                if (liveIdentityHome >= 0)
                {
                    AppLog.Write($"RecentApp: key={key} dead-home={homeIndex} -> identity-home={liveIdentityHome}");
                    homeIndex = liveIdentityHome;
                    boundKey = FindIdentityBoundKey(homeIndex, key);
                }
            }
            var instanceCount = GetAppDisplayInstanceHandles(boundKey).Count;
            if (instanceCount > 1)
            {
                CycleRecentAppInstance(key, homeIndex, boundKey);
                return;
            }
            AppLog.Write($"RecentApp: key={key} homeSlot={homeIndex} boundKey={boundKey} instances={instanceCount} action=dispatch");
            ActivateBoundApp(homeIndex, boundKey, fromRecent: true);
            return;
        }
        // Opening a running/fixed application that has no card yet follows the
        // capacity policy in the highlighted card context of the current screen.
        AppLog.Write($"RecentApp: key={key} homeSlot=-1 action=place-from-recent highlighted={_selectedCardIndex} page={_settings.CurrentPage}");
        PlaceNewApp(key, fromButton: false, sourceSlot: -1, highlightedForPlacement: _selectedCardIndex, origin: "recent");
    }

    private int FindIdentityManagedHome(string key, int excludeSlot)
    {
        var target = AppCatalog.Get(key);
        if (target is null) return -1;
        var identity = AppCatalog.AppIdentityKey(target);
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            if (i == excludeSlot) continue;
            if (!_managed.Any(item => item.SlotIndex == i && _windows.IsAlive(item))) continue;
            foreach (var bound in _settings.Cards[i].BoundApps ?? new List<string>())
            {
                var boundTarget = AppCatalog.Get(bound);
                if (boundTarget is not null
                    && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }
        return -1;
    }

    private string FindIdentityBoundKey(int slot, string key)
    {
        if (slot < 0 || slot >= _settings.Cards.Count) return key;
        var target = AppCatalog.Get(key);
        if (target is null) return key;
        var identity = AppCatalog.AppIdentityKey(target);
        var card = _settings.Cards[slot];
        var appTarget = AppCatalog.Get(card.AppKey);
        if (appTarget is not null
            && string.Equals(AppCatalog.AppIdentityKey(appTarget), identity, StringComparison.OrdinalIgnoreCase))
            return card.AppKey;
        foreach (var bound in card.BoundApps ?? new List<string>())
        {
            var boundTarget = AppCatalog.Get(bound);
            if (boundTarget is not null
                && string.Equals(AppCatalog.AppIdentityKey(boundTarget), identity, StringComparison.OrdinalIgnoreCase))
                return bound;
        }
        return key;
    }

    private void CycleRecentAppInstance(string key, int homeSlot, string boundKey)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍后再试");
            return;
        }
        var target = AppCatalog.Get(boundKey) ?? AppCatalog.Get(key);
        if (target is null) return;
        var instances = GetAppDisplayInstanceHandles(boundKey);
        if (instances.Count <= 1)
        {
            ActivateBoundApp(homeSlot, boundKey, fromRecent: true);
            return;
        }
        var current = _managed.FirstOrDefault(item => item.SlotIndex == homeSlot && _windows.IsAlive(item))?.Handle ?? IntPtr.Zero;
        var ordered = instances.OrderBy(handle => handle.ToInt64()).ToList();
        var index = ordered.IndexOf(current);
        var next = ordered[(index + 1) % ordered.Count];
        if (next == current) return;
        _preferredInstanceHandle = next;
        _preferredInstanceKey = boundKey;
        _preferredInstanceSlot = homeSlot;
        var card = _settings.Cards[homeSlot];
        var topChanged = !string.Equals(card.AppKey, boundKey, StringComparison.OrdinalIgnoreCase);
        AppLog.Write($"RecentCycle: key={key} homeSlot={homeSlot} boundKey={boundKey} current=0x{current.ToInt64():X} next=0x{next.ToInt64():X} instances={ordered.Count}");
        if (topChanged)
        {
            ActivateBoundApp(homeSlot, boundKey, fromRecent: false);
            return;
        }
        if (_viewMode == "detail") ExitToDesktop("three");
        _selectedCardIndex = homeSlot;
        _settings.CurrentPage = homeSlot / 3;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        _ = ApplyConfigurationAsync("正在切换应用实例…", "已切换应用实例", activateSelected: true, launchSlot: homeSlot);
    }

    private void OpenRecentAppNewInstance(string key)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍后再试");
            return;
        }
        var target = AppCatalog.Get(key);
        if (target is null) return;
        var launchKey = key;
        var launchTarget = target;
        var identityHome = FindHomeCardByIdentity(key, out var boundKey);
        if (identityHome >= 0 && AppCatalog.Get(boundKey) is { } boundTarget)
        {
            launchKey = boundKey;
            launchTarget = boundTarget;
        }
        var beforeHandles = new HashSet<IntPtr>(GetAppDisplayInstanceHandles(key));
        var before = beforeHandles.Count;
        AppLog.Write($"RecentNewInstance: key={key} launchKey={launchKey} label={launchTarget.Label} existing={before} action=launch");
        if (!TryLaunch(launchTarget, launchToken: null, allowNewInstance: true))
        {
            SetBottomStatus(Loc.F("无法创建“{0}”新实例", launchTarget.Label), 6000);
            AppLog.Write($"RecentNewInstance: launch-failed key={key} launchKey={launchKey}");
            return;
        }
        SetBottomStatus(Loc.F("正在创建“{0}”新实例…", launchTarget.Label), 4000);
        _ = ReportNewInstanceAsync(key, launchTarget.Label, beforeHandles);
    }

    private async Task ReportNewInstanceAsync(string key, string label, HashSet<IntPtr> beforeHandles)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(200);
            var afterHandles = GetAppDisplayInstanceHandles(key);
            var created = afterHandles.FirstOrDefault(handle => !beforeHandles.Contains(handle));
            if (created != IntPtr.Zero)
            {
                AppLog.Write($"RecentNewInstance: created key={key} before={beforeHandles.Count} after={afterHandles.Count} hwnd=0x{created.ToInt64():X}");
                SetBottomStatus(Loc.F("已创建“{0}”新实例", label), 4000);
                TryAttachCreatedInstance(key, created);
                return;
            }
        }
        var finalCount = GetAppDisplayInstanceHandles(key).Count;
        AppLog.Write($"RecentNewInstance: no-new-window key={key} before={beforeHandles.Count} after={finalCount}");
        SetBottomStatus(Loc.F("“{0}”未创建新窗口（可能不支持多实例）", label), 6000);
    }

    private void TryAttachCreatedInstance(string key, IntPtr handle)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        var target = AppCatalog.Get(key);
        if (target is null || !Native.IsWindow(handle)) return;
        var home = FindHomeCard(key);
        var boundKey = key;
        if (home < 0)
        {
            var identityHome = FindHomeCardByIdentity(key, out var identityBoundKey);
            if (identityHome >= 0)
            {
                home = identityHome;
                boundKey = identityBoundKey;
            }
        }
        if (home < 0) return;
        var card = _settings.Cards[home];
        if (!string.Equals(card.AppKey, boundKey, StringComparison.OrdinalIgnoreCase)) return;
        if (GetAppDisplayInstanceHandles(boundKey).Count <= 1) return;
        _preferredInstanceHandle = handle;
        _preferredInstanceKey = boundKey;
        _preferredInstanceSlot = home;
        AppLog.Write($"RecentNewInstance: attach-to-card key={boundKey} slot={home} hwnd=0x{handle.ToInt64():X}");
        _ = ApplyConfigurationAsync("正在打开新实例…", "已创建新实例", activateSelected: true, launchSlot: home);
    }

    private void OpenAppCatalog()
    {
        if (_appCatalogWindow is not null)
        {
            if (_appCatalogWindow.IsLoaded && _appCatalogWindow.IsVisible)
            {
                _appCatalogWindow.Topmost = true;
                _appCatalogWindow.Activate();
                _appCatalogWindow.Focus();
                AppLog.Write("AppCatalog: activate existing");
                return;
            }
            AppLog.Write("AppCatalog: discard stale window");
            try { _appCatalogWindow.Close(); } catch { }
            _appCatalogWindow = null;
        }
        var apps = InstalledAppService.GetAll();
        var window = new AppCatalogWindow(apps, app =>
        {
            AppLog.Write("AppCatalog: " + app.Name + " | " + app.AppId);
            try
            {
                OpenFromAppCatalog(app);
            }
            catch (Exception error)
            {
                AppLog.Write("AppCatalog launch error: " + error.Message);
            }
        });
        _appCatalogWindow = window;
        _view.SetOverlayInputBlocked(true);
        window.Closing += (_, _) =>
        {
            if (ReferenceEquals(_appCatalogWindow, window))
            {
                _appCatalogWindow = null;
                _view.SetOverlayInputBlocked(false);
            }
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_appCatalogWindow, window))
            {
                _appCatalogWindow = null;
                _view.SetOverlayInputBlocked(false);
            }
        };
        window.Show();
        window.Activate();
        AppLog.Write($"AppCatalog: open apps={apps.Count}");
    }

    private void OpenFromAppCatalog(InstalledAppInfo app)
    {
        if (_exiting || string.IsNullOrWhiteSpace(app?.AppId)) return;
        if (_modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍候再试");
            return;
        }
        // App catalog is the same "recent/global" entry context as the recent-app
        // dock: no specific card button owns the click. Use the single placement
        // planner so capacity, fixed ownership, current page, spill-to-next-screen
        // and full rejection rules apply identically. Never launch directly here.
        AppCatalog.AddInstalledTarget(app);
        if (!PlaceNewApp(app.AppId, fromButton: false, sourceSlot: -1,
                highlightedForPlacement: _selectedCardIndex, origin: "catalog"))
        {
            AppLog.Write("AppCatalog placement rejected: " + app.Name + " | " + app.AppId);
        }
    }

    /// <summary>
    /// Launch one app through the normal placement path and report whether a
    /// matching top-level window is actually attached to a card. The result is
    /// written to carddesk.log with the AdoptCheck: prefix so adaptation work
    /// can inspect both the adopted window and any unmanaged candidates.
    /// </summary>
    private async Task RunAdoptCheckAsync(string rawQuery)
    {
        var query = (rawQuery ?? "").Trim();
        ModeTarget? target = null;
        InstalledAppInfo? installed = null;
        if (query.Length > 0)
        {
            target = AppCatalog.GetAllTargets().FirstOrDefault(item =>
                string.Equals(item.Key, query, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Label, query, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                installed = InstalledAppService.GetAll().FirstOrDefault(item =>
                    string.Equals(item.AppId, query, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase));
                if (installed is not null)
                {
                    AppCatalog.AddInstalledTarget(installed);
                    target = AppCatalog.Get(installed.AppId);
                }
            }
        }
        if (target is null)
        {
            AppLog.Write($"AdoptCheck: result=NOT_FOUND query={query}");
        SetBottomStatus(Loc.F("接管检查：未找到应用 {0}", query), 6000);
            return;
        }

        var checkTarget = target;
        var patterns = string.Join(",", checkTarget.ProcessPatterns ?? Array.Empty<string>());
        AppLog.Write($"AdoptCheck: begin query={query} key={checkTarget.Key} label={checkTarget.Label} launchPath={checkTarget.LaunchPath ?? ""} patterns=[{patterns}] executableHint={AppCatalog.ResolveExecutableHint(checkTarget) ?? ""}");
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            AppLog.Write($"AdoptCheck: result=BUSY key={checkTarget.Key} label={checkTarget.Label} query={query} modeSwitching={_modeSwitching} exiting={_exiting} removingRecent={!string.IsNullOrEmpty(_removingRecentKey)}");
            SetBottomStatus("接管检查：当前正在切换或关闭应用，请稍后重试", 6000);
            return;
        }

        var baselineHandles = new HashSet<IntPtr>(_windows.GetCandidates(includeMinimized: true).Select(item => item.Handle));
        var baselineManaged = new HashSet<IntPtr>(_managed.Select(item => item.Handle));
        var started = DateTime.UtcNow;
        if (!PlaceNewApp(checkTarget.Key, fromButton: false, sourceSlot: -1,
                highlightedForPlacement: _selectedCardIndex, origin: "adoptcheck"))
        {
            AppLog.Write($"AdoptCheck: result=PLACEMENT_REJECTED key={checkTarget.Key} label={checkTarget.Label} query={query}");
            SetBottomStatus(Loc.F("接管检查：无法为 {0} 分配卡片", checkTarget.Label), 7000);
            return;
        }

        ManagedWindow? adopted = null;
        WindowCandidate? adoptedCandidate = null;
        var deadline = started.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(200);
            // Wait until ApplyConfigurationAsync finishes replacing the old card
            // window. Before that point the previous app's ManagedWindow can
            // still sit in the target slot and must not be reported as the new app.
            if (_modeSwitching)
            {
                continue;
            }
            var candidates = _windows.GetCandidates(includeMinimized: true);
            var matches = candidates.Where(item =>
                ApplicationWindowResolver.Score(checkTarget, item) >= ApplicationWindowResolver.MinimumMatchScore).ToList();
            adopted = _managed.FirstOrDefault(item => _windows.IsAlive(item)
                && matches.Any(candidate => candidate.Handle == item.Handle));
            if (adopted is null)
            {
                var homeSlot = FindHomeCard(checkTarget.Key);
                if (homeSlot >= 0 && homeSlot < _settings.Cards.Count
                    && string.Equals(_settings.Cards[homeSlot].AppKey, checkTarget.Key, StringComparison.OrdinalIgnoreCase))
                {
                    // Launch-ancestry fallback: only accept a window attached after
                    // this check began, never a pre-existing managed window that is
                    // waiting to be detached from the slot.
                    adopted = _managed.FirstOrDefault(item => _windows.IsAlive(item)
                        && item.SlotIndex == homeSlot
                        && !baselineManaged.Contains(item.Handle));
                }
            }
            if (adopted is not null)
            {
                adoptedCandidate = candidates.FirstOrDefault(candidate => candidate.Handle == adopted.Handle);
                break;
            }
        }

        var elapsed = (int)(DateTime.UtcNow - started).TotalMilliseconds;
        if (adopted is not null)
        {
            var card = adopted.SlotIndex >= 0 && adopted.SlotIndex < _settings.Cards.Count
                ? _settings.Cards[adopted.SlotIndex]
                : null;
            var score = adoptedCandidate is null ? -1 : ApplicationWindowResolver.Score(checkTarget, adoptedCandidate);
            AppLog.Write($"AdoptCheck: result=ADOPTED query={query} key={checkTarget.Key} label={checkTarget.Label} slot={adopted.SlotIndex} page={_settings.CurrentPage} cardKey={card?.AppKey ?? ""} hwnd=0x{adopted.Handle.ToInt64():X} class={adopted.ClassName} pid={adopted.ProcessId} process={adopted.ProcessName} title={adopted.Title} customChrome={adopted.CustomChrome} cropTitlebar={adopted.CropTitlebar} cropDip={adopted.CropTitlebarDip:0.##} fitClient={adopted.FitClientToTarget} originalStyle=0x{adopted.OriginalStyle:X} resolverScore={score} elapsedMs={elapsed}");
        SetBottomStatus(Loc.F("接管检查：{0} 已接管（slot {1}）", checkTarget.Label, adopted.SlotIndex), 8000);
            return;
        }

        var finalCandidates = _windows.GetCandidates(includeMinimized: true);
        var finalMatches = finalCandidates.Where(item =>
            ApplicationWindowResolver.Score(checkTarget, item) >= ApplicationWindowResolver.MinimumMatchScore).ToList();
        var home = FindHomeCard(checkTarget.Key);
        var activeKey = home >= 0 && home < _settings.Cards.Count ? _settings.Cards[home].AppKey : "";
        var slotManaged = home >= 0 && _managed.Any(item => item.SlotIndex == home && _windows.IsAlive(item));
        var likely = new List<WindowCandidate>();
        foreach (var candidate in finalCandidates)
        {
            if (baselineHandles.Contains(candidate.Handle)
                && !finalMatches.Any(match => match.Handle == candidate.Handle)
                && !ProcessMatchesTarget(candidate, checkTarget))
            {
                continue;
            }
            likely.Add(candidate);
        }
        foreach (var candidate in finalMatches)
        {
            if (!likely.Contains(candidate)) likely.Add(candidate);
        }
        var summary = string.Join("; ", likely.Take(8).Select(candidate =>
            $"hwnd=0x{candidate.Handle.ToInt64():X} class={candidate.ClassName} pid={candidate.ProcessId} process={candidate.ProcessName} title={TruncateText(candidate.Title, 80)} aumid={candidate.AppUserModelId} score={ApplicationWindowResolver.Score(checkTarget, candidate)} managed={_managed.Any(item => item.Handle == candidate.Handle && _windows.IsAlive(item))} elevated={Native.IsWindowElevated(candidate.Handle)} new={!baselineHandles.Contains(candidate.Handle)}"));
        AppLog.Write($"AdoptCheck: result=NOT_ADOPTED query={query} key={checkTarget.Key} label={checkTarget.Label} elapsedMs={elapsed} homeSlot={home} cardKey={activeKey} slotManaged={slotManaged} switching={_modeSwitching} candidates=[{summary}]");
        SetBottomStatus(Loc.F("接管检查：{0} 未被接管（详见日志）", checkTarget.Label), 8000);
    }

    private static bool ProcessMatchesTarget(WindowCandidate candidate, ModeTarget target)
    {
        var process = NormalizeProcessName(candidate.ProcessName);
        if (process.Length == 0) return false;
        foreach (var raw in target.ProcessPatterns ?? Array.Empty<string>())
        {
            var pattern = NormalizeProcessName(raw);
            if (pattern.Length >= 2 && (process == pattern || process.Contains(pattern, StringComparison.Ordinal)))
            {
                return true;
            }
        }
        return false;
    }

    private static string NormalizeProcessName(string? name)
    {
        var value = (name ?? "").Trim().ToLowerInvariant();
        return value.EndsWith(".exe", StringComparison.Ordinal) ? value.Substring(0, value.Length - 4) : value;
    }

    private static string TruncateText(string? text, int maxLength)
    {
        var value = text ?? "";
        return value.Length <= maxLength ? value : value.Substring(0, maxLength) + "…";
    }

    /// <summary>
    /// Non-destructive inventory of every installed app target. It records the
    /// launch path, resolved executable hint and process patterns so dynamic
    /// auditing can be planned in batches without launching admin/installer
    /// entries blindly.
    /// </summary>
    private void RunStaticAdoptAudit()
    {
        var apps = InstalledAppService.GetAll();
        var lines = new List<string> { "Name\tAppId\tKind\tLaunchPath\tExecutableHint\tPatterns" };
        var uwp = 0;
        var exe = 0;
        var shell = 0;
        foreach (var app in apps)
        {
            AppCatalog.AddInstalledTarget(app);
            var target = AppCatalog.Get(app.AppId);
            var launchPath = target?.LaunchPath ?? "";
            var hint = target is null ? "" : AppCatalog.ResolveExecutableHint(target) ?? "";
            var patterns = target is null ? "" : string.Join(",", target.ProcessPatterns ?? Array.Empty<string>());
            var kind = (app.AppId ?? "").Contains('!') ? "uwp"
                : (hint.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || launchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "exe" : "shell");
            if (kind == "uwp") uwp++;
            else if (kind == "exe") exe++;
            else shell++;
            lines.Add($"{AuditCell(app.Name)}\t{AuditCell(app.AppId)}\t{kind}\t{AuditCell(launchPath)}\t{AuditCell(hint)}\t{AuditCell(patterns)}");
        }
        var reportDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CardDesk");
        Directory.CreateDirectory(reportDir);
        var report = Path.Combine(reportDir, "adopt-audit-static.tsv");
        File.WriteAllLines(report, lines, new System.Text.UTF8Encoding(false));
        AppLog.Write($"AdoptAudit: static total={apps.Count} uwp={uwp} exe={exe} shell={shell} report={report}");
        SetBottomStatus(Loc.F("静态审计：{0} 个应用（UWP {1} / EXE {2} / Shell {3}）", apps.Count, uwp, exe, shell), 8000);
    }

    private static string AuditCell(string? value)
    {
        return (value ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

    private void MonitorAppMessages()
    {
        if ((DateTime.UtcNow - _lastTitleMonitorUtc).TotalSeconds < 2)
        {
            return;
        }
        _lastTitleMonitorUtc = DateTime.UtcNow;
        var candidates = _windows.GetCandidates(includeMinimized: false);
        var alive = new HashSet<IntPtr>();
        foreach (var candidate in candidates)
        {
            var process = (candidate.ProcessName ?? "").ToLowerInvariant();
            var isWechat = process.Contains("wechat") || process.Contains("weixin");
            var isQq = process == "qq" || process == "qqnt";
            if (!isWechat && !isQq)
            {
                continue;
            }
            alive.Add(candidate.Handle);
            if (_lastWindowTitles.TryGetValue(candidate.Handle, out var oldTitle) && oldTitle == candidate.Title)
            {
                continue;
            }
            _lastWindowTitles[candidate.Handle] = candidate.Title;
            if (string.IsNullOrWhiteSpace(candidate.Title)
                || !Regex.IsMatch(candidate.Title, @"[\(\[]\s*\d+\s*[\)\]]|\d+\s*条|未读|新消息"))
            {
                continue;
            }
            AddMessage(isWechat ? "微信" : "QQ", candidate.Title.Trim());
        }
        if (_lastWindowTitles.Count > 128)
        {
            foreach (var handle in _lastWindowTitles.Keys.Where(handle => !alive.Contains(handle)).ToList())
            {
                _lastWindowTitles.Remove(handle);
            }
        }
    }

    private void MonitorNotifications()
    {
        var snapshot = _notificationService.Poll();
        if (snapshot is null) return;
        if (!string.Equals(_lastNotificationStatus, snapshot.Status, StringComparison.Ordinal))
        {
            _lastNotificationStatus = snapshot.Status;
            AppLog.Write($"Notification: status={snapshot.Status} active={snapshot.Items.Count}");
        }
        var supported = snapshot.Items.Where(item => item.Kind != NotificationAppKind.Other).ToList();
        var firstSnapshot = !_notificationBaselineReady;
        if (firstSnapshot)
        {
            _notificationBaselineReady = true;
            foreach (var item in supported)
            {
                _seenNotificationKeys.Add(item.Key);
            }
        }
        else
        {
            foreach (var item in supported)
            {
                if (!_seenNotificationKeys.Add(item.Key)) continue;
                AddMessage(NotificationMonitorService.Label(item.Kind), BuildNotificationText(item));
                AppLog.Write($"Notification: new kind={item.Kind} source={item.DisplayName} titleLength={item.Title.Length}");
            }
        }
        var changed = false;
        foreach (var kind in new[] { NotificationAppKind.WeChat, NotificationAppKind.WeCom, NotificationAppKind.DingTalk })
        {
            var count = supported.Count(item => item.Kind == kind);
            if (_notificationCounts.GetValueOrDefault(kind) == count) continue;
            _notificationCounts[kind] = count;
            changed = true;
        }
        if (_seenNotificationKeys.Count > 512)
        {
            var activeKeys = new HashSet<string>(supported.Select(item => item.Key), StringComparer.Ordinal);
            _seenNotificationKeys.RemoveWhere(key => !activeKeys.Contains(key));
        }
        if (changed)
        {
            RefreshRecentApps();
            _view.RefreshShell();
        }
    }

    private static string BuildNotificationText(DesktopNotification item)
    {
        var title = (item.Title ?? "").Trim();
        var body = (item.Body ?? "").Trim();
        var text = title.Length > 0 && body.Length > 0
            ? title + "：" + body
            : title.Length > 0 ? title : body;
        if (text.Length == 0) text = Loc.T("新通知");
        if (text.Length > 240) text = text[..240] + "…";
        return text;
    }

    private void MonitorAudioAlerts()
    {
        var now = DateTime.UtcNow;
        if (now < _nextAudioPollUtc) return;
        _nextAudioPollUtc = now.AddMilliseconds(100);
        var processes = new List<System.Diagnostics.Process>();
        try
        {
            processes.AddRange(Process.GetProcessesByName("Weixin"));
            processes.AddRange(Process.GetProcessesByName("WeChat"));
            var pids = new List<int>();
            var signatureParts = new List<string>();
            foreach (var process in processes)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        pids.Add(process.Id);
                        signatureParts.Add(process.Id.ToString(CultureInfo.InvariantCulture));
                    }
                }
                catch { }
            }
            signatureParts.Sort(StringComparer.Ordinal);
            var signature = string.Join(",", signatureParts);
            if (!string.Equals(signature, _lastAudioWatchedSignature, StringComparison.Ordinal))
            {
                _lastAudioWatchedSignature = signature;
                _audioMonitor.SetWatchedPids(pids);
                AppLog.Write("Audio: watching Weixin pids=" + (signature.Length == 0 ? "(none)" : signature));
            }
            if (pids.Count == 0)
            {
                _lastAudioPollState = false;
                _nextAudioPollUtc = now.AddSeconds(3);
                _wechatAudioDetector.Reset();
                _wechatAudioCapture.Reset();
                EndWeChatVoiceAlert();
                return;
            }
            _nextAudioPollUtc = now.AddMilliseconds(150);
            var foreground = IsWeChatForeground(pids);
            if (foreground)
            {
                // 微信窗口在前台时用户正在查看对话，不应累计底部提醒次数。
                _audioMonitor.Poll(discard: true);
                _wechatAudioDetector.Reset();
                _wechatAudioCapture.Poll(gateActive: false);
                _wechatAudioCapture.Reset();
                EndWeChatVoiceAlert();
                return;
            }
            _audioMonitor.Poll(discard: true);
            if (_wechatAudioDetector.IsVoiceActive)
            {
                _wechatAudioCapture.Poll(gateActive: true);
            }
            var frame = _wechatAudioDetector.IsVoiceActive
                ? null
                : _wechatAudioCapture.Poll(gateActive: _audioMonitor.AnyActive);
            if (frame is not null)
            {
                var analysis = _wechatAudioCapture.LatestAnalysis!;
                var decisionFrame = new WeChatAudioFrame(
                    analysis.LowEnergy,
                    analysis.MidEnergy,
                    analysis.HighEnergy,
                    analysis.TotalEnergy,
                    analysis.SpectralCentroidHz,
                    analysis.SpectralBandwidthHz,
                    analysis.Fingerprint);
                var analysisMode = _wechatAudioCapture.CaptureMode;
                if (!string.Equals(analysisMode, _lastWeChatAnalysisMode, StringComparison.Ordinal))
                {
                    _lastWeChatAnalysisMode = analysisMode;
                    AppLog.Write("Audio: spectrum capture mode=" + analysisMode
                        + " error=" + _wechatAudioCapture.LastError);
                }
                var notificationFingerprint = WeChatFingerprintStore.Load();
                var spectrumEvent = notificationFingerprint is { } known
                    ? _wechatAudioDetector.Advance(now, _audioMonitor.AnyActive, decisionFrame, new[] { known })
                    : _wechatAudioDetector.Advance(now, _audioMonitor.AnyActive, decisionFrame);
                if (spectrumEvent == WeChatAudioEvent.ShortAlert)
                {
                    RegisterWeChatAudioAlert();
                }
                else if (spectrumEvent == WeChatAudioEvent.VoiceStarted)
                {
                    RegisterWeChatVoiceAlert();
                }
                else if (spectrumEvent == WeChatAudioEvent.VoiceEnded)
                {
                    EndWeChatVoiceAlert();
                }
            }
            var audioEvent = WeChatAudioEvent.None;
            if (frame is null && !_wechatAudioCapture.IsRunning)
            {
                audioEvent = _wechatAudioDetector.Advance(now, _audioMonitor.AnyActive);
            }
            if (!_audioMonitor.AnyActive && _wechatAudioDetector.IsVoiceActive)
            {
                _wechatAudioDetector.EndSession(now);
                EndWeChatVoiceAlert();
            }
            if (audioEvent == WeChatAudioEvent.ShortAlert)
            {
                RegisterWeChatAudioAlert();
            }
            else if (audioEvent == WeChatAudioEvent.VoiceStarted)
            {
                RegisterWeChatVoiceAlert();
            }
            else if (audioEvent == WeChatAudioEvent.VoiceEnded)
            {
                EndWeChatVoiceAlert();
            }
            var pollingFailed = !string.IsNullOrEmpty(_audioMonitor.LastError);
            if (pollingFailed != _lastAudioPollState)
            {
                _lastAudioPollState = pollingFailed;
                if (pollingFailed)
                {
                    AppLog.Write("Audio: poll error=" + _audioMonitor.LastError);
                }
            }
            if (pollingFailed) _lastAudioErrorCount++;
        }
        catch (Exception error)
        {
            if (++_lastAudioErrorCount <= 5)
            {
                AppLog.Write("Audio: monitor error=" + error.Message);
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                try { process.Dispose(); } catch { }
            }
        }
    }

    private static bool IsWeChatForeground(IEnumerable<int> weChatPids)
    {
        var foreground = Native.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(foreground, out var foregroundPid);
        if (foregroundPid == 0) return false;
        foreach (var pid in weChatPids)
        {
            if (foregroundPid == (uint)pid) return true;
        }
        // Some WeChat builds host the visible window in a child process;
        // fall back to the window class/title when the PID is not the main process.
        var className = WindowManager.GetClassName(foreground);
        if (className is not null && className.Contains("Qt51514QWindowIcon", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new System.Text.StringBuilder(128);
            Native.GetWindowText(foreground, builder, builder.Capacity);
            var title = builder.ToString().Trim();
            if (title.Length > 0 && title.Contains("Weixin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private void RegisterWeChatAudioAlert()
    {
        var nowUtc = DateTime.UtcNow;
        if (_audioLastAlertUtc.TryGetValue(NotificationAppKind.WeChat, out var lastUtc)
            && (nowUtc - lastUtc).TotalMilliseconds < 900)
        {
            return;
        }
        _audioLastAlertUtc[NotificationAppKind.WeChat] = nowUtc;
        _audioAlertCounts[NotificationAppKind.WeChat] =
            _audioAlertCounts.GetValueOrDefault(NotificationAppKind.WeChat) + 1;
        var count = _audioAlertCounts[NotificationAppKind.WeChat];
        AppLog.Write("Audio: WeChat sound alert count=" + count.ToString(CultureInfo.InvariantCulture)
            + " peakMilli=" + _audioMonitor.LastPeakMilli.ToString(CultureInfo.InvariantCulture));

        // The bottom rail and the floating corner toast collapse repeated
        // sound triggers into one stable entry so a busy chat cannot flood the UI.
        var muted = IsMessageSourceMuted("微信");
        AddOrMergeWeChatMessage("微信有新消息", merge: true);
        if (!muted)
        {
            ShowWeChatCornerToast();
        }
        RefreshRecentApps();
        _view.RefreshShell();
    }

    private void RegisterWeChatVoiceAlert()
    {
        if (_wechatVoiceAlertActive) return;
        _wechatVoiceAlertActive = true;
        var decision = _wechatAudioDetector.LastDecision;
        AppLog.Write($"Audio: WeChat voice evidence low={decision.LowEnergy:F5} mid={decision.MidEnergy:F5} high={decision.HighEnergy:F5} broadband={decision.Broadband} rhythm={decision.Rhythm} fingerprint={decision.FingerprintScore:F3} capture={_wechatAudioCapture.CaptureMode}");
        var muted = IsMessageSourceMuted("微信");
        AddOrMergeWeChatMessage("微信语音提示", merge: true);
        if (!muted)
        {
            ShowWeChatVoiceToast();
        }
        AppLog.Write("Audio: WeChat voice alert started");
        RefreshRecentApps();
        _view.RefreshShell();
    }

    private void EndWeChatVoiceAlert()
    {
        if (!_wechatVoiceAlertActive) return;
        _wechatVoiceAlertActive = false;
        if (_messageToastWindow is { IsVoiceAlert: true } voiceToast)
        {
            try { voiceToast.Close(); } catch { }
        }
        AppLog.Write("Audio: WeChat voice alert ended");
    }

    private void AddOrMergeWeChatMessage(string text, bool merge)
    {
        if (merge)
        {
            var existing = _messages.FirstOrDefault(message =>
                string.Equals(message.Source, "微信", StringComparison.Ordinal)
                && string.Equals(message.Text, text, StringComparison.Ordinal));
            if (existing is not null)
            {
                existing.Time = DateTime.Now;
                if (!IsMessageSourceMuted(existing.Source))
                {
                    _state.LatestMessage = text;
                }
                _state.BottomStatus = "";
                _bottomStatusUntil = DateTime.MinValue;
                MessageStore.Save(_messages);
                _view.RefreshShell();
                return;
            }
        }
        var sourceLabel = "微信";
        var muted = IsMessageSourceMuted(sourceLabel);
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = sourceLabel,
            Text = text,
            Muted = muted,
        };
        _messages.Insert(0, message);
        if (_messages.Count > MessageStore.MaxMessages)
        {
            _messages.RemoveAt(_messages.Count - 1);
        }
        if (!muted)
        {
            _unreadMessages = 1;
            _state.LatestMessage = text;
        }
        _state.MessageCount = _messages.Count;
        _state.UnreadMessages = _unreadMessages;
        _state.BottomStatus = "";
        _bottomStatusUntil = DateTime.MinValue;
        MessageStore.Save(_messages);
        _view.RefreshShell();
        AppLog.Write($"Message: {message.Source} | {text}" + (muted ? " (muted)" : ""));
    }

    private void ShowWeChatCornerToast()
    {
        var icon = AppCatalog.GetAppIconSource(ResolveWeChatTargetKey());
        if (_messageToastWindow is { IsPersistent: true }) return;
        if (_messageToastWindow is not null && _messageToastWindow.IsLoaded && _messageToastWindow.IsVisible)
        {
            try
            {
                _messageToastWindow.RefreshWeChatAlert(icon);
                _messageToastWindow.Activate();
                AppLog.Write("Toast: refreshed WeChat corner alert");
                return;
            }
            catch (Exception error)
            {
                AppLog.Write("Toast: refresh failed " + error.Message);
                try { _messageToastWindow.Close(); } catch { }
                _messageToastWindow = null;
            }
        }
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = "微信",
            Text = "您有一条新消息",
        };
        var window = new MessageToastWindow(message, icon);
        _messageToastWindow = window;
        AttachToastClosed(window);
        window.Show();
        window.ShowActivated = false;
        window.Topmost = true;
        window.Visibility = Visibility.Visible;
        window.UpdateLayout();
        AppLog.Write("Toast: shown WeChat corner alert visible=" + window.IsVisible + " topmost=" + window.Topmost);
    }

    private void ShowWeChatVoiceToast()
    {
        var icon = AppCatalog.GetAppIconSource(ResolveWeChatTargetKey());
        if (_messageToastWindow is not null && _messageToastWindow.IsLoaded && _messageToastWindow.IsVisible)
        {
            try
            {
                _messageToastWindow.ShowVoiceAlert(icon);
                AppLog.Write("Toast: WeChat voice alert persistent=True");
                return;
            }
            catch (Exception error)
            {
                AppLog.Write("Toast: voice refresh failed " + error.Message);
                try { _messageToastWindow.Close(); } catch { }
                _messageToastWindow = null;
            }
        }
        var message = new DeskMessage
        {
            Time = DateTime.Now,
            Source = "微信",
            Text = "微信语音提示",
        };
        var window = new MessageToastWindow(message, icon, persistent: true, voiceAlert: true);
        _messageToastWindow = window;
        AttachToastClosed(window);
        window.Show();
        window.ShowActivated = false;
        window.Topmost = true;
        window.Visibility = Visibility.Visible;
        window.UpdateLayout();
        AppLog.Write("Toast: shown WeChat voice alert persistent=True visible=" + window.IsVisible + " topmost=" + window.Topmost);
    }

    private static string ResolveWeChatTargetKey()
    {
        var known = AppCatalog.All.FirstOrDefault(target =>
            NotificationMonitorService.ClassifyTarget(target) == NotificationAppKind.WeChat
            || (target.ProcessPatterns ?? Array.Empty<string>()).Any(pattern =>
                pattern.Contains("weixin", StringComparison.OrdinalIgnoreCase)
                || pattern.Contains("wechat", StringComparison.OrdinalIgnoreCase)));
        return known?.Key ?? "";
    }

    private int GetNotificationCount(ModeTarget target)
    {
        var kind = NotificationMonitorService.ClassifyTarget(target);
        if (kind == NotificationAppKind.WeChat)
        {
            return _audioAlertCounts.GetValueOrDefault(kind);
        }
        return _notificationCounts.GetValueOrDefault(kind);
    }

    private int GetAudioAlertCount(ModeTarget target)
    {
        var kind = NotificationMonitorService.ClassifyTarget(target);
        return _audioAlertCounts.GetValueOrDefault(kind);
    }

    private void OnLayoutChanged()
    {
        RepositionAll();
        _view.RefreshShell();
    }

    private void OnLayoutSettled()
    {
        if (_viewMode != "desktop" || _state.ColumnSpans.Length != _state.VisibleCardIndices.Length)
        {
            return;
        }
        var visibleCount = _state.ColumnSpans.Length;
        if (visibleCount == 3)
        {
            _settings.ThreeSpans = _state.ColumnSpans.ToArray();
        }
        else if (visibleCount == 2)
        {
            _settings.TwoSpans = _state.ColumnSpans.ToArray();
        }
        else
        {
            return;
        }
        SettingsStore.Save(_settings);
        SetBottomStatus(Loc.F("卡片宽度：{0} 列（12 列网格）", string.Join(" / ", _state.ColumnSpans)), 5000);
        _view.RefreshShell();
    }

    private void ResetGrid()
    {
        if (_modeSwitching || _exiting || _viewMode != "desktop" || _settings.Layout == "one")
        {
            return;
        }
        var visibleCount = _state.ColumnSpans.Length;
        var even = DeskGeometry.EvenSpans(visibleCount);
        if (visibleCount == 3)
        {
            _settings.ThreeSpans = even;
        }
        else if (visibleCount == 2)
        {
            _settings.TwoSpans = even;
        }
        else
        {
            return;
        }
        _state.ColumnSpans = even;
        SettingsStore.Save(_settings);
        RepositionAll();
        SetBottomStatus(Loc.F("已均分卡片：{0} 列", string.Join(" / ", even)));
        _view.RefreshShell();
    }

    private void SelectCard(int index)
    {
        if (_settings.Cards.Count == 0 || _viewMode == "detail")
        {
            return;
        }
        _selectedCardIndex = Math.Clamp(index, 0, _settings.Cards.Count - 1);
        var petSelectionChanged = _selectedCardIndex != _lastPetSelectedIndex;
        if (petSelectionChanged) TriggerPetWalkIfChanged();
        ClearNotificationStateForApp(_settings.Cards[_selectedCardIndex].AppKey);
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = Native.GetForegroundWindow();
        AppLog.Write($"SelectCard: index={_selectedCardIndex} mode={_viewMode} layout={_settings.Layout}");
        var targetPage = _selectedCardIndex / 3;
        if (_settings.CurrentPage != targetPage)
        {
            _settings.CurrentPage = targetPage;
            SettingsStore.Save(_settings);
        }
        TouchRecentApp(_settings.Cards[_selectedCardIndex].AppKey);
        _state.SelectedCardIndex = _selectedCardIndex;
        UpdateVisibleLayout(applyVisibility: true);
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex);
        if (managed is not null && _windows.IsAlive(managed))
        {
            if (Native.IsIconic(managed.Handle) || !Native.IsWindowVisible(managed.Handle))
            {
                Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
                managed.IsMinimized = false;
            }
            _viewHidden.Remove(managed.Handle);
            _backgroundMinimized.Remove(managed.Handle);
            _backgroundParked.Remove(managed.Handle);
        }
        BuildSlots();
        RepositionAll();
        if (managed is not null && _windows.IsAlive(managed) && _viewMode != "detail")
        {
            // Selecting a card (including from the recent dock) brings that card's
            // actual application window to the foreground instead of only changing
            // the colored border behind another overlapping window.
            _windows.Activate(managed);
        }
        RefreshPetVisual(force: true);
        _view.RefreshShell();
    }

    private void ApplyMode(string modeId)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            return;
        }
        var mode = ScenarioModes.Get(modeId);
        if (_viewMode != "desktop")
        {
            _viewMode = "desktop";
            _settings.Layout = "three";
            SetDetailChrome(false);
        }
        var resetSpans = false;
        if (_settings.Cards.Count == 3)
        {
            for (var i = 0; i < 3; i++)
            {
                _settings.Cards[i].SetSingleApp(mode.Targets[i].Key);
            }
        }
        else
        {
            _settings.Cards = mode.Targets.Select(target => new CardConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                AppKey = target.Key,
                BoundApps = new List<string> { target.Key },
                Span = 4,
            }).ToList();
            resetSpans = true;
        }
        _selectedCardIndex = 0;
        _state.SelectedCardIndex = 0;
        _settings.CurrentMode = mode.Id;
        _state.CurrentMode = mode.Id;
        _state.ModeLabel = mode.Label;
        if (resetSpans)
        {
            ResetLayoutSpansForCardCount();
        }
        else
        {
            EnsureLayoutSpans();
        }
        UpdateVisibleLayout(applyVisibility: true);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        var modeLabel = Loc.T(mode.Label);
        _ = ApplyConfigurationAsync(
            Loc.F("正在切换到{0}模式…", modeLabel),
            Loc.F("已切换到{0}模式", modeLabel));
    }

    private async Task ApplyConfigurationAsync(string workingStatus, string doneStatus, bool activateSelected = false, int launchSlot = LaunchAllSlots)
    {
        workingStatus = Loc.T(workingStatus);
        doneStatus = Loc.T(doneStatus);
        if (_modeSwitching || _exiting)
        {
            return;
        }
        var applyWatch = Stopwatch.StartNew();
        _modeSwitching = true;
        AppLog.Write($"ApplyConfig: begin cards={_settings.Cards.Count} mode={_settings.CurrentMode}");
        _state.BottomStatus = workingStatus;
        _bottomStatusUntil = DateTime.MinValue;
        _view.RefreshShell();
        try
        {
            var cards = _settings.Cards;
            var targets = cards.Select(card => AppCatalog.Get(card.AppKey)).ToArray();
            var candidates = _windows.GetCandidates(includeMinimized: true);
            var handles = new IntPtr[cards.Count];
            for (var i = 0; i < cards.Count; i++)
            {
                if (targets[i] is not null)
                {
                    handles[i] = FindTargetCandidate(targets[i]!, candidates, handles);
                }
            }
            var hiddenCandidates = _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
            var hiddenHostable = hiddenCandidates.Where(item => !Native.IsWindowAboveSelfPrivilege(item.Handle)).ToList();
            for (var i = 0; i < cards.Count; i++)
            {
                if (targets[i] is null || handles[i] != IntPtr.Zero) continue;
                var hidden = ApplicationWindowResolver.FindBestCandidate(targets[i]!, hiddenHostable, handles);
                if (hidden is null) continue;
                handles[i] = hidden.Handle;
                if (!candidates.Any(item => item.Handle == hidden.Handle)) candidates.Add(hidden);
                AppLog.Write($"ApplyConfig: existing hidden key={targets[i]!.Key} hwnd=0x{hidden.Handle.ToInt64():X} -> reveal");
            }
            if (_preferredInstanceHandle != IntPtr.Zero)
            {
                var preferredHandle = _preferredInstanceHandle;
                var preferredKey = _preferredInstanceKey;
                var preferredSlot = _preferredInstanceSlot;
                _preferredInstanceHandle = IntPtr.Zero;
                _preferredInstanceKey = "";
                _preferredInstanceSlot = -1;
                if (preferredSlot >= 0 && preferredSlot < cards.Count
                    && Native.IsWindow(preferredHandle) && !Native.IsWindowAboveSelfPrivilege(preferredHandle)
                    && targets[preferredSlot] is not null
                    && string.Equals(cards[preferredSlot].AppKey, preferredKey, StringComparison.OrdinalIgnoreCase))
                {
                    var preferredCandidate = candidates.FirstOrDefault(item => item.Handle == preferredHandle);
                    if (preferredCandidate is null)
                    {
                        preferredCandidate = hiddenHostable.FirstOrDefault(item => item.Handle == preferredHandle);
                        if (preferredCandidate is not null) candidates.Add(preferredCandidate);
                    }
                    if (preferredCandidate is not null)
                    {
                        var previousHandle = handles[preferredSlot];
                        for (var j = 0; j < handles.Length; j++)
                        {
                            if (j != preferredSlot && handles[j] == preferredHandle) handles[j] = previousHandle;
                        }
                        handles[preferredSlot] = preferredHandle;
                        AppLog.Write($"ApplyConfig: preferred-instance key={preferredKey} slot={preferredSlot} hwnd=0x{preferredHandle.ToInt64():X} previous=0x{previousHandle.ToInt64():X}");
                    }
                }
            }
            AppLog.Write("ApplyConfig: handles=" + string.Join(",", handles.Select(handle => handle == IntPtr.Zero ? "missing" : "0x" + handle.ToInt64().ToString("X"))));
            // Remember windows that existed before a cold launch so that a new
            // top-level window produced by a launcher/helper process can be
            // attributed to the card that requested it.
            _launchSnapshots.Clear();
            foreach (var c in candidates) _launchSnapshots.Add(c.Handle);
            _launchCandidates.Clear();
            var launchToken = Guid.NewGuid();
            var launchIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var launchedSlots = new HashSet<int>();
            for (var i = 0; i < cards.Count; i++)
            {
                if (targets[i] is not null && handles[i] == IntPtr.Zero
                    && (launchSlot == LaunchAllSlots || launchSlot == i))
                {
                    var identity = AppCatalog.AppIdentityKey(targets[i]!);
                    if (!launchIdentities.Add(identity))
                    {
                        AppLog.Write($"Launch: skip duplicate-in-flight identity={identity} key={targets[i]!.Key}");
                        continue;
                    }
                    // Local pet cards have no window to wait for; TryLaunch still
                    // performs the pet trigger, but must not enter the launch wait.
                    if (TryLaunch(targets[i]!, launchToken) && !targets[i]!.IsLocalPet)
                    {
                        launchedSlots.Add(i);
                    }
                }
            }

            // Wait only for windows this pass actually launched. Previously the
            // loop waited for every missing card, so a single unembeddable app
            // (or a missing card this call was never asked to launch) made every
            // switch and removal wait the full 15 second deadline.
            var waitSlots = LaunchWaitPolicy.PendingLaunches(launchedSlots, handles);
            if (waitSlots.Length > 0)
            {
                // Chromium/UWP launchers may take more than 8 seconds to publish their first
                // top-level window (cold Windows Security, Electron shells, browser first-run).
                // Keep waiting long enough for slow system sandboxed apps, but poll often
                // enough to bind ordinary Win32 windows immediately.
                var deadline = DateTime.UtcNow.AddSeconds(15);
                while (DateTime.UtcNow < deadline)
                {
                    await Task.Delay(200);
                    candidates = _windows.GetCandidates(includeMinimized: true);
                    RefreshLaunchCandidates(candidates);
                    for (var i = 0; i < cards.Count; i++)
                    {
                        if (targets[i] is not null && !targets[i]!.IsLocalPet && handles[i] == IntPtr.Zero)
                        {
                            handles[i] = FindTargetCandidate(targets[i]!, candidates, handles);
                        }
                    }
                    if (LaunchWaitPolicy.PendingLaunches(waitSlots, handles).Length == 0)
                    {
                        break;
                    }
                }
            }

            var oldManagedToPark = new List<ManagedWindow>();
            foreach (var managed in _managed.ToList())
            {
                if (handles.Contains(managed.Handle))
                {
                    continue;
                }
                if (!_windows.IsAlive(managed))
                {
                    _managed.Remove(managed);
                    _viewHidden.Remove(managed.Handle);
                    _backgroundMinimized.Remove(managed.Handle);
                    _backgroundParked.Remove(managed.Handle);
                    continue;
                }
                _viewHidden.Remove(managed.Handle);
                _managed.Remove(managed);
                oldManagedToPark.Add(managed);
            }

            for (var i = 0; i < cards.Count; i++)
            {
                if (handles[i] == IntPtr.Zero)
                {
                    continue;
                }
                var existing = _managed.FirstOrDefault(item => item.Handle == handles[i]);
                if (existing is not null)
                {
                    existing.SlotIndex = i;
                    if (Native.IsIconic(existing.Handle) || !Native.IsWindowVisible(existing.Handle))
                    {
                        Native.ShowWindow(existing.Handle, Native.SW_RESTORE);
                    }
                    _backgroundMinimized.Remove(existing.Handle);
                    _backgroundParked.Remove(existing.Handle);
                    continue;
                }
                var candidate = candidates.FirstOrDefault(item => item.Handle == handles[i]);
                if (candidate is null)
                {
                    continue;
                }
                var managed = _windows.Attach(candidate, i);
                _managed.Add(managed);
                _backgroundMinimized.Remove(managed.Handle);
                _backgroundParked.Remove(managed.Handle);
                if (!Native.IsWindowVisible(managed.Handle) || Native.IsIconic(managed.Handle))
                {
                    _windows.Unpark(managed);
                    AppLog.Write($"ApplyConfig: revealed hidden key={targets[i]?.Key} hwnd=0x{managed.Handle.ToInt64():X}");
                }
            }

            if (oldManagedToPark.Count > 0)
            {
                // Position and show the incoming windows first while the outgoing
                // windows still occupy their cards; then park the outgoing ones.
                // This avoids a blank card frame between detach and attach.
                RepositionAll();
                foreach (var managed in oldManagedToPark)
                {
                    if (!_windows.IsAlive(managed)) continue;
                    _windows.ParkOffscreen(managed);
                    _backgroundMinimized.Add(managed.Handle);
                    _backgroundParked[managed.Handle] = managed;
                    AppLog.Write($"ApplyConfig: park-old hwnd=0x{managed.Handle.ToInt64():X} slot={managed.SlotIndex}");
                }
            }

            var boundTargets = _settings.Cards
                .SelectMany(card => card.BoundApps ?? new List<string>())
                .Select(key => AppCatalog.Get(key))
                .Where(target => target is not null)
                .ToList();
            var visibleOthers = _windows.GetCandidates(includeMinimized: true);
            foreach (var candidate in visibleOthers)
            {
                if (handles.Contains(candidate.Handle) || _managed.Any(item => item.Handle == candidate.Handle))
                {
                    continue;
                }
                if (_backgroundMinimized.Contains(candidate.Handle))
                {
                    continue;
                }
                if (Native.IsWindowAboveSelfPrivilege(candidate.Handle))
                {
                    if (boundTargets.Any(target => ApplicationWindowResolver.IsMatch(target!, candidate)))
                    {
                        AppLog.Write($"ApplyConfig: skip-elevated-bound hwnd=0x{candidate.Handle.ToInt64():X} class={candidate.ClassName} title={candidate.Title}");
                    }
                    continue;
                }
                if (boundTargets.Any(target => ApplicationWindowResolver.IsMatch(target!, candidate)))
                {
                    var parked = _windows.TrackAndPark(candidate);
                    _backgroundMinimized.Add(parked.Handle);
                    _backgroundParked[parked.Handle] = parked;
                    AppLog.Write($"ApplyConfig: park-background hwnd=0x{parked.Handle.ToInt64():X} class={candidate.ClassName} title={candidate.Title}");
                    continue;
                }
                if (Native.IsWindowVisible(candidate.Handle))
                {
                    AppLog.Write($"ApplyConfig: hide-unhandled hwnd=0x{candidate.Handle.ToInt64():X} class={candidate.ClassName} title={candidate.Title}");
                }
                _windows.MinimizeWindow(candidate.Handle);
                _backgroundMinimized.Add(candidate.Handle);
            }

            SettingsStore.Save(_settings);
            var missingLabels = cards.Select((card, index) =>
            {
                if (targets[index] is null || targets[index]!.IsLocalPet || handles[index] != IntPtr.Zero
                    || (launchSlot == LaunchAllSlots || launchSlot != index))
                {
                    return null;
                }
                var missingTarget = targets[index]!;
                if (AppCatalog.IsTaskManagerTarget(missingTarget)
                    && Process.GetProcessesByName("Taskmgr").Any(process => Native.IsProcessAboveSelfPrivilege(process.Id)))
                {
                    return Loc.T(missingTarget.Label) + Loc.T("（管理员权限，无法嵌入）");
                }
                return Loc.T(missingTarget.Label);
            }).Where(label => label is not null).ToArray();
            SetBottomStatus(missingLabels.Length == 0
                ? doneStatus
                : Loc.F("{0}，未找到：{1}", doneStatus, string.Join(Loc.IsEnglish ? ", " : "、", missingLabels)), 8000);
            AppLog.Write($"ApplyConfig: completed {doneStatus} elapsedMs={applyWatch.ElapsedMilliseconds} launched=[{string.Join(",", launchedSlots)}] waited=[{string.Join(",", waitSlots)}]");
        }
        catch (Exception error)
        {
            AppLog.Write("ApplyConfig error: " + error);
            SetBottomStatus(Loc.F("更新卡片失败：{0}", error.Message), 8000);
        }
        finally
        {
            _modeSwitching = false;
            // Launch ancestry is only needed while this apply pass is polling.
            _launchedRootProcesses.Clear();
            _launchCandidates.Clear();
            _launchSnapshots.Clear();
            RefreshManagedMetadata();
            EnsureLayoutSpans();
            UpdateVisibleLayout(applyVisibility: true);
            BuildSlots();
            RepositionAll();
            FlushPageSlide();
            if (_viewMode == "detail" && !_managed.Any(item => item.SlotIndex == _selectedCardIndex))
            {
                ExitToDesktop("three");
            }
            _view.RefreshShell();
            RefreshPetVisual(force: true);
            PersistRecoverySnapshotIfDirty();
            if (activateSelected && !_exiting && _viewMode != "detail")
            {
                var activeWindow = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
                if (activeWindow is not null)
                {
                    _windows.Activate(activeWindow);
                    AppLog.Write($"ApplyConfig: activated slot={_selectedCardIndex} app={_settings.Cards[Math.Clamp(_selectedCardIndex, 0, _settings.Cards.Count - 1)].AppKey} hwnd=0x{activeWindow.Handle.ToInt64():X}");
                }
            }
        }
    }

    private IntPtr FindTargetCandidate(ModeTarget target, List<WindowCandidate> candidates, IntPtr[] used)
    {
        var hostableCandidates = candidates.Where(item => !Native.IsWindowAboveSelfPrivilege(item.Handle)).ToList();
        var best = ApplicationWindowResolver.FindBest(target, hostableCandidates, used);
        if (best != IntPtr.Zero) return best;
        if (_launchCandidates.TryGetValue(target.Key, out var launched))
        {
            foreach (var handle in launched)
            {
                if (!used.Contains(handle) && !Native.IsWindowAboveSelfPrivilege(handle)
                    && candidates.Any(item => item.Handle == handle))
                    return handle;
            }
        }
        return IntPtr.Zero;
    }

    private bool TryLaunch(ModeTarget target, Guid? launchToken = null, bool allowNewInstance = false)
    {
        try
        {
            if (target.IsLocalPet)
            {
                TriggerPetWalkIfChanged();
                RefreshPetVisual(force: true);
                return true;
            }
            var isTaskManager = AppCatalog.IsTaskManagerTarget(target);
            if (isTaskManager
                && Process.GetProcessesByName("Taskmgr").Any(process => Native.IsProcessAboveSelfPrivilege(process.Id)))
            {
                AppLog.Write("Launch: taskmgr elevated-instance-running; cannot embed");
                SetBottomStatus("任务管理器正在以管理员权限运行，无法嵌入卡片；请先关闭它，再由 CardDesk 重新打开", 9000);
                return false;
            }
            if (!allowNewInstance)
            {
                var existingInstances = GetAppInstanceHandles(target.Key);
                if (existingInstances.Count > 0)
                {
                    AppLog.Write($"Launch: skip existing-instance key={target.Key} label={target.Label} instances={existingInstances.Count} hwnds=[{string.Join(",", existingInstances.Select(handle => "0x" + handle.ToInt64().ToString("X")))}]");
                    return false;
                }
            }
            var path = target.LaunchPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }
            if (Path.IsPathRooted(path) && !File.Exists(path))
            {
                AppLog.Write("Launch: path missing " + path);
                return false;
            }
            if (path.StartsWith("aumid:", StringComparison.OrdinalIgnoreCase))
            {
                var aumid = path.Substring("aumid:".Length);
                AppLog.Write("Launch: shell AppsFolder " + aumid);
                var launched = Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "shell:AppsFolder\\" + aumid,
                    UseShellExecute = true,
                });
                return launched is not null;
            }
            var workspace = GetWorkspace();
            var arguments = (target.ArgumentsTemplate ?? "").Replace("{workspace}", workspace);
            var start = new ProcessStartInfo
            {
                FileName = path,
                Arguments = arguments,
                UseShellExecute = false,
            };
            start.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
            if (isTaskManager)
            {
                if (Native.IsCurrentProcessElevated())
                {
                    AppLog.Write("Launch: taskmgr admin-mode; no RunAsInvoker");
                }
                else
                {
                    start.EnvironmentVariables["__COMPAT_LAYER"] = "RunAsInvoker";
                    AppLog.Write("Launch: taskmgr compat=RunAsInvoker");
                }
            }
            start.WorkingDirectory = Directory.Exists(workspace) ? workspace : Environment.CurrentDirectory;
            AppLog.Write("Launch: " + path + " " + arguments);
            var process = Process.Start(start);
            AppLog.Write("Launch: pid=" + (process is null ? "null" : process.Id.ToString()));
            if (process is not null && launchToken.HasValue)
            {
                _launchedRootProcesses[launchToken.Value] = process.Id;
            }
            return process is not null;
        }
        catch (Exception error)
        {
            AppLog.Write("Launch error: " + error);
            return false;
        }
    }

    private bool IsLaunchDescendant(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            var current = process;
            var depth = 0;
            while (current is not null && depth++ < 8)
            {
                var parentPid = WindowIdentityReader.GetParentProcessId(current.Id);
                if (parentPid <= 0 || parentPid == current.Id) break;
                if (_launchedRootProcesses.Values.Any(pid => pid == parentPid)) return true;
                current = parentPid == Environment.ProcessId ? null : Process.GetProcessById((int)parentPid);
            }
        }
        catch
        {
        }
        return false;
    }

    private void RefreshLaunchCandidates(List<WindowCandidate> candidates)
    {
        if (_launchedRootProcesses.Count == 0)
        {
            return;
        }
        foreach (var candidate in candidates)
        {
            if (_launchSnapshots.Contains(candidate.Handle) || _managed.Any(item => item.Handle == candidate.Handle))
            {
                continue;
            }
            if (!IsLaunchDescendant(candidate.ProcessId))
            {
                continue;
            }
            foreach (var target in _settings.Cards.Select(card => AppCatalog.Get(card.AppKey)).Where(target => target is not null))
            {
                if (ApplicationWindowResolver.IsMatch(target!, candidate))
                {
                    AppLog.Write($"LaunchTracked: app={target!.Key} hwnd=0x{candidate.Handle.ToInt64():X} pid={candidate.ProcessId}");
                    _launchCandidates[target.Key] = new List<IntPtr> { candidate.Handle };
                    return;
                }
            }
            // A cold Windows shell/UWP launcher may pass work through a broker
            // process with a different image name. If exactly one unclaimed new
            // top-level window appeared while we were waiting, attribute it to
            // the single unresolved native/shell request.
            var unresolved = _settings.Cards
                .Select((card, index) => AppCatalog.Get(card.AppKey))
                .Where(target => target is not null)
                .Where(target => FindTargetCandidate(target!, candidates, Array.Empty<IntPtr>()) == IntPtr.Zero)
                .ToList();
            if (unresolved.Count == 1 && unresolved[0] is not null)
            {
                _launchCandidates[unresolved[0]!.Key] = new List<IntPtr> { candidate.Handle };
                AppLog.Write($"LaunchOrphanWindow: app={unresolved[0]!.Key} hwnd=0x{candidate.Handle.ToInt64():X} pid={candidate.ProcessId}");
            }
        }
    }

    private string GetWorkspace()
    {
        if (!string.IsNullOrWhiteSpace(_dshSnapshot.Workspace) && Directory.Exists(_dshSnapshot.Workspace))
        {
            return _dshSnapshot.Workspace;
        }
        var current = Environment.CurrentDirectory;
        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
        {
            return current;
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private static string CanonicalAppKey(string appKey)
    {
        return appKey.ToLowerInvariant();
    }

    private void FocusSlot(int slotIndex)
    {
        if (_viewMode == "detail" || slotIndex < 0 || slotIndex >= _settings.Cards.Count)
        {
            return;
        }
        if (_viewMode == "desktop" && _settings.Layout == "one")
        {
            OnCardActivate(slotIndex);
            return;
        }
        EnterFocus(slotIndex);
    }

    private void OnWindowControl(int slotIndex, WindowAction action)
    {
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == slotIndex);
        if (action == WindowAction.Close)
        {
            if (slotIndex < 0 || slotIndex >= _settings.Cards.Count) return;
            var card = _settings.Cards[slotIndex];
            var key = card.AppKey;
            if (string.IsNullOrWhiteSpace(key)) return;
            if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
            {
                SetBottomStatus("正在切换或关闭应用，请稍候再试");
                return;
            }
            var target = AppCatalog.Get(key);
            AppLog.Write($"CardClose: slot={slotIndex} app={key} label={target?.Label ?? key} boundCount={card.BoundCount()}");
            SetBottomStatus(Loc.F("正在关闭 {0}…", target?.Label ?? key));
            // Single-app card: close the app, then RemoveDeletedAppFromCards clears
            // the binding and the empty card collapses. Multi-app card: close only
            // the displayed/top app and keep the card with its remaining apps.
            _ = RemoveRecentAppCloseAllAsync(key);
            return;
        }
        if (managed is null)
        {
            return;
        }
        if (action == WindowAction.Minimize)
        {
            _windows.MinimizeWindow(managed.Handle);
        }
        RefreshManagedMetadata();
        BuildSlots();
        RepositionAll();
        _view.RefreshShell();
    }

    private void OnCardActivate(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _settings.Cards.Count || _viewMode == "detail")
        {
            return;
        }
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == slotIndex);
        if (_viewMode == "focus")
        {
            if (managed is not null)
            {
                ExitToDesktop("three");
                return;
            }
            var focusCard = _settings.Cards[slotIndex];
            if (string.IsNullOrEmpty(focusCard.AppKey))
            {
                OpenAppPickerForCard(slotIndex, adding: false);
            }
            else if (!_modeSwitching)
            {
                _ = ApplyConfigurationAsync("正在启动应用…", "应用已启动", launchSlot: slotIndex);
            }
            return;
        }

        _selectedCardIndex = Math.Clamp(slotIndex, 0, _settings.Cards.Count - 1);
        _state.SelectedCardIndex = _selectedCardIndex;
        if (IsPetCardCard(_settings.Cards[slotIndex]))
        {
            _selectedCardIndex = slotIndex;
            TriggerPetWalkIfChanged();
            BuildSlots();
            RefreshPetVisual(force: true);
            _view.RefreshShell();
            return;
        }
        if (managed is not null)
        {
            if (_settings.Layout == "one")
            {
                EnterDetail(slotIndex);
            }
            else
            {
                EnterFocus(slotIndex);
            }
            return;
        }

        var card = _settings.Cards[slotIndex];
        if (string.IsNullOrEmpty(card.AppKey))
        {
            OpenAppPickerForCard(slotIndex, adding: false);
            return;
        }
        if (!_modeSwitching)
        {
            UpdateVisibleLayout(applyVisibility: true);
            BuildSlots();
            RepositionAll();
            _ = ApplyConfigurationAsync("正在启动应用…", "应用已启动", launchSlot: slotIndex);
        }
    }

    private void OpenSwitchAppPicker()
    {
        if (_modeSwitching || _exiting || _settings.Cards.Count == 0)
        {
            return;
        }
        OpenAppPickerForCard(Math.Clamp(_selectedCardIndex, 0, _settings.Cards.Count - 1), adding: false);
    }

    private void OnCardAppMoveRequested(int sourceSlot, int targetSlot)
    {
        if (_modeSwitching || _exiting || sourceSlot < 0 || sourceSlot >= _settings.Cards.Count
            || targetSlot < 0 || targetSlot >= _settings.Cards.Count || sourceSlot == targetSlot)
        {
            return;
        }
        var key = _settings.Cards[sourceSlot].AppKey;
        if (string.IsNullOrWhiteSpace(key)) return;
        AppLog.Write($"CardDrag: request key={key} from={sourceSlot} to={targetSlot} targetBound={_settings.Cards[targetSlot].BoundCount()}");
        MoveBoundApp(sourceSlot, key, targetSlot, "card-drag");
    }

    private void OnCardAppsRequested(int index)
    {
        if (_modeSwitching || _exiting || index < 0 || index >= _settings.Cards.Count) return;
        if (_appPicker is not null) return;
        var card = _settings.Cards[index];
        var bound = (card.BoundApps ?? new List<string>())
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .ToList();
        if (bound.Count == 0)
        {
            SetBottomStatus("这张卡片没有绑定应用", 4000);
            return;
        }
        var current = card.AppKey ?? "";
        var dialog = new AppPickerWindow(
            Loc.F("卡片应用 · 卡片 {0}", index + 1),
            current,
            Array.Empty<string>(),
            allowEmpty: false,
            restrictKeys: bound,
            subtitle: Loc.F("当前卡片绑定 {0} 个应用，点击切换；移动应用请点目标卡片右上角 +", bound.Count));
        _appPicker = dialog;
        AppLog.Write($"CardAppsOpen: slot={index} current={current} bound=[{string.Join(",", bound)}]");
        ShowPickerDialog(dialog, result =>
        {
            if (string.IsNullOrWhiteSpace(result)) return;
            if (string.Equals(result, current, StringComparison.OrdinalIgnoreCase)) return;
            AppLog.Write($"CardAppsSwitch: slot={index} from={current} to={result}");
            ActivateBoundApp(index, result, fromRecent: false);
        });
    }

    private void OnCardAddRequested(int index)
    {
        if (_modeSwitching || _exiting)
        {
            return;
        }
        // The button's card and the highlighted card can differ. Do not make the
        // clicked card highlighted before routing the new application.
        if (index < 0 || index >= _settings.Cards.Count) return;
        OpenAppPickerForCard(index, adding: true);
    }

    private void OpenAddCardPicker()
    {
        if (_modeSwitching || _exiting) return;
        OpenAppPickerForCard(Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1)), adding: true);
    }

    private void OpenAppPickerForCard(int index, bool adding)
    {
        if (_exiting || _modeSwitching) return;
        var sourceIndex = index >= 0 && index < _settings.Cards.Count
            ? index
            : Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1));
        var highlightedAtOpen = Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1));
        // "Put into this card" pickers allow apps already stored in this card
        // (to bring them to the top) and, while the card has capacity, apps
        // owned by another card. The latter are moved on selection.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedOwnersByIdentity = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pinnedIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var petTarget = AppCatalog.Get(DesktopPetService.AppKey);
        if (petTarget is not null) pinnedIdentities.Add(AppCatalog.AppIdentityKey(petTarget));
        for (var cardIndex = 0; cardIndex < _settings.Cards.Count; cardIndex++)
        {
            if (cardIndex == sourceIndex) continue;
            foreach (var bound in _settings.Cards[cardIndex].BoundApps ?? new List<string>())
            {
                used.Add(bound);
                if (string.Equals(bound, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase)) continue;
                var boundTarget = AppCatalog.Get(bound);
                if (boundTarget is null) continue;
                usedOwnersByIdentity.TryAdd(
                    AppCatalog.AppIdentityKey(boundTarget),
                    Loc.F("卡片 {0}", cardIndex + 1));
            }
        }
        var canMoveIn = sourceIndex >= 0 && sourceIndex < _settings.Cards.Count
            && _settings.Cards[sourceIndex].BoundCount() < CardPlacementPlanner.AppsPerCard;
        var current = sourceIndex >= 0 && sourceIndex < _settings.Cards.Count ? _settings.Cards[sourceIndex].AppKey : "";
        var title = adding
            ? Loc.F("添加应用 · 卡片 {0}", sourceIndex + 1)
            : Loc.F("切换应用 · 卡片 {0}", sourceIndex + 1);
        var subtitle = canMoveIn
            ? Loc.T("标有“从卡片 N 移入”的应用会从原卡片移动到本卡并切换为当前应用")
            : adding
                ? Loc.T("本卡已有 3 个应用：其他卡片应用暂不可移入，新应用会按容量规则放置")
                : Loc.T("本卡已有 3 个应用：其他卡片应用暂不可移入");
        var dialog = new AppPickerWindow(
            title,
            current,
            used,
            allowEmpty: false,
            subtitle: subtitle,
            usedOwnersByIdentity: usedOwnersByIdentity,
            allowMoveUsed: canMoveIn,
            pinnedIdentities: pinnedIdentities);
        _appPicker = dialog;
        _pickerSourceSlot = sourceIndex;
        _pickerHighlightedSlot = highlightedAtOpen;
        _pickerIsAdd = adding;
        AppLog.Write($"PickerOpen: kind={(adding ? "add" : "switch")} sourceSlot={sourceIndex} highlighted={highlightedAtOpen} cards=[{CardsSummary()}]");
        ShowPickerDialog(dialog, result =>
        {
            _pickerSourceSlot = -1;
            _pickerHighlightedSlot = -1;
            var origin = adding ? "add-picker" : "switch-picker";
            if (_exiting || string.IsNullOrWhiteSpace(result)) return;
            AppLog.Write($"PickerResult: kind={(adding ? "add" : "switch")} sourceSlot={sourceIndex} highlighted={highlightedAtOpen} picked={result}");
            PlaceNewApp(result, fromButton: true, sourceSlot: sourceIndex, highlightedForPlacement: highlightedAtOpen, origin: origin, allowMoveOwned: true);
        });
    }

    private void ShowPickerDialog(AppPickerWindow dialog, Action<string?> onClosed)
    {
        _view.SetOverlayInputBlocked(true);
        dialog.Closed += (_, _) =>
        {
            if (ReferenceEquals(_appPicker, dialog)) _appPicker = null;
            _view.SetOverlayInputBlocked(false);
            RestoreBackdropOrder();
            onClosed(dialog.Result);
        };
        dialog.Show();
    }
    private void CloseSelectedApp()
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey) || _settings.Cards.Count == 0)
        {
            return;
        }
        var index = Math.Clamp(_selectedCardIndex, 0, _settings.Cards.Count - 1);
        var card = _settings.Cards[index];
        var key = card.AppKey;
        if (string.IsNullOrWhiteSpace(key) || IsPetCardCard(card))
        {
            return;
        }
        var target = AppCatalog.Get(key);
        AppLog.Write($"CardClose: slot={index} app={key} label={target?.Label ?? key} boundCount={card.BoundCount()} entry=closeapp");
            SetBottomStatus(Loc.F("正在关闭 {0}…", target?.Label ?? key));
        // Route the command/legacy close entry through the same transaction as
        // the card header: wait for exit, then commit binding removal; on
        // timeout keep the card binding so the app can be reopened.
        _ = RemoveRecentAppCloseAllAsync(key);
    }

    private void RemoveSelectedCard()
    {
        RemoveCardAt(_selectedCardIndex);
    }

    private void RemoveCardAt(int cardIndex)
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey) || _settings.Cards.Count == 0)
        {
            return;
        }
        var index = Math.Clamp(cardIndex, 0, _settings.Cards.Count - 1);
        var card = _settings.Cards[index];
        if (IsPetCardCard(card))
        {
            SetBottomStatus("桌宠卡片固定常驻，不能移除", 4000);
            return;
        }
        var boundKeys = (card.BoundApps ?? new List<string>())
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (string.IsNullOrWhiteSpace(card.AppKey) && boundKeys.Count == 0)
        {
            RemoveEmptyCardSlotAt(index);
            return;
        }
        _ = RemoveCardTransactionAsync(card.Id, index, card.AppKey, boundKeys);
    }

    /// <summary>
    /// Whole-card close transaction. Every bound application is closed through
    /// AttemptCloseAppInstancesAsync first; the card is shifted out only after
    /// all of them confirm exit. Any timeout keeps the card and its remaining
    /// bindings untouched (already-closed apps stay as restartable bindings).
    /// </summary>
    private async Task RemoveCardTransactionAsync(string cardId, int expectedIndex, string topKey, List<string> boundKeys)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)) return;
        _removingRecentKey = "card:" + cardId;
        AppLog.Write($"CardRemove: begin slot={expectedIndex} top={topKey} bound=[{string.Join(",", boundKeys)}]");
        SetBottomStatus("正在关闭卡片内应用…");
        var ordered = new List<string>();
        if (!string.IsNullOrWhiteSpace(topKey)) ordered.Add(topKey);
        foreach (var key in boundKeys)
        {
            if (!ordered.Contains(key, StringComparer.OrdinalIgnoreCase)) ordered.Add(key);
        }
        var failedKey = "";
        var failure = "";
        try
        {
            foreach (var key in ordered)
            {
                var target = AppCatalog.Get(key);
                if (target is null) continue;
                var result = await AttemptCloseAppInstancesAsync(key, target.Label);
                if (!result.Success)
                {
                    failedKey = key;
                    failure = result.Failure;
                    break;
                }
                foreach (var handle in result.Requested)
                {
                    if (!Native.IsWindow(handle)) _windows.Forget(handle);
                }
                RemoveRecentHistoryKey(key);
                RefreshManagedMetadata();
                RefreshRecentApps();
                _view.RefreshShell();
            }
        }
        catch (Exception ex)
        {
            failure = "exception: " + ex.Message;
            AppLog.Write("CardRemove: exception " + ex);
        }
        if (failedKey.Length > 0)
        {
            var label = AppCatalog.Get(failedKey)?.Label ?? failedKey;
            SetBottomStatus(Loc.F("未能关闭卡片：{0} 仍在运行（{1}），卡片已保留", label, failure), 8000);
            AppLog.Write($"CardRemove: failed slot={expectedIndex} key={failedKey} reason={failure} action=keep-card");
            _removingRecentKey = null;
            RefreshRecentApps();
            RefreshManagedMetadata();
            BuildSlots();
            RepositionAll();
            _view.RefreshShell();
            return;
        }
        _removingRecentKey = null;
        var index = _settings.Cards.FindIndex(c => string.Equals(c.Id, cardId, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            RemoveEmptyCardSlotAt(index);
        }
        AppLog.Write($"CardRemove: completed cardId={cardId} closed=[{string.Join(",", ordered)}]");
    }

    /// <summary>Shifts a card out of its page. No process or window operations.</summary>
    private void RemoveEmptyCardSlotAt(int cardIndex)
    {
        if (cardIndex < 0 || cardIndex >= _settings.Cards.Count) return;
        var index = cardIndex;
        var pageBase = index / 3 * 3;
        var local = index - pageBase;
        var removed = _settings.Cards[index];
        var managed = _managed.FirstOrDefault(item => item.SlotIndex == index);
        if (managed is not null)
        {
            _managed.Remove(managed);
            _viewHidden.Remove(managed.Handle);
            _backgroundMinimized.Remove(managed.Handle);
            _backgroundParked.Remove(managed.Handle);
            _windows.Forget(managed.Handle);
        }
        foreach (var item in _managed)
        {
            if (item.SlotIndex > index && item.SlotIndex <= pageBase + 2)
            {
                item.SlotIndex--;
            }
        }
        for (var i = local; i < 2; i++)
        {
            _settings.Cards[pageBase + i] = _settings.Cards[pageBase + i + 1];
        }
        _settings.Cards[pageBase + 2] = new CardConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            AppKey = "",
            Span = 0,
            BoundApps = new List<string>(),
        };
        if (_selectedCardIndex == index)
        {
            _selectedCardIndex = Math.Min(index, pageBase + 2);
        }
        else if (_selectedCardIndex > index && _selectedCardIndex <= pageBase + 2)
        {
            _selectedCardIndex--;
        }
        if (_selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
            && string.IsNullOrEmpty(_settings.Cards[_selectedCardIndex].AppKey))
        {
            var activeIndices = Enumerable.Range(pageBase, Math.Min(3, _settings.Cards.Count - pageBase))
                .Where(i => !string.IsNullOrEmpty(_settings.Cards[i].AppKey))
                .ToArray();
            _selectedCardIndex = activeIndices.Length > 0
                ? activeIndices[Math.Clamp(_selectedCardIndex - pageBase, 0, activeIndices.Length - 1)]
                : pageBase;
        }
        if (_viewMode != "desktop")
        {
            SetDetailChrome(false);
            _viewMode = "desktop";
        }
        RemoveEmptyPages();
        MarkCustom();
        SettingsStore.Save(_settings);
        RefreshManagedMetadata();
        EnsureLayoutSpans();
        UpdateVisibleLayout(applyVisibility: true);
        BuildSlots();
        RepositionAll();
        var activeTarget = AppCatalog.Get(removed.AppKey);
        var closedCount = Math.Max(1, removed.BoundApps?.Count ?? 0);
        SetBottomStatus(activeTarget is null
            ? Loc.T("已关闭")
            : Loc.F("已关闭：{0}", activeTarget.Label) + (closedCount > 1 ? Loc.F(" 等 {0} 个应用", closedCount) : ""), 8000);
        _view.RefreshShell();
    }

    private void MarkCustom()
    {
        _settings.CurrentMode = "custom";
        _state.CurrentMode = "custom";
        _state.ModeLabel = "自定义";
        _state.SelectedCardIndex = _selectedCardIndex;
    }

    private static string GetModeLabel(string modeId)
    {
        return modeId == "custom" ? "自定义" : ScenarioModes.Get(modeId).Label;
    }

    private void OpenSettings()
    {
        if (_exiting)
        {
            return;
        }
            if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }
        try
        {
            var dialog = new SettingsWindow(_settings);
            _settingsWindow = dialog;
            _view.SetOverlayInputBlocked(true);
            AppLog.Write("Settings: dialog open");
            dialog.Closed += (_, _) =>
            {
                if (ReferenceEquals(_settingsWindow, dialog)) _settingsWindow = null;
                _view.SetOverlayInputBlocked(false);
                var result = dialog.Result;
                var accepted = result is not null;
                AppLog.Write($"Settings: dialog closed accepted={accepted}");
                if (accepted && !_exiting && result is not null)
                {
                    var previousAdmin = _settings.RunAsAdministrator;
                    var previousTheme = _settings.Theme;
                    var previousLanguage = _settings.Language;
                _settings = result;
                _settings.Normalize();
                var uiPreferencesChanged = !string.Equals(previousTheme, _settings.Theme, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(previousLanguage, _settings.Language, StringComparison.OrdinalIgnoreCase);
                if (uiPreferencesChanged)
                {
                    ApplyUiPreferencesHot(_settings.Theme, _settings.Language);
                }
                ApplyExcludedProcesses();
                SyncScenarioModes();
                _state.CurrentMode = _settings.CurrentMode;
                _state.ModeLabel = GetModeLabel(_settings.CurrentMode);
                _state.CycleModeEnabled = _settings.CycleModeEnabled;
                _state.CycleIntervalMinutes = _settings.CycleIntervalMinutes;
                _nextCycleAtUtc = DateTime.MinValue;
                SettingsStore.Save(_settings);
                UpdateTopItems();
                RefreshTrayItems(force: true);
                _view.SetWallpaper(_settings.WallpaperPath);
                    EnsureLayoutSpans();
                    UpdateVisibleLayout(applyVisibility: true);
                    BuildSlots();
                    RepositionAll();
                    ApplyPetProviderSettings();
                    HotkeysChanged?.Invoke();
                    AppLog.Write("Hotkeys: settings applied");
                    var adminChanged = previousAdmin != _settings.RunAsAdministrator;
                SetBottomStatus(uiPreferencesChanged
                        ? "外观/语言设置已立即应用"
                        : adminChanged
                        ? (_settings.RunAsAdministrator
                            ? "设置已保存：下次启动将以管理员身份运行（会弹出 UAC）"
                            : "设置已保存：下次启动将普通启动")
                        : "设置已保存");
                    _view.RefreshShell();
                    AppLog.Write($"Settings: applied RunAsAdministrator={_settings.RunAsAdministrator}");
                    if (dialog.RestartAsAdministrator && !_exiting && !Native.IsCurrentProcessElevated())
                    {
                        RestartAsAdministrator();
                    }
                }
                _view.RefreshShell();
                _view.UpdateLayout();
                RestoreBackdropOrder();
            };
            dialog.Show();
        }
        catch (Exception error)
        {
            _settingsWindow = null;
            _view.SetOverlayInputBlocked(false);
            AppLog.Write("Settings error: " + error);
            SetBottomStatus("打开设置失败");
        }
    }

    /// <summary>
    /// 语言热切换：已打开的 CardDesk 窗口不重建、不重启任何托管应用，
    /// 只重绑当前可见的文字与菜单。
    /// </summary>
    private void RefreshLanguageInOpenWindows()
    {
        try
        {
            Loc.Apply(_view);
            _settingsWindow?.RefreshLanguage();
            _appPicker?.RefreshLanguage();
            _appCatalogWindow?.RefreshLanguage();
            _messageCenterWindow?.RefreshLanguage();
            _messageToastWindow?.RefreshLanguage();
            _trayFlyout?.RefreshLanguage();
            _recentDeleteDialog?.RefreshLanguage();
            _petPeekWindow?.RefreshLanguage();
            _detailTopShield?.RefreshLanguage();
            _edgeGestureHud?.RefreshLanguage();
            _view.RefreshTheme();
        }
        catch (Exception error)
        {
            AppLog.Write("Language hot refresh failed: " + error.Message);
        }
    }

    /// <summary>
    /// 主题/语言保存后的原地应用：更新静态资源颜色、刷新标题栏、重绑文字与重绘主界面。
    /// 不关闭、不重启 DSH/浏览器/微信等任何用户应用。
    /// </summary>
    private void ApplyUiPreferencesHot(string theme, string language)
    {
        UiTheme.ChangeMode(theme);
        Loc.SetLanguage(language);
        foreach (var managed in _managed)
        {
            try { WindowManager.RefreshTitlebar(managed); } catch { }
        }
        RefreshLanguageInOpenWindows();
        _view.RefreshTheme();
        _view.UpdateLayout();
    }

    private void RestartAsAdministrator()
    {
        if (_exiting || Native.IsCurrentProcessElevated()) return;
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)) return;
        try
        {
            AppLog.Write("AdminRestart: requesting elevated relaunch");
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "--elevated-takeover",
            };
            var launched = Process.Start(start);
            if (launched is null)
            {
                AppLog.Write("AdminRestart: elevated relaunch returned null");
                SetBottomStatus("未能启动管理员实例，当前继续普通运行");
                return;
            }
            AppLog.Write($"AdminRestart: elevated pid={launched.Id}; exiting current instance");
            RequestExit();
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            AppLog.Write($"AdminRestart: elevation failed/cancelled err={error.NativeErrorCode} ({error.Message})");
            SetBottomStatus(error.NativeErrorCode == 1223
                ? "已取消管理员启动，当前继续普通运行；下次启动会再次请求 UAC"
                : "管理员启动失败，当前继续普通运行");
        }
        catch (Exception error)
        {
            AppLog.Write("AdminRestart: failed: " + error);
            SetBottomStatus("管理员启动失败，当前继续普通运行");
        }
    }

    private void RestoreBackdropOrder()
    {
        if (_viewMode == "detail" || _detailChromeActive || _backdropHandle == IntPtr.Zero)
        {
            return;
        }
        Native.SetWindowPos(
            _backdropHandle,
            Native.HWND_BOTTOM,
            0,
            0,
            0,
            0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _view.RefreshShell();
    }

    private void EnsureBackdropBehindApps()
    {
        if (_exiting || _viewMode == "detail" || _detailChromeActive)
        {
            return;
        }
        if (_settingsWindow is not null || _appPicker is not null || _appCatalogWindow is not null || _messageCenterWindow is not null)
        {
            return;
        }
        foreach (var managed in _managed)
        {
            if (!_windows.IsAlive(managed) || _viewHidden.Contains(managed.Handle)
                || Native.IsIconic(managed.Handle) || !Native.IsWindowVisible(managed.Handle))
            {
                continue;
            }
            if (!Native.GetWindowRect(managed.Handle, out var rect) || rect.Width < 10 || rect.Height < 10)
            {
                continue;
            }
            var point = new Native.POINT
            {
                X = rect.Left + rect.Width / 2,
                Y = rect.Top + rect.Height / 2,
            };
            var root = Native.GetAncestor(Native.WindowFromPoint(point), 2);
            if (root == _backdropHandle)
            {
                AppLog.Write("Backdrop order guard: main window was above app; restoring bottom");
                RestoreBackdropOrder();
                return;
            }
        }
    }

    private void UpdateSelectedCardFromForeground()
    {
        if (_exiting || _viewMode == "detail" || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            return;
        }
        if (DateTime.UtcNow < _selectionOverrideUntilUtc)
        {
            return;
        }
        var foreground = Native.GetForegroundWindow();
        if (_selectionOverrideForeground != IntPtr.Zero && foreground == _selectionOverrideForeground)
        {
            // The caller explicitly selected a card while the system still reports the
            // previous foreground window. Do not undo that selection until focus really moves.
            return;
        }
        _selectionOverrideForeground = IntPtr.Zero;
        if (foreground == IntPtr.Zero)
        {
            return;
        }
        if (_startupForeground != IntPtr.Zero)
        {
            if (foreground == _startupForeground)
            {
                return;
            }
            _startupForeground = IntPtr.Zero;
        }
        Native.GetWindowThreadProcessId(foreground, out var processId);
        if (processId == (uint)Environment.ProcessId)
        {
            _lastForegroundAppProbe = foreground;
            _lastForegroundAppProbeValid = true;
            return;
        }

        // The actual foreground HWND matters, not just its process: Edge and Weixin
        // can own several top-level windows while only one is mounted in a card.
        var managed = _managed.FirstOrDefault(item => _windows.IsAlive(item) && item.Handle == foreground);
        if (managed is not null)
        {
            var visible = _state.VisibleCardIndices;
            if (visible is not null && visible.Contains(managed.SlotIndex))
            {
                if (managed.SlotIndex == _selectedCardIndex)
                {
                    return;
                }
                _selectedCardIndex = managed.SlotIndex;
                _state.SelectedCardIndex = _selectedCardIndex;
                TriggerPetWalkIfChanged();
                RefreshRecentApps();
                RefreshPetVisual(force: true);
                _view.RefreshShell();
                return;
            }
            if (_viewMode == "desktop")
            {
                // The window already belongs to a card's top app, but that card is on
                // another screen or hidden by the current layout. Follow the app.
                _lastForegroundAppProbe = foreground;
                _lastForegroundAppProbeValid = true;
                AppLog.Write($"ForegroundApp: hwnd=0x{foreground.ToInt64():X} managed-slot={managed.SlotIndex + 1} page-switch");
                SelectCard(managed.SlotIndex);
            }
            return;
        }

        if (_viewMode != "desktop")
        {
            return;
        }
        if (_lastForegroundAppProbeValid && foreground == _lastForegroundAppProbe)
        {
            return;
        }
        _lastForegroundAppProbe = foreground;
        _lastForegroundAppProbeValid = true;
        TryActivateBoundAppForForeground(foreground);
    }

    /// <summary>
    /// If the newly focused window is an app stored in a card's BoundApps stack,
    /// bring that exact window into its home card (switching the card's top app
    /// when needed and following the card to its screen). Unbound apps are ignored.
    /// </summary>
    private bool TryActivateBoundAppForForeground(IntPtr foreground)
    {
        if (_exiting || _modeSwitching || !string.IsNullOrEmpty(_removingRecentKey)
            || _viewMode != "desktop" || Native.IsWindowAboveSelfPrivilege(foreground))
        {
            return false;
        }
        var candidate = _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true)
            .FirstOrDefault(item => item.Handle == foreground);
        if (candidate is null)
        {
            return false;
        }
        var homeSlot = ForegroundCardSwitchPolicy.FindHomeSlot(_settings, candidate, out var boundKey);
        if (homeSlot < 0 || homeSlot >= _settings.Cards.Count)
        {
            return false;
        }
        var card = _settings.Cards[homeSlot];
        if (card.BoundApps is null)
        {
            return false;
        }
        var normalized = card.BoundApps.FirstOrDefault(item =>
            string.Equals(item, boundKey, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }
        var topChanged = !string.Equals(card.AppKey, normalized, StringComparison.OrdinalIgnoreCase);
        var current = _managed.FirstOrDefault(item => item.SlotIndex == homeSlot && _windows.IsAlive(item));
        var instanceChanged = current is null || current.Handle != foreground;
        if (!topChanged && !instanceChanged)
        {
            // Only the highlight or page was out of sync.
            if (_selectedCardIndex != homeSlot || _settings.CurrentPage != homeSlot / 3)
            {
                SelectCard(homeSlot);
            }
            return true;
        }
        if (topChanged)
        {
            card.ActivateBoundApp(normalized);
        }
        _selectedCardIndex = homeSlot;
        _settings.CurrentPage = homeSlot / 3;
        _selectionOverrideUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _selectionOverrideForeground = foreground;
        _preferredInstanceHandle = foreground;
        _preferredInstanceKey = normalized;
        _preferredInstanceSlot = homeSlot;
        TouchRecentApp(normalized);
        UpdateVisibleLayout(applyVisibility: false);
        SettingsStore.Save(_settings);
        _view.RefreshShell();
        AppLog.Write($"ForegroundApp: hwnd=0x{foreground.ToInt64():X} slot={homeSlot + 1} key={normalized} topChanged={topChanged} instanceChanged={instanceChanged} -> pull-to-card");
        _ = ApplyConfigurationAsync("正在切换应用…", "应用已切换", activateSelected: true, launchSlot: homeSlot);
        return true;
    }

    private void OnTick()
    {
        if (_exiting)
        {
            return;
        }
        var tickStart = Stopwatch.GetTimestamp();
        RenderStats.TickCount++;
        if (ProcessCommandFile())
        {
            return;
        }
        _state.Now = DateTime.Now;
        RefreshPetVisual();
        PersistRecoverySnapshotIfDirty();
        TickCycleMode();
        var sectionStart = Stopwatch.GetTimestamp();
        UpdateMetrics();
        RenderStats.MetricsTicks += Stopwatch.GetTimestamp() - sectionStart;
        sectionStart = Stopwatch.GetTimestamp();
        RefreshTrayItems();
        RenderStats.TrayTicks += Stopwatch.GetTimestamp() - sectionStart;
        sectionStart = Stopwatch.GetTimestamp();
        RefreshManagedMetadata();
        RenderStats.MetadataTicks += Stopwatch.GetTimestamp() - sectionStart;
        AdoptPendingTargets();
        CleanupOrphanManagedWindows();
        MonitorAppMessages();
        sectionStart = Stopwatch.GetTimestamp();
        MonitorNotifications();
        MonitorAudioAlerts();
        RenderStats.NotifyTicks += Stopwatch.GetTimestamp() - sectionStart;
        if (_viewMode == "detail")
        {
            var detailManaged = _managed.FirstOrDefault(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item));
            if (detailManaged is not null && Native.IsZoomed(detailManaged.Handle))
            {
                AppLog.Write("Detail native maximize intercepted -> desktop");
                ExitToDesktop("three");
            }
        }
        if (_viewMode == "detail"
            && !_managed.Any(item => item.SlotIndex == _selectedCardIndex && _windows.IsAlive(item)))
        {
            ExitToDesktop("three");
        }
        ApplyViewVisibility();
        sectionStart = Stopwatch.GetTimestamp();
        BuildSlots();
        RenderStats.BuildSlotsTicks += Stopwatch.GetTimestamp() - sectionStart;
        sectionStart = Stopwatch.GetTimestamp();
        RepositionAll();
        RenderStats.RepositionTicks += Stopwatch.GetTimestamp() - sectionStart;
        if (!_taskbarHidden)
        {
            HideTaskbar();
        }
        if (_bottomStatusUntil != DateTime.MinValue && DateTime.Now > _bottomStatusUntil)
        {
            _bottomStatusUntil = DateTime.MinValue;
            _state.BottomStatus = "";
        }
        RefreshRecentAppsThrottled();
        _view.RefreshShell();
        RenderStats.OnTickTicks += Stopwatch.GetTimestamp() - tickStart;
    }

    private void TickCycleMode()
    {
        _state.CycleModeEnabled = _settings.CycleModeEnabled;
        _state.CycleIntervalMinutes = _settings.CycleIntervalMinutes;
        if (!_settings.CycleModeEnabled || _modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey) || _recentDeleteDialog is not null)
        {
            _nextCycleAtUtc = DateTime.MinValue;
            _state.CycleRemainingSeconds = 0;
            return;
        }
        if (_nextCycleAtUtc == DateTime.MinValue)
        {
            _nextCycleAtUtc = DateTime.UtcNow.AddMinutes(_settings.CycleIntervalMinutes);
        }
        var remaining = _nextCycleAtUtc - DateTime.UtcNow;
        _state.CycleRemainingSeconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
        if (remaining.TotalSeconds > 0)
        {
            return;
        }
        _nextCycleAtUtc = DateTime.UtcNow.AddMinutes(_settings.CycleIntervalMinutes);
        if (_viewMode != "desktop")
        {
            ExitToDesktop("three");
        }
        var modes = ScenarioModes.All;
        var current = Array.FindIndex(modes, mode => mode.Id == _settings.CurrentMode);
        var next = modes[(Math.Max(0, current) + 1) % modes.Length];
        _cycleIndex++;
        AppLog.Write($"CycleMode: rotate mode {_settings.CurrentMode} -> {next.Id} interval={_settings.CycleIntervalMinutes}m");
        ApplyMode(next.Id);
    }

    private bool ProcessCommandFile()
    {
        try
        {
            if (!File.Exists(CommandFile))
            {
                return false;
            }
            var rawCommand = File.ReadAllText(CommandFile).Trim();
            var command = rawCommand.ToLowerInvariant();
            File.Delete(CommandFile);
            if (command == "exit")
            {
                try { _appCatalogWindow?.Close(); } catch { }
                try { _settingsWindow?.Close(); } catch { }
                Exit();
                return true;
            }
            if (command == "reset")
            {
                ResetGrid();
            }
            else if (command == "settings")
            {
                OpenSettings();
            }
            else if (command == "closesettings")
            {
                try { _settingsWindow?.Close(); } catch { }
            }
            else if (command == "closepicker")
            {
                try { _appPicker?.Close(); } catch { }
            }
            else if (command == "pickerscrolltest")
            {
                _appPicker?.ScrollToEndForVerification();
            }
            else if (command == "catalogscrollinfo")
            {
                AppLog.Write("CatalogScroll: " + (_appCatalogWindow?.ScrollDiagnostics ?? "(catalog closed)"));
            }
            else if (command.StartsWith("catalogscrolltest:", StringComparison.Ordinal)
                && int.TryParse(command.Substring("catalogscrolltest:".Length), out var catalogScrollNotches))
            {
                _appCatalogWindow?.ScrollByNotchesForVerification(catalogScrollNotches);
            }
            else if (command == "openaddpicker")
            {
                OpenAppPickerForCard(Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _settings.Cards.Count - 1)), adding: true);
            }
            else if (command.StartsWith("openaddcard:", StringComparison.Ordinal) && int.TryParse(command.Substring("openaddcard:".Length), out var addSource))
            {
                OpenAppPickerForCard(addSource, adding: true);
            }
            else if (command.StartsWith("pickerfilter:", StringComparison.Ordinal))
            {
                _appPicker?.FilterForVerification(rawCommand.Substring("pickerfilter:".Length).Trim());
            }
            else if (command.StartsWith("pickerchoose:", StringComparison.Ordinal))
            {
                _appPicker?.AcceptTargetForVerification(rawCommand.Substring("pickerchoose:".Length).Trim());
            }
            else if (command == "return")
            {
                ReturnDesktop();
            }
            else if (command.StartsWith("layout:", StringComparison.Ordinal))
            {
                SetLayout(command.Substring("layout:".Length));
            }
            else if (command.StartsWith("focus:", StringComparison.Ordinal) && int.TryParse(command.Substring("focus:".Length), out var focusIndex))
            {
                EnterFocus(focusIndex);
            }
            else if (command.StartsWith("detail:", StringComparison.Ordinal) && int.TryParse(command.Substring("detail:".Length), out var detailIndex))
            {
                EnterDetail(detailIndex);
            }
            else if (command.StartsWith("clickcard:", StringComparison.Ordinal) && int.TryParse(command.Substring("clickcard:".Length), out var clickIndex))
            {
                OnCardActivate(clickIndex);
            }
            else if (command.StartsWith("wallpaper:", StringComparison.Ordinal))
            {
                ApplyWallpaper(rawCommand.Substring("wallpaper:".Length).Trim());
            }
            else if (command.StartsWith("onlinewallpaper:", StringComparison.Ordinal))
            {
                _ = ApplyOnlineWallpaperAsync(command.Substring("onlinewallpaper:".Length).Trim());
            }
            else if (command.StartsWith("message:", StringComparison.Ordinal))
            {
                var rawMessage = rawCommand.Substring("message:".Length).Trim();
                var separator = rawMessage.IndexOf('|');
                if (separator > 0)
                {
                    AddMessage(rawMessage.Substring(0, separator), rawMessage.Substring(separator + 1));
                }
                else
                {
                    AddMessage("应用", rawMessage);
                }
            }
            else if (command == "clearmessages")
            {
                ClearMessages();
            }
            else if (command == "audioprobe" || command == "audioprobe:")
            {
                _lastAudioErrorCount = 0;
                AppLog.Write("AudioProbe: tick trigger");
                MonitorAudioAlerts();
                AppLog.Write("AudioProbe: status pids=" + _lastAudioWatchedSignature
                    + " lastError=" + _audioMonitor.LastError
                    + " lastPeakMilli=" + _audioMonitor.LastPeakMilli.ToString(CultureInfo.InvariantCulture)
                    + " alertCount=" + _audioAlertCounts.GetValueOrDefault(NotificationAppKind.WeChat).ToString(CultureInfo.InvariantCulture)
                    + " anyActive=" + _audioMonitor.AnyActive
                    + " voiceActive=" + _wechatAudioDetector.IsVoiceActive
                    + " voiceAlert=" + _wechatVoiceAlertActive
                    + " sessions=" + _audioMonitor.LastSessionStatus);
            }
            else if (command == "voicetoast:on")
            {
                RegisterWeChatVoiceAlert();
                AppLog.Write("Test: simulated WeChat voice alert start");
            }
            else if (command == "voicetoast:off")
            {
                EndWeChatVoiceAlert();
                AppLog.Write("Test: simulated WeChat voice alert end");
            }
            else if (command == "toastinfo")
            {
                var toast = _messageToastWindow;
                AppLog.Write($"ToastInfo: present={toast is not null} visible={(toast?.IsVisible ?? false)} persistent={(toast?.IsPersistent ?? false)} voice={(toast?.IsVoiceAlert ?? false)} voiceAlertActive={_wechatVoiceAlertActive} queued={_messageQueue.Count}");
            }
            else if (command == "spectruminfo")
            {
                var decision = _wechatAudioDetector.LastDecision;
                AppLog.Write($"SpectrumInfo: mode={_wechatAudioCapture.CaptureMode} error={_wechatAudioCapture.LastError} running={_wechatAudioCapture.IsRunning} frames={_wechatAudioCapture.FramesReceived} bytes={_wechatAudioCapture.BytesCaptured} active={decision.Active} low={decision.LowEnergy:F5} mid={decision.MidEnergy:F5} high={decision.HighEnergy:F5} broadband={decision.Broadband} rhythm={decision.Rhythm} fingerprint={decision.FingerprintScore:F3} fixed={decision.FixedNotification} candidate={decision.CallCandidate} voice={_wechatAudioDetector.IsVoiceActive}");
            }
            else if (command == "uiinfo")
            {
                AppLog.Write($"UiInfo: theme={UiTheme.Mode} light={UiTheme.IsLight} language={Loc.Language} {_view.ThemeBrushSummary} settingsOpen={_settingsWindow is { IsVisible: true }} pickerOpen={_appPicker is { IsVisible: true }} messageCenterOpen={_messageCenterWindow is { IsVisible: true }}");
            }
            else if (command == "wechataudio:remove")
            {
                try { if (System.IO.File.Exists(WeChatFingerprintStore.FilePath)) System.IO.File.Delete(WeChatFingerprintStore.FilePath); } catch { }
                AppLog.Write("Test: WeChat notification fingerprint removed");
            }
            else if (command == "wechataudio:selftest")
            {
                var samples = new float[16000 * 3];
                for (var i = 0; i < samples.Length; i++)
                {
                    var t = i / 16000.0;
                    samples[i] = (float)(0.25 * Math.Sin(2 * Math.PI * 120 * t)
                        + 0.25 * Math.Sin(2 * Math.PI * 1000 * t)
                        + 0.25 * Math.Sin(2 * Math.PI * 6000 * t));
                }
                var analysis = _wechatAudioCapture.AnalyzeInjected(samples, 16000);
                var fingerprint = WeChatFingerprintStore.Load();
                var frame = new WeChatAudioFrame(analysis.LowEnergy, analysis.MidEnergy, analysis.HighEnergy,
                    analysis.TotalEnergy, analysis.SpectralCentroidHz, analysis.SpectralBandwidthHz, analysis.Fingerprint);
                var evt = _wechatAudioDetector.Advance(DateTime.UtcNow, true, frame,
                    fingerprint is { } known ? new[] { known } : default);
                AppLog.Write($"SelfTest: WeChat spectrum event={evt} broadband={analysis.BroadbandRatio:F3} low={analysis.LowEnergy:F5} mid={analysis.MidEnergy:F5} high={analysis.HighEnergy:F5} voice={_wechatAudioDetector.IsVoiceActive} capture={_wechatAudioCapture.CaptureMode}");
            }
            else if (command.StartsWith("wechataudio:", StringComparison.Ordinal))
            {
                var path = rawCommand.Substring("wechataudio:".Length).Trim();
                var imported = WeChatFingerprintStore.Import(path);
                AppLog.Write(imported is null ? "Test: WeChat notification fingerprint import failed" : "Test: WeChat notification fingerprint imported");
            }
            else if (command == "messages")
            {
                OpenMessageCenter();
            }
            else if (command == "appcatalog")
            {
                OpenAppCatalog();
            }
            else if (command == "switchapp")
            {
                OpenSwitchAppPicker();
            }
            else if (command == "closeappcatalog")
            {
                try { _appCatalogWindow?.Close(); } catch { }
            }
            else if (command.StartsWith("recentapp:", StringComparison.Ordinal))
            {
                OpenRecentApp(command.Substring("recentapp:".Length));
            }
            else if (command.StartsWith("catalogapp:", StringComparison.Ordinal))
            {
                var id = command.Substring("catalogapp:".Length);
                var app = InstalledAppService.GetAll().FirstOrDefault(item =>
                    string.Equals(item.AppId, id, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Name, id, StringComparison.OrdinalIgnoreCase));
                if (app is not null)
                {
                    AppLog.Write("AppCatalog: " + app.Name + " | " + app.AppId);
                    OpenFromAppCatalog(app);
                }
                else
                {
                    AppLog.Write("AppCatalog: no match " + id);
                }
            }
            else if (command.StartsWith("adoptcheck:", StringComparison.Ordinal))
            {
                _ = RunAdoptCheckAsync(command.Substring("adoptcheck:".Length));
            }
            else if (command == "adoptaudit:static")
            {
                RunStaticAdoptAudit();
            }
            else if (command.StartsWith("removerecent:", StringComparison.Ordinal))
            {
                _ = RemoveRecentAppCloseAllAsync(command.Substring("removerecent:".Length), removeIdentityAliases: true);
            }
            else if (command.StartsWith("removeconfirm:", StringComparison.Ordinal))
            {
                OnRecentAppDeleteRequested(command.Substring("removeconfirm:".Length));
            }
            else if (command == "recentdeleteyes" || command == "recentdeletecancel")
            {
                _recentDeleteDialog?.AcceptForVerification(command == "recentdeleteyes");
            }
            else if (command.StartsWith("recentpress:", StringComparison.Ordinal))
            {
                var pressed = _view.BeginRecentPressForVerification(command.Substring("recentpress:".Length));
                AppLog.Write($"RecentEdit: press-start key={command.Substring("recentpress:".Length)} accepted={pressed}");
            }
            else if (command == "recentrelease")
            {
                _view.CancelRecentPressForVerification();
            }
            else if (command == "recenteditexit")
            {
                _view.ExitRecentEditMode();
            }
            else if (command == "recenteditstate")
            {
                AppLog.Write($"RecentEditState: active={_view.IsRecentEditMode} angles=[{_view.RecentWobbleAnglesForVerification()}] count={_state.RecentApps.Count}");
            }
            else if (command == "petstate")
            {
                RefreshPetVisual(force: true);
                AppLog.Write("DesktopPetState: " + _state.PetDebugSummary + " peek=" + _state.PetPeekLabel + " pending=" + _walkInProgressForLog());
            }
            else if (command == "selfcheck" || command == "selfcheck:write")
            {
                RunSelfCheck();
            }
            else if (command == "displayrefresh")
            {
                OnDisplayChanged();
            }
            else if (command == "backupsettings")
            {
                SettingsStore.EnsureStartupBackup();
                var copy = Path.Combine(AppPaths.DataDirectory, "settings.backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                try
                {
                    if (File.Exists(SettingsStore.FilePath))
                    {
                        File.Copy(SettingsStore.FilePath, copy, overwrite: true);
                        AppLog.Write("Settings: manual backup " + copy);
        SetBottomStatus(Loc.T("已备份当前配置：") + Path.GetFileName(copy), 6000);
                    }
                }
                catch (Exception error)
                {
                    AppLog.Warn("Settings: manual backup failed " + error.Message);
                }
            }
            else if (command.StartsWith("exclude:", StringComparison.Ordinal))
            {
                var rawExclude = rawCommand.Substring("exclude:".Length);
                _settings.ExcludedProcesses = rawExclude
                    .Split(new[] { ',', '，', ';', '；', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(item => item.Trim().ToLowerInvariant())
                    .Where(item => item.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                ApplyExcludedProcesses();
                SettingsStore.Save(_settings);
                AppLog.Write("Exclusions: updated [" + string.Join(",", _settings.ExcludedProcesses) + "]");
                SetBottomStatus(_settings.ExcludedProcesses.Count == 0
                    ? "已清空排除托管进程"
                    : "已排除托管进程：" + string.Join(", ", _settings.ExcludedProcesses), 5000);
            }
            else if (command.StartsWith("mute:", StringComparison.Ordinal))
            {
                var rawMute = rawCommand.Substring("mute:".Length);
                _settings.MutedMessageSources = MessageStore.NormalizeSources(
                    rawMute.Split(new[] { ',', '，', ';', '；', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
                SettingsStore.Save(_settings);
                AppLog.Write("MessageMute: updated [" + string.Join(",", _settings.MutedMessageSources) + "]");
                SetBottomStatus(_settings.MutedMessageSources.Count == 0
                    ? "已清空消息静音来源"
                    : "消息静音来源：" + string.Join(", ", _settings.MutedMessageSources), 5000);
                _view.RefreshShell();
            }
            else if (command == "petselect")
            {
                var index = FindPetCardIndex();
                if (index >= 0) SelectCard(index);
            }
            else if (command.StartsWith("petpoke", StringComparison.Ordinal))
            {
                OnPetPokeRequested();
            }
            else if (command.StartsWith("petassets:", StringComparison.Ordinal))
            {
                _settings.PetAssetDirectory = rawCommand.Substring("petassets:".Length).Trim();
                _settings.Normalize();
                SettingsStore.Save(_settings);
                ApplyPetProviderSettings();
                SetBottomStatus(string.IsNullOrWhiteSpace(_settings.PetAssetDirectory)
                    ? "桌宠素材目录已恢复自动"
                    : "已切换桌宠素材目录：" + _desktopPet.SourceLabel, 5000);
            }
            else if (command.StartsWith("petpeeks:", StringComparison.Ordinal))
            {
                _settings.PetPeekDirectory = rawCommand.Substring("petpeeks:".Length).Trim();
                _settings.Normalize();
                SettingsStore.Save(_settings);
                ApplyPetProviderSettings();
                SetBottomStatus(string.IsNullOrWhiteSpace(_settings.PetPeekDirectory)
                    ? "桌宠偷看图目录已恢复自动"
                    : "已切换桌宠偷看图目录：" + _desktopPet.SourceLabel, 5000);
            }
            else if (command == "tray")
            {
                OpenTrayFlyout();
            }
            else if (command == "closetray")
            {
                try { _trayFlyout?.Close(); } catch { }
                _trayFlyout = null;
            }
            else if (command == "closeapp")
            {
                CloseSelectedApp();
            }
            else if (command == "closecard")
            {
                RemoveSelectedCard();
            }
            else if (command.StartsWith("cardclose:", StringComparison.Ordinal)
                && int.TryParse(command.Substring("cardclose:".Length), out var closeSlot))
            {
                OnWindowControl(closeSlot, WindowAction.Close);
            }
            else if (command.StartsWith("mode:", StringComparison.Ordinal))
            {
                ApplyMode(command.Substring("mode:".Length));
            }
            else if (command.StartsWith("addmode:", StringComparison.Ordinal))
            {
                AddCustomScenarioModeFromCurrent(rawCommand.Substring("addmode:".Length).Trim());
            }
            else if (command.StartsWith("delmode:", StringComparison.Ordinal))
            {
                RemoveCustomScenarioMode(rawCommand.Substring("delmode:".Length).Trim());
            }
            else if (command == "modes")
            {
                AppLog.Write("ScenarioModes: active=" + _settings.CurrentMode + " all=[" + string.Join("; ",
                    ScenarioModes.All.Select(mode => mode.Id + ":" + mode.Label + ":" + string.Join("/", mode.Targets.Select(target => target.Key)))) + "]");
            }
            else if (command == "perf")
            {
                AppLog.Write(RenderStats.Snapshot());
                RenderStats.Reset();
                SetBottomStatus("性能统计已写入日志", 4000);
            }
            else if (command == "hotkeys")
            {
                AppLog.Write("Hotkeys: configured [" + string.Join(", ", HotkeyCatalog.All.Select(action =>
                    action.Id + "=" + (_settings.Hotkeys.TryGetValue(action.Id, out var configuredHotkey) && configuredHotkey.Length > 0
                        ? configuredHotkey
                        : "(disabled)"))) + "] suppressed=" + HotkeysSuppressed);
            }
            else if (command.StartsWith("hotkey:", StringComparison.Ordinal))
            {
                var hotkeyArg = rawCommand.Substring("hotkey:".Length);
                var equals = hotkeyArg.IndexOf('=');
                if (equals <= 0)
                {
                    SetBottomStatus("用法：hotkey:<动作>=<组合键>");
                }
                else
                {
                    var actionId = hotkeyArg.Substring(0, equals).Trim().ToLowerInvariant();
                    var rawGesture = hotkeyArg.Substring(equals + 1).Trim();
                    var action = HotkeyCatalog.Find(actionId);
                    if (action is null)
                    {
                        SetBottomStatus(Loc.T("未知快捷键动作：") + actionId);
                    }
                    else
                    {
                        var canonical = "";
                        var valid = true;
                        if (rawGesture.Length > 0)
                        {
                            if (!HotkeyGesture.TryParse(rawGesture, out var parsedGesture, out var gestureError) || parsedGesture is null)
                            {
                                valid = false;
                        SetBottomStatus(Loc.T("快捷键无效：") + gestureError);
                                AppLog.Warn("Hotkeys: invalid action=" + actionId + " raw=" + rawGesture + " error=" + gestureError);
                            }
                            else
                            {
                                canonical = parsedGesture.Canonical;
                                var conflict = FindHotkeyConflict(actionId, canonical);
                                if (conflict.Length > 0)
                                {
                                    valid = false;
                            SetBottomStatus(Loc.F("{0} 已被「{1}」使用", canonical, conflict));
                                    AppLog.Warn("Hotkeys: conflict action=" + actionId + " gesture=" + canonical + " with=" + conflict);
                                }
                            }
                        }
                        if (valid)
                        {
                            _settings.Hotkeys[actionId] = canonical;
                            _settings.Normalize();
                            SettingsStore.Save(_settings);
                            HotkeysChanged?.Invoke();
                            AppLog.Write("Hotkeys: updated " + actionId + "=" + (canonical.Length == 0 ? "(disabled)" : canonical));
                            SetBottomStatus(canonical.Length == 0
                                ? Loc.F("已禁用快捷键：{0}", Loc.T(action.Label))
                                : Loc.F("已设置快捷键 {0}：{1}", Loc.T(action.Label), canonical), 5000);
                        }
                    }
                }
            }
            else if (command.StartsWith("selectcard:", StringComparison.Ordinal) && int.TryParse(command.Substring("selectcard:".Length), out var cardIndex))
            {
                SelectCard(cardIndex);
            }
            else if (command.StartsWith("switchapp:", StringComparison.Ordinal))
            {
                var key = command.Substring("switchapp:".Length);
                if (_settings.Cards.Count > 0)
                {
                    AppLog.Write($"SwitchApp: key={key} selected={_selectedCardIndex} cards=" +
                        string.Join(",", _settings.Cards.Select(card => string.IsNullOrEmpty(card.AppKey) ? "_" : card.AppKey)));
                    // Explicit test/configuration hook keeps legacy replace semantics and
                    // replaces the selected card's owned-app set with one explicit app.
                    _settings.Cards[Math.Clamp(_selectedCardIndex, 0, _settings.Cards.Count - 1)]
                    .SetSingleApp(key == "empty" ? "" : CanonicalAppKey(key));
                    MarkCustom();
                    SettingsStore.Save(_settings);
                    _ = ApplyConfigurationAsync("正在切换应用…", "应用已切换", launchSlot: Math.Clamp(_selectedCardIndex, 0, _settings.Cards.Count - 1));
                }
            }
            else if (command.StartsWith("addcard:", StringComparison.Ordinal))
            {
                var key = command.Substring("addcard:".Length);
                AddCardToWorkspace(key);
            }
            else if (command == "raisebackdrop")
            {
                var previous = Native.SetActiveWindow(_backdropHandle);
                AppLog.Write($"Test: raised backdrop, previous active=0x{previous.ToInt64():X}");
            }
            else if (command == "nextpage")
            {
                ChangePage(1);
            }
            else if (command == "prevpage")
            {
                ChangePage(-1);
            }
            else if (command.StartsWith("page:", StringComparison.Ordinal) && int.TryParse(command.Substring("page:".Length), out var pageNumber))
            {
                GoToPage(pageNumber);
            }
            else if (command == "cyclelayout")
            {
                CycleLayout();
            }
            else if (command.StartsWith("cyclemode:", StringComparison.Ordinal))
            {
                var value = command.Substring("cyclemode:".Length);
                if (value == "on" || value == "true")
                {
                    _settings.CycleModeEnabled = true;
                    _nextCycleAtUtc = DateTime.MinValue;
                }
                else if (value == "off" || value == "false")
                {
                    _settings.CycleModeEnabled = false;
                    _nextCycleAtUtc = DateTime.MinValue;
                }
                else if (int.TryParse(value, out var minutes))
                {
                    _settings.CycleModeEnabled = true;
                    _settings.CycleIntervalMinutes = Math.Clamp(minutes, 1, 240);
                    _nextCycleAtUtc = DateTime.MinValue;
                }
                _state.CycleModeEnabled = _settings.CycleModeEnabled;
                _state.CycleIntervalMinutes = _settings.CycleIntervalMinutes;
                SettingsStore.Save(_settings);
                SetBottomStatus(_settings.CycleModeEnabled
                    ? Loc.F("循环模式已开启 · {0} 分钟", _settings.CycleIntervalMinutes)
                    : Loc.T("循环模式已关闭"));
                _view.RefreshShell();
            }
            else if (command.StartsWith("volume:", StringComparison.Ordinal) && int.TryParse(command.Substring("volume:".Length), out var volumeValue))
            {
                volumeValue = Math.Clamp(volumeValue, 0, 100);
                CoreAudioService.SetVolume(volumeValue / 100f);
                SetBottomStatus(Loc.T("音量：") + volumeValue + "%");
                AppLog.Write("Volume: " + volumeValue);
            }
            else if (command == "mute")
            {
                CoreAudioService.ToggleMute();
                AppLog.Write("Mute: " + CoreAudioService.IsMuted());
            }
            else if (command == "networkinfo")
            {
                AppLog.Write("Network: " + NetworkService.GetSummary());
            }
            else if (command.StartsWith("pin:", StringComparison.Ordinal))
            {
                ToggleTrayPin(command.Substring("pin:".Length));
            }
            else if (command.StartsWith("unpin:", StringComparison.Ordinal))
            {
                ToggleTrayPin(command.Substring("unpin:".Length));
            }
            else if (command.StartsWith("invoketray:", StringComparison.Ordinal))
            {
                InvokeTrayItem(command.Substring("invoketray:".Length));
            }
            else if (command.StartsWith("spans:", StringComparison.Ordinal))
            {
                var parts = command.Substring("spans:".Length).Split(',');
                var parsed = parts.Select(part => int.TryParse(part, out var value) ? value : -1).ToArray();
                if (_viewMode == "desktop"
                    && parsed.Length == _state.ColumnSpans.Length
                    && parsed.Sum() == 12
                    && parsed.All(span => span >= DeskGeometry.MinCardSpan))
                {
                    if (_settings.Layout == "three")
                    {
                        _settings.ThreeSpans = parsed;
                    }
                    else if (_settings.Layout == "two")
                    {
                        _settings.TwoSpans = parsed;
                    }
                    else
                    {
                        return false;
                    }
                    _state.ColumnSpans = parsed;
                    SettingsStore.Save(_settings);
                    RepositionAll();
        SetBottomStatus(Loc.F("卡片宽度：{0} 列（12 列网格）", string.Join(" / ", parsed)));
                    _view.RefreshShell();
                }
            }
        }
        catch (Exception error)
        {
            AppLog.Write("Command error: " + error);
        }
        return false;
    }

    private void AdoptPendingTargets()
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            return;
        }
        var candidates = _windows.GetCandidates(includeMinimized: true)
            .Where(candidate => !Native.IsWindowAboveSelfPrivilege(candidate.Handle))
            .ToList();
        if (candidates.Count == 0)
        {
            return;
        }
        var used = new HashSet<IntPtr>(_managed.Select(item => item.Handle));
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            var target = AppCatalog.Get(_settings.Cards[i].AppKey);
            if (target is null)
            {
                continue;
            }
            var existing = _managed.FirstOrDefault(item => item.SlotIndex == i);
            if (existing is not null)
            {
                if (!_windows.IsAlive(existing)) continue;
                if (_viewHidden.Contains(existing.Handle) || _backgroundMinimized.Contains(existing.Handle)) continue;
                if (Native.IsWindowVisible(existing.Handle) && !Native.IsIconic(existing.Handle)) continue;
                // Launchers/splash windows often hide themselves and hand off to a
                // different main process (BaiduNetdisk.exe -> BaiduNetdiskUnite.exe).
                // Adopt that visible replacement; never steal a user-minimized window
                // from the same process/app.
                var replacement = candidates.FirstOrDefault(candidate =>
                    Native.IsWindowVisible(candidate.Handle)
                    && !Native.IsIconic(candidate.Handle)
                    && !used.Contains(candidate.Handle)
                    && !string.Equals(candidate.ProcessName, existing.ProcessName, StringComparison.OrdinalIgnoreCase)
                    && ApplicationWindowResolver.IsMatch(target, candidate));
                if (replacement is null) continue;
                try { _windows.Detach(existing, minimize: true); }
                catch (Exception ex) { AppLog.Write("AdoptReplacement detach error: " + ex.Message); }
            _managed.Remove(existing);
            _viewHidden.Remove(existing.Handle);
            _backgroundMinimized.Remove(existing.Handle);
            _backgroundParked.Remove(existing.Handle);
            _windows.Forget(existing.Handle);
                used.Remove(existing.Handle);
                var replacementManaged = _windows.Attach(replacement, i);
            _managed.Add(replacementManaged);
            used.Add(replacement.Handle);
            _backgroundMinimized.Remove(replacement.Handle);
            _backgroundParked.Remove(replacement.Handle);
                AppLog.Write($"AdoptReplacement: slot={i} app={target.Key} old=0x{existing.Handle.ToInt64():X}({existing.ProcessName}) new=0x{replacement.Handle.ToInt64():X}({replacement.ProcessName})");
                continue;
            }
            var candidate = ApplicationWindowResolver.FindBestCandidate(target, candidates, used);
            if (candidate is null)
            {
                continue;
            }
            var managed = _windows.Attach(candidate, i);
            _managed.Add(managed);
            used.Add(candidate.Handle);
            _backgroundMinimized.Remove(candidate.Handle);
            _backgroundParked.Remove(candidate.Handle);
            AppLog.Write($"AdoptPending: slot={i} app={target.Key} hwnd=0x{candidate.Handle.ToInt64():X}");
        }
    }

    private void CleanupOrphanManagedWindows()
    {
        if (_modeSwitching || _exiting)
        {
            return;
        }
        foreach (var group in _managed.GroupBy(item => item.SlotIndex).Where(group => group.Count() > 1).ToList())
        {
            var ordered = group
                .OrderByDescending(item =>
                {
                    if (item.SlotIndex < 0 || item.SlotIndex >= _settings.Cards.Count)
                    {
                        return false;
                    }
                    var target = AppCatalog.Get(_settings.Cards[item.SlotIndex].AppKey);
            return target is not null && ApplicationWindowResolver.IsMatch(target, new WindowCandidate
            {
                Handle = item.Handle,
                ProcessId = item.ProcessId,
                ProcessName = item.ProcessName,
                Title = item.Title,
                ClassName = item.ClassName,
                AppUserModelId = WindowIdentityReader.GetAppUserModelId(item.Handle),
                ImagePath = WindowIdentityReader.GetProcessPath(item.ProcessId),
            });
                })
                .ToList();
            foreach (var extra in ordered.Skip(1))
            {
                try
                {
                    Native.ShowWindow(extra.Handle, 0);
                }
                catch
                {
                }
                _windows.Forget(extra.Handle);
            _managed.Remove(extra);
            _viewHidden.Remove(extra.Handle);
            _backgroundMinimized.Remove(extra.Handle);
            _backgroundParked.Remove(extra.Handle);
                AppLog.Write($"Managed duplicate hidden: slot={extra.SlotIndex} hwnd=0x{extra.Handle.ToInt64():X}");
            }
        }
        foreach (var managed in _managed.ToList())
        {
            if (managed.SlotIndex >= 0 && managed.SlotIndex < _settings.Cards.Count
                && !string.IsNullOrEmpty(_settings.Cards[managed.SlotIndex].AppKey))
            {
                continue;
            }
            try
            {
                Native.ShowWindow(managed.Handle, 0);
            }
            catch
            {
            }
            _windows.Forget(managed.Handle);
            _managed.Remove(managed);
            _viewHidden.Remove(managed.Handle);
            _backgroundMinimized.Remove(managed.Handle);
            _backgroundParked.Remove(managed.Handle);
            AppLog.Write($"Managed orphan hidden: slot={managed.SlotIndex} hwnd=0x{managed.Handle.ToInt64():X}");
        }
    }

    private void UpdateMetrics()
    {
        _batteryText = SystemMetrics.BatteryText(out _batteryPercent, out _batteryOnline);
        _cpuText = _cpu.Sample() is int cpu ? $"{cpu}%" : "—";
        _memoryText = $"{SystemMetrics.MemoryUsagePercent()}%";
        // NetworkInterface.GetIsNetworkAvailable() costs ~20-30ms on this
        // machine; only query it when the network status item is visible and
        // cache the answer instead of probing every second.
        if (_settings.TopItems.Any(item => item.Visible && string.Equals(item.Id, "network", StringComparison.Ordinal)))
        {
            var nowNetwork = DateTime.UtcNow;
            if (_lastNetworkCheckUtc == DateTime.MinValue
                || (nowNetwork - _lastNetworkCheckUtc).TotalSeconds >= 15)
            {
                _lastNetworkCheckUtc = nowNetwork;
                _networkOnlineCache = SystemMetrics.NetworkOnline();
            }
            _networkText = _networkOnlineCache ? "在线" : "离线";
        }
        KickDshUpdate();
        _dshSnapshot = _dsh.Snapshot;
        UpdateTopItems();
    }

    private DateTime _lastDshKickUtc = DateTime.MinValue;
    private int _dshUpdateInFlight;

    /// <summary>
    /// DSH session decoding can take tens of milliseconds on large sessions, so
    /// it runs on the thread pool at a bounded cadence. The UI keeps rendering
    /// the last snapshot and picks up the new one on the next tick.
    /// </summary>
    private void KickDshUpdate()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastDshKickUtc).TotalMilliseconds < 2200) return;
        if (Interlocked.CompareExchange(ref _dshUpdateInFlight, 1, 0) != 0) return;
        _lastDshKickUtc = now;
        Task.Run(() =>
        {
            RenderStats.DshUpdateCount++;
            var dshStart = Stopwatch.GetTimestamp();
            try
            {
                _dsh.Update();
            }
            catch (Exception error)
            {
                AppLog.Warn("DshMetrics: background update failed " + error.Message);
            }
            finally
            {
                RenderStats.DshUpdateTicks += Stopwatch.GetTimestamp() - dshStart;
                Interlocked.Exchange(ref _dshUpdateInFlight, 0);
            }
        });
    }

    private void UpdateTopItems()
    {
        var left = new List<TopStatusItem>();
        var right = new List<TopStatusItem>();
        foreach (var setting in _settings.TopItems)
        {
            if (!setting.Visible)
            {
                continue;
            }
            var definition = StatusItemCatalog.Get(setting.Id);
            var item = new TopStatusItem
            {
                Id = setting.Id,
                Title = definition.ShortTitle,
                Icon = definition.Icon,
                Value = "",
                Accent = Color.FromRgb(159, 179, 200),
                Tooltip = Loc.T(definition.Title),
            };
            switch (setting.Id)
            {
                case "battery":
                    item.Value = _batteryPercent >= 0 ? _batteryPercent + "%" : "—";
                    item.Tooltip = Loc.T("电量：") + _batteryText;
                    item.Accent = _batteryPercent >= 0 && _batteryPercent <= 20 ? Color.FromRgb(248, 113, 113) : Color.FromRgb(74, 222, 128);
                    break;
                case "cpu":
                    item.Value = _cpuText;
                    item.Tooltip = Loc.T("CPU 占用：") + _cpuText;
                    item.Accent = Color.FromRgb(255, 180, 84);
                    break;
                case "memory":
                    item.Value = _memoryText;
                    item.Tooltip = Loc.T("内存占用：") + _memoryText;
                    item.Accent = Color.FromRgb(77, 163, 255);
                    break;
                case "agent":
                    item.Value = "";
                    item.Tooltip = Loc.T("Agent：") + Loc.T(_dshSnapshot.AgentStatus);
                    item.Accent = _dshSnapshot.AgentStatus switch
                    {
                        "工作中" => Color.FromRgb(74, 222, 128),
                        "等待授权" => Color.FromRgb(255, 180, 84),
                        "待命" => Color.FromRgb(77, 163, 255),
                        _ => Color.FromRgb(147, 168, 186),
                    };
                    break;
                case "tokens":
                    item.Value = _dshSnapshot.TotalTokens > 0 ? FormatTokens(_dshSnapshot.TotalTokens) : "—";
                    item.Tooltip = Loc.T("Token 用量：") + item.Value;
                    item.Accent = Color.FromRgb(181, 156, 255);
                    break;
                case "clock":
                    item.Value = _state.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
                    item.Tooltip = Loc.T("时间：") + item.Value;
                    item.Accent = Color.FromRgb(77, 163, 255);
                    break;
                case "network":
                    item.Value = "";
                    item.Tooltip = Loc.T("网络：") + Loc.T(_networkText);
                    item.Accent = _networkText == "在线" ? Color.FromRgb(74, 222, 128) : Color.FromRgb(248, 113, 113);
                    break;
                default:
                    continue;
            }
            if (setting.Side == Side.Left)
            {
                left.Add(item);
            }
            else
            {
                right.Add(item);
            }
        }
        _state.LeftItems = left;
        _state.RightItems = right;
        var signature = "L[" + string.Join(",", left.Select(item => item.Id)) + "] R[" + string.Join(",", right.Select(item => item.Id)) + "]";
        if (signature != _lastTopSignature)
        {
            _lastTopSignature = signature;
            AppLog.Write("TopItems: " + signature);
        }
    }

    private static string FormatTokens(long value)
    {
        if (value >= 1_000_000)
        {
            return (value / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        }
        if (value >= 1_000)
        {
            return (value / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K";
        }
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private void RefreshManagedMetadata()
    {
        foreach (var managed in _managed.ToList())
        {
            if (!_windows.IsAlive(managed))
            {
            _managed.Remove(managed);
            _backgroundMinimized.Remove(managed.Handle);
            _backgroundParked.Remove(managed.Handle);
            _viewHidden.Remove(managed.Handle);
                _windows.Forget(managed.Handle);
                continue;
            }
            _windows.UpdateMetadata(managed);
        }
        // Background windows are not in _managed; prune them here so a normally
        // closed application disappears from recent apps on the same tick.
        foreach (var handle in _backgroundMinimized.Where(item => !Native.IsWindow(item)).ToList())
        {
            _backgroundMinimized.Remove(handle);
            _backgroundParked.Remove(handle);
            _viewHidden.Remove(handle);
            _windows.Forget(handle);
        }
        _viewHidden.RemoveWhere(handle => !Native.IsWindow(handle));
    }

    private void BuildSlots()
    {
        var cards = _settings.Cards;
        var slots = new DeskSlot[cards.Count];
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            var target = AppCatalog.Get(card.AppKey);
            var managed = _managed.FirstOrDefault(item => item.SlotIndex == i && _windows.IsAlive(item));
            if (target?.IsLocalPet == true)
            {
                slots[i] = new DeskSlot
                {
                    HasWindow = false,
                    AppKey = DesktopPetService.AppKey,
                    Title = DesktopPetService.PetTitle,
                    Category = "DeepSeek Harness · 本地桌宠",
                    Subtitle = "常驻本地 · 0 token · 点击陪伴",
                    Icon = IconKind.DesktopPet,
                    AppIcon = AppCatalog.GetAppIconSource(DesktopPetService.AppKey),
                    Accent = Color.FromRgb(255, 166, 102),
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
            else if (managed is not null)
            {
                var visual = AppVisuals.Describe(managed.ProcessName, managed.Title);
                slots[i] = new DeskSlot
                {
                    HasWindow = true,
                    Handle = managed.Handle,
                    AppKey = card.AppKey,
                    Title = managed.Title,
                    Category = visual.Category == "应用" && target is not null ? target.Label : visual.Category,
                    Icon = visual.Icon,
                    AppIcon = target is null ? null : AppCatalog.GetInstalledIconSource(target.Key),
                    Accent = visual.Accent,
                    Minimized = managed.IsMinimized,
                    NativeChrome = !managed.CustomChrome,
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
            else if (target is not null)
            {
                var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
                slots[i] = new DeskSlot
                {
                    HasWindow = false,
                    AppKey = card.AppKey,
                    Title = target.Label,
                    Category = _modeSwitching ? "正在启动" : "等待应用",
                    Subtitle = _modeSwitching ? "正在启动…" : "点击重试或切换应用",
                    Icon = visual.Icon,
                    AppIcon = AppCatalog.GetInstalledIconSource(card.AppKey),
                    Accent = visual.Accent,
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
            else
            {
                slots[i] = new DeskSlot
                {
                    HasWindow = false,
                    AppKey = "",
                    Title = "空闲卡片",
                    Category = "可切换应用",
                    Subtitle = "点击选择应用",
                    Icon = IconKind.Add,
                    Accent = Color.FromRgb(159, 179, 200),
                    BoundCount = card.BoundCount(),
                    Span = card.Span,
                    Selected = i == _selectedCardIndex,
                };
            }
        }
        _state.Slots = slots;
        _state.SelectedCardIndex = _selectedCardIndex;
        _state.ManagedCount = _managed.Count;
    }

    private List<BottomQuickAction> BuildQuickActions()
    {
        var actions = new List<BottomQuickAction>();
        foreach (var key in new[] { "dsh", "edge" })
        {
            var target = AppCatalog.Get(key);
            if (target is null)
            {
                continue;
            }
            var index = -1;
            for (var i = 0; i < _settings.Cards.Count; i++)
            {
                if (_settings.Cards[i].HasBoundApp(key))
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
            {
                continue;
            }
            var visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", "");
            actions.Add(new BottomQuickAction
            {
                Label = target.Label,
                SlotIndex = index,
                Icon = target.Icon,
                Accent = visual.Accent,
            });
        }
        return actions;
    }

    private void SetBottomStatus(string text, int milliseconds = 6000)
    {
        text = Loc.T(text);
        _state.BottomStatus = text;
        _bottomStatusUntil = DateTime.Now.AddMilliseconds(milliseconds);
        _view.RefreshShell();
    }

    /// <summary>Writes a local health report and logs its summary.</summary>
    private void RunSelfCheck()
    {
        try
        {
            var recovery = RecoveryService.Load();
            var card = _selectedCardIndex >= 0 && _selectedCardIndex < _settings.Cards.Count
                ? _settings.Cards[_selectedCardIndex]
                : null;
            var input = new SelfCheckInput
            {
                Version = Program.AppVersion,
                ProcessId = Environment.ProcessId,
                Elevated = Native.IsCurrentProcessElevated(),
                Layout = _settings.Layout,
                CardCount = _settings.Cards.Count,
                ManagedWindows = _managed.Count,
                ParkedWindows = _backgroundParked.Count,
                ViewHiddenWindows = _viewHidden.Count,
                GesturesStarted = _edgeGestures.IsStarted,
                PointerFreeze = _edgeGestures.PointerFreeze,
                GestureLastState = _edgeGestures.LastState,
                TaskbarHidden = _taskbarHidden,
                RecoverySnapshotPresent = recovery is not null,
                RecoveryWindowCount = recovery?.Windows.Count ?? 0,
                NotificationStatus = _lastNotificationStatus,
                DshStatus = _dshSnapshot.AgentStatus + " / " + _dshSnapshot.SessionId,
                SettingsFileExists = File.Exists(SettingsStore.FilePath),
                SettingsBackupExists = File.Exists(SettingsStore.BackupPath),
                StartupBackupExists = File.Exists(SettingsStore.StartupBackupPath),
                SettingsHash = SettingsStore.SettingsHash(),
                LogBytes = SelfCheckService.CurrentLogBytes(),
                LogArchives = SelfCheckService.CountLogArchives(),
                PetSource = _desktopPet.SourceLabel
                    + (string.IsNullOrWhiteSpace(_settings.PetAssetDirectory) ? "" : " 素材目录=" + _settings.PetAssetDirectory)
                    + (string.IsNullOrWhiteSpace(_settings.PetPeekDirectory) ? "" : " 偷看图目录=" + _settings.PetPeekDirectory),
                PetState = _desktopPet.ActiveState,
                SelectedCard = card is null ? "-" : $"C{_selectedCardIndex + 1}[{card.AppKey}]",
                Display = DescribeDisplay(),
                ExcludedProcesses = string.Join(", ", _settings.ExcludedProcesses),
                MessageCount = _messages.Count,
                MutedMessageCount = _messages.Count(message => message.Muted),
                MutedSources = string.Join(", ", _settings.MutedMessageSources),
                UnreadMessages = _unreadMessages,
            };
            SelfCheckService.WriteReport(input);
            AppLog.Write("SelfCheck: report written version=" + input.Version + " pid=" + input.ProcessId
                + " managed=" + input.ManagedWindows + " gestures=" + input.GesturesStarted
                + " recoveryWindows=" + input.RecoveryWindowCount + " logBytes=" + input.LogBytes);
            SetBottomStatus(Loc.T("自检报告已生成：") + SelfCheckService.FilePath, 6000);
        }
        catch (Exception error)
        {
            AppLog.Warn("SelfCheck: failed " + error.Message);
            SetBottomStatus(Loc.T("自检失败：") + error.Message, 6000);
        }
    }

    private static bool IsPetCardCard(CardConfig card)
    {
        return card is not null && string.Equals(card.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyExcludedProcesses()
    {
        WindowManager.SetUserExcludedProcesses(_settings.ExcludedProcesses);
        if (_settings.ExcludedProcesses.Count > 0)
        {
            AppLog.Write("Exclusions: " + string.Join(",", _settings.ExcludedProcesses));
        }
    }

    /// <summary>Short display/DPI summary used by diagnostics and startup log.</summary>
    private string DescribeDisplay()
    {
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            var parts = screens.Select(screen =>
                screen.DeviceName + "=" + screen.Bounds.Width + "x" + screen.Bounds.Height
                + (screen.Primary ? "(primary)" : "")
                + (screen.WorkingArea.X + "," + screen.WorkingArea.Y + "," + screen.WorkingArea.Width + "x" + screen.WorkingArea.Height));
            double scale = 1.0;
            try
            {
                scale = VisualTreeHelper.GetDpi(_view).DpiScaleX;
            }
            catch { }
            return screens.Length + " 屏 [" + string.Join("; ", parts) + "] DPI缩放=" + scale.ToString("0.##", CultureInfo.InvariantCulture);
        }
        catch (Exception error)
        {
            return "unavailable: " + error.Message;
        }
    }

    private void InitializeDesktopPet()
    {
        _desktopPet.Reload(_settings.PetAssetDirectory, _settings.PetPeekDirectory);
        EnsureDesktopPetBinding(persist: false);
        _state.PetEnabled = true;
        _state.PetSourceLabel = _desktopPet.SourceLabel;
        _state.PetState = _desktopPet.ActiveState;
        _state.PetStatusText = _desktopPet.IsSpeaking ? Loc.T("本地陪伴中") : Loc.T("本机状态 · 0 token");
        AppLog.Write("DesktopPet: initialized source=" + _desktopPet.SourceLabel + " available=" + _desktopPet.IsAvailable
            + " assets=" + (string.IsNullOrWhiteSpace(_settings.PetAssetDirectory) ? "(auto)" : _settings.PetAssetDirectory)
            + " peeks=" + (string.IsNullOrWhiteSpace(_settings.PetPeekDirectory) ? "(auto)" : _settings.PetPeekDirectory));
    }

    /// <summary>Reloads pet sprites and peek art after the provider directories change.</summary>
    private void ApplyPetProviderSettings()
    {
        try
        {
            _desktopPet.Reload(_settings.PetAssetDirectory, _settings.PetPeekDirectory);
            RefreshPetVisual(force: true);
            _view.RefreshShell();
            AppLog.Write("PetProvider: assets=" + (string.IsNullOrWhiteSpace(_settings.PetAssetDirectory) ? "(auto)" : _settings.PetAssetDirectory)
                + " peeks=" + (string.IsNullOrWhiteSpace(_settings.PetPeekDirectory) ? "(auto)" : _settings.PetPeekDirectory)
                + " source=" + _desktopPet.SourceLabel + " available=" + _desktopPet.IsAvailable);
        }
        catch (Exception error)
        {
            AppLog.Warn("PetProvider: reload failed " + error.Message);
        }
    }

    /// <summary>Publishes the custom presets in settings to the shared mode rail.</summary>
    private void SyncScenarioModes()
    {
        ScenarioModes.SetCustomModes(CustomScenarioModes.Resolve(_settings.CustomModes));
        if (_settings.CustomModes.Count > 0)
        {
            AppLog.Write("ScenarioModes: custom=" + string.Join(",", _settings.CustomModes.Select(mode => mode.Id + "=" + mode.Label)));
        }
    }

    /// <summary>Saves the first three cards' active apps as a named custom preset.</summary>
    private void AddCustomScenarioModeFromCurrent(string label)
    {
        label = (label ?? "").Trim();
        if (label.Length == 0)
        {
            SetBottomStatus("请提供情景名称");
            return;
        }
        if (label.Length > CustomScenarioModes.MaxLabelLength) label = label[..CustomScenarioModes.MaxLabelLength];
        if (_settings.CustomModes.Count >= CustomScenarioModes.MaxCount)
        {
            SetBottomStatus(Loc.F("最多保存 {0} 个自定义情景", CustomScenarioModes.MaxCount));
            return;
        }
        if (_settings.CustomModes.Any(mode => string.Equals(mode.Label, label, StringComparison.OrdinalIgnoreCase)))
        {
            SetBottomStatus(Loc.T("已有同名情景：") + label);
            return;
        }
        var keys = _settings.Cards.Take(3)
            .Select(card => (card.AppKey ?? "").Trim().ToLowerInvariant())
            .ToList();
        if (keys.Count < 3 || keys.Any(key => key.Length == 0)
            || keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
        {
            SetBottomStatus("需要三张已绑定不同应用的卡片才能保存情景");
            return;
        }
        var mode = new CustomScenarioMode
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Label = label,
            AppKeys = keys,
        };
        _settings.CustomModes.Add(mode);
        _settings.Normalize();
        SyncScenarioModes();
        SettingsStore.Save(_settings);
        AppLog.Write("ScenarioModes: added id=" + mode.Id + " label=" + mode.Label + " apps=" + string.Join(",", mode.AppKeys));
        SetBottomStatus(Loc.F("已添加情景「{0}」", label), 5000);
        _view.RefreshShell();
    }

    /// <summary>Removes a custom preset by id or label and re-validates the active mode.</summary>
    private void RemoveCustomScenarioMode(string keyOrLabel)
    {
        var target = (keyOrLabel ?? "").Trim();
        if (target.Length == 0) return;
        var removed = _settings.CustomModes.RemoveAll(mode =>
            string.Equals(mode.Id, target, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode.Label, target, StringComparison.OrdinalIgnoreCase));
        if (removed == 0)
        {
            SetBottomStatus(Loc.F("未找到自定义情景：{0}", target));
            return;
        }
        _settings.Normalize();
        SyncScenarioModes();
        SettingsStore.Save(_settings);
        _state.CurrentMode = _settings.CurrentMode;
        _state.ModeLabel = GetModeLabel(_settings.CurrentMode);
        AppLog.Write("ScenarioModes: removed " + target + " active=" + _settings.CurrentMode);
        SetBottomStatus(Loc.F("已移除情景「{0}」", target), 5000);
        _view.RefreshShell();
    }

    private PetPeekSide SideForCardLayout(int columnIndex, int columnCount, bool isPetCardSelected)
    {
        return PetLayoutEngine.SideForCard(columnIndex, columnCount, isPetCardSelected);
    }

    /// <summary>
    /// Keep the local pet as a non-hosted central card. Existing user cards
    /// are retained (one central multi-app binding is mutated only if needed);
    /// no external process or model call is launched.
    /// </summary>
    private void EnsureDesktopPetBinding(bool persist)
    {
        _settings.Normalize();
        // If the pet already lives on the first page, use it as the central card.
        var firstPage = Math.Min(3, _settings.Cards.Count);
        for (var i = 0; i < firstPage; i++)
        {
            var card = _settings.Cards[i];
            if (!(card is not null && string.Equals(card.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase)))
                continue;
            var target = i == 1 ? i : 1;
            if (target >= _settings.Cards.Count) target = _settings.Cards.Count - 1;
            if (target != i)
            {
                (_settings.Cards[i], _settings.Cards[target]) = (_settings.Cards[target], _settings.Cards[i]);
            }
            _petIndexCache = target;
            if (persist) SettingsStore.Save(_settings);
            return;
        }

        if (_settings.Cards.Count < 3)
        {
            while (_settings.Cards.Count < 3) _settings.Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0, BoundApps = new List<string>() });
        }
        var central = _settings.Cards[1];
        // If the user's existing center card is free, bind the pet directly.
        // Otherwise keep the existing app and use the center card's single
        // fixed binding slot as the common central pet presentation.
        if (PetCardMigrationPolicy.ShouldPreserveUserTop(central))
        {
            // The centre card already carries the pet AND the user picked
            // another bound app as its active top. Startup must not steal that
            // saved selection back to the pet; the pet remains available from
            // the same card's app list and keeps its edge-peek presentation.
            _petIndexCache = -1;
        }
        else if (string.IsNullOrWhiteSpace(central.AppKey))
        {
            central.SetSingleApp(DesktopPetService.AppKey);
            _petIndexCache = 1;
        }
        else
        {
            var bindings = new List<string>();
            if (!string.IsNullOrWhiteSpace(central.AppKey)) bindings.Add(central.AppKey.ToLowerInvariant());
            foreach (var bound in central.BoundApps ?? new List<string>())
            {
                var value = (bound ?? "").Trim().ToLowerInvariant();
                if (value.Length > 0 && !bindings.Contains(value, StringComparer.OrdinalIgnoreCase)) bindings.Add(value);
            }
            // The center card holds the resident pet as a virtual local slot.
            // Do not discard unrelated bound apps; retain up to three entries.
            if (!bindings.Contains(DesktopPetService.AppKey, StringComparer.OrdinalIgnoreCase))
            {
                if (bindings.Count >= 3) bindings.RemoveAt(bindings.Count - 1);
                bindings.Add(DesktopPetService.AppKey);
            }
            central.BoundApps = bindings;
            central.AppKey = DesktopPetService.AppKey;
            _petIndexCache = 1;
        }
        central.Span = 4;
        if (persist) SettingsStore.Save(_settings);
    }

    /// <summary>
    /// A user can select another app stored on the center card. After that
    /// interaction the pet is the top peek only until the user selects the
    /// pet entry again. The migration above must not immediately steal that
    /// active top back when all three bindings have already been saved.
    /// </summary>
    private void NormalizePetCardAfterUserSwitch(int slot)
    {
        if (slot < 0 || slot >= _settings.Cards.Count) return;
        var card = _settings.Cards[slot];
        if (!card.BoundApps!.Contains(DesktopPetService.AppKey, StringComparer.OrdinalIgnoreCase)) return;
        if (string.Equals(card.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase)) return;
        _petIndexCache = -1;
    }

    private void TriggerPetWalkIfChanged()
    {
        var now = DateTime.UtcNow;
        if (!_petWalkInProgress && _petPreviousColumn >= 0 && _petPreviousColumn == _lastPetSelectedIndex % 3)
        {
            _petPreviousColumn = Array.FindIndex(_state.VisibleCardIndices ?? Array.Empty<int>(), index => index == _petPreviousColumn);
        }
        if (_petPreviousColumn < 0)
        {
            _petPreviousColumn = FindPetCardIndex() == _selectedCardIndex ? 1 : Math.Clamp(_selectedCardIndex % 3, 0, 2);
            _petPreviousWasSelected = FindPetCardIndex() == _selectedCardIndex;
        }
        _petWalkInProgress = true;
        _petWalkStartedUtc = now;
        _petWalkEndUtc = now.AddMilliseconds(520);
        RefreshPetVisual(force: true);
    }

    private void OnPetPokeRequested()
    {
        var next = _desktopPet.IsSpeaking ? " playful" : " welcome";
        SetBottomStatus(Loc.T("鲸鱼娘在等你切换卡片") + next, 1800);
        TriggerPetWalkIfChanged();
    }

    private bool _walkInProgressForLog() => _petWalkInProgress;

    private void DrawDesktopPet(DrawingContext dc)
    {
        if (!_state.PetEnabled || _state.PetPlacement is null || !_state.PetPlacement.Visible) return;
        if (_state.PetPlacement.Side != PetPeekSide.Inside) return;
        var placement = _state.PetPlacement;
        var target = placement.Rect;
        var center = new Point(target.Left + target.Width / 2, target.Top + target.Height / 2 - 6);
        var glow = Math.Max(28, target.Width * 0.47);
        var glowBrush = new RadialGradientBrush(Color.FromArgb(56, 255, 157, 89), Color.FromArgb(0, 255, 157, 89));
        dc.DrawEllipse(glowBrush, null, new Point(target.Left + target.Width * 0.5, target.Top + target.Height * 0.57), glow, glow * 0.85);
        var drawn = _desktopPet.DrawSprite(dc, new Rect(target.Left, target.Top, target.Width, target.Height),
            placement.IsWalking || _petWalkInProgress);
        if (!drawn)
        {
            // Always render a crisp fallback silhouette if the optional
            // whale-girl asset directory is unavailable.
            dc.DrawEllipse(PetFallbackBrush, null, new Point(target.Left + target.Width * 0.5, target.Top + target.Height * 0.53),
                target.Width * 0.23, target.Height * 0.26);
            dc.DrawEllipse(PetTextBrush, null, new Point(target.Left + target.Width * 0.43, target.Top + target.Height * 0.48), 2.4, 2.4);
            dc.DrawEllipse(PetTextBrush, null, new Point(target.Left + target.Width * 0.57, target.Top + target.Height * 0.48), 2.4, 2.4);
        }
    }

    private void RefreshPetVisual(bool force = false)
    {
        RenderStats.PetRefreshCount++;
        var petStart = Stopwatch.GetTimestamp();
        try
        {
            RefreshPetVisualCore(force);
        }
        finally
        {
            RenderStats.PetTicks += Stopwatch.GetTimestamp() - petStart;
        }
    }

    private void RefreshPetVisualCore(bool force = false)
    {
        if (_disposed || _exiting) return;
        if (_viewMode == "detail")
        {
            var wasVisible = _state.PetPlacement?.Visible == true;
            _state.PetPlacement = new PetPlacementInfo { Visible = false };
            try { _petPeekWindow?.HidePeek(); } catch { }
            if (force || wasVisible) _view.InvalidatePet();
            return;
        }
        var now = DateTime.UtcNow;
        // Focus/expanded view has one full-width card. The pet should peek
        // from the top centre of that card (the same top peek image used when
        // C2 is highlighted in the three-card view), not keep the old side
        // placement from the previous desktop layout.
        if (_viewMode == "focus")
        {
            _petWalkInProgress = false;
        }
        var visible = _state.VisibleCardIndices ?? Array.Empty<int>();
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        var rects = columns.Take(Math.Min(columns.Length, visible.Length)).Select(PetRect.FromRect).ToArray();
        var highlightedColumn = Array.IndexOf(visible, _selectedCardIndex);
        if (highlightedColumn < 0) highlightedColumn = Math.Clamp(_selectedCardIndex % 3, 0, Math.Max(0, visible.Length - 1));
        var petCardIndex = FindPetCardIndex();
        var petCardSelected = petCardIndex >= 0 && _selectedCardIndex == petCardIndex;
        if (_petWalkInProgress)
        {
            if (now >= _petWalkEndUtc)
            {
                _petWalkInProgress = false;
            }
        }
        else if (!petCardSelected)
        {
            _petWalkInProgress = false;
        }
        _desktopPet.Update(now, _dshSnapshot.AgentStatus, petCardSelected, _petIndexCache >= 0 && petCardSelected, highlightedColumn);
        var placement = _petWalkInProgress
            ? PetLayoutEngine.Compute(rects, Math.Max(0, _petPreviousColumn), _petPreviousWasSelected, animatingOut: true)
            : PetLayoutEngine.Compute(rects, highlightedColumn, petCardSelected);
        _state.PetPeekLabel = placement.Peek.ToString();
        _state.PetState = _desktopPet.ActiveState;
        _state.PetStatusText = _desktopPet.SourceLabel + (petCardSelected ? Loc.T(" · 正常陪伴") : Loc.T(" · 边缘偷看"));
        _state.PetSourceLabel = _desktopPet.SourceLabel;
        _state.PetCardIndex = petCardIndex;
        _state.PetDebugSummary = $"card={petCardIndex} col={highlightedColumn} side={placement.Peek} anim={_petWalkInProgress} state={_desktopPet.ActiveState} frame={_desktopPet.FrameIndex} source={_desktopPet.SourceLabel}";
        var signature = HashCode.Combine(placement.Visible, placement.Peek, placement.Rect.Left, placement.Rect.Top, placement.Rect.Width, placement.CardIndex, _petWalkInProgress, placement.Animating);
        var placementInfo = _state.PetPlacement ?? new PetPlacementInfo();
        placementInfo.Visible = placement.Visible;
        placementInfo.Animating = placement.Animating;
        placementInfo.Column = placement.CardColumn;
        placementInfo.CardIndex = _petWalkInProgress ? -1 : highlightedColumn;
        placementInfo.Side = placement.Peek;
        placementInfo.Rect = new Rect(placement.Rect.Left, placement.Rect.Top, placement.Rect.Width, placement.Rect.Height);
        placementInfo.Card = new Rect(placement.Card.Left, placement.Card.Top, placement.Card.Width, placement.Card.Height);
        placementInfo.State = _desktopPet.ActiveState;
        placementInfo.Frame = _desktopPet.FrameIndex;
        placementInfo.IsWalking = _petWalkInProgress;
        _state.PetPlacement = placementInfo;
        if (placement.Peek != PetPeekSide.Inside)
        {
            try
            {
                _petPeekWindow ??= new DesktopPetPeekWindow(_desktopPet);
                _petPeekWindow.ShowPeek(_state.PetPlacement, _desktopPet.ActiveState, _petWalkInProgress);
            }
            catch (Exception error)
            {
                AppLog.Write("DesktopPet: peek overlay failed " + error.Message);
            }
        }
        else
        {
            try { _petPeekWindow?.HidePeek(); } catch { }
        }
        if (force || signature != _petLastPlacementSignature || _state.PetState != _petLastStatus)
        {
            _petLastPlacementSignature = signature;
            _petLastStatus = _state.PetState;
            _view.InvalidatePet();
        }
        if (_viewMode == "desktop" && _selectedCardIndex != _lastPetSelectedIndex)
        {
            _lastPetSelectedIndex = _selectedCardIndex;
            if (!_petWalkInProgress)
            {
                _petPreviousColumn = highlightedColumn;
                _petPreviousWasSelected = petCardSelected;
            }
        }
    }

    private int _lastPetSelectedIndex = -1;

    private int FindPetCardIndex()
    {
        if (_petIndexCache >= 0 && _petIndexCache < _settings.Cards.Count && IsPetCardCard(_settings.Cards[_petIndexCache])) return _petIndexCache;
        _petIndexCache = -1;
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            if (IsPetCardCard(_settings.Cards[i])) { _petIndexCache = i; break; }
        }
        return _petIndexCache;
    }

    private static readonly SolidColorBrush CardPetBadgeBrush = UiTheme.Brush(15, 25, 35, 178);
    private static readonly SolidColorBrush CardPetLabelBrush = UiTheme.Brush(15, 25, 35, 210);
    private static readonly SolidColorBrush PetFallbackBrush = UiTheme.Brush(99, 166, 222);
    private static readonly SolidColorBrush PetTextBrush = UiTheme.Brush(242, 246, 250);
    private static readonly Typeface PetTypeface = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Pen PetBadgePen = new(UiTheme.Brush(255, 138, 61, 210), 1);

    private static SolidColorBrush FreezeBrush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen FreezePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    private void RefreshTrayItems(bool force = false)
    {
        if (!force && (DateTime.UtcNow - _lastTrayScanUtc).TotalSeconds < 15)
        {
            return;
        }
        _lastTrayScanUtc = DateTime.UtcNow;
        try
        {
            var scanned = _trayService.Scan();
            if (scanned.Count > 0 || _trayItems.Count == 0)
            {
                _trayItems = scanned;
            }
        }
        catch (Exception error)
        {
            AppLog.Write("Tray scan error: " + error);
        }
        foreach (var item in _trayItems)
        {
            item.Pinned = _settings.PinnedTrayIds.Contains(item.Id);
        }
        var pinned = new List<TopTrayItem>();
        foreach (var id in _settings.PinnedTrayIds)
        {
            var item = _trayItems.FirstOrDefault(candidate => candidate.Id == id);
            if (item is null || pinned.Count >= 4)
            {
                continue;
            }
            pinned.Add(new TopTrayItem { Id = item.Id, Title = item.Title, Icon = item.Icon, Accent = item.Accent });
        }
        _state.PinnedTrayItems = pinned;
        var pinnedSignature = string.Join(",", _settings.PinnedTrayIds);
        if (pinnedSignature != _lastPinnedSignature)
        {
            _lastPinnedSignature = pinnedSignature;
            AppLog.Write("TrayPinned: " + pinnedSignature);
        }
        var signature = string.Join(",", _trayItems.Select(item => item.Id));
        if (signature != _lastTraySignature)
        {
            _lastTraySignature = signature;
            AppLog.Write("Tray: " + signature);
        }
    }

    private void ToggleTrayPin(string id)
    {
        if (_settings.PinnedTrayIds.Contains(id))
        {
            _settings.PinnedTrayIds.Remove(id);
        }
        else
        {
            if (_settings.PinnedTrayIds.Count >= 4)
            {
                SetBottomStatus("顶部最多固定 4 个托盘项，请先取消一个固定");
                return;
            }
            _settings.PinnedTrayIds.Add(id);
        }
        SettingsStore.Save(_settings);
        RefreshTrayItems(force: true);
        _view.RefreshShell();
    }

    private void OpenTrayFlyout()
    {
        if (_exiting)
        {
            return;
        }
        RefreshTrayItems(force: true);
        if (_trayFlyout is not null)
        {
            _trayFlyout.Activate();
            return;
        }
        var flyout = new TrayFlyoutWindow(
            () => _trayItems.ToList(),
            InvokeTrayItem,
            ToggleTrayPin,
            Exit);
        _trayFlyout = flyout;
        flyout.Closed += (_, _) =>
        {
            _trayFlyout = null;
            _view.RefreshShell();
            AppLog.Write("TrayFlyout: closed");
        };
        AppLog.Write("TrayFlyout: show");
        flyout.Show();
        flyout.Activate();
        AppLog.Write("TrayFlyout: shown active=" + flyout.IsActive);
    }

    private void InvokeTrayItem(string id)
    {
        var item = _trayItems.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null)
        {
            return;
        }
        AppLog.Write("Tray invoke: " + item.Id);
        switch (item.Id)
        {
            case "onedrive":
                OpenOneDrive();
                break;
            case "updates":
                OpenUri("ms-settings:windowsupdate");
                break;
            case "battery":
                OpenUri("ms-settings:batterysaver");
                break;
            case "network":
                OpenSettings();
                break;
            case "volume":
                OpenSettings();
                break;
            case "nvidia":
                OpenNvidia();
                break;
            case "bluetooth":
                OpenUri("ms-settings:bluetooth");
                break;
            case "security":
            case "defender":
                OpenUri("windowsdefender:");
                break;
            case "everything":
                OpenEverything();
                break;
            case "clash":
                FocusOrLaunchApp("clash");
                break;
            case "dsh":
                FocusOrLaunchApp("dsh");
                break;
            case "carddesk":
                OpenSettings();
                break;
            default:
            SetBottomStatus(Loc.T("这个系统托盘项暂未配置动作：") + item.Title);
                break;
        }
    }

    private void OpenOneDrive()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive");
        if (Directory.Exists(folder))
        {
            OpenTarget("explorer.exe", "\"" + folder + "\"");
            return;
        }
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "OneDrive", "OneDrive.exe");
        if (File.Exists(exe))
        {
            OpenTarget(exe, "");
        }
        else
        {
            SetBottomStatus("未找到 OneDrive 客户端");
        }
    }

    private void OpenVolume()
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sndvol.exe");
        if (File.Exists(exe))
        {
            OpenTarget(exe, "");
        }
        else
        {
            OpenUri("ms-settings:sound");
        }
    }

    private void OpenNvidia()
    {
        var exe = @"C:\Program Files\NVIDIA Corporation\Control Panel Client\nvcplui.exe";
        if (File.Exists(exe))
        {
            OpenTarget(exe, "");
        }
        else
        {
            OpenUri("ms-settings:display");
        }
    }

    private void OpenEverything()
    {
        try
        {
            Process.Start(new ProcessStartInfo("everything.exe") { UseShellExecute = true });
        }
        catch (Exception error)
        {
            AppLog.Write("Everything launch error: " + error.Message);
            OpenUri("ms-settings:appsfeatures");
        }
    }

    private void FocusOrLaunchApp(string appKey)
    {
        var target = AppCatalog.Get(appKey);
        if (target is null)
        {
            return;
        }
        TouchRecentApp(appKey);
        var candidates = _windows.GetCandidates(includeMinimized: true, includeUntrackedHidden: true);
        var candidate = ApplicationWindowResolver.FindBestCandidate(target, candidates, Array.Empty<IntPtr>());
        if (candidate is not null)
        {
            if (Native.IsIconic(candidate.Handle) || !Native.IsWindowVisible(candidate.Handle))
            {
                Native.ShowWindow(candidate.Handle, Native.SW_RESTORE);
            }
            Native.SetForegroundWindow(candidate.Handle);
            return;
        }
        TryLaunch(target);
    }

    private void OpenUri(string uri)
    {
        OpenTarget(uri, "");
    }

    private void OpenTarget(string fileName, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true,
            });
        }
        catch (Exception error)
        {
            AppLog.Write("OpenTarget error: " + error.Message);
            SetBottomStatus(Loc.T("无法打开：") + error.Message);
        }
    }

    private void HideTaskbar()
    {
        if (_taskbarHandle == IntPtr.Zero)
        {
            _taskbarHandle = Native.FindWindow("Shell_TrayWnd", null);
        }
        if (_taskbarHandle != IntPtr.Zero && Native.IsWindowVisible(_taskbarHandle))
        {
            Native.ShowWindow(_taskbarHandle, Native.SW_HIDE);
            _taskbarHidden = true;
            AppLog.Write("Taskbar hidden");
        }
    }

    private void RestoreTaskbar()
    {
        if (_taskbarHidden && _taskbarHandle != IntPtr.Zero)
        {
            Native.ShowWindow(_taskbarHandle, Native.SW_SHOW);
            _taskbarHidden = false;
            AppLog.Write("Taskbar restored");
        }
    }

    private System.Windows.Forms.NotifyIcon CreateTray()
    {
        var tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = Loc.T("车机桌面 CardDesk"),
            Visible = true,
        };
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add(Loc.T("打开设置"), null, (_, _) => Application.Current.Dispatcher.Invoke(OpenSettings));
        menu.Items.Add(Loc.T("重置网格"), null, (_, _) => Application.Current.Dispatcher.Invoke(ResetGrid));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(Loc.T("还原桌面并退出"), null, (_, _) => Application.Current.Dispatcher.Invoke(Exit));
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => Application.Current.Dispatcher.Invoke(OpenSettings);
        return tray;
    }

    private void StartEmbeddedEdgeGestures()
    {
        if (_exiting)
        {
            return;
        }
        _edgeGestures.Start();
    }

    private void StopEdgeGlideHelper()
    {
        _edgeGestures.Stop();
        try { _edgeGestureHud?.Close(); } catch { }
        _edgeGestureHud = null;
    }

    /// <summary>
    /// Writes the original state of every window CardDesk has touched plus the
    /// taskbar flag. On a crash/hard kill the next start (or --restore-recovery)
    /// repairs those windows instead of leaving borderless frames behind.
    /// </summary>
    private void PersistRecoverySnapshotIfDirty(bool force = false)
    {
        if (_exiting || !_started) return;
        if (!force && !_windows.OriginalStatesDirty) return;
        try
        {
            RecoveryService.Save(new RecoverySnapshot
            {
                OwnerProcessId = Environment.ProcessId,
                SavedAtUtc = DateTime.UtcNow.ToString("O"),
                TaskbarHidden = _taskbarHidden
                    || (_taskbarHandle != IntPtr.Zero && !Native.IsWindowVisible(_taskbarHandle)),
                Windows = _windows.ExportOriginalStates(),
            });
            _windows.MarkSnapshotPersisted();
        }
        catch (Exception error)
        {
            AppLog.Warn("Recovery: snapshot failed " + error.Message);
        }
    }

    private void RestoreEverything()
    {
        _windowGuardTimer?.Stop();
        _windowGuardTimer = null;
        CancelPageSlide();
        _pageSlideTimer = null;
        _commandTimer?.Stop();
        _commandTimer = null;
        _mouseGuard?.Dispose();
        _mouseGuard = null;
        _keyboardGuard?.Dispose();
        _keyboardGuard = null;
        StopEdgeGlideHelper();
        try
        {
            _cornerMask?.Close();
        }
        catch
        {
        }
        _cornerMask = null;
        SetDetailChrome(false);
        foreach (var managed in _managed.ToList())
        {
            try
            {
                var wasHidden = !Native.IsWindowVisible(managed.Handle);
                _windows.Restore(managed);
                if (wasHidden && Native.IsWindow(managed.Handle))
                {
                    Native.ShowWindow(managed.Handle, Native.SW_SHOW);
                }
            }
            catch
            {
                // Continue restoring the remaining windows.
            }
        }
        _managed.Clear();
        _viewHidden.Clear();
        foreach (var parked in _backgroundParked.Values.ToList())
        {
            try
            {
                if (!Native.IsWindow(parked.Handle)) continue;
                _windows.Restore(parked);
                if (!Native.IsWindowVisible(parked.Handle))
                {
                    Native.ShowWindow(parked.Handle, Native.SW_SHOW);
                }
                _backgroundMinimized.Remove(parked.Handle);
            }
            catch
            {
                // Continue restoring the remaining parked windows.
            }
        }
        _backgroundParked.Clear();
        foreach (var handle in _backgroundMinimized.ToList())
        {
            if (Native.IsWindow(handle) && (Native.IsIconic(handle) || !Native.IsWindowVisible(handle)))
            {
                Native.ShowWindow(handle, Native.SW_RESTORE);
            }
        }
        _backgroundMinimized.Clear();
        RestoreTaskbar();
        RecoveryService.Clear();
        _windows.MarkSnapshotPersisted();
    }

    public void EmergencyRestore()
    {
        if (_disposed)
        {
            return;
        }
        _exiting = true;
        try
        {
            _timer.Stop();
        }
        catch
        {
        }
        RestoreEverything();
    }

    public void Exit()
    {
        if (_exiting)
        {
            return;
        }
        _exiting = true;
        AppLog.Write("Controller: Exit");
        _timer.Stop();
        _audioMonitor.Dispose();
        _wechatAudioCapture.Dispose();
        try
        {
            _settingsWindow?.Close();
        }
        catch
        {
        }
        try
        {
            _recentDeleteDialog?.Close();
        }
        catch
        {
        }
        try
        {
            _appPicker?.Close();
        }
        catch
        {
        }
        try
        {
            _trayFlyout?.Close();
        }
        catch
        {
        }
        try
        {
            _messageCenterWindow?.Close();
        }
        catch
        {
        }
        try
        {
            _messageToastWindow?.Close();
        }
        catch
        {
        }
        try
        {
            _detailTopShield?.Close();
        }
        catch
        {
        }
        RestoreEverything();
        SettingsStore.Save(_settings);
        try
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        catch
        {
        }
        ExitCompleted?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _notificationService.Dispose();
        _audioMonitor.Dispose();
        _wechatAudioCapture.Dispose();
        _petTimer?.Stop();
        _petTimer = null;
        try { _petPeekWindow?.Dispose(); } catch { }
        _petPeekWindow = null;
        _view.PetDrawRequested -= DrawDesktopPet;
        _view.PetPokeRequested -= OnPetPokeRequested;
        _desktopPet.Dispose();
        if (!_exiting)
        {
            _exiting = true;
            _timer.Stop();
            RestoreEverything();
        }
        try
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        catch
        {
        }
    }
}
