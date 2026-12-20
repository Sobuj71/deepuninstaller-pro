using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class NetworkGuardService
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint dwState;
        public uint dwLocalAddr;
        public uint dwLocalPort;
        public uint dwRemoteAddr;
        public uint dwRemotePort;
        public uint dwOwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int dwOutBufLen,
        bool sort,
        int ipVersion,
        int tblClass,
        uint reserved);

    private static readonly ConcurrentDictionary<string, string> SignatureCache = new(StringComparer.OrdinalIgnoreCase);

    public async Task<List<NetworkConnectionItem>> GetActiveConnectionsAsync()
    {
        return await Task.Run(() =>
        {
            var results = new List<NetworkConnectionItem>();
            int bufferSize = 0;

            // First call to get required buffer size
            GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, true, AfInet, TcpTableOwnerPidAll, 0);
            if (bufferSize <= 0) return results;

            IntPtr tcpTablePtr = Marshal.AllocHGlobal(bufferSize);
            try
            {
                uint ret = GetExtendedTcpTable(tcpTablePtr, ref bufferSize, true, AfInet, TcpTableOwnerPidAll, 0);
                if (ret != 0) return results;

                int rowCount = Marshal.ReadInt32(tcpTablePtr);
                IntPtr rowPtr = IntPtr.Add(tcpTablePtr, sizeof(int));
                int rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();

                var procCache = new Dictionary<int, (string Name, string Path)>();

                for (int i = 0; i < rowCount; i++)
                {
                    var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr);
                    rowPtr = IntPtr.Add(rowPtr, rowSize);

                    string state = MapTcpState(row.dwState);
                    if (state is "LISTEN" or "CLOSED") continue;

                    var remoteIp = new IPAddress(row.dwRemoteAddr);
                    if (IPAddress.IsLoopback(remoteIp) || remoteIp.Equals(IPAddress.Any)) continue;

                    int localPort = ConvertPort(row.dwLocalPort);
                    int remotePort = ConvertPort(row.dwRemotePort);
                    int pid = (int)row.dwOwningPid;

                    if (!procCache.TryGetValue(pid, out var pInfo))
                    {
                        pInfo = ResolveProcess(pid);
                        procCache[pid] = pInfo;
                    }

                    string sig = CheckDigitalSignature(pInfo.Path);

                    results.Add(new NetworkConnectionItem
                    {
                        ProcessId = pid,
                        ProcessName = pInfo.Name,
                        ExecutablePath = pInfo.Path,
                        LocalEndpoint = $"{new IPAddress(row.dwLocalAddr)}:{localPort}",
                        RemoteEndpoint = $"{remoteIp}:{remotePort}",
                        State = state,
                        SignatureStatus = sig
                    });
                }
            }
            finally
            {
                Marshal.FreeHGlobal(tcpTablePtr);
            }

            return results
                .OrderByDescending(c => c.SignatureStatus.StartsWith("Unsigned", StringComparison.OrdinalIgnoreCase))
                .ThenBy(c => c.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        });
    }

    public async Task<(bool Success, string Message)> BlockAppInFirewallAsync(string exePath, string appName)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return (false, "Executable path is unavailable or protected by Windows.");

        string ruleName = $"DeepUninstaller_Block_{SanitizeRuleName(appName)}";
        bool outOk = await RunNetshAsync($"advfirewall firewall add rule name=\"{ruleName}_OUT\" dir=out action=block program=\"{exePath}\" enable=yes");
        bool inOk = await RunNetshAsync($"advfirewall firewall add rule name=\"{ruleName}_IN\" dir=in action=block program=\"{exePath}\" enable=yes");

        return (outOk || inOk)
            ? (true, $"Blocked all outbound & inbound internet access for '{appName}' via Windows Firewall.")
            : (false, "Failed to add Windows Firewall rule. Ensure DeepUninstaller Pro is running as Administrator.");
    }

    public async Task<(bool Success, string Message)> UnblockAppInFirewallAsync(string appName)
    {
        string ruleName = $"DeepUninstaller_Block_{SanitizeRuleName(appName)}";
        bool outOk = await RunNetshAsync($"advfirewall firewall delete rule name=\"{ruleName}_OUT\"");
        bool inOk = await RunNetshAsync($"advfirewall firewall delete rule name=\"{ruleName}_IN\"");

        return (outOk || inOk)
            ? (true, $"Removed Windows Firewall block rules for '{appName}'.")
            : (false, $"No DeepUninstaller firewall block rule found for '{appName}'.");
    }

    public static string CheckDigitalSignature(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return "System / Protected";

        if (SignatureCache.TryGetValue(exePath, out string? cached))
            return cached;

        string status;
        try
        {
#pragma warning disable SYSLIB0057
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(exePath));
#pragma warning restore SYSLIB0057
            string subject = cert.GetNameInfo(X509NameType.SimpleName, false) ?? "Signed";
            status = $"Signed ({subject})";
        }
        catch
        {
            status = "Unsigned / Unverified";
        }

        SignatureCache[exePath] = status;
        return status;
    }

    private static (string Name, string Path) ResolveProcess(int pid)
    {
        if (pid <= 4) return ("System", "Windows Kernel");
        try
        {
            using var proc = Process.GetProcessById(pid);
            string path = "Protected Process";
            try { path = proc.MainModule?.FileName ?? path; } catch { }
            return (proc.ProcessName, path);
        }
        catch
        {
            return ($"PID {pid}", "Exited / Protected");
        }
    }

    private static int ConvertPort(uint rawPort) =>
        ((int)(rawPort & 0xFF) << 8) | ((int)((rawPort >> 8) & 0xFF));

    private static string MapTcpState(uint state) => state switch
    {
        1 => "CLOSED",
        2 => "LISTEN",
        3 => "SYN_SENT",
        4 => "SYN_RCVD",
        5 => "ESTABLISHED",
        6 => "FIN_WAIT1",
        7 => "FIN_WAIT2",
        8 => "CLOSE_WAIT",
        9 => "CLOSING",
        10 => "LAST_ACK",
        11 => "TIME_WAIT",
        _ => "OTHER"
    };

    private static string SanitizeRuleName(string name)
    {
        var chars = name.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray();
        return chars.Length > 0 ? new string(chars) : "App";
    }

    private static async Task<bool> RunNetshAsync(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("netsh.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync();
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
