using System.Runtime.InteropServices;

namespace OnyxColor.Native;

[StructLayout(LayoutKind.Sequential)]
public unsafe struct GammaRamp
{
    public fixed ushort Red[256];
    public fixed ushort Green[256];
    public fixed ushort Blue[256];

    public static GammaRamp Identity()
    {
        var ramp = new GammaRamp();
        for (int i = 0; i < 256; i++)
        {
            ushort val = (ushort)(i * 257); // Maps 0..255 evenly to 0..65535
            ramp.Red[i] = val;
            ramp.Green[i] = val;
            ramp.Blue[i] = val;
        }
        return ramp;
    }
}

public static class GammaRampApi
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string? lpszOutput, IntPtr lpInitData);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDeviceGammaRamp(IntPtr hdc, ref GammaRamp lpRamp);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDeviceGammaRamp(IntPtr hdc, out GammaRamp lpRamp);

    public static bool TryGetGammaRamp(string displayDeviceName, out GammaRamp ramp)
    {
        ramp = GammaRamp.Identity();
        IntPtr hdc = CreateDC("DISPLAY", displayDeviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;
        try
        {
            return GetDeviceGammaRamp(hdc, out ramp);
        }
        finally
        {
            DeleteDC(hdc);
        }
    }

    public static bool TrySetGammaRamp(string displayDeviceName, in GammaRamp ramp)
    {
        IntPtr hdc = CreateDC("DISPLAY", displayDeviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;
        try
        {
            var copy = ramp;
            return SetDeviceGammaRamp(hdc, ref copy);
        }
        finally
        {
            DeleteDC(hdc);
        }
    }
}
