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
    private IntPtr FindTargetCandidate(ModeTarget target, List<WindowCandidate> candidates, IntPtr[] used)
    {
        var hostableCandidates = candidates.Where(item => !Native.IsWindowAboveSelfPrivilege(item.Handle)).ToList();
        var best = ApplicationWindowResolver.FindBest(target, hostableCandidates, used);
        if (best != IntPtr.Zero) return best;
        if (_launchCandidates.TryGetValue(target.Key, out var launched))
        {
            foreach (var handle in launched)
            {
                if (!used.Contains(handle) && !Native.IsWindowAboveSelfPrivilege(handle)
                    && candidates.Any(item => item.Handle == handle))
                    return handle;
            }
        }
        return IntPtr.Zero;
    }

    private bool TryLaunch(ModeTarget target, Guid? launchToken = null, bool allowNewInstance = false)
    {
        try
        {
            if (target.IsLocalPet)
            {
                TriggerPetWalkIfChanged();
                RefreshPetVisual(force: true);
                return true;
            }
            var isTaskManager = AppCatalog.IsTaskManagerTarget(target);
            if (isTaskManager
                && Process.GetProcessesByName("Taskmgr").Any(process => Native.IsProcessAboveSelfPrivilege(process.Id)))
            {
                AppLog.Write("Launch: taskmgr elevated-instance-running; cannot embed");
                SetBottomStatus("任务管理器正在以管理员权限运行，无法嵌入卡片；请先关闭它，再由 CardDesk 重新打开", 9000);
                return false;
            }
            if (!allowNewInstance)
            {
                var existingInstances = GetAppInstanceHandles(target.Key);
                if (existingInstances.Count > 0)
                {
                    AppLog.Write($"Launch: skip existing-instance key={target.Key} label={target.Label} instances={existingInstances.Count} hwnds=[{string.Join(",", existingInstances.Select(handle => "0x" + handle.ToInt64().ToString("X")))}]");
                    return false;
                }
            }
            var path = target.LaunchPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }
            if (Path.IsPathRooted(path) && !File.Exists(path))
            {
                AppLog.Write("Launch: path missing " + path);
                return false;
            }
            if (path.StartsWith("aumid:", StringComparison.OrdinalIgnoreCase))
            {
                var aumid = path.Substring("aumid:".Length);
                AppLog.Write("Launch: shell AppsFolder " + aumid);
                var launched = Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "shell:AppsFolder\\" + aumid,
                    UseShellExecute = true,
                });
                return launched is not null;
            }
            var workspace = GetWorkspace();
            var arguments = (target.ArgumentsTemplate ?? "").Replace("{workspace}", workspace);
            var start = new ProcessStartInfo
            {
                FileName = path,
                Arguments = arguments,
                UseShellExecute = false,
            };
            start.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
            if (isTaskManager)
            {
                if (Native.IsCurrentProcessElevated())
                {
                    AppLog.Write("Launch: taskmgr admin-mode; no RunAsInvoker");
                }
                else
                {
                    start.EnvironmentVariables["__COMPAT_LAYER"] = "RunAsInvoker";
                    AppLog.Write("Launch: taskmgr compat=RunAsInvoker");
                }
            }
            start.WorkingDirectory = Directory.Exists(workspace) ? workspace : Environment.CurrentDirectory;
            AppLog.Write("Launch: " + path + " " + arguments);
            var process = Process.Start(start);
            AppLog.Write("Launch: pid=" + (process is null ? "null" : process.Id.ToString()));
            if (process is not null && launchToken.HasValue)
            {
                _launchedRootProcesses[launchToken.Value] = process.Id;
            }
            return process is not null;
        }
        catch (Exception error)
        {
            AppLog.Write("Launch error: " + error);
            return false;
        }
    }

    private bool IsLaunchDescendant(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            var current = process;
            var depth = 0;
            while (current is not null && depth++ < 8)
            {
                var parentPid = WindowIdentityReader.GetParentProcessId(current.Id);
                if (parentPid <= 0 || parentPid == current.Id) break;
                if (_launchedRootProcesses.Values.Any(pid => pid == parentPid)) return true;
                current = parentPid == Environment.ProcessId ? null : Process.GetProcessById((int)parentPid);
            }
        }
        catch
        {
        }
        return false;
    }

    private void RefreshLaunchCandidates(List<WindowCandidate> candidates)
    {
        if (_launchedRootProcesses.Count == 0)
        {
            return;
        }
        foreach (var candidate in candidates)
        {
            if (_launchSnapshots.Contains(candidate.Handle) || _managed.Any(item => item.Handle == candidate.Handle))
            {
                continue;
            }
            if (!IsLaunchDescendant(candidate.ProcessId))
            {
                continue;
            }
            foreach (var target in _settings.Cards.Select(card => AppCatalog.Get(card.AppKey)).Where(target => target is not null))
            {
                if (ApplicationWindowResolver.IsMatch(target!, candidate))
                {
                    AppLog.Write($"LaunchTracked: app={target!.Key} hwnd=0x{candidate.Handle.ToInt64():X} pid={candidate.ProcessId}");
                    _launchCandidates[target.Key] = new List<IntPtr> { candidate.Handle };
                    return;
                }
            }
            // A cold Windows shell/UWP launcher may pass work through a broker
            // process with a different image name. If exactly one unclaimed new
            // top-level window appeared while we were waiting, attribute it to
            // the single unresolved native/shell request.
            var unresolved = _settings.Cards
                .Select((card, index) => AppCatalog.Get(card.AppKey))
                .Where(target => target is not null)
                .Where(target => FindTargetCandidate(target!, candidates, Array.Empty<IntPtr>()) == IntPtr.Zero)
                .ToList();
            if (unresolved.Count == 1 && unresolved[0] is not null)
            {
                _launchCandidates[unresolved[0]!.Key] = new List<IntPtr> { candidate.Handle };
                AppLog.Write($"LaunchOrphanWindow: app={unresolved[0]!.Key} hwnd=0x{candidate.Handle.ToInt64():X} pid={candidate.ProcessId}");
            }
        }
    }

}
