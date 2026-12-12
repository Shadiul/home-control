using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using HomeControl.Music;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HomeControl.Pages;

/// <summary>A card on Home. Each kind of device has its own, made from what the device can do.</summary>
abstract class HomeCard
{
    public DeviceCard Card { get; } = new();

    /// <summary>Raised when the user changes something on the card, so no scene counts as active any more.</summary>
    public event Action? Used;
    protected void Use() => Used?.Invoke();

    public abstract void Update();

    public static HomeCard For(DeviceSession device) => device.Kind switch
    {
        Kinds.Light => new LightCard(device),
        Kinds.Climate => new ClimateCard(device),
        _ => new OtherCard(device),
    };

    // ------------------------------------------------------------ shared pieces

    protected static TextBlock ValueText() => new()
    {
        FontFamily = new FontFamily("Segoe UI Variable Display"), FontSize = 40, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Foreground = Paint.Brush(0xFFFFFF), HorizontalAlignment = HorizontalAlignment.Center, LineHeight = 40,
    };

    protected static TextBlock CaptionText() => new() { FontSize = 12, Foreground = Paint.Brush(0xFFFFFF, 0xB8), HorizontalAlignment = HorizontalAlignment.Center };

    protected static Button RoundButton(string glyph, string label, Action click)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.Resources["SceneRoundButton"],
            Content = new FontIcon { Glyph = glyph, FontSize = 12 },
        };
        AutomationProperties.SetName(b, label);
        ToolTipService.SetToolTip(b, label);
        b.Click += (_, _) => click();
        return b;
    }

    protected static StackPanel DialCentre(TextBlock value, TextBlock caption, Button down, Button up) => new()
    {
        Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            value, caption,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 4, 0, 0),
                             HorizontalAlignment = HorizontalAlignment.Center, Children = { down, up } },
        },
    };

    protected static TextBlock PillText() => new() { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Paint.Brush(0xFFFFFF) };

    /// <summary>A labelled fill slider: icon, name and the value in a pill above it, the two ends named below.</summary>
    protected static StackPanel SliderBlock(FillSlider slider, TextBlock value, string label, string? icon, string low, string high)
    {
        var pill = new Border
        {
            Padding = new Thickness(10, 2, 10, 2), CornerRadius = new CornerRadius(10), Background = Paint.Brush(0xFFFFFF, 0x24),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Child = value,
        };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (icon != null)
        {
            var (box, strokes) = Draw.LineIcon(icon, 16, 1.8);
            Draw.Tint(strokes, Paint.Hex(0xFFFFFF));
            title.Children.Add(box);
        }
        title.Children.Add(new TextBlock { Text = label, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Paint.Brush(0xFFFFFF) });
        var ends = new Grid { IsHitTestVisible = false };
        ends.Children.Add(new TextBlock { Text = low, FontSize = 11, Foreground = Paint.Brush(0xFFFFFF, 0xB8) });
        ends.Children.Add(new TextBlock { Text = high, FontSize = 11, Foreground = Paint.Brush(0xFFFFFF, 0xB8), HorizontalAlignment = HorizontalAlignment.Right });
        AutomationProperties.SetAccessibilityView(ends, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return new StackPanel { Spacing = 6, Children = { new Grid { Children = { title, pill } }, slider, ends } };
    }

    protected static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    protected static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    /// <summary>The on-screen colour of a light.</summary>
    public static Color ColourOf(LightState? st)
    {
        var (r, g, b) = st?.Rgb ?? ((byte)255, (byte)196, (byte)126);
        return Color.FromArgb(255, r, g, b);
    }
}

/// <summary>A card for one device: its name, power switch and "Open" work the same for every kind.</summary>
abstract class DeviceHomeCard : HomeCard
{
    protected DeviceSession Device { get; }

    protected DeviceHomeCard(DeviceSession device)
    {
        Device = device;
        Card.Icon = DeviceLook.Icon(device.Kind);
        Card.PowerToggled += on =>
        {
            if (Device.Shown is not { } st || on == st.On) return; // unknown, or already so
            Use();
            Device.Set(Keys.Power, on);
        };
        Card.OpenClicked += () => App.Instance!.Window.ShowDevice(Device);
    }

