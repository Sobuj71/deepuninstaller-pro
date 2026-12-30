using System.Diagnostics;
using System.Runtime.InteropServices;
using DeepUninstaller.Security;

namespace DeepUninstaller.Services;

/// <summary>
/// Asks Windows to take back memory that running programs are not using right now.
/// Nothing is closed or ended. Programs read their memory back when they need it,
/// so the gain is temporary.
/// </summary>
public static class RamBoostService
{
    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr process);

    public static async Task<(int Before, int After, int Programs)> TrimAsync()
    {
        int before = SystemLoadService.ReadRamPercent();
        int programs = await Task.Run(() =>
        {
            int done = 0;
            foreach (var process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (SafetyRules.IsCriticalProcess(process)) continue;
                        if (EmptyWorkingSet(process.Handle)) done++;
                    }
                    catch { } // protected or already gone: leave it
                }
            }
            return done;
        });
        await Task.Delay(1500);
        return (before, SystemLoadService.ReadRamPercent(), programs);
    }
}
