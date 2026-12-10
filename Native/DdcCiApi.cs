using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OnyxColor.Native;

public sealed record DdcVcpFeature(
    byte Code,
    string Key,
    uint CurrentValue,
    uint MaxValue,
    bool IsDiscrete,
    IReadOnlyList<uint> AllowedValues
);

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
    bool SupportsContrast,
    IReadOnlyList<DdcVcpFeature> Features
);

/// <summary>
/// Comprehensive, serialized, retry-safe DXVA2 DDC/CI & MCCS monitor hardware controller.
/// Dynamically discovers every VCP setting supported by the connected display (Brightness, Contrast,
/// Hardware RGB Gain, Sharpness, Saturation, Speaker Volume, Color Preset, Picture Mode, Input Source)
/// and applies staged writes atomically without I2C bus collisions.
/// </summary>
public static partial class DdcCiApi
{
    public const byte VCP_BRIGHTNESS = 0x10;
    public const byte VCP_CONTRAST = 0x12;
    public const byte VCP_COLOR_PRESET = 0x14;
    public const byte VCP_RED_GAIN = 0x16;
    public const byte VCP_GREEN_GAIN = 0x18;
    public const byte VCP_BLUE_GAIN = 0x1A;
    public const byte VCP_INPUT_SOURCE = 0x60;
    public const byte VCP_AUDIO_VOLUME = 0x62;
    public const byte VCP_RED_BLACK = 0x6C;
    public const byte VCP_GREEN_BLACK = 0x6E;
    public const byte VCP_BLUE_BLACK = 0x70;
    public const byte VCP_SHARPNESS = 0x87;
    public const byte VCP_SATURATION = 0x8A;
    public const byte VCP_DISPLAY_MODE = 0xDC;

    private static readonly (byte Code, string Key, bool IsDiscrete)[] StandardProbes =
    [
        (VCP_BRIGHTNESS, "brightness", false),
        (VCP_CONTRAST, "contrast", false),
        (VCP_SHARPNESS, "sharpness", false),
        (VCP_RED_GAIN, "red_gain", false),
        (VCP_GREEN_GAIN, "green_gain", false),
        (VCP_BLUE_GAIN, "blue_gain", false),
        (VCP_RED_BLACK, "red_black", false),
        (VCP_GREEN_BLACK, "green_black", false),
        (VCP_BLUE_BLACK, "blue_black", false),
        (VCP_SATURATION, "saturation", false),
        (VCP_AUDIO_VOLUME, "volume", false),
        (VCP_COLOR_PRESET, "color_preset", true),
        (VCP_DISPLAY_MODE, "display_mode", true),
        (VCP_INPUT_SOURCE, "input_source", true)
    ];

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

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCapabilitiesStringLength(IntPtr hMonitor, out uint pdwCapabilitiesStringLengthInCharacters);

    [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr hMonitor, StringBuilder pszASCIICapabilitiesString, uint dwCapabilitiesStringLengthInCharacters);