    public override void Update()
    {
        Card.Title = Device.Name;
        Card.HasPower = Device.Has(Keys.Power);
        Card.IsOn = Device.Shown?.On == true;
        Card.PowerEnabled = Device.Shown != null;
        Show(Device.Shown);
    }

    protected abstract void Show(DeviceState? state);
}

/// <summary>A light: a glowing bulb, with sliders for brightness (amber) and warmth (warm to cool) when it has them.</summary>
sealed class LightCard : DeviceHomeCard
{
    static MusicSync Sync => App.Instance!.Sync;

    readonly BulbArt bulb = new();
    readonly FillSlider brightSlider = new("Brightness", showText: false, height: 44) { Minimum = 1, Maximum = 100, LargeChange = 10 };
    readonly FillSlider warmSlider = new("Warmth", showText: false, height: 44) { Minimum = 0, Maximum = 100, LargeChange = 10 };
    readonly TextBlock brightValue = PillText(), warmValue = PillText();
    readonly StackPanel bright, warm;

    public LightCard(DeviceSession device) : base(device)
    {
        Card.Art = bulb;
        brightSlider.ValueChanged += v =>
        {
            Use();
            Device.SetBrightness((int)v);
        };
        // Warmth drives the bulb's colour, the card's light, the status, the chip and the house window.
        warmSlider.ValueChanged += v =>
        {
            Use();
            var st = Device.Light;
            Device.Set(LightCommand.White(st == null ? 50 : Math.Max(1, st.IsColour ? st.V : st.Brightness), (int)v));
        };
        bright = SliderBlock(brightSlider, brightValue, "Brightness", DeviceLook.Sun, "Dim", "Bright");
        warm = SliderBlock(warmSlider, warmValue, "Warmth", DeviceLook.Warmth, "Warm", "Cool");
        Card.Body = new StackPanel { MinHeight = 196, Spacing = 12, VerticalAlignment = VerticalAlignment.Center, Children = { bright, warm } };
    }

    protected override void Show(DeviceState? state)
    {
        var st = Device.Light;
        bool known = st != null, on = st?.On == true, music = Sync.Running && Sync.Light == Device;
        bool dims = Device.Has(Keys.Brightness), hasTemp = Device.Has(Keys.WhiteTemp);
        int level = st == null ? 0 : !dims ? 100 : st.IsColour ? st.V : st.Brightness;
        var colour = ColourOf(st);

        Card.Status = Device.StatusKind != "ok" || st == null ? Device.StatusText
            : music ? "Following the music" : dims ? st.Describe() : on ? "On" : "Off";
        bulb.Show(on, colour, level / 100.0);
        bright.Visibility = Show(dims);
        warm.Visibility = Show(hasTemp);

        var p = Palette.For(true);
        var amber = Paint.Hex(0xF2B45A);
        brightSlider.Minimum = Device.Features.Find<RangeFeature>(Keys.Brightness)?.Min ?? 1;
        if (!brightSlider.IsDragging) brightSlider.Value = Math.Max(1, level);
        brightSlider.Text = brightValue.Text = known ? $"{Math.Max(1, level)}%" : "--";
        brightSlider.SetColours(p, Paint.Brush(0xFFFFFF, 0x1A),
            on ? FillSlider.FillOf(amber, 0x55 / 255.0, 0xCC / 255.0) : Paint.Brush(0xFFFFFF, 0x38), Paint.Hex(0xFFFFFF));
        int temp = st?.Temp ?? 0;
        if (!warmSlider.IsDragging) warmSlider.Value = temp;
        warmSlider.Text = warmValue.Text = temp < 35 ? "Warm" : temp < 70 ? "Neutral" : "Cool";
        warmSlider.SetColours(p, Draw.Gradient(new(0, 0), new(1, 0), (0, Paint.Hex(0xE8892A)), (0.4, Paint.Hex(0xFFD9A3)), (0.62, Paint.Hex(0xFFF3E2)), (1, Paint.Hex(0xBBD3FA))),
            null, Paint.Hex(0x1B1B1B));
        brightSlider.IsEnabled = warmSlider.IsEnabled = known && !music;
        // In colour mode warmth isn't in use: it fades back until it's moved (which switches to white).
        if (known && !music) warmSlider.Opacity = st!.IsColour ? 0.6 : 1;

        var chips = new List<string>();
        if (st != null)
        {
            if (st.IsColour) chips.Add(ColorMath.HueName(st.H, st.S));
            else if (hasTemp && st.Mode == "white") chips.Add(st.Temp < 35 ? "Warm white" : st.Temp < 70 ? "Neutral white" : "Cool white");
            if (LightPage.EffectName(Device) is { } effect) chips.Add(effect);
            chips.Add(st.Via == DeviceState.Cloud ? $"{Device.Driver.Name} Cloud" : "Home network");
        }
        Card.SetChips([.. chips]);

        if (on)
        {
            var glow = Paint.WithAlpha(colour, 0.3 + 0.2 * level / 100.0);
            Card.SetScene(Paint.Mix(Paint.Hex(0x2E2B28), colour, 0.08), Paint.Hex(0x1A1918), Paint.Hex(0x121213), glow);
        }
        else Card.SetScene(Paint.Hex(0x3A3B3F), Paint.Hex(0x26272B), Paint.Hex(0x1C1D20), null);
        AutomationProperties.SetName(bulb, !on ? "Light bulb, off" : dims ? $"Light bulb glowing at {level}%" : "Light bulb, on");
    }
}

