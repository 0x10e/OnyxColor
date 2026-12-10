using System.Runtime.InteropServices;

namespace OnyxColor.Native;

public sealed record DdcCiCapabilities(
    bool Supported,
    string ModelDescription,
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
/// Clean, serialized, retry-safe DXVA2 DDC/CI controller for physical monitor Hardware Brightness (0x10),
/// Hardware Contrast (0x12), and Factory Reset (0x05 / 0x08). Never touches monitor color-temp/RGB firmware
/// registers so panel white balance can never be corrupted.
/// </summary>
public static class DdcCiApi
{
    public const byte VCP_RESTORE_LUMINANCE = 0x05;
    public const byte VCP_RESTORE_COLOR = 0x08;
    public const byte VCP_BRIGHTNESS = 0x10;
    public const byte VCP_CONTRAST = 0x12;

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
            return WithPhysicalMonitor(hMonitor, (handle, desc) =>
            {
                bool hasBrightness = TryReadBrightness(handle, out uint bMin, out uint bCur, out uint bMax);
                Thread.Sleep(55);
                bool hasContrast = TryReadContrast(handle, out uint cMin, out uint cCur, out uint cMax);

                return new DdcCiCapabilities(
                    Supported: hasBrightness || hasContrast,
                    ModelDescription: desc ?? string.Empty,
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

    public static bool TrySetBrightness(IntPtr hMonitor, uint value) =>
        TryApplySettings(hMonitor, value, null).BrightnessOk;

    public static bool TrySetContrast(IntPtr hMonitor, uint value) =>
        TryApplySettings(hMonitor, null, value).ContrastOk;

    public static (bool BrightnessOk, bool ContrastOk) TryApplySettings(IntPtr hMonitor, uint? brightness, uint? contrast)
    {
        if (hMonitor == IntPtr.Zero) return (false, false);

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, (handle, _) =>
            {
                bool bOk = !brightness.HasValue;
                bool cOk = !contrast.HasValue;

                if (brightness.HasValue)
                {
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        if (SetMonitorBrightness(handle, brightness.Value) || SetVCPFeature(handle, VCP_BRIGHTNESS, brightness.Value))
                        {
                            bOk = true;
                            break;
                        }
                        Thread.Sleep(65);
                    }
                }

                if (brightness.HasValue && contrast.HasValue)
                    Thread.Sleep(90);

                if (contrast.HasValue)
                {
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        if (SetMonitorContrast(handle, contrast.Value) || SetVCPFeature(handle, VCP_CONTRAST, contrast.Value))
                        {
                            cOk = true;
                            break;
                        }
                        Thread.Sleep(65);
                    }
                }

                return (bOk, cOk);
            }, (false, false));
        }
    }

    /// <summary>
    /// Restores physical monitor factory luminance/contrast (0x05) and color (0x08) defaults cleanly.
    /// </summary>
    public static bool TryResetMonitorFactoryPicture(IntPtr hMonitor)
    {
        if (hMonitor == IntPtr.Zero) return false;

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, (handle, _) =>
            {
                bool lumOk = SetVCPFeature(handle, VCP_RESTORE_LUMINANCE, 1);
                Thread.Sleep(350);
                bool colOk = SetVCPFeature(handle, VCP_RESTORE_COLOR, 1);
                Thread.Sleep(450);
                return lumOk || colOk;
            }, false);
        }
    }

    private static bool TryReadBrightness(IntPtr handle, out uint min, out uint cur, out uint max)
    {
        min = 0; cur = 50; max = 100;
        int[] delays = [45, 95, 140];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetMonitorBrightness(handle, out min, out cur, out max) && max > min)
                return true;
            Thread.Sleep(delays[attempt]);
            if (GetVCPFeatureAndVCPFeatureReply(handle, VCP_BRIGHTNESS, IntPtr.Zero, out cur, out max) && max > 0)
            {
                min = 0;
                return true;
            }
            Thread.Sleep(delays[attempt]);
        }
        return false;
    }

    private static bool TryReadContrast(IntPtr handle, out uint min, out uint cur, out uint max)
    {
        min = 0; cur = 50; max = 100;
        int[] delays = [45, 95, 140];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetMonitorContrast(handle, out min, out cur, out max) && max > min)
                return true;
            Thread.Sleep(delays[attempt]);
            if (GetVCPFeatureAndVCPFeatureReply(handle, VCP_CONTRAST, IntPtr.Zero, out cur, out max) && max > 0)
            {
                min = 0;
                return true;
            }
            Thread.Sleep(delays[attempt]);
        }
        return false;
    }

    private static T WithPhysicalMonitor<T>(IntPtr hMonitor, Func<IntPtr, string?, T> action, T fallback)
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
                return action(monitors[0].hPhysicalMonitor, monitors[0].szPhysicalMonitorDescription);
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
        new(false, string.Empty, 0, 50, 100, 0, 50, 100, false, false);
}
