using System.Collections.Concurrent;
using HomeControl.Core;

namespace HomeControl.Tests;

/// <summary>Runs a test on one thread with a queue, the way the app's UI thread works.</summary>
sealed class UiThread : SynchronizationContext
{
    readonly BlockingCollection<Action> queue = [];

    public override void Post(SendOrPostCallback d, object? state) => queue.Add(() => d(state));
    public void Post(Action a) => queue.Add(a);

    public static void Run(Func<UiThread, Task> test)
    {
        var ui = new UiThread();
        var before = Current;
        SetSynchronizationContext(ui);
        try
        {
            var task = test(ui);
            task.ContinueWith(_ => ui.queue.CompleteAdding(), TaskScheduler.Default);
            foreach (var a in ui.queue.GetConsumingEnumerable()) a();
            task.GetAwaiter().GetResult();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }
}

sealed class FakeLink : IDeviceLink
{
    public DeviceState State = new(new Dictionary<string, object> { [Keys.Power] = false, [Keys.Brightness] = 10 });
    public readonly List<IReadOnlyDictionary<string, object>> Sent = [];
    public int Reads, Resets;
    public Exception? Fail;
    public TaskCompletionSource? Slow;

    public IReadOnlyList<Feature> Features { get; set; } = [new ToggleFeature(Keys.Power, "Power"), new RangeFeature(Keys.Brightness, "Brightness", 1, 100)];
    public string? Missing { get; set; }
    public TimeSpan PollEvery => TimeSpan.FromHours(1);
    public bool ReadBack { get; set; }
    public event Action<DeviceState>? Reported;
    public event Action? SettingsChanged;

    public Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        Reads++;
        return Fail != null ? throw Fail : Task.FromResult(State);
    }

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        lock (Sent) Sent.Add(changes);
        if (Slow is { } s) await s.Task;
        if (Fail != null) throw Fail;
        State = State.With(changes);
        return new Applied(changes);
    }

    public void Report(DeviceState st) => Reported?.Invoke(st);
    public void ChangeSettings() => SettingsChanged?.Invoke();
    public void Reset() => Resets++;
    public bool Disposed;
    public void Dispose() => Disposed = true;
}

sealed class FakeDriver(string id = "fake") : IDeviceDriver
{
    public readonly List<FoundDevice> OnNetwork = [];
    public readonly Dictionary<string, FakeLink> Links = [];
    public Exception? NextFails;
    public bool PairingChangesId { get; set; }

    public string Id => id;
    public string Name => "Fake";

    public Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FoundDevice>>(OnNetwork);

    public Task<DeviceRecord> AddAsync(FoundDevice f, CancellationToken ct = default) =>
        f.Name == "refuses" ? throw new LedException("No.") : Task.FromResult(Record(f.HardwareId, f.Address, f.Name));

    public DeviceRecord Record(string hardwareId, string address = "", string name = "") =>
        new() { Driver = id, Kind = Kinds.Light, HardwareId = hardwareId, Address = address, Name = name };

    public IDeviceLink Connect(DeviceRecord device) => Links[device.HardwareId] = new FakeLink { Fail = NextFails };
}
