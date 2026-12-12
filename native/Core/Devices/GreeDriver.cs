namespace HomeControl.Core;

/// <summary>Gree air conditioners, over the home network. Pairing needs nothing from the user.</summary>
public sealed class GreeDriver : IDeviceDriver
{
    public const string DriverId = "gree";
    public string Id => DriverId;
    public string Name => "Gree";
    public string Kind => Kinds.Climate;
    public string About => "Air conditioners that use the Gree+ or EWPE Smart app";
    public string SearchTips =>
        "Check that the air conditioner has power and that the Gree+ or EWPE Smart app can control it. It has to be on the same network as this PC.";

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default) =>
        (await Gree.ScanAsync(known.Select(k => k.Address))).Select(f =>
            new FoundDevice(DriverId, Kinds.Climate, f.Mac, f.Name, f.Ip)).ToList();

    public async Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default)
    {
        var (key, gcm) = await Gree.BindAsync(found.Address, found.HardwareId);
        return NewRecord(found.Name, found.Address, found.HardwareId, key, gcm);
    }

    public static DeviceRecord NewRecord(string name, string address, string mac, string key, bool gcm)
    {
        var r = new DeviceRecord { Driver = DriverId, Kind = Kinds.Climate, HardwareId = mac, Name = name, Address = address };
        r.Set("key", key);
        r.Set("enc", gcm ? "gcm" : "ecb");
        return r;
    }

    public IDeviceLink Connect(DeviceRecord device) => new GreeAirConditioner(device);
}

/// <summary>The link to one Gree unit. Each message stands alone (UDP), so there's no connection to keep.</summary>
public sealed class GreeAirConditioner : IDeviceLink, IConnectionCheck
{
    readonly DeviceRecord record;
    readonly AcConfig ac = new();
    readonly GreeClient client;
    DeviceState? last;

    public event Action<DeviceState>? Reported { add { } remove { } } // units never report by themselves
    public event Action? SettingsChanged;

    public GreeAirConditioner(DeviceRecord record)
    {
        this.record = record;
        ac.Key = record.Get("key");
        ac.Gcm = record.Get("enc") == "gcm";
        client = new GreeClient(ac);
        client.KeyChanged += () =>
        {
            record.Set("key", ac.Key);
            record.Set("enc", ac.Gcm ? "gcm" : "ecb");
            SettingsChanged?.Invoke();
        };
    }

    public static readonly IReadOnlyList<Feature> AllFeatures =
    [
        new ToggleFeature(Keys.Power, "Power"),
        new ChoiceFeature(Keys.Mode, "Mode", AcMap.ModeChoices),
        new RangeFeature(Keys.TargetTemp, "Temperature", AcState.MinTemp, AcState.MaxTemp, Unit: "°C")
        {
            OnlyInModes = [ClimateModes.Auto, ClimateModes.Cool, ClimateModes.Heat],
        },
        new SensorFeature(Keys.RoomTemp, "Room", "°C"),
        new ChoiceFeature(Keys.FanSpeed, "Fan speed", AcMap.FanChoices),
        new ChoiceFeature(Keys.SwingVertical, "Up and down", AcMap.SwingChoices("Ahead", "Upper", "Middle", "Lower", "Down")),
        new ChoiceFeature(Keys.SwingHorizontal, "Left and right", AcMap.SwingChoices("Far left", "Left", "Middle", "Right", "Far right")),
        new ToggleFeature(Keys.Turbo, "Turbo") { OnlyInModes = [ClimateModes.Cool, ClimateModes.Heat], TurnsOff = [Keys.Quiet] },
        new ToggleFeature(Keys.Quiet, "Quiet") { TurnsOff = [Keys.Turbo] },
        new ToggleFeature(Keys.Sleep, "Sleep"),
        new ToggleFeature(Keys.Display, "Display light"),
        new ToggleFeature(Keys.Health, "Health"),
        new ToggleFeature(Keys.XFan, "X-Fan"),
    ];

    public IReadOnlyList<Feature> Features => last is { } st ? AllFeatures.Where(f => st.Has(f.Key)).ToList() : AllFeatures;
    public string? Missing => null; // a missing key is fetched by pairing again
    public TimeSpan PollEvery => TimeSpan.FromSeconds(20);
    public bool ReadBack => true; // turbo goes off in fan mode, for example

    GreeClient Client()
    {
        ac.Ip = record.Address;
        ac.Mac = record.HardwareId;
        ac.Name = record.Name;
        return client;
    }

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default) =>
        last = new DeviceState(AcMap.ToValues((await Client().StatusAsync()).Values));

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        await Client().SetAsync(AcMap.ToGree(changes));
        return new Applied(changes);
    }

    public async Task<List<CheckStep>> CheckAsync(CancellationToken ct = default)
    {
        var steps = new List<CheckStep>();
        var found = (await Gree.ScanAsync([record.Address])).FirstOrDefault(f => f.Mac == record.HardwareId);
        if (found == null) steps.Add(new("Find it on your network", false, "It didn't answer. Check that it has power and Wi-Fi."));
        else if (found.Ip != record.Address)
        {
            steps.Add(new("Find it on your network", true, $"Its address changed from {record.Address} to {found.Ip}; updated."));
            record.Address = found.Ip;
            SettingsChanged?.Invoke();
        }
        else steps.Add(new("Find it on your network", true, $"It answers at {found.Ip}."));
        try
        {
            await ReadAsync(ct);
            steps.Add(new("Read its settings", true, "Working."));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            steps.Add(new("Read its settings", false, LedException.Friendly(e)));
        }
        return steps;
    }

    public void Reset() { }
    public void Dispose() { }
}
