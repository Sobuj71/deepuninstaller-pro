using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DeepUninstaller.Views;

/// <summary>Every tool on one page, with a line saying what it does and a box to find one by name.</summary>
public sealed class ToolsView : UserControl
{
    public event Action<string>? Go;

    private sealed record Tool(string Page, string NameKey, string English, string Bangla);

    private static readonly (string Group, Tool[] Tools)[] Groups =
    {
        ("Uninstall", new Tool[]
        {
            new("NavPrograms", "StrNavPrograms", "Remove programs completely", "প্রোগ্রাম পুরোপুরি সরান"),
            new("NavUwp", "StrNavUwp", "Apps from the Microsoft Store", "Microsoft Store থেকে নামানো অ্যাপ"),
            new("NavBatch", "StrNavBatch", "Several programs in one go", "একবারে কয়েকটি প্রোগ্রাম"),
            new("NavMonitor", "StrNavMonitor", "What a new program changes", "নতুন প্রোগ্রাম কী কী বদলায়"),
            new("NavDebloat", "StrNavDebloat", "Extra apps that came with Windows", "আগে থেকে দেওয়া বাড়তি অ্যাপ")
        }),
        ("Clean", new Tool[]
        {
            new("NavJunk", "StrNavJunk", "Delete temporary files", "জমে থাকা সাময়িক ফাইল মুছুন"),
            new("NavAutoClean", "StrNavAutoClean", "Regular cleaning by itself", "নিজে থেকেই নিয়মিত পরিষ্কার"),
            new("NavTracks", "StrNavTracks", "Recent files and browsing traces", "সাম্প্রতিক ফাইল ও ব্রাউজিং তথ্য"),
            new("NavLargeFiles", "StrNavLargeFiles", "Find files that take much space", "বেশি জায়গা নেওয়া ফাইল খুঁজুন"),
            new("NavDuplicates", "StrNavDuplicates", "Extra copies of the same file", "একই ফাইলের বাড়তি কপি"),
            new("NavStorage", "StrNavStorage", "Which folder takes how much", "কোন ফোল্ডার কতটা জায়গা নিচ্ছে"),
            new("NavShredder", "StrNavShredder", "Delete so it cannot come back", "যে ফাইল আর ফেরানো যাবে না")
        }),
        ("Update", new Tool[]
        {
            new("NavInstaller", "StrNavInstaller", "Install common software together", "দরকারি সফটওয়্যার একসাথে নামান"),
            new("NavWinget", "StrNavWinget", "Bring old programs up to date", "পুরনো প্রোগ্রাম নতুন করুন"),
            new("NavWinUpdate", "StrNavWinUpdate", "See new Windows updates", "উইন্ডোজের নতুন আপডেট দেখুন"),
            new("NavDrivers", "StrNavDrivers", "Keep or remove drivers", "ড্রাইভার রেখে দিন বা পুরনোটা সরান")
        }),
        ("Privacy", new Tool[]
        {
            new("NavPrivacyGuard", "StrNavPrivacyGuard", "See who is using the net", "কে নেট ব্যবহার করছে দেখুন"),
            new("NavHostsEditor", "StrNavHostsEditor", "Block unwanted addresses", "অনাকাঙ্ক্ষিত ঠিকানা আটকান"),
            new("NavExtensions", "StrNavExtensions", "Add-ons inside your browsers", "ব্রাউজারের বাড়তি অংশ দেখুন"),
            new("NavQuarantine", "StrNavQuarantine", "Bring back removed things", "মোছা জিনিস ফিরিয়ে আনুন"),
            new("NavRestorePoints", "StrNavRestorePoints", "Take Windows back in time", "উইন্ডোজ আগের অবস্থায় নিন")
        }),
        ("Tools", new Tool[]
        {
            new("NavDoctor", "StrNavDoctor", "Simple fixes for common trouble", "সাধারণ সমস্যার সহজ সমাধান"),
            new("NavHealth", "StrNavHealth", "A quick check of the whole PC", "পুরো পিসি একবারে পরীক্ষা"),
            new("NavStartup", "StrNavStartup", "Make Windows start faster", "চালু হতে দেরি কমান"),
            new("NavContextMenu", "StrNavContextMenu", "Tidy the right-click menu", "ডান-ক্লিকের বাড়তি লেখা সরান"),
            new("NavUnlocker", "StrNavUnlocker", "A file that will not delete", "যে ফাইল মোছা যাচ্ছে না"),
            new("Hunter", "StrNavHunter", "Point at a window to catch it", "জানালা দেখিয়ে প্রোগ্রাম ধরুন")
        })
    };

    private string _find = string.Empty;
    private readonly Grid _columns = new();

    public void Refresh()
    {
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(Lang.Text(Lang.T("All tools", "সব টুল"), 22, bold: true));
        head.Children.Add(Lang.Text(Lang.T("Type a name to find one", "যা দরকার, নাম লিখে খুঁজুন"), 12.5, "TextMuted"));
        var box = new TextBox { Text = _find, Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(10, 7, 10, 7) };
        box.SetResourceReference(BackgroundProperty, "BgCard");
        box.SetResourceReference(ForegroundProperty, "TextPrimary");
        box.SetResourceReference(BorderBrushProperty, "BorderSubtle");
        AutomationProperties.SetName(box, Lang.T("Find a tool", "টুল খুঁজুন"));
        box.TextChanged += (_, _) => { _find = box.Text.Trim(); Fill(); };
        head.Children.Add(box);

        // The columns are reused, so take them out of the page built last time.
        if (_columns.Parent is Panel old) old.Children.Remove(_columns);
        var page = new StackPanel();
        page.Children.Add(head);
        page.Children.Add(_columns);
        Fill();
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
    }

    private void Fill()
    {
        _columns.Children.Clear();
        _columns.ColumnDefinitions.Clear();
        var stacks = new StackPanel[3];
        for (int i = 0; i < 3; i++)
        {
            _columns.ColumnDefinitions.Add(new ColumnDefinition());
            stacks[i] = new StackPanel { Margin = new Thickness(0, 0, i < 2 ? 10 : 0, 0) };
            Grid.SetColumn(stacks[i], i);
            _columns.Children.Add(stacks[i]);
        }

        // Column each group goes in, so the three end up about the same height.
        int[] column = { 0, 1, 0, 2, 2 };
        for (int g = 0; g < Groups.Length; g++)
        {
            var list = new StackPanel();
            var (group, tools) = Groups[g];
            var title = Lang.Text(Application.Current.TryFindResource("StrGrp" + group) as string ?? group, 13, "AccentPrimary", bold: true);
            title.Margin = new Thickness(0, 0, 0, 4);
            list.Children.Add(title);
            foreach (var tool in tools)
            {
                string name = Application.Current.TryFindResource(tool.NameKey) as string ?? tool.Page;
                string about = Lang.T(tool.English, tool.Bangla);
                if (_find.Length > 0 && !name.Contains(_find, StringComparison.OrdinalIgnoreCase) && !about.Contains(_find, StringComparison.OrdinalIgnoreCase))
                    continue;
                var text = new StackPanel();
                text.Children.Add(Lang.Text(name, 12.5, bold: true));
                text.Children.Add(Lang.Text(about, 11.5, "TextMuted"));
                var button = new Button { Content = text, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 0, 4) };
                button.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
                AutomationProperties.SetName(button, name);
                button.Click += (_, _) => Go?.Invoke(tool.Page);
                list.Children.Add(button);
            }
            if (list.Children.Count > 1) stacks[column[g]].Children.Add(ViewKit.Card(list, new Thickness(0, 0, 0, 10)));
        }
    }
}
