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
        A.Updates.Changed += ShowUpdate;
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
        AutoUpdateToggle.IsOn = c.Updates.Auto;
        ShowUpdate();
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
                AddDetails(row, device, () =>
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

            if (device.Driver.PairingChangesId)
            {
                var again = new Button { Content = "Reconnect" };
                again.Click += (_, _) => A.Window.AddDevice(device);
                row.Items.Add(new SettingsCard
                {
                    Header = "Paired it again, or no key yet?", Content = again,
                    Description = $"Pairing it again in the {device.Driver.Name} app gives it a new ID and key. This finds them.",
                });
            }

            var remove = new Button { Content = "Remove" };
            remove.Click += async (_, _) =>
            {
                bool byHand = device.Driver.Details.Count > 0;
                if (byHand && !await ConfirmAsync($"Remove {device.Name}?", "Its details are deleted from this PC, including its key. You'd need its key again to add it back.", "Remove")) return;
                A.Devices.Remove(device);
                Notify(InfoBarSeverity.Informational, "Removed", $"{device.Name} was removed." + (byHand ? "" : " Use Add device to bring it back."));
            };
            row.Items.Add(new SettingsCard
            {
                Header = "Remove", Content = remove,
                Description = device.Driver.Details.Count > 0 ? "Deletes its details from this PC." : "Unpairs it. Add device brings it back.",
            });
            DeviceList.Children.Add(row);
            rows.Add((device, row, dot, status));
        }
        NoDevicesCard.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatus();
    }

    /// <summary>"Tuya · 192.168.1.50 · local key saved", or with the MAC address when there's no key to enter.</summary>
    static string Summary(DeviceSession device)
    {
        var r = device.Record;
        var parts = new List<string> { device.Driver.Name, r.Address.Length > 0 ? r.Address : "no address yet" };
        foreach (var secret in device.Driver.Details.Where(f => f.Secret))
        {
            string name = DetailBox.Lower(secret.Name);
            parts.Add(r.GetDetail(secret.Key).Length > 0 ? name + " saved" : "no " + name);
        }
        if (device.Driver.Details.Count == 0 && r.HardwareId.Length > 0)
            parts.Add(r.HardwareId.Length == 12 ? string.Join(":", r.HardwareId.Chunk(2).Select(c => new string(c))) : r.HardwareId);
        return string.Join(" · ", parts);
    }

    /// <summary>The fields a brand asks for, and a Save button that checks them, stores them and calls <paramref name="done"/>.</summary>
    void AddDetails(SettingsExpander row, DeviceSession device, Action done)
    {
        var boxes = device.Driver.Details.Select(f => new DetailBox(f, device.Record.GetDetail(f.Key))).ToList();
        foreach (var b in boxes)
        {
            b.Input.Width = 300;
            var card = new SettingsCard { Header = b.Field.Name, Content = b.Input };
            if (b.Field.Description.Length > 0) card.Description = b.Field.Description;
            row.Items.Add(card);
        }
        var save = new Button { Content = "Save", Style = (Style)Application.Current.Resources["AccentButtonStyle"], MinWidth = 120 };
        save.Click += (_, _) =>
        {
            foreach (var b in boxes)
                if (b.Field.Check(b.Value) is { } problem) // a key can be saved later
                {
                    Notify(InfoBarSeverity.Warning, "Check the " + DetailBox.Lower(b.Field.Name), problem);
                    return;
                }
            foreach (var b in boxes) b.Store(device.Record.SetDetail);
            done();
        };
        row.Items.Add(new SettingsCard { Content = save });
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

    void Add_Click(object sender, RoutedEventArgs e) => A.Window.AddDevice();

    async Task<bool> ConfirmAsync(string title, string text, string yes) => await new ContentDialog
    {
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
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
            var checkable = A.Devices.Sessions.Where(d => d.Link is IConnectionCheck).ToList();
            if (checkable.Count == 0)
            {
                Notify(InfoBarSeverity.Informational, "Nothing to check", "There are no devices yet. Use Add device.");
                return;
            }
            // Brands side by side, but one device of a brand after the other: they listen for the same announcements.
            var results = new Dictionary<DeviceSession, List<CheckStep>>();
            await Task.WhenAll(checkable.GroupBy(d => d.Driver).Select(async brand =>
            {
                foreach (var d in brand) results[d] = await Task.Run(() => ((IConnectionCheck)d.Link).CheckAsync());
            }));
            LoadDevices(); // an address may have been updated
            foreach (var d in checkable) _ = d.RefreshAsync();
            await ShowCheckAsync(checkable.Select(d => (d.Name, results[d])).ToList());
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
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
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
            if (lights.Count == 0) throw new LedException("Add the light first, with Add device.");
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

    // ------------------------------------------------------------ updates

    void ShowUpdate()
    {
        var u = A.Updates;
        bool downloading = u.Stage == UpdateStage.Downloading, busy = u.Busy;
        UpdateCard.Header = u.Release != null ? $"Home Control {u.Release.Version} is available" : $"Home Control {AppInfo.Version}";
        UpdateCard.Description = u.Stage switch
        {
            UpdateStage.Checking => "Looking for a new version…",
            UpdateStage.Downloading => $"Downloading, {u.Progress:P0}",
            UpdateStage.Installing => "Installing. Home Control closes and opens again by itself.",
            UpdateStage.Failed => u.Problem,
            UpdateStage.Available => u.CanInstall ? $"You have {AppInfo.Version}. The download is deleted once it's installed."
                                                  : $"You have {AppInfo.Version}, running without being installed. Download the new one from GitHub.",
            UpdateStage.Current => $"You have the newest version. Checked {When(u.Checked)}.",
            _ => "Updates come from the project's releases on GitHub.",
        };
        UpdateProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        UpdateProgress.IsIndeterminate = !downloading;
        UpdateProgress.Value = u.Progress;
        WhatsNewButton.Visibility = u.Release != null && !busy ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.Content = downloading ? "Cancel" : u.Release == null ? u.Stage == UpdateStage.Failed ? "Try again" : "Check for updates"
            : u.Stage == UpdateStage.Failed ? "Try again" : u.CanInstall ? "Update now" : "Get it on GitHub";
        UpdateButton.IsEnabled = !busy || downloading;
        UpdateButton.Style = (Style)Application.Current.Resources[u.Release != null && !busy ? "AccentButtonStyle" : "DefaultButtonStyle"];
    }

    static string When(DateTime? at) => at is not { } t ? "just now" : t.Date == DateTime.Today ? $"today at {t:t}" : $"on {t:d MMMM}";

    void Update_Click(object sender, RoutedEventArgs e)
    {
        var u = A.Updates;
        if (u.Stage == UpdateStage.Downloading) u.Cancel();
        else if (u.Release != null) _ = u.UpdateAsync();
        else _ = u.CheckAsync();
    }

    void WhatsNew_Click(object sender, RoutedEventArgs e) => A.Updates.OpenPage();

    void AutoUpdate_Toggled(object sender, RoutedEventArgs e)
    {
        if (syncing) return;
        A.Config.Updates.Auto = AutoUpdateToggle.IsOn;
        Save();
    }

    void OpenConfig_Click(object sender, RoutedEventArgs e) => WinIntegration.OpenFolder(AppInfo.ConfigDir);

    public void ExpandAllForScreenshot()
    {
        CloudExpander.IsExpanded = true;
        foreach (var r in rows) r.Row.IsExpanded = true;
        AboutExpander.IsExpanded = true;
    }
}
