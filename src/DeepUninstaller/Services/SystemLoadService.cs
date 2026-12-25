using System.Runtime.InteropServices;

namespace DeepUninstaller.Services;

/// <summary>Reads overall CPU and RAM use for the sidebar meters.</summary>
public static class SystemLoadService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile;
        public ulong ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    private static ulong _prevIdle, _prevTotal;

    private static ulong ToU64(FILETIME f) => ((ulong)f.dwHighDateTime << 32) | f.dwLowDateTime;

    /// <summary>CPU use since the previous call, 0-100. The first call only sets the baseline.</summary>
    public static int ReadCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        ulong i = ToU64(idle);
        ulong total = ToU64(kernel) + ToU64(user); // kernel time already includes idle time
        ulong dIdle = i - _prevIdle, dTotal = total - _prevTotal;
        _prevIdle = i; _prevTotal = total;
        if (dTotal == 0) return 0;
        return (int)Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
    }

    public static int ReadRamPercent()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? (int)m.dwMemoryLoad : 0;
    }
}
