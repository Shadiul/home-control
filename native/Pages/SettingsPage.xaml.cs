using CommunityToolkit.WinUI.Controls;
using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using HomeControl.Shell;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HomeControl.Pages;

public sealed partial class SettingsPage : Page
{
    bool syncing;
    readonly List<(DeviceSession Device, SettingsExpander Row, Ellipse Dot, TextBlock Status)> rows = [];

    static App A => App.Instance!;

    static IEnumerable<DeviceSession> TuyaDevices => A.Devices.Sessions.Where(d => d.Record.Driver == TuyaDriver.DriverId);

    public SettingsPage()
    {
        syncing = true; // controls raise change events while the XAML loads

        InitializeComponent();

        syncing = false;
        foreach (var (code, label) in TuyaCloud.Regions)
            CloudRegion.Items.Add(new ComboBoxItem { Content = label, Tag = code });
        AboutExpander.Description = $"Version {AppInfo.Version} · WinUI 3 and the Windows App SDK";
        ConfigCard.Description = AppInfo.ConfigPath;
        Notice.Closed += (_, _) => Notice.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => Load();
        A.Devices.ListChanged += LoadDevices;
        A.Devices.Changed += UpdateStatus;
        ActualThemeChanged += (_, _) => UpdateStatus();
        Load();
    }