/// <summary>An air conditioner: the unit with air flowing while it runs, and a ring dial for the temperature.</summary>
sealed class ClimateCard : DeviceHomeCard
{
    readonly AcFrontArt art = new();
    readonly RadialDial dial = new() { Step = 1, LargeStep = 3 };
    readonly TextBlock value = ValueText(), caption = CaptionText();
    readonly Button down, up;

    public ClimateCard(DeviceSession device) : base(device)
    {
        Card.Art = art;
        down = RoundButton("\uE738", "Lower the temperature", () => Nudge(-1));
        up = RoundButton("\uE710", "Raise the temperature", () => Nudge(1));
        dial.Center = DialCentre(value, caption, down, up);
        AutomationProperties.SetName(dial, "Target temperature");
        dial.ValueChanged += v =>
        {
            Use();
            Device.Set(Keys.TargetTemp, (int)v);
        };
        dial.HorizontalAlignment = HorizontalAlignment.Center;
        Card.Body = dial;
    }

    void Nudge(int delta)
    {
        if (Device.Climate?.Target is not { } t) return;
        Use();
        Device.Set(Keys.TargetTemp, t + delta * (int)dial.Step);
    }

    string Option(string key, string value) =>
        Device.Features.Find<ChoiceFeature>(key)?.Options.FirstOrDefault(o => o.Value == value)?.Name ?? Cap(value);

