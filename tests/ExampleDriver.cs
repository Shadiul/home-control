using System.Net;
using HomeControl.Core;

namespace HomeControl.Tests;

// A driver to copy when you add a brand. "Acme" is made up: its lights answer plain text over UDP.
//
//   1. Copy this file to native/Core/Devices/<Brand>Driver.cs, and change the namespace to HomeControl.Core.
//   2. Replace the parts marked TODO with your brand's protocol.
//   3. Add your driver to Drivers.All in IDeviceDriver.cs.
//
// That's all: the Add device guide, the pages, the quick panel, scenes and the tray menu are made from what's here.
// docs/adding-a-brand.md explains each part. ExampleDriverTests.cs, beside this file, shows how to test a driver
// against a pretend device, so you (and everyone after you) can check it without the real one.

/// <summary>Acme lights, over the home network.</summary>
public sealed class AcmeDriver(int port = 4567, IReadOnlyList<IPAddress>? targets = null) : IDeviceDriver
{
    // TODO: saved with every device, so it must never change. Lower case, no spaces.
    public string Id => "acme";
    public string Name => "Acme";
    public string Kind => Kinds.Light;
    public string About => "Lights that use the Acme app";
    public string SearchTips => "Check that the light is on and works in the Acme app. It has to be on the same network as this PC.";

    // TODO: take this out once someone has used it with a real device.
    public bool Unproven => true;

    /// <summary>Asks the whole network who's there. This must not pair with or change anything.</summary>
    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default)
    {
        // TODO: some brands announce themselves instead: see Discovery.cs (Tuya) and Mdns.cs (WLED).
        var found = new Dictionary<string, FoundDevice>();
        using var socket = HomeNetwork.UdpSocket();
        foreach (var address in targets ?? HomeNetwork.Broadcasts())
            await socket.SendToAsync("who"u8.ToArray(), new IPEndPoint(address, port));

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(targets == null ? 3000 : 300);
        var buffer = new byte[1024];
        try
        {
            while (true)
            {
                var r = await socket.ReceiveFromAsync(buffer, new IPEndPoint(IPAddress.Any, 0), limit.Token);
                // "acme <id> <name>"
                var parts = System.Text.Encoding.UTF8.GetString(buffer, 0, r.ReceivedBytes).Split(' ', 3);
                if (parts is ["acme", var id, var name])
                    found[id] = new FoundDevice(Id, Kinds.Light, id, name, ((IPEndPoint)r.RemoteEndPoint).Address.ToString());
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return [.. found.Values];
        }
    }

    /// <summary>Pairs, when the brand needs that, and returns what to save: an ID, the address, a key.</summary>
    public Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default)
    {
        var record = found.ToRecord();
        // TODO: record.Set("key", ...) keeps anything else you need. Never log it or put it in a message.
        return Task.FromResult(record);
    }

    /// <summary>Must not touch the network yet.</summary>
    public IDeviceLink Connect(DeviceRecord device) => new AcmeLight(device, port);
}

/// <summary>The link to one Acme light.</summary>
public sealed class AcmeLight(DeviceRecord record, int port) : IDeviceLink
{
    /// <summary>
    /// What it can do. Use the names in Keys wherever one fits: those get the app's own controls. Anything else
    /// gets a plain switch, slider, list or reading.
    /// </summary>
    public IReadOnlyList<Feature> Features { get; } =
    [
        new ToggleFeature(Keys.Power, "Power"),
        new RangeFeature(Keys.Brightness, "Brightness", 1, 100, Unit: "%"),
        new ToggleFeature("night_mode", "Night mode") { Description = "Dims the light after midnight" },
    ];

    public string? Missing => null;
    public TimeSpan PollEvery => TimeSpan.FromSeconds(15); // be gentle: these are small devices
    public bool ReadBack => false;
    public event Action<DeviceState>? Reported { add { } remove { } } // TODO: raise it when the device reports changes itself
    public event Action? SettingsChanged { add { } remove { } } // TODO: raise it after changing the record

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        // "on 80 night": turn the brand's values into the engine's. Keep this apart, so tests can check it.
        var answer = (await AskAsync("state", ct)).Split(' ');
        return new DeviceState(new Dictionary<string, object>
        {
            [Keys.Power] = answer[0] == "on", [Keys.Brightness] = int.Parse(answer[1]), ["night_mode"] = answer[2] == "night",
        });
    }

    /// <summary>Only ever gets changes that fit Features. Returns the values the device now has.</summary>
    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        foreach (var (key, value) in changes)
            await AskAsync(key switch
            {
                Keys.Power => value is true ? "set on" : "set off",
                Keys.Brightness => $"set level {value}",
                _ => value is true ? "set night" : "set day",
            }, ct);
        return new Applied(changes);
    }

    /// <summary>Throw LedException for anything the user should read: say what's wrong, and what to try.</summary>
    async Task<string> AskAsync(string text, CancellationToken ct)
    {
        using var socket = HomeNetwork.UdpSocket();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(2000);
        var buffer = new byte[1024];
        try
        {
            await socket.SendToAsync(System.Text.Encoding.UTF8.GetBytes(text), new IPEndPoint(IPAddress.Parse(record.Address), port), limit.Token);
            var r = await socket.ReceiveFromAsync(buffer, new IPEndPoint(IPAddress.Any, 0), limit.Token);
            return System.Text.Encoding.UTF8.GetString(buffer, 0, r.ReceivedBytes);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new LedException($"No reply from the light at {record.Address}. Check that it has power and Wi-Fi.");
        }
    }

    public void Reset() { } // TODO: drop a connection you keep open
    public void Dispose() { }
}
