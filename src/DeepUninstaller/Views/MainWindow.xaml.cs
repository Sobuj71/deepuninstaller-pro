using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using DeepUninstaller.Services;
using Microsoft.Win32;

namespace DeepUninstaller.Views;

public partial class MainWindow : Window
{
    private readonly AppScannerService _appScanner = new();
    private readonly UninstallerService _uninstaller = new();
    private readonly WindowsUpdateService _winUpdate = new();
    private readonly ObservableCollection<WinUpdateItem> _winUpdateItems = new();
    private readonly ObservableCollection<MissingDriverItem> _missingDrivers = new();
    private readonly ObservableCollection<CatalogDriverItem> _catalogDrivers = new();
    private bool _winUpdateBusy;
    private readonly LeftoverScannerService _leftoverScanner = new();
    private readonly QuarantineService _quarantine = new();
    private readonly JunkCleanerService _junkCleaner = new();
    private readonly StartupManagerService _startupManager = new();
    private readonly DebloaterService _debloater = new();
    private readonly WingetUpdaterService _winget = new();
    private readonly BrowserExtensionService _extensions = new();
    private readonly StorageMapService _storageMap = new();
    private readonly InstallMonitorService _installMonitor = new();
    private readonly AutoUpdaterService _updater = new();
    private readonly System.Windows.Threading.DispatcherTimer _loadTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    private bool _updateBusy;
    private string? _promptedUpdateVersion;
    private readonly DeepUninstaller.Services.ContextMenuService _contextMenu = new();
    private readonly FileShredderService _shredder = new();
    private readonly DuplicateFinderService _dupFinder = new();

    // v2.5 New Services
    private readonly PcHealthService _pcHealth = new();
    private readonly CleanReinstallService _cleanReinstall = new();
    private readonly FileUnlockerService _fileUnlocker = new();
    private readonly BackgroundResidualMonitorService _residualMonitor = new();
    private readonly TracksCleanerService _tracksCleaner = new();
    private readonly ContextMenuManagerService _contextMenuManager = new();
    private readonly DriverCleanerService _driverCleaner = new();
    private readonly LargeFileFinderService _largeFileFinder = new();
    private readonly AppExportService _appExport = new();
    private readonly NetworkGuardService _networkGuard = new();
    private readonly PrivacyGuardService _privacyGuard = new();
    private readonly VirusTotalScannerService _virusTotal = new();
    private readonly RestorePointManagerService _restoreManager = new();
    private readonly HostsFileService _hostsService = new();

    private List<InstalledApp> _allDesktopApps = new();
    private List<InstalledApp> _allUwpApps = new();
    private bool _showingUwp;
    private HealthReport? _lastHealthReport;

    private readonly ObservableCollection<InstalledApp> _displayedApps = new();
    private string _chipFilter = "All";
    private readonly ObservableCollection<JunkCategory> _junkItems = new();
    private readonly ObservableCollection<BloatwareItem> _bloatItems = new();
    private readonly ObservableCollection<WingetUpdateItem> _wingetItems = new();
    private readonly ObservableCollection<ShredderTargetItem> _shredItems = new();
    private readonly ObservableCollection<DuplicateFileItem> _dupItems = new();
    private readonly ObservableCollection<TrackItem> _trackItems = new();
    private readonly ObservableCollection<DriverPackageItem> _driverItems = new();
    private readonly ObservableCollection<LargeFileItem> _largeFileItems = new();

