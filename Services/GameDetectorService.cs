using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace OnyxColor.Services;

/// <summary>
/// Event-driven foreground window watcher using Win32 SetWinEventHook (EVENT_SYSTEM_FOREGROUND).
/// Consumes 0% CPU when idle — never polls running processes.
/// </summary>
public sealed class GameDetectorService : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    private readonly WinEventDelegate _hookProc;
    private IntPtr _hookHandle;
    private IntPtr _lastHwnd;
    private string _lastProcessName = string.Empty;

    public event Action<string>? ForegroundProcessChanged;
    public event Action<IntPtr, string>? ForegroundWindowChanged;

    public IntPtr CurrentForegroundHwnd => _lastHwnd;
    public string CurrentForegroundProcess => _lastProcessName;

    public GameDetectorService()
    {
        // Keep delegate rooted for GC safety while hook is active
        _hookProc = OnWinEvent;
    }

    public void Start()
    {
        if (_hookHandle != IntPtr.Zero) return;
        _hookHandle = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _hookProc,
            0,
            0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

        CheckCurrentForeground();
    }

    public void Stop()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _lastHwnd = IntPtr.Zero;
        _lastProcessName = string.Empty;
    }

    public void CheckCurrentForeground()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd != IntPtr.Zero)
            HandleForegroundWindow(hwnd);
    }

    private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (eventType == EVENT_SYSTEM_FOREGROUND && hwnd != IntPtr.Zero)
        {
            HandleForegroundWindow(hwnd);
        }
    }

    private void HandleForegroundWindow(IntPtr hwnd)
    {
        string procName = TryGetProcessNameFromHwnd(hwnd);
        if (string.IsNullOrEmpty(procName)) return;

        bool procChanged = !string.Equals(procName, _lastProcessName, StringComparison.OrdinalIgnoreCase);
        bool hwndChanged = hwnd != _lastHwnd;

        if (procChanged || hwndChanged)
        {
            _lastHwnd = hwnd;
            _lastProcessName = procName;
            ForegroundWindowChanged?.Invoke(hwnd, procName);
            if (procChanged)
                ForegroundProcessChanged?.Invoke(procName);
        }
    }

    private static string TryGetProcessNameFromHwnd(IntPtr hwnd)
    {
        try
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return string.Empty;

            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(512);
                    uint size = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                    {
                        return Path.GetFileNameWithoutExtension(sb.ToString()).ToLowerInvariant();
                    }
                }
                finally
                {
                    CloseHandle(hProc);
                }
            }

            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName.ToLowerInvariant();
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// On-demand snapshot of visible desktop window processes for the Games picker UI.
    /// </summary>
    public static List<(string Title, string ExeName)> GetRunningWindowedProcesses()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(string Title, string ExeName)>();
        var ownId = Environment.ProcessId;

        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == ownId || p.MainWindowHandle == IntPtr.Zero) continue;
                string title = p.MainWindowTitle?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(title)) continue;
                string exe = p.ProcessName + ".exe";
                if (seen.Add(exe))
                {
                    list.Add((title, exe));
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

        return list.OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void Dispose()
    {
        Stop();
    }
}
