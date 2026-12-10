using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace OnyxColor.Native;

/// <summary>
/// Click-through, zero-injection DWM window-scoped color overlay powered by Windows Magnification API (WC_MAGNIFIER).
/// Applies the 5x5 GPU color matrix (0-300% Digital Vibrance, Hue, Contrast, Filters) ONLY over the target game's
/// exact window rectangle, leaving other windows and secondary monitors completely unaffected.
/// </summary>
public sealed class WindowMagnifierOverlay : IDisposable
{
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_CHILD = 0x40000000;
    private const uint WS_VISIBLE = 0x10000000;
    private const uint WS_EX_TOPMOST = 0x00000008;
    private const uint WS_EX_TRANSPARENT = 0x00000020;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_LAYERED = 0x00080000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;

    private const uint LWA_ALPHA = 0x00000002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_HIDE = 0;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const string HostClassName = "OnyxColorWindowScopeHost";

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, [MarshalAs(UnmanagedType.Bool)] bool bErase);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out NativeRect pvAttribute, int cbAttribute);

    private static bool _classRegistered;
    private static WndProcDelegate? _staticWndProc;

    private readonly Dispatcher? _dispatcher;
    private readonly DispatcherTimer? _trackTimer;
    private IntPtr _hostHwnd;
    private IntPtr _magHwnd;
    private IntPtr _targetHwnd;
    private NativeRect? _fixedMonitorRect;
    private NativeRect _lastRect;
    private MagColorEffect _currentEffect = MagColorEffect.Identity();
    private bool _isVisible;
    private bool _disposed;

    public bool IsActive => _isVisible && (_targetHwnd != IntPtr.Zero || _fixedMonitorRect.HasValue);
    public IntPtr TargetHwnd => _targetHwnd;
    public bool IsMonitorScoped => _isVisible && _fixedMonitorRect.HasValue;

    public WindowMagnifierOverlay(Dispatcher? dispatcher = null)
    {
        _dispatcher = dispatcher;
        if (dispatcher is not null)
        {
            _trackTimer = new DispatcherTimer(DispatcherPriority.Render, dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(33) // ~30Hz bounds sync only while active
            };
            _trackTimer.Tick += (_, _) => SyncWindowBounds();
        }
    }

    private T RunOnUi<T>(Func<T> func, T fallback)
    {
        if (_dispatcher is null || _dispatcher.CheckAccess())
            return func();
        if (_dispatcher.HasShutdownStarted)
            return fallback;
        try { return _dispatcher.Invoke(func); }
        catch { return fallback; }
    }

    private void RunOnUi(Action action)
    {
        if (_dispatcher is null || _dispatcher.CheckAccess())
        {
            action();
            return;
        }
        if (_dispatcher.HasShutdownStarted) return;
        try { _dispatcher.Invoke(action); }
        catch { }
    }

    public bool ApplyToWindow(IntPtr targetHwnd, MagColorEffect effect) =>
        RunOnUi(() => ApplyToWindowCore(targetHwnd, effect), false);

    private bool ApplyToWindowCore(IntPtr targetHwnd, MagColorEffect effect)
    {
        if (_disposed || targetHwnd == IntPtr.Zero || !IsWindow(targetHwnd))
        {
            Hide();
            return false;
        }

        if (!EnsureCreated())
            return false;

        _fixedMonitorRect = null;
        _targetHwnd = targetHwnd;
        _currentEffect = effect;

        var eff = effect;
        if (!MagnificationApi.MagSetColorEffect(_magHwnd, ref eff))
        {
            Hide();
            return false;
        }

        _lastRect = default;
        bool positioned = SyncWindowBounds(forceUpdate: true);
        if (positioned)
        {
            _trackTimer?.Start();
            return true;
        }

        Hide();
        return false;
    }

    public bool ApplyToMonitorRect(NativeRect monitorRect, MagColorEffect effect) =>
        RunOnUi(() => ApplyToMonitorRectCore(monitorRect, effect), false);

    private bool ApplyToMonitorRectCore(NativeRect monitorRect, MagColorEffect effect)
    {
        if (_disposed || monitorRect.Width < 64 || monitorRect.Height < 64)
        {
            Hide();
            return false;
        }

        if (!EnsureCreated())
            return false;

        _targetHwnd = IntPtr.Zero;
        _fixedMonitorRect = monitorRect;
        _currentEffect = effect;

        var eff = effect;
        if (!MagnificationApi.MagSetColorEffect(_magHwnd, ref eff))
        {
            Hide();
            return false;
        }

        _lastRect = default;
        bool positioned = SyncWindowBounds(forceUpdate: true);
        if (positioned)
        {
            _trackTimer?.Start();
            return true;
        }

        Hide();
        return false;
    }

    public void Hide() => RunOnUi(HideCore);

    private void HideCore()
    {
        _trackTimer?.Stop();
        _targetHwnd = IntPtr.Zero;
        _fixedMonitorRect = null;
        _lastRect = default;

        if (_hostHwnd != IntPtr.Zero && _isVisible)
        {
            ShowWindow(_hostHwnd, SW_HIDE);
            _isVisible = false;
        }
    }

    public static bool TryGetVisibleWindowRect(IntPtr hwnd, out NativeRect rect)
    {
        rect = default;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            return false;

        int hr = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<NativeRect>());
        if (hr != 0 || rect.Width <= 0 || rect.Height <= 0)
        {
            if (!GetWindowRect(hwnd, out rect) || rect.Width <= 0 || rect.Height <= 0)
                return false;
        }

        return rect.Width >= 64 && rect.Height >= 64;
    }

    private bool EnsureCreated()
    {
        if (_hostHwnd != IntPtr.Zero && _magHwnd != IntPtr.Zero)
            return true;

        try
        {
            IntPtr hInstance = GetModuleHandle(null);
            if (!_classRegistered)
            {
                _staticWndProc = static (hWnd, msg, wParam, lParam) => DefWindowProc(hWnd, msg, wParam, lParam);
                var wc = new WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                    lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_staticWndProc),
                    hInstance = hInstance,
                    lpszClassName = HostClassName
                };
                ushort atom = RegisterClassEx(ref wc);
                if (atom == 0 && Marshal.GetLastWin32Error() != 1410) // ERROR_CLASS_ALREADY_EXISTS
                    return false;
                _classRegistered = true;
            }

            uint exStyle = WS_EX_TOPMOST | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            _hostHwnd = CreateWindowEx(
                exStyle,
                HostClassName,
                string.Empty,
                WS_POPUP,
                0, 0, 1, 1,
                IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);

            if (_hostHwnd == IntPtr.Zero)
                return false;

            SetLayeredWindowAttributes(_hostHwnd, 0, 255, LWA_ALPHA);

            _magHwnd = CreateWindowEx(
                0,
                "Magnifier",
                string.Empty,
                WS_CHILD | WS_VISIBLE,
                0, 0, 1, 1,
                _hostHwnd, IntPtr.Zero, hInstance, IntPtr.Zero);

            if (_magHwnd == IntPtr.Zero)
            {
                DestroyWindow(_hostHwnd);
                _hostHwnd = IntPtr.Zero;
                return false;
            }

            var identity = MagTransform.Identity();
            MagnificationApi.MagSetWindowTransform(_magHwnd, ref identity);
            MagnificationApi.MagSetWindowFilterList(_magHwnd, MagnificationApi.MW_FILTERMODE_EXCLUDE, 1, [_hostHwnd]);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool SyncWindowBounds(bool forceUpdate = false)
    {
        if (_disposed || _hostHwnd == IntPtr.Zero || _magHwnd == IntPtr.Zero)
            return false;

        NativeRect rect;
        if (_fixedMonitorRect.HasValue)
        {
            rect = _fixedMonitorRect.Value;
        }
        else if (_targetHwnd != IntPtr.Zero)
        {
            // Hide immediately if user Alt-Tabbed, minimized, or closed the game window
            IntPtr fg = GetForegroundWindow();
            if (fg != _targetHwnd || !TryGetVisibleWindowRect(_targetHwnd, out rect))
            {
                if (_isVisible)
                {
                    ShowWindow(_hostHwnd, SW_HIDE);
                    _isVisible = false;
                }
                return false;
            }
        }
        else
        {
            return false;
        }

        if (forceUpdate || !_isVisible || !rect.EqualsRect(_lastRect))
        {
            _lastRect = rect;
            SetWindowPos(_hostHwnd, HWND_TOPMOST, rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            SetWindowPos(_magHwnd, IntPtr.Zero, 0, 0, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_NOZORDER);
            MagnificationApi.MagSetWindowSource(_magHwnd, rect);
            InvalidateRect(_magHwnd, IntPtr.Zero, false);
            _isVisible = true;
        }
        else
        {
            MagnificationApi.MagSetWindowSource(_magHwnd, rect);
        }

        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RunOnUi(() =>
        {
            HideCore();

            if (_magHwnd != IntPtr.Zero)
            {
                try { DestroyWindow(_magHwnd); } catch { }
                _magHwnd = IntPtr.Zero;
            }

            if (_hostHwnd != IntPtr.Zero)
            {
                try { DestroyWindow(_hostHwnd); } catch { }
                _hostHwnd = IntPtr.Zero;
            }
        });
    }
}
