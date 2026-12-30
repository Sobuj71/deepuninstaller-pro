using System.Diagnostics;
using System.IO;

namespace DeepUninstaller.Services;

/// <summary>Copies the installed third-party drivers into a folder with Windows' own pnputil.</summary>
public static class DriverBackupService
{
    public static async Task<(bool Ok, int Drivers, string Folder)> BackupAsync(string parentFolder)
    {
        string folder = Path.Combine(parentFolder, $"DriverBackup_{DateTime.Now:yyyyMMdd_HHmm}");
        try
        {
            Directory.CreateDirectory(folder);
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("/export-driver");
            psi.ArgumentList.Add("*");
            psi.ArgumentList.Add(folder);

            using var proc = Process.Start(psi);
            if (proc is null) return (false, 0, folder);
            await proc.WaitForExitAsync();

            int drivers = Directory.EnumerateFiles(folder, "*.inf", System.IO.SearchOption.AllDirectories).Count();
            if (drivers > 0)
                File.WriteAllText(Path.Combine(folder, "README.txt"),
                    "ড্রাইভার ফেরত আনার নিয়ম:\r\n" +
                    "1. Start বোতামে ডান ক্লিক করে \"Terminal (Admin)\" খুলুন।\r\n" +
                    "2. নিচের লাইনটি লিখে Enter দিন (ফোল্ডারের ঠিকানা এখনকারটা বসাবেন):\r\n\r\n" +
                    $"pnputil /add-driver \"{folder}\\*.inf\" /subdirs /install\r\n",
                    System.Text.Encoding.UTF8);
            return (proc.ExitCode == 0 && drivers > 0, drivers, folder);
        }
        catch
        {
            return (false, 0, folder);
        }
    }
}
