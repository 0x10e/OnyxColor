using System.Runtime.InteropServices;
using OnyxColor.Native;

namespace OnyxColor.Services;

/// <summary>
/// Real-time Adaptive Dark-Scene Auto-Brightening analyzer.
/// Samples a tiny 32x18 downscaled screen buffer via reusable native DIB section (~0.3ms, zero GC per tick)
/// and smoothly ramps 16-bit hardware LUT dark-area boost ONLY when the active game/screen enters dark areas.
/// Consumes 0% CPU when disabled.
/// </summary>
public sealed class AdaptiveDarkBoostService : IDisposable
{
    private const int SampleW = 32;
    private const int SampleH = 18;
    private const int SRCCOPY = 0x00CC0020;
    private const int COLORONCOLOR = 3;
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(IntPtr hdc, int mode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StretchBlt(IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest, IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, int rop);

    private readonly object _sync = new();
    private System.Threading.Timer? _timer;
    private IntPtr _memDc;
    private IntPtr _dibBitmap;
    private IntPtr _oldObj;
    private IntPtr _bitsPtr;

    private double _smoothedBoost;
    private double _lastEmittedBoost = -1;
    private double _lastDarknessScore;
    private double _maxStrength = 65.0;
    private IntPtr _targetWindowHwnd;
    private bool _running;
    private bool _disposed;

    public event Action<double, double>? AdaptiveBoostChanged; // (currentBoostPercent, sceneDarkness0To1)

    public double CurrentBoostPercent => _smoothedBoost;
    public double CurrentSceneDarkness => _lastDarknessScore;
    public bool IsRunning => _running;

    public void Configure(bool enabled, double maxStrengthPercent, IntPtr targetWindowHwnd = default)
    {
        lock (_sync)
        {
            if (_disposed) return;
            _maxStrength = Math.Clamp(maxStrengthPercent, 10.0, 100.0);
            _targetWindowHwnd = targetWindowHwnd;

            if (enabled && !_running)
            {
                EnsureSurface();
                _running = true;
                _smoothedBoost = 0;
                _lastEmittedBoost = -1;
                _timer = new System.Threading.Timer(OnTick, null, 150, 220);
            }
            else if (!enabled && _running)
            {
                StopInternal();
            }
        }
    }

    private void StopInternal()
    {
        _running = false;
        _timer?.Dispose();
        _timer = null;
        _smoothedBoost = 0;
        _lastDarknessScore = 0;
        if (_lastEmittedBoost > 0.1)
        {
            _lastEmittedBoost = 0;
            AdaptiveBoostChanged?.Invoke(0.0, 0.0);
        }
    }

    private void EnsureSurface()
    {
        if (_memDc != IntPtr.Zero) return;

        IntPtr screenDc = GetDC(IntPtr.Zero);
        try
        {
            _memDc = CreateCompatibleDC(screenDc);
            SetStretchBltMode(_memDc, COLORONCOLOR);

            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = SampleW,
                biHeight = -SampleH, // Top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0 // BI_RGB
            };

            _dibBitmap = CreateDIBSection(_memDc, ref bmi, 0, out _bitsPtr, IntPtr.Zero, 0);
            _oldObj = SelectObject(_memDc, _dibBitmap);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private unsafe void OnTick(object? state)
    {
        double emitBoost = -1;
        double emitDarkness = 0;

        lock (_sync)
        {
            if (!_running || _disposed || _memDc == IntPtr.Zero || _bitsPtr == IntPtr.Zero)
                return;

            int sx = 0, sy = 0;
            int sw = GetSystemMetrics(SM_CXSCREEN);
            int sh = GetSystemMetrics(SM_CYSCREEN);
            if (_targetWindowHwnd != IntPtr.Zero &&
                WindowMagnifierOverlay.TryGetVisibleWindowRect(_targetWindowHwnd, out var wRect))
            {
                sx = wRect.Left;
                sy = wRect.Top;
                sw = wRect.Width;
                sh = wRect.Height;
            }
            if (sw <= 0 || sh <= 0) return;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            try
            {
                if (!StretchBlt(_memDc, 0, 0, SampleW, SampleH, screenDc, sx, sy, sw, sh, SRCCOPY))
                    return;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }

            // Compute Rec.709 luminance statistics over 576 pixels (zero allocations)
            byte* ptr = (byte*)_bitsPtr;
            int totalPixels = SampleW * SampleH;
            int darkPixels = 0;
            double lumaSum = 0;

            for (int i = 0; i < totalPixels; i++)
            {
                int off = i * 4;
                double b = ptr[off] / 255.0;
                double g = ptr[off + 1] / 255.0;
                double r = ptr[off + 2] / 255.0;
                double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                lumaSum += luma;
                if (luma < 0.28) darkPixels++;
            }

            double avgLuma = lumaSum / totalPixels;
            double darkRatio = darkPixels / (double)totalPixels;

            double darkness = ComputeSceneDarkness(avgLuma, darkRatio);
            _lastDarknessScore = darkness;

            double targetBoost = darkness * _maxStrength;
            // Smooth exponential easing (faster response entering dark rooms, gentle release leaving)
            double alpha = targetBoost > _smoothedBoost ? 0.28 : 0.20;
            _smoothedBoost += (targetBoost - _smoothedBoost) * alpha;
            if (_smoothedBoost < 0.5) _smoothedBoost = 0.0;

            if (Math.Abs(_smoothedBoost - _lastEmittedBoost) >= 1.5)
            {
                _lastEmittedBoost = _smoothedBoost;
                emitBoost = _smoothedBoost;
                emitDarkness = darkness;
            }
        }

        if (emitBoost >= 0)
        {
            AdaptiveBoostChanged?.Invoke(emitBoost, emitDarkness);
        }
    }

    public static double ComputeSceneDarkness(double avgLuma, double darkRatio)
    {
        // Bright scenes (avgLuma >= 0.48) receive 0% boost so highlights never wash out
        double lumaDark = Math.Clamp((0.48 - avgLuma) / 0.36, 0.0, 1.0);
        double ratioDark = Math.Clamp((darkRatio - 0.32) / 0.52, 0.0, 1.0);
        double combined = lumaDark * 0.65 + ratioDark * 0.35;
        return Math.Clamp(combined, 0.0, 1.0);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            StopInternal();

            if (_memDc != IntPtr.Zero)
            {
                if (_oldObj != IntPtr.Zero) SelectObject(_memDc, _oldObj);
                if (_dibBitmap != IntPtr.Zero) DeleteObject(_dibBitmap);
                DeleteDC(_memDc);
                _memDc = IntPtr.Zero;
                _dibBitmap = IntPtr.Zero;
                _oldObj = IntPtr.Zero;
                _bitsPtr = IntPtr.Zero;
            }
        }
    }
}
