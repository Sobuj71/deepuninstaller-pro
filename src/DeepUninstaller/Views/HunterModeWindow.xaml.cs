using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace DeepUninstaller.Views;

public partial class HunterModeWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private int _capturedPid = -1;

    public HunterModeWindow()
    {
        InitializeComponent();
        AutoTranslate.Attach(this);
        MouseLeftButtonDown += (_, _) => DragMove();
    }

    private async void BtnCapture_Click(object sender, RoutedEventArgs e)
    {
        BtnCapture.IsEnabled = false;
        TxtTargetInfo.Text = "Hover over target window... locking in 3 seconds.";
        await Task.Delay(3000);

        if (GetCursorPos(out POINT pt))
        {
            IntPtr hwnd = WindowFromPoint(pt);
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid > 0 && pid != Environment.ProcessId)
            {
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    _capturedPid = proc.Id;
                    string path = "Protected System Process";
                    try { path = proc.MainModule?.FileName ?? path; } catch { }
                    TxtTargetInfo.Text = $"Target: {proc.ProcessName} (PID {proc.Id})\n{path}";
                    BtnKill.IsEnabled = true;
                }
                catch
                {
                    TxtTargetInfo.Text = $"Acquired PID {pid} (access limited).";
                }
            }
            else
            {
                TxtTargetInfo.Text = "Could not lock onto external window.";
            }
        }
        BtnCapture.IsEnabled = true;
    }

    private void BtnKill_Click(object sender, RoutedEventArgs e)
    {
        if (_capturedPid <= 0) return;
        try
        {
            using var proc = Process.GetProcessById(_capturedPid);
            if (DeepUninstaller.Security.SafetyRules.IsCriticalProcess(proc) || proc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
            {
                TxtTargetInfo.Text = $"{proc.ProcessName} is part of Windows, so it is not ended.";
                return;
            }
            if (Msg.Show($"End {proc.ProcessName}? Unsaved work in it will be lost.", "Hunter Mode",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            proc.Kill(entireProcessTree: true);
            TxtTargetInfo.Text = $"Terminated PID {_capturedPid}.";
            BtnKill.IsEnabled = false;
            _capturedPid = -1;
        }
        catch (Exception ex)
        {
            Msg.Show($"Unable to terminate process: {ex.Message}", "Hunter Mode", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
