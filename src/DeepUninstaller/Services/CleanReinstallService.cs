using System.Diagnostics;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class CleanReinstallService
{
    private readonly UninstallerService _uninstaller = new();
    private readonly LeftoverScannerService _leftovers = new();
    private readonly QuarantineService _quarantine = new();

    public async Task<(bool Success, string Message)> CleanReinstallAsync(InstalledApp app, Action<string>? reportStatus = null)
    {
        reportStatus?.Invoke($"Creating System Restore Point for {app.DisplayName}...");
        if (!await _uninstaller.CreateSystemRestorePointAsync($"Clean Reinstall: {app.DisplayName}"))
            return (false, "No System Restore Point could be made, so nothing was changed. Turn on System Protection, or use Uninstall instead.");

        reportStatus?.Invoke($"Uninstalling {app.DisplayName}...");
        var installFolders = await Task.Run(() => LeftoverScannerService.FindInstallFolders(app));
        bool removed = await _uninstaller.RunUninstallerAsync(app, silentMode: true);
        if (!removed)
            return (false, $"{app.DisplayName} is still installed: its uninstaller was closed, cancelled or failed. Nothing else was changed.");

        reportStatus?.Invoke($"Scanning & quarantining leftover files for {app.DisplayName}...");
        var residuals = await _leftovers.ScanLeftoversAsync(app, ScanLevel.Deep, installFolders);
        int cleaned = _quarantine.QuarantineItems(app.DisplayName, residuals);

        reportStatus?.Invoke($"Installing fresh copy of {app.DisplayName} via winget...");
        try
        {
            string safeName = app.DisplayName.Replace("\"", "");
            var psi = new ProcessStartInfo
            {
                FileName = "winget",
                Arguments = $"install --name \"{safeName}\" --silent --accept-package-agreements --accept-source-agreements",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return (false, $"Uninstalled ({cleaned} leftovers quarantined), but winget could not start.");

            await proc.WaitForExitAsync();
            return proc.ExitCode == 0
                ? (true, $"Clean Reinstall complete! Quarantined {cleaned} leftovers and installed fresh copy of {app.DisplayName}.")
                : (false, $"Uninstalled & quarantined {cleaned} leftovers, but winget could not auto-match '{app.DisplayName}' (Exit {proc.ExitCode}).");
        }
        catch (Exception ex)
        {
            return (false, $"Uninstalled & quarantined {cleaned} leftovers. Winget error: {ex.Message}");
        }
    }
}
