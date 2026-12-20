using System.Diagnostics;
using System.IO;
using System.Windows;
using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class TracksCleanerService
{
    public List<TrackItem> ScanTracks()
    {
        var items = new List<TrackItem>
        {
            new()
            {
                Id = "recent",
                Name = "Windows Recent Files History",
                Description = "Shortcuts to recently opened documents and folders",
                ItemCount = CountFilesSafe(Environment.GetFolderPath(Environment.SpecialFolder.Recent)),
                Safety = "Safe"
            },
            new()
            {
                Id = "runmru",
                Name = "Run Dialog History (Win+R)",
                Description = "Command history stored in HKCU\\...\\Explorer\\RunMRU",
                ItemCount = CountRegValuesSafe(@"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU"),
                Safety = "Safe"
            },
            new()
            {
                Id = "searchmru",
                Name = "File Explorer Search History",
                Description = "Typed search queries in Explorer (WordWheelQuery)",
                ItemCount = CountRegValuesSafe(@"Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery"),
                Safety = "Safe"
            },
            new()
            {
                Id = "typedpaths",
                Name = "Explorer Address Bar Typed Paths",
                Description = "Manually entered folder paths in Explorer",
                ItemCount = CountRegValuesSafe(@"Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths"),
                Safety = "Safe"
            },
            new()
            {
                Id = "clipboard",
                Name = "Windows Clipboard Buffer",
                Description = "Clears text/images currently held in system clipboard",
                ItemCount = 1,
                Safety = "Safe"
            },
            new()
            {
                Id = "dnscache",
                Name = "Windows DNS Resolver Cache",
                Description = "Flushes cached domain lookups via ipconfig /flushdns",
                ItemCount = 1,
                Safety = "Safe"
            }
        };

        return items;
    }

    public async Task<int> CleanSelectedTracksAsync(IEnumerable<TrackItem> items)
    {
        int cleanedCategories = 0;
        foreach (var item in items.Where(i => i.IsSelected))
        {
            switch (item.Id)
            {
                case "recent":
                    ClearFolderFiles(Environment.GetFolderPath(Environment.SpecialFolder.Recent));
                    cleanedCategories++;
                    break;
                case "runmru":
                    ClearRegistryValues(@"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU");
                    cleanedCategories++;
                    break;
                case "searchmru":
                    ClearRegistryValues(@"Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery");
                    cleanedCategories++;
                    break;
                case "typedpaths":
                    ClearRegistryValues(@"Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths");
                    cleanedCategories++;
                    break;
                case "clipboard":
                    Application.Current?.Dispatcher.Invoke(() => { try { Clipboard.Clear(); } catch { } });
                    cleanedCategories++;
                    break;
                case "dnscache":
                    await FlushDnsAsync();
                    cleanedCategories++;
                    break;
            }
        }
        return cleanedCategories;
    }

    private static int CountFilesSafe(string dir)
    {
        try { return Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0; }
        catch { return 0; }
    }

    private static int CountRegValuesSafe(string subKey)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey);
            return key?.GetValueNames().Length ?? 0;
        }
        catch { return 0; }
    }

    private static void ClearFolderFiles(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (string f in Directory.GetFiles(dir))
        {
            try { File.Delete(f); } catch { }
        }
    }

    private static void ClearRegistryValues(string subKey)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: true);
            if (key is null) return;
            foreach (string name in key.GetValueNames())
            {
                try { key.DeleteValue(name, false); } catch { }
            }
        }
        catch { }
    }

    private static async Task FlushDnsAsync()
    {
        try
        {
            var psi = new ProcessStartInfo("ipconfig.exe", "/flushdns")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is not null) await proc.WaitForExitAsync();
        }
        catch { }
    }
}
