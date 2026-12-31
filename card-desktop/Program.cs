using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace CardDesk;

public static class Program
{
    public static string AppVersion =>
        typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--preview")
        {
            RenderPreview(args[1]);
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--diagnostics")
        {
            RunDiagnostics(args[1]);
            return 0;
        }
        if (args.Length >= 1 && args[0] == "--install-autostart")
        {
            SetAutostart(true);
            return 0;
        }
        if (args.Length >= 1 && args[0] == "--remove-autostart")
        {
            SetAutostart(false);
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--command")
        {
            return WriteCommand(args[1]) ? 0 : 1;
        }
        if (args.Length >= 1 && args[0] == "--exit")
        {
            WriteCommand("exit");
            return 0;
        }
        if (args.Length >= 1 && args[0] == "--restore-recovery")
        {
            try
            {
                var recovery = RecoveryService.RecoverIfNeeded();
                AppLog.Write("Main: restore-recovery " + recovery.Summary);
            }
            catch (Exception error)
            {
                AppLog.Write("Main: restore-recovery failed " + error.Message);
                return 1;
            }
            return 0;
        }

        var elevatedTakeover = args.Length > 0 && Array.IndexOf(args, "--elevated-takeover") >= 0;
        var runAsAdministrator = SettingsStore.LoadRunAsAdministratorFlag();
        if (runAsAdministrator)
        {
            if (Native.IsCurrentProcessElevated())
            {
                AppLog.Write("Main: RunAsAdministrator=true; already elevated");
            }
            else
            {
                if (IsAnotherInstanceRunning())
                {
                    AppLog.Write("Main: another instance already running; exiting");
                    return 0;
                }
                if (TryRelaunchElevated())
                {
                    return 0;
                }
            }
        }

        Mutex? instanceMutex = null;
        var createdNew = false;
        if (elevatedTakeover)
        {
            AppLog.Write("Main: elevated-takeover requested; waiting for previous instance to exit");
            var takeoverDeadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < takeoverDeadline)
            {
                instanceMutex = new Mutex(true, "Local\\CardDesk.Desktop.Singleton", out createdNew);
                if (createdNew) break;
                instanceMutex.Dispose();
                instanceMutex = null;
                Thread.Sleep(200);
            }
        }
        if (instanceMutex is null)
        {
            instanceMutex = new Mutex(true, "Local\\CardDesk.Desktop.Singleton", out createdNew);
        }
        using var mutex = instanceMutex;
        if (!createdNew)
        {
            AppLog.Write("Main: another instance already running; exiting");
            return 0;
        }
        try
        {
            if (File.Exists(AppPaths.CommandFile))
            {
                File.Delete(AppPaths.CommandFile);
                AppLog.Write("Main: cleared stale command file");
            }
        }
        catch
        {
        }

        // Repair windows/taskbar left behind by a previous crash or hard kill
        // before this instance starts modifying any windows again.
        try
        {
            var recovery = RecoveryService.RecoverIfNeeded();
            if (recovery.SnapshotFound && !recovery.PreviousInstanceAlive)
            {
                AppLog.Write("Main: startup recovery " + recovery.Summary);
            }
        }
        catch (Exception error)
        {
            AppLog.Warn("Main: startup recovery failed " + error.Message);
        }

        DeskController? controller = null;
        AppLog.Write("Main: starting");
        AppLog.Write("Main: CardDesk v" + AppVersion);
        SettingsStore.EnsureStartupBackup();
        var uiPreferences = SettingsStore.LoadUiPreferences();
        UiTheme.Initialize(uiPreferences.Theme);
        Loc.SetLanguage(uiPreferences.Language);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        UiTheme.Apply(app);
        app.DispatcherUnhandledException += (_, eventArgs) =>
        {
            AppLog.Write("DispatcherUnhandledException: " + eventArgs.Exception);
            try
            {
                controller?.EmergencyRestore();
            }
            catch
            {
            }
            eventArgs.Handled = false;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, _) =>
        {
            AppLog.Write("AppDomainUnhandledException");
            try
            {
                controller?.EmergencyRestore();
            }
            catch
            {
            }
        };

        try
        {
            var view = new DeskView();
            AppLog.Write("Main: view created");
            controller = new DeskController(view);
            AppLog.Write("Main: controller created");
            var window = new DeskWindow(view, controller);
            AppLog.Write("Main: window created");
            app.Run(window);
            AppLog.Write("Main: app.Run returned");
        }
        catch (Exception error)
        {
            AppLog.Write("Main fatal: " + error);
            throw;
        }
        finally
        {
            controller?.Dispose();
            AppLog.Write("Main: disposed");
        }
        return 0;
    }

