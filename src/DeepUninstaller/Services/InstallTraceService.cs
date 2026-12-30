using System.IO;
using System.Text.Json;
using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed record TraceSnapshot(List<string> Apps, List<string> Folders, List<string> Keys);
public sealed record InstallTrace(string App, List<string> Folders, List<string> Keys);

/// <summary>
/// Install tracking: note what exists, let the user install a program, then keep what is new
/// under that program's name. Uninstalling it later offers those items for review.
/// </summary>
public static class InstallTraceService
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DeepUninstaller", "traces");
    private static string Pending => Path.Combine(Dir, "pending.json");
    private static string Store => Path.Combine(Dir, "traces.json");

    public static bool IsTracing => File.Exists(Pending);

    public static void Start()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Pending, JsonSerializer.Serialize(Take()));
    }

    /// <summary>
    /// Saves what the newly installed program added. Returns the new programs' names; when there
    /// are none, tracking stays on so it can be finished after the installer is done.
    /// </summary>
    public static List<string> Finish()
    {
        var before = Read<TraceSnapshot>(Pending);
        if (before is null) { Cancel(); return []; }
        var now = Take();

        var apps = now.Apps.Except(before.Apps, StringComparer.OrdinalIgnoreCase).ToList();
        if (apps.Count == 0) return apps;
        var folders = now.Folders.Except(before.Folders, StringComparer.OrdinalIgnoreCase).ToList();
        var keys = now.Keys.Except(before.Keys, StringComparer.OrdinalIgnoreCase).ToList();

        var traces = Read<List<InstallTrace>>(Store) ?? [];
        foreach (string app in apps)
        {
            // Several programs at once: each gets only what carries its name.
            string name = LeftoverScannerService.PlainCompactName(app);
            bool Mine(string path)
            {
                string leaf = LeftoverScannerService.PlainCompactName(path[(path.LastIndexOf('\\') + 1)..]);
                return apps.Count == 1 || (leaf.Length >= 3 && (name.Contains(leaf) || leaf.Contains(name)));
            }
            traces.RemoveAll(t => t.App.Equals(app, StringComparison.OrdinalIgnoreCase));
            traces.Add(new InstallTrace(app, folders.Where(Mine).ToList(), keys.Where(Mine).ToList()));
        }
        File.WriteAllText(Store, JsonSerializer.Serialize(traces));
        Cancel();
        return apps;
    }

    public static void Cancel()
    {
        try { File.Delete(Pending); } catch { }
    }

    public static InstallTrace? For(string appName) =>
        Read<List<InstallTrace>>(Store)?.FirstOrDefault(t => t.App.Equals(appName, StringComparison.OrdinalIgnoreCase));

    private static T? Read<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null; }
        catch { return null; }
    }

    private static TraceSnapshot Take()
    {
        var folders = new List<string>();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (string root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                     Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                     local, Path.Combine(local, "Programs")
                 })
        {
            try { folders.AddRange(Directory.GetDirectories(root)); } catch { }
        }

        var keys = new List<string>();
        foreach (var (hive, sub) in new[]
                 {
                     (Registry.CurrentUser, "SOFTWARE"), (Registry.LocalMachine, "SOFTWARE"),
                     (Registry.LocalMachine, @"SOFTWARE\WOW6432Node")
                 })
        {
            try
            {
                using var key = hive.OpenSubKey(sub);
                keys.AddRange((key?.GetSubKeyNames() ?? []).Select(n => $@"{hive.Name}\{sub}\{n}"));
            }
            catch { }
        }

        var apps = new AppScannerService().ScanDesktopApps().Select(a => a.DisplayName).ToList();
        return new TraceSnapshot(apps, folders, keys);
    }
}
