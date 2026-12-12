using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using HomeControl.Music;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;
using Windows.UI;

namespace HomeControl.Pages;

/// <summary>
/// Home: a banner with the house and the day, house-wide scenes, and an immersive card per device with its
/// main control on it (see HomeCards.cs), plus one for music sync. It's all made from the devices there are.
/// </summary>
public sealed partial class HomePage : Page
{
    static DeviceHub Hub => App.Instance!.Devices;
    static MusicSync Sync => App.Instance!.Sync;
    static UpdateService Updates => App.Instance!.Updates;

    // ------------------------------------------------------------ scenes

    /// <summary>A scene's picture: its colour, the room's, and the shapes on an 80 × 58 grid.</summary>
    sealed record SceneArt(uint Colour, uint Room, string Light, string Soft, string Fill, string Line);

    static readonly Dictionary<string, SceneArt> Pictures = new()
    {
        ["Cool down"] = new(0x3A9EE8, 0x163A63,
            "M24 22 L6 56 H62 L46 22 Z", "M2 56h76v2H2z", "M14 8h52a4 4 0 0 1 4 4v6a4 4 0 0 1-4 4H14a4 4 0 0 1-4-4v-6a4 4 0 0 1 4-4z",
            "M26 28v14M40 28v18M54 28v14 M36 38l4 4 4-4"),
        ["Movie"] = new(0x3E6FE0, 0x141B33,
            "M17 6h46v27H17z", "M14 3h52v33H14z", "M37 13v13l11-6.5z M36 36h8v3h-8z M29 39h22v2H29z M8 49a6 6 0 0 1 6-6h52a6 6 0 0 1 6 6v8H8z", ""),
        ["Sleep"] = new(0xF2802E, 0x2A1A12,
            "M64 36 L56 50 H74 Z", "M6 42h56v8H6z M6 32h8v18H6z M18 36h14v6H18z",
            "M54 2a10 10 0 1 0 10 14a8 8 0 1 1-10-14z M22 6l1.4 3 3 1.4-3 1.4-1.4 3-1.4-3-3-1.4 3-1.4z M8 50h3v4H8z M57 50h3v4h-3z", "M4 55h72"),
        ["All off"] = new(0x8A8F98, 0x1C1E22,
            "", "M6 54h68v2H6z M16 22h20v16H16z M44 22h20v16H44z", "M40 12a14 14 0 1 0 0.1 0z", "M40 6v12 M32 11a12 12 0 1 0 16 0"),
    };

    readonly List<(HomeScene Scene, string Description, Border Ring)> sceneButtons = [];
    HomeScene? activeScene;
    string? scenesFor; // what the scene cards were made for

    readonly List<HomeCard> cards = [];
    MusicCard? musicCard;

    public HomePage()
    {
        InitializeComponent();
        BuildDevices();

        Loaded += (_, _) =>
        {
            Hub.Changed += Refresh;
            Hub.ListChanged += BuildDevices;
            Sync.Changed += Refresh;
            Sync.Frame += OnMusicFrame;
            Updates.Changed += ShowUpdate;
            BuildDevices();
            ShowUpdate();
        };
        Unloaded += (_, _) =>
        {
            Hub.Changed -= Refresh;
            Hub.ListChanged -= BuildDevices;
            Sync.Changed -= Refresh;
            Sync.Frame -= OnMusicFrame;
            Updates.Changed -= ShowUpdate;
        };
    }

    void BuildDevices()
    {
        cards.Clear();
        DeviceGrid.Children.Clear();
        musicCard = null;
        foreach (var device in Hub.Sessions) cards.Add(HomeCard.For(device));
        if (Sync.Light != null) cards.Add(musicCard = new MusicCard());
        foreach (var card in cards)
        {
            card.Used += ClearScene;
            DeviceGrid.Children.Add(card.Card);
        }
        bool empty = Hub.Sessions.Count == 0;
        EmptyCard.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (App.Instance!.Config.LoadError is { } e)
        {
            EmptyTitle.Text = "Couldn't read your settings";
            EmptyText.Text = $"{e}. Quit Home Control and open it again. Nothing in the file was changed.";
            FirstButton.Visibility = Visibility.Collapsed;
        }
        // The empty home has its own button, and nothing can be saved while the settings can't be read.
        AddButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        Refresh();
    }

