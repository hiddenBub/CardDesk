using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace CardDesk;

/// <summary>Serializable placement DTO for the crash-recovery snapshot.</summary>
public sealed class RecoveryPlacement
{
    public int Length { get; set; }
    public int Flags { get; set; }
    public int ShowCmd { get; set; }
    public int MinX { get; set; }
    public int MinY { get; set; }
    public int MaxX { get; set; }
    public int MaxY { get; set; }
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }

    public static RecoveryPlacement From(Native.WINDOWPLACEMENT p) => new()
    {
        Length = p.length,
        Flags = p.flags,
        ShowCmd = p.showCmd,
        MinX = p.ptMinPosition.X,
        MinY = p.ptMinPosition.Y,
        MaxX = p.ptMaxPosition.X,
        MaxY = p.ptMaxPosition.Y,
        Left = p.rcNormalPosition.Left,
        Top = p.rcNormalPosition.Top,
        Right = p.rcNormalPosition.Right,
        Bottom = p.rcNormalPosition.Bottom,
    };

    public Native.WINDOWPLACEMENT ToNative() => new()
    {
        length = Marshal.SizeOf<Native.WINDOWPLACEMENT>(),
        flags = Flags,
        showCmd = ShowCmd,
        ptMinPosition = new Native.POINT { X = MinX, Y = MinY },
        ptMaxPosition = new Native.POINT { X = MaxX, Y = MaxY },
        rcNormalPosition = new Native.RECT { Left = Left, Top = Top, Right = Right, Bottom = Bottom },
    };
}

public sealed class RecoveryWindow
{
    public long Handle { get; set; }
    public uint ProcessId { get; set; }
    public long Style { get; set; }
    public long ExStyle { get; set; }
    public RecoveryPlacement? Placement { get; set; }
    public string ProcessName { get; set; } = "";
    public string Title { get; set; } = "";
}

public sealed class RecoverySnapshot
{
    public int Version { get; set; } = 1;
    public int OwnerProcessId { get; set; }
    public string SavedAtUtc { get; set; } = "";
    public bool TaskbarHidden { get; set; }
    public List<RecoveryWindow> Windows { get; set; } = new();
}

public sealed class RecoveryResult
{
    public bool SnapshotFound { get; set; }
    public bool PreviousInstanceAlive { get; set; }
    public int Restored { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public bool TaskbarRestored { get; set; }
    public string Summary => SnapshotFound
        ? (PreviousInstanceAlive
            ? "上次 CardDesk 实例仍在运行，恢复快照保留"
            : $"已从上次异常退出恢复 {Restored} 个窗口，失败 {Failed}，跳过 {Skipped}" + (TaskbarRestored ? "，任务栏已恢复" : ""))
        : "没有待恢复的会话快照";
}

/// <summary>
/// Persists the original style/placement of every window CardDesk modified so
/// a hard kill or crash can be repaired automatically on the next start (or
/// explicitly with --restore-recovery) instead of leaving borderless windows
/// and a hidden taskbar behind.
/// </summary>
public static class RecoveryService
{
    public static string SnapshotPath => Path.Combine(AppPaths.DataDirectory, "recovery.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
    };

