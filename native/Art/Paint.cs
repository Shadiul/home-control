using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HomeControl.Art;

/// <summary>Small colour helpers for the illustrations.</summary>
public static class Paint
{
    public static readonly Color Off = Color.FromArgb(255, 0, 0, 0);

    public static Color Hex(uint rgb, byte a = 255) => Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);

    /// <summary>From a (t = 0) to b (t = 1).</summary>
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    public static SolidColorBrush Brush(uint rgb, byte a = 255) => new(Hex(rgb, a));
}