    void Refresh()
    {
        // Whether a light can follow music is only certain after its first read.
        if ((Sync.Light != null) != (musicCard != null))
        {
            BuildDevices();
            return;
        }
        BuildScenes();
        UpdateHero();
        foreach (var card in cards) card.Update();
    }

    void OnMusicFrame(MusicFrame f) => musicCard?.OnFrame(f);

    // ------------------------------------------------------------ updates

    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    void ShowUpdate()
    {
        var u = Updates;
        bool updated = u.UpdatedFrom.Length > 0, offer = u.Release != null && (!u.Dismissed || u.Stage is UpdateStage.Downloading or UpdateStage.Installing);
        UpdateBar.Visibility = Show(updated || offer);
        UpdateBar.IsOpen = updated || offer;
        if (!updated && !offer) return;

        bool failed = offer && u.Stage == UpdateStage.Failed, working = offer && u.Stage is UpdateStage.Downloading or UpdateStage.Installing;
        UpdateBar.Severity = failed ? InfoBarSeverity.Error : offer ? InfoBarSeverity.Informational : InfoBarSeverity.Success;
        UpdateBar.Title = offer ? $"Home Control {u.Release!.Version} is available" : $"Updated to {AppInfo.Version}";
        UpdateBar.Message = !offer ? "Your devices and settings are as you left them." : u.Stage switch
        {
            UpdateStage.Downloading => $"Downloading, {u.Progress:P0}",
            UpdateStage.Installing => "Installing. Home Control closes and opens again by itself.",
            UpdateStage.Failed => u.Problem,
            _ => u.CanInstall ? $"You have {AppInfo.Version}. Updating takes about a minute and keeps your settings."
                              : $"You have {AppInfo.Version}, running without being installed. Download the new one from GitHub.",
        };
        UpdateBar.IsClosable = !working;
        UpdateProgress.Visibility = Show(working);
        UpdateProgress.IsIndeterminate = u.Stage == UpdateStage.Installing;
        UpdateProgress.Value = u.Progress;
        UpdateButton.Visibility = Show(offer && !working);
        UpdateButton.Content = failed ? "Try again" : u.CanInstall ? "Update now" : "Get it on GitHub";
        CancelUpdateButton.Visibility = Show(u.Stage == UpdateStage.Downloading);
        WhatsNewButton.Visibility = Show(!working);
    }

    void Update_Click(object sender, RoutedEventArgs e) => _ = Updates.UpdateAsync();

    void CancelUpdate_Click(object sender, RoutedEventArgs e) => Updates.Cancel();

    void WhatsNew_Click(object sender, RoutedEventArgs e) => Updates.OpenPage();