    private static void RenderPreview(string outputPath)
    {
        var state = new DeskState
        {
            ColumnSpans = new[] { 4, 4, 4 },
            SelectedCardIndex = 0,
            CurrentMode = "default",
            ModeLabel = "常规",
            ManagedCount = 3,
            Now = new DateTime(2026, 12, 25, 23, 28, 0),
            BottomStatus = "",
        };

        var dsh = AppVisuals.Describe("DeepSeek Harness", "");
        var edge = AppVisuals.Describe("msedge", "");
        var clash = AppVisuals.Describe("clash-verge", "");
        state.Slots = new[]
        {
            new DeskSlot
            {
                HasWindow = true,
                AppKey = "dsh",
                Title = "实现类小米车机可拖拽分屏桌面 — DeepSeek Harness",
                Category = dsh.Category,
                Icon = dsh.Icon,
                Accent = dsh.Accent,
                Span = 4,
                Selected = true,
            },
            new DeskSlot
            {
                HasWindow = true,
                AppKey = "edge",
                Title = "DeepSeek Harness｜共探智能上限 and 4 more pages - Personal - Microsoft Edge",
                Category = edge.Category,
                Icon = edge.Icon,
                Accent = edge.Accent,
                Span = 4,
            },
            new DeskSlot
            {
                HasWindow = true,
                AppKey = "clash",
                Title = "Clash Verge",
                Category = clash.Category,
                Icon = clash.Icon,
                Accent = clash.Accent,
                Span = 4,
            },
        };

        state.LeftItems = new List<TopStatusItem>
        {
            new() { Id = "battery", Title = "电量", Value = "100%", Tooltip = "电量：100% · 供电", Icon = IconKind.Battery, Accent = Color.FromRgb(74, 222, 128) },
            new() { Id = "cpu", Title = "CPU", Value = "18%", Icon = IconKind.Cpu, Accent = Color.FromRgb(255, 180, 84) },
            new() { Id = "memory", Title = "内存", Value = "62%", Icon = IconKind.Memory, Accent = Color.FromRgb(77, 163, 255) },
        };
        state.RightItems = new List<TopStatusItem>
        {
            new() { Id = "agent", Title = "Agent", Value = "", Tooltip = "Agent：工作中", Icon = IconKind.Agent, Accent = Color.FromRgb(74, 222, 128) },
            new() { Id = "tokens", Title = "Token", Value = "1.84M", Icon = IconKind.Tokens, Accent = Color.FromRgb(181, 156, 255) },
            new() { Id = "clock", Title = "时间", Value = "23:28", Icon = IconKind.Clock, Accent = Color.FromRgb(77, 163, 255) },
        };
        state.PinnedTrayItems = new List<TopTrayItem>
        {
            new() { Id = "volume", Title = "音量", Icon = IconKind.Volume, Accent = Color.FromRgb(255, 180, 84) },
            new() { Id = "clash", Title = "Clash Verge", Icon = IconKind.Shield, Accent = Color.FromRgb(71, 215, 160) },
        };
        state.QuickActions = new List<BottomQuickAction>
        {
            new() { Label = "AI 对话", SlotIndex = 0, Icon = IconKind.Chat, Accent = dsh.Accent },
            new() { Label = "浏览器", SlotIndex = 1, Icon = IconKind.Globe, Accent = edge.Accent },
        };
        state.RecentApps = new List<RecentAppItem>
        {
            new() { Key = "dsh", Title = "AI 对话", Icon = dsh.Icon, Accent = dsh.Accent },
            new() { Key = "edge", Title = "浏览器", Icon = edge.Icon, Accent = edge.Accent },
            new() { Key = "clash", Title = "网络", Icon = clash.Icon, Accent = clash.Accent },
        };

        var view = new DeskView { State = state };
        var visual = new DrawingVisual();
        var logicalWidth = 2560 / 1.5;
        var logicalHeight = 1600 / 1.5;
        using (var dc = visual.RenderOpen())
        {
            view.RenderPreview(dc, logicalWidth, logicalHeight);
        }
        var bitmap = new RenderTargetBitmap(2560, 1600, 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var fullPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? ".");
        using var stream = File.Create(fullPath);
        encoder.Save(stream);
    }

