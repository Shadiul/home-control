using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace HomeControl.Art;

/// <summary>
/// The illustrations in Assets\Art: one set of matte 3D pictures, made with Gemini (see art/README.md). Anything that
/// shows a live value (a light's colour, a temperature, moving air) is drawn over them in code.
/// </summary>
static class Pictures
{
    static Uri At(string file) => new($"ms-appx:///Assets/Art/{file}");

    /// <summary>A cut-out picture. Windows reads it at the size it's shown.</summary>
    public static Image Image(string name, double width, double height) => new()
    {
        Source = new BitmapImage(At(name + ".png")), Width = width, Height = height, Stretch = Stretch.Uniform, IsHitTestVisible = false,
    };

    /// <summary>A picture's shape filled with one colour (its Foreground), to light part of a picture.</summary>
    public static BitmapIcon Shape(string name, double width, double height, Color? colour = null) => new()
    {
        UriSource = At(name + ".png"), ShowAsMonochrome = true, Width = width, Height = height, IsHitTestVisible = false,
        Foreground = new SolidColorBrush(colour ?? Paint.Hex(0xFFFFFF)),
    };

    /// <summary>A scene that fills a card, keeping the given side in view when the card is narrower or lower.</summary>
    public static ImageBrush Scene(string name, AlignmentX x = AlignmentX.Center, AlignmentY y = AlignmentY.Center) => new()
    {
        ImageSource = new BitmapImage(At(name + ".jpg")), Stretch = Stretch.UniformToFill, AlignmentX = x, AlignmentY = y,
    };
}
