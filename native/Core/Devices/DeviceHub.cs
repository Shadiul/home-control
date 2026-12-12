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

    /// <summary>A device that answered a search.</summary>
    /// <param name="Saved">It's already here as this one.</param>
    /// <param name="Was">It's probably this saved one, paired again: it answers at its address, with another ID.</param>
    public sealed record Candidate(FoundDevice Found, DeviceSession? Saved, DeviceSession? Was);

    /// <param name="Moved">Saved devices the router gave another address, now updated.</param>
    /// <param name="NotHeard">Saved devices of this brand that didn't answer.</param>
    public sealed record SearchResult(IReadOnlyList<Candidate> Devices, IReadOnlyList<DeviceSession> Moved, IReadOnlyList<DeviceSession> NotHeard);

    /// <summary>
    /// Searches the home network for one brand's devices. Adds nothing, but updates the address of saved ones
    /// the router moved.
    /// </summary>
    public async Task<SearchResult> SearchAsync(IDeviceDriver driver, CancellationToken ct = default)
    {
        var known = config.Devices.Where(r => r.Driver == driver.Id).ToList();
        var found = await Task.Run(() => driver.FindAsync(known, ct), ct);
        ct.ThrowIfCancellationRequested();
        var mine = sessions.Where(s => s.Record.Driver == driver.Id).ToList();
        var notHeard = mine.Where(s => found.All(f => f.HardwareId != s.Record.HardwareId)).ToList();

        var moved = new List<DeviceSession>();
        var devices = new List<Candidate>();
        foreach (var f in found)
        {
            var saved = mine.FirstOrDefault(s => s.Record.HardwareId == f.HardwareId);
            if (saved != null && saved.Record.Address != f.Address)
            {
                saved.Record.Address = f.Address;
                moved.Add(saved);
                saved.Reconnect();
            }
            var was = saved == null && driver.PairingChangesId ? notHeard.FirstOrDefault(s => s.Record.Address == f.Address) : null;
            devices.Add(new(f, saved, was));
        }
        if (moved.Count > 0)
        {
            Save();
            ListChanged?.Invoke();
        }
        return new(devices, moved, notHeard);
    }

    /// <summary>Connects to a device that isn't saved yet and reads it, to be sure its details are right.</summary>
    public async Task<DeviceState> TryAsync(DeviceRecord record, CancellationToken ct = default)
    {
        var driver = Drivers.First(d => d.Id == record.Driver);
        using var link = driver.Connect(record);
        if (link.Missing is { } missing) throw new LedException(missing);
        return await Task.Run(() => link.ReadAsync(ct), ct);
    }

    /// <summary>
    /// The saved device was paired again: it keeps its name and place, and takes the new ID, address and key.
    /// Throws, and changes nothing, when it can't be saved.
    /// </summary>
    public void Replace(DeviceSession session, DeviceRecord fresh)
    {
        var before = new DeviceRecord { Driver = session.Record.Driver, Kind = session.Record.Kind };
        before.TakeOver(session.Record);
        session.Record.TakeOver(fresh);
        try
        {
            config.Save();
        }
        catch
        {
            session.Record.TakeOver(before);
            throw;
        }
        session.Reconnect();
        ListChanged?.Invoke();
    }

    public void Dispose()
    {
        foreach (var s in sessions) s.Dispose();
        sessions.Clear();
    }
}
