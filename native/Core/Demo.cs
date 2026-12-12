namespace HomeControl.Core;

/// <summary>
/// Demo mode (<c>--demo</c>): a sample light and two air conditioners, simulated in memory.
/// Nothing is sent over the network, and the settings file is neither read nor written,
/// so it's safe for trying the app without devices and for making screenshots.
/// </summary>
public static class Demo
{
    /// <summary>Sample settings. Saving them does nothing.</summary>
    public static AppConfig Config()
    {
        var light = new DeviceRecord
        {
            Id = "demo-light", Driver = TuyaDriver.DriverId, Kind = Kinds.Light,
            HardwareId = "demo-light", Name = "Living room light", Address = "192.168.1.50",
        };
        light.Set("version", "3.5");
        light.Set("key", "demo-local-key00");
        return new AppConfig
        {
            IsDemo = true,
            Connection = "local",
            Devices =
            [
                light,
                GreeDriver.NewRecord("Living room", "192.168.1.60", "020000000001", "demo-ac-key-0001", gcm: true),
                GreeDriver.NewRecord("Bedroom", "192.168.1.61", "020000000002", "demo-ac-key-0002", gcm: true),
            ],
        };
    }

    /// <summary>What each sample device is doing when the demo starts.</summary>
    internal static Dictionary<string, object> StartState(DeviceRecord r) => r.Kind switch
    {
        Kinds.Light => LightMap.ToDevice(new LightState { On = true, Brightness = 70, Temp = 35, H = 30, S = 80 }).Values.ToDictionary(),
        _ when r.HardwareId.EndsWith('1') => AcMap.ToValues(new Dictionary<string, int>
        {
            ["Pow"] = 1, ["Mod"] = AcState.Cool, ["SetTem"] = 24, ["TemSen"] = 66, ["WdSpd"] = 3, ["SwUpDn"] = 4,
            ["SwingLfRig"] = 1, ["Lig"] = 1, ["Health"] = 1, ["Tur"] = 0, ["Quiet"] = 0, ["SwhSlp"] = 0, ["Blo"] = 0,
        }),
        _ => AcMap.ToValues(new Dictionary<string, int>
        {
            ["Pow"] = 0, ["Mod"] = AcState.Cool, ["SetTem"] = 26, ["TemSen"] = 67, ["WdSpd"] = 0, ["SwUpDn"] = 0,
            ["SwingLfRig"] = 0, ["Lig"] = 1, ["SwhSlp"] = 1, ["Health"] = 0, ["Tur"] = 0, ["Quiet"] = 0, ["Blo"] = 0,
        }),
    };
}

/// <summary>Stands in for a real driver in demo mode: same brand, but its devices are simulated.</summary>
public sealed class DemoDriver(IDeviceDriver real) : IDeviceDriver
{
    public string Id => real.Id;
    public string Name => real.Name;

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default)
    {
        await Task.Delay(600, ct);
        return [];
    }

    public Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default) =>
        throw new LedException("This is the demo: devices can't be added.");

    public IDeviceLink Connect(DeviceRecord device)
    {
        using var link = real.Connect(device); // only asked what it can do; links don't touch the network until used
        return new DemoLink(link.Features, Demo.StartState(device));
    }
}

/// <summary>A simulated device: remembers what it's told.</summary>
public sealed class DemoLink(IReadOnlyList<Feature> features, Dictionary<string, object> start) : IDeviceLink, ILiveColour, IConnectionCheck
{
    readonly object gate = new();
    DeviceState state = new(start);

    public IReadOnlyList<Feature> Features => features;
    public string? Missing => null;
    public TimeSpan PollEvery => TimeSpan.FromSeconds(20);
    public bool ReadBack => true;
    public event Action<DeviceState>? Reported { add { } remove { } }
    public event Action? SettingsChanged { add { } remove { } }

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        await Task.Delay(80, ct);
        lock (gate) return state;
    }

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        await Task.Delay(80, ct);
        lock (gate) state = state.With(changes);
        return new Applied(changes);
    }

    public Task LiveBeginAsync(CancellationToken ct = default) =>
        ApplyAsync(new Dictionary<string, object> { [Keys.Power] = true, [Keys.LightMode] = "music" }, ct);

    public void LiveSend(double h, double s, double v) { } // the app's own glow shows the colours

    public async Task<List<CheckStep>> CheckAsync(CancellationToken ct = default)
    {
        await Task.Delay(400, ct);
        return [new("Demo", true, "The light is simulated, so nothing is sent over the network.")];
    }

    public void Reset() { }
    public void Dispose() { }
}
