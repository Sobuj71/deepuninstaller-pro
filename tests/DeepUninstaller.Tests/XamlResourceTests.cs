using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace DeepUninstaller.Tests;

public sealed class XamlResourceTests
{
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly string[] ThemeFiles =
    [
        "GlassDarkTheme.xaml",
        "SteelLight.xaml",
        "CarbonEmerald.xaml",
        "MidnightSlate.xaml",
        "ObsidianBlue.xaml"
    ];

    private static readonly string[] SharedThemeKeys =
    [
        "SidebarBackgroundBrush",
        "SidebarTextBrush",
        "SidebarActiveBrush",
        "SidebarBorderBrush",
        "SidebarIconBrush",
        "ButtonIconBrush"
    ];

    [Fact]
    public void EnglishAndBengaliDictionariesHaveIdenticalKeys()
    {
        HashSet<string> englishKeys = GetResourceKeys(GetTestDataPath("Languages", "en-US.xaml"));
        HashSet<string> bengaliKeys = GetResourceKeys(GetTestDataPath("Languages", "bn-BD.xaml"));

        Assert.Empty(englishKeys.Except(bengaliKeys));
        Assert.Empty(bengaliKeys.Except(englishKeys));
    }

    [Fact]
    public void MainWindowLocalizationReferencesExistInBothLanguages()
    {
        XDocument mainWindow = XDocument.Load(GetTestDataPath("Views", "MainWindow.xaml"));
        HashSet<string> englishKeys = GetResourceKeys(GetTestDataPath("Languages", "en-US.xaml"));
        HashSet<string> bengaliKeys = GetResourceKeys(GetTestDataPath("Languages", "bn-BD.xaml"));
        var localizationReference = new Regex(@"\{(?:DynamicResource|StaticResource)\s+(Str[A-Za-z0-9_]+)\s*\}");

        HashSet<string> references = mainWindow
            .Root!
            .DescendantsAndSelf()
            .Attributes()
            .SelectMany(attribute => localizationReference.Matches(attribute.Value).Select(match => match.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(references);
        Assert.Empty(references.Except(englishKeys));
        Assert.Empty(references.Except(bengaliKeys));
    }

    [Fact]
    public void EveryThemeContainsSharedSidebarAndButtonBrushes()
    {
        foreach (string themeFile in ThemeFiles)
        {
            HashSet<string> themeKeys = GetResourceKeys(GetTestDataPath("Themes", themeFile));
            Assert.Empty(SharedThemeKeys.Except(themeKeys));
        }
    }

    private static HashSet<string> GetResourceKeys(string path) =>
        XDocument.Load(path)
            .Descendants()
            .Attributes(XamlNamespace + "Key")
            .Select(attribute => attribute.Value)
            .ToHashSet(StringComparer.Ordinal);

    private static string GetTestDataPath(string category, string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "TestData", category, fileName);
}
