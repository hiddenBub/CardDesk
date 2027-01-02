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
            else if (command == "memtrim")
            {
                // Verification hook: let the next tick run the same background
                // maintenance path used every five minutes.
                _lastMemoryTrimUtc = DateTime.UtcNow.AddSeconds(-301);
                AppLog.Write("MemoryTrim: requested");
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

}
