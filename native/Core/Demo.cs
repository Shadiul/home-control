namespace HomeControl.Core;

/// <summary>
/// Demo mode (<c>--demo</c>): a sample light and two air conditioners, simulated in memory.
/// Nothing is sent over the network, and the settings file is neither read nor written,
/// so it's safe for trying the app without devices and for making screenshots.
/// <c>--devices many</c> adds devices of an imaginary brand that can do more and less than the real ones, to
/// check that the screens fit any device; <c>--devices none</c> starts with an empty home.
/// </summary>
public static class Demo
{
    /// <summary>Sample settings. Saving them does nothing.</summary>
    /// <param name="devices">few | many | none</param>
    public static AppConfig Config(string devices = "few")
    {
        if (devices == "none") return new AppConfig { IsDemo = true, Connection = "local" };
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
                .. devices == "many" ? SampleDriver.Devices() : [],
            ],
        };
    }

    /// <summary>What each sample device is doing when the demo starts.</summary>
    internal static Dictionary<string, object> StartState(DeviceRecord r, IReadOnlyList<Feature>? features = null)
    {
        var known = Known(r);
        if (features == null) return known;
        // A plain starting value for whatever else it can do, and nothing it can't.
        return features.ToDictionary(f => f.Key, f => known.GetValueOrDefault(f.Key) ?? f switch
        {
            ToggleFeature => false,
            RangeFeature x => x.Min + (x.Max - x.Min) / 2,
            ChoiceFeature c => c.Options[0].Value,
            ColourFeature => new HueSat(200, 80),
            _ => 0,
        });
    }

    static Dictionary<string, object> Known(DeviceRecord r) => r.Kind switch
    {
        Kinds.Light => LightMap.ToDevice(new LightState { On = true, Brightness = 70, Temp = 35, H = 30, S = 80 }).Values.ToDictionary(),
        Kinds.Climate when r.HardwareId.EndsWith('1') => AcMap.ToValues(new Dictionary<string, int>
        {
            ["Pow"] = 1, ["Mod"] = AcState.Cool, ["SetTem"] = 24, ["TemSen"] = 66, ["WdSpd"] = 3, ["SwUpDn"] = 4,
            ["SwingLfRig"] = 1, ["Lig"] = 1, ["Health"] = 1, ["Tur"] = 0, ["Quiet"] = 0, ["SwhSlp"] = 0, ["Blo"] = 0,
        }),
        Kinds.Climate => AcMap.ToValues(new Dictionary<string, int>
        {
            ["Pow"] = 0, ["Mod"] = AcState.Cool, ["SetTem"] = 26, ["TemSen"] = 67, ["WdSpd"] = 0, ["SwUpDn"] = 0,
            ["SwingLfRig"] = 0, ["Lig"] = 1, ["SwhSlp"] = 1, ["Health"] = 0, ["Tur"] = 0, ["Quiet"] = 0, ["Blo"] = 0,
        }),
        _ => new() { [Keys.Power] = true },
    };
}

/// <summary>
/// Stands in for a real driver in demo mode: same brand, but its devices are simulated. Searching finds some to
/// add, one of each sort the Add device guide has to deal with.
/// </summary>
public sealed class DemoDriver(IDeviceDriver real) : IDeviceDriver
{
    public string Id => real.Id;
    public string Name => real.Name;
    public string Kind => real.Kind;
    public string About => real.About;
    public bool Unproven => real.Unproven;
    public string SearchTips => real.SearchTips;
    public bool PairingChangesId => real.PairingChangesId;
    public IDetailLookup? Lookup => real.Lookup is { } l ? new DemoLookup(l) : null;
    public IReadOnlyList<DetailField> Details => real.Details;
    public string? AddByHand => real.AddByHand;

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default)
    {
        await Task.Delay(1500, ct);
        var here = known.Select(k => new FoundDevice(Id, k.Kind, k.HardwareId, k.Name, k.Address)).ToList();
        if (Id == GreeDriver.DriverId)
            return [.. here, New(Kinds.Climate, "020000000003", "Office", "192.168.1.62", null), New(Kinds.Climate, "020000000009", "Refuses", "192.168.1.69", null)];
        if (Id == WizDriver.DriverId)
            return [.. here, New(Kinds.Light, "demo00000001", "WiZ colour light", "192.168.1.64", null) with { Settings = new Dictionary<string, string> { ["module"] = "ESP01_SHRGB_03" } },
                    New(Kinds.Other, "demo00000002", "WiZ plug", "192.168.1.65", null) with { Settings = new Dictionary<string, string> { ["module"] = "ESP10_SOCKET_06" } }];
        if (Id == WledDriver.DriverId)
            return [.. here, New(Kinds.Light, "demo00000003", "Desk strip", "192.168.1.66", null)];
        // The first light was paired again: it answers at its address with a new ID, and not with the old one.
        var again = here.FirstOrDefault(f => f.HardwareId == "demo-light");
        return
        [
            .. here.Where(f => f != again),
            .. again == null ? Array.Empty<FoundDevice>() : [New(again.Kind, "demo-light-paired-again", "", again.Address, "its local key")],
            New(Kinds.Light, "demo-new-light", "", "192.168.1.53", "its local key"),
            New(Kinds.Light, "demo-old-light", "", "192.168.1.54", "its local key") with { Problem = "It uses version 3.3 of Tuya's protocol. Home Control only speaks 3.5 so far." },
        ];
    }

    FoundDevice New(string kind, string id, string name, string address, string? needs) => new(Id, kind, id, name, address, needs);

    public async Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default)
    {
        await Task.Delay(700, ct);
        return found.Name == "Refuses" ? throw new LedException($"The air conditioner at {found.Address} didn't accept pairing.") : found.ToRecord();
    }

    public IDeviceLink Connect(DeviceRecord device)
    {
        using var link = real.Connect(device); // only asked what it can do; links don't touch the network until used
        var start = Demo.StartState(device, link.Features);
        bool wrong = device.Get("key").StartsWith("wrong");
        return link is ILiveColour ? new DemoLiveLink(link.Features, start) { WrongKey = wrong } : new DemoLink(link.Features, start) { WrongKey = wrong };
    }
}

