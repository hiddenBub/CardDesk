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

}