    public MainWindow()
    {
        InitializeComponent();
        AutoTranslate.Attach(this);
        WindowFit.FitToScreen(this, 1040, 680, 900, 560);
        TxtStatusVersion.Text = $"v{AutoUpdaterService.CurrentVersion}  •  Ready";
        SystemLoadService.ReadCpuPercent();
        _loadTimer.Tick += (_, _) => UpdateSystemLoad();
        _loadTimer.Start();
        UpdateSystemLoad();
        WinUpdatesGrid.ItemsSource = _winUpdateItems;
        MissingDriversGrid.ItemsSource = _missingDrivers;
        CatalogDriversGrid.ItemsSource = _catalogDrivers;
        AppsGrid.ItemsSource = _displayedApps;
        JunkGrid.ItemsSource = _junkItems;
        DebloatGrid.ItemsSource = _bloatItems;
        WingetGrid.ItemsSource = _wingetItems;
        ShredderGrid.ItemsSource = _shredItems;
        DuplicatesGrid.ItemsSource = _dupItems;
        TracksGrid.ItemsSource = _trackItems;
        DriversGrid.ItemsSource = _driverItems;
        LargeFilesGrid.ItemsSource = _largeFileItems;

        string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        TxtDupFolder.Text = Path.Combine(userHome, "Downloads");
        TxtLargeFolder.Text = userHome;

        _installMonitor.EventLogged += line =>
        {
            Dispatcher.Invoke(() =>
            {
                MonitorLogList.Items.Insert(0, $"{DateTime.Now:HH:mm:ss} {line}");
                if (MonitorLogList.Items.Count > 300) MonitorLogList.Items.RemoveAt(300);
            });
        };

        _residualMonitor.ExternalUninstallDetected += removedApp =>
        {
            Dispatcher.Invoke(() =>
            {
                var ask = Msg.Show(
                    $"External uninstall detected for '{removedApp.DisplayName}'.\n\nWould you like to scan and quarantine its leftover files & registry keys now?",
                    "Background Residual Monitor",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (ask == MessageBoxResult.Yes)
                {
                    var wizard = new UninstallWizardWindow(removedApp, forcedMode: true) { Owner = this };
                    wizard.ShowDialog();
                    RefreshQuarantineStats();
        RefreshLicenseBadge();
                }
            });
        };

        _privacyGuard.LiveAccessDetected += item =>
        {
            Dispatcher.Invoke(() =>
            {
                var ask = Msg.Show(
                    $"ALERT: '{item.AppName}' ({item.SignatureStatus}) is actively accessing your {item.DeviceType} right now!" +
                    Environment.NewLine + Environment.NewLine +
                    $"Path: {item.ExecutablePath}" +
                    Environment.NewLine + Environment.NewLine +
                    "Do you want to terminate this process immediately?",
                    "Privacy Guard - Live Device Access Alert",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (ask == MessageBoxResult.Yes)
                {
                    PrivacyGuardService.KillAppByPathOrName(item.ExecutablePath, item.AppName);
                }
            });
        };

        // Hide the Selected App pane on narrow windows so the program table keeps its columns.
        KeepFixedColumnWidths(this);
        CmbLanguage.SelectedIndex = Tr.Bangla ? 1 : 0;
        WindowFit.FitToScreen(this, 1200, 780, 900, 560);
        StateChanged += (_, _) => ApplyWindowState();
        PanelHome.Go += OpenPage;
        PanelTools.Go += OpenPage;
        AppsGrid.SizeChanged += (_, _) => FitNameColumn();
        SizeChanged += (_, _) => ApplyLayoutForWidth();
        ApplyLayoutForWidth();

        Loaded += async (_, _) =>
        {
            await InitializeDashboardAsync();
            _updateTimer.Tick += async (_, _) => await RunUpdateCycleAsync(userRequested: false);
            _updateTimer.Start();
            await RunUpdateCycleAsync(userRequested: false);
        };
        Closed += (_, _) =>
        {
            _updateTimer.Stop();
            _installMonitor.Dispose();
            _residualMonitor.Dispose();
            _privacyGuard.Dispose();
        };
    }

    private async Task InitializeDashboardAsync()
    {
        TxtHwidFooter.Text = $"Machine ID: {LicenseVerifier.GetMachineHardwareId()}  |  SHA-256 Verified";
        await LoadDesktopAppsAsync();
        foreach (var item in _debloater.GetDefaultBloatwareCatalog()) _bloatItems.Add(item);
        RefreshQuarantineStats();
        UpdateContextMenuStatusLabel();
        UpdateTraceButton();
        RefreshHome();
        PanelTools.Refresh();
        HandleContextMenuLaunchIfPending();
        // Once-a-day full registry backup runs in the background, so start-up is not slowed down.
        _ = Task.Run(() => _quarantine.BackupFullRegistryIfDue());
    }

    private async Task LoadDesktopAppsAsync()
    {
        TxtStatusBar.Text = "Scanning Windows Registry hives...";
        _allDesktopApps = await Task.Run(() => _appScanner.ScanDesktopApps());
        _showingUwp = false;
        TxtProgramsHeading.Text = "Installed Programs";
        ApplyFilter();
        TxtStatusBar.Text = $"Loaded {_allDesktopApps.Count} desktop applications.";
    }

    private async Task LoadUwpAppsAsync()
    {
        TxtStatusBar.Text = "Querying Microsoft Store (UWP) packages...";
        _allUwpApps = await _appScanner.ScanUwpAppsAsync();
        _uwpLoaded = true;
        _showingUwp = true;
        TxtProgramsHeading.Text = "Windows Apps (UWP)";
        ApplyFilter();
        TxtStatusBar.Text = $"Loaded {_allUwpApps.Count} UWP applications.";
    }

    private void ApplyFilter()
    {
        string q = TxtGlobalSearch.Text.Trim();
        var source = _showingUwp ? _allUwpApps : _allDesktopApps;
        var filtered = string.IsNullOrEmpty(q)
            ? source
            : source.Where(a =>
                a.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        filtered = _chipFilter switch
        {
            "Large" => filtered.Where(a => a.SizeMB >= 1024).ToList(),
            "HighRisk" => filtered.Where(a => a.EstimatedLeftoverRisk == "High").ToList(),
            "Recent" => filtered.Where(a => a.InstallDateValue is DateTime d && d >= DateTime.Today.AddDays(-30)).ToList(),
            "Old" => filtered.Where(a => a.InstallDateValue is DateTime d && d < DateTime.Today.AddYears(-1)).ToList(),
            _ => filtered
        };

        _displayedApps.Clear();
        foreach (var app in filtered) _displayedApps.Add(app);

        double totalGb = filtered.Sum(a => a.SizeMB) / 1024.0;
        TxtProgramsSub.Text = $"{filtered.Count} applications  •  {totalGb:0.00} GB total footprint";
        TabAll.Content = $"All programs ({_allDesktopApps.Count})";
        // Store apps are only counted once that list has been opened.
        TabWinApps.Content = _uwpLoaded ? $"Windows Apps ({_allUwpApps.Count})" : "Windows Apps";
        NavState.SetCount(NavPrograms, _allDesktopApps.Count.ToString());
        NavState.SetCount(NavUwp, _uwpLoaded ? _allUwpApps.Count.ToString() : "");
        UpdateSummaryCards(source);
    }

    private void UpdateSummaryCards(List<InstalledApp> source)
    {
        double totalGb = source.Sum(a => a.SizeMB) / 1024.0;
        int recent = source.Count(a => a.InstallDateValue is DateTime d && d >= DateTime.Today.AddDays(-7));
        StatAppsValue.Text = source.Count.ToString();
        StatAppsSub.Text = recent > 0 ? $"+{recent} in the last 7 days" : (_showingUwp ? "Microsoft Store apps" : "Desktop programs");

        StatSizeValue.Text = totalGb >= 1 ? $"{totalGb:0.0} GB" : $"{source.Sum(a => a.SizeMB):0} MB";
        var top10 = source.OrderByDescending(a => a.SizeMB).Take(10).Sum(a => a.SizeMB);
        double total = source.Sum(a => a.SizeMB);
        StatSizeSub.Text = total > 0 ? $"Top 10 use {top10 / total * 100:0}%" : "Size not reported";

        int high = source.Count(a => a.EstimatedLeftoverRisk == "High");
        int medium = source.Count(a => a.EstimatedLeftoverRisk == "Medium");
        StatRiskValue.Text = high.ToString();
        StatRiskSub.Text = $"{medium} more at medium risk";
    }

    private void FilterChip_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag)
            _chipFilter = tag;
        if (!IsLoaded) return;
        ApplyFilter();
    }

    // Keeps the filter tabs in step with the sidebar without firing their click logic.
    private bool _syncingTabs;
    private bool _uwpLoaded;

    private void SelectTab(RadioButton tab)
    {
        _chipFilter = "All";
        _syncingTabs = true;
        tab.IsChecked = true;
        _syncingTabs = false;
    }

    private void TabAll_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingTabs) return;
        // Coming back from Windows Apps needs the desktop list again, not only the filter.
        if (IsLoaded && (_showingUwp || PanelPrograms.Visibility != Visibility.Visible))
        {
            Nav_Click(NavPrograms, e);
            return;
        }
        FilterChip_Checked(sender, e);
    }

    private void TabWinApps_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingTabs) return;
        if (IsLoaded) Nav_Click(NavUwp, e);
    }

    private void TabExtensions_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Nav_Click(NavExtensions, e);
    }

    private void UpdateSystemLoad()
    {
        int cpu = SystemLoadService.ReadCpuPercent();
        int ram = SystemLoadService.ReadRamPercent();
        TxtCpu.Text = $"{cpu}%";
        TxtRam.Text = $"{ram}%";
    }

    private void RefreshQuarantineStats()
    {
        var entries = _quarantine.GetEntries();
        double mb = entries.Sum(e => e.SizeBytes) / 1048576.0;
        TxtSidebarStats.Text = $"{entries.Count} items  •  {(mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0.0} MB")}";
        StatVaultValue.Text = mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0.0} MB";
        StatVaultSub.Text = $"{entries.Count} item(s), kept 14 days";
        TxtHeaderStatus.Text = entries.Count == 0 ? "Ready" : $"{entries.Count} item(s) in vault";
        NavState.SetCount(NavQuarantine, entries.Count.ToString());
    }

    private void ShowPanel(UIElement target)
    {
        PanelHealth.Visibility = Visibility.Collapsed;
        PanelPrograms.Visibility = Visibility.Collapsed;
        PanelJunk.Visibility = Visibility.Collapsed;
        PanelTracks.Visibility = Visibility.Collapsed;
        PanelStartup.Visibility = Visibility.Collapsed;
        PanelDebloat.Visibility = Visibility.Collapsed;
        PanelWinget.Visibility = Visibility.Collapsed;
        PanelDrivers.Visibility = Visibility.Collapsed;
        PanelWinUpdate.Visibility = Visibility.Collapsed;
        PanelQuarantine.Visibility = Visibility.Collapsed;
        PanelMonitor.Visibility = Visibility.Collapsed;
        PanelExtensions.Visibility = Visibility.Collapsed;
        PanelStorage.Visibility = Visibility.Collapsed;
        PanelLargeFiles.Visibility = Visibility.Collapsed;
        PanelDuplicates.Visibility = Visibility.Collapsed;
        PanelUnlocker.Visibility = Visibility.Collapsed;
        PanelShredder.Visibility = Visibility.Collapsed;
        PanelContextMenu.Visibility = Visibility.Collapsed;
        PanelPrivacyGuard.Visibility = Visibility.Collapsed;
        PanelRestorePoints.Visibility = Visibility.Collapsed;
        PanelHostsEditor.Visibility = Visibility.Collapsed;

        PanelAutoClean.Visibility = Visibility.Collapsed;
        PanelInstaller.Visibility = Visibility.Collapsed;
        PanelDoctor.Visibility = Visibility.Collapsed;
        PanelHome.Visibility = Visibility.Collapsed;
        PanelTools.Visibility = Visibility.Collapsed;
        PanelSettings.Visibility = Visibility.Collapsed;

        target.Visibility = Visibility.Visible;
    }

    private async void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;

        MarkActive(btn);

        switch (tag)
        {
            case "Home":
                ShowPanel(PanelHome);
                RefreshHome();
                break;
            case "AllTools":
                ShowPanel(PanelTools);
                PanelTools.Refresh();
                break;
            case "Settings":
                ShowPanel(PanelSettings);
                break;
            case "Health":
                ShowPanel(PanelHealth);
                break;
            case "Programs":
                ShowPanel(PanelPrograms);
                SelectTab(TabAll);
                await LoadDesktopAppsAsync();
                break;
            case "Uwp":
                ShowPanel(PanelPrograms);
                SelectTab(TabWinApps);
                await LoadUwpAppsAsync();
                break;
            case "Batch":
                ShowPanel(PanelPrograms);
                SelectTab(_showingUwp ? TabWinApps : TabAll);
                ApplyFilter();
                TxtProgramsHeading.Text = "Batch Silent Uninstaller";
                TxtProgramsSub.Text = "Tick the programs, then click Batch Uninstall";
                break;
            case "Monitor":
                ShowPanel(PanelMonitor);
                break;
            case "AutoClean":
                PanelAutoClean.Refresh();
                ShowPanel(PanelAutoClean);
                break;
            case "Installer":
                ShowPanel(PanelInstaller);
                break;
            case "Doctor":
                ShowPanel(PanelDoctor);
                break;
            case "Junk":
                ShowPanel(PanelJunk);
                await ScanJunkInternalAsync();
                break;
            case "PrivacyGuard":
                ShowPanel(PanelPrivacyGuard);
                await RefreshPrivacyGuardInternalAsync();
                break;
            case "Tracks":
                ShowPanel(PanelTracks);
                LoadTracksInternal();
                break;
            case "Startup":
                ShowPanel(PanelStartup);
                StartupGrid.ItemsSource = _startupManager.GetStartupItems();
                break;
            case "Debloat":
                ShowPanel(PanelDebloat);
                break;
            case "Winget":
                ShowPanel(PanelWinget);
                break;
            case "WinUpdate":
                ShowPanel(PanelWinUpdate);
                LoadPcMakerInfo();
                break;
            case "Drivers":
                ShowPanel(PanelDrivers);
                await ScanDriversInternalAsync();
                break;
            case "Extensions":
                ShowPanel(PanelExtensions);
                ExtensionsGrid.ItemsSource = _extensions.ScanExtensions();
                break;
            case "Storage":
                ShowPanel(PanelStorage);
                StorageGrid.ItemsSource = _storageMap.BuildTopConsumers(_allDesktopApps);
                break;
            case "LargeFiles":
                ShowPanel(PanelLargeFiles);
                break;
            case "Duplicates":
                ShowPanel(PanelDuplicates);
                break;
            case "Quarantine":
                ShowPanel(PanelQuarantine);
                QuarantineGrid.ItemsSource = _quarantine.GetEntries();
                break;
            case "Unlocker":
                ShowPanel(PanelUnlocker);
                break;
            case "Shredder":
                ShowPanel(PanelShredder);
                break;
            case "RestorePoints":
                ShowPanel(PanelRestorePoints);
                await LoadRestorePointsInternalAsync();
                break;
            case "HostsEditor":
                ShowPanel(PanelHostsEditor);
                TxtHostsEditor.Text = _hostsService.ReadRawHosts();
                break;
            case "ContextMenu":
                ShowPanel(PanelContextMenu);
                UpdateContextMenuStatusLabel();
                ContextMenuGrid.ItemsSource = _contextMenuManager.ScanShellEntries();
                break;
        }
    }

    // The five groups sit on the rail; only the chosen group's pages are listed beside it.
    private static readonly string[] Groups = { "Uninstall", "Clean", "Update", "Privacy", "Tools" };
    private bool _subOpen;

    // Lights up the chosen page and its rail button, and shows that group's list.
    private void MarkActive(Button chosen)
    {
        foreach (var name in Groups)
            foreach (var item in ((StackPanel)FindName($"Grp{name}Items")).Children.OfType<Button>())
                NavState.SetIsActive(item, ReferenceEquals(item, chosen));

        string? group = Groups.FirstOrDefault(n => ReferenceEquals(chosen.Parent, FindName($"Grp{n}Items")));
        foreach (var name in Groups)
        {
            ((StackPanel)FindName($"Grp{name}Items")).Visibility = name == group ? Visibility.Visible : Visibility.Collapsed;
            NavState.SetIsActive((Button)FindName("Grp" + name), name == group);
        }
        NavState.SetIsActive(NavSettings, ReferenceEquals(chosen, NavSettings));
        NavState.SetIsActive(NavHome, group is null && !ReferenceEquals(chosen, NavSettings));
        if (group is not null) TxtSubTitle.SetResourceReference(TextBlock.TextProperty, "StrGrp" + group);

        _subOpen = group is not null;
        SubPanel.Visibility = _subOpen ? Visibility.Visible : Visibility.Collapsed;
        ApplyLayoutForWidth();
    }

    private void NavGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button header && FindName(header.Name + "Items") is StackPanel group &&
            group.Visibility != Visibility.Visible && group.Children.OfType<Button>().FirstOrDefault() is { } first)
            Nav_Click(first, e);
    }

    // A page asked for from the home page or the list of all tools.
    private void OpenPage(string name)
    {
        var args = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
        if (name == "AllTools") Nav_Click(new Button { Tag = "AllTools" }, args);
        else if (name == "Hunter") BtnHunterMode_Click(this, args);
        else if (FindName(name) is Button button) Nav_Click(button, args);
    }

    private void RefreshHome() =>
        PanelHome.Refresh(_allDesktopApps.Count, _allDesktopApps.Sum(a => a.SizeMB),
            _quarantine.GetEntries().Count, new UninstallHistoryService().GetAll().Take(3).ToList());

    private void TxtGlobalSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Typing in the title bar from any other page opens the program list.
        if (TxtGlobalSearch.Text.Length > 0 && PanelPrograms.Visibility != Visibility.Visible)
        {
            MarkActive(NavPrograms);
            ShowPanel(PanelPrograms);
            _showingUwp = false;
            SelectTab(TabAll);
            TxtProgramsHeading.Text = "Installed Programs";
        }
        ApplyFilter();
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnMaximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void ApplyWindowState()
    {
        bool max = WindowState == WindowState.Maximized;
        // A window with its own title bar hangs over the screen edges when maximised.
        RootGrid.Margin = new Thickness(max ? 7 : 0);
        BtnMaximize.Content = max ? "\uE923" : "\uE922";
    }

    private void CmbTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (CmbTheme.SelectedItem is ComboBoxItem item && item.Tag is string themeName)
            App.ApplyTheme(themeName);
    }

    private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (CmbLanguage.SelectedItem is ComboBoxItem item && item.Tag is string langCode)
        {
            App.ApplyLanguage(langCode);
            var settings = AppSettingsService.Load();
            settings.Language = langCode;
            AppSettingsService.Save(settings);
            AutoTranslate.Apply(this);
            PanelAutoClean.Refresh();
            PanelInstaller.Refresh();
            PanelDoctor.Refresh();
            RefreshHome();
            PanelTools.Refresh();
        }
    }

    private void BtnToggleResidualMonitor_Click(object sender, RoutedEventArgs e)
    {
        if (_residualMonitor.IsRunning)
        {
            _residualMonitor.Stop();
            BtnToggleResidualMonitor.Content = "Tray Monitor: Off";
            TxtStatusBar.Text = "Background Residual Monitor stopped.";
        }
        else
        {
            _residualMonitor.Start();
            BtnToggleResidualMonitor.Content = "Tray Monitor: Active";
            TxtStatusBar.Text = "Background Residual Monitor active — watching for external Control Panel uninstalls.";
        }
    }

    // --- PC HEALTH CHECK ---
    private async void BtnRunHealthScan_Click(object sender, RoutedEventArgs e)
    {
        TxtHealthSubtitle.Text = "Scanning system health across Junk, Startup, Tracks, and Shortcuts...";
        _lastHealthReport = await _pcHealth.RunQuickHealthScanAsync();

        TxtHealthScore.Text = $"{_lastHealthReport.Score} / 100";
        TxtHealthGrade.Text = _lastHealthReport.Grade;
        TxtHealthJunk.Text = $"{_lastHealthReport.JunkBytes / 1048576.0:0.0} MB";
        TxtHealthTracks.Text = $"{_lastHealthReport.TrackEntriesCount} items";
        TxtHealthStartup.Text = $"{_lastHealthReport.StartupCount} startups";
        TxtHealthBroken.Text = $"Broken shortcuts: {_lastHealthReport.BrokenShortcutCount}";

        TxtHealthLog.Text =
            $"Scan Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
            $"- Junk Files Found: {_lastHealthReport.JunkFilesCount:N0} files ({_lastHealthReport.JunkBytes / 1048576.0:0.0} MB)\n" +
            $"- Privacy Track Entries: {_lastHealthReport.TrackEntriesCount}\n" +
            $"- Active Startup Entries: {_lastHealthReport.StartupCount}\n" +
            $"- Broken Shortcuts: {_lastHealthReport.BrokenShortcutCount}\n" +
            $"- Overall Assessment: {_lastHealthReport.Grade} (Score {_lastHealthReport.Score}/100)";

        TxtHealthSubtitle.Text = "Health scan complete. Click 'Fix All Issues' to clean safely.";
        BtnFixAllHealth.IsEnabled = true;
    }

    private static bool Confirm(string message, string title) =>
        Msg.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    // Asks what to do when Windows could not make a restore point.
    private async Task<bool> RestorePointOrAskAsync(string description) =>
        await _uninstaller.CreateSystemRestorePointAsync(description) ||
        Confirm("Windows could not make a System Restore Point (System Protection may be off).\n\n" +
                "If something goes wrong there may be no way back. Continue anyway?", "No restore point");

    private async void BtnFixAllHealth_Click(object sender, RoutedEventArgs e)
    {
        if (_lastHealthReport is null) return;
        if (!Confirm("This will permanently delete temporary files and browser cache, clear recent-file and search history, and remove empty shortcuts.\n\nContinue?", "PC Health Check")) return;
        BtnFixAllHealth.IsEnabled = false;
        string summary = await _pcHealth.FixAllHealthIssuesAsync(_lastHealthReport);
        TxtHealthLog.Text = summary;
        TxtStatusBar.Text = summary;
        Msg.Show(summary, "PC Health Check", MessageBoxButton.OK, MessageBoxImage.Information);
        BtnRunHealthScan_Click(sender, e);
    }

    // --- PROGRAMS, CLEAN REINSTALL & EXPORT ---
    // Nothing is selected (for example after switching lists), so do not keep showing the old program.
    private void ClearDetails()
    {
        DetailName.Text = "Select an application";
        DetailIcon.Source = null;
        DetailIcon.Visibility = Visibility.Collapsed;
        DetailBadge.Visibility = Visibility.Visible;
        DetailBadgeText.Text = "?";
        DetailPublisher.Text = DetailVersion.Text = DetailSize.Text = DetailDate.Text = DetailPath.Text = DetailRiskText.Text = "-";
        DetailHint.Text = "Pick a program from the list to see its details.";
        DetailRiskText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        DetailRiskPill.SetResourceReference(Border.BackgroundProperty, "BgCard");
    }

    private void AppsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AppsGrid.SelectedItem is not InstalledApp app)
        {
            ClearDetails();
            return;
        }
        DetailName.Text = app.DisplayName;
        DetailIcon.Source = app.Icon;
        DetailIcon.Visibility = app.Icon is null ? Visibility.Collapsed : Visibility.Visible;
        DetailBadge.Visibility = app.Icon is null ? Visibility.Visible : Visibility.Collapsed;
        DetailBadgeText.Text = app.ShortBadge;
        DetailPublisher.Text = app.Publisher;
        DetailVersion.Text = string.IsNullOrWhiteSpace(app.DisplayVersion) ? "-" : app.DisplayVersion;
        DetailSize.Text = app.FormattedSize;
        DetailDate.Text = app.InstallDate;
        DetailPath.Text = string.IsNullOrWhiteSpace(app.InstallLocation) ? "Not registered" : app.InstallLocation;
        DetailHint.Text = $"Expected leftovers: {app.LeftoverHint}";

        string risk = app.EstimatedLeftoverRisk;
        DetailRiskText.Text = risk;
        string fg = risk switch { "High" => "DangerColor", "Medium" => "WarningColor", _ => "SuccessColor" };
        string bg = risk switch { "High" => "DangerSoft", "Medium" => "WarningSoft", _ => "SuccessSoft" };
        DetailRiskText.SetResourceReference(TextBlock.ForegroundProperty, fg);
        DetailRiskPill.SetResourceReference(Border.BackgroundProperty, bg);
    }

    private void AppsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => LaunchWizard(forced: false);

    private async void BtnRefreshApps_Click(object sender, RoutedEventArgs e)
    {
        if (_showingUwp) await LoadUwpAppsAsync();
        else await LoadDesktopAppsAsync();
    }

    private void BtnUninstallSelected_Click(object sender, RoutedEventArgs e) => LaunchWizard(forced: false);
    private void BtnForcedUninstall_Click(object sender, RoutedEventArgs e) => LaunchWizard(forced: true);

    private async void BtnCleanReinstall_Click(object sender, RoutedEventArgs e)
    {
        if (AppsGrid.SelectedItem is not InstalledApp app)
        {
            Msg.Show("Select an application first.", "Clean Reinstall", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = Msg.Show(
            $"Clean Reinstall '{app.DisplayName}'?\nThis will uninstall it, quarantine all leftovers, and install a fresh copy via winget.",
            "Confirm Clean Reinstall",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        var (ok, msg) = await _cleanReinstall.CleanReinstallAsync(app, s => Dispatcher.Invoke(() => TxtStatusBar.Text = s));
        RefreshQuarantineStats();
        await LoadDesktopAppsAsync();
        Msg.Show(msg, "Clean Reinstall", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "HTML Report (*.html)|*.html", FileName = $"InstalledApps_{DateTime.Now:yyyyMMdd}.html" };
        if (dlg.ShowDialog() == true)
        {
            _appExport.ExportToHtml(_displayedApps, dlg.FileName);
            TxtStatusBar.Text = $"Exported HTML report to {dlg.FileName}";
            Msg.Show($"Saved HTML report:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "CSV Backup (*.csv)|*.csv", FileName = $"InstalledApps_{DateTime.Now:yyyyMMdd}.csv" };
        if (dlg.ShowDialog() == true)
        {
            _appExport.ExportToCsv(_displayedApps, dlg.FileName);
            TxtStatusBar.Text = $"Exported CSV backup to {dlg.FileName}";
            Msg.Show($"Saved CSV backup:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void LaunchWizard(bool forced)
    {
        if (AppsGrid.SelectedItem is not InstalledApp app)
        {
            Msg.Show("Select an application from the list first.", "DeepUninstaller Pro", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!Confirm(forced
                ? $"Forced uninstall '{app.DisplayName}'?\n\nIts own uninstaller will NOT run. You choose which leftovers to remove next."
                : $"Uninstall '{app.DisplayName}'?", "DeepUninstaller Pro")) return;

        var wizard = new UninstallWizardWindow(app, forced) { Owner = this };
        wizard.ShowDialog();
        if (wizard.CompletedSuccessfully)
        {
            RefreshQuarantineStats();
            if (_showingUwp) await LoadUwpAppsAsync();
            else await LoadDesktopAppsAsync();
        }
    }

    private async void BtnBatchUninstall_Click(object sender, RoutedEventArgs e)
    {
        var selected = _displayedApps.Where(a => a.IsSelected).ToList();
        if (selected.Count == 0)
        {
            Msg.Show("Check one or more applications in the checkbox column for Batch Silent Uninstall.", "Batch Uninstaller", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = Msg.Show(
            $"Run silent batch uninstall + leftover quarantine for {selected.Count} applications?",
            "Confirm Batch Uninstall",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        if (!await RestorePointOrAskAsync($"DeepUninstaller Batch ({selected.Count} apps)")) return;
        int completed = 0;
        var failed = new List<string>();

        foreach (var app in selected)
        {
            TxtStatusBar.Text = $"Batch uninstalling {app.DisplayName} ({completed + 1}/{selected.Count})...";
            var installFolders = await Task.Run(() => LeftoverScannerService.FindInstallFolders(app));
            bool removed = await _uninstaller.RunUninstallerAsync(app, silentMode: true);
            if (!removed)
            {
                failed.Add(app.DisplayName);
                continue;
            }
            var leftovers = await _leftoverScanner.ScanLeftoversAsync(app, AppSettingsService.Current.ScanLevel, installFolders);
            _quarantine.QuarantineItems(app.DisplayName, leftovers);
            completed++;
        }

        RefreshQuarantineStats();
        await LoadDesktopAppsAsync();
        string failedText = failed.Count == 0
            ? string.Empty
            : $"\n\nStill installed (uninstaller closed, cancelled or failed), so their files were left alone:\n- {string.Join("\n- ", failed)}";
        Msg.Show($"Batch uninstall completed for {completed} applications.{failedText}", "Batch Complete", MessageBoxButton.OK,
            failed.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void BtnOpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (AppsGrid.SelectedItem is InstalledApp app && Directory.Exists(app.InstallLocation))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{app.InstallLocation}\"") { UseShellExecute = true });
        else
            Msg.Show("Install location is unavailable or not registered.", "Open Location", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void BtnCreateRestore_Click(object sender, RoutedEventArgs e)
    {
        TxtStatusBar.Text = "Creating Windows System Restore Point...";
        bool ok = await _uninstaller.CreateSystemRestorePointAsync("DeepUninstaller Manual Checkpoint");
        TxtStatusBar.Text = ok ? "System Restore Point created." : "Restore Point skipped by Windows policy.";
        Msg.Show(TxtStatusBar.Text, "Restore Point", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- JUNK & TRACKS ---
    private async Task ScanJunkInternalAsync()
    {
        TxtJunkSummary.Text = "Scanning system drives for temporary files and caches...";
        var results = await _junkCleaner.ScanJunkAsync();
        _junkItems.Clear();
        foreach (var r in results) _junkItems.Add(r);
        double totalMb = results.Sum(r => r.SizeBytes) / 1048576.0;
        TxtJunkSummary.Text = $"Found {results.Sum(r => r.ItemCount):N0} junk files ({totalMb:0.0} MB recoverable).";
        foreach (var category in _junkItems) category.PropertyChanged += (_, _) => UpdateJunkTotal();
        UpdateJunkTotal();
    }

    private void UpdateJunkTotal()
    {
        double mb = _junkItems.Where(c => c.IsSelected).Sum(c => c.SizeBytes) / 1048576.0;
        TxtJunkTotal.Text = mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0.0} MB";
    }

    private async void BtnScanJunk_Click(object sender, RoutedEventArgs e) => await ScanJunkInternalAsync();

    private async void BtnCleanJunk_Click(object sender, RoutedEventArgs e)
    {
        var picked = _junkItems.Where(c => c.IsSelected).ToList();
        if (picked.Count == 0 || !Confirm($"Permanently delete the files in these?\n\n- {string.Join("\n- ", picked.Select(c => c.Name))}", "Junk Cleaner")) return;
        var (deleted, freed) = await _junkCleaner.CleanSelectedAsync(_junkItems);
        await ScanJunkInternalAsync();
        Msg.Show($"Cleaned {deleted:N0} files ({freed / 1048576.0:0.0} MB freed).", "Junk Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void LoadTracksInternal()
    {
        _trackItems.Clear();
        foreach (var t in _tracksCleaner.ScanTracks()) _trackItems.Add(t);
    }

    private void BtnScanTracks_Click(object sender, RoutedEventArgs e) => LoadTracksInternal();

    private async void BtnCleanTracks_Click(object sender, RoutedEventArgs e)
    {
        var picked = _trackItems.Where(t => t.IsSelected).ToList();
        if (picked.Count == 0 || !Confirm($"Clear these? They cannot be brought back.\n\n- {string.Join("\n- ", picked.Select(t => t.Name))}", "Tracks Cleaner")) return;
        int cleaned = await _tracksCleaner.CleanSelectedTracksAsync(_trackItems);
        LoadTracksInternal();
        Msg.Show($"Cleared {cleaned} selected privacy track categories.", "Tracks Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- STARTUP & SERVICES/TASKS ---
    private void BtnRemoveStartup_Click(object sender, RoutedEventArgs e)
    {
        if (StartupGrid.SelectedItem is not StartupItem item) return;
        if (!Confirm($"Remove '{item.Name}' from startup?\n\nA backup is kept in the Quarantine Vault.", "Startup")) return;
        if (_startupManager.RemoveStartupItem(item))
            StartupGrid.ItemsSource = _startupManager.GetStartupItems();
        else
            Msg.Show("The entry was not removed: it could not be backed up or changed.", "Startup", MessageBoxButton.OK, MessageBoxImage.Warning);
        RefreshQuarantineStats();
    }

    // --- DEBLOATER, WINGET & DRIVERS ---
    private async void BtnRemoveBloat_Click(object sender, RoutedEventArgs e)
    {
        var picked = _bloatItems.Where(b => b.IsSelected).ToList();
        if (picked.Count == 0 || !Confirm($"Remove these Windows apps?\n\n- {string.Join("\n- ", picked.Select(b => b.DisplayName))}", "Windows 11 Debloater")) return;
        var before = await _appScanner.ScanUwpAppsAsync();
        int removed = await _debloater.RemoveSelectedBloatwareAsync(_bloatItems);
        var after = await _appScanner.ScanUwpAppsAsync();
        Msg.Show($"Processed {removed} selected bloatware packages.", "Windows 11 Debloater", MessageBoxButton.OK, MessageBoxImage.Information);
        await OfferStoreCleanupAsync(before, after);
    }

    // Data folders of the Store apps that are really gone now. They go to the vault or Recycle Bin.
    private async Task OfferStoreCleanupAsync(List<InstalledApp> before, List<InstalledApp> after)
    {
        // An empty list means the check itself failed, so nothing is treated as removed.
        if (before.Count == 0 || after.Count == 0) return;
        var stillThere = after.Select(a => StoreLeftovers.FamilyName(a.PackageFullName)).ToHashSet();
        var gone = before.Where(a => !stillThere.Contains(StoreLeftovers.FamilyName(a.PackageFullName))).ToList();
        var left = await Task.Run(() => gone.SelectMany(a => StoreLeftovers.Scan(a.PackageFullName)).ToList());
        if (left.Count == 0) return;
        if (!Confirm($"The removed apps left {left.Count} data folder(s) ({left.Sum(i => i.SizeBytes) / 1048576.0:0.0} MB).\n\n" +
                     $"- {string.Join("\n- ", left.Select(i => Path.GetFileName(i.Path)))}\n\nRemove them? They can be brought back.", "Store app leftovers")) return;
        int cleaned = _quarantine.QuarantineItems("Store apps", left);
        RefreshQuarantineStats();
        Msg.Show($"Removed {cleaned} leftover folder(s).", "Store app leftovers", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- RAM BOOST ---
    private async void BtnRamBoost_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm("This asks Windows to take back memory that programs are not using right now. No program is closed.\n\n" +
                     "The PC usually does not get much faster, and the memory fills up again as you use it.\n\nContinue?", "RAM Boost")) return;
        BtnRamBoost.IsEnabled = false;
        var (before, after, programs) = await RamBoostService.TrimAsync();
        UpdateSystemLoad();
        BtnRamBoost.IsEnabled = true;
        Msg.Show($"RAM in use was {before}%, now {after}% ({programs} programs checked).\n\nThis is temporary. It going up again is normal.", "RAM Boost", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- DRIVER BACKUP ---
    private async void BtnBackupDrivers_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Tr.T("Pick where to keep the driver backup (a pen drive or D: drive is best)") };
        if (dlg.ShowDialog() != true) return;
        BtnBackupDrivers.IsEnabled = false;
        TxtDriversStatus.Text = "Copying drivers... this can take a few minutes.";
        var (ok, drivers, folder) = await DriverBackupService.BackupAsync(dlg.FolderName);
        BtnBackupDrivers.IsEnabled = true;
        TxtDriversStatus.Text = ok ? $"Saved {drivers} driver(s)." : "The driver backup did not finish.";
        if (ok)
            Msg.Show($"Saved {drivers} driver(s) here:\n{folder}\n\nREADME.txt in that folder says how to bring them back after installing Windows again.", "Driver Backup", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            Msg.Show($"The driver backup did not finish. {drivers} driver(s) were copied to:\n{folder}\n\nPick a folder with free space and try again.", "Driver Backup", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void BtnCheckWinget_Click(object sender, RoutedEventArgs e)
    {
        TxtWingetStatus.Text = "Querying winget package sources...";
        var updates = await _winget.CheckUpdatesAsync();
        _wingetItems.Clear();
        foreach (var u in updates) _wingetItems.Add(u);
        TxtWingetStatus.Text = updates.Count > 0 ? $"Found {updates.Count} available updates." : "All tracked packages are up to date (or winget unavailable).";
    }

    private async void BtnUpgradeWinget_Click(object sender, RoutedEventArgs e)
    {
        var selected = _wingetItems.Where(u => u.IsSelected).ToList();
        int upgraded = 0;
        foreach (var u in selected)
        {
            TxtWingetStatus.Text = $"Upgrading {u.Name}...";
            if (await _winget.UpgradePackageAsync(u.PackageId)) upgraded++;
        }
        TxtWingetStatus.Text = $"Upgraded {upgraded} of {selected.Count} packages.";
    }

    private async Task ScanDriversInternalAsync()
    {
        TxtDriversStatus.Text = "Enumerating third-party OEM packages via pnputil...";
        var drivers = await _driverCleaner.EnumerateDriversAsync();
        _driverItems.Clear();
        foreach (var d in drivers) _driverItems.Add(d);
        TxtDriversStatus.Text = $"Found {drivers.Count} third-party OEM driver packages in DriverStore.";
    }

    private async void BtnScanDrivers_Click(object sender, RoutedEventArgs e) => await ScanDriversInternalAsync();

    private async void BtnRemoveDrivers_Click(object sender, RoutedEventArgs e)
    {
        var picked = _driverItems.Where(d => d.IsSelected).ToList();
        if (picked.Count == 0 || !Confirm($"Delete {picked.Count} driver package(s)?\n\nA device that is unplugged now (printer, USB adapter) may need its driver again.", "Driver Cleaner")) return;
        if (!await RestorePointOrAskAsync("DeepUninstaller Pro - before driver removal")) return;
        var (removed, skipped) = await _driverCleaner.DeleteSelectedDriversAsync(_driverItems);
        await ScanDriversInternalAsync();
        Msg.Show($"Removed {removed} unused driver package(s). Skipped {skipped} active/in-use driver(s) for safety.", "Driver Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- QUARANTINE & MONITOR ---
    private void BtnRestoreQuarantine_Click(object sender, RoutedEventArgs e)
    {
        if (QuarantineGrid.SelectedItem is not QuarantineEntry entry) return;
        if (_quarantine.RestoreEntry(entry))
        {
            QuarantineGrid.ItemsSource = _quarantine.GetEntries();
            RefreshQuarantineStats();
            Msg.Show($"Restored {entry.OriginalPath}", "Quarantine Vault", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            Msg.Show($"Could not restore {entry.OriginalPath}.\n\nA folder may already be there, or a file is in use. The backup is still in the vault.",
                "Quarantine Vault", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnPurgeQuarantine_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm("Delete everything in the vault for good?\n\nAfter this, nothing that was removed can be restored.", "Quarantine Vault")) return;
        int count = _quarantine.PurgeExpiredOrAll(purgeAll: true);
        QuarantineGrid.ItemsSource = _quarantine.GetEntries();
        RefreshQuarantineStats();
        Msg.Show($"Permanently purged {count} vault entries.", "Quarantine Vault", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void BtnInstallTrace_Click(object sender, RoutedEventArgs e)
    {
        BtnInstallTrace.IsEnabled = false;
        try
        {
            if (!InstallTraceService.IsTracing)
            {
                await Task.Run(InstallTraceService.Start);
                Msg.Show("Now install the program. When its installer has finished, press \"Finish tracking\".", "Install tracking", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                var apps = await Task.Run(InstallTraceService.Finish);
                if (apps.Count > 0)
                    Msg.Show($"Tracked: {string.Join(", ", apps)}\n\nUninstalling it will also list what its installation added.", "Install tracking", MessageBoxButton.OK, MessageBoxImage.Information);
                else if (Confirm("No new program was found yet. Stop tracking?\n\nChoose No if the installer is still running.", "Install tracking"))
                    InstallTraceService.Cancel();
            }
        }
        catch (Exception ex)
        {
            Msg.Show($"Install tracking failed: {ex.Message}", "Install tracking", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        UpdateTraceButton();
        BtnInstallTrace.IsEnabled = true;
    }

    private void UpdateTraceButton() =>
        BtnInstallTrace.Content = InstallTraceService.IsTracing ? "Finish tracking" : "Track an installation";

    private async void BtnForcedUnlisted_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Tr.T("Pick the program's .exe or its shortcut"),
            Filter = "Programs and shortcuts (*.exe;*.lnk)|*.exe;*.lnk",
            DereferenceLinks = true
        };
        if (dlg.ShowDialog(this) != true) return;
        LaunchForcedForFile(dlg.FileName);
        RefreshQuarantineStats();
        await LoadDesktopAppsAsync();
    }

    // Forced uninstall of a program Windows does not list, starting from one of its files.
    private void LaunchForcedForFile(string targetPath)
    {
        if (SafetyRules.IsSystemPath(targetPath))
        {
            Msg.Show("This is part of Windows, so it is not removed.", "DeepUninstaller Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        string folder = Path.GetDirectoryName(targetPath) ?? string.Empty;
        // Never pass Desktop/Downloads/System folders as the install folder.
        var adHoc = new InstalledApp
        {
            DisplayName = Path.GetFileNameWithoutExtension(targetPath),
            InstallLocation = PathSafetyGuard.IsSafeDirectoryToDelete(folder) ? folder : string.Empty,
            Publisher = "Context Menu Target"
        };
        new UninstallWizardWindow(adHoc, forcedMode: true) { Owner = this }.ShowDialog();
    }

    private void BtnToggleMonitor_Click(object sender, RoutedEventArgs e)
    {
        if (_installMonitor.IsMonitoring)
        {
            _installMonitor.Stop();
            BtnToggleMonitor.Content = "Start Live Tracking";
            TxtStatusBar.Text = "Installation Monitor stopped.";
        }
        else
        {
            _installMonitor.Start();
            BtnToggleMonitor.Content = "Stop Live Tracking";
            TxtStatusBar.Text = "Installation Monitor active — watching Program Files & AppData.";
        }
    }

    // --- LARGE FILES & DUPLICATES ---
    private void BtnBrowseLargeFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Tr.T("Select folder or drive to scan for large files") };
        if (dlg.ShowDialog() == true) TxtLargeFolder.Text = dlg.FolderName;
    }

    private async void BtnScanLargeFiles_Click(object sender, RoutedEventArgs e)
    {
        string folder = TxtLargeFolder.Text.Trim();
        if (!Directory.Exists(folder))
        {
            Msg.Show("Select a valid folder first.", "Large File Finder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        long minMb = 100;
        if (CmbLargeThreshold.SelectedItem is ComboBoxItem ci && long.TryParse(ci.Tag?.ToString(), out long parsed))
            minMb = parsed;

        TxtLargeFileSummary.Text = $"Scanning {folder} for files >= {minMb} MB...";
        var found = await _largeFileFinder.ScanLargeFilesAsync(folder, minMb * 1048576L);
        _largeFileItems.Clear();
        foreach (var f in found) _largeFileItems.Add(f);

        double totalGb = found.Sum(x => x.SizeBytes) / 1073741824.0;
        TxtLargeFileSummary.Text = $"Found {found.Count} large files totaling {totalGb:0.00} GB.";
    }

    private void BtnDeleteLargeFiles_Click(object sender, RoutedEventArgs e)
    {
        int picked = _largeFileItems.Count(i => i.IsSelected);
        if (picked == 0 || !Confirm($"Delete {picked} ticked file(s)?\n\nThey go to the Recycle Bin. A file on a USB drive, or one too big for the bin, is deleted for good.", "Large File Finder")) return;
        var (deleted, freed) = _largeFileFinder.DeleteSelected(_largeFileItems);
        var remaining = _largeFileItems.Where(i => File.Exists(i.FullPath)).ToList();
        _largeFileItems.Clear();
        foreach (var r in remaining) _largeFileItems.Add(r);
        Msg.Show($"Deleted {deleted} large file(s) and freed {freed / 1048576.0:0.0} MB.", "Large File Finder", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnBrowseDupFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Tr.T("Select folder to scan for duplicate files") };
        if (dlg.ShowDialog() == true) TxtDupFolder.Text = dlg.FolderName;
    }

    private async void BtnScanDuplicates_Click(object sender, RoutedEventArgs e)
    {
        string folder = TxtDupFolder.Text.Trim();
        if (!Directory.Exists(folder))
        {
            Msg.Show("Select a valid directory first.", "Duplicate Finder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        TxtDupSummary.Text = $"Scanning {folder} with SHA-256 hashing...";
        var found = await _dupFinder.FindDuplicatesAsync(folder);
        _dupItems.Clear();
        foreach (var item in found) _dupItems.Add(item);

        double reclaimMb = found.Where(f => f.IsSelected).Sum(f => f.SizeBytes) / 1048576.0;
        TxtDupSummary.Text = found.Count > 0
            ? $"Found {found.Count} matching files ({reclaimMb:0.0} MB recoverable by deleting duplicates)."
            : "No duplicate files found in this folder.";
    }

    private void BtnDeleteDuplicates_Click(object sender, RoutedEventArgs e)
    {
        int picked = _dupItems.Count(i => i.IsSelected);
        if (picked == 0 || !Confirm($"Delete {picked} ticked file(s)?\n\nThey go to the Recycle Bin. A file on a USB drive, or one too big for the bin, is deleted for good.", "Duplicate Finder")) return;
        var (deleted, freed) = _dupFinder.DeleteSelected(_dupItems);
        var remaining = _dupItems.Where(i => File.Exists(i.FullPath)).ToList();
        _dupItems.Clear();
        foreach (var r in remaining) _dupItems.Add(r);
        Msg.Show($"Deleted {deleted} duplicate file(s) and freed {freed / 1048576.0:0.0} MB.", "Duplicate Finder", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- FILE UNLOCKER ---
    private void BtnBrowseLockFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Tr.T("Select locked file to inspect") };
        if (dlg.ShowDialog() == true) TxtLockedFilePath.Text = dlg.FileName;
    }

    private void BtnCheckLocks_Click(object sender, RoutedEventArgs e)
    {
        string path = TxtLockedFilePath.Text.Trim();
        if (!File.Exists(path))
        {
            Msg.Show("Select an existing file first.", "File Unlocker", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var lockers = _fileUnlocker.FindLockingProcesses(path);
        LockersGrid.ItemsSource = lockers;
        TxtUnlockerStatus.Text = lockers.Count > 0
            ? $"Found {lockers.Count} process(es) currently holding locks on this file."
            : "No active user-mode locks detected on this file.";
    }

    private void BtnUnlockOnly_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm("Close the programs using this file? Unsaved work in them will be lost.", "File Unlocker")) return;
        var (_, msg) = _fileUnlocker.UnlockAndDelete(TxtLockedFilePath.Text.Trim(), deleteAfterUnlock: false);
        BtnCheckLocks_Click(sender, e);
        Msg.Show(msg, "File Unlocker", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnUnlockAndDelete_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm($"Close the programs using this file and delete it for good?\n\n{TxtLockedFilePath.Text.Trim()}", "File Unlocker")) return;
        var (_, msg) = _fileUnlocker.UnlockAndDelete(TxtLockedFilePath.Text.Trim(), deleteAfterUnlock: true);
        LockersGrid.ItemsSource = null;
        Msg.Show(msg, "File Unlocker", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // --- SHREDDER, CONTEXT MENU, UPDATES, HUNTER ---
    private void BtnAddShredFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true, Title = Tr.T("Select files to permanently shred") };
        if (dlg.ShowDialog() == true)
        {
            foreach (string file in dlg.FileNames)
            {
                _shredItems.Add(new ShredderTargetItem
                {
                    Path = file,
                    ItemType = "File",
                    SizeBytes = new FileInfo(file).Length
                });
            }
        }
    }

    private async void BtnRunShredder_Click(object sender, RoutedEventArgs e)
    {
        if (_shredItems.Count == 0)
        {
            Msg.Show("Add one or more files to shred first.", "File Shredder", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int passes = CmbShredPasses.SelectedIndex == 1 ? 7 : 3;
        var confirm = Msg.Show(
            $"Permanently shred {_shredItems.Count} queued item(s) using {passes}-pass overwrite?\nThis action CANNOT be undone.",
            "Confirm Permanent Shredding",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        int totalShredded = 0;
        foreach (var item in _shredItems.ToList())
        {
            TxtStatusBar.Text = $"Shredding {Path.GetFileName(item.Path)} ({passes}-pass)...";
            var (ok, _) = await _shredder.ShredPathAsync(item.Path, passes);
            totalShredded += ok;
            item.Status = ok > 0 ? "Shredded" : "Failed";
        }

        ShredderGrid.Items.Refresh();
        TxtStatusBar.Text = $"Shredded {totalShredded} file(s) permanently.";
        Msg.Show($"Successfully shredded {totalShredded} file(s).", "File Shredder", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void UpdateContextMenuStatusLabel()
    {
        bool active = _contextMenu.IsRegistered();
        TxtContextMenuStatus.Text = active
            ? "DeepUninstaller Right-Click Integration: Enabled"
            : "DeepUninstaller Right-Click Integration: Disabled";
    }

    private void BtnEnableContextMenu_Click(object sender, RoutedEventArgs e)
    {
        bool ok = _contextMenu.RegisterContextMenu();
        UpdateContextMenuStatusLabel();
        Msg.Show(ok ? "Right-click integration enabled." : "Failed to update HKCR registry.", "Context Menu", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnDisableContextMenu_Click(object sender, RoutedEventArgs e)
    {
        bool ok = _contextMenu.UnregisterContextMenu();
        UpdateContextMenuStatusLabel();
        Msg.Show(ok ? "Right-click integration removed." : "Failed to remove registry keys.", "Context Menu", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnToggleShellEntry_Click(object sender, RoutedEventArgs e)
    {
        if (ContextMenuGrid.SelectedItem is not ContextMenuEntry entry) return;
        if (_contextMenuManager.ToggleEntry(entry))
            ContextMenuGrid.ItemsSource = _contextMenuManager.ScanShellEntries();
    }

    private void BtnDeleteShellEntry_Click(object sender, RoutedEventArgs e)
    {
        if (ContextMenuGrid.SelectedItem is not ContextMenuEntry entry) return;
        var confirm = Msg.Show($"Delete shell entry '{entry.DisplayLabel}' ({entry.RegistryPath})?", "Context Menu Manager", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        if (_contextMenuManager.DeleteEntry(entry))
            ContextMenuGrid.ItemsSource = _contextMenuManager.ScanShellEntries();
    }

    private void HandleContextMenuLaunchIfPending()
    {
        if (string.IsNullOrWhiteSpace(App.PendingUninstallTargetPath)) return;
        string targetPath = App.PendingUninstallTargetPath;
        string? folder = Path.GetDirectoryName(targetPath);

        var matched = _allDesktopApps.FirstOrDefault(a =>
            !string.IsNullOrWhiteSpace(a.InstallLocation) &&
            !string.IsNullOrWhiteSpace(folder) &&
            PathSafetyGuard.IsSafeDirectoryToDelete(a.InstallLocation.Trim('"')) &&
            (folder + "\\").StartsWith(a.InstallLocation.Trim('"').TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));

        if (matched is not null)
        {
            if (!Confirm($"Uninstall '{matched.DisplayName}'?", "DeepUninstaller Pro")) return;
            var wizard = new UninstallWizardWindow(matched, forcedMode: false) { Owner = this };
            wizard.ShowDialog();
        }
        else if (!string.IsNullOrWhiteSpace(folder))
        {
            LaunchForcedForFile(targetPath);
        }
    }

    private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckUpdates.IsEnabled = false;
        try
        {
            await RunUpdateCycleAsync(userRequested: true);
        }
        finally
        {
            BtnCheckUpdates.IsEnabled = true;
        }
    }

    // Checks GitHub for a newer release, downloads and verifies it in the background,
    // then asks the user to install. Runs at startup, every 6 hours and on the Check Updates button.
    private async Task RunUpdateCycleAsync(bool userRequested)
    {
        if (_updateBusy) return;
        _updateBusy = true;
        try
        {
            var (available, manifest, msg) = await _updater.CheckForUpdateAsync();
            if (!available || manifest is null)
            {
                TxtStatusBar.Text = msg;
                if (userRequested)
                    Msg.Show(msg, "Check for Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_updater.ReadyVersion != manifest.version)
            {
                TxtStatusBar.Text = $"Downloading update v{manifest.version}...";
                var progress = new Progress<int>(p => TxtStatusBar.Text = $"Downloading update v{manifest.version}... {p}%");
                var (ok, dlMsg) = await _updater.DownloadUpdateAsync(manifest, progress);
                if (!ok)
                {
                    TxtStatusBar.Text = dlMsg;
                    if (userRequested)
                        Msg.Show(dlMsg, "Auto-Updater", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            TxtStatusBar.Text = $"Update v{manifest.version} is downloaded and ready to install.";

            // Ask once per version for background checks; always ask when the user clicked the button.
            if (!userRequested && _promptedUpdateVersion == manifest.version)
                return;
            _promptedUpdateVersion = manifest.version;

            var ask = Msg.Show(
                $"Version v{manifest.version} is downloaded and verified.\n\nInstall it now? The app will close and restart with the new version.",
                "Update Ready - DeepUninstaller Pro",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (ask == MessageBoxResult.Yes)
            {
                var (installed, installMsg) = _updater.InstallReadyUpdate();
                if (installed)
                    Application.Current.Shutdown();
                else
                    Msg.Show(installMsg, "Auto-Updater", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            _updateBusy = false;
        }
    }

    private void BtnHistory_Click(object sender, RoutedEventArgs e)
    {
        var win = new HistoryWindow { Owner = this };
        win.ShowDialog();
    }

    // Side panels scale with the window and the table gets everything that is left.
    private void ApplyLayoutForWidth()
    {
        // ActualWidth is 0 until the window has been measured once.
        double w = ActualWidth > 0 ? ActualWidth : Width;
        SidebarColumn.Width = new GridLength(_subOpen ? Math.Clamp(w * 0.17, 188, 220) : 0);
        InspectorColumn.Width = new GridLength(Math.Clamp(w * 0.19, 196, 280));
        InstalledColumn.Visibility = w >= 1100 ? Visibility.Visible : Visibility.Collapsed;
        PublisherColumn.Visibility = w >= 1340 ? Visibility.Visible : Visibility.Collapsed;
        HeaderStatus.Visibility = w >= 1240 ? Visibility.Visible : Visibility.Collapsed;
        TxtHwidFooter.Visibility = w >= 1280 ? Visibility.Visible : Visibility.Collapsed;
        FooterLoad.Visibility = w >= 1100 ? Visibility.Visible : Visibility.Collapsed;
        TxtBrand.Visibility = w >= 1060 ? Visibility.Visible : Visibility.Collapsed;
        TxtBatchLabel.Text = w >= 1100 ? "Batch Uninstall" : "Batch";
        TabExtensions.Content = w >= 1100 ? "Browser Extensions" : "Extensions";
        FitNameColumn();
    }

    // The name column takes the space the other columns leave. A star width is not used here:
    // WPF squeezes the fixed columns of such a table when it is briefly too narrow and never
    // widens them again, which left the program list empty.
    private void FitNameColumn()
    {
        if (AppsGrid.ActualWidth <= 0) return;
        double others = AppsGrid.Columns
            .Where(col => !ReferenceEquals(col, NameColumn) && col.Visibility == Visibility.Visible)
            .Sum(col => col.Width.Value);
        const double scrollBar = 14;
        NameColumn.Width = new DataGridLength(Math.Max(140, AppsGrid.ActualWidth - others - scrollBar));
    }

    // Same protection for every other table in the window.
    private static void KeepFixedColumnWidths(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is DataGrid { Name: "AppsGrid" }) continue; // sized by FitNameColumn
            if (child is DataGrid grid)
            {
                foreach (var col in grid.Columns)
                    if (col.Width.IsAbsolute) col.MinWidth = Math.Max(col.MinWidth, col.Width.Value);
            }
            else KeepFixedColumnWidths(child);
        }
    }

    private void BtnHunterMode_Click(object sender, RoutedEventArgs e)
    {
        var hunter = new HunterModeWindow();
        hunter.Show();
    }

    private void RefreshLicenseBadge()
    {
        var lic = LicenseVerifier.GetCurrentLicenseStatus();
        TxtLicenseBadge.Text = lic.IsActivated
            ? $"License: {lic.Tier} ({lic.Owner})"
            : "License: Community (Click to Activate)";
    }

    private void BtnOpenLicense_Click(object sender, RoutedEventArgs e)
    {
        var win = new LicenseWindow { Owner = this };
        win.ShowDialog();
        RefreshLicenseBadge();
    }

    // --- PRIVACY & NETWORK GUARD ---
    private async Task RefreshPrivacyGuardInternalAsync()
    {
        TxtPrivacyGuardSummary.Text = "Scanning active outbound TCP connections and Windows Camera/Mic ConsentStore...";
        var netTask = _networkGuard.GetActiveConnectionsAsync();
        var camMicTask = Task.Run(() => _privacyGuard.ScanCameraAndMicUsage());

        var netList = await netTask;
        var camList = await camMicTask;

        NetworkGrid.ItemsSource = netList;
        CamMicGrid.ItemsSource = camList;

        int unsignedNet = netList.Count(n => n.SignatureStatus.StartsWith("Unsigned", StringComparison.OrdinalIgnoreCase));
        int liveDevices = camList.Count(c => c.IsCurrentlyActive);

        TxtPrivacyGuardSummary.Text =
            $"Active Outbound Connections: {netList.Count} ({unsignedNet} unsigned)  •  Live Camera/Mic Apps: {liveDevices}";
    }

    private async void BtnRefreshPrivacyGuard_Click(object sender, RoutedEventArgs e) =>
        await RefreshPrivacyGuardInternalAsync();

    private void BtnToggleCamMicAlerts_Click(object sender, RoutedEventArgs e)
    {
        if (_privacyGuard.IsLiveAlertRunning)
        {
            _privacyGuard.StopLiveAlertMonitoring();
            BtnToggleCamMicAlerts.Content = "Live Cam/Mic Alerts: Off";
            TxtStatusBar.Text = "Live Camera/Microphone alert monitor stopped.";
        }
        else
        {
            _privacyGuard.StartLiveAlertMonitoring();
            BtnToggleCamMicAlerts.Content = "Live Cam/Mic Alerts: Active";
            TxtStatusBar.Text = "Live Camera/Microphone alert monitor active (5s polling).";
        }
    }

    private async void BtnBlockAppFirewall_Click(object sender, RoutedEventArgs e)
    {
        if (NetworkGrid.SelectedItem is not NetworkConnectionItem item)
        {
            Msg.Show("Select a connection row first.", "Network Guard", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var (ok, msg) = await _networkGuard.BlockAppInFirewallAsync(item.ExecutablePath, item.ProcessName);
        Msg.Show(msg, "Windows Firewall Block", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        await RefreshPrivacyGuardInternalAsync();
    }

    private async void BtnUnblockAppFirewall_Click(object sender, RoutedEventArgs e)
    {
        if (NetworkGrid.SelectedItem is not NetworkConnectionItem item)
        {
            Msg.Show("Select a connection row first.", "Network Guard", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var (ok, msg) = await _networkGuard.UnblockAppInFirewallAsync(item.ProcessName);
        Msg.Show(msg, "Windows Firewall Unblock", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Information);
    }

    private async void BtnKillNetProcess_Click(object sender, RoutedEventArgs e)
    {
        if (NetworkGrid.SelectedItem is not NetworkConnectionItem item) return;
        try
        {
            using var proc = Process.GetProcessById(item.ProcessId);
            if (SafetyRules.IsCriticalProcess(proc))
            {
                Msg.Show($"{proc.ProcessName} is part of Windows, so it is not ended.", "Network Guard", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!Confirm($"End {proc.ProcessName}? Unsaved work in it will be lost.", "Network Guard")) return;
            proc.Kill(entireProcessTree: true);
            await RefreshPrivacyGuardInternalAsync();
            Msg.Show($"Terminated {item.ProcessName} (PID {item.ProcessId}).", "Network Guard", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Msg.Show($"Could not terminate process: {ex.Message}", "Network Guard", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnKillCamMicApp_Click(object sender, RoutedEventArgs e)
    {
        if (CamMicGrid.SelectedItem is not CameraMicUsageItem item) return;
        if (!Confirm($"End '{item.AppName}'? Unsaved work in it will be lost.", "Camera & Mic Monitor")) return;
        bool ok = PrivacyGuardService.KillAppByPathOrName(item.ExecutablePath, item.AppName);
        await RefreshPrivacyGuardInternalAsync();
        Msg.Show(
            ok ? $"Terminated '{item.AppName}'." : $"No running process matched '{item.AppName}'.",
            "Camera & Mic Monitor",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    // --- VIRUSTOTAL, RESTORE POINT MANAGER & HOSTS EDITOR ---
    private async void BtnVirusTotalApp_Click(object sender, RoutedEventArgs e)
    {
        if (AppsGrid.SelectedItem is not InstalledApp app)
        {
            Msg.Show("Select an application first.", "VirusTotal Check", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string? exePath = null;
        if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
        {
            exePath = Directory.EnumerateFiles(app.InstallLocation, "*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(exePath))
        {
            var dlg = new OpenFileDialog { Filter = "Executable (*.exe)|*.exe", Title = Tr.T($"Select main .exe for {app.DisplayName}") };
            if (dlg.ShowDialog() == true) exePath = dlg.FileName;
        }

        if (string.IsNullOrWhiteSpace(exePath)) return;

        var (ok, _, msg) = await _virusTotal.ComputeAndOpenVirusTotalAsync(exePath);
        TxtStatusBar.Text = msg;
        if (!ok) Msg.Show(msg, "VirusTotal Check", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void BtnVirusTotalNet_Click(object sender, RoutedEventArgs e)
    {
        if (NetworkGrid.SelectedItem is not NetworkConnectionItem item)
        {
            Msg.Show("Select a network connection row first.", "VirusTotal Check", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var (ok, _, msg) = await _virusTotal.ComputeAndOpenVirusTotalAsync(item.ExecutablePath);
        TxtStatusBar.Text = msg;
        if (!ok) Msg.Show(msg, "VirusTotal Check", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async Task LoadRestorePointsInternalAsync()
    {
        TxtRestorePointsSummary.Text = "Querying Windows System Restore Points...";
        var points = await _restoreManager.GetRestorePointsAsync();
        RestorePointsGrid.ItemsSource = points;
        TxtRestorePointsSummary.Text = $"Found {points.Count} System Restore Point(s) on this PC.";
    }

    private async void BtnRefreshRestorePoints_Click(object sender, RoutedEventArgs e) =>
        await LoadRestorePointsInternalAsync();

    private async void BtnDeleteRestorePoint_Click(object sender, RoutedEventArgs e)
    {
        if (RestorePointsGrid.SelectedItem is not RestorePointItem item)
        {
            Msg.Show("Select a restore point to delete.", "Restore Point Manager", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = Msg.Show(
            $"Delete System Restore Point #{item.SequenceNumber} ({item.Description})?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        bool ok = _restoreManager.DeleteRestorePoint(item.SequenceNumber);
        await LoadRestorePointsInternalAsync();
        Msg.Show(
            ok ? $"Deleted restore point #{item.SequenceNumber}." : "Failed to delete restore point (check Administrator privileges).",
            "Restore Point Manager",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void BtnApplyTelemetryBlock_Click(object sender, RoutedEventArgs e)
    {
        bool ok = _hostsService.ApplyTelemetryBlockList();
        TxtHostsEditor.Text = _hostsService.ReadRawHosts();
        Msg.Show(
            ok ? "Telemetry & ad tracker domains blocked in Windows hosts file (backup created automatically)." : "Failed to write hosts file.",
            "Hosts & Telemetry Blocker",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Error);
    }

    private void BtnRemoveTelemetryBlock_Click(object sender, RoutedEventArgs e)
    {
        bool ok = _hostsService.RemoveTelemetryBlockList();
        TxtHostsEditor.Text = _hostsService.ReadRawHosts();
        Msg.Show(
            ok ? "Removed DeepUninstaller telemetry blocklist from hosts file." : "Failed to update hosts file.",
            "Hosts & Telemetry Blocker",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Error);
    }

    private void BtnSaveHosts_Click(object sender, RoutedEventArgs e)
    {
        bool ok = _hostsService.SaveRawHosts(TxtHostsEditor.Text);
        Msg.Show(
            ok ? "Saved changes to Windows hosts file (automatic backup created)." : "Failed to save hosts file.",
            "Hosts File Editor",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Error);
    }

    // --- WINDOWS & DRIVER UPDATES ---

    private void SetWinUpdateBusy(bool busy, string? status = null)
    {
        _winUpdateBusy = busy;
        BtnCheckWindowsUpdates.IsEnabled = !busy;
        BtnCheckDriverUpdates.IsEnabled = !busy;
        BtnInstallWinUpdates.IsEnabled = !busy;
        if (status is not null) TxtWinUpdateStatus.Text = status;
    }

    private async void BtnCheckWindowsUpdates_Click(object sender, RoutedEventArgs e) => await CheckWinUpdatesAsync(drivers: false);
    private async void BtnCheckDriverUpdates_Click(object sender, RoutedEventArgs e) => await CheckWinUpdatesAsync(drivers: true);

    private async Task CheckWinUpdatesAsync(bool drivers)
    {
        if (_winUpdateBusy) return;
        SetWinUpdateBusy(true, drivers ? "Asking Windows Update for driver updates... this can take a minute." : "Asking Windows Update for updates... this can take a minute.");
        var (items, msg) = await _winUpdate.SearchAsync(drivers);
        // Keep the other kind already listed, replace only this kind.
        foreach (var old in _winUpdateItems.Where(x => x.IsDriver == drivers).ToList()) _winUpdateItems.Remove(old);
        foreach (var it in items) _winUpdateItems.Add(it);
        SetWinUpdateBusy(false, msg);
    }

    private async void BtnInstallWinUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_winUpdateBusy) return;
        var selected = _winUpdateItems.Where(x => x.IsSelected && x.ComUpdate is not null && !x.Status.StartsWith("Installed")).ToList();
        if (selected.Count == 0)
        {
            Msg.Show("Check for updates first, then tick the ones to install.", "Windows & Driver Updates", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        int drivers = selected.Count(x => x.IsDriver);
        string note = drivers > 0 ? $"\n\n{drivers} of them are drivers, so a System Restore Point is made first." : "";
        if (Msg.Show($"Install {selected.Count} update(s) now?{note}", "Windows & Driver Updates",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        SetWinUpdateBusy(true, "Starting...");
        var progress = new Progress<string>(m => TxtWinUpdateStatus.Text = m);
        var (_, _, reboot, msg) = await _winUpdate.InstallAsync(selected, progress);
        SetWinUpdateBusy(false, msg);
        WinUpdatesGrid.Items.Refresh();
        if (reboot &&
            Msg.Show(msg + "\n\nRestart the PC now?", "Restart needed", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 30 /c \"DeepUninstaller Pro: restarting to finish updates\"") { UseShellExecute = false, CreateNoWindow = true }); } catch { }
        }
    }

    private async void BtnFindMissingDrivers_Click(object sender, RoutedEventArgs e)
    {
        TxtWinUpdateStatus.Text = "Looking for devices without a working driver...";
        var list = await _winUpdate.FindMissingDriversAsync();
        _missingDrivers.Clear();
        foreach (var d in list) _missingDrivers.Add(d);
        TxtWinUpdateStatus.Text = list.Count == 0
            ? "Every device has a working driver."
            : $"{list.Count} device(s) need a driver. Pick one and press Search Selected Device. Check Driver Updates on the first tab may also find them.";
        if (list.Count > 0) MissingDriversGrid.SelectedIndex = 0;
    }

    private async void BtnSearchMissingDevice_Click(object sender, RoutedEventArgs e)
    {
        if (MissingDriversGrid.SelectedItem is not MissingDriverItem d)
        {
            Msg.Show("Press Find Devices Without Drivers, then pick a device.", "Missing Drivers", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        TxtDriverSearch.Text = d.SearchKey;
        await SearchCatalogAsync(d.SearchKey);
    }

    private async void BtnSearchDrivers_Click(object sender, RoutedEventArgs e) => await SearchCatalogAsync(TxtDriverSearch.Text.Trim());

    private async void TxtDriverSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await SearchCatalogAsync(TxtDriverSearch.Text.Trim());
    }

    private async Task SearchCatalogAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        TxtWinUpdateStatus.Text = $"Searching the Microsoft Update Catalog for \"{query}\"...";
        var (items, msg) = await _winUpdate.SearchCatalogAsync(query);
        _catalogDrivers.Clear();
        foreach (var it in items) _catalogDrivers.Add(it);
        TxtWinUpdateStatus.Text = msg;
        if (items.Count > 0) CatalogDriversGrid.SelectedIndex = 0;
    }

    private void BtnOpenCatalog_Click(object sender, RoutedEventArgs e)
    {
        string q = TxtDriverSearch.Text.Trim();
        if (q.Length == 0 && MissingDriversGrid.SelectedItem is MissingDriverItem d) q = d.SearchKey;
        if (q.Length == 0) return;
        WindowsUpdateService.OpenInBrowser(WindowsUpdateService.CatalogSearchPage(q));
    }

    private async void BtnDownloadCatalogDriver_Click(object sender, RoutedEventArgs e)
    {
        if (CatalogDriversGrid.SelectedItem is not CatalogDriverItem item)
        {
            Msg.Show("Search first, then pick a driver from the list.", "Download Driver", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        item.Status = "Downloading...";
        var progress = new Progress<int>(p => item.Status = $"Downloading {p}%");
        var (ok, path, msg) = await _winUpdate.DownloadCatalogDriverAsync(item, progress);
        item.Status = ok ? "Downloaded" : "Download failed";
        if (ok) item.FilePath = path;
        TxtWinUpdateStatus.Text = msg + (ok ? " Press Install Downloaded to install it." : "");
    }

    private async void BtnInstallCatalogDriver_Click(object sender, RoutedEventArgs e)
    {
        if (CatalogDriversGrid.SelectedItem is not CatalogDriverItem item || !item.IsDownloaded)
        {
            Msg.Show("Download the selected driver first.", "Install Driver", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await InstallDriverFileWithConfirmAsync(item.FilePath, item);
    }

    private void BtnOpenDriverFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(WindowsUpdateService.DownloadFolder);
        WindowsUpdateService.OpenInBrowser(WindowsUpdateService.DownloadFolder);
    }

    private (string Maker, string Model)? _pcInfo;

    private void LoadPcMakerInfo()
    {
        _pcInfo ??= WindowsUpdateService.GetPcMakerAndModel();
        var (maker, model) = _pcInfo.Value;
        TxtPcModel.Text = string.IsNullOrWhiteSpace(maker) && string.IsNullOrWhiteSpace(model)
            ? "Could not read the PC maker"
            : $"{maker}  {model}".Trim();
        BtnOpenMakerSupport.Content = string.IsNullOrWhiteSpace(maker) ? "Search Drivers Online" : $"Open {maker.Split(' ')[0]} Support Page";
    }

    private void BtnOpenMakerSupport_Click(object sender, RoutedEventArgs e)
    {
        _pcInfo ??= WindowsUpdateService.GetPcMakerAndModel();
        var (maker, model) = _pcInfo.Value;
        WindowsUpdateService.OpenInBrowser(WindowsUpdateService.GetMakerSupportUrl(maker, model));
    }

    private async void BtnInstallDriverFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Tr.T("Pick the driver you downloaded"),
            Filter = "Driver files (*.exe;*.msi;*.inf;*.cab;*.zip)|*.exe;*.msi;*.inf;*.cab;*.zip",
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        if (dlg.ShowDialog(this) != true) return;
        await InstallDriverFileWithConfirmAsync(dlg.FileName, null);
    }

    private async Task InstallDriverFileWithConfirmAsync(string path, CatalogDriverItem? item)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        string signerLine = "";
        if (ext is ".exe" or ".msi" or ".cab")
        {
            var (signed, signer) = WindowsUpdateService.CheckSignature(path);
            if (!signed)
            {
                Msg.Show($"{Path.GetFileName(path)} has no valid digital signature, so it will not be installed. Download it again from the maker's own site.",
                    "Driver not signed", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            signerLine = $"\nSigned by: {(string.IsNullOrWhiteSpace(signer) ? "a valid publisher" : signer)}";
        }
        if (Msg.Show($"Install this driver?\n\n{Path.GetFileName(path)}{signerLine}\n\nA System Restore Point is made first.",
                "Install Driver", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        if (item is not null) item.Status = "Installing...";
        var progress = new Progress<string>(m => TxtWinUpdateStatus.Text = m);
        var (ok, msg) = await _winUpdate.InstallDriverFileAsync(path, progress);
        if (item is not null) item.Status = ok ? "Installed" : "Install failed";
        TxtWinUpdateStatus.Text = msg;
        Msg.Show(msg, "Install Driver", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