    protected override void Show(DeviceState? state)
    {
        var st = Device.Climate;
        bool known = st != null, on = st?.On == true, heat = st?.Heating == true;
        var range = Device.Features.Find<RangeFeature>(Keys.TargetTemp);
        bool usesTemp = range?.WorksIn(state) == true;
        Card.Status = Device.StatusKind == "ok" && st != null
            ? (st.Room is { } room ? $"Room {room} °C · {st.Doing}" : Cap(st.Doing))
            : Device.StatusText;
        art.Show(on, st?.Target, heat);
        AutomationProperties.SetName(art, $"{Device.Name}{(on ? ", running" : ", off")}");

        dial.Visibility = Show(range != null);
        if (range != null && (dial.Minimum != range.Min || dial.Maximum != range.Max || dial.Step != Math.Max(1, range.Step)))
            (dial.Minimum, dial.Maximum, dial.Step) = (range.Min, range.Max, Math.Max(1, range.Step));
        if (!dial.IsDragging && st?.Target is { } target) dial.Value = target;
        dial.IsEnabled = down.IsEnabled = up.IsEnabled = known && usesTemp;
        dial.ArcBrush = new SolidColorBrush(!on ? Paint.Hex(0xFFFFFF, 0x73) : heat ? Paint.Hex(0xFFB27A) : Paint.Hex(0x7FD6FF));
        value.Text = st?.Target is { } shown ? $"{shown}°" : "--";
        caption.Text = st == null ? "Connecting" : !on ? "Off · set to"
            : !usesTemp ? $"Not used in {Option(Keys.Mode, st.Mode)}"
            : st.Mode switch
            {
                ClimateModes.Cool => "Cooling to", ClimateModes.Heat => "Heating to", "" => "Set to", _ => $"{Option(Keys.Mode, st.Mode)} · set to",
            };

        var chips = new List<string>();
        if (st != null)
        {
            if (st.Mode.Length > 0) chips.Add(Option(Keys.Mode, st.Mode));
            if (state!.Text(Keys.FanSpeed) is { } fan) chips.Add("Fan " + Option(Keys.FanSpeed, fan).ToLowerInvariant());
            foreach (var key in new[] { Keys.Turbo, Keys.Quiet, Keys.Sleep })
                if (state.Bool(key)) chips.Add(Device.Features.Find<ToggleFeature>(key)?.Name ?? Cap(key));
        }
        Card.SetChips([.. chips]);

        if (on && heat)
            Card.SetScene(Paint.Hex(0xC4702E), Paint.Hex(0x8F431D), Paint.Hex(0x4A2012), Paint.Hex(0xFFC896, 0x73), 0.22, 0.9, 0.4);
        else if (on)
            Card.SetScene(Paint.Hex(0x2E74C4), Paint.Hex(0x1D4F8F), Paint.Hex(0x12294A), Paint.Hex(0x96D7FF, 0x73), 0.22, 0.9, 0.4);
        else
            Card.SetScene(Paint.Hex(0x4A4F57), Paint.Hex(0x2C2F35), Paint.Hex(0x1E2024), null);
    }
}

/// <summary>
/// Any other device: what it measures in big numbers, and a slider for the first thing it lets you set.
/// Everything else is on its page.
/// </summary>
sealed class OtherCard : DeviceHomeCard
{
    static readonly Color Teal = Paint.Hex(0x2BB5A8);

    readonly Microsoft.UI.Xaml.Shapes.Path[] icon;
    readonly StackPanel body = new() { MinHeight = 196, Spacing = 18, VerticalAlignment = VerticalAlignment.Center };
    readonly List<Action<DeviceState?>> updates = [];
    IReadOnlyList<Feature>? built;

    public OtherCard(DeviceSession device) : base(device)
    {
        var (box, strokes) = Draw.LineIcon(DeviceLook.Plug, 88, 1.2);
        box.HorizontalAlignment = HorizontalAlignment.Center;
        box.VerticalAlignment = VerticalAlignment.Center;
        icon = strokes;
        Card.Art = box;
        Card.Body = body;
    }

    void Build(IReadOnlyList<Feature> features)
    {
        built = features;
        body.Children.Clear();
        updates.Clear();
        var readings = new AdaptiveGrid { MinItemWidth = 90, MaxColumns = 3, ColumnSpacing = 8, RowSpacing = 12 };
        foreach (var f in features.OfType<SensorFeature>().Take(3))
        {
            var number = ValueText();
            number.FontSize = 30;
            var name = CaptionText();
            name.Text = f.Name;
            readings.Children.Add(new StackPanel { Spacing = 4, Children = { number, name } });
            updates.Add(st => number.Text = st?.Int(f.Key) is { } v ? FeatureText.Value(v, f.Unit) : "--");
        }
        if (readings.Children.Count > 0) body.Children.Add(readings);
        if (features.OfType<RangeFeature>().FirstOrDefault() is { } range)
        {
            var slider = new FillSlider(range.Name, showText: false, height: 44) { Minimum = range.Min, Maximum = range.Max, SmallChange = Math.Max(1, range.Step), LargeChange = Math.Max(1, (range.Max - range.Min) / 10) };
            var value = PillText();
            slider.ValueChanged += v =>
            {
                Use();
                Device.Set(range.Key, (int)v);
            };
            body.Children.Add(SliderBlock(slider, value, range.Name, null, FeatureText.Value(range.Min, range.Unit), FeatureText.Value(range.Max, range.Unit)));
            updates.Add(st =>
            {
                int? v = st?.Int(range.Key);
                if (!slider.IsDragging) slider.Value = v ?? range.Min;
                slider.Text = value.Text = v is { } n ? FeatureText.Value(n, range.Unit) : "--";
                slider.SetColours(Palette.For(true), Paint.Brush(0xFFFFFF, 0x1A),
                    st?.On == true ? FillSlider.FillOf(Teal, 0x55 / 255.0, 0xCC / 255.0) : Paint.Brush(0xFFFFFF, 0x38), Paint.Hex(0xFFFFFF));
                slider.IsEnabled = st != null && range.WorksIn(st);
            });
        }
    }

