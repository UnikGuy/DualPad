using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DualPad.Core.Automation;

/// <summary>
/// Watches the active Windows foreground window and reports process name changes for Auto-Profiles.
/// </summary>
public sealed class AutoProfileMonitor : IDisposable
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private Timer? _timer;
    private string _lastProcessName = string.Empty;
    private bool _disposed;

    public bool IsEnabled { get; set; } = true;
    public string CurrentProcessName => _lastProcessName;

    public event Action<string>? ForegroundProcessChanged;

    public void Start(int intervalMs = 500)
    {
        _timer ??= new Timer(PollForeground, null, 0, intervalMs);
    }

    private void PollForeground(object? state)
    {
        if (_disposed || !IsEnabled)
        {
            return;
        }

        string procName = GetForegroundProcessName();
        if (!string.Equals(procName, _lastProcessName, StringComparison.OrdinalIgnoreCase))
        {
            _lastProcessName = procName;
            ForegroundProcessChanged?.Invoke(procName);
        }
    }

    public static string GetForegroundProcessName()
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                return string.Empty;
            }

            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0)
            {
                return string.Empty;
            }

            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static List<string> GetRunningWindowedProcesses()
    {
        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle != IntPtr.Zero &&
                    !string.IsNullOrWhiteSpace(p.MainWindowTitle) &&
                    !string.Equals(p.ProcessName, "DualPad", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(p.ProcessName);
                }
            }
            catch
            {
                // Skip protected system processes
            }
            finally
            {
                p.Dispose();
            }
        }

        return results.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer?.Dispose();
        _timer = null;
    }
}
