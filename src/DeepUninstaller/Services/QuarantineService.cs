using System.Diagnostics;
using System.IO;
using System.Text.Json;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class QuarantineService
{
    private readonly string _vaultRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DeepUninstaller",
        "Quarantine");

    private string ManifestPath => Path.Combine(_vaultRoot, "manifest.json");

    public List<QuarantineEntry> GetEntries()
    {
        Directory.CreateDirectory(_vaultRoot);
        if (!File.Exists(ManifestPath)) return new List<QuarantineEntry>();
        try
        {
            string json = File.ReadAllText(ManifestPath);
            return JsonSerializer.Deserialize<List<QuarantineEntry>>(json) ?? new List<QuarantineEntry>();
        }
        catch
        {
            return new List<QuarantineEntry>();
        }
    }

    public int QuarantineItems(string appName, IEnumerable<LeftoverItem> items)
    {
        Directory.CreateDirectory(_vaultRoot);
        var entries = GetEntries();
        int movedCount = 0;

        foreach (var item in items.Where(i => i.IsSelected))
        {
            try
            {
                if (item.ItemType == LeftoverType.Directory && Directory.Exists(item.Path))
                {
                    if (!PathSafetyGuard.IsSafeDirectoryToDelete(item.Path)) continue;

                    if (AppSettingsService.Current.DeleteToRecycleBin)
                    {
                        try
                        {
                            FileSystem.DeleteDirectory(item.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                            movedCount++;
                            continue;
                        }
                        catch
                        {
                            // Could not send to the Recycle Bin: fall back to the vault below.
                        }
                    }

                    string target = Path.Combine(_vaultRoot, $"{Guid.NewGuid():N}_{Path.GetFileName(item.Path)}");
                    try
                    {
                        Directory.Move(item.Path, target);
                    }
                    catch
                    {
                        CopyDirectory(item.Path, target);
                        TryDeleteDirectory(item.Path);
                    }

                    entries.Add(new QuarantineEntry
                    {
                        AppName = appName,
                        OriginalPath = item.Path,
                        VaultPath = target,
                        EntryType = "Directory",
                        SizeBytes = item.SizeBytes
                    });
                    movedCount++;
                }
                else if (item.ItemType == LeftoverType.RegistryKey)
                {
                    string regBackup = Path.Combine(_vaultRoot, $"{Guid.NewGuid():N}.reg");
                    ExportRegistryKey(item.Path, regBackup);
                    DeleteRegistryKey(item.Path);

                    entries.Add(new QuarantineEntry
                    {
                        AppName = appName,
                        OriginalPath = item.Path,
                        VaultPath = regBackup,
                        EntryType = "Registry",
                        SizeBytes = File.Exists(regBackup) ? new FileInfo(regBackup).Length : 1024
                    });
                    movedCount++;
                }
            }
            catch { }
        }

        SaveEntries(entries);
        return movedCount;
    }

    // Saves a .reg copy of the program's own registry key before its uninstaller runs.
    // The copy is listed in the vault, so it can be restored from there if needed.
    public string? BackupRegistryKeyBeforeUninstall(string appName, string fullKeyPath)
    {
        if (string.IsNullOrWhiteSpace(fullKeyPath)) return null;
        try
        {
            Directory.CreateDirectory(_vaultRoot);
            string regBackup = Path.Combine(_vaultRoot, $"{Guid.NewGuid():N}.reg");
            ExportRegistryKey(fullKeyPath, regBackup);
            if (!File.Exists(regBackup) || new FileInfo(regBackup).Length == 0)
                return null;

            var entries = GetEntries();
            entries.Add(new QuarantineEntry
            {
                AppName = appName,
                OriginalPath = fullKeyPath,
                VaultPath = regBackup,
                EntryType = "Registry",
                SizeBytes = new FileInfo(regBackup).Length
            });
            SaveEntries(entries);
            return regBackup;
        }
        catch
        {
            return null;
        }
    }

    // Once per day: export HKLM\SOFTWARE and HKCU\SOFTWARE to the vault, keep the 3 newest of each.
    // Slow, so call it from a background task. Does nothing if today's backup already exists.
    public void BackupFullRegistryIfDue()
    {
        if (!AppSettingsService.Current.DailyRegistryBackup) return;

        try
        {
            string dir = Path.Combine(_vaultRoot, "full-registry");
            Directory.CreateDirectory(dir);

            string stamp = DateTime.Now.ToString("yyyyMMdd");
            string marker = Path.Combine(dir, "last-backup.txt");
            if (File.Exists(marker) && File.ReadAllText(marker).Trim() == stamp) return;

            ExportFullKey(@"HKEY_LOCAL_MACHINE\SOFTWARE", Path.Combine(dir, $"{stamp}-HKLM.reg"));
            ExportFullKey(@"HKEY_CURRENT_USER\SOFTWARE", Path.Combine(dir, $"{stamp}-HKCU.reg"));
            File.WriteAllText(marker, stamp);

            foreach (string suffix in new[] { "-HKLM.reg", "-HKCU.reg" })
            {
                var old = Directory.GetFiles(dir, "*" + suffix)
                    .OrderByDescending(f => f, StringComparer.Ordinal)
                    .Skip(3);
                foreach (string f in old)
                {
                    try { File.Delete(f); } catch { }
                }
            }
        }
        catch
        {
            // Backup is best-effort; never affect app start-up.
        }
    }

    private static void ExportFullKey(string fullKeyPath, string outputFile)
    {
        var psi = new ProcessStartInfo("reg.exe", $"export \"{fullKeyPath}\" \"{outputFile}\" /y")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi);
        proc?.WaitForExit();
    }

    public bool RestoreEntry(QuarantineEntry entry)
    {
        try
        {
            if (entry.EntryType == "Directory" && Directory.Exists(entry.VaultPath))
            {
                string? parent = Path.GetDirectoryName(entry.OriginalPath);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                Directory.Move(entry.VaultPath, entry.OriginalPath);
            }
            else if (entry.EntryType == "Registry" && File.Exists(entry.VaultPath))
            {
                var psi = new ProcessStartInfo("reg.exe", $"import \"{entry.VaultPath}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit();
                File.Delete(entry.VaultPath);
            }

            var entries = GetEntries();
            entries.RemoveAll(e => e.Id == entry.Id);
            SaveEntries(entries);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public int PurgeExpiredOrAll(bool purgeAll)
    {
        var entries = GetEntries();
        var toRemove = purgeAll
            ? entries.ToList()
            : entries.Where(e => e.ExpiresAt <= DateTime.UtcNow).ToList();

        foreach (var entry in toRemove)
        {
            try
            {
                if (Directory.Exists(entry.VaultPath)) Directory.Delete(entry.VaultPath, true);
                else if (File.Exists(entry.VaultPath)) File.Delete(entry.VaultPath);
            }
            catch { }
            entries.RemoveAll(e => e.Id == entry.Id);
        }

        SaveEntries(entries);
        return toRemove.Count;
    }

    private void SaveEntries(List<QuarantineEntry> entries)
    {
        File.WriteAllText(ManifestPath, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void ExportRegistryKey(string fullKeyPath, string outputFile)
    {
        try
        {
            var psi = new ProcessStartInfo("reg.exe", $"export \"{fullKeyPath}\" \"{outputFile}\" /y")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);
        }
        catch { }
    }

    private static void DeleteRegistryKey(string fullKeyPath)
    {
        try
        {
            int idx = fullKeyPath.IndexOf('\\');
            if (idx < 0) return;
            string hive = fullKeyPath[..idx];
            string subPath = fullKeyPath[(idx + 1)..];

            RegistryKey? root = hive.ToUpperInvariant() switch
            {
                "HKEY_CURRENT_USER" => Registry.CurrentUser,
                "HKEY_LOCAL_MACHINE" => Registry.LocalMachine,
                _ => null
            };

            root?.DeleteSubKeyTree(subPath, false);
        }
        catch { }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
        {
            try { File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true); } catch { }
        }
        foreach (string dir in Directory.GetDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, true);
        }
        catch
        {
            UninstallerService.ScheduleDeleteOnReboot(path);
        }
    }
}
