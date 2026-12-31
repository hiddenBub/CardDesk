using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace CardDesk;

public static class SystemMetrics
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct FILETIME
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    public static int MemoryUsagePercent()
    {
        var status = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref status) ? (int)status.MemoryLoad : 0;
    }

    public static bool NetworkOnline()
    {
        try
        {
            return NetworkInterface.GetIsNetworkAvailable();
        }
        catch
        {
            return false;
        }
    }

    public static string BatteryText(out int percent, out bool online)
    {
        percent = -1;
        online = true;
        try
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            online = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            var raw = power.BatteryLifePercent;
            if (float.IsNaN(raw) || raw < 0f || raw > 1.01f)
            {
                return Loc.T("外接电源");
            }
            percent = (int)Math.Round(raw * 100f);
            var charging = (power.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.Charging) != 0;
            if (online || charging)
            {
                return Loc.F("{0}% · 供电", percent);
            }
            return Loc.F("{0}% · 电池", percent);
        }
        catch
        {
            return "—";
        }
    }

    internal static ulong ToUInt64(FILETIME value)
    {
        return ((ulong)value.HighDateTime << 32) | value.LowDateTime;
    }

    internal static bool TryReadCpu(out ulong idle, out ulong kernel, out ulong user)
    {
        if (!GetSystemTimes(out var idleTime, out var kernelTime, out var userTime))
        {
            idle = kernel = user = 0;
            return false;
        }
        idle = ToUInt64(idleTime);
        kernel = ToUInt64(kernelTime);
        user = ToUInt64(userTime);
        return true;
    }
}

public sealed class CpuSampler
{
    private bool _hasPrevious;
    private ulong _previousIdle;
    private ulong _previousKernel;
    private ulong _previousUser;

    public int? Sample()
    {
        if (!SystemMetrics.TryReadCpu(out var idle, out var kernel, out var user))
        {
            return null;
        }
        int? usage = null;
        if (_hasPrevious)
        {
            var total = (kernel - _previousKernel) + (user - _previousUser);
            var idleDelta = idle - _previousIdle;
            if (total > 0)
            {
                usage = (int)Math.Round(Math.Clamp((total - idleDelta) * 100.0 / total, 0, 100));
            }
        }
        _previousIdle = idle;
        _previousKernel = kernel;
        _previousUser = user;
        _hasPrevious = true;
        return usage;
    }
}
