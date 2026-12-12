using HomeControl.Core;
using HomeControl.Music;
using Microsoft.UI.Dispatching;

namespace HomeControl;

/// <summary>
/// Music sync as the screens see it: which light follows the music, starting and stopping, and putting the
/// light back the way it was afterwards. Changing the light by hand stops it. Use it from the UI thread only.
/// </summary>
public sealed class MusicSync
{
    readonly DeviceHub hub;
    readonly AppConfig config;
    readonly MusicEngine music;
    readonly DispatcherQueue ui;
    MusicFrame? latestFrame;
    int framePosted;
    DeviceSession? active; // the light it's running on
    DeviceState? before;
    bool restoreAfter;

    /// <summary>busy | ok | error | stopped</summary>
    public string Kind { get; private set; } = "stopped";
    public string Text { get; private set; } = "Not running";
    public bool Running => music.Running && Kind != "stopped";

    /// <summary>Started, stopped or reported something, or the choice of lights changed (UI thread).</summary>
    public event Action? Changed;
    /// <summary>Newest music frame (UI thread, at most one queued at a time).</summary>
    public event Action<MusicFrame>? Frame;

    public MusicSync(DeviceHub hub, AppConfig config, MusicEngine music, DispatcherQueue ui)
    {
        this.hub = hub;
        this.config = config;
        this.music = music;
        this.ui = ui;
        hub.ListChanged += () =>
        {
            if (active != null && !hub.Sessions.Contains(active)) Stop(restore: false);
            Changed?.Invoke();
        };
        music.Status += (kind, text) => ui.TryEnqueue(() => OnStatus(kind, text));
        music.Frame += f =>
        {
            latestFrame = f;
            if (Interlocked.Exchange(ref framePosted, 1) == 0)
                ui.TryEnqueue(() =>
                {
                    framePosted = 0;
                    if (latestFrame is { } lf) Frame?.Invoke(lf);
                });
        };
    }

    /// <summary>The lights that can follow music.</summary>
    public IReadOnlyList<DeviceSession> Lights =>
        hub.Of(Kinds.Light).Where(s => s.Link is ILiveColour && s.Has(Keys.Colour)).ToList();

    /// <summary>The light that follows the music: the chosen one, or the first that can.</summary>
    public DeviceSession? Light
    {
        get
        {
            if (active != null) return active;
            var lights = Lights;
            return lights.FirstOrDefault(s => s.Id == config.Music.Light) ?? lights.FirstOrDefault();
        }
    }

    /// <summary>The link the music engine streams to.</summary>
    public ILiveColour? Live => active?.Link as ILiveColour;

    public void Start()
    {
        if (music.Running) return;
        Release();
        active = Light;
        if (active != null)
        {
            active.Hold = () => Running;
            active.Changing += TakeOver;
        }
        before = active?.Confirmed;
        restoreAfter = true;
        Kind = "busy";
        Text = "Starting…";
        music.Start();
        Changed?.Invoke();
    }

    public void Stop(bool restore = true)
    {
        if (!music.Running) return;
        restoreAfter = restore;
        music.Stop(wait: false);
    }

    public void Toggle()
    {
        if (Running) Stop();
        else Start();
    }

    /// <summary>The user is changing the light by hand.</summary>
    void TakeOver() => Stop(restore: false);

    void Release()
    {
        if (active == null) return;
        active.Hold = null;
        active.Changing -= TakeOver;
        active = null;
    }

    void OnStatus(string kind, string text)
    {
        Kind = kind;
        Text = text;
        if (kind == "stopped" && active is { } light)
        {
            var state = before;
            before = null;
            Release();
            if (restoreAfter && state != null && music.Streamed) _ = RestoreAsync(light, state);
            else _ = light.RefreshAsync();
        }
        Changed?.Invoke();
    }

    /// <summary>Puts the light back the way it was before music sync.</summary>
    static async Task RestoreAsync(DeviceSession light, DeviceState before)
    {
        try
        {
            await Task.Run(() => SendBackAsync(light, before));
        }
        catch (Exception)
        {
            // the refresh shows what's wrong
        }
        await light.RefreshAsync();
    }

    /// <summary>The colour first, then off if it was off, so it comes back on looking the same.</summary>
    static async Task SendBackAsync(DeviceSession light, DeviceState before)
    {
        var st = LightMap.FromDevice(before);
        await light.Link.ApplyAsync(LightMap.ToChanges(st.IsColour
            ? LightCommand.Colour(st.H, st.S, st.V)
            : LightCommand.White(st.Brightness, st.Temp), light.Features));
        // An effect that was running comes back too.
        if (light.Has(Keys.Effect) && before.Text(Keys.Effect) is { } effect)
            await light.Link.ApplyAsync(new Dictionary<string, object> { [Keys.Effect] = effect });
        if (!st.On) await light.Link.ApplyAsync(new Dictionary<string, object> { [Keys.Power] = false });
    }

    /// <summary>On quit: stop and put the light back, waiting at most a few seconds.</summary>
    public void Shutdown()
    {
        if (!music.Running) return;
        restoreAfter = false;
        bool streamed = music.Streamed;
        music.Stop(wait: true);
        if (before is not { } state || !streamed || active is not { } light) return;
        var restore = Task.Run(() => SendBackAsync(light, state));
        try { restore.Wait(4000); } catch { }
    }
}
