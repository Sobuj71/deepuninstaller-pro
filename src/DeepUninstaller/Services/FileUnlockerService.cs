using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DeepUninstaller.Models;
using DeepUninstaller.Security;

namespace DeepUninstaller.Services;

public sealed class FileUnlockerService
{
    private const int RmRebootReasonNone = 0;
    private const int CchRmMaxAppName = 255;
    private const int CchRmMaxSvcName = 63;

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    private enum RM_APP_TYPE
    {
        RmUnknownApp = 0,
        RmMainWindow = 1,
        RmOtherWindow = 2,
        RmService = 3,
        RmExplorer = 4,
        RmConsole = 5,
        RmCritical = 1000
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchRmMaxAppName + 1)]
        public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchRmMaxSvcName + 1)]
        public string strServiceShortName;
        public RM_APP_TYPE ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(
        uint pSessionHandle,
        uint nFiles,
        string[] rgsFilenames,
        uint nApplications,
        IntPtr rgApplications,
        uint nServices,
        string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(
        uint dwSessionHandle,
        out uint pnProcInfoNeeded,
        ref uint pnProcInfo,
        [In, Out] RM_PROCESS_INFO[]? rgAffectedApps,
        ref uint lpdwRebootReasons);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    public List<LockingProcessItem> FindLockingProcesses(string filePath)
    {
        var results = new List<LockingProcessItem>();
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return results;

        string sessionKey = Guid.NewGuid().ToString();
        if (RmStartSession(out uint handle, 0, sessionKey) != 0)
            return results;

        try
        {
            string[] resources = [filePath];
            if (RmRegisterResources(handle, (uint)resources.Length, resources, 0, IntPtr.Zero, 0, null) != 0)
                return results;

            uint pnProcInfoNeeded = 0;
            uint pnProcInfo = 0;
            uint lpdwRebootReasons = RmRebootReasonNone;

            int res = RmGetList(handle, out pnProcInfoNeeded, ref pnProcInfo, null, ref lpdwRebootReasons);
            if (res == 234 && pnProcInfoNeeded > 0) // ERROR_MORE_DATA
            {
                var processInfo = new RM_PROCESS_INFO[pnProcInfoNeeded];
                pnProcInfo = pnProcInfoNeeded;

                if (RmGetList(handle, out pnProcInfoNeeded, ref pnProcInfo, processInfo, ref lpdwRebootReasons) == 0)
                {
                    for (int i = 0; i < pnProcInfo; i++)
                    {
                        int pid = processInfo[i].Process.dwProcessId;
                        string procName = processInfo[i].strAppName;
                        string exePath = "Protected / System";
                        try
                        {
                            using var p = Process.GetProcessById(pid);
                            procName = p.ProcessName;
                            exePath = p.MainModule?.FileName ?? exePath;
                        }
                        catch { }

                        results.Add(new LockingProcessItem
                        {
                            ProcessId = pid,
                            ProcessName = procName,
                            AppDescription = processInfo[i].strAppName,
                            ExecutablePath = exePath
                        });
                    }
                }
            }
        }
        finally
        {
            RmEndSession(handle);
        }

        return results;
    }

    public (bool Deleted, string Message) UnlockAndDelete(string filePath, bool deleteAfterUnlock)
    {
        if (SafetyRules.IsSystemPath(filePath))
            return (false, "This is a Windows system file. It is not unlocked or deleted.");

        var lockers = FindLockingProcesses(filePath);
        foreach (var l in lockers)
        {
            try
            {
                using var p = Process.GetProcessById(l.ProcessId);
                if (SafetyRules.IsCriticalProcess(p))
                    return (false, $"'{p.ProcessName}' is using this file. Windows needs that process, so nothing was closed or deleted.");
            }
            catch (ArgumentException) { } // already closed
        }

        foreach (var l in lockers)
        {
            try
            {
                using var proc = Process.GetProcessById(l.ProcessId);
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
            }
            catch { }
        }

        if (!deleteAfterUnlock)
            return (true, $"Terminated {lockers.Count} locking process(es). File is now unlocked.");

        try
        {
            if (File.Exists(filePath))
            {
                File.SetAttributes(filePath, FileAttributes.Normal);
                File.Delete(filePath);
                return (true, $"Unlocked ({lockers.Count} processes terminated) and deleted file immediately.");
            }
            return (false, "File no longer exists.");
        }
        catch
        {
            bool scheduled = UninstallerService.ScheduleDeleteOnReboot(filePath);
            return scheduled
                ? (true, "File is held by kernel handle — scheduled for automatic deletion on next Windows reboot.")
                : (false, "Unable to delete file.");
        }
    }
}
