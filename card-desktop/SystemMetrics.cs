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

public sealed class CpuSampler : IDisposable
{
    private const string ProcessorUtilityCounter = @"\Processor Information(_Total)\% Processor Utility";
    private const uint PdhFmtDouble = 0x00000200;

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct PdhFmtCounterValue
    {
        [FieldOffset(0)]
        public uint Status;

        [FieldOffset(8)]
        public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterName, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint formatType, out uint counterType, out PdhFmtCounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private bool _hasPrevious;
    private ulong _previousIdle;
    private ulong _previousKernel;
    private ulong _previousUser;
    private IntPtr _pdhQuery;
    private IntPtr _pdhCounter;
    private bool _pdhInitialized;
    private bool _pdhUnavailable;

    /// <summary>
    /// Matches Task Manager on Windows 8+: task-manager utilization is
    /// "% Processor Utility" (time busy relative to current processor
    /// performance), not raw idle-time percentage. On this AMD laptop the CPU
    /// often scales to ~15% of nominal frequency; raw GetSystemTimes can read
    /// 50% while Task Manager reads ~5%.
    /// </summary>
    public int? Sample()
    {
        int? fallback = ReadSystemTimesFallback();
        var utility = ReadProcessorUtility();
        if (utility.HasValue)
        {
            return utility;
        }
        return fallback;
    }

    private int? ReadSystemTimesFallback()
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

    private int? ReadProcessorUtility()
    {
        if (_pdhUnavailable)
        {
            return null;
        }
        if (!_pdhInitialized)
        {
            _pdhInitialized = true;
            if (PdhOpenQueryW(null, IntPtr.Zero, out var query) != 0)
            {
                _pdhUnavailable = true;
                return null;
            }
            _pdhQuery = query;
            if (PdhAddEnglishCounterW(_pdhQuery, ProcessorUtilityCounter, IntPtr.Zero, out var counter) != 0)
            {
                ClosePdhQuery();
                _pdhUnavailable = true;
                return null;
            }
            _pdhCounter = counter;
            if (PdhCollectQueryData(_pdhQuery) != 0)
            {
                ClosePdhQuery();
                _pdhUnavailable = true;
            }
            // First collect primes the rate counter; value becomes valid on the
            // next call one second later.
            return null;
        }
        if (PdhCollectQueryData(_pdhQuery) != 0)
        {
            ClosePdhQuery();
            _pdhUnavailable = true;
            return null;
        }
        if (PdhGetFormattedCounterValue(_pdhCounter, PdhFmtDouble, out _, out var value) != 0
            || value.Status != 0
            || double.IsNaN(value.DoubleValue)
            || double.IsInfinity(value.DoubleValue))
        {
            return null;
        }
        return (int)Math.Round(Math.Clamp(value.DoubleValue, 0.0, 100.0));
    }

    private void ClosePdhQuery()
    {
        if (_pdhQuery != IntPtr.Zero)
        {
            PdhCloseQuery(_pdhQuery);
            _pdhQuery = IntPtr.Zero;
        }
        _pdhCounter = IntPtr.Zero;
    }

    public void Dispose()
    {
        ClosePdhQuery();
    }
}
