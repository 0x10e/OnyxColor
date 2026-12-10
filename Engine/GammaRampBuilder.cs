using OnyxColor.Models;
using OnyxColor.Native;

namespace OnyxColor.Engine;

/// <summary>
/// Generates WDDM-safe 256-entry 16-bit hardware LUT gamma ramps for SetDeviceGammaRamp.
/// Supports Gamma, per-channel RGB Gamma, FPS Black Equalizer (Shadow Boost), Filmic S-Curve Contrast, Black/White Levels.
/// </summary>
public static class GammaRampBuilder
{
    public static unsafe GammaRamp Build(ColorProfile p)
    {
        var ramp = new GammaRamp();

        double rGamma = Math.Clamp(p.Gamma * p.RedGamma, 0.40, 2.80);
        double gGamma = Math.Clamp(p.Gamma * p.GreenGamma, 0.40, 2.80);
        double bGamma = Math.Clamp(p.Gamma * p.BlueGamma, 0.40, 2.80);

        double blackLift = Math.Clamp(p.BlackLevel / 100.0, -0.20, 0.20);
        double whiteCeil = Math.Clamp(p.WhiteLevel / 100.0, 0.70, 1.00);
        double shadowBoost = Math.Clamp(p.ShadowBoost / 100.0, -0.30, 0.30);
        double sCurve = Math.Clamp(p.SCurveContrast / 100.0, -0.30, 0.30);

        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;
            ramp.Red[i] = ToUShort(EvaluateChannel(x, rGamma, blackLift, whiteCeil, shadowBoost, sCurve));
            ramp.Green[i] = ToUShort(EvaluateChannel(x, gGamma, blackLift, whiteCeil, shadowBoost, sCurve));
            ramp.Blue[i] = ToUShort(EvaluateChannel(x, bGamma, blackLift, whiteCeil, shadowBoost, sCurve));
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

    public static double EvaluateChannel(double x, double gamma, double blackLift, double whiteCeil, double shadowBoost, double sCurve = 0.0)
    {
        // Higher gamma value brightens midtones (standard Windows / NVIDIA convention: out = x^(1/gamma))
        double y = x <= 0.0 ? 0.0 : Math.Pow(x, 1.0 / gamma);

        // FPS Black Equalizer / Shadow boost smoothly lifts lower tones while pinning 0 and 1
        if (Math.Abs(shadowBoost) > 0.0001)
        {
            double inv = 1.0 - y;
            y += shadowBoost * 1.65 * y * inv * inv;
        }

        // Filmic S-Curve micro-contrast: smoothstep blend keeping 0, 0.5, and 1 pinned
        if (Math.Abs(sCurve) > 0.0001)
        {
            double smooth = y * y * (3.0 - 2.0 * y);
            y += sCurve * 1.15 * (smooth - y);
        }

        // Black level lift & White level ceiling
        y = blackLift + y * (whiteCeil - Math.Max(0.0, blackLift));
        return Math.Clamp(y, 0.0, 1.0);
    }

    private static ushort ToUShort(double normalized)
    {
        return (ushort)Math.Clamp((int)Math.Round(normalized * 65535.0), 0, 65535);
    }

    private static unsafe void EnforceWddmSafety(ref GammaRamp ramp)
    {
        fixed (ushort* r = ramp.Red)
            ClampChannel(r);
        fixed (ushort* g = ramp.Green)
            ClampChannel(g);
        fixed (ushort* b = ramp.Blue)
            ClampChannel(b);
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
