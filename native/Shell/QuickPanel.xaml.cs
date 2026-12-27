using System.Runtime.InteropServices;
using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using HomeControl.Music;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace HomeControl.Shell;

/// <summary>
/// The quick panel: click the notification-area icon to open it just above the taskbar. One tab per device
/// and one for music sync, with a picture of the device lit by its state and a big power
/// button, then its controls on a soft wash of its colour: fill sliders and tiles for what it can do. It hides when you
/// click anywhere else.
/// </summary>
public sealed partial class QuickPanel : Window
{
    const double PanelWidth = 380, PanelHeight = 680;
    const string NoteIcon = "M9 18V5.5l11-2V16M6.5 20.5a2.5 2.5 0 1 1 0-5 2.5 2.5 0 0 1 0 5zM17.5 18.5a2.5 2.5 0 1 1 0-5 2.5 2.5 0 0 1 0 5z";
    const string MicIcon = "M12 3a3 3 0 0 0-3 3v6a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3zM5.5 11a6.5 6.5 0 0 0 13 0M12 17.5V21";

    static readonly Color Violet = Paint.Hex(0x8A5BE0), Ice = Paint.Hex(0x3A9EE8), Grey = Paint.Hex(0x8A8A8A), Teal = Paint.Hex(0x1E9A8F);

    // Colours for the light and for music sync's Pulse style: name and the colour shown.
    static readonly (string Name, uint Rgb)[] Hues =
        [("Red", 0xE8453C), ("Orange", 0xF2802E), ("Yellow", 0xF2D33C), ("Green", 0x3DAA67), ("Teal", 0x2BB5A8), ("Blue", 0x3E6FE0), ("Purple", 0xA85BD8), ("Pink", 0xE05B9E)];

    // Music sync's Pulse hues, in the same order (the values the Music sync page uses).
    static readonly int[] PulseHues = [0, 25, 50, 130, 190, 230, 280, 320];

    static readonly Dictionary<string, string> SceneIcons = new()
    {
        ["Bright"] = DeviceLook.Sun,
        ["Reading"] = "M4 5.5C6.5 4 9.5 4 12 6c2.5-2 5.5-2 8-.5V19c-2.5-1.5-5.5-1.5-8 .5-2.5-2-5.5-2-8-.5zM12 6v13.5",
        ["Relax"] = "M5 9h11v5a5 5 0 0 1-5 5h-1a5 5 0 0 1-5-5zM16 10h1.5a2.5 2.5 0 0 1 0 5H16M8.5 3.5c0 1.5 1 1.5 1 3M12.5 3.5c0 1.5 1 1.5 1 3",
        ["Night"] = "M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5z",
        ["Movie"] = "M4 5h16v14H4zM8 5v14M16 5v14M4 9.5h4M4 14.5h4M16 9.5h4M16 14.5h4",
        ["Party"] = "M12 3l1.8 4.7L18.5 9l-4.7 1.8L12 15.5l-1.8-4.7L5.5 9l4.7-1.3z",
    };

    // Air conditioner options: name, what it does, feature, icon, colour. The louvres count as on while they swing.
    static readonly (string Name, string Says, string Key, string Icon, uint Colour)[] Options =
    [
        ("Turbo", "Turbo: full power to reach the target fast", Keys.Turbo, "M13 2 4 14h7l-1 8 9-12h-7z", 0xD9480F),
        ("Quiet", "Quiet: lower fan noise", Keys.Quiet, "M4 9h4l5-4v14l-5-4H4zM17 9.5l4 5M21 9.5l-4 5", 0x4C5BD4),
        ("Sleep", "Sleep: eases the temperature overnight", Keys.Sleep, "M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5z", 0x7048C2),
        ("Swing ↕", "Swing up and down", Keys.SwingVertical, "M12 3v18M8 7l4-4 4 4M8 17l4 4 4-4", 0x2F7FD8),
        ("Swing ↔", "Swing left and right", Keys.SwingHorizontal, "M3 12h18M7 8l-4 4 4 4M17 8l4 4-4 4", 0x2F7FD8),
        ("Display", "Display light on the unit", Keys.Display, "M4 6h16v10H4zM9 20h6M12 16v4", 0x0B8578),
    ];

    static readonly (string Key, string Name, string Icon)[] Styles =
    [
        ("pulse", "Pulse", "M3 12h3l2-5 4 10 2-5h7"),
        ("spectrum", "Spectrum", "M5 20V12M10 20V6M15 20V10M20 20V4"),
        ("beat", "Beat", "M13 2 4 14h7l-1 8 9-12h-7z"),
        ("party", "Party", "M12 3l1.8 4.7L18.5 9l-4.7 1.8L12 15.5l-1.8-4.7L5.5 9l4.7-1.3z"),
    ];

    sealed class Tab
    {
        public required Button Button;
        public required Grid Face;
        public required Ellipse Dot;
        public required Border Bar;
        public required TextBlock Name;
        public required Path[] Icon;
        public DeviceSession? Device; // null: music sync
    }

    readonly IntPtr hwnd;
    readonly List<Tab> tabs = [];
    readonly List<Action<Palette>> updaters = []; // each control of the shown tab, brought up to date
    readonly List<TextBlock> titles = [];
    readonly BigBulb bulb = new();
    readonly AcFrontArt acArt = new();
    readonly SpeakerCone speaker = new();
    readonly Viewbox bulbFrame, acFrame, speakerFrame;
    readonly DispatcherQueueTimer saveTimer;
    readonly Dictionary<string, string> lastFan = []; // per unit, the speed to go back to when Auto is turned off
    Tab? current;
    IReadOnlyList<Feature> builtFor = []; // what the shown tab's controls were made for
    bool syncing;
    long hiddenAt;

