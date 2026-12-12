using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeControl.Core;

/// <summary>
/// The link to a Tuya light. Talks to it over the home network (persistent encrypted link) or Tuya Cloud,
/// following the "connection" setting. In automatic mode the home network is tried first;
/// if it fails, the cloud is used and the home network is retried after a minute.
/// </summary>
public sealed class TuyaLight : IDeviceLink, ILiveColour, IConnectionCheck
{
    const int LocalRetryMs = 60_000;

    public AppConfig Config { get; }
    public TuyaDetails Device { get; }

    readonly SemaphoreSlim gate = new(1, 1);
    readonly object dpsLock = new();
    readonly Dictionary<string, JsonElement> dps = new();
    Dictionary<string, JsonNode?> cloudCodes = new();
    TuyaLink? link;
    TuyaCloud? cloud;
    long localDownUntil;
    string? lastLocalError;
    DeviceState? last;

    /// <summary>Live state reported by the light itself (raised on a background thread).</summary>
    public event Action<DeviceState>? Reported;
    public event Action? SettingsChanged;

    public TuyaLight(AppConfig config, DeviceRecord record)
    {
        Config = config;
        Device = new TuyaDetails(record);
    }

    public static readonly IReadOnlyList<Feature> AllFeatures =
    [
        new ToggleFeature(Keys.Power, "Power"),
        new ChoiceFeature(Keys.LightMode, "Light", [new("white", "White"), new("colour", "Colour")]),
        new RangeFeature(Keys.Brightness, "Brightness", 1, 100, Unit: "%"),
        new RangeFeature(Keys.WhiteTemp, "Warmth", 0, 100),
        new ColourFeature(Keys.Colour, "Colour"),
    ];

    /// <summary>Everything until the first read, then only what this light reports (some have no colour or warmth).</summary>
    public IReadOnlyList<Feature> Features => last is { } st
        ? AllFeatures.Where(f => st.Has(f.Key) && (f.Key != Keys.LightMode || st.Has(Keys.Colour))).ToList()
        : AllFeatures;

    public TimeSpan PollEvery => TimeSpan.FromSeconds(30); // it also pushes its changes, so polling is a backup
    public bool ReadBack => false;

    public string? Missing => IsConfigured ? null
        : Config.Connection == "cloud" ? "Tuya Cloud isn't set up. Enter your account in Settings, under Connection."
        : "It needs its local key. Open its row in Settings and click Reconnect.";

    /// <summary>Whether the chosen connection has the details it needs.</summary>
    bool IsConfigured => Config.Connection switch
    {
        "local" => HasLocal,
        "cloud" => HasCloud,
        _ => HasLocal || HasCloud,
    };

    bool HasLocal => !string.IsNullOrWhiteSpace(Device.Key);
    bool HasCloud => Config.Cloud.ApiKey.Length > 0 && Config.Cloud.ApiSecret.Length > 0;

    /// <summary>Forget connections after settings change.</summary>
    public void Reset()
    {
        var l = Interlocked.Exchange(ref link, null);
        l?.Dispose();
        cloud = null;
        cloudCodes = new();
        localDownUntil = 0;
        lastLocalError = null;
        last = null;
        lock (dpsLock) dps.Clear();
    }

    // ------------------------------------------------------------ connections

    async Task<TuyaLink> LinkAsync(CancellationToken ct)
    {
        if (link is { IsOpen: true } open) return open;
        var d = Device;
        if (string.IsNullOrWhiteSpace(d.Key))
            throw new LedException("No local key yet. Open its row in Settings and click Reconnect.");
        var l = new TuyaLink(d.Id, d.Ip, d.Key);
        l.Reported += OnReported;
        await l.OpenAsync(ct);
        var old = Interlocked.Exchange(ref link, l);
        old?.Dispose();
        return l;
    }

    void OnReported(Dictionary<string, JsonElement> update)
    {
        LightState st;
        lock (dpsLock)
        {
            foreach (var kv in update) dps[kv.Key] = kv.Value;
            if (!dps.ContainsKey("20")) return;
            st = LightState.FromLocal(dps) with { Via = "local" };
        }
        Reported?.Invoke(Remember(st));
    }

    TuyaCloud Cloud() => cloud ??= new TuyaCloud(Config.Cloud);

