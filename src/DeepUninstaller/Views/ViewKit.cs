using System.Windows;
using System.Windows.Controls;

namespace DeepUninstaller.Views;

/// <summary>Small pieces shared by the pages built in code (home and the list of all tools).</summary>
internal static class ViewKit
{
    public static TextBlock Glyph(string glyph, double size, string color)
    {
        var icon = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.SetResourceReference(TextBlock.ForegroundProperty, color);
        return icon;
    }

    public static Border IconBox(string glyph, string color = "AccentPrimary", double side = 36)
    {
        var box = new Border { Width = side, Height = side, CornerRadius = new CornerRadius(10), Child = Glyph(glyph, side * 0.46, color) };
        box.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
        return box;
    }

    public static Border Card(UIElement child, Thickness margin = default)
    {
        var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 12), Margin = margin, Child = child };
        card.SetResourceReference(Border.BackgroundProperty, "CardGradient");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
        return card;
    }

    public static Button Button(string text, string style, Action click)
    {
        var button = new Button { Content = text };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        button.Click += (_, _) => click();
        return button;
    }
}