    protected override void Show(DeviceState? state)
    {
        if (built == null || !built.SequenceEqual(Device.Features)) Build(Device.Features);
        bool hasPower = Device.Has(Keys.Power), on = state?.On == true || (!hasPower && state != null);
        Card.Status = Device.StatusKind != "ok" || state == null ? Device.StatusText : !hasPower ? "Measuring" : on ? "On" : "Off";
        foreach (var u in updates) u(state);

        var chips = new List<string>();
        foreach (var f in Device.Features.Where(f => f.Key != Keys.Power))
        {
            if (chips.Count == 3) break;
            if (f is ToggleFeature && state?.Bool(f.Key) == true) chips.Add(f.Name);
            else if (f is ChoiceFeature c && c.Options.FirstOrDefault(o => o.Value == state?.Text(f.Key)) is { } o) chips.Add($"{f.Name}: {o.Name.ToLowerInvariant()}");
        }
        Card.SetChips([.. chips]);
        Draw.Tint(icon, on ? Paint.Hex(0xFFFFFF) : Paint.Hex(0xFFFFFF, 0x73));
        if (on) Card.SetScene(Paint.Hex(0x1F6F68), Paint.Hex(0x17443F), Paint.Hex(0x0F2422), Paint.Hex(0x7FE5DA, 0x55), 0.22, 0.9, 0.4);
        else Card.SetScene(Paint.Hex(0x3A3B3F), Paint.Hex(0x26272B), Paint.Hex(0x1C1D20), null);
    }
}

/// <summary>Music sync: a speaker, and a play/stop button that breathes while it runs.</summary>
sealed class MusicCard : HomeCard
{
    static MusicSync Sync => App.Instance!.Sync;

    readonly SpeakerArt speaker = new();
    readonly MusicGlow glow = new() { HorizontalAlignment = HorizontalAlignment.Center };

    public MusicCard()
    {
        Card.Title = "Music sync";
        Card.Icon = new FontIcon { Glyph = "\uE8D6", FontSize = 18 };
        Card.HasPower = false;
        Card.Art = speaker;
        Card.Body = glow;
        glow.PlayButton.Click += (_, _) =>
        {
            Use();
            Sync.Toggle();
        };
        Card.OpenClicked += () => App.Instance!.Window.ShowPage("music");
    }

    public void OnFrame(MusicFrame f)
    {
        if (Sync.Running) speaker.Pulse(f.Level, f.Bass);
    }

    public override void Update()
    {
        bool running = Sync.Running || Sync.Kind == "busy";
        Card.Status = running ? Sync.Text : "Stopped";
        speaker.Show(running);
        glow.Show(running);
        AutomationProperties.SetName(speaker, running ? "Speaker playing, with sound waves" : "Speaker, quiet");
        var prefs = App.Instance!.Config.Music;
        var chips = new List<string>
        {
            prefs.Style.Length > 0 ? Cap(prefs.Style) : "Spectrum",
            prefs.Source == MusicPrefs.SystemSource ? "System audio" : "Audio input",
        };
        if (Sync.Lights.Count > 1) chips.Add(Sync.Light!.Name); // with one light there's nothing to tell apart
        Card.SetChips([.. chips]);
        if (running)
            Card.SetScene(Paint.Hex(0x2A2236), Paint.Hex(0x17141E), Paint.Hex(0x0F0E13), Paint.Hex(0x8A5BE0, 0x77), 0.22);
        else
            Card.SetScene(Paint.Hex(0x2E2F33), Paint.Hex(0x222327), Paint.Hex(0x18191C), null);
    }
}