/// <summary>A brand account that knows every device's key. Nothing typed into it is kept after the demo closes.</summary>
sealed class DemoLookup(IDetailLookup real) : IDetailLookup
{
    public string Account => real.Account;
    public IReadOnlyList<string> Steps => real.Steps;
    public IReadOnlyList<DetailField> Fields => real.Fields;
    public string GetField(string key) => real.GetField(key);
    public void SetField(string key, string value) => real.SetField(key, value);
    public bool Ready => real.Ready;

    public async Task FillAsync(DeviceRecord record, CancellationToken ct = default)
    {
        await Task.Delay(900, ct);
        record.Set("key", "demo-local-key00");
        if (record.Name.Length == 0) record.Name = "Smart bulb";
    }
}

/// <summary>A simulated device: remembers what it's told.</summary>
public class DemoLink(IReadOnlyList<Feature> features, Dictionary<string, object> start) : IDeviceLink, IConnectionCheck
{
    readonly object gate = new();
    DeviceState state = new(start);

    public IReadOnlyList<Feature> Features => features;
    public string? Missing => null;
    public TimeSpan PollEvery => TimeSpan.FromSeconds(20);
    public bool ReadBack => true;
    public event Action<DeviceState>? Reported { add { } remove { } }
    public event Action? SettingsChanged { add { } remove { } }

    /// <summary>Set up with a key that starts with "wrong", to see what a mistake looks like.</summary>
    public bool WrongKey { get; init; }

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        await Task.Delay(80, ct);
        if (WrongKey) throw new LedException("The device refused the connection: its key is wrong.");
        lock (gate) return state;
    }

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        await Task.Delay(80, ct);
        var values = new Dictionary<string, object>(changes);
        // As on real lights: an effect replaces the plain look, and picking a colour or white ends the effect.
        if (features.Find<ChoiceFeature>(Keys.Effect) is { } effects)
        {
            string plain = effects.Options[0].Value;
            if (changes.TryGetValue(Keys.Effect, out var e))
            {
                if (features.Has(Keys.LightMode)) values[Keys.LightMode] = e is string s && s != plain ? "scene" : "white";
            }
            else if (changes.Keys.Any(k => k is Keys.LightMode or Keys.Colour or Keys.WhiteTemp)) values[Keys.Effect] = plain;
        }
        lock (gate) state = state.With(values);
        return new Applied(values);
    }

    public async Task<List<CheckStep>> CheckAsync(CancellationToken ct = default)
    {
        await Task.Delay(400, ct);
        return [new("Demo", true, "It's simulated, so nothing is sent over the network.")];
    }

    public void Reset() { }
    public void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>A simulated light that can follow music, as the real ones of its brand can.</summary>
public sealed class DemoLiveLink(IReadOnlyList<Feature> features, Dictionary<string, object> start) : DemoLink(features, start), ILiveColour
{
    public Task LiveBeginAsync(CancellationToken ct = default) =>
        ApplyAsync(new Dictionary<string, object> { [Keys.Power] = true, [Keys.LightMode] = "music" }, ct);

    public void LiveSend(double h, double s, double v) { } // the app's own glow shows the colours
}

