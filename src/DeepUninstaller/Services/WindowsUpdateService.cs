using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

/// <summary>
/// Windows Update and driver updates through the Windows Update Agent (the same
/// engine as Settings &gt; Windows Update), drivers missing on this PC with a
/// Microsoft Update Catalog search, the PC maker's own support page, and
/// installing a driver file the user downloaded, after a signature check.
/// The app already runs as Administrator (app.manifest), which these steps need.
/// </summary>
public sealed class WindowsUpdateService
{
    private const string CatalogBase = "https://www.catalog.update.microsoft.com";
    private static readonly HttpClient Http = CreateClient();
    private readonly UninstallerService _restore = new();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) DeepUninstallerPro");
        return client;
    }

    public static string DownloadFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "DeepUninstaller Drivers");

    // ---------- 1 + 2: Windows updates and Microsoft driver updates ----------

    public async Task<(List<WinUpdateItem> Items, string Message)> SearchAsync(bool drivers)
    {
        return await Task.Run(() =>
        {
            var list = new List<WinUpdateItem>();
            try
            {
                dynamic session = CreateCom("Microsoft.Update.Session");
                session.ClientApplicationID = "DeepUninstaller Pro";
                dynamic searcher = session.CreateUpdateSearcher();
                string criteria = drivers
                    ? "IsInstalled=0 and Type='Driver' and IsHidden=0"
                    : "IsInstalled=0 and Type='Software' and IsHidden=0";
                dynamic result = searcher.Search(criteria);
                int count = result.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic u = result.Updates.Item(i);
                    var item = new WinUpdateItem
                    {
                        Title = SafeString(() => (string)u.Title),
                        UpdateId = SafeString(() => (string)u.Identity.UpdateID),
                        SizeBytes = SafeLong(() => Convert.ToInt64(u.MaxDownloadSize)),
                        IsDriver = drivers,
                        IsSelected = !drivers,
                        ComUpdate = u
                    };
                    item.KbNumber = (string)SafeKb(u);
                    item.Category = drivers
                        ? SafeString(() => (string)u.DriverClass)
                        : (string)SafeCategory(u);
                    item.Provider = drivers ? SafeString(() => (string)u.DriverProvider) : "Microsoft";
                    item.Detail = drivers ? SafeString(() => (string)u.DriverModel) : item.KbNumber;
                    item.Status = "Ready to install";
                    list.Add(item);
                }
                string kind = drivers ? "driver update(s)" : "Windows update(s)";
                return (list, count > 0 ? $"Found {count} {kind}." : (drivers ? "All drivers that Microsoft offers are up to date." : "Windows is up to date."));
            }
            catch (COMException ex)
            {
                return (list, $"Windows Update search failed (0x{ex.HResult:X8}). Check the internet connection and that the Windows Update service is not disabled.");
            }
            catch (Exception ex)
            {
                return (list, $"Windows Update search failed: {ex.Message}");
            }
        });
    }

    public async Task<(int Installed, int Failed, bool RebootRequired, string Message)> InstallAsync(
        IReadOnlyList<WinUpdateItem> items, IProgress<string>? progress = null)
    {
        if (items.Count == 0)
            return (0, 0, false, "Nothing selected.");

        bool anyDriver = items.Any(i => i.IsDriver);
        if (anyDriver)
        {
            progress?.Report("Creating a System Restore Point before installing drivers...");
            if (!await _restore.CreateSystemRestorePointAsync("DeepUninstaller Pro - before driver update"))
                return (0, 0, false, "No System Restore Point could be made, so nothing was installed. Turn on System Protection for drive C:, or untick the drivers.");
        }

        return await Task.Run(() =>
        {
            int installed = 0, failed = 0;
            bool reboot = false;
            try
            {
                dynamic session = CreateCom("Microsoft.Update.Session");
                session.ClientApplicationID = "DeepUninstaller Pro";
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    try
                    {
                        dynamic u = item.ComUpdate!;
                        try { if (!(bool)u.EulaAccepted) u.AcceptEula(); } catch { }

                        dynamic coll = CreateCom("Microsoft.Update.UpdateColl");
                        coll.Add(u);

                        progress?.Report($"Downloading {i + 1} of {items.Count}: {item.Title}");
                        item.Status = "Downloading...";
                        dynamic downloader = session.CreateUpdateDownloader();
                        downloader.Updates = coll;
                        downloader.Download();

                        progress?.Report($"Installing {i + 1} of {items.Count}: {item.Title}");
                        item.Status = "Installing...";
                        dynamic installer = session.CreateUpdateInstaller();
                        installer.Updates = coll;
                        dynamic result = installer.Install();
                        int code = (int)result.ResultCode; // 2 = succeeded, 3 = succeeded with errors
                        if ((bool)result.RebootRequired) reboot = true;
                        if (code == 2 || code == 3)
                        {
                            installed++;
                            item.Status = (bool)result.RebootRequired ? "Installed - restart needed" : "Installed";
                        }
                        else
                        {
                            failed++;
                            item.Status = $"Failed (code {code})";
                        }
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        item.Status = ex is COMException ce ? $"Failed (0x{ce.HResult:X8})" : "Failed";
                    }
                }
            }
            catch (Exception ex)
            {
                return (installed, items.Count - installed, reboot, $"Windows Update could not start: {ex.Message}");
            }

            string msg = $"Installed {installed} of {items.Count} update(s)." + (failed > 0 ? $" {failed} failed." : "")
                         + (reboot ? " Restart the PC to finish." : "");
            return (installed, failed, reboot, msg);
        });
    }

    // ---------- 3: drivers missing on this PC ----------

    public async Task<List<MissingDriverItem>> FindMissingDriversAsync()
    {
        return await Task.Run(() =>
        {
            var list = new List<MissingDriverItem>();
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DeviceID, HardwareID, ConfigManagerErrorCode, PNPClass FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
                foreach (ManagementObject obj in searcher.Get())
                {
                    uint code = obj["ConfigManagerErrorCode"] is null ? 0 : Convert.ToUInt32(obj["ConfigManagerErrorCode"]);
                    // 22 = disabled by the user on purpose; that is not a missing driver.
                    if (code == 0 || code == 22) continue;
                    var ids = obj["HardwareID"] as string[] ?? Array.Empty<string>();
                    string first = ids.FirstOrDefault() ?? obj["DeviceID"]?.ToString() ?? string.Empty;
                    list.Add(new MissingDriverItem
                    {
                        DeviceName = obj["Name"]?.ToString() ?? "Unknown device",
                        HardwareId = first,
                        SearchKey = SimplifyHardwareId(first),
                        DeviceClass = obj["PNPClass"]?.ToString() ?? "",
                        Problem = code switch
                        {
                            28 => "No driver installed",
                            1 or 10 => "Driver not working",
                            18 => "Driver needs reinstall",
                            31 or 39 => "Driver failed to load",
                            _ => $"Problem code {code}"
                        }
                    });
                }
            }
            catch { }
            return list;
        });
    }

    /// <summary>PCI\VEN_8086&amp;DEV_A0F0&amp;SUBSYS_...&amp;REV_20 -> PCI\VEN_8086&amp;DEV_A0F0, which the catalog matches far better.</summary>
    public static string SimplifyHardwareId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return string.Empty;
        var parts = id.Split('&');
        var keep = parts.Where(p => !p.StartsWith("SUBSYS_", StringComparison.OrdinalIgnoreCase)
                                    && !p.StartsWith("REV_", StringComparison.OrdinalIgnoreCase)
                                    && !p.StartsWith("MI_", StringComparison.OrdinalIgnoreCase)).ToArray();
        return keep.Length > 0 ? string.Join("&", keep) : id;
    }

    public static string CatalogSearchPage(string query) =>
        $"{CatalogBase}/Search.aspx?q={Uri.EscapeDataString(query)}";

    public async Task<(List<CatalogDriverItem> Items, string Message)> SearchCatalogAsync(string query)
    {
        var list = new List<CatalogDriverItem>();
        if (string.IsNullOrWhiteSpace(query)) return (list, "Enter a device name or hardware ID to search.");
        try
        {
            string html = await Http.GetStringAsync(CatalogSearchPage(query));
            var ids = Regex.Matches(html, "id=\"([0-9a-fA-F-]{36})_C1_R\\d+\"")
                .Select(m => m.Groups[1].Value).Distinct().ToList();
            foreach (var id in ids)
            {
                string Cell(int col)
                {
                    var m = Regex.Match(html, $"id=\"{Regex.Escape(id)}_C{col}_R\\d+\"[^>]*>(.*?)</td>", RegexOptions.Singleline);
                    if (!m.Success) return string.Empty;
                    string text = Regex.Replace(m.Groups[1].Value, "<[^>]+>", " ");
                    return Regex.Replace(System.Net.WebUtility.HtmlDecode(text), "\\s+", " ").Trim();
                }
                string classification = Cell(3);
                list.Add(new CatalogDriverItem
                {
                    UpdateId = id,
                    Title = Cell(1),
                    Products = Cell(2),
                    Classification = classification,
                    LastUpdated = Cell(4),
                    Version = Cell(5),
                    Size = Cell(6),
                    Status = "Click Download"
                });
            }
            // Drivers first, newest first as the catalog lists them.
            list = list.OrderBy(x => x.Classification.Contains("Driver", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
            return (list, list.Count > 0
                ? $"Found {list.Count} result(s) in the Microsoft Update Catalog for \"{query}\"."
                : $"The Microsoft Update Catalog has nothing for \"{query}\". Try the PC maker's support page.");
        }
        catch (Exception ex)
        {
            return (list, $"Catalog search failed: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string FilePath, string Message)> DownloadCatalogDriverAsync(
        CatalogDriverItem item, IProgress<int>? progress = null)
    {
        try
        {
            string body = "updateIDs=" + Uri.EscapeDataString(
                $"[{{\"size\":0,\"languages\":\"\",\"uidInfo\":\"{item.UpdateId}\",\"updateID\":\"{item.UpdateId}\"}}]");
            using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/x-www-form-urlencoded");
            using var resp = await Http.PostAsync($"{CatalogBase}/DownloadDialog.aspx", content);
            resp.EnsureSuccessStatusCode();
            string dialog = await resp.Content.ReadAsStringAsync();
            var m = Regex.Match(dialog, "files\\[\\d+\\]\\.url\\s*=\\s*'([^']+)'");
            if (!m.Success) return (false, "", "The catalog did not give a download link for this item.");

            string url = m.Groups[1].Value;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsMicrosoftDownloadHost(uri.Host))
                return (false, "", "The download link does not point to a Microsoft server, so it was not used.");
            if (uri.Scheme == Uri.UriSchemeHttp) uri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;

            Directory.CreateDirectory(DownloadFolder);
            string fileName = Path.GetFileName(uri.LocalPath);
            if (string.IsNullOrWhiteSpace(fileName)) fileName = item.UpdateId + ".cab";
            string target = Path.Combine(DownloadFolder, fileName);

            using var dl = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            dl.EnsureSuccessStatusCode();
            long total = dl.Content.Headers.ContentLength ?? -1;
            await using (var src = await dl.Content.ReadAsStreamAsync())
            await using (var fs = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long read = 0; int n;
                while ((n = await src.ReadAsync(buffer)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, n));
                    read += n;
                    if (total > 0) progress?.Report((int)(read * 100 / total));
                }
            }
            return (true, target, $"Downloaded to {target}");
        }
        catch (Exception ex)
        {
            return (false, "", $"Download failed: {ex.Message}");
        }
    }

    private static bool IsMicrosoftDownloadHost(string host)
    {
        host = host.ToLowerInvariant();
        return host == "windowsupdate.com" || host.EndsWith(".windowsupdate.com")
            || host == "microsoft.com" || host.EndsWith(".microsoft.com");
    }

    // ---------- 4: the PC maker's own drivers ----------

    public static (string Maker, string Model) GetPcMakerAndModel()
    {
        string maker = "", model = "";
        try
        {
            using var cs = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
            foreach (ManagementObject o in cs.Get())
            {
                maker = o["Manufacturer"]?.ToString()?.Trim() ?? "";
                model = o["Model"]?.ToString()?.Trim() ?? "";
            }
            // Self-built desktops report "System manufacturer"; the motherboard maker is the useful one there.
            if (string.IsNullOrWhiteSpace(maker) || maker.Contains("System manufacturer", StringComparison.OrdinalIgnoreCase)
                || maker.Contains("To be filled", StringComparison.OrdinalIgnoreCase))
            {
                using var bb = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
                foreach (ManagementObject o in bb.Get())
                {
                    maker = o["Manufacturer"]?.ToString()?.Trim() ?? maker;
                    model = o["Product"]?.ToString()?.Trim() ?? model;
                }
            }
        }
        catch { }
        return (maker, model);
    }

    public static string GetMakerSupportUrl(string maker, string model)
    {
        string m = maker.ToLowerInvariant();
        string q = Uri.EscapeDataString(model);
        if (m.Contains("asus")) return $"https://www.asus.com/support/search-result/?keyword={q}";
        if (m.Contains("dell")) return "https://www.dell.com/support/home/";
        if (m.Contains("hp") || m.Contains("hewlett")) return "https://support.hp.com/drivers";
        if (m.Contains("lenovo")) return "https://pcsupport.lenovo.com/";
        if (m.Contains("acer")) return "https://www.acer.com/support";
        if (m.Contains("micro-star") || m == "msi" || m.StartsWith("msi")) return $"https://www.msi.com/search/{q}";
        if (m.Contains("gigabyte")) return "https://www.gigabyte.com/Support";
        if (m.Contains("microsoft")) return "https://support.microsoft.com/surface";
        if (m.Contains("samsung")) return "https://www.samsung.com/support/";
        if (m.Contains("toshiba") || m.Contains("dynabook")) return "https://support.dynabook.com/";
        return $"https://www.bing.com/search?q={Uri.EscapeDataString($"{maker} {model} drivers download")}";
    }

    public static void OpenInBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    // ---------- installing a file the user downloaded ----------

    public static (bool Signed, string Signer) CheckSignature(string path)
    {
        bool ok = WinTrust.VerifyEmbeddedSignature(path);
        string signer = "";
        try
        {
#pragma warning disable SYSLIB0057
            var cert = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            signer = cert.Subject;
            var cn = Regex.Match(signer, "CN=\"?([^\",]+)");
            if (cn.Success) signer = cn.Groups[1].Value.Trim();
        }
        catch { }
        return (ok, signer);
    }

    /// <summary>
    /// Installs a driver file: .inf/.cab/.zip go through pnputil (Windows itself refuses
    /// unsigned drivers); .exe/.msi must carry a valid digital signature before they run.
    /// A restore point is made first.
    /// </summary>
    public async Task<(bool Ok, string Message)> InstallDriverFileAsync(string path, IProgress<string>? progress = null)
    {
        if (!File.Exists(path)) return (false, "File not found.");
        string ext = Path.GetExtension(path).ToLowerInvariant();

        progress?.Report("Creating a System Restore Point...");
        if (!await _restore.CreateSystemRestorePointAsync("DeepUninstaller Pro - before driver install"))
            return (false, "No System Restore Point could be made, so the driver was not installed. Turn on System Protection for drive C: and try again.");

        try
        {
            switch (ext)
            {
                case ".inf":
                    return await AddDriverInfAsync(path, subdirs: false, progress);

                case ".cab":
                {
                    var (signed, _) = CheckSignature(path);
                    if (!signed) return (false, "This .cab file has no valid digital signature, so it was not installed.");
                    string dir = NewTempDir();
                    progress?.Report("Unpacking the driver package...");
                    var (code, _) = await RunAsync("expand.exe", $"-F:* \"{path}\" \"{dir}\"");
                    if (code != 0) return (false, "Could not unpack the .cab file.");
                    return await AddDriverInfAsync(Path.Combine(dir, "*.inf"), subdirs: true, progress);
                }

                case ".zip":
                {
                    string dir = NewTempDir();
                    progress?.Report("Unpacking the ZIP file...");
                    ZipFile.ExtractToDirectory(path, dir, overwriteFiles: true);
                    var setup = Directory.EnumerateFiles(dir, "*.exe", SearchOption.AllDirectories)
                        .FirstOrDefault(f => Regex.IsMatch(Path.GetFileName(f), "^(setup|install|asussetup|autorun)", RegexOptions.IgnoreCase));
                    if (setup is not null)
                        return await RunSignedInstallerAsync(setup, progress);
                    if (Directory.EnumerateFiles(dir, "*.inf", SearchOption.AllDirectories).Any())
                        return await AddDriverInfAsync(Path.Combine(dir, "*.inf"), subdirs: true, progress);
                    return (false, "The ZIP has no setup program or .inf driver file.");
                }

                case ".exe":
                case ".msi":
                    return await RunSignedInstallerAsync(path, progress);

                default:
                    return (false, "Pick a driver file: .exe, .msi, .inf, .cab or .zip.");
            }
        }
        catch (Exception ex)
        {
            return (false, $"Install failed: {ex.Message}");
        }
    }

    private async Task<(bool Ok, string Message)> RunSignedInstallerAsync(string path, IProgress<string>? progress)
    {
        var (signed, signer) = CheckSignature(path);
        if (!signed)
            return (false, $"{Path.GetFileName(path)} has no valid digital signature, so it was not run.");
        progress?.Report($"Running the installer signed by {signer}...");
        bool msi = path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
        var psi = msi
            ? new ProcessStartInfo("msiexec.exe", $"/i \"{path}\"") { UseShellExecute = true }
            : new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" };
        using var p = Process.Start(psi);
        if (p is not null) await p.WaitForExitAsync();
        return (true, $"The installer signed by {signer} finished. Restart the PC if it asks.");
    }

    private static async Task<(bool Ok, string Message)> AddDriverInfAsync(string infPattern, bool subdirs, IProgress<string>? progress)
    {
        progress?.Report("Adding the driver to Windows...");
        string args = $"/add-driver \"{infPattern}\"" + (subdirs ? " /subdirs" : "") + " /install";
        var (code, output) = await RunAsync("pnputil.exe", args);
        // 0 = done, 3010 = done, restart needed.
        if (code == 0 || code == 3010)
            return (true, code == 3010 ? "Driver installed. Restart the PC to finish." : "Driver installed.");
        string tail = output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        return (false, $"Windows did not accept the driver (code {code}). {tail}");
    }

    private static string NewTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "DeepUninstallerDriver_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task<(int Code, string Output)> RunAsync(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi)!;
        string output = await p.StandardOutput.ReadToEndAsync() + await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, output);
    }

    // ---------- helpers ----------

    private static dynamic CreateCom(string progId)
    {
        var type = Type.GetTypeFromProgID(progId) ?? throw new InvalidOperationException($"{progId} is not available on this PC.");
        return Activator.CreateInstance(type) ?? throw new InvalidOperationException($"Could not start {progId}.");
    }

    private static string SafeString(Func<string> get) { try { return get() ?? ""; } catch { return ""; } }
    private static long SafeLong(Func<long> get) { try { return get(); } catch { return 0; } }

    private static string SafeKb(dynamic u)
    {
        try
        {
            if ((int)u.KBArticleIDs.Count > 0) return "KB" + (string)u.KBArticleIDs.Item(0);
        }
        catch { }
        return "";
    }

    private static string SafeCategory(dynamic u)
    {
        try
        {
            if ((int)u.Categories.Count > 0) return (string)u.Categories.Item(0).Name;
        }
        catch { }
        return "Update";
    }
}

/// <summary>Authenticode check through WinVerifyTrust (the same check Windows uses).</summary>
internal static class WinTrust
{
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WinTrustData data);

    public static bool VerifyEmbeddedSignature(string path)
    {
        var fileInfo = new WinTrustFileInfo
        {
            cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
            pcwszFilePath = path,
            hFile = IntPtr.Zero,
            pgKnownSubject = IntPtr.Zero
        };
        IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(fileInfo, pFile, false);
            var data = new WinTrustData
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                dwUIChoice = 2,          // WTD_UI_NONE
                fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                dwUnionChoice = 1,       // WTD_CHOICE_FILE
                pFile = pFile,
                dwStateAction = 1,       // WTD_STATEACTION_VERIFY
                dwProvFlags = 0x10       // WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            var action = GenericVerifyV2;
            int result = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
            data.dwStateAction = 2;      // WTD_STATEACTION_CLOSE
            WinVerifyTrust(IntPtr.Zero, ref action, ref data);
            return result == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.DestroyStructure<WinTrustFileInfo>(pFile);
            Marshal.FreeHGlobal(pFile);
        }
    }
}
