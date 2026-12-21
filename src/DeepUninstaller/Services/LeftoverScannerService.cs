using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class LeftoverScannerService
{
    public async Task<List<LeftoverItem>> ScanLeftoversAsync(InstalledApp app, bool deepScan)
    {
        return await Task.Run(() =>
        {
            var items = new List<LeftoverItem>();
            var tokens = BuildSearchTokens(app);

            if (!string.IsNullOrWhiteSpace(app.InstallLocation) &&
                Directory.Exists(app.InstallLocation) &&
                PathSafetyGuard.IsSafeDirectoryToDelete(app.InstallLocation))
            {
                items.Add(new LeftoverItem
                {
                    ItemType = LeftoverType.Directory,
                    Path = app.InstallLocation,
                    Category = "Install Directory",
                    SizeBytes = GetDirectorySize(app.InstallLocation),
                    IsHighConfidence = true
                });
            }

            // No InstallLocation in the registry: use the folder of the program's own icon or uninstaller,
            // but only when that folder's name matches the program.
            if (string.IsNullOrWhiteSpace(app.InstallLocation))
            {
                string? derived = DeriveInstallFolder(app, tokens);
                if (derived is not null)
                {
                    items.Add(new LeftoverItem
                    {
                        ItemType = LeftoverType.Directory,
                        Path = derived,
                        Category = "Install Directory",
                        SizeBytes = GetDirectorySize(derived),
                        IsHighConfidence = true
                    });
                }
            }

            string compactName = new string(app.DisplayName.Where(char.IsLetterOrDigit).ToArray());

            string[] candidateRoots =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            ];

            foreach (string root in candidateRoots)
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                try
                {
                    foreach (string dir in Directory.GetDirectories(root))
                    {
                        string folderName = Path.GetFileName(dir);
                        if (MatchesAnyToken(folderName, tokens) && PathSafetyGuard.IsSafeDirectoryToDelete(dir))
                        {
                            items.Add(new LeftoverItem
                            {
                                ItemType = LeftoverType.Directory,
                                Path = dir,
                                Category = "AppData / Cache",
                                SizeBytes = GetDirectorySize(dir),
                                IsHighConfidence = true
                            });
                            continue;
                        }

                        // One level deeper, e.g. AppData\Roaming\Google\AndroidStudio2024.2.
                        // Only the program's full name counts here, and these start unticked for review.
                        if (compactName.Length < 6) continue;
                        try
                        {
                            foreach (string sub in Directory.GetDirectories(dir))
                            {
                                string subCompact = new string(Path.GetFileName(sub).Where(char.IsLetterOrDigit).ToArray());
                                if (subCompact.StartsWith(compactName, StringComparison.OrdinalIgnoreCase) &&
                                    PathSafetyGuard.IsSafeDirectoryToDelete(sub))
                                {
                                    items.Add(new LeftoverItem
                                    {
                                        ItemType = LeftoverType.Directory,
                                        Path = sub,
                                        Category = "AppData / Settings",
                                        SizeBytes = GetDirectorySize(sub),
                                        IsHighConfidence = false,
                                        IsSelected = false
                                    });
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            ScanRegistrySoftwareKey(Registry.CurrentUser, "SOFTWARE", tokens, items);
            if (deepScan)
            {
                ScanRegistrySoftwareKey(Registry.LocalMachine, "SOFTWARE", tokens, items);
                ScanRegistrySoftwareKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node", tokens, items);
            }

            return items
                .GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        });
    }

    private static string? DeriveInstallFolder(InstalledApp app, List<string> tokens)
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
            if (MatchesAnyToken(Path.GetFileName(dir), tokens) && PathSafetyGuard.IsSafeDirectoryToDelete(dir))
                return dir;
        }
        return null;
    }

    private static string? ExtractPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = Environment.ExpandEnvironmentVariables(raw.Trim());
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

    private static List<string> BuildSearchTokens(InstalledApp app)
    {
        var tokens = new List<string>();
        if (PathSafetyGuard.IsSafeSearchToken(app.DisplayName))
            tokens.Add(app.DisplayName);

        string firstWord = app.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (PathSafetyGuard.IsSafeSearchToken(firstWord))
            tokens.Add(firstWord);

        if (PathSafetyGuard.IsSafeSearchToken(app.Publisher) &&
            !app.Publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Add(app.Publisher);
        }

        return tokens.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool MatchesAnyToken(string name, List<string> tokens)
    {
        foreach (string token in tokens)
        {
            if (name.Equals(token, StringComparison.OrdinalIgnoreCase) ||
                (token.Length >= 5 && name.Contains(token, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    private static void ScanRegistrySoftwareKey(RegistryKey root, string subPath, List<string> tokens, List<LeftoverItem> sink)
    {
        try
        {
            using var key = root.OpenSubKey(subPath);
            if (key is null) return;

            foreach (string subName in key.GetSubKeyNames())
            {
                if (MatchesAnyToken(subName, tokens))
                {
                    sink.Add(new LeftoverItem
                    {
                        ItemType = LeftoverType.RegistryKey,
                        Path = $@"{root.Name}\{subPath}\{subName}",
                        Category = "Registry Leftover",
                        SizeBytes = 0,
                        IsHighConfidence = true
                    });
                }
            }
        }
        catch { }
    }

    private static long GetDirectorySize(string dirPath)
    {
        long total = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        return total;
    }
}
