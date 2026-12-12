using HomeControl.Art;
using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HomeControl.Controls;

/// <summary>Icons and colours for kinds of device and for air conditioner modes, shared by every screen.</summary>
public static class DeviceLook
{
    /// <summary>Line icons on a 24 × 24 grid.</summary>
    public const string Bulb = "M9 18h6M10 21h4M12 3a6 6 0 0 0-3.6 10.8c.7.6 1.1 1.3 1.1 2.2v.5h5V16c0-.9.4-1.6 1.1-2.2A6 6 0 0 0 12 3z";
    public const string Snow = "M12 2.5v19M3.8 7.3l16.4 9.4M20.2 7.3 3.8 16.7M9.5 4.5 12 6l2.5-1.5M9.5 19.5 12 18l2.5 1.5";
    public const string Plug = "M9 3v5M15 3v5M6 8h12v3a6 6 0 0 1-12 0zM12 17v4";
    public const string Sun = "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM12 2.5v2M12 19.5v2M4.6 4.6 6 6M18 18l1.4 1.4M2.5 12h2M19.5 12h2M4.6 19.4 6 18M18 6l1.4-1.4";
    public const string Warmth = "M12 3a2 2 0 0 0-2 2v9.3a4 4 0 1 0 4 0V5a2 2 0 0 0-2-2zM12 17.5v-6";
    public const string Auto = "M20 12a8 8 0 0 1-14.3 4.9M4 12a8 8 0 0 1 14.3-4.9M18.5 3.5v3.6h-3.6M5.5 20.5v-3.6h3.6";
    public const string Fan = "M12 12c-1-4 0-8 3-8.5s3 4.5-3 8.5zM12 12c4-1 8 0 8.5 3s-4.5 3-8.5-3zM12 12c1 4 0 8-3 8.5s-3-4.5 3-8.5zM12 12c-4 1-8 0-8.5-3s4.5-3 8.5 3z";
    const string Drop = "M12 3.5s6 6.4 6 10.9a6 6 0 0 1-12 0c0-4.5 6-10.9 6-10.9z";
    const string Flame = "M12 3c.8 3.6 5 5.2 5 10a5 5 0 0 1-10 0c0-2.4 1.3-3.9 2.4-4.9.4 1.9 1.4 2.9 2.4 2.9-.2-3 .2-5.4.2-8z";

    /// <summary>The filled snowflake of the Climate page, for a PathIcon.</summary>
    public const string SnowflakeFilled = "F1 M8.62,8 L8.62,0.8 L7.38,0.8 L7.38,8 Z M8.4,3.22 L6.41,1.55 L5.61,2.51 L7.6,4.18 Z M8.4,4.18 L10.39,2.51 L9.59,1.55 L7.6,3.22 Z M8.31,8.54 L14.55,4.94 L13.92,3.86 L7.69,7.46 Z M12.34,5.96 L12.79,3.4 L11.56,3.18 L11.11,5.74 Z M11.51,6.44 L13.95,7.33 L14.38,6.15 L11.94,5.26 Z M7.69,8.54 L13.92,12.14 L14.55,11.06 L8.31,7.46 Z M11.94,10.74 L14.38,9.85 L13.95,8.67 L11.51,9.56 Z M11.11,10.26 L11.56,12.82 L12.79,12.6 L12.34,10.04 Z M7.38,8 L7.38,15.2 L8.62,15.2 L8.62,8 Z M7.6,12.78 L9.59,14.45 L10.39,13.49 L8.4,11.82 Z M7.6,11.82 L5.61,13.49 L6.41,14.45 L8.4,12.78 Z M7.69,7.46 L1.45,11.06 L2.08,12.14 L8.31,8.54 Z M3.66,10.04 L3.21,12.6 L4.44,12.82 L4.89,10.26 Z M4.49,9.56 L2.05,8.67 L1.62,9.85 L4.06,10.74 Z M8.31,7.46 L2.08,3.86 L1.45,4.94 L7.69,8.54 Z M4.06,5.26 L1.62,6.15 L2.05,7.33 L4.49,6.44 Z M4.89,5.74 L4.44,3.18 L3.21,3.4 L3.66,5.96 Z";