    public static DdcCiCapabilities QueryCapabilities(IntPtr hMonitor)
    {
        if (hMonitor == IntPtr.Zero)
            return Unsupported();

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, (handle, desc) =>
            {
                // Parse MCCS capabilities string first (also wakes DisplayPort AUX DDC/CI cleanly on MSI/LG panels)
                var parsedCaps = TryReadAndParseMccsVcp(handle);
                if (parsedCaps.Count > 0) Thread.Sleep(110);

                bool hasBrightness = TryReadBrightness(handle, out uint bMin, out uint bCur, out uint bMax);
                Thread.Sleep(55);
                bool hasContrast = TryReadContrast(handle, out uint cMin, out uint cCur, out uint cMax);
                var features = new List<DdcVcpFeature>();

                if (hasBrightness)
                    features.Add(new DdcVcpFeature(VCP_BRIGHTNESS, "brightness", Math.Clamp(bCur, bMin, bMax), bMax > bMin ? bMax : 100, false, []));
                if (hasContrast)
                    features.Add(new DdcVcpFeature(VCP_CONTRAST, "contrast", Math.Clamp(cCur, cMin, cMax), cMax > cMin ? cMax : 100, false, []));

                bool anyProbeSupported = hasBrightness || hasContrast;
                if (anyProbeSupported || parsedCaps.Count > 0)
                {
                    foreach (var (code, key, isDiscrete) in StandardProbes)
                    {
                        if (code is VCP_BRIGHTNESS or VCP_CONTRAST) continue;

                        // If MCCS caps string parsed cleanly, skip unsupported VCP codes to avoid slow NAK waits
                        if (parsedCaps.Count > 0 && !parsedCaps.ContainsKey(code))
                            continue;

                        Thread.Sleep(50);
                        if (TryReadVcp(handle, code, out uint cur, out uint max))
                        {
                            IReadOnlyList<uint> allowed = parsedCaps.TryGetValue(code, out var vals) ? vals : [];
                            // Sanity-filter bogus zero-max continuous sliders
                            if (!isDiscrete && (max == 0 || max > 1000)) continue;
                            if (!isDiscrete && cur > max) cur = max;

                            // For discrete codes without explicit caps list, populate standard MCCS presets
                            if (isDiscrete && allowed.Count == 0)
                                allowed = GetFallbackDiscreteValues(code, cur);

                            if (isDiscrete && allowed.Count > 0 && !allowed.Contains(cur))
                            {
                                var extended = new List<uint>(allowed) { cur };
                                extended.Sort();
                                allowed = extended;
                            }

                            features.Add(new DdcVcpFeature(code, key, cur, max, isDiscrete, allowed));
                        }
                    }
                }

                return new DdcCiCapabilities(
                    Supported: features.Count > 0,
                    ModelDescription: desc ?? string.Empty,
                    BrightnessMin: hasBrightness ? bMin : 0,
                    BrightnessCurrent: hasBrightness ? Math.Clamp(bCur, bMin, bMax) : 50,
                    BrightnessMax: hasBrightness && bMax > bMin ? bMax : 100,
                    ContrastMin: hasContrast ? cMin : 0,
                    ContrastCurrent: hasContrast ? Math.Clamp(cCur, cMin, cMax) : 50,
                    ContrastMax: hasContrast && cMax > cMin ? cMax : 100,
                    SupportsBrightness: hasBrightness,
                    SupportsContrast: hasContrast,
                    Features: features
                );
            }, Unsupported());
        }
    }

    public static bool TrySetBrightness(IntPtr hMonitor, uint value) =>
        TryApplyVcpBatch(hMonitor, new Dictionary<byte, uint> { [VCP_BRIGHTNESS] = value }) > 0;

    public static bool TrySetContrast(IntPtr hMonitor, uint value) =>
        TryApplyVcpBatch(hMonitor, new Dictionary<byte, uint> { [VCP_CONTRAST] = value }) > 0;

    public static (bool BrightnessOk, bool ContrastOk) TryApplySettings(IntPtr hMonitor, uint? brightness, uint? contrast)
    {
        var batch = new Dictionary<byte, uint>();
        if (brightness.HasValue) batch[VCP_BRIGHTNESS] = brightness.Value;
        if (contrast.HasValue) batch[VCP_CONTRAST] = contrast.Value;
        int ok = TryApplyVcpBatch(hMonitor, batch);
        return (ok > 0 || !brightness.HasValue, ok >= batch.Count || !contrast.HasValue);
    }

    /// <summary>
    /// Atomically writes a staged dictionary of MCCS VCP code/value pairs to a physical monitor
    /// inside a single serialized I2C lock with firmware settle delays and retries.
    /// </summary>
    public static int TryApplyVcpBatch(IntPtr hMonitor, IReadOnlyDictionary<byte, uint> changes)
    {
        if (hMonitor == IntPtr.Zero || changes.Count == 0) return 0;

        lock (BusLock)
        {
            return WithPhysicalMonitor(hMonitor, (handle, _) =>
            {
                int succeeded = 0;
                bool first = true;
                foreach (var (code, value) in changes)
                {
                    if (!first) Thread.Sleep(55);
                    first = false;

                    bool ok = false;
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        ok = code switch
                        {
                            VCP_BRIGHTNESS => SetMonitorBrightness(handle, value) || SetVCPFeature(handle, VCP_BRIGHTNESS, value),
                            VCP_CONTRAST => SetMonitorContrast(handle, value) || SetVCPFeature(handle, VCP_CONTRAST, value),
                            _ => SetVCPFeature(handle, code, value)
                        };
                        if (ok) break;
                        Thread.Sleep(55);
                    }

                    if (ok) succeeded++;
                }

                return succeeded;
            }, 0);
        }
    }

    public static string FormatDiscreteValueName(byte code, uint val) => code switch
    {
        VCP_COLOR_PRESET => val switch
        {
            0x01 => "sRGB",
            0x02 => "Display Native",
            0x03 => "4000K",
            0x04 => "5000K (Warm)",
            0x05 => "6500K (Standard)",
            0x06 => "7500K",
            0x07 => "8200K",
            0x08 => "9300K (Cool)",
            0x09 => "10000K",
            0x0A => "11500K",
            0x0B => "User 1 (Custom)",
            0x0C => "User 2",
            0x0D => "User 3",
            _ => $"Preset 0x{val:X2}"
        },
        VCP_DISPLAY_MODE => val switch
        {
            0x00 => "Standard",
            0x01 => "Productivity",
            0x02 => "Mixed",
            0x03 => "Movie / Cinema",
            0x04 => "User / Custom",
            0x05 => "Games / FPS",
            0x06 => "Sports",
            0x07 => "Professional",
            0x08 => "Standard (Low Power)",
            0x09 => "RTS / RPG",
            0x0A => "Racing",
            _ => $"Mode {val}"
        },
        VCP_INPUT_SOURCE => val switch
        {
            0x01 => "VGA-1",
            0x03 => "DVI-1",
            0x04 => "DVI-2",
            0x0F => "DisplayPort-1",
            0x10 => "DisplayPort-2",
            0x11 => "HDMI-1",
            0x12 => "HDMI-2",
            0x13 => "HDMI-3",
            0x1B => "USB-C",
            _ => $"Input 0x{val:X2}"
        },
        _ => $"{val}"
    };

    private static IReadOnlyList<uint> GetFallbackDiscreteValues(byte code, uint current) => code switch
    {
        VCP_COLOR_PRESET => new uint[] { 0x01, 0x04, 0x05, 0x08, 0x0B },
        VCP_DISPLAY_MODE => new uint[] { 0x00, 0x03, 0x04, 0x05 },
        VCP_INPUT_SOURCE => new[] { current },
        _ => new[] { current }
    };

    private static Dictionary<byte, List<uint>> TryReadAndParseMccsVcp(IntPtr handle)
    {
        var map = new Dictionary<byte, List<uint>>();
        try
        {
            if (!GetCapabilitiesStringLength(handle, out uint len) || len < 8 || len > 16384)
                return map;

            var sb = new StringBuilder((int)len + 2);
            if (!CapabilitiesRequestAndCapabilitiesReply(handle, sb, len))
                return map;

            string raw = sb.ToString();
            int vcpIdx = raw.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
            if (vcpIdx < 0) return map;

            // Extract balanced vcp(...) substring
            int start = vcpIdx + 4;
            int depth = 1;
            int end = start;
            while (end < raw.Length && depth > 0)
            {
                if (raw[end] == '(') depth++;
                else if (raw[end] == ')') depth--;
                end++;
            }

            if (end <= start) return map;
            string vcpBody = raw[start..(end - 1)];

            foreach (Match m in VcpTokenRegex().Matches(vcpBody))
            {
                if (!byte.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out byte code))
                    continue;

                var vals = new List<uint>();
                if (m.Groups[2].Success)
                {
                    // Handles BOTH space-separated ("05 06 08 0B" on ASUS) AND compact ("0506080B" on MSI) MCCS value lists!
                    foreach (Match vm in HexByteRegex().Matches(m.Groups[2].Value))
                    {
                        if (uint.TryParse(vm.Value, System.Globalization.NumberStyles.HexNumber, null, out uint v))
                            vals.Add(v);
                    }
                }
                map[code] = vals;
            }
        }
        catch { }

        return map;
    }

    private static bool TryReadVcp(IntPtr handle, byte code, out uint cur, out uint max)
    {
        cur = 0; max = 0;
        int[] delays = [45, 95, 140];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetVCPFeatureAndVCPFeatureReply(handle, code, IntPtr.Zero, out cur, out max))
                return true;
            Thread.Sleep(delays[attempt]);
        }
        return false;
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
        new(false, string.Empty, 0, 50, 100, 0, 50, 100, false, false, []);

    [GeneratedRegex(@"([0-9A-Fa-f]{2})(?:\(([^)]*)\))?")]
    private static partial Regex VcpTokenRegex();

    [GeneratedRegex(@"[0-9A-Fa-f]{2}")]
    private static partial Regex HexByteRegex();
}
