using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace DeepUninstaller.Services;

public sealed class VirusTotalScannerService
{
    public async Task<(bool Success, string Sha256, string Message)> ComputeAndOpenVirusTotalAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return (false, string.Empty, "Executable file not found or protected by Windows.");

        try
        {
            string sha256 = await Task.Run(() =>
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            });

            string vtUrl = $"https://www.virustotal.com/gui/file/{sha256}";
            Process.Start(new ProcessStartInfo(vtUrl) { UseShellExecute = true });

            return (true, sha256, $"Opened VirusTotal report for SHA-256: {sha256}");
        }
        catch (Exception ex)
        {
            return (false, string.Empty, $"Could not hash file: {ex.Message}");
        }
    }
}
