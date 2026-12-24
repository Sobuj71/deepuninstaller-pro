using System.IO;
using System.Text.Json;

namespace DeepUninstaller.Services;

public sealed class UninstallHistoryEntry
{
    public string AppName { get; init; } = string.Empty;
    public string Publisher { get; init; } = string.Empty;
    public string Mode { get; init; } = "Normal";
    public DateTime CompletedUtc { get; init; } = DateTime.UtcNow;
    public int LeftoversQuarantined { get; init; }
    public string? RegistryBackupPath { get; init; }
}

// Keeps a list of completed uninstall operations, newest first.
public sealed class UninstallHistoryService
{
    private static readonly string HistoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DeepUninstaller",
        "uninstall-history.json");

    private static readonly object Gate = new();

    public List<UninstallHistoryEntry> GetAll()
    {
        lock (Gate)
        {
            if (!File.Exists(HistoryPath)) return new List<UninstallHistoryEntry>();
            try
            {
                return JsonSerializer.Deserialize<List<UninstallHistoryEntry>>(File.ReadAllText(HistoryPath))
                       ?? new List<UninstallHistoryEntry>();
            }
            catch
            {
                return new List<UninstallHistoryEntry>();
            }
        }
    }

    public void Add(UninstallHistoryEntry entry)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(HistoryPath)!);
                var list = GetAll();
                list.Insert(0, entry);
                File.WriteAllText(HistoryPath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // History is informational; never block an uninstall because of it.
            }
        }
    }
}
