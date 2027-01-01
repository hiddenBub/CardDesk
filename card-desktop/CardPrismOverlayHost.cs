using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace CardDesk;

/// <summary>
/// Runs the card flip/prism on its own STA/Dispatcher thread so the main
/// ApplyConfiguration cannot freeze it. The overlay stays up until both the
/// animation and the target-window switch are complete, then a short grace
/// period lets the target paint before it is revealed.
/// </summary>
public sealed class CardPrismOverlayHost
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly object _gate = new();
    private Dispatcher? _dispatcher;
    private CardPrismOverlayWindow? _window;
    private DispatcherTimer? _closeDelayTimer;
    private bool _animationCompleted;
    private bool _switchCompleted;
    private bool _closeRequested;

    public event Action? Closed;

    public CardPrismOverlayHost(Rect cardRect, IReadOnlyList<CardPrismFace> faces, double rotationDegrees, bool selected, double durationMs = 420)
    {
        _thread = new Thread(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                _window = new CardPrismOverlayWindow(cardRect, faces, rotationDegrees, selected, durationMs);
                _window.AnimationCompleted += OnAnimationCompleted;
                _window.Closed += (_, _) =>
                {
                    _closeDelayTimer?.Stop();
                    Closed?.Invoke();
                    _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Background);
                };
                _window.Show();
                _window.StartAnimation();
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

    public void NotifySwitchCompleted()
    {
        lock (_gate)
        {
            _switchCompleted = true;
        }
        ScheduleCloseIfReady();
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
        lock (_gate)
        {
            _animationCompleted = true;
        }
        ScheduleCloseIfReady();
    }

    private void ScheduleCloseIfReady()
    {
        lock (_gate)
        {
            if (!_animationCompleted || !_switchCompleted || _closeRequested) return;
            _closeRequested = true;
        }
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        dispatcher.BeginInvoke(new Action(() =>
        {
            // Keep the final face visible briefly so the real window paints
            // underneath instead of flashing white when the overlay is removed.
            _closeDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
            _closeDelayTimer.Tick += (_, _) =>
            {
                _closeDelayTimer?.Stop();
                try { _window?.Close(); } catch { }
            };
            _closeDelayTimer.Start();
        }));
    }

    private void CloseWindow()
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        try
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                _closeDelayTimer?.Stop();
                try { _window?.Close(); } catch { }
            }));
        }
        catch
        {
        }
    }
}
