namespace HomeControl.Core;

/// <summary>What sort of device it is: picks the page and picture it gets.</summary>
public static class Kinds
{
    public const string Light = "light", Climate = "climate", Other = "other";
}

/// <summary>
/// Support for one brand or protocol. To add one: write a driver and its link, and list the driver in
/// <see cref="Drivers.All"/>. Drivers hold no UI code. See CONTRIBUTING.md for the safety rules.
/// </summary>
public interface IDeviceDriver
{
    /// <summary>Saved with every device ("tuya", "gree"), so it must never change.</summary>
    string Id { get; }

    /// <summary>The brand, as shown to the user.</summary>
    string Name { get; }

    /// <summary>The kind of device it's mostly for: picks its icon in the list of brands.</summary>
    string Kind => Kinds.Other;

    /// <summary>What it supports, for the list of brands when adding a device ("Air conditioners that use the Gree+ app").</summary>
    string About => "";

    /// <summary>
    /// Built from the brand's published protocol, and not yet tried with a real device. The app says so when adding
    /// one. Take it out once someone has used it.
    /// </summary>
    bool Unproven => false;

    /// <summary>What to check when a search doesn't find a device, as sentences for the user.</summary>
    string SearchTips => "Check that it has power and is on the same network as this PC.";

    /// <summary>Looks for devices on the home network. <paramref name="known"/> are this driver's saved ones.</summary>
    Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default);

    /// <summary>Pairs with a found device and returns what to save. Throws <see cref="LedException"/> when it refuses.</summary>
    Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default);

    /// <summary>Makes the link to a saved device. It must not touch the network until it's used.</summary>
    IDeviceLink Connect(DeviceRecord device);

    /// <summary>
    /// What the user can see and change about a device in Settings, besides its name. Leave it out when
    /// searching and pairing find out everything.
    /// </summary>
    IReadOnlyList<DetailField> Details => [];

    /// <summary>The kind of device the user can add by entering its <see cref="Details"/>, or null when they can't.</summary>
    string? AddByHand => null;

    /// <summary>Pairing a device again in the brand's app gives it a new ID, so a saved one can come back as another.</summary>
    bool PairingChangesId => false;

    /// <summary>A way to get a device's secrets from the brand, or null when there's none (or no need).</summary>
    IDetailLookup? Lookup => null;
}

/// <summary>Gets what the user would otherwise have to find and type, such as a device's key, from their account with the brand.</summary>
public interface IDetailLookup
{
    /// <summary>The account it needs ("Tuya developer account").</summary>
    string Account { get; }

    /// <summary>How to get that account, one step per line, for someone who has never heard of it.</summary>
    IReadOnlyList<string> Steps { get; }

    /// <summary>What the account needs from the user. Saved with the app's settings.</summary>
    IReadOnlyList<DetailField> Fields { get; }

    string GetField(string key);
    void SetField(string key, string value);

    /// <summary>The account's details are filled in.</summary>
    bool Ready { get; }

    /// <summary>Asks the brand and fills in the record. Throws <see cref="LedException"/> when it refuses.</summary>
    Task FillAsync(DeviceRecord record, CancellationToken ct = default);
}

/// <summary>Something the user enters about a device: its address, a key.</summary>
/// <param name="Key"><see cref="HardwareId"/>, <see cref="Address"/>, or the name it has in the record's settings.</param>
public sealed record DetailField(string Key, string Name, string Description = "")
{
    public const string HardwareId = "hardware_id", Address = "address";

    /// <summary>It's never shown once it's saved, and leaving it blank keeps it.</summary>
    public bool Secret { get; init; }

    /// <summary>The values to choose from, the usual one first. Empty when the user types it.</summary>
    public IReadOnlyList<Choice> Options { get; init; } = [];

    /// <summary>What's wrong with a value the user entered, as a sentence for them, or null when it's fine.</summary>
    public Func<string, string?> Check { get; init; } = _ => null;

    /// <summary>Checks an IP address.</summary>
    public static string? CheckAddress(string value) =>
        System.Net.IPAddress.TryParse(value, out _) && value.Count(c => c == '.') == 3 ? null
        : $"\"{value}\" isn't a valid IP address, like 192.168.1.50.";
}

/// <summary>A device that answered a search.</summary>
/// <param name="HardwareId">The brand's own unique ID: a MAC address or device ID.</param>
/// <param name="Needs">What the user has to provide before it can be added ("its local key"), or null when nothing.</param>
public sealed record FoundDevice(string Driver, string Kind, string HardwareId, string Name, string Address, string? Needs = null)
{
    /// <summary>Anything else worth saving (a protocol version, for example).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    /// <summary>Why the app can't use it, as a sentence for the user, or null when it can.</summary>
    public string? Problem { get; init; }

    /// <summary>What to save for it, before anything the user provides.</summary>
    public DeviceRecord ToRecord()
    {
        var r = new DeviceRecord { Driver = Driver, Kind = Kind, HardwareId = HardwareId, Name = Name, Address = Address };
        foreach (var (k, v) in Settings) r.Set(k, v);
        return r;
    }
}

/// <summary>The connection to one saved device. Its methods run on background threads.</summary>
public interface IDeviceLink : IDisposable
{
    /// <summary>What the device can do. May change after the first read, once the device has said what it is.</summary>
    IReadOnlyList<Feature> Features { get; }

    /// <summary>What's still missing before it can connect, as a sentence for the user, or null when it's ready.</summary>
    string? Missing { get; }

    /// <summary>How often to read it again, to notice changes made elsewhere.</summary>
    TimeSpan PollEvery { get; }

    /// <summary>The device adjusts other settings by itself after a change, so read it back.</summary>
    bool ReadBack { get; }

    Task<DeviceState> ReadAsync(CancellationToken ct = default);

    /// <summary>
    /// Makes changes (feature key to value) and returns the values the device now has, with how it was reached.
    /// Normally those are the same changes; leave out any that weren't sent.
    /// </summary>
    Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default);

    /// <summary>Drops the connection, so the next use starts with the current settings.</summary>
    void Reset();

    /// <summary>The device reported its state by itself. Raised on any thread.</summary>
    event Action<DeviceState>? Reported;

    /// <summary>The link changed the device's saved settings (a new key, for example): save them. Raised on any thread.</summary>
    event Action? SettingsChanged;
}

public sealed record Applied(IReadOnlyDictionary<string, object> Values, string Via = DeviceState.Local);

/// <summary>A light link that can also take many colours a second, for music sync.</summary>
public interface ILiveColour
{
    Task LiveBeginAsync(CancellationToken ct = default);

    /// <summary>Sends a colour without waiting for a reply (h 0-360, s and v 0-1). Throws if the connection dropped.</summary>
    void LiveSend(double h, double s, double v);
}

/// <summary>A link that can test each way of reaching its device.</summary>
public interface IConnectionCheck
{
    Task<List<CheckStep>> CheckAsync(CancellationToken ct = default);
}

/// <param name="Ok">true worked, false failed, null not used or unknown.</param>
public sealed record CheckStep(string Title, bool? Ok, string Detail);

/// <summary>Every driver in the app.</summary>
public static class Drivers
{
    public static IReadOnlyList<IDeviceDriver> All(AppConfig config)
    {
        IDeviceDriver[] all = [new TuyaDriver(config), new GreeDriver(), new WizDriver(), new WledDriver()];
        if (!config.IsDemo) return all;
        IEnumerable<IDeviceDriver> demo = all.Select(d => new DemoDriver(d));
        return (config.Devices.Any(d => d.Driver == SampleDriver.DriverId) ? demo.Append(new SampleDriver()) : demo).ToList();
    }
}
