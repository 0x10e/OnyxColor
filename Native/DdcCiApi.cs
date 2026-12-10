using System.Runtime.InteropServices;

namespace OnyxColor.Native;

public sealed record DdcCiCapabilities(
    bool Supported,
    uint BrightnessMin,
    uint BrightnessCurrent,
    uint BrightnessMax,
    uint ContrastMin,
    uint ContrastCurrent,
    uint ContrastMax,
    bool SupportsBrightness,
    bool SupportsContrast
);

/// <summary>
/// Serialized, retry-safe DXVA2 DDC/CI monitor control (Physical Backlight Brightness & Hardware Contrast).
/// Prevents overlapping I2C bus transactions and falls back to raw VCP codes (0x10 / 0x12) when needed.
/// </summary>
public static class DdcCiApi
{
    private const byte VCP_BRIGHTNESS = 0x10;
    private const byte VCP_CONTRAST = 0x12;

    // Global lock serializing all I2C/DDC-CI bus transactions to prevent firmware NAKs & flicker
    private static readonly object BusLock = new();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorContrast(IntPtr hMonitor, out uint pdwMinimumContrast, out uint pdwCurrentContrast, out uint pdwMaximumContrast);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorContrast(IntPtr hMonitor, uint dwNewContrast);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr hMonitor, byte bVCPCode, IntPtr pvct, out uint pdwCurrentValue, out uint pdwMaximumValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetVCPFeature(IntPtr hMonitor, byte bVCPCode, uint dwNewValue);

    public static DdcCiCapabilities QueryCapabilities(IntPtr hMonitor)
    {
        if (hMonitor == IntPtr.Zero)
            return Unsupported();

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, handle =>
            {
                bool hasBrightness = TryReadBrightness(handle, out uint bMin, out uint bCur, out uint bMax);
                Thread.Sleep(25);
                bool hasContrast = TryReadContrast(handle, out uint cMin, out uint cCur, out uint cMax);

                return new DdcCiCapabilities(
                    Supported: hasBrightness || hasContrast,
                    BrightnessMin: hasBrightness ? bMin : 0,
                    BrightnessCurrent: hasBrightness ? Math.Clamp(bCur, bMin, bMax) : 50,
                    BrightnessMax: hasBrightness && bMax > bMin ? bMax : 100,
                    ContrastMin: hasContrast ? cMin : 0,
                    ContrastCurrent: hasContrast ? Math.Clamp(cCur, cMin, cMax) : 50,
                    ContrastMax: hasContrast && cMax > cMin ? cMax : 100,
                    SupportsBrightness: hasBrightness,
                    SupportsContrast: hasContrast
                );
            }, Unsupported());
        }
    }

    public static bool TrySetBrightness(IntPtr hMonitor, uint value)
    {
        if (hMonitor == IntPtr.Zero) return false;

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, handle =>
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (SetMonitorBrightness(handle, value) || SetVCPFeature(handle, VCP_BRIGHTNESS, value))
                        return true;
                    Thread.Sleep(45);
                }
                return false;
            }, false);
        }
    }

    public static bool TrySetContrast(IntPtr hMonitor, uint value)
    {
        if (hMonitor == IntPtr.Zero) return false;

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, handle =>
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (SetMonitorContrast(handle, value) || SetVCPFeature(handle, VCP_CONTRAST, value))
                        return true;
                    Thread.Sleep(45);
                }
                return false;
            }, false);
        }
    }

    private static bool TryReadBrightness(IntPtr handle, out uint min, out uint cur, out uint max)
    {
        min = 0; cur = 50; max = 100;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (GetMonitorBrightness(handle, out min, out cur, out max) && max > min)
                return true;
            Thread.Sleep(35);
            if (GetVCPFeatureAndVCPFeatureReply(handle, VCP_BRIGHTNESS, IntPtr.Zero, out cur, out max) && max > 0)
            {
                min = 0;
                return true;
            }
            Thread.Sleep(35);
        }
        return false;
    }

    private static bool TryReadContrast(IntPtr handle, out uint min, out uint cur, out uint max)
    {
        min = 0; cur = 50; max = 100;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (GetMonitorContrast(handle, out min, out cur, out max) && max > min)
                return true;
            Thread.Sleep(35);
            if (GetVCPFeatureAndVCPFeatureReply(handle, VCP_CONTRAST, IntPtr.Zero, out cur, out max) && max > 0)
            {
                min = 0;
                return true;
            }
            Thread.Sleep(35);
        }
        return false;
    }

    private static T WithPhysicalMonitor<T>(IntPtr hMonitor, Func<IntPtr, T> action, T fallback)
    {
        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
                return fallback;

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
                return fallback;

            try
            {
                return action(monitors[0].hPhysicalMonitor);
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch
        {
            return fallback;
        }
    }

    private static DdcCiCapabilities Unsupported() =>
        new(false, 0, 50, 100, 0, 50, 100, false, false);
}
