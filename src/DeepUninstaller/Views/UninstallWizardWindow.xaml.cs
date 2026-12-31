using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using DeepUninstaller.Models;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

public partial class UninstallWizardWindow : Window
{
    private readonly InstalledApp _app;
    private readonly bool _forcedMode;
    private readonly UninstallerService _uninstaller = new();
    private readonly LeftoverScannerService _scanner = new();
    private readonly QuarantineService _quarantine = new();
    private readonly ObservableCollection<LeftoverItem> _items = new();
    private readonly UninstallHistoryService _history = new();
    private string? _registryBackupPath;
    private IReadOnlyList<InstallFolder>? _installFolders;
    private bool _scanned;

    public bool CompletedSuccessfully { get; private set; }

    public UninstallWizardWindow(InstalledApp app, bool forcedMode = false)
    {
        InitializeComponent();
        AutoTranslate.Attach(this);
        WindowFit.FitToScreen(this, 920, 620, 720, 480);
        _app = app;
        // A Store app is always removed properly first: its data must not be moved while it is installed.
        _forcedMode = forcedMode && !app.IsUwpApp;
        LeftoversGrid.ItemsSource = _items;
        CmbScanLevel.SelectedIndex = (int)AppSettingsService.Current.ScanLevel;
        TxtSubtitle.Text = $"Target: {_app.DisplayName} ({_app.Publisher})";
        Loaded += async (_, _) => await RunWorkflowAsync();
    }

