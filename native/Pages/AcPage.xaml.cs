using HomeControl.Art;
using HomeControl.Controls;
using CommunityToolkit.WinUI.Controls;
using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace HomeControl.Pages;

/// <summary>
/// Climate: one tab per air conditioner. A big temperature dial with the room temperature and power,
/// mode cards beside it, three fan and airflow panels (each a picture with its own arc slider),
/// and everything else the unit can do as Windows Settings cards. What a unit can't do isn't shown.
/// </summary>
public sealed partial class AcPage : Page, IDevicePage
{
    // ------------------------------------------------------------ fixed content

    /// <summary>The fan speeds the drawn fan has steps for. Other sets of speeds get a list under More options.</summary>
    static readonly string[] DrawnSpeeds = ["auto", "1", "2", "3", "4", "5"];

    const string AutoIcon = DeviceLook.Auto, FanIcon = DeviceLook.Fan;
    const string UpDownIcon = "M8 4v16M4.5 7.5 8 4l3.5 3.5M4.5 16.5 8 20l3.5-3.5M14 8h6M14 12h6M14 16h6";
    const string LeftRightIcon = "M4 8h16M7.5 4.5 4 8l3.5 3.5M16.5 4.5 20 8l-3.5 3.5M8 14v6M12 14v6M16 14v6";

    // Louvres: "1" to "5" are fixed positions, "swing" is a full swing and "default" lets the unit decide.
    // "swing_1" to "swing_5" swing over part of the range (set from the remote).
    static readonly string[] VerticalNames = ["Straight ahead", "Slightly down", "Halfway down", "Mostly down", "Straight down"];
    static readonly string[] HorizontalNames = ["Far left", "Left", "Centre", "Right", "Far right"];
    static readonly string[] PartSwingNames = ["lower part", "lower middle", "middle", "upper middle", "upper part"];
    static readonly string[] FanLevelNames = ["Low", "Medium-low", "Medium", "Medium-high", "High"];

    static DeviceHub Hub => App.Instance!.Devices;

    // ------------------------------------------------------------ parts built in code

    sealed class IconParts
    {
        public required Viewbox Box;
        public required Path[] Strokes;
        public Path? Fill;
    }

    sealed class ModeCard
    {
        public required string Mode;
        public required Button Button;
        public required Grid Face;
        public required Border Tint, Badge;
        public required IconParts Icon, Mark;
        public Image? Picture;
        public required TextBlock Name, Desc;
    }

    sealed class FlowPanel
    {
        public Border Card = null!;
        public required ArcSelector Arc;
        public required TextBlock Status;
        public required Border Well;
        public required IconParts Icon;
        public required ToggleButton Auto;
        public required IconParts AutoIcon;
        public ToggleButton? Swing;
        public IconParts? SwingIcon;
    }

