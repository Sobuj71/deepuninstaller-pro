// Test only: safety checks. Cleaning, shredding and searching must never follow a junction or link
// out of the chosen folder. Everything happens inside a new folder under TEMP.
using System.Diagnostics;
using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using DeepUninstaller.Services;
using Microsoft.Win32;

string work = Path.Combine(Path.GetTempPath(), "linktest-" + Guid.NewGuid().ToString("N"));
int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok    " : "FAILED")} {what}");
    if (!ok) { failures++; Console.WriteLine($"::error::Link check failed: {what}"); }
}

(string Root, string Outside) Setup(string name)
{
    string root = Path.Combine(work, name + "-target");
    string outside = Path.Combine(work, name + "-outside");
    Directory.CreateDirectory(Path.Combine(root, "sub"));
    Directory.CreateDirectory(outside);
    File.WriteAllText(Path.Combine(root, "sub", "junk.bin"), new string('x', 20000));
    File.WriteAllText(Path.Combine(outside, "keep.bin"), new string('k', 20000));
    var mk = Process.Start("cmd.exe", $"/c mklink /J \"{Path.Combine(root, "sub", "door")}\" \"{outside}\"")!;
    mk.WaitForExit();
    Check(mk.ExitCode == 0, $"{name}: junction created");
    return (root, outside);
}

bool Intact(string outside) =>
    File.Exists(Path.Combine(outside, "keep.bin")) && File.ReadAllText(Path.Combine(outside, "keep.bin")) == new string('k', 20000);

