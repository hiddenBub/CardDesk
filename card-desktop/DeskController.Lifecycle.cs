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
public sealed partial class DeskController
{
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
        CloseCardPrismOverlay();
        ClosePageTransitionOverlay();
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
        _warmParked.Clear();
        _warmParkBodies.Clear();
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
        _cpu.Dispose();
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