    static void Select(ComboBox box, string tag) =>
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag);

    static string? SelectedTag(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string;

    void Load()
    {
        syncing = true;
        var c = A.Config;
        Select(ConnBox, c.Connection);

        ShowConnection();

        Select(CloudRegion, c.Cloud.Region);
        CloudKey.Text = c.Cloud.ApiKey;
        CloudSecret.Password = "";
        CloudSecret.PlaceholderText = c.Cloud.ApiSecret.Length > 0 ? "Saved. Leave blank to keep it." : "Not set";

        Select(ThemeBox, c.Theme);
        TrayToggle.IsOn = c.CloseToTray;
        // The demo can't add itself to the startup list.
        StartupToggle.IsOn = !AppInfo.Demo && WinIntegration.StartupEnabled;
        StartupToggle.IsEnabled = !AppInfo.Demo;
        syncing = false;
        LoadDevices();
    }

    /// <summary>Describes the chosen connection, and what the Tuya Cloud account is for with it.</summary>
    void ShowConnection()
    {
        var c = A.Config;
        bool cloud = c.Cloud.ApiKey.Length > 0 && c.Cloud.ApiSecret.Length > 0;
        bool local = c.Connection == "local";
        ConnCard.Description = c.Connection switch
        {
            "local" => "Directly over your Wi-Fi. Tuya Cloud is never used to control them.",
            "cloud" => "Over the internet, through Tuya Cloud. Music sync still uses the home network.",
            _ => "Your Wi-Fi first, and Tuya Cloud when that fails",
        };

        // Tuya only gives out the local key through its cloud, so home network users need this once.
        string region = TuyaCloud.Regions.FirstOrDefault(r => r.Item1 == c.Cloud.Region).Item2 ?? c.Cloud.Region;
        string saved = $"{region} data centre · Access ID and secret saved";
        CloudExpander.Header = local ? "Get a light's local key" : "Tuya Cloud account";
        CloudExpander.Description = local
            ? "Contacts Tuya only when you click the button. Needed once, and again if you pair a light again."
            : cloud ? saved : "Not set up. Needed to control lights through Tuya Cloud and to get their local keys.";
    }

    /// <summary>One expandable row per device: its name, the details its brand needs, and Remove.</summary>
    void LoadDevices()
    {
        var open = rows.Where(r => r.Row.IsExpanded).Select(r => r.Device.Id).ToHashSet();
        DeviceList.Children.Clear();
        rows.Clear();
        foreach (var device in A.Devices.Sessions)
        {
            var dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
            var status = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            var row = new SettingsExpander
            {
                Header = device.Name, Description = Summary(device), HeaderIcon = DeviceLook.Icon(device.Kind), IsExpanded = open.Contains(device.Id),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { dot, status } },
            };

            var nameBox = new TextBox { Width = 220, Text = device.Record.Name, PlaceholderText = "For example, Bedroom" };
            AutomationProperties.SetName(nameBox, "Name");
            if (device.Driver.Details.Count > 0)
            {
                // One Save for the name and the details.
                nameBox.Width = 300;
                row.Items.Add(new SettingsCard { Header = "Name", Content = nameBox });
                AddDetails(row, device.Driver, device.Record, "Save", () =>
                {
                    if (!Save()) return;
                    device.Reconnect();
                    A.Devices.Rename(device, nameBox.Text); // also shows the new details everywhere
                    Notify(InfoBarSeverity.Success, "Saved", "Reconnecting with the new details.");
                });
            }
            else
            {
                var rename = new Button { Content = "Save", MinWidth = 80 };
                rename.Click += (_, _) =>
                {
                    if (nameBox.Text.Trim().Length == 0) return;
                    A.Devices.Rename(device, nameBox.Text);
                    Notify(InfoBarSeverity.Success, "Renamed", $"It's now called {device.Name}.");
                };
                row.Items.Add(new SettingsCard { Header = "Name", Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { nameBox, rename } } });
            }

            var remove = new Button { Content = "Remove" };
            remove.Click += async (_, _) =>
            {
                bool byHand = device.Driver.Details.Count > 0;
                if (byHand && !await ConfirmAsync($"Remove {device.Name}?", "Its details are deleted from this PC, including its key. You'd have to enter them again to add it back.", "Remove")) return;
                A.Devices.Remove(device);
                Notify(InfoBarSeverity.Informational, "Removed", $"{device.Name} was removed." + (byHand ? "" : " Use Find devices to add it again."));
            };
            row.Items.Add(new SettingsCard
            {
                Header = "Remove", Content = remove,
                Description = device.Driver.Details.Count > 0 ? "Deletes its details from this PC." : "Unpairs it. Find devices adds it back.",
            });
            DeviceList.Children.Add(row);
            rows.Add((device, row, dot, status));
        }
        NoDevicesCard.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LoadAddList();
        UpdateStatus();
    }

    /// <summary>"Tuya · 192.168.1.50 · local key saved", or with the MAC address when there's no key to enter.</summary>
    static string Summary(DeviceSession device)
    {
        var r = device.Record;
        var parts = new List<string> { device.Driver.Name, r.Address.Length > 0 ? r.Address : "no address yet" };
        foreach (var secret in device.Driver.Details.Where(f => f.Secret))
        {
            string name = char.ToLower(secret.Name[0]) + secret.Name[1..];
            parts.Add(r.GetDetail(secret.Key).Length > 0 ? name + " saved" : "no " + name);
        }
        if (device.Driver.Details.Count == 0 && r.HardwareId.Length > 0)
            parts.Add(r.HardwareId.Length == 12 ? string.Join(":", r.HardwareId.Chunk(2).Select(c => new string(c))) : r.HardwareId);
        return string.Join(" · ", parts);
    }

    /// <summary>The fields a brand asks for, and a button that checks them, puts them in the record and calls <paramref name="done"/>.</summary>
    void AddDetails(SettingsExpander row, IDeviceDriver driver, DeviceRecord record, string button, Action done)
    {
        var read = new List<(DetailField Field, Func<string> Value)>();
        foreach (var f in driver.Details)
        {
            string saved = record.GetDetail(f.Key);
            FrameworkElement box;
            if (f.Options.Count > 0)
            {
                var combo = new ComboBox { Width = 300 };
                foreach (var o in f.Options.Append(saved).Where(o => o.Length > 0).Distinct()) combo.Items.Add(o);
                combo.SelectedItem = saved.Length > 0 ? saved : f.Options[0];
                box = combo;
                read.Add((f, () => combo.SelectedItem as string ?? f.Options[0]));
            }
            else if (f.Secret)
            {
                var password = new PasswordBox { Width = 300, PlaceholderText = saved.Length > 0 ? "Saved. Leave blank to keep it." : "Not set" };
                box = password;
                read.Add((f, () => password.Password.Trim()));
            }
            else
            {
                var text = new TextBox { Width = 300, Text = saved };
                box = text;
                read.Add((f, () => text.Text.Trim()));
            }
            AutomationProperties.SetName(box, f.Name);
            var card = new SettingsCard { Header = f.Name, Content = box };
            if (f.Description.Length > 0) card.Description = f.Description;
            row.Items.Add(card);
        }
        var save = new Button { Content = button, Style = (Style)Application.Current.Resources["AccentButtonStyle"], MinWidth = 120 };
        save.Click += (_, _) =>
        {
            foreach (var (f, value) in read)
                if (f.Check(value()) is { } problem)
                {
                    Notify(InfoBarSeverity.Warning, "Check the " + (f.Name.StartsWith("IP") ? f.Name : char.ToLower(f.Name[0]) + f.Name[1..]), problem);
                    return;
                }
            foreach (var (f, value) in read)
                if (!f.Secret || value().Length > 0) record.SetDetail(f.Key, value());
            done();
        };
        row.Items.Add(new SettingsCard { Content = save });
    }

    /// <summary>Adding a device by entering its details, for the brands that allow it.</summary>
    void LoadAddList()
    {
        AddList.Children.Clear();
        foreach (var driver in A.Devices.Drivers)
        {
            if (driver.AddByHand is not { } kind) continue;
            string what = $"a {driver.Name} {(kind == Kinds.Light ? "light" : "device")}";
            var row = new SettingsExpander
            {
                Header = "Add " + what, Description = "Enter its details yourself", HeaderIcon = new FontIcon { Glyph = "" },
            };
            var nameBox = new TextBox { Width = 300, PlaceholderText = "For example, Bedroom light" };
            AutomationProperties.SetName(nameBox, "Name");
            row.Items.Add(new SettingsCard { Header = "Name", Content = nameBox });
            var record = new DeviceRecord { Driver = driver.Id, Kind = kind };
            AddDetails(row, driver, record, "Add", () =>
            {
                if (A.Devices.Sessions.Any(d => d.Record.Driver == driver.Id && d.Record.HardwareId == record.HardwareId))
                {
                    Notify(InfoBarSeverity.Warning, "Already added", "There's already a device with that ID. Change it in its own row.");
                    return;
                }
                record.Name = nameBox.Text.Trim();
                try
                {
                    A.Devices.Add(record);
                }
                catch (Exception ex)
                {
                    Notify(InfoBarSeverity.Error, "Couldn't save settings", ex.Message);
                    return;
                }
                Notify(InfoBarSeverity.Success, "Added", $"Connecting to {record.DisplayName}.");
            });
            AddList.Children.Add(row);
        }
    }

    /// <summary>The status dot and text on each device row.</summary>
    void UpdateStatus()
    {
        var p = Palette.For(this);
        foreach (var (device, row, dot, status) in rows)
        {
            dot.Fill = Palette.B(DeviceLook.Status(device.StatusKind, p));
            status.Text = device.StatusKind switch
            {
                "ok" => device.Shown?.Via == DeviceState.Cloud ? $"Connected · {device.Driver.Name} Cloud" : "Connected",
                "busy" => "Connecting…",
                "setup" => "Not set up",
                _ => "Not connected",
            };
            status.Foreground = Palette.B(p.Text2);
            row.Description = Summary(device); // an address or key can change by itself
        }
    }

    async void Find_Click(object sender, RoutedEventArgs e)
    {
        FindButton.IsEnabled = false;
        Busy.IsActive = true;
        try
        {
            string result = AppInfo.Demo
                ? "This is the demo, so it doesn't search the network. The sample devices are all there is."
                : (await A.Devices.FindAsync()).Describe(A.Devices);
            Notify(A.Devices.Sessions.Count > 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning, "Search finished", result);
        }
        catch (Exception ex)
        {
            Notify(InfoBarSeverity.Error, "Search failed", ex.Message);
        }
        finally
        {
            FindButton.IsEnabled = true;
            Busy.IsActive = false;
        }
    }

    async Task<bool> ConfirmAsync(string title, string text, string yes) => await new ContentDialog
    {
        Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        PrimaryButtonText = yes, CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close,
        XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
    }.ShowAsync() == ContentDialogResult.Primary;

    void Notify(InfoBarSeverity severity, string title, string message)
    {
        Notice.Severity = severity;
        Notice.Title = title;
        Notice.Message = message;
        Notice.IsOpen = true;
        Notice.Visibility = Visibility.Visible;
    }

    bool Save()
    {
        try
        {
            A.Config.Save();
            return true;
        }
        catch (Exception e)
        {
            Notify(InfoBarSeverity.Error, "Couldn't save settings", e.Message);
            return false;
        }
    }

    void Reconnect()
    {
        foreach (var d in TuyaDevices) d.Reconnect();
    }

    void Conn_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || SelectedTag(ConnBox) is not { } mode) return;
        A.Config.Connection = mode;
        ShowConnection();
        if (Save()) Reconnect();
    }

    async void Check_Click(object sender, RoutedEventArgs e)
    {
        CheckButton.IsEnabled = false;
        Busy.IsActive = true;
        try
        {
            var checkable = A.Devices.Sessions.Where(d => d.Link is IConnectionCheck && d.Kind == Kinds.Light).ToList();
            if (checkable.Count == 0)
            {
                Notify(InfoBarSeverity.Informational, "Nothing to check", "Only lights have a connection check, and there are none yet.");
                return;
            }
            // One after the other: each listens for its device's announcements.
            var results = new List<(string Device, List<CheckStep> Steps)>();
            foreach (var d in checkable) results.Add((d.Name, await Task.Run(() => ((IConnectionCheck)d.Link).CheckAsync())));
            LoadDevices(); // an address may have been updated
            foreach (var d in checkable) _ = d.RefreshAsync();
            await ShowCheckAsync(results);
        }
        catch (Exception ex)
        {
            Notify(InfoBarSeverity.Error, "Check failed", LedException.Friendly(ex));
        }
        finally
        {
            CheckButton.IsEnabled = true;
            Busy.IsActive = false;
        }
    }

    async Task ShowCheckAsync(List<(string Device, List<CheckStep> Steps)> results)
    {
        var list = new StackPanel { Spacing = 14, MinWidth = 380 };
        foreach (var (device, steps) in results)
        {
            if (results.Count > 1) list.Children.Add(new TextBlock { Text = device, Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"] });
            foreach (var s in steps) list.Children.Add(CheckRow(s));
        }
        var dialog = new ContentDialog
        {
            Title = "Connection check",
            Content = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
        };
        await dialog.ShowAsync();
    }

    static Grid CheckRow(CheckStep s)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = new FontIcon
        {
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0),
            Glyph = s.Ok switch { true => "", false => "", _ => "" },
            Foreground = (Brush)Application.Current.Resources[s.Ok switch
            {
                true => "SystemFillColorSuccessBrush",
                false => "SystemFillColorCriticalBrush",
                _ => "TextFillColorSecondaryBrush",
            }],
        };
        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(new TextBlock { Text = s.Title, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        text.Children.Add(new TextBlock { Text = s.Detail, TextWrapping = TextWrapping.Wrap,
                                          Style = (Style)Application.Current.Resources["SecondaryText"] });
        Grid.SetColumn(text, 1);
        row.Children.Add(icon);
        row.Children.Add(text);
        return row;
    }

    bool StoreCloud()
    {
        var c = A.Config.Cloud;
        c.Region = SelectedTag(CloudRegion) ?? "eu";
        c.ApiKey = CloudKey.Text.Trim();
        if (CloudSecret.Password.Trim().Length > 0) c.ApiSecret = CloudSecret.Password.Trim();
        return Save();
    }

    void SaveCloud_Click(object sender, RoutedEventArgs e)
    {
        if (!StoreCloud()) return;
        Reconnect();
        Load();
        Notify(InfoBarSeverity.Success, "Saved", "Tuya Cloud details saved.");
    }

    async void FetchKey_Click(object sender, RoutedEventArgs e)
    {
        if (!StoreCloud()) return;
        CloudBusy.IsActive = true;
        try
        {
            if (AppInfo.Demo) throw new LedException("This is the demo: there's no Tuya Cloud account to ask.");
            var lights = TuyaDevices.Where(d => d.Link is TuyaLight).ToList();
            if (lights.Count == 0) throw new LedException("Add the light first, under Devices. Its device ID and IP address are enough.");
            var got = new List<string>();
            var failed = new List<string>();
            foreach (var d in lights)
            {
                try
                {
                    await Task.Run(() => ((TuyaLight)d.Link).FetchKeyFromCloudAsync());
                    got.Add(d.Name);
                    _ = d.RefreshAsync();
                }
                catch (Exception ex) when (lights.Count > 1)
                {
                    failed.Add($"{d.Name}: {LedException.Friendly(ex)}"); // the other lights may still work
                }
            }
            LoadDevices();
            if (got.Count == 0) throw new LedException(string.Join(" ", failed));
            Notify(failed.Count == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning, got.Count == 1 ? "Got the local key" : "Got the local keys",
                   $"Saved for {string.Join(", ", got)}. Home network control is ready." + (failed.Count > 0 ? " Failed for " + string.Join(" ", failed) : ""));
        }
        catch (Exception ex)
        {
            Notify(InfoBarSeverity.Error, "Couldn't get the local key", LedException.Friendly(ex));
        }
        finally
        {
            CloudBusy.IsActive = false;
        }
    }

    void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || SelectedTag(ThemeBox) is not { } theme) return;
        A.Config.Theme = theme;
        Save();
        A.Window.ApplyTheme(theme);
    }

    void Tray_Toggled(object sender, RoutedEventArgs e)
    {
        if (syncing) return;
        A.Config.CloseToTray = TrayToggle.IsOn;
        Save();
    }

    void Startup_Toggled(object sender, RoutedEventArgs e)
    {
        if (syncing) return;
        try
        {
            WinIntegration.SetStartup(StartupToggle.IsOn);
        }
        catch (Exception ex)
        {
            Notify(InfoBarSeverity.Error, "Couldn't change the startup setting", ex.Message);
            syncing = true;
            StartupToggle.IsOn = WinIntegration.StartupEnabled;
            syncing = false;
        }
    }

    void OpenConfig_Click(object sender, RoutedEventArgs e) => WinIntegration.OpenFolder(AppInfo.ConfigDir);

    public void ExpandAllForScreenshot()
    {
        CloudExpander.IsExpanded = true;
        foreach (var r in rows) r.Row.IsExpanded = true;
        AboutExpander.IsExpanded = true;
    }
}
