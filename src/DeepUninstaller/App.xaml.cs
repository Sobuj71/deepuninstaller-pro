using System.Windows;
using DeepUninstaller.Security;

namespace DeepUninstaller;

public partial class App : Application
{
    public static string? PendingUninstallTargetPath { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        if (!IntegrityGuard.VerifyRuntimeEnvironment(out string reason))
        {
            MessageBox.Show(
                $"Security verification failed ({reason}). Application will exit.",
                "DeepUninstaller Pro - Integrity Guard",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            Shutdown(1);
            return;
        }

        for (int i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i].Equals("--uninstall-path", StringComparison.OrdinalIgnoreCase))
            {
                PendingUninstallTargetPath = e.Args[i + 1];
                break;
            }
        }

        base.OnStartup(e);
    }

    public static void ApplyTheme(string themeName)
    {
        var uri = new Uri($"Themes/{themeName}.xaml", UriKind.Relative);
        ResourceDictionary dict;
        try
        {
            dict = new ResourceDictionary { Source = uri };
        }
        catch (Exception)
        {
            // A theme file that no longer exists must not close the app.
            return;
        }
        if (Current.Resources.MergedDictionaries.Count > 0)
            Current.Resources.MergedDictionaries[0] = dict;
        else
            Current.Resources.MergedDictionaries.Add(dict);
    }

    public static void ApplyLanguage(string langCode)
    {
        var uri = new Uri($"Languages/{langCode}.xaml", UriKind.Relative);
        ResourceDictionary dict;
        try
        {
            dict = new ResourceDictionary { Source = uri };
        }
        catch (Exception)
        {
            return;
        }
        if (Current.Resources.MergedDictionaries.Count > 1)
            Current.Resources.MergedDictionaries[1] = dict;
        else
            Current.Resources.MergedDictionaries.Add(dict);
    }
}
