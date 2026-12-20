using System.Diagnostics;
using System.IO;
using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class ServicesTasksService
{
    public async Task<List<ServiceTaskItem>> ScanServicesAndTasksAsync()
    {
        return await Task.Run(() =>
        {
            var list = new List<ServiceTaskItem>();
            ScanServices(list);
            ScanScheduledTasks(list);
            return list
                .OrderByDescending(x => x.IsOrphaned)
                .ThenBy(x => x.Kind)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        });
    }

    private static void ScanServices(List<ServiceTaskItem> sink)
    {
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            if (root is null) return;

            foreach (string svcName in root.GetSubKeyNames())
            {
                try
                {
                    using var svcKey = root.OpenSubKey(svcName);
                    if (svcKey is null) continue;

                    string? imagePath = svcKey.GetValue("ImagePath") as string;
                    if (string.IsNullOrWhiteSpace(imagePath)) continue;

                    // Skip core Windows svchost/driver entries to prevent accidental OS damage
                    if (imagePath.Contains("svchost.exe", StringComparison.OrdinalIgnoreCase) ||
                        imagePath.Contains(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase) ||
                        imagePath.Contains(@"C:\Windows\System32", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string exePath = ExtractExecutablePath(imagePath);
                    bool missing = !string.IsNullOrWhiteSpace(exePath) && !File.Exists(exePath);

                    sink.Add(new ServiceTaskItem
                    {
                        Kind = "Service",
                        Name = svcName,
                        TargetCommand = imagePath,
                        Status = missing ? "Orphaned (Binary Missing)" : "Active Third-Party",
                        IsOrphaned = missing,
                        IsSelected = missing
                    });
                }
                catch { }
            }
        }
        catch { }
    }

    private static void ScanScheduledTasks(List<ServiceTaskItem> sink)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = "/query /fo CSV /v /nh",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return;

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(10000);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var cols = SplitCsv(line);
                if (cols.Count < 9) continue;

                string taskName = cols[1];
                string status = cols[3];
                string taskToRun = cols[8];

                if (taskName.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) || !seen.Add(taskName))
                    continue;

                string exePath = ExtractExecutablePath(taskToRun);
                bool missing = !string.IsNullOrWhiteSpace(exePath) &&
                               exePath.Contains(@":\") &&
                               !File.Exists(exePath);

                sink.Add(new ServiceTaskItem
                {
                    Kind = "Scheduled Task",
                    Name = taskName,
                    TargetCommand = taskToRun,
                    Status = missing ? "Orphaned (Missing Target)" : status,
                    IsOrphaned = missing,
                    IsSelected = missing
                });
            }
        }
        catch { }
    }

    public async Task<int> RemoveSelectedAsync(IEnumerable<ServiceTaskItem> items)
    {
        int removed = 0;
        foreach (var item in items.Where(i => i.IsSelected))
        {
            try
            {
                if (item.Kind == "Service")
                {
                    await RunCmdAsync("sc.exe", $"stop \"{item.Name}\"");
                    if (await RunCmdAsync("sc.exe", $"delete \"{item.Name}\""))
                        removed++;
                }
                else
                {
                    if (await RunCmdAsync("schtasks.exe", $"/delete /tn \"{item.Name}\" /f"))
                        removed++;
                }
            }
            catch { }
        }
        return removed;
    }

    private static async Task<bool> RunCmdAsync(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true };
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

    private static string ExtractExecutablePath(string raw)
    {
        string expanded = Environment.ExpandEnvironmentVariables(raw.Trim());
        if (expanded.StartsWith('"'))
        {
            int end = expanded.IndexOf('"', 1);
            return end > 1 ? expanded[1..end] : expanded.Trim('"');
        }
        int exeIdx = expanded.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0) return expanded[..(exeIdx + 4)];
        int space = expanded.IndexOf(' ');
        return space > 0 ? expanded[..space] : expanded;
    }

    private static List<string> SplitCsv(string line)
    {
        var cols = new List<string>();
        bool inQuotes = false;
        var sb = new System.Text.StringBuilder();
        foreach (char c in line)
        {
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (c == ',' && !inQuotes) { cols.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(c);
        }
        cols.Add(sb.ToString());
        return cols;
    }
}
