using System.IO;
using System.Text.Json;

namespace DeepUninstaller.Services;

public enum ScanLevel { Light, Moderate, Deep }

// User settings for uninstall behaviour, stored next to the history log.
public sealed class AppSettings
{
    // false (default): leftover folders go to the restorable Quarantine Vault.
    // true: leftover folders go to the Windows Recycle Bin.
    public bool DeleteToRecycleBin { get; set; }

    // Once per day, the first time the app starts, back up HKLM\SOFTWARE and HKCU\SOFTWARE.
    public bool DailyRegistryBackup { get; set; } = true;

    // "bn-BD" or "en-US".
    public string Language { get; set; } = "bn-BD";

    // How far the leftover search goes after an uninstall.
    public ScanLevel ScanLevel { get; set; } = ScanLevel.Deep;

    // Auto Clean stays off until the user turns it on.
    public bool AutoCleanEnabled { get; set; }
    public int AutoCleanHours { get; set; } = 24;
    public DateTime? AutoCleanLastRunUtc { get; set; }
    public int AutoCleanLastFiles { get; set; }
    public long AutoCleanLastBytes { get; set; }
}

public static class AppSettingsService
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DeepUninstaller",
        "settings.json");

    private static readonly object Gate = new();

    public static AppSettings Current => Load();

    public static AppSettings Load()
    {
        lock (Gate)
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            try
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }
    }

    public static void Save(AppSettings settings)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Settings are optional; ignore write failures.
            }
        }
    }
}
