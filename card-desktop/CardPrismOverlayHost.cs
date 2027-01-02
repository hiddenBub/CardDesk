using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace CardDesk;

/// <summary>
/// Runs the card flip/prism on its own STA/Dispatcher thread so the main
/// ApplyConfiguration cannot freeze it. The overlay stays up until the
/// animation and the target-window switch have completed, then waits for the
/// real target surface to be painted (bounded) and lands on a fresh capture of
/// it so removing the final frame cannot expose a white/black intermediate.
/// </summary>
public sealed class CardPrismOverlayHost
{
    private const int MinRevealGraceMs = 90;
    private const int PaintPollIntervalMs = 40;
    private const int MaxPaintWaitMs = 1200;
    // A cold WebView2/Chromium app can genuinely show a blank white surface for
    // over a second after being restored. Keep the overlay (showing the real
    // pre-switch snapshot) until the target paints content again; closing onto
    // that blank window is exactly the white flash being fixed.
    private const int MaxBlankWaitMs = 2200;
    private const int MaxWaitForSwitchAfterAnimationMs = 1500;
    private const int FinalFrameHoldMs = 50;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly object _gate = new();
    private readonly int _targetFaceIndex;
    private readonly bool _targetHasSnapshot;
    private Dispatcher? _dispatcher;
    private CardPrismOverlayWindow? _window;
    private DispatcherTimer? _revealTimer;
    private DispatcherTimer? _deadlineTimer;
    private bool _animationCompleted;
    private bool _switchCompleted;
    private bool _closeRequested;
    private bool _revealStarted;
    private IntPtr _targetHandle;
    private DateTime _switchCompletedAtUtc = DateTime.MinValue;
    private DateTime _revealStartedAtUtc = DateTime.MinValue;
    private DateTime _finalFrameAtUtc = DateTime.MinValue;
    private bool _useSlideAway;
    private string _lastCapture = "none";
    private DateTime _blankObservedAtUtc = DateTime.MinValue;

    public event Action? Closed;

