using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HomeControl.Art;

public sealed partial class HouseArt : UserControl
{
    public HouseArt() => InitializeComponent();

    public void Show(bool night, bool lightOn, Color lightColour, double level, bool acOn)
    {
        Moon.Visibility = Stars.Visibility = night ? Visibility.Visible : Visibility.Collapsed;
        Sun.Visibility = night ? Visibility.Collapsed : Visibility.Visible;
        Dusk.Visibility = night ? Visibility.Visible : Visibility.Collapsed;
        Panes.Visibility = lightOn ? Visibility.Visible : Visibility.Collapsed;
        Panes.Foreground = new SolidColorBrush(Paint.Mix(lightColour, Paint.Hex(0xFFFFFF), 0.25));
        Panes.Opacity = 0.6 + 0.4 * level;
        Glow.Fill = lightOn ? Draw.Radial((0, Paint.WithAlpha(lightColour, 0.2 + 0.4 * level)), (0.45, Paint.WithAlpha(lightColour, 0.08 + 0.17 * level)), (1, Paint.WithAlpha(lightColour, 0))) : null;
        AcAir.Visibility = acOn ? Visibility.Visible : Visibility.Collapsed;
    }
}