    readonly RadialDial dial = new()
    {
        Diameter = 280, Thickness = 16, KnobSize = new Size(18, 40), Step = 1, LargeStep = 3,
    };
    readonly TextBlock dialCaption = new() { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock dialValue = new()
    {
        FontFamily = new FontFamily("Segoe UI Variable Display"), FontSize = 56, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center, LineHeight = 56,
    };
    readonly Button minus, plus;
    readonly List<ModeCard> modeCards = [];
    readonly FlowPanel fanPanel, vPanel, hPanel;
    readonly FanScene fanScene = new();
    readonly SideUnitScene sideScene = new();
    readonly FrontUnitScene frontScene = new();

    readonly Dictionary<string, string> lastPosition = []; // per unit and louvre, for turning swing off
    readonly Dictionary<string, string> lastFan = [];       // per unit, the speed to go back to when Auto is turned off
    readonly HashSet<string> errorDismissed = []; // units whose error the user closed (until they connect again)
    IReadOnlyList<Feature> features = []; // what the page is laid out for

    /// <summary>The unit being shown, or null when there are none.</summary>
    DeviceSession? Unit => Tabs.Current;
    bool syncing;

    public AcPage()
    {
        syncing = true; // controls raise change events while the XAML loads
        InitializeComponent();

        minus = RoundButton("", "Lower temperature", () => ChangeTemp(-1));
        plus = RoundButton("", "Raise temperature", () => ChangeTemp(+1));
        dial.Center = new StackPanel
        {
            Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                dialCaption, dialValue,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 4, 0, 0),
                                 HorizontalAlignment = HorizontalAlignment.Center, Children = { minus, plus } },
            },
        };
        AutomationProperties.SetName(dial, "Target temperature");
        dial.ValueChanged += v => Unit?.Set(Keys.TargetTemp, (int)v);
        DialHost.Content = dial;

        fanPanel = BuildFlowPanel("Fan speed", FanIcon, new ArcSelector(fanScene, 140, 104, 82, [135, 202.5, 270, 337.5, 405], FanLevelNames,
            ("Low", 78, 196), ("High", 202, 196), ArcSelector.Look.Amount, "Fan speed"), swing: null);
        vPanel = BuildFlowPanel("Up and down", UpDownIcon, new ArcSelector(sideScene, 103, 74, 100, [0, 22.5, 45, 67.5, 90], VerticalNames,
            ("Ahead", 236, 78), ("Down", 103, 196), ArcSelector.Look.Direction, "Up and down"),
            swing: ("M3 3.5h8.5A2.5 2.5 0 0 1 14 6v1.2L12.6 9H3z", "M19.6 10.6A10 10 0 0 1 11 20.4", "M17.2 9.9 19.6 10.6l.9-2.3M13.3 21.6 11 20.4l1.5-2.1"));
        hPanel = BuildFlowPanel("Left and right", LeftRightIcon, new ArcSelector(frontScene, 140, 72, 100, [160, 125, 90, 55, 20], HorizontalNames,
            ("Left", 30, 132), ("Right", 250, 132), ArcSelector.Look.Direction, "Left and right"),
            swing: ("M5 17.5h14a2 2 0 0 1 2 2V21H3v-1.5a2 2 0 0 1 2-2z", "M3.8 11.2A11 11 0 0 1 20.2 11.2", "M3.4 8.6 3.8 11.2l2.6-.5M20.6 8.6 20.2 11.2l-2.6-.5"));

        fanPanel.Arc.Picked += i => Unit?.Set(Keys.FanSpeed, (i + 1).ToString());
        fanPanel.Auto.Click += (_, _) => ToggleFanAuto();
        vPanel.Arc.Picked += i => Unit?.Set(Keys.SwingVertical, (i + 1).ToString());
        hPanel.Arc.Picked += i => Unit?.Set(Keys.SwingHorizontal, (i + 1).ToString());
        vPanel.Auto.Click += (_, _) => Unit?.Set(Keys.SwingVertical, "default");
        hPanel.Auto.Click += (_, _) => Unit?.Set(Keys.SwingHorizontal, "default");
        vPanel.Swing!.Click += (_, _) => ToggleSwing(Keys.SwingVertical);
        hPanel.Swing!.Click += (_, _) => ToggleSwing(Keys.SwingHorizontal);
        syncing = false;

        ErrorBar.Closed += (_, _) =>
        {
            if (Unit != null) errorDismissed.Add(Unit.Id);
            ErrorBar.Visibility = Visibility.Collapsed;
        };
        Tabs.Changed += Sync;
        Hub.ListChanged += BuildTabs;
        Hub.Changed += Sync;
        ActualThemeChanged += (_, _) => Sync();
        Loaded += (_, _) => Sync();
        BuildTabs();
    }

    void BuildTabs() => Tabs.Build(Hub.Of(Kinds.Climate));

    /// <summary>Shows a specific unit (from Home or the tray menu, for example).</summary>
    public void Select(DeviceSession device) => Tabs.Select(device);

    // ------------------------------------------------------------ building

    static Geometry Geo(string data) => Draw.Geo(data);

    /// <summary>A 24 × 24 line icon at the given size. Optional filled shape underneath.</summary>
    static IconParts Icon(string strokes, double size, double width, string? fill = null)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        Path? f = null;
        if (fill != null)
        {
            f = new Path { Data = Geo(fill), Opacity = 0.35 };
            canvas.Children.Add(f);
        }
        var parts = strokes.Split('|').Select(s => new Path
        {
            Data = Geo(s), StrokeThickness = width, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        }).ToArray();
        foreach (var p in parts) canvas.Children.Add(p);
        return new IconParts { Box = new Viewbox { Width = size, Height = size, Child = canvas }, Strokes = parts, Fill = f };
    }

    static void Colour(IconParts icon, Color c)
    {
        foreach (var p in icon.Strokes) p.Stroke = Palette.B(c);
        if (icon.Fill != null) icon.Fill.Fill = Palette.B(c);
    }

    static Button RoundButton(string glyph, string label, Action click)
    {
        var b = new Button
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Padding = new Thickness(0),
            Content = new FontIcon { Glyph = glyph, FontSize = 14 },
        };
        AutomationProperties.SetName(b, label);
        ToolTipService.SetToolTip(b, label);
        b.Click += (_, _) => click();
        return b;
    }

    static Button Bare(UIElement content) => new()
    {
        Style = (Style)Application.Current.Resources["BareButton"], HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch, Content = content,
    };

    static void Hover(Button b, Border overlay)
    {
        b.PointerEntered += (_, _) => overlay.Opacity = 1;
        b.PointerExited += (_, _) => overlay.Opacity = 0;
    }

    /// <summary>The page's parts for what the unit can do: its modes, its temperature range and the panels it needs.</summary>
    void Lay(DeviceSession device)
    {
        if (features.SequenceEqual(device.Features)) return;
        features = device.Features;
        var modes = features.Find<ChoiceFeature>(Keys.Mode)?.Options ?? [];
        modeCards.Clear();
        ModeGrid.Children.Clear();
        ModeGrid.RowDefinitions.Clear();
        for (int i = 0; i < (modes.Count + 1) / 2; i++)
            ModeGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 84 });
        for (int i = 0; i < modes.Count; i++) ModeGrid.Children.Add(BuildModeCard(modes[i], i, modes.Count % 2 == 1).Button);
        ModePanel.Visibility = Show(modes.Count > 0);

        if (features.Find<RangeFeature>(Keys.TargetTemp) is { } t)
        {
            (dial.Minimum, dial.Maximum, dial.Step) = (t.Min, t.Max, Math.Max(1, t.Step));
            (dial.MinLabel, dial.MaxLabel) = ($"{t.Min}°", $"{t.Max}°");
            dial.TickCount = Math.Min(31, t.Max - t.Min + 1);
        }
        DialHost.Visibility = Show(features.Has(Keys.TargetTemp));
        RoomPanel.Visibility = Show(features.Has(Keys.RoomTemp));

        bool fan = features.Find<ChoiceFeature>(Keys.FanSpeed)?.Options.Select(o => o.Value).SequenceEqual(DrawnSpeeds) == true;
        bool v = HasLouvre(Keys.SwingVertical), h = HasLouvre(Keys.SwingHorizontal);
        fanPanel.Card.Visibility = Show(fan);
        vPanel.Card.Visibility = Show(v);
        hPanel.Card.Visibility = Show(h);
        FlowSection.Visibility = Show(fan || v || h);

        // Everything the page has no picture for.
        var drawn = new List<string> { Keys.Power, Keys.Mode, Keys.TargetTemp, Keys.RoomTemp };
        if (fan) drawn.Add(Keys.FanSpeed);
        if (v) drawn.Add(Keys.SwingVertical);
        if (h) drawn.Add(Keys.SwingHorizontal);
        more = features.Where(f => !drawn.Contains(f.Key)).ToList();
        MorePanel.Visibility = Show(more.Count > 0);
    }

    List<Feature> more = [];

    /// <summary>The louvre has the five positions, swing and automatic the drawing shows.</summary>
    bool HasLouvre(string key) => features.Find<ChoiceFeature>(key)?.Options.Select(o => o.Value).ToList() is { } o
        && new[] { "default", "swing", "1", "2", "3", "4", "5" }.All(o.Contains);

    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    ModeCard BuildModeCard(Choice mode, int index, bool firstAcross)
    {
        var (icon, desc, _, _, _) = DeviceLook.Mode(mode.Value);
        var tint = new Border { CornerRadius = new CornerRadius(12) };
        var hover = new Border { CornerRadius = new CornerRadius(12), Opacity = 0 };
        var mark = Icon(icon, 44, 1.4);
        mark.Box.HorizontalAlignment = HorizontalAlignment.Right;
        mark.Box.VerticalAlignment = VerticalAlignment.Center;
        mark.Box.Margin = new Thickness(0, 0, 10, 0);
        var picture = DeviceLook.ModePicture(mode.Value) is { } file ? Pictures.Image(file, 46, 46) : null;
        if (picture != null)
        {
            picture.HorizontalAlignment = HorizontalAlignment.Right;
            picture.Margin = new Thickness(0, 0, 8, 0);
        }
        var glyph = Icon(icon, 20, 1.8);
        var badge = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Child = glyph.Box };
        var name = new TextBlock { Text = mode.Name, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var sub = new TextBlock { Text = desc, FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Show(desc.Length > 0) };
        var face = new Grid
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Children =
            {
                tint, hover, (UIElement?)picture ?? mark.Box,
                ModeContent(badge, name, sub),
            },
        };
        var button = Bare(face);
        button.CornerRadius = new CornerRadius(12);
        AutomationProperties.SetName(button, desc.Length > 0 ? $"{mode.Name}: {desc}" : mode.Name);
        button.Click += (_, _) => Unit?.Set(Keys.Mode, mode.Value);
        Hover(button, hover);
        hover.Background = Palette.B(Paint.Hex(0x808080, 0x14));
        int place = firstAcross ? index + 1 : index; // the first takes two places
        Grid.SetRow(button, index == 0 ? 0 : place / 2);
        Grid.SetColumn(button, index == 0 ? 0 : place % 2);
        if (firstAcross && index == 0) Grid.SetColumnSpan(button, 2);
        var card = new ModeCard { Mode = mode.Value, Button = button, Face = face, Tint = tint, Badge = badge, Icon = glyph, Mark = mark, Picture = picture, Name = name, Desc = sub };
        modeCards.Add(card);
        return card;
    }

    /// <summary>Badge on the left, name and description beside it (the description wraps).</summary>
    static Grid ModeContent(Border badge, TextBlock name, TextBlock sub)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { name, sub } };
        Grid.SetColumn(texts, 1);
        badge.VerticalAlignment = VerticalAlignment.Center;
        return new Grid
        {
            ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 12, 54, 12),
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { badge, texts },
        };
    }

    FlowPanel BuildFlowPanel(string title, string icon, ArcSelector arc, (string Unit, string Arc, string Heads)? swing)
    {
        var headIcon = Icon(icon, 18, 1.7);
        var well = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Child = headIcon.Box };
        var status = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        var header = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
        };
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, status } };
        Grid.SetColumn(titles, 1);
        header.Children.Add(well);
        header.Children.Add(titles);

        var autoIcon = Icon(AutoIcon, 15, 1.9);
        var auto = Toggle(autoIcon.Box, "Auto");
        AutomationProperties.SetName(auto, title + ": automatic");
        var buttons = new Grid { ColumnSpacing = 6 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.Children.Add(auto);
        var panel = new FlowPanel { Arc = arc, Status = status, Well = well, Icon = headIcon, Auto = auto, AutoIcon = autoIcon };
        if (swing is { } s)
        {
            var swingIcon = Icon(s.Arc + "|" + s.Heads, 20, 1.8, fill: s.Unit);
            var sw = Toggle(swingIcon.Box, "Swing");
            AutomationProperties.SetName(sw, title + ": swing");
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(sw, 1);
            buttons.Children.Add(sw);
            panel.Swing = sw;
            panel.SwingIcon = swingIcon;
        }
        arc.HorizontalAlignment = HorizontalAlignment.Center;
        var card = new Border
        {
            Style = (Style)Application.Current.Resources["Card"], CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 14, 14, 16),
            Child = new StackPanel { Spacing = 4, Children = { header, arc, buttons } },
        };
        panel.Card = card;
        FlowGrid.Children.Add(card);
        return panel;
    }

    static ToggleButton Toggle(UIElement icon, string text) => new()
    {
        Height = 40, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Stretch,
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { icon, new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center } },
        },
    };

    // ------------------------------------------------------------ showing the unit

    /// <summary>A louvre's setting: the fixed position (0-4, or -1), whether it swings, and a sentence.</summary>
    (int Pos, bool Swing, string Status) Louvre(DeviceState st, string key, string[] names)
    {
        string v = st.Text(key) ?? "";
        if (int.TryParse(v, out int pos) && pos is >= 1 and <= 5)
        {
            lastPosition[Unit!.Id + key] = v;
            return (pos - 1, false, "Fixed: " + names[pos - 1].ToLowerInvariant());
        }
        if (v == "default") return (-1, false, "Automatic: the unit chooses");
        if (v == "swing") return (-1, true, "Swinging");
        if (key == Keys.SwingVertical && v.StartsWith("swing_") && int.TryParse(v[6..], out int part) && part is >= 1 and <= 5)
            return (-1, true, "Swinging over the " + PartSwingNames[part - 1]);
        return (-1, false, "Set from the remote");
    }

    void Sync()
    {
        if (Unit is not { } device) return;
        syncing = true;
        try
        {
            var p = Palette.For(this);
            Lay(device);
            var st = device.Shown;
            var ac = device.Climate;
            ErrorBar.IsOpen = device.StatusKind is "error" or "setup" && !errorDismissed.Contains(Unit.Id);
            ErrorBar.Visibility = ErrorBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
            if (Unit.StatusKind == "ok") errorDismissed.Remove(Unit.Id);
            ErrorBar.Message = Unit.StatusText;
            bool known = st != null, on = st?.On == true;
            foreach (var c in new Control[] { PowerSwitch, minus, plus, fanPanel.Auto, vPanel.Auto, hPanel.Auto, vPanel.Swing!, hPanel.Swing! })
                c.IsEnabled = known;
            fanPanel.Arc.IsEnabled = vPanel.Arc.IsEnabled = hPanel.Arc.IsEnabled = known;
            foreach (var m in modeCards) m.Button.IsEnabled = known;

            // Temperature and power
            var range = features.Find<RangeFeature>(Keys.TargetTemp);
            bool usesTemp = range?.WorksIn(st) ?? false;
            int target = ac?.Target ?? 0;
            PowerSwitch.IsOn = on;
            VisualStateManager.GoToState(PowerSwitch, on ? "On" : "Off", false); // after a theme change it can keep showing the old state
            StateText.Text = st == null ? (Unit.StatusKind == "busy" ? "Connecting…" : "Unknown") : ac!.Describe();
            RoomText.Text = ac?.Room is { } room ? $"{room} °C" : "--";
            if (st != null && !dial.IsDragging) dial.Value = target;
            dial.IsEnabled = known && usesTemp;
            minus.IsEnabled = known && usesTemp && target > range!.Min;
            plus.IsEnabled = known && usesTemp && target < range!.Max;
            dialValue.Text = ac?.Target is { } shown ? $"{shown}°" : "--";
            dialValue.Foreground = Palette.B(on && usesTemp ? p.Accent : p.Text);
            dialCaption.Text = st == null ? "Connecting" : !usesTemp ? $"Not used in {ModeName(ac!.Mode)}" : on ? "Target" : "Off · target";
            dialCaption.Foreground = Palette.B(p.Text2);
            dial.ArcBrush = Palette.B(on ? p.Accent : p.Text3);
            dial.TrackBrush = Palette.B(p.Track);
            dial.KnobBrush = Palette.B(p.ThumbRing);
            dial.KnobStrokeBrush = Palette.B(p.CtrlStroke);
            dial.TickBrush = Palette.B(p.CtrlStroke);
            dial.TickActiveBrush = Palette.B(p.Text2);
            dial.LabelBrush = Palette.B(p.Text3);

            // Mode
            foreach (var m in modeCards) ShowMode(m, ac?.Mode == m.Mode, p);

            // Fan speed
            int speed = st == null ? 3 : int.TryParse(st.Text(Keys.FanSpeed), out int n) ? Math.Clamp(n, 1, 5) : 0;
            bool fanAuto = speed == 0;
            int level = fanAuto ? int.Parse(lastFan.GetValueOrDefault(Unit.Id, "3")) : speed;
            if (!fanAuto && st != null) lastFan[Unit.Id] = speed.ToString();
            fanPanel.Status.Text = st == null ? "" : fanAuto ? "Automatic: the unit sets the speed" : FanLevelNames[speed - 1];
            fanPanel.Arc.Show(p, level - 1, false, known && !fanAuto);
            fanScene.Show(p, on, fanAuto, level);
            ShowToggle(fanPanel.Auto, fanPanel.AutoIcon, fanAuto && known, p);
            AutomationProperties.SetName(fanScene, "Fan, " + (fanAuto ? "automatic speed" : FanLevelNames[level - 1].ToLowerInvariant() + " speed"));

            // Up and down, left and right
            var (vPos, vSwing, vStatus) = st != null ? Louvre(st, Keys.SwingVertical, VerticalNames) : (-1, false, "");
            var (hPos, hSwing, hStatus) = st != null ? Louvre(st, Keys.SwingHorizontal, HorizontalNames) : (-1, false, "");
            ShowLouvre(vPanel, vPos, vSwing, vStatus, st?.Text(Keys.SwingVertical) == "default", p);
            ShowLouvre(hPanel, hPos, hSwing, hStatus, st?.Text(Keys.SwingHorizontal) == "default", p);
            sideScene.Show(p, vPos, vSwing);
            int vi = vSwing || vPos < 0 ? 2 : vPos;
            frontScene.Show(p, hPos, hSwing, vi, on, target);

            foreach (var panel in new[] { fanPanel, vPanel, hPanel })
            {
                panel.Status.Foreground = Palette.B(p.Text3);
                panel.Well.Background = Palette.B(p.Well);
                Colour(panel.Icon, p.Text);
            }

            // More options
            More.Show(device, more, p);
        }
        finally
        {
            syncing = false;
        }
    }

    string ModeName(string mode) => features.Find<ChoiceFeature>(Keys.Mode)?.Options.FirstOrDefault(o => o.Value == mode)?.Name ?? "this mode";

    static void ShowMode(ModeCard c, bool selected, Palette p)
    {
        var (_, _, deepHex, lightHex, _) = DeviceLook.Mode(c.Mode);
        Color deep = Paint.Hex(deepHex), light = Paint.Hex(lightHex);
        Point from = new(0.18, 0.11), to = new(0.82, 0.89); // 140°
        if (selected)
        {
            c.Face.Background = Draw.Gradient(from, to, (0, deep), (1, light));
            c.Tint.Background = null;
            c.Face.BorderBrush = Palette.B(deep);
            c.Badge.Background = Palette.B(Paint.Hex(0xFFFFFF, 0x3D));
            Colour(c.Icon, Paint.Hex(0xFFFFFF));
            Colour(c.Mark, Paint.Hex(0xFFFFFF, 0x47));
            c.Name.Foreground = Palette.B(Paint.Hex(0xFFFFFF));
            c.Desc.Foreground = Palette.B(Paint.Hex(0xFFFFFF, 0xE0));
        }
        else
        {
            c.Face.Background = Palette.B(p.Ctrl);
            c.Tint.Background = Draw.Gradient(from, to, (0, Paint.WithAlpha(light, 0.18)), (0.65, Paint.WithAlpha(light, 0)));
            c.Face.BorderBrush = Palette.B(p.CtrlStroke);
            c.Badge.Background = Palette.B(Paint.WithAlpha(light, 0.2));
            Colour(c.Icon, deep);
            Colour(c.Mark, Paint.WithAlpha(light, 0.25));
            c.Name.Foreground = Palette.B(p.Text);
            c.Desc.Foreground = Palette.B(p.Text3);
        }
        if (c.Picture != null) c.Picture.Opacity = selected ? 1 : 0.6;
        AutomationProperties.SetItemStatus(c.Button, selected ? "Selected" : "");
    }

    static void ShowToggle(ToggleButton b, IconParts icon, bool on, Palette p)
    {
        b.IsChecked = on;
        Colour(icon, on ? p.OnAccent : p.Text);
    }

    void ShowLouvre(FlowPanel panel, int pos, bool swing, string status, bool auto, Palette p)
    {
        panel.Status.Text = status;
        panel.Arc.Show(p, pos, swing, !swing && pos >= 0);
        ShowToggle(panel.Auto, panel.AutoIcon, auto, p);
        ShowToggle(panel.Swing!, panel.SwingIcon!, swing, p);
        // The sweep is dashed while swing is off and solid while it's on (dashes are in stroke widths).
        panel.SwingIcon!.Strokes[0].StrokeDashArray = swing ? null : [2.4 / 1.8, 2.2 / 1.8];
    }

    // ------------------------------------------------------------ changes

    void Power_Toggled(object sender, RoutedEventArgs e)
    {
        // Only when it differs: the switch can report a change made by Sync (for another unit) a moment later.
        if (!syncing && Unit?.Shown is { } st && PowerSwitch.IsOn != st.On) Unit.Set(Keys.Power, PowerSwitch.IsOn);
    }

    void ChangeTemp(int delta)
    {
        if (Unit?.Climate?.Target is { } target) Unit.Set(Keys.TargetTemp, target + delta * (int)dial.Step);
    }

    void ToggleFanAuto()
    {
        if (Unit?.Shown is not { } st) return;
        Unit.Set(Keys.FanSpeed, st.Text(Keys.FanSpeed) == "auto" ? lastFan.GetValueOrDefault(Unit.Id, "3") : "auto");
    }

    void ToggleSwing(string key)
    {
        if (Unit?.Shown?.Text(key) is not { } now) return;
        // Turning swing off goes back to the last fixed direction, or lets the unit choose.
        Unit.Set(key, now.StartsWith("swing") ? lastPosition.GetValueOrDefault(Unit.Id + key, "default") : "swing");
    }

    void Retry_Click(object sender, RoutedEventArgs e) => _ = Unit?.RefreshAsync();
}