    public CardPrismOverlayHost(Rect cardRect, IReadOnlyList<CardPrismFace> faces, double rotationDegrees, bool selected, int targetFaceIndex, bool targetHasSnapshot, double durationMs = 420)
    {
        _targetFaceIndex = targetFaceIndex;
        _targetHasSnapshot = targetHasSnapshot;
        _thread = new Thread(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                _window = new CardPrismOverlayWindow(cardRect, faces, rotationDegrees, selected, targetFaceIndex, durationMs);
                _window.AnimationCompleted += OnAnimationCompleted;
                _window.Closed += (_, _) =>
                {
                    StopTimers();
                    Closed?.Invoke();
                    _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Background);
                };
                _window.Show();
                _window.StartAnimation();
                bool closeNow;
                lock (_gate)
                {
                    closeNow = _closeRequested;
                }
                if (closeNow)
                {
                    try { _window.Close(); } catch { }
                }
            }
            catch (Exception error)
            {
                AppLog.Warn("CardPrismHost: start failed " + error.Message);
            }
            finally
            {
                _ready.Set();
            }
            if (_window is not null)
            {
                Dispatcher.Run();
            }
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        _ready.Wait(1500);
    }

    public void NotifySwitchCompleted(IntPtr targetHandle)
    {
        lock (_gate)
        {
            _switchCompleted = true;
            _targetHandle = targetHandle;
            _switchCompletedAtUtc = DateTime.UtcNow;
        }
        if (!_animationCompleted) return;
        CancelDeadline();
        BeginRevealIfReady();
    }

    public void Close()
    {
        lock (_gate)
        {
            if (_closeRequested) return;
            _closeRequested = true;
        }
        CloseWindow();
    }

    private void OnAnimationCompleted()
    {
        bool ready;
        lock (_gate)
        {
            _animationCompleted = true;
            ready = _switchCompleted;
        }
        if (ready)
        {
            BeginRevealIfReady();
        }
        else
        {
            ArmSwitchDeadline();
        }
    }

    private void ArmSwitchDeadline()
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        try
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                if (_switchCompleted || _closeRequested) return;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(MaxWaitForSwitchAfterAnimationMs) };
                _deadlineTimer = timer;
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    if (ReferenceEquals(_deadlineTimer, timer)) _deadlineTimer = null;
                    bool stillWaiting;
                    lock (_gate)
                    {
                        stillWaiting = !_switchCompleted && !_closeRequested;
                        if (stillWaiting) _closeRequested = true;
                    }
                    if (stillWaiting)
                    {
                        AppLog.Warn("CardPrismOverlay: switching timed out; closing overlay");
                        TryCloseWindow();
                    }
                };
                timer.Start();
            }));
        }
        catch
        {
        }
    }

    private void CancelDeadline()
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        try
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                _deadlineTimer?.Stop();
                _deadlineTimer = null;
            }));
        }
        catch
        {
        }
    }

    private void BeginRevealIfReady()
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        lock (_gate)
        {
            if (_revealStarted || _closeRequested || !_animationCompleted || !_switchCompleted) return;
            _revealStarted = true;
            _revealStartedAtUtc = DateTime.UtcNow;
        }
        try
        {
            dispatcher.BeginInvoke(new Action(StartRevealPolling));
        }
        catch
        {
        }
    }

    private void StartRevealPolling()
    {
        if (_closeRequested) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(PaintPollIntervalMs) };
        _revealTimer = timer;
        timer.Tick += (_, _) => RevealTick(timer);
        timer.Start();
        RevealTick(timer);
    }

    /// <summary>Runs on the overlay dispatcher thread.</summary>
    private void RevealTick(DispatcherTimer timer)
    {
        if (_closeRequested)
        {
            timer.Stop();
            return;
        }
        IntPtr targetHandle;
        DateTime switchAt, revealAt;
        lock (_gate)
        {
            targetHandle = _targetHandle;
            switchAt = _switchCompletedAtUtc;
            revealAt = _revealStartedAtUtc;
        }
        var now = DateTime.UtcNow;
        if (_finalFrameAtUtc == DateTime.MinValue)
        {
            if ((now - switchAt).TotalMilliseconds < MinRevealGraceMs) return;
            var waitedMs = (int)Math.Max(0, (now - revealAt).TotalMilliseconds);
            if (targetHandle != IntPtr.Zero
                && (waitedMs <= MaxPaintWaitMs || _blankObservedAtUtc != DateTime.MinValue))
            {
                var captured = WindowSurfaceSnapshot.TryCapture(targetHandle, out var image, out var hasContent);
                _lastCapture = captured ? (hasContent ? "content" : "blank") : "printwindow-failed";
                if (captured && image is not null && !hasContent)
                {
                    // The real window is still showing a blank or stale surface.
                    // Keep the opaque overlay up and retry shortly.
                    if (_blankObservedAtUtc == DateTime.MinValue) _blankObservedAtUtc = now;
                    if ((now - _blankObservedAtUtc).TotalMilliseconds < MaxBlankWaitMs) return;
                }
                else if (captured && image is not null)
                {
                    _window?.SetFinalSnapshot(image);
                    _finalFrameAtUtc = now;
                    AppLog.Write($"CardPrismOverlay: target surface ready face={_targetFaceIndex} waitMs={waitedMs} snapshot=True");
                    return;
                }
                // PrintWindow is unsupported/denied for a few shells. Give it a
                // short retry window, then fall back to the already-supplied
                // real target snapshot (or styled face) instead of stalling.
                else if (waitedMs < 300) return;
            }
            _finalFrameAtUtc = now;
            _useSlideAway = !_targetHasSnapshot;
            AppLog.Write($"CardPrismOverlay: target surface fallback face={_targetFaceIndex} waitMs={waitedMs} snapshot=False lastCapture={_lastCapture} initialTargetSnapshot={_targetHasSnapshot} slideAway={_useSlideAway}");
            return;
        }
        if ((now - _finalFrameAtUtc).TotalMilliseconds < FinalFrameHoldMs) return;
        timer.Stop();
        lock (_gate)
        {
            if (_closeRequested) return;
            _closeRequested = true;
        }
        if (_useSlideAway)
        {
            _window?.SlideAwayAndClose();
        }
        else
        {
            TryCloseWindow();
        }
    }

    private void TryCloseWindow()
    {
        try { _window?.Close(); } catch { }
    }

    private void StopTimers()
    {
        _revealTimer?.Stop();
        _revealTimer = null;
        _deadlineTimer?.Stop();
        _deadlineTimer = null;
    }

    private void CloseWindow()
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        try
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                StopTimers();
                TryCloseWindow();
            }));
        }
        catch
        {
        }
    }
}
