using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

public partial class AutoCleanView : UserControl
{
    // The first check waits a minute so it does not slow down start-up.
    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool _running;

    public AutoCleanView()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = TimeSpan.FromMinutes(5);
            if (AutoCleanService.IsDue(AppSettingsService.Load(), DateTime.UtcNow)) await CleanAsync();
        };
        _timer.Start();
        Refresh();
    }

    public void Refresh()
    {
        var settings = AppSettingsService.Load();
        Body.Children.Clear();

        var enable = new CheckBox
        {
            IsChecked = settings.AutoCleanEnabled,
            Content = Lang.T("Turn Auto Clean on", "অটো ক্লিন চালু করুন"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold
        };
        enable.SetResourceReference(ForegroundProperty, "TextPrimary");
        enable.Click += (_, _) => Change(s => s.AutoCleanEnabled = enable.IsChecked == true);

        var intervals = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        intervals.Children.Add(Lang.Text(Lang.T("How often:  ", "কতক্ষণ পরপর:  "), 12.5, "TextSecondary"));
        foreach (int hours in AutoCleanService.IntervalHours)
        {
            var option = new RadioButton
            {
                GroupName = "AutoCleanInterval",
                IsChecked = settings.AutoCleanHours == hours,
                Margin = new Thickness(0, 0, 18, 0),
                Content = hours switch
                {
                    6 => Lang.T("6 hours", "৬ ঘণ্টা"),
                    24 => Lang.T("Every day", "প্রতিদিন"),
                    72 => Lang.T("3 days", "৩ দিন"),
                    _ => Lang.T("Every week", "প্রতি সপ্তাহে")
                }
            };
            option.SetResourceReference(ForegroundProperty, "TextPrimary");
            option.Click += (_, _) => Change(s => s.AutoCleanHours = hours);
            intervals.Children.Add(option);
        }

        var note = Lang.Text(Lang.T(
            "It works only while DeepUninstaller is open. If a clean was missed, it runs about a minute after you open the app.",
            "DeepUninstaller খোলা থাকলেই কেবল কাজ করে। কোনোবার বাদ পড়লে অ্যাপ খোলার মিনিটখানেক পর পরিষ্কার হবে।"), 12, "TextMuted");
        note.Margin = new Thickness(0, 10, 0, 0);

        var switches = new StackPanel();
        switches.Children.Add(enable);
        switches.Children.Add(intervals);
        switches.Children.Add(note);
        Body.Children.Add(Lang.Card(switches));

        var status = new StackPanel();
        string last = settings.AutoCleanLastRunUtc is DateTime at
            ? Lang.T($"Last clean: {at.ToLocalTime():dd MMM, h:mm tt}. Removed {settings.AutoCleanLastFiles:N0} files ({settings.AutoCleanLastBytes / 1048576.0:0.0} MB).",
                     $"শেষ পরিষ্কার: {at.ToLocalTime():dd MMM, h:mm tt}। {settings.AutoCleanLastFiles:N0}টি ফাইল মুছেছে ({settings.AutoCleanLastBytes / 1048576.0:0.0} MB)।")
            : Lang.T("No clean has run yet.", "এখনো কোনো পরিষ্কার হয়নি।");
        status.Children.Add(Lang.Text(_running ? Lang.T("Cleaning now...", "পরিষ্কার হচ্ছে...") : last, 13));

        var run = new Button
        {
            Content = Lang.T("Clean now", "এখনই পরিষ্কার করুন"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0),
            IsEnabled = !_running
        };
        run.SetResourceReference(StyleProperty, "PrimaryButtonStyle");
        AutomationProperties.SetAutomationId(run, "BtnAutoCleanNow");
        run.Click += async (_, _) => await CleanAsync();
        status.Children.Add(run);
        Body.Children.Add(Lang.Card(status));

        var scope = new StackPanel();
        scope.Children.Add(Lang.Text(Lang.T("What it cleans (only files older than one day)", "কী কী পরিষ্কার করে (শুধু এক দিনের বেশি পুরোনো ফাইল)"), 13.5, bold: true));
        foreach (var (en, bn, path) in AutoCleanService.Targets())
        {
            var row = Lang.Text($"•  {Lang.T(en, bn)}\n     {path}", 12, "TextSecondary");
            row.Margin = new Thickness(0, 6, 0, 0);
            scope.Children.Add(row);
        }
        var never = Lang.Text(Lang.T("It never touches drivers, services, the registry or your own documents.",
            "ড্রাইভার, সার্ভিস, রেজিস্ট্রি বা আপনার নিজের ডকুমেন্টে কখনো হাত দেয় না।"), 12, "SuccessColor");
        never.Margin = new Thickness(0, 10, 0, 0);
        scope.Children.Add(never);
        Body.Children.Add(Lang.Card(scope));
    }

    private void Change(Action<AppSettings> edit)
    {
        var settings = AppSettingsService.Load();
        edit(settings);
        AppSettingsService.Save(settings);
    }

    private async Task CleanAsync()
    {
        if (_running) return;
        _running = true;
        Refresh();
        try
        {
            var (files, bytes) = await AutoCleanService.RunAsync();
            Change(s =>
            {
                s.AutoCleanLastRunUtc = DateTime.UtcNow;
                s.AutoCleanLastFiles = files;
                s.AutoCleanLastBytes = bytes;
            });
        }
        finally
        {
            _running = false;
            Refresh();
        }
    }
}
