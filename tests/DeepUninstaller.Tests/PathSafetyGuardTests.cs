using DeepUninstaller.Security;
using Xunit;

namespace DeepUninstaller.Tests;

public sealed class PathSafetyGuardTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void IsSafeDirectoryToDeleteRejectsBlankPaths(string path)
    {
        Assert.False(PathSafetyGuard.IsSafeDirectoryToDelete(path));
    }

    [Fact]
    public void IsSafeDirectoryToDeleteRejectsDriveRoot()
    {
        string driveRoot = Path.GetPathRoot(Environment.SystemDirectory)!;

        Assert.False(PathSafetyGuard.IsSafeDirectoryToDelete(driveRoot));
    }

    [Theory]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\Program Files\Common Files\Microsoft Shared")]
    public void IsSafeDirectoryToDeleteRejectsProtectedWindowsPaths(string path)
    {
        Assert.False(PathSafetyGuard.IsSafeDirectoryToDelete(path));
    }

    [Fact]
    public void IsSafeDirectoryToDeleteRejectsUserProfileRoot()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Assert.False(PathSafetyGuard.IsSafeDirectoryToDelete(userProfile));
    }

    [Fact]
    public void IsSafeDirectoryToDeleteAllowsSafeApplicationDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "DeepUninstaller-Test-Application");

        Assert.True(PathSafetyGuard.IsSafeDirectoryToDelete(path));
    }

    [Fact]
    public void IsSafeDirectoryToDeleteDoesNotTreatWindowsPrefixAsWindowsDirectory()
    {
        Assert.True(PathSafetyGuard.IsSafeDirectoryToDelete(@"C:\WindowsApps\Sample Application"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("app")]
    [InlineData("system")]
    [InlineData("WINDOWS")]
    public void IsSafeSearchTokenRejectsBlankShortAndGenericTokens(string? token)
    {
        Assert.False(PathSafetyGuard.IsSafeSearchToken(token!));
    }

    [Fact]
    public void IsSafeSearchTokenAllowsSpecificApplicationName()
    {
        Assert.True(PathSafetyGuard.IsSafeSearchToken("  Firefox  "));
    }
}
