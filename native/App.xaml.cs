using System.Text.Json;
using HomeControl.Core;
using HomeControl.Music;
using HomeControl.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace HomeControl;

public partial class App : Application
{
    public static App? Instance { get; private set; }

    public AppConfig Config { get; }
    /// <summary>The device engine: every saved device, whatever its brand.</summary>
    public DeviceHub Devices { get; private set; } = null!;
    public MusicEngine Music { get; }
    public MusicSync Sync { get; private set; } = null!;
    public UpdateService Updates { get; private set; } = null!;
    public MainWindow Window { get; private set; } = null!;
    public DispatcherQueue UI { get; private set; } = null!;
    public bool TrayAvailable => tray?.IsCreated == true;

    readonly string[] args;
    Tray? tray;
    bool quitting;

    public App(string[] args)
    {
        Instance = this;
        this.args = args;
        InitializeComponent();
        Config = AppInfo.Demo ? Demo.Config(AppInfo.DemoDevices) : AppConfig.Load();
        if (Config.LoadError != null) Log($"Couldn't read the settings file {AppInfo.ConfigPath}: {Config.LoadError}");
        else if (!Config.LoadedFromFile && !Config.IsDemo) Log($"No settings file at {AppInfo.ConfigPath}: starting from the defaults.");
        Music = new MusicEngine(() => Sync?.Live);
        ApplyMusicPrefs();
        UnhandledException += (_, e) =>
        {
            Log("Unhandled: " + e.Exception);
            e.Handled = true; // keep running; errors are shown where they happen
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log("Unobserved: " + e.Exception);
            e.SetObserved();
        };
    }

    public void ApplyMusicPrefs()
    {
        var m = Config.Music;
        Music.Style = m.Style;
        Music.Sensitivity = m.Sensitivity;
        Music.Hue = m.Hue;
        Music.Fps = m.Fps;
        Music.Source = m.Source;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs e)
    {
        UI = DispatcherQueue.GetForCurrentThread();
        Devices = new DeviceHub(Config, Drivers.All(Config), a => UI.TryEnqueue(() => a()), Log);
        Sync = new MusicSync(Devices, Config, Music, UI);
        Updates = new UpdateService(Config, AppInfo.Demo ? new DemoReleases() : new GitHubReleases(GitHubReleases.DefaultFolder), UI);
        Window = new MainWindow();

        string? selfTest = ArgValue("--self-test"), shots = ArgValue("--screenshots");
        if (shots != null)
        {
            _ = Window.CaptureScreenshotsAsync(shots).ContinueWith(t =>
            {
                if (t.Exception != null) Log("Screenshots failed: " + t.Exception);
                UI.TryEnqueue(Exit);
            });
            Devices.Start();
            return;
        }

        try
        {
            tray = new Tray(this);
        }
        catch (Exception ex)
        {
            Log("Tray icon failed: " + ex);
        }
        Devices.Start();
        Updates.Start();
        if (!args.Contains("--minimized") || !TrayAvailable) Window.ShowAndFocus();
        if (selfTest != null) _ = RunSelfTestAsync(selfTest);
    }

    string? ArgValue(string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    public void OnRedirectedActivation() => UI?.TryEnqueue(() => Window?.ShowAndFocus());

    QuickPanel? quickPanel;

    /// <summary>The notification-area icon was clicked: open or close the quick panel.</summary>
    public void ToggleQuickPanel()
    {
        quickPanel ??= new QuickPanel();
        quickPanel.Toggle();
    }

    /// <summary>The icon was double-clicked. The first click didn't wait to see if a second would follow, so it has opened the quick panel.</summary>
    public void OpenFromTray()
    {
        if (quickPanel?.IsOpen == true) quickPanel.HidePanel();
        Window.ShowAndFocus();
    }

    public void ToggleWindow()
    {
        if (Window.AppWindow.IsVisible && Window.IsForeground) Window.AppWindow.Hide();
        else Window.ShowAndFocus();
    }

    /// <summary>The window's close button: hide to the tray, or quit.</summary>
    public bool OnWindowClosing()
    {
        if (quitting) return false;
        if (Config.CloseToTray && TrayAvailable)
        {
            Window.AppWindow.Hide();
            return true; // cancel the close
        }
        Quit();
        return false;
    }

    public void Quit()
    {
        if (quitting) return;
        quitting = true;
        Sync.Shutdown(); // stops music sync and restores the light
        tray?.Dispose();
        Devices.Dispose();
        Exit();
    }

    async Task RunSelfTestAsync(string outPath)
    {
        var report = new Dictionary<string, object?> { ["version"] = AppInfo.Version };
        for (int i = 0; i < 80 && Devices.Sessions.Any(d => d.StatusKind == "busy"); i++) await Task.Delay(100);
        report["devices"] = Devices.Sessions.Select(d => $"{d.Name} ({d.Driver.Name}, {d.Kind}, {d.Record.Address}): {d.StatusKind}, " +
            (d.Kind switch { Kinds.Light => d.Light?.Describe(), Kinds.Climate => d.Climate?.Describe(), _ => d.Shown == null ? null : d.Shown.On ? "On" : "Off" })).ToList();
        report["tray_available"] = TrayAvailable;
        report["tray_menu"] = tray?.Describe().ToList();
        report["window_visible"] = Window.AppWindow.IsVisible;
        try
        {
            var sources = AudioCapture.ListSources();
            report["audio_sources"] = sources.Count;
            int blocks = await Task.Run(() =>
            {
                using var cap = new AudioCapture(MusicPrefs.SystemSource);
                cap.Start();
                int n = 0;
                var until = Environment.TickCount64 + 800;
                while (Environment.TickCount64 < until) if (cap.Take(100) != null) n++;
                return n;
            });
            report["audio_capture_blocks"] = blocks;
        }
        catch (Exception ex)
        {
            report["audio_error"] = ex.Message;
        }
        File.WriteAllText(outPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Quit();
    }

    public static void Log(string text)
    {
        try
        {
            // The demo leaves the real settings folder alone.
            string path = AppInfo.Demo
                ? Path.Combine(Path.GetTempPath(), "HomeControl-demo-log.txt")
                : Path.Combine(AppInfo.ConfigDir, "log.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:s} {text}\n");
        }
        catch
        {
            // logging must never crash the app
        }
    }
}
