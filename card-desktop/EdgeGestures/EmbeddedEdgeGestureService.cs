using EdgeGlide.Core;
using EdgeGlide.Models;
using EdgeGlide.Native;
using EdgeGlide.Services;

namespace CardDesk.EdgeGestures;

/// <summary>
/// Runs the EdgeGlide precision-touchpad edge gesture pipeline in-process.
/// Keeps Raw Input on a dedicated hidden message window and reuses CardDesk's
/// already-loaded NAudio runtime, avoiding a second WPF application process.
/// </summary>
public sealed class EmbeddedEdgeGestureService : IDisposable
{
    private AppLogger? _logger;
    private NativeWindowHost? _windowHost;
    private MouseHookGuard? _mouseHookGuard;
    private EdgeGestureEngine? _gestureEngine;
    private BrightnessService? _brightnessService;
    private AudioService? _audioService;
    private SystemControlDispatcher? _controlDispatcher;
    private RawTouchpadListener? _touchpadListener;
    private bool _started;
    private bool _disposed;
    private readonly Action<Action>? _dispatch;

    public bool IsStarted => _started;
    public bool PointerFreeze { get; private set; }
    public string LastState { get; private set; } = "";
    public event Action<HudFeedback>? HudFeedbackRequested;

    public EmbeddedEdgeGestureService(Action<Action>? dispatch = null)
    {
        _dispatch = dispatch;
    }

    public void Start()
    {
        if (_disposed || _started) return;
        try
        {
            _logger = new AppLogger();
            var settings = new AppSettings().CloneNormalized();
            _windowHost = new NativeWindowHost(_logger);
            _windowHost.Start();
            _windowHost.RegisterMessageHandler(HandleSystemBroadcast);
            _mouseHookGuard = new MouseHookGuard(_windowHost, _logger);
            _gestureEngine = new EdgeGestureEngine(settings, suppress =>
            {
                PointerFreeze = suppress;
                _mouseHookGuard?.SetSuppress(suppress);
            });
            _gestureEngine.GestureStateChanged += (state, _) =>
            {
                LastState = state.ToString();
                if (state is GestureState.ActiveBrightness or GestureState.ActiveVolume)
                {
                    _logger?.Info(nameof(EmbeddedEdgeGestureService), "GestureState=" + state);
                }
            };
            _mouseHookGuard.AttachEngine(_gestureEngine);
            _mouseHookGuard.Install();
            _brightnessService = new BrightnessService(_logger);
            _audioService = new AudioService(_logger);
            _controlDispatcher = new SystemControlDispatcher(
                _gestureEngine,
                _brightnessService,
                _audioService,
                settings,
                _logger);
            _controlDispatcher.HudFeedbackRequested += feedback =>
            {
                if (_dispatch is not null)
                {
                    _dispatch(() => HudFeedbackRequested?.Invoke(feedback));
                }
                else
                {
                    HudFeedbackRequested?.Invoke(feedback);
                }
            };
            _controlDispatcher.Start();
            _touchpadListener = new RawTouchpadListener(_windowHost, _logger);
            _touchpadListener.TouchFrameReceived += frame =>
            {
                _touchFrameCount++;
                _mouseHookGuard?.NotifyHidActivity(frame.TimestampTicks);
                _gestureEngine?.ProcessFrame(frame);
            };
            _touchpadListener.DevicesChanged += _ =>
            {
                _gestureEngine?.ForceIdle();
                _mouseHookGuard?.SetSuppress(false);
                PointerFreeze = false;
            };
            _touchpadListener.Initialize();
            _started = true;
            AppLog.Write("EmbeddedGestures: started precision touchpad edge gestures touchFrames=" + _touchFrameCount);
        }
        catch (Exception error)
        {
            AppLog.Write("EmbeddedGestures: start failed " + error.Message);
            Stop();
        }
    }

    private bool HandleSystemBroadcast(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (_disposed || !_started) return false;
        if (msg == User32.WM_POWERBROADCAST)
        {
            var powerEvent = unchecked((int)wParam.ToInt64());
            if (powerEvent == User32.PBT_APMSUSPEND)
            {
                _gestureEngine?.ForceIdle();
                _mouseHookGuard?.SetSuppress(false);
                PointerFreeze = false;
            }
            else if (powerEvent is User32.PBT_APMRESUMEAUTOMATIC or User32.PBT_APMRESUMESUSPEND)
            {
                _gestureEngine?.ForceIdle();
                _mouseHookGuard?.SetSuppress(false);
                PointerFreeze = false;
                _touchpadListener?.RecoverAfterResume();
            }
        }
        else if (msg == User32.WM_DISPLAYCHANGE)
        {
            _gestureEngine?.ForceIdle();
            _mouseHookGuard?.SetSuppress(false);
            PointerFreeze = false;
        }
        return false;
    }

    public void Stop()
    {
        if (_disposed) return;
        _disposed = true;
        _started = false;
        try { _gestureEngine?.ForceIdle(); } catch { }
        try { _mouseHookGuard?.SetSuppress(false); } catch { }
        PointerFreeze = false;
        try { _controlDispatcher?.Dispose(); } catch { }
        try { _touchpadListener?.Dispose(); } catch { }
        try { _mouseHookGuard?.Dispose(); } catch { }
        try { _brightnessService?.Dispose(); } catch { }
        try { _audioService?.Dispose(); } catch { }
        try { _windowHost?.Dispose(); } catch { }
        try { _logger?.Dispose(); } catch { }
        _controlDispatcher = null;
        _touchpadListener = null;
        _mouseHookGuard = null;
        _gestureEngine = null;
        _brightnessService = null;
        _audioService = null;
        _windowHost = null;
        _logger = null;
    }

    public void Dispose() => Stop();
    private long _touchFrameCount;
}
