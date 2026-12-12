namespace HomeControl.Core;

/// <summary>A saved Tuya device's details, by name.</summary>
public sealed class TuyaDetails(DeviceRecord record)
{
    public string Id { get => record.HardwareId; set => record.HardwareId = value; }
    public string Ip { get => record.Address; set => record.Address = value; }
    public string Name { get => record.Name; set => record.Name = value; }
    public string Version { get => record.Get("version", "3.5"); set => record.Set("version", value); }
    /// <summary>Secret: Tuya makes a new one every time the device is paired.</summary>
    public string Key { get => record.Get("key"); set => record.Set("key", value); }
}

/// <summary>
/// Tuya (Smart Life) lights, over the home network or Tuya Cloud. A search hears every Tuya device, but each
/// needs its local key from Tuya before it can be used.
/// </summary>
public sealed class TuyaDriver(AppConfig config) : IDeviceDriver
{
    public const string DriverId = "tuya";
    public string Id => DriverId;
    public string Name => "Tuya";

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default) =>
        (await Discovery.FindAllAsync(ct: ct)).Select(f =>
            new FoundDevice(DriverId, Kinds.Other, f.Id, "", f.Ip, "its local key")
            {
                Settings = new Dictionary<string, string> { ["version"] = f.Version },
            }).ToList();

    public Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default) =>
        throw new LedException("A Tuya device needs its local key first. Get it in Settings, under Connection.");

    public IDeviceLink Connect(DeviceRecord device) => new TuyaLight(config, device);

    public IReadOnlyList<DetailField> Details { get; } =
    [
        new(DetailField.HardwareId, "Device ID") { Check = v => v.Length > 0 ? null : "Enter the light's device ID." },
        new(DetailField.Address, "IP address", "The light's address on your home network") { Check = DetailField.CheckAddress },
        new("version", "Protocol version") { Options = ["3.5", "3.4", "3.3"] },
        new("key", "Local key", "Needed for home network control and music sync")
        {
            Secret = true, Check = v => v.Length is 0 or 16 ? null : "A Tuya local key is 16 characters long.",
        },
    ];

    public string? AddByHand => Kinds.Light;
}
