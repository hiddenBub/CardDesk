using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CardDesk;

public sealed partial class DeskController
{
    private CardPrismOverlayHost? _cardPrismOverlay;

    private BitmapSource? CaptureDipRegion(Rect region, double resolutionScale = 1.0)
    {
        if (_backdropHandle == IntPtr.Zero || _view.ActualWidth < 10 || _view.ActualHeight < 10)
        {
            return null;
        }
        if (!Native.GetWindowRect(_backdropHandle, out var backdrop) || backdrop.Width <= 0 || backdrop.Height <= 0)
        {
            return null;
        }
        var scaleX = backdrop.Width / _view.ActualWidth;
        var scaleY = backdrop.Height / _view.ActualHeight;
        var left = backdrop.Left + (int)Math.Round(region.Left * scaleX);
        var top = backdrop.Top + (int)Math.Round(region.Top * scaleY);
        var width = Math.Max(1, (int)Math.Round(region.Width * scaleX));
        var height = Math.Max(1, (int)Math.Round(region.Height * scaleY));
        try
        {
            using var fullBitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var graphics = System.Drawing.Graphics.FromImage(fullBitmap))
            {
                graphics.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(width, height), System.Drawing.CopyPixelOperation.SourceCopy);
            }
            System.Drawing.Bitmap output = fullBitmap;
            var resized = false;
            if (resolutionScale > 0.1 && resolutionScale < 0.999)
            {
                var targetWidth = Math.Max(1, (int)Math.Round(width * resolutionScale));
                var targetHeight = Math.Max(1, (int)Math.Round(height * resolutionScale));
                output = new System.Drawing.Bitmap(targetWidth, targetHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var scaled = System.Drawing.Graphics.FromImage(output))
                {
                    scaled.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    scaled.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    scaled.DrawImage(fullBitmap, 0, 0, targetWidth, targetHeight);
                }
                resized = true;
            }
            try
            {
                var hBitmap = output.GetHbitmap();
                try
                {
                    var image = Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                    return image;
                }
                finally
                {
                    Native.DeleteObject(hBitmap);
                }
            }
            finally
            {
                if (resized)
                {
                    output.Dispose();
                }
            }
        }
        catch (Exception error)
        {
            AppLog.Warn("Snapshot: capture failed " + error.Message);
            return null;
        }
    }

    private bool TryStartCardPrismAnimation(int slot, string oldKey, string newKey)
    {
        if (_exiting || _viewMode != "desktop"
            || string.IsNullOrWhiteSpace(oldKey)
            || string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase)
            || _settingsWindow is not null || _appPicker is not null
            || _appCatalogWindow is not null || _messageCenterWindow is not null
            || slot < 0 || slot >= _settings.Cards.Count)
        {
            return false;
        }
        var visible = _state.VisibleCardIndices;
        if (visible is null || !visible.Contains(slot))
        {
            return false;
        }
        var card = _settings.Cards[slot];
        var bound = card.BoundApps;
        if (bound is null || bound.Count < 2)
        {
            return false;
        }
        var oldIndex = bound.FindIndex(k => string.Equals(k, oldKey, StringComparison.OrdinalIgnoreCase));
        var newIndex = bound.FindIndex(k => string.Equals(k, newKey, StringComparison.OrdinalIgnoreCase));
        if (oldIndex < 0 || newIndex < 0 || oldIndex == newIndex)
        {
            return false;
        }
        var rect = FindVisibleCardRect(visible, _state.ColumnSpans, slot, _view.ActualWidth, _view.ActualHeight);
        if (rect.IsEmpty)
        {
            return false;
        }
        if (_cardPrismOverlay is not null)
        {
            // Never capture the previous topmost overlay or stack two opaque
            // sheets. Skip the visual for this rapid repeat and let the switch
            // complete directly.
            CloseCardPrismOverlay();
            return false;
        }
        if (_backdropHandle != IntPtr.Zero && !Native.IsWindowVisible(_backdropHandle))
        {
            Native.ShowWindow(_backdropHandle, Native.SW_SHOWNOACTIVATE);
        }
        CloseCardPrismOverlay();
        var snapshot = CaptureDipRegion(rect, 0.75);
        var count = bound.Count;
        var faces = new List<CardPrismFace>();
        var targetOffset = -1;
        BitmapSource? targetSnapshot = null;
        for (var i = 0; i < count; i++)
        {
            var index = (oldIndex + i) % count;
            var key = bound[index];
            var target = AppCatalog.Get(key);
            var label = target?.Label ?? key;
            var icon = AppCatalog.GetAppIconSource(key);
            if (icon is Freezable freezable && freezable.CanFreeze && !freezable.IsFrozen)
            {
                try { freezable.Freeze(); } catch { }
            }
            var visual = AppVisuals.Describe(target?.ProcessPatterns.FirstOrDefault() ?? key, "");
            if (index == newIndex && target is not null)
            {
                var targetWindow = FindLiveManagedForBoundApp(target);
                if (targetWindow is not null
                    && WindowSurfaceSnapshot.TryCapture(targetWindow.Handle, out var captured, out var hasContent)
                    && captured is not null && hasContent)
                {
                    targetSnapshot = captured;
                }
            }
            faces.Add(new CardPrismFace
            {
                Key = key,
                Label = label,
                Icon = icon,
                Accent = visual.Accent,
                // Face 0 is the real on-screen card from this moment. The
                // destination face also uses the real target surface when it
                // is available so the flip lands on actual app content, not a
                // dark icon panel followed by a cut/flash.
                Snapshot = i == 0 ? snapshot : (index == newIndex ? targetSnapshot : null),
            });
            if (index == newIndex)
            {
                targetOffset = i;
            }
        }
        if (targetOffset <= 0)
        {
            return false;
        }
        var rotation = count == 2 ? 180 : (targetOffset == 1 ? -120 : 120);
        try
        {
            var host = new CardPrismOverlayHost(rect, faces, rotation, slot == _selectedCardIndex, targetOffset, targetSnapshot is not null, 420);
            _lastSwitchActivityUtc = DateTime.UtcNow;
            _cardPrismOverlay = host;
            host.Closed += () =>
            {
                _lastSwitchActivityUtc = DateTime.UtcNow;
                if (ReferenceEquals(_cardPrismOverlay, host))
                {
                    _cardPrismOverlay = null;
                }
                _view.Dispatcher.BeginInvoke(new Action(() =>
                {
                    // The topmost overlay can temporarily disturb the owned
                    // desktop window's z-order. Re-show and re-anchor it so a
                    // switch can never leave the desktop wallpaper exposed.
                    if (_backdropHandle != IntPtr.Zero)
                    {
                        if (!Native.IsWindowVisible(_backdropHandle))
                        {
                            Native.ShowWindow(_backdropHandle, Native.SW_SHOWNOACTIVATE);
                        }
                        // Only re-anchor when the guard actually sees the
                        // backdrop above an app. An unconditional
                        // SetWindowPos(HWND_BOTTOM) right as the topmost overlay
                        // is destroyed made DWM drop the opaque backdrop for
                        // one frame, exposing the desktop/wallpaper as a flash.
                        EnsureBackdropBehindApps();
                    }
                    _view.InvalidateVisual();
                    PlayPendingSelectionAnimation();
                }));
                AppLog.Write($"CardPrism: closed slot={slot + 1} old={oldKey} new={newKey}");
            };
            AppLog.Write($"CardPrism: start slot={slot + 1} old={oldKey} new={newKey} faces={count} targetOffset={targetOffset} rotation={rotation} snapshot={snapshot is not null} targetSnapshot={targetSnapshot is not null}");
            return true;
        }
        catch (Exception error)
        {
            AppLog.Warn("CardPrism: start failed " + error.Message);
            _cardPrismOverlay = null;
            return false;
        }
    }

    private void CloseCardPrismOverlay()
    {
        var overlay = _cardPrismOverlay;
        _cardPrismOverlay = null;
        if (overlay is not null)
        {
            try { overlay.Close(); } catch { }
        }
    }

    private void TrackCardPrismSwitch(Task applyTask)
    {
        var host = _cardPrismOverlay;
        if (host is null)
        {
            return;
        }
        _ = applyTask.ContinueWith(_ => host.NotifySwitchCompleted(new IntPtr(Interlocked.Read(ref _lastActivatedHandleRaw))), TaskScheduler.Default);
    }

    private ManagedWindow? FindLiveManagedForBoundApp(ModeTarget target)
    {
        foreach (var managed in _managed)
        {
            if (_windows.IsAlive(managed) && BoundWindowMatches(target, managed)) return managed;
        }
        foreach (var managed in _backgroundParked.Values)
        {
            if (_windows.IsAlive(managed) && BoundWindowMatches(target, managed)) return managed;
        }
        return null;
    }

    private static bool BoundWindowMatches(ModeTarget target, ManagedWindow managed)
    {
        return ApplicationWindowResolver.IsMatch(target, new WindowCandidate
        {
            Handle = managed.Handle,
            ProcessId = managed.ProcessId,
            ProcessName = managed.ProcessName,
            Title = managed.Title,
            ClassName = managed.ClassName,
            AppUserModelId = WindowIdentityReader.GetAppUserModelId(managed.Handle),
            ImagePath = WindowIdentityReader.GetProcessPath(managed.ProcessId),
        });
    }

    /// <summary>
    /// Replays a selection-border transition that started while a topmost
    /// transition sheet was covering the desktop.
    /// </summary>
    private void PlayPendingSelectionAnimation()
    {
        if (_pendingSelectionFrom.IsEmpty || _pendingSelectionTo.IsEmpty
            || _exiting || _viewMode != "desktop"
            || _cardPrismOverlay is not null || _pageTransitionOverlay is not null)
        {
            if (_exiting || _viewMode != "desktop")
            {
                _pendingSelectionFrom = Rect.Empty;
                _pendingSelectionTo = Rect.Empty;
            }
            return;
        }
        var from = _pendingSelectionFrom;
        var to = _pendingSelectionTo;
        _pendingSelectionFrom = Rect.Empty;
        _pendingSelectionTo = Rect.Empty;
        _view.AnimateSelectionFrame(from, to);
    }
}
