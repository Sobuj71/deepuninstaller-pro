using System.IO;
using System.Security.Cryptography;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.VisualBasic.FileIO;

namespace DeepUninstaller.Services;

public sealed class DuplicateFinderService
{
    public async Task<List<DuplicateFileItem>> FindDuplicatesAsync(string rootFolder, long minSizeBytes = 10240)
    {
        return await Task.Run(() =>
        {
            var results = new List<DuplicateFileItem>();
            if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
                return results;

            // Stage 1: Group by file size to skip unique files immediately
            var sizeGroups = new Dictionary<long, List<string>>();
            var stack = new Stack<string>();
            stack.Push(rootFolder);

            while (stack.Count > 0)
            {
                string current = stack.Pop();
                try
                {
                    foreach (string dir in Directory.GetDirectories(current))
                        if (!SafeWalk.IsLinkFolder(dir)) stack.Push(dir);

                    foreach (string file in Directory.GetFiles(current).Where(f => !SafeWalk.IsLinkFile(f)))
                    {
                        try
                        {
                            long len = new FileInfo(file).Length;
                            if (len < minSizeBytes) continue;
                            if (!sizeGroups.TryGetValue(len, out var list))
                            {
                                list = new List<string>();
                                sizeGroups[len] = list;
                            }
                            list.Add(file);
                        }
                        catch { }
                    }
                }
                catch { }
            }

            // Stage 2: Hash only size-matching candidates with SHA-256
            int groupCounter = 1;
            foreach (var kvp in sizeGroups.Where(g => g.Value.Count > 1))
            {
                var hashGroups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (string file in kvp.Value)
                {
                    try
                    {
                        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        string hash = Convert.ToHexString(SHA256.HashData(fs));
                        if (!hashGroups.TryGetValue(hash, out var sameHashFiles))
                        {
                            sameHashFiles = new List<string>();
                            hashGroups[hash] = sameHashFiles;
                        }
                        sameHashFiles.Add(file);
                    }
                    catch { }
                }

                foreach (var hg in hashGroups.Where(h => h.Value.Count > 1))
                {
                    string gid = $"GRP-{groupCounter:000}";
                    groupCounter++;

                    for (int i = 0; i < hg.Value.Count; i++)
                    {
                        string path = hg.Value[i];
                        results.Add(new DuplicateFileItem
                        {
                            GroupId = gid,
                            FileName = Path.GetFileName(path),
                            FullPath = path,
                            SizeBytes = kvp.Key,
                            HashShort = hg.Key[..12],
                            Role = i == 0 ? "Original (Keep)" : "Duplicate",
                            // Copies inside Windows or a program's folders are normally needed.
                            IsSelected = i > 0 && !SafetyRules.IsProgramPath(path)
                        });
                    }
                }
            }

            return results;
        });
    }

    public (int DeletedCount, long FreedBytes) DeleteSelected(IEnumerable<DuplicateFileItem> items)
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
