using System.Windows;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

public partial class HistoryWindow : Window
{
    private sealed class HistoryRow
    {
        public string AppName { get; init; } = string.Empty;
        public string Publisher { get; init; } = string.Empty;
        public string Mode { get; init; } = string.Empty;
        public string Completed { get; init; } = string.Empty;
        public string Leftovers { get; init; } = string.Empty;
        public string Backup { get; init; } = string.Empty;
    }

    private readonly UninstallHistoryService _history = new();

    public HistoryWindow()
    {
        InitializeComponent();
        AutoTranslate.Attach(this);
        WindowFit.FitToScreen(this, 860, 560, 700, 460);

        GridHistory.ItemsSource = _history.GetAll()
            .Select(e => new HistoryRow
            {
                AppName = e.AppName,
                Publisher = e.Publisher,
                Mode = e.Mode,
                Completed = e.CompletedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                Leftovers = e.LeftoversQuarantined.ToString(),
                Backup = string.IsNullOrEmpty(e.RegistryBackupPath) ? "None" : "Saved in vault"
            })
            .ToList();

        var settings = AppSettingsService.Load();
        ChkRecycleBin.IsChecked = settings.DeleteToRecycleBin;
        ChkDailyBackup.IsChecked = settings.DailyRegistryBackup;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var settings = AppSettingsService.Load();
        settings.DeleteToRecycleBin = ChkRecycleBin.IsChecked == true;
        settings.DailyRegistryBackup = ChkDailyBackup.IsChecked == true;
        AppSettingsService.Save(settings);
        TxtStatus.Text = "Settings saved.";
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
