using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace HomeControl.Art;

/// <summary>
/// A frosted light bulb that glows in the light's colour: the glass is tinted, white-hot in the middle, and a halo
/// spreads behind it. Brightness sets how strong all three are. Drawn on a 120 × 177 canvas.
/// </summary>
public sealed partial class BigBulb : Canvas
{
    const double PictureWidth = 102.5, PictureHeight = 177, Cx = 60, Cy = 60;

    readonly Ellipse halo = new() { IsHitTestVisible = false };
    readonly BitmapIcon tint, core;

    public BigBulb()
    {
        Width = 120;
        Height = PictureHeight;
        Children.Add(halo);
        double left = (Width - PictureWidth) / 2;
        Children.Add(Draw.At(Pictures.Image("bulb", PictureWidth, PictureHeight), left, 0));
        Children.Add(Draw.At(tint = Pictures.Shape("bulb-glass", PictureWidth, PictureHeight), left, 0));
        Children.Add(Draw.At(core = Pictures.Shape("bulb-core", PictureWidth, PictureHeight), left, 0));
        Show(false, Paint.Hex(0xFFC47E), 0);
    }

    /// <summary>colour: the light's colour; level 0-1: its brightness.</summary>
    public void Show(bool on, Color colour, double level)
    {
        level = Math.Clamp(level, 0, 1);
        if (!on)
        {
            halo.Fill = null;
            tint.Foreground = Paint.Brush(0x20242C); // unlit glass is a little darker than the room
            tint.Opacity = 0.22;
            core.Opacity = 0;
            return;
        }
        double r = 62 + 22 * level;
        halo.Width = halo.Height = r * 2;
        Draw.At(halo, Cx - r, Cy - r);
        halo.Fill = Draw.Radial((0, Paint.WithAlpha(colour, 0.45 + 0.5 * level)), (0.5, Paint.WithAlpha(colour, 0.2 + 0.3 * level)), (1, Paint.WithAlpha(colour, 0)));
        tint.Foreground = new SolidColorBrush(colour);
        tint.Opacity = 0.62 + 0.23 * level;
        core.Opacity = 0.3 + 0.65 * level;
    }
}
