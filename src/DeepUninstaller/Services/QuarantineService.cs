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
            // Keep the unreadable list aside instead of writing over it.
            try { File.Copy(ManifestPath, ManifestPath + ".damaged", overwrite: true); } catch { }
            return new List<QuarantineEntry>();
        }
    }

    /// <summary>Ticked items that were left in place because they could not be backed up or moved.</summary>
    public int LastFailedCount { get; private set; }

    public int QuarantineItems(string appName, IEnumerable<LeftoverItem> items)
    {
        Directory.CreateDirectory(_vaultRoot);
        var entries = GetEntries();
        int movedCount = 0;
        LastFailedCount = 0;

        foreach (var item in items.Where(i => i.IsSelected))
        {
            try
            {
                if (item.ItemType == LeftoverType.Directory && Directory.Exists(item.Path))
                {
                    if (!PathSafetyGuard.IsSafeDirectoryToDelete(item.Path) || SafeWalk.IsLinkFolder(item.Path))
                    {
                        LastFailedCount++;
                        continue;
                    }

                    // Only fixed drives have a Recycle Bin; elsewhere "recycling" deletes for good.
                    if (AppSettingsService.Current.DeleteToRecycleBin && IsOnFixedDrive(item.Path))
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
                    var entry = new QuarantineEntry
                    {
                        AppName = appName,
                        OriginalPath = item.Path,
                        VaultPath = target,
                        EntryType = "Directory",
                        SizeBytes = item.SizeBytes
                    };
                    // Listed before the move, so a crash half way never loses track of the files.
                    entries.Add(entry);
                    SaveEntries(entries);
                    if (!MoveFolder(item.Path, target))
                    {
                        if (!Directory.Exists(target)) { entries.Remove(entry); SaveEntries(entries); }
                        LastFailedCount++;
                        continue;
                    }
                    movedCount++;
                }
                else if (item.ItemType is LeftoverType.Shortcut or LeftoverType.StartupValue
                         or LeftoverType.ScheduledTask or LeftoverType.Service)
                {
                    var entry = item.ItemType switch
                    {
                        LeftoverType.Shortcut => RemoveShortcut(item.Path),
                        LeftoverType.StartupValue => RemoveStartupValue(item.Key, item.Name),
                        LeftoverType.ScheduledTask => RemoveTask(item.Key),
                        _ => RemoveService(item.Key)
                    };
                    if (entry is null) { LastFailedCount++; continue; }
                    entry.AppName = appName;
                    entries.Add(entry);
                    SaveEntries(entries);
                    movedCount++;
                }
                else if (item.ItemType == LeftoverType.RegistryKey)
                {
                    string regBackup = Path.Combine(_vaultRoot, $"{Guid.NewGuid():N}.reg");
                    // No backup, no delete.
                    if (!IsDeletableKey(item.Path) || !ExportRegistryKey(item.Path, regBackup))
                    {
                        LastFailedCount++;
                        continue;
                    }

                    entries.Add(new QuarantineEntry
                    {
                        AppName = appName,
                        OriginalPath = item.Path,
                        VaultPath = regBackup,
                        EntryType = "Registry",
                        SizeBytes = new FileInfo(regBackup).Length
                    });
                    SaveEntries(entries);
                    if (DeleteRegistryKey(item.Path)) movedCount++;
                    else LastFailedCount++;
                }
            }
            catch { LastFailedCount++; }
        }

        return movedCount;
    }

    private string VaultFile(string extension) => Path.Combine(_vaultRoot, $"{Guid.NewGuid():N}{extension}");

    private static QuarantineEntry Entry(string type, string original, string vault) => new()
    {
        EntryType = type,
        OriginalPath = original,
        VaultPath = vault,
        SizeBytes = new FileInfo(vault).Length
    };

    private QuarantineEntry? RemoveShortcut(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
        string vault = VaultFile(".lnk");
        File.Move(path, vault);
        DeleteEmptyMenuFolders(Path.GetDirectoryName(path));
        return Entry("File", path, vault);
    }

    // The program's Start menu folder is left empty once its shortcuts are gone.
    private static void DeleteEmptyMenuFolders(string? dir)
    {
        var menus = new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms }
            .Select(Environment.GetFolderPath).Where(p => p.Length > 0).ToArray();
        while (dir is not null && menus.Any(m => dir.StartsWith(m + "\\", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(dir).Any()) return;
                Directory.Delete(dir);
            }
            catch { return; }
            dir = Path.GetDirectoryName(dir);
        }
    }

    private QuarantineEntry? RemoveStartupValue(string fullKey, string name)
    {
        string backup = VaultFile(".reg");
        if (!ExportRegistryKey(fullKey, backup)) return null;
        int slash = fullKey.IndexOf('\\');
        var root = fullKey[..slash] == "HKEY_LOCAL_MACHINE" ? Registry.LocalMachine : Registry.CurrentUser;
        using var key = root.OpenSubKey(fullKey[(slash + 1)..], writable: true);
        if (key is null) return null;
        key.DeleteValue(name, false);
        return Entry("Registry", $"{fullKey}  →  {name}", backup);
    }

    private QuarantineEntry? RemoveTask(string taskPath)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        service.Connect();
        int slash = taskPath.LastIndexOf('\\');
        dynamic folder = service.GetFolder(slash <= 0 ? "\\" : taskPath[..slash]);
        string name = taskPath[(slash + 1)..];
        string backup = VaultFile(".xml");
        File.WriteAllText(backup, (string)folder.GetTask(name).Xml, System.Text.Encoding.Unicode);
        folder.DeleteTask(name, 0);
        return Entry("Task", taskPath, backup);
    }

    private QuarantineEntry? RemoveService(string name)
    {
        string backup = VaultFile(".reg");
        if (!ExportRegistryKey($@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{name}", backup)) return null;
        RunHidden("sc.exe", $"stop \"{name}\"", 30000);
        return RunHidden("sc.exe", $"delete \"{name}\"", 30000) == 0 ? Entry("Service", name, backup) : null;
    }

    private static bool IsOnFixedDrive(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Fixed; }
        catch { return false; }
    }

    // A plain move works on one drive. Across drives: copy everything first, and delete the
    // original only when the whole copy succeeded.
    private static bool MoveFolder(string source, string target)
    {
        try
        {
            Directory.Move(source, target);
            return true;
        }
        catch { }

        try
        {
            // Windows refuses to move a folder with a file in use; do not half-empty it by copying.
            foreach (var file in SafeWalk.Files(source))
                using (File.Open(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            CopyDirectory(source, target);
        }
        catch
        {
            try { SafeWalk.DeleteTree(target); } catch { }
            return false;
        }

        try
        {
            SafeWalk.DeleteTree(source);
            return true;
        }
        catch
        {
            return false; // the full copy stays in the vault
        }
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
            if (!ExportRegistryKey(fullKeyPath, regBackup))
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
            if (entry.EntryType == "Directory")
            {
                if (!Directory.Exists(entry.VaultPath) || Directory.Exists(entry.OriginalPath)) return false;
                string? parent = Path.GetDirectoryName(entry.OriginalPath);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                if (!MoveFolder(entry.VaultPath, entry.OriginalPath)) return false;
            }
            else if (entry.EntryType == "File")
            {
                if (!File.Exists(entry.VaultPath) || File.Exists(entry.OriginalPath)) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(entry.OriginalPath)!);
                File.Move(entry.VaultPath, entry.OriginalPath);
            }
            else if (entry.EntryType == "Task")
            {
                if (!File.Exists(entry.VaultPath)) return false;
                if (RunHidden("schtasks.exe", $"/create /tn \"{entry.OriginalPath}\" /xml \"{entry.VaultPath}\"", 60000) != 0) return false;
                try { File.Delete(entry.VaultPath); } catch { }
            }
            else if (entry.EntryType is "Registry" or "Service") // a restored service works after a restart
            {
                if (!File.Exists(entry.VaultPath)) return false;
                if (RunReg($"import \"{entry.VaultPath}\"", 120000) != 0) return false;
                try { File.Delete(entry.VaultPath); } catch { }
            }
            else return false;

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
        string temp = ManifestPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, ManifestPath, overwrite: true);
    }

    private static int RunReg(string args, int timeoutMs) => RunHidden("reg.exe", args, timeoutMs);

    private static int RunHidden(string file, string args, int timeoutMs)
    {
        var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true };
        using var proc = Process.Start(psi);
        if (proc is null) return -1;
        if (!proc.WaitForExit(timeoutMs))
        {
            try { proc.Kill(); } catch { }
            return -1;
        }
        return proc.ExitCode;
    }

    private static bool ExportRegistryKey(string fullKeyPath, string outputFile)
    {
        try
        {
            return RunReg($"export \"{fullKeyPath}\" \"{outputFile}\" /y", 120000) == 0
                   && File.Exists(outputFile) && new FileInfo(outputFile).Length > 0;
        }
        catch
        {
            return false;
        }
    }

    // Never a hive, SOFTWARE itself, or a whole branch Windows depends on.
    public static bool IsDeletableKey(string fullKeyPath)
    {
        string[] parts = fullKeyPath.TrimEnd('\\').Split('\\');
        if (parts.Length < 3 || !parts[1].Equals("SOFTWARE", StringComparison.OrdinalIgnoreCase)) return false;
        bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        string[] k = parts.Skip(Is(parts[2], "WOW6432Node") ? 3 : 2).ToArray();
        if (k.Length == 0) return false;

        // Inside Microsoft, only one program's own uninstall entry or App Paths entry.
        if (Is(k[0], "Microsoft"))
            return k.Length == 5 && Is(k[1], "Windows") && Is(k[2], "CurrentVersion") && (Is(k[3], "Uninstall") || Is(k[3], "App Paths"));

        if (Is(k[0], "Classes"))
        {
            if (k.Length < 2 || k[1].StartsWith('.')) return false;
            if (Is(k[1], "CLSID") || Is(k[1], "Applications")) return k.Length == 3;
            // One right-click entry, never the "shell" list itself.
            if (new[] { "*", "Directory", "Folder", "Drive" }.Contains(k[1], StringComparer.OrdinalIgnoreCase))
                return (k.Length >= 4 && Is(k[^2], "shell")) || (k.Length >= 5 && Is(k[^2], "ContextMenuHandlers"));
            return k.Length == 2 && !DeepRegistryScanner.SharedClasses.Contains(k[1]);
        }

        string[] reserved = ["Policies", "WOW6432Node", "Clients", "RegisteredApplications", "ODBC", "Windows"];
        return k.Length > 1 || !reserved.Contains(k[0], StringComparer.OrdinalIgnoreCase);
    }

    private static bool DeleteRegistryKey(string fullKeyPath)
    {
        try
        {
            int idx = fullKeyPath.IndexOf('\\');
            if (idx < 0) return false;
            string hive = fullKeyPath[..idx];
            string subPath = fullKeyPath[(idx + 1)..];

            RegistryKey? root = hive.ToUpperInvariant() switch
            {
                "HKEY_CURRENT_USER" => Registry.CurrentUser,
                "HKEY_LOCAL_MACHINE" => Registry.LocalMachine,
                _ => null
            };
            if (root is null) return false;

            root.DeleteSubKeyTree(subPath, false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Throws on the first file that cannot be copied. Links are not followed.
    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
        {
            if (SafeWalk.IsLinkFile(file)) continue;
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }
        foreach (string dir in Directory.GetDirectories(source))
        {
            if (SafeWalk.IsLinkFolder(dir)) continue;
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }
}
