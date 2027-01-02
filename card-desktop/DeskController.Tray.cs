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
    private void RefreshTrayItems(bool force = false)
    {
        // Reading the shell toolbar cross-process is expensive. The flyout
        // forces a fresh scan when opened; background ticks only need this
        // rarely to refresh pinned-icon metadata.
        if (!force && (DateTime.UtcNow - _lastTrayScanUtc).TotalSeconds < 600)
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
        var candidates = GetAllCandidatesCached();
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

}
