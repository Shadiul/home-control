namespace HomeControl.Core;

/// <summary>
/// A device as the screens see it, whatever its brand.
///   Confirmed = what it's known to be; Shown = including changes still being sent.
/// Changes show at once and are sent in the background; quick changes in a row (dragging a slider) are
/// merged, with one command on its way at a time. Use it from the UI thread only.
/// </summary>
public sealed class DeviceSession : IDisposable
{
    readonly Action<Action> post;
    readonly Dictionary<string, object> pending = [];
    Timer? poll;
    bool pumping, disposed;

    public DeviceRecord Record { get; }
    public IDeviceDriver Driver { get; }
    public IDeviceLink Link { get; }

    public string Id => Record.Id;
    public string Kind => Record.Kind;
    /// <summary>Its name, or what it is when it has none.</summary>
    public string Name => Record.DisplayName;
    public IReadOnlyList<Feature> Features => Link.Features;
    public bool Has(string key) => Features.Has(key);

    public DeviceState? Confirmed { get; private set; }
    public DeviceState? Shown { get; private set; }
    /// <summary>ok | busy | error | setup</summary>
    public string StatusKind { get; private set; } = "busy";
    public string StatusText { get; private set; } = "Connecting…";
    public bool Busy => pumping;

    /// <summary>While this returns true the device is left alone: no reading, and its reports are ignored (music sync).</summary>
    public Func<bool>? Hold { get; set; }

    /// <summary>The state or connection status changed (UI thread).</summary>
    public event Action? Changed;

    /// <summary>The user is about to change it from this app (UI thread).</summary>
    public event Action? Changing;

    /// <summary><see cref="Shown"/> as a light, or null until it's known.</summary>
    public LightState? Light => Shown is { } st ? LightMap.FromDevice(st) : null;

    /// <summary><see cref="Shown"/> as an air conditioner, or null until it's known.</summary>
    public ClimateState? Climate => Shown is { } st ? new ClimateState(st) : null;

    /// <param name="post">Runs an action on the UI thread.</param>
    public DeviceSession(DeviceRecord record, IDeviceDriver driver, Action<Action> post)
    {
        Record = record;
        Driver = driver;
        this.post = post;
        Link = driver.Connect(record);
        Link.Reported += st => post(() => OnReported(st));
    }

    public void Start()
    {
        poll ??= new Timer(_ => post(() => _ = RefreshAsync()), null, Link.PollEvery, Link.PollEvery);
        _ = RefreshAsync();
    }

    bool Waiting => disposed || pumping || pending.Count > 0 || Hold?.Invoke() == true;

    void SetStatus(string kind, string text)
    {
        StatusKind = kind;
        StatusText = text;
    }

    void SetConnected(string via) =>
        SetStatus("ok", via == DeviceState.Cloud ? $"Connected · {Driver.Name} Cloud" : "Connected · Home network");

    public async Task RefreshAsync()
    {
        if (Waiting) return;
        if (Link.Missing is { } missing)
        {
            SetStatus("setup", missing);
            Changed?.Invoke();
            return;
        }
        try
        {
            var st = await Task.Run(() => Link.ReadAsync());
            if (Waiting) return; // a newer change is on its way
            Confirmed = Shown = st;
            SetConnected(st.Via);
        }
        catch (Exception e)
        {
            if (disposed) return;
            SetStatus("error", LedException.Friendly(e));
        }
        Changed?.Invoke();
    }

    void OnReported(DeviceState st)
    {
        if (Waiting) return;
        Confirmed = Shown = st;
        SetConnected(st.Via);
        Changed?.Invoke();
    }

    /// <summary>
    /// Makes changes: they show at once and are sent in the background. What the device can't do is left out
    /// (see <see cref="FeatureList.Fit"/>).
    /// </summary>
    public void Set(IReadOnlyDictionary<string, object> wanted)
    {
        if (disposed) return;
        var changes = Features.Fit(wanted);
        if (changes.Count == 0) return;
        Changing?.Invoke();
        Shown = (Shown ?? Confirmed ?? new DeviceState(new Dictionary<string, object>())).With(changes);
        foreach (var (k, v) in changes) pending[k] = v;
        Changed?.Invoke();
        if (!pumping) _ = PumpAsync();
    }

    public void Set(string key, object value) => Set(new Dictionary<string, object> { [key] = value });

    public void Set(LightCommand command) => Set(LightMap.ToChanges(command, Features));

    /// <summary>Only the brightness (and on): a colour, scene or effect the light shows stays.</summary>
    public void SetBrightness(int percent) => Set(new Dictionary<string, object> { [Keys.Power] = true, [Keys.Brightness] = percent });

    public void Toggle(string key) => Set(key, Shown?.Bool(key) != true);

    public void TogglePower() => Toggle(Keys.Power);

    /// <summary>Connects again with the device's current settings.</summary>
    public void Reconnect()
    {
        Link.Reset();
        _ = RefreshAsync();
    }

    /// <summary>Screenshot mode only: shows a state without sending it.</summary>
    internal void Preview(DeviceState state)
    {
        Shown = Confirmed = state;
        SetStatus("ok", "Preview");
        Changed?.Invoke();
    }

    async Task PumpAsync()
    {
        pumping = true;
        bool ok = true;
        try
        {
            while (pending.Count > 0)
            {
                var batch = new Dictionary<string, object>(pending);
                pending.Clear();
                try
                {
                    var applied = await Task.Run(() => Link.ApplyAsync(batch));
                    ok = true;
                    Confirmed = (Confirmed ?? new DeviceState(new Dictionary<string, object>())).With(applied.Values, applied.Via);
                    Shown = pending.Count == 0 ? Confirmed : Confirmed.With(pending);
                    SetConnected(applied.Via);
                }
                catch (Exception e)
                {
                    ok = false;
                    SetStatus("error", LedException.Friendly(e));
                    if (pending.Count == 0) Shown = Confirmed; // show what it really is
                }
                if (!disposed) Changed?.Invoke();
            }
        }
        finally
        {
            pumping = false;
        }
        if (!disposed) Changed?.Invoke();
        if (ok && Link.ReadBack)
        {
            await Task.Delay(400);
            await RefreshAsync();
        }
    }

    public void Dispose()
    {
        disposed = true;
        poll?.Dispose();
        Link.Dispose();
    }
}
