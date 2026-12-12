using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace HomeControl.Pages;

/// <summary>
/// Lights: a tab per light when there are several. A realistic bulb that glows in the light's colour (click it to turn the light on or off) beside a
/// controls card lit by the light's colour: White / Colour tiles, brightness and warmth sliders like the ones on Home, white
/// presets or colour swatches. Then illustrated scene cards, and any other features the light has. What a light
/// can't do isn't shown.
/// </summary>
public sealed partial class LightPage : Page, IDevicePage
{
    // Colour swatches: name and the colour as shown on screen (hue and saturation are sent to the light).
    static readonly (string Name, uint Rgb)[] SwatchColours =
    [
        ("Red", 0xE8453C), ("Orange", 0xF2802E), ("Amber", 0xF5B12E), ("Yellow", 0xF2D33C),
        ("Lime", 0x9BCB4A), ("Green", 0x3DAA67), ("Teal", 0x2BB5A8), ("Sky", 0x3A9EE8),
        ("Blue", 0x3E6FE0), ("Violet", 0x7A5BE0), ("Purple", 0xA85BD8), ("Pink", 0xE05B9E),
    ];

    // White presets: name and warmth (0 warm to 100 cool).
    static readonly (string Name, int Temp)[] Whites = [("Candle", 0), ("Warm", 25), ("Neutral", 50), ("Daylight", 75), ("Cool", 100)];

    /// <summary>The features this page draws itself; the rest go under More options.</summary>
    static readonly string[] Drawn = [Keys.Power, Keys.LightMode, Keys.Brightness, Keys.WhiteTemp, Keys.Colour];

    const string SunIcon = DeviceLook.Sun;
    const string PaletteIcon = "M12 3a9 9 0 1 0 0 18c1.2 0 1.8-.8 1.8-1.7 0-1.2-1-1.6-1-2.6 0-.9.7-1.5 1.7-1.5H17a4 4 0 0 0 4-4C21 6.6 17 3 12 3zM7.5 11.5h.01M9.5 7.5h.01M14.5 7.5h.01";

    sealed class ModeTile
    {
        public required Button Button;
        public required Border Face, Badge, Shadow;
        public required Path[] Icon;
        public required TextBlock Name, Sub;
    }

    sealed class WhiteTile
    {
        public required Button Button;
        public required Border Face;
        public required Ellipse Glow;
        public required TextBlock Name;
        public required int Temp;
    }

    readonly BigBulb bulb = new();
    readonly FillSlider brightness = new("Brightness", showText: false, height: 44) { Minimum = 1, Maximum = 100, LargeChange = 10 };
    readonly FillSlider warmth = new("Warmth, from warm to cool white", showText: false, height: 44) { Minimum = 0, Maximum = 100, LargeChange = 10 };
    readonly Path[] brightnessIcon, warmthIcon;
    readonly ModeTile whiteTile, colourTile;
    readonly List<WhiteTile> whiteTiles = [];
    readonly List<(SwatchTile Tile, string Name, int H, int S)> swatchButtons = [];
    readonly ColorPicker picker = new()
    {
        ColorSpectrumShape = ColorSpectrumShape.Box, IsAlphaEnabled = false, IsColorSliderVisible = false,
        IsColorChannelTextInputVisible = false, IsHexInputVisible = true,
    };
    readonly List<(Button Button, Border Ring, LightScene Scene)> sceneButtons = [];
    SwatchTile? customTile;
    bool syncing;
    int lastH = 30, lastS = 100;

    static DeviceHub Hub => App.Instance!.Devices;
    static MusicSync Music => App.Instance!.Sync;

    /// <summary>The light being shown, or null when there are none.</summary>
    DeviceSession? Device => Tabs.Current;

    public LightPage()
    {
        syncing = true; // controls raise change events while the XAML loads
        InitializeComponent();
        BulbBox.Child = bulb;

        whiteTile = BuildModeTile("White", "Warm to cool whites", SunIcon, 0, White_Click);
        colourTile = BuildModeTile("Colour", "Any colour you like", PaletteIcon, 1, Colour_Click);

        (BrightnessIcon.Content, brightnessIcon) = Draw.LineIcon(SunIcon, 16, 1.8);
        (WarmthIcon.Content, warmthIcon) = Draw.LineIcon(DeviceLook.Warmth, 16, 1.8);
        BrightnessHost.Content = brightness;
        brightness.ValueChanged += _ => Brightness_Changed();
        WarmthHost.Content = warmth;
        warmth.ValueChanged += _ => Temp_Changed();

        foreach (var (name, temp) in Whites) WhiteGrid.Children.Add(BuildWhiteTile(name, temp));
        foreach (var (name, rgb) in SwatchColours) SwatchGrid.Children.Add(SwatchButton(name, rgb));
        SwatchGrid.Children.Add(CustomButton());
        foreach (var scene in LightScenes.All) SceneGrid.Children.Add(SceneButton(scene));
        syncing = false;

        Tabs.Changed += () =>
        {
            (lastH, lastS) = (30, 100);
            Sync();
        };
        Hub.ListChanged += BuildTabs;
        Hub.Changed += Sync;
        Music.Changed += Sync;
        ActualThemeChanged += (_, _) => Sync();
        Loaded += (_, _) => Sync();
        BuildTabs();
    }