try
{
var junk = Setup("junk");
var category = new JunkCategory { Name = "test", TargetPath = junk.Root };
var (deleted, _) = await new JunkCleanerService().CleanSelectedAsync([category]);
Check(deleted == 1, $"junk cleaner removed the one real file (removed {deleted})");
Check(Intact(junk.Outside), "junk cleaner left the file behind the junction");

var rootLink = Setup("rootlink");
var linked = new JunkCategory { Name = "test", TargetPath = Path.Combine(rootLink.Root, "sub", "door") };
var (viaLink, _) = await new JunkCleanerService().CleanSelectedAsync([linked]);
Check(viaLink == 0 && Intact(rootLink.Outside), "junk cleaner skips a folder that is itself a junction");

var large = Setup("large");
var found = await new LargeFileFinderService().ScanLargeFilesAsync(large.Root, 1);
Check(found.Count == 1, $"large file finder stayed inside the folder (found {found.Count})");

var shred = Setup("shred");
await new FileShredderService().ShredPathAsync(shred.Root, 1);
Check(!Directory.Exists(shred.Root), "shredder removed the chosen folder");
Check(Intact(shred.Outside), "shredder left the file behind the junction");


// ---- leftover matching: a maker's shared folder is never removed ----
string appData = Path.Combine(work, "appdata");
foreach (string d in new[] { @"Googol\Chrome", @"Googol\Earth", "Googol Earth", "Googol Earth Plugin", "Other Tool" })
{
    Directory.CreateDirectory(Path.Combine(appData, d));
    File.WriteAllText(Path.Combine(appData, d, "data.bin"), "x");
}
var earth = new InstalledApp { DisplayName = "Googol Earth 7.3.6", Publisher = "Googol LLC" };
var browser = new InstalledApp { DisplayName = "Googol Chrome", Publisher = "Googol LLC" };
var scan = LeftoverScannerService.ScanFolders(earth, [earth, browser], [appData]);
string Ticked() => string.Join(", ", scan.Where(i => i.IsSelected).Select(i => Path.GetRelativePath(appData, i.Path)));
Check(Ticked() == "Googol Earth", $"only the program's own folder is ticked (ticked: {Ticked()})");
Check(!scan.Any(i => i.Path == Path.Combine(appData, "Googol")), "the maker's folder is not listed");
Check(!scan.Any(i => i.Path.EndsWith("Chrome") || i.Path.EndsWith("Other Tool")), "other programs' folders are not listed");

// ---- what may never be deleted ----
string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
Check(SafetyRules.IsSystemPath(Path.Combine(windows, @"System32\drivers\disk.sys")), "a driver file is protected");
Check(SafetyRules.IsSystemPath(@"C:\pagefile.sys") && !SafetyRules.IsSystemPath(Path.Combine(work, "a.txt")), "system file rule");
Check(!PathSafetyGuard.IsSafeDirectoryToDelete(@"C:\Users"), "the Users folder is protected");
Check(!QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft") &&
      !QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services") &&
      QuarantineService.IsDeletableKey(@"HKEY_CURRENT_USER\SOFTWARE\Googol Earth"), "registry key rule");

Check(QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\CLSID\{x}") &&
      !QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\CLSID") &&
      !QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\.txt") &&
      !QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\*\shell") &&
      !QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion") &&
      !QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft") &&
      QuarantineService.IsDeletableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\x"),
      "deep registry key rule");

// ---- Store app leftovers: only the folder of exactly that package ----
string packages = Path.Combine(work, "Packages");
const string full = "Contoso.Player_1.2.0.0_x64__8wekyb3d8bbwe";
Directory.CreateDirectory(Path.Combine(packages, "Contoso.Player_8wekyb3d8bbwe", "LocalState"));
Directory.CreateDirectory(Path.Combine(packages, "Contoso.PlayerPro_8wekyb3d8bbwe"));
var store = StoreLeftovers.Scan(full, packages);
Check(store.Count == 1 && store[0].Path.EndsWith("Contoso.Player_8wekyb3d8bbwe"), "store app: its own folder only");
Check(StoreLeftovers.FamilyName("..\\..\\x_1_x64__8wekyb3d8bbwe") is null && StoreLeftovers.Scan("", packages).Count == 0,
      "store app: odd names give nothing");

// ---- Bangla text ----
Check(Tr.T("Loaded 12 desktop applications.") == "12টি প্রোগ্রাম পাওয়া গেছে।", "bangla: a number inside a sentence");
Check(Tr.T("Update check failed: No such host is known. (api.github.com:443)").Contains("ইন্টারনেট"), "bangla: a network error is explained");
Check(Tr.T("Google Chrome") == "Google Chrome" && Tr.T(@"C:\Program Files\App") == @"C:\Program Files\App", "bangla: names and paths stay");
Check(Tr.T("Remove these Windows apps?\n\n- Xbox\n- Maps") == "এই অ্যাপগুলো সরাবেন?\n\n- Xbox\n- Maps", "bangla: lists keep their items");

// ---- driver backup runs (a build machine may have no third-party driver) ----
var (_, driverCount, driverFolder) = await DriverBackupService.BackupAsync(work);
Check(Directory.Exists(driverFolder), $"driver backup ran ({driverCount} driver(s))");

// ---- RAM boost closes nothing ----
var (before, after, trimmed) = await RamBoostService.TrimAsync();
Check(trimmed > 0 && !Process.GetCurrentProcess().HasExited, $"ram boost: {before}% -> {after}%, {trimmed} programs");

// ---- the vault: what is removed can be brought back ----
var vault = new QuarantineService();
string folder = Path.Combine(work, "vault-me");
Directory.CreateDirectory(folder);
File.WriteAllText(Path.Combine(folder, "a.txt"), "hello");
string keyName = "DeepUninstallerSafetyTest" + Guid.NewGuid().ToString("N")[..8];
using (var k = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\" + keyName)) k.SetValue("v", "1");
int moved = vault.QuarantineItems(keyName,
[
    new LeftoverItem { ItemType = LeftoverType.Directory, Path = folder },
    new LeftoverItem { ItemType = LeftoverType.RegistryKey, Path = @"HKEY_CURRENT_USER\SOFTWARE\" + keyName }
]);
Check(moved == 2 && !Directory.Exists(folder), $"folder and key went to the vault (moved {moved})");
foreach (var entry in vault.GetEntries().Where(e => e.AppName == keyName).ToList())
    Check(vault.RestoreEntry(entry), $"restored {entry.EntryType}");
Check(File.Exists(Path.Combine(folder, "a.txt")), "the folder is back");
using (var k = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\" + keyName)) Check(k?.GetValue("v") as string == "1", "the key is back");
Registry.CurrentUser.DeleteSubKeyTree(@"SOFTWARE\" + keyName, false);
}
catch (Exception ex)
{
    failures++;
    Console.WriteLine($"::error::Link check crashed: {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}");
}
try { Directory.Delete(work, true); } catch { }
Console.WriteLine(failures == 0 ? "All link checks passed." : $"{failures} check(s) failed.");
return failures == 0 ? 0 : 1;