    private static void RunDiagnostics(string outputPath)
    {
        var lines = new List<string>();
        var dsh = new DshMetricsService();
        dsh.Update();
        lines.Add("DSH " + JsonSerializer.Serialize(dsh.Snapshot, new JsonSerializerOptions { WriteIndented = true }));
        var battery = SystemMetrics.BatteryText(out var batteryPercent, out var online);
        lines.Add($"BATTERY {battery} percent={batteryPercent} online={online}");
        var cpu = new CpuSampler();
        cpu.Sample();
        System.Threading.Thread.Sleep(600);
        lines.Add($"CPU {cpu.Sample()?.ToString() ?? "unknown"}%");
        lines.Add($"MEMORY {SystemMetrics.MemoryUsagePercent()}%");
        lines.Add($"NETWORK {(SystemMetrics.NetworkOnline() ? "online" : "offline")}");
        var manager = new WindowManager();
        foreach (var candidate in manager.GetCandidates(includeMinimized: true))
        {
            lines.Add($"WINDOW pid={candidate.ProcessId} process={candidate.ProcessName} class={candidate.ClassName} title={candidate.Title}");
        }
        var candidates = manager.GetCandidates(includeMinimized: true);
        if (candidates.Count > 0)
        {
            var handle = candidates[0].Handle;
            Marshal.SetLastPInvokeError(0);
            var moved = Native.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            var moveError = Marshal.GetLastWin32Error();
            var style = Native.GetWindowLongPtr(handle, Native.GWL_STYLE).ToInt64();
            Marshal.SetLastPInvokeError(0);
            var previous = Native.SetWindowLongPtr(handle, Native.GWL_STYLE, new IntPtr(style));
            var styleError = Marshal.GetLastWin32Error();
            lines.Add($"PROBE SetWindowPos ok={moved} err={moveError}; SetWindowLongPtr prev=0x{previous.ToInt64():X} err={styleError}; handle=0x{handle.ToInt64():X}");
        }
        var fullPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? ".");
        File.WriteAllLines(fullPath, lines, new UTF8Encoding(false));
    }

    private static bool IsAnotherInstanceRunning()
    {
        try
        {
            if (Mutex.TryOpenExisting("Local\\CardDesk.Desktop.Singleton", out var existing))
            {
                existing.Dispose();
                return true;
            }
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool TryRelaunchElevated()
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)) return false;
        try
        {
            AppLog.Write("Main: requesting elevated relaunch (RunAsAdministrator=true)");
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            var launched = Process.Start(start);
            if (launched is null)
            {
                AppLog.Write("Main: elevated relaunch returned null; continuing non-elevated");
                return false;
            }
            AppLog.Write($"Main: elevated instance launched pid={launched.Id}; exiting current instance");
            return true;
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            AppLog.Write($"Main: elevation cancelled/failed err={error.NativeErrorCode} ({error.Message}); continuing non-elevated");
            return false;
        }
        catch (Exception error)
        {
            AppLog.Write("Main: elevation request failed: " + error.Message + "; continuing non-elevated");
            return false;
        }
    }

    private static bool WriteCommand(string command)
    {
        try
        {
            using var running = Mutex.OpenExisting("Local\\CardDesk.Desktop.Singleton");
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        Directory.CreateDirectory(AppPaths.DataDirectory);
        File.WriteAllText(AppPaths.CommandFile, command);
        return true;
    }

    private static void SetAutostart(bool enable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        if (key is null)
        {
            return;
        }
        if (enable)
        {
            var executable = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(executable))
            {
                key.SetValue("CardDesk", "\"" + executable + "\"");
            }
        }
        else
        {
            key.DeleteValue("CardDesk", throwOnMissingValue: false);
        }
    }
}
