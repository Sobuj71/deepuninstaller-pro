// Test only: cleaning, shredding and searching must never follow a junction or link
// out of the chosen folder. Everything happens inside a new folder under TEMP.
using System.Diagnostics;
using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Services;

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

}
catch (Exception ex)
{
    failures++;
    Console.WriteLine($"::error::Link check crashed: {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}");
}
try { Directory.Delete(work, true); } catch { }
Console.WriteLine(failures == 0 ? "All link checks passed." : $"{failures} check(s) failed.");
return failures == 0 ? 0 : 1;
