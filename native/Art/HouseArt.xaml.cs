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
        Dusk.Visibility = Panes.Visibility = night ? Visibility.Visible : Visibility.Collapsed;
        Dusk.Opacity = lightOn ? 0.42 - 0.17 * level : 0.55; // a lit lamp brightens the whole room a little
        Lamp.Visibility = Glow.Visibility = lightOn ? Visibility.Visible : Visibility.Collapsed;
        Lamp.Foreground = new SolidColorBrush(Paint.Mix(lightColour, Paint.Hex(0xFFFFFF), 0.35));
        Lamp.Opacity = 0.7 + 0.3 * level;
        Glow.Foreground = new SolidColorBrush(lightColour);
        Glow.Opacity = (night ? 0.35 : 0.25) + 0.35 * level;
        AcAir.Visibility = acOn ? Visibility.Visible : Visibility.Collapsed;
    }
}
