namespace HomeControl.Core;

/// <summary>A saved Tuya device's details, by name.</summary>
public sealed class TuyaDetails(DeviceRecord record)
{
    public DeviceRecord Record => record;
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
    public string Kind => Kinds.Light;
    public string About => "Lights that use the Smart Life or Tuya Smart app";
    public string SearchTips =>
        "Check that the light is on, and that the Smart Life or Tuya Smart app can control it. It has to be on the same network as this PC.";
    public bool PairingChangesId => true;
    public IDetailLookup? Lookup => new TuyaKeyLookup(config);

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default) =>
        (await Discovery.FindAllAsync(10_000, ct)).Select(f => Describe(f, config.Connection)).ToList();

    /// <summary>Every Tuya device announces itself the same way, so whether it's a light only shows once it's read.</summary>
    public static FoundDevice Describe(Discovery.Found f, string connection) =>
        new(DriverId, Kinds.Light, f.Id, "", f.Ip, "its local key")
        {
            Settings = new Dictionary<string, string> { ["version"] = f.Version },
            // Through the cloud the protocol doesn't matter.
            Problem = connection == "local" && f.Version.Length > 0 && f.Version != "3.5"
                ? $"It uses version {f.Version} of Tuya's protocol. Home Control only speaks 3.5 so far." : null,
        };

    public Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default) =>
        throw new LedException("A Tuya device needs its local key first.");

    public IDeviceLink Connect(DeviceRecord device) => new TuyaLight(config, device);

    public IReadOnlyList<DetailField> Details { get; } =
    [
        new(DetailField.HardwareId, "Device ID") { Check = v => v.Length > 0 ? null : "Enter the light's device ID." },
        new(DetailField.Address, "IP address", "The light's address on your home network") { Check = DetailField.CheckAddress },
        new("key", "Local key", "Needed for home network control and music sync")
        {
            Secret = true, Check = v => v.Length is 0 or 16 ? null : "A Tuya local key is 16 characters long.",
        },
    ];

    public string? AddByHand => Kinds.Light;
}

/// <summary>Gets a device's local key from Tuya, with the user's developer account (the one for Tuya Cloud in Settings).</summary>
public sealed class TuyaKeyLookup(AppConfig config) : IDetailLookup
{
    public string Account => "Tuya developer account";

    public IReadOnlyList<string> Steps { get; } =
    [
        "Make a free account at iot.tuya.com and create a Cloud project of the type Smart Home.",
        "Pick the data centre your app account is in. For most of Europe, Africa and South Asia that's Central Europe.",
        "In the project, open Devices, then Link App Account, and scan its QR code with the Smart Life app (Me, then the scan icon).",
        "Copy the Access ID and Access Secret from the project's Overview page.",
    ];

    public IReadOnlyList<DetailField> Fields { get; } =
    [
        new("region", "Data centre", "Where your app account is") { Options = TuyaCloud.Regions.Select(r => new Choice(r.Code, r.Label)).ToList() },
        new("api_key", "Access ID") { Check = v => v.Length > 0 ? null : "Enter the project's Access ID." },
        new("api_secret", "Access Secret") { Secret = true },
    ];

    public string GetField(string key) => key switch
    {
        "region" => config.Cloud.Region,
        "api_key" => config.Cloud.ApiKey,
        _ => config.Cloud.ApiSecret,
    };

    public void SetField(string key, string value)
    {
        if (key == "region") config.Cloud.Region = value;
        else if (key == "api_key") config.Cloud.ApiKey = value;
        else config.Cloud.ApiSecret = value;
    }

    public bool Ready => config.Cloud.ApiKey.Length > 0 && config.Cloud.ApiSecret.Length > 0;

    public async Task FillAsync(DeviceRecord record, CancellationToken ct = default)
    {
        (string Name, string LocalKey, string Ip) info;
        try
        {
            info = await new TuyaCloud(config.Cloud).DeviceInfoAsync(record.HardwareId, ct);
        }
        catch (LedException e) when (e.Message.Contains("(code 1106)"))
        {
            throw new LedException("Tuya doesn't show this device to your project. Check the data centre, and that your app account is linked to the project. " + e.Message);
        }
        if (info.LocalKey.Length == 0) throw new LedException("Tuya didn't return a local key for this device.");
        record.Set("key", info.LocalKey);
        if (record.Name.Length == 0) record.Name = info.Name; // keep a name the user gave it
    }
}
