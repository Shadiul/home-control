using CommunityToolkit.WinUI.Controls;
using HomeControl.Art;
using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace HomeControl.Controls;

/// <summary>Icon and wording for the features the app knows. Others show their own name and description.</summary>
public static class FeatureText
{
    /// <param name="Glyph">A Segoe Fluent Icons character.</param>
    /// <param name="Info">The longer explanation behind the ⓘ, or "" for none.</param>
    public sealed record Entry(string Glyph, string Description, string Info = "");

    static readonly Dictionary<string, Entry> Known = new()
    {
        [Keys.Turbo] = new("\uE945", "Full power for a while",
            "Runs the fan and compressor at full power for a while, so the room reaches your temperature faster. It switches Quiet off."),
        [Keys.Quiet] = new("\uE74F", "Lower fan noise",
            "Slows the fan to make the unit quieter, for bedrooms or calls. The room cools or heats more slowly. It switches Turbo off."),
        [Keys.Sleep] = new("\uE708", "Eases the temperature overnight",
            "For the night. In Cool it lets the temperature rise a little over the first hours, and in Heat it lets it drop a little, so you stay comfortable and use less power."),
        [Keys.Display] = new("\uE7F4", "The numbers on the device",
            "Turns the display on the device on or off, for example in a dark bedroom. It keeps working either way."),
        [Keys.Health] = new("\uE8BE", "Ionizer, on units that have one",
            "Turns on the built-in ionizer to help freshen the air. Only some units have one; on others this does nothing."),
        [Keys.XFan] = new("\uEDA8", "Dries the coil after turning off",
            "After you turn the unit off in Cool or Dry, the fan keeps running briefly to dry the inside, which helps prevent mould and musty smells."),
        [Keys.Power] = new("\uE7E8", ""),
        [Keys.Mode] = new("\uE713", ""),
        [Keys.FanSpeed] = new("\uEC4A", "How fast the fan runs"),
        [Keys.TargetTemp] = new("\uE9CA", "The temperature to reach"),
        [Keys.RoomTemp] = new("\uE9CA", "Measured by the device"),
        [Keys.Brightness] = new("\uE706", ""),
        [Keys.Colour] = new("\uE790", ""),
        [Keys.Effect] = new("\uE945", "The light's own moving patterns"),
        [Keys.EffectSpeed] = new("\uEC4A", "How fast the pattern moves"),
    };

    public static Entry For(Feature f)
    {
        var e = Known.GetValueOrDefault(f.Key) ?? new(f switch
        {
            ToggleFeature => "\uE7E8",
            ChoiceFeature => "\uE8FD",
            ColourFeature => "\uE790",
            SensorFeature => "\uE9D9",
            _ => "\uE9E9",
        }, "");
        return f.Description.Length > 0 ? e with { Description = f.Description, Info = "" } : e;
    }

    /// <summary>A value with its unit: "24 °C", "60%".</summary>
    public static string Value(int value, string unit) => unit.Length == 0 ? value.ToString() : unit == "%" ? $"{value}%" : $"{value} {unit}";
}

/// <summary>
/// The controls for any device's features, as Windows Settings cards: a switch, slider, list, colour button or
/// reading per feature, two columns when there's room. Pages use it for whatever they have no picture for.
/// </summary>
public sealed partial class FeatureCards : UserControl
{
    sealed record Row(Feature Feature, SettingsCard Card, TextBlock Name, TextBlock Description, FontIcon Icon, Action<DeviceState?, bool> Show);

    readonly AdaptiveGrid grid = new() { MinItemWidth = 420, MaxColumns = 2, ColumnSpacing = 4, RowSpacing = 4 };
    readonly List<Row> rows = [];
    DeviceSession? device;
    IReadOnlyList<Feature> features = [];
    bool syncing;

    public FeatureCards() => Content = grid;

    public bool IsEmpty => rows.Count == 0;

