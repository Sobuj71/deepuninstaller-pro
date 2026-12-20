using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class UninstallerService
{
    private const int MovefileDelayUntilReboot = 0x4;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool MoveFileEx(string lpExistingFileName, string? lpNewFileName, int dwFlags);

    public async Task<bool> CreateSystemRestorePointAsync(string description)
    {
        return await Task.Run(() =>
        {
            try
            {
                var scope = new ManagementScope(@"\\localhost\root\default");
                scope.Connect();
                using var restoreClass = new ManagementClass(scope, new ManagementPath("SystemRestore"), new ObjectGetOptions());
                using var inParams = restoreClass.GetMethodParameters("CreateRestorePoint");
                inParams["Description"] = description;
                inParams["RestorePointType"] = 10;
                inParams["EventType"] = 100;
                restoreClass.InvokeMethod("CreateRestorePoint", inParams, null);
                return true;
            }
            catch
            {
                return false;
            }
        });
    }

    public async Task<bool> RunUninstallerAsync(InstalledApp app, bool silentMode)
    {
        if (app.IsUwpApp && !string.IsNullOrWhiteSpace(app.PackageFullName))
        {
            return await RunPowerShellAsync($"Remove-AppxPackage -Package '{app.PackageFullName.Replace("'", "''")}'");
        }

        string cmd = silentMode && !string.IsNullOrWhiteSpace(app.QuietUninstallString)
            ? app.QuietUninstallString
            : app.UninstallString;

        if (string.IsNullOrWhiteSpace(cmd)) return false;

        try
        {
            (string exe, string args) = SplitCommandLine(cmd);
            if (silentMode && exe.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
            {
                args = args.Replace("/I", "/X", StringComparison.OrdinalIgnoreCase);
                if (!args.Contains("/qn", StringComparison.OrdinalIgnoreCase))
                    args += " /qn /norestart";
            }
            else if (silentMode && string.IsNullOrWhiteSpace(app.QuietUninstallString))
            {
                if (!args.Contains("/S", StringComparison.OrdinalIgnoreCase) &&
                    !args.Contains("/SILENT", StringComparison.OrdinalIgnoreCase))
                {
                    args = $"{args} /S /VERYSILENT /NORESTART".Trim();
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = true,
                Verb = "runas"
            };

            using var proc = Process.Start(psi);
            if (proc is null) return false;

            await proc.WaitForExitAsync();
            return proc.ExitCode == 0 || proc.ExitCode == 3010;
        }
        catch
        {
            return false;
        }
    }

    public static bool ScheduleDeleteOnReboot(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return false;
        return MoveFileEx(path, null, MovefileDelayUntilReboot);
    }

    private static async Task<bool> RunPowerShellAsync(string script)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync();
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static (string Exe, string Args) SplitCommandLine(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int closing = command.IndexOf('"', 1);
            if (closing > 1)
            {
                string exe = command[1..closing];
                string args = command[(closing + 1)..].Trim();
                return (exe, args);
            }
        }

        int space = command.IndexOf(' ');
        if (space < 0) return (command, string.Empty);
        return (command[..space], command[(space + 1)..].Trim());
    }
}
