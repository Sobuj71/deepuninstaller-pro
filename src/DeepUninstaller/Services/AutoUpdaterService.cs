using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class AutoUpdaterService
{
    private const string BaseSiteUrl = "https://deepuninstaller-pro.pages.dev";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.4.0";

    public async Task<(bool UpdateAvailable, UpdateManifest? Manifest, string Message)> CheckForUpdateAsync()
    {
        try
        {
            string url = $"{BaseSiteUrl}/version.json?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            string json = await Http.GetStringAsync(url);
            var manifest = JsonSerializer.Deserialize<UpdateManifest>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (manifest is null || string.IsNullOrWhiteSpace(manifest.version))
                return (false, null, "Invalid update manifest received.");

            bool newer = IsNewerVersion(manifest.version, CurrentVersion);
            return newer
                ? (true, manifest, $"New version v{manifest.version} available ({manifest.sizeMB} MB).")
                : (false, manifest, $"You are running the latest version (v{CurrentVersion}).");
        }
        catch (Exception ex)
        {
            return (false, null, $"Update check failed: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message)> DownloadAndInstallUpdateAsync(
        UpdateManifest manifest,
        IProgress<int>? progress = null)
    {
        try
        {
            string downloadUrl = manifest.downloadUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? manifest.downloadUrl
                : $"{BaseSiteUrl}{manifest.downloadUrl}";

            string tempInstaller = Path.Combine(Path.GetTempPath(), $"DeepUninstallerPro-Setup-{manifest.version}.exe");

            using var response = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            long totalBytes = response.Content.Headers.ContentLength ?? -1;
            await using var contentStream = await response.Content.ReadAsStreamAsync();
            await using (var fs = new FileStream(tempInstaller, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                byte[] buffer = new byte[81920];
                long readTotal = 0;
                int bytesRead;
                while ((bytesRead = await contentStream.ReadAsync(buffer)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, bytesRead));
                    readTotal += bytesRead;
                    if (totalBytes > 0)
                        progress?.Report((int)((readTotal * 100) / totalBytes));
                }
            }

            // Verify SHA-256 if provided
            if (!string.IsNullOrWhiteSpace(manifest.sha256) &&
                !manifest.sha256.StartsWith("PENDING", StringComparison.OrdinalIgnoreCase))
            {
                await using var checkStream = File.OpenRead(tempInstaller);
                string actualHash = Convert.ToHexString(await SHA256.HashDataAsync(checkStream));
                if (!actualHash.Equals(manifest.sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(tempInstaller);
                    return (false, "SHA-256 verification failed. Downloaded file was discarded for security.");
                }
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = tempInstaller,
                Arguments = "/SILENT /CLOSEAPPLICATIONS",
                UseShellExecute = true,
                Verb = "runas"
            });

            return (true, "Installer launched. Application will now close to complete the update.");
        }
        catch (Exception ex)
        {
            return (false, $"Update download failed: {ex.Message}");
        }
    }

    private static bool IsNewerVersion(string remote, string local)
    {
        if (Version.TryParse(remote, out var r) && Version.TryParse(local, out var l))
            return r > l;
        return !string.Equals(remote, local, StringComparison.OrdinalIgnoreCase);
    }
}