    async Task<(T Result, string Via)> RunAsync<T>(Func<TuyaLink, Task<T>> localOp,
                                                   Func<TuyaCloud, Task<T>> cloudOp, CancellationToken ct)
    {
        string mode = Config.Connection;
        string[] order = mode switch { "local" => ["local"], "cloud" => ["cloud"], _ => ["local", "cloud"] };
        var errors = new List<string>();
        foreach (var route in order)
        {
            // Not trying the home network right now: still say why, or a cloud error would look like the only problem.
            if (route == "local" && mode == "auto")
            {
                if (!HasLocal)
                {
                    errors.Add("Home network: No local key yet. Open its row in Settings and click Reconnect.");
                    continue;
                }
                if (HasCloud && Environment.TickCount64 < localDownUntil)
                {
                    if (lastLocalError != null) errors.Add(lastLocalError);
                    continue;
                }
            }
            if (route == "cloud" && mode == "auto" && !HasCloud) continue; // no backup set up
            try
            {
                if (route == "local")
                {
                    bool reused = link is { IsOpen: true };
                    T r;
                    try
                    {
                        r = await localOp(await LinkAsync(ct));
                    }
                    catch (LedException) when (reused)
                    {
                        // The kept-open link had gone stale (light restarted, Wi-Fi blip): reconnect once.
                        Interlocked.Exchange(ref link, null)?.Dispose();
                        r = await localOp(await LinkAsync(ct));
                    }
                    localDownUntil = 0;
                    return (r, "local");
                }
                return (await cloudOp(Cloud()), "cloud");
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                string label = route == "local" ? "Home network: " : "Tuya Cloud: ", message = LedException.Friendly(e);
                if (!message.StartsWith(label)) message = label + message;
                errors.Add(message);
                if (route == "local")
                {
                    lastLocalError = message;
                    localDownUntil = Environment.TickCount64 + LocalRetryMs;
                    Interlocked.Exchange(ref link, null)?.Dispose();
                }
                else
                {
                    cloud = null;
                }
            }
        }
        if (errors.Count == 0)
            errors.Add("Not set up yet. Add the local key or your Tuya Cloud details in Settings.");
        throw new LedException(string.Join("\n", errors));
    }

    // ------------------------------------------------------------ actions

