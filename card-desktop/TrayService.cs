using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;

namespace CardDesk;

public sealed class TrayItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public IconKind Icon { get; set; } = IconKind.App;
    public Color Accent { get; set; } = Color.FromRgb(159, 179, 200);
    public bool Promoted { get; set; }
    public bool Pinned { get; set; }
    public int Order { get; set; }
}

public sealed class TrayService
{
    private const uint TB_GETBUTTON = 0x0417;
    private const uint TB_BUTTONCOUNT = 0x0418;
    private const uint TB_GETBUTTONTEXT = 0x042D;
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? windowName);
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);
    [DllImport("kernel32.dll")]
    private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, int size, uint allocationType, uint protect);
    [DllImport("kernel32.dll")]
    private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, int size, uint freeType);
    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr source, byte[] destination, int size, out IntPtr read);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int MultiByteToWideChar(uint codePage, uint flags, byte[] source, int sourceLength, StringBuilder destination, int destinationCapacity);

    [StructLayout(LayoutKind.Sequential)]
    private struct TBBUTTON
    {
        public int iBitmap;
        public int idCommand;
        public byte fsState;
        public byte fsStyle;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public byte[] bReserved;
        public IntPtr dwData;
        public IntPtr iString;
    }

    public List<TrayItem> Scan()
    {
        var items = new List<TrayItem>();
        var shell = FindWindow("Shell_TrayWnd", null);
        if (shell == IntPtr.Zero)
        {
            return items;
        }
        var trayNotify = FindWindowEx(shell, IntPtr.Zero, "TrayNotifyWnd", null);
        var sysPager = trayNotify != IntPtr.Zero ? FindWindowEx(trayNotify, IntPtr.Zero, "SysPager", null) : IntPtr.Zero;
        var promoted = sysPager != IntPtr.Zero
            ? FindWindowEx(sysPager, IntPtr.Zero, "ToolbarWindow32", "User Promoted Notification Area")
            : IntPtr.Zero;
        if (promoted == IntPtr.Zero && sysPager != IntPtr.Zero)
        {
            promoted = FindWindowEx(sysPager, IntPtr.Zero, "ToolbarWindow32", null);
        }
        if (promoted != IntPtr.Zero)
        {
            ReadToolbar(promoted, promoted: true, items);
        }

        var overflowWindow = FindWindow("NotifyIconOverflowWindow", null);
        if (overflowWindow != IntPtr.Zero)
        {
            var overflow = FindWindowEx(overflowWindow, IntPtr.Zero, "ToolbarWindow32", "Overflow Notification Area");
            if (overflow == IntPtr.Zero)
            {
                overflow = FindWindowEx(overflowWindow, IntPtr.Zero, "ToolbarWindow32", null);
            }
            if (overflow != IntPtr.Zero)
            {
                ReadToolbar(overflow, promoted: false, items);
            }
        }
        return items;
    }

    private static void ReadToolbar(IntPtr toolbar, bool promoted, List<TrayItem> items)
    {
        var count = SendMessage(toolbar, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
        if (count <= 0)
        {
            return;
        }
        GetWindowThreadProcessId(toolbar, out var processId);
        var process = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_QUERY_INFORMATION, false, processId);
        if (process == IntPtr.Zero)
        {
            return;
        }
        var remote = VirtualAllocEx(process, IntPtr.Zero, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (remote == IntPtr.Zero)
        {
            CloseHandle(process);
            return;
        }
        try
        {
            var buttonSize = Marshal.SizeOf<TBBUTTON>();
            for (var i = 0; i < count; i++)
            {
                SendMessage(toolbar, TB_GETBUTTON, new IntPtr(i), remote);
                var buffer = new byte[buttonSize];
                if (!ReadProcessMemory(process, remote, buffer, buttonSize, out _))
                {
                    continue;
                }
                var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                TBBUTTON button;
                try
                {
                    button = Marshal.PtrToStructure<TBBUTTON>(handle.AddrOfPinnedObject());
                }
                finally
                {
                    handle.Free();
                }
                var textLength = SendMessage(toolbar, TB_GETBUTTONTEXT, new IntPtr(button.idCommand), remote).ToInt32();
                if (textLength <= 0)
                {
                    continue;
                }
                var bytes = new byte[Math.Min(2048, textLength + 2)];
                if (!ReadProcessMemory(process, remote, bytes, bytes.Length, out _))
                {
                    continue;
                }
                var builder = new StringBuilder(1024);
                var chars = MultiByteToWideChar(0, 0, bytes, bytes.Length, builder, builder.Capacity);
                if (chars <= 0)
                {
                    continue;
                }
                var text = builder.ToString();
                var zero = text.IndexOf('\0');
                if (zero >= 0)
                {
                    text = text.Substring(0, zero);
                }
                text = text.Trim();
                if (text.Length == 0)
                {
                    continue;
                }
                var item = Describe(text, promoted, items.Count);
                // Shell toolbars can retain repeated/ghost buttons (for example
                // many stale CardDesk icons). Merge them by stable identity so
                // the overflow list, signatures and logs stay bounded.
                var existing = items.FirstOrDefault(candidate => candidate.Id == item.Id);
                if (existing is not null)
                {
                    if (promoted && !existing.Promoted)
                    {
                        existing.Promoted = true;
                        existing.Order = item.Order;
                        existing.Detail = item.Detail;
                    }
                    continue;
                }
                items.Add(item);
            }
        }
        finally
        {
            VirtualFreeEx(process, remote, 0, MEM_RELEASE);
            CloseHandle(process);
        }
    }

    private static TrayItem Describe(string text, bool promoted, int order)
    {
        var lines = text.Replace("\r", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();
        var firstLine = lines.FirstOrDefault() ?? "系统托盘项";
        var detail = string.Join(" · ", lines);
        var item = new TrayItem
        {
            Promoted = promoted,
            Order = order,
            Detail = detail,
            Title = firstLine,
            Icon = IconKind.App,
            Accent = Color.FromRgb(159, 179, 200),
        };

        if (text.Contains("OneDrive", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "onedrive";
            item.Title = "OneDrive";
            item.Icon = IconKind.Folder;
            item.Accent = Color.FromRgb(77, 163, 255);
        }
        else if (text.Contains("updates", StringComparison.OrdinalIgnoreCase) || text.Contains("更新", StringComparison.Ordinal))
        {
            item.Id = "updates";
            item.Title = "Windows 更新";
            item.Icon = IconKind.Update;
            item.Accent = Color.FromRgb(77, 163, 255);
        }
        else if (text.Contains("charged", StringComparison.OrdinalIgnoreCase) || text.Contains("battery", StringComparison.OrdinalIgnoreCase) || text.Contains("电池", StringComparison.Ordinal))
        {
            item.Id = "battery";
            item.Title = "电池";
            item.Icon = IconKind.Battery;
            item.Accent = Color.FromRgb(74, 222, 128);
        }
        else if (text.Contains("Internet", StringComparison.OrdinalIgnoreCase) || text.Contains("网络", StringComparison.Ordinal) || text.Contains("SnowStorm", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "network";
            item.Title = "网络";
            item.Icon = IconKind.Network;
            item.Accent = Color.FromRgb(77, 163, 255);
        }
        else if (text.Contains("扬声器", StringComparison.Ordinal) || text.Contains("Volume", StringComparison.OrdinalIgnoreCase) || text.Contains("Speaker", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "volume";
            item.Title = "音量";
            item.Icon = IconKind.Volume;
            item.Accent = Color.FromRgb(255, 180, 84);
        }
        else if (text.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "nvidia";
            item.Title = "NVIDIA 设置";
            item.Icon = IconKind.App;
            item.Accent = Color.FromRgb(118, 185, 0);
        }
        else if (text.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) || text.Contains("蓝牙", StringComparison.Ordinal))
        {
            item.Id = "bluetooth";
            item.Title = "蓝牙";
            item.Icon = IconKind.Bluetooth;
            item.Accent = Color.FromRgb(77, 163, 255);
        }
        else if (text.Contains("Windows Security", StringComparison.OrdinalIgnoreCase) || text.Contains("Windows 安全", StringComparison.Ordinal))
        {
            item.Id = "security";
            item.Title = "Windows 安全";
            item.Icon = IconKind.Shield;
            item.Accent = Color.FromRgb(77, 163, 255);
        }
        else if (text.Contains("Defender", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "defender";
            item.Title = "Microsoft Defender";
            item.Icon = IconKind.Shield;
            item.Accent = Color.FromRgb(94, 234, 212);
        }
        else if (text.Contains("Everything", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "everything";
            item.Title = "Everything";
            item.Icon = IconKind.Search;
            item.Accent = Color.FromRgb(255, 200, 87);
        }
        else if (text.Contains("Clash Verge", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "clash";
            item.Title = "Clash Verge";
            item.Icon = IconKind.Shield;
            item.Accent = Color.FromRgb(71, 215, 160);
        }
        else if (text.Contains("DeepSeek Harness", StringComparison.OrdinalIgnoreCase))
        {
            item.Id = "dsh";
            item.Title = "DeepSeek Harness";
            item.Icon = IconKind.Chat;
            item.Accent = Color.FromRgb(255, 138, 61);
        }
        else if (text.Contains("CardDesk", StringComparison.OrdinalIgnoreCase) || text.Contains("车机桌面", StringComparison.Ordinal))
        {
            item.Id = "carddesk";
            item.Title = "车机桌面";
            item.Icon = IconKind.Grid;
            item.Accent = Color.FromRgb(255, 138, 61);
        }
        else
        {
            item.Id = "tray-" + StableHash(firstLine).ToString("x8");
            item.Title = firstLine;
        }
        return item;
    }

    private static uint StableHash(string value)
    {
        var hash = 2166136261u;
        foreach (var ch in value)
        {
            hash ^= ch;
            hash *= 16777619u;
        }
        return hash;
    }
}
