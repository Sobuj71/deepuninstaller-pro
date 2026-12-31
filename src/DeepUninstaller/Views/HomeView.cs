using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

/// <summary>First page: what is on this PC and the three things most often wanted. Only measured figures are shown.</summary>
public sealed class HomeView : UserControl
{
    /// <summary>Asks the main window to open a page, by the name of its menu button.</summary>
    public event Action<string>? Go;

    public void Refresh(int apps, double appsMb, int vaultItems, IReadOnlyList<UninstallHistoryEntry> recent)
    {
        var page = new StackPanel();

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var buttons = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var all = ViewKit.Button(Lang.T("All tools", "সব টুল"), "SecondaryButtonStyle", () => Go?.Invoke("AllTools"));
        all.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(all);
        buttons.Children.Add(ViewKit.Button(Lang.T("Check this PC", "পিসি পরীক্ষা করুন"), "SecondaryButtonStyle", () => Go?.Invoke("NavHealth")));
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(buttons);
        var title = new StackPanel();
        title.Children.Add(Lang.Text(Lang.T("Home", "হোম"), 22, bold: true));
        title.Children.Add(Lang.Text(Lang.T("What is on your computer now", "আপনার কম্পিউটারে এখন যা আছে"), 12.5, "TextMuted"));
        head.Children.Add(title);
        page.Children.Add(head);

        var drive = ReadSystemDrive();
        var stats = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 12) };
        stats.Children.Add(Stat("\uE71D", Lang.T("Installed programs", "ইনস্টল করা প্রোগ্রাম"), apps.ToString()));
        stats.Children.Add(Stat("\uEDA2", Lang.T("Used by programs", "প্রোগ্রামের দখলে"), appsMb >= 1024 ? $"{appsMb / 1024:0.0} GB" : $"{appsMb:0} MB"));
        stats.Children.Add(Stat("\uE72E", Lang.T("In the vault", "ভল্টে আছে"), vaultItems.ToString()));
        stats.Children.Add(Stat("\uE7F8", Lang.T("Free space", "খালি জায়গা"), drive is null ? "-" : $"{drive.Value.Free:0} GB"));
        page.Children.Add(stats);

        var actions = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -12, 12) };
        actions.Children.Add(Act("\uE74D", Lang.T("Remove a program", "প্রোগ্রাম সরান"),
            Lang.T("Removes it together with leftover files and registry entries.", "বাকি থেকে যাওয়া ফাইল ও রেজিস্ট্রিসহ সরান।"),
            Lang.T("Choose a program", "প্রোগ্রাম বেছে নিন"), "PrimaryButtonStyle", "NavPrograms"));
        actions.Children.Add(Act("\uEA99", Lang.T("Clean up", "পরিষ্কার করুন"),
            Lang.T("Delete temporary files and free some space.", "সাময়িক ফাইল মুছে জায়গা খালি করুন।"),
            Lang.T("Scan", "স্ক্যান করুন"), "SecondaryButtonStyle", "NavJunk"));
        actions.Children.Add(Act("\uE895", Lang.T("Update software", "সফটওয়্যার আপডেট"),
            Lang.T("Update old programs from one place.", "পুরনো প্রোগ্রাম এক জায়গা থেকে আপডেট করুন।"),
            Lang.T("See updates", "আপডেট দেখুন"), "SecondaryButtonStyle", "NavWinget"));
        page.Children.Add(actions);

        var bottom = new Grid();
        bottom.ColumnDefinitions.Add(new ColumnDefinition());
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition());
        if (drive is { } d)
        {
            var disk = new StackPanel();
            disk.Children.Add(Lang.Text(Lang.T($"{d.Name} drive", $"{d.Name} ড্রাইভ"), 13.5, bold: true));
            disk.Children.Add(Lang.Text(Lang.T($"{d.Total - d.Free:0} GB of {d.Total:0} GB used", $"{d.Total:0} GB-এর মধ্যে {d.Total - d.Free:0} GB ব্যবহার হয়েছে"), 12, "TextMuted"));
            var bar = new ProgressBar { Height = 10, Minimum = 0, Maximum = d.Total, Value = d.Total - d.Free, BorderThickness = new Thickness(0), Margin = new Thickness(0, 14, 0, 4) };
            bar.SetResourceReference(ForegroundProperty, "AccentPrimary");
            bar.SetResourceReference(BackgroundProperty, "BorderSubtle");
            disk.Children.Add(bar);
            bottom.Children.Add(ViewKit.Card(disk));
        }
        var history = new StackPanel();
        history.Children.Add(Lang.Text(Lang.T("Removed recently", "সম্প্রতি সরানো"), 13.5, bold: true));
        if (recent.Count == 0)
            history.Children.Add(Lang.Text(Lang.T("Nothing has been removed yet.", "এখনো কিছু সরানো হয়নি।"), 12, "TextMuted"));
        foreach (var entry in recent)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var when = Lang.Text($"{entry.CompletedUtc.ToLocalTime():dd MMM}", 12, "TextMuted");
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(when);
            row.Children.Add(Lang.Text(entry.AppName, 12.5));
            history.Children.Add(row);
        }
        var card = ViewKit.Card(history);
        Grid.SetColumn(card, 2);
        bottom.Children.Add(card);
        page.Children.Add(bottom);

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
    }

    private static Border Stat(string glyph, string label, string value)
    {
        var row = new DockPanel();
        var icon = ViewKit.IconBox(glyph);
        icon.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Lang.Text(label, 11.5, "TextMuted"));
        text.Children.Add(Lang.Text(value, 18, bold: true));
        row.Children.Add(text);
        return ViewKit.Card(row, new Thickness(0, 0, 10, 0));
    }

    private Border Act(string glyph, string title, string about, string button, string style, string page)
    {
        var stack = new DockPanel();
        var go = ViewKit.Button(button, style, () => Go?.Invoke(page));
        go.HorizontalAlignment = HorizontalAlignment.Left;
        go.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(go, Dock.Bottom);
        stack.Children.Add(go);
        var text = new StackPanel();
        var icon = ViewKit.IconBox(glyph);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        text.Children.Add(icon);
        var name = Lang.Text(title, 15, bold: true);
        name.Margin = new Thickness(0, 10, 0, 4);
        text.Children.Add(name);
        text.Children.Add(Lang.Text(about, 12, "TextMuted"));
        stack.Children.Add(text);
        return ViewKit.Card(stack, new Thickness(0, 0, 12, 0));
    }

    private static (string Name, double Total, double Free)? ReadSystemDrive()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            const double gb = 1024.0 * 1024 * 1024;
            return (drive.Name.TrimEnd('\\'), drive.TotalSize / gb, drive.AvailableFreeSpace / gb);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
