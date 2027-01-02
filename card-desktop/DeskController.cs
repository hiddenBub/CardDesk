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

public sealed partial class DeskController : IDisposable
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
    private readonly HashSet<IntPtr> _warmParked = new();
    private readonly Dictionary<IntPtr, Rect> _warmParkBodies = new();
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
    private int _lastRenderedSelectedCardIndex = -1;
    private long _lastActivatedHandleRaw;
    private Rect _pendingSelectionFrom = Rect.Empty;
    private Rect _pendingSelectionTo = Rect.Empty;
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
    // Set when a switch this app initiated (card header, recent dock, picker)
    // activates a window. The guard must not treat that activation as a fresh
    // user action and run the switch a second time (double animation).
    private IntPtr _expectedActivationHandle;
    private DateTime _expectedActivationUntilUtc = DateTime.MinValue;
    private IntPtr _startupForeground;
    private int _pageSlidePendingDirection;
    private bool _pageSlideScheduled;
    private DispatcherTimer? _pageSlideTimer;
    private readonly Stopwatch _pageSlideClock = new();
    private double _pageSlideOffset;
    private int _pageSlideDirection;
    private const double PageSlideDistanceDip = 30;
    private const double PageSlideDurationMs = 190;
    // A switch that just ran a card flip / ApplyConfig leaves the freshly
    // activated app as the foreground window. The foreground watch must treat
    // that window as "already handled" for a moment: Qt shells (Weixin) publish
    // another instance handle right after activation, which used to look like a
    // new user intent and replayed the whole switch + animation a second time.
    private static readonly TimeSpan SwitchSettleWindow = TimeSpan.FromMilliseconds(1200);
    private DateTime _lastSwitchActivityUtc = DateTime.MinValue;
    // One EnumWindows pass (plus per-window class/process/AUMID lookups) costs
    // tens of milliseconds on this machine and runs on the UI thread. Recent
    // apps, adopt scans, tray refresh and ApplyConfig repeatedly asked for the
    // same list back to back, so every switch ended with a burst that made
    // typing in the just-focused app stutter. Share one short-lived snapshot.
    private static readonly TimeSpan CandidateCacheLifetime = TimeSpan.FromMilliseconds(900);
    private List<WindowCandidate>? _cachedAllCandidates;
    private List<WindowCandidate>? _cachedTrackedCandidates;
    private DateTime _cachedCandidatesUtc = DateTime.MinValue;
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
        RefreshTrayItems();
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
        // Do not run the periodic maintenance pass immediately after startup:
        // the initial visual tree is still warming up and a trim at that moment
        // would compete with first-paint work.
        _lastMemoryTrimUtc = DateTime.UtcNow;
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
        RefreshTrayItems();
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
        _petTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(180) };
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
        var pageCount = Math.Max(1, (_settings.Cards.Count + 2) / 3);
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
        var pageCount = Math.Max(1, (_settings.Cards.Count + 2) / 3);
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

        var wasSelected = slotIndex == _selectedCardIndex;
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
        if (!wasSelected && _viewMode == "desktop")
        {
            // A first click on another card only selects/highlights it and
            // brings its current app to the foreground. Entering focus is
            // reserved for clicking the already-selected card.
            SelectCard(slotIndex);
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
        if (DateTime.UtcNow - _lastSwitchActivityUtc < SwitchSettleWindow)
        {
            return;
        }
        // A freshly activated app window legitimately sits on top while the
        // controller finishes its switch. Pushing the backdrop down in that
        // window makes one frame of the whole desktop layout, which the user
        // perceives as "switch shows the wallpaper". Wait for the switch to end.
        if (_modeSwitching || _cardPrismOverlay is not null)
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

    private void AdoptPendingTargets()
    {
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            return;
        }
        var now = DateTime.UtcNow;
        if ((now - _lastAdoptScanUtc).TotalSeconds < 10)
        {
            return;
        }
        _lastAdoptScanUtc = now;
        var candidates = GetTickCandidates()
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
}
