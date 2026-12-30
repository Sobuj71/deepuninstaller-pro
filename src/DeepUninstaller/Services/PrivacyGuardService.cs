using System.Diagnostics;
using System.IO;
using DeepUninstaller.Models;
using DeepUninstaller.Security;
using Microsoft.Win32;

namespace DeepUninstaller.Services;

public sealed class PrivacyGuardService : IDisposable
{
    private CancellationTokenSource? _cts;
    private readonly HashSet<string> _notifiedLiveKeys = new(StringComparer.OrdinalIgnoreCase);

    public bool IsLiveAlertRunning { get; private set; }
    public event Action<CameraMicUsageItem>? LiveAccessDetected;

    public List<CameraMicUsageItem> ScanCameraAndMicUsage()
    {
        var items = new List<CameraMicUsageItem>();

        ScanConsentStore(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam", "Camera", items);
        ScanConsentStore(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone", "Microphone", items);
        ScanConsentStore(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam", "Camera", items);
        ScanConsentStore(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone", "Microphone", items);

        return items
            .GroupBy(i => $"{i.DeviceType}|{i.ExecutablePath}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.IsCurrentlyActive).First())
            .OrderByDescending(i => i.IsCurrentlyActive)
            .ThenByDescending(i => i.LastUsedDisplay)
            .ToList();
    }

    private static void ScanConsentStore(RegistryKey root, string basePath, string deviceLabel, List<CameraMicUsageItem> sink)
    {
        try
        {
            using var baseKey = root.OpenSubKey(basePath);
            if (baseKey is null) return;

            foreach (string subName in baseKey.GetSubKeyNames())
            {
                if (subName.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
                {
                    using var npKey = baseKey.OpenSubKey("NonPackaged");
                    if (npKey is null) continue;
                    foreach (string exeEncoded in npKey.GetSubKeyNames())
                    {
                        using var appKey = npKey.OpenSubKey(exeEncoded);
                        if (appKey is null) continue;
                        string decodedPath = exeEncoded.Replace('#', '\\');
                        ReadUsageEntry(appKey, deviceLabel, Path.GetFileNameWithoutExtension(decodedPath), decodedPath, sink);
                    }
                }
                else
                {
                    using var uwpKey = baseKey.OpenSubKey(subName);
                    if (uwpKey is null) continue;
                    ReadUsageEntry(uwpKey, deviceLabel, subName.Split('_')[0], $"UWP Package: {subName}", sink);
                }
            }
        }
        catch { }
    }

    private static void ReadUsageEntry(RegistryKey key, string deviceLabel, string appName, string path, List<CameraMicUsageItem> sink)
    {
        try
        {
            object? startObj = key.GetValue("LastUsedTimeStart");
            object? stopObj = key.GetValue("LastUsedTimeStop");

            long startFt = startObj is long s ? s : 0;
            long stopFt = stopObj is long e ? e : 0;

            if (startFt <= 0) return;

            bool isLive = stopFt == 0;
            string lastUsed = "-";
            try
            {
                DateTime dt = DateTime.FromFileTime(startFt);
                lastUsed = dt.ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch { }

            string sig = path.StartsWith("UWP Package:", StringComparison.Ordinal)
                ? "Signed (Microsoft Store)"
                : NetworkGuardService.CheckDigitalSignature(path);

            sink.Add(new CameraMicUsageItem
            {
                DeviceType = deviceLabel,
                AppName = string.IsNullOrWhiteSpace(appName) ? "Unknown App" : appName,
                ExecutablePath = path,
                IsCurrentlyActive = isLive,
                LastUsedDisplay = lastUsed,
                SignatureStatus = sig
            });
        }
        catch { }
    }

    public static bool KillAppByPathOrName(string exePath, string appName)
    {
        bool killedAny = false;
        string targetName = Path.GetFileNameWithoutExtension(exePath);
        if (string.IsNullOrWhiteSpace(targetName) || exePath.StartsWith("UWP Package:"))
            targetName = appName;

        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                try
                {
                    if (proc.ProcessName.Equals(targetName, StringComparison.OrdinalIgnoreCase) && !SafetyRules.IsCriticalProcess(proc))
                    {
                        proc.Kill(entireProcessTree: true);
                        killedAny = true;
                    }
                }
                catch { }
            }
        }
        return killedAny;
    }

    public void StartLiveAlertMonitoring()
    {
        if (IsLiveAlertRunning) return;
        _notifiedLiveKeys.Clear();
        _cts = new CancellationTokenSource();
        IsLiveAlertRunning = true;
        _ = MonitorLoopAsync(_cts.Token);
    }

    public void StopLiveAlertMonitoring()
    {
        if (!IsLiveAlertRunning) return;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        IsLiveAlertRunning = false;
    }

    private async Task MonitorLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                var activeItems = ScanCameraAndMicUsage().Where(x => x.IsCurrentlyActive).ToList();
                var currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in activeItems)
                {
                    string k = $"{item.DeviceType}|{item.ExecutablePath}";
                    currentKeys.Add(k);
                    if (_notifiedLiveKeys.Add(k))
                    {
                        LiveAccessDetected?.Invoke(item);
                    }
                }

                _notifiedLiveKeys.RemoveWhere(k => !currentKeys.Contains(k));
            }
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    public void Dispose() => StopLiveAlertMonitoring();
}
