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
    // Updates come from the newest GitHub Release of this public repository.
    // The old Cloudflare site (deepuninstaller-pro.pages.dev) was removed, so it is no longer used.
    private const string LatestReleaseApi = "https://api.github.com/repos/Sobuj71/deepuninstaller-pro/releases/latest";
    // Plain release downloads: no hourly limit, unlike the API (60 checks per hour for each internet address).
    private const string DownloadBase = "https://github.com/Sobuj71/deepuninstaller-pro/releases";
    private const string SetupAssetName = "DeepUninstallerPro-Setup.exe";
    private const string ManifestAssetName = "version.json";
    private static readonly HttpClient Http = CreateClient();

    // Set once an update has been downloaded and its SHA-256 has been verified.
    public string? ReadyInstallerPath { get; private set; }
    public string? ReadyVersion { get; private set; }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeepUninstallerPro-Updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.8.0";

    public async Task<(bool UpdateAvailable, UpdateManifest? Manifest, string Message)> CheckForUpdateAsync()
    {
        var direct = await ReadLatestManifestAsync();
        if (direct is not null) return Compare(direct);

        try
        {
            using var response = await Http.GetAsync(LatestReleaseApi);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return (false, null, "No published release was found yet.");
            if ((int)response.StatusCode == 403 || (int)response.StatusCode == 429)
                return (false, null, "GitHub is limiting update checks right now. Please try again in an hour.");
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            string version = tag.TrimStart('v', 'V');

            string? setupUrl = null, manifestUrl = null, digest = null;
            long setupSize = 0;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    string url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                    if (name.Equals(SetupAssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        setupUrl = url;
                        setupSize = a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var v) ? v : 0;
                        if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                            digest = d.GetString();
                    }
                    else if (name.Equals(ManifestAssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        manifestUrl = url;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(setupUrl))
                return (false, null, $"You are running v{CurrentVersion}. The latest release has no installer attached yet.");

            var manifest = new UpdateManifest
            {
                version = version,
                fileName = SetupAssetName,
                downloadUrl = setupUrl,
                sizeMB = setupSize > 0 ? Math.Round(setupSize / 1048576.0, 2).ToString("0.##") : "0",
                sha256 = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? digest["sha256:".Length..]
                    : string.Empty
            };

            // version.json from the same release carries the SHA-256 the build computed.
            if (!string.IsNullOrWhiteSpace(manifestUrl))
            {
                try
                {
                    string json = await Http.GetStringAsync(manifestUrl);
                    var built = JsonSerializer.Deserialize<UpdateManifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (built is not null && !string.IsNullOrWhiteSpace(built.sha256))
                        manifest.sha256 = built.sha256;
                    if (built is not null && !string.IsNullOrWhiteSpace(built.releaseDate))
                        manifest.releaseDate = built.releaseDate;
                }
                catch (Exception)
                {
                    // The GitHub digest (if any) is still used.
                }
            }

            return Compare(manifest);
        }
        catch (Exception ex)
        {
            return (false, null, $"Update check failed: {ex.Message}");
        }
    }

    private static (bool, UpdateManifest?, string) Compare(UpdateManifest manifest) =>
        IsNewerVersion(manifest.version, CurrentVersion)
            ? (true, manifest, $"New version v{manifest.version} available ({manifest.sizeMB} MB).")
            : (false, manifest, $"You are running the latest version (v{CurrentVersion}).");

    // version.json of the newest release. Null when it cannot be read or is incomplete.
    private static async Task<UpdateManifest?> ReadLatestManifestAsync()
    {
        try
        {
            string json = await Http.GetStringAsync($"{DownloadBase}/latest/download/{ManifestAssetName}");
            var m = JsonSerializer.Deserialize<UpdateManifest>(json.TrimStart('\uFEFF'), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (m is null || !Version.TryParse(m.version, out _) || m.sha256?.Trim().Length != 64) return null;
            m.fileName = SetupAssetName;
            m.downloadUrl = $"{DownloadBase}/download/v{m.version}/{SetupAssetName}";
            return m;
        }
        catch
        {
            return null;
        }
    }

    // Downloads the installer for a newer release and verifies its SHA-256.
    // It does not run the installer; call InstallReadyUpdate() for that.
    public async Task<(bool Success, string Message)> DownloadUpdateAsync(
        UpdateManifest manifest,
        IProgress<int>? progress = null)
    {
        try
        {
            string downloadUrl = manifest.downloadUrl;
            if (!downloadUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                return (false, "Update download failed: the release has no valid installer link.");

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

            // A release without a matching SHA-256 is never installed.
            if (!MatchesHash(tempInstaller, manifest.sha256))
            {
                File.Delete(tempInstaller);
                return (false, "SHA-256 verification failed. Downloaded file was discarded for security.");
            }

            _readyHash = manifest.sha256;
            ReadyInstallerPath = tempInstaller;
            ReadyVersion = manifest.version;
            return (true, $"Update v{manifest.version} downloaded and verified.");
        }
        catch (Exception ex)
        {
            return (false, $"Update download failed: {ex.Message}");
        }
    }

    // Runs the downloaded installer silently. The installer closes this app and restarts the update.
    public (bool Success, string Message) InstallReadyUpdate()
    {
        if (string.IsNullOrWhiteSpace(ReadyInstallerPath) || !File.Exists(ReadyInstallerPath))
            return (false, "No downloaded update is ready to install.");

        try
        {
            // The file waits in Temp, so check again that it was not swapped.
            if (!MatchesHash(ReadyInstallerPath, _readyHash))
                return (false, "The downloaded installer has changed, so it was not run. Check for updates again.");

            Process.Start(new ProcessStartInfo
            {
                FileName = ReadyInstallerPath,
                Arguments = "/SILENT /CLOSEAPPLICATIONS",
                UseShellExecute = true,
                Verb = "runas"
            });
            return (true, "Installer launched. Application will now close to complete the update.");
        }
        catch (Exception ex)
        {
            return (false, $"Could not start the installer: {ex.Message}");
        }
    }

    private string _readyHash = string.Empty;

    private static bool MatchesHash(string path, string expected)
    {
        if (string.IsNullOrWhiteSpace(expected)) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public async Task<(bool Success, string Message)> DownloadAndInstallUpdateAsync(
        UpdateManifest manifest,
        IProgress<int>? progress = null)
    {
        var (ok, msg) = await DownloadUpdateAsync(manifest, progress);
        if (!ok) return (false, msg);
        return InstallReadyUpdate();
    }

    private static bool IsNewerVersion(string remote, string local)
    {
        if (Version.TryParse(remote, out var r) && Version.TryParse(local, out var l))
            return r > l;
        return false;
    }
}
