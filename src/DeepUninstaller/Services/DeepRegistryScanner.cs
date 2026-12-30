using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

/// <summary>
/// The wider registry search: COM classes, file types, right-click commands and App Paths.
/// A key counts only when the program it starts is inside the removed program's own folder.
/// </summary>
public static class DeepRegistryScanner
{
    private static readonly string[] MenuOwners = ["*", "Directory", @"Directory\Background", "Folder", "Drive"];

    // Names under Classes that are Windows' own containers or file kinds, never one program's.
    internal static readonly HashSet<string> SharedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "CLSID", "Interface", "TypeLib", "AppID", "Applications", "Directory", "Folder", "Drive", "*", "exefile",
        "dllfile", "lnkfile", "batfile", "cmdfile", "comfile", "regfile", "txtfile", "htmlfile", "http", "https",
        "ftp", "mailto", "file", "Unknown", "AllFilesystemObjects", "SystemFileAssociations", "Local Settings",
        "WOW6432Node", "Installer", "PackagedCom", "Extensions", "MIME", "ActivatableClasses"
    };

    public static List<LeftoverItem> Scan(IReadOnlyList<InstallFolder> folders)
    {
        var items = new List<LeftoverItem>();
        if (folders.Count == 0) return items;

        foreach (var (hive, classes) in new[]
                 {
                     (Registry.LocalMachine, @"SOFTWARE\Classes"),
                     (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Classes"),
                     (Registry.CurrentUser, @"SOFTWARE\Classes")
                 })
        {
            var classIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string id in SubKeys(hive, $@"{classes}\CLSID"))
            {
                string key = $@"{classes}\CLSID\{id}";
                if (Add(items, folders, hive, key, Value(hive, $@"{key}\InprocServer32"), Value(hive, $@"{key}\LocalServer32")))
                    classIds.Add(id);
            }

            foreach (string name in SubKeys(hive, classes))
            {
                if (name.StartsWith('.') || SharedClasses.Contains(name)) continue;
                string key = $@"{classes}\{name}";
                Add(items, folders, hive, key, Commands(hive, key));
            }

            foreach (string name in SubKeys(hive, $@"{classes}\Applications"))
            {
                string key = $@"{classes}\Applications\{name}";
                Add(items, folders, hive, key, Commands(hive, key));
            }

            foreach (string owner in MenuOwners)
            {
                foreach (string verb in SubKeys(hive, $@"{classes}\{owner}\shell"))
                {
                    string key = $@"{classes}\{owner}\shell\{verb}";
                    Add(items, folders, hive, key, Value(hive, $@"{key}\command"));
                }

                // Right-click add-ons point at one of the program's classes.
                string handlers = $@"{classes}\{owner}\shellex\ContextMenuHandlers";
                foreach (string handler in SubKeys(hive, handlers))
                {
                    string id = Value(hive, $@"{handlers}\{handler}") ?? handler;
                    var cls = items.FirstOrDefault(i => classIds.Contains(id) && i.Path.EndsWith($@"CLSID\{id}", StringComparison.OrdinalIgnoreCase));
                    if (cls is not null) items.Add(Key($@"{hive.Name}\{handlers}\{handler}", cls.IsSelected));
                }
            }
        }

        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            const string appPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
            foreach (string name in SubKeys(hive, appPaths))
                Add(items, folders, hive, $@"{appPaths}\{name}", Value(hive, $@"{appPaths}\{name}"));
        }

        return items;
    }

    // Every command given must be the program's own; ticked once those files are gone.
    private static bool Add(List<LeftoverItem> items, IReadOnlyList<InstallFolder> folders, RegistryKey hive,
        string key, params string?[] commands)
    {
        var targets = commands.Where(c => !string.IsNullOrWhiteSpace(c)).Select(LeftoverScannerService.ExtractPath).ToList();
        if (targets.Count == 0) return false;
        var owners = targets.Select(t => AppTraceService.Owner(t, folders)).ToList();
        if (owners.Any(o => o is null)) return false;
        items.Add(Key($@"{hive.Name}\{key}", owners.All(o => o!.Sure) && !targets.Any(System.IO.File.Exists)));
        return true;
    }

    private static LeftoverItem Key(string path, bool ticked) => new()
    {
        ItemType = LeftoverType.RegistryKey,
        Path = path,
        Category = "Registry (deep scan)",
        IsHighConfidence = ticked,
        IsSelected = ticked
    };

    private static string?[] Commands(RegistryKey hive, string key) =>
        SubKeys(hive, $@"{key}\shell").Select(verb => Value(hive, $@"{key}\shell\{verb}\command")).ToArray();

    private static string[] SubKeys(RegistryKey hive, string path)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return key?.GetSubKeyNames() ?? [];
        }
        catch { return []; }
    }

    private static string? Value(RegistryKey hive, string path)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return key?.GetValue(string.Empty) as string;
        }
        catch { return null; }
    }
}
