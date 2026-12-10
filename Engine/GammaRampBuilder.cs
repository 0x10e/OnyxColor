using OnyxColor.Models;
using OnyxColor.Native;

namespace OnyxColor.Engine;

/// <summary>
/// Generates WDDM-safe 256-entry 16-bit hardware LUT gamma ramps for SetDeviceGammaRamp.
/// Includes dedicated Dark-Area Brightening (Black Equalizer + Shadow Range + Night Visibility),
/// Gamma, per-channel RGB Gamma, Filmic S-Curve Contrast, and Black/White Levels.
/// </summary>
public static class GammaRampBuilder
{
    public static unsafe GammaRamp Build(ColorProfile p)
    {
        var ramp = new GammaRamp();

        double rGamma = Math.Clamp(p.Gamma * p.RedGamma, 0.40, 2.80);
        double gGamma = Math.Clamp(p.Gamma * p.GreenGamma, 0.40, 2.80);
        double bGamma = Math.Clamp(p.Gamma * p.BlueGamma, 0.40, 2.80);

        double darkBoost = Math.Clamp(p.DarkAreaBoost / 100.0, 0.0, 1.0);
        double darkRange = Math.Clamp(p.DarkAreaRange / 100.0, 0.15, 0.75);
        double nightVis = Math.Clamp(p.NightVisibility / 100.0, 0.0, 1.0);

        double blackLift = Math.Clamp(p.BlackLevel / 100.0, -0.20, 0.20);
        double whiteCeil = Math.Clamp(p.WhiteLevel / 100.0, 0.70, 1.00);
        double shadowBoost = Math.Clamp(p.ShadowBoost / 100.0, -0.30, 0.30);
        double sCurve = Math.Clamp(p.SCurveContrast / 100.0, -0.30, 0.30);

        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;
            ramp.Red[i] = ToUShort(EvaluateChannel(x, rGamma, blackLift, whiteCeil, shadowBoost, sCurve, darkBoost, darkRange, nightVis));
            ramp.Green[i] = ToUShort(EvaluateChannel(x, gGamma, blackLift, whiteCeil, shadowBoost, sCurve, darkBoost, darkRange, nightVis));
            ramp.Blue[i] = ToUShort(EvaluateChannel(x, bGamma, blackLift, whiteCeil, shadowBoost, sCurve, darkBoost, darkRange, nightVis));
        }

        EnforceWddmSafety(ref ramp);
        return ramp;
    }

    public static (double[] Red, double[] Green, double[] Blue) BuildNormalizedCurves(ColorProfile p)
    {
        var rArr = new double[256];
        var gArr = new double[256];
        var bArr = new double[256];

        var ramp = Build(p);
        unsafe
        {
            for (int i = 0; i < 256; i++)
            {
                rArr[i] = ramp.Red[i] / 65535.0;
                gArr[i] = ramp.Green[i] / 65535.0;
                bArr[i] = ramp.Blue[i] / 65535.0;
            }
        }
        return (rArr, gArr, bArr);
    }

    public static double EvaluateChannel(
        double x,
        double gamma,
        double blackLift,
        double whiteCeil,
        double shadowBoost,
        double sCurve = 0.0,
        double darkAreaBoost = 0.0,
        double darkAreaRange = 0.42,
        double nightVisibility = 0.0)
    {
        // 1. Hardware Gamma
        double y = x <= 0.0 ? 0.0 : Math.Pow(x, 1.0 / gamma);

        // 2. Dedicated Dark-Area Brightening (Black Equalizer)
        // Smoothly lifts shadows within [0..darkAreaRange] while keeping highlights (near 1.0) untouched
        if (darkAreaBoost > 0.0001 && y > 0.0 && y < 1.0)
        {
            // Sharp bell concentrated in dark tones controlled by darkAreaRange
            double falloffPower = Math.Clamp(1.0 / Math.Max(0.18, darkAreaRange), 1.4, 5.5);
            double weight = Math.Pow(1.0 - y, falloffPower);
            double lift = darkAreaBoost * 0.34 * Math.Pow(y, 0.55) * weight;
            y += lift;
        }

        // 3. Night Visibility (lifts ultra-dark near-black floor cleanly for pitch-black scenes)
        if (nightVisibility > 0.0001)
        {
            double floorLift = nightVisibility * 0.14 * Math.Pow(1.0 - y, 2.2);
            y += floorLift;
        }

        // 4. Fine Shadow Curve
        if (Math.Abs(shadowBoost) > 0.0001)
        {
            double inv = 1.0 - y;
            y += shadowBoost * 1.65 * y * inv * inv;
        }

        // 5. Filmic S-Curve micro-contrast
        if (Math.Abs(sCurve) > 0.0001)
        {
            double smooth = y * y * (3.0 - 2.0 * y);
            y += sCurve * 1.15 * (smooth - y);
        }

        // 6. Black Level & White Level
        y = blackLift + y * (whiteCeil - Math.Max(0.0, blackLift));
        return Math.Clamp(y, 0.0, 1.0);
    }

    private static ushort ToUShort(double normalized) =>
        (ushort)Math.Clamp((int)Math.Round(normalized * 65535.0), 0, 65535);

    private static unsafe void EnforceWddmSafety(ref GammaRamp ramp)
    {
        fixed (ushort* r = ramp.Red) ClampChannel(r);
        fixed (ushort* g = ramp.Green) ClampChannel(g);
        fixed (ushort* b = ramp.Blue) ClampChannel(b);
    }

    private static unsafe void ClampChannel(ushort* channel)
    {
        ushort prev = 0;
        for (int i = 0; i < 256; i++)
        {
            int linear = i * 257;
            int minSafe = Math.Max(0, linear - 28000);
            int maxSafe = Math.Min(65535, linear + 28000);
            int clamped = Math.Clamp((int)channel[i], minSafe, maxSafe);
            if (clamped < prev) clamped = prev;
            channel[i] = (ushort)clamped;
            prev = (ushort)clamped;
        }
    }
}
