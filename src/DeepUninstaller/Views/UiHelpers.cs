using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DeepUninstaller.Views;

/// <summary>Marks the sidebar button of the page that is currently open.</summary>
public static class NavState
{
    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.RegisterAttached("IsActive", typeof(bool), typeof(NavState), new PropertyMetadata(false));

    public static readonly DependencyProperty CountProperty =
        DependencyProperty.RegisterAttached("Count", typeof(string), typeof(NavState), new PropertyMetadata(string.Empty));

    public static string GetCount(DependencyObject d) => (string)d.GetValue(CountProperty);
    public static void SetCount(DependencyObject d, string value) => d.SetValue(CountProperty, value);

    public static bool GetIsActive(DependencyObject d) => (bool)d.GetValue(IsActiveProperty);
    public static void SetIsActive(DependencyObject d, bool value) => d.SetValue(IsActiveProperty, value);
}

/// <summary>Icon glyph (Segoe Fluent Icons / Segoe MDL2 Assets) for each sidebar page tag.</summary>
public sealed class NavIconConverter : IValueConverter
{
    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Health"] = "\uE95E",
        ["Programs"] = "\uE71D",
        ["Uwp"] = "\uE719",
        ["Batch"] = "\uE762",
        ["Monitor"] = "\uE7B3",
        ["Junk"] = "\uE74D",
        ["AutoClean"] = "\uE823",
        ["Installer"] = "\uE710",
        ["Doctor"] = "\uE90F",
        ["PrivacyGuard"] = "\uEA18",
        ["Tracks"] = "\uE81C",
        ["Startup"] = "\uE7E8",
        ["Debloat"] = "\uE945",
        ["Winget"] = "\uE896",
        ["WinUpdate"] = "\uE895",
        ["Drivers"] = "\uE772",
        ["Extensions"] = "\uEA86",
        ["Storage"] = "\uEDA2",
        ["LargeFiles"] = "\uE8B7",
        ["Duplicates"] = "\uE8C8",
        ["Quarantine"] = "\uE72E",
        ["Unlocker"] = "\uE785",
        ["Shredder"] = "\uE894",
        ["RestorePoints"] = "\uE777",
        ["HostsEditor"] = "\uE70F",
        ["ContextMenu"] = "\uE700",
        ["Hunter"] = "\uE721",
        ["Home"] = "\uE80F",
        ["Settings"] = "\uE713",
        ["RailUninstall"] = "\uE74D",
        ["RailClean"] = "\uEA99",
        ["RailUpdate"] = "\uE895",
        ["RailPrivacy"] = "\uEA18",
        ["RailTools"] = "\uE90F",
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string tag && Glyphs.TryGetValue(tag, out var g) ? g : "\uE8A5";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Opens a window at a moderate size that fits the screen it starts on, including small
/// laptops and display scaling. The user can still resize or maximise it.
/// </summary>
public static class WindowFit
{
    public static void FitToScreen(Window window, double preferredWidth, double preferredHeight, double minWidth, double minHeight)
    {
        var area = SystemParameters.WorkArea; // in device-independent pixels, so scaling is already counted
        double maxW = Math.Max(400, area.Width - 40);
        double maxH = Math.Max(300, area.Height - 40);

        window.MinWidth = Math.Min(minWidth, maxW);
        window.MinHeight = Math.Min(minHeight, maxH);
        window.Width = Math.Max(window.MinWidth, Math.Min(preferredWidth, area.Width * 0.88));
        window.Height = Math.Max(window.MinHeight, Math.Min(preferredHeight, area.Height * 0.88));
        window.WindowState = WindowState.Normal;
    }
}