    void UpdateBar_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (args.Reason != InfoBarCloseReason.CloseButton) return;
        if (Updates.UpdatedFrom.Length > 0 && Updates.Release == null) Updates.DismissUpdated();
        else Updates.Dismiss();
    }

    void Add_Click(object sender, RoutedEventArgs e) => App.Instance!.Window.AddDevice();

    // ------------------------------------------------------------ banner

    void UpdateHero()
    {
        var now = DateTime.Now;
        DateText.Text = now.ToString("dddd, d MMMM");
        int h = now.Hour;
        bool night = h < 6 || h >= 18;
        GreetingText.Text = h < 5 ? "Good night" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
        // Morning: pale blue into gold. Afternoon: clear blue. Evening and night: deep blue into sunset.
        (uint a, uint b, uint c) sky = h is >= 5 and < 11 ? (0x2C6DB5u, 0x6FA9DEu, 0xE9B77Au)
                                     : h is >= 11 and < 17 ? (0x1E5BA6u, 0x3B86D2u, 0x86C3EEu)
                                     : (0x142A52u, 0x27508Fu, 0xC9825Au);
        HeroBrush.GradientStops[0].Color = Paint.Hex(sky.a);
        HeroBrush.GradientStops[1].Color = Paint.Hex(sky.b);
        HeroBrush.GradientStops[2].Color = Paint.Hex(sky.c);

        var lights = Hub.Of(Kinds.Light).ToList();
        var acs = Hub.Of(Kinds.Climate).ToList();
        var lit = lights.Where(l => l.Shown?.On == true).ToList();
        // The house window glows in the colour of the brightest light that's on.
        var shown = lit.Select(l => l.Light!).OrderByDescending(l => l.Level).FirstOrDefault();
        var colour = HomeCard.ColourOf(shown);
        bool anyAc = acs.Any(a => a.Shown?.On == true);
        House.Show(night, lit.Count > 0, colour, shown?.Level ?? 0, anyAc);
        AutomationProperties.SetName(House, $"Your home: light {(lit.Count > 0 ? "on" : "off")}, air conditioners {(anyAc ? "running" : "off")}");

        HeroChips.Children.Clear();
        var rooms = acs.Select(a => a.Climate?.Room).OfType<int>().ToList();
        if (rooms.Count > 0)
            HeroChips.Children.Add(HeroChip(rooms.Min() == rooms.Max() ? $"Inside {rooms.Min()} °C" : $"Inside {rooms.Min()}–{rooms.Max()} °C", Paint.Hex(0x9BD3FF)));
        if (lights.Count > 0)
            HeroChips.Children.Add(HeroChip(
                lights.Count > 1 ? lit.Count == 0 ? "Lights off" : lit.Count == lights.Count ? "All lights on" : $"{lit.Count} of {lights.Count} lights on"
                : shown == null ? "Light off" : lights[0].Has(Keys.Brightness) ? $"Light on · {(shown.IsColour ? shown.V : shown.Brightness)}%" : "Light on",
                shown != null ? colour : Paint.Hex(0xFFFFFF, 0x80)));
        int total = Hub.Sessions.Count;
        var (text, all, waiting) = DeviceLook.Connected(Hub.Sessions, total == 1 ? "1 device connected" : $"{total} devices connected");
        HeroChips.Children.Add(HeroChip(text, all ? Paint.Hex(0x6CCB5F) : waiting ? Paint.Hex(0xFFFFFF, 0x99) : Paint.Hex(0xFFC83D)));
    }

    static Border HeroChip(string text, Color dot) => new()
    {
        Height = 32, Padding = new Thickness(12, 0, 12, 0), CornerRadius = new CornerRadius(16),
        Background = Paint.Brush(0xFFFFFF, 0x29), BorderBrush = Paint.Brush(0xFFFFFF, 0x38), BorderThickness = new Thickness(1),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(dot), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = text, FontSize = 13, Foreground = Paint.Brush(0xFFFFFF) },
            },
        },
    };

    void Hero_SizeChanged(object sender, SizeChangedEventArgs e) =>
        House.Visibility = e.NewSize.Width < 560 ? Visibility.Collapsed : Visibility.Visible;

    // ------------------------------------------------------------ scenes

    static SceneDevice For(DeviceSession s) => new(s.Kind, s.Features, s.Shown);

    /// <summary>A card per scene that does something to the devices there are.</summary>
    void BuildScenes()
    {
        var devices = Hub.Sessions.Select(For).ToList();
        var scenes = HomeScene.All.Select(s => (Scene: s, Text: s.Describe(devices, Sync.Light != null))).Where(s => s.Text.Length > 0).ToList();
        string key = string.Join("|", scenes.Select(s => s.Text));
        if (key == scenesFor) return;
        scenesFor = key;
        sceneButtons.Clear();
        SceneGrid.Children.Clear();
        foreach (var (scene, text) in scenes) SceneGrid.Children.Add(SceneButton(scene, text));
        ScenePanel.Visibility = scenes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSceneHint();
    }

    static void Apply(HomeScene scene)
    {
        if (scene.Name == "All off") Sync.Stop(restore: false);
        foreach (var device in Hub.Sessions)
            if (scene.ChangesFor(For(device)) is { } changes) device.Set(changes);
    }

    static Geometry? Geo(string data) =>
        string.IsNullOrWhiteSpace(data) ? null : (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data);

    UIElement SceneButton(HomeScene scene, string description)
    {
        var s = Pictures[scene.Name];
        var c = Paint.Hex(s.Colour);
        var art = new Canvas { Width = 80, Height = 58 };
        if (Geo(s.Light) is { } light) art.Children.Add(new Path { Data = light, Fill = new SolidColorBrush(Paint.WithAlpha(c, 0.6)) });
        if (Geo(s.Soft) is { } soft) art.Children.Add(new Path { Data = soft, Fill = Paint.Brush(0xFFFFFF, 0x4D) });
        if (Geo(s.Fill) is { } fill) art.Children.Add(new Path { Data = fill, Fill = Paint.Brush(0xFFFFFF, 0xEB) });
        if (Geo(s.Line) is { } line)
            art.Children.Add(new Path
            {
                Data = line, Stroke = Paint.Brush(0xFFFFFF, 0xD9), StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            });

        var hover = new Border { Background = Paint.Brush(0xFFFFFF, 0x14), Opacity = 0 };
        var face = new Grid
        {
            Height = 132, CornerRadius = new CornerRadius(14),
            Children =
            {
                new Border { Background = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0.33, 0), EndPoint = new Windows.Foundation.Point(0.67, 1),
                    GradientStops = { new GradientStop { Offset = 0, Color = Paint.Hex(s.Room) }, new GradientStop { Offset = 1, Color = Paint.Hex(0x0F1012) } },
                } },
                new Border { Background = new RadialGradientBrush
                {
                    Center = new Windows.Foundation.Point(0.78, 0.3), GradientOrigin = new Windows.Foundation.Point(0.78, 0.3), RadiusX = 0.8, RadiusY = 0.9,
                    GradientStops =
                    {
                        new GradientStop { Offset = 0, Color = Paint.WithAlpha(c, 0.67) },
                        new GradientStop { Offset = 0.45, Color = Paint.WithAlpha(c, 0.2) },
                        new GradientStop { Offset = 0.75, Color = Paint.WithAlpha(c, 0) },
                    },
                } },
                hover,
                new Viewbox { Width = 100, Height = 72, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                              Margin = new Thickness(0, 8, 10, 0), Child = art },
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 16, 14), Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = scene.Name, FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Paint.Brush(0xFFFFFF) },
                        new TextBlock { Text = description, FontSize = 12, Foreground = Paint.Brush(0xFFFFFF, 0xD9), TextWrapping = TextWrapping.Wrap },
                    },
                },
            },
        };
        var ring = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), Padding = new Thickness(2), Child = face };
        var button = new Button { Style = (Style)Application.Current.Resources["BareButton"], HorizontalAlignment = HorizontalAlignment.Stretch,
                                  HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(16), Content = ring };
        AutomationProperties.SetName(button, $"{scene.Name}: {description}");
        ToolTipService.SetToolTip(button, description);
        button.PointerEntered += (_, _) => hover.Opacity = 1;
        button.PointerExited += (_, _) => hover.Opacity = 0;
        button.Click += (_, _) =>
        {
            Apply(scene);
            activeScene = scene;
            UpdateSceneHint();
        };
        sceneButtons.Add((scene, description, ring));
        return button;
    }

    void UpdateSceneHint()
    {
        foreach (var (scene, _, ring) in sceneButtons)
            ring.BorderBrush = scene == activeScene
                ? (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"]
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        int lights = Hub.Of(Kinds.Light).Count();
        bool both = lights > 0 && Hub.Of(Kinds.Climate).Any();
        SceneHint.Text = sceneButtons.FirstOrDefault(b => b.Scene == activeScene).Description is { } text ? text + "."
            : both ? $"One tap sets the {(lights > 1 ? "lights" : "light")} and the air conditioners together." : "One tap sets everything.";
    }

    /// <summary>The user changed a device by hand: no scene is active any more.</summary>
    void ClearScene()
    {
        if (activeScene == null) return;
        activeScene = null;
        UpdateSceneHint();
    }
}
