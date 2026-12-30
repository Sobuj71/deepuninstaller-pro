// Test only: opens every page in Bangla and reports text that does not fit where it is shown.
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DeepUninstaller.Views;

namespace LayoutCheck;

internal static class Program
{
    private static readonly SortedSet<string> Cut = new(StringComparer.Ordinal);
    private static int _checked;

    private static void Report(string what, object error) =>
        Console.WriteLine($"::error::Layout check {what}: {error.ToString()!.ReplaceLineEndings(" ")}");

    [STAThread]
    private static int Main()
    {
        int exit = 1;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report("unhandled", e.ExceptionObject);
        try
        {
            Console.WriteLine("::notice::Layout check: starting");
            var app = new DeepUninstaller.App();
            app.InitializeComponent();
            app.StartupUri = new Uri("/DeepUninstallerPro;component/Views/MainWindow.xaml", UriKind.Relative);
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += (_, e) => Report("window error", e.Exception);
            app.Exit += (_, e) => Console.WriteLine($"::notice::Layout check: app exit {e.ApplicationExitCode}");
            app.Dispatcher.InvokeAsync(async () =>
            {
                try { exit = await RunAsync(app); }
                catch (Exception ex) { Report("crashed", ex); }
                app.Shutdown();
            }, DispatcherPriority.ApplicationIdle);
            app.Run();
        }
        catch (Exception ex) { Report("could not start", ex); }
        return exit;
    }

    private static async Task<int> RunAsync(Application app)
    {
        for (int i = 0; i < 100 && app.MainWindow is not MainWindow; i++) await Task.Delay(100);
        var window = (MainWindow)app.MainWindow!;
        app.Resources.MergedDictionaries[1] = new ResourceDictionary
            { Source = new Uri("/DeepUninstallerPro;component/Languages/bn-BD.xaml", UriKind.Relative) };
        DeepUninstaller.Services.Tr.Bangla = true;
        await Task.Delay(15000);

        foreach (var (width, height) in new[] { (900.0, 600.0), (1040.0, 700.0) })
        {
            window.Width = width;
            window.Height = height;
            foreach (string group in new[] { "Clean", "Update", "Privacy", "Tools" })
                ((StackPanel)window.FindName($"Grp{group}Items")).Visibility = Visibility.Visible;
            foreach (string page in new[]
                     {
                         "Health", "Programs", "Uwp", "Batch", "Monitor", "Debloat", "Junk", "AutoClean", "Tracks", "LargeFiles",
                         "Duplicates", "Storage", "Shredder", "Installer", "Winget", "WinUpdate", "Drivers", "PrivacyGuard",
                         "HostsEditor", "Extensions", "Quarantine", "RestorePoints", "Doctor", "Startup", "ContextMenu", "Unlocker"
                     })
            {
                var button = (Button)window.FindName("Nav" + page);
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Task.Delay(2500);
                Check(window, $"{page}@{width}");
                // Every tab of a page with tabs.
                foreach (var tabs in All<TabControl>(window).Where(t => t.IsVisible).ToList())
                {
                    for (int t = 1; t < tabs.Items.Count; t++)
                    {
                        tabs.SelectedIndex = t;
                        await Task.Delay(800);
                        Check(window, $"{page}-tab{t}@{width}");
                    }
                    tabs.SelectedIndex = 0;
                }
            }
        }

        foreach (Window dialog in new Window[] { new HistoryWindow(), new LicenseWindow(), new HunterModeWindow() })
        {
            dialog.Show();
            await Task.Delay(1500);
            Check(dialog, dialog.GetType().Name);
            dialog.Close();
        }

        Console.WriteLine($"::notice::Layout: {_checked} Bangla texts measured, {Cut.Count} do not fit");
        string all = string.Join(" ;; ", Cut);
        for (int i = 0; i < all.Length && i < 27000; i += 3000)
            Console.WriteLine($"::notice::{all.Substring(i, Math.Min(3000, all.Length - i))}");
        return 0;
    }

    private static IEnumerable<T> All<T>(DependencyObject node) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T match) yield return match;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    private static void Check(Window window, string page)
    {
        window.UpdateLayout();
        foreach (var block in All<TextBlock>(window))
        {
            string text = block.Text;
            if (!block.IsVisible || !text.Any(c => c is >= '\u0980' and <= '\u09FF')) continue;
            _checked++;

            var full = new FormattedText(text, CultureInfo.CurrentUICulture, block.FlowDirection,
                new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch),
                block.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(block).PixelsPerDip);
            double room = block.ActualWidth - block.Padding.Left - block.Padding.Right;
            string? why = null;
            if (block.TextWrapping == TextWrapping.NoWrap)
            {
                if (full.Width > room + 1.5) why = $"needs {full.Width:0} has {room:0}";
            }
            else if (room > 0)
            {
                full.MaxTextWidth = room;
                if (full.Height > block.ActualHeight + 3) why = $"needs height {full.Height:0} has {block.ActualHeight:0}";
            }

            // Laid out past the edge of something that cuts it off (the window, a button, a card).
            for (DependencyObject? up = VisualTreeHelper.GetParent(block); why is null && up is not null; up = VisualTreeHelper.GetParent(up))
            {
                if (up is ScrollContentPresenter or DataGridCellsPanel or DataGridColumnHeadersPresenter) break; // scrolls, so nothing is lost
                if (up is not FrameworkElement box || (LayoutInformation.GetLayoutClip(box) is null && !box.ClipToBounds && box is not Window)) continue;
                var rect = block.TransformToAncestor(box).TransformBounds(new Rect(0, 0, Math.Min(block.ActualWidth, full.Width), block.ActualHeight));
                if (rect.Right > box.ActualWidth + 1.5) why = $"past the right edge by {rect.Right - box.ActualWidth:0}";
                else if (box is not Window && rect.Bottom > box.ActualHeight + 3) why = $"past the bottom by {rect.Bottom - box.ActualHeight:0}";
            }

            if (why is not null)
                Cut.Add($"{page}: {(text.Length > 40 ? text[..40] : text)} [{why}]");
        }
    }
}
