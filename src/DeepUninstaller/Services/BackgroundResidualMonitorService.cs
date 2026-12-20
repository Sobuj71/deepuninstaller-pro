using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class BackgroundResidualMonitorService : IDisposable
{
    private readonly AppScannerService _scanner = new();
    private Dictionary<string, InstalledApp> _baseline = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    public bool IsRunning { get; private set; }

    public event Action<InstalledApp>? ExternalUninstallDetected;

    public void Start()
    {
        if (IsRunning) return;
        _baseline = _scanner.ScanDesktopApps()
            .GroupBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        _cts = new CancellationTokenSource();
        IsRunning = true;
        _ = PollLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        if (!IsRunning) return;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        IsRunning = false;
    }

    private async Task PollLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                var currentList = _scanner.ScanDesktopApps();
                var currentMap = currentList
                    .GroupBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                foreach (var kvp in _baseline)
                {
                    if (!currentMap.ContainsKey(kvp.Key))
                    {
                        ExternalUninstallDetected?.Invoke(kvp.Value);
                    }
                }

                _baseline = currentMap;
            }
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    public void Dispose() => Stop();
}
