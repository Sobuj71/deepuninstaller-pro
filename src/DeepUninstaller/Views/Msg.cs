using System.Windows;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

/// <summary>MessageBox with the text and title in the chosen language.</summary>
internal static class Msg
{
    public static MessageBoxResult Show(string text, string title,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None) =>
        MessageBox.Show(Tr.T(text), Tr.T(title), buttons, image, defaultResult);
}
