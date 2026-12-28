using System;
using System.Runtime.InteropServices;

namespace CardDesk;

public sealed class ManagedKeyboardGuard : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const uint VK_F11 = 0x7A;
    private const int VK_UP = 0x26;
    private const int VK_DOWN = 0x28;
    private const int VK_LEFT = 0x25;
    private const int VK_RIGHT = 0x27;
    private const int VK_HOME = 0x24;
    private const int VK_SPACE = 0x20;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    private const int VK_Z = 0x5A;
    private const int VK_MENU = 0x12;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private IntPtr _hook;
    private LowLevelKeyboardProc? _proc;

    public Func<IntPtr, bool>? ShouldBlockForeground { get; set; }
    public Action<int>? PageSelected { get; set; }
    public Action<int>? PageStepRequested { get; set; }

    public bool Install()
    {
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        return _hook != IntPtr.Zero;
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0
                && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                var foreground = GetForegroundWindow();
                var managed = ShouldBlockForeground?.Invoke(foreground) == true;
                GetWindowThreadProcessId(foreground, out var foregroundPid);
                var pageShortcutTarget = managed || foregroundPid == _ownProcessId;
                if (!managed && !pageShortcutTarget)
                {
                    return CallNextHookEx(_hook, nCode, wParam, lParam);
                }
                if (managed && info.vkCode == VK_F11)
                {
                    return (IntPtr)1;
                }
                var winDown = (GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 || (GetAsyncKeyState(VK_RWIN) & 0x8000) != 0;
                var altDown = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                var ctrlDown = (GetAsyncKeyState(0x11) & 0x8000) != 0;
                if (pageShortcutTarget && winDown && !altDown && !ctrlDown)
                {
                    if (info.vkCode == VK_LEFT)
                    {
                        PageStepRequested?.Invoke(-1);
                        return (IntPtr)1;
                    }
                    if (info.vkCode == VK_RIGHT)
                    {
                        PageStepRequested?.Invoke(1);
                        return (IntPtr)1;
                    }
                    if (info.vkCode >= 0x31 && info.vkCode <= 0x39)
                    {
                        PageSelected?.Invoke((int)info.vkCode - 0x31);
                        return (IntPtr)1;
                    }
                }
                if (managed && winDown && (info.vkCode == VK_UP || info.vkCode == VK_DOWN
                    || info.vkCode == VK_HOME || info.vkCode == VK_Z))
                {
                    return (IntPtr)1;
                }
                if (altDown && info.vkCode == VK_SPACE)
                {
                    return (IntPtr)1;
                }
            }
        }
        catch
        {
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        _proc = null;
    }
}
