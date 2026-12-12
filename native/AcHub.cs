using HomeControl.Core;

namespace HomeControl;

/// <summary>
/// One air conditioner as the climate screens see it: the engine's session, in Gree's property names.
/// </summary>
public sealed class AcUnit
{
    DeviceState? shownFrom;
    AcState? shown;

    public DeviceSession Device { get; }

    public AcUnit(DeviceSession device)
    {
        Device = device;
        device.Changed += () => Changed?.Invoke();
    }

    /// <summary>The app's own ID for the unit.</summary>
    public string Id => Device.Record.Id;
    public string Name => Device.Record.Name;
    public string DisplayName => Device.Record.DisplayName;
    public string StatusKind => Device.StatusKind;
    public string StatusText => Device.StatusText;

    public AcState? Shown
    {
        get
        {
            if (!ReferenceEquals(shownFrom, Device.Shown))
            {
                shownFrom = Device.Shown;
                shown = shownFrom == null ? null : new AcState(AcMap.ToGree(shownFrom.Values));
            }
            return shown;
        }
    }

    public event Action? Changed;

    public Task RefreshAsync() => Device.RefreshAsync();

    public void Set(params (string Key, int Value)[] changes) =>
        Device.Set(AcMap.ToValues(changes.ToDictionary(c => c.Key, c => c.Value)));

    public void TogglePower() => Set(("Pow", Shown?.On == true ? 0 : 1));

    /// <summary>Screenshot mode only: shows a sample state when the unit can't be reached, to check the design.</summary>
    internal void Preview(AcState state) => Device.Preview(new DeviceState(AcMap.ToValues(state.Values)));
}

/// <summary>The engine's air conditioners, for the climate screens.</summary>
public sealed class AcHub
{
    readonly DeviceHub hub;

    public List<AcUnit> Units { get; } = [];

    /// <summary>A unit was added, removed or renamed.</summary>
    public event Action? ListChanged;
    /// <summary>Any unit's state changed.</summary>
    public event Action? Changed;

    public AcHub(DeviceHub hub)
    {
        this.hub = hub;
        Rebuild();
        hub.ListChanged += () =>
        {
            Rebuild();
            ListChanged?.Invoke();
        };
    }

    void Rebuild()
    {
        var old = Units.ToDictionary(u => u.Device);
        Units.Clear();
        foreach (var device in hub.Of(Kinds.Climate))
        {
            if (!old.TryGetValue(device, out var unit))
            {
                unit = new AcUnit(device);
                unit.Changed += () => Changed?.Invoke();
            }
            Units.Add(unit);
        }
    }

    /// <summary>Finds devices on the network and adds those it can. Returns a sentence for the user.</summary>
    public async Task<string> FindAsync()
    {
        if (AppInfo.Demo)
        {
            await Task.Delay(600);
            return "This is the demo, so it doesn't search the network. The sample devices are all there is.";
        }
        var r = await hub.FindAsync();
        static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
        var parts = new List<string>();
        if (r.Added.Count > 0) parts.Add($"Added {Count(r.Added.Count, "air conditioner", "air conditioners")}.");
        if (r.Moved.Count > 0) parts.Add($"Updated {Count(r.Moved.Count, "address", "addresses")}.");
        if (r.Failed.Count > 0) parts.Add($"Couldn't pair with {string.Join(", ", r.Failed.Select(f => f.Address))}.");
        if (parts.Count == 0)
            parts.Add(Units.Count == 0
                ? "No Gree air conditioners answered. Check they're on the same Wi-Fi network as this PC."
                : "Nothing new. Everything is up to date.");
        foreach (var f in r.NeedDetails)
            parts.Add($"Also heard a {hub.Drivers.First(d => d.Id == f.Driver).Name} device at {f.Address} that needs {f.Needs} first. Its device ID is {f.HardwareId}.");
        return string.Join(" ", parts);
    }

    public void Rename(AcUnit unit, string name) => hub.Rename(unit.Device, name);
    public void Remove(AcUnit unit) => hub.Remove(unit.Device);
}
