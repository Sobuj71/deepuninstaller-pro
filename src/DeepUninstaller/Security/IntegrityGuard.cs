using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeepUninstaller.Security;

public static class IntegrityGuard
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool IsDebuggerPresent();

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool CheckRemoteDebuggerPresent(IntPtr hProcess, ref bool isDebuggerPresent);

    [DllImport("ntdll.dll", SetLastError = true)]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle,
        int processInformationClass,
        out IntPtr processInformation,
        int processInformationLength,
        out int returnLength);

    private static readonly string[] RestrictedTools =
    [
        "x64dbg", "x32dbg", "ollydbg", "ida64", "ida", "dnspy", "ilspy", "cheatengine", "processhacker", "fiddler"
    ];

    public static bool VerifyRuntimeEnvironment(out string reason)
    {
#if DEBUG
        reason = "Debug build active.";
        return true;
#else
        if (Debugger.IsAttached || IsDebuggerPresent())
        {
            reason = "Attached debugger detected.";
            return false;
        }

        bool remotePresent = false;
        try
        {
            using var current = Process.GetCurrentProcess();
            if (CheckRemoteDebuggerPresent(current.Handle, ref remotePresent) && remotePresent)
            {
                reason = "Remote debugger detected.";
                return false;
            }

            // ProcessDebugPort (class 7) returns non-zero when debugged at kernel level
            int status = NtQueryInformationProcess(current.Handle, 7, out IntPtr debugPort, IntPtr.Size, out _);
            if (status == 0 && debugPort != IntPtr.Zero)
            {
                reason = "Kernel debug port active.";
                return false;
            }
        }
        catch
        {
            // Ignore restricted handle queries on hardened Windows configurations
        }

        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                using (proc)
                {
                    string name = proc.ProcessName.ToLowerInvariant();
                    if (RestrictedTools.Any(t => name.Contains(t, StringComparison.Ordinal)))
                    {
                        reason = $"Analysis tool running: {proc.ProcessName}";
                        return false;
                    }
                }
            }
        }
        catch
        {
            // Process enumeration may fail under restricted tokens
        }

        reason = "OK";
        return true;
#endif
    }

    public static string ComputeSelfSha256()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                return "UNAVAILABLE";

            using var stream = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash);
        }
        catch
        {
            return "ERROR";
        }
    }
}
