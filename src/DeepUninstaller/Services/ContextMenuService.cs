using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class ContextMenuService
{
    private const string MenuKeyName = "DeepUninstallerPro";
    private const string MenuLabel = "Deep Uninstall with DeepUninstaller Pro";
    private static readonly string[] TargetRoots = [@"exefile\shell", @"lnkfile\shell"];

    public bool IsRegistered()
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"{TargetRoots[0]}\{MenuKeyName}");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public bool RegisterContextMenu()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return false;

        try
        {
            foreach (string rootPath in TargetRoots)
            {
                using var menuKey = Registry.ClassesRoot.CreateSubKey($@"{rootPath}\{MenuKeyName}");
                menuKey.SetValue(string.Empty, MenuLabel);
                menuKey.SetValue("Icon", $"\"{exePath}\",0");

                using var cmdKey = menuKey.CreateSubKey("command");
                cmdKey.SetValue(string.Empty, $"\"{exePath}\" --uninstall-path \"%1\"");
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool UnregisterContextMenu()
    {
        try
        {
            foreach (string rootPath in TargetRoots)
            {
                Registry.ClassesRoot.DeleteSubKeyTree($@"{rootPath}\{MenuKeyName}", throwOnMissingSubKey: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
