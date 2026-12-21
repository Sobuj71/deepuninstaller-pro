using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeepUninstaller.Services;

/// <summary>
/// Finds and extracts the icon of an installed program (from the registry's DisplayIcon,
/// the install folder or the uninstaller) as a frozen WPF image. Results are cached.
/// </summary>
public static class AppIconService
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Gate = new(4);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static async Task<ImageSource?> LoadAsync(IReadOnlyList<(string Path, int Index)> candidates)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                foreach (var (path, index) in candidates)
                {
                    string key = $"{path}|{index}";
                    if (Cache.TryGetValue(key, out var cached))
                    {
                        if (cached is not null) return cached;
                        continue;
                    }

                    var img = Extract(path, index);
                    Cache[key] = img;
                    if (img is not null) return img;
                }
                return null;
            }).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static ImageSource? Extract(string path, int index)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

            var large = new IntPtr[1];
            uint got = ExtractIconEx(path, index, large, null, 1);
            if ((got == 0 || large[0] == IntPtr.Zero) && index != 0)
            {
                got = ExtractIconEx(path, 0, large, null, 1);
            }
            if (got == 0 || large[0] == IntPtr.Zero) return null;

            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally
            {
                DestroyIcon(large[0]);
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Builds the list of places to look for a program's icon, best first.</summary>
    public static List<(string Path, int Index)> BuildCandidates(string? displayIcon, string? installLocation, string? uninstallString, string? displayName)
    {
        var list = new List<(string, int)>();

        if (!string.IsNullOrWhiteSpace(displayIcon))
        {
            var parsed = ParseIconLocation(displayIcon);
            if (parsed is not null) list.Add(parsed.Value);
        }

        string? exeInFolder = FindMainExe(installLocation, displayName);
        if (exeInFolder is not null) list.Add((exeInFolder, 0));

        string? uninstallExe = ExtractExePath(uninstallString);
        if (uninstallExe is not null &&
            !Path.GetFileName(uninstallExe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            list.Add((uninstallExe, 0));
        }

        return list;
    }

    private static (string Path, int Index)? ParseIconLocation(string raw)
    {
        string s = Environment.ExpandEnvironmentVariables(raw.Trim());
        int index = 0;

        int comma = s.LastIndexOf(',');
        if (comma > 0 && int.TryParse(s[(comma + 1)..].Trim(), out int idx))
        {
            index = idx;
            s = s[..comma];
        }

        s = s.Trim().Trim('"').Trim();
        return string.IsNullOrWhiteSpace(s) ? null : (s, index);
    }

    private static string? ExtractExePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        string s = Environment.ExpandEnvironmentVariables(command.Trim());

        if (s.StartsWith('"'))
        {
            int end = s.IndexOf('"', 1);
            return end > 1 ? s[1..end] : null;
        }

        int exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? s[..(exe + 4)] : null;
    }

    private static string? FindMainExe(string? folder, string? displayName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder)) return null;
            string dir = Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"'));
            if (!Directory.Exists(dir)) return null;

            var exes = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    return !n.StartsWith("unins") && !n.Contains("uninstall") && !n.Contains("update") && !n.Contains("crash");
                })
                .Take(40)
                .ToList();
            if (exes.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                string firstWord = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
                var match = exes.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant().Contains(firstWord));
                if (match is not null) return match;
            }

            return exes.OrderByDescending(f => new FileInfo(f).Length).First();
        }
        catch
        {
            return null;
        }
    }
}
