using System.IO;
using System.Text.RegularExpressions;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class LeftoverScannerService
{
    public async Task<List<LeftoverItem>> ScanLeftoversAsync(InstalledApp app, ScanLevel level,
        IReadOnlyList<InstallFolder>? installFolders = null)
    {
        // A Store app's data is only ever its own package folder; names are not guessed for it.
        if (app.IsUwpApp) return await Task.Run(() => StoreLeftovers.Scan(app.PackageFullName));

        // Callers that run the uninstaller note the folders first: afterwards they may be gone.
        var folders = (installFolders ?? FindInstallFolders(app)).ToList();
        return await Task.Run(() =>
        {
            var others = new AppScannerService().ScanDesktopApps();
            string[] roots =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            ];
            // Folders noted when the program was installed (install tracking). Ticked only when
            // they carry the program's name and no other program lives there.
            var trace = InstallTraceService.For(app.DisplayName);
            foreach (string traced in trace?.Folders ?? [])
            {
                var asApp = new InstalledApp { DisplayName = app.DisplayName, Publisher = app.Publisher, InstallLocation = traced };
                foreach (var folder in FindInstallFolders(asApp, others))
                    if (!folders.Any(f => f.Path.Equals(folder.Path, StringComparison.OrdinalIgnoreCase)))
                        folders.Add(folder);
            }

            var items = ScanFolders(app, others, roots, folders);

            // Other accounts' own data: shown for review, never ticked. Deep scan only.
            foreach (var found in level == ScanLevel.Deep ? ScanFolders(app, others, OtherAccounts.DataRoots(), []) : [])
                items.Add(new LeftoverItem
                {
                    ItemType = found.ItemType,
                    Path = found.Path,
                    Category = "Other user account",
                    SizeBytes = found.SizeBytes,
                    IsHighConfidence = false,
                    IsSelected = false
                });
            var names = new AppNames(app, others);

            ScanRegistrySoftwareKey(Registry.CurrentUser, "SOFTWARE", names, items);
            if (level != ScanLevel.Light)
            {
                ScanRegistrySoftwareKey(Registry.LocalMachine, "SOFTWARE", names, items);
                ScanRegistrySoftwareKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node", names, items);
            }

            if (level == ScanLevel.Deep) items.AddRange(DeepRegistryScanner.Scan(folders));
            // Light scan leaves services and scheduled tasks alone.
            items.AddRange(AppTraceService.Scan(app, folders).Where(i =>
                level != ScanLevel.Light || i.ItemType is not (LeftoverType.Service or LeftoverType.ScheduledTask)));

            foreach (string key in trace?.Keys ?? [])
            {
                string leaf = key[(key.LastIndexOf('\\') + 1)..];
                if (ReservedKeys.Contains(leaf) || !RegistryKeyExists(key)) continue;
                bool sure = names.Match(leaf) == Fit.Exact;
                items.Add(new LeftoverItem
                {
                    ItemType = LeftoverType.RegistryKey,
                    Path = key,
                    Category = "Install tracking",
                    IsHighConfidence = sure,
                    IsSelected = sure
                });
            }

            return items
                .GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        });
    }

    /// <summary>
    /// Folders left by one program. Only an exact match of the program's own name starts ticked.
    /// A maker's shared folder (Google, Adobe...) is never listed itself, only what is inside it.
    /// </summary>
    public static List<LeftoverItem> ScanFolders(InstalledApp app, IReadOnlyList<InstalledApp> others, IReadOnlyList<string> roots,
        IReadOnlyList<InstallFolder>? installFolders = null)
    {
        var items = new List<LeftoverItem>();
        var names = new AppNames(app, others);

        void Add(string dir, string category, bool sure)
        {
            if (!PathSafetyGuard.IsSafeDirectoryToDelete(dir) || names.HoldsAnotherProgram(dir)) return;
            items.Add(new LeftoverItem
            {
                ItemType = LeftoverType.Directory,
                Path = dir,
                Category = category,
                SizeBytes = GetDirectorySize(dir),
                IsHighConfidence = sure,
                IsSelected = sure
            });
        }

        foreach (var folder in installFolders ?? FindInstallFolders(app, others))
            if (Directory.Exists(folder.Path)) Add(folder.Path, "Install Directory", folder.Sure);

        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); } catch { continue; }

            foreach (string dir in dirs)
            {
                string folderName = Path.GetFileName(dir);
                bool makers = names.IsPublisher(folderName);
                Fit fit = names.Match(folderName);
                if (!makers && fit != Fit.None)
                {
                    Add(dir, "AppData / Cache", fit == Fit.Exact);
                    continue;
                }

                // One level deeper, e.g. AppData\Local\Google\Chrome. These start unticked for review.
                try
                {
                    foreach (string sub in Directory.GetDirectories(dir))
                    {
                        string leaf = Path.GetFileName(sub);
                        if (names.Match(leaf) != Fit.None || (makers && names.IsNameWithoutPublisher(leaf)))
                            Add(sub, "AppData / Settings", false);
                    }
                }
                catch { }
            }
        }

        return items;
    }

    public static List<InstallFolder> FindInstallFolders(InstalledApp app) =>
        FindInstallFolders(app, new AppScannerService().ScanDesktopApps());

    /// <summary>The program's own folder, never one shared with another program.</summary>
    public static List<InstallFolder> FindInstallFolders(InstalledApp app, IReadOnlyList<InstalledApp> others)
    {
        var names = new AppNames(app, others);
        var found = new List<InstallFolder>();
        if (!string.IsNullOrWhiteSpace(app.InstallLocation))
        {
            string location = app.InstallLocation.Trim().Trim('"').TrimEnd('\\');
            string leaf = Path.GetFileName(location);
            found.Add(new InstallFolder(location,
                !names.IsPublisher(leaf) && (names.Match(leaf) != Fit.None || names.StartsName(leaf))));
        }
        else
        {
            // No InstallLocation in the registry: use the folder of the program's own icon or uninstaller,
            // but only when that folder's name matches the program.
            string? derived = DeriveInstallFolder(app, names);
            if (derived is not null) found.Add(new InstallFolder(derived, true));
        }
        found.RemoveAll(f => !PathSafetyGuard.IsSafeDirectoryToDelete(f.Path) || names.HoldsAnotherProgram(f.Path));
        return found;
    }

    public static string PlainCompactName(string name) => AppNames.Compact(AppNames.PlainName(name));

    private enum Fit { None, Likely, Exact }

    private sealed class AppNames
    {
        private readonly string _full;      // "mozillafirefox"
        private readonly string _plain;     // without version and "(x64)"
        private readonly string _first;     // first word, never the maker's name
        private readonly string _publisher;
        private readonly bool _shared;      // another installed program has the same name or first word
        private readonly List<string> _otherLocations;

        public AppNames(InstalledApp app, IReadOnlyList<InstalledApp> others)
        {
            _publisher = Compact(app.Publisher);
            _full = Compact(app.DisplayName);
            string plain = PlainName(app.DisplayName);
            _plain = Compact(plain);

            string word = Compact(plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault());
            bool isMaker = _publisher.Length > 0 && (_publisher.StartsWith(word) || word.StartsWith(_publisher));
            _first = !isMaker && PathSafetyGuard.IsSafeSearchToken(word) ? word : string.Empty;

            var rest = others.Where(o => !(o.DisplayName.Equals(app.DisplayName, StringComparison.OrdinalIgnoreCase))).ToList();
            _shared = _plain.Length > 0 && rest.Any(o => Compact(PlainName(o.DisplayName)) == _plain);
            if (_first.Length > 0 && rest.Any(o => Compact(o.DisplayName).StartsWith(_first))) _first = string.Empty;

            _otherLocations = rest
                .Select(o => (o.InstallLocation ?? string.Empty).Trim().Trim('"').TrimEnd('\\'))
                .Where(p => p.Length > 3)
                .ToList();
        }

        /// <summary>True when another installed program lives in this folder.</summary>
        public bool HoldsAnotherProgram(string dir) => _otherLocations.Any(p =>
            p.Equals(dir, StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

        // "VLC" for "VLC media player": good enough for the registered install folder only.
        public bool StartsName(string folder)
        {
            string f = Compact(folder);
            return f.Length >= 3 && _plain.StartsWith(f);
        }

        public bool IsPublisher(string folder)
        {
            string f = Compact(folder);
            return f.Length >= 2 && _publisher.Length > 0 && f != _full && f != _plain && _publisher.StartsWith(f);
        }

        public bool IsNameWithoutPublisher(string folder)
        {
            string f = Compact(folder);
            return f.Length >= 3 && _plain.EndsWith(f) && _publisher.StartsWith(_plain[..^f.Length]) && _plain.Length > f.Length;
        }

        public Fit Match(string folder)
        {
            string f = Compact(folder);
            if (f.Length < 3 || !PathSafetyGuard.IsSafeSearchToken(folder) && f.Length >= 4) return Fit.None;
            if (f == _full || (f == _plain && !_shared)) return Fit.Exact;
            if (f == _plain) return Fit.Likely;
            if (_plain.Length >= 5 && f.Contains(_plain)) return Fit.Likely;
            if (_first.Length > 0 && (f == _first || (_first.Length >= 5 && f.Contains(_first)))) return Fit.Likely;
            return Fit.None;
        }

        public static string Compact(string? s) =>
            new string((s ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        public static string PlainName(string name)
        {
            string s = Regex.Replace(name, @"\([^)]*\)|\[[^\]]*\]", " ");
            s = Regex.Replace(s, @"\b(version\s+|v)?\d+(\.\d+)+\b.*$", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\b(x64|x86|64-bit|32-bit)\b", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim(' ', '-');
        }
    }

    private static string? DeriveInstallFolder(InstalledApp app, AppNames names)
    {
        foreach (string raw in new[] { app.DisplayIcon, app.UninstallString })
        {
            string? exe = ExtractPath(raw);
            if (exe is null) continue;

            string? dir = Path.GetDirectoryName(exe);
            // Icons often live in a "bin" subfolder; step up once.
            if (dir is not null && Path.GetFileName(dir).Equals("bin", StringComparison.OrdinalIgnoreCase))
                dir = Path.GetDirectoryName(dir);

            if (dir is null || !Directory.Exists(dir)) continue;
            if (!names.IsPublisher(Path.GetFileName(dir)) && names.Match(Path.GetFileName(dir)) != Fit.None &&
                PathSafetyGuard.IsSafeDirectoryToDelete(dir))
                return dir;
        }
        return null;
    }

    internal static string? ExtractPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = Environment.ExpandEnvironmentVariables(raw.Trim());
        if (s.StartsWith(@"\??\")) s = s[4..];
        if (s.StartsWith('"'))
        {
            int end = s.IndexOf('"', 1);
            return end > 1 ? s[1..end] : null;
        }
        int exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0) return s[..(exe + 4)];
        int comma = s.LastIndexOf(',');
        return comma > 0 ? s[..comma] : s;
    }

    private static bool RegistryKeyExists(string fullPath)
    {
        int slash = fullPath.IndexOf('\\');
        if (slash < 0) return false;
        var root = fullPath.StartsWith("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)
            ? Registry.LocalMachine : Registry.CurrentUser;
        try
        {
            using var key = root.OpenSubKey(fullPath[(slash + 1)..]);
            return key is not null;
        }
        catch { return false; }
    }

    // Branches of SOFTWARE that Windows itself depends on.
    private static readonly HashSet<string> ReservedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Classes", "Policies", "WOW6432Node", "Clients", "RegisteredApplications", "ODBC", "Windows"
    };

    private static void ScanRegistrySoftwareKey(RegistryKey root, string subPath, AppNames names, List<LeftoverItem> sink)
    {
        void Add(string path, bool sure) => sink.Add(new LeftoverItem
        {
            ItemType = LeftoverType.RegistryKey,
            Path = path,
            Category = "Registry Leftover",
            SizeBytes = 0,
            IsHighConfidence = sure,
            IsSelected = sure
        });

        try
        {
            using var key = root.OpenSubKey(subPath);
            if (key is null) return;

            foreach (string subName in key.GetSubKeyNames())
            {
                if (ReservedKeys.Contains(subName)) continue;
                bool makers = names.IsPublisher(subName);
                Fit fit = names.Match(subName);
                if (!makers && fit != Fit.None)
                {
                    Add($@"{root.Name}\{subPath}\{subName}", fit == Fit.Exact);
                    continue;
                }
                if (!makers) continue;

                using var maker = key.OpenSubKey(subName);
                foreach (string child in maker?.GetSubKeyNames() ?? [])
                    if (names.Match(child) != Fit.None || names.IsNameWithoutPublisher(child))
                        Add($@"{root.Name}\{subPath}\{subName}\{child}", false);
            }
        }
        catch { }
    }

    private static long GetDirectorySize(string dirPath)
    {
        long total = 0;
        try
        {
            foreach (var file in SafeWalk.Files(dirPath))
            {
                try { total += file.Length; } catch { }
            }
        }
        catch { }
        return total;
    }
}
