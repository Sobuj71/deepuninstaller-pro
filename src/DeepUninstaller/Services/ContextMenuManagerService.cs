using DeepUninstaller.Models;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class ContextMenuManagerService
{
    private static readonly (string Scope, string SubKey)[] Scopes =
    [
        ("All Files (*)", @"*\shell"),
        ("Folders (Directory)", @"Directory\shell"),
        ("Folder Background", @"Directory\Background\shell")
    ];

    public List<ContextMenuEntry> ScanShellEntries()
    {
        var entries = new List<ContextMenuEntry>();
        foreach (var (scope, subKey) in Scopes)
        {
            try
            {
                using var root = Registry.ClassesRoot.OpenSubKey(subKey);
                if (root is null) continue;

                foreach (string keyName in root.GetSubKeyNames())
                {
                    try
                    {
                        using var itemKey = root.OpenSubKey(keyName);
                        if (itemKey is null) continue;

                        string label = itemKey.GetValue(string.Empty) as string
                                       ?? itemKey.GetValue("MUIVerb") as string
                                       ?? keyName;

                        string cmd = string.Empty;
                        using (var cmdKey = itemKey.OpenSubKey("command"))
                        {
                            cmd = cmdKey?.GetValue(string.Empty) as string ?? string.Empty;
                        }

                        bool disabled = itemKey.GetValue("LegacyDisable") is not null;

                        entries.Add(new ContextMenuEntry
                        {
                            Scope = scope,
                            KeyName = keyName,
                            DisplayLabel = label,
                            Command = cmd,
                            RegistryPath = $@"{subKey}\{keyName}",
                            IsEnabled = !disabled
                        });
                    }
                    catch { }
                }
            }
            catch { }
        }

        return entries.OrderBy(e => e.Scope).ThenBy(e => e.DisplayLabel, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public bool ToggleEntry(ContextMenuEntry entry)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(entry.RegistryPath, writable: true);
            if (key is null) return false;

            if (entry.IsEnabled)
            {
                key.SetValue("LegacyDisable", string.Empty);
                entry.IsEnabled = false;
            }
            else
            {
                key.DeleteValue("LegacyDisable", throwOnMissingValue: false);
                entry.IsEnabled = true;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool DeleteEntry(ContextMenuEntry entry)
    {
        try
        {
            if (new QuarantineService().BackupRegistryKeyBeforeUninstall("Right-click: " + entry.DisplayLabel,
                    $@"HKEY_CLASSES_ROOT\{entry.RegistryPath}") is null)
                return false;
            Registry.ClassesRoot.DeleteSubKeyTree(entry.RegistryPath, throwOnMissingSubKey: false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