    static App Host => App.Instance!;
    static DeviceHub Hub => Host.Devices;
    static MusicSync Sync => Host.Sync;
    static MusicPrefs Prefs => Host.Config.Music;

    public QuickPanel()
    {
        InitializeComponent();
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        bulbFrame = new Viewbox { Height = 105, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 11, 0, 0), Child = bulb };
        acFrame = new Viewbox { Height = 120, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0), Child = acArt };
        speakerFrame = new Viewbox { Height = 150, VerticalAlignment = VerticalAlignment.Top, Child = speaker };
        AppWindow.Title = AppInfo.Name;
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico"));
        AppWindow.IsShownInSwitchers = false;
        WinIntegration.SetInvisible(hwnd, true);
        WinIntegration.TurnOffTransitions(hwnd); // it has its own, shorter one
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(true, false); // Windows 11 gives it rounded corners and a shadow, like its own flyouts
            p.IsResizable = p.IsMaximizable = p.IsMinimizable = false;
            p.IsAlwaysOnTop = true;
        }
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && open) HidePanel();
        };
        AppWindow.Closing += (_, e) =>
        {
            e.Cancel = true; // keep it for next time
            HidePanel();
        };
        saveTimer = Host.UI.CreateTimer();
        saveTimer.Interval = TimeSpan.FromMilliseconds(600);
        saveTimer.IsRepeating = false;
        saveTimer.Tick += (_, _) => SaveMusicPrefs();

        Hub.Changed += Refresh;
        Hub.ListChanged += BuildTabs;
        Sync.Changed += Refresh;
        Root.ActualThemeChanged += (_, _) => Refresh();
        DeviceTabs.Sideways(TabScroll);
        BuildTabs();
    }

    // ------------------------------------------------------------ showing and hiding

    // The window is made and drawn ahead, and kept invisible until it's opened: Windows would show it empty at first,
    // and a second click can still turn the first into a double-click, which opens the app instead.

    bool open;
    int turn; // counts openings and closings, so an opening can tell it was overtaken

    /// <summary>The notification-area icon was clicked. True when that closed the panel, false when it wasn't open.</summary>
    public bool CloseByClick()
    {
        if (open)
        {
            HidePanel();
            return true;
        }
        // The click that took the focus away has already closed it: don't open it straight back up.
        return Environment.TickCount64 - hiddenAt < 350;
    }

    /// <summary>Draws the panel once without showing it, so it opens quickly the first time too.</summary>
    public async void Prepare()
    {
        int mine = ++turn;
        await DrawAsync();
        if (mine == turn) AppWindow.Hide();
    }

    /// <summary>Shows the panel when it's drawn, and no sooner than after <paramref name="wait"/> ms.</summary>
    public async void Open(int wait)
    {
        int mine = ++turn;
        await Task.WhenAll(DrawAsync(), Task.Delay(wait));
        if (mine != turn) return;
        open = true;
        SlideIn();
        WinIntegration.SetInvisible(hwnd, false);
        Activate();
        WinIntegration.SetForegroundWindow(hwnd);
    }

    async Task DrawAsync()
    {
        ApplyTheme(Host.Config.Theme);
        Place();
        AppWindow.Show(false); // still invisible, and it doesn't take the focus
        if (current is { Device: null }) ShowTab(); // lists the sound sources again
        else Refresh();
        await Task.WhenAny(MainWindow.DrawnAsync(), Task.Delay(250));
    }

    /// <summary>A short rise into place, unless animations are turned off in Windows.</summary>
    void SlideIn()
    {
        if (!new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) return;
        ElementCompositionPreview.SetIsTranslationEnabled(Root, true);
        var visual = ElementCompositionPreview.GetElementVisual(Root);
        var rise = visual.Compositor.CreateScalarKeyFrameAnimation();
        rise.InsertKeyFrame(0, 10);
        rise.InsertKeyFrame(1, 0, visual.Compositor.CreateCubicBezierEasingFunction(new(0, 0), new(0, 1)));
        rise.Duration = TimeSpan.FromMilliseconds(90);
        visual.StartAnimation("Translation.Y", rise);
    }

    public void HidePanel()
    {
        turn++;
        if (open) hiddenAt = Environment.TickCount64;
        open = false;
        WinIntegration.SetInvisible(hwnd, true);
        AppWindow.Hide();
        speaker.Show(false); // no animation while hidden
    }
    void ApplyTheme(string theme) => Root.RequestedTheme = theme switch
    {
        "light" => ElementTheme.Light,
        "dark" => ElementTheme.Dark,
        _ => ElementTheme.Default,
    };

    /// <summary>Bottom right of the screen the pointer is on, just above the taskbar.</summary>
    void Place()
    {
        GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Primary).WorkArea;
        double scale = WinIntegration.GetDpiForWindow(hwnd) / 96.0;
        int margin = (int)(12 * scale);
        int w = (int)(PanelWidth * scale), h = Math.Min((int)(PanelHeight * scale), area.Height - 2 * margin);
        AppWindow.MoveAndResize(new RectInt32(area.X + area.Width - w - margin, area.Y + area.Height - h - margin, w, h));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out POINT point);

    // ------------------------------------------------------------ tabs

    void BuildTabs()
    {
        var keep = current;
        tabs.Clear();
        Tabs.Children.Clear();
        Tabs.ColumnDefinitions.Clear();
        foreach (var d in Hub.Sessions) AddTab(TabName(d), DeviceLook.LineIcon(d.Kind), d);
        if (Sync.Light != null) AddTab("Music", NoteIcon, null);
        Tabs.MinWidth = tabs.Count * 72; // they share the width, and scroll once they'd get too narrow
        current = tabs.FirstOrDefault(t => keep != null && t.Device == keep.Device) ?? tabs.FirstOrDefault();
        bool any = current != null;
        TabScroll.Visibility = Body.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        EmptyPanel.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        if (any) ShowTab();
        else Refresh();
    }

    /// <summary>A short tab name: "Light" for the only light, "AC 1", "AC 2" for units without a name.</summary>
    static string TabName(DeviceSession d)
    {
        var same = Hub.Of(d.Kind).ToList();
        if (d.Kind == Kinds.Light && same.Count == 1) return "Light";
        if (!string.IsNullOrWhiteSpace(d.Record.Name)) return d.Record.Name.Trim();
        string what = d.Kind switch { Kinds.Light => "Light", Kinds.Climate => "AC", _ => "Device" };
        return $"{what} {same.IndexOf(d) + 1}";
    }

    void AddTab(string name, string icon, DeviceSession? device)
    {
        var (box, strokes) = Draw.LineIcon(icon, 20);
        var dot = new Ellipse { Width = 8, Height = 8, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -2, -5, 0) };
        var label = new TextBlock { Text = name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 84 };
        var bar = new Border { Width = 18, Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom };
        var face = new Grid
        {
            Height = 56, CornerRadius = new CornerRadius(10), Padding = new Thickness(4, 6, 4, 0),
            Children =
            {
                new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Children = { new Grid { HorizontalAlignment = HorizontalAlignment.Center, Children = { box, dot } }, label } },
                bar,
            },
        };
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["BareButton"], CornerRadius = new CornerRadius(10),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = face,
        };
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, device?.Name ?? "Music sync");
        var tab = new Tab { Button = button, Face = face, Dot = dot, Bar = bar, Name = label, Icon = strokes, Device = device };
        button.Click += (_, _) =>
        {
            current = tab;
            ShowTab();
        };
        Grid.SetColumn(button, tabs.Count);
        Tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Tabs.Children.Add(button);
        tabs.Add(tab);
    }

    /// <summary>Builds the controls for the selected tab.</summary>
    void ShowTab()
    {
        if (current == null) return;
        updaters.Clear();
        titles.Clear();
        Controls.Children.Clear();
        builtFor = current.Device?.Features ?? [];
        TempRow.Visibility = current.Device is { Kind: Kinds.Climate } ac && ac.Has(Keys.TargetTemp) ? Visibility.Visible : Visibility.Collapsed;
        switch (current.Device)
        {
            case null: BuildMusic(); break;
            case { Kind: Kinds.Light } light: BuildLight(light); break;
            case { Kind: Kinds.Climate } unit: BuildAc(unit); break;
            case { } other: BuildOther(other); break;
        }
        Refresh();
        current.Button.StartBringIntoView();
    }

    // ------------------------------------------------------------ building blocks

    /// <summary>A titled group of tiles in a grid of equal columns.</summary>
    void AddGroup(string title, int columns, IReadOnlyList<FrameworkElement> items, Func<string>? liveTitle = null)
    {
        var heading = new TextBlock { Text = title, FontSize = 12, LineHeight = 16 };
        titles.Add(heading);
        if (liveTitle != null) updaters.Add(_ => heading.Text = liveTitle());
        var grid = new AdaptiveGrid { MinItemWidth = 1, MaxColumns = columns, ColumnSpacing = 6, RowSpacing = 6 };
        AutomationProperties.SetName(grid, title);
        foreach (var item in items) grid.Children.Add(item);
        Controls.Children.Add(new StackPanel { Spacing = 6, Children = { heading, grid } });
    }

    static Color TraySurface(Palette p) => p.Dark ? Paint.Hex(0x323232) : Paint.Hex(0xFFFFFF);

    static (int Hue, int Sat) HueSat(uint rgb)
    {
        var c = Paint.Hex(rgb);
        var (h, s, _) = ColorMath.RgbToHsv(c.R, c.G, c.B);
        return ((int)Math.Round(h) % 360, (int)Math.Round(s * 100));
    }

    static bool NearHue(int a, int b, int within) => Math.Min(Math.Abs(a - b), 360 - Math.Abs(a - b)) <= within;

    // ------------------------------------------------------------ the light

    static int LightLevel(LightState? st) => st == null ? 50 : st.IsColour ? st.V : st.Brightness;

    static string WarmthName(int temp) => temp < 35 ? "Warm" : temp < 70 ? "Neutral" : "Cool";

    static Color LightColour(LightState? st) =>
        st != null ? Color.FromArgb(255, st.Rgb.R, st.Rgb.G, st.Rgb.B) : Paint.Hex(0xFFC47E);

    void BuildLight(DeviceSession light)
    {
        ArtHost.Content = bulbFrame;
        if (light.Has(Keys.Brightness)) BuildBrightness(light);
        if (light.Has(Keys.WhiteTemp)) BuildWarmth(light);
        if (light.Has(Keys.Colour)) BuildColours(light);
        var scenes = LightScenes.For(light.Features);
        if (scenes.Count > 0) BuildScenes(light, scenes);
    }

    void BuildBrightness(DeviceSession light)
    {
        var bright = new FillSlider("Brightness", DeviceLook.Sun) { Minimum = light.Features.Find<RangeFeature>(Keys.Brightness)?.Min ?? 1, Maximum = 100, LargeChange = 10 };
        bright.ValueChanged += v => light.SetBrightness((int)v);
        Controls.Children.Add(bright);
        updaters.Add(p =>
        {
            var st = light.Light;
            bool on = st?.On == true;
            int level = Math.Max(1, LightLevel(st));
            var col = !on ? Grey : st!.IsColour ? LightColour(st) : Paint.Hex(0xE8A33C);
            if (!bright.IsDragging) bright.Value = level;
            bright.Text = st != null ? $"{level}%" : "";
            bright.SetColours(p, null, FillSlider.FillOf(col), p.Text);
            bright.IsEnabled = st != null;
        });

    }

    /// <summary>Warmth: the track itself runs warm to cool, with just the grip. Moving it switches the light to white.</summary>
    void BuildWarmth(DeviceSession light)
    {
        var warmth = new FillSlider("Warmth", DeviceLook.Warmth) { Minimum = 0, Maximum = 100, LargeChange = 10 };
        var warmTrack = Draw.Gradient(new(0, 0), new(1, 0), (0, Paint.Hex(0xF2A541)), (0.45, Paint.Hex(0xFFE2B8)), (0.65, Paint.Hex(0xFFF8EE)), (1, Paint.Hex(0xC9DDFB)));
        warmth.ValueChanged += v => light.Set(LightCommand.White(Math.Max(1, LightLevel(light.Light)), (int)v));
        Controls.Children.Add(warmth);
        updaters.Add(p =>
        {
            var st = light.Light;
            int temp = st?.Temp ?? 0;
            if (!warmth.IsDragging) warmth.Value = temp;
            warmth.Text = WarmthName(temp);
            warmth.SetColours(p, warmTrack, null, Paint.Hex(0x1B1B1B));
            warmth.IsEnabled = st != null;
            if (st != null) warmth.Opacity = st.IsColour ? 0.6 : 1;
        });
    }

    void BuildColours(DeviceSession light)
    {
        var swatches = new List<FrameworkElement>();
        foreach (var (name, rgb) in Hues)
        {
            var (hue, sat) = HueSat(rgb);
            var tile = new SwatchTile(name, Paint.Hex(rgb));
            tile.Click += (_, _) => light.Set(LightCommand.Colour(hue, sat, Math.Max(1, LightLevel(light.Light))));
            updaters.Add(p =>
            {
                var st = light.Light;
                tile.Show(p, st is { On: true, IsColour: true } && NearHue(st.H, hue, 6) && Math.Abs(st.S - sat) <= 8, TraySurface(p));
                tile.IsEnabled = st != null;
            });
            swatches.Add(tile);
        }
        AddGroup("Color", 8, swatches);
    }

    void BuildScenes(DeviceSession light, IReadOnlyList<LightScene> all)
    {
        var scenes = new List<FrameworkElement>();
        foreach (var scene in all)
        {
            var tile = new ChipTile(scene.Name, SceneIcons.GetValueOrDefault(scene.Name), default, row: true, height: 40, labelSize: 13);
            AutomationProperties.SetName(tile, scene.Name + " scene");
            tile.Click += (_, _) => light.Set(scene.Command);
            updaters.Add(p =>
            {
                var st = light.Light;
                tile.Colour = p.Accent;
                tile.Show(p, scene.Matches(st, light.Features), st != null, p.OnAccent);
            });
            scenes.Add(tile);
        }
        AddGroup("Scene", 3, scenes);
    }

    void ShowLight(DeviceSession light, Palette p)
    {
        var st = light.Light;
        bool on = st?.On == true, dims = light.Has(Keys.Brightness);
        var c = LightColour(st);
        string name = light.Name;
        string status = light.StatusKind != "ok" || st == null ? light.StatusText
            : Sync.Running && Sync.Light == light ? "Following the music" : dims ? st.Describe() : on ? "On" : "Off";
        if (on)
            SetStage(Paint.Hex(0x2A2A2E), Paint.Hex(0x141416),
                Draw.Radial(new(0.5, 0.4), 0.7, 0.7, (0, Paint.WithAlpha(c, 0.4)), (0.45, Paint.WithAlpha(c, 0.1)), (0.7, Paint.WithAlpha(c, 0))),
                name, status, true, "Turn the light off", st != null, p);
        else
            SetStage(Paint.Hex(0x3A3B3F), Paint.Hex(0x242528), null, name, status, false, "Turn the light on", st != null, p);
        bulb.Show(on, c, dims ? LightLevel(st) / 100.0 : 1);
        AutomationProperties.SetName(ArtHost, !on ? "Light bulb, off" : dims ? $"Light bulb glowing at {LightLevel(st)}%" : "Light bulb, on");
        SetWash(c, on);
    }

    // ------------------------------------------------------------ air conditioners

    void BuildAc(DeviceSession unit)
    {
        ArtHost.Content = acFrame;
        if (unit.Features.Find<ChoiceFeature>(Keys.FanSpeed) is { } fan)
        {
            // Numbered speeds get a slider; speeds with names of their own get tiles.
            var speeds = fan.Options.Where(o => o.Value != "auto").ToList();
            if (speeds.Count > 1 && speeds.All(o => int.TryParse(o.Value, out _))) BuildFan(unit, speeds, fan.Options.Count > speeds.Count);
            else AddChoice(unit, fan, Ice);
        }

        if (unit.Features.Find<ChoiceFeature>(Keys.Mode) is { } mode)
            AddChoice(unit, mode, Ice, o => (DeviceLook.Mode(o.Value).Icon, Paint.Hex(DeviceLook.Mode(o.Value).Tile)));

        var options = new List<FrameworkElement>();
        foreach (var (name, says, key, icon, colour) in Options)
        {
            var feature = unit.Features.FirstOrDefault(f => f.Key == key);
            if (feature is ToggleFeature || (feature is ChoiceFeature c && c.Options.Any(o => o.Value == "swing")))
                options.Add(OptionTile(unit, feature, name, says, icon, Paint.Hex(colour)));
        }
        if (options.Count > 0) AddGroup("Options", 3, options);
    }

    /// <summary>Fan speed, with Auto beside it. Dragging picks a manual speed and turns Auto off.</summary>
    void BuildFan(DeviceSession unit, List<Choice> speeds, bool hasAuto)
    {
        string Last() => lastFan.GetValueOrDefault(unit.Id, speeds[speeds.Count / 2].Value);
        var fan = new FillSlider("Fan", DeviceLook.Fan) { Minimum = 1, Maximum = speeds.Count, LargeChange = 1 };
        fan.ValueChanged += v => unit.Set(Keys.FanSpeed, speeds[(int)v - 1].Value);
        var auto = new ChipTile("Auto", null, Ice, height: 48, labelSize: 13) { Width = 64, Visibility = hasAuto ? Visibility.Visible : Visibility.Collapsed };
        AutomationProperties.SetName(auto, "Fan auto");
        auto.Click += (_, _) => unit.Set(Keys.FanSpeed, unit.Shown?.Text(Keys.FanSpeed) == "auto" ? Last() : "auto");
        Grid.SetColumn(auto, 1);
        Controls.Children.Add(new Grid
        {
            ColumnSpacing = hasAuto ? 8 : 0,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { fan, auto },
        });
        updaters.Add(p =>
        {
            string? now = unit.Shown?.Text(Keys.FanSpeed);
            int at = speeds.FindIndex(o => o.Value == now);
            if (at >= 0) lastFan[unit.Id] = now!;
            bool isAuto = at < 0;
            if (!fan.IsDragging) fan.Value = 1 + (isAuto ? Math.Max(0, speeds.FindIndex(o => o.Value == Last())) : at);
            fan.Text = now == null ? "" : isAuto ? "Auto" : speeds[at].Name;
            fan.SetColours(p, null, FillSlider.FillOf(isAuto ? Grey : Ice), p.Text);
            fan.IsEnabled = now != null;
            if (now != null) fan.Opacity = isAuto ? 0.75 : 1;
            auto.Show(p, isAuto && now != null, now != null);
        });
    }

    /// <summary>A toggle as a tile, or a louvre that swings or not.</summary>
    ChipTile OptionTile(DeviceSession device, Feature f, string name, string says, string? icon, Color colour)
    {
        bool IsOn() => f is ChoiceFeature ? device.Shown?.Text(f.Key)?.StartsWith("swing") == true : device.Shown?.Bool(f.Key) == true;
        var tile = new ChipTile(name, icon, colour, row: true, height: 44, labelSize: 13);
        tile.Click += (_, _) =>
        {
            if (device.Shown == null) return;
            // Turning a swing off lets the unit choose the direction.
            if (f is ChoiceFeature) device.Set(f.Key, IsOn() ? "default" : "swing");
            else device.Toggle(f.Key);
        };
        updaters.Add(p =>
        {
            bool on = IsOn(), usable = device.Shown != null && f.WorksIn(device.Shown);
            tile.Show(p, on && usable, usable);
            AutomationProperties.SetName(tile, $"{says} ({(on ? "on" : "off")})");
            ToolTipService.SetToolTip(tile, device.Shown != null && !usable ? $"{f.Name}: only in {device.Features.ModeNames(f)}" : says);
        });
        return tile;
    }

    /// <summary>A choice as a group of tiles, one per option.</summary>
    void AddChoice(DeviceSession device, ChoiceFeature f, Color colour, Func<Choice, (string Icon, Color Colour)>? look = null)
    {
        var tiles = new List<FrameworkElement>();
        foreach (var option in f.Options)
        {
            var tile = look?.Invoke(option) is { } l
                ? new ChipTile(option.Name, l.Icon, l.Colour)
                : new ChipTile(option.Name, null, colour, row: true, height: 40, labelSize: 13);
            tile.Click += (_, _) => device.Set(f.Key, option.Value);
            updaters.Add(p => tile.Show(p, device.Shown?.Text(f.Key) == option.Value, device.Shown != null && f.WorksIn(device.Shown)));
            tiles.Add(tile);
        }
        AddGroup(f.Name, f.Options.Count <= 5 ? f.Options.Count : 4, tiles);
    }

    void ShowAc(DeviceSession unit, Palette p)
    {
        var st = unit.Climate;
        var range = unit.Features.Find<RangeFeature>(Keys.TargetTemp);
        bool on = st?.On == true, heat = st?.Heating == true, usesTemp = st != null && range?.WorksIn(unit.Shown) == true;
        string mode = st?.Mode ?? ClimateModes.Cool;
        string modeName = unit.Features.Find<ChoiceFeature>(Keys.Mode)?.Options.FirstOrDefault(o => o.Value == mode)?.Name ?? ClimateModes.Name(mode);
        var modeCol = Paint.Hex(DeviceLook.Mode(mode).Tile);
        string status = unit.StatusKind != "ok" || st == null ? unit.StatusText
            : st.Room is { } room ? $"Room {room} °C · {st.Doing}" : char.ToUpper(st.Doing[0]) + st.Doing[1..];
        string label = $"Turn {unit.Name} {(on ? "off" : "on")}";
        if (on && heat) SetStage(Paint.Hex(0xC4702E), Paint.Hex(0xF5A35B), null, unit.Name, status, true, label, true, p);
        else if (on) SetStage(Paint.Hex(0x2C6CB8), Paint.Hex(0x5BB4F5), null, unit.Name, status, true, label, true, p);
        else SetStage(Paint.Hex(0x4A4F57), Paint.Hex(0x2B2E33), null, unit.Name, status, false, label, st != null, p);
        acArt.Show(on, st?.Target, heat);
        AutomationProperties.SetName(ArtHost, $"{unit.Name}{(on ? ", running" : ", off")}");
        SetWash(modeCol, on);

        TempRow.Background = Palette.B(p.Tile);
        TempRow.BorderBrush = Palette.B(p.TileStroke);
        TempDown.Background = TempUp.Background = Palette.B(p.TileButton);
        TempValue.Text = st?.Target is { } t ? $"{t}°" : "--";
        TempValue.Foreground = Palette.B(on && usesTemp ? modeCol : p.Text);
        TempCaption.Foreground = Palette.B(p.Text3);
        TempCaption.Text = st == null ? "Connecting" : !usesTemp ? $"Not used in {modeName}"
            : on ? mode.Length > 0 ? $"Target · {modeName}" : "Target" : "Off · target";
        TempDown.IsEnabled = usesTemp && st!.Target > range!.Min;
        TempUp.IsEnabled = usesTemp && st!.Target < range!.Max;
    }

    // ------------------------------------------------------------ any other device

    /// <summary>Sliders, then switches, then choices. What it measures is in the line under its name.</summary>
    void BuildOther(DeviceSession device)
    {
        var picture = Pictures.Image(DeviceLook.Picture(device.Kind, device.Features), 180, 112);
        picture.VerticalAlignment = VerticalAlignment.Top;
        picture.Margin = new Thickness(0, 10, 0, 0);
        ArtHost.Content = picture;
        foreach (var f in device.Features.OfType<RangeFeature>())
        {
            var slider = new FillSlider(f.Name) { Minimum = f.Min, Maximum = f.Max, SmallChange = Math.Max(1, f.Step), LargeChange = Math.Max(1, (f.Max - f.Min) / 10) };
            slider.ValueChanged += v => device.Set(f.Key, (int)v);
            Controls.Children.Add(slider);
            updaters.Add(p =>
            {
                int? v = device.Shown?.Int(f.Key);
                if (!slider.IsDragging) slider.Value = v ?? f.Min;
                slider.Text = v is { } n ? FeatureText.Value(n, f.Unit) : "";
                slider.SetColours(p, null, FillSlider.FillOf(device.Shown?.On == true ? Teal : Grey), p.Text);
                slider.IsEnabled = v != null && f.WorksIn(device.Shown);
            });
        }
        var switches = device.Features.OfType<ToggleFeature>().Where(f => f.Key != Keys.Power)
            .Select(f => (FrameworkElement)OptionTile(device, f, f.Name, f.Name, null, Teal)).ToList();
        if (switches.Count > 0) AddGroup("Options", 2, switches);
        foreach (var f in device.Features.OfType<ChoiceFeature>()) AddChoice(device, f, Teal);
    }

    void ShowOther(DeviceSession device, Palette p)
    {
        var st = device.Shown;
        bool hasPower = device.Has(Keys.Power), on = st != null && (st.On || !hasPower);
        var parts = new List<string>();
        if (hasPower) parts.Add(on ? "On" : "Off");
        foreach (var f in device.Features.OfType<SensorFeature>())
            if (st?.Int(f.Key) is { } v) parts.Add($"{f.Name} {FeatureText.Value(v, f.Unit)}");
        string status = device.StatusKind != "ok" || st == null ? device.StatusText : string.Join(" · ", parts);
        if (on) SetStage(Paint.Hex(0x1F6F68), Paint.Hex(0x2F9C92), null, device.Name, status, true, $"Turn {device.Name} off", hasPower, p);
        else SetStage(Paint.Hex(0x4A4F57), Paint.Hex(0x2B2E33), null, device.Name, status, false, $"Turn {device.Name} on", hasPower && st != null, p);
        if (ArtHost.Content is Image picture) picture.Opacity = on ? 1 : 0.6;
        AutomationProperties.SetName(ArtHost, $"{device.Name}{(on ? ", on" : ", off")}");
        SetWash(Teal, on);
    }

    // ------------------------------------------------------------ music sync

    void BuildMusic()
    {
        ArtHost.Content = speakerFrame;

        var sens = new FillSlider("Sensitivity", MicIcon) { Minimum = 0, Maximum = 100, LargeChange = 10 };
        sens.ValueChanged += v =>
        {
            Prefs.Sensitivity = (int)v;
            sens.Text = Prefs.Sensitivity.ToString();
            Host.ApplyMusicPrefs();
            saveTimer.Stop();
            saveTimer.Start(); // save once the slider settles
        };
        Controls.Children.Add(sens);
        updaters.Add(p =>
        {
            if (!sens.IsDragging) sens.Value = Prefs.Sensitivity;
            sens.Text = Prefs.Sensitivity.ToString();
            sens.SetColours(p, null, FillSlider.FillOf(Violet), p.Text);
        });

        var styles = new List<FrameworkElement>();
        foreach (var (key, name, icon) in Styles)
        {
            var tile = new ChipTile(name, icon, Violet);
            tile.Click += (_, _) => SetPrefs(() => Prefs.Style = key);
            updaters.Add(p => tile.Show(p, Prefs.Style == key));
            styles.Add(tile);
        }
        AddGroup("Style", 4, styles);

        var speeds = new List<FrameworkElement>();
        foreach (int fps in MusicPrefs.Speeds)
        {
            var tile = new ChipTile("/ s", null, Violet, row: true, height: 40, labelSize: 12, num: fps.ToString());
            AutomationProperties.SetName(tile, $"{fps} updates a second");
            ToolTipService.SetToolTip(tile, $"{fps} updates a second");
            tile.Click += (_, _) => SetPrefs(() => Prefs.Fps = fps);
            updaters.Add(p => tile.Show(p, Prefs.Fps == fps));
            speeds.Add(tile);
        }
        AddGroup("Update speed · lower is gentler on the light", 4, speeds);

        var pulses = new List<FrameworkElement>();
        for (int i = 0; i < Hues.Length; i++)
        {
            int hue = PulseHues[i];
            var tile = new SwatchTile("Pulse in " + Hues[i].Name.ToLowerInvariant(), Paint.Hex(Hues[i].Rgb));
            // Picking a pulse colour switches to the Pulse style.
            tile.Click += (_, _) => SetPrefs(() =>
            {
                Prefs.Hue = hue;
                Prefs.Style = "pulse";
            });
            updaters.Add(p =>
            {
                tile.Show(p, Prefs.Hue == hue, TraySurface(p));
                tile.Opacity = Prefs.Style == "pulse" ? 1 : 0.6;
            });
            pulses.Add(tile);
        }
        AddGroup("Pulse color", 8, pulses, () => Prefs.Style == "pulse" ? "Pulse color" : "Pulse color · for the Pulse style");

        // What to listen to
        var heading = new TextBlock { Text = "Listen to", FontSize = 12, LineHeight = 16 };
        titles.Add(heading);
        var box = new ComboBox { Height = 40, CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 13 };
        AutomationProperties.SetName(box, "Listen to");
        syncing = true;
        var sources = AudioCapture.ListSources();
        foreach (var s in sources) box.Items.Add(new ComboBoxItem { Content = s.Label, Tag = s.Id });
        box.SelectedIndex = Math.Max(0, sources.FindIndex(s => s.Id == Prefs.Source || s.Name == Prefs.Source));
        syncing = false;
        box.SelectionChanged += (_, _) =>
        {
            if (syncing || box.SelectedItem is not ComboBoxItem item) return;
            SetPrefs(() => Prefs.Source = (string)item.Tag);
        };
        updaters.Add(p =>
        {
            box.Background = Palette.B(p.Tile);
            box.BorderBrush = Palette.B(p.TileStroke);
        });
        Controls.Children.Add(new StackPanel { Spacing = 6, Children = { heading, box } });
    }

    void SetPrefs(Action change)
    {
        change();
        SaveMusicPrefs();
        Refresh();
    }

    void ShowMusic(Palette p)
    {
        bool running = Sync.Running || Sync.Kind == "busy";
        string status = Sync.Kind == "error" ? Sync.Text
            : running ? $"Listening · {Prefs.Fps} updates a second" : "Stopped";
        if (running)
            SetStage(Paint.Hex(0x24202E), Paint.Hex(0x121116),
                Draw.Radial((0, Paint.Hex(0x8A5BE0, 0x66)), (0.5, Paint.Hex(0x3E6FE0, 0x26)), (0.75, Paint.Hex(0x3E6FE0, 0))),
                "Music sync", status, true, "Stop music sync", true, p);
        else
            SetStage(Paint.Hex(0x2E2F33), Paint.Hex(0x1A1B1E), null, "Music sync", status, false, "Start music sync", true, p);
        speaker.Show(running && AppWindow.IsVisible);
        AutomationProperties.SetName(ArtHost, running ? "Speaker, glowing while music sync runs" : "Speaker, stopped");
        SetWash(Violet, running);
    }

    // ------------------------------------------------------------ showing the state

    void Refresh()
    {
        if (current is { Device: { } shown } && !builtFor.SequenceEqual(shown.Features))
        {
            ShowTab(); // after its first read a device can turn out to do less
            return;
        }
        if ((Sync.Light != null) != tabs.Any(t => t.Device == null))
        {
            BuildTabs();
            return;
        }
        syncing = true;
        try
        {
            var p = Palette.For(Root);
            var green = p.Dark ? Paint.Hex(0x6CCB5F) : Paint.Hex(0x0F7B0F);

            // Tabs: the chosen one raised with a bar under it; a green dot on devices that are on.
            foreach (var t in tabs)
            {
                bool sel = t == current;
                bool on = t.Device != null ? t.Device.Shown?.On == true : Sync.Running;
                t.Face.Background = Palette.B(sel ? (p.Dark ? Paint.Hex(0x3A3A3A) : Paint.Hex(0xFFFFFF)) : Paint.Hex(0, 0));
                t.Bar.Background = Palette.B(sel ? p.Accent : Paint.Hex(0, 0));
                t.Name.Foreground = Palette.B(sel ? p.Text : p.Text2);
                t.Name.FontWeight = sel ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                Draw.Tint(t.Icon, sel ? p.Text : p.Text2);
                t.Dot.Fill = Palette.B(on ? green : Paint.Hex(0, 0));
                t.Dot.Stroke = Palette.B(on ? (p.Dark ? Paint.Hex(0x2C2C2C) : Paint.Hex(0xF9F9F9)) : Paint.Hex(0, 0));
                AutomationProperties.SetItemStatus(t.Button, (sel ? "Selected" : "") + (on ? (sel ? ", on" : "On") : ""));
            }

            switch (current)
            {
                case null: break;
                case { Device: null }: ShowMusic(p); break;
                case { Device: { Kind: Kinds.Light } light }: ShowLight(light, p); break;
                case { Device: { Kind: Kinds.Climate } unit }: ShowAc(unit, p); break;
                case { Device: { } other }: ShowOther(other, p); break;
            }
            foreach (var t in titles) t.Foreground = Palette.B(p.Text3);
            foreach (var update in updaters) update(p);

            // Footer
            var (text, all, waiting) = DeviceLook.Connected(Hub.Sessions, "All devices connected");
            FooterText.Text = text;
            FooterDot.Fill = Palette.B(all ? green : waiting ? p.Text3 : (p.Dark ? Paint.Hex(0xFCE100) : Paint.Hex(0x9D5D00)));
        }
        finally
        {
            syncing = false;
        }
    }

    /// <summary>A soft wash of the device's colour from the top of the control area; none when it's off.</summary>
    void SetWash(Color c, bool on) => Wash.Background = on
        ? Draw.Radial(new(0.5, 0), 1.4, 0.7, (0, Paint.WithAlpha(c, 0.2)), (0.55, Paint.WithAlpha(c, 0.063)), (1, Paint.WithAlpha(c, 0)))
        : null;

    void SetStage(Color top, Color bottom, Brush? glow, string name, string status, bool on, string powerLabel, bool canPower, Palette p)
    {
        StageBase.Background = Draw.Vertical((0, top), (1, bottom));
        StageGlow.Background = glow;
        StageName.Text = name;
        StageStatus.Text = status;
        // The big power button: the accent when on, a white disc when off.
        PowerFace.Background = Palette.B(on ? p.Accent : Paint.Hex(0xFFFFFF, 0xEB));
        PowerFace.BorderBrush = Palette.B(on ? p.Accent : Paint.Hex(0, 0x14));
        PowerIcon.Foreground = Palette.B(on ? p.OnAccent : Paint.Hex(0x1B1B1B));
        PowerButton.Visibility = current?.Device?.Has(Keys.Power) == false ? Visibility.Collapsed : Visibility.Visible;
        PowerButton.IsEnabled = canPower;
        PowerButton.Opacity = canPower ? 1 : 0.6;
        AutomationProperties.SetName(PowerButton, powerLabel);
        AutomationProperties.SetItemStatus(PowerButton, on ? "On" : "Off");
        ToolTipService.SetToolTip(PowerButton, powerLabel);
    }

    // ------------------------------------------------------------ changes

    void Power_Click(object sender, RoutedEventArgs e)
    {
        if (current is { Device: null }) Sync.Toggle();
        else if (current?.Device is { Shown: not null } device) device.TogglePower();
        Refresh();
    }

    void TempDown_Click(object sender, RoutedEventArgs e) => NudgeTemp(-1);
    void TempUp_Click(object sender, RoutedEventArgs e) => NudgeTemp(+1);

    void NudgeTemp(int delta)
    {
        if (current?.Device is not { } unit || unit.Climate?.Target is not { } target) return;
        unit.Set(Keys.TargetTemp, target + delta * Math.Max(1, unit.Features.Find<RangeFeature>(Keys.TargetTemp)?.Step ?? 1));
    }

    static void SaveMusicPrefs()
    {
        App.Instance!.ApplyMusicPrefs();
        try { App.Instance.Config.Save(); } catch (Exception e) { App.Log("Saving settings failed: " + e.Message); }
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        HidePanel();
        if (current?.Device is { } device) Host.Window.ShowDevice(device);
        else
        {
            Host.Window.ShowPage(current != null ? "music" : "home");
            Host.Window.ShowAndFocus();
        }
    }

    void Add_Click(object sender, RoutedEventArgs e)
    {
        HidePanel();
        Host.Window.AddDevice();
    }

    void Settings_Click(object sender, RoutedEventArgs e)
    {
        HidePanel();
        Host.Window.ShowPage("settings");
        Host.Window.ShowAndFocus();
    }

    // ------------------------------------------------------------ screenshots (for checking the design)

    /// <summary>Captures every tab in light and dark, off screen.</summary>
    public async Task CaptureAsync(string dir, Func<UIElement, string, Task> save)
    {
        AppWindow.MoveAndResize(new RectInt32(-30000, -30000, (int)(PanelWidth * WinIntegration.GetDpiForWindow(hwnd) / 96.0),
                                              (int)(PanelHeight * WinIntegration.GetDpiForWindow(hwnd) / 96.0)));
        WinIntegration.SetInvisible(hwnd, false);
        AppWindow.Show();
        await Task.Delay(800);
        foreach (var theme in new[] { "light", "dark" })
        {
            ApplyTheme(theme);
            // Acrylic isn't captured: paint its usual colour instead.
            Root.Background = new SolidColorBrush(theme == "dark" ? Paint.Hex(0x2C2C2C) : Paint.Hex(0xF9F9F9));
            for (int i = 0; i < tabs.Count; i++)
            {
                current = tabs[i];
                ShowTab();
                await Task.Delay(500);
                await save(Root, System.IO.Path.Combine(dir, $"tray-{i}-{theme}.png"));
            }
        }
        AppWindow.Hide();
    }
}
