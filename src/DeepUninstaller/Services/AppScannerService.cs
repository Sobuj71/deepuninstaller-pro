using System.Diagnostics;
using System.Globalization;
using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class AppScannerService
{
    public List<InstalledApp> ScanDesktopApps()
    {
        var results = new List<InstalledApp>();

        ReadUninstallHive(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", results);
        ReadUninstallHive(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", results);
        ReadUninstallHive(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", results);

        return results
            .GroupBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.SizeMB).First())
            .OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadUninstallHive(RegistryKey root, string subPath, List<InstalledApp> sink)
    {
        try
        {
            using var key = root.OpenSubKey(subPath);
            if (key is null) return;

            foreach (string subKeyName in key.GetSubKeyNames())
            {
                try
                {
                    using var appKey = key.OpenSubKey(subKeyName);
                    if (appKey is null) continue;

                    string? displayName = appKey.GetValue("DisplayName") as string;
                    string? uninstallString = appKey.GetValue("UninstallString") as string;
                    object? sysComp = appKey.GetValue("SystemComponent");
                    string? parentKey = appKey.GetValue("ParentKeyName") as string;

                    if (string.IsNullOrWhiteSpace(displayName) ||
                        string.IsNullOrWhiteSpace(uninstallString) ||
                        !string.IsNullOrWhiteSpace(parentKey) ||
                        (sysComp is int sc && sc == 1))
                    {
                        continue;
                    }

                    double sizeMb = 0;
                    if (appKey.GetValue("EstimatedSize") is int kb && kb > 0)
                    {
                        sizeMb = Math.Round(kb / 1024.0, 2);
                    }

                    string rawDate = appKey.GetValue("InstallDate") as string ?? string.Empty;
                    string formattedDate = FormatRegistryDate(rawDate);
                    string risk = sizeMb >= 1000 ? "High" : sizeMb >= 250 ? "Medium" : "Low";
                    string hint = risk switch
                    {
                        "High" => "Registry keys, AppData & residual cache",
                        "Medium" => "Cache, AppData & config entries",
                        _ => "Config files & local cache"
                    };

                    sink.Add(new InstalledApp
                    {
                        DisplayName = displayName.Trim(),
                        Publisher = (appKey.GetValue("Publisher") as string)?.Trim() ?? "Unknown",
                        DisplayVersion = (appKey.GetValue("DisplayVersion") as string)?.Trim() ?? "-",
                        InstallDate = formattedDate,
                        InstallLocation = (appKey.GetValue("InstallLocation") as string)?.Trim() ?? string.Empty,
                        UninstallString = uninstallString.Trim(),
                        QuietUninstallString = (appKey.GetValue("QuietUninstallString") as string)?.Trim() ?? string.Empty,
                        RegistryKeyPath = $@"{root.Name}\{subPath}\{subKeyName}",
                        SizeMB = sizeMb,
                        EstimatedLeftoverRisk = risk,
                        LeftoverHint = hint,
                        DisplayIcon = (appKey.GetValue("DisplayIcon") as string)?.Trim() ?? string.Empty
                    });
                }
                catch
                {
                    // Skip unreadable subkeys
                }
            }
        }
        catch
        {
            // Ignore hive permission errors
        }
    }

    public async Task<List<InstalledApp>> ScanUwpAppsAsync()
    {
        var list = new List<InstalledApp>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage | Where-Object {$_.IsFramework -eq $false -and $_.NonRemovable -eq $false} | Select-Object Name, Publisher, Version, PackageFullName | ConvertTo-Csv -NoTypeInformation\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return list;

            string output = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines.Skip(1))
            {
                var cols = ParseCsvLine(line);
                if (cols.Count < 4) continue;

                list.Add(new InstalledApp
                {
                    DisplayName = cols[0],
                    Publisher = cols[1].StartsWith("CN=", StringComparison.OrdinalIgnoreCase)
                        ? cols[1].Split(',')[0].Replace("CN=", "")
                        : cols[1],
                    DisplayVersion = cols[2],
                    PackageFullName = cols[3],
                    IsUwpApp = true,
                    EstimatedLeftoverRisk = "Low",
                    LeftoverHint = "Appx package & local state"
                });
            }
        }
        catch
        {
            // PowerShell restricted
        }

        return list.OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string FormatRegistryDate(string yyyymmdd)
    {
        if (yyyymmdd.Length == 8 &&
            DateTime.TryParseExact(yyyymmdd, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return dt.ToString("MM/dd/yyyy");
        }
        return "-";
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var current = new System.Text.StringBuilder();

        foreach (char c in line)
        {
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (c == ',' && !inQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        result.Add(current.ToString());
        return result;
    }
}
