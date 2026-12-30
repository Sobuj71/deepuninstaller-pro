using System.IO;

namespace DeepUninstaller.Services;

/// <summary>Folders of the other user accounts on this PC. What is found there always starts unticked.</summary>
public static class OtherAccounts
{
    public static List<string> Profiles()
    {
        string mine = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] skip = ["Public", "Default", "Default User", "All Users"];
        try
        {
            return Directory.GetDirectories(Path.GetDirectoryName(mine)!)
                .Where(d => !d.Equals(mine, StringComparison.OrdinalIgnoreCase)
                            && !skip.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                            && !SafeWalk.IsLinkFolder(d))
                .ToList();
        }
        catch { return []; }
    }

    public static List<string> DataRoots() => Profiles()
        .SelectMany(p => new[] { Path.Combine(p, @"AppData\Roaming"), Path.Combine(p, @"AppData\Local") })
        .Where(Directory.Exists).ToList();

    public static IEnumerable<string> ShortcutFolders() => Profiles()
        .SelectMany(p => new[] { Path.Combine(p, "Desktop"), Path.Combine(p, @"AppData\Roaming\Microsoft\Windows\Start Menu") });
}
