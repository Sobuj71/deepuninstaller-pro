using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

/// <summary>
/// Keeps every label, button, column header and tooltip of a window in the chosen language,
/// including text the code sets later. The English original is remembered for switching back.
/// </summary>
internal static class AutoTranslate
{
    private sealed record Shown(string English, string Text);

    private static readonly ConditionalWeakTable<object, Dictionary<string, Shown>> Memory = new();

    public static void Attach(Window window)
    {
        // Layout changes whenever text changes or new rows appear; several are handled in one pass.
        var timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(60)
        };
        timer.Tick += (_, _) => { timer.Stop(); Apply(window); };
        window.LayoutUpdated += (_, _) => { if (!timer.IsEnabled) timer.Start(); };
        window.Loaded += (_, _) => Apply(window);
        window.Closed += (_, _) => timer.Stop();
    }

    public static void Apply(Window window)
    {
        Set(window, "title", window.Title, v => window.SetCurrentValue(Window.TitleProperty, v));
        Walk(window, new HashSet<DependencyObject>());
    }

    private static void Walk(DependencyObject node, HashSet<DependencyObject> seen)
    {
        if (!seen.Add(node)) return;

        if (node is FrameworkElement { ToolTip: string tip } element)
            Set(element, "tip", tip, v => element.SetCurrentValue(FrameworkElement.ToolTipProperty, v));

        switch (node)
        {
            case TextBlock block when block.Inlines.Count <= 1:
                Set(block, "text", block.Text, v => block.SetCurrentValue(TextBlock.TextProperty, v));
                break;
            case Run run when run.Parent is TextBlock parent && parent.Inlines.Count > 1:
                Set(run, "run", run.Text, v => run.SetCurrentValue(Run.TextProperty, v));
                break;
        }
        if (node is ContentControl { Content: string content } control and not Window)
            Set(control, "content", content, v => control.SetCurrentValue(ContentControl.ContentProperty, v));
        if (node is HeaderedContentControl { Header: string header } headered)
            Set(headered, "header", header, v => headered.SetCurrentValue(HeaderedContentControl.HeaderProperty, v));
        if (node is DataGrid grid)
            foreach (var column in grid.Columns)
                if (column.Header is string name)
                    Set(column, "column", name, v => column.SetCurrentValue(DataGridColumn.HeaderProperty, v));

        // Text boxes hold what the user or a file says; never change it.
        if (node is TextBox) return;

        if (node is Visual)
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Walk(VisualTreeHelper.GetChild(node, i), seen);
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>().ToList())
            Walk(child, seen);
    }

    private static void Set(object owner, string slot, string current, Action<string> write)
    {
        if (string.IsNullOrEmpty(current)) return;
        var slots = Memory.GetOrCreateValue(owner);
        string english = slots.TryGetValue(slot, out var last) && last.Text == current ? last.English : current;
        string wanted = Tr.T(english);
        if (wanted == english && english == current) return;
        slots[slot] = new Shown(english, wanted);
        if (wanted != current) write(wanted);
    }
}
