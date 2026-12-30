using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using DeepUninstaller.Security;

namespace DeepUninstaller;

public partial class App : Application
{
    public static string? PendingUninstallTargetPath { get; private set; }

    // Keeps the mutex alive for the whole process lifetime.
    private static System.Threading.Mutex? _singleInstanceMutex;

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static void ActivateExistingInstance()
    {
        int myId = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
        {
            if (p.Id == myId || p.MainWindowHandle == IntPtr.Zero) continue;
            ShowWindow(p.MainWindowHandle, 9); // SW_RESTORE, in case it was minimised
            SetForegroundWindow(p.MainWindowHandle);
            break;
        }
    }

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

        // Opening the app again should bring the running window forward, not start a second copy.
        // A launch from the Explorer right-click menu (--uninstall-path) is always allowed through.
        bool fromContextMenu = e.Args.Any(a => a.Equals("--uninstall-path", StringComparison.OrdinalIgnoreCase));
        if (!fromContextMenu)
        {
            _singleInstanceMutex = new System.Threading.Mutex(true, @"Local\DeepUninstallerPro.SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                ActivateExistingInstance();
                Shutdown(0);
                return;
            }
        }

        for (int i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i].Equals("--uninstall-path", StringComparison.OrdinalIgnoreCase))
            {
                PendingUninstallTargetPath = e.Args[i + 1];
                break;
            }
        }

        EnsureCoreResources();
        ApplyLanguage(Services.AppSettingsService.Current.Language);
        base.OnStartup(e);
    }

    // The sidebar labels and colours come from the theme and language files.
    // If either one is missing from App.xaml (it happened once after an edit),
    // the menu shows empty rows, so load the defaults before the window opens.
    private static void EnsureCoreResources()
    {
        if (Current.TryFindResource("TextPrimary") is null)
        {
            try
            {
                Current.Resources.MergedDictionaries.Insert(0,
                    new ResourceDictionary { Source = new Uri("Themes/GlassDarkTheme.xaml", UriKind.Relative) });
            }
            catch (Exception) { }
        }
        if (Current.TryFindResource("StrNavPrograms") is null)
            ApplyLanguage("en-US");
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
        Services.Tr.Bangla = langCode == "bn-BD";
    }
}
