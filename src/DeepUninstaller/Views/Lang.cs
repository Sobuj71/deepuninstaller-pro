using System.Windows;
using System.Windows.Controls;

namespace DeepUninstaller.Views;

/// <summary>Text for pages built in code, following the language picked in the sidebar.</summary>
internal static class Lang
{
    public static bool IsBangla => Application.Current.TryFindResource("StrLangCode") as string == "bn-BD";

    public static string T(string en, string bn) => IsBangla ? bn : en;

    public static TextBlock Text(string text, double size, string color = "TextPrimary", bool bold = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, color);
        return block;
    }

    public static Border Card(UIElement child)
    {
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 0, 0, 10),
            Child = child
        };
        card.SetResourceReference(Border.BackgroundProperty, "BgSecondary");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
        return card;
    }
}