    /// <summary>Shows these features of a device with its current state.</summary>
    public void Show(DeviceSession session, IReadOnlyList<Feature> wanted, Palette p)
    {
        if (device != session || !features.SequenceEqual(wanted))
        {
            device = session;
            features = wanted;
            rows.Clear();
            grid.Children.Clear();
            foreach (var f in wanted)
            {
                var row = Build(session, f);
                rows.Add(row);
                grid.Children.Add(row.Card);
            }
        }
        var st = session.Shown;
        syncing = true;
        foreach (var r in rows)
        {
            bool works = r.Feature.WorksIn(st), enabled = st != null && works;
            r.Show(st, enabled);
            string text = FeatureText.For(r.Feature).Description, only = session.Features.ModeNames(r.Feature);
            r.Description.Text = only.Length == 0 ? text : !works ? "Only in " + only : text.Length > 0 ? $"{text}. {only} only" : $"{only} only";
            r.Description.Visibility = r.Description.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            r.Name.Foreground = r.Icon.Foreground = Palette.B(enabled || r.Feature is SensorFeature ? p.Text : p.Text3);
            r.Description.Foreground = Palette.B(p.Text2);
        }
        syncing = false;
    }

    Row Build(DeviceSession session, Feature f)
    {
        var info = FeatureText.For(f);
        var icon = new FontIcon { Glyph = info.Glyph, FontSize = 20 };
        var name = new TextBlock { Text = f.Name, FontSize = 14 };
        var description = new TextBlock { FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
        var (control, show) = f switch
        {
            ToggleFeature => Toggle(session, f),
            RangeFeature r => Range(session, r),
            ChoiceFeature c => Choice(session, c),
            ColourFeature => Colour(session, f),
            _ => Reading(f),
        };
        AutomationProperties.SetName(control, f.Name);
        if (info.Info.Length > 0) AutomationProperties.SetHelpText(control, info.Info);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (info.Info.Length > 0) content.Children.Add(InfoButton(f.Name, info.Info));
        content.Children.Add(control);
        var card = new SettingsCard { Header = name, Description = description, HeaderIcon = icon, MinHeight = 68, Content = content, VerticalAlignment = VerticalAlignment.Stretch };
        return new Row(f, card, name, description, icon, show);
    }

    /// <summary>ⓘ: the tooltip shows on hover or keyboard focus; a click or tap opens the same text.</summary>
    static Button InfoButton(string name, string info)
    {
        StackPanel Tip() => new()
        {
            MaxWidth = 300, Spacing = 4,
            Children =
            {
                new TextBlock { Text = name, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                new TextBlock { Text = info, FontSize = 12, TextWrapping = TextWrapping.Wrap, LineHeight = 16 },
            },
        };
        var b = new Button
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(4), Padding = new Thickness(0), Background = Palette.B(Paint.Hex(0, 0)),
            BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, Content = new FontIcon { Glyph = "\uE946", FontSize = 16 },
        };
        AutomationProperties.SetName(b, "About " + name);
        AutomationProperties.SetHelpText(b, info);
        ToolTipService.SetToolTip(b, new ToolTip { Content = Tip() });
        b.Flyout = new Flyout { Content = Tip() };
        return b;
    }

    (FrameworkElement, Action<DeviceState?, bool>) Toggle(DeviceSession session, Feature f)
    {
        var toggle = new ToggleSwitch { OnContent = "On", OffContent = "Off", MinWidth = 0 };
        toggle.Toggled += (_, _) =>
        {
            // Only when it differs from the device: Show sets the switch too.
            if (!syncing && session.Shown is { } st && toggle.IsOn != st.Bool(f.Key)) session.Set(f.Key, toggle.IsOn);
        };
        return (toggle, (st, enabled) =>
        {
            toggle.IsEnabled = enabled;
            toggle.IsOn = enabled && st!.Bool(f.Key);
            // After a theme change or switching devices the switch can keep drawing its old state: snap it to the right one.
            VisualStateManager.GoToState(toggle, toggle.IsOn ? "Off" : "On", false);
            VisualStateManager.GoToState(toggle, toggle.IsOn ? "On" : "Off", false);
        });
    }

    (FrameworkElement, Action<DeviceState?, bool>) Range(DeviceSession session, RangeFeature f)
    {
        var value = new TextBlock { FontSize = 14, MinWidth = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new FillSlider(f.Name, showText: false, height: 44)
        {
            Minimum = f.Min, Maximum = f.Max, SmallChange = Math.Max(1, f.Step), LargeChange = Math.Max(f.Step, (f.Max - f.Min) / 10),
            Width = 180, VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += v => session.Set(f.Key, (int)v);
        return (new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { value, slider } }, (st, enabled) =>
        {
            var p = Palette.For(this);
            int? v = st?.Int(f.Key);
            if (v != null && !slider.IsDragging) slider.Value = v.Value;
            slider.SetColours(p, null, FillSlider.FillOf(p.Accent, 0.55, 0.9), p.Text);
            slider.IsEnabled = enabled;
            slider.Text = value.Text = v is { } n ? FeatureText.Value(n, f.Unit) : "--";
        });
    }

    (FrameworkElement, Action<DeviceState?, bool>) Choice(DeviceSession session, ChoiceFeature f)
    {
        var box = new ComboBox { MinWidth = 180 };
        foreach (var o in f.Options) box.Items.Add(new ComboBoxItem { Content = o.Name, Tag = o.Value });
        box.SelectionChanged += (_, _) =>
        {
            if (!syncing && box.SelectedItem is ComboBoxItem { Tag: string v } && session.Shown?.Text(f.Key) != v) session.Set(f.Key, v);
        };
        return (box, (st, enabled) =>
        {
            string? v = st?.Text(f.Key);
            box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == v);
            box.IsEnabled = enabled;
        });
    }

    (FrameworkElement, Action<DeviceState?, bool>) Colour(DeviceSession session, Feature f)
    {
        var dot = new Ellipse { Width = 20, Height = 20, Stroke = Paint.Brush(0, 0x1A), StrokeThickness = 1 };
        var text = new TextBlock { FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        var picker = new ColorPicker
        {
            ColorSpectrumShape = ColorSpectrumShape.Box, IsAlphaEnabled = false, IsColorSliderVisible = false,
            IsColorChannelTextInputVisible = false, IsHexInputVisible = true,
        };
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dot, text } },
            Flyout = new Flyout { Content = picker },
        };
        picker.ColorChanged += (_, e) =>
        {
            if (syncing) return;
            var (h, s, _) = ColorMath.RgbToHsv(e.NewColor.R, e.NewColor.G, e.NewColor.B);
            session.Set(f.Key, new HueSat((int)Math.Round(h) % 360, (int)Math.Round(s * 100)));
        };
        return (button, (st, enabled) =>
        {
            button.IsEnabled = enabled;
            if (st?.Colour(f.Key) is not { } c) return;
            var (r, g, b) = ColorMath.HsvToRgb(c.H, c.S / 100.0, 1);
            var colour = Color.FromArgb(255, r, g, b);
            dot.Fill = Palette.B(colour);
            text.Text = ColorMath.HueName(c.H, c.S);
            if (!button.Flyout.IsOpen) picker.Color = colour;
        });
    }

    static (FrameworkElement, Action<DeviceState?, bool>) Reading(Feature f)
    {
        var text = new TextBlock { FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        return (text, (st, _) =>
        {
            text.Text = st?.Int(f.Key) is { } v ? FeatureText.Value(v, (f as SensorFeature)?.Unit ?? "") : "--";
            AutomationProperties.SetName(text, $"{f.Name} {text.Text}"); // so a screen reader says the value too
        });
    }
}
