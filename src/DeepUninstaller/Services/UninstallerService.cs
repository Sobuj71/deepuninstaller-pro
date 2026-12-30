using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using DeepUninstaller.Models;
using Microsoft.Win32;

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
                using var outParams = restoreClass.InvokeMethod("CreateRestorePoint", inParams, null);
                if (Convert.ToUInt32(outParams?["ReturnValue"] ?? 1u) != 0) return false;

                // Windows can answer "ok" and still make nothing, so look for a recent point.
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT CreationTime FROM SystemRestore"));
                return searcher.Get().Cast<ManagementObject>().Any(p =>
                    ManagementDateTimeConverter.ToDateTime(p["CreationTime"].ToString()!) > DateTime.Now.AddHours(-24));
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

        LastFailureReason = null;
        if (string.IsNullOrWhiteSpace(cmd))
        {
            LastFailureReason = "This program has no uninstaller registered in Windows.";
            return false;
        }

        try
        {
            (string exe, string args) = SplitCommandLine(cmd);
            if (exe.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
            {
                // Many MSI entries register "/I{GUID}", which opens the repair/modify screen
                // instead of removing the program. Always ask for removal.
                args = args.Replace("/I", "/X", StringComparison.OrdinalIgnoreCase);
                if (silentMode && !args.Contains("/qn", StringComparison.OrdinalIgnoreCase))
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

            // Many uninstallers (NSIS, Inno Setup) copy themselves to %TEMP%, start that copy
            // and exit at once. Wait for that copy too, so we don't report "done" too early.
            await WaitForSpawnedUninstallerAsync(app, Path.GetFileNameWithoutExtension(exe));

            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
                return !IsStillInstalled(app);

            return proc.ExitCode == 0 || proc.ExitCode == 3010;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            LastFailureReason = "The Windows admin prompt was cancelled, so the uninstaller did not start.";
            return false;
        }
        catch (Exception ex)
        {
            LastFailureReason = $"The program's uninstaller could not be started ({ex.Message}).\nCommand: {cmd}";
            return false;
        }
    }

    /// <summary>Why the last RunUninstallerAsync call did not remove the program, when known.</summary>
    public string? LastFailureReason { get; private set; }

    /// <summary>True while the program's entry still exists in the Windows uninstall list.</summary>
    public static bool IsStillInstalled(InstalledApp app)
    {
        if (app.IsUwpApp || string.IsNullOrWhiteSpace(app.RegistryKeyPath)) return false;

        try
        {
            string path = app.RegistryKeyPath;
            int slash = path.IndexOf('\\');
            if (slash < 0) return false;

            string hive = path[..slash];
            string sub = path[(slash + 1)..];
            RegistryKey? root = hive.ToUpperInvariant() switch
            {
                "HKEY_LOCAL_MACHINE" => Registry.LocalMachine,
                "HKEY_CURRENT_USER" => Registry.CurrentUser,
                _ => null
            };
            if (root is null) return false;

            using var key = root.OpenSubKey(sub);
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    private static readonly string[] HelperPrefixes =
    [
        "au_", "un_a", "un_b", "_iu", "_unins", "unins0", "uninstall", "uninst"
    ];

    private static bool IsUninstallerHelperRunning(string originalName)
    {
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    string name = p.ProcessName.ToLowerInvariant();
                    if (name == "un" ||
                        name.Equals(originalName, StringComparison.OrdinalIgnoreCase) ||
                        HelperPrefixes.Any(h => name.StartsWith(h, StringComparison.Ordinal)))
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Ignore process enumeration errors
        }
        return false;
    }

    private static async Task WaitForSpawnedUninstallerAsync(InstalledApp app, string originalExeName)
    {
        // Give a relaunched copy a moment to start.
        await Task.Delay(TimeSpan.FromSeconds(3));

        var deadline = DateTime.UtcNow.AddMinutes(60);
        int quietChecks = 0;

        while (DateTime.UtcNow < deadline)
        {
            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath) && !IsStillInstalled(app))
            {
                // Entry removed: give the uninstaller a few seconds to finish deleting files.
                await Task.Delay(TimeSpan.FromSeconds(3));
                return;
            }

            if (IsUninstallerHelperRunning(originalExeName))
            {
                quietChecks = 0;
            }
            else if (++quietChecks >= 3)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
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
        command = Environment.ExpandEnvironmentVariables(command.Trim());

        // Unquoted paths with spaces are common, e.g.
        //   C:\Program Files\3uTools9\uninst.exe
        //   C:\Program Files\App\unins000.exe /SILENT
        // Find the longest leading part that is a real file before splitting on spaces.
        if (!command.StartsWith('"'))
        {
            int exeEnd = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            while (exeEnd > 0)
            {
                string candidate = command[..(exeEnd + 4)];
                if (File.Exists(candidate))
                    return (candidate, command[(exeEnd + 4)..].Trim());
                exeEnd = command.IndexOf(".exe", exeEnd + 4, StringComparison.OrdinalIgnoreCase);
            }

            if (File.Exists(command))
                return (command, string.Empty);
        }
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
