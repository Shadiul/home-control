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

    /// <summary>Looks for devices on the home network. <paramref name="known"/> are this driver's saved ones.</summary>
    Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default);

    /// <summary>Pairs with a found device and returns what to save. Throws <see cref="LedException"/> when it refuses.</summary>
    Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default);

    /// <summary>Makes the link to a saved device. It must not touch the network until it's used.</summary>
    IDeviceLink Connect(DeviceRecord device);
}

/// <summary>A device that answered a search.</summary>
/// <param name="HardwareId">The brand's own unique ID: a MAC address or device ID.</param>
/// <param name="Needs">What the user has to provide before it can be added ("its local key"), or null when nothing.</param>
public sealed record FoundDevice(string Driver, string Kind, string HardwareId, string Name, string Address, string? Needs = null)
{
    /// <summary>Anything else worth saving (a protocol version, for example).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();
}

/// <summary>The connection to one saved device. Its methods run on background threads.</summary>
public interface IDeviceLink : IDisposable
{
    /// <summary>What the device can do. May get shorter after the first read, when a model lacks something.</summary>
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
        IDeviceDriver[] all = [new TuyaDriver(config), new GreeDriver()];
        return config.IsDemo ? all.Select(d => new DemoDriver(d)).ToList() : all;
    }
}