    public static string LineIcon(string kind) => kind switch { Kinds.Light => Bulb, Kinds.Climate => Snow, _ => Plug };

    /// <summary>The icon of a kind of device, for a card's badge or a settings row.</summary>
    public static IconElement Icon(string kind) => kind switch
    {
        Kinds.Light => new FontIcon { Glyph = "\uEA80", FontSize = 18 },
        Kinds.Climate => new PathIcon { Data = Draw.Geo(SnowflakeFilled), Width = 16, Height = 16 },
        _ => new FontIcon { Glyph = "\uE957", FontSize = 18 },
    };

    /// <summary>An air conditioner mode: icon, what it does, deep and light colour for its card, and its colour on a small tile.</summary>
    public sealed record ModeLook(string Icon, string Description, uint Deep, uint Light, uint Tile);

    static readonly Dictionary<string, ModeLook> Modes = new()
    {
        [ClimateModes.Auto] = new(Auto, "Picks cool or heat for you", 0x6A4FE0, 0xA992FF, 0x0F8A7E),
        [ClimateModes.Cool] = new(Snow, "Cools to the target", 0x1569C7, 0x5CB8FF, 0x2F7FD8),
        [ClimateModes.Dry] = new(Drop, "Removes humidity", 0x0B8578, 0x4FD1BF, 0x1C8FB0),
        [ClimateModes.Fan] = new(Fan, "Moves air, no cooling", 0x2F8A45, 0x8CD27A, 0x5A6B7D),
        [ClimateModes.Heat] = new(Flame, "Warms to the target", 0xC94A0C, 0xFFA35C, 0xD9622B),
    };

    /// <summary>A mode's look. Modes only one brand has get a plain one.</summary>
    public static ModeLook Mode(string mode) => Modes.GetValueOrDefault(mode) ?? new(Auto, "", 0x4C5BD4, 0x9AA5FF, 0x4C5BD4);

    /// <summary>The picture of a mode in Assets\Art, or null for one only some brand has.</summary>
    public static string? ModePicture(string mode) => Modes.ContainsKey(mode) ? "mode-" + mode : null;

    /// <summary>The picture of a kind of device. Others are a plug when all they do is switch, a sensor when they only measure.</summary>
    public static string Picture(string kind, IReadOnlyList<Feature>? features = null) => kind switch
    {
        Kinds.Light => "bulb",
        Kinds.Climate => "ac",
        _ when features == null => "plug",
        _ when !features.Has(Keys.Power) => "sensor",
        _ when features.All(f => f.Key == Keys.Power || f is SensorFeature) => "plug",
        _ => "hub",
    };

    /// <summary>The colour of a status dot.</summary>
    public static Color Status(string kind, Palette p) => kind switch
    {
        "ok" => p.Dark ? Paint.Hex(0x6CCB5F) : Paint.Hex(0x0F7B0F),
        "error" => p.Dark ? Paint.Hex(0xFF99A4) : Paint.Hex(0xC42B1C),
        "busy" => p.Dark ? Paint.Hex(0xFCE100) : Paint.Hex(0x9D5D00),
        _ => p.Text3,
    };

    /// <summary>"3 of 4 devices connected", for Home and the quick panel.</summary>
    public static (string Text, bool All, bool Waiting) Connected(IReadOnlyList<DeviceSession> devices, string all)
    {
        int total = devices.Count, ok = devices.Count(d => d.StatusKind == "ok");
        bool waiting = devices.Any(d => d.StatusKind == "busy");
        return (total == 0 ? "No devices yet" : ok == total ? all : waiting ? "Connecting…" : $"{ok} of {total} devices connected",
                total > 0 && ok == total, waiting);
    }
}

