using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CardDesk;

/// <summary>Returns idle native WPF/D3D pages to the OS without touching app state.</summary>
internal static class MemoryTrim
{
    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    public static void TrimWorkingSet()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            EmptyWorkingSet(process.Handle);
        }
        catch
        {
        }
    }
}
