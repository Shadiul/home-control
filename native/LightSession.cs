using HomeControl.Core;
using HomeControl.Music;
using Microsoft.UI.Dispatching;

namespace HomeControl;

public sealed record Scene(string Name, string Glyph, LightCommand Command);

/// <summary>
/// The light the pages, quick panel and tray menu control: the engine's session for the first light, as a
/// <see cref="LightState"/>. Also starts/stops music sync and puts the light back afterwards.
/// </summary>
public sealed class LightSession
{
    public static readonly Scene[] Scenes =
    [
        new("Bright", "", LightCommand.White(100, 70)),
        new("Reading", "", LightCommand.White(80, 45)),
        new("Relax", "", LightCommand.White(35, 0)),
        new("Night", "", LightCommand.Colour(25, 95, 4)),
        new("Movie", "", LightCommand.Colour(230, 85, 15)),
        new("Party", "", LightCommand.Colour(300, 90, 100)),
    ];

    readonly DeviceHub hub;
    readonly AppConfig config;
    readonly MusicEngine music;
    readonly DispatcherQueue ui;
    DeviceState? shownFrom;
    LightState? shown, preview;
    MusicFrame? latestFrame;
    int framePosted;
    LightState? beforeMusic;
    bool restoreAfterMusic;

    /// <summary>The light, or null when none is saved yet.</summary>
    public DeviceSession? Device { get; private set; }

    public string Name => Device?.Record.DisplayName ?? "Light";

    /// <summary>What the light is, including changes still being sent.</summary>
    public LightState? Shown
    {
        get
        {
            if (preview != null) return preview;
            if (!ReferenceEquals(shownFrom, Device?.Shown))
            {
                shownFrom = Device?.Shown;
                shown = shownFrom == null ? null : LightMap.FromDevice(shownFrom);
            }
            return shown;
        }
    }

    LightState? Confirmed => Device?.Confirmed is { } st ? LightMap.FromDevice(st) : null;

    /// <summary>ok | busy | error | setup</summary>
    public string StatusKind => config.LoadError != null ? "error" : Device?.StatusKind ?? "setup";
    public string StatusText =>
        config.LoadError is { } e ? $"Couldn't read the settings file ({e}). Quit Home Control and open it again."
        : Device?.StatusText ?? "Not set up yet. Open Settings to connect your light.";

    public string MusicKind { get; private set; } = "stopped";
    public string MusicText { get; private set; } = "Not running";
    public bool MusicRunning => music.Running && MusicKind != "stopped";

    /// <summary>Light state or connection status changed (UI thread).</summary>
    public event Action? Changed;
    /// <summary>Music sync started, stopped or reported something (UI thread).</summary>
    public event Action? MusicChanged;
    /// <summary>Newest music frame (UI thread, at most one queued at a time).</summary>
    public event Action<MusicFrame>? MusicFrame;

    public LightSession(DeviceHub hub, AppConfig config, MusicEngine music, DispatcherQueue ui)
    {
        this.hub = hub;
        this.config = config;
        this.music = music;
        this.ui = ui;
        PickDevice();
        hub.ListChanged += () =>
        {
            PickDevice();
            Changed?.Invoke();
        };
        music.Status += (kind, text) => ui.TryEnqueue(() => OnMusicStatus(kind, text));
        music.Frame += f =>
        {
            latestFrame = f;
            if (Interlocked.Exchange(ref framePosted, 1) == 0)
                ui.TryEnqueue(() =>
                {
                    framePosted = 0;
                    if (latestFrame is { } lf) MusicFrame?.Invoke(lf);
                });
        };
    }

    void PickDevice()
    {
        var first = hub.Of(Kinds.Light).FirstOrDefault();
        if (ReferenceEquals(first, Device)) return;
        if (Device != null) Device.Changed -= OnDeviceChanged;
        Device = first;
        if (first == null) return;
        first.Hold = () => MusicRunning;
        first.Changed += OnDeviceChanged;
    }

    void OnDeviceChanged() => Changed?.Invoke();

    public Task RefreshAsync() => Device?.RefreshAsync() ?? Task.CompletedTask;

    /// <summary>Connects again, with the current settings.</summary>
    public void Reconnect() => Device?.Reconnect();

    public void Submit(LightCommand cmd)
    {
        if (MusicRunning) StopMusic(restore: false); // the user is taking over
        Device?.Set(LightMap.ToChanges(cmd));
    }

    /// <summary>Shows a state without sending it to the light (for the design screenshots). null puts back the real one.</summary>
    internal void Preview(LightState? state)
    {
        preview = state;
        Changed?.Invoke();
    }

    public void TogglePower() => Submit(LightCommand.Power(!(Shown?.On ?? false)));

    // ------------------------------------------------------------ music sync

    public void StartMusic()
    {
        if (music.Running) return;
        beforeMusic = Confirmed;
        restoreAfterMusic = true;
        MusicKind = "busy";
        MusicText = "Starting…";
        music.Start();
        MusicChanged?.Invoke();
    }

    public void StopMusic(bool restore = true)
    {
        if (!music.Running) return;
        restoreAfterMusic = restore;
        music.Stop(wait: false);
    }

    public void ToggleMusic()
    {
        if (MusicRunning) StopMusic();
        else StartMusic();
    }

    void OnMusicStatus(string kind, string text)
    {
        MusicKind = kind;
        MusicText = text;
        if (kind == "stopped")
        {
            if (restoreAfterMusic && beforeMusic is { } before && music.Streamed) _ = RestoreAsync(before);
            else _ = RefreshAsync();
            beforeMusic = null;
        }
        MusicChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Puts the light back the way it was before music sync.</summary>
    async Task RestoreAsync(LightState before)
    {
        if (Device is not { } device) return;
        try
        {
            await Task.Run(() => SendBackAsync(device, before));
        }
        catch (Exception)
        {
            // the refresh shows what's wrong
        }
        await device.RefreshAsync();
    }

    /// <summary>The colour first, then off if it was off, so it comes back on looking the same.</summary>
    static async Task SendBackAsync(DeviceSession device, LightState before)
    {
        await device.Link.ApplyAsync(LightMap.ToChanges(before.IsColour
            ? LightCommand.Colour(before.H, before.S, before.V)
            : LightCommand.White(before.Brightness, before.Temp)));
        if (!before.On) await device.Link.ApplyAsync(LightMap.ToChanges(LightCommand.Power(false)));
    }

    /// <summary>On quit: stop music and restore the light, waiting at most a few seconds.</summary>
    public void Shutdown()
    {
        if (!music.Running) return;
        var before = beforeMusic;
        bool streamed = music.Streamed;
        restoreAfterMusic = false;
        music.Stop(wait: true);
        if (before == null || !streamed || Device is not { } device) return;
        var restore = Task.Run(() => SendBackAsync(device, before));
        try { restore.Wait(4000); } catch { }
    }
}