    void BuildTabs() => Tabs.Build(Hub.Of(Kinds.Light));

    /// <summary>Shows a specific light (from Home or the tray menu, for example).</summary>
    public void Select(DeviceSession device) => Tabs.Select(device);

    void Send(LightCommand command) => Device?.Set(command);

    public static Color ToColor((byte R, byte G, byte B) c) => Color.FromArgb(255, c.R, c.G, c.B);

    // ------------------------------------------------------------ building

    /// <summary>Preview beside the controls when there's room for both (340 + 420), else stacked.</summary>
    void Split_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool wide = e.NewSize.Width >= 776;
        Split.ColumnDefinitions[1].Width = wide ? new GridLength(1.25, GridUnitType.Star) : new GridLength(0);
        Split.ColumnSpacing = wide ? 16 : 0;
        Grid.SetColumn(ControlsCard, wide ? 1 : 0);
        Grid.SetRow(ControlsCard, wide ? 0 : 1);
    }

    /// <summary>A 60px mode tile: an icon badge, the name and a line under it.</summary>
    ModeTile BuildModeTile(string name, string sub, string icon, int column, RoutedEventHandler click)
    {
        var (box, strokes) = Draw.LineIcon(icon, 18, 1.8);
        var badge = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Child = box };
        var title = new TextBlock { Text = name, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var line = new TextBlock { Text = sub, FontSize = 12, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, line } };
        Grid.SetColumn(texts, 1);
        var face = new Border
        {
            Height = 60, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(14, 0, 14, 0),
            Child = new Grid
            {
                ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center,
                ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
                Children = { badge, texts },
            },
        };
        var shadow = Glow.Shadow(16);
        shadow.Background = Glow.Soft(Paint.Hex(0), 0.18);
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["BareButton"], HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = new Grid { Children = { shadow, face } },
        };
        AutomationProperties.SetName(button, $"{name}: {sub}");
        button.Click += click;
        Grid.SetColumn(button, column);
        ModeTiles.Children.Add(button);
        return new ModeTile { Button = button, Face = face, Badge = badge, Shadow = shadow, Icon = strokes, Name = title, Sub = line };
    }

    static Color WhiteColour(int temp) => Paint.Mix(Paint.Hex(0xFFC47E), Paint.Hex(0xEEF4FF), temp / 100.0);

    UIElement BuildWhiteTile(string name, int temp)
    {
        var c = WhiteColour(temp);
        var glow = new Ellipse { Width = 36, Height = 36, Margin = new Thickness(-8), Fill = Glow.Soft(c, 0.8), Opacity = 0 };
        var label = new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
        var face = new Border
        {
            Height = 56, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new Grid
                    {
                        Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Center,
                        Children = { glow, new Ellipse { Fill = new SolidColorBrush(c), Stroke = Paint.Brush(0, 0x1A), StrokeThickness = 1 } },
                    },
                    label,
                },
            },
        };
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["BareButton"], HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = face,
        };
        AutomationProperties.SetName(button, $"{name} white");
        ToolTipService.SetToolTip(button, $"{name} white");
        button.Click += (_, _) => Send(LightCommand.White(CurrentLevel(), temp));
        whiteTiles.Add(new WhiteTile { Button = button, Face = face, Glow = glow, Name = label, Temp = temp });
        return button;
    }

    UIElement SwatchButton(string name, uint rgb)
    {
        var c = Paint.Hex(rgb);
        var (h, s, _) = ColorMath.RgbToHsv(c.R, c.G, c.B);
        var tile = new SwatchTile(name, c);
        int hue = (int)Math.Round(h) % 360, sat = (int)Math.Round(s * 100);
        tile.Click += (_, _) =>
        {
            lastH = hue;
            lastS = sat;
            Send(LightCommand.Colour(hue, sat, CurrentLevel()));
        };
        swatchButtons.Add((tile, name, hue, sat));
        return tile;
    }

    /// <summary>Custom: the same tile with a rainbow swatch, opening a colour picker.</summary>
    UIElement CustomButton()
    {
        var tile = new SwatchTile("Custom colour", Paint.Hex(0x808080), SwatchTile.RainbowFace());
        var flyout = new Flyout { Content = picker };
        flyout.Opening += PickerFlyout_Opening;
        tile.Flyout = flyout;
        picker.ColorChanged += Picker_ColorChanged;
        customTile = tile;
        return tile;
    }

    UIElement SceneButton(LightScene scene)
    {
        var c2 = scene.Command;
        string detail = c2.Kind == CommandKind.White
            ? $"{WhiteName(c2.Temp)} · {c2.Brightness}%"
            : $"{ColorMath.HueName(c2.H, c2.S)} · {c2.V}%";
        var hover = new Border { Background = Palette.B(Paint.Hex(0xFFFFFF, 0x14)), Opacity = 0 };
        var face = new Grid
        {
            Height = 144, CornerRadius = new CornerRadius(10),
            Children =
            {
                new Border { Background = Pictures.Scene("light-" + scene.Name.ToLowerInvariant(), y: AlignmentY.Top) },
                hover,
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(12, 34, 12, 10),
                    Background = Draw.Vertical((0, Paint.Hex(0x05070B, 0)), (0.5, Paint.Hex(0x05070B, 0xA6)), (1, Paint.Hex(0x05070B, 0xD9))),
                    Children =
                    {
                        new TextBlock { Text = scene.Name, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Palette.B(Paint.Hex(0xFFFFFF)) },
                        new TextBlock { Text = detail, FontSize = 12, Foreground = Palette.B(Paint.Hex(0xFFFFFF, 0xD9)), TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            },
        };
        var ring = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Padding = new Thickness(2), Child = face };
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["BareButton"], CornerRadius = new CornerRadius(12),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = ring,
        };
        AutomationProperties.SetName(button, $"{scene.Name}: {detail}");
        button.PointerEntered += (_, _) => hover.Opacity = 1;
        button.PointerExited += (_, _) => hover.Opacity = 0;
        button.Click += (_, _) => Send(scene.Command);
        sceneButtons.Add((button, ring, scene));
        return button;
    }

    /// <summary>The light's own scene or effect that's running, or null when it's a plain look.</summary>
    public static string? EffectName(DeviceSession device) =>
        device.Features.Find<ChoiceFeature>(Keys.Effect) is { } f && device.Shown?.Text(Keys.Effect) is { } now && now != f.Options[0].Value
            ? f.Options.FirstOrDefault(o => o.Value == now)?.Name : null;

    static string WhiteName(int temp) => temp < 35 ? "Warm white" : temp < 70 ? "Neutral white" : "Cool white";

    // ------------------------------------------------------------ showing the light

    int CurrentLevel() => (int)brightness.Value;

    void Sync()
    {
        if (Device is not { } device) return;
        syncing = true;
        try
        {
            var p = Palette.For(this);
            string name = device.Name;
            string kind = device.StatusKind;
            var st = device.Light;
            PageTitle.Text = Hub.Of(Kinds.Light).Count() > 1 ? "Lights" : "Light";
            StatusDot.Fill = Palette.B(DeviceLook.Status(kind, p));
            StatusText.Text = kind == "ok" && st != null
                ? $"{name} · {(st.Via == DeviceState.Cloud ? device.Driver.Name + " Cloud" : "Home network")}"
                : kind == "error" ? $"{name} · not connected" : device.StatusText;
            ErrorBar.IsOpen = kind == "error";
            ErrorBar.Message = device.StatusText;
            ErrorBar.Visibility = ErrorBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
            SetupBar.IsOpen = kind == "setup";
            SetupBar.Message = device.StatusText;
            SetupBar.Visibility = SetupBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;

            bool known = st != null, on = st?.On == true, colour = st?.IsColour == true;
            bool dims = device.Has(Keys.Brightness), hasColour = device.Has(Keys.Colour), hasTemp = device.Has(Keys.WhiteTemp), hasWhite = device.Features.HasWhite();
            PowerSwitch.IsEnabled = known;
            PowerSwitch.IsOn = on;
            VisualStateManager.GoToState(PowerSwitch, on ? "On" : "Off", false); // after a theme change it can keep showing the old state
            PowerText.Text = !known ? "" : on ? "On" : "Off";
            foreach (var c in new Control[] { whiteTile.Button, colourTile.Button, brightness, warmth, PreviewButton }) c.IsEnabled = known;

            int level = st == null ? 0 : colour ? st.V : st.Brightness;
            var lightColour = st != null ? ToColor(st.Rgb) : Paint.Hex(0xFFC47E);
            bulb.Show(on, lightColour, level / 100.0);
            string shade = st == null ? "" : colour ? ColourName(st) : st.Mode == "scene" ? EffectName(device) ?? "Scene" : WhiteName(st.Temp);
            Headline.Text = st == null ? (kind == "busy" ? "Connecting…" : "Unknown")
                : MusicHere ? "Music sync is running"
                : !on ? "Off" : !dims ? "On" : $"{shade} · {level}%";
            AutomationProperties.SetName(bulb, !on ? "Light bulb, off" : dims ? $"Light bulb glowing {shade.ToLowerInvariant()} at {level}%" : "Light bulb, on");

            // Dim backdrop so the glow reads; when off, a plain neutral surface.
            Stage.Background = Palette.B(on ? (p.Dark ? Paint.Hex(0x1A1A1C) : Paint.Hex(0x2A2A2D)) : (p.Dark ? Paint.Hex(0x323232) : Paint.Hex(0xE9E9E9)));
            StageGlow.Background = on
                ? Draw.Radial(new(0.5, 0.38), 0.7, 0.7, (0, Paint.WithAlpha(lightColour, 0.33)), (0.38, Paint.WithAlpha(lightColour, 0.09)), (0.7, Paint.WithAlpha(lightColour, 0)))
                : null;
            // A soft wash of the light's colour from the top right of the controls; none when off.
            Wash.Background = on
                ? Draw.Radial(new(1, 0), 1.2, 0.9, (0, Paint.WithAlpha(lightColour, 0.25)), (0.4, Paint.WithAlpha(lightColour, 0.078)), (0.7, Paint.WithAlpha(lightColour, 0)))
                : null;

            // Mode tiles
            ShowModeTile(whiteTile, st?.Mode == "white", p);
            ShowModeTile(colourTile, known && colour, p);
            // Only what this light can do: no tiles when there's nothing to choose between.
            ModeTiles.Visibility = Show(hasColour && hasWhite);
            BrightnessPanel.Visibility = Show(dims);
            WhitePanel.Visibility = Show(hasTemp && !colour);
            ColourPanel.Visibility = Show(hasColour && (colour || !hasWhite));
            SwitchOnlyText.Visibility = Show(!dims && !hasColour && !hasTemp);
            if (st != null)
            {
                brightness.Minimum = device.Features.Find<RangeFeature>(Keys.Brightness)?.Min ?? 1;
                if (!brightness.IsDragging) brightness.Value = Math.Max(1, level);
                if (!warmth.IsDragging) warmth.Value = st.Temp;
                if (colour)
                {
                    lastH = st.H;
                    lastS = st.S;
                }
            }
            var well = Palette.B(p.Dark ? Paint.Hex(0x383838) : Paint.Hex(0xEFEFEF));
            BrightnessPill.Background = WarmthPill.Background = ColourPill.Background = well;

            // Brightness fills in amber for white light, as on Home, and in the light's own colour for a colour.
            var fill = colour ? lightColour : Paint.Hex(0xF2B45A);
            brightness.SetColours(p, null, on ? FillSlider.FillOf(fill, p.Dark ? 0.35 : 0.55, p.Dark ? 0.85 : 1) : Palette.B(p.Dark ? Paint.Hex(0xFFFFFF, 0x38) : Paint.Hex(0, 0x24)), p.Text);
            BrightnessText.Text = known ? $"{Math.Max(1, level)}%" : "--";
            brightness.Text = BrightnessText.Text;
            Draw.Tint(brightnessIcon, p.Text2);
            Draw.Tint(warmthIcon, p.Text2);

            // Warmth: the track runs warm to cool.
            warmth.SetColours(p, FillSlider.WarmthTrack, null, p.Text);
            WarmthText.Text = WarmthName(st?.Temp ?? 0);
            warmth.Text = WarmthText.Text;
            foreach (var w in whiteTiles)
            {
                bool picked = known && !colour && st!.Temp == w.Temp;
                w.Face.Background = Palette.B(picked ? p.Card : p.Ctrl);
                w.Face.BorderBrush = Palette.B(picked ? p.Accent : p.CtrlStroke);
                w.Glow.Opacity = picked ? 1 : 0;
                w.Name.Foreground = Palette.B(p.Text);
                w.Button.IsEnabled = known;
                AutomationProperties.SetItemStatus(w.Button, picked ? "Selected" : "");
            }

            // Colour
            foreach (var (tile, _, h, s) in swatchButtons)
            {
                tile.Show(p, colour && Picked(st!, h, s));
                tile.IsEnabled = known;
            }
            customTile?.Show(p, false);
            if (customTile != null) customTile.IsEnabled = known;
            ColourDot.Fill = Palette.B(lightColour);
            ColourNameText.Text = st != null && colour ? ColourName(st) : "";

            // Scenes: the one the light matches gets a ring.
            var offered = LightScenes.For(device.Features);
            ScenePanel.Visibility = Show(offered.Count > 0);
            foreach (var (button, ring, scene) in sceneButtons)
            {
                bool active = scene.Matches(st, device.Features);
                button.Visibility = Show(offered.Contains(scene));
                ring.BorderBrush = Palette.B(active ? p.Accent : Paint.Hex(0, 0));
                AutomationProperties.SetItemStatus(button, active ? "Active" : "");
            }

            More.Show(device, device.Features.Where(f => !Drawn.Contains(f.Key)).ToList(), p);
            MorePanel.Visibility = Show(!More.IsEmpty);
        }
        finally
        {
            syncing = false;
        }
    }

    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Music sync is running on the light being shown.</summary>
    bool MusicHere => Music.Running && Music.Light == Device;

    static bool Picked(LightState st, int h, int s) => Math.Min(Math.Abs(h - st.H), 360 - Math.Abs(h - st.H)) <= 4 && Math.Abs(s - st.S) <= 6;

    /// <summary>The swatch's name when the light matches one, otherwise a general name for the hue.</summary>
    string ColourName(LightState st) =>
        swatchButtons.FirstOrDefault(b => Picked(st, b.H, b.S)).Name ?? ColorMath.HueName(st.H, st.S);

    static string WarmthName(int temp) => temp < 35 ? "Warm" : temp < 70 ? "Neutral" : "Cool";

    static void ShowModeTile(ModeTile t, bool picked, Palette p)
    {
        var fg = picked ? p.OnAccent : p.Text;
        t.Face.Background = Palette.B(picked ? p.Accent : p.Ctrl);
        t.Face.BorderBrush = Palette.B(picked ? p.Accent : p.CtrlStroke);
        t.Badge.Background = Palette.B(picked ? Paint.Hex(0xFFFFFF, 0x33) : (p.Dark ? Paint.Hex(0x383838) : Paint.Hex(0xEFEFEF)));
        t.Shadow.Opacity = picked ? 1 : 0;
        t.Name.Foreground = t.Sub.Foreground = Palette.B(fg);
        Draw.Tint(t.Icon, fg);
        AutomationProperties.SetItemStatus(t.Button, picked ? "Selected" : "");
    }

    // ------------------------------------------------------------ changes

    void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (Device?.Shown != null) Device.TogglePower();
    }

    void Power_Toggled(object sender, RoutedEventArgs e)
    {
        // Only when it differs from the light: the switch can report a change made by Sync a moment later.
        if (!syncing && Device?.Shown is { } st && PowerSwitch.IsOn != st.On) Device.Set(Keys.Power, PowerSwitch.IsOn);
    }

    void White_Click(object sender, RoutedEventArgs e) =>
        Send(LightCommand.White(CurrentLevel(), (int)warmth.Value));

    void Colour_Click(object sender, RoutedEventArgs e) =>
        Send(LightCommand.Colour(lastH, lastS, CurrentLevel()));

    void Brightness_Changed()
    {
        if (!syncing) Device?.SetBrightness(CurrentLevel());
    }

    void Temp_Changed()
    {
        if (!syncing) Send(LightCommand.White(CurrentLevel(), (int)warmth.Value));
    }

    void PickerFlyout_Opening(object? sender, object e)
    {
        syncing = true;
        picker.Color = ToColor(ColorMath.HsvToRgb(lastH, lastS / 100.0, 1));
        syncing = false;
    }

    void Picker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (syncing) return;
        var (h, s, _) = ColorMath.RgbToHsv(args.NewColor.R, args.NewColor.G, args.NewColor.B);
        lastH = (int)Math.Round(h) % 360;
        lastS = (int)Math.Round(s * 100);
        Send(LightCommand.Colour(lastH, lastS, CurrentLevel()));
    }

    void Retry_Click(object sender, RoutedEventArgs e)
    {
        Device?.Reconnect();
    }

    void FinishSetup_Click(object sender, RoutedEventArgs e) => App.Instance!.Window.AddDevice(Device);
}
