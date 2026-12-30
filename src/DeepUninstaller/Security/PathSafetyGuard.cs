using System.IO;

namespace DeepUninstaller.Security;

public static class PathSafetyGuard
{
    private static readonly string[] ProtectedSystemPrefixes =
    [
        @"C:\Windows",
        @"C:\Program Files\Windows",
        @"C:\Program Files\Common Files\Microsoft Shared",
        @"C:\Program Files (x86)\Common Files\Microsoft Shared",
        @"C:\ProgramData\Microsoft\Windows",
        @"C:\System Volume Information",
        @"C:\Recovery",
        @"C:\$Recycle.Bin"
    ];

    private static readonly HashSet<string> GenericBlockedTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft", "windows", "system", "system32", "common files", "program files",
        "program files (x86)", "appdata", "roaming", "local", "temp", "users", "public",
        "default", "drivers", "intel", "amd", "nvidia", "shared", "runtime", "dotnet",
        "packages", "desktop", "documents", "downloads", "pictures", "videos", "music",
        "start menu", "programs"
    };

    public static bool IsSafeDirectoryToDelete(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        string normalized;
        try
        {
            normalized = Path.GetFullPath(path).TrimEnd('\\');
        }
        catch
        {
            return false;
        }

        // Reject drive roots like C: or D:
        if (normalized.Length <= 3) return false;

        // Protect key user profile roots (Desktop, Documents, Profile root, etc.)
        string[] protectedSpecialFolders =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
        ];

        foreach (string special in protectedSpecialFolders)
        {
            if (!string.IsNullOrWhiteSpace(special) &&
                normalized.Equals(special.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return false;
        }

        // Also refuse any folder that holds one of those, e.g. C:\Users or ...\AppData.
        string holds = normalized + "\\";
        if (protectedSpecialFolders.Any(f => f.StartsWith(holds, StringComparison.OrdinalIgnoreCase))) return false;

        // Windows may not be on C:.
        if (SafetyRules.IsSystemPath(normalized)) return false;

        foreach (string prefix in ProtectedSystemPrefixes)
        {
            if (normalized.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        string leaf = Path.GetFileName(normalized);
        if (string.IsNullOrWhiteSpace(leaf) || leaf.Length < 3 || GenericBlockedTokens.Contains(leaf))
            return false;

        return true;
    }

    public static bool IsSafeSearchToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        string trimmed = token.Trim();
        return trimmed.Length >= 4 && !GenericBlockedTokens.Contains(trimmed);
    }
}
