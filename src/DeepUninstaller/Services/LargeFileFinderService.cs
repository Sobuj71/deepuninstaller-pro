using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.VisualBasic.FileIO;

namespace DeepUninstaller.Services;

public sealed class LargeFileFinderService
{
    public async Task<List<LargeFileItem>> ScanLargeFilesAsync(string rootFolder, long minSizeBytes)
    {
        return await Task.Run(() =>
        {
            var results = new List<LargeFileItem>();
            if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
                return results;

            var stack = new Stack<string>();
            stack.Push(rootFolder);

            while (stack.Count > 0)
            {
                string current = stack.Pop();
                if (current.StartsWith(@"C:\Windows", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    foreach (string dir in Directory.GetDirectories(current))
                        if (!SafeWalk.IsLinkFolder(dir)) stack.Push(dir);

                    foreach (string file in Directory.GetFiles(current).Where(f => !SafeWalk.IsLinkFile(f)))
                    {
                        try
                        {
                            var fi = new FileInfo(file);
                            if (SafetyRules.IsSystemPath(fi.FullName)) continue;
                            if (fi.Length >= minSizeBytes)
                            {
                                results.Add(new LargeFileItem
                                {
                                    FileName = fi.Name,
                                    FullPath = fi.FullName,
                                    Extension = fi.Extension.ToUpperInvariant(),
                                    SizeBytes = fi.Length,
                                    LastModified = fi.LastWriteTime
                                });
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            return results.OrderByDescending(f => f.SizeBytes).Take(300).ToList();
        });
    }

    public (int Deleted, long FreedBytes) DeleteSelected(IEnumerable<LargeFileItem> items)
    {
        int deleted = 0;
        long freed = 0;
        foreach (var item in items.Where(i => i.IsSelected))
        {
            try
            {
                if (File.Exists(item.FullPath) && !SafetyRules.IsSystemPath(item.FullPath))
                {
                    FileSystem.DeleteFile(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    deleted++;
                    freed += item.SizeBytes;
                }
            }
            catch { }
        }
        return (deleted, freed);
    }
}
