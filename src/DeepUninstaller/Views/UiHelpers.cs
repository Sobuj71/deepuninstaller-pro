using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DeepUninstaller.Views;

/// <summary>Marks the sidebar button of the page that is currently open.</summary>
public static class NavState
{
    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.RegisterAttached("IsActive", typeof(bool), typeof(NavState), new PropertyMetadata(false));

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
        ["PrivacyGuard"] = "\uEA18",
        ["Tracks"] = "\uE81C",
        ["Startup"] = "\uE7E8",
        ["Services"] = "\uE713",
        ["Debloat"] = "\uE945",
        ["Winget"] = "\uE896",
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
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string tag && Glyphs.TryGetValue(tag, out var g) ? g : "\uE8A5";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
