using System.Diagnostics;

namespace DeepUninstaller.Services;

public sealed record SoftwarePackage(string Name, string Id);

public sealed record SoftwareCategory(string En, string Bn, SoftwarePackage[] Packages);

public enum InstallResult { Installed, AlreadyInstalled, Failed }

/// <summary>Installs popular programs from the official winget repository.</summary>
public static class SoftwareInstallerService
{
    public static readonly SoftwareCategory[] Catalog =
    [
        new("Web browsers", "ওয়েব ব্রাউজার",
        [
            new("Google Chrome", "Google.Chrome"), new("Mozilla Firefox", "Mozilla.Firefox"),
            new("Brave", "Brave.Brave"), new("Opera", "Opera.Opera")
        ]),
        new("Office & documents", "অফিস ও ডকুমেন্ট",
        [
            new("LibreOffice", "TheDocumentFoundation.LibreOffice"), new("Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit"),
            new("SumatraPDF", "SumatraPDF.SumatraPDF"), new("Notepad++", "Notepad++.Notepad++"),
            new("Avro Keyboard (বাংলা)", "OmicronLab.AvroKeyboard")
        ]),
        new("Music, video & photos", "গান, ভিডিও ও ছবি",
        [
            new("VLC media player", "VideoLAN.VLC"), new("PotPlayer", "Daum.PotPlayer"), new("OBS Studio", "OBSProject.OBSStudio"),
            new("Audacity", "Audacity.Audacity"), new("GIMP", "GIMP.GIMP"), new("IrfanView", "IrfanSkiljan.IrfanView")
        ]),
        new("Chat & remote help", "যোগাযোগ ও রিমোট সাহায্য",
        [
            new("Zoom", "Zoom.Zoom"), new("Telegram", "Telegram.TelegramDesktop"),
            new("AnyDesk", "AnyDesk.AnyDesk"), new("TeamViewer", "TeamViewer.TeamViewer")
        ]),
        new("Utilities", "দরকারি টুল",
        [
            new("7-Zip", "7zip.7zip"), new("WinRAR", "RARLab.WinRAR"), new("Google Drive", "Google.GoogleDrive"),
            new("Visual Studio Code", "Microsoft.VisualStudioCode"), new("Git", "Git.Git")
        ])
    ];

    // winget return codes that mean the program is already on this PC.
    private const int NoApplicableUpgrade = unchecked((int)0x8A15002B);
    private const int AlreadyInstalledCode = unchecked((int)0x8A150061);

    public static async Task<bool> IsWingetAvailableAsync() => await RunAsync("--version") == 0;

    public static async Task<(InstallResult Result, int Code)> InstallAsync(string packageId)
    {
        int code = await RunAsync(
            $"install --id \"{packageId}\" --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
        var result = code switch
        {
            0 => InstallResult.Installed,
            NoApplicableUpgrade or AlreadyInstalledCode => InstallResult.AlreadyInstalled,
            _ => InstallResult.Failed
        };
        return (result, code);
    }

    private static async Task<int> RunAsync(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo("winget", arguments) { UseShellExecute = false, CreateNoWindow = true };
            using var process = Process.Start(psi);
            if (process is null) return -1;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch
        {
            return -1;
        }
    }
}
