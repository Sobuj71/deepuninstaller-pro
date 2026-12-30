using System.IO;

namespace DeepUninstaller.Services;

/// <summary>
/// Walks a folder without going through links or junctions, so cleaning, shredding
/// or searching one folder can never reach files that live somewhere else.
/// Cloud placeholders (OneDrive) are not links and are still listed.
/// </summary>
public static class SafeWalk
{
    public static bool IsLink(FileSystemInfo item)
    {
        try
        {
            return item.Attributes.HasFlag(FileAttributes.ReparsePoint) && item.LinkTarget is not null;
        }
        catch
        {
            return true; // cannot tell: leave it alone
        }
    }

    public static bool IsLinkFolder(string path) => IsLink(new DirectoryInfo(path));

    public static bool IsLinkFile(string path) => IsLink(new FileInfo(path));

    /// <summary>Every real file under the folder. A folder that is itself a link gives nothing.</summary>
    public static IEnumerable<FileInfo> Files(string root, string pattern = "*")
    {
        var pending = new Stack<DirectoryInfo>();
        var start = new DirectoryInfo(root);
        if (start.Exists && !IsLink(start)) pending.Push(start);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            FileInfo[] files = [];
            DirectoryInfo[] folders = [];
            try { files = current.GetFiles(pattern); } catch { }
            try { folders = current.GetDirectories(); } catch { }

            foreach (var folder in folders)
                if (!IsLink(folder)) pending.Push(folder);

            foreach (var file in files)
                if (!IsLink(file)) yield return file;
        }
    }

    /// <summary>
    /// Removes a folder. Links inside are taken out first, as links only, because
    /// Windows can otherwise refuse to delete the folder that holds them.
    /// </summary>
    public static void DeleteTree(string root)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        while (pending.Count > 0)
        {
            DirectoryInfo[] folders = [];
            try { folders = pending.Pop().GetDirectories(); } catch { }
            foreach (var folder in folders)
            {
                if (!IsLink(folder)) pending.Push(folder);
                else
                {
                    try { folder.Delete(); } catch { }
                }
            }
        }
        Directory.Delete(root, recursive: true);
    }
}
