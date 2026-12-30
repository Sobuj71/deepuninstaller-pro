using System.IO;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

/// <summary>
/// What a removed Store app can leave behind: its own data folder under AppData\Local\Packages.
/// Only the folder with exactly that package's family name is ever listed.
/// </summary>
public static class StoreLeftovers
{
    /// <summary>"Name_1.0.0.0_x64__publisherid" becomes "Name_publisherid". Null if it is not that shape.</summary>
    public static string? FamilyName(string? packageFullName)
    {
        var parts = (packageFullName ?? string.Empty).Split('_');
        if (parts.Length != 5 || parts[0].Length < 3 || parts[4].Length < 10) return null;
        if (!parts[0].All(c => char.IsLetterOrDigit(c) || c is '.' or '-')) return null;
        if (!parts[4].All(char.IsLetterOrDigit)) return null;
        return $"{parts[0]}_{parts[4]}";
    }

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");

    public static List<LeftoverItem> Scan(string? packageFullName, string? packagesRoot = null)
    {
        var items = new List<LeftoverItem>();
        string? family = FamilyName(packageFullName);
        if (family is null) return items;

        string folder = Path.Combine(packagesRoot ?? DefaultRoot, family);
        if (!Directory.Exists(folder) || SafeWalk.IsLinkFolder(folder)) return items;

        long size = 0;
        foreach (var file in SafeWalk.Files(folder))
        {
            try { size += file.Length; } catch { }
        }
        items.Add(new LeftoverItem
        {
            ItemType = LeftoverType.Directory,
            Path = folder,
            Category = "Store app data",
            SizeBytes = size,
            IsHighConfidence = true,
            IsSelected = true
        });
        return items;
    }
}
