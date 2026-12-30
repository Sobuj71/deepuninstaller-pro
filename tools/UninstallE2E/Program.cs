// Test only, for a throw-away CI machine: really uninstalls programs and checks what is left.
using System.Diagnostics;
using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Services;
using Microsoft.Win32;

int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok    " : "FAILED")} {what}");
    if (!ok) { failures++; Console.WriteLine($"::error::Uninstall check failed: {what}"); }
}
void Note(string what) { Console.WriteLine($"::notice::{what}"); }

dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
string publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
string programs = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
void Link(string at, string target)
{
    Directory.CreateDirectory(Path.GetDirectoryName(at)!);
    var s = shell.CreateShortcut(at);
    s.TargetPath = target;
    s.Save();
}
void Run(string file, string a)
{
    using var p = Process.Start(new ProcessStartInfo(file, a) { UseShellExecute = false })!;
    p.WaitForExit();
}

// Same steps as the app's batch uninstall.
async Task<List<LeftoverItem>> Uninstall(InstalledApp app)
{
    var folders = LeftoverScannerService.FindInstallFolders(app);
    var service = new UninstallerService();
    bool removed = await service.RunUninstallerAsync(app, silentMode: true);
    Check(removed, $"{app.DisplayName}: uninstaller removed it {service.LastFailureReason}");
    var found = await new LeftoverScannerService().ScanLeftoversAsync(app, deepScan: true, folders);
    foreach (var i in found) Console.WriteLine($"      {(i.IsSelected ? "[x]" : "[ ]")} {i.ItemType}: {i.Path}");
    var vault = new QuarantineService();
    vault.QuarantineItems(app.DisplayName, found);
    Check(vault.LastFailedCount == 0, $"{app.DisplayName}: every ticked item was removed ({vault.LastFailedCount} failed)");
    return found;
}

try
{
    // ---- a made-up program that leaves everything behind ----
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zzyzx Player");
    string other = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Keep Me Tool");
    Directory.CreateDirectory(root);
    Directory.CreateDirectory(other);
    string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    string exe = Path.Combine(root, "zzyzx.exe"), otherExe = Path.Combine(other, "keep.exe");
    File.Copy(Path.Combine(windows, @"System32\where.exe"), exe, true);
    File.Copy(exe, otherExe, true);
    string[] links =
    [
        Path.Combine(desktop, "Zzyzx Player.lnk"), Path.Combine(publicDesktop, "Play music.lnk"),
        Path.Combine(programs, "Zzyzx", "Zzyzx Player.lnk")
    ];
    foreach (var l in links) Link(l, exe);
    string keepLink = Path.Combine(desktop, "Keep Me Tool.lnk");
    Link(keepLink, otherExe);
    using (var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
    {
        run.SetValue("ZzyzxPlayer", $"\"{exe}\" /tray");
        run.SetValue("KeepMe", $"\"{otherExe}\"");
    }
    Run("schtasks.exe", $"/create /tn ZzyzxUpdate /tr \"\\\"{exe}\\\"\" /sc daily /f");
    Run("sc.exe", $"create ZzyzxService binPath= \"\\\"{exe}\\\"\"");
    const string uninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ZzyzxPlayer";
    using (var k = Registry.CurrentUser.CreateSubKey(uninstallKey))
    {
        k.SetValue("DisplayName", "Zzyzx Player 2.1");
        k.SetValue("InstallLocation", root);
        k.SetValue("UninstallString", $"cmd.exe /c rmdir /s /q \"{root}\" & reg delete \"HKCU\\{uninstallKey}\" /f");
        k.SetValue("QuietUninstallString", $"cmd.exe /c rmdir /s /q \"{root}\" & reg delete \"HKCU\\{uninstallKey}\" /f");
    }

    var fake = new AppScannerService().ScanDesktopApps().Single(a => a.DisplayName == "Zzyzx Player 2.1");
    await Uninstall(fake);
    foreach (var l in links) Check(!File.Exists(l), $"shortcut removed: {Path.GetFileName(l)}");
    Check(!Directory.Exists(Path.Combine(programs, "Zzyzx")), "empty Start menu folder removed");
    Check(File.Exists(keepLink) && File.Exists(otherExe), "the other program's shortcut and files are kept");
    using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
        Check(run?.GetValue("ZzyzxPlayer") is null && run?.GetValue("KeepMe") is not null, "only its startup entry removed");
    bool TaskThere() => File.Exists(Path.Combine(windows, @"System32\Tasks\ZzyzxUpdate"));
    bool ServiceThere() { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ZzyzxService"); return k is not null; }
    Check(!TaskThere(), "scheduled task removed");
    Check(!ServiceThere(), "service removed");
    var store = new QuarantineService();
    foreach (var entry in store.GetEntries().Where(e => e.AppName == fake.DisplayName).ToList())
        Check(store.RestoreEntry(entry), $"restored {entry.EntryType}: {entry.OriginalPath}");
    Check(links.All(File.Exists) && TaskThere(), "shortcuts and task are back after restore");

    // ---- update check against the real newest release, then a verified download (not installed) ----
    var updater = new AutoUpdaterService();
    var (available, manifest, message) = await updater.CheckForUpdateAsync();
    Check(available && manifest is not null && manifest.downloadUrl.Contains("/releases/download/v"), $"update check without the API: {message}");
    if (manifest is not null)
    {
        var (ok, downloadMessage) = await updater.DownloadUpdateAsync(manifest);
        Check(ok, $"update download and SHA-256 check: {downloadMessage}");
        Note($"Update check found v{manifest.version} and verified its download");
    }

    // ---- real programs ----
    var wanted = new[] { "7-Zip", "Notepad++", "VLC", "3uTools" };
    foreach (string name in wanted)
    {
        var app = new AppScannerService().ScanDesktopApps()
            .FirstOrDefault(a => a.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (app is null) { Note($"{name} is not installed on this machine, so it was not tested"); continue; }
        var folders = LeftoverScannerService.FindInstallFolders(app);
        Check(folders.Count > 0, $"{name}: program folder known ({string.Join(", ", folders.Select(f => f.Path))})");
        if (folders.Count == 0) continue;
        string? main = Directory.EnumerateFiles(folders[0].Path, "*.exe", SearchOption.AllDirectories).FirstOrDefault();
        string mine = Path.Combine(desktop, $"test {name}.lnk");
        if (main is not null) Link(mine, main);
        await Uninstall(app);
        Check(!File.Exists(mine), $"{name}: desktop shortcut removed");
        var dead = AppTraceService.ShortcutRoots().SelectMany(r => SafeWalk.Files(r, "*.lnk"))
            .Where(f => folders.Any(d => ((string)shell.CreateShortcut(f.FullName).TargetPath)
                .StartsWith(d.Path + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
        Check(dead.Count == 0, $"{name}: no shortcut still points into it ({string.Join(", ", dead.Select(f => f.Name))})");
        Check(File.Exists(keepLink), $"{name}: unrelated shortcut kept");
        Note($"{name} {app.DisplayVersion}: uninstalled and checked");
    }
}
catch (Exception ex)
{
    failures++;
    Console.WriteLine($"::error::Uninstall check crashed: {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")} {ex.StackTrace?.ReplaceLineEndings(" ")}");
}
Console.WriteLine(failures == 0 ? "All uninstall checks passed." : $"{failures} check(s) failed.");
return failures == 0 ? 0 : 1;