    DeviceState Remember(LightState st) => last = LightMap.ToDevice(st);

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var (st, via) = await RunAsync(
                async l =>
                {
                    var f = await l.QueryAsync(ct);
                    var reply = TuyaProtocol.ParseDps(f.Payload) ?? throw new LedException("The light sent an empty status.");
                    lock (dpsLock)
                    {
                        foreach (var kv in reply) dps[kv.Key] = kv.Value;
                        if (!dps.ContainsKey("20"))
                            throw new LedException("This Tuya device isn't a light Home Control knows. Other kinds aren't supported yet.");
                        return LightState.FromLocal(dps);
                    }
                },
                async c =>
                {
                    cloudCodes = await c.StatusAsync(Device.Id, ct);
                    return LightState.FromCloud(cloudCodes);
                }, ct);
            return Remember(st with { Via = via });
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        var cmd = LightMap.ToCommand(changes, last);
        string via = await ExecuteAsync(cmd, ct);
        var sent = LightMap.ToChanges(cmd);
        if (last != null) last = last.With(sent, via);
        return new Applied(sent, via);
    }

    /// <summary>Runs a command; returns which route was used ("local" or "cloud").</summary>
    async Task<string> ExecuteAsync(LightCommand cmd, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var (_, via) = await RunAsync(
                async l =>
                {
                    bool hasTemp;
                    lock (dpsLock) hasTemp = dps.Count == 0 || dps.ContainsKey("23");
                    await l.SetAsync(LightState.ToLocalDps(cmd, hasTemp), ct);
                    return true;
                },
                async c =>
                {
                    if (cloudCodes.Count == 0) cloudCodes = await c.StatusAsync(Device.Id, ct);
                    await c.SendAsync(Device.Id, LightState.ToCloudCommands(cmd, cloudCodes), ct);
                    return true;
                }, ct);
            return via;
        }
        finally
        {
            gate.Release();
        }
    }

    // ------------------------------------------------------------ music streaming

    /// <summary>Opens (or reuses) the home-network link and switches the light to music mode.</summary>
    public async Task LiveBeginAsync(CancellationToken ct = default)
    {
        if (!HasLocal)
            throw new LedException("Music sync needs the light's local key (see Settings).");
        await gate.WaitAsync(ct);
        try
        {
            var l = await LinkAsync(ct);
            await l.SetAsync(new Dictionary<string, object> { ["20"] = true, ["21"] = "music" }, ct);
            localDownUntil = 0;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Fire-and-forget music colour (h 0-360, s and v 0-1). Throws if the link dropped.</summary>
    public void LiveSend(double h, double s, double v)
    {
        var l = link;
        if (l is not { IsOpen: true }) throw new LedException("Lost the connection to the light.");
        // DP 28: transition (0 = jump) + hhhhssssvvvv + white brightness/temp (unused) as 0000 0000.
        string value = "0" + LightState.HsvHex(((h % 360) + 360) % 360, s * 100, Math.Max(0.01, v) * 100) + "00000000";
        l.SetNoWait(new Dictionary<string, object> { ["28"] = value });
    }

    // ------------------------------------------------------------ setup helpers

    public async Task<string> FetchKeyFromCloudAsync(CancellationToken ct = default)
    {
        await new TuyaKeyLookup(Config).FillAsync(Device.Record, ct);
        SettingsChanged?.Invoke();
        Reset();
        return Device.Name;
    }

    /// <summary>
    /// The ID of another device announcing itself at this light's address, when the light itself wasn't heard:
    /// pairing a light again gives it a new ID.
    /// </summary>
    public static string? NewIdAt(string id, string ip, IReadOnlyList<Discovery.Found> heard) =>
        heard.Any(f => f.Id == id) ? null : heard.FirstOrDefault(f => f.Ip == ip)?.Id;

    /// <summary>Connection check: discovery broadcast, TCP reachability, home network and cloud routes.</summary>
    public async Task<List<CheckStep>> CheckAsync(CancellationToken ct = default)
    {
        var d = Device;
        var steps = new List<CheckStep>();

        var heard = await Discovery.FindUntilAsync(d.Id, 12_000, ct);
        var found = heard.FirstOrDefault(f => f.Id == d.Id);
        string? newId = NewIdAt(d.Id, d.Ip, heard);
        if (found != null && found.Ip != d.Ip)
        {
            string old = d.Ip;
            d.Ip = found.Ip;
            if (!string.IsNullOrEmpty(found.Version)) d.Version = found.Version;
            SettingsChanged?.Invoke();
            Reset();
            steps.Add(new("Found the light on your network", true, $"Its address changed from {old} to {found.Ip}; updated."));
        }
        else if (found != null)
            steps.Add(new("Found the light on your network", true, $"It announces itself at {found.Ip}."));
        else if (newId != null)
            steps.Add(new("The light has a new device ID", false,
                          "It was probably paired again, which also changes its local key. Open its row in Settings and click Reconnect."));
        else
            steps.Add(new("Light's network announcements", null, "Not heard (normal on some routers)."));

        bool tcp = await TuyaLink.ReachableAsync(d.Ip);
        steps.Add(new("Reach the light at " + d.Ip, tcp,
                      tcp ? "The light accepts connections." : "No answer. It may be off, or its IP changed."));

        if (newId != null)
            steps.Add(new("Home network control", false, "Can't work until it's reconnected with its new ID and key."));
        else if (d.Key.Length > 0 && tcp)
        {
            try
            {
                await gate.WaitAsync(ct);
                try
                {
                    var l = await LinkAsync(ct);
                    await l.QueryAsync(ct);
                }
                finally
                {
                    gate.Release();
                }
                localDownUntil = 0;
                steps.Add(new("Home network control", true, "Working: encrypted connection and status read."));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Interlocked.Exchange(ref link, null)?.Dispose();
                steps.Add(new("Home network control", false, LedException.Friendly(e)));
            }
        }
        else if (d.Key.Length == 0)
            steps.Add(new("Home network control", false, "No local key yet. Open its row in Settings and click Reconnect."));

        var c = Config.Cloud;
        if (Config.Connection == "local")
            steps.Add(new("Tuya Cloud control", null, "Not used: you chose Home network only."));
        else if (HasCloud)
        {
            try
            {
                await new TuyaCloud(c).StatusAsync(d.Id, ct);
                steps.Add(new("Tuya Cloud control", true, "Working."));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                steps.Add(new("Tuya Cloud control", false, LedException.Friendly(e)));
            }
        }
        else
            steps.Add(new("Tuya Cloud control", null, "Not set up."));
        return steps;
    }

    public void Dispose() => Reset();
}