/// <summary>
/// The devices of one page as tabs, with Rename beside them. Scrolls sideways when there are more than fit.
/// </summary>
public sealed partial class DeviceTabs : UserControl
{
    readonly SelectorBar bar = new();
    readonly TextBox nameBox = new() { Header = "Name", PlaceholderText = "For example, Bedroom" };
    readonly Flyout flyout = new();
    bool building;

    /// <summary>Hides the tabs when there's only one device (the page names it elsewhere).</summary>
    public bool HideWhenSingle { get; set; }

    public DeviceSession? Current { get; private set; }

    /// <summary>Another device was picked, or the list changed.</summary>
    public event Action? Changed;

    public DeviceTabs()
    {
        AutomationProperties.SetName(bar, "Device");
        var rename = new Button
        {
            Background = Paint.Brush(0, 0), BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 10, 6),
            VerticalAlignment = VerticalAlignment.Center, Flyout = flyout,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { new FontIcon { Glyph = "\uE70F", FontSize = 13 }, new TextBlock { Text = "Rename", FontSize = 13 } },
            },
        };
        // The accent text colour for the page's own theme, which can differ from Windows'.
        void Tint() => rename.Foreground = Palette.B((Color)Application.Current.Resources[ActualTheme == ElementTheme.Dark ? "SystemAccentColorLight3" : "SystemAccentColorDark2"]);
        ActualThemeChanged += (_, _) => Tint();
        Loaded += (_, _) => Tint();
        var save = new Button
        {
            Content = "Save", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 96,
        };
        save.Click += (_, _) => Save();
        nameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) Save();
        };
        flyout.Content = new StackPanel { Spacing = 12, Width = 260, Children = { nameBox, save } };
        flyout.Opening += (_, _) =>
        {
            nameBox.Text = Current?.Record.Name ?? "";
            nameBox.SelectAll();
        };
        bar.SelectionChanged += (_, _) =>
        {
            if (building) return;
            Current = bar.SelectedItem?.Tag as DeviceSession;
            Changed?.Invoke();
        };
        var scroller = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { bar, rename } },
        };
        Sideways(scroller);
        Content = scroller;
    }

    /// <summary>Lets the mouse wheel scroll a row of tabs sideways.</summary>
    public static void Sideways(ScrollViewer scroller) => scroller.PointerWheelChanged += (_, e) =>
    {
        if (scroller.ScrollableWidth <= 0) return;
        scroller.ChangeView(scroller.HorizontalOffset - e.GetCurrentPoint(scroller).Properties.MouseWheelDelta, null, null);
        e.Handled = true;
    };

    void Save()
    {
        if (Current is { } d && nameBox.Text.Trim().Length > 0) App.Instance!.Devices.Rename(d, nameBox.Text);
        flyout.Hide();
    }

    /// <summary>Shows these devices, keeping the picked one when it's still there.</summary>
    public void Build(IEnumerable<DeviceSession> devices)
    {
        var list = devices.ToList();
        building = true;
        bar.Items.Clear();
        foreach (var d in list) bar.Items.Add(new SelectorBarItem { Text = d.Name, Tag = d });
        Current = list.FirstOrDefault(d => d == Current) ?? list.FirstOrDefault();
        bar.SelectedItem = bar.Items.FirstOrDefault(i => i.Tag == Current);
        building = false;
        Visibility = list.Count > (HideWhenSingle ? 1 : 0) ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke();
    }

    public void Select(DeviceSession device)
    {
        if (bar.Items.FirstOrDefault(i => i.Tag == device) is not { } item) return;
        bar.SelectedItem = item;
        item.StartBringIntoView();
    }
}

/// <summary>A page that shows one device at a time.</summary>
public interface IDevicePage
{
    void Select(DeviceSession device);
}
