using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class JunkCleanerService
{
    public async Task<List<JunkCategory>> ScanJunkAsync()
    {
        return await Task.Run(() =>
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var categories = new List<JunkCategory>
            {
                new() { Name = "User Temporary Files", Description = "Temporary app caches and leftover setup files", TargetPath = Path.GetTempPath(), SafetyLevel = "High Safety", KeepNewerThan = TimeSpan.FromHours(24) },
                new() { Name = "Windows Temporary Files", Description = "OS temp files and diagnostic logs", TargetPath = @"C:\Windows\Temp", SafetyLevel = "High Safety", KeepNewerThan = TimeSpan.FromHours(24) },
                new() { Name = "Windows Update Cache", Description = "Downloaded update installation packages", TargetPath = @"C:\Windows\SoftwareDistribution\Download", SafetyLevel = "Review first", IsSelected = false },
                new() { Name = "Chrome Browser Cache", Description = "Cached images, scripts, and media files", TargetPath = Path.Combine(localApp, @"Google\Chrome\User Data\Default\Cache\Cache_Data"), SafetyLevel = "Safe to Remove" },
                new() { Name = "Edge Browser Cache", Description = "Microsoft Edge temporary web cache", TargetPath = Path.Combine(localApp, @"Microsoft\Edge\User Data\Default\Cache\Cache_Data"), SafetyLevel = "Safe to Remove" },
                new() { Name = "Crash Dumps & Error Reports", Description = "Windows Error Reporting crash dumps", TargetPath = Path.Combine(localApp, @"CrashDumps"), SafetyLevel = "Safe" }
            };

            foreach (var cat in categories)
            {
                if (!Directory.Exists(cat.TargetPath)) continue;
                try
                {
                    int count = 0;
                    long bytes = 0;
                    foreach (var file in JunkFiles(cat))
                    {
                        try { bytes += file.Length; count++; } catch { }
                    }
                    cat.ItemCount = count;
                    cat.SizeBytes = bytes;
                }
                catch { }
            }

            return categories;
        });
    }

    public async Task<(int DeletedFiles, long FreedBytes)> CleanSelectedAsync(IEnumerable<JunkCategory> categories)
    {
        return await Task.Run(() =>
        {
            int deleted = 0;
            long freed = 0;
            foreach (var cat in categories.Where(c => c.IsSelected && Directory.Exists(c.TargetPath)))
            {
                try
                {
                    foreach (var file in JunkFiles(cat))
                    {
                        try
                        {
                            long len = file.Length;
                            file.Delete();
                            deleted++;
                            freed += len;
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return (deleted, freed);
        });
    }

    // Links and junctions are never followed, and the app's own unpacked libraries are kept.
    private static IEnumerable<FileInfo> JunkFiles(JunkCategory category)
    {
        string root = category.TargetPath;
        // Fresh temp files can belong to a running installer or open work.
        DateTime cutoff = DateTime.UtcNow - category.KeepNewerThan;
        string ownFiles = Path.Combine(Path.GetFullPath(root), ".net") + Path.DirectorySeparatorChar;
        return SafeWalk.Files(root).Where(f => !f.FullName.StartsWith(ownFiles, StringComparison.OrdinalIgnoreCase)
            && (category.KeepNewerThan == TimeSpan.Zero || (f.LastWriteTimeUtc <= cutoff && f.CreationTimeUtc <= cutoff)));
    }
}

public sealed class StartupManagerService
{
    public List<StartupItem> GetStartupItems()
    {
        var items = new List<StartupItem>();
        ReadRunKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU", items);
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM", items);
        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void ReadRunKey(RegistryKey root, string subKey, string label, List<StartupItem> sink)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            if (key is null) return;
            foreach (string name in key.GetValueNames())
            {
                string cmd = key.GetValue(name)?.ToString() ?? string.Empty;
                sink.Add(new StartupItem
                {
                    Name = name,
                    Command = cmd,
                    Location = $@"{label}\{subKey}",
                    RegistryRoot = label,
                    SubKey = subKey,
                    IsEnabled = true
                });
            }
        }
        catch { }
    }

    public bool RemoveStartupItem(StartupItem item)
    {
        try
        {
            var root = item.RegistryRoot == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;
            string hive = item.RegistryRoot == "HKLM" ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
            if (new QuarantineService().BackupRegistryKeyBeforeUninstall("Startup: " + item.Name, $@"{hive}\{item.SubKey}") is null)
                return false;
            using var key = root.OpenSubKey(item.SubKey, writable: true);
            key?.DeleteValue(item.Name, false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

public sealed class DebloaterService
{
    private static readonly (string Name, string Pattern, string Category)[] KnownBloatware =
    [
        ("Microsoft News", "Microsoft.BingNews", "News & Feeds"),
        ("Microsoft Weather", "Microsoft.BingWeather", "Widgets"),
        ("Xbox Gaming Overlay", "Microsoft.XboxGamingOverlay", "Gaming"),
        ("Microsoft Solitaire", "Microsoft.MicrosoftSolitaireCollection", "Pre-installed Games"),
        ("Clipchamp Video Editor", "Clipchamp.Clipchamp", "Bundled Media"),
        ("Microsoft Teams (Personal)", "MicrosoftTeams", "Communication"),
        ("Cortana Legacy", "Microsoft.549981C3F5F10", "Assistant"),
        ("Mixed Reality Portal", "Microsoft.MixedReality.Portal", "Legacy Feature"),
        ("Feedback Hub", "Microsoft.WindowsFeedbackHub", "Telemetry")
    ];

    public List<BloatwareItem> GetDefaultBloatwareCatalog()
    {
        return KnownBloatware.Select(b => new BloatwareItem
        {
            DisplayName = b.Name,
            PackageName = b.Pattern,
            Category = b.Category,
            Impact = "Safe to Remove"
        }).ToList();
    }

    public async Task<int> RemoveSelectedBloatwareAsync(IEnumerable<BloatwareItem> items)
    {
        int removed = 0;
        foreach (var item in items.Where(i => i.IsSelected))
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage *{item.PackageName}* | Remove-AppxPackage -ErrorAction SilentlyContinue\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc is not null)
                {
                    await proc.WaitForExitAsync();
                    if (proc.ExitCode == 0) removed++;
                }
            }
            catch { }
        }
        return removed;
    }
}

public sealed class WingetUpdaterService
{
    public async Task<List<WingetUpdateItem>> CheckUpdatesAsync()
    {
        var updates = new List<WingetUpdateItem>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "winget",
                Arguments = "upgrade --accept-source-agreements",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return updates;

            string output = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();

            bool parsingRows = false;
            foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (rawLine.StartsWith("---")) { parsingRows = true; continue; }
                if (!parsingRows || rawLine.Contains("upgrades available", StringComparison.OrdinalIgnoreCase)) continue;

                var parts = Regex.Split(rawLine.Trim(), @"\s{2,}");
                if (parts.Length >= 4)
                {
                    updates.Add(new WingetUpdateItem
                    {
                        Name = parts[0],
                        PackageId = parts[1],
                        CurrentVersion = parts[2],
                        AvailableVersion = parts[3]
                    });
                }
            }
        }
        catch { }

        return updates;
    }

    public async Task<bool> UpgradePackageAsync(string packageId)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "winget",
                Arguments = $"upgrade --id \"{packageId}\" --silent --accept-package-agreements --accept-source-agreements",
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
}

public sealed class BrowserExtensionService
{
    public List<BrowserExtensionItem> ScanExtensions()
    {
        var items = new List<BrowserExtensionItem>();
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        ScanChromiumExtensions("Google Chrome", Path.Combine(localApp, @"Google\Chrome\User Data\Default\Extensions"), items);
        ScanChromiumExtensions("Microsoft Edge", Path.Combine(localApp, @"Microsoft\Edge\User Data\Default\Extensions"), items);

        return items;
    }

    private static void ScanChromiumExtensions(string browser, string extRoot, List<BrowserExtensionItem> sink)
    {
        if (!Directory.Exists(extRoot)) return;
        foreach (string extDir in Directory.GetDirectories(extRoot))
        {
            string extId = Path.GetFileName(extDir);
            string? versionDir = Directory.GetDirectories(extDir).FirstOrDefault();
            if (versionDir is null) continue;

            string manifestPath = Path.Combine(versionDir, "manifest.json");
            string name = extId;
            string version = Path.GetFileName(versionDir);

            if (File.Exists(manifestPath))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                    if (doc.RootElement.TryGetProperty("name", out var nameEl))
                    {
                        string? raw = nameEl.GetString();
                        if (!string.IsNullOrWhiteSpace(raw) && !raw.StartsWith("__MSG_"))
                            name = raw;
                    }
                    if (doc.RootElement.TryGetProperty("version", out var verEl))
                        version = verEl.GetString() ?? version;
                }
                catch { }
            }

            sink.Add(new BrowserExtensionItem
            {
                Browser = browser,
                Name = name,
                ExtensionId = extId,
                Version = version,
                FolderPath = extDir,
                RiskAssessment = name == extId ? "Unverified / Inspect" : "Verified"
            });
        }
    }
}

