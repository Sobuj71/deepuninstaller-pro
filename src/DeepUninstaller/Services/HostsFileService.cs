using System.IO;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class HostsFileService
{
    public const string HostsPath = @"C:\Windows\System32\drivers\etc\hosts";
    private const string MarkerStart = "# --- DeepUninstaller Pro Telemetry Block Start ---";
    private const string MarkerEnd = "# --- DeepUninstaller Pro Telemetry Block End ---";

    private static readonly string[] TelemetryDomains =
    [
        "vortex.data.microsoft.com",
        "vortex-win.data.microsoft.com",
        "telecommand.telemetry.microsoft.com",
        "oca.telemetry.microsoft.com",
        "sqm.telemetry.microsoft.com",
        "watson.telemetry.microsoft.com",
        "settings-sandbox.data.microsoft.com",
        "telemetry.appex.bing.net",
        "adservice.google.com",
        "pagead2.googlesyndication.com",
        "doubleclick.net",
        "stats.g.doubleclick.net"
    ];

    public string ReadRawHosts()
    {
        return File.Exists(HostsPath) ? File.ReadAllText(HostsPath) : string.Empty;
    }

    public List<HostsEntryItem> ParseEntries()
    {
        var list = new List<HostsEntryItem>();
        if (!File.Exists(HostsPath)) return list;

        foreach (string raw in File.ReadAllLines(HostsPath))
        {
            string line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("# ---")) continue;

            bool enabled = !line.StartsWith('#');
            string clean = enabled ? line : line.TrimStart('#').Trim();
            if (string.IsNullOrEmpty(clean)) continue;

            string comment = string.Empty;
            int hashIdx = clean.IndexOf('#');
            if (hashIdx >= 0)
            {
                comment = clean[(hashIdx + 1)..].Trim();
                clean = clean[..hashIdx].Trim();
            }

            var parts = clean.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && (parts[0].Contains('.') || parts[0].Contains(':')))
            {
                list.Add(new HostsEntryItem
                {
                    IpAddress = parts[0],
                    Domain = parts[1],
                    Comment = comment,
                    IsEnabled = enabled
                });
            }
        }

        return list;
    }

    public bool BackupHosts(out string backupPath)
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "DeepUninstaller",
            "HostsBackups");
        Directory.CreateDirectory(dir);
        backupPath = Path.Combine(dir, $"hosts_backup_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        try
        {
            if (File.Exists(HostsPath))
            {
                File.Copy(HostsPath, backupPath, overwrite: true);
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public bool SaveRawHosts(string content)
    {
        try
        {
            BackupHosts(out _);
            File.WriteAllText(HostsPath, content);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool ApplyTelemetryBlockList()
    {
        try
        {
            BackupHosts(out _);
            string current = RemoveTelemetryBlockSection(ReadRawHosts()).TrimEnd();
            var blockLines = new List<string> { "", MarkerStart };
            foreach (string domain in TelemetryDomains)
                blockLines.Add($"0.0.0.0 {domain}");
            blockLines.Add(MarkerEnd);
            blockLines.Add("");

            File.WriteAllText(HostsPath, current + Environment.NewLine + string.Join(Environment.NewLine, blockLines));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool RemoveTelemetryBlockList()
    {
        try
        {
            BackupHosts(out _);
            string cleaned = RemoveTelemetryBlockSection(ReadRawHosts());
            File.WriteAllText(HostsPath, cleaned);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string RemoveTelemetryBlockSection(string text)
    {
        int start = text.IndexOf(MarkerStart, StringComparison.Ordinal);
        int end = text.IndexOf(MarkerEnd, StringComparison.Ordinal);
        if (start >= 0 && end > start)
        {
            return (text[..start] + text[(end + MarkerEnd.Length)..]).TrimEnd() + Environment.NewLine;
        }
        return text;
    }
}
