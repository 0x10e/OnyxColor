using System.Windows;
using System.Windows.Media;
using OnyxColor.Engine;
using OnyxColor.Models;

namespace OnyxColor.UI.Controls;

/// <summary>
/// Renders split reference color tiles (top: Original, bottom: Calibrated) using exact matrix + LUT math.
/// </summary>
public sealed class ColorSwatchPreview : FrameworkElement
{
    private static readonly (byte R, byte G, byte B)[] ReferenceColors =
    [
        (228, 68, 78),   // Crimson
        (238, 158, 56),  // Amber
        (68, 198, 126),  // Emerald
        (54, 186, 214),  // Cyan
        (78, 124, 238),  // Cobalt
        (166, 98, 232),  // Violet
        (216, 166, 134), // Skin tone
        (140, 140, 148)  // Mid gray
    ];

    private ColorProfile _profile = new();
    private bool _active = true;

    public void UpdatePreview(ColorProfile profile, bool active)
    {
        _profile = profile.Clone();
        _active = active;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 8 || h <= 8) return;

        const double gap = 4;
        int count = ReferenceColors.Length;
        double tileW = (w - gap * (count - 1)) / count;
        double halfH = h / 2.0;

        var matrix = _active ? ColorMatrixBuilder.Build(_profile) : Native.MagColorEffect.Identity();
        var (rLut, gLut, bLut) = _active
            ? GammaRampBuilder.BuildNormalizedCurves(_profile)
            : (Array.Empty<double>(), Array.Empty<double>(), Array.Empty<double>());

        for (int i = 0; i < count; i++)
        {
            var (r, g, b) = ReferenceColors[i];
            double x = i * (tileW + gap);

            // Top half: Original
            var origBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
            origBrush.Freeze();
            dc.DrawRoundedRectangle(origBrush, null, new Rect(x, 0, tileW, halfH - 0.5), 3, 3);

            // Bottom half: Transformed (Matrix -> LUT)
            byte tr = r, tg = g, tb = b;
            if (_active)
            {
                (tr, tg, tb) = ColorMatrixBuilder.TransformRgb(matrix, r, g, b);
                if (rLut.Length == 256)
                {
                    tr = (byte)Math.Clamp((int)Math.Round(rLut[tr] * 255.0), 0, 255);
                    tg = (byte)Math.Clamp((int)Math.Round(gLut[tg] * 255.0), 0, 255);
                    tb = (byte)Math.Clamp((int)Math.Round(bLut[tb] * 255.0), 0, 255);
                }
            }

            var calBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(tr, tg, tb));
            calBrush.Freeze();
            dc.DrawRoundedRectangle(calBrush, null, new Rect(x, halfH + 0.5, tileW, halfH - 0.5), 3, 3);
        }
    }
}
