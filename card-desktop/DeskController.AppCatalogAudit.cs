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
    private void OpenAppCatalog()
    {
        if (_appCatalogWindow is not null)
        {
            if (_appCatalogWindow.IsLoaded && _appCatalogWindow.IsVisible)
            {
                _appCatalogWindow.Topmost = true;
                _appCatalogWindow.Activate();
                _appCatalogWindow.Focus();
                AppLog.Write("AppCatalog: activate existing");
                return;
            }
            AppLog.Write("AppCatalog: discard stale window");
            try { _appCatalogWindow.Close(); } catch { }
            _appCatalogWindow = null;
        }
        var apps = InstalledAppService.GetAll();
        var window = new AppCatalogWindow(apps, app =>
        {
            AppLog.Write("AppCatalog: " + app.Name + " | " + app.AppId);
            try
            {
                OpenFromAppCatalog(app);
            }
            catch (Exception error)
            {
                AppLog.Write("AppCatalog launch error: " + error.Message);
            }
        });
        _appCatalogWindow = window;
        _view.SetOverlayInputBlocked(true);
        window.Closing += (_, _) =>
        {
            if (ReferenceEquals(_appCatalogWindow, window))
            {
                _appCatalogWindow = null;
                _view.SetOverlayInputBlocked(false);
            }
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_appCatalogWindow, window))
            {
                _appCatalogWindow = null;
                _view.SetOverlayInputBlocked(false);
            }
        };
        window.Show();
        window.Activate();
        AppLog.Write($"AppCatalog: open apps={apps.Count}");
    }

    private void OpenFromAppCatalog(InstalledAppInfo app)
    {
        if (_exiting || string.IsNullOrWhiteSpace(app?.AppId)) return;
        if (_modeSwitching || !string.IsNullOrEmpty(_removingRecentKey))
        {
            SetBottomStatus("正在切换或关闭应用，请稍候再试");
            return;
        }
        // App catalog is the same "recent/global" entry context as the recent-app
        // dock: no specific card button owns the click. Use the single placement
        // planner so capacity, fixed ownership, current page, spill-to-next-screen
        // and full rejection rules apply identically. Never launch directly here.
        AppCatalog.AddInstalledTarget(app);
        if (!PlaceNewApp(app.AppId, fromButton: false, sourceSlot: -1,
                highlightedForPlacement: _selectedCardIndex, origin: "catalog"))
        {
            AppLog.Write("AppCatalog placement rejected: " + app.Name + " | " + app.AppId);
        }
    }

    /// <summary>
    /// Launch one app through the normal placement path and report whether a
    /// matching top-level window is actually attached to a card. The result is
    /// written to carddesk.log with the AdoptCheck: prefix so adaptation work
    /// can inspect both the adopted window and any unmanaged candidates.
    /// </summary>
    private async Task RunAdoptCheckAsync(string rawQuery)
    {
        var query = (rawQuery ?? "").Trim();
        ModeTarget? target = null;
        InstalledAppInfo? installed = null;
        if (query.Length > 0)
        {
            target = AppCatalog.GetAllTargets().FirstOrDefault(item =>
                string.Equals(item.Key, query, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Label, query, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                installed = InstalledAppService.GetAll().FirstOrDefault(item =>
                    string.Equals(item.AppId, query, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase));
                if (installed is not null)
                {
                    AppCatalog.AddInstalledTarget(installed);
                    target = AppCatalog.Get(installed.AppId);
                }
            }
        }
        if (target is null)
        {
            AppLog.Write($"AdoptCheck: result=NOT_FOUND query={query}");
        SetBottomStatus(Loc.F("接管检查：未找到应用 {0}", query), 6000);
            return;
        }

        var checkTarget = target;
        var patterns = string.Join(",", checkTarget.ProcessPatterns ?? Array.Empty<string>());
        AppLog.Write($"AdoptCheck: begin query={query} key={checkTarget.Key} label={checkTarget.Label} launchPath={checkTarget.LaunchPath ?? ""} patterns=[{patterns}] executableHint={AppCatalog.ResolveExecutableHint(checkTarget) ?? ""}");
        if (_modeSwitching || _exiting || !string.IsNullOrEmpty(_removingRecentKey))
        {
            AppLog.Write($"AdoptCheck: result=BUSY key={checkTarget.Key} label={checkTarget.Label} query={query} modeSwitching={_modeSwitching} exiting={_exiting} removingRecent={!string.IsNullOrEmpty(_removingRecentKey)}");
            SetBottomStatus("接管检查：当前正在切换或关闭应用，请稍后重试", 6000);
            return;
        }

        var baselineHandles = new HashSet<IntPtr>(_windows.GetCandidates(includeMinimized: true).Select(item => item.Handle));
        var baselineManaged = new HashSet<IntPtr>(_managed.Select(item => item.Handle));
        var started = DateTime.UtcNow;
        if (!PlaceNewApp(checkTarget.Key, fromButton: false, sourceSlot: -1,
                highlightedForPlacement: _selectedCardIndex, origin: "adoptcheck"))
        {
            AppLog.Write($"AdoptCheck: result=PLACEMENT_REJECTED key={checkTarget.Key} label={checkTarget.Label} query={query}");
            SetBottomStatus(Loc.F("接管检查：无法为 {0} 分配卡片", checkTarget.Label), 7000);
            return;
        }

        ManagedWindow? adopted = null;
        WindowCandidate? adoptedCandidate = null;
        var deadline = started.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(200);
            // Wait until ApplyConfigurationAsync finishes replacing the old card
            // window. Before that point the previous app's ManagedWindow can
            // still sit in the target slot and must not be reported as the new app.
            if (_modeSwitching)
            {
                continue;
            }
            var candidates = _windows.GetCandidates(includeMinimized: true);
            var matches = candidates.Where(item =>
                ApplicationWindowResolver.Score(checkTarget, item) >= ApplicationWindowResolver.MinimumMatchScore).ToList();
            adopted = _managed.FirstOrDefault(item => _windows.IsAlive(item)
                && matches.Any(candidate => candidate.Handle == item.Handle));
            if (adopted is null)
            {
                var homeSlot = FindHomeCard(checkTarget.Key);
                if (homeSlot >= 0 && homeSlot < _settings.Cards.Count
                    && string.Equals(_settings.Cards[homeSlot].AppKey, checkTarget.Key, StringComparison.OrdinalIgnoreCase))
                {
                    // Launch-ancestry fallback: only accept a window attached after
                    // this check began, never a pre-existing managed window that is
                    // waiting to be detached from the slot.
                    adopted = _managed.FirstOrDefault(item => _windows.IsAlive(item)
                        && item.SlotIndex == homeSlot
                        && !baselineManaged.Contains(item.Handle));
                }
            }
            if (adopted is not null)
            {
                adoptedCandidate = candidates.FirstOrDefault(candidate => candidate.Handle == adopted.Handle);
                break;
            }
        }

        var elapsed = (int)(DateTime.UtcNow - started).TotalMilliseconds;
        if (adopted is not null)
        {
            var card = adopted.SlotIndex >= 0 && adopted.SlotIndex < _settings.Cards.Count
                ? _settings.Cards[adopted.SlotIndex]
                : null;
            var score = adoptedCandidate is null ? -1 : ApplicationWindowResolver.Score(checkTarget, adoptedCandidate);
            AppLog.Write($"AdoptCheck: result=ADOPTED query={query} key={checkTarget.Key} label={checkTarget.Label} slot={adopted.SlotIndex} page={_settings.CurrentPage} cardKey={card?.AppKey ?? ""} hwnd=0x{adopted.Handle.ToInt64():X} class={adopted.ClassName} pid={adopted.ProcessId} process={adopted.ProcessName} title={adopted.Title} customChrome={adopted.CustomChrome} cropTitlebar={adopted.CropTitlebar} cropDip={adopted.CropTitlebarDip:0.##} fitClient={adopted.FitClientToTarget} originalStyle=0x{adopted.OriginalStyle:X} resolverScore={score} elapsedMs={elapsed}");
        SetBottomStatus(Loc.F("接管检查：{0} 已接管（slot {1}）", checkTarget.Label, adopted.SlotIndex), 8000);
            return;
        }

        var finalCandidates = _windows.GetCandidates(includeMinimized: true);
        var finalMatches = finalCandidates.Where(item =>
            ApplicationWindowResolver.Score(checkTarget, item) >= ApplicationWindowResolver.MinimumMatchScore).ToList();
        var home = FindHomeCard(checkTarget.Key);
        var activeKey = home >= 0 && home < _settings.Cards.Count ? _settings.Cards[home].AppKey : "";
        var slotManaged = home >= 0 && _managed.Any(item => item.SlotIndex == home && _windows.IsAlive(item));
        var likely = new List<WindowCandidate>();
        foreach (var candidate in finalCandidates)
        {
            if (baselineHandles.Contains(candidate.Handle)
                && !finalMatches.Any(match => match.Handle == candidate.Handle)
                && !ProcessMatchesTarget(candidate, checkTarget))
            {
                continue;
            }
            likely.Add(candidate);
        }
        foreach (var candidate in finalMatches)
        {
            if (!likely.Contains(candidate)) likely.Add(candidate);
        }
        var summary = string.Join("; ", likely.Take(8).Select(candidate =>
            $"hwnd=0x{candidate.Handle.ToInt64():X} class={candidate.ClassName} pid={candidate.ProcessId} process={candidate.ProcessName} title={TruncateText(candidate.Title, 80)} aumid={candidate.AppUserModelId} score={ApplicationWindowResolver.Score(checkTarget, candidate)} managed={_managed.Any(item => item.Handle == candidate.Handle && _windows.IsAlive(item))} elevated={Native.IsWindowElevated(candidate.Handle)} new={!baselineHandles.Contains(candidate.Handle)}"));
        AppLog.Write($"AdoptCheck: result=NOT_ADOPTED query={query} key={checkTarget.Key} label={checkTarget.Label} elapsedMs={elapsed} homeSlot={home} cardKey={activeKey} slotManaged={slotManaged} switching={_modeSwitching} candidates=[{summary}]");
        SetBottomStatus(Loc.F("接管检查：{0} 未被接管（详见日志）", checkTarget.Label), 8000);
    }

    private static bool ProcessMatchesTarget(WindowCandidate candidate, ModeTarget target)
    {
        var process = NormalizeProcessName(candidate.ProcessName);
        if (process.Length == 0) return false;
        foreach (var raw in target.ProcessPatterns ?? Array.Empty<string>())
        {
            var pattern = NormalizeProcessName(raw);
            if (pattern.Length >= 2 && (process == pattern || process.Contains(pattern, StringComparison.Ordinal)))
            {
                return true;
            }
        }
        return false;
    }

    private static string NormalizeProcessName(string? name)
    {
        var value = (name ?? "").Trim().ToLowerInvariant();
        return value.EndsWith(".exe", StringComparison.Ordinal) ? value.Substring(0, value.Length - 4) : value;
    }

    private static string TruncateText(string? text, int maxLength)
    {
        var value = text ?? "";
        return value.Length <= maxLength ? value : value.Substring(0, maxLength) + "…";
    }

    /// <summary>
    /// Non-destructive inventory of every installed app target. It records the
    /// launch path, resolved executable hint and process patterns so dynamic
    /// auditing can be planned in batches without launching admin/installer
    /// entries blindly.
    /// </summary>
    private void RunStaticAdoptAudit()
    {
        var apps = InstalledAppService.GetAll();
        var lines = new List<string> { "Name\tAppId\tKind\tLaunchPath\tExecutableHint\tPatterns" };
        var uwp = 0;
        var exe = 0;
        var shell = 0;
        foreach (var app in apps)
        {
            AppCatalog.AddInstalledTarget(app);
            var target = AppCatalog.Get(app.AppId);
            var launchPath = target?.LaunchPath ?? "";
            var hint = target is null ? "" : AppCatalog.ResolveExecutableHint(target) ?? "";
            var patterns = target is null ? "" : string.Join(",", target.ProcessPatterns ?? Array.Empty<string>());
            var kind = (app.AppId ?? "").Contains('!') ? "uwp"
                : (hint.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || launchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "exe" : "shell");
            if (kind == "uwp") uwp++;
            else if (kind == "exe") exe++;
            else shell++;
            lines.Add($"{AuditCell(app.Name)}\t{AuditCell(app.AppId)}\t{kind}\t{AuditCell(launchPath)}\t{AuditCell(hint)}\t{AuditCell(patterns)}");
        }
        var reportDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CardDesk");
        Directory.CreateDirectory(reportDir);
        var report = Path.Combine(reportDir, "adopt-audit-static.tsv");
        File.WriteAllLines(report, lines, new System.Text.UTF8Encoding(false));
        AppLog.Write($"AdoptAudit: static total={apps.Count} uwp={uwp} exe={exe} shell={shell} report={report}");
        SetBottomStatus(Loc.F("静态审计：{0} 个应用（UWP {1} / EXE {2} / Shell {3}）", apps.Count, uwp, exe, shell), 8000);
    }

    private static string AuditCell(string? value)
    {
        return (value ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

}
