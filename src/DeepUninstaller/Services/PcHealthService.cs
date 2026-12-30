using System.IO;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class PcHealthService
{
    private readonly JunkCleanerService _junk = new();
    private readonly StartupManagerService _startup = new();
    private readonly TracksCleanerService _tracks = new();

    public async Task<HealthReport> RunQuickHealthScanAsync()
    {
        var junkCats = await _junk.ScanJunkAsync();
        var startups = _startup.GetStartupItems();
        var tracks = _tracks.ScanTracks();
        var brokenShortcuts = await Task.Run(FindBrokenShortcuts);

        long junkBytes = junkCats.Sum(c => c.SizeBytes);
        int junkFiles = junkCats.Sum(c => c.ItemCount);
        int trackCount = tracks.Sum(t => t.ItemCount);

        int penalty = 0;
        if (junkBytes > 500 * 1048576L) penalty += 20;
        else if (junkBytes > 100 * 1048576L) penalty += 10;

        if (startups.Count > 12) penalty += 15;
        else if (startups.Count > 6) penalty += 8;

        if (brokenShortcuts.Count > 0) penalty += Math.Min(15, brokenShortcuts.Count * 3);
        if (trackCount > 25) penalty += 10;

        return new HealthReport
        {
            Score = Math.Max(35, 100 - penalty),
            JunkBytes = junkBytes,
            JunkFilesCount = junkFiles,
            StartupCount = startups.Count,
            BrokenShortcutCount = brokenShortcuts.Count,
            TrackEntriesCount = trackCount,
            BrokenShortcutPaths = brokenShortcuts
        };
    }

    public async Task<string> FixAllHealthIssuesAsync(HealthReport report)
    {
        var junkCats = await _junk.ScanJunkAsync();
        var (deletedJunk, freedBytes) = await _junk.CleanSelectedAsync(junkCats);

        var tracks = _tracks.ScanTracks();
        foreach (var t in tracks.Where(t => t.Id == "clipboard")) t.IsSelected = false;
        int cleanedTracks = await _tracks.CleanSelectedTracksAsync(tracks);

        int removedShortcuts = 0;
        foreach (string lnk in report.BrokenShortcutPaths)
        {
            try
            {
                if (File.Exists(lnk))
                {
                    File.Delete(lnk);
                    removedShortcuts++;
                }
            }
            catch { }
        }

        return $"Health Fix Complete: Cleaned {deletedJunk:N0} junk files ({freedBytes / 1048576.0:0.0} MB freed), cleared {cleanedTracks} privacy track categories, and removed {removedShortcuts} broken shortcuts.";
    }

    private static List<string> FindBrokenShortcuts()
    {
        var broken = new List<string>();
        string[] dirs =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        ];

        foreach (string dir in dirs.Where(Directory.Exists))
        {
            try
            {
                foreach (var lnk in SafeWalk.Files(dir, "*.lnk"))
                {
                    try
                    {
                        if (lnk.Length == 0) broken.Add(lnk.FullName);
                    }
                    catch { }
                }
            }
            catch { }
        }

        return broken;
    }
}