/// <summary>
/// An imaginary brand, only in <c>--demo --devices many</c>: lights without colour or brightness, an air
/// conditioner with other modes and speeds, and devices that are neither.
/// </summary>
public sealed class SampleDriver : IDeviceDriver
{
    public const string DriverId = "sample";
    public string Id => DriverId;
    public string Name => "Sample";

    static readonly Choice[] Speeds = [new("auto", "Auto"), new("low", "Low"), new("medium", "Medium"), new("high", "High")];

    static readonly (string Id, string Kind, string Name, Feature[] Features, Dictionary<string, object> Start)[] Samples =
    [
        ("strip", Kinds.Light, "TV strip",
            [
                new ToggleFeature(Keys.Power, "Power"), new RangeFeature(Keys.Brightness, "Brightness", 1, 100, Unit: "%"), new ColourFeature(Keys.Colour, "Colour"),
                new ChoiceFeature("effect", "Effect", [new("none", "None"), new("rainbow", "Rainbow"), new("candle", "Candle"), new("waves", "Waves")]) { Description = "A moving pattern along the strip" },
                new RangeFeature("effect_speed", "Effect speed", 1, 10),
            ],
            new() { [Keys.Power] = true, [Keys.Brightness] = 60, [Keys.Colour] = new HueSat(280, 70), ["effect"] = "none", ["effect_speed"] = 5 }),
        ("hall", Kinds.Light, "Hallway",
            [new ToggleFeature(Keys.Power, "Power"), new RangeFeature(Keys.Brightness, "Brightness", 1, 100, Unit: "%")],
            new() { [Keys.Power] = false, [Keys.Brightness] = 40 }),
        ("porch", Kinds.Light, "Porch", [new ToggleFeature(Keys.Power, "Power")], new() { [Keys.Power] = true }),
        ("study", Kinds.Climate, "Study",
            [
                new ToggleFeature(Keys.Power, "Power"),
                new ChoiceFeature(Keys.Mode, "Mode", [new("cool", "Cool"), new("heat", "Heat"), new("fan", "Fan")]),
                new RangeFeature(Keys.TargetTemp, "Temperature", 18, 28, Unit: "°C") { OnlyInModes = ["cool", "heat"] },
                new SensorFeature(Keys.RoomTemp, "Room", "°C"), new SensorFeature("humidity", "Humidity", "%"),
                new ChoiceFeature(Keys.FanSpeed, "Fan speed", Speeds),
                new ToggleFeature(Keys.Quiet, "Quiet"),
            ],
            new() { [Keys.Power] = true, [Keys.Mode] = "heat", [Keys.TargetTemp] = 21, [Keys.RoomTemp] = 19, ["humidity"] = 48, [Keys.FanSpeed] = "medium", [Keys.Quiet] = false }),
        ("plug", Kinds.Other, "Coffee machine",
            [new ToggleFeature(Keys.Power, "Power"), new SensorFeature("watts", "Using now", "W"), new ToggleFeature("child_lock", "Child lock") { Description = "Ignores the button on the plug" }],
            new() { [Keys.Power] = true, ["watts"] = 1180, ["child_lock"] = false }),
        ("purifier", Kinds.Other, "Air purifier",
            [
                new ToggleFeature(Keys.Power, "Power"), new SensorFeature("pm25", "PM2.5", "µg/m³"),
                new ChoiceFeature(Keys.FanSpeed, "Fan speed", Speeds), new RangeFeature("timer", "Turn off after", 0, 12, Unit: "h"),
                new ToggleFeature(Keys.Display, "Display light"),
            ],
            new() { [Keys.Power] = true, ["pm25"] = 12, [Keys.FanSpeed] = "auto", ["timer"] = 0, [Keys.Display] = true }),
        ("sensor", Kinds.Other, "Balcony", [new SensorFeature("temperature", "Temperature", "°C"), new SensorFeature("humidity", "Humidity", "%")],
            new() { ["temperature"] = 24, ["humidity"] = 71 }),
    ];

    public static IEnumerable<DeviceRecord> Devices() => Samples.Select((s, i) => new DeviceRecord
    {
        Id = "demo-" + s.Id, Driver = DriverId, Kind = s.Kind, HardwareId = s.Id, Name = s.Name, Address = $"192.168.1.{70 + i}",
    });

    public Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FoundDevice>>([]);

    public Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default) =>
        throw new LedException("This is the demo: devices can't be added.");

    public IDeviceLink Connect(DeviceRecord device)
    {
        var s = Samples.First(x => x.Id == device.HardwareId);
        return new DemoLiveLink(s.Features, s.Start);
    }
}