public sealed class StorageMapService
{
    public List<StorageNode> BuildTopConsumers(IEnumerable<InstalledApp> apps)
    {
        var top = apps
            .Where(a => a.SizeMB > 0)
            .OrderByDescending(a => a.SizeMB)
            .Take(15)
            .Select(a => new StorageNode
            {
                Name = a.DisplayName,
                Path = string.IsNullOrWhiteSpace(a.InstallLocation) ? a.Publisher : a.InstallLocation,
                SizeMB = a.SizeMB
            })
            .ToList();

        double total = top.Sum(x => x.SizeMB);
        if (total > 0)
        {
            foreach (var node in top)
                node.Percentage = Math.Round((node.SizeMB / total) * 100.0, 1);
        }
        return top;
    }
}

public sealed class InstallMonitorService : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = new();
    public event Action<string>? EventLogged;
    public bool IsMonitoring { get; private set; }

    public void Start()
    {
        if (IsMonitoring) return;
        string[] paths =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        ];

        foreach (string p in paths.Where(Directory.Exists))
        {
            try
            {
                var watcher = new FileSystemWatcher(p)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                    EnableRaisingEvents = true
                };
                watcher.Created += (_, e) => EventLogged?.Invoke($"[CREATED] {e.FullPath}");
                watcher.Deleted += (_, e) => EventLogged?.Invoke($"[DELETED] {e.FullPath}");
                _watchers.Add(watcher);
            }
            catch { }
        }
        IsMonitoring = true;
    }

    public void Stop()
    {
        foreach (var w in _watchers)
        {
            w.EnableRaisingEvents = false;
            w.Dispose();
        }
        _watchers.Clear();
        IsMonitoring = false;
    }

    public void Dispose() => Stop();
}
