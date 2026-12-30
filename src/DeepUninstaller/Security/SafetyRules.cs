using System.Diagnostics;
using System.IO;

namespace DeepUninstaller.Security;

/// <summary>What no tool in this app may delete or end, however it was picked.</summary>
public static class SafetyRules
{
    private static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f).TrimEnd('\\');

    private static bool Under(string path, string root) =>
        root.Length > 0 && (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Windows' own files: deleting one can stop the PC from starting.</summary>
    public static bool IsSystemPath(string path)
    {
        string full;
        try { full = Path.GetFullPath(path).TrimEnd('\\'); }
        catch { return true; } // cannot tell: treat as protected

        if (Under(full, Folder(Environment.SpecialFolder.Windows))) return true;

        string root = (Path.GetPathRoot(full) ?? string.Empty).TrimEnd('\\');
        string rest = full.Length > root.Length ? full[root.Length..].TrimStart('\\') : string.Empty;
        string first = rest.Split('\\')[0];
        string[] protectedNames =
        [
            "Boot", "EFI", "Recovery", "System Volume Information", "bootmgr", "BOOTNXT",
            "pagefile.sys", "hiberfil.sys", "swapfile.sys"
        ];
        if (protectedNames.Contains(first, StringComparer.OrdinalIgnoreCase)) return true;

        // The main file of a user's registry.
        return Path.GetFileName(full).StartsWith("NTUSER.DAT", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Files that belong to installed programs: identical copies there are normally needed.</summary>
    public static bool IsProgramPath(string path)
    {
        if (IsSystemPath(path)) return true;
        string full = Path.GetFullPath(path);
        return Under(full, Folder(Environment.SpecialFolder.ProgramFiles))
            || Under(full, Folder(Environment.SpecialFolder.ProgramFilesX86))
            || Under(full, Folder(Environment.SpecialFolder.CommonApplicationData))
            || Under(full, Folder(Environment.SpecialFolder.ApplicationData))
            || Under(full, Folder(Environment.SpecialFolder.LocalApplicationData));
    }

    private static readonly HashSet<string> CriticalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "idle", "registry", "memory compression", "secure system", "smss", "csrss", "wininit",
        "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "fontdrvhost", "sihost",
        "msmpeng", "trustedinstaller"
    };

    /// <summary>Ending one of these can blue-screen or sign out the PC.</summary>
    public static bool IsCriticalProcess(Process p)
    {
        try { return p.Id <= 4 || p.Id == Environment.ProcessId || CriticalProcesses.Contains(p.ProcessName); }
        catch { return true; }
    }
}
