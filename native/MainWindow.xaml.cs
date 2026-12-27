using System.Runtime.InteropServices.WindowsRuntime;
using HomeControl.Controls;
using HomeControl.Core;
using HomeControl.Pages;
using HomeControl.Shell;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace HomeControl;

public sealed partial class MainWindow : Window
{
    readonly IntPtr hwnd;

    public MainWindow()
    {
        InitializeComponent();
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico"));
        AppWindow.Title = AppInfo.Demo ? AppInfo.Name + " · Demo" : AppInfo.Name;
        TitleText.Text = AppWindow.Title;

        double scale = WinIntegration.GetDpiForWindow(hwnd) / 96.0;
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)(520 * scale);
            p.PreferredMinimumHeight = (int)(560 * scale);
        }
        var size = new SizeInt32((int)(1040 * scale), (int)(800 * scale));
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        size.Width = Math.Min(size.Width, area.Width);
        size.Height = Math.Min(size.Height, area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - size.Width) / 2,
                                              area.Y + (area.Height - size.Height) / 2, size.Width, size.Height));

        AppWindow.Closing += (_, e) => e.Cancel = App.Instance!.OnWindowClosing();
        Root.ActualThemeChanged += (_, _) => UpdateCaptionButtons();

        App.Instance!.Sync.Changed += () =>
            MusicBadge.Visibility = App.Instance.Sync.Running ? Visibility.Visible : Visibility.Collapsed;
        App.Instance.Devices.ListChanged += UpdateNav;
        App.Instance.Devices.Changed += UpdateNav; // what a light can do is only certain after its first read
        UpdateNav();

        App.Instance.Updates.Changed += ShowUpdateDot;

        ApplyTheme(App.Instance.Config.Theme);
        Nav.SelectedItem = HomeNav;
    }

    /// <summary>A dot on the Settings gear while a new version waits there.</summary>
    void ShowUpdateDot()
    {
        if (Nav.SettingsItem is not NavigationViewItem settings) return;
        settings.InfoBadge = App.Instance!.Updates.Release != null ? new InfoBadge { Style = (Style)Application.Current.Resources["AttentionDotInfoBadgeStyle"] } : null;
    }

    /// <summary>A page for each kind of device there is, and Music sync when a light can follow it.</summary>
    void UpdateNav()
    {
        var hub = App.Instance!.Devices;
        int lights = hub.Of(Kinds.Light).Count(), acs = hub.Of(Kinds.Climate).Count();
        static void Set(NavigationViewItem item, bool shown) => item.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        Set(LightNav, lights > 0);
        Set(AcNav, acs > 0);
        Set(OtherNav, hub.Sessions.Count > lights + acs);
        Set(MusicNav, App.Instance.Sync.Light != null);
        LightNav.Content = lights > 1 ? "Lights" : "Light";
        if (Nav.SelectedItem is NavigationViewItem { Visibility: Visibility.Collapsed }) Nav.SelectedItem = HomeNav;
    }

    public bool IsForeground => GetForegroundWindow() == hwnd;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    /// <summary>
    /// Brings the window up from the tray, the taskbar or behind other windows. Windows shows a window before its content is
    /// drawn, so it would be an empty frame at first: it stays invisible until it has drawn, for a quarter of a second at most.
    /// </summary>
    public async void ShowAndFocus()
    {
        var minimized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p ? p : null;
        bool wait = minimized != null || !AppWindow.IsVisible;
        if (wait) WinIntegration.SetInvisible(hwnd, true);
        try
        {
            minimized?.Restore();
            AppWindow.Show();
            Activate();
            WinIntegration.SetForegroundWindow(hwnd);
            if (wait)
            {
                // From the taskbar, frames count before its content is back: that takes about a tenth of a second.
                var drawn = minimized == null ? DrawnAsync() : Task.WhenAll(DrawnAsync(), Task.Delay(150));
                await Task.WhenAny(drawn, Task.Delay(250));
            }
        }
        finally
        {
            if (wait) WinIntegration.SetInvisible(hwnd, false);
        }
    }

    /// <summary>Done when the app's windows have drawn a few frames: the first ones can still be empty.</summary>
    public static async Task DrawnAsync()
    {
        var drawn = new TaskCompletionSource();
        int frames = 0;
        void Count(object? sender, object e)
        {
            if (++frames == 3) drawn.TrySetResult();
        }
        CompositionTarget.Rendering += Count;
        await drawn.Task;
        CompositionTarget.Rendering -= Count;
    }

    public void ApplyTheme(string theme)
    {
        Root.RequestedTheme = theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        UpdateCaptionButtons();
    }

    /// <summary>Caption buttons (minimise/maximise/close) don't follow an app-chosen theme by themselves.</summary>
    void UpdateCaptionButtons()
    {
        var tb = AppWindow.TitleBar;
        bool dark = Root.ActualTheme == ElementTheme.Dark;
        tb.ButtonBackgroundColor = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(0xFF, 0x9E, 0x9E, 0x9E) : Color.FromArgb(0xFF, 0x80, 0x80, 0x80);
        tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0x00, 0x00, 0x00);
        tb.ButtonHoverForegroundColor = tb.ButtonForegroundColor;
        tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0A, 0x00, 0x00, 0x00);
        tb.ButtonPressedForegroundColor = tb.ButtonForegroundColor;
    }

    void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        Type page = args.IsSettingsSelected ? typeof(SettingsPage)
                  : ((args.SelectedItem as NavigationViewItem)?.Tag as string) switch
                  {
                      "light" => typeof(LightPage),
                      "music" => typeof(MusicPage),
                      "ac" => typeof(AcPage),
                      "other" => typeof(DevicePage),
                      _ => typeof(HomePage),
                  };
        if (ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page, null, args.RecommendedNavigationTransitionInfo ?? new EntranceNavigationTransitionInfo());
    }

    public void ShowPage(string tag)
    {
        Nav.SelectedItem = tag switch
        {
            "settings" => Nav.SettingsItem,
            "light" => LightNav,
            "music" => MusicNav,
            "ac" => AcNav,
            "other" => OtherNav,
            _ => HomeNav,
        };
    }

    bool addingDevice;

    /// <summary>Opens the Add device guide, or the part of it that reconnects a device that was paired again.</summary>
    public async void AddDevice(DeviceSession? reconnect = null)
    {
        if (addingDevice) return; // only one dialog can be open
        addingDevice = true;
        try
        {
            ShowAndFocus();
            await new AddDeviceGuide(App.Instance!.Devices, Root.XamlRoot, Root.ActualTheme, reconnect).ShowAsync();
        }
        catch (Exception e)
        {
            App.Log("Add device failed: " + e);
        }
        finally
        {
            addingDevice = false;
        }
    }

    /// <summary>Opens a device's page.</summary>
    public void ShowDevice(DeviceSession device)
    {
        ShowPage(device.Kind switch { Kinds.Light => "light", Kinds.Climate => "ac", _ => "other" });
        if (ContentFrame.Content is IDevicePage page) page.Select(device);
        ShowAndFocus();
    }

    // ------------------------------------------------------------ screenshots (for checking the design)

    public async Task CaptureScreenshotsAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        // Off screen, so nothing flashes up on the desktop.
        AppWindow.Move(new PointInt32(-30000, -30000));
        Activate();
        await Task.Delay(2500);
        // Devices that don't answer get sample settings, so every part of the design shows up.
        var hub = App.Instance!.Devices;
        foreach (var d in hub.Sessions.Where(d => d.Shown == null && d.Kind is Kinds.Light or Kinds.Climate))
            d.Preview(new DeviceState(Demo.StartState(d.Record)));
        DeviceSession? light = hub.Of(Kinds.Light).FirstOrDefault(), secondAc = hub.Of(Kinds.Climate).Skip(1).FirstOrDefault();
        foreach (var theme in new[] { "light", "dark" })
        {
            ApplyTheme(theme);
            // Mica isn't captured by RenderTargetBitmap: paint its typical base colour instead.
            Root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                theme == "dark" ? Color.FromArgb(255, 0x20, 0x20, 0x20) : Color.FromArgb(255, 0xF3, 0xF3, 0xF3));
            foreach (var (tag, item) in new[] { ("home", HomeNav), ("light", LightNav), ("music", MusicNav), ("ac", AcNav), ("other", OtherNav), ("settings", Nav.SettingsItem as NavigationViewItem) })
            {
                if (item?.Visibility == Visibility.Collapsed) continue;
                ShowPage(tag);
                // After any key press Windows outlines the focused item: focus it as a click would.
                (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Root.XamlRoot) as Control)?.Focus(FocusState.Pointer);
                await Task.Delay(900);
                await SaveAsync(Root, Path.Combine(dir, $"{tag}-{theme}.png"));
                if (tag == "settings" && ContentFrame.Content is SettingsPage sp)
                {
                    sp.ExpandAllForScreenshot();
                    await Task.Delay(700);
                }
                // The whole page, including what's below the fold.
                if (ContentFrame.Content is Page { Content: ScrollViewer { Content: Panel body } })
                {
                    body.Background = Root.Background;
                    await SaveAsync(body, Path.Combine(dir, $"{tag}-full-{theme}.png"));
                    body.Background = null;
                }
                // The light in colour mode too (shown only: nothing is sent to the light).
                if (tag == "light" && light is { Shown: { } real } && light.Has(Keys.Colour))
                {
                    light.Preview(real.With(LightMap.ToChanges(LightCommand.Colour(222, 72, 80))));
                    await Task.Delay(700);
                    if (ContentFrame.Content is Page { Content: ScrollViewer { Content: Panel colourBody } })
                    {
                        colourBody.Background = Root.Background;
                        await SaveAsync(colourBody, Path.Combine(dir, $"light-colour-{theme}.png"));
                        colourBody.Background = null;
                    }
                    light.Preview(real);
                    await Task.Delay(300);
                }
                // Music sync as if running (drawn only: nothing is started).
                if (tag == "music" && ContentFrame.Content is MusicPage musicPage)
                {
                    musicPage.PreviewRunning = true;
                    await Task.Delay(900);
                    if (musicPage.Content is ScrollViewer { Content: Panel musicBody })
                    {
                        musicBody.Background = Root.Background;
                        await SaveAsync(musicBody, Path.Combine(dir, $"music-running-{theme}.png"));
                        musicBody.Background = null;
                    }
                    musicPage.PreviewRunning = false;
                }
                // The second air conditioner too, when there is one (shows other louvre and switch states).
                if (tag == "ac" && secondAc != null && ContentFrame.Content is AcPage acPage)
                {
                    acPage.Select(secondAc);
                    await Task.Delay(700);
                    if (acPage.Content is ScrollViewer { Content: Panel acBody })
                    {
                        acBody.Background = Root.Background;
                        await SaveAsync(acBody, Path.Combine(dir, $"ac2-full-{theme}.png"));
                        acBody.Background = null;
                    }
                    acPage.Select(hub.Of(Kinds.Climate).First());
                }
                // With the demo's many devices: every light, the sample air conditioner and every other device.
                if (AppInfo.DemoDevices == "many" && ContentFrame.Content is Page { Content: ScrollViewer { Content: Panel each } } and IDevicePage devicePage)
                {
                    foreach (var d in hub.Sessions.Where(d => tag == d.Kind switch { Kinds.Light => "light", Kinds.Climate => "ac", _ => "other" }))
                    {
                        devicePage.Select(d);
                        await Task.Delay(600);
                        each.Background = Root.Background;
                        await SaveAsync(each, Path.Combine(dir, $"{tag}-{d.Name.ToLowerInvariant().Replace(' ', '-')}-{theme}.png"));
                        each.Background = null;
                    }
                }
            }
        }
        // A narrow window too, to check the layout adapts.
        AppWindow.Resize(new SizeInt32((int)(600 * WinIntegration.GetDpiForWindow(hwnd) / 96.0), AppWindow.Size.Height));
        ApplyTheme("light");
        Root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Color.FromArgb(255, 0xF3, 0xF3, 0xF3));
        ShowPage("home");
        await Task.Delay(1200);
        await SaveAsync(Root, Path.Combine(dir, "home-narrow.png"));
        if (ContentFrame.Content is Page { Content: ScrollViewer { Content: Panel narrowBody } })
        {
            narrowBody.Background = Root.Background;
            await SaveAsync(narrowBody, Path.Combine(dir, "home-narrow-full.png"));
            narrowBody.Background = null;
        }
        foreach (var (tag, item) in new[] { ("light", LightNav), ("ac", AcNav), ("other", OtherNav) })
        {
            if (item.Visibility == Visibility.Collapsed) continue;
            ShowPage(tag);
            await Task.Delay(1200);
            await SaveAsync(Root, Path.Combine(dir, $"{tag}-narrow.png"));
        }

        // The quick panel, every tab.
        await new QuickPanel().CaptureAsync(dir, SaveAsync);
    }

    static async Task SaveAsync(UIElement element, string path)
    {
        var rtb = new RenderTargetBitmap();
        await rtb.RenderAsync(element);
        var pixels = (await rtb.GetPixelsAsync()).ToArray();
        using var fs = File.Create(path);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, fs.AsRandomAccessStream());
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                             (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
    }
}
