using System.IO;
using System.Security.Cryptography;
using DeepUninstaller.Security;

namespace DeepUninstaller.Services;

public sealed class FileShredderService
{
    public async Task<(int ShreddedFiles, int FailedFiles)> ShredPathAsync(string targetPath, int passes = 3)
    {
        return await Task.Run(() =>
        {
            int shredded = 0;
            int failed = 0;

            if (SafetyRules.IsSystemPath(targetPath)) return (0, 1);

            // A link is only removed itself. What it points to is never overwritten.
            if (File.Exists(targetPath) && SafeWalk.IsLinkFile(targetPath))
            {
                try { File.Delete(targetPath); shredded++; } catch { failed++; }
            }
            else if (Directory.Exists(targetPath) && SafeWalk.IsLinkFolder(targetPath))
            {
                try { Directory.Delete(targetPath); shredded++; } catch { failed++; }
            }
            else if (File.Exists(targetPath))
            {
                if (ShredSingleFile(targetPath, passes)) shredded++;
                else failed++;
            }
            else if (Directory.Exists(targetPath))
            {
                if (!PathSafetyGuard.IsSafeDirectoryToDelete(targetPath))
                    return (0, 1);

                foreach (var file in SafeWalk.Files(targetPath))
                {
                    if (ShredSingleFile(file.FullName, passes)) shredded++;
                    else failed++;
                }

                try { SafeWalk.DeleteTree(targetPath); } catch { }
            }

            return (shredded, failed);
        });
    }

    private static bool ShredSingleFile(string filePath, int passes)
    {
        try
        {
            File.SetAttributes(filePath, FileAttributes.Normal);
            long length = new FileInfo(filePath).Length;
            byte[] buffer = new byte[65536];

            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    fs.Position = 0;
                    long remaining = length;

                    while (remaining > 0)
                    {
                        int chunk = (int)Math.Min(buffer.Length, remaining);
                        if (pass == 0)
                            Array.Fill(buffer, (byte)0x00, 0, chunk);
                        else if (pass == 1)
                            Array.Fill(buffer, (byte)0xFF, 0, chunk);
                        else
                            RandomNumberGenerator.Fill(buffer.AsSpan(0, chunk));

                        fs.Write(buffer, 0, chunk);
                        remaining -= chunk;
                    }
                    fs.Flush(flushToDisk: true);
                }

                fs.SetLength(0);
            }

            // Obscure original filename before deletion
            string dir = Path.GetDirectoryName(filePath) ?? string.Empty;
            string randomPath = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
            File.Move(filePath, randomPath);
            File.Delete(randomPath);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
