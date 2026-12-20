using System.Diagnostics;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class DriverCleanerService
{
    public async Task<List<DriverPackageItem>> EnumerateDriversAsync()
    {
        var list = new List<DriverPackageItem>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = "/enum-drivers",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return list;

            string output = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();

            string pub = "", orig = "", prov = "", cls = "", ver = "";

            foreach (string rawLine in output.Split(new[] { '\r', '\n' }))
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    if (!string.IsNullOrEmpty(pub))
                    {
                        list.Add(new DriverPackageItem
                        {
                            PublishedName = pub,
                            OriginalName = orig,
                            Provider = prov,
                            ClassName = cls,
                            DriverVersion = ver
                        });
                        pub = orig = prov = cls = ver = "";
                    }
                    continue;
                }

                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                string k = line[..colon].Trim();
                string v = line[(colon + 1)..].Trim();

                if (k.StartsWith("Published Name", StringComparison.OrdinalIgnoreCase)) pub = v;
                else if (k.StartsWith("Original Name", StringComparison.OrdinalIgnoreCase)) orig = v;
                else if (k.StartsWith("Provider Name", StringComparison.OrdinalIgnoreCase)) prov = v;
                else if (k.StartsWith("Class Name", StringComparison.OrdinalIgnoreCase)) cls = v;
                else if (k.StartsWith("Driver Version", StringComparison.OrdinalIgnoreCase)) ver = v;
            }

            if (!string.IsNullOrEmpty(pub))
            {
                list.Add(new DriverPackageItem
                {
                    PublishedName = pub,
                    OriginalName = orig,
                    Provider = prov,
                    ClassName = cls,
                    DriverVersion = ver
                });
            }
        }
        catch { }

        return list.OrderBy(d => d.Provider, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<(int Removed, int SkippedActive)> DeleteSelectedDriversAsync(IEnumerable<DriverPackageItem> items)
    {
        int removed = 0;
        int skipped = 0;
        foreach (var drv in items.Where(d => d.IsSelected && d.PublishedName.EndsWith(".inf", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                // Intentionally omit /force so Windows blocks deletion of currently active hardware drivers
                var psi = new ProcessStartInfo("pnputil.exe", $"/delete-driver \"{drv.PublishedName}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc is not null)
                {
                    await proc.WaitForExitAsync();
                    if (proc.ExitCode == 0) removed++;
                    else skipped++;
                }
            }
            catch { skipped++; }
        }
        return (removed, skipped);
    }
}
