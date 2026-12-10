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

public static class DdcCiApi
{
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

    public static DdcCiCapabilities QueryCapabilities(IntPtr hMonitor)
    {
        if (hMonitor == IntPtr.Zero)
            return new DdcCiCapabilities(false, 0, 50, 100, 0, 50, 100, false, false);

        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
                return new DdcCiCapabilities(false, 0, 50, 100, 0, 50, 100, false, false);

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
                return new DdcCiCapabilities(false, 0, 50, 100, 0, 50, 100, false, false);

            try
            {
                IntPtr handle = monitors[0].hPhysicalMonitor;
                bool hasBrightness = GetMonitorBrightness(handle, out uint bMin, out uint bCur, out uint bMax);
                bool hasContrast = GetMonitorContrast(handle, out uint cMin, out uint cCur, out uint cMax);

                return new DdcCiCapabilities(
                    Supported: hasBrightness || hasContrast,
                    BrightnessMin: hasBrightness ? bMin : 0,
                    BrightnessCurrent: hasBrightness ? bCur : 50,
                    BrightnessMax: hasBrightness ? bMax : 100,
                    ContrastMin: hasContrast ? cMin : 0,
                    ContrastCurrent: hasContrast ? cCur : 50,
                    ContrastMax: hasContrast ? cMax : 100,
                    SupportsBrightness: hasBrightness,
                    SupportsContrast: hasContrast
                );
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch
        {
            return new DdcCiCapabilities(false, 0, 50, 100, 0, 50, 100, false, false);
        }
    }

    public static bool TrySetBrightness(IntPtr hMonitor, uint value)
    {
        if (hMonitor == IntPtr.Zero) return false;
        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
                return false;

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
                return false;

            try
            {
                return SetMonitorBrightness(monitors[0].hPhysicalMonitor, value);
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch
        {
            return false;
        }
    }

    public static bool TrySetContrast(IntPtr hMonitor, uint value)
    {
        if (hMonitor == IntPtr.Zero) return false;
        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
                return false;

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
                return false;

            try
            {
                return SetMonitorContrast(monitors[0].hPhysicalMonitor, value);
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch
        {
            return false;
        }
    }
}
