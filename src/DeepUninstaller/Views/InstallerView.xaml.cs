using System.Windows;
using System.Windows.Controls;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

public partial class InstallerView : UserControl
{
    private readonly Dictionary<string, CheckBox> _boxes = new();
    private readonly Dictionary<string, TextBlock> _states = new();
    private bool _installing;
    private bool _stopRequested;

    public InstallerView()
    {
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        if (_installing) return; // keep the progress on screen
        var ticked = _boxes.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToHashSet();
        _boxes.Clear();
        _states.Clear();
        Body.Children.Clear();
        TxtStatus.Text = Lang.T("Tick the programs you want, then press Install. They come from Microsoft's winget list and need internet.",
            "যেগুলো চান টিক দিন, তারপর ইনস্টল চাপুন। Microsoft-এর winget তালিকা থেকে নামে, ইন্টারনেট লাগে।");

        foreach (var category in SoftwareInstallerService.Catalog)
        {
            var list = new StackPanel();
            list.Children.Add(Lang.Text(Lang.T(category.En, category.Bn), 13.5, bold: true));
            var grid = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var package in category.Packages)
            {
                var name = Lang.Text(package.Name, 12.5);
                var state = Lang.Text("", 11, "TextMuted");
                var labels = new StackPanel { Width = 190, Margin = new Thickness(8, 0, 0, 0) };
                labels.Children.Add(name);
                labels.Children.Add(state);
                var box = new CheckBox { Content = labels, Margin = new Thickness(0, 6, 8, 6), IsChecked = ticked.Contains(package.Id) };
                box.ToolTip = package.Id;
                System.Windows.Automation.AutomationProperties.SetName(box, package.Name);
                _boxes[package.Id] = box;
                _states[package.Id] = state;
                grid.Children.Add(box);
            }
            list.Children.Add(grid);
            Body.Children.Add(Lang.Card(list));
        }
    }

    private void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        _stopRequested = true;
        BtnStop.IsEnabled = false;
        TxtStatus.Text = Lang.T("Stopping after the current program...", "চলতি প্রোগ্রামটি শেষ হলে থামবে...");
    }

    private async void BtnInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_installing) return;
        var selected = SoftwareInstallerService.Catalog.SelectMany(c => c.Packages)
            .Where(p => _boxes[p.Id].IsChecked == true).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(Lang.T("Tick at least one program.", "অন্তত একটি প্রোগ্রামে টিক দিন।"), "DeepUninstaller Pro");
            return;
        }

        var confirm = MessageBox.Show(
            Lang.T($"Install these {selected.Count} program(s)?\n\n", $"এই {selected.Count}টি প্রোগ্রাম ইনস্টল করবেন?\n\n")
            + string.Join("\n", selected.Select(p => "• " + p.Name))
            + Lang.T("\n\nThis accepts each publisher's licence terms. A program that is already installed may be updated.",
                     "\n\nইনস্টল করলে প্রতিটি সফটওয়্যারের লাইসেন্স শর্ত মেনে নেওয়া হয়। আগে থেকে থাকা প্রোগ্রাম আপডেট হতে পারে।"),
            "DeepUninstaller Pro", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _installing = true;
        _stopRequested = false;
        BtnInstall.IsEnabled = false;
        Body.IsEnabled = false;
        BtnStop.IsEnabled = true;
        BtnStop.Visibility = Visibility.Visible;
        int ok = 0, failed = 0;
        try
        {
            if (!await SoftwareInstallerService.IsWingetAvailableAsync())
            {
                TxtStatus.Text = Lang.T("winget was not found. Install \"App Installer\" from the Microsoft Store, then try again.",
                    "winget পাওয়া যায়নি। Microsoft Store থেকে \"App Installer\" ইনস্টল করে আবার চেষ্টা করুন।");
                return;
            }
            foreach (var package in selected) _states[package.Id].Text = Lang.T("Waiting", "অপেক্ষায়");
            for (int i = 0; i < selected.Count; i++)
            {
                var package = selected[i];
                var state = _states[package.Id];
                if (_stopRequested)
                {
                    state.Text = Lang.T("Not installed (stopped)", "ইনস্টল হয়নি (থামানো)");
                    continue;
                }
                TxtStatus.Text = Lang.T($"Installing {package.Name} ({i + 1} of {selected.Count})...",
                    $"{package.Name} ইনস্টল হচ্ছে ({selected.Count}টির মধ্যে {i + 1})...");
                state.Text = Lang.T("Installing...", "ইনস্টল হচ্ছে...");
                var (result, code) = await SoftwareInstallerService.InstallAsync(package.Id);
                state.Text = result switch
                {
                    InstallResult.Installed => Lang.T("Installed", "ইনস্টল হয়েছে"),
                    InstallResult.AlreadyInstalled => Lang.T("Already installed", "আগে থেকেই আছে"),
                    _ => Lang.T($"Failed (0x{code:X8})", $"হয়নি (0x{code:X8})")
                };
                state.SetResourceReference(TextBlock.ForegroundProperty, result == InstallResult.Failed ? "DangerColor" : "SuccessColor");
                if (result == InstallResult.Failed) failed++;
                else
                {
                    ok++;
                    _boxes[package.Id].IsChecked = false;
                }
            }
            TxtStatus.Text = Lang.T($"Done: {ok} ready, {failed} failed.", $"শেষ: {ok}টি ঠিকঠাক, {failed}টি হয়নি।");
        }
        finally
        {
            _installing = false;
            Body.IsEnabled = true;
            BtnInstall.IsEnabled = true;
            BtnStop.Visibility = Visibility.Collapsed;
        }
    }
}
