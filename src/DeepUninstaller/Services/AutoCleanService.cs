using System.IO;

namespace DeepUninstaller.Services;

/// <summary>
/// Scheduled junk cleaning. It deletes old files from temp and cache folders only:
/// no drivers, services, registry or Windows Update files. Links and junctions are
/// never followed, so a shortcut inside a temp folder cannot lead it elsewhere.
/// </summary>
public static class AutoCleanService
{
    /// <summary>Files newer than this are kept, so running installers and open work are not touched.</summary>
    public static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);

    public static readonly int[] IntervalHours = [6, 24, 72, 168];

    public static IReadOnlyList<(string En, string Bn, string Path)> Targets()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return
        [
            ("Your temporary files", "আপনার অস্থায়ী (Temp) ফাইল", Path.GetTempPath()),
            ("Windows temporary files", "উইন্ডোজের অস্থায়ী ফাইল", Path.Combine(windows, "Temp")),
            ("Chrome cache", "Chrome-এর ক্যাশ", Path.Combine(local, @"Google\Chrome\User Data\Default\Cache\Cache_Data")),
            ("Edge cache", "Edge-এর ক্যাশ", Path.Combine(local, @"Microsoft\Edge\User Data\Default\Cache\Cache_Data")),
            ("Crash dumps", "ক্র্যাশ রিপোর্ট ফাইল", Path.Combine(local, "CrashDumps"))
        ];
    }

    public static bool IsDue(AppSettings s, DateTime nowUtc) =>
        s.AutoCleanEnabled &&
        (s.AutoCleanLastRunUtc is null
         || s.AutoCleanLastRunUtc > nowUtc // the PC clock was moved back
         || nowUtc - s.AutoCleanLastRunUtc >= TimeSpan.FromHours(Math.Max(IntervalHours[0], s.AutoCleanHours)));

    public static Task<(int Files, long Bytes)> RunAsync() => Task.Run(() =>
    {
        int files = 0;
        long bytes = 0;
        DateTime cutoff = DateTime.UtcNow - MinimumAge;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        foreach (var (_, _, path) in Targets())
        {
            if (!IsSafeRoot(path)) continue;
            // The app unpacks its own libraries under Temp\.net; leave those alone.
            string ownFiles = Path.Combine(Path.GetFullPath(path), ".net") + Path.DirectorySeparatorChar;
            try
            {
                foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", options))
                {
                    try
                    {
                        if (file.FullName.StartsWith(ownFiles, StringComparison.OrdinalIgnoreCase)) continue;
                        if (file.LastWriteTimeUtc > cutoff || file.CreationTimeUtc > cutoff) continue;
                        long length = file.Length;
                        file.Delete();
                        files++;
                        bytes += length;
                    }
                    catch { } // in use or protected: keep it
                }
            }
            catch { }
        }
        return (files, bytes);
    });

    // A wrongly set TEMP variable must never turn this into cleaning a drive or a profile.
    private static bool IsSafeRoot(string path)
    {
        try
        {
            var dir = new DirectoryInfo(Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar));
            if (!dir.Exists || dir.Parent is null) return false;
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            string name = dir.Name;
            bool looksTemporary = name.Equals("Temp", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Tmp", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Cache_Data", StringComparison.OrdinalIgnoreCase)
                || name.Equals("CrashDumps", StringComparison.OrdinalIgnoreCase)
                // Remote desktop sessions use numbered folders inside Temp.
                || dir.Parent.Name.Equals("Temp", StringComparison.OrdinalIgnoreCase);
            return looksTemporary;
        }
        catch
        {
            return false;
        }
    }
}
