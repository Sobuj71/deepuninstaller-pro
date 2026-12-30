using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

/// <summary>A folder a program is installed in, noted before its uninstaller runs.</summary>
public sealed record InstallFolder(string Path, bool Sure);

/// <summary>
/// Finds what still points at a removed program: shortcuts, startup entries, scheduled tasks
/// and services. An item counts only when what it runs is inside that program's own folder.
/// Drivers and Windows' own tasks are never listed.
/// </summary>
public static class AppTraceService
{
    private static readonly string[] RunKeys =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Run",
        @"Software\Microsoft\Windows\CurrentVersion\RunOnce",
        @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
    ];

    public static List<LeftoverItem> Scan(InstalledApp app, IReadOnlyList<InstallFolder> folders)
    {
        var items = new List<LeftoverItem>();
        ScanShortcuts(app, folders, items);
        ScanRunValues(folders, items);
        ScanTasks(folders, items);
        ScanServices(folders, items);
        return items;
    }

    internal static InstallFolder? Owner(string? target, IReadOnlyList<InstallFolder> folders)
    {
        if (string.IsNullOrWhiteSpace(target)) return null;
        string full;
        try { full = Path.GetFullPath(target); } catch { return null; }
        if (SafetyRules.IsSystemPath(full)) return null;
        return folders.FirstOrDefault(f => full.StartsWith(f.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }

    private static LeftoverItem Item(LeftoverType type, string path, string category, bool ticked, string key = "", string name = "") => new()
    {
        ItemType = type,
        Path = path,
        Key = key,
        Name = name,
        Category = category,
        IsHighConfidence = ticked,
        IsSelected = ticked
    };

    public static IEnumerable<string> ShortcutRoots()
    {
        var folders = new[]
        {
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu
        }.Select(Environment.GetFolderPath).ToList();
        // Pinned taskbar and Quick Launch icons.
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch"));
        folders.AddRange(OtherAccounts.ShortcutFolders());
        return folders.Where(f => f.Length > 0 && Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void ScanShortcuts(InstalledApp app, IReadOnlyList<InstallFolder> folders, List<LeftoverItem> items)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type is null) return;
        dynamic shell = Activator.CreateInstance(type)!;
        string name = LeftoverScannerService.PlainCompactName(app.DisplayName);

        foreach (string root in ShortcutRoots())
        {
            foreach (var file in SafeWalk.Files(root, "*.lnk"))
            {
                try
                {
                    string target = (string)shell.CreateShortcut(file.FullName).TargetPath;
                    if (string.IsNullOrWhiteSpace(target)) continue;
                    var owner = Owner(target, folders);
                    // With no known folder: a shortcut with the program's exact name that now leads nowhere.
                    bool broken = owner is null && name.Length >= 4 && !File.Exists(target) && !Directory.Exists(target)
                        && LeftoverScannerService.PlainCompactName(Path.GetFileNameWithoutExtension(file.Name)) == name;
                    if (owner is null && !broken) continue;
                    if (items.All(i => !i.Path.Equals(file.FullName, StringComparison.OrdinalIgnoreCase)))
                        items.Add(Item(LeftoverType.Shortcut, file.FullName, "Shortcut", owner?.Sure ?? true));
                }
                catch { }
            }
        }
    }

    private static void ScanRunValues(IReadOnlyList<InstallFolder> folders, List<LeftoverItem> items)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (string sub in RunKeys)
            {
                try
                {
                    using var key = hive.OpenSubKey(sub);
                    if (key is null) continue;
                    foreach (string value in key.GetValueNames())
                    {
                        var owner = Owner(LeftoverScannerService.ExtractPath(key.GetValue(value) as string), folders);
                        if (owner is null) continue;
                        string full = $@"{hive.Name}\{sub}";
                        items.Add(Item(LeftoverType.StartupValue, $"{full}  →  {value}", "Startup entry", owner.Sure, full, value));
                    }
                }
                catch { }
            }
        }
    }

    private static void ScanTasks(IReadOnlyList<InstallFolder> folders, List<LeftoverItem> items)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type is null) return;
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            var pending = new Stack<object>();
            pending.Push(service.GetFolder("\\"));
            while (pending.Count > 0)
            {
                dynamic folder = pending.Pop();
                try
                {
                    foreach (dynamic child in folder.GetFolders(0))
                        if (!((string)child.Path).StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase)) pending.Push(child);
                    foreach (dynamic task in folder.GetTasks(1))
                    {
                        var runs = new List<string>();
                        foreach (dynamic action in task.Definition.Actions)
                            if ((int)action.Type == 0) runs.Add(Environment.ExpandEnvironmentVariables((string)action.Path).Trim('"'));
                        // Every action must belong to the program.
                        var owners = runs.Select(r => Owner(r, folders)).ToList();
                        if (owners.Count == 0 || owners.Any(o => o is null)) continue;
                        string path = (string)task.Path;
                        items.Add(Item(LeftoverType.ScheduledTask, path, "Scheduled task", owners.All(o => o!.Sure), path));
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private static void ScanServices(IReadOnlyList<InstallFolder> folders, List<LeftoverItem> items)
    {
        try
        {
            using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            if (services is null) return;
            foreach (string name in services.GetSubKeyNames())
            {
                try
                {
                    using var key = services.OpenSubKey(name);
                    // 0x10 and 0x20 are ordinary services. Drivers (1, 2) are never touched.
                    if (key?.GetValue("Type") is not int kind || (kind & 0x3) != 0 || (kind & 0x30) == 0) continue;
                    string? exe = LeftoverScannerService.ExtractPath(key.GetValue("ImagePath") as string);
                    var owner = Owner(exe, folders);
                    if (owner is null) continue;
                    // Ticked only once its program file is really gone.
                    items.Add(Item(LeftoverType.Service, $"Service: {name}", "Windows service", owner.Sure && !File.Exists(exe), name));
                }
                catch { }
            }
        }
        catch { }
    }
}
