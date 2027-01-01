using System.IO;
using System.Management;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DeepUninstaller.Security;

public sealed class LicensePayload
{
    public string LicenseKey { get; set; } = string.Empty;
    public string Owner { get; set; } = "Community Edition";
    public string Tier { get; set; } = "Free";
    public string HardwareId { get; set; } = "*";
    public DateTime ExpiresUtc { get; set; } = DateTime.UtcNow.AddYears(10);
    public bool IsActivated { get; set; }
}

public sealed class ActivationResponse
{
    public bool Valid { get; set; }
    public string Message { get; set; } = string.Empty;
    public LicensePayload? License { get; set; }
    public string? SignedToken { get; set; }
}

public static class LicenseVerifier
{
    // Replace with your deployed Cloudflare Worker URL after running `wrangler deploy` in license-server/
    public const string LicenseApiBaseUrl = "https://deepuninstaller-license.workers.dev";

    // Replace with your generated RSA-2048 Public Key PEM from scripts/generate-rsa-keys.ps1
    private const string EmbeddedPublicKeyPem =
        "-----BEGIN PUBLIC KEY-----\n" +
        "REPLACE_WITH_YOUR_GENERATED_RSA_2048_PUBLIC_KEY_PEM\n" +
        "-----END PUBLIC KEY-----";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static readonly string LicenseStorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DeepUninstaller",
        "license.dat");

    public static string GetMachineHardwareId()
    {
        var sb = new StringBuilder();
        try
        {
            using var cpuSearcher = new ManagementObjectSearcher("SELECT ProcessorId FROM Win32_Processor");
            foreach (ManagementObject obj in cpuSearcher.Get())
            {
                sb.Append(obj["ProcessorId"]?.ToString());
                break;
            }

            using var boardSearcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BaseBoard");
            foreach (ManagementObject obj in boardSearcher.Get())
            {
                sb.Append('|').Append(obj["SerialNumber"]?.ToString());
                break;
            }
        }
        catch
        {
            sb.Append(Environment.MachineName).Append('|').Append(Environment.ProcessorCount);
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash)[..24];
    }

    // Online license checks are turned off. The app makes no license-server requests.
    private const bool OnlineLicenseCheckEnabled = false;

    public static async Task<(bool Success, string Message, LicensePayload? Payload)> ActivateOnlineAsync(string licenseKey)
    {
        if (!OnlineLicenseCheckEnabled)
            return (false, "Online license check is turned off in this version. No license server is contacted.", null);

        if (string.IsNullOrWhiteSpace(licenseKey))
            return (false, "Enter a valid license key.", null);

        try
        {
            var body = new
            {
                licenseKey = licenseKey.Trim().ToUpperInvariant(),
                hwid = GetMachineHardwareId(),
                machineName = Environment.MachineName
            };

            using var res = await Http.PostAsJsonAsync($"{LicenseApiBaseUrl}/api/activate", body);
            var data = await res.Content.ReadFromJsonAsync<ActivationResponse>(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (data is null)
                return (false, "Invalid response from license server.", null);

            if (!data.Valid || data.License is null)
                return (false, string.IsNullOrWhiteSpace(data.Message) ? "License activation failed." : data.Message, null);

            data.License.IsActivated = true;

            string toStore = !string.IsNullOrWhiteSpace(data.SignedToken)
                ? data.SignedToken
                : JsonSerializer.Serialize(data.License);

            SaveProtectedLicense(toStore);
            return (true, data.Message, data.License);
        }
        catch (Exception ex)
        {
            return (false, $"Could not reach license server: {ex.Message}", null);
        }
    }

    public static bool VerifySignedLicense(string signedToken, out LicensePayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(signedToken) || !signedToken.Contains('.'))
            return false;

        try
        {
            string[] parts = signedToken.Trim().Split('.');
            if (parts.Length != 2) return false;

            byte[] dataBytes = Convert.FromBase64String(parts[0]);
            byte[] signatureBytes = Convert.FromBase64String(parts[1]);

            using var rsa = RSA.Create();
            rsa.ImportFromPem(EmbeddedPublicKeyPem);

            if (!rsa.VerifyData(dataBytes, signatureBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                return false;

            payload = JsonSerializer.Deserialize<LicensePayload>(Encoding.UTF8.GetString(dataBytes), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (payload is null || !IsPayloadValid(payload, DateTime.UtcNow, GetMachineHardwareId))
                return false;

            payload.IsActivated = true;
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static bool IsPayloadValid(
        LicensePayload? payload,
        DateTime utcNow,
        Func<string> getMachineHardwareId)
    {
        if (payload is null || payload.ExpiresUtc < utcNow)
            return false;

        return string.Equals(payload.HardwareId, "*", StringComparison.Ordinal) ||
               string.Equals(payload.HardwareId, getMachineHardwareId(), StringComparison.OrdinalIgnoreCase);
    }

    public static LicensePayload GetCurrentLicenseStatus()
    {
        string? stored = LoadProtectedLicense();
        if (string.IsNullOrWhiteSpace(stored))
            return new LicensePayload { Owner = "Unlicensed", Tier = "Community", IsActivated = false };

        if (stored.Contains('.') && VerifySignedLicense(stored, out var signedPayload) && signedPayload is not null)
            return signedPayload;

        try
        {
            var local = JsonSerializer.Deserialize<LicensePayload>(stored, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (local is not null &&
                local.ExpiresUtc >= DateTime.UtcNow &&
                (local.HardwareId == "*" || string.Equals(local.HardwareId, GetMachineHardwareId(), StringComparison.OrdinalIgnoreCase)))
            {
                local.IsActivated = true;
                return local;
            }
        }
        catch { }

        return new LicensePayload { Owner = "Expired / Invalid", Tier = "Community", IsActivated = false };
    }

    public static void SaveProtectedLicense(string rawData)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LicenseStorePath)!);
        byte[] raw = Encoding.UTF8.GetBytes(rawData);
        byte[] encrypted = ProtectedData.Protect(raw, null, DataProtectionScope.LocalMachine);
        File.WriteAllBytes(LicenseStorePath, encrypted);
    }

    public static string? LoadProtectedLicense()
    {
        if (!File.Exists(LicenseStorePath)) return null;
        try
        {
            byte[] encrypted = File.ReadAllBytes(LicenseStorePath);
            byte[] raw = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.LocalMachine);
            return Encoding.UTF8.GetString(raw);
        }
        catch
        {
            return null;
        }
    }

    public static void ClearLocalLicense()
    {
        try
        {
            if (File.Exists(LicenseStorePath)) File.Delete(LicenseStorePath);
        }
        catch { }
    }
}
