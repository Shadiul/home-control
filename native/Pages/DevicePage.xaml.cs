using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace HomeControl.Pages;

/// <summary>Any device that's neither a light nor an air conditioner: a page made entirely from its features.</summary>
public sealed partial class DevicePage : Page, IDevicePage
{
    static DeviceHub Hub => App.Instance!.Devices;

    readonly Path[] icon;
    bool syncing;

    public DevicePage()
    {
        syncing = true; // controls raise change events while the XAML loads
        InitializeComponent();
        var (box, strokes) = Draw.LineIcon(DeviceLook.Plug, 28, 1.6);
        icon = strokes;
        Badge.Child = box;
        syncing = false;

        Tabs.Changed += Sync;
        Hub.ListChanged += BuildTabs;
        Hub.Changed += Sync;
        ActualThemeChanged += (_, _) => Sync();
        Loaded += (_, _) => Sync();
        BuildTabs();
    }

    void BuildTabs() => Tabs.Build(Hub.Sessions.Where(s => s.Kind is not (Kinds.Light or Kinds.Climate)));

    public void Select(DeviceSession device) => Tabs.Select(device);

    void Sync()
    {
        if (Tabs.Current is not { } device) return;
        syncing = true;
        try
        {
            var p = Palette.For(this);
            var st = device.Shown;
            bool on = st?.On == true;
            NameText.Text = device.Name;
            StatusDot.Fill = Palette.B(DeviceLook.Status(device.StatusKind, p));
            StatusText.Text = device.StatusKind == "error" ? "Not connected" : device.StatusText;
            ErrorBar.IsOpen = device.StatusKind == "error";
            ErrorBar.Visibility = ErrorBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
            ErrorBar.Message = device.StatusText;

            PowerPanel.Visibility = device.Has(Keys.Power) ? Visibility.Visible : Visibility.Collapsed;
            PowerSwitch.IsEnabled = st != null;
            PowerSwitch.IsOn = on;
            VisualStateManager.GoToState(PowerSwitch, on ? "On" : "Off", false); // after a theme change it can keep showing the old state
            PowerText.Text = st == null ? "" : on ? "On" : "Off";
            Badge.Background = Palette.B(on ? p.Accent : p.Dark ? Paint.Hex(0x383838) : Paint.Hex(0xEFEFEF));
            Draw.Tint(icon, on ? p.OnAccent : p.Text2);

            Cards.Show(device, device.Features.Where(f => f.Key != Keys.Power).ToList(), p);
        }
        finally
        {
            syncing = false;
        }
    }

    void Power_Toggled(object sender, RoutedEventArgs e)
    {
        // Only when it differs from the device: Sync sets the switch too.
        if (!syncing && Tabs.Current is { Shown: { } st } device && PowerSwitch.IsOn != st.On) device.Set(Keys.Power, PowerSwitch.IsOn);
    }

    void Retry_Click(object sender, RoutedEventArgs e) => Tabs.Current?.Reconnect();
}
