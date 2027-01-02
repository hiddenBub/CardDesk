using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;

public sealed class PageTransitionOverlayHost
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private Dispatcher? _dispatcher;
    private PageTransitionOverlayWindow? _window;
    private int _slideRequested;
    private int _closed;
    public event Action? Closed;

    public PageTransitionOverlayHost(Rect contentRect, ImageSource snapshot, int direction, double durationMs = 420)
    {
        _thread = new Thread(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                _window = new PageTransitionOverlayWindow(contentRect, snapshot, direction, durationMs);
                _window.Closed += (_, _) =>
                {
                    Closed?.Invoke();
                    _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Background);
                };
                _window.Show();
                if (Volatile.Read(ref _closed) != 0)
                {
                    try { _window.Close(); } catch { }
                }
            }
            catch (Exception error)
            {
                AppLog.Warn("PageOverlay: start failed " + error.Message);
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

    public void StartSlideAfterPrewarm(int prewarmMs = 120)
    {
        if (Interlocked.Exchange(ref _slideRequested, 1) != 0) return;
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        _ = Task.Run(async () =>
        {
            if (prewarmMs > 0)
            {
                await Task.Delay(prewarmMs);
            }
            try
            {
                _ = dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Volatile.Read(ref _closed) != 0) return;
                    AppLog.Write("PageOverlay: prewarm complete");
                    _window?.StartSlide();
                }));
            }
            catch
            {
            }
        });
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;
        try
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                try { _window?.Close(); } catch { }
            }));
        }
        catch
        {
        }
    }
}
