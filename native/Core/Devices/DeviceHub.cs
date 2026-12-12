namespace HomeControl.Core;

/// <summary>
/// The device engine: every saved device with its session, whatever the brand. Finds, adds, renames and
/// removes devices, and saves them. Use it from the UI thread only.
/// </summary>
public sealed class DeviceHub : IDisposable
{
    readonly AppConfig config;
    readonly Action<Action> post;
    readonly Action<string> log;
    readonly List<DeviceSession> sessions = [];
    bool started;

    public IReadOnlyList<IDeviceDriver> Drivers { get; }
    public IReadOnlyList<DeviceSession> Sessions => sessions;

    /// <summary>A device was added, removed or renamed (UI thread).</summary>
    public event Action? ListChanged;

    /// <summary>Any device's state or connection changed (UI thread).</summary>
    public event Action? Changed;

    /// <param name="post">Runs an action on the UI thread.</param>
    public DeviceHub(AppConfig config, IReadOnlyList<IDeviceDriver> drivers, Action<Action> post, Action<string> log)
    {
        this.config = config;
        this.post = post;
        this.log = log;
        Drivers = drivers;
        foreach (var record in config.Devices) Open(record);
    }

    public IEnumerable<DeviceSession> Of(string kind) => sessions.Where(s => s.Record.Kind == kind);

    DeviceSession? Open(DeviceRecord record)
    {
        var driver = Drivers.FirstOrDefault(d => d.Id == record.Driver);
        if (driver == null)
        {
            // Saved by a newer version, perhaps: keep it in the settings, but it can't be used here.
            log($"No driver \"{record.Driver}\" for a saved device; leaving it alone.");
            return null;
        }
        var session = new DeviceSession(record, driver, post);
        session.Link.SettingsChanged += () => post(Save);
        session.Changed += () => Changed?.Invoke();
        sessions.Add(session);
        if (started) session.Start();
        return session;
    }

    public void Start()
    {
        started = true;
        foreach (var s in sessions) s.Start();
    }

    void Save()
    {
        try
        {
            config.Save();
        }
        catch (Exception e)
        {
            log("Saving devices failed: " + e.Message);
        }
    }

    /// <summary>Saves a new device and starts it. Throws, and adds nothing, when it can't be saved.</summary>
    public DeviceSession? Add(DeviceRecord record)
    {
        config.Devices.Add(record);
        try
        {
            config.Save();
        }
        catch
        {
            config.Devices.Remove(record);
            throw;
        }
        var session = Open(record);
        ListChanged?.Invoke();
        return session;
    }

    public void Rename(DeviceSession session, string name)
    {
        session.Record.Name = name.Trim();
        Save();
        ListChanged?.Invoke();
    }

    public void Remove(DeviceSession session)
    {
        config.Devices.RemoveAll(d => d.Id == session.Record.Id);
        sessions.Remove(session);
        session.Dispose();
        Save();
        ListChanged?.Invoke();
    }

    /// <param name="NeedDetails">Found, but the user has to provide something first.</param>
    public sealed record FindResult(List<DeviceSession> Added, List<DeviceSession> Moved,
                                    List<FoundDevice> Failed, List<FoundDevice> NeedDetails)
    {
        /// <summary>The result as a sentence or two for the user.</summary>
        public string Describe(DeviceHub hub)
        {
            static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
            var parts = new List<string>();
            foreach (var kind in Added.GroupBy(s => s.Kind))
                parts.Add("Added " + kind.Key switch
                {
                    Kinds.Light => Count(kind.Count(), "light", "lights"),
                    Kinds.Climate => Count(kind.Count(), "air conditioner", "air conditioners"),
                    _ => Count(kind.Count(), "device", "devices"),
                } + ".");
            if (Moved.Count > 0) parts.Add($"Updated {Count(Moved.Count, "address", "addresses")}.");
            if (Failed.Count > 0) parts.Add($"Couldn't pair with {string.Join(", ", Failed.Select(f => f.Address))}.");
            if (parts.Count == 0)
                parts.Add(hub.Sessions.Count == 0 && NeedDetails.Count == 0
                    ? "No devices answered. Check they're on the same network as this PC."
                    : "Nothing new to add.");
            foreach (var f in NeedDetails)
                parts.Add($"Also heard a {hub.Drivers.First(d => d.Id == f.Driver).Name} device at {f.Address} that needs {f.Needs} first. Its device ID is {f.HardwareId}.");
            return string.Join(" ", parts);
        }
    }

    /// <summary>
    /// Searches the home network with every driver: adds new devices that need nothing from the user, and
    /// updates the address of saved ones the router moved.
    /// </summary>
    public async Task<FindResult> FindAsync()
    {
        var result = new FindResult([], [], [], []);
        var searches = Drivers.Select(async d =>
        {
            var known = config.Devices.Where(r => r.Driver == d.Id).ToList();
            try
            {
                return (Driver: d, Found: await Task.Run(() => d.FindAsync(known)));
            }
            catch (Exception e)
            {
                log($"Searching for {d.Name} devices failed: {e.Message}"); // the other brands still count
                return (Driver: d, Found: []);
            }
        }).ToList();
        foreach (var (driver, found) in await Task.WhenAll(searches))
        {
            foreach (var f in found)
            {
                var saved = config.Devices.FirstOrDefault(r => r.Driver == driver.Id && r.HardwareId == f.HardwareId);
                if (saved != null)
                {
                    if (saved.Address == f.Address) continue;
                    saved.Address = f.Address;
                    if (sessions.FirstOrDefault(s => s.Record.Id == saved.Id) is not { } session) continue;
                    result.Moved.Add(session);
                    session.Reconnect();
                }
                else if (f.Needs != null) result.NeedDetails.Add(f);
                else
                {
                    try
                    {
                        var record = await Task.Run(() => driver.AddAsync(f));
                        config.Devices.Add(record);
                        if (Open(record) is { } session) result.Added.Add(session);
                    }
                    catch (LedException)
                    {
                        result.Failed.Add(f);
                    }
                }
            }
        }
        if (result.Added.Count > 0 || result.Moved.Count > 0)
        {
            Save();
            ListChanged?.Invoke();
        }
        return result;
    }

    public void Dispose()
    {
        foreach (var s in sessions) s.Dispose();
        sessions.Clear();
    }
}
