using System.Windows.Input;
using H.NotifyIcon;
using HomeControl.Core;
using Microsoft.UI.Xaml.Controls;

namespace HomeControl.Shell;

sealed class RelayCommand(Action run) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => run();
}

/// <summary>Notification-area icon: click opens the quick panel, double-click opens the app, right-click gives a menu of quick actions.</summary>
sealed class Tray : IDisposable
{
    readonly TaskbarIcon icon;
    /// <summary>The menu items that show a device's state. Sub: its submenu, when it has one. Power: when it can be switched.</summary>
    readonly List<(DeviceSession Device, MenuFlyoutSubItem? Sub, MenuFlyoutItem? Power)> live = [];
    readonly MenuFlyout menu = new();
    readonly App app;
    MenuFlyoutItem? musicItem;
    string builtFor = "";

    public bool IsCreated => icon.IsCreated;

    public Tray(App app)
    {
        this.app = app;
        icon = new TaskbarIcon
        {
            ToolTipText = AppInfo.Name,
            Icon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "tray.ico"), WinIntegration.SmallIconSize, WinIntegration.SmallIconSize),
            ContextMenuMode = ContextMenuMode.PopupMenu,
            ContextFlyout = menu,
            NoLeftClickDelay = true,
            LeftClickCommand = OnUi(app.OnTrayClick), // the panel allows for a second click itself
            DoubleClickCommand = OnUi(app.OpenFromTray),
        };
        Update();
        icon.ForceCreate(false); // false: don't put the app in Windows' efficiency mode (music sync needs the CPU)
        icon.TrayIcon.MessageWindow.MouseEventReceived += (_, e) =>
        {
            if (e.MouseEvent == H.NotifyIcon.Core.MouseEvent.IconLeftMouseDown) app.OnTrayPress();
        };

        app.Devices.Changed += Update;
        app.Devices.ListChanged += Update;
        app.Sync.Changed += Update;
        app.Updates.Changed += Update;
    }

    /// <summary>Tray clicks can arrive on the icon's message thread: run actions on the UI thread.</summary>
    RelayCommand OnUi(Action action) => new(() => app.UI.TryEnqueue(() => action()));

    /// <summary>What the menu is made of: the devices and what they can do (certain after their first read), and music sync.</summary>
    string Layout() => string.Join("|", app.Devices.Sessions.Select(d => d.Id + ":" + string.Join(",", d.Features.Select(f => f.Key)))) + (app.Sync.Light != null) + app.Updates.Release?.Version;

    /// <summary>The only light's power and scenes are right on the menu; every other device has a submenu of its own.</summary>
    void Build()
    {
        menu.Items.Clear();
        live.Clear();
        musicItem = null;
        menu.Items.Add(new MenuFlyoutItem { Text = "Open Home Control", Command = OnUi(app.Window.ShowAndFocus) });
        if (app.Devices.Sessions.Count == 0) menu.Items.Add(new MenuFlyoutItem { Text = "Add device…", Command = OnUi(() => app.Window.AddDevice()) });
        menu.Items.Add(new MenuFlyoutSeparator());

        var lights = app.Devices.Of(Kinds.Light).ToList();
        var single = lights.Count == 1 ? lights[0] : null;
        if (single != null) live.Add((single, null, AddActions(single, menu.Items)));
        if (app.Sync.Light != null)
        {
            musicItem = new MenuFlyoutItem { Command = OnUi(app.Sync.Toggle) };
            menu.Items.Add(musicItem);
        }
        Separate();

        foreach (var device in app.Devices.Sessions.Where(d => d != single))
        {
            var sub = new MenuFlyoutSubItem();
            var power = AddActions(device, sub.Items);
            if (sub.Items.Count > 0) sub.Items.Add(new MenuFlyoutSeparator());
            sub.Items.Add(new MenuFlyoutItem { Text = "More settings…", Command = OnUi(() => app.Window.ShowDevice(device)) });
            menu.Items.Add(sub);
            live.Add((device, sub, power));
        }
        Separate();
        if (app.Updates.Release is { } release)
            menu.Items.Add(new MenuFlyoutItem
            {
                Text = $"Update to {release.Version}",
                Command = OnUi(() => _ = app.Updates.UpdateAsync(toTray: !app.Window.AppWindow.IsVisible)),
            });
        menu.Items.Add(new MenuFlyoutItem { Text = "Quit", Command = OnUi(app.Quit) });
    }

    void Separate()
    {
        if (menu.Items[^1] is not MenuFlyoutSeparator) menu.Items.Add(new MenuFlyoutSeparator());
    }

    /// <summary>A device's quick actions. Returns its power item, or null when it can't be switched.</summary>
    MenuFlyoutItem? AddActions(DeviceSession device, IList<MenuFlyoutItemBase> items)
    {
        MenuFlyoutItem? power = null;
        if (device.Has(Keys.Power))
        {
            power = new MenuFlyoutItem { Command = OnUi(device.TogglePower) };
            items.Add(power);
        }
        if (device.Kind == Kinds.Light && LightScenes.For(device.Features) is { Count: > 0 } offered)
        {
            var scenes = new MenuFlyoutSubItem { Text = "Scenes" };
            foreach (var s in offered) scenes.Items.Add(new MenuFlyoutItem { Text = s.Name, Command = OnUi(() => device.Set(s.Command)) });
            items.Add(scenes);
        }
        if (device.Kind == Kinds.Climate && device.Has(Keys.TargetTemp)
            && device.Features.Find<ChoiceFeature>(Keys.Mode)?.Options.Any(o => o.Value == ClimateModes.Cool) == true)
            items.Add(new MenuFlyoutItem
            {
                Text = "Cool to 24 °C",
                Command = OnUi(() => device.Set(new Dictionary<string, object>
                {
                    [Keys.Power] = true, [Keys.Mode] = ClimateModes.Cool, [Keys.TargetTemp] = 24,
                })),
            });
        return power;
    }

    void Update()
    {
        if (Layout() is var layout && layout != builtFor)
        {
            builtFor = layout;
            Build();
        }
        if (musicItem != null) musicItem.Text = app.Sync.Running ? "Stop music sync" : "Start music sync";
        icon.ToolTipText = app.Devices.Of(Kinds.Light).ToList() is [{ Light: { } st }] ? $"{AppInfo.Name} · Light: {st.Describe()}" : AppInfo.Name;
        foreach (var (device, sub, power) in live)
        {
            if (power != null) power.Text = device.Shown?.On == true ? "Turn off" : "Turn on";
            if (sub == null) continue;
            string? state = device.Kind switch
            {
                Kinds.Light => device.Light is { } l ? device.Has(Keys.Brightness) ? l.Describe() : l.On ? "On" : "Off" : null,
                Kinds.Climate => device.Climate?.Describe(),
                _ => power == null || device.Shown == null ? null : device.Shown.On ? "On" : "Off",
            };
            sub.Text = state == null ? device.Name : $"{device.Name} · {state}";
        }
    }

    /// <summary>The menu as text, for the self-test: "Scenes > Bright".</summary>
    public IEnumerable<string> Describe() => Describe(menu.Items, "");

    static IEnumerable<string> Describe(IEnumerable<MenuFlyoutItemBase> items, string path) => items.SelectMany(i => i switch
    {
        MenuFlyoutSubItem s => Describe(s.Items, path + s.Text + " > "),
        MenuFlyoutItem m => [path + m.Text],
        _ => [],
    });

    public void Dispose() => icon.Dispose();
}