    private async Task RunWorkflowAsync()
    {
        Step1Status.Text = "Creating...";
        Mark(1, "now");
        bool rpOk = await _uninstaller.CreateSystemRestorePointAsync($"DeepUninstaller: {_app.DisplayName}");
        // Keep a registry backup of the program's own key before anything is removed.
        string? regBackup = _quarantine.BackupRegistryKeyBeforeUninstall(_app.DisplayName, _app.RegistryKeyPath);
        _registryBackupPath = regBackup;
        Step1Status.Text = (rpOk ? "Restore point ready" : "NO restore point") +
                           (regBackup is not null ? ", registry backed up" : "");
        Mark(1, rpOk ? "done" : "skip");
        if (!rpOk && Msg.Show(
                "Windows could not make a System Restore Point (System Protection may be off).\n\n" +
                "If something goes wrong there may be no way back. Continue anyway?",
                "No restore point", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            Close();
            return;
        }

        // Noted now: once the uninstaller has run, this information can be gone.
        var installFolders = await Task.Run(() => LeftoverScannerService.FindInstallFolders(_app));

        if (!_forcedMode)
        {
            Step2Status.Text = "Waiting for the program's uninstaller...";
            Mark(2, "now");
            bool removed = await _uninstaller.RunUninstallerAsync(_app, silentMode: false);
            if (!removed)
            {
                Step2Status.Text = "Not finished";
                Step3Status.Text = "Skipped";
                Step4Status.Text = "Skipped";
                Mark(2, "skip");
                TxtAnalysisSummary.Text =
                    $"{_app.DisplayName} is still installed, so no leftovers were scanned.\n" +
                    "The uninstaller was closed, cancelled or failed. Try again, or use Forced Uninstall.";
                string why = _uninstaller.LastFailureReason
                    ?? "The program's own uninstaller was closed, cancelled or failed.";
                Msg.Show(
                    $"{_app.DisplayName} is still installed.\n\n{why}\n\n" +
                    "Leftovers were not scanned. Try again, or use Forced Uninstall to remove it anyway.",
                    "DeepUninstaller Pro",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
            Step2Status.Text = "Completed";
            Mark(2, "done");
        }
        else
        {
            Step2Status.Text = "Bypassed (Forced)";
            Mark(2, "skip");
        }

        _installFolders = installFolders;
        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        CmbScanLevel.IsEnabled = false;
        BtnCleanFinish.IsEnabled = false;
        var level = (ScanLevel)Math.Max(0, CmbScanLevel.SelectedIndex);
        Step3Status.Text = "Scanning disk & registry...";
        Mark(3, "now");
        Mark(4, "wait");
        var leftovers = await _scanner.ScanLeftoversAsync(_app, level, _installFolders);
        _items.Clear();

        // Forced mode: also remove the program's entry from the Windows installed-programs list,
        // otherwise it keeps showing as installed. A .reg backup goes to the vault like any key.
        if (_forcedMode && UninstallerService.IsStillInstalled(_app))
        {
            _items.Add(new LeftoverItem
            {
                ItemType = LeftoverType.RegistryKey,
                Path = _app.RegistryKeyPath,
                Category = "Uninstall Entry",
                SizeBytes = 0,
                IsHighConfidence = true
            });
        }

        foreach (var item in leftovers)
        {
            if (!_items.Any(i => string.Equals(i.Path, item.Path, StringComparison.OrdinalIgnoreCase)))
                _items.Add(item);
        }

        Step3Status.Text = $"Found {_items.Count} items";
        Step4Status.Text = "Review Ready";
        Mark(3, "done");
        Mark(4, "now");

        long totalBytes = _items.Sum(i => i.SizeBytes);
        double totalMb = totalBytes / 1048576.0;
        TxtAnalysisSummary.Text =
            $"Detected {_items.Count} leftover items ({totalMb:0.0} MB).\n" +
            $"Registry keys: {_items.Count(i => i.ItemType == LeftoverType.RegistryKey)}\n" +
            $"Directories: {_items.Count(i => i.ItemType == LeftoverType.Directory)}\n" +
            $"Shortcuts: {_items.Count(i => i.ItemType == LeftoverType.Shortcut)}\n" +
            $"Startup, tasks, services: {_items.Count(i => i.ItemType is LeftoverType.StartupValue or LeftoverType.ScheduledTask or LeftoverType.Service)}";

        BtnCleanFinish.IsEnabled = true;
        CmbScanLevel.IsEnabled = true;
        _scanned = true;
    }

    // Colours a step's circle: working on it, done, passed over or still to come.
    private void Mark(int step, string state)
    {
        var dot = (Border)FindName($"Step{step}Dot");
        var mark = (TextBlock)FindName($"Step{step}Mark");
        dot.SetResourceReference(Border.BackgroundProperty, state switch
        {
            "now" => "AccentPrimary",
            "done" => "SuccessColor",
            _ => "BorderSubtle"
        });
        mark.Text = state == "done" ? "✓" : step.ToString();
        mark.SetResourceReference(TextBlock.ForegroundProperty, state is "now" or "done" ? "AccentText" : "TextSecondary");
    }

    private async void CmbScanLevel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbScanLevel.SelectedIndex < 0 || !IsLoaded) return;
        var settings = AppSettingsService.Load();
        settings.ScanLevel = (ScanLevel)CmbScanLevel.SelectedIndex;
        AppSettingsService.Save(settings);
        if (_scanned && CmbScanLevel.IsEnabled) await ScanAsync();
    }

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = true;
    }

    private void BtnDeselectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = false;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnCleanFinish_Click(object sender, RoutedEventArgs e)
    {
        int cleaned = _quarantine.QuarantineItems(_app.DisplayName, _items);
        _history.Add(new UninstallHistoryEntry
        {
            AppName = _app.DisplayName,
            Publisher = _app.Publisher ?? string.Empty,
            Mode = _forcedMode ? "Forced" : "Normal",
            LeftoversQuarantined = cleaned,
            RegistryBackupPath = _registryBackupPath
        });
        CompletedSuccessfully = true;
        string left = _quarantine.LastFailedCount > 0
            ? $"\n\n{_quarantine.LastFailedCount} item(s) were left in place because they could not be backed up or moved."
            : string.Empty;
        Msg.Show(
            $"Cleanup complete. {cleaned} leftover items were moved to the Quarantine Vault or the Recycle Bin, as set in Uninstall History settings.{left}",
            "DeepUninstaller Pro",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        Close();
    }
}