    public static void Save(RecoverySnapshot snapshot)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            var temp = SnapshotPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, JsonOptions));
            File.Move(temp, SnapshotPath, overwrite: true);
        }
        catch
        {
            // Recovery persistence is best effort and must never break the shell.
        }
    }

    public static RecoverySnapshot? Load()
    {
        try
        {
            if (!File.Exists(SnapshotPath)) return null;
            var snapshot = JsonSerializer.Deserialize<RecoverySnapshot>(File.ReadAllText(SnapshotPath), JsonOptions);
            if (snapshot is null || snapshot.Version <= 0) return null;
            return snapshot;
        }
        catch
        {
            return null;
        }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(SnapshotPath)) File.Delete(SnapshotPath);
        }
        catch
        {
        }
    }

    private static bool IsProcessAlive(int pid)
    {
        try
        {
            if (pid <= 0) return false;
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return false;
            return string.Equals(process.ProcessName, "CardDesk", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Restores every still-alive window from a stale snapshot. A snapshot whose
    /// owner process is still a running CardDesk is left untouched.
    /// </summary>
    public static RecoveryResult RecoverIfNeeded(bool force = false)
    {
        var result = new RecoveryResult();
        var snapshot = Load();
        if (snapshot is null) return result;
        result.SnapshotFound = true;
        if (!force && snapshot.OwnerProcessId != Environment.ProcessId && IsProcessAlive(snapshot.OwnerProcessId))
        {
            result.PreviousInstanceAlive = true;
            return result;
        }
        foreach (var window in snapshot.Windows)
        {
            if (window.Handle == 0 || window.Placement is null)
            {
                result.Skipped++;
                continue;
            }
            try
            {
                var handle = new IntPtr(window.Handle);
                if (!Native.IsWindow(handle))
                {
                    result.Skipped++;
                    continue;
                }
                Native.GetWindowThreadProcessId(handle, out var pid);
                if (pid != window.ProcessId)
                {
                    // The handle number was reused by another process; never touch it.
                    result.Skipped++;
                    continue;
                }
                RestoreWindow(handle, window);
                result.Restored++;
            }
            catch (Exception error)
            {
                result.Failed++;
                AppLog.Write($"Recover: restore failed hwnd=0x{window.Handle:X} error={error.Message}");
            }
        }
        if (snapshot.TaskbarHidden && RestoreTaskbar())
        {
            result.TaskbarRestored = true;
        }
        if (result.Failed == 0 || result.Restored > 0)
        {
            Clear();
        }
        AppLog.Write($"Recover: {result.Summary}");
        return result;
    }

    private static void RestoreWindow(IntPtr hWnd, RecoveryWindow window)
    {
        // Clear card clipping first so the restored frame is not cut by the old region.
        Native.SetWindowRgn(hWnd, IntPtr.Zero, true);
        Native.SetWindowLongPtr(hWnd, Native.GWL_STYLE, new IntPtr(window.Style));
        Native.SetWindowLongPtr(hWnd, Native.GWL_EXSTYLE, new IntPtr(window.ExStyle));
        Native.SetWindowPos(
            hWnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            Native.SWP_FRAMECHANGED | Native.SWP_NOMOVE | Native.SWP_NOSIZE
            | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        var placement = window.Placement!.ToNative();
        Native.SetWindowPlacement(hWnd, ref placement);
        if (window.Placement.ShowCmd == Native.SW_MAXIMIZE)
        {
            Native.ShowWindow(hWnd, Native.SW_RESTORE);
            Native.ShowWindow(hWnd, Native.SW_MAXIMIZE);
        }
        else if (window.Placement.ShowCmd == Native.SW_SHOWMINIMIZED || window.Placement.ShowCmd == Native.SW_SHOWMINNOACTIVE)
        {
            Native.ShowWindow(hWnd, Native.SW_SHOWMINNOACTIVE);
        }
        else if (!Native.IsWindowVisible(hWnd))
        {
            Native.ShowWindow(hWnd, Native.SW_SHOWNOACTIVATE);
        }
        AppLog.Write($"Recover: restored hwnd=0x{window.Handle:X} pid={window.ProcessId} process={window.ProcessName} showCmd={window.Placement.ShowCmd}");
    }

    private static bool RestoreTaskbar()
    {
        var restored = false;
        foreach (var className in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            var handle = Native.FindWindow(className, null);
            if (handle == IntPtr.Zero) continue;
            if (!Native.IsWindowVisible(handle))
            {
                Native.ShowWindow(handle, Native.SW_SHOW);
                restored = true;
            }
        }
        return restored;
    }
}
